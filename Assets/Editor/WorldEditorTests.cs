using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Organism;
using Evolution.Sim;
using Evolution.World;
using Evolution.WorldEditing;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Designer tools, the World Editor (Evolution > Run World Editor Test): editing cells, cell types, caves and overhangs,
    /// gases and climate, saving and reopening designs, saving a design as a biome whose worlds have the same kinds of things
    /// in a new layout, and the biome's sky and air reaching the simulation. Files it saves are named "ZZ Test ..." and removed.
    /// </summary>
    public static class WorldEditorTests
    {
        const string Name = "ZZ Test Design", BiomeName = "ZZ Test Biome";

        public static void Run()
        {
            var sb = new StringBuilder("[WorldEditorTests]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }
            try { Body(Check); }
            finally
            {
                BiomeLibrary.Delete(BiomeName);
                string d = Path.Combine(BiomeDesign.Folder, Name + ".design.json");
                if (File.Exists(d)) File.Delete(d);
                CellTypeLibrary.Delete("ZZ Test Type");
            }
            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }

        static void Body(System.Action<bool, string> Check)
        {
            // ---- starting a design ----
            var biome = BiomeLibrary.Starting(BiomeLibrary.StarterFirst); biome.settings.caves = 0.9f;   // Paradise (water), with plenty of caves
            var s = WorldEditSession.FromBiome(biome, 3, 64);
            var m = s.map;
            Check(m.size == 64 && s.caves != null && s.caves.OpenCount() > 0,
                  $"a design starts from a biome, caves and all ({s.Summary()})");
            var flat = WorldEditSession.NewFlat(32, GroundType.Basalt, GroundType.Clay, 3f);
            Check(flat.map.height.All(h => h == 3f) && flat.map.Bedrock(5).type == GroundType.Basalt && flat.map.Surface(5).type == GroundType.Clay && flat.map.Available(5, Nutrient.Phosphorus) > 0f,
                  "or from a flat sheet of chosen ground (its nutrient pools come from that ground)");

            // ---- heights, with undo ----
            int centre = 32 * 64 + 32;
            float before = m.height[centre], edge = m.height[centre + 3];
            s.BeginChange();
            s.Raise(centre, 3f, 2f);
            Check(Mathf.Abs(m.height[centre] - before - 2f) < 1e-4f && m.height[centre + 3] - edge < 2f && m.height[centre + 3] > edge,
                  $"raising lifts the middle of the brush most ({before:0.00} -> {m.height[centre]:0.00} m; 3 cells out +{m.height[centre + 3] - edge:0.00} m)");
            s.Undo();
            Check(m.height[centre] == before && m.height[centre + 3] == edge, "undo puts it back exactly");
            s.Redo();
            Check(Mathf.Abs(m.height[centre] - before - 2f) < 1e-4f, "and redo does it again");
            s.BeginChange();
            s.Flatten(centre, 2f, 5f, 1f);
            Check(m.height[centre] == 5f && m.height[centre + 1] == 5f, "flatten sets the brushed ground to a height");
            float spread0 = Spread(m, centre, 4);
            s.Smooth(centre, 4f, 1f);
            Check(Spread(m, centre, 4) < spread0, $"smooth evens out the bumps (spread {spread0:0.00} -> {Spread(m, centre, 4):0.00} m)");
            s.SetHeight(centre, 9f);
            Check(m.height[centre] == 9f && m.slope[centre] > 30f, $"a cell's height can be typed in, and its slope follows ({m.slope[centre]:0}°)");

            // ---- cell types ----
            var granite = GroundMaterialLibrary.Create(GroundType.Granite);
            var t = s.NewTypeFrom(granite);
            Check(t.name.Contains("rock") && t.Kind == GroundKind.Bedrock, $"a new cell type copies a material and gets a name from its values (\"{t.name}\")");
            t.hardness = 9f; t.Set(Nutrient.Phosphorus, 60f);
            string suggested = CellTypeLibrary.SuggestName(t);
            Check(suggested.StartsWith("Very hard") && suggested.Contains("phosphorus-rich"), $"its suggested name follows its values (\"{suggested}\")");
            t.name = s.UniqueName("Glowstone");
            s.TypeChanged(t);
            int cell = 10 * 64 + 10;
            float pBefore = m.Available(cell, Nutrient.Phosphorus);
            s.BeginChange();
            s.PaintType(cell, 3f, PaintLayer.Bedrock, t.name);
            s.PaintType(cell, 3f, PaintLayer.Surface, null);   // bare rock, so the new rock is what roots meet
            m = s.map;
            Check(m.Bedrock(cell).Name == "Glowstone" && m.Bedrock(cell).hardness == 9f && m.Surface(cell) == null,
                  "it can be painted onto cells (here as bedrock, the loose layer stripped to bare rock)");
            Check(m.Available(cell, Nutrient.Phosphorus) > pBefore * 3f,
                  $"and the cells get its chemistry (phosphorus {pBefore:0.0000} -> {m.Available(cell, Nutrient.Phosphorus):0.0000} kg/m²)");
            t.Set(Nutrient.Phosphorus, 120f);
            float p1 = m.Available(cell, Nutrient.Phosphorus);
            s.TypeChanged(t);
            Check(s.map.Available(cell, Nutrient.Phosphorus) > p1 * 1.5f, "changing the type changes every cell made of it");
            Check(CellTypeLibrary.Save(t.Clone()) != null && CellTypeLibrary.List().Contains("Glowstone"), "cell types can be kept in a library");
            var diamond = t.Clone(); diamond.hardness = CellTypeLibrary.MaxHardness;
            Check(CellTypeLibrary.SuggestName(diamond).StartsWith("Diamond-hard"), $"ground can be 1000 times harder than clay (\"{CellTypeLibrary.SuggestName(diamond)}\")");
            CellTypeLibrary.Delete("Glowstone");

            // ---- nutrients, gases, climate ----
            int c2 = 40 * 64 + 20;
            s.BeginChange();
            s.SetNutrient(c2, Nutrient.Nitrogen, 0.05f);
            var copy = s.ToDesign().ToMap();
            copy.Step(360f);
            Check(Mathf.Abs(copy.Available(c2, Nutrient.Nitrogen) - 0.05f) < 0.0005f, "a nutrient set by hand stays at that level as time passes");
            s.PaintGas(c2, 0f, GasKind.Oxygen, 0.5f);
            s.PaintGas(c2, 0f, GasKind.CarbonDioxide, 2f);
            s.PaintClimate(c2, 0f, ClimateValue.Temperature, 31f);
            Check(s.map.airOxygen[c2] == 0.5f && s.map.airCO2[c2] == 2f && s.map.temperature[c2] == 31f, "gases above a cell and its climate can be set");

            // ---- caves and overhangs ----
            m = s.map;
            int land = Enumerable.Range(0, m.CellCount).First(c => !m.IsWater(c) && c % 64 > 8 && c % 64 < 56 && c / 64 > 8 && c / 64 < 56 && c != centre);
            s.BeginChange();
            s.SetHeight(land, m.height[land]);   // (no change: just a fixed spot)
            int dug = s.Carve(land, 2f, 4f);
            int open = s.CaveLayersAt(land, out bool mouth);
            Check(dug > 0 && open > 0 && !mouth, $"a cave can be carved under a cell ({dug} m³; {open} m open in its column, roof intact)");
            s.Carve(land, 1.5f, 0.6f);
            s.CaveLayersAt(land, out mouth);
            Check(mouth, "dug close under the surface, it opens a mouth");
            // An overhang: raise a ledge, then hollow out under its edge.
            int ledge = 50 * 64 + 50;
            s.Flatten(ledge, 3f, s.map.height[ledge] + 6f, 1f);
            s.FitCaves();
            s.Carve(ledge + 3, 1.5f, 2.5f);
            int overhung = 0;
            for (int z = 46; z < 55; z++)
            for (int x = 46; x < 55; x++)
            {
                int c = z * 64 + x;
                bool rock = false, under = false;
                for (int y = s.caves.layers - 1; y >= 0; y--)
                {
                    if (s.caves.Y(y) >= s.map.height[c]) continue;
                    if (!s.caves.Open(x, y, z)) rock = true; else if (rock) under = true;
                }
                if (under) overhung++;
            }
            Check(overhung > 0, $"hollowing under a ledge leaves rock hanging over open space ({overhung} cells overhang a hollow)");
            int water = Enumerable.Range(0, s.map.CellCount).FirstOrDefault(c => s.map.IsWater(c));
            Check(!s.map.IsWater(water) || s.Carve(water, 1f, 2f) == 0, "nothing is carved under open water");
            s.Carve(land, 1.5f, 0.6f, true);
            s.CaveLayersAt(land, out mouth);
            Check(!mouth, "filling closes it again");

            // ---- sky & climate settings ----
            m = s.map;
            m.settings.sunlight = 1.4f; m.settings.oxygen = 0.9f; m.settings.carbonDioxide = 1.2f;
            m.settings.afternoonTemperature = 5f;
            s.description = "test";

            // ---- save and reopen ----
            s.designName = Name;
            s.SaveDesign();
            var back = WorldEditSession.Open(Name);
            Check(back != null && back.map.height.SequenceEqual(s.map.height) && back.caves.OpenCount() == s.caves.OpenCount()
                  && back.map.Bedrock(cell).Name == "Glowstone" && Mathf.Abs(back.map.Available(c2, Nutrient.Nitrogen) - 0.05f) < 1e-5f
                  && back.map.airOxygen[c2] == 0.5f && back.map.settings.sunlight == 1.4f && back.customTypes.Any(x => x.name == "Glowstone"),
                  "a saved design reopens exactly: heights, materials, designed types, pools, gases, caves and sky");

            // ---- save as a biome: same kinds of things, new layout ----
            string path = s.SaveAsBiome(BiomeName, "test biome");
            var b = BiomeLibrary.Load(BiomeName);
            Check(File.Exists(path) && b != null && b.Designed && b.settings.makeup != null && b.cellTypes.Any(x => x.name == "Glowstone") && b.design == Name,
                  $"it saves as a biome that knows its makeup ({b?.makeup?.kinds.Count} cell kinds) and carries its cell types");
            var mk = b.makeup;
            var designMap = s.map;
            var w1 = WorldGenerator.Generate(b.settings, 11);
            var w2 = WorldGenerator.Generate(b.settings, 12);
            float corr = Correlation(designMap.height, w1.height);
            Check(w1.size == 64 && Mathf.Abs(corr) < 0.5f && !w1.height.SequenceEqual(w2.height),
                  $"its worlds have new layouts (height correlation with the design {corr:0.00}; two seeds differ)");
            float dMed = LandQuantile(designMap, 0.5f), iMed = LandQuantile(w1, 0.5f), d90 = LandQuantile(designMap, 0.9f), i90 = LandQuantile(w1, 0.9f);
            Check(Mathf.Abs(dMed - iMed) < 0.5f + 0.15f * Mathf.Abs(dMed) && Mathf.Abs(d90 - i90) < 0.5f + 0.15f * Mathf.Abs(d90),
                  $"with the design's spread of heights (median {dMed:0.0} vs {iMed:0.0} m above sea, 90% {d90:0.0} vs {i90:0.0} m)");
            float dSea = SeaShare(designMap), iSea = SeaShare(w1);
            Check(Mathf.Abs(dSea - iSea) < 0.06f, $"about the same share of sea ({dSea:P0} vs {iSea:P0})");
            int dGlow = Count(designMap, "Glowstone"), iGlow = Count(w1, "Glowstone");
            Check(iGlow > 0 && Mathf.Abs(iGlow - dGlow) <= Mathf.Max(3, dGlow * 0.35f), $"the designed cell type is there in about the same amount ({dGlow} cells vs {iGlow})");
            var dKinds = KindsOf(designMap); var iKinds = KindsOf(w1);
            int sharedKinds = dKinds.Keys.Count(iKinds.ContainsKey);
            Check(sharedKinds >= dKinds.Count * 0.8f, $"and the same kinds of ground ({sharedKinds} of the design's {dKinds.Count} kinds appear)");
            string top = dKinds.OrderByDescending(kv => kv.Value).First().Key;
            Check(iKinds.ContainsKey(top) && Mathf.Abs(iKinds[top] - dKinds[top]) < Mathf.Max(20, dKinds[top] * 0.25f),
                  $"the commonest kind keeps its share ({top}: {dKinds[top]} vs {(iKinds.TryGetValue(top, out int ik) ? ik : 0)} cells)");
            float dP = MeanPool(designMap, "Glowstone", Nutrient.Phosphorus), iP = MeanPool(w1, "Glowstone", Nutrient.Phosphorus);
            Check(iP > 0f && Mathf.Abs(iP - dP) < dP * 0.4f, $"with its nutrients ({dP:0.000} vs {iP:0.000} kg/m² phosphorus in Glowstone cells)");
            Check(Patchiness(w1, "Glowstone") > 0.3f, $"in patches rather than speckles ({Patchiness(w1, "Glowstone"):P0} of its cells' neighbours are the same)");
            Check(w1.settings.sunlight == 1.4f && w1.settings.afternoonTemperature == 5f,
                  "and the design's sky and climate");
            Check(mk.caveShare > 0f && b.settings.caves > 0f, $"its caves carry over as a cave chance (share {mk.caveShare:P1} to {mk.caveDepth:0} m -> chance {b.settings.caves:0.00})");
            var inst = s.MakeInstance(13, out var instCaves);
            Check(inst != null && instCaves != null && instCaves.OpenCount() > 0, $"a preview copy has caves too ({instCaves?.OpenCount()} m³ vs {s.caves.OpenCount()} in the design)");
            float keepLike = s.map.settings.caveLikelihood;
            s.map.settings.caveLikelihood = 0f;
            s.MakeInstance(13, out var noCaves);
            // A 64 m world has only 4 places a cave system could be, so add up ten copies.
            int CaveSum(float chance) { s.map.settings.caveLikelihood = chance; int k = 0; for (int cs = 13; cs < 23; cs++) { s.MakeInstance(cs, out var cg); k += cg.OpenCount(); } return k; }
            int few = CaveSum(0.2f), many = CaveSum(0.9f);
            s.map.settings.caveLikelihood = keepLike;
            Check(noCaves.OpenCount() == 0 && few > 0 && many > few * 1.3f,
                  $"the cave chance slider decides how much cave a world gets (0: {noCaves.OpenCount()} m³; over ten copies 0.2: {few}; 0.9: {many})");
            var plain = WorldGenerator.Generate(BiomeLibrary.Starting(BiomeLibrary.StarterFirst).settings, 11);
            Check(plain.settings.makeup == null && plain.airOxygen.All(v => v == 1f), "ordinary biomes are made as before (no makeup, ordinary air)");

            // ---- the simulation feels the biome's sky and air ----
            var ss = new SimSettings { biome = BiomeName, worldCells = 64 };
            var sim = new SimWorld(ss, 4);
            int o2cell = Enumerable.Range(0, sim.CellCount).First(c => !sim.openWater[c]);
            float noon = 182f + 0.6f;
            var simPlain = new SimWorld(new SimSettings { worldCells = 64, dailyTemperatureSwing = ss.dailyTemperatureSwing }, 4);   // (the same usual swing as the biome's own)
            Check(Mathf.Abs(sim.SunFactor - 1.4f) < 1e-4f,
                  $"the simulation gets the sunlight (×{sim.SunFactor:0.0})");
            float tNoon = sim.TemperatureNow(o2cell, noon) - sim.Temperature(o2cell, noon);
            float tPlain = simPlain.TemperatureNow(0, noon) - simPlain.Temperature(0, noon);
            Check(Mathf.Abs(tNoon - tPlain - 5f) < 0.2f, $"the afternoon is 5 °C warmer than the usual swing (+{tNoon:0.0} vs +{tPlain:0.0})");
            Check(Mathf.Abs(sim.AirGas(o2cell) - 0.9f * sim.map.airOxygen[o2cell]) < 1e-4f && simPlain.AirGas(0) == 1f && simPlain.CarbonFactor(0) == 1f,
                  $"bodies breathe the biome's air (oxygen ×{sim.AirGas(o2cell):0.00} here; ordinary ×1)");
            float cf = sim.CarbonFactor(o2cell);
            Check(cf > 1f && cf < 1.3f, $"and light-catching tissue makes more with more carbon dioxide (×{cf:0.00} at {1.2f * sim.map.airCO2[o2cell]:0.00} × ordinary)");
        }

        // ---------------- helpers ----------------

        static float Spread(WorldMap m, int centre, int r)
        {
            var hs = new List<float>();
            int cx = centre % m.size, cz = centre / m.size;
            for (int z = cz - r; z <= cz + r; z++) for (int x = cx - r; x <= cx + r; x++) if (m.InBounds(x, z)) hs.Add(m.height[z * m.size + x]);
            float mean = hs.Average();
            return Mathf.Sqrt(hs.Sum(h => (h - mean) * (h - mean)) / hs.Count);
        }

        static float Correlation(float[] a, float[] b)
        {
            float ma = a.Average(), mb = b.Average(), sab = 0f, saa = 0f, sbb = 0f;
            for (int i = 0; i < a.Length; i++) { float da = a[i] - ma, db = b[i] - mb; sab += da * db; saa += da * da; sbb += db * db; }
            return sab / Mathf.Sqrt(Mathf.Max(1e-9f, saa * sbb));
        }

        static bool Sea(WorldMap m, int c) => m.IsWater(c) && (m.feature[c] == CellFeature.Ocean || m.Water(c).type == GroundType.Seawater);
        static float SeaShare(WorldMap m) => Enumerable.Range(0, m.CellCount).Count(c => Sea(m, c)) / (float)m.CellCount;

        static float LandQuantile(WorldMap m, float q)
        {
            var hs = Enumerable.Range(0, m.CellCount).Where(c => !Sea(m, c)).Select(c => m.height[c] - m.seaLevel).OrderBy(h => h).ToList();
            return hs[(int)(q * (hs.Count - 1))];
        }

        static int Count(WorldMap m, string name) =>
            Enumerable.Range(0, m.CellCount).Count(c => m.Bedrock(c).Name == name || m.Surface(c)?.Name == name);

        static Dictionary<string, int> KindsOf(WorldMap m)
        {
            var d = new Dictionary<string, int>();
            for (int c = 0; c < m.CellCount; c++)
            {
                if (m.IsWater(c)) continue;
                string k = m.Bedrock(c).Name + "/" + (m.Surface(c)?.Name ?? "-");
                d.TryGetValue(k, out int n); d[k] = n + 1;
            }
            return d;
        }

        static float MeanPool(WorldMap m, string name, Nutrient n)
        {
            var cells = Enumerable.Range(0, m.CellCount).Where(c => m.Bedrock(c).Name == name && m.Surface(c) == null).ToList();
            return cells.Count == 0 ? 0f : cells.Average(c => m.Available(c, n));
        }

        /// <summary>Share of a type's cells' 4 neighbours that are the same type.</summary>
        static float Patchiness(WorldMap m, string name)
        {
            int same = 0, all = 0;
            for (int c = 0; c < m.CellCount; c++)
            {
                if (m.Bedrock(c).Name != name) continue;
                int x = c % m.size, z = c / m.size;
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    if (!m.InBounds(x + dx, z + dz)) continue;
                    all++;
                    if (m.Bedrock((z + dz) * m.size + x + dx).Name == name) same++;
                }
            }
            return all == 0 ? 0f : same / (float)all;
        }
    }
}
