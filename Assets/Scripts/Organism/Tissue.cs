using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Organism
{
    /// <summary>
    /// The intrinsic properties of one tissue layer (roots, bark, leaves, gut, ...) as plain data: no Unity objects, so
    /// the simulation can build, copy, mutate and save millions of them cheaply. <see cref="TissueMaterial"/> is only the
    /// asset version of this (for editing defaults in the Inspector, or for looking at one tissue on demand).
    ///
    /// These describe the material itself, per unit of volume/area. Totals that depend on how much of the material an
    /// organism has (mass, total surface area, heat, upkeep) are computed from geometry in <see cref="LayerStats"/>.
    /// Metabolic maintenance, heat and build cost are derived: every capability the tissue has (hardness, absorption,
    /// senses, ...) adds to what it costs to build and keep alive.
    /// </summary>
    [Serializable]
    public class Tissue
    {
        public const float WaterDensity = 1000f; // kg/m^3

        /// <summary>The ID of this tissue (bark1, leaves1, ...). Not a trait and not a gene: it uses no nutrient.</summary>
        public string name = "";
        public TissueType type = TissueType.Wood;

        // Physical
        public float density = 600f;
        public float hardness = 3f;
        public float toughness = 5f;
        public float surfaceAreaMultiplier = 1f;
        // Chemistry
        public List<NutrientRate> absorption = new List<NutrientRate>();
        public float neutralization;
        public ChemicalResistance chemicalResistance;
        // Mechanical
        public float elasticity = 0.01f;
        public float tensileStrength = 50f;
        public float grip = 0.2f;
        // Senses
        public List<SenseStrength> sensory = new List<SenseStrength>();
        // Life cycle
        public float lifespanDays = 365f;
        public float regenerationRate = 0.01f;
        // Thermal
        public float thermalConductivity = 0.15f;

        // Phase 14 (step 135): traits that let any tissue be fur, a float, a slippery bark, a spring or a muscle.
        // They all start at 0, which costs nothing (older tissues and saves are unchanged).
        /// <summary>0..1: air trapped in the tissue (fur, feathers, down). Cuts heat loss: the layer conducts heat as if it were
        /// 1 / (1 + 9 × insulation) as conductive.</summary>
        public float insulation;
        /// <summary>0..1: share of the tissue's volume that is gas or oil (swim bladders, air spaces in kelp). Lowers its
        /// density in water by that share.</summary>
        public float buoyancy;
        /// <summary>0..1: how slippery the surface is (slime, wax). Climbers and anything landing on it grip it as if their grip
        /// were (1 − slickness) as strong.</summary>
        public float slickness;
        /// <summary>J per kg it can store when stretched and give back at once (fast reaches, jumping).</summary>
        public float elasticStorage;
        /// <summary>Phase 27 (step 234a): share of this tissue that holds the body's nutrient stores (0 = none, free).</summary>
        public float storage;
        /// <summary>Extra pulling strength. Muscle tissue pulls by its type; any tissue with contractility &gt; 0 pulls too, with
        /// a force of (type pull + contractility) × tensile strength.</summary>
        public float contractility;
        /// <summary>Phase 17 (step 171): 0..1, how much of the oxygen this tissue absorbs comes from water rather than air (gills: 1,
        /// lungs and skin: 0). Free, like the other traits starting at 0.</summary>
        public float waterBreathing;
        /// <summary>Phase 20 (step 193), 0..1: the tissue takes in whatever it touches. In the ground it takes water and minerals
        /// (roots); on the surface above it, food from any body the brain drives it against (a mouth). 0 = it takes nothing in.</summary>
        public float intake;
        /// <summary>Phase 20 (step 195): the colour this tissue shows when it is a body's outer layer, which can evolve (hue around
        /// the colour wheel and shade, dark to pale); -1 = the colour its properties give. Inner tissues always show their properties.</summary>
        public float hue = -1f, shade = -1f;

        /// <summary>How hard the tissue pulls at a joint: 1 for muscle, plus its contractility (0 for anything else).</summary>
        public float Pull => (type == TissueType.Muscle ? 1f : 0f) + contractility;
        /// <summary>Thermal conductivity after the trapped air (insulation).</summary>
        public float EffectiveConductivity => thermalConductivity / (1f + 9f * insulation);
        /// <summary>Density in water after the gas/oil share (buoyancy).</summary>
        public float EffectiveDensity => density * (1f - 0.9f * Mathf.Clamp01(buoyancy));

        // Derived (recalculated from the stats above)
        public List<NutrientRate> metabolicMaintenance = new List<NutrientRate>();
        public List<NutrientRate> composition = new List<NutrientRate>();
        public string nutritionReport = "";
        public float metabolicHeatPerKg;
        public float energyUpkeepPerKg;
        public float waterUpkeepPerKg;
        public float buildCostPerKg;

        public bool Floats => density < WaterDensity;

        public float GetAbsorption(Nutrient n) => Sum(absorption, n);
        public float GetMaintenance(Nutrient n) => Sum(metabolicMaintenance, n);
        /// <summary>kg of a nutrient in 1 kg of this tissue (what eating it provides, and what building it takes).</summary>
        public float GetComposition(Nutrient n) => Sum(composition, n);
        public float GetSense(Sense s) => SenseOf(sensory, s);
        public void SetAbsorption(Nutrient n, float rate) => Set(absorption, n, rate);
        public void SetSense(Sense s, float strength) => Set(sensory, s, strength);

        public static float Sum(List<NutrientRate> list, Nutrient n)
        {
            float total = 0f;
            foreach (var x in list) if (x.nutrient == n) total += x.rate;
            return total;
        }

        public static float SenseOf(List<SenseStrength> list, Sense s)
        {
            foreach (var x in list) if (x.sense == s) return x.strength;
            return 0f;
        }

        public static void Set(List<NutrientRate> list, Nutrient n, float rate)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].nutrient == n) { list[i] = new NutrientRate(n, rate); return; }
            list.Add(new NutrientRate(n, rate));
        }

        public static void Set(List<SenseStrength> list, Sense s, float strength)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].sense == s) { list[i] = new SenseStrength(s, strength); return; }
            list.Add(new SenseStrength(s, strength));
        }

        /// <summary>A deep copy (lists included), derived values and all.</summary>
        public Tissue Clone()
        {
            var c = (Tissue)MemberwiseClone();
            c.absorption = new List<NutrientRate>(absorption);
            c.sensory = new List<SenseStrength>(sensory);
            c.metabolicMaintenance = new List<NutrientRate>(metabolicMaintenance);
            c.composition = new List<NutrientRate>(composition);
            return c;
        }

        // ------------------------------------------------------------------------------------
        // Economy. Every capability adds a cost that grows with the square of how strong it is,
        // so doubling a stat costs four times as much: evolution has to trade, it can't max everything.

        public static float TypeBaseUpkeep(TissueType t) => t switch
        {
            TissueType.Leaf => 0.03f,
            TissueType.Root => 0.006f,
            TissueType.Bark => 0.003f,
            TissueType.Wood => 0.002f,
            TissueType.Muscle => 0.03f,
            TissueType.Gut => 0.03f,
            TissueType.Skin => 0.015f,
            TissueType.Bone => 0.006f,       // mostly mineral: cheap to keep, costly to build (dense)
            TissueType.Cartilage => 0.01f,
            TissueType.Chitin => 0.008f,
            TissueType.Fat => 0.004f,        // stored energy: barely alive
            TissueType.Fur => 0.002f,        // mostly dead keratin
            TissueType.Scale => 0.004f,
            TissueType.Gland => 0.04f,       // busy cells making venom, slime or ink
            _ => 0.02f,
        };

        /// <summary>Typical lifespan for the tissue type; living longer than this costs extra upkeep.</summary>
        public static float TypeReferenceLifespan(TissueType t) => t switch
        {
            TissueType.Leaf => 180f,
            TissueType.Root => 1500f,
            TissueType.Bark => 36500f,
            TissueType.Wood => 36500f,
            TissueType.Bone => 3650f,
            TissueType.Muscle => 3000f,
            TissueType.Skin => 800f,
            TissueType.Gut => 400f,
            TissueType.Cartilage => 2000f,
            TissueType.Chitin => 1500f,
            TissueType.Fat => 1500f,
            TissueType.Fur => 500f,
            TissueType.Scale => 1500f,
            TissueType.Gland => 600f,
            _ => 1000f,
        };

        /// <summary>Typical elasticity for the type: plant tissue barely stretches, animal soft tissue stretches a lot.</summary>
        public static float TypeReferenceElasticity(TissueType t) => t switch
        {
            TissueType.Leaf or TissueType.Root or TissueType.Bark or TissueType.Wood => 0.05f,
            TissueType.Muscle or TissueType.Skin => 0.4f,
            TissueType.Gut => 0.3f,
            TissueType.Cartilage => 0.2f,
            TissueType.Elastic => 1f,
            TissueType.Fat => 0.5f,
            TissueType.Bone => 0.02f,
            TissueType.Chitin => 0.04f,
            TissueType.Fur => 0.3f,
            TissueType.Scale => 0.05f,
            TissueType.Gland => 0.3f,
            _ => 0.1f,
        };

        /// <summary>Typical absorption rate for a nutrient (sunlight and water are taken in bulk, food in moderate amounts, minerals in traces).</summary>
        public static float ReferenceAbsorption(Nutrient n) => n switch
        {
            Nutrient.Sunlight or Nutrient.Water => 1f,
            Nutrient.Protein => 0.5f,
            _ => 0.05f,
        };

        /// <summary>Reference absorption for this tissue: a creature's gut takes in food energy (stored sunlight) at a lower reference than a leaf absorbs light.</summary>
        public float ReferenceAbsorptionFor(Nutrient n) =>
            n == Nutrient.Sunlight && !TissueNutrition.IsPlant(type) ? 0.5f : ReferenceAbsorption(n);

        const float BasalShare = 0.35f;
        const float BuildCostBase = 6f;

        /// <summary>Converts nutrients saved by older versions (sugar, oxygen, trace minerals...) to the 10 current ones.</summary>
        public static List<NutrientRate> MigrateOldNutrients(List<NutrientRate> list)
        {
            bool bad = false;
            foreach (var a in list) if (!Nutrients.IsValid(a.nutrient)) { bad = true; break; }
            if (!bad) return list;
            var fixedList = new List<NutrientRate>();
            foreach (var a in list)
            {
                var (to, scale) = Nutrients.Migrate((int)a.nutrient);
                if (!to.HasValue) continue;
                int i = fixedList.FindIndex(x => x.nutrient == to.Value);
                if (i >= 0) fixedList[i] = new NutrientRate(to.Value, fixedList[i].rate + a.rate * scale);
                else fixedList.Add(new NutrientRate(to.Value, a.rate * scale));
            }
            return fixedList;
        }

        public void RecalculateDerived()
        {
            absorption = MigrateOldNutrients(absorption);
            float b = TypeBaseUpkeep(type);
            float Sq(float x) => x * x;
            var nut = new TissueNutrition(this);
            float energy = 0f;
            // Each trait has an energy cost (same economy as before); it also uses its one nutrient in proportion.
            void Cost(TissueTrait trait, float c) { energy += c; nut.Cost(trait, c); }

            Cost(TissueTrait.Mass, BasalShare * b);                                       // just being alive
            Cost(TissueTrait.Hardness, b * 0.05f * Sq(hardness / 5f));
            Cost(TissueTrait.Toughness, b * 0.05f * Sq(toughness / 5f));
            Cost(TissueTrait.TensileStrength, b * 0.05f * Sq(tensileStrength / 50f));
            Cost(TissueTrait.Elasticity, b * 0.03f * Sq(elasticity / TypeReferenceElasticity(type)));
            Cost(TissueTrait.Grip, b * 0.03f * Sq(grip / 0.5f));
            Cost(TissueTrait.Regeneration, b * 0.06f * Sq(regenerationRate / 0.02f));
            Cost(TissueTrait.Neutralization, b * 0.04f * Sq(neutralization / 0.5f));
            Cost(TissueTrait.ChemicalResistance, b * 0.04f * Sq(chemicalResistance.Average / 0.5f));
            foreach (var s in sensory) if (s.sense == Sense.Light) Cost(TissueTrait.Sensory, b * 0.06f * Sq(s.strength));
            foreach (var a in absorption) Cost(TissueTrait.Absorption, b * 0.12f * Sq(a.rate / ReferenceAbsorptionFor(a.nutrient)));
            Cost(TissueTrait.Lifespan, b * 0.07f * (lifespanDays / TypeReferenceLifespan(type)));
            float sa = Mathf.Log(1f + surfaceAreaMultiplier) / Mathf.Log(11f);
            Cost(TissueTrait.SurfaceArea, b * 0.05f * Sq(sa));
            // Insulation (conducting heat worse than normal for the type: fur, fat, thick bark) has to be built and kept up.
            float insul = TissueNutrition.RefConductivity(type) / Mathf.Max(0.005f, thermalConductivity) - 1f;
            if (insul > 0f) Cost(TissueTrait.ThermalConductivity, b * 0.04f * Sq(insul));
            // Phase 14 traits: nothing at 0, then the usual squared cost.
            if (insulation > 0f) Cost(TissueTrait.Insulation, b * 0.04f * Sq(insulation / 0.5f));
            if (buoyancy > 0f) Cost(TissueTrait.Buoyancy, b * 0.04f * Sq(buoyancy / 0.3f));
            if (slickness > 0f) Cost(TissueTrait.Slickness, b * 0.03f * Sq(slickness / 0.5f));
            if (elasticStorage > 0f) Cost(TissueTrait.ElasticStorage, b * 0.04f * Sq(elasticStorage / 200f));
            if (contractility > 0f) Cost(TissueTrait.Contractility, b * 0.08f * Sq(contractility));
            if (intake > 0f) Cost(TissueTrait.Intake, b * 0.03f * Sq(intake));
            if (storage > 0f) Cost(TissueTrait.Storage, b * 0.04f * Sq(storage));   // step 270: about what insulation costs
            // Strong muscle needs protein (2026-12-07): none for plain muscle, more the stronger it is. Protein comes only from meat.
            if (type == TissueType.Muscle) nut.UseAs(TissueTrait.TensileStrength, Nutrient.Protein, TissueNutrition.StrongMuscleProtein(tensileStrength, b));

            // Water: hydration plus evaporation from all that surface.
            float water = b * 2f * (1f + 0.5f * Mathf.Log(1f + surfaceAreaMultiplier));

            energyUpkeepPerKg = energy;
            waterUpkeepPerKg = water;
            // All metabolism ends up as heat (1 energy unit/day treated as 1 W).
            metabolicHeatPerKg = energyUpkeepPerKg;
            float relative = energyUpkeepPerKg / b;          // ~1 for a typical tissue of this type
            buildCostPerKg = BuildCostBase * (0.5f + 0.5f * relative);

            // Nutrients used without an energy cost (density, surface water, conductivity), then composition.
            nut.Finish(b, water);
            composition = TissueNutrition.ToList(nut.composition);
            metabolicMaintenance = TissueNutrition.ToList(nut.upkeep);
            nutritionReport = nut.Report();
        }
    }

    /// <summary>
    /// Which render material draws each tissue type. Tissues are plain data, so the scene that owns the material assets
    /// registers them here once (the simulation never needs them).
    /// </summary>
    public static class TissueLook
    {
        static readonly Dictionary<TissueType, Material> Materials = new Dictionary<TissueType, Material>();

        public static void Register(TissueType type, Material m) { if (m != null) Materials[type] = m; }
        public static void Register(TissueMaterial t) { if (t != null) Register(t.type, t.renderMaterial); }

        public static Material For(TissueType type) => Materials.TryGetValue(type, out var m) ? m : null;
        public static Material For(Tissue t) => t == null ? null : For(t.type);

        static readonly Dictionary<TissueType, Material> Defaults = new Dictionary<TissueType, Material>();

        /// <summary>The registered material, or a plain one made on demand, coloured by its properties.</summary>
        public static Material ForOrDefault(Tissue t)
        {
            var m = For(t);
            if (m != null || t == null) return m;
            if (Defaults.TryGetValue(t.type, out m) && m != null) return m;
            Color c = PropertyColour.OfTissue(t);   // Phase 20: colour from properties
            var shader = Shader.Find("Evolution/Tree Layer") ?? Shader.Find("Standard");
            m = new Material(shader) { name = t.type + " (default)", hideFlags = HideFlags.DontSave, color = c };
            Defaults[t.type] = m;
            return m;
        }
    }
}
