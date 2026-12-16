using System.Collections.Generic;
using UnityEngine;

namespace Evolution.World
{
    /// <summary>
    /// Builds a random world from a seed (same seed + settings = same world). The passes, in order:
    /// <list type="number">
    /// <item>Terrain height: warped fractal noise, mountain ridges, volcano cones, lowered edges; sea level from the ocean fraction.</item>
    /// <item>Climate: temperature from latitude and altitude; rain carried by wind from the sea, dumped on windward slopes (rain shadow behind).</item>
    /// <item>Water: hollows are filled (priority flood) so every cell drains; deep hollows become lakes, or salt flats where it's dry;
    ///        water collected downhill makes rivers.</item>
    /// <item>Geology: rock provinces (granite, basalt, limestone, sandstone, shale) with phosphorite pockets; basalt under volcanoes.</item>
    /// <item>Surface: what the weather has left on the rock: sand on beaches and in rivers, clay on flood plains and lake beds,
    ///        volcanic ash, salt and nitrate crusts in deserts, ice where it's cold, bare rock on cliffs, rubble elsewhere.</item>
    /// <item>Nutrients: each element's weathering release and rain loss; pools start at their equilibrium.</item>
    /// </list>
    /// </summary>
    public static class WorldGenerator
    {
        /// <summary>How wet a cell's ground stays (0..1): its rain, plus <paramref name="near"/> from nearby rivers, lakes and sea,
        /// held by its ground and lost to warmth. Open water is 1, glaciers 0.15.</summary>
        public static float SoilWaterFrom(WorldMap m, int c, float near)
        {
            if (m.IsWater(c)) return 1f;
            if (m.feature[c] == CellFeature.Glacier) return 0.15f;
            Hold(m, c, out float hold, out float evap);
            float rainPart = Mathf.Clamp01((m.rainfall[c] - 100f) / 2000f);
            return Mathf.Clamp01((rainPart * 0.8f + near) * hold * evap);   // the same order of operations as before step 176
        }

        /// <summary>The part of a cell's soil water that comes from nearby water (worked back from its current value).</summary>
        public static float NearWaterOf(WorldMap m, int c)
        {
            if (m.IsWater(c) || m.feature[c] == CellFeature.Glacier) return 0f;
            Hold(m, c, out float hold, out float evap);
            float he = hold * evap;
            float rainPart = Mathf.Clamp01((m.rainfall[c] - 100f) / 2000f);
            return he > 1e-4f ? Mathf.Clamp(m.soilWater[c] / he - rainPart * 0.8f, 0f, 0.65f) : 0f;
        }

        static void Hold(WorldMap m, int c, out float hold, out float evap)
        {
            var top = m.Surface(c);
            float porosity = top != null ? top.porosity : m.surfaceDepth[c] > 0f ? 0.25f : 0.02f;
            float perm = top != null ? top.permeability : m.surfaceDepth[c] > 0f ? 0.5f : 0.05f;
            hold = 0.6f + 0.8f * porosity - 0.3f * perm;
            evap = Mathf.Clamp(1f - (m.temperature[c] - 10f) * 0.02f, 0.5f, 1.2f);
        }

        public static WorldMap Generate(WorldSettings settings, int seed, IList<GroundMaterial> palette = null)
        {
            settings = settings.Clone();
            settings.Sanitize();
            var map = new WorldMap(settings, seed, BuildPalette(palette, settings.customTypes));
            new Pass(map).Run();
            return map;
        }

        /// <summary>The given materials (first one of each type wins), plus a default for every type that's missing.</summary>
        /// <summary>Works out slopes and each cell's weathering release and rain loss from its materials and climate (World Editor).</summary>
        public static void RecomputeDerived(WorldMap map) { var p = new Pass(map); p.Derived(); }

        /// <summary>Works out every cell's slope again (after heights changed).</summary>
        public static void RecomputeSlopes(WorldMap map) { var p = new Pass(map); p.SlopesOnly(); }

        /// <summary>Sets every pool (element-major) and makes it the cell's resting level, so it stays as set.</summary>
        public static void SetPools(WorldMap map, float[] pools)
        {
            System.Array.Copy(pools, map.available, map.available.Length);
            for (int i = 0; i < map.available.Length; i++) map.release[i] = map.available[i] * map.lossRate[i];
        }

        /// <summary>The given materials, a default for every built-in type that's missing, then any designed cell types.</summary>
        public static GroundMaterial[] BuildPalette(IList<GroundMaterial> given, IList<CellTypeDef> custom)
        {
            var list = new List<GroundMaterial>(BuildPalette(given));
            if (custom != null)
                foreach (var t in custom)
                    if (t != null && !list.Exists(m => m.Name == t.name)) list.Add(t.ToMaterial());
            if (list.Count > 255) list.RemoveRange(255, list.Count - 255);
            return list.ToArray();
        }

        public static GroundMaterial[] BuildPalette(IList<GroundMaterial> given)
        {
            var byType = new Dictionary<GroundType, GroundMaterial>();
            if (given != null)
                foreach (var m in given)
                    if (m != null && !byType.ContainsKey(m.type)) byType[m.type] = m;
            var list = new List<GroundMaterial>();
            foreach (GroundType t in System.Enum.GetValues(typeof(GroundType)))
            {
                if (!byType.TryGetValue(t, out var m))
                {
                    m = GroundMaterialLibrary.Create(t);
                    m.hideFlags = HideFlags.DontSave;
                }
                list.Add(m);
            }
            return list.ToArray();
        }

        sealed class Pass
        {
            readonly WorldMap m;
            readonly WorldSettings s;
            readonly System.Random rng;
            readonly int size, n;
            readonly float f;            // noise frequency (1 / feature size)

