using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Oxygen in the world (roadmap step 171): how much the air or water at a place holds, compared to open air (1).
    /// Open air holds the most. The air deep in a cave, where it hardly moves, holds less. Water
    /// holds far less: stirred, well-lit, cool water near the surface the most, still, deep or warm water less. What
    /// light-catching tissue releases and every body uses is kept as a running tally (the air over the land mixes so fast
    /// that a forest doesn't change it locally).
    /// </summary>
    public partial class SimWorld
    {
        /// <summary>kg of oxygen used to burn one unit of energy (about a kilogram of sugar), and released per unit made by light.</summary>
        public const float OxygenPerEnergy = 1f;
        /// <summary>Oxygen in the stillest, darkest cave air.</summary>
        public const float DeepCaveOxygen = 0.7f;

        /// <summary>kg of oxygen released by light-catching tissue and used by all bodies since the world began.</summary>
        public double oxygenReleased, oxygenUsed;

        /// <summary>Oxygen in the air at a point (1 = open air): less deep in caves, where the air barely moves.</summary>
        public float AirOxygen(Vector3 p)
        {
            float gas = AirGas(CellOf(new Vector2(p.x, p.z)));
            if (!InCave(p)) return gas;
            float open = CaveLight(p);   // near a mouth the air still mixes with the open air
            return gas * Mathf.Lerp(DeepCaveOxygen, 1f, Mathf.Sqrt(Mathf.Clamp01(open)));
        }

        /// <summary>Oxygen in the open air over a cell: the biome's oxygen times the cell's (designer tools; 1 normally).</summary>
        public float AirGas(int cell) => map == null ? 1f : map.settings.oxygen * (cell >= 0 ? map.airOxygen[cell] : 1f);

        /// <summary>
        /// How much more (or less) light-catching tissue makes for the carbon dioxide over a cell (designer tools): 1 in
        /// ordinary air, about 1.3 at twice as much, 0.75 at half, 0 with none.
        /// </summary>
        public float CarbonFactor(int cell)
        {
            if (map == null || cell < 0) return 1f;
            float co2 = map.settings.carbonDioxide * map.airCO2[cell];
            if (co2 == 1f) return 1f;
            return 1.5f * co2 / (co2 + 0.5f);
        }

        /// <summary>
        /// Oxygen dissolved in the water of a cell at a depth, compared to open air: at most about a third, and only in
        /// stirred, lit, cool water near the surface. Still water has less, deep water less again, warm water holds less.
        /// </summary>
        public float WaterOxygen(int cell, float depth)
        {
            if (cell < 0 || !openWater[cell]) return 0f;
            float stir = 0.5f + 0.5f * Mathf.Clamp01(Current(cell).magnitude / 100f);
            float deep = Mathf.Exp(-Mathf.Max(0f, depth) / 30f);
            float lit = 0.15f * WaterLight(depth);                                   // water plants and plankton release some
            float warm = Mathf.Clamp(1.25f - 0.0125f * temperature[cell], 0.75f, 1.25f);
            return Mathf.Clamp01(0.3f * (stir * deep + lit) * warm * (map != null ? map.settings.oxygen : 1f));
        }
    }
}
