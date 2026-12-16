using Evolution.Body;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// Phase 33 (steps 218-220): the numbers the simulation reads about a body, every one measured from its own section graph
    /// and tissues (<see cref="Measure"/>). There is no other body model: the old worm model is only read from old saves and
    /// seed strings, and turned once into a graph (Legacy/).
    /// </summary>
    public class CreatureBody
    {
        public const float MoveCostPerKgMetre = 0.004f;
        /// <summary>
        /// Factors from the body model's raw measurements to the simulation's numbers. They were fitted once against the old
        /// default creature (before Phase 33, when every body was also built as a worm) and are kept so the balance stays as it was.
        /// </summary>
        public const float KMass = 1.02022433f, KCost = 1.01863253f, KUpkeep = 1.03620493f, KHeat = 0.975556f;
        /// <summary>The old default creature's raw warmth and mass: the yardsticks for body warmth and the size of a brain.</summary>
        public const float DefaultWarmthRaw = 0.260111958f, DefaultMass = 99.5238647f;
        /// <summary>Birth size as a share of the adult (the same for every body; there is no gene for it).</summary>
        public const float BirthSize = 0.25f;

        public float mass, cost, energyUpkeep;
        public float lifespanDays, regen;
        /// <summary>W per degree lost through its surface and layers, and how far its own upkeep lifts it above the air (raw).</summary>
        public float heatConductance, warmthRaw;
        /// <summary>kg a day its intake surface above the ground takes in of tissue of hardness 0, for its choices (0: it can't eat); designer
        /// 2026-12-16: its surface × the one intake rate (<see cref="CreaturePopulation.IntakeKg"/>), as its intake tissue in the ground.</summary>
        public float biteRate;
        /// <summary>m² × intake of its intake surface above the ground (designer 2026-12-16).</summary>
        public float intakeArea;
        /// <summary>Hardness of the tissue it takes food in with (its intake tissue): against the hardness of what it eats.</summary>
        public float intakeHardness;
        /// <summary>Share of a food's stored energy its digesting tissue gets out.</summary>
        public float digestEfficiency;
        /// <summary>Sight compared to the old default eyes (0.3..3), and whether it sees at all.</summary>
        public float sight;
        public bool sees;
        public float fieldOfView = 215f;
        /// <summary>Fat as an energy store: starvation hurts 1 / (1 + this) as much.</summary>
        public float fatReserve;
        /// <summary>Share of a push its outer tissue keeps against the ground.</summary>
        public float gripEfficiency;
        public float moveCostPerMetre;
        /// <summary>Its outer tissue (what others see and touch).</summary>
        public Tissue outer;
        /// <summary>How hard its outside is to bite through.</summary>
        public float OuterHardness => outer?.hardness ?? 0f;

        /// <summary>kg a day it can take from tissue of the given hardness: its intake tissue's hardness against it.</summary>
        public float BiteRateAgainst(float tissueHardness) =>
            biteRate * CreaturePopulation.HardnessFactor(intakeHardness, tissueHardness);

        const float EyeRef = 0.12f, DefaultEyeRadius = 0.018f;

        /// <summary>Everything above, from a graph and its measurements. <paramref name="radius"/>: its body radius (m).</summary>
        public static CreatureBody Measure(BodyGraph g, BodyStats m, float radius)
        {
            var b = new CreatureBody
            {
                mass = m.mass * KMass, cost = m.cost * KCost, energyUpkeep = m.energyUpkeep * KUpkeep,
                lifespanDays = m.lifespanDays, regen = m.regen,
            };
            if (m.heatConductance > 0f) { b.heatConductance = m.heatConductance * KHeat; b.warmthRaw = b.energyUpkeep / Mathf.Max(1e-4f, b.heatConductance); }
            b.moveCostPerMetre = b.mass * MoveCostPerKgMetre;
            b.outer = g.sections.Count > 0 ? g.Outer(g.sections[0]) : null;
            float grip = b.outer?.grip ?? 0f;
            b.gripEfficiency = grip / (grip + 0.2f);

            // Eating: a surface that takes things in, with the gut tissue of most volume behind it (or the intake tissue itself).
            Tissue gut = DigestingTissue(g, m), intake = null; float most = 0f;
            for (int t = 0; t < g.tissues.Count && t < m.volume.Length; t++)
                if (g.tissues[t].intake > 0f && m.volume[t] > most) { most = m.volume[t]; intake = g.tissues[t]; }
            // Designer 2026-12-16: a mouth takes in by its surface at the same rate per m² as roots (kg a day of the body it eats).
            b.intakeArea = m.canEat ? m.intakeArea : 0f;
            b.biteRate = b.intakeArea > 0f ? b.intakeArea * Soil.IntakePerArea : 0f;
            b.intakeHardness = (intake ?? gut)?.hardness ?? 0f;
            b.digestEfficiency = gut != null ? CreatureNutrition.CarbEfficiency(gut) : 0f;

            // Sight: its seeing surface against that section fully covered, as an eye that size on a body this thick.
            b.sees = m.sightArea > 0f && m.sightSection >= 0;
            if (b.sees)
            {
                var s = g.sections[m.sightSection];
                BodyMeasure.Shell(s, s.Length, 0f, 1f, out _, out float full);
                float eyeSize = Mathf.Clamp(EyeRef * Mathf.Sqrt(m.sightArea / Mathf.Max(1e-6f, full)), 0f, 0.4f);
                b.sight = Mathf.Min(3f, 0.3f + 0.7f * Mathf.Sqrt(eyeSize * radius / DefaultEyeRadius));
            }
            else { b.sight = 0.3f; b.fieldOfView = 0f; }   // no eyes: it still finds food and water close by, as the old eyeless body did

            // Fat tissue stores energy against starving.
            float fat = 0f, total = 0f;
            for (int t = 0; t < g.tissues.Count && t < m.layers.Length; t++)
            {
                total += m.layers[t].mass;
                if (g.tissues[t].type == TissueType.Fat) fat += m.layers[t].mass;
            }
            b.fatReserve = total > 0f ? 4f * fat / total : 0f;
            return b;
        }

        /// <summary>The tissue that digests: the gut tissue with the most volume, or (with no gut) the intake tissue with the most.</summary>
        public static Tissue DigestingTissue(BodyGraph g, BodyStats m)
        {
            Tissue best = null; float most = 0f;
            for (int t = 0; t < g.tissues.Count && t < m.volume.Length; t++)
                if (g.tissues[t].type == TissueType.Gut && m.volume[t] > most) { most = m.volume[t]; best = g.tissues[t]; }
            if (best == null && m.canEat)
                for (int t = 0; t < g.tissues.Count && t < m.volume.Length; t++)
                    if (g.tissues[t].intake > 0f && m.volume[t] > most) { most = m.volume[t]; best = g.tissues[t]; }
            return best;
        }
    }
}
