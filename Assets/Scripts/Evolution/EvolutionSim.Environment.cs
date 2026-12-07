using System.Collections.Generic;
using Evolution.Organism;
using Evolution.Tree;
using Evolution.World;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>The ground nutrients trees take up with their roots (the ones roots have absorption values for).</summary>
    public static class TreeSoil
    {
        public static readonly Nutrient[] Nutrients = { Nutrient.Nitrogen, Nutrient.Phosphorus, Nutrient.Potassium, Nutrient.Calcium };
        public const int Count = 4;

        static float[] _refAbsorb;

        /// <summary>The default root's absorption of nutrient k (the yardstick for root uptake).</summary>
        public static float ReferenceRootAbsorption(int k)
        {
            if (_refAbsorb == null)
            {
                var r = TissueDefaults.Roots();
                _refAbsorb = new float[Count];
                for (int i = 0; i < Count; i++)
                {
                    float a = r.GetAbsorption(Nutrients[i]);
                    _refAbsorb[i] = a > 0f ? a : Tissue.ReferenceAbsorption(Nutrients[i]);
                }
            }
            return _refAbsorb[k];
        }

        static float[] _defaultNeedPerM2;

        /// <summary>
        /// kg per m^2 per day of nutrient k that a default adult tree's tissues use, spread over its root area. Real tissue
        /// amounts are far bigger than the soil's plant-available pools (most of a real forest's nutrients cycle through dead
        /// leaves and soil life, which don't exist yet), so the soil sees every tree's use scaled by the same factor per
        /// nutrient: the default adult takes <see cref="SimSettings.treeNutrientDraw"/> of a rich-soil pool per year.
        /// </summary>
        public static float DefaultNeedPerM2(int k)
        {
            if (_defaultNeedPerM2 == null)
            {
                var dna = new TreeDNA { genome = new TreeGenome(), roots = TissueDefaults.Roots(), bark = TissueDefaults.Bark(), leaves = TissueDefaults.Leaves() };
                var adult = StageBody.Build(dna, LifeStage.Adult, 1f, null);
                float area = Mathf.PI * adult.rootRadius * adult.rootRadius;
                _defaultNeedPerM2 = new float[Count];
                for (int i = 0; i < Count; i++) _defaultNeedPerM2[i] = Mathf.Max(1e-12f, adult.nutrientNeed[i] / Mathf.Max(0.1f, area));
            }
            return _defaultNeedPerM2[k];
        }

        /// <summary>Soil kg per real tissue kg of nutrient k (see <see cref="DefaultNeedPerM2"/>).</summary>
        public static float PoolPerKg(int k, SimSettings s) =>
            s.treeNutrientDraw * WorldMap.RichSoilLevel(Nutrients[k]) / (EvolutionSim.DaysPerYear * DefaultNeedPerM2(k));
    }

    public partial class EvolutionSim
    {
        readonly float[] _poolPerKg = new float[TreeSoil.Count];
        float[] _claim;              // per cell: total claims on one nutrient this tick
        readonly List<int> _cellScratch = new List<int>();

        /// <summary>Trees take what their tissues use from the ground under their roots; competing roots share a scarce cell by uptake strength.</summary>
        void AllocateNutrients(float dt)
        {
            if (!settings.treeNutrients || !world.HasNutrients)
            {
                foreach (var t in trees) t.nutrientFactor = 1f;
                return;
            }
            int n = world.CellCount;
            if (_claim == null || _claim.Length != n) _claim = new float[n];
            float area = world.CellArea;
            foreach (var t in trees) t.nutrientFactor = 1f;

            for (int k = 0; k < TreeSoil.Count; k++)
            {
                var nut = TreeSoil.Nutrients[k];
                float perKg = _poolPerKg[k] = TreeSoil.PoolPerKg(k, settings);
                System.Array.Clear(_claim, 0, n);
                foreach (var t in trees)
                {
                    float want = WantPerCell(t, k, perKg, dt);
                    float claim = want * Mathf.Max(0.05f, t.variant.stats.rootAffinity[k] * t.vigor);
                    foreach (int c in t.rootCells) _claim[c] += claim;
                }
                foreach (var t in trees)
                {
                    float want = WantPerCell(t, k, perKg, dt);
                    if (want <= 0f) continue;
                    float claim = want * Mathf.Max(0.05f, t.variant.stats.rootAffinity[k] * t.vigor);
                    float got = 0f;
                    foreach (int c in t.rootCells)
                    {
                        float pool = world.Available(c, nut) * area * settings.maxPoolTakePerTick;
                        float share = _claim[c] > 0f ? Mathf.Min(want, claim * Mathf.Min(1f, pool / _claim[c])) : 0f;
                        got += world.Take(c, nut, share / area) * area;
                    }
                    float need = want * t.rootCells.Count;
                    t.nutrientFactor = Mathf.Min(t.nutrientFactor, need > 0f ? got / need : 1f);
                    // Fallen leaves and bark land under the crown.
                    float litter = got * settings.litterReturn;
                    if (litter > 0f && t.canopyCells.Count > 0)
                    {
                        float per = litter / t.canopyCells.Count / area;
                        foreach (int c in t.canopyCells) world.Add(c, nut, per);
                    }
                }
            }
        }

        /// <summary>Soil kg one tree wants from each of its root cells this tick (dormant trees use less).</summary>
        float WantPerCell(SimTree t, int k, float perKg, float dt)
        {
            if (t.rootCells.Count == 0) return 0f;
            float use = t.body.nutrientNeed[k] * perKg * dt * t.upkeepFactor;
            return use / t.rootCells.Count;
        }

        /// <summary>Growth speed at a daily temperature: 0 when dormant (cold) or too hot, 1 in the comfortable range.</summary>
        public float TreeGrowthFactor(float T)
        {
            var s = settings;
            if (!s.temperatureEffects) return 1f;
            if (T <= s.treeDormancyTemp || T >= s.treeMaxTemp) return 0f;
            if (T < s.treeOptimumTemp) return (T - s.treeDormancyTemp) / Mathf.Max(0.1f, s.treeOptimumTemp - s.treeDormancyTemp);
            if (T <= s.treeHotTemp) return 1f;
            return 1f - (T - s.treeHotTemp) / Mathf.Max(0.1f, s.treeMaxTemp - s.treeHotTemp);
        }

        /// <summary>
        /// Upkeep at a daily temperature: like growth, a cold tree.s metabolism slows (dormant: <see cref="SimSettings.dormantUpkeep"/>),
        /// rising to full upkeep at the optimum temperature. So cold slows trees down rather than starving them.
        /// </summary>
        public float TreeUpkeepFactor(float T)
        {
            var s = settings;
            if (!s.temperatureEffects || T >= s.treeOptimumTemp) return 1f;
            if (T <= s.treeDormancyTemp) return s.dormantUpkeep;
            return Mathf.Lerp(s.dormantUpkeep, 1f, (T - s.treeDormancyTemp) / Mathf.Max(0.1f, s.treeOptimumTemp - s.treeDormancyTemp));
        }

        /// <summary>A dead tree rots where it stood: its nutrients return to the cells under its roots and crown.</summary>
        void Decompose(SimTree t)
        {
            if (!settings.decomposition || !world.HasNutrients || t.body?.nutrientContent == null) return;
            _cellScratch.Clear();
            _cellScratch.AddRange(t.rootCells);
            foreach (int c in t.canopyCells) if (!_cellScratch.Contains(c)) _cellScratch.Add(c);
            if (_cellScratch.Count == 0) return;
            float area = world.CellArea;
            for (int k = 0; k < TreeSoil.Count; k++)
            {
                float kg = t.body.nutrientContent[k] * TreeSoil.PoolPerKg(k, settings) * settings.decompositionShare;
                float per = kg / _cellScratch.Count / area;
                foreach (int c in _cellScratch) world.Add(c, TreeSoil.Nutrients[k], per);
            }
        }

        /// <summary>
        /// A dead creature rots where it lies: <paramref name="realKg"/> (real kg of each <see cref="TreeSoil.Nutrients"/>
        /// in its body and stores) returns to the ground around it, on the same scale the trees use.
        /// </summary>
        public void DecomposeAt(Vector2 pos, float[] realKg, float radius = 1f)
        {
            if (!settings.decomposition || !world.HasNutrients || realKg == null) return;
            world.Disk(pos, Mathf.Max(world.cellSize, radius), _cellScratch);
            if (_cellScratch.Count == 0) return;
            float area = world.CellArea;
            for (int k = 0; k < TreeSoil.Count && k < realKg.Length; k++)
            {
                float kg = realKg[k] * TreeSoil.PoolPerKg(k, settings) * settings.decompositionShare;
                float per = kg / _cellScratch.Count / area;
                foreach (int c in _cellScratch) world.Add(c, TreeSoil.Nutrients[k], per);
            }
        }

        /// <summary>Available amount of a nutrient around a tree's roots, kg/m² (for the HUD; 0 without soil nutrients).</summary>
        public float RootZoneAvailable(SimTree t, int k)
        {
            if (!world.HasNutrients || t.rootCells.Count == 0) return 0f;
            float sum = 0f;
            foreach (int c in t.rootCells) sum += world.Available(c, TreeSoil.Nutrients[k]);
            return sum / t.rootCells.Count;
        }
    }
}
