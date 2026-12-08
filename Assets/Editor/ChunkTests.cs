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

            // ---- a running world, chunk by chunk (Phase 19: a chunk's record is its soil and carcasses) ----
            var s = new SimSettings();
            var sim = EvolutionSim.NewWorld(s, 7);
            for (int d = 0; d < 3 * 360; d++) sim.Advance(1f);
            var world = sim.world;
            int alive0 = sim.creatures.creatures.Count;
            int target = world.ChunkIndexClamped(sim.creatures.creatures.Count > 0 ? sim.creatures.creatures[0].pos : Vector2.zero);
            Check(world.HasNutrients, $"the test world has soil ({alive0} bodies after {sim.Day / 360f:0.0} years)");

            var rec = sim.SaveChunk(target);
            Check(rec.soil.Length == Evolution.World.WorldMap.ElementCount * 32 * 32, $"a chunk's record holds its own soil ({rec.soil.Length} pools) and carcasses ({rec.carcasses.Count})");
            string json = JsonUtility.ToJson(rec);
            var back = JsonUtility.FromJson<ChunkSave>(json);
            Check(back.soil.SequenceEqual(rec.soil) && back.carcasses.Count == rec.carcasses.Count, $"and is a record of its own on disk ({json.Length / 1024f:0} kB)");

            for (int d = 0; d < 360; d++) sim.Advance(1f);
            float soilMid = world.SoilOf(target).Sum();
            float[] otherBefore = world.SoilOf((target + 1) % world.Chunks.Length);
            sim.LoadChunk(back);
            Check(Mathf.Abs(world.SoilOf(target).Sum() - rec.soil.Sum()) < 1e-3f * Mathf.Max(1f, rec.soil.Sum()) && world.SoilOf((target + 1) % world.Chunks.Length).SequenceEqual(otherBefore),
                  $"loading that chunk alone a year later brings back its soil ({soilMid:0.00} -> {world.SoilOf(target).Sum():0.00}, saved {rec.soil.Sum():0.00}) and leaves the others alone");
            bool runs = true;
            try { for (int d = 0; d < 60; d++) sim.Advance(1f); } catch (System.Exception e) { runs = false; sb.AppendLine("       " + e); }
            Check(runs, $"the world runs on after a chunk is swapped ({sim.creatures.creatures.Count} bodies)");

            // ---- the whole save is made of chunk records ----
            string path = Path.Combine(Path.GetTempPath(), "evolution_chunk_test.json");
            PopulationFile.Save(sim, path);
            var data = JsonUtility.FromJson<PopulationSave>(File.ReadAllText(path));
            Check(data.version == PopulationSave.CurrentVersion && data.chunks.Count == world.Chunks.Length,
                  $"a save keeps one record per chunk (version {data.version}, {data.chunks.Count} chunks)");
            var loaded = PopulationFile.Load(path);
            world.CatchUpAll();
            double soilA = world.map.available.Sum(), soilB = loaded.world.map.available.Sum();
            Check(loaded.creatures.creatures.Count == sim.creatures.creatures.Count && System.Math.Abs(soilA - soilB) < 1e-4 * soilA,
                  $"and loads back whole ({loaded.creatures.creatures.Count} bodies, soil {soilB:0.0} vs {soilA:0.0})");

            // An old (version 3) save, with soil for the whole world, still loads; it had trees, so the rooted founders are planted again.
            data.version = 3;
            data.carcasses = data.chunks.SelectMany(k => k.carcasses).ToList();
            data.soil = (float[])world.map.available.Clone();
            data.chunks.Clear();
            File.WriteAllText(path, JsonUtility.ToJson(data));
            var old = PopulationFile.Load(path);
            Check(old.creatures.creatures.Count > sim.creatures.creatures.Count && System.Math.Abs(old.world.map.available.Sum() - soilA) < 1e-4 * soilA,
                  $"an older save without chunk records still loads, with the rooted founders planted again ({sim.creatures.creatures.Count} -> {old.creatures.creatures.Count} bodies)");
            File.Delete(path);

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
