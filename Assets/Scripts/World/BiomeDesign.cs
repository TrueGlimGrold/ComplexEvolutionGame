using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Evolution.World
{
    /// <summary>
    /// Open cave space under a designed map: 1 m voxels (one cell wide), from <see cref="bottom"/> up through
    /// <see cref="layers"/> layers. Where open voxels reach the top of the ground the cave has a mouth, and wherever open
    /// space lies under rock the rock above overhangs it.
    /// </summary>
    public class CaveGrid
    {
        public readonly int size, layers;
        public readonly float bottom, voxel;
        public readonly bool[] open;

        public CaveGrid(int size, int layers, float bottom, float voxel)
        {
            this.size = size; this.layers = Mathf.Max(1, layers); this.bottom = bottom; this.voxel = voxel;
            open = new bool[size * size * this.layers];
        }

        public int Index(int x, int y, int z) => (y * size + z) * size + x;
        public bool In(int x, int y, int z) => x >= 0 && z >= 0 && y >= 0 && x < size && z < size && y < layers;
        public bool Open(int x, int y, int z) => In(x, y, z) && open[Index(x, y, z)];
        public void Set(int x, int y, int z, bool v) { if (In(x, y, z)) open[Index(x, y, z)] = v; }
        public float Y(int y) => bottom + (y + 0.5f) * voxel;
        public int LayerOf(float worldY) => Mathf.FloorToInt((worldY - bottom) / voxel);

        public int OpenCount() { int k = 0; foreach (bool b in open) if (b) k++; return k; }

        /// <summary>Is there open cave right under the top of this column (a mouth: the cave opens to the sky here)?</summary>
        public bool MouthAt(int x, int z, float groundTop)
        {
            int y = LayerOf(groundTop - 0.5f * voxel);
            return Open(x, y, z);
        }

        /// <summary>Run-length text: counts of closed, open, closed, open... voxels in index order.</summary>
        public string ToRle()
        {
            var sb = new StringBuilder();
            bool cur = false; int run = 0;
            foreach (bool b in open)
            {
                if (b == cur) { run++; continue; }
                sb.Append(run).Append(','); cur = b; run = 1;
            }
            sb.Append(run);
            return sb.ToString();
        }

        public void FromRle(string rle)
        {
            Array.Clear(open, 0, open.Length);
            if (string.IsNullOrEmpty(rle)) return;
            int i = 0; bool cur = false;
            foreach (var part in rle.Split(','))
            {
                if (!int.TryParse(part, out int run)) break;
                for (int k = 0; k < run && i < open.Length; k++) open[i++] = cur;
                cur = !cur;
            }
        }
    }

    /// <summary>
    /// A hand-made section of world from the World Editor: every cell's height, bedrock, surface layer, water, climate,
    /// nutrient pools and the gases above it, the caves under it, the biome's sky and climate settings, and any cell types
    /// made for it. Saved as Biomes/Designs/&lt;name&gt;.design.json so it can be reopened and changed; "Save as biome"
    /// turns it into a <see cref="Biome"/> whose worlds have the same kinds of things in a new layout (<see cref="BiomeMakeup"/>).
    /// </summary>
    [Serializable]
    public class BiomeDesign
    {
        public string name = "New Design";
        public string description = "";
        public int size = 64;
        public float cellSize = 1f;
        public float seaLevel;
        public WorldSettings settings = new WorldSettings();
        public List<CellTypeDef> cellTypes = new List<CellTypeDef>();
        /// <summary>Material names; the per-cell material numbers index this list (built-in types by their type name).</summary>
        public List<string> palette = new List<string>();
        public float[] height, waterDepth, surfaceDepth, temperature, rainfall, moisture, airOxygen, airCO2;   // "moisture" holds the soil water (the old name, so saved designs load)
        /// <summary>Available pool per element (<see cref="GroundMaterialLibrary.Elements"/>), element-major: e * cells + cell.</summary>
        public float[] available;
        public int[] bedrock, surface, water, feature;
        public float caveBottom, caveVoxel = 1f;
        public int caveLayers;
        public string caves = "";

        public int CellCount => size * size;

        public static string Folder => Path.Combine(BiomeLibrary.Folder, "Designs");
        static string PathFor(string name) => Path.Combine(Folder, BiomeLibrary.SafeFileName(name) + ".design.json");

        public static List<string> List()
        {
            var names = new List<string>();
            if (!Directory.Exists(Folder)) return names;
            foreach (var f in Directory.GetFiles(Folder, "*.design.json")) names.Add(Path.GetFileName(f).Replace(".design.json", ""));
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        public string Save()
        {
            Directory.CreateDirectory(Folder);
            name = BiomeLibrary.SafeFileName(name);
            File.WriteAllText(PathFor(name), JsonUtility.ToJson(this));
            return PathFor(name);
        }

        public static BiomeDesign Load(string name)
        {
            string p = PathFor(name);
            if (!File.Exists(p)) return null;
            var d = new BiomeDesign();
            JsonUtility.FromJsonOverwrite(File.ReadAllText(p), d);
            d.name = name;
            d.settings ??= new WorldSettings();
            return d;
        }

        // ---------------- Conversion ----------------

        /// <summary>A design holding exactly this map (and these caves, if any).</summary>
        public static BiomeDesign FromMap(WorldMap m, CaveGrid caves, List<CellTypeDef> custom, string name)
        {
            int n = m.CellCount, E = WorldMap.ElementCount;
            var d = new BiomeDesign
            {
                name = name, size = m.size, cellSize = m.cellSize, seaLevel = m.seaLevel, settings = m.settings.Clone(),
                cellTypes = new List<CellTypeDef>(),
                height = (float[])m.height.Clone(), waterDepth = (float[])m.waterDepth.Clone(), surfaceDepth = (float[])m.surfaceDepth.Clone(),
                temperature = (float[])m.temperature.Clone(), rainfall = (float[])m.rainfall.Clone(), moisture = (float[])m.soilWater.Clone(),
                airOxygen = (float[])m.airOxygen.Clone(), airCO2 = (float[])m.airCO2.Clone(), available = (float[])m.available.Clone(),
                bedrock = new int[n], surface = new int[n], water = new int[n], feature = new int[n],
            };
            d.settings.makeup = null;
            foreach (var mat in m.materials) d.palette.Add(mat.Name);
            if (custom != null) foreach (var t in custom) d.cellTypes.Add(t.Clone());
            for (int c = 0; c < n; c++)
            {
                d.bedrock[c] = m.bedrock[c]; d.surface[c] = m.surface[c]; d.water[c] = m.water[c]; d.feature[c] = (int)m.feature[c];
            }
            if (caves != null)
            {
                d.caveBottom = caves.bottom; d.caveVoxel = caves.voxel; d.caveLayers = caves.layers; d.caves = caves.ToRle();
            }
            return d;
        }

        /// <summary>The materials of this design in palette order: designed types by name, built-in types by type name.</summary>
        public GroundMaterial[] Materials()
        {
            var list = new GroundMaterial[palette.Count];
            for (int i = 0; i < palette.Count; i++) list[i] = MaterialNamed(palette[i], cellTypes);
            return list;
        }

        public static GroundMaterial MaterialNamed(string name, List<CellTypeDef> custom)
        {
            if (custom != null) foreach (var t in custom) if (t.name == name) return t.ToMaterial();
            if (!Enum.TryParse(name, out GroundType gt)) gt = GroundType.Granite;
            var m = GroundMaterialLibrary.Create(gt);
            m.hideFlags = HideFlags.DontSave;
            return m;
        }

        /// <summary>The design as a world map (release and loss rates worked out from its materials, so its pools stay as designed).</summary>
        public WorldMap ToMap()
        {
            var ws = settings.Clone();
            ws.size = size; ws.cellSize = cellSize; ws.makeup = null;
            var m = new WorldMap(ws, 0, Materials());
            m.seaLevel = seaLevel;
            int n = CellCount;
            Array.Copy(height, m.height, n); Array.Copy(waterDepth, m.waterDepth, n); Array.Copy(surfaceDepth, m.surfaceDepth, n);
            Array.Copy(temperature, m.temperature, n); Array.Copy(rainfall, m.rainfall, n); Array.Copy(moisture, m.soilWater, n);
            if (airOxygen != null && airOxygen.Length == n) Array.Copy(airOxygen, m.airOxygen, n);
            if (airCO2 != null && airCO2.Length == n) Array.Copy(airCO2, m.airCO2, n);
            for (int c = 0; c < n; c++)
            {
                m.bedrock[c] = (byte)bedrock[c]; m.surface[c] = (byte)surface[c]; m.water[c] = (byte)water[c]; m.feature[c] = (CellFeature)feature[c];
            }
            WorldGenerator.RecomputeDerived(m);
            if (available != null && available.Length == m.available.Length) WorldGenerator.SetPools(m, available);
            return m;
        }

        public CaveGrid Caves()
        {
            if (caveLayers <= 0) return null;
            var g = new CaveGrid(size, caveLayers, caveBottom, caveVoxel);
            g.FromRle(caves);
            return g;
        }
    }
}
