using System.Collections.Generic;
using Evolution.Organism;
using Evolution.World;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Phase 31 (step 259): the kinds of ground in a biome, sorted into a few classes by water (dry, shallow, deep), slope (flat,
    /// steep) and soil (rich, poor). Each class a biome has enough of gets its own chunk, so bodies are recorded on each kind of
    /// ground they live on, and regions differ only through the rules.
    /// </summary>
    public static class GroundClasses
    {
        public const int Count = 12;
        /// <summary>A class must cover this share of a biome's ground to get its own chunk.</summary>
        public const float MinShare = 0.1f;
        /// <summary>At most this many classes (chunks) a biome.</summary>
        public const int MaxPerBiome = 4;
        /// <summary>Steeper than this rise over run is steep ground.</summary>
        public const float SteepSlope = 0.35f;

        /// <summary>The class of a cell (-1: no ground anything can live on).</summary>
        public static int Of(SimWorld w, int cell)
        {
            if (cell < 0 || w.blocked[cell]) return -1;
            int water = w.openWater[cell] ? (w.wadeable[cell] ? 1 : 2) : 0;
            int steep = Slope(w, cell) > SteepSlope ? 1 : 0;
            int poor = Rich(w, cell) ? 0 : 1;
            return water * 4 + steep * 2 + poor;
        }

        public static string Name(int k)
        {
            if (k < 0) return "any ground";
            int water = k / 4, steep = (k / 2) % 2, poor = k % 2;
            string w = water == 0 ? "dry" : water == 1 ? "shallow water" : "deep water";
            return $"{(steep == 1 ? "steep" : "flat")} {w}, {(poor == 1 ? "poor" : "rich")} soil";
        }

        static float Slope(SimWorld w, int i)
        {
            var m = w.map;
            if (m == null) return 0f;
            int n = w.size, x = i % n, z = i / n;
            float h(int xx, int zz) => m.height[Mathf.Clamp(zz, 0, n - 1) * n + Mathf.Clamp(xx, 0, n - 1)];
            float dx = (h(x + 1, z) - h(x - 1, z)) / (2f * w.cellSize), dz = (h(x, z + 1) - h(x, z - 1)) / (2f * w.cellSize);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static bool Rich(SimWorld w, int i)
        {
            if (w.map == null || !w.HasNutrients) return true;
            return w.Available(i, Nutrient.Nitrogen) >= 0.5f * WorldMap.RichSoilLevel(Nutrient.Nitrogen);
        }

        /// <summary>The share of each class over a block of cells (x0, z0, w × h; the whole map when w is 0).</summary>
        public static float[] Shares(SimWorld w, int x0 = 0, int z0 = 0, int wCells = 0, int hCells = 0)
        {
            var share = new float[Count];
            if (wCells <= 0) { wCells = w.size; hCells = w.size; }
            int total = 0;
            for (int z = z0; z < z0 + hCells && z < w.size; z++)
            for (int x = x0; x < x0 + wCells && x < w.size; x++)
            {
                int k = Of(w, z * w.size + x);
                if (k < 0) continue;
                share[k]++; total++;
            }
            if (total > 0) for (int k = 0; k < Count; k++) share[k] /= total;
            return share;
        }

        /// <summary>The classes a biome gives chunks to: those covering at least <see cref="MinShare"/> of its ground, most first, at most
        /// <see cref="MaxPerBiome"/>; with their shares (summing to 1).</summary>
        public static List<(int cls, float share)> Main(float[] shares)
        {
            var list = new List<(int cls, float share)>();
            for (int k = 0; k < shares.Length; k++) if (shares[k] >= MinShare) list.Add((k, shares[k]));
            list.Sort((a, b) => b.share.CompareTo(a.share));
            if (list.Count > MaxPerBiome) list.RemoveRange(MaxPerBiome, list.Count - MaxPerBiome);
            if (list.Count == 0)
            {
                int best = 0;
                for (int k = 1; k < shares.Length; k++) if (shares[k] > shares[best]) best = k;
                list.Add((shares[best] > 0f ? best : -1, 1f));
            }
            float sum = 0f; foreach (var e in list) sum += e.share;
            for (int i = 0; i < list.Count; i++) list[i] = (list[i].cls, sum > 0f ? list[i].share / sum : 1f / list.Count);
            return list;
        }
    }
}
