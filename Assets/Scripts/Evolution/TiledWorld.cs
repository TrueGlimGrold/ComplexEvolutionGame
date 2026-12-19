using System.Collections.Generic;
using System.Linq;
using Evolution.Creatures;
using Evolution.World;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Phase 22, biome tiles (designer, 2026-12-09). Only a small piece of each biome painted in the world is simulated: a tile of one
    /// painted square (8 × 8 cells) whose edges wrap around, that grows by a strip of squares when its life runs short of room. A
    /// biome has a tile for each kind of ground it has enough of (Phase 31, step 259). Bodies reach other biomes as immigrants (young copies,
    /// at a quarter of the share they make up at home) and visitors (the body itself, for a few days). The world on screen shows
    /// each painted square with the bodies of its biome's tile.
    /// </summary>
    public partial class TiledWorld
    {
        /// <remarks>Designer 2026-12-11: a tile has no largest or smallest size, and the painted world (display only) sets no limit. Its ground
        /// starts at <see cref="TileCells"/>, it grows a strip at a time while its life runs short of room or food, and its ground is made
        /// twice as big when it fills it; <see cref="MaxSquares"/>
        /// is only how big the founders' tile may start.</remarks>
        public const int SquareCells = 8, MaxSquares = 4;

        /// <summary>The side of a new tile's ground, in cells (it is made twice as big each time its life fills it).</summary>
        int TileCells => SquareCells * MaxSquares;

        public partial class Tile
        {
            public string biome;
            /// <summary>Designer 2026-12-16: a chunk's looping pictures of its last days (not saved: made again as it runs).</summary>
            public Clip clip;
            public int lineage, seed, mapSeed;
            /// <summary>Phase 31 (step 259): the kind of ground this tile stands for (<see cref="GroundClasses"/>; -1: any).</summary>
            public int groundClass = -1;
            /// <summary>Phase 31 (step 261): years in a row each species has had 20 bodies here.</summary>
            public Dictionary<Creatures.Species, int> heldYears = new Dictionary<Creatures.Species, int>();
            /// <summary>Phase 31 (step 255): the chunks of its smaller rungs, smallest first (on a chunk: its rung, its tile and what it keeps).</summary>
            public List<Tile> rungs = new List<Tile>();
            public int rung = -1;
            /// <summary>Designer 2026-12-15: a chunk is one of the 4 varieties of its scale (each on its own variety of the blocks, run side by side;
            /// the scale above is laid out from them), and the blocks' scale it stands on (0: 1 mm; -1: a tile, or a chunk from an old save).</summary>
            public int variety, blockLevel = -1;
            public float relief = 1f;
            public Tile top;
            public SavedChunk saved;
            public float lastCopyDay = -999f;
            /// <summary>Designer 2026-12-15: days a chunk has run since its stand-ins were last collected (by turns it runs less than the world).</summary>
            public float runDays;
            /// <summary>The share of a world day it runs this day (worked out before the chunks run side by side).</summary>
            public float turnShare = 1f;
            /// <summary>Designer 2026-12-16: world days and days run since its births and deaths were last carried over the time it did not
            /// run; the standing mass of the bigger scales' bodies (its food from above) when last looked at; days left it runs at full pace
            /// to catch up after that food changed a lot.</summary>
            public float projWorldDays, projRunDays, foodAbove = -1f, catchUpDays;
            /// <summary>Designer 2026-12-16 (one soil): how full its soil is, by element, and the day that was read (-1: read again).</summary>
            public float[] soilFull; public float soilFullDay = -1f;
            /// <summary>Days since its copies' damage was last handed down; its record as text while its biome waits for its turn (step 260).</summary>
            public float pressureDays;
            /// <summary>Designer 2026-12-12: its bodies (and its chunks') when its ladder was last checked; double that and it is checked again.</summary>
            public int checkedBodies;
            /// <summary>Designer 2026-12-14: the day each species last had more than 20 bodies here; it may climb only 20 years after.</summary>
            public Dictionary<Species, float> crowdedDay = new Dictionary<Species, float>();
            /// <summary>Designer 2026-12-16 (a ladder's top): since when each species (by name, at a layer: "name@layer") has stayed under 20
            /// bodies on its layer; and the species that climbed for it (moved down again only by crowding, not by their room).</summary>
            public Dictionary<string, float> underSince = new Dictionary<string, float>();
            public HashSet<Species> climbed = new HashSet<Species>();
            public string heldText;
            public EvolutionSim sim;
            public int squaresW = 1, squaresH = 1;
            /// <summary>Split off by the player (step 207): its square shows it as it is (not turned, mirrored or shifted), so a body lands where it was placed.</summary>
            public bool playerMade;
            /// <summary>The painted squares of the world (index z * size + x) this tile is shown on.</summary>
            public readonly List<int> squares = new List<int>();
            internal int lastLost, lastStarved;
            /// <summary>Step 207g: asleep (steady for years, not simulated: its calendar skips ahead), its chance a day of waking, and its
            /// yearly body counts and new forms while awake.</summary>
            public bool asleep;
            internal float wakePerDay;
            internal readonly List<int> yearCounts = new List<int>(), yearForms = new List<int>();
            internal int formsSeen;
            public CreaturePopulation Pop => sim?.creatures;   // (null while its biome is kept as text, step 260)
            public int Squares => squaresW * squaresH;
            public string Name => (biome == "" ? "Default" : biome) + (groundClass >= 0 ? $" ({GroundClasses.Name(groundClass)})" : lineage > 0 ? $" {lineage + 1}" : "");
        }

        class Visit { public Creature body; public Tile at, home; public float until; }

        public readonly SimSettings settings;
        public readonly RegionMap map;
        public readonly List<Tile> tiles = new List<Tile>();
        public Tile founderTile;
        readonly List<Visit> _visits = new List<Visit>();
        readonly System.Random _rng;
        public float Day { get; private set; }
        public float Years => Day / EvolutionSim.DaysPerYear;
        public int grown, immigrants, visits, slept, woken;

        /// <param name="map">The painted world (biome per square). Null: one biome (<see cref="SimSettings.biome"/>) over 4 × 4 squares.</param>
        TiledWorld(SimSettings s, RegionMap map, int seed, bool _)
        {
            settings = s;
            this.map = map != null && map.Valid ? map.Clone() : new RegionMap(4, s.biome);
            _rng = new System.Random(seed ^ 0x711e);
        }

        public TiledWorld(SimSettings s, RegionMap map, int seed) : this(s, map, seed, true)
        {
            // The squares of each biome. Phase 31 (step 259): a tile for each kind of ground the biome has enough of, its squares shared out
            // by how much of the biome that ground covers.
            var byBiome = new Dictionary<string, List<int>>();
            for (int i = 0; i < this.map.cells.Length; i++)
            {
                string b = this.map.BiomeAt(i % this.map.size, i / this.map.size);
                if (!byBiome.TryGetValue(b, out var l)) byBiome[b] = l = new List<int>();
                l.Add(i);
            }
            int k = 0;
            foreach (var kv in byBiome.OrderBy(kv => kv.Key))
            {
                if (!s.tilesByGround)
                {
                    // One tile (lineage) per 4 squares, 1 to 4, as before Phase 31.
                    int lineages = Mathf.Clamp(kv.Value.Count / 4, 1, 4);
                    var old = new List<Tile>();
                    for (int li = 0; li < lineages; li++) old.Add(MakeTile(kv.Key, li, unchecked(seed * 31 + 7919 * ++k)));
                    for (int q = 0; q < kv.Value.Count; q++) old[q % lineages].squares.Add(kv.Value[q]);
                    tiles.AddRange(old);
                    continue;
                }
                int tileSeed = unchecked(seed * 31 + 7919 * ++k);
                var classes = GroundClasses.Main(BiomeShares(kv.Key, tileSeed));
                if (classes.Count > kv.Value.Count) classes.RemoveRange(kv.Value.Count, classes.Count - kv.Value.Count);   // a square each at least
                var made = new List<Tile>();
                for (int li = 0; li < classes.Count; li++) made.Add(MakeTile(kv.Key, li, unchecked(tileSeed + 104729 * li), false, classes[li].cls));
                var given = new float[classes.Count];
                for (int q = 0; q < kv.Value.Count; q++)
                {
                    // Each square to the class furthest behind its share (every class gets one first).
                    int pick = 0; float worst = float.MaxValue;
                    for (int li = 0; li < classes.Count; li++) { float lead = made[li].squares.Count == 0 ? -1f : given[li] - classes[li].share * (q + 1); if (lead < worst) { worst = lead; pick = li; } }
                    made[pick].squares.Add(kv.Value[q]); given[pick]++;
                }
                tiles.AddRange(made);
            }
            // Life starts where it can best live: the founders go to the tile whose ground suits them best.
            // Phase 23 (step 213): in a world with Paradises, life starts in them.
            var startable = tiles.Where(t => EvolvingBiomes.IsParadise(t.biome)).ToList();
            founderTile = (startable.Count > 0 ? startable : tiles).OrderByDescending(FounderScore).First();
            // Remade from the corner (of more maps) where the founders would do best, keeping its squares and place in the list.
            var remade = MakeTile(founderTile.biome, founderTile.lineage, founderTile.seed, true, founderTile.groundClass);
            remade.squares.AddRange(founderTile.squares);
            tiles[tiles.IndexOf(founderTile)] = remade;
            founderTile = remade;
            // One trial queue for the whole world: each design's trials run once, at one world's pace, however many tiles there are.
            for (int i = 1; i < tiles.Count; i++) tiles[i].Pop.ShareTrials(tiles[0].Pop);
            // The movers arrive on it as they would in a whole world: after as many still bodies, as a group as big. So it starts
            // with room for those bodies (other tiles start at one square, and their bodies come in a few at a time).
            var fs = founderTile.sim.settings;
            while (fs.bodiesPerSquare * founderTile.Squares * 3 / 4 < settings.creatureArrivalMinBodies && founderTile.Squares < MaxSquares * MaxSquares)
            {
                int w2 = founderTile.squaresW, h2 = founderTile.squaresH;
                if (w2 <= h2) w2++; else h2++;

                founderTile.squaresW = w2; founderTile.squaresH = h2;
            }
            founderTile.sim.world.SetTile(founderTile.squaresW * SquareCells, founderTile.squaresH * SquareCells);
            fs.maxCreatures = fs.bodiesPerSquare * founderTile.Squares;
            fs.creatureArrivalMinBodies = Mathf.Min(settings.creatureArrivalMinBodies, fs.maxCreatures * 3 / 4);
            fs.initialCreatures = settings.creatureArrivalMinBodies > 0
                ? Mathf.Max(3, Mathf.CeilToInt(settings.initialCreatures * (float)fs.creatureArrivalMinBodies / settings.creatureArrivalMinBodies))
                : settings.initialCreatures;
            fs.creatureReturnYears = s.creatureReturnYears;
            founderTile.Pop.moversArrive = true;
            founderTile.Pop.PlantRootedFounders("The first");
            foreach (var t in tiles) SetStandsFor(t);   // step 263
        }

        /// <summary>The settings of a tile of a biome: the world's, on a small wrapping piece with room for one square's bodies.</summary>
        SimSettings TileSettings(string biome)
        {
            var ts = JsonUtility.FromJson<SimSettings>(JsonUtility.ToJson(settings));
            ts.regions = null;
            ts.biome = biome;
            ts.worldCells = TileCells;
            ts.chunkCells = SquareCells * MaxSquares;   // (soil chunks: ground outside a small tile stays idle)
            ts.plantFounders = false;
            ts.creatureReturnYears = 0f;   // an empty tile waits for immigrants; only the founders' tile is ever replanted
            // As many bodies on a square as the whole world holds on that much ground (tiles stand for the world, so they hold no more life).
            ts.bodiesPerSquare = Mathf.Max(2, Mathf.RoundToInt(settings.maxCreatures * (float)(SquareCells * SquareCells) / Mathf.Max(1, settings.worldCells * settings.worldCells)));
            ts.maxCreatures = ts.bodiesPerSquare;
            ts.embeddedBiomes = settings.embeddedBiomes;
            ts.creatureArrivalMinBodies = Mathf.Min(settings.creatureArrivalMinBodies, Mathf.Max(1, ts.maxCreatures * 3 / 4));   // a one-square tile holds fewer bodies
            // As many movers arrive for those bodies as a whole world sends for its own (20 onto 150 there): a full group onto a tile's
            // few bodies would eat them all and starve.
            if (settings.creatureArrivalMinBodies > 0 && ts.creatureArrivalMinBodies < settings.creatureArrivalMinBodies)
                ts.initialCreatures = Mathf.Max(3, Mathf.CeilToInt(settings.initialCreatures * (float)ts.creatureArrivalMinBodies / settings.creatureArrivalMinBodies));
            ApplyLevel(ts, biome);   // Phase 23: an evolving biome where it stands now
            return ts;
        }

        /// <summary>The ground of a tile: a map of its biome made from a seed, from inside the biome (not its coast).</summary>
        /// <param name="level">Designer 2026-12-15: a chunk of the ladder: the scale (0: 1 mm, by twos) and variety of the blocks it stands on, and
        /// (-1: the tile's own ground). <paramref name="relief"/> is no longer used (hills follow the ground's size; kept for old callers).</param>
        static WorldMap TileGround(SimSettings ts, string biome, int mapSeed, bool blocks = true, int level = -1, int variety = 0, float relief = 1f)
        {
            var ws = SimWorld.WorldSettingsFor(ts, biome);
            ws.edgeFalloff = 0f;
            ws.blockGround = blocks || level >= 0;
            ws.blockLevel = level; ws.blockVariety = variety;
            // Designer 2026-12-16: hills in proportion to the ground's size: the biome's relief is for its own map; ground of any other
            // size, a tile or a chunk at any scale, has hills that much higher or lower.
            ws.reliefMetres *= ts.worldCells * ts.cellSize / Mathf.Max(1e-9f, ws.reliefSide > 0f ? ws.reliefSide : 128f);
            return WorldGenerator.Generate(ws, mapSeed);
        }

        /// <param name="forFounders">The founders' tile: of more maps, the corner where they would do best (a whole world plants them
        /// in its best spot too), not the most typical one.</param>
        /// <summary>Phase 31 (step 259): how much of each kind of ground a biome has, from a map of it.</summary>
        float[] BiomeShares(string biome, int seed)
        {
            var ts = TileSettings(biome);
            ts.mapOverride = TileGround(ts, biome, seed);
            var sim = EvolutionSim.NewWorld(ts, seed);
            return GroundClasses.Shares(sim.world);
        }

        /// <param name="groundClass">Phase 31: the kind of ground it stands for: of the maps tried, the corner with most of it.</param>
        Tile MakeTile(string biome, int lineage, int seed, bool forFounders = false, int groundClass = -1)
        {
            var ts = TileSettings(biome);
            // The tile is the corner of a map of its biome. Of a few maps, take the one whose corner is most like its biome: mostly
            // ground a body can live on, as warm as the biome's land typically is (a corner on a mountain top would be a far colder
            // sample than the biome it stands for). The founders' tile takes instead the corner where they would do best.
            EvolutionSim best = null; WorldMap bestMap = null; float bestScore = float.NegativeInfinity; int bestSeed = seed;
            int cells = SquareCells * SquareCells;
            for (int k = 0; k < (forFounders ? 12 : 6); k++)
            {
                ts.mapOverride = TileGround(ts, biome, seed + 101 * k);
                var sim = EvolutionSim.NewWorld(ts, seed + 101 * k);
                var w = sim.world;
                var all = new List<float>();
                for (int i = 0; i < w.CellCount; i++) if (!w.blocked[i] && !w.openWater[i]) all.Add(w.temperature[i]);
                all.Sort();
                float typical = all.Count > 0 ? all[all.Count / 2] : 0f;
                int land = 0; float warmth = 0f, found = 0f;
                for (int z = 0; z < SquareCells; z++)
                for (int x = 0; x < SquareCells; x++)
                {
                    int i = z * w.size + x;
                    if (!w.blocked[i] && !w.openWater[i]) { land++; warmth += w.temperature[i]; }
                    if (forFounders) found += sim.FounderCellScore(i);
                }
                float off = land > 0 ? Mathf.Abs(warmth / land - typical) : 99f;
                float score = forFounders ? found / cells : Mathf.Min(land, cells * 3 / 4) / (float)cells - off / 10f;   // past 3 in 4 cells of land, only warmth counts
                float classShare = groundClass >= 0 ? GroundClasses.Shares(w, 0, 0, SquareCells, SquareCells)[groundClass] : 1f;
                if (groundClass >= 0 && !forFounders) score = classShare * 2f - off / 10f;   // Phase 31: its own kind of ground first (the founders' tile: only where they do best)
                if (score > bestScore) { best = sim; bestMap = ts.mapOverride; bestScore = score; bestSeed = seed + 101 * k; }
                if (!forFounders && (groundClass < 0 ? land >= cells * 3 / 4 : classShare >= 0.75f) && off < 1f) break;   // good enough
            }
            ts.mapOverride = bestMap;
            var t = new Tile { biome = biome, lineage = lineage, seed = seed, mapSeed = bestSeed, sim = best, groundClass = groundClass };
            t.Pop.moversArrive = false;
            t.sim.world.KeepGround();
            t.sim.world.SetTile(SquareCells, SquareCells);
            return t;
        }

        float FounderScore(Tile t)
        {
            float sum = 0f; int n = 0;
            var w = t.sim.world;
            for (int z = 0; z < w.activeH; z++)
            for (int x = 0; x < w.activeW; x++) { sum += t.sim.FounderCellScore(z * w.size + x); n++; }
            return n > 0 ? sum / n : 0f;
        }

        /// <summary>Every body on the world's tiles, copies of their chunks' bodies included (what is shown).</summary>
        public IEnumerable<Creature> AllBodies => tiles.Where(t => t.sim != null).SelectMany(t => t.Pop.creatures.Where(c => !c.dead));
        /// <summary>Phase 31: the bodies that live (no copies): the tiles' own and their chunks'.</summary>
        public IEnumerable<Creature> LivingBodies => tiles.Where(t => t.sim != null).SelectMany(t => t.rungs.Prepend(t)).Where(t => t.sim != null).SelectMany(t => t.Pop.creatures.Where(c => !c.dead && !c.Visitor));

        /// <summary>
        /// Runs every tile, one day at a time, with migration and growth between days. Phase 31 (step 260): the biomes take turns of
        /// <see cref="SimSettings.biomeTurnDays"/> each, every turn as long, so they stay in step; bodies going to another biome arrive
        /// at the start of its turn. With one-day turns every biome's day is worked out at once (the biomes don't touch within a day).
        /// </summary>
        public void Advance(float days)
        {
            if (LayerTurns) { AdvanceLayers(days); return; }   // (designer 2026-12-17: one layer at a time)
            float span = Mathf.Max(1f, settings.biomeTurnDays);
            if (span > 1.001f) { AdvanceTurns(days, span); return; }
            while (days > 1e-4f)
            {
                float d = Mathf.Min(1f, days);
                DayOf(tiles, d, false);
                RegrowGrounds();   // (tiles that outgrew their ground: designer 2026-12-11)
                Day += d;
                if (Mathf.FloorToInt(Day / EvolutionSim.DaysPerYear) != Mathf.FloorToInt((Day - d) / EvolutionSim.DaysPerYear)) BiomeYear();
                days -= d;
                Migrate(d, tiles, false);
                ReturnVisitors(tiles, false);
                if (Mathf.FloorToInt(Day) % 30 == 0 && Mathf.FloorToInt(Day - d) % 30 != 0) foreach (var t in tiles.ToList()) MaybeGrow(t);
                foreach (var t in tiles) { t.Pop.RemoveDead(); foreach (var c in t.rungs) c.Pop.RemoveDead(); }
            }
        }


        /// <summary>Designer 2026-12-12: a piece of ground (a tile or a chunk) runs a day in steps as short as its shortest-lived body
        /// needs (at most 1,000 a day), so small fast lives get as many events as long slow ones.</summary>
        void AdvanceAtPace(Tile t, float d)
        {
            bool film = filming && t.rung >= 0 && t.top != null && t.top == watched;   // (designer 2026-12-16: the chunks of the ladder on screen are filmed)
            if (!settings.eventTime && !film) { t.sim.Advance(d); return; }
            float step = settings.eventTime ? t.Pop.ShortestEventDays() : float.MaxValue;
            int k = step >= d || step == float.MaxValue ? 1 : Mathf.Min(1000, Mathf.CeilToInt(d / step));
            if (film) k = Mathf.Max(k, Mathf.CeilToInt(d * Clip.Moments / FilmDays - 1e-3f));   // (designer 2026-12-16: filmed, a frame every 1/30 s of the bodies' own time)
            for (int i = 0; i < k; i++) { t.sim.Advance(d / k); if (film && i >= k - Clip.Moments) FilmStep(t); }
        }
        /// <summary>One day of some tiles (and their rung chunks first: step 258's passes), with their year ends.</summary>
        void DayOf(List<Tile> list, float d, bool ownYears)
        {
            _awake.Clear();
            foreach (var t in list)
            {
                if (t.asleep && t == watched) Wake(t);   // (designer 2026-12-16: a ladder on screen runs)
                if (t.asleep)
                {
                    t.sim.SkipDays(d);
                    foreach (var c in t.rungs) c.sim.SkipDays(d);
                    // A new form would have come up (step 263: at the rate of every copy the tile stands for): it is followed again,
                    // the mutant a real body on it.
                    if (_rng.NextDouble() < t.wakePerDay * (settings.wholePopulationMutants ? t.Pop.standsFor : 1f) * d) { Wake(t); if (t.Pop.SpawnMutant() != null) mutantsWoken++; }
                    continue;
                }
                _awake.Add(t);
            }
            _yearBefore.Clear();
            foreach (var t in _awake) _yearBefore.Add(Mathf.FloorToInt(t.sim.Day / EvolutionSim.DaysPerYear));
            // Designer 2026-12-16: a tile is the top of its ladder, about 1 km (its ground made again after the day if it is smaller).
            if (ToTop) foreach (var t in _awake) if (t.rung < 0 && SideOf(t) < TopSide * 0.999f) ResizeTile(t, TopSide);
            foreach (var t in _awake) EnsureAllScales(t, SideOf(t));   // (designer 2026-12-16: every layer from 1 mm up, bodies or none)
            foreach (var t in _awake) HandDown(t, t.pressureDays);
            _chunks.Clear();
            foreach (var t in _awake) _chunks.AddRange(t.rungs);
            foreach (var r in _chunks) r.turnShare = TurnShare(r);   // (before they run side by side: it reads the whole ladder)
            // Designer 2026-12-16: the layers run one after another, smallest first (a layer's 4 chunks side by side), each then adding
            // today's picture to its clip, so the layer above runs on what the layer below just did and is drawn from its pictures.
            if (_chunks.Count > 0)
            {
                var layers = _chunks.GroupBy(r => BlockLevelOf(SideOf(r))).OrderBy(g => g.Key).Select(g => g.ToList()).ToList();
                for (int li = 0; li < layers.Count; li++)
                {
                    var ran = layers[li].Select(r => BeforeChunkWorldDay(r, d)).ToList();
                    RunAll(ran.Where(x => x.r != null).Select(x => x.r).ToList(), r => AdvanceAtPace(r, ran.First(x => x.r == r).d), d, li == layers.Count - 1);
                    foreach (var x in ran) if (x.r != null) AfterChunkWorldDay(x.r, x.world, x.d, x.soil, x.m0);
                    foreach (var r in layers[li]) RecordClip(r);
                }
            }
            foreach (var t in _awake) { MaybeRelay(t); HandUp(t, d); }
            RunAll(_awake, t => AdvanceAtPace(t, d), d);
            for (int i = 0; i < _awake.Count; i++)
            {
                var t = _awake[i];
                t.pressureDays += d;
                CrowdDown(t);   // (a species past 20 on a piece moves down a scale at once)
                t.Pop.ladderBodies = StoodForBodies(t);   // (designer 2026-12-16: the bodies the ladder stands for, so the movers come once life has spread)
                if (Mathf.FloorToInt(t.sim.Day / EvolutionSim.DaysPerYear) == _yearBefore[i])
                {
                    // A crowd checks its ladder at once (designer 2026-12-12): its bodies doubled since the last check.
                    if (settings.scaleLadder && t.checkedBodies > 0 && LadderBodies(t) >= 2 * t.checkedBodies)
                    {
                        t.Pop.MeasureRooms();
                        foreach (var r in t.rungs) r.Pop.MeasureRooms();
                        UpdateLadder(t);
                        crowdChecks++;
                    }
                    continue;
                }
                YearEnd(t);
                UpdateLadder(t);
                ClimbStable(t);   // (designer 2026-12-16: under 20 on a layer for 20 years: up a layer)
                if (ownYears && (i == 0 || _awake[i - 1].biome != t.biome)) BiomeYear(t.biome);
            }
        }

        readonly List<int> _yearBefore = new List<int>();

        /// <summary>Living bodies of a tile and its chunks.</summary>
        static int LadderBodies(Tile t) => t.Pop.Bodies + t.rungs.Sum(BodiesOf);
        /// <summary>A piece's living bodies, loaded or kept as seeds.</summary>
        static int BodiesOf(Tile r) => r.sim != null ? r.Pop.Bodies : r.held?.bodies ?? 0;
        /// <summary>The bodies a tile's ladder stands for: its own, and each chunk's times the copies of it its ground holds.</summary>
        static int StoodForBodies(Tile t) => t.Pop.Bodies + Mathf.RoundToInt(Mathf.Min(1e9f, t.rungs.Sum(r => BodiesOf(r) * Mathf.Max(1f, r.sim != null ? r.Pop.standsFor : r.heldStandsFor))));
        /// <summary>Ladders checked early because their bodies doubled.</summary>
        public int crowdChecks;
        readonly List<Tile> _chunks = new List<Tile>();
        /// <summary>Sleeping tiles woken by a mutant (step 263).</summary>
        public int mutantsWoken;

        // ---- Step 260: turns of more than a day ----
        float _owed, _turnDone, _roundStart;
        int _turnIndex;
        /// <summary>Bodies on their way to a biome whose turn has not come: young copies and visitors, with the tile they come from.</summary>
        readonly List<(Tile to, Creature body, Tile from, bool visit)> _onTheWay = new List<(Tile, Creature, Tile, bool)>();
        public int heldAsText, turnsRun;

        List<string> TurnOrder() => tiles.Select(t => t.biome).Distinct().OrderBy(b => b).ToList();

        void AdvanceTurns(float days, float span)
        {
            _owed += days;
            var order = TurnOrder();
            int B = order.Count;
            while (_owed > 1e-5f)
            {
                string biome = order[_turnIndex % B];
                var list = tiles.Where(t => t.biome == biome).ToList();
                if (_turnDone <= 0f) StartTurn(biome, list);
                float d = Mathf.Min(1f, Mathf.Min(span - _turnDone, _owed * B));
                if (d <= 1e-5f) break;
                DayOf(list, d, true);
                RegrowGrounds();   // (tiles that outgrew their ground: designer 2026-12-11)
                Migrate(d, list, true);
                ReturnVisitors(list, true);
                foreach (var t in list) { t.Pop.RemoveDead(); foreach (var c in t.rungs) c.Pop.RemoveDead(); }
                float before = _turnDone;
                _turnDone += d; _owed -= d / B;
                if (Mathf.FloorToInt(_turnDone) / 30 != Mathf.FloorToInt(before) / 30) foreach (var t in list.ToList()) MaybeGrow(t);
                if (_turnDone >= span - 1e-4f)
                {
                    EndTurn(biome, list);
                    _turnDone = 0f; _turnIndex++; turnsRun++;
                    if (_turnIndex % B == 0) _roundStart += span;
                }
                Day = _roundStart + ((_turnIndex % B) * span + _turnDone) / B;
            }
        }

        /// <summary>A biome's turn starts: kept as text, it is made again; the bodies on their way to it arrive.</summary>
        void StartTurn(string biome, List<Tile> list)
        {
            foreach (var t in list) Unhold(t);
            for (int i = 0; i < _onTheWay.Count; i++)
            {
                var w = _onTheWay[i];
                if (w.to.biome != biome) continue;
                _onTheWay.RemoveAt(i--);
                if (w.visit)
                {
                    var there = w.to.Pop.Visit(w.body, true);
                    if (there == null) continue;
                    if (w.to.asleep) Wake(w.to);
                    if (w.from != null) _visits.Add(new Visit { body = there, at = w.to, home = w.from, until = w.to.sim.Day + settings.tileVisitDays });
                }
                else if (w.to.Pop.ImmigrateOrWait(w.body, true)) { immigrants++; if (w.to.asleep) Wake(w.to); }
            }
        }

        /// <summary>A biome's turn ends: with <see cref="SimSettings.biomesAsText"/> its tiles (bodies and chunks) are kept as text until its next turn.</summary>
        void EndTurn(string biome, List<Tile> list)
        {
            if (!settings.biomesAsText) return;
            foreach (var t in list) Hold(t);
        }

        void Hold(Tile t)
        {
            if (t.heldText != null || t == tiles[0]) return;   // (the first tile holds the shared trial queue)
            SpeciesTypes(t.biome);   // (its species are remembered for the world's diversity while it waits)
            t.heldText = JsonUtility.ToJson(SaveTile(t));
            t.sim = null;
            t.rungs.Clear();
            heldAsText++;
        }

        void Unhold(Tile t)
        {
            if (t.heldText == null) return;
            var n = LoadTile(JsonUtility.FromJson<TileSave>(t.heldText), tiles[0] != t ? tiles[0].Pop : null);
            t.heldText = null;
            t.sim = n.sim;
            t.rungs = n.rungs;
            foreach (var c in t.rungs) { c.top = t; c.Pop.ShareTrials(tiles[0].Pop); }
            t.Pop.ShareTrials(tiles[0].Pop);
            t.lastCopyDay = -999f;
            SetStandsFor(t);
        }

        readonly List<Tile> _awake = new List<Tile>();
        readonly List<Tile> _rest = new List<Tile>();

        /// <summary>
        /// One day's work for some tiles (or chunks). Step 207f: with <see cref="SimSettings.tilesParallel"/> they run at once, one per
        /// processor core (each has its own bodies, ground and random numbers, so the order doesn't change what happens); their
        /// shared trials (physics, main thread only) run after the day.
        /// </summary>
        void RunAll(List<Tile> list, System.Action<Tile> work, float d, bool pumpAfter = true)
        {
            if (!settings.tilesParallel || list.Count < 2 || Day < 1f)   // the first day alone: shared look-up tables fill once
            {
                foreach (var t in list) work(t);
                return;
            }
            SimThread.MarkMain();
            var owner = tiles[0].Pop;
            bool pumps = owner.pumpTrials;
            owner.pumpTrials = false;
            // The biggest runs here (the main thread, where Unity's compiled jobs run), the others on other cores meanwhile.
            var sorted = list.OrderByDescending(t => t.sim.world.activeW * t.sim.world.activeH).ToList();
            var big = sorted[0];
            sorted.RemoveAt(0);
            var others = System.Threading.Tasks.Task.Run(() => System.Threading.Tasks.Parallel.ForEach(sorted, work));
            try { work(big); }
            finally { others.Wait(); owner.pumpTrials = pumps; }
            if (pumps && pumpAfter) owner.PumpTrials(d);
        }

        /// <summary>
        /// Step 206: each day any tile may get a young copy of a body from any other tile, at a quarter of the rate that body's share
        /// there gives (the tiles of a biome's kinds of ground trade bodies as any two tiles do); and a moving body may visit another tile for a few days.
        /// </summary>
        /// <param name="list">The tiles whose bodies go out now (all of them, or the biome whose turn it is).</param>
        /// <param name="queue">Bodies going to a tile not in the list wait for its biome's turn (step 260).</param>
        void Migrate(float days, List<Tile> list, bool queue)
        {
            var s = settings;
            foreach (var from in list)
            {
                if (from.sim == null) continue;
                var bodies = from.Pop.creatures;
                int n = bodies.Count(c => !c.dead);
                if (n == 0) continue;
                foreach (var to in tiles)
                {
                    if (to == from) continue;
                    float rate = n * s.tileImmigrationPerBodyPerDay * 0.25f * days * (to.biome == from.biome && !s.tilesByGround ? 0.1f : 1f);   // (Phase 31: another kind of ground in its own biome is as near as another biome)
                    int arrivals = Poisson(rate);
                    for (int a = 0; a < arrivals; a++)
                    {
                        var src = bodies[_rng.Next(bodies.Count)];
                        if (src.dead) continue;
                        if (queue && !list.Contains(to)) { _onTheWay.Add((to, src, from, false)); continue; }
                        if (to.asleep && to.Pop.HasLiving(src.form)) continue;   // a sleeping tile that has this form already: nothing new
                        if (to.Pop.ImmigrateOrWait(src)) { immigrants++; if (to.asleep) Wake(to); }
                    }
                }
                if (tiles.Count < 2 || s.tileVisitPerDay <= 0f) continue;
                for (int i = 0; i < bodies.Count; i++)
                {
                    var c = bodies[i];
                    if (c.dead || c.Visitor || c.form.rooted || _rng.NextDouble() >= s.tileVisitPerDay * days || _visits.Any(v => v.body == c)) continue;
                    var to = tiles[_rng.Next(tiles.Count)];
                    if (to == from) continue;
                    if (queue && !list.Contains(to))
                    {
                        from.Pop.Leave(c);
                        _onTheWay.Add((to, c, from, true));
                        visits++;
                        continue;
                    }
                    var there = to.Pop.Visit(c);
                    if (there == null) continue;
                    if (to.asleep) Wake(to);
                    from.Pop.Leave(c);
                    _visits.Add(new Visit { body = there, at = to, home = from, until = to.sim.Day + s.tileVisitDays });
                    visits++;
                }
            }
        }

        void ReturnVisitors(List<Tile> list, bool queue)
        {
            for (int i = _visits.Count - 1; i >= 0; i--)
            {
                var v = _visits[i];
                if (v.body.dead) { _visits.RemoveAt(i); continue; }
                if (!list.Contains(v.at) || v.at.sim == null || v.at.sim.Day < v.until) continue;
                if (queue && !list.Contains(v.home)) { v.at.Pop.Leave(v.body); _onTheWay.Add((v.home, v.body, null, true)); }
                else if (v.home.Pop.Visit(v.body) != null) { v.at.Pop.Leave(v.body); if (v.home.asleep) Wake(v.home); }
                _visits.RemoveAt(i);
            }
        }

        /// <summary>
        /// Step 204: a tile whose life ran short of room (births lost to a full tile) or of food (many starved) over the last month gets
        /// another strip of squares on its narrower side.
        /// </summary>
        void MaybeGrow(Tile t)
        {
            if (t.asleep || settings.scaleLadder) return;   // (with the ladder, each tile is sized by its scales: designer 2026-12-11)
            var p = t.Pop;
            // Only bodies that move ask for more room (designer: "when a creature needs more room or food"); still bodies filling
            // their tile is the tile working, not a reason to grow it.
            int lost = p.moverBirthsLost - t.lastLost, starved = p.moverStarved - t.lastStarved;
            t.lastLost = p.moverBirthsLost; t.lastStarved = p.moverStarved;
            int movers = p.creatures.Count(c => !c.dead && !c.form.rooted);
            // (counted even when none are left: movers that all starved since the last look are the clearest sign of all)
            bool crowded = lost > Mathf.Max(1, movers / 4);
            bool hungry = starved > Mathf.Max(1, movers / 4);
            if (!crowded && !hungry) return;
            // Designer 2026-12-11: no largest tile, and no limit from the painted world (it is only for display: each biome is
            // simulated apart, at the size its life needs). A tile that has filled its ground gets ground twice as big.
            int most = t.sim.world.size / SquareCells;
            if (Mathf.Min(t.squaresW, t.squaresH) >= most)
            {
                int i = tiles.IndexOf(t);
                if (i < 0) return;
                t = RemakeTile(i, t.sim.world.size * 2);
                MeasureNow();
                groundsGrown++;
                most = t.sim.world.size / SquareCells;
            }
            if (t.squaresW <= t.squaresH && t.squaresW < most) t.squaresW++;
            else if (t.squaresH < most) t.squaresH++;
            else return;
            t.sim.world.SetTile(t.squaresW * SquareCells, t.squaresH * SquareCells);
            t.sim.settings.maxCreatures = t.sim.settings.bodiesPerSquare * t.Squares;
            grown++;
            SetStandsFor(t);
        }

        /// <summary>Tiles whose ground was made again, bigger (designer 2026-12-11).</summary>
        public int groundsGrown;

        /// <summary>
        /// Step 207g: at the end of each year an awake tile notes its bodies and new forms. Steady for <see cref="SimSettings.tileStableYears"/>
        /// years (its count moved by at most a tenth, or 2), it goes to sleep: nothing in it is simulated and its calendar skips ahead,
        /// but its bodies still go out as immigrants. It wakes when a body comes in, or at random at the rate it was making new forms
        /// (at least once in 5 years), since a new form is what would change it.
        /// </summary>
        void YearEnd(Tile t)
        {
            var p = t.Pop;
            t.yearCounts.Add(p.creatures.Count(c => !c.dead));
            t.yearForms.Add(p.FormsMade - t.formsSeen);
            t.formsSeen = p.FormsMade;
            int keep = Mathf.Max(2, settings.tileStableYears);
            while (t.yearCounts.Count > keep) { t.yearCounts.RemoveAt(0); t.yearForms.RemoveAt(0); }
            if (!settings.tileFastForward || t.yearCounts.Count < keep || t == watched) return;   // (the watched ladder stays awake)
            if (p.moversArrive && !p.arrived) return;   // the movers are still to come here
            int lo = t.yearCounts.Min(), hi = t.yearCounts.Max();
            if (hi - lo > Mathf.Max(2f, 0.1f * (float)t.yearCounts.Average())) return;
            t.asleep = true;
            t.wakePerDay = Mathf.Max(0.2f, (float)t.yearForms.Average()) / EvolutionSim.DaysPerYear;
            slept++;
        }

        void Wake(Tile t)
        {
            t.asleep = false;
            t.yearCounts.Clear(); t.yearForms.Clear();
            t.formsSeen = t.Pop.FormsMade;
            woken++;
        }

        /// <summary>Tiles asleep right now.</summary>
        public int Asleep => tiles.Count(t => t.asleep);

        /// <summary>Designer 2026-12-16: the tile whose ladder is on screen. It never sleeps (its rungs keep running while they are watched).</summary>
        public Tile watched;

        int Poisson(float mean)
        {
            if (mean <= 0f) return 0;
            int k = 0; double l = System.Math.Exp(-mean), p = _rng.NextDouble();
            while (p > l && k < 50) { k++; p *= _rng.NextDouble(); }
            return k;
        }
    }
}