            float[] v;                   // normalized height 0..1
            float sea;                   // normalized sea level
            bool[] ocean, lake, river;
            float[] filled;              // height with hollows filled
            int[] distOcean, distFresh;
            int[] province;
            GroundType[] provinceRock;
            readonly List<Vector3> volcanoes = new List<Vector3>();   // x, z, radius (cells)
            float riverThreshold;
            int[] upstreamCells;         // how many cells drain through each cell (itself included)
            float meanRain;

            /// <summary>A channel only carries water when the land draining into it gets enough rain on average;
            /// in deserts it's a dry riverbed (a wadi) that only floods now and then.</summary>
            bool RiverIsDry(int c) => m.flow[c] * meanRain / upstreamCells[c] < s.aridRainfall * 0.6f;

            static readonly int[] DX8 = { 1, -1, 0, 0, 1, 1, -1, -1 };
            static readonly int[] DZ8 = { 0, 0, 1, -1, 1, -1, 1, -1 };

            public Pass(WorldMap map)
            {
                m = map;
                s = map.settings;
                rng = new System.Random(map.seed);
                size = map.size;
                n = map.CellCount;
                f = 1f / Mathf.Max(1f, s.featureSize);
            }

            public void Run()
            {
                Terrain();
                if (s.blockGround) BlockTerrain(); else Cliffs();
                Oceans();
                if (mk != null) MatchHeights();   // designed biome: the design's spread of heights
                Slopes();
                Temperature();
                Rainfall();
                if (s.blockGround) EvenClimate();
                FillAndDrain();
                Geology();
                Surface();
                if (mk != null) ApplyKinds();     // designed biome: its cell kinds, in a new layout
                SoilWater();
                Nutrients();
                if (s.blockGround) BlockNutrients();
                if (mk != null) ApplyPools();     // designed biome: its pools and gases per kind
            }

            public void Derived() { Slopes(); Nutrients(); }
            public void SlopesOnly() => Slopes();

            // ---------- Designed biomes (World Editor): same kinds of things, new layout ----------

            BiomeMakeup mk => s.makeup;
            int[] kindOf;

            void MatchHeights()
            {
                var landCells = new List<int>(); var seaCells = new List<int>();
                for (int c = 0; c < n; c++) (ocean[c] ? seaCells : landCells).Add(c);
                var r = new float[n];
                BiomeMakeup.RankInto(landCells, c => v[c], r);
                BiomeMakeup.RankInto(seaCells, c => v[c], r);
                float relief = Mathf.Max(0.5f, s.reliefMetres);
                for (int c = 0; c < n; c++)
                {
                    m.height[c] = m.seaLevel + mk.HeightAt(r[c], ocean[c]);
                    v[c] = m.height[c] / relief;
                }
            }

            void ApplyKinds()
            {
                var group = new int[n];
                for (int c = 0; c < n; c++) group[c] = ocean[c] ? 2 : m.IsWater(c) ? 1 : 0;
                var hr = new float[n]; var sr = new float[n];
                for (int g = 0; g < 3; g++)
                {
                    var cells = new List<int>();
                    for (int c = 0; c < n; c++) if (group[c] == g) cells.Add(c);
                    BiomeMakeup.RankInto(cells, c => m.height[c], hr);
                    BiomeMakeup.RankInto(cells, c => m.slope[c], sr);
                }
                kindOf = mk.AssignKinds(m, hr, sr, group, m.seed);
                var index = new Dictionary<string, int>();
                for (int i = m.materials.Length - 1; i >= 0; i--) index[m.materials[i].Name] = i;
                for (int c = 0; c < n; c++)
                {
                    if (kindOf[c] < 0) continue;
                    var k = mk.kinds[kindOf[c]];
                    if (index.TryGetValue(k.bedrock, out int b)) m.bedrock[c] = (byte)b;
                    if (k.surface == "") { m.surface[c] = WorldMap.NoSurface; m.surfaceDepth[c] = k.surfaceDepth; }
                    else if (index.TryGetValue(k.surface, out int sf)) { m.surface[c] = (byte)sf; m.surfaceDepth[c] = Mathf.Max(0.05f, k.surfaceDepth); }
                    if (group[c] > 0 && k.water != "" && index.TryGetValue(k.water, out int w)) m.water[c] = (byte)w;
                }
            }

            void ApplyPools()
            {
                if (kindOf == null) return;
                var o = new Vector2(37.1f + m.seed % 997, 811.3f + m.seed % 499);
                float freq = 4f / Mathf.Max(8, size);
                int E = WorldMap.ElementCount;
                for (int c = 0; c < n; c++)
                {
                    if (kindOf[c] < 0) continue;
                    var k = mk.kinds[kindOf[c]];
                    float j = mk.Variation(o, c % size, c / size, freq);
                    if (k.pools != null && k.pools.Length == E)
                        for (int e = 0; e < E; e++)
                        {
                            int i = e * n + c;
                            m.available[i] = k.pools[e] * j;
                            m.release[i] = m.available[i] * m.lossRate[i];
                        }
                    m.airOxygen[c] = k.oxygen;
                    m.airCO2[c] = k.co2;
                }
            }

            // ---------- Noise ----------

            Vector2 Offset() => new Vector2((float)rng.NextDouble() * 900f + 50f, (float)rng.NextDouble() * 900f + 50f);

            float Fbm(Vector2 o, float x, float z, int octaves)
            {
                float sum = 0f, amp = 1f, norm = 0f, freq = 1f;
                for (int i = 0; i < octaves; i++)
                {
                    sum += amp * Mathf.PerlinNoise(o.x + x * freq, o.y + z * freq);
                    norm += amp;
                    amp *= s.roughness;
                    freq *= 2.03f;
                }
                return sum / norm;
            }

