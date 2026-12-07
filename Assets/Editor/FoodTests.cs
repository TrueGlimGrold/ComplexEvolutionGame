using System.IO;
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
    /// Phase 4 checks: per-nutrient digestion, balanced diet, no fruit (Phase 16), carcasses,
    /// diet records. Command line: -executeMethod Evolution.EditorTools.FoodTests.Run
    /// </summary>
    public static class FoodTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[FoodTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            var a = TreeSceneSetup.EnsureAssets();
            var s = new SimSettings { creatureArrivalYear = 1f, creatureArrivalMinTrees = 0, initialCreatures = 12 };

            // 44. Digestion: each part of the food by its own absorption.
            var form = CreatureForm.CreateDefault();
            form.SetReserves(s.nutrientReserveDays, s.waterReserveDays);
            var c = new Creature { form = form, stores = (float[])form.storeCapacity.Clone() };
            var bark = TissueDefaults.Bark();
            var barkFood = CreatureNutrition.Food(bark);
            float barkEnergy = bark.buildCostPerKg * CreaturePopulation.BarkDigestibility;
            float e0 = CreatureNutrition.Digest(c, barkFood, barkEnergy, 1f, 1f);
            Check(Mathf.Abs(e0 - barkEnergy * 0.6f) < 1e-4f, $"a default gut gets the same energy from bark as before ({e0:0.000} = {barkEnergy * 0.6f:0.000})");

            var sugarGut = form.CloneDNA(); sugarGut.gut.SetAbsorption(Nutrient.Sunlight, 1.2f); sugarGut.Rebuild(); sugarGut.SetReserves(120, 10);
            var proteinGut = form.CloneDNA(); proteinGut.gut.SetAbsorption(Nutrient.Protein, 1.5f); proteinGut.Rebuild(); proteinGut.SetReserves(120, 10);
            var cs = new Creature { form = sugarGut, stores = (float[])sugarGut.storeCapacity.Clone() };
            var cp = new Creature { form = proteinGut, stores = (float[])proteinGut.storeCapacity.Clone() };
            float eSugar = CreatureNutrition.Digest(cs, barkFood, barkEnergy, 1f, 1f), eProtBark = CreatureNutrition.Digest(cp, barkFood, barkEnergy, 1f, 1f);
            Check(eSugar > e0 && Mathf.Abs(eProtBark - e0) < 1e-4f,
                  $"more energy absorption digests plant food better ({eSugar:0.00} vs {e0:0.00}); protein absorption doesn't help with bark ({eProtBark:0.00})");
            var meat = CreatureNutrition.MeatFood(form);
            float meatE = CreatureNutrition.MeatEnergyPerKg(form);
            float eMeat = CreatureNutrition.Digest(c, meat, meatE, 1f, 1f), eMeatProt = CreatureNutrition.Digest(cp, meat, meatE, 1f, 1f);
            Check(meat[CreatureNutrition.ProteinIndex] > 0.1f && barkFood[CreatureNutrition.ProteinIndex] == 0f, $"meat holds protein ({meat[CreatureNutrition.ProteinIndex]:0.00} kg/kg), plants none");
            Check(eMeatProt > eMeat, $"a gut that absorbs more protein gets more out of meat ({eMeatProt:0.00} vs {eMeat:0.00} energy per kg)");

            // 45. Balanced diet.
            Check(CreatureNutrition.DietFactor(c, s.dietComfortFill) == 1f, "a creature with full stores is well fed (diet factor 1)");
            int ca = System.Array.IndexOf(CreatureNutrition.Tracked, Nutrient.Calcium);
            c.stores[ca] = form.storeCapacity[ca] * s.dietComfortFill * 0.5f;
            float df = CreatureNutrition.DietFactor(c, s.dietComfortFill);
            Check(Mathf.Abs(df - 0.5f) < 1e-3f, $"short of calcium (10% full) it heals and breeds slower (diet factor {df:0.00})");

            // 46-48. A run with creatures and carcasses (fruit was removed in Phase 16: a seed is just a small offspring body).
            var sim = new EvolutionSim(s, new TreeGenome(), a.roots, a.bark, a.leaves, 4);
            sim.creatures = new CreaturePopulation(sim, CreatureForm.Create(new CreaturePlan(), a.gut, a.muscle, a.skin), 4);
            Check(Traits.IndexOf("Fruit investment") < 0, "there is no fruit gene any more (Phase 16)");
            for (int d = 0; d < 25 * 360; d++) sim.Advance(1f);
            var pop = sim.creatures;
            Check(pop.treeKgEaten > 0f, $"creatures eat trees ({pop.treeKgEaten:0} kg in 25 years)");
            Check(pop.waterKgDrunk > 0f, $"creatures drink: eating water ({pop.waterKgDrunk:0} kg)");
            float total = pop.forms.Sum(f => f.dietKg.Sum());
            float eaten = pop.treeKgEaten + pop.meatKgEaten;
            Check(Mathf.Abs(total - eaten) <= 1f + 0.001f * eaten,   // float sums of many small bites
                  $"every kg eaten is in a form's diet record ({total:0} kg: {Evolution.Sim.EvolutionHUD.DietText(pop.forms.Aggregate(new float[Evolution.Creatures.FoodKinds.Count], (acc, f) => { for (int k = 0; k < acc.Length; k++) acc[k] += f.dietKg[k]; return acc; }))})");

            // 47. Carcasses: a dead creature stays as meat, then rots into the ground.
            var deadForm = pop.forms[0];
            var victim = new Creature { form = deadForm, pos = sim.world.CellCenter(System.Array.FindIndex(sim.world.blocked, b => !b)) };
            int cell = sim.world.CellOf(victim.pos);
            float pBefore = sim.world.Available(cell, Nutrient.Phosphorus);
            int before = sim.carcasses.Count;
            sim.CreatureDied(victim, new[] { 1f, 1f, 1f, 1f });
            Check(sim.carcasses.Count == before + 1, $"a dead creature leaves a carcass ({deadForm.body.mass:0} kg of meat)");
            var carcass = sim.carcasses[sim.carcasses.Count - 1];
            for (int d = 0; d < s.carcassDays + 20; d++) sim.Advance(1f);
            Check(!sim.carcasses.Contains(carcass) && sim.world.Available(cell, Nutrient.Phosphorus) > pBefore,
                  "the carcass rots away and its nutrients go into the ground");

            // Saving keeps the food on the ground.
            string path = Path.Combine(Path.GetTempPath(), "evolution_food_test.json");
            PopulationFile.Save(sim, path);
            var loaded = PopulationFile.Load(path);
            Check(loaded.carcasses.Count == sim.carcasses.Count, $"carcasses survive save/load ({sim.carcasses.Count} carcasses)");
            File.Delete(path);

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
