using System.Collections.Generic;

namespace Evolution.Organism
{
    /// <summary>
    /// The built-in starting tissues, as plain data. New tissue assets are filled from these, and the default genome
    /// bases (seed 0) are built from them, so a creature or tree can be rebuilt without any asset files.
    /// Rates: "units per m^2 of effective surface per day" (absorption).
    /// </summary>
    public static class TissueDefaults
    {
        static Tissue Done(Tissue t) { t.RecalculateDerived(); return t; }

        public static Tissue Roots() => Done(new Tissue
        {
            name = "Roots", type = TissueType.Root,
            density = 950f, hardness = 2f, toughness = 5f,
            surfaceAreaMultiplier = 40f, // root hairs
            absorption = new List<NutrientRate>
            {
                new NutrientRate(Nutrient.Water, 2f), new NutrientRate(Nutrient.Nitrogen, 0.05f),
                new NutrientRate(Nutrient.Phosphorus, 0.01f), new NutrientRate(Nutrient.Potassium, 0.03f),
                new NutrientRate(Nutrient.Calcium, 0.02f),
            },
            neutralization = 0.5f,
            chemicalResistance = new ChemicalResistance { acid = 0.4f, alkali = 0.4f, poison = 0.3f, salt = 0.2f, oxidizer = 0.3f },
            elasticity = 0.04f, tensileStrength = 15f, grip = 0.85f,
            sensory = new List<SenseStrength>
            {
                new SenseStrength(Sense.Gravity, 0.8f), new SenseStrength(Sense.Moisture, 0.9f),
                new SenseStrength(Sense.Chemical, 0.6f), new SenseStrength(Sense.Touch, 0.4f),
            },
            lifespanDays = 1500f, regenerationRate = 0.03f, thermalConductivity = 0.4f,
        });

        public static Tissue Bark() => Done(new Tissue
        {
            name = "Bark", type = TissueType.Bark,
            density = 650f, hardness = 4f, toughness = 7f, surfaceAreaMultiplier = 1.2f,
            absorption = new List<NutrientRate> { new NutrientRate(Nutrient.Water, 0.01f) },
            neutralization = 0.2f,
            chemicalResistance = new ChemicalResistance { acid = 0.6f, alkali = 0.5f, poison = 0.7f, salt = 0.5f, oxidizer = 0.6f },
            elasticity = 0.015f, tensileStrength = 80f, grip = 0.35f,
            sensory = new List<SenseStrength> { new SenseStrength(Sense.Gravity, 0.5f), new SenseStrength(Sense.Touch, 0.2f) },
            lifespanDays = 36500f, regenerationRate = 0.005f, thermalConductivity = 0.12f,
        });

        public static Tissue Leaves() => Done(new Tissue
        {
            name = "Leaves", type = TissueType.Leaf,
            density = 700f, hardness = 0.5f, toughness = 1f,
            surfaceAreaMultiplier = 2f, // the leaves inside a clump have ~2x the clump's outer area
            absorption = new List<NutrientRate>
            {
                new NutrientRate(Nutrient.Sunlight, 1f), new NutrientRate(Nutrient.Nitrogen, 0.02f), new NutrientRate(Nutrient.Water, 0.005f),
            },
            neutralization = 0.8f,
            chemicalResistance = new ChemicalResistance { acid = 0.15f, alkali = 0.15f, poison = 0.2f, salt = 0.1f, oxidizer = 0.2f },
            elasticity = 0.08f, tensileStrength = 5f, grip = 0.1f,
            sensory = new List<SenseStrength>
            {
                new SenseStrength(Sense.Light, 1f), new SenseStrength(Sense.Temperature, 0.5f),
                new SenseStrength(Sense.Chemical, 0.3f), new SenseStrength(Sense.Touch, 0.2f),
            },
            lifespanDays = 180f, regenerationRate = 0.02f, thermalConductivity = 0.5f,
        });

        /// <summary>Inner layer: mouth and digestive lining. Hardness = how well it bites; absorption = what it digests.</summary>
        public static Tissue Gut() => Done(new Tissue
        {
            name = "Gut", type = TissueType.Gut,
            density = 1040f,
            hardness = 3f,                 // tough mouthparts
            toughness = 2f,
            surfaceAreaMultiplier = 3f,    // folded lining
            absorption = new List<NutrientRate>
            {
                new NutrientRate(Nutrient.Sunlight, 0.6f), new NutrientRate(Nutrient.Protein, 0.3f), new NutrientRate(Nutrient.Water, 0.5f),
            },
            neutralization = 1f,
            chemicalResistance = new ChemicalResistance { acid = 0.7f, alkali = 0.3f, poison = 0.3f, salt = 0.3f, oxidizer = 0.3f },
            elasticity = 0.3f, tensileStrength = 0.5f, grip = 0.1f,
            sensory = new List<SenseStrength> { new SenseStrength(Sense.Chemical, 0.6f), new SenseStrength(Sense.Smell, 0.4f) },
            lifespanDays = 400f, regenerationRate = 0.05f, thermalConductivity = 0.5f,
        });

