using System.Collections.Generic;
using Evolution.Body;
using Evolution.Organism;
using Evolution.Sim;
using Evolution.World;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// The ground nutrients and how much of a cell's pool stands for a kilogram a body uses (roadmap step 185). Real tissue
    /// amounts are far bigger than the soil's available pools, so the soil sees every body's use scaled by one factor per
    /// nutrient: a reference rooted body (the small rooted founder) takes <see cref="SimSettings.soilDraw"/> of a rich-soil
    /// pool per m² of its root area a year.
    /// </summary>
    public static class Soil
    {
        public static readonly Nutrient[] Nutrients = Organism.Nutrients.Ground;
        public static int Count => Nutrients.Length;

        static float[] _needPerM2, _uptakePerArea;
        static float _waterUptakePerArea = -1f, _energyPerM2 = -1f;
        /// <summary>Forget the yardsticks (after the founder changes).</summary>
        public static void Reset() { _needPerM2 = null; Founders.Reset(); }

        static void Reference()
        {
            if (_needPerM2 != null) return;
            _inReference = true;
            CreatureForm f;
            try { f = Founders.RootedForm(); } finally { _inReference = false; }
            float area = Mathf.PI * f.rootSpread * f.rootSpread;
            // (designer 2026-12-16: one intake step, against the ground's hardness: the reference body on middling ground takes in what it always did)
            float hf = CreaturePopulation.HardnessFactor(f.body.intakeHardness, CreaturePopulation.UsualGroundHardness);
            var need2 = new float[Count];   // filled first, then shared (tiles on other threads read it the moment it is set)
            _uptakePerArea = new float[Count];
            for (int k = 0; k < Count; k++)
            {
                int i = CreatureNutrition.IndexOf(Nutrients[k]);
                float need = i >= 0 ? f.dailyNeeds[i] : 0f;
                need2[k] = Mathf.Max(1e-12f, need / Mathf.Max(0.1f, area));
                // The reference body takes in up to three times its need a day from rich soil (so it can fill its stores).
                _uptakePerArea[k] = 3f * need / Mathf.Max(1e-9f, f.soilUptake * hf);
            }
            _waterUptakePerArea = 3f * f.dailyNeeds[CreatureNutrition.WaterIndex] / Mathf.Max(1e-9f, f.soilUptake * hf);
            // Designer 2026-12-17: the ground as food. Each mineral comes in the share the ground holds it (rich soil's levels), times how well the
            // body's intake tissue takes it in (the same efficiency a gut has for food). One rate, set so the rooted founder still gets at
            // least three times every need.
            var founderEff = IntakeEfficiencies(f);
            float sumRich = 0f; for (int k = 0; k < Count; k++) sumRich += WorldMap.RichSoilLevel(Nutrients[k]);
            _groundShare = new float[Count];
            for (int k = 0; k < Count; k++) _groundShare[k] = WorldMap.RichSoilLevel(Nutrients[k]) / Mathf.Max(1e-9f, sumRich);
            float u = 0f;
            for (int k = 0; k < Count; k++)
            {
                int i = CreatureNutrition.IndexOf(Nutrients[k]);
                if (i < 0 || founderEff == null) continue;
                u = Mathf.Max(u, _uptakePerArea[k] / Mathf.Max(1e-9f, _groundShare[k] * founderEff[i]));
            }
            _groundRate = u;
            // 2026-12-10 (designer): the light on its sun-facing tissue over a day, standing in its group as founders are planted (its
            // neighbours' crowns and shadows counted), at the usual latitude. One number for every body.
            float absorbed = CreaturePopulation.GroupSunDaily(f, 40f, new SimSettings().foundersPerGroup, CreaturePopulation.FounderGroupRadius);
            _energyPerM2 = FounderLightMargin * f.body.energyUpkeep / Mathf.Max(1e-6f, absorbed);
            _needPerM2 = need2;
        }

        /// <summary>Soil kg (in a cell's pool) per real kg of ground nutrient k.</summary>
        public static float PoolPerKg(int k, SimSettings s) { Reference(); return s.soilDraw * WorldMap.RichSoilLevel(Nutrients[k]) / (EvolutionSim.DaysPerYear * _needPerM2[k]); }
        /// <summary>Real kg a day of nutrient k one m² (× absorption) of soil-taking surface can take in from rich soil.</summary>
        public static float UptakePerArea(int k) { Reference(); return _uptakePerArea[k]; }

        /// <summary>Designer 2026-12-17: the ground gives each mineral like food gives each nutrient (its share times the intake tissue's efficiency).
        /// False: the old rule (every body takes the rooted founder's mix).</summary>
        public static bool GroundAsFood = false;
        static float[] _groundShare; static float _groundRate;

        /// <summary>Real kg a day of nutrient k one m² (× intake) of this body's soil-taking surface can take in from rich soil.</summary>
        public static float UptakePerArea(int k, CreatureForm f)
        {
            Reference();
            if (!GroundAsFood || f == null) return _uptakePerArea[k];
            var eff = f.intakeEfficiency ??= IntakeEfficiencies(f) ?? new float[CreatureNutrition.Count];
            int i = CreatureNutrition.IndexOf(Nutrients[k]);
            return i < 0 ? 0f : _groundRate * _groundShare[k] * eff[i];
        }

        /// <summary>How well the body's intake tissue (its largest tissue that takes things in) takes in each nutrient: a gut's efficiencies.</summary>
        static float[] IntakeEfficiencies(CreatureForm f)
        {
            var g = f.graph; var m = f.stats;
            if (g == null || m == null) return null;
            Organism.Tissue best = null; float most = 0f;
            for (int t = 0; t < g.tissues.Count && t < m.volume.Length; t++)
                if (g.tissues[t].intake > 0f && m.volume[t] > most) { most = m.volume[t]; best = g.tissues[t]; }
            return best == null ? null : CreatureNutrition.Efficiencies(best);
        }
        /// <summary>
        /// Energy a day from one m² of absorbed average daylight: set so the rooted founder makes
        /// <see cref="FounderLightMargin"/> times its upkeep standing in its group as founders are planted (designer, 2026-12-10: its neighbours' crowns and shadows counted).
        /// </summary>
        public static float EnergyPerAbsorbedM2 { get { Reference(); return _energyPerM2; } }
        public const float FounderLightMargin = 2.5f;

        /// <summary>
        /// Designer 2026-12-16: kg a day that one m² (× intake) of any tissue that takes things in can take in: roots from the ground (all
        /// its nutrients and water together), a mouth from the body it eats. One rate for both; set by the rooted founder's roots.
        /// </summary>
        public static float IntakePerArea
        {
            get
            {
                if (_inReference) return 0f;   // (while the yardstick itself is built: the rooted founder takes nothing in above the ground)
                Reference();
                float sum = _waterUptakePerArea;
                for (int k = 0; k < Count; k++) sum += _uptakePerArea[k];
                return sum;
            }
        }
        static bool _inReference;

        /// <summary>kg of water a day one m² (× intake) of soil-taking surface can take in from average wet ground.</summary>
        public static float WaterUptakePerArea { get { Reference(); return _waterUptakePerArea; } }
    }

    /// <summary>
    /// Phase 19 (steps 184–185): every body takes in what its own tissues can, where it is. Light-catching tissue makes energy
    /// from the sun on the part of it that faces the sun, hour by hour, less the shadows of the bodies round it, and soil-taking tissue in the
    /// ground takes water and minerals from the cells it reaches (bodies whose roots share a cell share what is there).
    /// There is no kind of body that does this: a body with both tissues does both, a body with neither does neither.
    /// </summary>
    public partial class CreaturePopulation
    {
        readonly List<int> _cells = new List<int>();
        readonly List<Creature> _catchers = new List<Creature>();
        readonly List<Creature> _rooted = new List<Creature>();
        // Per cell: the bodies whose crown covers it (start, count, entries), and the claims on one nutrient.
        int[] _cellStart = new int[0], _cellCount = new int[0], _cellFill = new int[0];
        int[] _entries = new int[0];
        float[] _claim = new float[0];
        float[] _absorb = new float[0], _crownGot = new float[0], _crownOpen = new float[0];
        float[] _heightNow = new float[0]; int[] _tallFirst = new int[0];
        /// <summary>Phase 21 (step 199): heights (m) of the shade layers kept per cell.</summary>
        public static readonly float[] ShadeLayers = { 0f, 0.5f, 2f, 8f };
        // Per cell and layer: the share of the open sunlight that gets down to that height (1 where nothing stands above it).
        float[] _shade = new float[0];

        /// <summary>
        /// Share of the open sunlight (0..1) that reaches a height in a cell: the light minus what every body taller than that
        /// height, whose spread covers the cell, blocks with its light-catching tissue. Kept as a few height layers per cell
        /// (<see cref="ShadeLayers"/>), updated each day as bodies grow and die.
        /// </summary>
        public float ShadeAt(int cell, float height)
        {
            int L = ShadeLayers.Length;
            if (cell < 0 || _shade.Length < (cell + 1) * L) return 1f;
            int k = 0;
            while (k + 1 < L && ShadeLayers[k + 1] <= height) k++;
            return _shade[cell * L + k];
        }

        /// <summary>Sunlight at a height in a cell right now (0 at night): the cell's light times what the bodies above let through.</summary>
        public float LightAt(int cell, float height) => cell < 0 ? 0f : _sim.world.LightNow(cell, _sim.Day) * ShadeAt(cell, height);

        /// <summary>Light and soil for the day, before any body acts (so the order of the list never decides who gets it).</summary>
        void TakeIn(float days)
        {
            long t0 = SimProfiler.Start();
            _catchers.Clear(); _rooted.Clear();
            foreach (var c in creatures)
            {
                if (c.dead || c.standIn) { c.lightGained = 0f; continue; }   // (a stand-in takes no light or soil and casts no shade: it is there to record)
                if (c.form.lightCapture > 0f && !InCave(c)) _catchers.Add(c); else { c.lightGained = 0f; c.lightShare = 0f; }
                if (c.form.rooted && c.form.soilUptake > 0f) _rooted.Add(c);
            }
            long tl = SimProfiler.Start();
            if (_catchers.Count > 0) Light(days); else if (_shade.Length > 0) System.Array.Fill(_shade, 1f);
            SimProfiler.Stop(SimProfiler.Section.TakeLight, tl); tl = SimProfiler.Start();
            if (_rooted.Count > 0) SoilUptake(days);
            SimProfiler.Stop(SimProfiler.Section.TakeSoil, tl);
            SimProfiler.Stop(SimProfiler.Section.Metabolism, t0);
        }

        /// <summary>Height of a body now (it grows into its full height).</summary>
        public static float HeightNow(Creature c) => c.form.height * LengthScale(c) + (c.host != null && !c.host.dead && c.host != c ? HeightNow(c.host) : 0f);   // (on a host: from the host's top)

        void Light(float days)
        {
            var w = _sim.world;
            int n = w.CellCount;
            if (_cellCount.Length != n) { _cellStart = new int[n]; _cellCount = new int[n]; _cellFill = new int[n]; _claim = new float[n]; }
            int L = ShadeLayers.Length;
            if (_shade.Length != n * L) _shade = new float[n * L];
            System.Array.Fill(_shade, 1f);
            System.Array.Clear(_cellCount, 0, n);
            int m = _catchers.Count;
            if (_absorb.Length < m) { _absorb = new float[m * 2]; _crownGot = new float[m * 2]; _crownOpen = new float[m * 2]; }
            if (_heightNow.Length < m) { _heightNow = new float[m * 2]; _tallFirst = new int[m * 2]; }
            // The shade layers each cell keeps (what a body senses of the light where it stands): each body's crown is the cells within
            // its spread, taking as much of the light falling there as its light-catching surface over the ground it covers.
            int total = 0;
            for (int b = 0; b < m; b++)
            {
                var c = _catchers[b];
                float r = c.form.spread * LengthScale(c);
                w.Disk(c.pos, r, _cells);
                foreach (int cell in _cells) _cellCount[cell]++;
                total += _cells.Count;
                float capture = c.form.lightCapture * Toughness(c);
                float ground = Mathf.Max(1e-12f, Mathf.PI * r * r);   // (designer 2026-12-16: no floor of a share of a cell)
                _absorb[b] = Mathf.Clamp(1f - Mathf.Exp(-capture / ground), 0.02f, 0.95f);
                _crownGot[b] = 0f; _crownOpen[b] = 0f;
            }
            int sum = 0;
            for (int cell = 0; cell < n; cell++) { _cellStart[cell] = sum; _cellFill[cell] = sum; sum += _cellCount[cell]; }
            if (_entries.Length < total) _entries = new int[total * 2];
            // Each cell's bodies tallest first (ties: the earlier body in the list, so it is the same every run): the bodies are put in
            // that order once, so every cell's list comes out in it.
            for (int b = 0; b < m; b++) { _heightNow[b] = HeightNow(_catchers[b]); _tallFirst[b] = b; }
            System.Array.Sort(_tallFirst, 0, m, System.Collections.Generic.Comparer<int>.Create((x, y) => { int k = _heightNow[y].CompareTo(_heightNow[x]); return k != 0 ? k : x.CompareTo(y); }));
            for (int k = 0; k < m; k++)
            {
                int b = _tallFirst[k];
                var c = _catchers[b];
                w.Disk(c.pos, c.form.spread * LengthScale(c), _cells);
                foreach (int cell in _cells) _entries[_cellFill[cell]++] = b;
            }
            float day = _sim.Day;
            for (int cell = 0; cell < n; cell++)
            {
                int s = _cellStart[cell], cnt = _cellCount[cell];
                if (cnt == 0) continue;
                float through = 1f;
                int layer = L - 1;
                for (int a = s; a < s + cnt; a++)
                {
                    int b = _entries[a];
                    // Shade layers: every layer above this body's height gets the light that was left before it.
                    float hb = _heightNow[b];
                    while (layer >= 0 && ShadeLayers[layer] >= hb) { _shade[cell * L + layer] = through; layer--; }
                    _crownGot[b] += through * _absorb[b]; _crownOpen[b] += _absorb[b];   // where crowns overlap, the higher leaves take the light first
                    through *= 1f - _absorb[b];
                }
                while (layer >= 0) { _shade[cell * L + layer] = through; layer--; }   // below every body here
            }
            // 2026-12-10: energy from the sun through the day: how much of its light-catching tissue faces the sun at each hour, less
            // the shadows the bodies round it cast on it (worked out once a day; a body new today gets its own the first time).
            SunToday(day);
            bool newDay = _shadowDay != Mathf.Floor(day);
            if (newDay) BuildCasters(day);
            var st = _sim.settings;
            for (int b = 0; b < m; b++)
            {
                var c = _catchers[b];
                if (newDay || c.sunDay != Mathf.Floor(day)) SunOf(c);
                int cell = w.CellOf(c.pos);
                float wet = Mathf.Clamp01(c.stores != null && c.form.storeCapacity != null
                    ? c.stores[CreatureNutrition.WaterIndex] / Mathf.Max(1e-9f, c.form.storeCapacity[CreatureNutrition.WaterIndex]) / 0.25f : 1f);
                float sun = w.SunFactor * (cell >= 0 ? w.CloudLight(cell, day) : 1f);
                // Where its crown overlaps others, it gets what the higher leaves leave it; beyond that, the cast shadows of the bodies round it.
                float crown = _crownOpen[b] > 0f ? _crownGot[b] / _crownOpen[b] : 1f;
                if (groundShade > 0f && HeightNow(c) < groundShadeHeight) crown *= 1f - groundShade;   // (the smaller scales' leaves above it: designer 2026-12-14)
                float income = Soil.EnergyPerAbsorbedM2 * c.sunGot * crown * sun * wet * (cell >= 0 ? w.CarbonFactor(cell) : 1f) * st.lightEnergy;
                c.lightShare = c.sunOpen > 0f ? Mathf.Clamp01(crown * c.sunGot / c.sunOpen) : 0f;
                c.lightGained = income;
                c.energy += income * days * c.pace;   // (cold-blooded: a cold body makes less)
                w.oxygenReleased += income * days * c.pace * SimWorld.OxygenPerEnergy;   // step 171: light-catching tissue releases oxygen
            }
        }

        // ---------------- 2026-12-10: the sun through the day, and shadows ----------------

        /// <summary>Times of day the sun is looked at (every hour).</summary>
        public const int SunSamples = 24;
        /// <summary>A sun lower than this (degrees) is left out (it gives almost no light).</summary>
        public const float MinSunDeg = 3f;
        /// <summary>Shadows are no longer than a sun 12 degrees up makes them (a lower sun would throw them across the world).</summary>
        static readonly float MinSunCot = 1f / Mathf.Tan(12f * Mathf.Deg2Rad);

        float _sunDay = float.NaN, _sunNorm, _shadowDay = float.NaN;
        int _sunN;
        readonly Vector3[] _sunDir = new Vector3[SunSamples];

        /// <summary>Where the sun stands at each sampled time today; and the scale that gives flat ground facing up 1 a day at the equinox (as <see cref="SimWorld.DailyLight"/>).</summary>
        void SunToday(float day)
        {
            float d = Mathf.Floor(day);
            if (d == _sunDay) return;
            _sunDay = d;
            _sunN = SunPositions(_sim.settings.latitude, SimWorld.Season(d), _sunDir);
            _sunNorm = SunNorm(_sim.settings.latitude);
        }

        /// <summary>The sun's directions over a day above <see cref="MinSunDeg"/>, into <paramref name="into"/>; returns how many.</summary>
        public static int SunPositions(float latitude, float season, Vector3[] into)
        {
            int n = 0;
            float minY = Mathf.Sin(MinSunDeg * Mathf.Deg2Rad);
            for (int k = 0; k < SunSamples; k++)
            {
                var s = SimWorld.SunDirectionAt(latitude, (k + 0.5f) / SunSamples, season);
                if (s.y >= minY) into[n++] = s;
            }
            return n;
        }

        /// <summary>1 over the light flat ground facing up gets on an average day of the year (the sum over the sampled times).</summary>
        public static float SunNorm(float latitude)
        {
            // (over the year: summer days give more, winter days less, and the year averages 1, as SimWorld.SeasonLight)
            var dirs = new Vector3[SunSamples];
            float flat = 0f;
            for (int d = 0; d < 36; d++)
            {
                int n = SunPositions(latitude, SimWorld.Season(d * 10f + 5f), dirs);
                for (int k = 0; k < n; k++) flat += dirs[k].y / 36f;
            }
            return flat > 0f ? 1f / flat : 0f;
        }

        /// <summary>How much of the light square-on to it a body's sun-facing tissue takes, given the ground it spreads over (its own leaves shade each other).</summary>
        static float Absorbed(float facing, float ground) => facing > 0f ? ground * Mathf.Clamp(1f - Mathf.Exp(-facing / ground), 0.02f, 0.95f) : 0f;

        /// <summary>The sun's bearing (degrees clockwise from +z) and height (degrees).</summary>
        static void SunAngles(Vector3 s, out float bearing, out float elevation)
        {
            bearing = Mathf.Atan2(s.x, s.z) * Mathf.Rad2Deg;
            elevation = Mathf.Asin(Mathf.Clamp(s.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        /// <summary>A day's light (m² of square-on sun) on a body alone in the open, at a latitude, averaged over the year and the ways it can face.</summary>
        public static float AloneSunDaily(CreatureForm f, float latitude)
        {
            if (f.stats == null || f.lightCapture <= 0f) return 0f;
            var dirs = new Vector3[SunSamples];
            float ground = Mathf.Max(1e-12f, Mathf.PI * f.spread * f.spread), total = 0f;   // (designer 2026-12-16: no size floor on shade)
            for (int d = 0; d < 36; d++)
            {
                int n = SunPositions(latitude, SimWorld.Season(d * 10f + 5f), dirs);
                for (int h = 0; h < 4; h++)
                    for (int k = 0; k < n; k++)
                    {
                        SunAngles(dirs[k], out float bearing, out float elev);
                        total += Absorbed(f.stats.SunFacing(elev, bearing - h * 90f), ground) / (4f * 36f);
                    }
            }
            return total * SunNorm(latitude);
        }

        /// <summary>
        /// A day's light (m² of square-on sun) on a body in a group of its own kind, laid out as founders are planted (<paramref name="count"/>
        /// bodies scattered within <paramref name="radius"/> m), averaged over the bodies, many layouts, the year and the ways it faces. The
        /// same rules as in the world: overlapping crowns share the light (the older body first, as they are the same height), and beyond
        /// that the cast shadows of the others fall on it.
        /// </summary>
        public static float GroupSunDaily(CreatureForm f, float latitude, int count, float radius, int layouts = 40)
        {
            if (f.stats == null || f.lightCapture <= 0f) return 0f;
            if (count <= 1) return AloneSunDaily(f, latitude);
            var rng = new System.Random(12345);
            var dirs = new Vector3[SunSamples];
            float r = Mathf.Max(1e-6f, f.spread), ground = Mathf.PI * r * r;
            float op = Mathf.Clamp(1f - Mathf.Exp(-f.lightCapture / ground), 0.02f, 0.95f);
            float hi = f.height, hb = f.stats.lightHeight, lo = Mathf.Min(hi, f.stats.lightLow);
            float span = hi - lo, above = span > 1e-4f ? Mathf.Clamp01((hi - Mathf.Max(lo, hb)) / span) : 1f;
            float castOp = 1f - Mathf.Pow(1f - op, above), dh = hi - hb;
            var pos = new Vector2[count];
            double total = 0;
            int samples = 0;
            for (int L = 0; L < layouts; L++)
            {
                for (int i = 0; i < count; i++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f, d = Mathf.Sqrt((float)rng.NextDouble()) * radius;
                    pos[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
                }
                for (int i = 0; i < count; i++)
                {
                    // Crowns that overlap: the older bodies take their share of the shared ground first.
                    float crown = 1f;
                    for (int j = 0; j < i; j++)
                    {
                        float d = Vector2.Distance(pos[i], pos[j]);
                        if (d >= 2f * r) continue;
                        float lens = 2f * r * r * Mathf.Acos(d / (2f * r)) - 0.5f * d * Mathf.Sqrt(Mathf.Max(0f, 4f * r * r - d * d));
                        crown *= 1f - op * Mathf.Clamp01(lens / (Mathf.PI * r * r));
                    }
                    for (int day = 0; day < 12; day++)
                    {
                        int n = SunPositions(latitude, SimWorld.Season(day * 30f + 15f), dirs);
                        for (int k = 0; k < n; k++)
                        {
                            var s = dirs[k];
                            SunAngles(s, out float bearing, out float elev);
                            float facing = Absorbed(f.stats.SunFacing(elev, bearing - (i * 73 % 360)), ground);
                            float through = 1f;
                            if (dh > 0.01f)
                            {
                                float cot = Mathf.Min(MinSunCot, Mathf.Sqrt(Mathf.Max(0f, 1f - s.y * s.y)) / Mathf.Max(1e-3f, s.y));
                                var away = new Vector2(-s.x, -s.z);
                                away = away.sqrMagnitude > 1e-8f ? away.normalized : Vector2.zero;
                                for (int j = 0; j < i; j++)
                                {
                                    if (Vector2.Distance(pos[i], pos[j]) < 2f * r) continue;   // shares its crown (above)
                                    float from = (Mathf.Max(lo, hb) - hb) * cot, to = dh * cot;
                                    float dist = DistanceToSegment(pos[i], pos[j] + away * from, pos[j] + away * to);
                                    if (dist >= 2f * r) continue;
                                    through *= 1f - castOp * Mathf.Clamp01((2f * r - dist) / (2f * r));
                                }
                            }
                            total += facing * through * crown / 12.0;
                        }
                    }
                    samples++;
                }
            }
            return (float)(total / samples) * SunNorm(latitude);
        }

        // Every body that can cast a shadow (worked out once a day): where it stands, how wide, from what height to what height, how dark.
        int _casterCount;
        Vector2[] _cPos = new Vector2[0];
        float[] _cR = new float[0], _cLo = new float[0], _cHi = new float[0], _cOp = new float[0], _cRef = new float[0];
        Creature[] _cBody = new Creature[0];
        float _cMaxHi, _cMaxR;
        const float ShadowBucket = 4f;
        readonly Dictionary<long, List<int>> _cBuckets = new Dictionary<long, List<int>>();
        readonly Stack<List<int>> _bucketPool = new Stack<List<int>>();

        static long BucketKey(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>
        /// Every body above the ground casts a shadow: a body with light-catching tissue through its crown (as dark as its leaves are thick),
        /// any other body through its whole height (nearly black), as wide as it spreads.
        /// </summary>
        void BuildCasters(float day)
        {
            _shadowDay = Mathf.Floor(day);
            foreach (var l in _cBuckets.Values) { l.Clear(); _bucketPool.Push(l); }
            _cBuckets.Clear();
            int n = creatures.Count;
            if (_cPos.Length < n) { int cap = n * 2; _cPos = new Vector2[cap]; _cR = new float[cap]; _cLo = new float[cap]; _cHi = new float[cap]; _cOp = new float[cap]; _cRef = new float[cap]; _cBody = new Creature[cap]; }
            _casterCount = 0; _cMaxHi = 0f; _cMaxR = 0f;
            float minGround = 1e-12f;   // (designer 2026-12-16: no floor of a share of a cell)
            foreach (var c in creatures)
            {
                if (c.dead || InCave(c)) continue;
                float scale = LengthScale(c), hi = HeightNow(c);
                if (hi < 0.05f) continue;
                int i = _casterCount++;
                _cBody[i] = c; _cPos[i] = c.pos; _cHi[i] = hi;
                if (c.form.lightCapture > 0f && c.form.stats != null)
                {
                    float r = Mathf.Max(1e-6f, c.form.spread * scale);   // (designer 2026-12-16: no size floor on shade)
                    float ground = Mathf.Max(minGround, Mathf.PI * r * r);
                    _cR[i] = r;
                    _cLo[i] = Mathf.Min(hi, c.form.stats.lightLow * scale);
                    _cOp[i] = Mathf.Clamp(1f - Mathf.Exp(-c.form.lightCapture * Toughness(c) / ground), 0.02f, 0.95f);
                    _cRef[i] = c.form.stats.lightHeight * scale;
                }
                else
                {
                    // A body without leaves: as wide as a disc of its footprint, dark all the way down.
                    _cR[i] = Mathf.Max(1e-6f, Mathf.Sqrt(c.form.Length * 2f * c.form.Radius / Mathf.PI) * scale);
                    _cLo[i] = 0f;
                    _cOp[i] = 0.9f;
                    _cRef[i] = 0.5f * hi;
                }
                _cMaxHi = Mathf.Max(_cMaxHi, hi); _cMaxR = Mathf.Max(_cMaxR, _cR[i]);
                long key = BucketKey(Mathf.FloorToInt(c.pos.x / ShadowBucket), Mathf.FloorToInt(c.pos.y / ShadowBucket));
                if (!_cBuckets.TryGetValue(key, out var list)) { list = _bucketPool.Count > 0 ? _bucketPool.Pop() : new List<int>(); _cBuckets[key] = list; }
                list.Add(i);
            }
        }

        /// <summary>
        /// A body's light today: at each sampled hour, its tissue facing the sun (from its own shape, turned the way it faces) times
        /// what gets through the shadows of the bodies round it that stand higher than its leaves. A shadow on the height of its
        /// leaves is the caster's crown slid away from the sun by its height above them over the sun's slope: a strip, short at noon,
        /// long when the sun is low, as wide as the caster.
        /// </summary>
        void SunOf(Creature c)
        {
            c.sunDay = Mathf.Floor(_sim.Day);
            float scale = LengthScale(c), tough = Toughness(c);
            float hb = c.form.stats != null ? c.form.stats.lightHeight * scale : HeightNow(c) * 0.5f;
            float rb = Mathf.Max(1e-6f, c.form.spread * scale);
            float ground = Mathf.PI * rb * rb;   // (designer 2026-12-16: no floor of a share of a cell)
            // The shadows that can reach it: casters standing higher than its leaves, near enough for a low sun.
            _near.Clear();
            float reach = Mathf.Max(0f, _cMaxHi - hb) * MinSunCot + _cMaxR + rb;
            int x0 = Mathf.FloorToInt((c.pos.x - reach) / ShadowBucket), x1 = Mathf.FloorToInt((c.pos.x + reach) / ShadowBucket);
            int z0 = Mathf.FloorToInt((c.pos.y - reach) / ShadowBucket), z1 = Mathf.FloorToInt((c.pos.y + reach) / ShadowBucket);
            for (int bx = x0; bx <= x1; bx++)
            for (int bz = z0; bz <= z1; bz++)
            {
                if (!_cBuckets.TryGetValue(BucketKey(bx, bz), out var list)) continue;
                foreach (int i in list)
                {
                    if (_cBody[i] == c || _cBody[i].dead) continue;
                    // A crown that overlaps its own shares the light with it cell by cell (above); its cast shadow counts only beyond that.
                    if (_cBody[i].form.lightCapture > 0f && (_cPos[i] - c.pos).sqrMagnitude < Sq(_cR[i] + rb)) continue;
                    // Higher leaves go first (as light falls): a body shades only leaves lower than its own (ties: the older body first).
                    float dh = _cHi[i] - hb;
                    if (dh <= 0.01f) continue;
                    if (_cRef[i] < hb - 1e-4f || (Mathf.Abs(_cRef[i] - hb) <= 1e-4f && _cBody[i].id > c.id)) continue;
                    if ((_cPos[i] - c.pos).sqrMagnitude > Sq(dh * MinSunCot + _cR[i] + rb)) continue;
                    _near.Add(i);
                }
            }
            float open = 0f, got = 0f;
            for (int k = 0; k < _sunN; k++)
            {
                var s = _sunDir[k];
                SunAngles(s, out float bearing, out float elev);
                float facing = c.form.stats != null ? c.form.stats.SunFacing(elev, bearing - c.heading) * tough : c.form.lightCapture * 0.25f * tough;
                float a = Absorbed(facing, ground);
                if (a <= 0f) continue;
                float through = 1f;
                if (_near.Count > 0)
                {
                    float cot = Mathf.Min(MinSunCot, Mathf.Sqrt(Mathf.Max(0f, 1f - s.y * s.y)) / Mathf.Max(1e-3f, s.y));
                    var away = new Vector2(-s.x, -s.z);
                    away = away.sqrMagnitude > 1e-8f ? away.normalized : Vector2.zero;
                    foreach (int i in _near)
                    {
                        // The caster's shadow on the height of these leaves: from its lowest dark part above them to its top.
                        float from = (Mathf.Max(_cLo[i], hb) - hb) * cot, to = (_cHi[i] - hb) * cot;
                        Vector2 p0 = _cPos[i] + away * from, p1 = _cPos[i] + away * to;
                        float d = DistanceToSegment(c.pos, p0, p1);
                        float rc = _cR[i];
                        if (d >= rc + rb) continue;
                        float cover = Mathf.Clamp01((rc + rb - d) / (2f * Mathf.Min(rc, rb))) * Mathf.Min(1f, rc * rc / (rb * rb));
                        // Only the part of its dark height that stands above these leaves shades them: a crown half above them is half as thick.
                        float span = _cHi[i] - _cLo[i], above = span > 1e-4f ? Mathf.Clamp01((_cHi[i] - Mathf.Max(_cLo[i], hb)) / span) : 1f;
                        float op = 1f - Mathf.Pow(1f - _cOp[i], above);
                        through *= 1f - op * cover;
                    }
                }
                open += a;
                got += a * through;
            }
            c.sunOpen = open * _sunNorm;
            c.sunGot = got * _sunNorm;
        }

        readonly List<int> _near = new List<int>();
        static float Sq(float x) => x * x;

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>
        /// Designer 2026-12-16: intake tissue in the ground, through the one intake step (<see cref="IntakeKg"/>): its buried surface takes in
        /// kg a day by the one rate against the ground's hardness, and the ground gives what it holds (water by how wet it is, each
        /// mineral by how rich the cells are, in the shares the rate is made of). Bodies whose intake shares a cell share what is there.
        /// </summary>
        void SoilUptake(float days)
        {
            var w = _sim.world;
            var s = _sim.settings;
            int n = w.CellCount;
            if (_claim.Length != n) _claim = new float[n];
            float area = w.CellArea;
            float per = Mathf.Max(1e-9f, Soil.IntakePerArea);
            // Each body's intake in the ground today (kg of whatever the ground holds), the same step as any intake.
            if (_groundKg.Length < _rooted.Count) _groundKg = new float[_rooted.Count * 2];
            for (int r = 0; r < _rooted.Count; r++)
                _groundKg[r] = IntakeKg(_rooted[r], true, GroundHardnessAt(_rooted[r].pos), BiteScale(_rooted[r]), days * _rooted[r].pace);
            // Water: wet ground gives its share of the intake (rain keeps refilling it).
            for (int r = 0; r < _rooted.Count; r++)
            {
                var c = _rooted[r];
                int i = CreatureNutrition.WaterIndex;
                int cell = w.CellOf(c.pos);
                float wet = cell >= 0 ? Mathf.Clamp(w.water[cell] / Mathf.Max(0.1f, 0.5f * (s.waterRange.x + s.waterRange.y)), 0f, 1.5f) : 0f;
                float can = _groundKg[r] * Soil.WaterUptakePerArea / per * wet;
                float room = Mathf.Max(0f, c.form.storeCapacity[i] - c.stores[i]);
                c.stores[i] += Mathf.Min(can, room);
            }
            if (!s.soilNutrients || !w.HasNutrients)
            {
                // No soil chemistry: the ground gives every mineral's share of the intake.
                for (int r = 0; r < _rooted.Count; r++)
                {
                    var c = _rooted[r];
                    for (int k = 0; k < Soil.Count; k++)
                    {
                        int i = CreatureNutrition.IndexOf(Soil.Nutrients[k]);
                        if (i < 0) continue;
                        c.stores[i] = Mathf.Min(c.form.storeCapacity[i], c.stores[i] + _groundKg[r] * Soil.UptakePerArea(k, c.form) / per);
                    }
                }
                return;
            }
            // (the cells each body's roots reach, and its crown, listed once for every nutrient)
            int nr = _rooted.Count;
            if (_rootOff.Length < nr + 1) { _rootOff = new int[nr * 2 + 1]; _crownOff = new int[nr * 2 + 1]; }
            _rootCells.Clear(); _crownCells.Clear();
            for (int r = 0; r < nr; r++)
            {
                var c = _rooted[r];
                _rootOff[r] = _rootCells.Count; w.Disk(c.pos, c.form.rootSpread * LengthScale(c), _cells); _rootCells.AddRange(_cells);
                _crownOff[r] = _crownCells.Count; w.Disk(c.pos, c.form.spread * LengthScale(c), _cells); _crownCells.AddRange(_cells);
            }
            _rootOff[nr] = _rootCells.Count; _crownOff[nr] = _crownCells.Count;
            // Minerals: each body claims its share of the intake it has room for from the cells it reaches; bodies sharing
            // a scarce cell share it in proportion to their claims.
            for (int k = 0; k < Soil.Count; k++)
            {
                var nut = Soil.Nutrients[k];
                int i = CreatureNutrition.IndexOf(nut);
                if (i < 0) continue;
                float perKg = Soil.PoolPerKg(k, s);
                float rich = WorldMap.RichSoilLevel(nut);
                System.Array.Clear(_claim, 0, n);
                for (int r = 0; r < _rooted.Count; r++)
                {
                    float want = Want(_rooted[r], r, _groundKg[r], k, i, perKg, rich, out int cells);
                    if (want <= 0f) continue;
                    for (int q = _rootOff[r]; q < _rootOff[r + 1]; q++) _claim[_rootCells[q]] += want / cells;
                }
                for (int r = 0; r < _rooted.Count; r++)
                {
                    var c = _rooted[r];
                    float want = Want(c, r, _groundKg[r], k, i, perKg, rich, out int cells);
                    if (want <= 0f) continue;
                    float got = 0f, each0 = want / cells;
                    for (int q = _rootOff[r]; q < _rootOff[r + 1]; q++)
                    {
                        int cell = _rootCells[q];
                        float pool = w.Available(cell, nut) * area * s.maxPoolTakePerTick;
                        float share = _claim[cell] > 0f ? Mathf.Min(each0, each0 * Mathf.Min(1f, pool / _claim[cell])) : 0f;
                        got += w.Take(cell, nut, share / area) * area;
                    }
                    c.stores[i] = Mathf.Min(c.form.storeCapacity[i], c.stores[i] + got / perKg);
                    // What its tissues shed falls back to the ground under it.
                    float back = got * s.litterReturn;
                    if (back > 0f)
                    {
                        int c0 = _crownOff[r], cn = _crownOff[r + 1] - c0;
                        float each = back / cn / area;
                        for (int q = c0; q < c0 + cn; q++) w.Add(_crownCells[q], nut, each);
                    }
                }
            }
        }
        float[] _groundKg = new float[0];
        int[] _rootOff = new int[0], _crownOff = new int[0];
        readonly List<int> _rootCells = new List<int>(), _crownCells = new List<int>();

        /// <summary>Soil kg body <paramref name="c"/> wants of ground nutrient k today: its share of its intake <paramref name="intakeKg"/>, by how
        /// rich its cells are (the cells its intake tissue reaches, listed for rooted body <paramref name="r"/>).</summary>
        float Want(Creature c, int r, float intakeKg, int k, int i, float perKg, float rich, out int cells)
        {
            var w = _sim.world;
            int r0 = _rootOff[r], rn = _rootOff[r + 1] - r0;
            cells = Mathf.Max(1, rn);
            float room = Mathf.Max(0f, c.form.storeCapacity[i] - c.stores[i]);
            if (room <= 0f) return 0f;
            float avail = 0f;
            for (int q = r0; q < r0 + rn; q++) avail += w.Available(_rootCells[q], Soil.Nutrients[k]);
            avail /= cells;
            float can = intakeKg * Soil.UptakePerArea(k, c.form) / Mathf.Max(1e-9f, Soil.IntakePerArea) * Mathf.Clamp(avail / Mathf.Max(1e-9f, rich), 0f, 1.5f);
            return Mathf.Min(can, room) * perKg;
        }
    }
}
