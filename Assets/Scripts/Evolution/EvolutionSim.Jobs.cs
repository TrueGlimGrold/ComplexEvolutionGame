using System;
using System.Collections.Generic;
using Evolution.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// The tree tick as Burst-compiled jobs (roadmap steps 101 and 103). Each tick the trees' hot numbers are copied into
    /// flat arrays (struct-of-arrays: canopy and root cells as one list with start offsets, heights, absorptance, uptake...),
    /// the jobs run, and the results are copied back. The jobs do exactly what the plain code in EvolutionSim.cs and
    /// EvolutionSim.Environment.cs does, in the same order, so the results match to rounding:
    /// <list type="bullet">
    /// <item>light: canopies layered per cell, tallest first;</item>
    /// <item>water: roots in a cell share its supply by demand;</item>
    /// <item>nutrients: roots claim, take and drop litter (one job, in tree order, as the pools shrink);</item>
    /// <item>soil: weathering and wash-out of every pool, on all cores, chunk by chunk (see SimWorld's soil chunks).</item>
    /// </list>
    /// The per-tree bookkeeping (damage causes, ageing, growing up, reproduction with the random generator) stays plain C#:
    /// it is about a millisecond for 20,000 trees.
    /// </summary>
    public partial class EvolutionSim
    {
        bool UseJobs => settings.useJobs;

        // Flat copies of the trees' cell lists (reused between ticks).
        int[] _canopyStart = new int[1], _canopyFlat = new int[256], _rootStart = new int[1], _rootFlat = new int[256];
        float[] _height = new float[64], _absorb = new float[64], _capPerCell = new float[64];
        float[] _need = new float[256], _affinity = new float[256], _vigor = new float[64], _upkeepF = new float[64];

        static void Grow<T>(ref T[] a, int n) { if (a.Length < n) a = new T[Mathf.NextPowerOfTwo(n)]; }

        /// <summary>Builds the flat cell lists for this tick and marks the soil chunks that have roots or crowns in them.</summary>
        void FlattenTrees()
        {
            int n = trees.Count;
            Grow(ref _canopyStart, n + 1); Grow(ref _rootStart, n + 1);
            Grow(ref _height, n); Grow(ref _absorb, n); Grow(ref _capPerCell, n); Grow(ref _vigor, n); Grow(ref _upkeepF, n);
            Grow(ref _need, n * TreeSoil.Count); Grow(ref _affinity, n * TreeSoil.Count);
            int nc = 0, nr = 0;
            for (int i = 0; i < n; i++) { nc += trees[i].canopyCells.Count; nr += trees[i].rootCells.Count; }
            Grow(ref _canopyFlat, nc); Grow(ref _rootFlat, nr);
            nc = 0; nr = 0;
            for (int i = 0; i < n; i++)
            {
                var t = trees[i];
                _canopyStart[i] = nc; _rootStart[i] = nr;
                t.canopyCells.CopyTo(_canopyFlat, nc); nc += t.canopyCells.Count;
                t.rootCells.CopyTo(_rootFlat, nr); nr += t.rootCells.Count;
                _height[i] = t.body.canopyHeight;
                _absorb[i] = t.absorptance;
            }
            _canopyStart[n] = nc; _rootStart[n] = nr;
        }

        /// <summary>Marks the chunks with roots or crowns as active for this tick's soil step (and brings them up to date).</summary>
        void MarkActiveChunks()
        {
            if (world.map == null) return;
            world.ClearActiveChunks();
            foreach (var t in trees) { world.MarkActive(t.pos, t.body.rootRadius); world.MarkActive(t.CrownCenter, t.body.crownRadius); }
        }

        static NativeArray<T> Native<T>(T[] src, int count) where T : struct
        {
            var a = new NativeArray<T>(Mathf.Max(1, count), Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            if (count > 0) NativeArray<T>.Copy(src, a, count);
            return a;
        }

        // ---------------- Light ----------------

        void AllocateLightJob()
        {
            int n = trees.Count, cells = world.CellCount, entriesCount = _canopyStart[n];
            using var canopyStart = Native(_canopyStart, n + 1);
            using var canopyFlat = Native(_canopyFlat, entriesCount);
            using var height = Native(_height, n);
            using var absorb = Native(_absorb, n);
            using var light = Native(world.lightFactor, cells);
            using var intercept = new NativeArray<float>(Mathf.Max(1, n), Allocator.TempJob);
            using var cellStart = new NativeArray<int>(cells + 1, Allocator.TempJob);
            using var entries = new NativeArray<int>(Mathf.Max(1, entriesCount), Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            using var treeOf = new NativeArray<int>(Mathf.Max(1, entriesCount), Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            using var share = new NativeArray<float>(Mathf.Max(1, entriesCount), Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var sort = new LightSortJob { trees = n, cells = cells, canopyStart = canopyStart, canopyFlat = canopyFlat, cellStart = cellStart, entries = entries, treeOf = treeOf }
                .Schedule();
            var pass = new LightCellJob
            {
                season = world.SeasonLight(day), slope = settings.slopeLight, area = world.CellArea,
                cellStart = cellStart, entries = entries, treeOf = treeOf, height = height, absorptance = absorb, light = light, share = share,
            }.Schedule(cells, 256, sort);
            new LightSumJob { canopyStart = canopyStart, share = share, intercept = intercept }.Schedule(n, 256, pass).Complete();
            for (int i = 0; i < n; i++) trees[i].intercept = intercept[i];
        }

        /// <summary>Light, step 1: sorts every (tree, canopy cell) entry by cell, in tree order (a counting sort, as AllocateLight builds its lists).</summary>
        [BurstCompile(CompileSynchronously = true)]
        struct LightSortJob : IJob
        {
            public int trees, cells;
            [ReadOnly] public NativeArray<int> canopyStart, canopyFlat;
            public NativeArray<int> cellStart, entries, treeOf;

            public void Execute()
            {
                for (int t = 0; t < trees; t++)
                    for (int k = canopyStart[t]; k < canopyStart[t + 1]; k++) { cellStart[canopyFlat[k] + 1]++; treeOf[k] = t; }
                for (int c = 0; c < cells; c++) cellStart[c + 1] += cellStart[c];
                var fill = new NativeArray<int>(cells, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                for (int c = 0; c < cells; c++) fill[c] = cellStart[c];
                for (int k = 0; k < canopyStart[trees]; k++) entries[fill[canopyFlat[k]]++] = k;   // entries hold flat indices
                fill.Dispose();
            }
        }

        /// <summary>Light, step 2 (all cores, one cell each): tallest canopy first, each takes its share and shades the ones below.</summary>
        [BurstCompile(CompileSynchronously = true)]
        struct LightCellJob : IJobParallelFor
        {
            public float season, area;
            public bool slope;
            [ReadOnly] public NativeArray<int> cellStart, treeOf;
            [ReadOnly] public NativeArray<float> height, absorptance, light;
            [NativeDisableParallelForRestriction] public NativeArray<int> entries;   // each cell sorts only its own range
            [NativeDisableParallelForRestriction] public NativeArray<float> share;   // indexed by flat entry: each written by one cell

            public void Execute(int c)
            {
                int s = cellStart[c], e = cellStart[c + 1];
                if (s == e) return;
                // Stable insertion sort, tallest first (as in AllocateLight).
                for (int a = s + 1; a < e; a++)
                {
                    int key = entries[a];
                    float h = height[treeOf[key]];
                    int j = a - 1;
                    while (j >= s && height[treeOf[entries[j]]] < h) { entries[j + 1] = entries[j]; j--; }
                    entries[j + 1] = key;
                }
                float l = (slope ? light[c] : 1f) * season;   // = SimWorld.DailyLight
                for (int a = s; a < e; a++)
                {
                    int k = entries[a], t = treeOf[k];
                    share[k] = l * absorptance[t] * area;
                    l *= 1f - absorptance[t];
                }
            }
        }

        /// <summary>Light, step 3 (all cores, one tree each): adds up its shares in cell order, exactly as AllocateLight does.</summary>
        [BurstCompile(CompileSynchronously = true)]
        struct LightSumJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<int> canopyStart;
            [ReadOnly] public NativeArray<float> share;
            public NativeArray<float> intercept;

            public void Execute(int t)
            {
                float sum = 0f;
                for (int k = canopyStart[t]; k < canopyStart[t + 1]; k++) sum += share[k];
                intercept[t] = sum;
            }
        }

        // ---------------- Water ----------------

        void AllocateWaterJob()
        {
            int n = trees.Count, cells = world.CellCount;
            for (int i = 0; i < n; i++)
            {
                var t = trees[i];
                var st = t.variant.stats;
                float vig = t.vigor, hf = 0.3f + 0.7f * t.health;
                float capacity = st.rootWaterAbsorb * vig * (1f + 0.25f * st.moistureSense * vig) * t.body.roots.effectiveSurfaceArea * hf;
                t.capPerCell = capacity / Mathf.Max(1, t.rootCells.Count);
                _capPerCell[i] = t.capPerCell;
            }
            using var rootStart = Native(_rootStart, n + 1);
            using var rootFlat = Native(_rootFlat, _rootStart[n]);
            using var cap = Native(_capPerCell, n);
            using var water = Native(world.water, cells);
            using var demand = new NativeArray<float>(cells, Allocator.TempJob);
            using var got = new NativeArray<float>(Mathf.Max(1, n), Allocator.TempJob);
            new WaterJob { trees = n, area = world.CellArea, rootStart = rootStart, rootFlat = rootFlat, capPerCell = cap, water = water, demand = demand, got = got }.Run();
            for (int i = 0; i < n; i++) trees[i].water = got[i];
        }

        [BurstCompile(CompileSynchronously = true)]
        struct WaterJob : IJob
        {
            public int trees;
            public float area;
            [ReadOnly] public NativeArray<int> rootStart, rootFlat;
            [ReadOnly] public NativeArray<float> capPerCell, water;
            public NativeArray<float> demand, got;

            public void Execute()
            {
                for (int t = 0; t < trees; t++)
                    for (int k = rootStart[t]; k < rootStart[t + 1]; k++) demand[rootFlat[k]] += capPerCell[t];
                for (int t = 0; t < trees; t++)
                {
                    float w = 0f;
                    for (int k = rootStart[t]; k < rootStart[t + 1]; k++)
                    {
                        int c = rootFlat[k];
                        w += capPerCell[t] * math.min(1f, water[c] * area / math.max(1e-6f, demand[c]));
                    }
                    got[t] = w;
                }
            }
        }

        // ---------------- Nutrients and soil ----------------

        /// <summary>The soil pools as a job array for this tick (copied in before the nutrients, copied back after the soil step).</summary>
        NativeArray<float> _soilNative;
        bool _soilNativeLive;

        void BeginSoil()
        {
            if (world.map == null) return;
            _soilNative = new NativeArray<float>(world.map.available, Allocator.TempJob);
            _soilNativeLive = true;
        }

        void EndSoil()
        {
            if (!_soilNativeLive) return;
            _soilNative.CopyTo(world.map.available);
            _soilNative.Dispose();
            _soilNativeLive = false;
        }

        void AllocateNutrientsJob(float dt)
        {
            int n = trees.Count;
            foreach (var t in trees) t.nutrientFactor = 1f;
            if (!settings.treeNutrients || !world.HasNutrients || !_soilNativeLive) return;
            const int K = TreeSoil.Count;
            var slots = new int[K];
            var perKg = new float[K];
            for (int k = 0; k < K; k++)
            {
                slots[k] = GroundMaterialLibrary.SlotOf(TreeSoil.Nutrients[k]);
                perKg[k] = _poolPerKg[k] = TreeSoil.PoolPerKg(k, settings);
            }
            for (int i = 0; i < n; i++)
            {
                var t = trees[i];
                _vigor[i] = t.vigor; _upkeepF[i] = t.upkeepFactor;
                for (int k = 0; k < K; k++)
                {
                    _need[i * K + k] = t.body.nutrientNeed[k];
                    _affinity[i * K + k] = t.variant.stats.rootAffinity[k];
                }
            }
            using var rootStart = Native(_rootStart, n + 1);
            using var rootFlat = Native(_rootFlat, _rootStart[n]);
            using var canopyStart = Native(_canopyStart, n + 1);
            using var canopyFlat = Native(_canopyFlat, _canopyStart[n]);
            using var need = Native(_need, n * K);
            using var affinity = Native(_affinity, n * K);
            using var vigor = Native(_vigor, n);
            using var upkeepF = Native(_upkeepF, n);
            using var slotArr = Native(slots, K);
            using var perKgArr = Native(perKg, K);
            using var claim = new NativeArray<float>(world.CellCount * K, Allocator.TempJob);
            using var factor = new NativeArray<float>(Mathf.Max(1, n * K), Allocator.TempJob);
            long tRun = SimProfiler.Start();
            new NutrientJob
            {
                trees = n, cells = world.CellCount, dt = dt, area = world.CellArea, maxTake = settings.maxPoolTakePerTick, litterReturn = settings.litterReturn,
                rootStart = rootStart, rootFlat = rootFlat, canopyStart = canopyStart, canopyFlat = canopyFlat, need = need, affinity = affinity,
                vigor = vigor, upkeepFactor = upkeepF, slots = slotArr, perKg = perKgArr, claim = claim, factor = factor, available = _soilNative,
            }.Schedule(K, 1).Complete();
            SimProfiler.Stop(SimProfiler.Section.NutrientJobRun, tRun);
            for (int i = 0; i < n; i++)
            {
                float m = 1f;
                for (int k = 0; k < K; k++) m = Mathf.Min(m, factor[k * n + i]);
                trees[i].nutrientFactor = m;
            }
        }

        /// <summary>
        /// Root uptake (all cores, one nutrient each: the nutrients use separate soil pools, so they don't interfere). For its
        /// nutrient, in tree order as in AllocateNutrients: every tree claims a share of each root cell, then takes its share while
        /// the pools shrink, and drops part of it as litter under its crown.
        /// </summary>
        [BurstCompile(CompileSynchronously = true)]
        struct NutrientJob : IJobParallelFor
        {
            public int trees, cells;
            public float dt, area, maxTake, litterReturn;
            [ReadOnly] public NativeArray<int> rootStart, rootFlat, canopyStart, canopyFlat, slots;
            [ReadOnly] public NativeArray<float> need, affinity, vigor, upkeepFactor, perKg;
            [NativeDisableParallelForRestriction] public NativeArray<float> claim, factor, available;   // each nutrient uses its own slice

            float Want(int t, int k)
            {
                int roots = rootStart[t + 1] - rootStart[t];
                if (roots == 0) return 0f;
                return need[t * TreeSoil.Count + k] * perKg[k] * dt * upkeepFactor[t] / roots;
            }

            public void Execute(int k)
            {
                int slot = slots[k], c0 = k * cells, f0 = k * trees;
                for (int t = 0; t < trees; t++) factor[f0 + t] = 1f;
                for (int t = 0; t < trees; t++)
                {
                    float cl = Want(t, k) * math.max(0.05f, affinity[t * TreeSoil.Count + k] * vigor[t]);
                    for (int r = rootStart[t]; r < rootStart[t + 1]; r++) claim[c0 + rootFlat[r]] += cl;
                }
                for (int t = 0; t < trees; t++)
                {
                    float want = Want(t, k);
                    if (want <= 0f) continue;
                    float cl = want * math.max(0.05f, affinity[t * TreeSoil.Count + k] * vigor[t]);
                    float got = 0f;
                    for (int r = rootStart[t]; r < rootStart[t + 1]; r++)
                    {
                        int c = rootFlat[r];
                        float cc = claim[c0 + c];
                        float pool = (slot < 0 ? 0f : available[slot * cells + c]) * area * maxTake;
                        float share = cc > 0f ? math.min(want, cl * math.min(1f, pool / cc)) : 0f;
                        float ask = share / area, taken = 0f;
                        if (slot >= 0 && ask > 0f)
                        {
                            int i = slot * cells + c;
                            taken = math.min(ask, available[i]);
                            available[i] -= taken;
                        }
                        got += taken * area;
                    }
                    int roots = rootStart[t + 1] - rootStart[t];
                    float needAll = want * roots;
                    factor[f0 + t] = needAll > 0f ? got / needAll : 1f;
                    float litter = got * litterReturn;
                    int crown = canopyStart[t + 1] - canopyStart[t];
                    if (litter > 0f && crown > 0)
                    {
                        float per = litter / crown / area;
                        if (slot >= 0 && per > 0f)
                            for (int q = canopyStart[t]; q < canopyStart[t + 1]; q++) available[slot * cells + canopyFlat[q]] += per;
                    }
                }
            }
        }

        void StepSoilJob(float dt)
        {
            var map = world.map;
            if (map == null || !_soilNativeLive) { world.StepSoilChunked(dt); return; }
            var years = world.PlanSoilStep(dt);
            var cache = SoilCache.For(map, world.ChunkOfCell);
            using var chunkYears = new NativeArray<float>(years, Allocator.TempJob);
            new SoilJob { cells = world.CellCount, available = _soilNative, release = cache.release, loss = cache.loss, chunkOf = cache.chunkOf, chunkYears = chunkYears }
                .Schedule(_soilNative.Length, 4096).Complete();
        }

        [BurstCompile(CompileSynchronously = true)]
        struct SoilJob : IJobParallelFor
        {
            public int cells;
            public NativeArray<float> available;
            [ReadOnly] public NativeArray<float> release, loss, chunkYears;
            [ReadOnly] public NativeArray<int> chunkOf;

            public void Execute(int i)
            {
                float years = chunkYears[chunkOf[i % cells]];
                if (years <= 0f) return;
                float l = loss[i];
                if (l <= 0f) { available[i] += release[i] * years; return; }
                float eq = release[i] / l;
                available[i] = eq + (available[i] - eq) * math.exp(-l * years);
            }
        }

        /// <summary>
        /// The soil's fixed numbers (weathering release, wash-out rate, chunk of each cell) as job arrays, kept for the last world
        /// used (they never change after the world is generated). Freed when another world needs it, and when Unity reloads or quits.
        /// </summary>
        sealed class SoilCache
        {
            public NativeArray<float> release, loss;
            public NativeArray<int> chunkOf;
            WorldMap _map; int[] _chunkSource;
            static SoilCache _current;
            static bool _hooked;

            public static SoilCache For(WorldMap map, int[] chunkOfCell)
            {
                if (_current != null && _current._map == map && _current._chunkSource == chunkOfCell) return _current;
                Free();
                if (!_hooked)
                {
                    _hooked = true;
                    AppDomain.CurrentDomain.DomainUnload += (_, __) => Free();
                    Application.quitting += Free;
                }
                _current = new SoilCache
                {
                    _map = map, _chunkSource = chunkOfCell,
                    release = new NativeArray<float>(map.release, Allocator.Persistent),
                    loss = new NativeArray<float>(map.lossRate, Allocator.Persistent),
                    chunkOf = new NativeArray<int>(chunkOfCell, Allocator.Persistent),
                };
                return _current;
            }

            public static void Free()
            {
                if (_current == null) return;
                _current.release.Dispose(); _current.loss.Dispose(); _current.chunkOf.Dispose();
                _current = null;
            }
        }

        // ---------------- The tick ----------------

        void UpdateTrees(float dt)
        {
            for (int i = 0; i < trees.Count; i++) UpdateTree(trees[i], dt);
        }

        /// <summary>Plants a tree of a variant (tools and stress tests). Null if the spot is taken, blocked or the world is full.</summary>
        public SimTree Plant(Variant v, Vector2 pos, LifeStage stage, float energy) => Spawn(v, pos, stage, energy);
    }
}

namespace Evolution.Sim
{
    /// <summary>Tells whether jobs really run as Burst code here (in the editor they can fall back to plain C# while compiling).</summary>
    public static class BurstProbe
    {
        [BurstCompile(CompileSynchronously = true)]
        struct ProbeJob : IJob
        {
            public NativeArray<int> result;
            public void Execute() { int v = 1; Managed(ref v); result[0] = v; }
            [BurstDiscard] static void Managed(ref int v) => v = 0;   // removed from Burst code
        }

        public static bool RunsAsBurst()
        {
            using var r = new NativeArray<int>(1, Allocator.TempJob);
            new ProbeJob { result = r }.Run();
            return r[0] == 1;
        }
    }
}
