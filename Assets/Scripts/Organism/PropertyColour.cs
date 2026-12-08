using UnityEngine;

namespace Evolution.Organism
{
    /// <summary>
    /// Phase 20 (step 195): one rule turns properties into colour, for ground cells and tissues alike, so the same properties
    /// always give the same colour and nothing is coloured by hand. The rule (designer, 2026-12-07):
    /// <list type="bullet">
    /// <item><b>hardness</b> sets how dark (harder = darker);</item>
    /// <item><b>nutrient density</b> tints green;</item>
    /// <item><b>water content</b> tints blue;</item>
    /// <item><b>density</b> tints red.</item>
    /// </list>
    /// Each tint lifts its own channel from a grey base; the brightest channel is then scaled to the brightness hardness allows.
    /// </summary>
    public static class PropertyColour
    {
        /// <summary>The legend, in plain words (shown in the editors).</summary>
        public const string Legend =
            "Colour comes from properties: harder is darker; more nutrients is greener; more water is bluer; denser is redder.";

        /// <param name="hardness">In clay = 1 (granite 6.5; designed ground up to 1000). Tissues use the same scale.</param>
        /// <param name="nutrientGPerKg">Grams of nutrients (not water) per kg.</param>
        /// <param name="waterShare">0..1: how much of it is water.</param>
        /// <param name="density">kg/m³.</param>
        public static Color Of(float hardness, float nutrientGPerKg, float waterShare, float density)
        {
            float h = Mathf.Max(0f, hardness);
            float bright = Mathf.Lerp(1f, 0.15f, h / (h + 3f));
            float red = Mathf.Clamp01((density - 900f) / 2100f);
            float n = Mathf.Max(0f, nutrientGPerKg);
            float green = n / (n + 100f);
            float blue = Mathf.Clamp01(waterShare);
            float r = 0.3f + 0.7f * red, g = 0.3f + 0.7f * green, b = 0.3f + 0.7f * blue;
            float top = Mathf.Max(r, Mathf.Max(g, b));
            return new Color(r / top * bright, g / top * bright, b / top * bright, 1f);
        }

        /// <summary>A tissue's colour: its hardness, the nutrients and water it is made of, and its density.</summary>
        public static Color OfTissue(Tissue t)
        {
            if (t == null) return Color.grey;
            float nutrients = 0f;
            foreach (var c in t.composition) if (c.nutrient != Nutrient.Water && c.nutrient != Nutrient.Sunlight) nutrients += c.rate;
            return Of(t.hardness, nutrients * 1000f, t.GetComposition(Nutrient.Water), t.density);
        }
    }
}
