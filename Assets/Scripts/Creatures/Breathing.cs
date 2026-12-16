using Evolution.Organism;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// How a body breathes (roadmap step 171). Oxygen is taken in through tissue that absorbs it. Lungs and gills are both just
    /// that: the tissue's oxygen absorption says how well, and its water breathing (0..1) says whether it takes it from air or
    /// from water. With no such tissue a body still breathes air a little through its skin, enough for its upkeep on land.
    /// The oxygen store holds a short breath, longer for bigger bodies: an air-breather can stay under water that long, and a
    /// water-breather lasts that long on land. A body whose store runs dry loses health fast and dies of suffocation.
    /// </summary>
    public static class Breathing
    {
        /// <summary>A body breathing open air through plain skin takes in this many times its need.</summary>
        public const float SkinAir = 2f;
        /// <summary>A day's worth of health lost per this many days of unmet oxygen.</summary>
        public const float SuffocationDays = 0.05f;

        /// <summary>The body's best oxygen-absorbing tissue: how well it absorbs (0..1 of the most it could) and how much from water.</summary>
        public static void Uptake(Body.BodyGraph g, Tissue outer, out float efficiency, out float fromWater)
        {
            float best = 0f, water = 0f;
            float rf = Tissue.ReferenceAbsorption(Nutrient.Oxygen);
            foreach (var t in g.tissues)
            {
                if (t == null) continue;
                float r = t.GetAbsorption(Nutrient.Oxygen);
                float e = r / (r + rf);
                if (e > best) { best = e; water = Mathf.Clamp01(t.waterBreathing); }
            }
            // Plain skin: no uptake trait, air only (unless the skin itself breathes water).
            if (best <= 0f && outer != null) water = Mathf.Clamp01(outer.waterBreathing);
            efficiency = best;
            fromWater = water;
        }

        /// <summary>
        /// How much oxygen it can take in from air and from water at full strength, as multiples of its need: plain skin
        /// gives <see cref="SkinAir"/> in open air; an absorbing tissue gives up to three times that from the medium it suits.
        /// </summary>
        public static void Capacity(Body.BodyGraph g, Tissue outer, out float air, out float water)
        {
            Uptake(g, outer, out float e, out float w);
            air = SkinAir * (1f + 2f * e) * (1f - w);
            water = SkinAir * (0.1f + 2.9f * e) * w * 3f;   // water holds ~1/3 the oxygen of air: gills must work harder
        }

        /// <summary>Days of oxygen the store holds: a few minutes for something small, an hour or so for something large.</summary>
        public static float HoldDays(float massKg) => 0.004f * Mathf.Pow(Mathf.Max(1e-12f, massKg), 0.25f) * 3f;

        /// <summary>Is the body under the water (rather than at its surface, wading, or on land)?</summary>
        public static bool Submerged(Creature c, SimWorld w)
        {
            int cell = w.CellOf(c.pos);
            if (cell < 0 || !w.openWater[cell] || w.wadeable[cell]) return false;
            var card = c.form.CardFor(c.Wounded);   // (229c)
            if (c.moveMode == MoveMode.Flying) return false;
            if (card == null) return false;   // (without a card nothing gets into deep water)
            if (card.buoyancy == "floats" && c.moveMode != MoveMode.Swimming) return false;
            return c.moveMode == MoveMode.Swimming ? card.swimSurface <= 0f || card.swimSubmerged > card.swimSurface : card.buoyancy != "floats";
        }

        /// <summary>Oxygen taken in per day, as a multiple of its need, where it is now.</summary>
        public static float Supply(Creature c, SimWorld w)
        {
            var f = c.form;
            if (float.IsNaN(c.caveY) && Submerged(c, w))
            {
                int cell = w.CellOf(c.pos);
                return f.breatheWater * w.WaterOxygen(cell, w.WaterDepth(cell) * 0.5f);
            }
            float air = w.AirOxygen(new Vector3(c.pos.x, (float.IsNaN(c.caveY) ? w.GroundHeight(c.pos) : c.caveY) + 0.3f, c.pos.y));
            return f.breatheAir * air;
        }

        /// <summary>What it could breathe at a place, as a multiple of its need (0..: 1 means just enough).</summary>
        public static float SupplyAt(Creature c, SimWorld w, Vector2 p)
        {
            int cell = w.CellOf(p);
            if (cell < 0) return 0f;
            var f = c.form;
            bool deep = w.openWater[cell] && !w.wadeable[cell];
            bool under = deep && (c.form.ability == null || c.form.ability.buoyancy != "floats");
            float fromAir = f.breatheAir * w.AirOxygen(new Vector3(p.x, w.GroundHeight(p) + 0.3f, p.y));
            if (!deep) return fromAir;
            float fromWater = f.breatheWater * w.WaterOxygen(cell, w.WaterDepth(cell) * 0.5f);
            return under ? fromWater : Mathf.Max(fromAir, fromWater);
        }
    }
}
