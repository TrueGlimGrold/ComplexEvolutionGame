using System.IO;
using System.Linq;
using System.Text;
using Evolution.Sim;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 17 (roadmap step 164): the world is made of whole chunks, each stepped and saved on its own and loadable on its
    /// own. More steps of the phase add their checks here.
    /// </summary>
    public static class ChunkTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[ChunkTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }
            var assets = TreeSceneSetup.EnsureAssets();

            // ---- the layout ----
            {
                var w = new SimWorld(new SimSettings(), 3);
                Check(w.size == 64 && w.ChunkSide == 2 && w.Chunks.Length == 4 && w.Chunks.All(k => k.cellsX == 32 && k.cellsZ == 32),
                      $"the default 64 m world is 2 × 2 chunks of 32 × 32 m ({w.ChunkSide} × {w.ChunkSide}, {w.ChunkCells} cells a side)");
                var odd = new SimWorld(new SimSettings { worldCells = 70 }, 3);
                Check(odd.size == 96 && odd.ChunkSide == 3, $"a size that isn't whole chunks is rounded up (70 -> {odd.size} cells, {odd.ChunkSide} × {odd.ChunkSide} chunks)");
                var big = new SimWorld(new SimSettings { worldCells = 256, chunkCells = 16 }, 3);
                Check(big.ChunkSide == 16, $"the chunk size is a setting (256 m world in 16 m chunks: {big.ChunkSide} × {big.ChunkSide})");

                int bad = 0;
                var counts = new int[w.Chunks.Length];
                for (int c = 0; c < w.CellCount; c++)
                {
                    int ch = w.ChunkOfCell[c];
                    counts[ch]++;
                    if (!w.Chunks[ch].Contains(w.CellCenter(c)) || w.ChunkIndexAt(w.CellCenter(c)) != ch) bad++;
                }
                var cells = new System.Collections.Generic.List<int>();
                w.CellsOf(1, cells);
                Check(bad == 0 && counts.All(n => n == 32 * 32) && cells.Count == 32 * 32 && cells.All(c => w.ChunkOfCell[c] == 1),
                      "every cell belongs to exactly one chunk, which holds it in its bounds");
                Check(w.ChunkAt(new Vector2(-10f, -10f))?.index == 0 && w.ChunkAt(new Vector2(10f, 10f))?.index == 3 && w.ChunkAt(new Vector2(99f, 0f)) == null,
                      "points find their chunk (none outside the world)");
            }

            // ---- a running world, chunk by chunk ----
            var s = new SimSettings();
            var sim = new EvolutionSim(s, new Evolution.Tree.TreeGenome(), assets.roots, assets.bark, assets.leaves, 7);
            for (int d = 0; d < 30 * 360 && sim.trees.Count(t => !t.dead) < 60; d++) sim.Advance(1f);
            var world = sim.world;
            int[] perChunk() { var a = new int[world.Chunks.Length]; foreach (var t in sim.trees) if (!t.dead) a[world.ChunkOfCell[t.cell]]++; return a; }
            var before = perChunk();
            int target = System.Array.IndexOf(before, before.Max());
            Check(world.HasNutrients, $"the test world has soil ({sim.trees.Count} trees after {sim.Day / 360f:0.0} years; per chunk {string.Join(" ", before)})");

            var rec = sim.SaveChunk(target);
            Check(rec.trees.Count == before[target] && rec.soil.Length == Evolution.World.WorldMap.ElementCount * 32 * 32,
                  $"a chunk's record holds its own trees ({rec.trees.Count}) and soil ({rec.soil.Length} pools)");
            string json = JsonUtility.ToJson(rec);
            var back = JsonUtility.FromJson<ChunkSave>(json);
            Check(back.trees.Count == rec.trees.Count && back.soil.SequenceEqual(rec.soil), $"and is a record of its own on disk ({json.Length / 1024f:0} kB)");

            for (int d = 0; d < 360; d++) sim.Advance(1f);
            var mid = perChunk();
            float soilMid = world.SoilOf(target).Sum();
            int restored = sim.LoadChunk(back);
            var after = perChunk();
            bool othersSame = Enumerable.Range(0, after.Length).All(ch => ch == target || after[ch] == mid[ch]);
            Check(after[target] == restored && restored >= rec.trees.Count * 0.9f && othersSame,
                  $"loading that chunk alone a year later brings back its trees ({mid[target]} -> {after[target]}, saved {rec.trees.Count}) and leaves the others alone ({string.Join(" ", mid)} -> {string.Join(" ", after)})");
            Check(Mathf.Abs(world.SoilOf(target).Sum() - rec.soil.Sum()) < 1e-3f * Mathf.Max(1f, rec.soil.Sum()),
                  $"…and its soil ({soilMid:0.00} -> {world.SoilOf(target).Sum():0.00}, saved {rec.soil.Sum():0.00})");
            bool runs = true;
            try { for (int d = 0; d < 60; d++) sim.Advance(1f); } catch (System.Exception e) { runs = false; sb.AppendLine("       " + e); }
            Check(runs, $"the world runs on after a chunk is swapped ({sim.trees.Count} trees)");

            // ---- the whole save is made of chunk records ----
            string path = Path.Combine(Path.GetTempPath(), "evolution_chunk_test.json");
            PopulationFile.Save(sim, path);
            var data = JsonUtility.FromJson<PopulationSave>(File.ReadAllText(path));
            Check(data.version >= 4 && data.chunks.Count == world.Chunks.Length && data.trees.Count == 0 && data.chunks.Sum(k => k.trees.Count) == sim.trees.Count,
                  $"a save keeps one record per chunk (version {data.version}, {data.chunks.Count} chunks, {data.chunks.Sum(k => k.trees.Count)} trees)");
            var loaded = PopulationFile.Load(path);
            world.CatchUpAll();
            double soilA = world.map.available.Sum(), soilB = loaded.world.map.available.Sum();
            Check(loaded.trees.Count == sim.trees.Count && System.Math.Abs(soilA - soilB) < 1e-4 * soilA,
                  $"and loads back whole ({loaded.trees.Count} trees, soil {soilB:0.0} vs {soilA:0.0})");

            // An old (version 3) save, with soil and trees for the whole world, still loads.
            data.version = 3;
            data.trees = data.chunks.SelectMany(k => k.trees).ToList();
            data.carcasses = data.chunks.SelectMany(k => k.carcasses).ToList();
            data.soil = (float[])world.map.available.Clone();
            data.chunks.Clear();
            File.WriteAllText(path, JsonUtility.ToJson(data));
            var old = PopulationFile.Load(path);
            Check(old.trees.Count == sim.trees.Count && System.Math.Abs(old.world.map.available.Sum() - soilA) < 1e-4 * soilA,
                  $"an older save without chunk records still loads ({old.trees.Count} trees)");
            File.Delete(path);

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
