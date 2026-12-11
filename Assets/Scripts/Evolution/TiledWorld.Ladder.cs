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
            public struct Entry { public Creature body; public Vector2 pos; public float growth, heading; }
            /// <summary>Its bodies at the start of each month of the year (null: not seen yet).</summary>
            public readonly List<Entry>[] frames = new List<Entry>[12];
            public int lastFrame = -1;
            /// <summary>How fast each form's bodies grow back (of full size a day), measured between frames.</summary>
            public readonly Dictionary<CreatureForm, float> regrow = new Dictionary<CreatureForm, float>();
            /// <summary>Step 257: what the bodies above did to its copies, per form: kg bitten and bodies killed per m² a day.</summary>
            public readonly Dictionary<CreatureForm, float> kgPerM2Day = new Dictionary<CreatureForm, float>(), killsPerM2Day = new Dictionary<CreatureForm, float>();
            public float bittenKg, killed;   // handed down so far (for the tests and the log)
            public List<Entry> Newest => lastFrame >= 0 ? frames[lastFrame] : null;
        }

        /// <summary>Rung chunks made, and bodies moved between rungs, so far.</summary>
        public int chunksMade, rungMoves;

        IEnumerable<Tile> RungChunks => tiles.SelectMany(t => t.rungs);

        /// <summary>The cells a side of a rung's chunk takes: as big as its species need, from one square to the whole tile.</summary>
        int ChunkCells(Tile top, float side)
        {
            var w = top.sim.world;
            int cells = Mathf.CeilToInt(side / w.cellSize);
            return Mathf.Clamp(cells, SquareCells, Mathf.Max(SquareCells, Mathf.Min(w.activeW, w.activeH)));
        }

        Tile MakeChunk(Tile top, int cells)
        {
            var ts = TileSettings(top.biome);
            ts.mapOverride = TileGround(ts, top.biome, top.mapSeed);
            var sim = EvolutionSim.NewWorld(ts, top.seed ^ (0x5eed + 977 * top.rungs.Count));
            var t = new Tile { biome = top.biome, lineage = top.lineage, seed = top.seed, mapSeed = top.mapSeed, sim = sim, groundClass = top.groundClass,
                               rung = top.rungs.Count, top = top, saved = new SavedChunk() };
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
            float squares = cells * cells / (float)(SquareCells * SquareCells);
            c.sim.settings.maxCreatures = Mathf.Max(2, Mathf.RoundToInt(c.sim.settings.bodiesPerSquare * squares));
        }

        float ActiveArea(Tile t) { var w = t.sim.world; return w.activeW * w.activeH * w.CellArea; }

        /// <summary>Step 263: how many copies of each chunk (and of the tile) the world holds: the ground the tile's squares stand for over its own.</summary>
        void SetStandsFor(Tile top)
        {
            float sq = settings.worldCells / (float)Mathf.Max(1, map.size) * settings.cellSize;   // a painted square of the world, m
            float painted = Mathf.Max(1, top.squares.Count) * sq * sq;
            top.Pop.standsFor = Mathf.Max(1f, painted / ActiveArea(top));
            foreach (var r in top.rungs) r.Pop.standsFor = Mathf.Max(1f, painted / ActiveArea(r));
        }

        /// <summary>
        /// Step 255: once a year, the ladder of a tile and its chunks. The rooms measured on each are put together and sorted into
        /// rungs; species move to the chunk of their rung (bodies on the part of the tile a chunk covers go into it, the rest are
        /// then its copies; a chunk's bodies moving up are laid over the whole tile).
        /// </summary>
        public void UpdateLadder(Tile top)
        {
            if (top.rung >= 0 || !settings.scaleLadder) return;
            var rooms = new List<(SpeciesRoom room, Tile on)>();
            foreach (var r in top.Pop.rooms) rooms.Add((r, top));
            foreach (var c in top.rungs) foreach (var r in c.Pop.rooms) rooms.Add((r, c));
            var ladder = CreaturePopulation.BuildLadder(rooms.Select(x => x.room).ToList());
            int lower = ladder.Count(g => !g.top) - 1;   // rungs below the tile's own
            int tileCells = Mathf.Min(top.sim.world.activeW, top.sim.world.activeH);
            while (lower > 0 && ChunkCells(top, ladder[lower - 1].side) >= tileCells) lower--;   // a chunk as big as the tile is the tile
            // The chunks wanted: one per lower rung, smallest first.
            while (top.rungs.Count < lower) top.rungs.Add(MakeChunk(top, ChunkCells(top, ladder[top.rungs.Count].side)));
            for (int i = 0; i < lower; i++) SizeChunk(top.rungs[i], ChunkCells(top, ladder[i].side));
            foreach (var (room, on) in rooms)
            {
                int g = ladder.FindIndex(x => x.members.Contains(room));
                Tile want = g >= 0 && g < lower ? top.rungs[g] : top;
                if (want != on) MoveSpecies(room.species, on, want, top);
            }
            // Chunks no rung needs any more give their bodies back to the tile.
            for (int i = top.rungs.Count - 1; i >= Mathf.Max(0, lower); i--)
            {
                var c = top.rungs[i];
                foreach (var sp in c.Pop.species.Where(s => s.alive > 0).ToList()) MoveSpecies(sp, c, top, top);
                c.Pop.RemoveDead();
                top.rungs.RemoveAt(i);
            }
            top.Pop.RemoveDead();
            foreach (var c in top.rungs) c.Pop.RemoveDead();
            SetStandsFor(top);
            if (top.rungs.Count == 0) top.Pop.ClearCopies();
            else RelayCopies(top);
        }

        /// <summary>Moves a species' living bodies from one chunk of a ladder to another.</summary>
        void MoveSpecies(Species sp, Tile from, Tile to, Tile top)
        {
            var bodies = from.Pop.creatures.Where(c => !c.dead && !c.copy && from.Pop.SpeciesOf(c.form) == sp).ToList();
            if (bodies.Count == 0) return;
            var fw = from.sim.world; var tw = to.sim.world;
            float toW = tw.activeW * tw.cellSize, toH = tw.activeH * tw.cellSize, x0 = -tw.extent * 0.5f;
            float fromW = fw.activeW * fw.cellSize, fromH = fw.activeH * fw.cellSize;
            foreach (var c in from.Pop.creatures) if (c.copy && !c.dead && from.Pop.SpeciesOf(c.form) == sp) { c.dead = true; c.deathCause = CreaturePopulation.LeftCause; }
            if (fromW * fromH > toW * toH + 1f)
            {
                // Down to a smaller chunk: the bodies on the part of the ground it covers go in; the rest are its copies from now on.
                foreach (var c in bodies)
                {
                    var p = c.pos;
                    if (p.x - x0 < toW && p.y - x0 < toH) { to.Pop.MoveIn(c, from.Pop, p); rungMoves++; }
                    else { c.dead = true; c.deathCause = CreaturePopulation.LeftCause; }
                }
            }
            else
            {
                // Up to a bigger one: the chunk's bodies laid over the whole of it, as its copies were.
                int nx = Mathf.Max(1, Mathf.FloorToInt(toW / fromW)), nz = Mathf.Max(1, Mathf.FloorToInt(toH / fromH));
                foreach (var c in bodies)
                {
                    var src = c;
                    for (int iz = 0; iz < nz; iz++)
                    for (int ix = 0; ix < nx; ix++)
                    {
                        if (ix == 0 && iz == 0) continue;
                        var p = src.pos + new Vector2(ix * fromW, iz * fromH);
                        if (to.Pop.Bodies >= to.sim.settings.maxCreatures) break;
                        to.Pop.CloneIn(src, from.Pop, p);
                    }
                    to.Pop.MoveIn(src, from.Pop, src.pos);
                    rungMoves++;
                }
            }
        }

        /// <summary>Step 256: a tile's copies laid again from each of its chunks' newest frame, over the whole tile.</summary>
        void RelayCopies(Tile top)
        {
            top.Pop.ClearCopies();
            top.lastCopyDay = top.sim.Day;
            var tw = top.sim.world;
            float W = tw.activeW * tw.cellSize, H = tw.activeH * tw.cellSize, x0 = -tw.extent * 0.5f;
            foreach (var r in top.rungs)
            {
                var frame = r.saved.Newest;
                if (frame == null) { RecordFrame(r); frame = r.saved.Newest; }
                var rw = r.sim.world;
                float cw = rw.activeW * rw.cellSize, ch = rw.activeH * rw.cellSize;
                int nx = Mathf.CeilToInt(W / cw), nz = Mathf.CeilToInt(H / ch);
                foreach (var e in frame)
                {
                    if (e.body == null || e.body.form == null) continue;
                    float regrow = r.saved.regrow.TryGetValue(e.body.form, out var g) ? g : DefaultRegrow;
                    for (int iz = 0; iz < nz; iz++)
                    for (int ix = 0; ix < nx; ix++)
                    {
                        // The chunk's own square (ix = iz = 0) is the part of the tile it covers; the rest are copies of it.
                        var p = e.pos + new Vector2(ix * cw, iz * ch);
                        if (p.x - x0 >= W || p.y - x0 >= H) continue;
                        var copy = top.Pop.AddCopy(e.body, r.Pop, p, regrow);
                        copy.growth = copy.copyGrowth = e.growth; copy.heading = e.heading;
                    }
                }
            }
        }

        /// <summary>Step 256: the chunk's bodies now, kept as the frame of this month; how fast they grew back since the last frame.</summary>
        void RecordFrame(Tile r)
        {
            var sv = r.saved;
            int month = Mathf.FloorToInt(r.sim.Day / (EvolutionSim.DaysPerYear / 12f)) % 12;
            var prev = sv.Newest;
            var list = new List<SavedChunk.Entry>();
            foreach (var c in r.Pop.creatures) if (!c.dead) list.Add(new SavedChunk.Entry { body = c, pos = c.pos, growth = c.growth, heading = c.heading });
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

        /// <summary>Step 257: what the tile's bodies did to its copies today, handed down to each chunk as kg and kills per m² a day.</summary>
        void HandDown(Tile top, float days)
        {
            if (top.rungs.Count == 0 || days <= 0f) return;
            var p = top.Pop;
            float area = ActiveArea(top);
            foreach (var r in top.rungs) { r.saved.kgPerM2Day.Clear(); r.saved.killsPerM2Day.Clear(); }
            void Give(Dictionary<CreatureForm, float> got, bool kills)
            {
                foreach (var kv in got)
                {
                    var src = p.MirrorOf(kv.Key);
                    var r = top.rungs.FirstOrDefault(x => src != null && x.Pop.forms.Contains(src));
                    if (r == null) continue;
                    var d = kills ? r.saved.killsPerM2Day : r.saved.kgPerM2Day;
                    d[src] = (d.TryGetValue(src, out var o) ? o : 0f) + kv.Value / area / days;
                }
                got.Clear();
            }
            Give(p.copyKgEaten, false);
            Give(p.copyKilled, true);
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

        /// <summary>One day of a ladder's chunks (before their tiles run), and its frames.</summary>
        void ChunkDay(Tile r, float d)
        {
            ApplyPressure(r, d);
            r.Pop.RemoveDead();
            int m0 = Mathf.FloorToInt(r.sim.Day / (EvolutionSim.DaysPerYear / 12f));
            r.sim.Advance(d);
            if (Mathf.FloorToInt(r.sim.Day / (EvolutionSim.DaysPerYear / 12f)) != m0 || r.saved.Newest == null) RecordFrame(r);
        }

        /// <summary>A tile's copies are laid again once a month (step 256).</summary>
        void MaybeRelay(Tile top)
        {
            if (top.rungs.Count == 0) return;
            if (top.sim.Day - top.lastCopyDay >= CopyRelayDays || top.Pop.copyCount == 0) RelayCopies(top);
        }
    }
}
