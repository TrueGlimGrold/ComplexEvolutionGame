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
            var f = Founders.RootedForm();
            float area = Mathf.PI * f.rootSpread * f.rootSpread;
            var need2 = new float[Count];   // filled first, then shared (tiles on other threads read it the moment it is set)
            _uptakePerArea = new float[Count];
            for (int k = 0; k < Count; k++)
            {
                int i = CreatureNutrition.IndexOf(Nutrients[k]);
                float need = i >= 0 ? f.dailyNeeds[i] : 0f;
                need2[k] = Mathf.Max(1e-12f, need / Mathf.Max(0.1f, area));
                // The reference body takes in up to three times its need a day from rich soil (so it can fill its stores).
                _uptakePerArea[k] = 3f * need / Mathf.Max(1e-9f, f.soilUptake);
            }
            _waterUptakePerArea = 3f * f.dailyNeeds[CreatureNutrition.WaterIndex] / Mathf.Max(1e-9f, f.soilUptake);
            float ground = Mathf.Max(0.25f, Mathf.PI * f.spread * f.spread);
            float absorbed = Mathf.Clamp(1f - Mathf.Exp(-f.lightCapture / ground), 0.02f, 0.95f) * ground;
            _energyPerM2 = FounderLightMargin * f.body.energyUpkeep / Mathf.Max(1e-6f, absorbed);
            _needPerM2 = need2;
        }

        /// <summary>Soil kg (in a cell's pool) per real kg of ground nutrient k.</summary>
        public static float PoolPerKg(int k, SimSettings s) { Reference(); return s.soilDraw * WorldMap.RichSoilLevel(Nutrients[k]) / (EvolutionSim.DaysPerYear * _needPerM2[k]); }
        /// <summary>Real kg a day of nutrient k one m² (× absorption) of soil-taking surface can take in from rich soil.</summary>
        public static float UptakePerArea(int k) { Reference(); return _uptakePerArea[k]; }
        /// <summary>
        /// Energy a day from one m² of absorbed average daylight: set so the rooted founder, alone in full light, makes
        /// <see cref="FounderLightMargin"/> times its upkeep (its own shade over the ground it covers counted).
        /// </summary>
        public static float EnergyPerAbsorbedM2 { get { Reference(); return _energyPerM2; } }
        public const float FounderLightMargin = 2.5f;

        /// <summary>kg of water a day one m² (× absorption) of soil-taking surface can take in from average wet ground.</summary>
        public static float WaterUptakePerArea { get { Reference(); return _waterUptakePerArea; } }
    }

    /// <summary>
    /// Phase 19 (steps 184–185): every body takes in what its own tissues can, where it is. Light-catching tissue makes energy
    /// from the light that reaches it (taller bodies shade the ones below them, cell by cell), and soil-taking tissue in the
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
        float[] _absorb = new float[0], _gotLight = new float[0], _aArea = new float[0];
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
                if (c.dead) { c.lightGained = 0f; continue; }
                if (c.form.lightCapture > 0f && !InCave(c)) _catchers.Add(c); else { c.lightGained = 0f; c.lightShare = 0f; }
                if (c.form.rooted && c.form.soilUptake > 0f) _rooted.Add(c);
            }
            if (_catchers.Count > 0) Light(days); else if (_shade.Length > 0) System.Array.Fill(_shade, 1f);
            if (_rooted.Count > 0) SoilUptake(days);
            SimProfiler.Stop(SimProfiler.Section.Metabolism, t0);
        }

        /// <summary>Height of a body now (it grows into its full height).</summary>
        public static float HeightNow(Creature c) => c.form.height * LengthScale(c);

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
            if (_absorb.Length < m) { _absorb = new float[m * 2]; _gotLight = new float[m * 2]; _aArea = new float[m * 2]; }
            // Each body's crown: the cells within its spread; how much of the light falling there it takes (its light-catching
            // surface over the ground it covers).
            int total = 0;
            for (int b = 0; b < m; b++)
            {
                var c = _catchers[b];
                float r = c.form.spread * LengthScale(c);
                w.Disk(c.pos, r, _cells);
                foreach (int cell in _cells) _cellCount[cell]++;
                total += _cells.Count;
                float capture = c.form.lightCapture * Toughness(c);
                float ground = Mathf.Max(w.CellArea * 0.25f, Mathf.PI * r * r);
                _absorb[b] = Mathf.Clamp(1f - Mathf.Exp(-capture / ground), 0.02f, 0.95f);
                _gotLight[b] = 0f; _aArea[b] = 0f;
            }
            int sum = 0;
            for (int cell = 0; cell < n; cell++) { _cellStart[cell] = sum; _cellFill[cell] = sum; sum += _cellCount[cell]; }
            if (_entries.Length < total) _entries = new int[total * 2];
            for (int b = 0; b < m; b++)
            {
                var c = _catchers[b];
                w.Disk(c.pos, c.form.spread * LengthScale(c), _cells);
                foreach (int cell in _cells) _entries[_cellFill[cell]++] = b;
            }
            float area = w.CellArea, day = _sim.Day;
            for (int cell = 0; cell < n; cell++)
            {
                int s = _cellStart[cell], cnt = _cellCount[cell];
                if (cnt == 0) continue;
                // Tallest first (ties: the earlier body in the list, so it is the same every run).
                for (int a = s + 1; a < s + cnt; a++)
                {
                    int key = _entries[a];
                    float h = HeightNow(_catchers[key]);
                    int j = a - 1;
                    while (j >= s && HeightNow(_catchers[_entries[j]]) < h) { _entries[j + 1] = _entries[j]; j--; }
                    _entries[j + 1] = key;
                }
                float light = w.DailyLight(cell, day);
                float through = 1f;
                int layer = L - 1;
                for (int a = s; a < s + cnt; a++)
                {
                    int b = _entries[a];
                    // Shade layers: every layer above this body's height gets the light that was left before it.
                    float hb = HeightNow(_catchers[b]);
                    while (layer >= 0 && ShadeLayers[layer] >= hb) { _shade[cell * L + layer] = through; layer--; }
                    through *= 1f - _absorb[b];
                    _gotLight[b] += light * _absorb[b] * area;
                    _aArea[b] += _absorb[b] * area;
                    light *= 1f - _absorb[b];
                }
                while (layer >= 0) { _shade[cell * L + layer] = through; layer--; }   // below every body here
            }
            var st = _sim.settings;
            for (int b = 0; b < m; b++)
            {
                var c = _catchers[b];
                // Energy from the light it absorbs (m² of average daylight; seasons and slopes move it up and down), less if it is
                // short of water, more or less with the carbon dioxide in the air.
                float got = _aArea[b] > 0f ? _gotLight[b] / _aArea[b] : 0f;
                int cell = w.CellOf(c.pos);
                float wet = Mathf.Clamp01(c.stores != null && c.form.storeCapacity != null
                    ? c.stores[CreatureNutrition.WaterIndex] / Mathf.Max(1e-9f, c.form.storeCapacity[CreatureNutrition.WaterIndex]) / 0.25f : 1f);
                float income = Soil.EnergyPerAbsorbedM2 * _gotLight[b] * wet * (cell >= 0 ? w.CarbonFactor(cell) : 1f) * st.lightEnergy;
                float full = w.SeasonLight(day);
                c.lightShare = full > 0f ? Mathf.Clamp01(got / full) : 0f;
                c.lightGained = income;
                c.energy += income * days;
                w.oxygenReleased += income * days * SimWorld.OxygenPerEnergy;   // step 171: light-catching tissue releases oxygen
            }
        }

        void SoilUptake(float days)
        {
            var w = _sim.world;
            var s = _sim.settings;
            int n = w.CellCount;
            if (_claim.Length != n) _claim = new float[n];
            float area = w.CellArea;
            // Water: wet ground gives each body what its soil surface can take (rain keeps refilling it).
            foreach (var c in _rooted)
            {
                int i = CreatureNutrition.WaterIndex;
                int cell = w.CellOf(c.pos);
                float wet = cell >= 0 ? Mathf.Clamp(w.water[cell] / Mathf.Max(0.1f, 0.5f * (s.waterRange.x + s.waterRange.y)), 0f, 1.5f) : 0f;
                float can = c.form.soilUptake * Toughness(c) * Soil.WaterUptakePerArea * wet * days;
                float room = Mathf.Max(0f, c.form.storeCapacity[i] - c.stores[i]);
                c.stores[i] += Mathf.Min(can, room);
            }
            if (!s.soilNutrients || !w.HasNutrients)
            {
                // No soil chemistry: the ground gives every mineral the body can take.
                foreach (var c in _rooted)
                    for (int k = 0; k < Soil.Count; k++)
                    {
                        int i = CreatureNutrition.IndexOf(Soil.Nutrients[k]);
                        if (i < 0) continue;
                        c.stores[i] = Mathf.Min(c.form.storeCapacity[i], c.stores[i] + c.form.soilUptake * Toughness(c) * Soil.UptakePerArea(k) * days);
                    }
                return;
            }
            // Minerals: each body claims what it can take and has room for from the cells its soil tissue reaches; bodies sharing
            // a scarce cell share it in proportion to their claims.
            for (int k = 0; k < Soil.Count; k++)
            {
                var nut = Soil.Nutrients[k];
                int i = CreatureNutrition.IndexOf(nut);
                if (i < 0) continue;
                float perKg = Soil.PoolPerKg(k, s);
                float rich = WorldMap.RichSoilLevel(nut);
                System.Array.Clear(_claim, 0, n);
                foreach (var c in _rooted)
                {
                    float want = Want(c, k, i, days, perKg, rich, out int cells);
                    if (want <= 0f) continue;
                    foreach (int cell in _cells) _claim[cell] += want / cells;
                }
                foreach (var c in _rooted)
                {
                    float want = Want(c, k, i, days, perKg, rich, out int cells);
                    if (want <= 0f) continue;
                    float got = 0f, per = want / cells;
                    foreach (int cell in _cells)
                    {
                        float pool = w.Available(cell, nut) * area * s.maxPoolTakePerTick;
                        float share = _claim[cell] > 0f ? Mathf.Min(per, per * Mathf.Min(1f, pool / _claim[cell])) : 0f;
                        got += w.Take(cell, nut, share / area) * area;
                    }
                    c.stores[i] = Mathf.Min(c.form.storeCapacity[i], c.stores[i] + got / perKg);
                    // What its tissues shed falls back to the ground under it.
                    float back = got * s.litterReturn;
                    if (back > 0f)
                    {
                        w.Disk(c.pos, c.form.spread * LengthScale(c), _cells);
                        float each = back / _cells.Count / area;
                        foreach (int cell in _cells) w.Add(cell, nut, each);
                    }
                }
            }
        }

        /// <summary>Soil kg body <paramref name="c"/> wants of ground nutrient k today (fills <see cref="_cells"/> with its root cells).</summary>
        float Want(Creature c, int k, int i, float days, float perKg, float rich, out int cells)
        {
            var w = _sim.world;
            w.Disk(c.pos, c.form.rootSpread * LengthScale(c), _cells);
            cells = Mathf.Max(1, _cells.Count);
            float room = Mathf.Max(0f, c.form.storeCapacity[i] - c.stores[i]);
            if (room <= 0f) return 0f;
            float avail = 0f;
            foreach (int cell in _cells) avail += w.Available(cell, Soil.Nutrients[k]);
            avail /= cells;
            float can = c.form.soilUptake * Toughness(c) * Soil.UptakePerArea(k) * Mathf.Clamp(avail / Mathf.Max(1e-9f, rich), 0f, 1.5f) * days;
            return Mathf.Min(can, room) * perKg;
        }
    }
}
