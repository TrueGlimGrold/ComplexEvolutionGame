using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// Designer 2026-12-16: one intake step. Soil and food are both diet: every tissue that takes things in (the <c>intake</c> trait)
    /// takes in by its surface, at one rate per m², against how hard what it touches is. In the ground it touches the ground (its
    /// minerals and water, by what the cells hold); above it, whatever the brain drove it against (a body, a carcass, the lower
    /// rungs' life, film). There is no root and no mouth: only intake tissue and what it touches.
    /// </summary>
    public partial class CreaturePopulation
    {
        /// <summary>How well intake tissue of one hardness takes in something of another (the same for ground and food).</summary>
        public static float HardnessFactor(float intakeHardness, float touchedHardness) =>
            Mathf.Clamp(intakeHardness / (touchedHardness + 1f), 0.1f, 2f);

        /// <summary>The hardness ground has where its blocks don't say (soil without block substances): middling.</summary>
        public const float UsualGroundHardness = 0.5f;

        /// <summary>
        /// Kg a day body <paramref name="c"/>'s intake tissue takes in: its surface in the ground (<paramref name="inGround"/>) or above it,
        /// × the one rate per m², × how its hardness compares with <paramref name="touchedHardness"/>, × <paramref name="scale"/>
        /// (how grown and how fit it is, how hard it is trying), × <paramref name="days"/>. What it touches then gives what it holds.
        /// </summary>
        public static float IntakeKg(Creature c, bool inGround, float touchedHardness, float scale, float days)
        {
            var f = c.form;
            float surface = inGround ? f.soilUptake : f.body.intakeArea;
            if (surface <= 0f || days <= 0f) return 0f;
            return surface * Soil.IntakePerArea * HardnessFactor(f.body.intakeHardness, touchedHardness) * scale * days;
        }

        /// <summary>How hard the ground is at a point (the cells' block substances, else <see cref="UsualGroundHardness"/>).</summary>
        float GroundHardnessAt(Vector2 p)
        {
            var hard = _sim.world.map?.groundHardness;
            int cell = _sim.world.CellOf(p);
            return hard != null && cell >= 0 && cell < hard.Length ? hard[cell] : UsualGroundHardness;
        }
    }
}
