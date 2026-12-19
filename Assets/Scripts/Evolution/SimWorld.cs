using System.Collections.Generic;
using Evolution.Organism;
using Evolution.World;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// A square grid of ground cells centred on the origin, made by the procedural world generator (a biome): hills and
    /// valleys, ponds and rivers, rock and sediment with nutrient pools, and a climate. Each cell has a water supply,
    /// a toxicity (poison patches and salt), a mean temperature and a light factor (slopes facing the sun get more),
    /// and can hold one trunk. Open water and ice can't hold trees, but creatures drink at the water's edge.
    /// Light and water competition are resolved per cell.
    ///
    /// Time: one day is one sun cycle (noon at .5), one year is 360 days (midsummer at day 180). The sun's path is
    /// worked out from the latitude, so summer days are longer and brighter, and the seasons swing the temperature.
    /// </summary>
    public partial class SimWorld
    {
        public readonly int size;
        public readonly float cellSize;
        public readonly float extent;      // world width in metres
        public readonly float[] water;     // supply per m^2 per day
        public readonly float[] toxicity;  // 0..1
        /// <summary>Open water or ice: no trees can grow here.</summary>
        public readonly bool[] blocked;
        /// <summary>Open fresh or salt water (ponds, rivers, sea): creatures drink at its edge.</summary>
        public readonly bool[] openWater;
        /// <summary>Shallow open water (rivers, pond edges) that creatures can wade through, slowly.</summary>
        public readonly bool[] wadeable;
        /// <summary>Metres from the cell to the nearest open water (large if there's none).</summary>
        public readonly float[] waterDistance;
        /// <summary>Mean yearly air temperature, C.</summary>
        public readonly float[] temperature;
        /// <summary>Sunlight the ground gets over a day compared to flat ground (slopes facing the sun &gt; 1, facing away &lt; 1).</summary>
        public readonly float[] lightFactor;
        public readonly float[] height;    // metres
        /// <summary>The generated world behind this grid (soil materials, nutrient pools). Null for the old flat noise world.</summary>
        public readonly WorldMap map;

        readonly Vector3[] _normal;
        readonly SimSettings _s;

        public int CellCount => size * size;
        public float CellArea => cellSize * cellSize;
        public bool HasNutrients => map != null;

        public SimWorld(SimSettings s, int seed)
        {
            _s = s;
            size = CellsFor(s);
            cellSize = s.cellSize;
            extent = size * cellSize;
            int n = CellCount;
            water = new float[n]; toxicity = new float[n];
            blocked = new bool[n]; openWater = new bool[n]; wadeable = new bool[n]; waterDistance = new float[n];
            temperature = new float[n]; lightFactor = new float[n]; height = new float[n];
            _normal = new Vector3[n];

            var rng = new System.Random(seed);
            float ox = (float)rng.NextDouble() * 1000f, oy = (float)rng.NextDouble() * 1000f;
            float tx = (float)rng.NextDouble() * 1000f, ty = (float)rng.NextDouble() * 1000f;

            if (s.mapOverride != null) map = s.mapOverride;   // Phase 22: a biome tile cut from its biome's world
            else if (s.useGeneratedWorld)
            {
                if (s.regions != null && s.regions.Painted)
                    map = RegionWorld.Compose(s.regions, b => WorldSettingsFor(s, b), CellsFor(s), s.cellSize, seed);
                else
                {
                    var ws = WorldSettingsFor(s);
                    if (ws.daySwing >= 0f) s.dailyTemperatureSwing = ws.daySwing;   // (designer 2026-12-15: the biome's own swings)
                    if (ws.seasonSwing >= 0f) s.seasonTemperatureSwing = ws.seasonSwing;
                    map = WorldGenerator.Generate(ws, seed);
                }
            }

            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                int i = z * size + x;
                float wx = x * cellSize, wz = z * cellSize;
                // Poisoned patches (not from the rocks: think of them as natural toxins in the ground).
                float t = Mathf.PerlinNoise(tx + wx * 0.05f, ty + wz * 0.05f);
                float poison = Mathf.Clamp01((t - 0.62f) / 0.2f) * s.toxicPatchStrength;
                if (map != null)
                {
                    water[i] = Mathf.Lerp(s.waterRange.x, s.waterRange.y, map.soilWater[i]);
                    toxicity[i] = Mathf.Max(poison, map.Salinity(i));
                    openWater[i] = map.IsWater(i);
                    wadeable[i] = openWater[i] && (map.feature[i] == CellFeature.River || map.waterDepth[i] < 0.4f);
                    blocked[i] = openWater[i] || map.feature[i] == CellFeature.Glacier;
                    temperature[i] = map.temperature[i];
                    height[i] = map.SurfaceHeight(i);
                }
                else
                {
                    float w = 0.65f * Mathf.PerlinNoise(ox + wx * 0.035f, oy + wz * 0.035f)
                            + 0.35f * Mathf.PerlinNoise(ox + wx * 0.11f, oy + wz * 0.11f);
                    water[i] = Mathf.Lerp(s.waterRange.x, s.waterRange.y, Mathf.Clamp01((w - 0.2f) / 0.6f));
                    toxicity[i] = poison;
                    temperature[i] = s.flatWorldTemperature;
                }
            }
            ComputeWaterDistance();
            ComputeLight();
            ApplyRain();   // a drier or wetter world chosen in the setup
        }

        /// <summary>The biome used for the simulation's world, sized to the simulation's grid.</summary>
        public static WorldSettings WorldSettingsFor(SimSettings s) => WorldSettingsFor(s, s.biome, true);

        /// <summary>A named biome (or the built-in landscape for ""), sized to the simulation's grid.</summary>
        public static WorldSettings WorldSettingsFor(SimSettings s, string biome, bool useOverride = false)
        {
            WorldSettings ws = useOverride ? s.worldOverride?.Clone() : null;
            if (ws == null && !string.IsNullOrEmpty(biome) && s.embeddedBiomes != null && s.embeddedBiomes.TryGetValue(biome, out var kept) && kept != null) ws = kept.Clone();
            if (ws == null && s.OwnBiome(biome) is BiomeLevel own) ws = EvolvingBiomes.SettingsAt(own, new EvolvingBiomes.Climate());   // (designer 2026-12-16: a biome of the player's own)
            if (ws == null && EvolvingBiomes.Is(biome)) ws = EvolvingBiomes.SettingsAt(new BiomeLevel { biome = biome }, new EvolvingBiomes.Climate());   // (an evolving biome as it starts now, not an older file of it)
            if (ws == null && !string.IsNullOrEmpty(biome) && BiomeLibrary.Exists(biome)) ws = BiomeLibrary.Load(biome)?.settings?.Clone();
            if (ws == null && System.Array.IndexOf(EvolvingBiomes.All, biome) >= 0) ws = BiomeLibrary.Starting(biome).settings;   // (no file yet)
            if (ws == null)
            {
                // A small temperate landscape: mostly land, a few ponds and streams, a mild cold-to-warm gradient.
                ws = new WorldSettings
                {
                    oceanFraction = 0.05f, edgeFalloff = 0.2f, featureSize = 40f, reliefMetres = 6f,
                    coldEdgeTemperature = 6f, warmEdgeTemperature = 24f, altitudeCooling = 5f,
                    riverFraction = 0.02f, maxVolcanoes = 1,
                    // Step 166: a few low cliffs and a shallow canyon or two.
                    cliffs = 0.12f, cliffHeight = 2.5f, canyons = 0.25f, canyonDepth = 2.5f, peaks = 0.3f,
                    caves = 0.4f,
                };
            }
            ws.reliefSide = ws.size * ws.cellSize;   // (its own map, before it is sized to this grid)
            ws.size = CellsFor(s);
            ws.cellSize = s.cellSize;
            return ws;
        }

        void ComputeWaterDistance()
        {
            // Multi-source flood fill (8 neighbours) from every open water cell.
            int n = CellCount;
            var queue = new Queue<int>();
            for (int i = 0; i < n; i++)
            {
                waterDistance[i] = openWater[i] ? 0f : float.MaxValue;
                if (openWater[i]) queue.Enqueue(i);
            }
            float diag = cellSize * 1.4142f;
            while (queue.Count > 0)
            {
                int c = queue.Dequeue();
                int cx = c % size, cz = c / size;
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int x = cx + dx, z = cz + dz;
                    if (x < 0 || z < 0 || x >= size || z >= size) continue;
                    int k = z * size + x;
                    float d = waterDistance[c] + (dx != 0 && dz != 0 ? diag : cellSize);
                    if (d < waterDistance[k]) { waterDistance[k] = d; queue.Enqueue(k); }
                }
            }
            for (int i = 0; i < n; i++) if (waterDistance[i] == float.MaxValue) waterDistance[i] = extent * 2f;
        }

        void ComputeLight()
        {
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                int i = z * size + x;
                float hx = (height[z * size + Mathf.Min(size - 1, x + 1)] - height[z * size + Mathf.Max(0, x - 1)]) / (2f * cellSize);
                float hz = (height[Mathf.Min(size - 1, z + 1) * size + x] - height[Mathf.Max(0, z - 1) * size + x]) / (2f * cellSize);
                _normal[i] = new Vector3(-hx, 1f, -hz).normalized;
            }
            // Integrate one equinox day for every cell, relative to flat ground.
            const int Samples = 48;
            var sum = new float[CellCount];
            float flat = 0f;
            for (int k = 0; k < Samples; k++)
            {
                Vector3 sun = SunDirection((k + 0.5f) / Samples, 0f);
                if (sun.y <= 0f) continue;
                flat += sun.y;
                for (int i = 0; i < sum.Length; i++) sum[i] += Mathf.Max(0f, Vector3.Dot(_normal[i], sun));
            }
            for (int i = 0; i < sum.Length; i++) lightFactor[i] = flat > 0f ? sum[i] / flat : 1f;
            // Slopes move light around (sunny and shady sides) without changing the total over the land.
            double land = 0; int count = 0;
            for (int i = 0; i < sum.Length; i++) if (!blocked[i]) { land += lightFactor[i]; count++; }
            float mean = count > 0 ? (float)(land / count) : 1f;
            if (mean > 1e-3f) for (int i = 0; i < sum.Length; i++) lightFactor[i] /= mean;
        }

        // ---------------- Time and climate ----------------

        /// <summary>-1 in midwinter (day 0 of the year), +1 in midsummer (day 180).</summary>
        public static float Season(float day) => -Mathf.Cos(2f * Mathf.PI * Mathf.Repeat(day, 360f) / 360f);

        public static string SeasonName(float day)
        {
            float p = Mathf.Repeat(day, 360f) / 360f;
            return p < 0.125f || p >= 0.875f ? "winter" : p < 0.375f ? "spring" : p < 0.625f ? "summer" : "autumn";
        }

        /// <summary>Direction towards the sun at a time of day (0..1, noon = .5) in a season (-1..1). +x east, +y up, +z towards the warm (equator) edge.</summary>
        public Vector3 SunDirection(float timeOfDay, float season) => SunDirectionAt(_s.latitude, timeOfDay, season);

        /// <summary>The same, at any latitude (degrees).</summary>
        public static Vector3 SunDirectionAt(float latitudeDeg, float timeOfDay, float season)
        {
            float lat = latitudeDeg * Mathf.Deg2Rad;
            float decl = 23.4f * Mathf.Deg2Rad * season;
            float h = 2f * Mathf.PI * (timeOfDay - 0.5f);
            float east = -Mathf.Cos(decl) * Mathf.Sin(h);
            float up = Mathf.Sin(lat) * Mathf.Sin(decl) + Mathf.Cos(lat) * Mathf.Cos(decl) * Mathf.Cos(h);
            float south = Mathf.Sin(lat) * Mathf.Cos(decl) * Mathf.Cos(h) - Mathf.Cos(lat) * Mathf.Sin(decl);
            return new Vector3(east, up, south).normalized;
        }

        float _seasonDay = float.NaN, _seasonLight = 1f, _equinoxDaily = -1f, _yearlyDaily = -1f;

        /// <summary>Daily sunlight averaged over the year (the seasons share out the same yearly total, more in summer, less in winter).</summary>
        float YearlyMeanSun()
        {
            float total = 0f;
            for (int d = 0; d < 36; d++) total += DailySun(Season(d * 10f + 5f));
            return total / 36f;
        }

        /// <summary>Sunlight over a whole day in this season compared to the yearly mean (longer, higher summer days give more; averages 1 over a year).</summary>
        public float SeasonLight(float day)
        {
            float d = Mathf.Floor(day);
            if (d == _seasonDay) return _seasonLight * SunFactor;
            if (_yearlyDaily < 0f) _yearlyDaily = YearlyMeanSun();
            _seasonDay = d;
            _seasonLight = _yearlyDaily > 0f ? DailySun(Season(d)) / _yearlyDaily : 1f;
            return _seasonLight * SunFactor;
        }

        float DailySun(float season)
        {
            float total = 0f;
            for (int k = 0; k < 48; k++) total += Mathf.Max(0f, SunDirection((k + 0.5f) / 48f, season).y);
            return total;
        }

        /// <summary>Light reaching a cell over a day (1 = flat ground at the equinox): slope times season.</summary>
        public float DailyLight(int cell, float day) => (_s.slopeLight ? lightFactor[cell] : 1f) * SeasonLight(day) * CloudLight(cell, day);

        /// <summary>Light on a cell right now, at this time of day (0 at night). Averages to <see cref="DailyLight"/> over a day.</summary>
        public float LightNow(int cell, float day)
        {
            Vector3 sun = SunDirection(Mathf.Repeat(day, 1f), Season(day));
            if (sun.y <= 0f) return 0f;
            if (_equinoxDaily < 0f) _equinoxDaily = DailySun(0f);
            float k = 48f / Mathf.Max(1e-3f, _equinoxDaily);   // turns instant light into "fraction of an equinox day's mean"
            Vector3 n = _s.slopeLight ? _normal[cell] : Vector3.up;
            return Mathf.Max(0f, Vector3.Dot(n, sun)) * k * CloudLight(cell, day);
        }

        /// <summary>Mean air temperature of the cell on this day (yearly mean plus the season).</summary>
        public float Temperature(int cell, float day) => temperature[cell] + _s.seasonTemperatureSwing * Season(day) + TemperatureShift;

        // ---------------- Climate shift (world setup, roadmap step 110) ----------------

        float[] _baseWater;
        float _appliedRain = 1f;

        /// <summary>Degrees added to every cell's temperature right now.</summary>
        public float TemperatureShift => _s.temperatureOffset;

        // ---- The ground's colour, for camouflage (roadmap step 122) ----
        Color[] _soilColours, _tone;
        int _toneStep = int.MinValue;
        /// <summary>Days between recolourings of the camouflage background (snow comes and goes, grass browns).</summary>
        public const float ToneDays = 5f;

        /// <summary>The bare soil's colour per cell (worked out once).</summary>
        public Color[] SoilColours => _soilColours ??= GroundLook.SoilColours(this);

        /// <summary>
        /// The colour of the ground at a cell, as an animal standing there is seen against it (snow included). Recomputed every
        /// <see cref="ToneDays"/> days, always for the start of that stretch, so it depends only on the day.
        /// </summary>
        public Color GroundTone(int cell, float day)
        {
            int step = Mathf.FloorToInt(day / ToneDays);
            if (_tone == null || step != _toneStep)
            {
                _toneStep = step;
                _tone ??= new Color[CellCount];
                var soil = SoilColours;
                float d = step * ToneDays;
                for (int c = 0; c < _tone.Length; c++) _tone[c] = GroundLook.Tone(this, _s, soil[c], c, d);
            }
            return _tone[cell];
        }
        /// <summary>Sunlight multiplier right now.</summary>
        public float SunFactor => _s.sunlightFactor * (map != null ? map.settings.sunlight : 1f);
        /// <summary>Rain multiplier (the setup's rain setting).</summary>
        public float RainFactor => _s.rainfallFactor;

        /// <summary>Rescales the ground water to the current <see cref="RainFactor"/> (cheap when nothing changed).</summary>
        public void ApplyRain()
        {
            if (RainFactor == _appliedRain) return;
            RefreshWater();   // Phase 21: times how wet each cell is now (Rain.cs)
        }

        /// <summary>Air temperature right now (adds the day/night swing, warmest mid-afternoon).</summary>
        public float TemperatureNow(int cell, float day) =>
            Temperature(cell, day) + _s.dailyTemperatureSwing * Mathf.Sin(2f * Mathf.PI * (Mathf.Repeat(day, 1f) - 0.375f))
            + (map != null ? map.settings.DayOffset(Mathf.Repeat(day, 1f)) : 0f);   // a designed biome's temperatures through the day

        // ---------------- Nutrients ----------------

        /// <summary>Nutrient pool of a cell, kg per m^2 (0 without a generated world).</summary>
        public float Available(int cell, Nutrient n) { if (map == null) return 0f; CatchUp(cell); return map.Available(cell, n); }
        public float Take(int cell, Nutrient n, float kgPerM2)
        {
            if (map == null) return 0f;
            CatchUp(cell);
            float got = map.Take(cell, n, kgPerM2);
            if (soilFlow != null) { int s = GroundMaterialLibrary.SlotOf(n); if (s >= 0) soilFlow[s] -= got * CellArea; }
            return got;
        }
        public void Add(int cell, Nutrient n, float kgPerM2)
        {
            if (map == null || cell < 0) return;
            CatchUp(cell);
            map.Add(cell, n, kgPerM2);
            if (soilFlow != null && kgPerM2 > 0f) { int s = GroundMaterialLibrary.SlotOf(n); if (s >= 0) soilFlow[s] += kgPerM2 * CellArea; }
        }

        /// <summary>Designer 2026-12-16 (one soil): kg of each ground element its bodies have put into the soil (less what they took)
        /// since it was last cleared; null = not counted.</summary>
        public float[] soilFlow;

        /// <summary>Designer 2026-12-16 (one soil): how full the soil of open land is, for one element: its pools over the pools they
        /// settle at (1 = settled, below 1 = drawn down); -1 if nothing there settles (no wash-out).</summary>
        public float SoilFullness(int slot)
        {
            if (map == null) return -1f;
            CatchUpAll();
            int n = map.CellCount;
            float have = 0f, settle = 0f;
            for (int z = 0; z < activeH; z++)
            for (int x = 0; x < activeW; x++)
            {
                int c = z * size + x, i = slot * n + c;
                if (blocked[c] || map.lossRate[i] <= 0f) continue;
                have += map.available[i]; settle += map.release[i] * _s.soilNutrientFactor / map.lossRate[i];
            }
            return settle > 0f ? have / settle : -1f;
        }

        /// <summary>Designer 2026-12-16 (one soil): sets every open cell's pool of one element to this share of the pool it settles at.</summary>
        public void SetSoilFullness(int slot, float share)
        {
            if (map == null || share < 0f) return;
            CatchUpAll();
            int n = map.CellCount;
            for (int z = 0; z < activeH; z++)
            for (int x = 0; x < activeW; x++)
            {
                int c = z * size + x, i = slot * n + c;
                if (blocked[c] || map.lossRate[i] <= 0f) continue;
                map.available[i] = map.release[i] * _s.soilNutrientFactor / map.lossRate[i] * share;
            }
        }

        /// <summary>Designer 2026-12-16 (one soil): adds (or, if negative, takes) this many kg per m^2 of one element on every open cell.</summary>
        public void SpreadOnSoil(Nutrient n, float kgPerM2)
        {
            if (map == null || kgPerM2 == 0f) return;
            CatchUpAll();
            for (int z = 0; z < activeH; z++)
            for (int x = 0; x < activeW; x++)
            {
                int c = z * size + x;
                if (blocked[c]) continue;
                if (kgPerM2 > 0f) map.Add(c, n, kgPerM2); else map.Take(c, n, -kgPerM2);
            }
        }
        /// <summary>Weathering refills the pools, rain washes them out (every chunk, every time: the old way).</summary>
        public void StepSoil(float days) { CatchUpAll(); map?.Step(days, _s.soilNutrientFactor); }

        // ---------------- Soil chunks (roadmap step 106) ----------------
        // The soil is cut into square chunks. A chunk with roots or a crown in it steps every tree tick. An idle chunk (nothing
        // growing there) only steps every few ticks, all its waiting time at once: weathering and wash-out have an exact closed
        // form, so stepping 3 x 10 days or 30 days in one go gives the same pools (to rounding). Anything that reads, takes from
        // or adds to an idle chunk first brings that chunk up to date, so nobody ever sees a stale pool.

        int _chunkCells, _chunkSide;
        int[] _chunkOfCell;
        float[] _chunkPendingYears, _chunkYears;
        bool[] _chunkActive;
        int _soilTick;

        public int ChunkCount { get { EnsureChunks(); return _chunkSide * _chunkSide; } }
        public int[] ChunkOfCell { get { EnsureChunks(); return _chunkOfCell; } }

        void EnsureChunks()
        {
            int cc = Mathf.Max(1, _s.chunkCells);
            if (_chunkOfCell != null && _chunkCells == cc) return;
            CatchUpAll();
            _chunkCells = cc;
            _chunkSide = (size + cc - 1) / cc;
            _chunkOfCell = new int[CellCount];
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
                _chunkOfCell[z * size + x] = (z / cc) * _chunkSide + x / cc;
            _chunkPendingYears = new float[ChunkCount];
            _chunkYears = new float[ChunkCount];
            _chunkActive = new bool[ChunkCount];
            BuildChunkViews();
        }

        /// <summary>Forgets which chunks have something growing in them (call before marking this tick's roots and crowns).</summary>
        public void ClearActiveChunks()
        {
            EnsureChunks();
            System.Array.Clear(_chunkActive, 0, _chunkActive.Length);
        }

        /// <summary>Marks the chunks of these cells as active (they step every tick) and brings them up to date now.</summary>
        public void MarkActive(List<int> cells)
        {
            for (int i = 0; i < cells.Count; i++)
            {
                int ch = _chunkOfCell[cells[i]];
                if (_chunkActive[ch]) continue;
                _chunkActive[ch] = true;
                if (_chunkPendingYears[ch] > 0f) StepChunk(ch, _chunkPendingYears[ch]);
            }
        }

        /// <summary>
        /// Marks every chunk overlapping the square around a disk (a tree's roots or crown) as active: a cheap superset of the
        /// chunks of its cells (an extra active chunk just steps every tick, exactly as without chunks).
        /// </summary>
        public void MarkActive(Vector2 center, float radius)
        {
            float half = extent * 0.5f;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((center.x - radius + half) / cellSize), 0, size - 1) / _chunkCells;
            int x1 = Mathf.Clamp(Mathf.FloorToInt((center.x + radius + half) / cellSize), 0, size - 1) / _chunkCells;
            int z0 = Mathf.Clamp(Mathf.FloorToInt((center.y - radius + half) / cellSize), 0, size - 1) / _chunkCells;
            int z1 = Mathf.Clamp(Mathf.FloorToInt((center.y + radius + half) / cellSize), 0, size - 1) / _chunkCells;
            for (int cz = z0; cz <= z1; cz++)
            for (int cx = x0; cx <= x1; cx++)
            {
                int ch = cz * _chunkSide + cx;
                if (_chunkActive[ch]) continue;
                _chunkActive[ch] = true;
                if (_chunkPendingYears[ch] > 0f) StepChunk(ch, _chunkPendingYears[ch]);
            }
        }

        void CatchUp(int cell)
        {
            if (_chunkPendingYears == null || cell < 0) return;
            int ch = _chunkOfCell[cell];
            if (_chunkPendingYears[ch] > 0f) StepChunk(ch, _chunkPendingYears[ch]);
        }

        /// <summary>Brings every idle chunk up to date (before saving, or before reading the raw pools).</summary>
        public void CatchUpAll()
        {
            if (_chunkPendingYears == null) return;
            for (int ch = 0; ch < _chunkPendingYears.Length; ch++)
                if (_chunkPendingYears[ch] > 0f) StepChunk(ch, _chunkPendingYears[ch]);
        }

        void StepChunk(int ch, float years)
        {
            _chunkPendingYears[ch] = 0f;
            if (map == null || years <= 0f) return;
            int cc = _chunkCells, x0 = (ch % _chunkSide) * cc, z0 = (ch / _chunkSide) * cc;
            int x1 = Mathf.Min(size, x0 + cc), z1 = Mathf.Min(size, z0 + cc), n = CellCount, slots = WorldMap.ElementCount;
            for (int s = 0; s < slots; s++)
            for (int z = z0; z < z1; z++)
            for (int x = x0; x < x1; x++)
            {
                int i = s * n + z * size + x;
                map.available[i] = SoilKernel(map.available[i], map.release[i] * _s.soilNutrientFactor, map.lossRate[i], years);
            }
        }

        /// <summary>One pool after <paramref name="years"/> of weathering (release) and wash-out (loss), exactly as <see cref="WorldMap.Step"/>.</summary>
        public static float SoilKernel(float available, float release, float loss, float years)
        {
            if (loss <= 0f) return available + release * years;
            float eq = release / loss;
            return eq + (available - eq) * Mathf.Exp(-loss * years);
        }

        /// <summary>
        /// Decides how long each chunk steps this tick (active chunks: this tick's days; idle chunks: nothing, or all their
        /// waiting time on their turn, staggered so the work is spread out). Returns per-chunk years (0 = skip).
        /// </summary>
        public float[] PlanSoilStep(float days)
        {
            EnsureChunks();
            float years = days / WorldMap.DaysPerYear;
            int interval = Mathf.Max(1, _s.idleChunkInterval);
            _soilTick++;
            for (int ch = 0; ch < _chunkYears.Length; ch++)
            {
                float total = _chunkPendingYears[ch] + years;
                if (interval <= 1 || _chunkActive[ch] || (_soilTick + ch) % interval == 0) { _chunkYears[ch] = total; _chunkPendingYears[ch] = 0f; }
                else { _chunkYears[ch] = 0f; _chunkPendingYears[ch] = total; }
            }
            return _chunkYears;
        }

        /// <summary>The chunked soil step without jobs: plans the step and runs it chunk by chunk.</summary>
        public void StepSoilChunked(float days)
        {
            if (map == null) return;
            var years = PlanSoilStep(days);
            for (int ch = 0; ch < years.Length; ch++)
                if (years[ch] > 0f) StepChunk(ch, years[ch]);
        }

        // ---------------- Geometry ----------------

        /// <summary>Phase 22: a biome tile. Only the cells from the corner up to (<see cref="activeW"/>, <see cref="activeH"/>) are in use,
        /// and its edges wrap around: a body walking off one side comes in on the other.</summary>
        public bool wraps;
        public int activeW, activeH;

        /// <summary>Makes this world a tile using the first <paramref name="w"/> × <paramref name="h"/> cells; the rest hold nothing.</summary>
        public void SetTile(int w, int h)
        {
            wraps = true;
            activeW = Mathf.Clamp(w, 1, size); activeH = Mathf.Clamp(h, 1, size);
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                int i = z * size + x;
                bool use = x < activeW && z < activeH;
                if (!use) { blocked[i] = true; openWater[i] = false; wadeable[i] = false; }
                else if (_restore != null) { blocked[i] = _restore[i].blocked; openWater[i] = _restore[i].open; wadeable[i] = _restore[i].wade; }
            }
        }

        (bool blocked, bool open, bool wade)[] _restore;

        /// <summary>Remembers each cell's ground before <see cref="SetTile"/> hides the unused ones, so a tile can grow into them later.</summary>
        public void KeepGround()
        {
            _restore = new (bool, bool, bool)[CellCount];
            for (int i = 0; i < CellCount; i++) _restore[i] = (blocked[i], openWater[i], wadeable[i]);
        }

        static float Mod(float a, float m) { float r = a % m; return r < 0f ? r + m : r; }

        /// <summary>A position brought back onto a wrapping tile (unchanged on an ordinary world).</summary>
        public Vector2 Wrap(Vector2 p)
        {
            if (!wraps) return p;
            float x0 = -extent * 0.5f;
            return new Vector2(x0 + Mod(p.x - x0, activeW * cellSize), x0 + Mod(p.y - x0, activeH * cellSize));
        }

        /// <summary>From a to b the short way (across a wrapping tile's edge if that is shorter).</summary>
        public Vector2 Delta(Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            if (!wraps) return d;
            float W = activeW * cellSize, H = activeH * cellSize;
            d.x -= W * Mathf.Round(d.x / W); d.y -= H * Mathf.Round(d.y / H);
            return d;
        }

        public bool InBounds(Vector2 p) => wraps || (Mathf.Abs(p.x) < extent * 0.5f && Mathf.Abs(p.y) < extent * 0.5f);

        public int CellOf(Vector2 p)
        {
            if (wraps) p = Wrap(p);
            int x = Mathf.FloorToInt((p.x + extent * 0.5f) / cellSize);
            int z = Mathf.FloorToInt((p.y + extent * 0.5f) / cellSize);
            if (wraps) { x = Mathf.Clamp(x, 0, activeW - 1); z = Mathf.Clamp(z, 0, activeH - 1); }
            if (x < 0 || z < 0 || x >= size || z >= size) return -1;
            return z * size + x;
        }

        public Vector2 CellCenter(int c) =>
            new Vector2((c % size + 0.5f) * cellSize - extent * 0.5f, (c / size + 0.5f) * cellSize - extent * 0.5f);

        /// <summary>All cells whose centre lies within the disk (at least the cell under the centre).</summary>
        int[] _diskStamp = new int[0]; int _diskMark;
        public void Disk(Vector2 center, float radius, List<int> cells)
        {
            cells.Clear();
            float r2 = radius * radius;
            int x0 = Mathf.FloorToInt((center.x - radius + extent * 0.5f) / cellSize);
            int x1 = Mathf.FloorToInt((center.x + radius + extent * 0.5f) / cellSize);
            int z0 = Mathf.FloorToInt((center.y - radius + extent * 0.5f) / cellSize);
            int z1 = Mathf.FloorToInt((center.y + radius + extent * 0.5f) / cellSize);
            if (wraps)
            {
                // On a tile the disk wraps around its edges (each cell at most once). A disk wider than the tile both ways covers all of it:
                // its cells are listed once, not once per wrap (a body much bigger than its piece used to take minutes a day here).
                if (x1 - x0 + 1 >= 2 * activeW && z1 - z0 + 1 >= 2 * activeH)
                {
                    for (int z = 0; z < activeH; z++) for (int x = 0; x < activeW; x++) cells.Add(z * size + x);
                    return;
                }
                if (_diskStamp.Length != CellCount) { _diskStamp = new int[CellCount]; _diskMark = 0; }
                if (++_diskMark == int.MaxValue) { System.Array.Clear(_diskStamp, 0, _diskStamp.Length); _diskMark = 1; }
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    var off = new Vector2((x + 0.5f) * cellSize - extent * 0.5f, (z + 0.5f) * cellSize - extent * 0.5f);
                    if ((off - center).sqrMagnitude > r2) continue;
                    int wx = ((x % activeW) + activeW) % activeW, wz = ((z % activeH) + activeH) % activeH, c = wz * size + wx;
                    if (_diskStamp[c] != _diskMark) { _diskStamp[c] = _diskMark; cells.Add(c); }
                }
            }
            else
            for (int z = Mathf.Max(0, z0); z <= Mathf.Min(size - 1, z1); z++)
            for (int x = Mathf.Max(0, x0); x <= Mathf.Min(size - 1, x1); x++)
            {
                int c = z * size + x;
                if ((CellCenter(c) - center).sqrMagnitude <= r2) cells.Add(c);
            }
            if (cells.Count == 0)
            {
                int c = CellOf(center);
                if (c >= 0) cells.Add(c);
            }
        }

        /// <summary>The direction (degrees, 0 = +z) of the steepest drop in water distance around a point: the way to the nearest water.</summary>
        public float HeadingToWater(Vector2 p, float fallback)
        {
            int c = CellOf(p);
            if (c < 0) return fallback;
            int cx = c % size, cz = c / size;
            float best = waterDistance[c];
            float heading = fallback;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dz == 0) continue;
                int x = cx + dx, z = cz + dz;
                if (x < 0 || z < 0 || x >= size || z >= size) continue;
                float d = waterDistance[z * size + x];
                if (d < best) { best = d; heading = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg; }
            }
            return heading;
        }
    }
}