            static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

            // ---------- 1. Terrain ----------

            void Terrain()
            {
                Vector2 wA = Offset(), wB = Offset(), hA = Offset(), rA = Offset();
                v = new float[n];

                int vc = s.maxVolcanoes <= s.minVolcanoes ? s.minVolcanoes : rng.Next(s.minVolcanoes, s.maxVolcanoes + 1);
                for (int i = 0; i < vc; i++)
                    volcanoes.Add(new Vector3(size * (0.15f + 0.7f * (float)rng.NextDouble()), size * (0.15f + 0.7f * (float)rng.NextDouble()),
                                              s.volcanoRadius * (0.75f + 0.5f * (float)rng.NextDouble())));

                for (int z = 0; z < size; z++)
                for (int x = 0; x < size; x++)
                {
                    float wx = x, wz = z;
                    if (s.warp > 0f)
                    {
                        wx += s.warp * s.featureSize * (Fbm(wA, x * f * 0.5f, z * f * 0.5f, 3) - 0.5f) * 2f;
                        wz += s.warp * s.featureSize * (Fbm(wB, x * f * 0.5f, z * f * 0.5f, 3) - 0.5f) * 2f;
                    }
                    float h = Fbm(hA, wx * f, wz * f, s.octaves);
                    float ridge = 1f - Mathf.Abs(2f * Fbm(rA, wx * f * 0.8f, wz * f * 0.8f, s.octaves) - 1f);
                    h += s.ridges * ridge * ridge * ridge * Smooth(0.45f, 0.7f, h) * 0.6f;

                    float dx = (x + 0.5f) / size - 0.5f, dz = (z + 0.5f) / size - 0.5f;
                    float d = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) + Mathf.Sqrt(dx * dx + dz * dz) * 0.7071f;   // 0 centre .. 1 edges/corners
                    h -= s.edgeFalloff * Smooth(0.5f, 1f, d) * 0.45f;

                    foreach (var vol in volcanoes)
                    {
                        float r = Vector2.Distance(new Vector2(x, z), new Vector2(vol.x, vol.y)) / vol.z;
                        if (r > 3f) continue;
                        h += 0.32f * Mathf.Exp(-r * r * 1.4f) - 0.1f * Mathf.Exp(-r * r * 16f);   // cone with a crater
                    }
                    v[z * size + x] = h;
                }

                float min = float.MaxValue, max = float.MinValue;
                foreach (float h in v) { min = Mathf.Min(min, h); max = Mathf.Max(max, h); }
                float span = Mathf.Max(1e-6f, max - min);
                for (int i = 0; i < n; i++) v[i] = (v[i] - min) / span;

                if (s.oceanFraction <= 0f) sea = -1f;
                else
                {
                    var sorted = (float[])v.Clone();
                    System.Array.Sort(sorted);
                    sea = sorted[Mathf.Clamp((int)(s.oceanFraction * (n - 1)), 0, n - 1)];
                }

                for (int i = 0; i < n; i++) m.height[i] = v[i] * s.reliefMetres;
                m.seaLevel = Mathf.Max(0f, sea) * s.reliefMetres;
            }


            // ---------- Designer 2026-12-14: ground built from 1 mm blocks ----------

            BlockBiome _blocks;
            float[] _conc;

            /// <summary>Heights from the blocks: read down the scales at each cell, scaled to the biome's relief. No sea: water lies
            /// where the rain collects in the low ground.</summary>
            void BlockTerrain()
            {
                _blocks = new BlockBiome(m.seed, GroundMaterialLibrary.Elements.Length);
                _blocks.BuildUpTo(size * m.cellSize);
                _conc = new float[n * _blocks.substances.Count];
                var c1 = new float[_blocks.substances.Count];
                float lo = float.MaxValue, hi = float.MinValue;
                var raw = new float[n];
                for (int z = 0; z < size; z++)
                for (int x = 0; x < size; x++)
                {
                    int c = z * size + x;
                    raw[c] = s.blockLevel >= 0 ? _blocks.Sample((x + 0.5f) * m.cellSize, (z + 0.5f) * m.cellSize, m.cellSize, c1, s.blockLevel, s.blockVariety)
                                             : _blocks.Sample((x + 0.5f) * m.cellSize, (z + 0.5f) * m.cellSize, m.cellSize, c1);
                    System.Array.Copy(c1, 0, _conc, c * c1.Length, c1.Length);
                    lo = Mathf.Min(lo, raw[c]); hi = Mathf.Max(hi, raw[c]);
                }
                for (int c = 0; c < n; c++) v[c] = hi > lo ? (raw[c] - lo) / (hi - lo) : 0.5f;
                sea = -1f;
                // Designer 2026-12-16: a biome with a sea (its ocean share) has water in its lowest ground (flat ground has none).
                if (s.oceanFraction > 0f && hi > lo)
                {
                    var sorted = (float[])v.Clone();
                    System.Array.Sort(sorted);
                    sea = sorted[Mathf.Clamp((int)(s.oceanFraction * (n - 1)), 0, n - 1)];
                    // (ground below the line floods: if the lowest ground is all one height, the line rises past it, so there is water)
                    if (sea <= sorted[0]) { int i = 0; while (i < n - 1 && sorted[i] <= sorted[0]) i++; sea = sorted[i] > sorted[0] ? sorted[i] : -1f; }
                }
                for (int c = 0; c < n; c++) m.height[c] = v[c] * s.reliefMetres;
                m.seaLevel = Mathf.Max(0f, sea) * s.reliefMetres;
            }

