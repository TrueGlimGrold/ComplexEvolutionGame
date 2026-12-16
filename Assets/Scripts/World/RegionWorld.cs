using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Evolution.World
{
    /// <summary>
    /// A world painted from biomes, region by region (designer tool 3). A coarse grid over the world, each square naming a
    /// biome ("" = the built-in temperate landscape). Saved with the game's settings, so the same world is built again.
    /// </summary>
    [Serializable]
    public class RegionMap
    {
        [Tooltip("Squares along each side of the painted grid.")]
        public int size = 8;
        [Tooltip("The biomes used (\"\" = the built-in temperate landscape); the squares hold indices into this list.")]
        public List<string> biomes = new List<string> { "" };
        public int[] cells;
        [Tooltip("Cells over which neighbouring biomes blend at a border.")]
        public int blend = 6;

        public RegionMap() { }
        public RegionMap(int size, string biome = "") { this.size = Mathf.Max(1, size); biomes = new List<string> { biome ?? "" }; cells = new int[this.size * this.size]; }

        public bool Valid => cells != null && cells.Length == size * size && biomes != null && biomes.Count > 0;
        /// <summary>More than one biome is actually painted (otherwise a plain one-biome world is built).</summary>
        public bool Painted { get { if (!Valid) return false; for (int i = 1; i < cells.Length; i++) if (cells[i] != cells[0]) return true; return false; } }

        public int At(int x, int z) => cells[Mathf.Clamp(z, 0, size - 1) * size + Mathf.Clamp(x, 0, size - 1)];
        public string BiomeAt(int x, int z) { int b = At(x, z); return b >= 0 && b < biomes.Count ? biomes[b] : ""; }

        /// <summary>Paints a square with a biome (added to the list if new).</summary>
        public void Paint(int x, int z, string biome)
        {
            if (!Valid || x < 0 || z < 0 || x >= size || z >= size) return;
            biome ??= "";
            int b = biomes.IndexOf(biome);
            if (b < 0) { biomes.Add(biome); b = biomes.Count - 1; }
            cells[z * size + x] = b;
        }

        public RegionMap Clone() => new RegionMap { size = size, biomes = new List<string>(biomes), cells = (int[])cells?.Clone(), blend = blend };
    }

    /// <summary>
    /// Builds one world from a <see cref="RegionMap"/>: every biome used generates a whole world of its own ("the same kinds
    /// of things, new layout", each from its own seed), and each cell is taken from the biome painted there. At the borders,
    /// over <see cref="RegionMap.blend"/> cells, heights and climate (temperature, rain, soil water, air) blend smoothly, and the
    /// ground, water and nutrients come from whichever biome leads there, with a ragged edge so borders don't look ruled.
    /// </summary>
    public static class RegionWorld
    {
        public static WorldMap Compose(RegionMap r, Func<string, WorldSettings> settingsFor, int size, float cellSize, int seed)
        {
            int n = size * size;
            var used = new List<int>();
            foreach (int b in r.cells) if (!used.Contains(b)) used.Add(b);
            used.Sort();
            int k = used.Count;
            var maps = new WorldMap[k];
            var settings = new WorldSettings[k];
            for (int i = 0; i < k; i++)
            {
                var ws = settingsFor(used[i] < r.biomes.Count ? r.biomes[used[i]] : "") ?? new WorldSettings();
                ws.size = size; ws.cellSize = cellSize;
                settings[i] = ws;
                maps[i] = WorldGenerator.Generate(ws, unchecked(seed * 31 + used[i] * 7919 + 1));
            }

            // Weights: each biome's painted squares, blurred over the blend width (a box blur, rows then columns).
            var w = new float[k][];
            int blend = Mathf.Max(0, r.blend);
            // The painted squares are looked up through a noise warp, so borders wander like real ones instead of ruled lines.
            float sq = size / (float)r.size, amp = 0.45f * sq, freq = 1.5f / sq;
            float ox = (seed % 997) * 0.71f, oz = (seed % 991) * 0.43f;
            var paint = new int[n];
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                float wx = x + amp * 2f * (Mathf.PerlinNoise(ox + x * freq, oz + z * freq) - 0.5f) + 0.5f * amp * 2f * (Mathf.PerlinNoise(ox + 50f + x * freq * 3f, oz + z * freq * 3f) - 0.5f);
                float wz = z + amp * 2f * (Mathf.PerlinNoise(ox + 100f + x * freq, oz + 100f + z * freq) - 0.5f) + 0.5f * amp * 2f * (Mathf.PerlinNoise(ox + 150f + x * freq * 3f, oz + 150f + z * freq * 3f) - 0.5f);
                paint[z * size + x] = r.At(Mathf.FloorToInt(wx / sq), Mathf.FloorToInt(wz / sq));
            }
            for (int i = 0; i < k; i++)
            {
                var a = new float[n];
                for (int z = 0; z < size; z++)
                for (int x = 0; x < size; x++)
                    a[z * size + x] = paint[z * size + x] == used[i] ? 1f : 0f;
                w[i] = blend > 0 ? Blur(a, size, blend) : a;
            }

            // The palette: every biome's materials, each once.
            var palette = new List<GroundMaterial>();
            var remap = new byte[k][];
            for (int i = 0; i < k; i++)
            {
                var mats = maps[i].materials;
                remap[i] = new byte[mats.Length];
                for (int m = 0; m < mats.Length; m++)
                {
                    int at = palette.FindIndex(p => p == mats[m] || (p.type == mats[m].type && p.Name == mats[m].Name));
                    if (at < 0) { palette.Add(mats[m]); at = palette.Count - 1; }
                    remap[i][m] = (byte)Mathf.Min(at, 254);
                }
            }

            // Settings of the whole: the biome with most ground, with the caves and sky averaged by share.
            var share = new float[k];
            for (int i = 0; i < k; i++) for (int c = 0; c < n; c++) share[i] += w[i][c];
            int main = 0; for (int i = 1; i < k; i++) if (share[i] > share[main]) main = i;
            var whole = maps[main].settings.Clone();
            float total = 0f; for (int i = 0; i < k; i++) total += share[i];
            whole.caves = 0f;
            for (int i = 0; i < k; i++) { float f = share[i] / Mathf.Max(1e-6f, total); whole.caves += f * maps[i].settings.caves; }
            whole.size = size; whole.cellSize = cellSize;

            var map = new WorldMap(whole, seed, palette.ToArray());
            int E = WorldMap.ElementCount;
            float sea = 0f;
            for (int i = 0; i < k; i++) sea += share[i] / Mathf.Max(1e-6f, total) * maps[i].seaLevel;
            map.seaLevel = sea;
            // Cave chance per cell: the regions' chances blended like everything else (2026-12-07).
            map.caveChance = new float[n];
            for (int c = 0; c < n; c++)
            {
                float sum = 0f, ch = 0f;
                for (int i = 0; i < k; i++) { sum += w[i][c]; ch += w[i][c] * maps[i].settings.caves; }
                map.caveChance[c] = sum > 1e-6f ? ch / sum : whole.caves;
            }
            // Ground hardness (designer 2026-12-16): blended the same way (soft soil where a biome has none).
            if (maps.Any(mp => mp.groundHardness != null))
            {
                map.groundHardness = new float[n];
                for (int c = 0; c < n; c++)
                {
                    float sum = 0f, hh = 0f;
                    for (int i = 0; i < k; i++) { sum += w[i][c]; hh += w[i][c] * (maps[i].groundHardness != null && c < maps[i].groundHardness.Length ? maps[i].groundHardness[c] : 0f); }
                    map.groundHardness[c] = sum > 1e-6f ? hh / sum : 0f;
                }
            }
            float jx = (seed % 1000) * 0.37f, jz = (seed % 777) * 0.53f;
            for (int c = 0; c < n; c++)
            {
                int x = c % size, z = c / size;
                float sum = 0f; for (int i = 0; i < k; i++) sum += w[i][c];
                if (sum <= 1e-6f) { sum = 1f; }
                // The leading biome here, with a little noise so the border wanders.
                int d = 0; float best = float.MinValue;
                for (int i = 0; i < k; i++)
                {
                    float jitter = 0.35f * (Mathf.PerlinNoise(jx + x * 0.15f + i * 17.3f, jz + z * 0.15f) - 0.5f);
                    float v = w[i][c] / sum + jitter * Mathf.Min(1f, w[i][c] / sum * 4f);
                    if (v > best) { best = v; d = i; }
                }
                var md = maps[d];
                float surfaceH = 0f, temp = 0f, rain = 0f, moist = 0f, o2 = 0f, co2 = 0f;
                for (int i = 0; i < k; i++)
                {
                    float f = w[i][c] / sum;
                    if (f <= 0f) continue;
                    var mi = maps[i];
                    surfaceH += f * mi.SurfaceHeight(c); temp += f * mi.temperature[c]; rain += f * mi.rainfall[c];
                    moist += f * mi.soilWater[c]; o2 += f * mi.airOxygen[c]; co2 += f * mi.airCO2[c];
                }
                map.waterDepth[c] = md.waterDepth[c];
                map.height[c] = surfaceH - md.waterDepth[c];
                map.temperature[c] = temp; map.rainfall[c] = rain; map.soilWater[c] = moist;
                map.airOxygen[c] = o2; map.airCO2[c] = co2;
                map.bedrock[c] = remap[d][md.bedrock[c]];
                map.surface[c] = md.surface[c] == WorldMap.NoSurface ? WorldMap.NoSurface : remap[d][md.surface[c]];
                map.water[c] = md.water[c] == WorldMap.NoSurface ? WorldMap.NoSurface : remap[d][md.water[c]];
                map.surfaceDepth[c] = md.surfaceDepth[c];
                map.feature[c] = md.feature[c];
                map.flow[c] = md.flow[c];
                for (int e = 0; e < E; e++)
                {
                    int s = e * n + c;
                    map.available[s] = md.available[s]; map.release[s] = md.release[s]; map.lossRate[s] = md.lossRate[s];
                }
            }
            map.regionWeights = w;   // (designer 2026-12-16: the views blend the biomes' life by the same shares)
            map.regionBiomes = used.Select(b => b < r.biomes.Count ? r.biomes[b] : "").ToArray();
            WorldGenerator.RecomputeSlopes(map);
            return map;
        }

        static float[] Blur(float[] a, int size, int r)
        {
            var tmp = new float[a.Length];
            var o = new float[a.Length];
            float inv = 1f / (2 * r + 1);
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                float s = 0f;
                for (int d = -r; d <= r; d++) s += a[z * size + Mathf.Clamp(x + d, 0, size - 1)];
                tmp[z * size + x] = s * inv;
            }
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                float s = 0f;
                for (int d = -r; d <= r; d++) s += tmp[Mathf.Clamp(z + d, 0, size - 1) * size + x];
                o[z * size + x] = s * inv;
            }
            return o;
        }
    }
}
