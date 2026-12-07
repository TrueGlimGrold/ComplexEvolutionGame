using System.Text;
using Evolution.Creatures;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Diet check for the default creature: if it eats just enough leaves (or bark) to cover its ENERGY, does that also
    /// cover each nutrient? Ratio = supplied / needed; under 1 means that diet alone leads to malnutrition.
    /// Command line: -executeMethod Evolution.EditorTools.CreatureNutritionTests.Run
    /// </summary>
    public static class CreatureNutritionTests
    {
        public static void Run()
        {
            var a = TreeSceneSetup.EnsureAssets();
            var form = CreatureForm.Create(new CreaturePlan(), a.gut, a.muscle, a.skin);
            var b = form.body;
            float leafEnergy = a.leaves.buildCostPerKg * b.digestEfficiency;
            float barkEnergy = a.bark.buildCostPerKg * CreaturePopulation.BarkDigestibility * b.digestEfficiency;
            float kgLeaf = b.energyUpkeep / leafEnergy, kgBark = b.energyUpkeep / barkEnergy;
            var leaf = CreatureNutrition.Food(a.leaves.ToTissue());
            var bark = CreatureNutrition.Food(a.bark.ToTissue());

            var sb = new StringBuilder("[DietCheck]\n");
            sb.AppendLine($"  creature {b.mass:0} kg, energy {b.energyUpkeep:0.00}/day -> eats {kgLeaf:0.0} kg leaves or {kgBark:0.0} kg bark a day for energy");
            sb.AppendLine("  nutrient     need/day     absorbs   in leaves   in bark   ratio leaves  ratio bark");
            for (int i = 0; i < CreatureNutrition.Count; i++)
            {
                float need = form.dailyNeeds[i], eff = form.absorption[i];
                float extra = i == CreatureNutrition.WaterIndex ? b.energyUpkeep * CreatureNutrition.MetabolicWaterPerEnergy : 0f;
                float rl = need > 0 ? (kgLeaf * leaf[i] * eff + extra) / need : 0f;
                float rb = need > 0 ? (kgBark * bark[i] * eff + extra) / need : 0f;
                string name = CreatureNutrition.Tracked[i].ToString();
                sb.AppendLine($"  {name,-11} {Organism.TissueNutrition.Grams(need),11}   {eff * 100f,5:0}%   {Organism.TissueNutrition.Grams(leaf[i]),9}  {Organism.TissueNutrition.Grams(bark[i]),9}   {rl,8:0.00}{(rl < 1f ? " (!)" : "    ")}  {rb,8:0.00}{(rb < 1f ? " (!)" : "")}");
            }
            sb.AppendLine("  Protein can also be built from nitrogen: 0.48 kg N + 6 energy per kg (1/3 efficiency). Water: plus drinking from damp ground.");
            Debug.Log(sb.ToString());
            form.Destroy();
        }
    }
}