            /// <summary>The same climate over the whole biome: its mean temperature and mean rain everywhere.</summary>
            void EvenClimate()
            {
                float t = 0f, r = 0f;
                for (int c = 0; c < n; c++) { t += m.temperature[c]; r += m.rainfall[c]; }
                t /= n; r /= n;
                for (int c = 0; c < n; c++) { m.temperature[c] = t; m.rainfall[c] = r; }
            }

            /// <summary>Each substance holds one nutrient: where a cell has more of it, the ground holds and gives up more of that nutrient
            /// (soft substances give it up faster).</summary>
            void BlockNutrients()
            {
                if (_blocks == null) return;
                int S = _blocks.substances.Count;
                m.groundHardness = new float[n];   // (designer 2026-12-16: what intake tissue in the ground meets)
                for (int c = 0; c < n; c++)
                for (int si = 0; si < S; si++)
                {
                    var sb = _blocks.substances[si];
                    float k = _conc[c * S + si];
                    m.groundHardness[c] += k * sb.hardness;
                    int i = sb.slot * n + c;
                    m.available[i] *= 1f + sb.amount * k * S;
                    m.release[i] *= 1f + sb.amount * k * S * (1f - sb.hardness);
                }
            }
            // ---------- 1b. Cliffs, canyons and peaks (roadmap step 166) ----------
            // All in the 0..1 height units of v, before the sea is used: land never sinks to the sea, so the coast stays put.

            void Cliffs()
            {
                if (s.cliffs <= 0f && s.canyons <= 0f && s.peaks <= 0f) return;
                float relief = Mathf.Max(0.5f, s.reliefMetres);
                float seaV = Mathf.Max(0f, sea);
                float floorV = seaV + 0.3f / relief;   // the lowest a carved or terraced land cell may go
                Vector2 cA = Offset(), kA = Offset(), kM = Offset();
                var raw = new float[n];
                var line = new float[n];
                for (int z = 0; z < size; z++)
                for (int x = 0; x < size; x++)
                {
                    raw[z * size + x] = Fbm(cA, x * f * 0.7f, z * f * 0.7f, 3);
                    line[z * size + x] = Mathf.Abs(2f * Fbm(kA, x * f * 0.9f, z * f * 0.9f, 3) - 1f);
                }
                // Where: the share `cliffs` of the land with the highest mask noise.
                float cut = 2f;
                if (s.cliffs > 0f)
                {
                    var land = new List<float>();
                    for (int i = 0; i < n; i++) if (v[i] > sea) land.Add(raw[i]);
                    if (land.Count > 0)
                    {
                        land.Sort();
                        cut = land[Mathf.Clamp((int)((1f - Mathf.Clamp01(s.cliffs)) * (land.Count - 1)), 0, land.Count - 1)];
                    }
                }
                // The local steepness, for the riser width: each riser is one cell wide, whatever the ground's slope.
                var grad = new float[n];
                for (int z = 0; z < size; z++)
                for (int x = 0; x < size; x++)
                {
                    int c = z * size + x;
                    float gx = v[z * size + Mathf.Min(size - 1, x + 1)] - v[z * size + Mathf.Max(0, x - 1)];
                    float gz = v[Mathf.Min(size - 1, z + 1) * size + x] - v[Mathf.Max(0, z - 1) * size + x];
                    grad[c] = 0.5f * Mathf.Sqrt(gx * gx + gz * gz);   // height units per cell
                }
                float step = Mathf.Max(0.2f, s.cliffHeight) / relief;
                float canyonDepth = Mathf.Max(0f, s.canyonDepth) / relief;
                for (int z = 0; z < size; z++)
                for (int x = 0; x < size; x++)
                {
                    int c = z * size + x;
                    float h = v[c];
                    if (h <= sea) continue;
                    // Peaks: the highest ground rises into sharper tops.
                    if (s.peaks > 0f) { float p = Smooth(0.7f, 1f, h); h += s.peaks * 0.35f * p * p * p; }
                    // Terraces: flat ledges, then a riser one cell wide (a step of cliffHeight over 1 m is a cliff).
                    float mask = s.cliffs > 0f ? Smooth(cut, cut + 0.03f, raw[c]) : 0f;
                    float above = h - floorV;
                    if (mask > 0f && above > 0f)
                    {
                        float k = above / step, fl = Mathf.Floor(k), frac = k - fl;
                        float riser = Mathf.Clamp(grad[c] / step, 0.02f, 1f);
                        float terraced = floorV + (fl + Smooth(1f - riser, 1f, frac)) * step;
                        // Fade in over the first step above the sea, so beaches stay gentle.
                        float w = mask * Smooth(0f, step, above);
                        h = Mathf.Lerp(h, terraced, w);
                    }
                    // Canyons: winding lines of ridged noise (where a second noise allows), a flat floor 2-6 cells wide and walls one
                    // cell wide. The distance to the line in cells comes from the noise and its gradient.
                    if (s.canyons > 0f && canyonDepth > 0f)
                    {
                        float allow = Smooth(0.62f - 0.3f * s.canyons, 0.66f - 0.3f * s.canyons, Fbm(kM, x * f * 0.4f, z * f * 0.4f, 2));
                        if (allow > 0f)
                        {
                            float lx = line[z * size + Mathf.Min(size - 1, x + 1)] - line[z * size + Mathf.Max(0, x - 1)];
                            float lz = line[Mathf.Min(size - 1, z + 1) * size + x] - line[Mathf.Max(0, z - 1) * size + x];
                            float dist = line[c] / Mathf.Max(1e-5f, 0.5f * Mathf.Sqrt(lx * lx + lz * lz));   // cells from the line
                            float half = 1f + 2f * Mathf.Clamp01(s.canyons);
                            float carve = (1f - Smooth(half, half + 1f, dist)) * allow;
                            if (carve > 0f) h = Mathf.Max(floorV, h - canyonDepth * carve * Smooth(0f, canyonDepth, h - floorV));
                        }
                    }
                    v[c] = Mathf.Max(h, Mathf.Min(v[c], floorV));
                }
                for (int i = 0; i < n; i++) m.height[i] = v[i] * s.reliefMetres;
            }

