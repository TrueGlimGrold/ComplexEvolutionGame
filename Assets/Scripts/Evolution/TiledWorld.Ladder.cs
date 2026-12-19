using System.Collections.Generic;
using System.Linq;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Phase 31, the ladder of saved chunks on each kind of ground's tile.
    /// - Step 255: every year each species' room is measured (<see cref="CreaturePopulation.MeasureRooms"/>) and the species of a
    ///   tile and its chunks are put on rungs. The biggest rung (and the top one, of species that never had 20 bodies) lives on the
    ///   tile itself; each smaller rung gets a chunk of its own, as big as its species need.
    /// - Step 256: a chunk's bodies are kept as monthly frames through the year (what they are at each time of year, to show and to
    ///   copy), with how fast they grow back once bitten. In the tile above they stand as copies laid over its whole ground, so the
    ///   chunk is copied everywhere its kind of ground is.
    /// - Step 257: the tile's bodies graze, trample and kill those copies; the kg bitten and the copies killed are handed down.
    /// - Step 258: passes: each day the chunks run first, smallest first, with what the bodies above did to their copies (as an
    ///   average over the chunk), then the tiles, with their copies laid again from the chunks' newest frame each month.
    /// - Step 263: a chunk stands for every copy of it, so its births roll mutants at the whole population's rate.
    /// </summary>
    public partial class TiledWorld
    {
        /// <summary>How often a tile's copies are laid again from its chunks (days).</summary>
        public const float CopyRelayDays = 30f;
        /// <summary>How fast a copy grows back when its chunk has shown no regrowth yet (of full size a day).</summary>
        public const float DefaultRegrow = 0.02f;

        /// <summary>What a lower rung's chunk keeps (step 256).</summary>
        public class SavedChunk
        {
            /// <summary>A body in a frame. Designer 2026-12-15: a body bunched round a stand-in keeps which form of the bigger scale it was by
            /// (<see cref="nearForm"/>, null if none) and where from that body's base, so it can be shown round a real one up the ladder.</summary>
            public struct Entry { public Creature body; public Vector2 pos; public float growth, heading; public CreatureForm nearForm; public Vector2 nearOffset; }
            /// <summary>Its bodies at the start of each month of the year (null: not seen yet).</summary>
            public readonly List<Entry>[] frames = new List<Entry>[12];
            public int lastFrame = -1;
            /// <summary>How fast each form's bodies grow back (of full size a day), measured between frames.</summary>
            public readonly Dictionary<CreatureForm, float> regrow = new Dictionary<CreatureForm, float>();
            /// <summary>Step 257: what the bodies above did to its copies, per form: kg bitten and bodies killed per m² a day.</summary>
            public readonly Dictionary<CreatureForm, float> kgPerM2Day = new Dictionary<CreatureForm, float>(), killsPerM2Day = new Dictionary<CreatureForm, float>();
            public float bittenKg, killed;   // handed down so far (for the tests and the log)
            /// <summary>Designer 2026-12-14, handed UP: per m² a day, the soil nutrients its rooted bodies take (by ground element), the
            /// kg its bodies bite off living bodies; and how much of the ground its light-catching bodies cover, and how tall they stand.</summary>
            public float[] upSoil;
            public float upBite, upCover, upHeight, lastBitten;
            public List<Entry> Newest => lastFrame >= 0 ? frames[lastFrame] : null;
            /// <summary>Designer 2026-12-15, for showing a chunk up the ladder: where a frame's body is drawn among the bigger scale's real
            /// bodies: round one of the form it was bunched by (the same one each frame, by its id), else at <paramref name="elsewhere"/>.</summary>
            public static Vector2 ShownAt(Entry e, IList<Creature> above, Vector2 elsewhere)
            {
                if (e.nearForm == null || above == null) return elsewhere;
                int n = 0;
                foreach (var c in above) if (!c.dead && c.form == e.nearForm) n++;
                if (n == 0) return elsewhere;
                int k = (e.body != null ? e.body.id : 0) % n, i = 0;
                foreach (var c in above) if (!c.dead && c.form == e.nearForm && i++ == k) return c.pos + e.nearOffset;
                return elsewhere;
            }
        }

        /// <summary>Rung chunks made, and bodies moved between rungs, so far.</summary>
        public int chunksMade, rungMoves;

        IEnumerable<Tile> RungChunks => tiles.SelectMany(t => t.rungs);

        /// <summary>The cell size of a rung's ground (m): 1 m, kept between a hundredth and a tenth of its side (finer under 10 m, coarser over 100 m).</summary>
        float CellFor(float side) => Mathf.Clamp(settings.cellSize, side / 100f, side / 10f);

        /// <summary>The side of a piece of ground (m).</summary>
        static float SideOf(Tile t) { if (t.sim == null) return t.heldSide; var w = t.sim.world; return w.activeW * w.cellSize; }   // (a layer kept as seeds: its side when kept)

        /// <summary>Designer 2026-12-16: the top of every ladder: 1 mm doubled 20 times (1048.6 m). Bodies start small, low on it; the top gives room to grow and shows the bigger world.</summary>
        public const int TopLevel = 20;
        /// <summary>The evolution scene's ladders go up to the top (the world scene, which never writes saves, paints biomes on small squares: its tiles are as big as their species need).</summary>
        bool ToTop => settings.scaleLadder && settings.keepBiomeLevels;
        public static float TopSide => CreaturePopulation.SmallestSide * Mathf.Pow(CreaturePopulation.ScaleStep, TopLevel);

        /// <summary>Designer 2026-12-15: the chunks each scale below the top has, run side by side (the top has one: the tile).</summary>
        public const int Varieties = Evolution.World.BlockBiome.Varieties;

        /// <summary>The blocks' scale a side stands for (0: 1 mm, by twos).</summary>
        public static int BlockLevelOf(float side) => Mathf.Max(0, Mathf.RoundToInt(Mathf.Log(side / CreaturePopulation.SmallestSide, CreaturePopulation.ScaleStep)));

        /// <summary>The chunks of one scale of a ladder, by variety.</summary>
        public static List<Tile> ScaleChunks(Tile top, float side) { int k = BlockLevelOf(side); return top.rungs.Where(x => BlockLevelOf(SideOf(x)) == k).OrderBy(x => x.variety).ToList(); }   // (by its scale: a chunk's side is a whole number of cells)

        /// <summary>The scales of a ladder, smallest first: each its chunks by variety (the last: the tile alone).</summary>
        public static List<List<Tile>> Scales(Tile top)
        {
            var l = top.rungs.GroupBy(x => BlockLevelOf(SideOf(x))).OrderBy(g => g.Key).Select(g => g.OrderBy(x => x.variety).ToList()).ToList();
            l.Add(new List<Tile> { top });
            return l;
        }

        /// <summary>A scale's 4 chunks, made where missing.</summary>
        List<Tile> EnsureScale(Tile top, float side)
        {
            var l = ScaleChunks(top, side);
            for (int v = 0; v < Varieties; v++)
                if (!l.Any(x => x.variety == v)) { var c = MakeChunk(top, side, v); top.rungs.Add(c); l.Add(c); }
            return l.OrderBy(x => x.variety).ToList();
        }

        /// <summary>
        /// Designer 2026-12-16: every layer of a ladder, from 1 mm up to the last one smaller than its tile, has its 4 chunks, whether
        /// bodies live on it or not (to be seen; a chunk with nothing on it only keeps time until bodies come). True if any were made.
        /// </summary>
        bool EnsureAllScales(Tile top, float tileSide)
        {
            if (top.rung >= 0 || !settings.scaleLadder || tileSide <= 0f) return false;
            int tileLevel = BlockLevelOf(tileSide), made = 0;
            for (int k = 0; k < tileLevel; k++)
            {
                float side = CreaturePopulation.SmallestSide * Mathf.Pow(CreaturePopulation.ScaleStep, k);
                var have = top.rungs.Where(x => BlockLevelOf(SideOf(x)) == k).Select(x => x.variety).ToList();
                for (int v = 0; v < Varieties; v++)
                    if (!have.Contains(v)) { top.rungs.Add(MakeChunk(top, side, v)); made++; }
            }
            if (made == 0) return false;
            SortRungs(top);
            SetStandsFor(top);
            return true;
        }

        /// <summary>A chunk with nothing of its own on it: no living body, none waiting to be born, no seed lying dormant.</summary>
        static bool Bare(Tile r)
        {
            var p = r.Pop;
            if (p.waiting.Count > 0 || p.dormantSeeds.Count > 0) return false;
            foreach (var c in p.creatures) if (!c.dead && !c.Visitor) return false;
            return true;
        }

        /// <summary>A ladder's chunks, smallest scale first, by variety; each knows its place.</summary>
        static void SortRungs(Tile top)
        {
            top.rungs.Sort((a, b) => { int c = BlockLevelOf(SideOf(a)).CompareTo(BlockLevelOf(SideOf(b))); return c != 0 ? c : a.variety.CompareTo(b.variety); });
            for (int i = 0; i < top.rungs.Count; i++) top.rungs[i].rung = i;
        }

        /// <summary>How many chunks share a piece's scale (1: the tile).</summary>
        static int SharersOf(Tile p) { if (p.rung < 0 || p.top == null) return 1; int k = BlockLevelOf(SideOf(p)); return Mathf.Max(1, p.top.rungs.Count(x => BlockLevelOf(SideOf(x)) == k)); }

        /// <summary>The ground a piece's scale stands for together (its chunks side by side).</summary>
        float GroundOf(Tile p) => ActiveArea(p) * SharersOf(p);

        /// <summary>Designer 2026-12-11: a chunk of one scale of the ladder: a square of its biome exactly that size (finer cells under 10 m).
        /// Designer 2026-12-15: one of its scale's 4 varieties, standing on that variety of the blocks at its scale (a 1 mm chunk on one
        /// block of its own hardness and nutrient; a 2 mm one on the 2 × 2 of 1 mm blocks it was laid out from, and so on up).</summary>
        Tile MakeChunk(Tile top, float side, int variety = 0)
        {
            var ts = TileSettings(top.biome);
            ts.cellSize = CellFor(side);
            int cells = Mathf.Max(1, Mathf.RoundToInt(side / ts.cellSize));
            ts.worldCells = Mathf.Max(SquareCells, cells);
            ts.chunkCells = ts.worldCells;
            int level = BlockLevelOf(side);
            var tw = top.sim.world;
            float relief = Mathf.Clamp01(side / Mathf.Max(1e-6f, tw.size * tw.cellSize));   // (hills as big for their ground as the tile's for its)
            ts.mapOverride = TileGround(ts, top.biome, top.mapSeed, true, level, variety, relief);
            var sim = EvolutionSim.NewWorld(ts, top.seed ^ (0x5eed + 977 * Mathf.RoundToInt(Mathf.Log10(side) * 3f + 30f) + 7919 * variety), tiles[0].Pop);   // (the world's trials from the start: its founders' cards are already measured)
            var t = new Tile { biome = top.biome, lineage = top.lineage, seed = top.seed, mapSeed = top.mapSeed, sim = sim, groundClass = top.groundClass,
                               rung = top.rungs.Count, top = top, saved = new SavedChunk(), variety = variety, blockLevel = level, relief = relief };
            t.Pop.moversArrive = false;
            t.sim.world.KeepGround();
            t.sim.SkipDays(top.sim.Day - t.sim.Day);   // the same time of year as its tile
            t.Pop.ShareTrials(tiles[0].Pop);
            SizeChunk(t, cells);
            chunksMade++;
            return t;
        }

        void SizeChunk(Tile c, int cells)
        {
            c.sim.world.SetTile(cells, cells);
            // (No cap on a chunk: it holds its scale's species at whatever numbers its ground feeds. Designer: never cap bodies.)
            c.sim.settings.maxCreatures = int.MaxValue / 4;
        }

        /// <summary>The bodies a piece of ground holds while the caps last: as many per m² as the whole world holds.</summary>
        int MaxFor(Tile t, int w, int h)
        {
            float area = w * h * t.sim.world.CellArea;
            return Mathf.Max(2, Mathf.RoundToInt(t.sim.settings.bodiesPerSquare * area / (SquareCells * SquareCells * settings.cellSize * settings.cellSize)));
        }

        float ActiveArea(Tile t) { if (t.sim == null) return t.heldArea; var w = t.sim.world; return w.activeW * w.activeH * w.CellArea; }

        /// <summary>Step 263: how many copies of a chunk the ground above holds (the tile itself stands for itself: designer 2026-12-11,
        /// each biome is simulated apart, the painted world only shows it).</summary>
        void SetStandsFor(Tile top)
        {
            top.Pop.standsFor = 1f;
            foreach (var r in top.rungs) { r.heldStandsFor = Mathf.Max(1f, ActiveArea(top) / GroundOf(r)); if (r.Pop != null) r.Pop.standsFor = r.heldStandsFor; }   // (a scale's 4 chunks share its ground)
        }

        /// <summary>
        /// Step 255, designer 2026-12-11: once a year, the ladder of a biome's tile. Every species' room (the ground its 20 bodies use)
        /// puts it on a scale: 1 mm, 1 cm, 10 cm, 1 m, 10 m, ... Each scale that has a species of its own below the biggest gets a chunk
        /// exactly that size, and its species live there; the biggest scale is the tile, sized to it, with the species that never had
        /// 20 bodies. Scales with no species are skipped. One rung up, a chunk is not bodies but the state of its squares.
        /// </summary>
        public void UpdateLadder(Tile top)
        {
            if (top.rung >= 0 || !settings.scaleLadder) return;
            var rooms = new List<(SpeciesRoom room, Tile on)>();
            foreach (var r in top.Pop.rooms) rooms.Add((r, top));
            // Designer 2026-12-15: a scale's 4 chunks measure one species' room together (its mean room; the most bodies it had).
            foreach (var scale in Scales(top).Where(s => s[0] != top))
                foreach (var g in scale.SelectMany(c => c.Pop.rooms.Select(r => (r, c))).GroupBy(x => x.r.species))
                {
                    var list = g.ToList();
                    var merged = new SpeciesRoom
                    {
                        species = g.Key, bodies = list.Sum(x => x.r.bodies), peak = list.Max(x => x.r.peak), used = list.Average(x => x.r.used),
                        room = list.Average(x => x.r.room), fillsWorld = list.Any(x => x.r.fillsWorld),
                    };
                    rooms.Add((merged, list[0].c));
                }
            if (rooms.Count == 0) return;
            var ladder = CreaturePopulation.BuildLadder(rooms.Select(x => x.room).ToList());
            var scales = ladder.Where(g => !g.top).ToList();
            var topRung = ladder.FirstOrDefault(g => g.top);
            // Only species that have had 20 bodies size the ladder (a room guessed from a few bodies, times 20, is no measure).
            float tileSide = scales.Count > 0 ? scales[scales.Count - 1].side : SideOf(top);
            if (ToTop) tileSide = Mathf.Max(tileSide, TopSide);   // (designer 2026-12-16: the ladder always goes up to about 1 km; more if a species needs it)
            ResizeTile(top, tileSide);   // (first, so bodies moving onto it spread over the ground it will have)
            _tileSide = tileSide;   // (and if its ground is made again after the day, the size it will be)
            // The chunks wanted: one scale (4 chunks side by side) per scale below the tile's, smallest first (ones already that size are kept).
            var chunkOf = new Dictionary<Rung, List<Tile>>();
            var keep = new List<Tile>();
            foreach (var g in scales)
            {
                if (g.side >= tileSide * 0.999f) continue;
                var cs = EnsureScale(top, g.side);
                chunkOf[g] = cs; keep.AddRange(cs);
            }
            foreach (var (room, on) in rooms)
            {
                var g = ladder.FirstOrDefault(x => x.members.Contains(room));
                // A species that has not had 20 bodies yet (a new one, a mutant): the smallest piece whose ground holds its bodies as they
                // are now (designer 2026-12-12); it moves up as it grows.
                List<Tile> want;
                if (g == null || g.top)
                {
                    float s = CreaturePopulation.ScaleFor(room.used, false);
                    want = chunkOf.Values.Where(x => SideOf(x[0]) >= s * 0.999f).OrderBy(x => SideOf(x[0])).FirstOrDefault() ?? new List<Tile> { top };
                }
                else want = chunkOf.TryGetValue(g, out var c) ? c : new List<Tile> { top };
                float wantSide = SideOf(want[0]), onSide = SideOf(on);
                bool same = on == top ? want[0] == top : want[0] != top && Mathf.Abs(wantSide - onSide) < 0.01f * onSide;
                // Designer 2026-12-14: it climbs only after 20 years here without reaching 20 (coming down is at once).
                if (!same && wantSide > onSide && CrowdedOn(on, room.species, out var crowded) && on.sim.Day - crowded < StayYears * EvolutionSim.DaysPerYear)
                {
                    same = true;
                    if (on != top) keep.AddRange(ScaleChunks(top, onSide).Where(x => !keep.Contains(x)));   // (designer 2026-12-16: and its chunks stay with it)
                }
                // Designer 2026-12-16: a species that climbed for staying under 20 comes down again only by crowding, not by its room.
                if (!same && wantSide < onSide && room.species != null && top.climbed.Contains(room.species)) same = true;
                if (same) continue;
                // From each chunk of its scale that holds it, its share, to every chunk of the scale it goes to.
                var from = on == top ? new List<Tile> { top } : ScaleChunks(top, onSide).Where(x => x.Pop.creatures.Any(b => !b.dead && !b.Visitor && x.Pop.SpeciesOf(b.form) == room.species)).ToList();
                foreach (var f in from) MoveSpecies(room, f, want, top, g == null || g.top, 1f / Mathf.Max(1, from.Count));
            }
            // Designer 2026-12-16: every layer from 1 mm up stays, bodies or none; only chunks the tile is no longer bigger than give their
            // bodies back to it.
            EnsureAllScales(top, tileSide);
            int tileLevel = BlockLevelOf(tileSide);
            foreach (var c in top.rungs.Where(x => BlockLevelOf(SideOf(x)) >= tileLevel).ToList())
            {
                foreach (var sp in c.Pop.species.Where(s => s.alive > 0).ToList()) MoveSpecies(new SpeciesRoom { species = sp, room = tileSide * tileSide }, c, top, top);
                c.Pop.RemoveDead();
                top.rungs.Remove(c);
            }
            SortRungs(top);
            top.Pop.ClearCopies();   // (no copies: square states)
            top.Pop.RemoveDead();
            foreach (var c in top.rungs) c.Pop.RemoveDead();
            SetStandsFor(top);
            SetSquares(top);
            top.checkedBodies = Mathf.Max(10, LadderBodies(top));
        }


        /// <summary>Bodies moved down a scale because their species passed 20 on a piece (designer 2026-12-14).</summary>
        public int crowdMoves;
        /// <summary>Designer 2026-12-14: years a species must spend on its piece without reaching 20 before it may climb.</summary>
        public const float StayYears = 20f;

        /// <summary>When a species last crowded a piece. Designer 2026-12-16: found by its name, since each piece keeps its own record of the
        /// same species (the one moved down was marked with the piece above's).</summary>
        static bool CrowdedOn(Tile on, Species sp, out float day)
        {
            if (on.crowdedDay.TryGetValue(sp, out day)) return true;
            day = float.MinValue; bool found = false;
            foreach (var kv in on.crowdedDay) if (kv.Key != null && sp != null && kv.Key.name == sp.name) { day = Mathf.Max(day, kv.Value); found = true; }
            return found;
        }

        /// <summary>
        /// Designer 2026-12-14: as soon as a species has more than 20 bodies on a piece of a ladder (the tile or a chunk), it moves down
        /// a scale (a chunk an eighth the side): 20 of its bodies go on it, the rest are the state of the squares. Never onto ground
        /// smaller than twice its bodies' length.
        /// </summary>
        void CrowdDown(Tile top)
        {
            if (!settings.scaleLadder || !settings.crowdDown || top.rung >= 0) return;
            bool moved = false;
            foreach (var piece in new[] { top }.Concat(top.rungs).ToList())
            {
                float small = SideOf(piece) / CreaturePopulation.ScaleStep;
                bool smallest = small < CreaturePopulation.SmallestSide * 0.999f;
                var crowds = piece.Pop.creatures.Where(c => !c.dead && !c.Visitor).GroupBy(c => piece.Pop.SpeciesOf(c.form))
                                  .Where(g => g.Key != null && g.Count() > CreaturePopulation.RungBodies).ToList();
                foreach (var g in crowds)
                {
                    float len = g.Max(c => c.form.Length * CreaturePopulation.LengthScale(c));
                    if (smallest) { StandFor(piece, g.ToList()); top.Pop.filledUp = true; moved = true; continue; }
                    if (small < 2f * len) { piece.crowdedDay[g.Key] = piece.sim.Day; StandFor(piece, g.ToList()); top.Pop.filledUp = true; moved = true; continue; }   // (too big for a smaller scale: 20 simulated, the rest stood for)
                    var chunks = EnsureScale(top, small);   // (designer 2026-12-15: the scale below is 4 chunks side by side)
                    top.climbed.Remove(g.Key);   // (it crowded: the room rule holds it again)
                    piece.crowdedDay[g.Key] = piece.sim.Day;
                    foreach (var chunk in chunks) chunk.crowdedDay[g.Key] = chunk.sim.Day;
                    MoveSpecies(new SpeciesRoom { species = g.Key, room = small * small }, piece, chunks, top, true);   // (designer 2026-12-18: the whole population leaves, divided between the chunks below, none copied)
                    crowdMoves++;
                    moved = true;
                }
            }
            if (!moved) return;
            SortRungs(top);
            top.Pop.RemoveDead();
            foreach (var c in top.rungs) c.Pop.RemoveDead();
            SetStandsFor(top);
            SetSquares(top);
        }

        /// <summary>Species moved up a layer for staying under 20 bodies for 20 years (for the tests and the log).</summary>
        public int stableClimbs;

        /// <summary>
        /// Designer 2026-12-16: once a year, a species that has stayed under 20 bodies on its layer (its 4 chunks together) for 20 years
        /// in a row moves up a layer as it is: every chunk of the layer above (or the tile) gets the whole group, at the same numbers (each
        /// chunk stands for a quarter of the layer's ground, so this keeps its population, and it does not crowd straight back down).
        /// </summary>
        public void ClimbStable(Tile top)
        {
            if (!settings.scaleLadder || top.rung >= 0) return;
            var scales = Scales(top);
            float now = top.sim.Day, wait = StayYears * EvolutionSim.DaysPerYear;
            var seen = new HashSet<string>();
            bool moved = false;
            for (int L = 0; L < scales.Count - 1; L++)
            {
                var groups = scales[L].SelectMany(t => t.Pop.creatures.Where(c => !c.dead && !c.Visitor).Select(c => (t, c)))
                                      .GroupBy(x => x.t.Pop.SpeciesOf(x.c.form)?.name).Where(g => g.Key != null).ToList();
                foreach (var g in groups)
                {
                    string key = g.Key + "@" + L;
                    seen.Add(key);
                    if (!top.underSince.TryGetValue(key, out var since) || g.Count() >= CreaturePopulation.RungBodies) { top.underSince[key] = now; continue; }
                    if (now - since < wait) continue;
                    var tos = scales[L + 1];
                    var forms = new HashSet<CreatureForm>(g.Select(x => x.c.form));
                    foreach (var from in g.Select(x => x.t).Distinct().ToList())
                    {
                        var sp = from.Pop.species.FirstOrDefault(s => s.name == g.Key);
                        if (sp != null) MoveSpecies(new SpeciesRoom { species = sp }, from, tos, top, false, 1f, true);
                    }
                    // (the species it is now on each chunk above: a piece keeps its own record of a species)
                    foreach (var to in tos)
                        foreach (var c in to.Pop.creatures)
                            if (!c.dead && !c.Visitor && (forms.Contains(c.form) || forms.Contains(to.Pop.MirrorOf(c.form))) && to.Pop.SpeciesOf(c.form) is Species s2) top.climbed.Add(s2);
                    top.underSince.Remove(key);
                    seen.Remove(key);
                    stableClimbs++;
                    moved = true;
                }
            }
            foreach (var k in top.underSince.Keys.Where(k => !seen.Contains(k)).ToList()) top.underSince.Remove(k);   // (gone from that layer)
            if (!moved) return;
            top.Pop.RemoveDead();
            foreach (var c in top.rungs) c.Pop.RemoveDead();
            SetStandsFor(top);
            SetSquares(top);
        }

        /// <summary>Bodies no longer simulated because their species had more than 20 on its smallest scale (designer 2026-12-14).</summary>
        public int stoodFor;

        /// <summary>
        /// A species past 20 bodies that can't go down a scale (its bodies are too big for one, or it is at 1 mm): 20 stay simulated
        /// and the rest are the population they stand for, not simulated (the piece's births already mutate at that whole
        /// population's rate). Designer: never simulate 300 of a creature.
        /// </summary>
        void StandFor(Tile piece, List<Creature> bodies)
        {
            for (int i = CreaturePopulation.RungBodies; i < bodies.Count; i++)
            {
                var c = bodies[i];
                if (c.dead) continue;
                c.dead = true; c.deathCause = CreaturePopulation.LeftCause;
                stoodFor++;
            }
        }

        /// <summary>The tile as big as the biggest scale needs (no largest or smallest: designer 2026-12-11). Ground too small, or cells
        /// too coarse for it, is made again (after the day).</summary>
        void ResizeTile(Tile t, float side)
        {
            if (side <= 0f) return;
            var w = t.sim.world;
            float cs = CellFor(side);
            int cells = Mathf.Max(1, Mathf.RoundToInt(side / w.cellSize));
            if (cells > w.size || cs < w.cellSize * 0.99f || (cs > w.cellSize * 1.01f && w.cellSize < settings.cellSize))
            {
                if (!_regrow.Any(x => x.t == t)) _regrow.Add((t, side));
                return;
            }
            if (cells == w.activeW && cells == w.activeH) return;
            bool shrink = cells < w.activeW || cells < w.activeH;
            w.SetTile(cells, cells);
            if (shrink)
            {
                // Bodies on ground no longer in it go to where it wraps.
                float x0 = -w.extent * 0.5f, s = cells * w.cellSize;
                foreach (var c in t.Pop.creatures)
                    if (!c.dead) c.pos = new Vector2(x0 + Mod(c.pos.x - x0, s), x0 + Mod(c.pos.y - x0, s));
            }
            t.sim.settings.maxCreatures = MaxFor(t, cells, cells);
            grown++;
        }


        float _tileSide;

        /// <summary>Tiles waiting for ground made again (bigger, or with other cells), done after the day.</summary>
        readonly List<(Tile t, float side)> _regrow = new List<(Tile, float)>();

        void RegrowGrounds()
        {
            foreach (var (old, side) in _regrow.ToList())
            {
                int i = tiles.IndexOf(old);
                if (i < 0) continue;
                float cs = CellFor(side);
                int cells = Mathf.Max(1, Mathf.RoundToInt(side / cs));
                int ground = Mathf.Max(SquareCells * MaxSquares, Mathf.NextPowerOfTwo(cells));
                var t = RemakeTile(i, ground, cs);
                MeasureNow();
                groundsGrown++;
                ResizeTile(t, side);
                SetStandsFor(t);
                SetSquares(t);
            }
            _regrow.Clear();
        }

        /// <summary>Moves a species' living bodies from one piece of a ladder to another.</summary>
        void MoveSpecies(SpeciesRoom room, Tile from, Tile to, Tile top, bool asTheyAre = false) => MoveSpecies(room, from, new[] { to }, top, asTheyAre);

        /// <summary>
        /// Moves a species' living bodies from one piece of a ladder to the chunks of another scale (designer 2026-12-15: a scale below
        /// the top is 4 chunks side by side; each gets the species, so the 4 run apart). <paramref name="share"/>: the part of the
        /// species this piece holds (a scale's chunks each send their share).
        /// </summary>
        void MoveSpecies(SpeciesRoom room, Tile from, IList<Tile> tos, Tile top, bool asTheyAre = false, float share = 1f, bool whole = false)
        {
            var sp = room.species;
            var bodies = from.Pop.creatures.Where(c => !c.dead && !c.Visitor && from.Pop.SpeciesOf(c.form) == sp).ToList();
            if (bodies.Count == 0 || tos.Count == 0) return;
            var fw = from.sim.world;
            float fx0 = -fw.extent * 0.5f, fromW = fw.activeW * fw.cellSize, fromH = fw.activeH * fw.cellSize;
            var moved = new HashSet<Creature>();
            int cursor = 0;
            for (int j = 0; j < tos.Count; j++)
            {
                var to = tos[j];
                var tw = to.sim.world;
                float toW = tw.activeW * tw.cellSize, toH = tw.activeH * tw.cellSize, tx0 = -tw.extent * 0.5f;
                if (to == top && _tileSide > 0f) { toW = Mathf.Min(toW, _tileSide); toH = Mathf.Min(toH, _tileSide); }
                float ratio = toW * toH / Mathf.Max(1e-12f, fromW * fromH);
                // As many as live on that much ground at their density now, and at least the 20 its room says it holds there.
                int want = Mathf.Max(1, Mathf.RoundToInt(bodies.Count * ratio * share));
                if (room.room > 0f) want = Mathf.Max(Mathf.Min(want, Mathf.CeilToInt(CreaturePopulation.RungBodies * toW * toH / room.room * share)),
                                                     Mathf.Max(1, Mathf.RoundToInt(Mathf.Min(bodies.Count, CreaturePopulation.RungBodies) * share)));
                // (a species of few bodies moves as it is: split between the chunks, each at least one)
                if (asTheyAre) want = Mathf.Max(1, bodies.Count / tos.Count + (j < bodies.Count % tos.Count ? 1 : 0));
                if (whole) want = bodies.Count;   // (designer 2026-12-16: every chunk it goes to gets the group as it is)
                if (to.sim.settings.populationCaps) want = Mathf.Min(want, Mathf.Max(1, to.sim.settings.maxCreatures - to.Pop.Bodies));
                for (int k = 0; k < want; k++, cursor++)
                {
                    var src = bodies[cursor % bodies.Count];
                    // Where it is on its own ground, laid onto the other (wrapped into a smaller one; repeated over a bigger one).
                    var local = new Vector2(Mod(src.pos.x - fx0, fromW), Mod(src.pos.y - fx0, fromH));
                    int rep = k / bodies.Count, nx = Mathf.Max(1, Mathf.FloorToInt(toW / fromW));
                    var at = new Vector2(tx0 + Mod(local.x + (rep % nx) * fromW, toW), tx0 + Mod(local.y + (rep / nx) * fromH, toH));
                    if (moved.Add(src)) to.Pop.MoveIn(src, from.Pop, at); else to.Pop.CloneIn(src, from.Pop, at);
                    rungMoves++;
                }
            }
            // The rest are the state of the squares from now on.
            foreach (var c in bodies) if (!c.dead) { c.dead = true; c.deathCause = CreaturePopulation.LeftCause; }
            if (asTheyAre)
            {
                MoveSeeds(sp, from, tos);   // (designer 2026-12-18: the whole species leaves: its seeds and waiting births go with it)
                from.Pop.tally.Remove(sp);   // (its births and deaths here went with it: the time this piece did not run is not carried over for bodies no longer here)
            }
        }


        /// <summary>A species' dormant seeds and waiting births on one piece go to the chunks it moved to, divided between them, each where it
        /// lay laid onto that chunk's ground.</summary>
        static void MoveSeeds(Species sp, Tile from, IList<Tile> tos)
        {
            var fp = from.Pop; var fw = from.sim.world;
            float fx0 = -fw.extent * 0.5f, fromW = fw.activeW * fw.cellSize, fromH = fw.activeH * fw.cellSize;
            int k = 0;
            foreach (var list in new[] { fp.dormantSeeds, fp.waiting })
            {
                bool dormant = list == fp.dormantSeeds;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var b = list[i];
                    if (b.parentForm == null || fp.SpeciesOf(b.parentForm) != sp) continue;
                    list.RemoveAt(i);
                    var to = tos[k++ % tos.Count]; var tw = to.sim.world;
                    float tx0 = -tw.extent * 0.5f, toW = tw.activeW * tw.cellSize, toH = tw.activeH * tw.cellSize;
                    var local = new Vector2(Mod(b.pos.x - fx0, fromW), Mod(b.pos.y - fx0, fromH));
                    b.pos = new Vector2(tx0 + Mod(local.x, toW), tx0 + Mod(local.y, toH));
                    b.parentForm = to.Pop.MirrorForm(b.parentForm, fp);
                    b.host = null; b.day = to.sim.Day - (from.sim.Day - b.day);   // (as long waiting there as here)
                    (dormant ? to.Pop.dormantSeeds : to.Pop.waiting).Add(b);
                }
            }
        }

        /// <summary>Designer 2026-12-11: the tile's square states, from each of its chunks: its standing kg per m², how fast it grows back,
        /// what it is made of, and how much weight each of its bodies takes before it is crushed.</summary>
        /// <summary>
        /// Designer 2026-12-15, stand-ins: what happened to each chunk's stand-ins since the last pass is handed up to the bodies they
        /// stand for, scaled from the chunk's ground to theirs: kg bitten off (and a dead one's standing mass) comes off those bodies by
        /// standing mass, and the energy they digested feeds them. Then the stand-ins are taken out.
        /// </summary>
        void CollectStandIns(Tile top, float topDays)
        {
            for (int i = 0; i < top.rungs.Count; i++)
            {
                var r = top.rungs[i];
                var rp = r.Pop;
                rp.DropStandIns();
                float time = r.runDays > 1e-6f && topDays > 0f && topDays < 1e6f ? topDays / r.runDays : 1f;   // (a chunk run by turns ran less time than the piece above)
                if (topDays > 0f && topDays < 1e6f) CarryOver(r, topDays, r.runDays);
                r.runDays = 0f;
                if (rp.standInLost.Count == 0 && rp.standInGain.Count == 0) continue;
                float area = Mathf.Max(1e-9f, ActiveArea(r));
                foreach (var f in rp.standInLost.Keys.Union(rp.standInGain.Keys).ToList())
                {
                    var p = top.Pop.forms.Contains(f) ? top : top.rungs.Skip(i + 1).Where(t => SideOf(t) > SideOf(r) * 1.01f).FirstOrDefault(t => t.Pop.forms.Contains(f));
                    if (p == null) continue;
                    // (designer 2026-12-15: the bodies of that form on every chunk of its scale; a scale's chunks share its ground, and so do this one's)
                    var group = p == top ? new List<Tile> { top } : ScaleChunks(top, SideOf(p));
                    var bodies = group.SelectMany(t => t.Pop.creatures.Where(c => !c.dead && !c.Visitor && c.form == f)).ToList();
                    if (bodies.Count == 0) continue;
                    float scale = GroundOf(p) / (area * SharersOf(r)) * time;
                    float lost = (rp.standInLost.TryGetValue(f, out var l) ? l : 0f) * scale, gain = (rp.standInGain.TryGetValue(f, out var g) ? g : 0f) * scale;
                    float standing = 0f;
                    foreach (var c in bodies) standing += c.form.body.mass * Mathf.Max(0f, c.growth - (c.form.stats?.buriedShare ?? 0f));
                    foreach (var c in bodies)
                    {
                        float buried = c.form.stats?.buriedShare ?? 0f, m = c.form.body.mass * Mathf.Max(0f, c.growth - buried);
                        if (lost > 0f && standing > 0f)
                        {
                            c.growth = Mathf.Max(buried, c.growth - lost * (m / standing) / Mathf.Max(1e-3f, c.form.body.mass));
                            if (c.growth <= buried + 0.02f && !c.form.rooted) { c.dead = true; c.deathCause = "Eaten (smaller scale)"; }
                        }
                        if (gain > 0f) c.energy += gain / bodies.Count;
                    }
                    standInsHanded++;
                }
                rp.standInLost.Clear(); rp.standInGain.Clear();
            }
        }

        /// <summary>Stand-ins handed up so far (for tests).</summary>
        public int standInsHanded;

        /// <summary>Births and deaths a chunk counts before they are carried over (fewer would make chance swings into big ones).</summary>
        public const int CarryOverEvents = 4;
        /// <summary>How much its food from above may change between passes before a chunk catches up at full pace (a share).</summary>
        public const float CatchUpChange = 0.25f;

        /// <summary>
        /// Designer 2026-12-16: a chunk run by turns ran fewer days than the world; its bites are handed up scaled by the time it did not
        /// run, and its own births and deaths are carried over that time the same way: each species' net births (or deaths) counted
        /// since the last carry-over, times the days it did not run over the days it ran, come to that many more births (or deaths).
        /// </summary>
        void CarryOver(Tile r, float worldDays, float runDays)
        {
            r.projWorldDays += worldDays; r.projRunDays += runDays;
            var p = r.Pop;
            // (over at least one lifetime of its longest-lived body: within a shorter run, deaths come one by one while births come in
            // waves, and carrying a part of a lifetime over would make a chance dip or burst into a big one)
            if (r.projRunDays < Mathf.Max(1f, p.LongestLife()) || p.TallyEvents < CarryOverEvents) return;
            float more = r.projWorldDays / r.projRunDays - 1f;
            if (more > 1e-3f)
                foreach (var kv in p.tally.ToList())
                {
                    float extra = (kv.Value.x - kv.Value.y) * more;
                    int n = (int)extra;
                    if (_rng.NextDouble() < Mathf.Abs(extra - n)) n += extra > 0f ? 1 : -1;   // (the part left over, by chance)
                    p.Project(kv.Key, n);
                }
            p.tally.Clear();
            r.projWorldDays = r.projRunDays = 0f;
        }

        /// <summary>Designer 2026-12-16: the standing mass of the bodies on the scales bigger than a chunk (what its stand-ins come from).</summary>
        float FoodAbove(Tile top, int i)
        {
            var r = top.rungs[i];
            float kg = 0f;
            foreach (var p in top.rungs.Skip(i + 1).Append(top))
            {
                if (SideOf(p) <= SideOf(r) * 1.01f && p != top) continue;
                foreach (var c in p.Pop.creatures)
                    if (!c.dead && !c.Visitor) kg += c.form.body.mass * Mathf.Max(0f, c.growth - (c.form.stats?.buriedShare ?? 0f));
            }
            return kg;
        }

        /// <summary>
        /// Designer 2026-12-15: each body of a bigger scale has the chance of being drawn into each smaller chunk that the chunk's ground
        /// is of its own (8 bodies on ground 4 times the chunk's: 2 stand-ins, on average).
        /// </summary>
        void PlaceStandIns(Tile top)
        {
            // (designer 2026-12-16: stand-ins are simulated, never drawn or filmed)
            for (int i = 0; i < top.rungs.Count; i++)
            {
                var r = top.rungs[i];
                if (Bare(r)) continue;   // (designer 2026-12-16: nothing on it to meet them)
                float area = ActiveArea(r);
                // (designer 2026-12-16: its food from above changed a lot since the last pass: it catches up at full pace for a pass)
                float food = FoodAbove(top, i);
                if (r.foodAbove > 0f && Mathf.Abs(food - r.foodAbove) > CatchUpChange * r.foodAbove) r.catchUpDays = CopyRelayDays;
                r.foodAbove = food;
                foreach (var p in top.rungs.Skip(i + 1).Append(top))
                {
                    if (SideOf(p) <= SideOf(r) * 1.01f && p != top) continue;   // (its own scale's other chunks are not bigger)
                    float chance = area / Mathf.Max(1e-9f, GroundOf(p));
                    if (chance <= 0f) continue;
                    foreach (var c in p.Pop.creatures.Where(c => !c.dead && !c.Visitor).ToList())
                        if (settings.standIns && _rng.NextDouble() < chance) r.Pop.AddStandIn(c, p.Pop);
                }
            }
        }

        void SetSquares(Tile top)
        {
            float topDays = Mathf.Max(0f, top.sim.Day - top.lastCopyDay);
            top.lastCopyDay = top.sim.Day;
            if (!LayerTurns) CollectStandIns(top, topDays);   // (what the stand-ins met since the last pass goes up; they are drawn again below. By layer turns: in each layer's turn)
            var layers = new List<EvolutionSim.SquareLayer>();
            foreach (var r in top.rungs)
            {
                var l = r.sim == null ? r.held?.square : SquareLayerOf(r);   // (a layer kept as seeds: as it was at the end of its turn)
                if (l != null) layers.Add(l);
            }
            top.sim.SetSquareLayers(layers);
            if (!LayerTurns) PlaceStandIns(top);
        }

        /// <summary>A chunk as the state of the squares one rung up: its standing kg per m², how fast it grows back, what it is made of
        /// and how much weight its bodies take before they are crushed (null: nothing standing on it).</summary>
        EvolutionSim.SquareLayer SquareLayerOf(Tile r)
        {
            {
                var l = new EvolutionSim.SquareLayer { source = r, food = new float[CreatureNutrition.Count] };
                float kg = 0f, area = Mathf.Max(1e-12f, ActiveArea(r)), regrow = 0f, rn = 0f;
                var crush = new List<(float m, float kg)>();
                foreach (var c in r.Pop.creatures)
                {
                    if (c.dead || c.Visitor) continue;
                    float m = c.form.body.mass * Mathf.Max(0f, c.growth - (c.form.stats?.buriedShare ?? 0f));
                    if (m <= 0f) continue;
                    kg += m;
                    var f = CreatureNutrition.MeatFood(c.form);
                    for (int i = 0; i < l.food.Length && i < f.Length; i++) l.food[i] += f[i] * m;
                    l.energyPerKg += CreatureNutrition.MeatEnergyPerKg(c.form) * m;
                    l.hardness += c.form.body.OuterHardness * m;
                    crush.Add(((c.form.ability?.crushMass ?? 0f) * Mathf.Max(0.05f, c.growth), m));
                    if (r.saved.regrow.TryGetValue(c.form, out var g)) { regrow += g * m; rn += m; }
                }
                if (kg <= 0f) return null;
                for (int i = 0; i < l.food.Length; i++) l.food[i] /= kg;
                l.energyPerKg /= kg; l.hardness /= kg;
                l.capPerM2 = kg / area / SharersOf(r);   // (designer 2026-12-15: each of a scale's 4 chunks lies on a quarter of the ground)
                l.regrowPerDay = rn > 0f ? regrow / rn : DefaultRegrow;
                crush.Sort((a, b) => a.m.CompareTo(b.m));
                foreach (var (m, k) in crush) l.crush.Add((m, k / kg));
                return l;
            }
        }
        /// <summary>Step 256: the chunk's bodies now, kept as the frame of this month; how fast they grew back since the last frame.</summary>
        void RecordFrame(Tile r)
        {
            var sv = r.saved;
            int month = Mathf.FloorToInt(r.sim.Day / (EvolutionSim.DaysPerYear / 12f)) % 12;
            var prev = sv.Newest;
            var list = new List<SavedChunk.Entry>();
            var ins = r.Pop.creatures.Where(c => !c.dead && c.standIn).ToList();
            foreach (var c in r.Pop.creatures)
            {
                if (c.dead || c.Visitor) continue;   // (stand-ins are not the chunk's own bodies)
                var e = new SavedChunk.Entry { body = c, pos = c.pos, growth = c.growth, heading = c.heading };
                // Designer 2026-12-15: bunched round a stand-in's base (within twice its footprint): kept by that form, at that offset.
                float best = float.MaxValue;
                foreach (var s in ins)
                {
                    var off = r.sim.world.Delta(s.pos, c.pos);
                    float reach = 2f * CreaturePopulation.FootprintRadius(s.form), d2 = off.sqrMagnitude;
                    if (d2 <= reach * reach && d2 < best) { best = d2; e.nearForm = s.standInOf; e.nearOffset = off; }
                }
                list.Add(e);
            }
            if (prev != null)
            {
                float days = EvolutionSim.DaysPerYear / 12f;
                var gain = new Dictionary<CreatureForm, (float sum, int n)>();
                var before = new Dictionary<Creature, float>();
                foreach (var e in prev) before[e.body] = e.growth;
                foreach (var e in list)
                {
                    if (!before.TryGetValue(e.body, out var g0) || g0 >= 0.999f) continue;   // only bodies that had room to grow
                    (float sum, int n) k = gain.TryGetValue(e.body.form, out var v) ? v : (0f, 0);
                    gain[e.body.form] = (k.sum + Mathf.Max(0f, e.growth - g0) / days, k.n + 1);
                }
                foreach (var kv in gain) if (kv.Value.n > 0) sv.regrow[kv.Key] = Mathf.Max(1e-4f, kv.Value.sum / kv.Value.n);
            }
            sv.frames[month] = list;
            sv.lastFrame = month;
        }

        /// <summary>Step 257, designer 2026-12-11: what the tile's bodies did to its square states since the last pass (kg grazed, and
        /// bodies crushed underfoot), handed down to each chunk as an average per m² a day over its forms by their mass.</summary>
        void HandDown(Tile top, float days)
        {
            if (top.rungs.Count == 0 || days <= 0f) return;
            float area = ActiveArea(top);
            foreach (var r in top.rungs)
            {
                r.saved.kgPerM2Day.Clear(); r.saved.killsPerM2Day.Clear();
                var l = top.sim.squareLayers.FirstOrDefault(x => x.source == r);
                if (l == null || (l.eaten <= 0f && l.crushed <= 0f)) continue;
                var mass = new Dictionary<CreatureForm, (float kg, int n)>();
                float total = 0f;
                foreach (var c in r.Pop.creatures)
                {
                    if (c.dead) continue;
                    float m = c.form.body.mass * Mathf.Max(0f, c.growth - (c.form.stats?.buriedShare ?? 0f));
                    if (m <= 0f) continue;
                    (float kg, int n) v = mass.TryGetValue(c.form, out var o) ? o : (0f, 0);
                    mass[c.form] = (v.kg + m, v.n + 1);
                    total += m;
                }
                if (total <= 0f) { l.eaten = l.crushed = 0f; continue; }
                foreach (var kv in mass)
                {
                    float share = kv.Value.kg / total, each = kv.Value.kg / kv.Value.n;
                    float own = area / SharersOf(r);   // (the ground above that this chunk lies on: its share of its scale's)
                    if (l.eaten > 0f) r.saved.kgPerM2Day[kv.Key] = l.eaten * share / own / days;
                    if (l.crushed > 0f) r.saved.killsPerM2Day[kv.Key] = l.crushed * share / Mathf.Max(1e-6f, each) / own / days;
                }
                l.eaten = l.crushed = 0f;
            }
        }

        /// <summary>Step 258: before a chunk's day, the average body above does to it what the bodies above did to its copies.</summary>
        void ApplyPressure(Tile r, float days)
        {
            var sv = r.saved;
            if (sv.kgPerM2Day.Count == 0 && sv.killsPerM2Day.Count == 0) return;
            float area = ActiveArea(r);
            var byForm = new Dictionary<CreatureForm, List<Creature>>();
            foreach (var c in r.Pop.creatures)
            {
                if (c.dead) continue;
                if (!byForm.TryGetValue(c.form, out var l)) byForm[c.form] = l = new List<Creature>();
                l.Add(c);
            }
            foreach (var kv in sv.kgPerM2Day)
            {
                if (!byForm.TryGetValue(kv.Key, out var l) || l.Count == 0) continue;
                float kg = kv.Value * area * days;
                kg = Mathf.Min(kg, PressureLeft(r, kv.Key));   // (designer 2026-12-17: no more than its standing food and its regrowth over the turn)
                SpendPressure(r, kv.Key, kg);
                sv.bittenKg += kg;
                for (int guard = 0; kg > 1e-5f && guard < 4 * l.Count; guard++)
                {
                    var c = l[_rng.Next(l.Count)];
                    if (c.dead) continue;
                    float mass = Mathf.Max(1e-3f, c.form.body.mass);
                    float buried = c.form.stats?.buriedShare ?? 0f;
                    float can = Mathf.Max(0f, c.growth - buried) * mass;
                    float take = Mathf.Min(kg, can, Mathf.Max(kg / l.Count, 0.25f * can));
                    c.growth -= take / mass;
                    kg -= take;
                    if (buried <= 0f && c.growth < CreaturePopulation.MinGrazedSize) { c.health = 0f; c.dead = true; c.deathCause = "Killed (eaten)"; }
                }
            }
            foreach (var kv in sv.killsPerM2Day)
            {
                if (!byForm.TryGetValue(kv.Key, out var l) || l.Count == 0) continue;
                int kills = Poisson(kv.Value * area * days);
                for (int k = 0; k < kills; k++)
                {
                    var c = l[_rng.Next(l.Count)];
                    if (c.dead) continue;
                    c.health = 0f; c.dead = true; c.deathCause = "Killed";
                    sv.killed++;
                }
            }
        }


        /// <summary>Designer 2026-12-14: what a chunk's bodies do to the life above them, measured after its day (per m² a day).</summary>
        void MeasureUp(Tile r, float d)
        {
            var sv = r.saved;
            var els = Evolution.World.GroundMaterialLibrary.Elements;
            sv.upSoil ??= new float[els.Length];
            System.Array.Clear(sv.upSoil, 0, sv.upSoil.Length);
            float area = Mathf.Max(1e-9f, ActiveArea(r)), cover = 0f, tall = 0f;
            foreach (var c in r.Pop.creatures)
            {
                if (c.dead || c.Visitor) continue;
                if (c.form.rooted && c.form.dailyNeeds != null)
                {
                    float share = r.Pop.UpkeepShare(c);
                    for (int e = 0; e < els.Length; e++)
                    {
                        int i = CreatureNutrition.IndexOf(els[e]);
                        if (i >= 0 && i < c.form.dailyNeeds.Length) sv.upSoil[e] += c.form.dailyNeeds[i] * share / area;
                    }
                }
                if (c.form.lightCapture > 0f) { cover += c.form.lightCapture * CreaturePopulation.Toughness(c); tall = Mathf.Max(tall, CreaturePopulation.HeightNow(c)); }
            }
            sv.upCover = Mathf.Clamp(cover / area, 0f, 0.95f);
            sv.upHeight = tall;
            float bitten = r.Pop.killedKgEaten;
            sv.upBite = d > 0f && !settings.standIns ? Mathf.Max(0f, bitten - sv.lastBitten) / area / d : 0f;   // (with stand-ins, the bites they took are handed up instead: CollectStandIns)
            sv.lastBitten = bitten;
        }

        /// <summary>
        /// Designer 2026-12-14: the average of what the smaller scales' bodies did, handed up to the tile before its day: their roots take
        /// nutrients from its soil, their leaves shade its bodies lower than they stand, and their bites come off its bodies (by mass).
        /// </summary>
        void HandUp(Tile top, float d)
        {
            var p = top.Pop;
            p.groundShade = 0f; p.groundShadeHeight = 0f;
            if (top.rungs.Count == 0 || d <= 0f || !settings.handUp) return;
            var w = top.sim.world;
            var els = Evolution.World.GroundMaterialLibrary.Elements;
            float through = 1f, bite = 0f;
            var scaleThrough = new Dictionary<int, float>();
            foreach (var r in top.rungs)
            {
                var sv = r.saved;
                float part = 1f / SharersOf(r);   // (designer 2026-12-15: each of a scale's 4 chunks lies on its share of the ground)
                int lv = BlockLevelOf(SideOf(r));
                scaleThrough[lv] = (scaleThrough.TryGetValue(lv, out var st) ? st : 0f) + (1f - sv.upCover) * part;
                if (sv.upSoil != null && !settings.oneSoil)   // (with one soil, SoilToTop hands what the chunk's bodies did to the soil up instead)
                    for (int e = 0; e < els.Length; e++)
                    {
                        float take = sv.upSoil[e] * d * part;
                        if (take <= 0f) continue;
                        for (int z = 0; z < w.activeH; z++)
                        for (int x = 0; x < w.activeW; x++) { int cell = z * w.size + x; if (!w.blocked[cell]) w.Take(cell, els[e], take); }
                    }
                p.groundShadeHeight = Mathf.Max(p.groundShadeHeight, sv.upHeight);
                bite += sv.upBite * part;
            }
            foreach (var t in scaleThrough.Values) through *= Mathf.Clamp01(t);   // (the light through each scale: the mean of its chunks)
            p.groundShade = 1f - through;
            float kg = bite * ActiveArea(top) * d;
            if (kg <= 0f) return;
            float mass = 0f;
            foreach (var c in p.creatures) if (!c.dead && !c.Visitor) mass += c.form.body.mass * Mathf.Max(0f, c.growth - (c.form.stats?.buriedShare ?? 0f));
            if (mass <= 0f) return;
            foreach (var c in p.creatures)
            {
                if (c.dead || c.Visitor) continue;
                float m = c.form.body.mass * Mathf.Max(0f, c.growth - (c.form.stats?.buriedShare ?? 0f));
                float take = Mathf.Min(m * 0.25f, kg * m / mass);   // (at most a quarter of what it has above ground in a day)
                c.growth -= take / Mathf.Max(1e-3f, c.form.body.mass);
                bittenFromBelow += take;
            }
        }

        /// <summary>Kg the smaller scales' bodies bit off the tiles' bodies so far.</summary>
        public float bittenFromBelow;
        /// <summary>One day of a ladder's chunks (before their tiles run), and its frames.</summary>
        /// <summary>
        /// Designer 2026-12-15: the share of a world day a chunk runs: its longest life over the longest life on its whole ladder (the
        /// tile and every chunk), so every scale takes about as many turns per pass (1 with <see cref="SimSettings.rungsByTurns"/> off).
        /// </summary>
        public float TurnShare(Tile r)
        {
            if (!settings.rungsByTurns || r.top == null) return 1f;
            float mine = r.Pop.LongestLife(), most = r.top.Pop.LongestLife();
            foreach (var o in r.top.rungs) most = Mathf.Max(most, o.Pop.LongestLife());
            return most > 0f ? Mathf.Clamp(mine / most, 1e-3f, 1f) : 1f;
        }

        /// <summary>A chunk's day: what comes before its bodies' day (null: a bare chunk, which only keeps time). Its bodies' day runs beside the
        /// other chunks'; what touches the shared tile (its soil) is done one chunk at a time, before (here) and after (<see cref="AfterChunkWorldDay"/>).</summary>
        (Tile r, float world, float d, bool soil, int m0) BeforeChunkWorldDay(Tile r, float d)
        {
            if (Bare(r)) { r.sim.SkipDays(d); r.runDays += d; MeasureUp(r, d); return (null, d, d, false, 0); }   // (designer 2026-12-16: a layer with nothing on it only keeps time)
            float world = d;
            d *= r.turnShare;   // (designer 2026-12-15: a scale runs for turns, not time; set in DayOf)
            if (r.catchUpDays > 0f) { d = Mathf.Max(d, Mathf.Min(world, r.catchUpDays)); r.catchUpDays -= d; }   // (designer 2026-12-16: catching up)
            r.runDays += d;
            ApplyPressure(r, d);
            r.Pop.RemoveDead();
            int m0 = Mathf.FloorToInt(r.sim.Day / (EvolutionSim.DaysPerYear / 12f));
            bool oneSoil = settings.oneSoil && r.top != null && r.top.sim.world.HasNutrients && r.sim.world.HasNutrients;
            if (oneSoil) SoilFromTop(r);
            return (r, world, d, oneSoil, m0);
        }

        void AfterChunkWorldDay(Tile r, float world, float d, bool oneSoil, int m0)
        {
            if (oneSoil) SoilToTop(r, world, d);
            MeasureUp(r, d);   // (designer 2026-12-14: what it did to the life above, handed up)
            if (Mathf.FloorToInt(r.sim.Day / (EvolutionSim.DaysPerYear / 12f)) != m0 || r.saved.Newest == null) RecordFrame(r);
        }

        /// <summary>
        /// Designer 2026-12-16 (one soil): before a chunk runs, its soil is made as drawn down as its tile's (each element's pools at the
        /// same share of where they settle, so a richer variety stays richer), and what its bodies do to the soil is counted.
        /// </summary>
        void SoilFromTop(Tile r)
        {
            var tw = r.top.sim.world; var cw = r.sim.world;
            int n = Evolution.World.GroundMaterialLibrary.Elements.Length;
            if (r.top.soilFullDay != r.top.sim.Day || r.top.soilFull == null || r.top.soilFull.Length != n)
            {
                r.top.soilFull ??= new float[n];
                if (r.top.soilFull.Length != n) r.top.soilFull = new float[n];
                for (int s = 0; s < n; s++) r.top.soilFull[s] = tw.SoilFullness(s);
                r.top.soilFullDay = r.top.sim.Day;
            }
            for (int s = 0; s < n; s++) if (r.top.soilFull[s] >= 0f) cw.SetSoilFullness(s, r.top.soilFull[s]);
            if (cw.soilFlow == null || cw.soilFlow.Length != n) cw.soilFlow = new float[n];
            System.Array.Clear(cw.soilFlow, 0, n);
        }

        /// <summary>
        /// Designer 2026-12-16 (one soil): after a chunk ran <paramref name="ran"/> days of the <paramref name="world"/> days that passed,
        /// what its bodies took from the soil and gave back, per m^2 of its ground, over all the time that passed, comes off (or onto) its
        /// tile's soil, on the share of the tile's land the chunk stands for.
        /// </summary>
        void SoilToTop(Tile r, float world, float ran)
        {
            var cw = r.sim.world;
            if (cw.soilFlow == null || ran <= 0f) return;
            var els = Evolution.World.GroundMaterialLibrary.Elements;
            float perM2 = Mathf.Max(1f, world / ran) / Mathf.Max(1e-9f, ActiveArea(r)) / SharersOf(r);
            for (int s = 0; s < els.Length && s < cw.soilFlow.Length; s++)
                if (cw.soilFlow[s] != 0f) r.top.sim.world.SpreadOnSoil(els[s], cw.soilFlow[s] * perM2);
            System.Array.Clear(cw.soilFlow, 0, cw.soilFlow.Length);
            r.top.soilFullDay = -1f;   // (read again: it changed)
        }

        /// <summary>A tile's square states are set again from its chunks once a month (step 256).</summary>
        void MaybeRelay(Tile top)
        {
            if (top.rungs.Count == 0) { if (top.sim.squareLayers.Count > 0) top.sim.SetSquareLayers(new List<EvolutionSim.SquareLayer>()); return; }
            if (top.sim.Day - top.lastCopyDay >= CopyRelayDays || top.sim.squareLayers.Count == 0) SetSquares(top);
        }
    }
}
