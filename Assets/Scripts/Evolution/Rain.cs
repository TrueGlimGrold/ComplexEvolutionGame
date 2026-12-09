using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Phase 21 (steps 198-199): rain per day. Each patch of cells gets rain on some days and not on others: the wetter its yearly
    /// rainfall, the more rainy days, and the season moves how much falls. Rain fills the water in the soil, and the soil drains at
    /// a rate set by its surface material (sealed ground holds it for weeks, open gravel loses it in days). The soil's store is
    /// scaled so that over the years it averages the cell's usual soil water: rain makes wet spells and dry spells, not a wetter
    /// or drier world. Rainy days are darker. There are no weather events: dry spells come from these numbers alone (step 200).
    /// </summary>
    public partial class SimWorld
    {
        /// <summary>Cells across a patch that rains or stays dry together.</summary>
        public const int RainPatchCells = 6;
        /// <summary>Share of the sunlight that gets through on a rainy day.</summary>
        public const float RainyDayLight = 0.6f;

        float[] _rainStore, _rainDrain, _rainWet;
        int _rainDay = int.MinValue;

        /// <summary>Yearly rainfall of a cell, mm (the setup's rain setting included).</summary>
        public float YearlyRain(int cell) => (map != null ? map.rainfall[cell] : 800f) * RainFactor;

        /// <summary>Chance of rain on any day in this cell: wetter places get more rainy days.</summary>
        public float RainChance(int cell) => Mathf.Clamp(0.06f + YearlyRain(cell) / 4000f, 0.04f, 0.7f);

        /// <summary>How much more (or less) rain falls in this season than on average (averages 1 over a year; wetter in winter).</summary>
        public float SeasonRain(float day) => Mathf.Max(0f, 1f - _s.rainSeasonSwing * Season(day));

        /// <summary>Is it raining in this cell on this day? (The same for every cell of a rain patch.)</summary>
        public bool Raining(int cell, float day)
        {
            if (cell < 0 || cell >= CellCount) return false;
            int px = cell % size / RainPatchCells, pz = cell / size / RainPatchCells;
            return RainHash(px, pz, Mathf.FloorToInt(day)) < RainChance(cell) * Mathf.Clamp(SeasonRain(day), 0.3f, 1.7f);
        }

        /// <summary>Rain that falls on this cell on this day, mm.</summary>
        public float RainToday(int cell, float day)
        {
            if (!Raining(cell, day)) return 0f;
            float p = Mathf.Min(1f, RainChance(cell) * Mathf.Clamp(SeasonRain(day), 0.3f, 1.7f));
            return YearlyRain(cell) / DaysPerYear * SeasonRain(day) / Mathf.Max(1e-3f, p);
        }

        /// <summary>
        /// Sunlight let through on this day: less when it rains. The cell's light over the year stays what its sun gives (the
        /// world's light was set as a yearly mean, clouds and all), so clear days there are brighter by as much as rainy days are
        /// darker: rain moves the light between days (at most twice as bright).
        /// </summary>
        public float CloudLight(int cell, float day)
        {
            float p = Mathf.Min(0.95f, RainChance(cell) * Mathf.Clamp(SeasonRain(day), 0.3f, 1.7f));
            if (Raining(cell, day)) return RainyDayLight;
            return Mathf.Min(2f, (1f - RainyDayLight * p) / (1f - p));
        }

        /// <summary>0..2: how wet the soil is now compared to its usual (1 = its usual soil water).</summary>
        public float SoilWetness(int cell) => _rainWet != null && cell >= 0 && cell < _rainWet.Length ? _rainWet[cell] : 1f;

        const float DaysPerYear = 360f;

        uint RainSeed => (uint)(map != null ? map.seed : 7) * 2246822519u + 0x27D4EB2Fu;

        float RainHash(int x, int z, int day)
        {
            uint h = RainSeed ^ (uint)x * 374761393u ^ (uint)z * 668265263u ^ (uint)day * 2654435761u;
            h = (h ^ (h >> 15)) * 2246822519u;
            h = (h ^ (h >> 13)) * 3266489917u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }

        /// <summary>How fast the cell's soil loses its water, per day: from how freely water drains through its surface.</summary>
        float DrainRate(int cell)
        {
            var top = map?.Surface(cell);
            float perm = top != null ? top.permeability : 0.3f;
            return Mathf.Clamp(0.03f + 0.3f * perm, 0.03f, 0.35f);
        }

        /// <summary>Lets the days pass for the rain (called as the simulation advances; catches up whole days).</summary>
        public void StepRain(float day)
        {
            int today = Mathf.FloorToInt(day);
            int n = CellCount;
            if (_rainStore == null || _rainStore.Length != n)
            {
                _rainStore = new float[n]; _rainDrain = new float[n]; _rainWet = new float[n];
                for (int c = 0; c < n; c++) { _rainDrain[c] = DrainRate(c); _rainStore[c] = 1f; _rainWet[c] = 1f; }
                _rainDay = today;
                RefreshWater();
                return;
            }
            if (today <= _rainDay) return;
            int from = Mathf.Max(_rainDay + 1, today - 120);   // after a long jump the soil has forgotten older rain anyway
            for (int d = from; d <= today; d++)
            {
                float season = SeasonRain(d);
                for (int c = 0; c < n; c++)
                {
                    if (openWater[c] || blocked[c]) continue;
                    float k = _rainDrain[c];
                    // The store is in "days of usual rain": it gains today's rain over the usual day's, and loses a share k each day.
                    float mean = Mathf.Max(1e-3f, YearlyRain(c) / DaysPerYear);
                    float input = Raining(c, d) ? RainToday(c, d) / mean : 0f;
                    _rainStore[c] = _rainStore[c] * (1f - k) + k * input;   // averages 1 over the years (k × mean input / k)
                }
            }
            _rainDay = today;
            for (int c = 0; c < n; c++) _rainWet[c] = Mathf.Clamp(_rainStore[c], 0.1f, 2f);
            RefreshWater();
        }

        /// <summary>The water supply of every cell: its usual soil water, times the setup's rain setting, times how wet it is now.</summary>
        void RefreshWater()
        {
            if (_baseWater == null) _baseWater = (float[])water.Clone();
            float f = RainFactor;
            for (int i = 0; i < water.Length; i++) water[i] = _baseWater[i] * f * (openWater[i] || blocked[i] ? 1f : SoilWetness(i));
            _appliedRain = f;
        }
    }
}
