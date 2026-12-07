using System;

namespace Evolution.Organism
{
    /// <summary>
    /// The 11 nutrients every tissue is built from and uses.
    /// <list type="bullet">
    /// <item><b>Sunlight</b>: energy. Plants absorb it; creatures get it as the stored sunlight (sugar) in what they eat.</item>
    /// <item><b>Water</b>: from water cells, damp ground and food.</item>
    /// <item><b>Protein</b>: only exists inside creatures. Only strong muscle needs it, and the only way to get it is
    /// to eat other creatures (2026-12-07; it can no longer be made from nitrogen). Every other tissue uses nitrogen.</item>
    /// <item><b>Nitrogen, Phosphorus, Potassium, Calcium, Iron, Sodium, Sulfur</b>: found in the ground (rock, sediment,
    /// water) and inside tissues.</item>
    /// <item><b>Oxygen</b> (roadmap step 171): in the air and, far less, in water. Every tissue uses it in proportion to its upkeep;
    /// light-catching tissue releases it. Bodies breathe it in through tissue that absorbs it (lungs and gills are both that).</item>
    /// </list>
    /// The numbers are fixed because assets store them; removed nutrients left gaps.
    /// </summary>
    public enum Nutrient
    {
        Water = 0,
        Protein = 2,
        Calcium = 4,
        Nitrogen = 5,
        Phosphorus = 6,
        Potassium = 7,
        Sunlight = 10,
        Iron = 13,
        Sulfur = 15,
        Sodium = 16,
        /// <summary>Phase 17 (step 171). Not 12, which older saves used for the old oxygen (it still turns into iron).</summary>
        Oxygen = 17,
    }

    public static class Nutrients
    {
        /// <summary>All 11 nutrients, in display order.</summary>
        public static readonly Nutrient[] All =
        {
            Nutrient.Sunlight, Nutrient.Water, Nutrient.Protein, Nutrient.Nitrogen, Nutrient.Phosphorus,
            Nutrient.Potassium, Nutrient.Calcium, Nutrient.Iron, Nutrient.Sodium, Nutrient.Sulfur, Nutrient.Oxygen
        };

        public const int Count = 11;

        static readonly int[] IndexOf = BuildIndex();

        static int[] BuildIndex()
        {
            var idx = new int[18];
            for (int i = 0; i < idx.Length; i++) idx[i] = -1;
            for (int i = 0; i < All.Length; i++) idx[(int)All[i]] = i;
            return idx;
        }

        /// <summary>Position 0..9 of a nutrient in <see cref="All"/> (for compact arrays), or -1 for an old, removed value.</summary>
        public static int Index(Nutrient n)
        {
            int v = (int)n;
            return v >= 0 && v < IndexOf.Length ? IndexOf[v] : -1;
        }

        public static bool IsValid(Nutrient n) => Index(n) >= 0;

        /// <summary>The ones found in the ground and in tissues (not sunlight, water or protein).</summary>
        public static readonly Nutrient[] Ground =
        {
            Nutrient.Nitrogen, Nutrient.Phosphorus, Nutrient.Potassium, Nutrient.Calcium, Nutrient.Iron, Nutrient.Sodium, Nutrient.Sulfur
        };

        /// <summary>
        /// What an old saved absorption value becomes, and how to scale its rate so the trait costs the same:
        /// sugar/fat -> sunlight (food energy), trace minerals/magnesium -> calcium, CO2 -> nitrogen (leaves take nitrogen
        /// from the air and rain), oxygen -> iron (the iron in blood carries oxygen), vitamins -> dropped. Valid values stay.
        /// </summary>
        public static (Nutrient? to, float rateScale) Migrate(int oldValue) => oldValue switch
        {
            1 or 3 => (Nutrient.Sunlight, 1f),   // Sugar, Fat
            9 or 14 => (Nutrient.Calcium, 1f),   // Minerals, Magnesium
            11 => (Nutrient.Nitrogen, 1f),       // CarbonDioxide
            12 => (Nutrient.Iron, 0.5f),         // Oxygen (reference rate 0.1 -> 0.05)
            8 => (null, 0f),                     // Vitamins
            _ => IsValid((Nutrient)oldValue) ? ((Nutrient)oldValue, 1f) : ((Nutrient?)null, 0f),
        };
    }
}
