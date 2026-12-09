using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// What the ground looks like (roadmap steps 119 and 121): the colour its properties give (Phase 20), grey where it is
    /// poisoned or salty, and white under snow when today is below freezing. (Phase 21: there is no grass painted on it; green
    /// comes only from the bodies that are there.) The same colours are what a creature's skin
    /// is compared with for camouflage (step 122), so the simulation uses them too: nothing here uses random numbers.
    /// </summary>
    public static class GroundLook
    {
        public static readonly Color Loam = new Color(0.42f, 0.33f, 0.24f);
        public static readonly Color Salt = new Color(0.66f, 0.64f, 0.60f);
        public static readonly Color SnowWhite = new Color(0.92f, 0.94f, 0.98f);
        public static readonly Color Ice = new Color(0.80f, 0.88f, 0.95f);
        public static readonly Color RiverBed = new Color(0.36f, 0.33f, 0.26f);

        /// <summary>The bare soil's colour per cell: the colour its surface material's properties give, or its bedrock's.</summary>
        public static Color[] SoilColours(SimWorld w)
        {
            var cols = new Color[w.CellCount];
            var m = w.map;
            for (int c = 0; c < cols.Length; c++)
            {
                if (m == null) { cols[c] = Loam; continue; }
                var s = m.Surface(c);
                Color col;
                col = s != null ? s.color : m.Bedrock(c).color;
                col.a = 1f;
                cols[c] = col;
            }
            return cols;
        }

        /// <summary>0 = as dry as the driest ground in the settings, 1 = as wet as the wettest.</summary>
        public static float Wetness(SimWorld w, SimSettings s, int c) => Mathf.InverseLerp(s.waterRange.x, s.waterRange.y, w.water[c]);

        /// <summary>How much snow lies here today, 0..1 (from today's temperature: none above 1 C, most by -4 C, all by -10 C).</summary>
        public static float Snow(SimWorld w, SimSettings s, int c, float day)
        {
            if (w.openWater[c]) return 0f;
            float t = w.Temperature(c, day);
            float snow = Mathf.Clamp01((1f - t) / 5f);
            // Dry ground gets a thinner cover, but in a hard frost (below -4 C) everything is white.
            return snow * Mathf.Lerp(Mathf.Lerp(0.7f, 1f, Wetness(w, s, c)), 1f, Mathf.Clamp01((-4f - t) / 6f));
        }

        /// <summary>
        /// The ground's colour today, without snow (returned separately, so the renderer can lay it on in patches).
        /// Water cells give the river or pond bed (the water itself is drawn on top).
        /// </summary>
        public static Color Natural(SimWorld w, SimSettings s, Color soil, int c, float day, out float snow)
        {
            snow = 0f;
            if (w.openWater[c]) return Color.Lerp(soil, RiverBed, 0.6f);
            if (w.blocked[c]) { snow = 1f; return Ice; }
            Color col = soil;
            col = Color.Lerp(col, Salt, w.toxicity[c] * 0.6f);
            col *= Mathf.Lerp(0.82f, 1.12f, Mathf.InverseLerp(0.6f, 1.4f, w.lightFactor[c]));   // hill shading
            col.a = 1f;
            snow = Snow(w, s, c, day);
            return col;
        }

        /// <summary>The colour an animal standing here is seen against: the ground with its snow.</summary>
        public static Color Tone(SimWorld w, SimSettings s, Color soil, int c, float day)
        {
            if (w.openWater[c]) return new Color(0.20f, 0.33f, 0.45f);
            var col = Natural(w, s, soil, c, day, out float snow);
            return Color.Lerp(col, SnowWhite, snow);
        }

        /// <summary>
        /// How well a skin colour matches the ground behind it: 1 = the same colour, 0 = clearly different
        /// (a distance of 0.55 or more in RGB, e.g. dark brown on snow).
        /// </summary>
        public static float Match(Color skin, Color ground)
        {
            float dr = skin.r - ground.r, dg = skin.g - ground.g, db = skin.b - ground.b;
            return Mathf.Clamp01(1f - Mathf.Sqrt(dr * dr + dg * dg + db * db) / 0.55f);
        }
    }
}