            // ---------- Oceans: low cells connected to the map edge ----------

            void Oceans()
            {
                ocean = new bool[n];
                if (s.blockGround) { for (int c = 0; c < n; c++) ocean[c] = v[c] < sea; return; }   // (block ground: every hollow below the sea line, not only those open to the edge; ground at the line stays dry, so many cells of one height never flood past the sea share)
                var q = new Queue<int>();
                for (int i = 0; i < size; i++)
                    foreach (int c in new[] { i, (size - 1) * size + i, i * size, i * size + size - 1 })
                        if (v[c] <= sea && !ocean[c]) { ocean[c] = true; q.Enqueue(c); }
                while (q.Count > 0)
                {
                    int c = q.Dequeue(), x = c % size, z = c / size;
                    for (int k = 0; k < 8; k++)
                    {
                        int nx = x + DX8[k], nz = z + DZ8[k];
                        if (!m.InBounds(nx, nz)) continue;
                        int nb = nz * size + nx;
                        if (!ocean[nb] && v[nb] <= sea) { ocean[nb] = true; q.Enqueue(nb); }
                    }
                }
            }

            void Slopes()
            {
                for (int z = 0; z < size; z++)
                for (int x = 0; x < size; x++)
                {
                    int c = z * size + x;
                    float d = 0f;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + DX8[k], nz = z + DZ8[k];
                        if (m.InBounds(nx, nz)) d = Mathf.Max(d, Mathf.Abs(m.height[c] - m.height[nz * size + nx]));
                    }
                    m.slope[c] = Mathf.Atan(d / m.cellSize) * Mathf.Rad2Deg;
                }
            }

            // ---------- 2. Climate ----------

            float AboveSea(int c) => Mathf.Max(0f, v[c] - sea) / Mathf.Max(1e-4f, 1f - Mathf.Max(0f, sea));

            void Temperature()
            {
                Vector2 tA = Offset();
                for (int z = 0; z < size; z++)
                for (int x = 0; x < size; x++)
                {
                    int c = z * size + x;
                    float t = Mathf.Lerp(s.coldEdgeTemperature, s.warmEdgeTemperature, (z + 0.5f) / size);
                    t += (Fbm(tA, x * f * 0.7f, z * f * 0.7f, 3) - 0.5f) * 2f * s.temperatureVariation;
                    t -= s.altitudeCooling * AboveSea(c);
                    m.temperature[c] = t;
                }
            }

            /// <summary>Wind carries moisture from the sea across the map in one of four directions. Air drops a little rain
            /// everywhere, a lot where the ground rises (windward slopes), and is left dry behind mountains.</summary>
            void Rainfall()
            {
                int dir = rng.Next(4);   // 0: +x, 1: -x, 2: +z, 3: -z
                var raw = new float[n];
                for (int line = 0; line < size; line++)
                {
                    float carried = 1f, prev = Mathf.Max(0f, sea);
                    for (int step = 0; step < size; step++)
                    {
                        int x, z;
                        if (dir < 2) { z = line; x = dir == 0 ? step : size - 1 - step; }
                        else { x = line; z = dir == 2 ? step : size - 1 - step; }
                        int c = z * size + x;
                        float hv = Mathf.Max(v[c], sea);
                        if (ocean[c])
                        {
                            carried = Mathf.Min(1f, carried + 0.06f);
                            raw[c] = 0.3f * carried;
                        }
                        else
                        {
                            float lift = Mathf.Max(0f, hv - prev) * 60f * s.rainShadow;
                            float rain = Mathf.Min(carried, carried * (0.025f + lift));
                            carried = Mathf.Clamp01(carried - rain * 0.7f + 0.003f);
                            raw[c] = 0.25f * carried + 3f * rain;
                        }
                        prev = hv;
                    }
                }

                Blur(raw, 2); Blur(raw, 2);
                Vector2 nA = Offset();
                for (int z = 0; z < size; z++)
                for (int x = 0; x < size; x++)
                    raw[z * size + x] *= 0.75f + 0.5f * Fbm(nA, x * f, z * f, 3);

                // Half linear (keeps the shape: wet windward slopes, dry shadows), half by rank (so a few very wet slopes
                // don't squash everything else into "driest").
                var land = new List<float>();
                for (int i = 0; i < n; i++) if (!ocean[i]) land.Add(raw[i]);
                if (land.Count == 0) land.AddRange(raw);
                land.Sort();
                float lo = land[(int)(0.02f * (land.Count - 1))], hi = land[(int)(0.98f * (land.Count - 1))];
                for (int i = 0; i < n; i++)
                {
                    float lin = Mathf.Clamp01((raw[i] - lo) / Mathf.Max(1e-6f, hi - lo));
                    int idx = land.BinarySearch(raw[i]);
                    if (idx < 0) idx = ~idx;
                    float rank = land.Count > 1 ? Mathf.Clamp01(idx / (float)(land.Count - 1)) : 0.5f;
                    m.rainfall[i] = Mathf.Lerp(s.minRainfall, s.maxRainfall, 0.5f * lin + 0.5f * rank);
                }
            }

