using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Organism;
using Evolution.Sim;
using Evolution.Tree;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 3 checks: sun and seasons, water cells, soil nutrients taken by trees and returned by rotting bodies,
    /// temperature effects on trees and creatures. Command line: -executeMethod Evolution.EditorTools.EnvironmentTests.Run
    /// </summary>
    public static class EnvironmentTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[EnvironmentTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            var a = TreeSceneSetup.EnsureAssets();
            var s = new SimSettings();
            var sim = new EvolutionSim(s, new TreeGenome(), a.roots, a.bark, a.leaves, 3);
            var w = sim.world;
            int land = Enumerable.Range(0, w.CellCount).First(i => !w.blocked[i]);

            // 29. Day and night.
            float noon = w.LightNow(land, 180.5f), midnight = w.LightNow(land, 180.0f), morning = w.LightNow(land, 180.3f);
            Check(midnight == 0f && noon > morning && morning > 0f, $"light follows the day: midnight {midnight:0.00}, morning {morning:0.00}, noon {noon:0.00}");
            // 30. Seasons.
            Check(w.SeasonLight(180f) > 1.1f && w.SeasonLight(0f) < 0.9f, $"summer days bring more sunlight than winter days (×{w.SeasonLight(180f):0.00} vs ×{w.SeasonLight(0f):0.00})");
            float yearly = Enumerable.Range(0, 36).Average(k => w.SeasonLight(k * 10f + 5f));
            Check(Mathf.Abs(yearly - 1f) < 0.03f, $"seasons share out the same yearly sunlight (mean ×{yearly:0.00})");
            Check(w.Temperature(land, 180f) - w.Temperature(land, 0f) > 10f, $"summer is warmer than winter ({w.Temperature(land, 0f):0.0} -> {w.Temperature(land, 180f):0.0} C)");
            float minL = Enumerable.Range(0, w.CellCount).Where(i => !w.blocked[i]).Min(i => w.lightFactor[i]);
            float maxL = Enumerable.Range(0, w.CellCount).Where(i => !w.blocked[i]).Max(i => w.lightFactor[i]);
            Check(maxL > 1.05f && minL < 0.95f, $"slopes facing the sun get more light than slopes facing away (×{minL:0.00} .. ×{maxL:0.00})");
            float tMin = w.temperature.Min(), tMax = w.temperature.Max();
            Check(tMax - tMin > 8f, $"the world has cold and warm regions ({tMin:0.0} .. {tMax:0.0} C yearly mean)");

            // 33/34. Water cells.
            int water = w.openWater.Count(x => x);
            Check(water > 0, $"the world has open water ({water} cells: ponds, rivers, sea)");
            Check(sim.trees.All(t => !w.blocked[t.cell]), "no tree stands in water or on ice");

            // 36. Trees take nutrients and the pools deplete where trees grow, then refill.
            for (int d = 0; d < 20 * 360; d++) sim.Advance(1f);
            var under = sim.trees.SelectMany(t => t.rootCells).Distinct().ToList();
            var bare = Enumerable.Range(0, w.CellCount).Where(i => !w.blocked[i] && w.occupant[i] < 0).Except(under).ToList();
            Check(sim.trees.Count >= 20 && sim.births > s.founderLines * s.treesPerFounder, $"the forest survives and reproduces in the generated world ({sim.trees.Count} trees, {sim.births} born in 20 years)");
            Check(sim.trees.Average(t => t.nutrientFactor) < 0.999f, $"soil nutrients limit some trees (mean share of need {sim.trees.Average(t => t.nutrientFactor):0.00})");
            float k0 = w.Available(under[0], Nutrient.Nitrogen);
            w.StepSoil(3600f);
            Check(Mathf.Abs(w.Available(under[0], Nutrient.Nitrogen) - k0) > 1e-7f, "pools refill or wash out over time (weathering and rain)");

            // 37. Decomposition.
            Vector2 spot = w.CellCenter(land);
            float before = w.Available(land, Nutrient.Phosphorus);
            sim.DecomposeAt(spot, new[] { 0.5f, 0.5f, 0.5f, 0.5f }, 0.5f);
            Check(w.Available(land, Nutrient.Phosphorus) > before, $"a rotting body returns nutrients to the ground (P {before:0.00000} -> {w.Available(land, Nutrient.Phosphorus):0.00000} kg/m2)");
            int deadReturn = sim.deathTotals.Sum();
            Check(deadReturn > 0, $"dead trees rot where they stood ({deadReturn} trees died and returned their nutrients)");

            // 38/40. Temperature and trees.
            Check(sim.TreeGrowthFactor(s.treeDormancyTemp - 1f) == 0f && sim.TreeGrowthFactor(20f) == 1f && sim.TreeUpkeepFactor(s.treeDormancyTemp - 1f) < 1f,
                  "trees are dormant in the cold (no growth, lower upkeep) and grow fully when warm");
            // 39. Creatures: big, insulated bodies run warmer than small, thin-skinned ones.
            var normal = CreatureForm.CreateDefault();
            var big = normal.CloneDNA(); big.plan.radius *= 1.6f; big.skin.thermalConductivity = 0.08f; big.Rebuild();
            var small = normal.CloneDNA(); small.plan.radius *= 0.6f; small.skin.thermalConductivity = 1.2f; small.Rebuild();
            Check(big.Warmth(s) > normal.Warmth(s) && normal.Warmth(s) > small.Warmth(s),
                  $"body heat: big insulated {big.Warmth(s):0.0} C > default {normal.Warmth(s):0.0} C > small thin-skinned {small.Warmth(s):0.0} C above the air");
            Check(big.skin.energyUpkeepPerKg > normal.skin.energyUpkeepPerKg, "insulating skin costs upkeep");

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
