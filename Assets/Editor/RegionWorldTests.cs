using System.Text;
using Evolution.Sim;
using Evolution.World;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Designer tool 3, painted worlds: a world painted from two biomes builds, each side keeps its biome's climate, the
    /// border is blended (no cliff along it), the same paint and seed give the same world, and life runs on it.
    /// </summary>
    public static class RegionWorldTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[RegionWorldTests]\n");
            bool ok = true;
            void Check(bool c, string what) { sb.AppendLine((c ? "  PASS " : "  FAIL ") + what); ok &= c; }
            // Two test biomes (the shipped ones are the evolving biomes, which all start as paradises): one 25 C colder, one drier.
            const string Cold = "Test cold region", Dry = "Test dry region";
            { var c = BiomeLibrary.Starting(BiomeLibrary.StarterFirst); c.name = Cold; c.settings.coldEdgeTemperature = -5f; c.settings.warmEdgeTemperature = 3f; BiomeLibrary.Save(c); }   // (explicit: paradise is 37 C since 2026-12-14)
            { var d = BiomeLibrary.Starting(EvolvingBiomes.ParadiseDry); d.name = Dry; d.settings.coldEdgeTemperature = 20f; d.settings.warmEdgeTemperature = 36f; BiomeLibrary.Save(d); }

            var r = new RegionMap(8, "");
            for (int z = 0; z < 8; z++) for (int x = 4; x < 8; x++) r.Paint(x, z, Cold);
            var s = new SimSettings { worldCells = 128, regions = r };
            var w = new SimWorld(s, 7);
            var m = w.map;
            int n = m.size;
            float tl = 0f, tr = 0f; int cl = 0, cr = 0;
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
            {
                if (x < n / 4) { tl += m.temperature[z * n + x]; cl++; }
                else if (x >= n * 3 / 4) { tr += m.temperature[z * n + x]; cr++; }
            }
            tl /= cl; tr /= cr;
            sb.AppendLine($"  mean temperature: temperate side {tl:0.0} C, frozen side {tr:0.0} C");
            Check(tl > tr + 3f, "each side keeps its biome's climate");

            float worstBorder = 0f, worstElsewhere = 0f;
            for (int z = 0; z < n; z++) for (int x = 1; x < n; x++)
            {
                float d = Mathf.Abs(m.SurfaceHeight(z * n + x) - m.SurfaceHeight(z * n + x - 1));
                if (Mathf.Abs(x - n / 2) <= 2) worstBorder = Mathf.Max(worstBorder, d); else worstElsewhere = Mathf.Max(worstElsewhere, d);
            }
            sb.AppendLine($"  steepest step: at the border {worstBorder:0.00} m, elsewhere {worstElsewhere:0.00} m");
            Check(worstBorder <= Mathf.Max(1f, worstElsewhere), "the border is blended (no cliff along it)");

            var w2 = new SimWorld(s, 7);
            bool same = true;
            for (int i = 0; i < m.CellCount; i++) if (m.height[i] != w2.map.height[i] || m.surface[i] != w2.map.surface[i]) { same = false; break; }
            Check(same, "the same paint and seed give the same world");

            var one = new SimWorld(new SimSettings { worldCells = 128, regions = new RegionMap(8, "") }, 7);
            var plain = new SimWorld(new SimSettings { worldCells = 128 }, 7);
            bool samePlain = true;
            for (int i = 0; i < one.map.CellCount; i++) if (one.map.height[i] != plain.map.height[i]) { samePlain = false; break; }
            Check(samePlain, "a map painted with one biome is the plain biome world");

            // Three seeds, two must thrive: since adulthood is by age with a full adult's upkeep (2026-12-12), a 10-year world often
            // passes through a bottleneck in years 3-4, and whether one seed comes back from it is luck (DiagRegion, 2026-12-15).
            EvolutionSim sim = null; int thriving = 0; string counts = "";
            for (int seed = 1; seed <= 3; seed++)
            {
                (sim, _) = VisualsTests.World(seed, 10, x => { x.worldCells = 128; x.regions = r.Clone(); });
                counts += $" {sim.creatures.creatures.Count}";
                if (sim.creatures.creatures.Count > 20) thriving++;
            }
            sb.AppendLine($"  after 10 years (seeds 1-3):{counts} bodies");
            Check(thriving >= 2, "life runs on a painted world (at least 2 of 3 seeds over 20 bodies)");

            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "painted_world_test.json");
            PopulationFile.Save(sim, path, null);
            var back = EvolutionSim.FromSave(PopulationFile.Read(path), new SimSettings());
            System.IO.File.Delete(path);
            bool sameBack = back.world.map != null && back.world.map.CellCount == sim.world.map.CellCount;
            if (sameBack) for (int i = 0; i < sim.world.map.CellCount; i++) if (back.world.map.height[i] != sim.world.map.height[i]) { sameBack = false; break; }
            Check(sameBack && back.settings.regions != null && back.settings.regions.Painted, "a saved painted world loads as the same world");

            // Whole games (step 5): the biomes are kept in the save, so the world comes back even if a biome file is gone.
            var (g, _) = VisualsTests.World(3, 2, x => { x.worldCells = 64; x.biome = Dry; var rm = new RegionMap(4, Dry); rm.Paint(0, 0, Cold); rm.Paint(1, 0, Cold); x.regions = rm; });
            string gp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "whole_game_test.json");
            PopulationFile.Save(g, gp, null);
            string text = System.IO.File.ReadAllText(gp).Replace(Dry, "No Such Biome").Replace(Cold, "Gone Too");
            System.IO.File.WriteAllText(gp, text);
            var gb = EvolutionSim.FromSave(PopulationFile.Read(gp), new SimSettings());
            System.IO.File.Delete(gp);
            bool sameWorld = gb.world.map.CellCount == g.world.map.CellCount;
            if (sameWorld) for (int i = 0; i < g.world.map.CellCount; i++) if (gb.world.map.height[i] != g.world.map.height[i] || gb.world.map.surface[i] != g.world.map.surface[i]) { sameWorld = false; break; }
            Check(sameWorld, "a saved game keeps its biomes: the same world loads with the biome files gone");
            Check(gb.creatures.creatures.Count == g.creatures.creatures.Count, $"and the same life ({gb.creatures.creatures.Count} bodies)");
            for (int d = 0; d < 360; d++) { g.Advance(1f); gb.Advance(1f); }
            Check(gb.creatures.creatures.Count > 0, $"and it runs on (a loaded game draws fresh random numbers, so it isn't step-for-step the same): a year later {g.creatures.creatures.Count}/{gb.creatures.creatures.Count} bodies");

            BiomeLibrary.Delete(Cold); BiomeLibrary.Delete(Dry);
            sb.AppendLine(ok ? "  ALL PASSED" : "  SOME FAILED");
            Debug.Log(sb.ToString());
        }
    }
}