            void Blur(float[] a, int r)
            {
                var tmp = new float[n];
                for (int pass = 0; pass < 2; pass++)
                {
                    var src = pass == 0 ? a : tmp;
                    var dst = pass == 0 ? tmp : a;
                    for (int z = 0; z < size; z++)
                    for (int x = 0; x < size; x++)
                    {
                        float sum = 0f; int cnt = 0;
                        for (int k = -r; k <= r; k++)
                        {
                            int xx = pass == 0 ? x + k : x, zz = pass == 0 ? z : z + k;
                            if (!m.InBounds(xx, zz)) continue;
                            sum += src[zz * size + xx]; cnt++;
                        }
                        dst[z * size + x] = sum / cnt;
                    }
                }
            }

            // ---------- 3. Water: lakes, drainage, rivers ----------

            void FillAndDrain()
            {
                filled = (float[])v.Clone();
                var parent = new int[n];
                var visited = new bool[n];
                var order = new List<int>(n);
                var heap = new MinHeap(n);
                for (int c = 0; c < n; c++)
                {
                    parent[c] = -1;
                    int x = c % size, z = c / size;
                    if (ocean[c] || x == 0 || z == 0 || x == size - 1 || z == size - 1)
                    {
                        visited[c] = true;
                        heap.Push(c, filled[c]);
                    }
                }
                const float eps = 1e-6f;
                while (heap.Count > 0)
                {
                    int c = heap.Pop();
                    order.Add(c);
                    int x = c % size, z = c / size;
                    for (int k = 0; k < 8; k++)
                    {
                        int nx = x + DX8[k], nz = z + DZ8[k];
                        if (!m.InBounds(nx, nz)) continue;
                        int nb = nz * size + nx;
                        if (visited[nb]) continue;
                        visited[nb] = true;
                        filled[nb] = Mathf.Max(v[nb], filled[c] + eps);
                        parent[nb] = c;
                        heap.Push(nb, filled[nb]);
                    }
                }

                lake = new bool[n];
                for (int c = 0; c < n; c++) lake[c] = !ocean[c] && filled[c] - v[c] > s.lakeMinDepth;

                // Water collected from upstream, in units of "one average cell's rain".
                float mean = 0f;
                for (int c = 0; c < n; c++) mean += m.rainfall[c];
                mean = Mathf.Max(1f, mean / n);
                upstreamCells = new int[n];
                for (int c = 0; c < n; c++) { m.flow[c] = m.rainfall[c] / mean; upstreamCells[c] = 1; }
                for (int i = order.Count - 1; i >= 0; i--)
                {
                    int c = order[i];
                    if (parent[c] >= 0) { m.flow[parent[c]] += m.flow[c]; upstreamCells[parent[c]] += upstreamCells[c]; }
                }
                meanRain = mean;

                river = new bool[n];
                var landFlow = new List<float>();
                for (int c = 0; c < n; c++) if (!ocean[c] && !lake[c]) landFlow.Add(m.flow[c]);
                riverThreshold = float.MaxValue;
                if (s.riverFraction > 0f && landFlow.Count > 0)
                {
                    landFlow.Sort();
                    riverThreshold = Mathf.Max(8f, landFlow[Mathf.Clamp((int)((1f - s.riverFraction) * (landFlow.Count - 1)), 0, landFlow.Count - 1)]);
                    for (int c = 0; c < n; c++) river[c] = !ocean[c] && !lake[c] && m.flow[c] >= riverThreshold;
                }

                distOcean = Distances(ocean, 8);
                var fresh = new bool[n];
                for (int c = 0; c < n; c++) fresh[c] = (river[c] && !RiverIsDry(c)) || (lake[c] && m.rainfall[c] >= s.aridRainfall);
                distFresh = Distances(fresh, 16);
            }

