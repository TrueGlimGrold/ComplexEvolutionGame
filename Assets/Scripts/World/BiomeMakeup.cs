using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Evolution.World
{
    /// <summary>One kind of cell in a design: its materials, how common it is, where it sits, and what it holds.</summary>
    [Serializable]
    public class CellKind
    {
        /// <summary>0 = dry land, 1 = fresh water (lakes, rivers), 2 = sea.</summary>
        public int group;
        public string bedrock = "", surface = "", water = "";
        /// <summary>Share of the cells of its group.</summary>
        public float share;
        /// <summary>Where in its group it sits, 0..1: by height (0 lowest) and by slope (0 flattest).</summary>
        public float heightRank, slopeRank;
        public float surfaceDepth;
        /// <summary>Mean available pool of each element (kg/m²), as <see cref="GroundMaterialLibrary.Elements"/>.</summary>
        public float[] pools;
        /// <summary>Gases above it, compared to ordinary air (1).</summary>
        public float oxygen = 1f, co2 = 1f;
        public int cells;

        public string Key => $"{group}|{bedrock}|{surface}|{water}";
        public string Label => (water != "" ? water + " over " : "") + (surface != "" ? surface + " on " : "") + bedrock;
    }

    /// <summary>
    /// What a design is made of, without where (roadmap: designer tools). A biome saved from the World Editor keeps this,
    /// and every world made from it has the same kinds of things in a new layout:
    /// <list type="bullet">
    /// <item>the same spread of heights (a fresh noise landscape is reshaped so its height spread matches the design's);</item>
    /// <item>the same share of sea and of each cell kind, each placed where it sat in the design (low or high, flat or steep),
    /// in patches;</item>
    /// <item>the same nutrient pools and gases per kind, varied a little from place to place;</item>
    /// <item>about the same amount and depth of cave;</item>
    /// <item>the design's sky and climate settings (sunlight, temperatures through the day, rain, gases).</item>
    /// </list>
    /// </summary>
    [Serializable]
    public class BiomeMakeup
    {
        public const int Quantiles = 33;
        /// <summary>Height above sea level of non-sea cells (bed under lakes), at 33 evenly spaced ranks.</summary>
        public float[] landHeights;
        /// <summary>Depth below sea level of sea cells, at 33 ranks (empty: no sea).</summary>
        public float[] seaDepths;
        public float seaShare, freshShare;
        public List<CellKind> kinds = new List<CellKind>();
        /// <summary>Open share of the ground down to <see cref="caveDepth"/>, and the depth (90th percentile) of the cave space.</summary>
        public float caveShare, caveDepth;
        public int designSize;
        /// <summary>How much pools vary from place to place around their kind's mean (0 = none, 0.3 = ±30% or so).</summary>
        public float variation = 0.3f;

        public bool HasSea => seaDepths != null && seaDepths.Length > 0;

        static bool IsSea(WorldMap m, int c) => m.IsWater(c) && (m.feature[c] == CellFeature.Ocean || m.Water(c).type == GroundType.Seawater);
        static int GroupOf(WorldMap m, int c) => !m.IsWater(c) ? 0 : IsSea(m, c) ? 2 : 1;

        /// <summary>Learns the makeup of a designed map (and its caves).</summary>
        public static BiomeMakeup Learn(WorldMap m, CaveGrid caves)
        {
            int n = m.CellCount, E = WorldMap.ElementCount;
            var mk = new BiomeMakeup { designSize = m.size };
            var land = new List<float>(); var sea = new List<float>();
            for (int c = 0; c < n; c++)
            {
                if (GroupOf(m, c) == 2) sea.Add(m.seaLevel - m.height[c]);
                else land.Add(m.height[c] - m.seaLevel);
            }
            mk.landHeights = QuantilesOf(land);
            mk.seaDepths = sea.Count > 0 ? QuantilesOf(sea) : new float[0];
            mk.seaShare = sea.Count / (float)n;
            int fresh = 0;
            for (int c = 0; c < n; c++) if (GroupOf(m, c) == 1) fresh++;
            mk.freshShare = fresh / (float)n;

            // Ranks within each group, by height and by slope.
            var hr = new float[n]; var sr = new float[n];
            for (int g = 0; g < 3; g++)
            {
                var cells = Enumerable.Range(0, n).Where(c => GroupOf(m, c) == g).ToList();
                RankInto(cells, c => m.height[c], hr);
                RankInto(cells, c => m.slope[c], sr);
            }
            var byKey = new Dictionary<string, CellKind>();
            var groupCount = new int[3];
            for (int c = 0; c < n; c++)
            {
                int g = GroupOf(m, c);
                groupCount[g]++;
                var k0 = new CellKind
                {
                    group = g, bedrock = m.Bedrock(c).Name, surface = m.Surface(c)?.Name ?? "", water = m.Water(c)?.Name ?? "",
                };
                if (!byKey.TryGetValue(k0.Key, out var k)) { k = k0; k.pools = new float[E]; k.oxygen = 0f; k.co2 = 0f; byKey[k.Key] = k; mk.kinds.Add(k); }
                k.cells++;
                k.heightRank += hr[c]; k.slopeRank += sr[c]; k.surfaceDepth += m.surfaceDepth[c];
                for (int e = 0; e < E; e++) k.pools[e] += m.available[e * n + c];
                k.oxygen += m.airOxygen[c]; k.co2 += m.airCO2[c];
            }
            foreach (var k in mk.kinds)
            {
                float inv = 1f / k.cells;
                k.share = k.cells / (float)Mathf.Max(1, groupCount[k.group]);
                k.heightRank *= inv; k.slopeRank *= inv; k.surfaceDepth *= inv; k.oxygen *= inv; k.co2 *= inv;
                for (int e = 0; e < E; e++) k.pools[e] *= inv;
            }
            mk.kinds.Sort((a, b) => b.cells.CompareTo(a.cells));

            if (caves != null)
            {
                // Cave space: open voxels under the ground, against the ground down to the deepest 10% of cave.
                var depths = new List<float>();
                for (int z = 0; z < m.size; z++)
                for (int x = 0; x < m.size; x++)
                {
                    float top = m.height[z * m.size + x];
                    for (int y = 0; y < caves.layers; y++)
                        if (caves.Open(x, y, z) && caves.Y(y) < top) depths.Add(top - caves.Y(y));
                }
                if (depths.Count > 0)
                {
                    depths.Sort();
                    mk.caveDepth = Mathf.Max(2f, depths[(int)(0.9f * (depths.Count - 1))]);
                    mk.caveShare = depths.Count * caves.voxel * caves.voxel * caves.voxel / (n * m.cellSize * m.cellSize * mk.caveDepth);
                }
            }
            return mk;
        }

        /// <summary>
        /// Sets the generator's settings from the makeup: the sea share, a relief that covers the design's heights, and the
        /// cave settings. (About 3.4% of the ground is cave at caves = 0.4, measured on the default world.)
        /// </summary>
        public void Prepare(WorldSettings s)
        {
            s.oceanFraction = seaShare;
            float top = landHeights != null && landHeights.Length > 0 ? landHeights[landHeights.Length - 1] : 1f;
            float bottom = HasSea ? seaDepths[seaDepths.Length - 1] : 0f;
            s.reliefMetres = Mathf.Clamp(top + bottom, 0.5f, 200f);
            s.caves = caveDepth > 0f ? Mathf.Clamp01(0.4f * caveShare / 0.015f) : 0f;   // how deep they go is up to the cave kinds
            if (s.caveLikelihood >= 0f) { s.caves = Mathf.Clamp01(s.caveLikelihood); }   // the designer's slider wins
            s.makeup = this;
        }

        // ---------------- Applying it to a new world (called by the generator) ----------------

        /// <summary>Height above (+) or below (-) sea level at a rank 0..1 of land, or of sea when <paramref name="seaCell"/>.</summary>
        public float HeightAt(float rank, bool seaCell)
        {
            if (seaCell) return HasSea ? -Interp(seaDepths, 1f - rank) : -0.5f;
            float h = Interp(landHeights, rank);
            return Mathf.Max(h, 0.05f);   // land stays above the sea
        }

        /// <summary>
        /// Gives every cell of a group a kind: each kind fills its share of the group, picking the cells closest to where it
        /// sat in the design (height and slope ranks), with a patchy noise of its own so it forms patches, not speckle.
        /// Returns the kind of each cell (-1: left as generated, when the design had no cells of that group).
        /// </summary>
        public int[] AssignKinds(WorldMap m, float[] heightRank, float[] slopeRank, int[] group, int seed)
        {
            int n = m.CellCount;
            var kindOf = new int[n];
            for (int c = 0; c < n; c++) kindOf[c] = -1;
            var rng = new System.Random(seed ^ 0x51ED);
            float f = 3f / Mathf.Max(8, m.size);
            for (int g = 0; g < 3; g++)
            {
                var ks = Enumerable.Range(0, kinds.Count).Where(k => kinds[k].group == g).ToList();
                var cells = Enumerable.Range(0, n).Where(c => group[c] == g).ToList();
                if (ks.Count == 0 || cells.Count == 0) continue;
                var quota = new int[kinds.Count];
                float total = ks.Sum(k => kinds[k].share);
                int given = 0;
                foreach (int k in ks) { quota[k] = Mathf.FloorToInt(kinds[k].share / total * cells.Count); given += quota[k]; }
                for (int i = 0; given < cells.Count; i++, given++) quota[ks[i % ks.Count]]++;
                var offs = ks.ToDictionary(k => k, k => new Vector2((float)rng.NextDouble() * 900f, (float)rng.NextDouble() * 900f));
                var pairs = new List<(float score, int cell, int kind)>(cells.Count * ks.Count);
                foreach (int c in cells)
                {
                    float x = c % m.size, z = c / m.size;
                    foreach (int k in ks)
                    {
                        var kd = kinds[k];
                        float dist = Mathf.Abs(heightRank[c] - kd.heightRank) + 0.5f * Mathf.Abs(slopeRank[c] - kd.slopeRank);
                        float patch = Mathf.PerlinNoise(offs[k].x + x * f, offs[k].y + z * f);
                        pairs.Add((-dist + 0.6f * patch, c, k));
                    }
                }
                pairs.Sort((a, b) => b.score != a.score ? b.score.CompareTo(a.score) : a.cell != b.cell ? a.cell.CompareTo(b.cell) : a.kind.CompareTo(b.kind));
                foreach (var (_, c, k) in pairs)
                {
                    if (kindOf[c] >= 0 || quota[k] <= 0) continue;
                    kindOf[c] = k; quota[k]--;
                }
            }
            return kindOf;
        }

        /// <summary>A gentle multiplier around 1 that changes smoothly from place to place.</summary>
        public float Variation(Vector2 offset, int x, int z, float freq) =>
            Mathf.Exp(variation * 2f * (Mathf.PerlinNoise(offset.x + x * freq, offset.y + z * freq) - 0.5f));

        // ---------------- helpers ----------------

        static float[] QuantilesOf(List<float> values)
        {
            var q = new float[Quantiles];
            if (values.Count == 0) return q;
            values.Sort();
            for (int i = 0; i < Quantiles; i++) q[i] = values[(int)Mathf.Round(i / (float)(Quantiles - 1) * (values.Count - 1))];
            return q;
        }

        static float Interp(float[] q, float rank)
        {
            if (q == null || q.Length == 0) return 0f;
            float p = Mathf.Clamp01(rank) * (q.Length - 1);
            int i = Mathf.Min(q.Length - 2, (int)p);
            if (q.Length == 1) return q[0];
            return Mathf.Lerp(q[i], q[i + 1], p - i);
        }

        /// <summary>Writes each cell's rank 0..1 within <paramref name="cells"/> by <paramref name="key"/> (ties broken by cell index).</summary>
        public static void RankInto(List<int> cells, Func<int, float> key, float[] rank)
        {
            var sorted = cells.OrderBy(key).ThenBy(c => c).ToList();
            float d = Mathf.Max(1, sorted.Count - 1);
            for (int i = 0; i < sorted.Count; i++) rank[sorted[i]] = sorted.Count == 1 ? 0.5f : i / d;
        }
    }
}
