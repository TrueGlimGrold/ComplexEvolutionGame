using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Organism
{
    /// <summary>
    /// Totals for one layer of one organism: intrinsic <see cref="Tissue"/> properties
    /// multiplied out by how much of that layer the organism actually has.
    /// Heat generated scales with volume, heat lost with surface area (square-cube law).
    /// </summary>
    [Serializable]
    public struct LayerStats
    {
        public const float ConvectionCoefficient = 10f; // W/(m^2*K), still air

        [Tooltip("m^3")] public float volume;
        [Tooltip("m^2, plain shape")] public float geometricSurfaceArea;
        [Tooltip("m^2, after the material's surface area multiplier")] public float effectiveSurfaceArea;
        [Tooltip("kg")] public float mass;
        [Tooltip("1/m. High = loses heat fast, collects a lot per kg.")] public float surfaceToVolume;
        public bool floats;
        [Tooltip("W")] public float heatGenerated;
        [Tooltip("W per degree of difference to the surroundings")] public float heatLossPerKelvin;
        [Tooltip("Nutrients taken in per day")] public List<NutrientRate> dailyIntake;
        [Tooltip("Nutrients needed per day to keep this layer alive")] public List<NutrientRate> dailyUpkeep;

        /// <summary>For a tissue asset (scene components that show one organism).</summary>
        public static LayerStats Compute(TissueMaterial m, float volume, float area) => Compute(m != null ? m.ToTissue() : null, volume, area);

        public static LayerStats Compute(Tissue m, float volume, float area)
        {
            var s = new LayerStats
            {
                volume = volume,
                geometricSurfaceArea = area,
                dailyIntake = new List<NutrientRate>(),
                dailyUpkeep = new List<NutrientRate>(),
            };
            if (m == null) return s;

            s.effectiveSurfaceArea = area * m.surfaceAreaMultiplier;
            s.mass = volume * m.density;
            s.surfaceToVolume = volume > 0 ? s.effectiveSurfaceArea / volume : 0;
            s.floats = m.Floats;
            s.heatGenerated = s.mass * m.metabolicHeatPerKg;
            s.heatLossPerKelvin = s.effectiveSurfaceArea * ConvectionCoefficient;
            foreach (var a in m.absorption) s.dailyIntake.Add(new NutrientRate(a.nutrient, a.rate * s.effectiveSurfaceArea));
            foreach (var u in m.metabolicMaintenance) s.dailyUpkeep.Add(new NutrientRate(u.nutrient, u.rate * s.mass));
            return s;
        }

        /// <summary>Volume and side area of a cone frustum (one tube segment).</summary>
        public static void Frustum(float r1, float r2, float length, out float volume, out float sideArea)
        {
            volume = Mathf.PI * length / 3f * (r1 * r1 + r1 * r2 + r2 * r2);
            sideArea = Mathf.PI * (r1 + r2) * Mathf.Sqrt((r1 - r2) * (r1 - r2) + length * length);
        }
    }
}