            /// <summary>Steps (4-neighbour) to the nearest source cell, up to max (max + 1 = further).</summary>
            int[] Distances(bool[] source, int max)
            {
                var d = new int[n];
                var q = new Queue<int>();
                for (int c = 0; c < n; c++)
                {
                    d[c] = source[c] ? 0 : max + 1;
                    if (source[c]) q.Enqueue(c);
                }
                while (q.Count > 0)
                {
                    int c = q.Dequeue();
                    if (d[c] >= max) continue;
                    int x = c % size, z = c / size;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + DX8[k], nz = z + DZ8[k];
                        if (!m.InBounds(nx, nz)) continue;
                        int nb = nz * size + nx;
                        if (d[nb] > d[c] + 1) { d[nb] = d[c] + 1; q.Enqueue(nb); }
                    }
                }
                return d;
            }

            // ---------- 4. Geology ----------

            void Geology()
            {
                int k = Mathf.Max(1, s.provinces);
                var pts = new Vector2[k];
                provinceRock = new GroundType[k];
                var phosphorite = new bool[k];
                var rocks = new[] { GroundType.Granite, GroundType.Basalt, GroundType.Sandstone, GroundType.Shale, GroundType.Limestone };
                var weights = new[] { s.graniteShare, s.basaltShare, s.sandstoneShare, s.shaleShare, s.limestoneShare };
                float wsum = 0f;
                foreach (var w in weights) wsum += w;
                if (wsum <= 0f) { weights = new[] { 1f, 1f, 1f, 1f, 1f }; wsum = 5f; }
                for (int j = 0; j < weights.Length; j++) weights[j] /= wsum;
                for (int i = 0; i < k; i++)
                {
                    pts[i] = new Vector2((float)rng.NextDouble() * size, (float)rng.NextDouble() * size);
                    float r = (float)rng.NextDouble(), acc = 0f;
                    provinceRock[i] = rocks[rocks.Length - 1];
                    for (int j = 0; j < rocks.Length; j++) { acc += weights[j]; if (r < acc) { provinceRock[i] = rocks[j]; break; } }
                    phosphorite[i] = (provinceRock[i] == GroundType.Shale || provinceRock[i] == GroundType.Limestone) && rng.NextDouble() < s.phosphoriteChance;
                }

                Vector2 pA = Offset(), pB = Offset(), phA = Offset();
                province = new int[n];
                int basalt = m.MaterialIndex(GroundType.Basalt), phos = m.MaterialIndex(GroundType.Phosphorite);
                for (int z = 0; z < size; z++)
                for (int x = 0; x < size; x++)
                {
                    int c = z * size + x;
                    var p = new Vector2(x + (Fbm(pA, x * f, z * f, 3) - 0.5f) * s.featureSize,
                                        z + (Fbm(pB, x * f, z * f, 3) - 0.5f) * s.featureSize);
                    int best = 0; float bd = float.MaxValue;
                    for (int i = 0; i < k; i++) { float d = (pts[i] - p).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
                    province[c] = best;
                    int rock = m.MaterialIndex(provinceRock[best]);
                    if (phosphorite[best] && Fbm(phA, x * f * 2.5f, z * f * 2.5f, 2) > 0.64f) rock = phos;
                    if (VolcanoDistance(x, z) < 1.3f) rock = basalt;
                    m.bedrock[c] = (byte)rock;
                }
            }

            /// <summary>Distance to the nearest volcano centre, in volcano radii.</summary>
            float VolcanoDistance(int x, int z)
            {
                float best = float.MaxValue;
                foreach (var vol in volcanoes)
                    best = Mathf.Min(best, Vector2.Distance(new Vector2(x, z), new Vector2(vol.x, vol.y)) / vol.z);
                return best;
            }

            // ---------- 5. Surface ----------

            void Surface()
            {
                int sand = m.MaterialIndex(GroundType.Sand), gravel = m.MaterialIndex(GroundType.Gravel), clay = m.MaterialIndex(GroundType.Clay);
                int ash = m.MaterialIndex(GroundType.VolcanicAsh), salt = m.MaterialIndex(GroundType.SaltFlat), nitrate = m.MaterialIndex(GroundType.NitrateCrust);
                int seaW = m.MaterialIndex(GroundType.Seawater), freshW = m.MaterialIndex(GroundType.FreshWater), ice = m.MaterialIndex(GroundType.Ice);
                Vector2 dA = Offset(), rA = Offset();

                for (int z = 0; z < size; z++)
                for (int x = 0; x < size; x++)
                {
                    int c = z * size + x;
                    float t = m.temperature[c], rain = m.rainfall[c], sl = m.slope[c];
                    float noise = Fbm(rA, x * f * 3f, z * f * 3f, 2);
                    int surf = WorldMap.NoSurface, wat = WorldMap.NoSurface;
                    float depth = 0f, wDepth = 0f;
                    CellFeature feat = CellFeature.Land;
                    float vd = VolcanoDistance(x, z);

                    if (ocean[c])
                    {
                        feat = CellFeature.Ocean; wat = seaW;
                        wDepth = Mathf.Max(0.05f, (sea - v[c]) * s.reliefMetres);
                        bool shallow = sea - v[c] < 0.03f;
                        surf = shallow ? sand : clay; depth = shallow ? 1.5f : 2f;
                        if (sl > 25f) { surf = WorldMap.NoSurface; depth = 0f; }   // step 168: steep sea floor is bare rock
                    }
                    else if (lake[c])
                    {
                        if (t < s.iceTemperature)
                        {
                            feat = CellFeature.Glacier; surf = ice; depth = (filled[c] - v[c]) * s.reliefMetres + 1f;
                        }
                        else if (rain < s.aridRainfall)
                        {
                            feat = CellFeature.SaltBasin;
                            bool nitr = rain < s.hyperaridRainfall && t > 5f;
                            surf = nitr ? nitrate : salt; depth = nitr ? 0.3f : 0.6f;
                        }
                        else
                        {
                            feat = CellFeature.Lake; wat = freshW; surf = clay; depth = 1.5f;
                            wDepth = (filled[c] - v[c]) * s.reliefMetres;
                        }
                    }
                    else if (river[c])
                    {
                        feat = CellFeature.River;
                        if (t < s.iceTemperature) { surf = ice; depth = 1f; }
                        else if (RiverIsDry(c))
                        {
                            feat = CellFeature.DryRiverbed;
                            bool fast = sl > 15f;
                            surf = fast ? gravel : sand; depth = fast ? 0.6f : 1f;
                        }
                        else
                        {
                            wat = freshW;
                            wDepth = 0.15f + 0.6f * Mathf.Clamp01(Mathf.Log10(m.flow[c] / riverThreshold));
                            bool fast = sl > 15f;
                            surf = fast ? gravel : sand; depth = fast ? 0.8f : 1.2f;
                        }
                    }
                    else if (t < s.iceTemperature)
                    {
                        feat = CellFeature.Glacier; surf = ice; depth = 1f + (s.iceTemperature - t) * 0.5f;
                    }
                    else if (vd < 2.2f)
                    {
                        feat = vd < 0.8f ? CellFeature.Volcano : CellFeature.Land;
                        if (sl > s.bareRockSlope * 1.3f) { depth = 0f; feat = CellFeature.BareRock; }
                        else { surf = ash; float k = 1f - vd / 2.2f; depth = 0.2f + 2f * k * k; }
                    }
                    else if (sl > s.bareRockSlope)
                    {
                        feat = CellFeature.BareRock; depth = 0f;
                    }
                    else if (distOcean[c] <= 2 && v[c] - sea < 0.035f)
                    {
                        feat = CellFeature.Beach; surf = sand; depth = 1.5f;
                    }
                    else if (distFresh[c] <= s.floodplainWidth && sl < 10f && s.floodplainWidth > 0)
                    {
                        feat = CellFeature.Floodplain;
                        bool bank = distFresh[c] <= 1 && rain > s.aridRainfall * 2f && noise > 0.5f;
                        surf = bank ? sand : clay;
                        depth = 1f + (1f - sl / 10f);
                    }
                    else if (rain < s.hyperaridRainfall && t > 8f && sl < 12f && Fbm(dA, x * f * 2f, z * f * 2f, 2) > 0.52f)
                    {
                        feat = CellFeature.Desert; surf = nitrate; depth = 0.3f;
                    }
                    else
                    {
                        // Broken rubble of the bedrock: thin on slopes, thicker on flats.
                        depth = Mathf.Lerp(0.6f, 0.02f, sl / s.bareRockSlope) * (0.6f + 0.8f * noise);
                    }

                    m.surface[c] = (byte)surf;
                    m.surfaceDepth[c] = depth;
                    m.water[c] = (byte)wat;
                    m.waterDepth[c] = wat == WorldMap.NoSurface ? 0f : wDepth;
                    m.feature[c] = feat;
                }
            }

            // ---------- Soil water (from the rain and nearby rivers, lakes and sea) ----------

            void SoilWater()
            {
                for (int c = 0; c < n; c++)
                    m.soilWater[c] = SoilWaterFrom(m, c, Mathf.Exp(-distFresh[c] / 3f) * 0.5f + (distOcean[c] <= 2 ? 0.15f : 0f));
            }

            // ---------- 6. Nutrients ----------

            void Nutrients()
            {
                var elements = GroundMaterialLibrary.Elements;
                int E = elements.Length;
                float D = s.rootZoneDepth;
                var layerMat = new GroundMaterial[3];
                var layerDepth = new float[3];
                var layerBoost = new float[3];

                for (int c = 0; c < n; c++)
                {
                    float t = m.temperature[c], rain = m.rainfall[c];
                    // Chemical weathering roughly doubles every 10 C and rises with rain; frozen ground barely weathers.
                    float climate = Mathf.Exp(0.0693f * (t - 15f)) * Mathf.Pow(Mathf.Max(rain, 30f) / 1000f, 0.7f);
                    if (t < 0f) climate *= 0.1f;

                    // Root-zone layers: the loose surface layer (or broken rubble of the bedrock), then solid rock
                    // that roots only reach through cracks.
                    int layers = 0;
                    var bed = m.Bedrock(c);
                    var surf = m.Surface(c);
                    float used = 0f;
                    if (surf != null)
                    {
                        float d = Mathf.Min(m.surfaceDepth[c], D);
                        layerMat[layers] = surf; layerDepth[layers] = d; layerBoost[layers++] = 1f; used += d;
                    }
                    else if (m.surfaceDepth[c] > 0f)
                    {
                        float d = Mathf.Min(m.surfaceDepth[c], D);
                        layerMat[layers] = bed; layerDepth[layers] = d; layerBoost[layers++] = s.rubbleWeatheringBoost; used += d;
                    }
                    if (used < D) { layerMat[layers] = bed; layerDepth[layers] = D - used; layerBoost[layers++] = 0.3f; }

                    var top = surf ?? bed;
                    float retention = top.retention;
                    float perm = surf != null ? surf.permeability : m.surfaceDepth[c] > 0f ? 0.5f : bed.permeability;

                    var wat = m.Water(c);
                    float waterKg = wat != null ? Mathf.Min(m.waterDepth[c], D) * wat.density : 0f;

                    for (int e = 0; e < E; e++)
                    {
                        var el = elements[e];
                        float r = 0f;
                        for (int l = 0; l < layers; l++)
                        {
                            var mat = layerMat[l];
                            float frac = Mathf.Min(1f, mat.weatheringRate * layerBoost[l] * climate * s.weatheringSpeed);
                            r += layerDepth[l] * mat.density * mat.Get(el) * 0.001f * frac * s.mineralRichness;
                        }
                        if (el == Organism.Nutrient.Nitrogen) r += s.nitrogenDeposition * rain / 1000f;

                        float loss = 0.05f + GroundMaterialLibrary.Mobility(el) * (rain / 1000f) * (0.3f + perm) * (1f - retention);
                        int i = e * n + c;
                        if (wat != null)
                        {
                            // Dissolved in the water, renewed by inflow about once a year, plus what the bed gives off.
                            float dissolved = waterKg * wat.Get(el) * 0.001f;
                            m.release[i] = dissolved + r / loss;
                            m.lossRate[i] = 1f;
                        }
                        else
                        {
                            m.release[i] = r;
                            m.lossRate[i] = loss;
                        }
                        m.available[i] = m.release[i] / m.lossRate[i];
                    }
                }
            }
        }

        /// <summary>Binary min-heap of cell indices keyed by height (for the priority flood).</summary>
        sealed class MinHeap
        {
            readonly int[] items;
            readonly float[] keys;
            public int Count { get; private set; }

            public MinHeap(int capacity) { items = new int[capacity]; keys = new float[capacity]; }

            public void Push(int item, float key)
            {
                int i = Count++;
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (keys[p] <= key) break;
                    items[i] = items[p]; keys[i] = keys[p]; i = p;
                }
                items[i] = item; keys[i] = key;
            }

            public int Pop()
            {
                int top = items[0];
                int last = items[--Count];
                float lk = keys[Count];
                int i = 0;
                while (true)
                {
                    int l = 2 * i + 1;
                    if (l >= Count) break;
                    int r = l + 1;
                    int ch = r < Count && keys[r] < keys[l] ? r : l;
                    if (keys[ch] >= lk) break;
                    items[i] = items[ch]; keys[i] = keys[ch]; i = ch;
                }
                if (Count > 0) { items[i] = last; keys[i] = lk; }
                return top;
            }
        }
    }
}
