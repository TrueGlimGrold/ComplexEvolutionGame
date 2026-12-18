using System;
using System.Collections.Generic;
using System.Linq;
using Evolution.World;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>Step 203: what a save holds of a world run as biome tiles (inside the normal save file, next to the world's ground).</summary>
    [Serializable]
    public class TiledSave
    {
        /// <summary>The world's own settings (the game's settings when the tiles were made).</summary>
        public string settings;
        public float day;
        public int seed, founderTile, grown, immigrants, visits, slept, woken;
        public List<TileSave> tiles = new List<TileSave>();
        /// <summary>Phase 23: where each evolving biome stands, and Shifting's last kept version and years into its current try.</summary>
        public List<Evolution.World.BiomeLevel> levels = new List<Evolution.World.BiomeLevel>();
        public Evolution.World.BiomeLevel shiftKept;
        public int shiftYears, hardenings, shiftsKept, shiftsUndone;
        public bool Any => tiles != null && tiles.Count > 0;
    }

    [Serializable]
    public class TileSave
    {
        public string biome;
        public int lineage, seed, mapSeed, squaresW = 1, squaresH = 1;
        /// <summary>Phase 31: the kind of ground it stands for (-1: any, as in saves from before).</summary>
        public int groundClass = -1;
        /// <summary>Phase 31: a rung chunk's side in cells (0: a tile, sized by its squares), and the chunks of its smaller rungs (each a tile record as text).</summary>
        public int chunkCells;
        /// <summary>The side of the tile's ground in cells (0: 32, as in saves from before tiles had no largest size).</summary>
        public int groundCells;
        /// <summary>The cell size of its ground (0: the world's) and the side of its live part in cells (0: from its squares, as in older saves).</summary>
        public float cellSize;
        public int activeCells;
        public string[] rungs;
        /// <summary>Designer 2026-12-15: a chunk's variety, the blocks' scale it stands on plus one (0: an old save's chunk, on the tile's ground) and its relief.</summary>
        public int variety, blockLevel1;
        public float relief;
        public bool asleep, moversArrive, playerMade;
        public float wakePerDay;
        public int[] squares;
        /// <summary>The tile's own world and bodies: a population save as JSON (kept as text so a save never holds a save object).</summary>
        public string sim;
    }

    public partial class TiledWorld
    {
        public TiledSave ToSave(int seed)
        {
            var d = new TiledSave
            {
                settings = JsonUtility.ToJson(settings), day = Day, seed = seed, founderTile = tiles.IndexOf(founderTile),
                grown = grown, immigrants = immigrants, visits = visits, slept = slept, woken = woken,
            };
            foreach (var lv in levels.Values) d.levels.Add(lv.Clone());
            d.shiftKept = _shiftKept?.Clone(); d.shiftYears = _shiftYears; d.hardenings = hardenings; d.shiftsKept = shiftsKept; d.shiftsUndone = shiftsUndone;
            foreach (var t in tiles) d.tiles.Add(t.heldText != null ? JsonUtility.FromJson<TileSave>(t.heldText) : SaveTile(t));
            return d;
        }

        static TileSave SaveTile(Tile t) => new TileSave
        {
            biome = t.biome, lineage = t.lineage, seed = t.seed, mapSeed = t.mapSeed, squaresW = t.squaresW, squaresH = t.squaresH, groundClass = t.groundClass,
            asleep = t.asleep, wakePerDay = t.wakePerDay, moversArrive = t.Pop.moversArrive, playerMade = t.playerMade, squares = t.squares.ToArray(),
            sim = JsonUtility.ToJson(t.sim.ToSave()),
            chunkCells = t.rung >= 0 ? t.sim.world.activeW : 0,
            groundCells = t.sim.world.size,
            cellSize = t.sim.world.cellSize,
            activeCells = t.sim.world.activeW,
            rungs = t.rungs.Select(c => c.heldText ?? JsonUtility.ToJson(SaveTile(c))).ToArray(),   // (a layer kept as seeds is its record already)
            variety = t.variety, blockLevel1 = t.blockLevel + 1, relief = t.relief,
        };

        /// <summary>Measures keeping each piece of a ladder as text and making it again: per layer, the text size and the time each way (for tests).</summary>
        public string MeasureHold(Tile top)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var layer in Scales(top))
                foreach (var r in layer)
                {
                    if (r == top || r.sim == null) continue;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    string json = JsonUtility.ToJson(SaveTile(r));
                    long save = sw.ElapsedMilliseconds; sw.Restart();
                    var n = LoadTile(JsonUtility.FromJson<TileSave>(json), tiles[0].Pop);
                    long load = sw.ElapsedMilliseconds;
                    sb.AppendLine($"     layer {BlockLevelOf(SideOf(r)) + 1} variety {r.variety}: {r.Pop.Bodies} bodies, {r.Pop.forms.Count} forms, text {json.Length / 1024} KB, save {save} ms, load {load} ms");
                }
            return sb.ToString();
        }

        /// <summary>A tile back from its record (its ground made again from its map seed).</summary>
        Tile LoadTile(TileSave r, Evolution.Creatures.CreaturePopulation shareTrials = null)
        {
            var ts = TileSettings(r.biome);
            ts.worldCells = r.groundCells > 0 ? r.groundCells : SquareCells * MaxSquares;   // (its ground as big as when it was saved)
            if (r.cellSize > 0f) ts.cellSize = r.cellSize;
            ts.mapOverride = TileGround(ts, r.biome, r.mapSeed, r.groundCells > 0, r.blockLevel1 - 1, r.variety, r.relief > 0f ? r.relief : 1f);   // (a save from before keeps its old ground)
            var ps = JsonUtility.FromJson<PopulationSave>(r.sim);
            {
                // Its ground as the record says (made again bigger, or with other cells, it differs from the population's own save).
                var own = JsonUtility.FromJson<SimSettings>(ps.settings);
                own.worldCells = ts.worldCells; own.cellSize = ts.cellSize; own.chunkCells = ts.chunkCells;
                ps.settings = JsonUtility.ToJson(own);
            }
            var sim = EvolutionSim.FromSave(ps, ts, shareTrials);
            ApplyLevel(sim.settings, r.biome);   // Phase 23: the save holds the level it was saved at; the tile is at its biome's level now
            var t = new Tile { biome = r.biome, lineage = r.lineage, seed = r.seed, mapSeed = r.mapSeed, sim = sim, squaresW = r.squaresW, squaresH = r.squaresH,
                               asleep = r.asleep, wakePerDay = r.wakePerDay, playerMade = r.playerMade, groundClass = r.groundClass,
                               variety = r.variety, blockLevel = r.blockLevel1 - 1, relief = r.relief > 0f ? r.relief : 1f };
            t.squares.AddRange(r.squares ?? new int[0]);
            t.Pop.moversArrive = r.moversArrive;
            t.sim.world.KeepGround();
            int aw = r.activeCells > 0 ? r.activeCells : t.squaresW * SquareCells, ah = r.activeCells > 0 ? r.activeCells : t.squaresH * SquareCells;
            t.sim.world.SetTile(aw, ah);
            t.sim.settings.maxCreatures = r.activeCells > 0 ? MaxFor(t, aw, ah) : t.sim.settings.bodiesPerSquare * t.Squares;
            t.formsSeen = t.Pop.FormsMade;
            if (r.rungs != null)
                foreach (var json in r.rungs)
                {
                    var cr = JsonUtility.FromJson<TileSave>(json);
                    var c = LoadTile(cr, shareTrials ?? t.Pop);   // (its chunks take the trials its tile already ran: their founders)
                    c.rung = t.rungs.Count; c.top = t; c.saved = new SavedChunk();
                    SizeChunk(c, Mathf.Max(1, cr.chunkCells));
                    c.sim.SkipDays(t.sim.Day - c.sim.Day);
                    t.rungs.Add(c);
                }
            return t;
        }

        /// <summary>Measured abilities are not saved: every living form measures itself again, now, before anything moves (with
        /// several tiles sharing one world's trial pace, waiting for them would leave bodies unable to move for weeks).</summary>
        void MeasureNow()
        {
            var owner = tiles[0].Pop;
            owner.trials.Pump(int.MaxValue, double.MaxValue); owner.abilityTrials.Pump(int.MaxValue, double.MaxValue);
        }


        /// <summary>Designer 2026-12-16: keeps the biome's version as it is now (the evolution scene keeps its first version at once).</summary>
        public void SaveVersion(string biome) => KeepLevel(biome);

        /// <summary>
        /// Designer 2026-12-16, the world scene: a world painted from kept biomes. Each painted biome (its key: the kept biome's file name)
        /// gets one tile, made from its save: its ground, ladder and bodies as they were kept, shown on all of its squares. Their calendars
        /// are set to the latest of them, so bodies crossing between them meet at one time of year.
        /// </summary>
        public static TiledWorld FromBiomeSaves(SimSettings s, RegionMap map, int seed, Dictionary<string, TiledSave> saves)
        {
            var tw = new TiledWorld(s, map, seed, true);
            var byBiome = new Dictionary<string, List<int>>();
            for (int i = 0; i < tw.map.cells.Length; i++)
            {
                string b = tw.map.BiomeAt(i % tw.map.size, i / tw.map.size);
                if (!byBiome.TryGetValue(b, out var l)) byBiome[b] = l = new List<int>();
                l.Add(i);
            }
            foreach (var kv in byBiome.OrderBy(kv => kv.Key))
            {
                if (!saves.TryGetValue(kv.Key, out var save) || save.tiles.Count == 0) continue;
                var r = JsonUtility.FromJson<TileSave>(JsonUtility.ToJson(save.tiles[0]));   // (a copy: the save stays as it was)
                Rename(r, kv.Key);
                r.squares = kv.Value.ToArray();
                var t = tw.LoadTile(r);
                t.Pop.moversArrive = false;
                tw.tiles.Add(t);
            }
            if (tw.tiles.Count == 0) throw new System.ArgumentException("None of the painted biomes could be read.");
            float day = tw.tiles.Max(t => t.sim.Day);
            foreach (var t in tw.tiles)
            {
                foreach (var c in t.rungs) c.sim.SkipDays(day - c.sim.Day);
                t.sim.SkipDays(day - t.sim.Day);
            }
            tw.Day = day;
            tw.founderTile = tw.tiles[0];
            for (int i = 1; i < tw.tiles.Count; i++) tw.tiles[i].Pop.ShareTrials(tw.tiles[0].Pop);
            foreach (var t in tw.tiles) { foreach (var c in t.rungs) c.Pop.ShareTrials(tw.tiles[0].Pop); tw.SetStandsFor(t); }
            return tw;
        }

        /// <summary>A tile record (and its chunks') under another biome key.</summary>
        static void Rename(TileSave r, string key)
        {
            r.biome = key;
            if (r.rungs == null) return;
            for (int i = 0; i < r.rungs.Length; i++)
            {
                var c = JsonUtility.FromJson<TileSave>(r.rungs[i]);
                Rename(c, key);
                r.rungs[i] = JsonUtility.ToJson(c);
            }
        }

        /// <summary>The tiles back from a save; <paramref name="worldSettings"/> receives the world's settings and is the tiles' parent.</summary>
        public static TiledWorld FromSave(TiledSave d, SimSettings worldSettings)
        {
            if (!string.IsNullOrEmpty(d.settings)) JsonUtility.FromJsonOverwrite(d.settings, worldSettings);
            var tw = new TiledWorld(worldSettings, worldSettings.regions, d.seed, true)
            {
                Day = d.day, grown = d.grown, immigrants = d.immigrants, visits = d.visits, slept = d.slept, woken = d.woken,
            };
            // Levels first: a tile of an evolving biome is made at its level.
            if (d.levels != null) foreach (var lv in d.levels) if (!string.IsNullOrEmpty(lv?.biome)) tw.levels[lv.biome] = lv.Clone();
            tw._shiftKept = string.IsNullOrEmpty(d.shiftKept?.biome) ? null : d.shiftKept.Clone();
            tw._shiftYears = d.shiftYears; tw.hardenings = d.hardenings; tw.shiftsKept = d.shiftsKept; tw.shiftsUndone = d.shiftsUndone;
            foreach (var r in d.tiles) tw.tiles.Add(tw.LoadTile(r));
            tw.founderTile = tw.tiles[Mathf.Clamp(d.founderTile, 0, tw.tiles.Count - 1)];
            for (int i = 1; i < tw.tiles.Count; i++) tw.tiles[i].Pop.ShareTrials(tw.tiles[0].Pop);
            foreach (var t in tw.tiles) { foreach (var c in t.rungs) c.Pop.ShareTrials(tw.tiles[0].Pop); tw.SetStandsFor(t); }
            tw.MeasureNow();
            return tw;
        }

        /// <summary>The painted square under a point of the world (index z * size + x), or -1 off the map.</summary>
        public int SquareAt(Vector2 p, float worldExtent)
        {
            int n = map.size;
            float sq = worldExtent / n;
            int x = Mathf.FloorToInt((p.x + worldExtent * 0.5f) / sq), z = Mathf.FloorToInt((p.y + worldExtent * 0.5f) / sq);
            return x < 0 || z < 0 || x >= n || z >= n ? -1 : z * n + x;
        }

        public Tile TileOf(int square) => square < 0 ? null : tiles.FirstOrDefault(t => t.squares.Contains(square));

        /// <summary>
        /// Step 207: the player places or edits a body on a painted square, so that square splits off as its own lineage: a copy of
        /// its tile (same ground and bodies, evolving on its own from now on) shown on that square alone. A tile shown on only that
        /// square is already its own. Returns the square's tile and where the point falls on it.
        /// </summary>
        public Tile SplitSquare(Vector2 worldPoint, float worldExtent, out Vector2 tilePoint)
        {
            tilePoint = worldPoint;
            int q = SquareAt(worldPoint, worldExtent);
            var t = TileOf(q);
            if (t == null) return null;
            if (t.squares.Count > 1)
            {
                var r = SaveTile(t);
                r.squares = new[] { q };
                r.asleep = false;
                r.lineage = tiles.Where(o => o.biome == t.biome).Max(o => o.lineage) + 1;
                var copy = LoadTile(r, tiles[0].Pop);
                copy.Pop.ShareTrials(tiles[0].Pop);
                foreach (var c in copy.rungs) c.Pop.ShareTrials(tiles[0].Pop);
                t.squares.Remove(q);
                tiles.Add(copy);
                MeasureNow();
                t = copy;
            }
            t.asleep = false;
            t.playerMade = true;
            // The point's place on the tile: its offset in the square, wrapped onto the tile (the square shows the tile unshifted after a split).
            float sq = worldExtent / map.size;
            var w = t.sim.world;
            float sx = w.activeW * w.cellSize, sz = w.activeH * w.cellSize, x0 = -w.extent * 0.5f;
            float lx = (worldPoint.x + worldExtent * 0.5f) - (q % map.size) * sq, lz = (worldPoint.y + worldExtent * 0.5f) - (q / map.size) * sq;
            tilePoint = new Vector2(x0 + Mod(lx, sx), x0 + Mod(lz, sz));
            return t;
        }

        static float Mod(float a, float m) { float r = a % m; return r < 0f ? r + m : r; }
    }
}