        /// <summary>Middle layer: contracts to bend the joint. Tensile strength = pulling force; elasticity = how far it can stretch.</summary>
        public static Tissue Muscle() => Done(new Tissue
        {
            name = "Muscle", type = TissueType.Muscle,
            density = 1060f, hardness = 1f, toughness = 4f, surfaceAreaMultiplier = 1f,
            absorption = new List<NutrientRate> { new NutrientRate(Nutrient.Iron, 0.05f) },
            neutralization = 0.2f,
            chemicalResistance = new ChemicalResistance { acid = 0.2f, alkali = 0.2f, poison = 0.2f, salt = 0.2f, oxidizer = 0.2f },
            elasticity = 0.4f,
            tensileStrength = 0.3f,        // real muscle: ~0.3 MPa
            grip = 0.2f,
            sensory = new List<SenseStrength> { new SenseStrength(Sense.Touch, 0.2f) },
            lifespanDays = 3000f, regenerationRate = 0.02f, thermalConductivity = 0.45f,
        });


        /// <summary>Bone: a hard, dense ring the muscles pull against (a better lever = stronger joints). Rigid: it doesn't bend, the joint does.</summary>
        public static Tissue Bone() => Done(new Tissue
        {
            name = "Bone", type = TissueType.Bone,
            density = 1900f, hardness = 6f, toughness = 6f, surfaceAreaMultiplier = 1f,
            absorption = new List<NutrientRate>(),
            neutralization = 0f,
            chemicalResistance = new ChemicalResistance { acid = 0.3f, alkali = 0.6f, poison = 0.6f, salt = 0.6f, oxidizer = 0.5f },
            elasticity = 0.02f, tensileStrength = 100f, grip = 0.2f,
            sensory = new List<SenseStrength>(),
            lifespanDays = 3650f, regenerationRate = 0.01f, thermalConductivity = 0.5f,
        });

        /// <summary>Cartilage: firm but springy support, lighter than bone (a smaller lever bonus).</summary>
        public static Tissue Cartilage() => Done(new Tissue
        {
            name = "Cartilage", type = TissueType.Cartilage,
            density = 1100f, hardness = 2f, toughness = 4f, surfaceAreaMultiplier = 1f,
            absorption = new List<NutrientRate>(),
            neutralization = 0f,
            chemicalResistance = new ChemicalResistance { acid = 0.3f, alkali = 0.3f, poison = 0.3f, salt = 0.3f, oxidizer = 0.3f },
            elasticity = 0.2f, tensileStrength = 10f, grip = 0.2f,
            sensory = new List<SenseStrength>(),
            lifespanDays = 2000f, regenerationRate = 0.005f, thermalConductivity = 0.45f,
        });

        /// <summary>Fat: insulation (poor heat conductor) and an energy store that softens starvation.</summary>
        public static Tissue Fat() => Done(new Tissue
        {
            name = "Fat", type = TissueType.Fat,
            density = 900f, hardness = 0.3f, toughness = 2f, surfaceAreaMultiplier = 1f,
            absorption = new List<NutrientRate>(),
            neutralization = 0.1f,
            chemicalResistance = new ChemicalResistance { acid = 0.2f, alkali = 0.2f, poison = 0.4f, salt = 0.2f, oxidizer = 0.2f },
            elasticity = 0.5f, tensileStrength = 0.2f, grip = 0.1f,
            sensory = new List<SenseStrength>(),
            lifespanDays = 1500f, regenerationRate = 0.02f, thermalConductivity = 0.2f,
        });

        /// <summary>Chitin: a hard, stiff armour layer under the skin (protection; it limits how far the body bends).</summary>
        public static Tissue Chitin() => Done(new Tissue
        {
            name = "Chitin", type = TissueType.Chitin,
            density = 1300f, hardness = 5f, toughness = 6f, surfaceAreaMultiplier = 1f,
            absorption = new List<NutrientRate>(),
            neutralization = 0f,
            chemicalResistance = new ChemicalResistance { acid = 0.6f, alkali = 0.6f, poison = 0.7f, salt = 0.7f, oxidizer = 0.6f },
            elasticity = 0.04f, tensileStrength = 30f, grip = 0.3f,
            sensory = new List<SenseStrength>(),
            lifespanDays = 1500f, regenerationRate = 0.005f, thermalConductivity = 0.3f,
        });
        /// <summary>Outer layer: grip for crawling, protection, touch.</summary>
        public static Tissue Skin() => Done(new Tissue
        {
            name = "Skin", type = TissueType.Skin,
            density = 1100f, hardness = 2f, toughness = 5f, surfaceAreaMultiplier = 1.2f,
            absorption = new List<NutrientRate> { new NutrientRate(Nutrient.Water, 0.05f), new NutrientRate(Nutrient.Iron, 0.025f) },
            neutralization = 0.1f,
            chemicalResistance = new ChemicalResistance { acid = 0.5f, alkali = 0.5f, poison = 0.5f, salt = 0.5f, oxidizer = 0.5f },
            elasticity = 0.5f, tensileStrength = 15f, grip = 0.6f,
            sensory = new List<SenseStrength>
            {
                new SenseStrength(Sense.Touch, 0.7f), new SenseStrength(Sense.Temperature, 0.4f), new SenseStrength(Sense.Light, 0.2f),
            },
            lifespanDays = 800f, regenerationRate = 0.04f, thermalConductivity = 0.3f,
        });
    }
}
