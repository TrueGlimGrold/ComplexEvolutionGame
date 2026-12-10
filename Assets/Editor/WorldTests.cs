using System.Collections.Generic;
using System.Text;
using Evolution.Organism;
using Evolution.World;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>Checks on the world generator. Command line: -executeMethod Evolution.EditorTools.WorldTests.Run</summary>
    public static class WorldTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[WorldTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            var s = new WorldSettings();

            // Same seed -> same world; different seed -> different world.
            var a = WorldGenerator.Generate(s, 123);
            var b = WorldGenerator.Generate(s, 123);
            var c = WorldGenerator.Generate(s, 124);
            bool same = true, differs = false;
            for (int i = 0; i < a.CellCount; i++)
            {
                if (a.height[i] != b.height[i] || a.surface[i] != b.surface[i] || a.bedrock[i] != b.bedrock[i]) same = false;
                if (a.height[i] != c.height[i]) differs = true;
            }
            for (int i = 0; i < a.available.Length; i++) if (a.available[i] != b.available[i]) same = false;
            Check(same, "same seed gives the identical world");
            Check(differs, "a different seed gives a different world");

            // Values are sane.
            bool finite = true, nonNeg = true;
            foreach (var x in a.available) { if (float.IsNaN(x) || float.IsInfinity(x)) finite = false; if (x < 0f) nonNeg = false; }
            Check(finite, "all nutrient pools are finite");
            Check(nonNeg, "no nutrient pool is negative");

            // Variety across a few seeds: every main material appears somewhere.
            var seen = new bool[System.Enum.GetValues(typeof(GroundType)).Length];
            for (int seed = 1; seed <= 6; seed++)
            {
                var w = WorldGenerator.Generate(s, seed);
                for (int i = 0; i < w.CellCount; i++)
                {
                    seen[(int)w.Bedrock(i).type] = true;
                    if (w.Surface(i) != null) seen[(int)w.Surface(i).type] = true;
                    if (w.Water(i) != null) seen[(int)w.Water(i).type] = true;
                }
            }
            var missing = new StringBuilder();
            for (int i = 0; i < seen.Length; i++) if (!seen[i]) missing.Append((GroundType)i).Append(' ');
            Check(missing.Length == 0, "every ground type appears in 6 worlds" + (missing.Length > 0 ? " (missing: " + missing + ")" : ""));

            // Water fraction close to the setting.
            int sea = 0;
            for (int i = 0; i < a.CellCount; i++) if (a.feature[i] == CellFeature.Ocean) sea++;
            float seaFrac = sea / (float)a.CellCount;
            Check(Mathf.Abs(seaFrac - s.oceanFraction) < 0.12f, $"ocean fraction {seaFrac:0.00} is near the setting {s.oceanFraction:0.00}");

            // Chemistry shows up where expected.
            Check(MeanWhere(a, CellFeature.Ocean, Nutrient.Sodium) > MeanWhere(a, CellFeature.Land, Nutrient.Sodium), "the sea is saltier than ordinary land");

            // Taking nutrients and letting time pass refills toward equilibrium.
            int land = -1;
            for (int i = 0; i < a.CellCount; i++) if (a.feature[i] == CellFeature.Land) { land = i; break; }
            if (land >= 0)
            {
                float before = a.Available(land, Nutrient.Potassium);
                float took = a.Take(land, Nutrient.Potassium, before * 0.9f);
                float after = a.Available(land, Nutrient.Potassium);
                a.Step(360f * 20f);
                float refilled = a.Available(land, Nutrient.Potassium);
                Check(took > 0f && after < before && refilled > after, $"potassium taken ({before:0.####} -> {after:0.####}) refills over 20 years ({refilled:0.####})");
            }

            // Biomes: save/load round trip (to a throwaway name), every preset generates.
            var tb = new Biome { name = "__test biome__", description = "temporary" };
            tb.settings.oceanFraction = 0.61f; tb.settings.maxVolcanoes = 17; tb.settings.coldEdgeTemperature = -55f;
            BiomeLibrary.Save(tb);
            var lb = BiomeLibrary.Load(tb.name);
            BiomeLibrary.Delete(tb.name);
            Check(lb != null && lb.settings.oceanFraction == 0.61f && lb.settings.maxVolcanoes == 17 && lb.settings.coldEdgeTemperature == -55f
                  && lb.description == "temporary", "a biome saves and loads with its values");
            Check(!BiomeLibrary.Exists(tb.name), "a biome can be deleted");
            foreach (var preset in System.Linq.Enumerable.Select(EvolvingBiomes.All, BiomeLibrary.Starting))
            {
                var w = WorldGenerator.Generate(preset.settings, 3);
                sb.AppendLine($"  preset {preset.name}: " + Summarize(w).Split('\n')[1]);
                Check(AllFinite(w), $"preset \"{preset.name}\" generates finite values");
            }

            // Extremes: every slider at its minimum, then at its maximum (size kept small so it's quick).
            foreach (bool max in new[] { false, true })
            {
                var st = new WorldSettings();
                foreach (var fi in typeof(WorldSettings).GetFields())
                {
                    var r = (RangeAttribute)System.Attribute.GetCustomAttribute(fi, typeof(RangeAttribute));
                    if (r == null) continue;
                    float val = max ? r.max : r.min;
                    if (fi.FieldType == typeof(int)) fi.SetValue(st, (int)val); else fi.SetValue(st, val);
                }
                st.size = 64;
                bool ok;
                try { ok = AllFinite(WorldGenerator.Generate(st, 9)); }
                catch (System.Exception e) { ok = false; sb.AppendLine("    " + e); }
                Check(ok, $"all sliders at {(max ? "maximum" : "minimum")} still generate a valid world");
            }

            // Speed.
            foreach (int size in new[] { 128, 256, 512 })
            {
                var st = new WorldSettings { size = size, featureSize = 48f * size / 128f, volcanoRadius = 7f * size / 128f };
                var sw = System.Diagnostics.Stopwatch.StartNew();
                WorldGenerator.Generate(st, 5);
                sb.AppendLine($"  {size}x{size}: {sw.ElapsedMilliseconds} ms");
            }

            sb.AppendLine(Summarize(WorldGenerator.Generate(s, 1)));
            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }

        static bool AllFinite(WorldMap w)
        {
            foreach (var x in w.available) if (float.IsNaN(x) || float.IsInfinity(x) || x < 0f) return false;
            foreach (var x in w.height) if (float.IsNaN(x)) return false;
            foreach (var x in w.temperature) if (float.IsNaN(x)) return false;
            foreach (var x in w.soilWater) if (float.IsNaN(x)) return false;
            return true;
        }

        static float MeanWhere(WorldMap m, CellFeature f, Nutrient n)
        {
            double sum = 0; int k = 0;
            for (int i = 0; i < m.CellCount; i++) if (m.feature[i] == f) { sum += m.Available(i, n); k++; }
            return k == 0 ? 0f : (float)(sum / k);
        }

        /// <summary>A short text description of a generated world (moved here when the World scene was removed).</summary>
        static string Summarize(WorldMap m)
        {
            var sb = new StringBuilder();
            int n = m.CellCount;
            var counts = m.CountTopMaterials();
            sb.AppendLine($"Seed {m.seed}: {m.size}x{m.size} cells of {m.cellSize:0.##} m, sea level {m.seaLevel:0.0} m");
            sb.Append("Top materials: ");
            foreach (GroundType t in System.Enum.GetValues(typeof(GroundType)))
                if (counts.TryGetValue(t, out int k)) sb.Append($"{t} {k * 100f / n:0.#}%  ");
            sb.AppendLine();

            var feats = new int[System.Enum.GetValues(typeof(CellFeature)).Length];
            foreach (var f in m.feature) feats[(int)f]++;
            sb.Append("Features: ");
            for (int i = 0; i < feats.Length; i++) if (feats[i] > 0) sb.Append($"{(CellFeature)i} {feats[i] * 100f / n:0.#}%  ");
            sb.AppendLine();

            sb.AppendLine("Available on land, kg/m^2 (median / max):");
            foreach (var el in GroundMaterialLibrary.Elements)
            {
                var vals = new List<float>();
                for (int c = 0; c < n; c++) if (!m.IsWater(c)) vals.Add(m.Available(c, el));
                if (vals.Count == 0) continue;
                vals.Sort();
                sb.AppendLine($"  {el,-11} {vals[vals.Count / 2]:0.#####} / {vals[vals.Count - 1]:0.###}");
            }
            return sb.ToString();
        }
    }
}
