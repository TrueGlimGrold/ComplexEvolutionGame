using System;
using System.Collections.Generic;
using System.Text;
using Evolution.Organism;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>Checks the trait -> nutrient mapping. Command line: -executeMethod Evolution.EditorTools.TissueNutritionTests.Run</summary>
    public static class TissueNutritionTests
    {
        // Energy upkeep per kg of the default tissues before the nutrient system existed: the economy must not change.
        static readonly Dictionary<string, float> EnergyBefore = new Dictionary<string, float>
        {
            { "Roots", 0.009401f }, { "Bark", 0.002294f }, { "Leaves", 0.026316f },   // (Phase 20: senses other than sight no longer cost)
            { "Gut", 0.038941f }, { "Muscle", 0.020573f }, { "Skin", 0.013384f },
        };

        public static void Run()
        {
            var assets = TreeSceneSetup.EnsureAssets();
            var tissues = new[] { assets.roots, assets.bark, assets.leaves, assets.gut, assets.muscle, assets.skin };
            var sb = new StringBuilder("[NutritionTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            Check(Nutrients.All.Length == 11 && Nutrients.Count == 11, "there are exactly 11 nutrients (oxygen is the 11th, step 171)");

            foreach (var src in tissues)
            {
                var t = UnityEngine.Object.Instantiate(src);
                t.name = src.name;
                t.RecalculateDerived();
                float before = EnergyBefore[t.name];
                Check(Mathf.Abs(before - t.energyUpkeepPerKg) <= 2e-6f, $"{t.name}: energy upkeep unchanged ({before:0.000000} vs {t.energyUpkeepPerKg:0.000000})");
                bool allValid = true;
                foreach (var a in t.absorption) if (!Nutrients.IsValid(a.nutrient)) allValid = false;
                Check(allValid, $"{t.name}: old saved nutrients converted ({string.Join(", ", t.absorption.ConvertAll(a => a.nutrient + " " + a.rate))})");
                if (TissueNutrition.IsPlant(t.type))
                    Check(t.GetMaintenance(Nutrient.Protein) == 0f && t.GetComposition(Nutrient.Protein) == 0f, $"{t.name}: plants contain no protein");

                // Raising a trait raises the need for its one nutrient.
                foreach (var (trait, bump) in Bumps())
                {
                    var n = TissueNutrition.NutrientFor(trait, TissueNutrition.IsPlant(t.type));
                    var a = UnityEngine.Object.Instantiate(t);
                    bump(a);
                    a.RecalculateDerived();
                    if (!(a.GetMaintenance(n) > t.GetMaintenance(n))) Check(false, $"{t.name}: raising {trait} raises {n}");
                    UnityEngine.Object.DestroyImmediate(a);
                }

                sb.AppendLine($"  --- {t.name} ({t.type}) ---");
                sb.AppendLine("  contains (per kg): " + Fmt(t.composition));
                sb.AppendLine("  uses (per kg per day): " + Fmt(t.metabolicMaintenance));
                foreach (var line in t.nutritionReport.Split('\n')) if (line.Trim().Length > 0) sb.AppendLine("    " + line.TrimEnd());
                UnityEngine.Object.DestroyImmediate(t);
            }

            foreach (TissueType type in Enum.GetValues(typeof(TissueType)))
            {
                var t = ScriptableObject.CreateInstance<TissueMaterial>();
                t.type = type;
                t.sensory = new List<SenseStrength> { new SenseStrength(Sense.Light, 0.5f) };
                t.absorption = new List<NutrientRate> { new NutrientRate(Nutrient.Calcium, 0.05f) };
                t.RecalculateDerived();
                bool ok = t.composition.Count > 0;
                foreach (var r in t.metabolicMaintenance) if (float.IsNaN(r.rate) || r.rate < 0f || !Nutrients.IsValid(r.nutrient)) ok = false;
                Check(ok, $"{type}: valid");
                UnityEngine.Object.DestroyImmediate(t);
            }

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }

        static IEnumerable<(TissueTrait, Action<TissueMaterial>)> Bumps()
        {
            yield return (TissueTrait.Density, t => t.density = TissueNutrition.RefDensity(t.type) * 2f);
            yield return (TissueTrait.Hardness, t => t.hardness = Mathf.Min(10f, t.hardness + 3f));
            yield return (TissueTrait.Toughness, t => t.toughness = Mathf.Min(10f, t.toughness + 3f));
            yield return (TissueTrait.SurfaceArea, t => t.surfaceAreaMultiplier *= 2f);
            yield return (TissueTrait.Mass, t => t.hardness = Mathf.Min(10f, t.hardness + 3f));   // any extra cost burns more energy
            yield return (TissueTrait.Absorption, t => t.absorption = new List<NutrientRate>(t.absorption) { new NutrientRate(Nutrient.Iron, 0.05f) });
            yield return (TissueTrait.Neutralization, t => t.neutralization += 0.5f);
            yield return (TissueTrait.Elasticity, t => t.elasticity *= 2f);
            yield return (TissueTrait.TensileStrength, t => t.tensileStrength = t.tensileStrength * 2f + 1f);
            yield return (TissueTrait.Sensory, t => t.sensory = new List<SenseStrength>(t.sensory) { new SenseStrength(Sense.Light, 0.5f) });
            yield return (TissueTrait.Lifespan, t => t.lifespanDays *= 2f);
            yield return (TissueTrait.Grip, t => t.grip = Mathf.Min(1f, t.grip + 0.3f));
            yield return (TissueTrait.Regeneration, t => t.regenerationRate = Mathf.Min(1f, t.regenerationRate * 2f));
            yield return (TissueTrait.ChemicalResistance, t => { var c = t.chemicalResistance; c.poison = Mathf.Min(1f, c.poison + 0.3f); t.chemicalResistance = c; });
            yield return (TissueTrait.ThermalConductivity, t => t.thermalConductivity *= 2f);
        }

        static string Fmt(List<NutrientRate> list)
        {
            var s = new StringBuilder();
            foreach (var r in list)
            {
                if (s.Length > 0) s.Append(", ");
                s.Append(r.nutrient).Append(' ').Append(r.nutrient == Nutrient.Sunlight ? $"{r.rate:0.####} energy" : TissueNutrition.Grams(r.rate));
            }
            return s.ToString();
        }
    }
}
