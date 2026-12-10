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
    /// biome covering many squares has 2–4 tiles (lineages) that evolve apart. Bodies reach other biomes as immigrants (young copies,
    /// at a quarter of the share they make up at home) and visitors (the body itself, for a few days). The world on screen shows
    /// each painted square with the bodies of its biome's tile.
    /// </summary>
    public partial class TiledWorld
    {
        public const int SquareCells = 8, MaxSquares = 4;

        public class Tile
        {
            public string biome;
            public int lineage, seed, mapSeed;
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
            public CreaturePopulation Pop => sim.creatures;
            public int Squares => squaresW * squaresH;
            public string Name => lineage > 0 ? $"{(biome == "" ? "Default" : biome)} {lineage + 1}" : (biome == "" ? "Default" : biome);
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
            // The squares of each biome, and how many lineages (tiles) it gets: one per 4 squares, 1 to 4.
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
                int lineages = Mathf.Clamp(kv.Value.Count / 4, 1, 4);
                var made = new List<Tile>();
                for (int li = 0; li < lineages; li++) made.Add(MakeTile(kv.Key, li, unchecked(seed * 31 + 7919 * ++k)));
                for (int q = 0; q < kv.Value.Count; q++) made[q % lineages].squares.Add(kv.Value[q]);
                tiles.AddRange(made);
            }
            // Life starts where it can best live: the founders go to the tile whose ground suits them best.
            // Phase 23 (step 213): in a world with Paradises, life starts in them.
            var startable = tiles.Where(t => EvolvingBiomes.IsParadise(t.biome)).ToList();
            founderTile = (startable.Count > 0 ? startable : tiles).OrderByDescending(FounderScore).First();
            // Remade from the corner (of more maps) where the founders would do best, keeping its squares and place in the list.
            var remade = MakeTile(founderTile.biome, founderTile.lineage, founderTile.seed, true);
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
                if (tiles.Sum(o => o.Squares) - founderTile.Squares + w2 * h2 > SquareBudget) break;   // within the whole world's ground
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
        }

        /// <summary>The settings of a tile of a biome: the world's, on a small wrapping piece with room for one square's bodies.</summary>
        SimSettings TileSettings(string biome)
        {
            var ts = JsonUtility.FromJson<SimSettings>(JsonUtility.ToJson(settings));
            ts.regions = null;
            ts.biome = biome;
            ts.worldCells = SquareCells * MaxSquares;
            ts.chunkCells = ts.worldCells;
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
        static WorldMap TileGround(SimSettings ts, string biome, int mapSeed)
        {
            var ws = SimWorld.WorldSettingsFor(ts, biome);
            ws.edgeFalloff = 0f;
            return WorldGenerator.Generate(ws, mapSeed);
        }

        /// <param name="forFounders">The founders' tile: of more maps, the corner where they would do best (a whole world plants them
        /// in its best spot too), not the most typical one.</param>
        Tile MakeTile(string biome, int lineage, int seed, bool forFounders = false)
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
                if (score > bestScore) { best = sim; bestMap = ts.mapOverride; bestScore = score; bestSeed = seed + 101 * k; }
                if (!forFounders && land >= cells * 3 / 4 && off < 1f) break;   // good enough
            }
            ts.mapOverride = bestMap;
            var t = new Tile { biome = biome, lineage = lineage, seed = seed, mapSeed = bestSeed, sim = best };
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

        public IEnumerable<Creature> AllBodies => tiles.SelectMany(t => t.Pop.creatures.Where(c => !c.dead));

        /// <summary>Runs every tile, one day at a time, with migration and growth between days.</summary>
        public void Advance(float days)
        {
            while (days > 1e-4f)
            {
                float d = Mathf.Min(1f, days);
                _awake.Clear();
                foreach (var t in tiles)
                {
                    if (t.asleep)
                    {
                        t.sim.SkipDays(d);
                        if (_rng.NextDouble() < t.wakePerDay * d) Wake(t);   // a new form would have come up: it is followed again
                        continue;
                    }
                    _awake.Add(t);
                }
                RunDay(d);
                Day += d;
                if (Mathf.FloorToInt(Day / EvolutionSim.DaysPerYear) != Mathf.FloorToInt((Day - d) / EvolutionSim.DaysPerYear))
                { foreach (var t in tiles) if (!t.asleep) YearEnd(t); BiomeYear(); }
                days -= d;
                Migrate(d);
                ReturnVisitors();
                if (Mathf.FloorToInt(Day) % 30 == 0 && Mathf.FloorToInt(Day - d) % 30 != 0) foreach (var t in tiles) MaybeGrow(t);
                foreach (var t in tiles) t.Pop.RemoveDead();
            }
        }

        readonly List<Tile> _awake = new List<Tile>();
        readonly List<Tile> _rest = new List<Tile>();

        /// <summary>
        /// One day of every awake tile. Step 207f: with <see cref="SimSettings.tilesParallel"/> the tiles run at once, one per
        /// processor core (each has its own bodies, ground and random numbers, so the order doesn't change what happens); their
        /// shared trials (physics, main thread only) run after the day.
        /// </summary>
        void RunDay(float d)
        {
            if (!settings.tilesParallel || _awake.Count < 2 || Day < 1f)   // the first day alone: shared look-up tables fill once
            {
                foreach (var t in _awake) t.sim.Advance(d);
                return;
            }
            SimThread.MarkMain();
            var owner = tiles[0].Pop;
            bool pumps = owner.pumpTrials;
            owner.pumpTrials = false;
            // The biggest tile runs here (the main thread, where Unity's compiled jobs run), the others on other cores meanwhile.
            _awake.Sort((a, b) => b.Squares.CompareTo(a.Squares));
            var big = _awake[0];
            _rest.Clear(); for (int i = 1; i < _awake.Count; i++) _rest.Add(_awake[i]);
            var others = System.Threading.Tasks.Task.Run(() => System.Threading.Tasks.Parallel.ForEach(_rest, t => t.sim.Advance(d)));
            try { big.sim.Advance(d); }
            finally { others.Wait(); owner.pumpTrials = pumps; }
            if (pumps) owner.PumpTrials(d);
        }

        /// <summary>
        /// Step 206: each day any tile may get a young copy of a body from any other tile, at a quarter of the rate that body's share
        /// there gives (lineages of the same biome trade bodies far more rarely); and a moving body may visit another tile for a few days.
        /// </summary>
        void Migrate(float days)
        {
            var s = settings;
            foreach (var from in tiles)
            {
                var bodies = from.Pop.creatures;
                int n = bodies.Count(c => !c.dead);
                if (n == 0) continue;
                foreach (var to in tiles)
                {
                    if (to == from) continue;
                    float rate = n * s.tileImmigrationPerBodyPerDay * 0.25f * days * (to.biome == from.biome ? 0.1f : 1f);
                    int arrivals = Poisson(rate);
                    for (int a = 0; a < arrivals; a++)
                    {
                        var src = bodies[_rng.Next(bodies.Count)];
                        if (src.dead) continue;
                        if (to.asleep && to.Pop.HasLiving(src.form)) continue;   // a sleeping tile that has this form already: nothing new
                        if (to.Pop.ImmigrateOrWait(src)) { immigrants++; if (to.asleep) Wake(to); }
                    }
                }
                if (tiles.Count < 2 || s.tileVisitPerDay <= 0f) continue;
                for (int i = 0; i < bodies.Count; i++)
                {
                    var c = bodies[i];
                    if (c.dead || c.form.rooted || _rng.NextDouble() >= s.tileVisitPerDay * days || _visits.Any(v => v.body == c)) continue;
                    var to = tiles[_rng.Next(tiles.Count)];
                    if (to == from) continue;
                    var there = to.Pop.Visit(c);
                    if (there == null) continue;
                    if (to.asleep) Wake(to);
                    from.Pop.Leave(c);
                    _visits.Add(new Visit { body = there, at = to, home = from, until = Day + s.tileVisitDays });
                    visits++;
                }
            }
        }

        void ReturnVisitors()
        {
            for (int i = _visits.Count - 1; i >= 0; i--)
            {
                var v = _visits[i];
                if (v.body.dead) { _visits.RemoveAt(i); continue; }
                if (Day < v.until) continue;
                if (v.home.Pop.Visit(v.body) != null) { v.at.Pop.Leave(v.body); if (v.home.asleep) Wake(v.home); }
                _visits.RemoveAt(i);
            }
        }

        /// <summary>
        /// Step 204: a tile whose life ran short of room (births lost to a full tile) or of food (many starved) over the last month gets
        /// another strip of squares on its narrower side.
        /// </summary>
        /// <summary>How many tile squares (8 × 8 cells) the whole world's ground would fill.</summary>
        int SquareBudget => Mathf.Max(tiles.Count, settings.worldCells * settings.worldCells / (SquareCells * SquareCells));

        void MaybeGrow(Tile t)
        {
            if (t.asleep) return;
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
            // Up to the largest tile (a biome painted on one square can still need more room than one square holds), while all the
            // tiles together cover no more ground than the whole world: tiles never hold more life than the world would.
            int used = tiles.Sum(o => o.Squares);
            if (used >= SquareBudget) return;
            int room = MaxSquares * MaxSquares;
            if (t.squaresW <= t.squaresH && t.squaresW < MaxSquares && (t.squaresW + 1) * t.squaresH <= room && used + t.squaresH <= SquareBudget) t.squaresW++;
            else if (t.squaresH < MaxSquares && t.squaresW * (t.squaresH + 1) <= room && used + t.squaresW <= SquareBudget) t.squaresH++;
            else return;
            t.sim.world.SetTile(t.squaresW * SquareCells, t.squaresH * SquareCells);
            t.sim.settings.maxCreatures = t.sim.settings.bodiesPerSquare * t.Squares;
            grown++;
        }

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
            if (!settings.tileFastForward || t.yearCounts.Count < keep) return;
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

        int Poisson(float mean)
        {
            if (mean <= 0f) return 0;
            int k = 0; double l = System.Math.Exp(-mean), p = _rng.NextDouble();
            while (p > l && k < 50) { k++; p *= _rng.NextDouble(); }
            return k;
        }
    }
}
