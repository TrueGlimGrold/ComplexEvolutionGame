using System.Collections.Generic;
using Evolution.Creatures;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// The film of microbes on cave floors (step 167 follow-up, ahead of the micro-life fields of step 224): food that needs
    /// no light. It is kept as kilograms per cave cell, not as individuals, on the lowest cave floor under the cell. It grows
    /// from the rock's minerals and from dead matter and water seeping down from the ground above (wetter ground feeds it
    /// more), toward a cap per cell; it stops below freezing (caves rarely are) and grows back after grazing.
    ///
    /// What it is made of: mostly water and protein (bacterial mass), with minerals from the rock it lives on. Eating it
    /// works like grazing soft food (<see cref="FoodKind.Leaves"/> for the mouth's shape).
    /// </summary>
    public partial class EvolutionSim
    {
        /// <summary>Film a cave cell can hold, kg (on about 1 m² of floor).</summary>
        public const float CaveFilmCap = 0.6f;
        /// <summary>Its growth rate at its best, per day (it doubles in about a week while thin).</summary>
        public const float CaveFilmGrowth = 0.1f;
        /// <summary>Energy in a kg of film (wet microbial mass; leaves are 3 to 6).</summary>
        public const float CaveFilmEnergyPerKg = 2.5f;

        /// <summary>Kg of film per cell (0 where there is no cave floor); null until caves are asked for.</summary>
        public float[] caveFilm;
        /// <summary>Height of the cave floor the film lies on, per cell (NaN: none).</summary>
        public float[] caveFilmY;
        /// <summary>The cells that have a cave floor (where film can grow).</summary>
        public int[] caveFilmCells = System.Array.Empty<int>();
        float[] _filmGrowth;
        float[] _filmFood;
        public float caveFilmEaten;

        /// <summary>Finds the cave floors and starts each with a full film. Called when the world's caves exist.</summary>
        public void BuildCaveFilm()
        {
            var w = world;
            int n = w.CellCount;
            caveFilm = new float[n];
            caveFilmY = new float[n];
            _filmGrowth = new float[n];
            for (int i = 0; i < n; i++) caveFilmY[i] = float.NaN;
            var cells = new List<int>();
            float meanWater = 0f; for (int i = 0; i < n; i++) meanWater += w.water[i]; meanWater = Mathf.Max(1e-4f, meanWater / n);
            for (int ch = 0; ch < w.Chunks.Length; ch++)
            {
                var v = w.Cave(ch);
                if (v == null || v.caveVoxels == 0) continue;
                for (int z = 0; z < v.nz; z++)
                for (int x = 0; x < v.nx; x++)
                {
                    int c = (v.z0 + z) * w.size + v.x0 + x;
                    for (int y = 1; y < v.ny; y++)
                    {
                        if (!v.Open(x, y, z) || v.Open(x, y - 1, z)) continue;
                        float fy = v.y0 + y * v.voxel;
                        if (fy >= w.height[c] - 0.25f) break;   // that's the open ground
                        caveFilmY[c] = fy;
                        // Seeping water and dead matter from above (wet ground gives more), and rock minerals (always some).
                        float wet = Mathf.Clamp01(w.water[c] / meanWater);
                        _filmGrowth[c] = CaveFilmGrowth * (0.35f + 0.65f * wet);
                        caveFilm[c] = CaveFilmCap * (0.5f + 0.5f * wet);
                        cells.Add(c);
                        break;
                    }
                }
            }
            caveFilmCells = cells.ToArray();
        }

        void EnsureCaveFilm() { if (caveFilm == null || caveFilm.Length != world.CellCount) BuildCaveFilm(); }

        /// <summary>The film grows back: logistic growth toward the cap, none below freezing.</summary>
        void GrowCaveFilm(float dt)
        {
            if (caveFilm == null) return;
            float cold = world.TemperatureShift;
            foreach (int c in caveFilmCells)
            {
                float t = world.temperature[c] + cold;   // a cave keeps the yearly mean
                if (t <= 0f) continue;
                float warm = Mathf.Clamp01(t / 15f);
                float f = caveFilm[c];
                f += _filmGrowth[c] * warm * Mathf.Max(f, 0.02f * CaveFilmCap) * (1f - f / CaveFilmCap) * dt;
                caveFilm[c] = Mathf.Clamp(f, 0f, CaveFilmCap);
            }
        }

        /// <summary>Film in a cell on a cave floor near height <paramref name="y"/>, kg (0 if none there).</summary>
        public float CaveFilmAt(int cell, float y)
        {
            if (caveFilm == null || cell < 0 || cell >= caveFilm.Length) return 0f;
            float fy = caveFilmY[cell];
            return float.IsNaN(fy) || Mathf.Abs(fy - y) > 1.3f ? 0f : caveFilm[cell];   // only on the floor it stands on
        }

        /// <summary>Takes up to <paramref name="kg"/> of film from a cell; returns what was taken.</summary>
        public float TakeCaveFilm(int cell, float kg)
        {
            if (caveFilm == null || cell < 0) return 0f;
            float got = Mathf.Min(kg, caveFilm[cell]);
            caveFilm[cell] -= got;
            caveFilmEaten += got;
            return got;
        }

        /// <summary>What a kg of film holds, for <see cref="CreatureNutrition"/>: water and protein, and the rock's minerals.</summary>
        public float[] CaveFilmFood()
        {
            if (_filmFood != null) return _filmFood;
            var f = new float[CreatureNutrition.Count];
            void Set(Nutrient n, float v) { int i = CreatureNutrition.IndexOf(n); if (i >= 0) f[i] = v; }
            Set(Nutrient.Water, 0.75f);
            Set(Nutrient.Protein, 0.12f);
            Set(Nutrient.Nitrogen, 0.015f);
            Set(Nutrient.Phosphorus, 0.004f);
            Set(Nutrient.Potassium, 0.003f);
            Set(Nutrient.Calcium, 0.004f);
            Set(Nutrient.Iron, 0.0015f);
            Set(Nutrient.Sodium, 0.002f);
            Set(Nutrient.Sulfur, 0.002f);
            return _filmFood = f;
        }
    }
}
