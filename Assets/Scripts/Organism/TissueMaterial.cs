using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Organism
{
    public enum TissueType
    {
        Wood, Bark, Root, Leaf,
        Bone, Cartilage, Muscle, Skin, Chitin, Elastic, Prosthesis,
        Gut, Fat,
        // Phase 14 (step 135): more tissue kinds. Only an ID with type-typical reference values; everything else is traits.
        Fur, Scale, Gland
    }

    public enum Sense
    {
        /// <summary>Phase 20 (step 192): sight is the only sense. Tissue with it on the surface sees. (Touch, gravity, temperature,
        /// moisture, chemical, vibration, sound, smell and pain are gone; old saves drop them.)</summary>
        Light = 0,
    }

    [Serializable]
    public struct NutrientRate
    {
        public Nutrient nutrient;
        [Min(0)] public float rate;

        public NutrientRate(Nutrient nutrient, float rate) { this.nutrient = nutrient; this.rate = rate; }
    }

    [Serializable]
    public struct SenseStrength
    {
        public Sense sense;
        [Range(0, 1)] public float strength;

        public SenseStrength(Sense sense, float strength) { this.sense = sense; this.strength = strength; }
    }

    /// <summary>0 = no resistance (fully susceptible), 1 = immune.</summary>
    [Serializable]
    public struct ChemicalResistance
    {
        [Range(0, 1)] public float acid;
        [Range(0, 1)] public float alkali;
        [Range(0, 1)] public float poison;
        [Range(0, 1)] public float salt;
        [Range(0, 1)] public float oxidizer;

        public float Average => (acid + alkali + poison + salt + oxidizer) / 5f;
    }

    /// <summary>
    /// The asset version of a <see cref="Tissue"/>: used to edit starting tissues in the Inspector, and created on demand
    /// to inspect one simulated tissue. The simulation itself only uses plain <see cref="Tissue"/> data (call
    /// <see cref="ToTissue"/>).
    /// The intrinsic properties of one tissue layer (roots, bark, leaves, bone, ...).
    /// These describe the material itself, per unit of volume/area. Totals that depend on
    /// how much of the material an organism has (mass, total surface area, heat, upkeep)
    /// are computed from geometry in <see cref="LayerStats"/>.
    ///
    /// Metabolic maintenance, heat and build cost are derived: every capability the tissue has
    /// (hardness, absorption, senses, ...) adds to what it costs to build and keep alive.
    /// </summary>
    [CreateAssetMenu(menuName = "Evolution/Tissue Material", fileName = "NewTissue")]
    public class TissueMaterial : ScriptableObject
    {
        public const float WaterDensity = 1000f; // kg/m^3

        [Header("Identity")]
        [Tooltip("The ID of this tissue/material (the name its values are stored under: bark1, leaves1...). Not a trait: it uses no nutrient.")]
        public TissueType type = TissueType.Wood;

        [Tooltip("The render material used to draw this layer.")]
        public Material renderMaterial;

        [Header("Physical")]
        [Tooltip("kg/m^3. Below 1000 floats in water (buoyancy). Denser tissue is heavier (costs more) but stronger.")]
        [Min(1)] public float density = 600f;

        [Tooltip("Resistance to piercing (pests, teeth, thorns). 0-10 scale (roughly Mohs-like).")]
        [Range(0, 10)] public float hardness = 3f;

        [Tooltip("Resistance to bludgeoning (heavy blows). 0-10 scale.")]
        [Range(0, 10)] public float toughness = 5f;

        [Tooltip("How much real surface the layer has compared to its plain shape: 1 = smooth, " +
                 "higher = folded/hairy (root hairs, leaf texture). Affects heat loss, substance collection, drag and senses.")]
        [Min(0.01f)] public float surfaceAreaMultiplier = 1f;

        [Header("Chemistry")]
        [Tooltip("Which nutrients this layer can take in, and how fast (units per m^2 of effective surface per day).")]
        public List<NutrientRate> absorption = new List<NutrientRate>();

        [Tooltip("Level of poison it can process (units of toxin neutralised per day).")]
        [Min(0)] public float neutralization = 0f;

        [Tooltip("How susceptible it is to acid, poison, etc. 0 = fully susceptible, 1 = immune.")]
        public ChemicalResistance chemicalResistance;

        [Header("Mechanical")]
        [Tooltip("How far it can stretch before failing, as a fraction of its length (0.1 = 10%). Bending lets it shed load.")]
        [Min(0)] public float elasticity = 0.01f;

        [Tooltip("How strongly it pulls / resists pulling (MPa).")]
        [Min(0)] public float tensileStrength = 50f;

        [Tooltip("How strongly it sticks to surfaces. 0 = slick, 1 = maximum grip. For roots: anchoring.")]
        [Range(0, 1)] public float grip = 0.2f;

        [Header("Senses")]
        [Tooltip("Which senses this layer provides, and how strongly.")]
        public List<SenseStrength> sensory = new List<SenseStrength>();

        [Header("Life cycle")]
        [Tooltip("Time until the material degrades, in days. Short-lived tissue has to be replaced (costs energy); long-lived tissue costs more to maintain.")]
        [Min(1)] public float lifespanDays = 365f;

        [Tooltip("Fraction of damage healed per day.")]
        [Range(0, 1)] public float regenerationRate = 0.01f;

        [Header("Thermal")]
        [Tooltip("How quickly heat moves through the layer, W/(m*K). Wood ~0.1, bone ~0.5, metal ~50+.")]
        [Min(0)] public float thermalConductivity = 0.15f;

        [Header("Derived (recalculated from the stats above)")]
        [Tooltip("Nutrients used per kg per day to keep this layer alive (kg per kg per day; sunlight = energy). " +
                 "Every trait uses one nutrient: hardness calcium, senses sodium, etc. See the report below.")]
        public List<NutrientRate> metabolicMaintenance = new List<NutrientRate>();

        [Tooltip("What 1 kg of this tissue contains (kg; sunlight = stored energy). It holds more of the nutrients its " +
                 "traits use. This is what building it takes and what eating it gives.")]
        public List<NutrientRate> composition = new List<NutrientRate>();

        [Tooltip("Each trait, its one nutrient, and how much it uses per kg per day.")]
        [TextArea(6, 30)] public string nutritionReport;

        [Tooltip("Metabolic heat generated per kg (W/kg). Total heat scales with mass (volume), " +
                 "heat loss scales with surface area: square-cube law.")]
        public float metabolicHeatPerKg;

        [Tooltip("Energy burned per kg per day (all non-water upkeep).")]
        public float energyUpkeepPerKg;

        [Tooltip("Water used per kg per day.")]
        public float waterUpkeepPerKg;

        [Tooltip("Energy needed to build 1 kg of this tissue.")]
        public float buildCostPerKg;

        public bool Floats => density < WaterDensity;

        public float GetAbsorption(Nutrient n) => Tissue.Sum(absorption, n);
        public float GetMaintenance(Nutrient n) => Tissue.Sum(metabolicMaintenance, n);
        /// <summary>kg of a nutrient in 1 kg of this tissue (what eating it provides, and what building it takes).</summary>
        public float GetComposition(Nutrient n) => Tissue.Sum(composition, n);
        public float GetSense(Sense s) => Tissue.SenseOf(sensory, s);
        public void SetAbsorption(Nutrient n, float rate) => Tissue.Set(absorption, n, rate);
        public void SetSense(Sense s, float strength) => Tissue.Set(sensory, s, strength);

        public static float ReferenceAbsorption(Nutrient n) => Tissue.ReferenceAbsorption(n);

        void OnValidate() { DropOldSenses(); RecalculateDerived(); }
        void OnEnable() => DropOldSenses();
        /// <summary>Phase 20: sight is the only sense; assets saved with others lose them.</summary>
        void DropOldSenses() => sensory.RemoveAll(s => s.sense != Sense.Light);

        /// <summary>The plain-data tissue the simulation uses (a copy, with its derived values calculated).</summary>
        public Tissue ToTissue()
        {
            var t = new Tissue
            {
                name = name, type = type, density = density, hardness = hardness, toughness = toughness,
                surfaceAreaMultiplier = surfaceAreaMultiplier, absorption = Tissue.MigrateOldNutrients(new List<NutrientRate>(absorption)),
                neutralization = neutralization, chemicalResistance = chemicalResistance, elasticity = elasticity,
                tensileStrength = tensileStrength, grip = grip, sensory = new List<SenseStrength>(sensory),
                lifespanDays = lifespanDays, regenerationRate = regenerationRate, thermalConductivity = thermalConductivity,
            };
            t.RecalculateDerived();
            return t;
        }

        /// <summary>Copies every value (stats and derived) from a plain tissue.</summary>
        public void CopyFrom(Tissue t)
        {
            type = t.type; density = t.density; hardness = t.hardness; toughness = t.toughness;
            surfaceAreaMultiplier = t.surfaceAreaMultiplier; absorption = new List<NutrientRate>(t.absorption);
            neutralization = t.neutralization; chemicalResistance = t.chemicalResistance; elasticity = t.elasticity;
            tensileStrength = t.tensileStrength; grip = t.grip; sensory = new List<SenseStrength>(t.sensory);
            lifespanDays = t.lifespanDays; regenerationRate = t.regenerationRate; thermalConductivity = t.thermalConductivity;
            CopyDerived(t);
        }

        void CopyDerived(Tissue t)
        {
            absorption = new List<NutrientRate>(t.absorption);
            metabolicMaintenance = new List<NutrientRate>(t.metabolicMaintenance);
            composition = new List<NutrientRate>(t.composition);
            nutritionReport = t.nutritionReport;
            metabolicHeatPerKg = t.metabolicHeatPerKg;
            energyUpkeepPerKg = t.energyUpkeepPerKg;
            waterUpkeepPerKg = t.waterUpkeepPerKg;
            buildCostPerKg = t.buildCostPerKg;
        }

        /// <summary>
        /// A temporary (unsaved) asset showing one simulated tissue, made only when someone wants to look at it in the
        /// Inspector. The simulation itself never creates these.
        /// </summary>
        public static TissueMaterial ForInspection(Tissue t, Material render = null)
        {
            var m = CreateInstance<TissueMaterial>();
            m.hideFlags = HideFlags.DontSave;
            m.name = string.IsNullOrEmpty(t.name) ? t.type.ToString() : t.name;
            m.renderMaterial = render != null ? render : TissueLook.For(t);
            m.CopyFrom(t);
            return m;
        }

        // Kept so assets and old code keep working: the economy itself lives in Tissue.
        public static float TypeBaseUpkeep(TissueType t) => Tissue.TypeBaseUpkeep(t);
        public static float TypeReferenceLifespan(TissueType t) => Tissue.TypeReferenceLifespan(t);
        public static float TypeReferenceElasticity(TissueType t) => Tissue.TypeReferenceElasticity(t);

        [ContextMenu("Recalculate Derived")]
        public void RecalculateDerived() => CopyDerived(ToTissue());
    }
}
