using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Evolution.Organism
{
    /// <summary>The tissue traits. Each one uses exactly one nutrient (see <see cref="TissueNutrition.NutrientFor"/>).
    /// The tissue type is not a trait: it is only the ID of the material (bark1, leaves1...) and uses no nutrient.</summary>
    public enum TissueTrait
    {
        Density, Hardness, Toughness, SurfaceArea, Mass, Absorption, Neutralization, Elasticity,
        TensileStrength, Sensory, Lifespan, Grip, Regeneration, ChemicalResistance, ThermalConductivity,
        // Phase 14 (step 135). All start at 0, which costs nothing, so older tissues are unchanged.
        Insulation, Buoyancy, Slickness, ElasticStorage, Contractility,
        // Phase 20 (step 193): taking in what the tissue touches.
        Intake,
        // Phase 27 (step 234a): holding the body's stores.
        Storage
    }

    /// <summary>
    /// Links every trait to one nutrient and works out what a tissue needs per day and what it is made of.
    /// Each trait already has a cost (energy per kg per day, growing with the square of the trait). That cost is paid in
    /// sunlight (energy) as before, and the trait also uses its own nutrient in proportion to its cost.
    /// A tissue contains more of a nutrient the more its traits use it (<see cref="ContentDays"/> days of its use).
    /// </summary>
    public sealed class TissueNutrition
    {
        public static int TraitCount => TraitList.Length;
        static readonly TissueTrait[] TraitList = (TissueTrait[])System.Enum.GetValues(typeof(TissueTrait));

        /// <summary>
        /// Days of its daily use that a tissue holds of each nutrient (what eating it gives). Calibrated so a creature
        /// eating enough leaves for its energy gets about twice the nitrogen, phosphorus, potassium, iron and sodium it
        /// needs, while calcium and sulfur are richer in bark (hard, tough tissue): a creature needs both foods.
        /// </summary>
        public static float ContentDays(Nutrient n) => n switch
        {
            Nutrient.Nitrogen => 1200f,
            Nutrient.Phosphorus => 870f,
            Nutrient.Potassium => 500f,
            Nutrient.Calcium => 2500f,
            Nutrient.Iron => 1050f,
            Nutrient.Sodium => 90f,
            Nutrient.Sulfur => 2100f,
            _ => 100f,
        };
        /// <summary>Share of an animal tissue's water turnover that must come from drinking or food (kidneys recycle the rest).</summary>
        public const float AnimalWaterShare = 0.3f;

        public static bool IsPlant(TissueType t) => t == TissueType.Wood || t == TissueType.Bark || t == TissueType.Root || t == TissueType.Leaf;

        /// <summary>
        /// The one nutrient each trait uses. Plants use nitrogen wherever creatures use protein (protein only exists in creatures).
        /// </summary>
        public static Nutrient NutrientFor(TissueTrait trait, bool plant) => trait switch
        {
            TissueTrait.Density => Nutrient.Iron,                                       // heavy tissue = heavy minerals
            TissueTrait.Hardness => Nutrient.Calcium,                                   // bone, shell, calcium-stiffened plant walls
            TissueTrait.Toughness => Nutrient.Sulfur,                                   // sulfur bridges that bind fibres (keratin)
            TissueTrait.SurfaceArea => Nutrient.Water,                                  // more surface, more evaporation
            TissueTrait.Mass => Nutrient.Sunlight,                                      // energy to keep every kg alive
            TissueTrait.Absorption => Nutrient.Potassium,                               // potassium pumps drive uptake
            TissueTrait.Neutralization => Nutrient.Iron,                                // iron enzymes break poisons down
            TissueTrait.Elasticity => Nutrient.Water,                                   // water-filled tissue stretches
            TissueTrait.TensileStrength => Nutrient.Nitrogen,                           // fibres of every tissue (strong muscle also needs protein: Tissue.Finish, 2026-12-07)
            TissueTrait.Sensory => Nutrient.Sodium,                                     // nerve signals run on sodium
            TissueTrait.Lifespan => Nutrient.Phosphorus,                                // DNA repair keeps tissue going
            TissueTrait.Grip => Nutrient.Sulfur,                                        // sulfur-rich pads, claws, sticky hairs
            TissueTrait.Regeneration => Nutrient.Nitrogen,                              // building new cells
            TissueTrait.ChemicalResistance => Nutrient.Calcium,                         // calcium barriers buffer acid and salt
            TissueTrait.ThermalConductivity => Nutrient.Water,                          // watery tissue carries heat
            TissueTrait.Insulation => Nutrient.Sulfur,                                  // keratin hair and feathers trap air
            TissueTrait.Buoyancy => Nutrient.Nitrogen,                                  // gas bladders, air spaces and oil sacs
            TissueTrait.Slickness => Nutrient.Water,                                    // slime and wet, waxy surfaces
            TissueTrait.ElasticStorage => plant ? Nutrient.Nitrogen : Nutrient.Protein, // springy proteins (like resilin) store energy
            TissueTrait.Contractility => plant ? Nutrient.Nitrogen : Nutrient.Protein,  // the proteins that pull (like actin and myosin)
            TissueTrait.Intake => Nutrient.Potassium,                                   // potassium pumps drive what is taken in
            TissueTrait.Storage => Nutrient.Phosphorus,
            _ => Nutrient.Sunlight,
        };

        /// <summary>kg of the nutrient used per energy unit of trait cost (sets the scale of each nutrient).</summary>
        public static float PerEnergy(Nutrient n) => n switch
        {
            Nutrient.Sunlight => 1f,
            Nutrient.Water => 2f,
            Nutrient.Protein => 0.3f,
            Nutrient.Nitrogen => 0.02f,
            Nutrient.Phosphorus => 0.01f,
            Nutrient.Potassium => 0.02f,
            Nutrient.Calcium => 0.02f,
            Nutrient.Iron => 0.002f,
            Nutrient.Sodium => 0.004f,
            Nutrient.Sulfur => 0.01f,
            _ => 0f,
        };

        /// <summary>
        /// kg per kg of each ground nutrient that every living tissue contains, whatever its traits (all cells hold some
        /// of everything). On top of this a tissue holds more of the nutrients its traits use. Set so that one food alone
        /// gives a creature ~80% of the nutrients that food is poor in: living on bark alone slowly malnourishes.
        /// </summary>
        public static float CellBaseline(Nutrient n) => n switch
        {
            Nutrient.Nitrogen => 0.02f,
            Nutrient.Phosphorus => 0.003f,
            Nutrient.Potassium => 0.009f,
            Nutrient.Calcium => 0.002f,
            Nutrient.Iron => 0.0014f,
            Nutrient.Sodium => 0.00027f,
            Nutrient.Sulfur => 0.0025f,
            _ => 0f,
        };

        /// <summary>Protein in every kg of creature tissue (creature cells are built of it). Plant tissue has none.</summary>
        public const float CreatureCellProtein = 0.15f;

        public static float WaterFraction(TissueType t) => t switch
        {
            TissueType.Wood => 0.45f, TissueType.Bark => 0.35f, TissueType.Root => 0.75f, TissueType.Leaf => 0.75f,
            TissueType.Bone => 0.15f, TissueType.Chitin => 0.2f, TissueType.Prosthesis => 0f, TissueType.Gut => 0.8f,
            TissueType.Skin => 0.65f, TissueType.Elastic => 0.6f, TissueType.Fat => 0.15f, TissueType.Cartilage => 0.7f,
            TissueType.Fur => 0.1f, TissueType.Scale => 0.25f, TissueType.Gland => 0.8f, _ => 0.72f,
        };

        public static float RefDensity(TissueType t) => t switch
        {
            TissueType.Wood => 600f, TissueType.Bark => 600f, TissueType.Root => 950f, TissueType.Leaf => 700f,
            TissueType.Bone => 1900f, TissueType.Chitin => 1300f, TissueType.Prosthesis => 4500f, TissueType.Muscle => 1060f,
            TissueType.Gut => 1040f, TissueType.Fat => 900f, TissueType.Cartilage => 1100f,
            TissueType.Fur => 300f, TissueType.Scale => 1300f, TissueType.Gland => 1050f, _ => 1100f,
        };

        public static float RefConductivity(TissueType t) => t switch
        {
            TissueType.Wood => 0.15f, TissueType.Bark => 0.12f, TissueType.Root => 0.4f, TissueType.Leaf => 0.5f, TissueType.Bone => 0.5f,
            TissueType.Skin => 0.3f, TissueType.Chitin => 0.3f, TissueType.Prosthesis => 15f, TissueType.Elastic => 0.3f, TissueType.Fat => 0.2f,
            TissueType.Fur => 0.05f, TissueType.Scale => 0.3f, TissueType.Gland => 0.45f, _ => 0.45f,
        };

        // ---------------- Accumulator ----------------

        readonly Tissue _t;
        readonly bool _plant;
        public readonly float[] upkeep = new float[Nutrients.Count];        // kg per kg per day, by Nutrients.Index
        public readonly float[] composition = new float[Nutrients.Count];   // kg per kg (sunlight: stored energy units per kg)
        readonly float[] _byTrait;                                          // daily use of each trait (of its one nutrient)

        public TissueNutrition(Tissue t)
        {
            _t = t;
            _plant = IsPlant(t.type);
            _byTrait = new float[TraitCount];
        }

        public bool Plant => _plant;

        /// <summary>A trait with an energy cost: the cost is burned as sunlight (energy), and the trait uses its own nutrient in proportion.</summary>
        public void Cost(TissueTrait trait, float energyCost)
        {
            if (energyCost <= 0f) return;
            upkeep[Nutrients.Index(Nutrient.Sunlight)] += energyCost;
            var n = NutrientFor(trait, _plant);
            float kg = n == Nutrient.Sunlight ? energyCost : energyCost * PerEnergy(n);
            if (n != Nutrient.Sunlight) upkeep[Nutrients.Index(n)] += kg;
            _byTrait[(int)trait] += kg;
        }

        /// <summary>Muscle no stronger than this (tensile strength, MPa: plain muscle) needs no protein; stronger muscle needs
        /// protein, more the stronger it is (2026-12-07). Protein only comes from eating other creatures.</summary>
        public const float PlainMuscleStrength = 0.3f;

        /// <summary>Strong muscle's daily protein, kg per kg of muscle per energy unit of base upkeep: (strength / plain)² − 1, × 0.05 × protein per energy.</summary>
        public static float StrongMuscleProtein(float tensileStrength, float baseUpkeep)
        {
            float r = tensileStrength / PlainMuscleStrength, strong = r * r - 1f;
            return strong > 0f ? baseUpkeep * 0.05f * strong * PerEnergy(Nutrient.Protein) : 0f;
        }

        /// <summary>A trait that uses a given nutrient, without costing energy (strong muscle's protein).</summary>
        public void UseAs(TissueTrait trait, Nutrient n, float kgPerDay)
        {
            if (kgPerDay <= 0f) return;
            upkeep[Nutrients.Index(n)] += kgPerDay;
            _byTrait[(int)trait] += kgPerDay;
        }

        /// <summary>A trait that uses its nutrient without costing energy (density, conductivity, surface water).</summary>
        public void Use(TissueTrait trait, float kgPerDay)
        {
            if (kgPerDay <= 0f) return;
            upkeep[Nutrients.Index(NutrientFor(trait, _plant))] += kgPerDay;
            _byTrait[(int)trait] += kgPerDay;
        }

        /// <summary>Adds the uses that have no energy cost, then the composition.</summary>
        public void Finish(float b, float waterUpkeep)
        {
            var t = _t;
            float Sq(float x) => x * x;
            // Density: denser than normal for the type needs heavy minerals.
            float dense = Mathf.Max(0f, t.density / RefDensity(t.type) - 1f);
            Use(TissueTrait.Density, b * 0.05f * Sq(dense) * PerEnergy(Nutrient.Iron));
            // Surface area: water lost through the surface (animals recycle half).
            Use(TissueTrait.SurfaceArea, _plant ? waterUpkeep : waterUpkeep * AnimalWaterShare);
            // Thermal conductivity: conductive tissue is watery.
            Use(TissueTrait.ThermalConductivity, b * 0.05f * Sq(t.thermalConductivity / RefConductivity(t.type)) * PerEnergy(Nutrient.Water));

            // What 1 kg is made of: water, stored energy, the baseline every cell has, and ContentDays of every nutrient its traits use.
            for (int i = 0; i < Nutrients.Count; i++)
            {
                var n = Nutrients.All[i];
                if (n == Nutrient.Sunlight || n == Nutrient.Water || n == Nutrient.Oxygen) continue;   // oxygen is breathed, not stored in tissue
                composition[i] = CellBaseline(n) + upkeep[i] * ContentDays(n);
            }
            if (!_plant) composition[Nutrients.Index(Nutrient.Protein)] += CreatureCellProtein;
            composition[Nutrients.Index(Nutrient.Water)] = WaterFraction(t.type);
            composition[Nutrients.Index(Nutrient.Sunlight)] = t.buildCostPerKg;
        }

        public static List<NutrientRate> ToList(float[] values)
        {
            var list = new List<NutrientRate>();
            for (int i = 0; i < values.Length; i++) if (values[i] > 0f) list.Add(new NutrientRate(Nutrients.All[i], values[i]));
            return list;
        }

        /// <summary>One line per trait: its nutrient and how much it uses per kg of tissue per day.</summary>
        public string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine(_plant ? "PLANT tissue (uses nitrogen where creatures use protein)." : "CREATURE tissue.");
            sb.AppendLine("Each trait -> its nutrient, per kg of tissue per day:");
            for (int i = 0; i < TraitCount; i++)
            {
                var trait = TraitList[i];
                var n = NutrientFor(trait, _plant);
                float v = _byTrait[i];
                string amount = n == Nutrient.Sunlight ? $"{v:0.#####} energy" : Grams(v);
                sb.AppendLine($"- {trait}: {n} {amount}");
            }
            return sb.ToString();
        }

        public static string Grams(float kg)
        {
            var inv = CultureInfo.InvariantCulture;
            float g = kg * 1000f;
            if (g == 0f) return "0 g";
            return g >= 1f ? g.ToString("0.##", inv) + " g" : g >= 0.001f ? (g * 1000f).ToString("0.##", inv) + " mg" : (g * 1e6f).ToString("0.##", inv) + " µg";
        }
    }
}
