using System;
using System.Collections.Generic;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.World
{
    /// <summary>What a ground cell can be made of. There is no soil yet: soil needs dead organisms (humus), so the
    /// first worlds are bare rock, mineral sediments, water and ice.</summary>
    public enum GroundType
    {
        // Bedrock (solid rock)
        Granite, Basalt, Limestone, Sandstone, Shale, Phosphorite,
        // Loose surface deposits
        Sand, Gravel, Clay, VolcanicAsh, SaltFlat, NitrateCrust,
        // Water and ice
        Seawater, FreshWater, Ice
    }

    public enum GroundKind { Bedrock, Sediment, Water, Ice }

    /// <summary>How much of one element a material contains, in grams per kilogram of material.</summary>
    [Serializable]
    public struct NutrientContent
    {
        public Nutrient nutrient;
        [Min(0)] public float gramsPerKg;

        public NutrientContent(Nutrient nutrient, float gramsPerKg) { this.nutrient = nutrient; this.gramsPerKg = gramsPerKg; }
    }

    /// <summary>
    /// One ground material (granite, clay, seawater...). The chemistry is the total amount of each element locked in the
    /// material; only a small part of it is available to roots at any time. Weathering releases it (faster when warm and
    /// wet, and for soft or broken-up material), rain washes it away again (faster for mobile elements and loose,
    /// draining ground; clay holds on to it).
    /// </summary>
    [CreateAssetMenu(menuName = "Evolution/Ground Material", fileName = "NewGround")]
    public class GroundMaterial : ScriptableObject
    {
        [Header("Identity")]
        public GroundType type = GroundType.Granite;
        public GroundKind kind = GroundKind.Bedrock;
        /// <summary>Colour on the world map, from its properties (Phase 20 step 195: <see cref="PropertyColour"/>; never set by hand).</summary>
        public Color color => ColourOf(hardness, content, kind, porosity, retention, density);

        /// <summary>The ground's colour rule: its water content is what it holds (pore space × how well it keeps water; water and ice
        /// are all water).</summary>
        public static Color ColourOf(float hardness, List<NutrientContent> content, GroundKind kind, float porosity, float retention, float density)
        {
            float g = 0f;
            if (content != null) foreach (var c in content) if (c.nutrient != Nutrient.Water) g += c.gramsPerKg;
            float water = kind == GroundKind.Water || kind == GroundKind.Ice ? 1f : Mathf.Clamp01(porosity * retention);
            return PropertyColour.Of(hardness, g, water, density);
        }
        [Tooltip("Name of a cell type made in the World Editor (empty: a built-in type, named after its type).")]
        public string displayName = "";
        /// <summary>The name to show and to match by: the designed name, or the type.</summary>
        public string Name => string.IsNullOrEmpty(displayName) ? type.ToString() : displayName;

        [Header("Physical")]
        [Tooltip("kg/m^3.")]
        [Min(1)] public float density = 2650f;
        [Tooltip("How hard the ground is, in clay = 1 (granite 6.5). Designed cell types may go up to 1000, like diamond against clay.")]
        [Range(0, 1000)] public float hardness = 6f;
        [Tooltip("Fraction of the volume that is pore space, i.e. how much water it can hold.")]
        [Range(0, 1)] public float porosity = 0.02f;
        [Tooltip("How freely water drains through it, 0 (sealed, like clay) .. 1 (gravel).")]
        [Range(0, 1)] public float permeability = 0.05f;

        [Header("Chemistry")]
        [Tooltip("Element content, g per kg of material (typical crustal values).")]
        public List<NutrientContent> content = new List<NutrientContent>();
        [Tooltip("Fraction of the contained elements released per year by weathering at 15 C and 1000 mm of rain.")]
        [Min(0)] public float weatheringRate = 1e-4f;
        [Tooltip("How well it holds on to released nutrients against rain (clay ~0.85, sand ~0.05).")]
        [Range(0, 0.98f)] public float retention = 0.1f;

        public bool IsWater => kind == GroundKind.Water;

        /// <summary>Removes nutrients that no longer exist (magnesium, trace minerals) from assets saved by older versions.</summary>
        void OnValidate() => content.RemoveAll(c => !Nutrients.IsValid(c.nutrient));
        void OnEnable() => content.RemoveAll(c => !Nutrients.IsValid(c.nutrient));

        public float Get(Nutrient n)
        {
            float s = 0f;
            foreach (var c in content) if (c.nutrient == n) s += c.gramsPerKg;
            return s;
        }

        public void Set(Nutrient n, float gramsPerKg)
        {
            content.RemoveAll(c => c.nutrient == n);
            if (gramsPerKg > 0f) content.Add(new NutrientContent(n, gramsPerKg));
        }
    }
}
