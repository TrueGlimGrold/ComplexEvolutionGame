using System.Collections.Generic;
using Evolution.Creatures;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Body
{
    /// <summary>
    /// The built-in founders (roadmap step 187): small bodies of 1 to 3 sections that every world starts from. They are
    /// starting points, not imitations of anything: one stays where it is and lives on light and soil, the other moves and
    /// eats. Everything else evolves from them (or from bodies the designer saves and brings in).
    /// </summary>
    public static class Founders
    {
        /// <summary>Settings of the rooted founder (tests and tuning change them; the defaults are the founder).</summary>
        public static float RootedRadius = 0.9f, RootedCentre = 0.55f, RootedFill = 0.004f, RootedSurface = 2.5f;
        /// <summary>Designer 2026-12-15: the rooted founder's solid core (how far out it reaches, of the radius) and how well it insulates.</summary>
        public static float RootedCoreOuter = 0.14f, RootedCoreInsulation = 1f;
        /// <summary>The moving founder's size next to the old default creature it takes its shape from (lengths; mass goes with the cube).
        /// 0.46 makes it about 8 kg, the rooted founder's size, instead of the old creature's 81 kg.</summary>
        public static float MoverScale = 0.46f;
        /// <summary>Phase 20: how strongly the founders' tissues take things in (the rooted one's in the ground, the mover's front).</summary>
        public static float RootedIntake = 0.5f, MoverIntake = 0.5f;

        /// <summary>
        /// One section: a porous ball of a single tissue, its lower part in the ground. Above the ground the tissue catches
        /// light; below it, it takes water and minerals. Born rooted (its soil tissue is in the ground), and with no joints it
        /// can't move.
        /// </summary>
        public static BodyGraph Rooted()
        {
            var t = TissueDefaults.Leaves();
            t.name = "Founder tissue";
            // It takes from the soil what the old default root tissue took (water and the four soil minerals it had genes for).
            foreach (var r in TissueDefaults.Roots().absorption)
            {
                bool found = false;
                for (int i = 0; i < t.absorption.Count; i++)
                    if (t.absorption[i].nutrient == r.nutrient) { t.absorption[i] = new NutrientRate(r.nutrient, Mathf.Max(t.absorption[i].rate, r.rate)); found = true; }
                if (!found) t.absorption.Add(new NutrientRate(r.nutrient, r.rate));
            }
            t.lifespanDays = TissueDefaults.Roots().lifespanDays;   // it lives as long as the root tissue it takes its soil uptake from
            t.intake = RootedIntake;   // Phase 20: in the ground it takes in water and minerals (a section in the ground doesn't eat)
            t.surfaceAreaMultiplier = RootedSurface;
            t.RecalculateDerived();
            var g = new BodyGraph { name = "Rooted founder" };
            g.tissues.Add(t);
            // Designer 2026-12-15: a solid, insulated core that holds its heat (every body aims for a 37 C core) inside the light-catching sheets.
            var core = t.Clone();
            core.name = "Founder core";
            core.insulation = RootedCoreInsulation;
            core.RecalculateDerived();
            g.tissues.Add(core);
            g.sections.Add(new Section
            {
                parent = -1, shape = SectionShape.Blob, a = new Vector3(0f, RootedCentre - 0.01f, 0f), b = new Vector3(0f, RootedCentre, 0f),
                r0 = RootedRadius, r1 = RootedRadius, label = "body",
                layers = new List<SectionLayer>
                {
                    new SectionLayer { tissue = 1, outer = RootedCoreOuter, fill = 1f, cover = 1f },
                    new SectionLayer { tissue = 0, outer = 1f, fill = RootedFill, cover = 1f },
                },
            });
            g.features.Add(new BodyFeature { kind = FeatureKind.Offspring, section = 0, size = 3f });
            return g;
        }

        /// <summary>
        /// Two sections joined by one hinge, each with the old default creature's layers (gut inside, muscle, skin), a mouth,
        /// eyes, a nose and a brain on the front one and a heart on the back one. It moves and eats.
        /// </summary>
        /// <summary>Tuning only (designer 2026-12-15): how far the moving founder's body is blended toward the rooted founder's (0: not at all).</summary>
        public static float MoverTowardRooted = 0f;

        /// <summary>The moving founder blended that share of the way toward the rooted founder (tuning; the game uses <see cref="Sim.SimSettings.moverBlend"/>).</summary>
        public static BodyGraph Mover(float share) => share > 0f ? BodyGenome.Blend(MoverBody(), Rooted(), share) ?? MoverBody() : MoverBody();   // (tuned 2026-12-15: the least blend where grazers and plants both last)

        /// <summary>Designer 2026-12-15: the moving founder a world starts with: the original body (blended by <see cref="Sim.SimSettings.moverBlend"/>, 0 in the game), shrunk to <see cref="Sim.SimSettings.moverSize"/> of its length.</summary>
        public static BodyGraph GameMover(Sim.SimSettings s) => Shrunk(Mover(Mathf.Max(s.moverBlend, MoverTowardRooted)), s.moverSize);

        /// <summary>The same body at that share of its length (every section's ends and radii; its mass goes as the cube).</summary>
        public static BodyGraph Shrunk(BodyGraph g, float share)
        {
            if (g == null || share <= 0f || Mathf.Approximately(share, 1f)) return g;
            var x = g.Clone();
            foreach (var s in x.sections) { s.a *= share; s.b *= share; s.r0 *= share; s.r1 *= share; }
            return x;
        }

        public static BodyGraph Mover() => MoverTowardRooted > 0f ? BodyGenome.Blend(MoverBody(), Rooted(), MoverTowardRooted) ?? MoverBody() : MoverBody();

        static BodyGraph MoverBody()
        {
            var old = BodyConvert.DefaultCreature();
            var mid = old.sections[old.sections.Count / 2];
            float len = 0f; foreach (var s in old.sections) len += s.Length;
            float r = mid.r0, half = len * 0.5f, y = r * 1.04f;
            var g = new BodyGraph { name = "Moving founder" };
            foreach (var t in old.tissues) g.tissues.Add(t.Clone());
            List<SectionLayer> Layers() => mid.layers.ConvertAll(l => l.Clone());
            g.sections.Add(new Section
            {
                parent = -1, shape = SectionShape.Tube, a = new Vector3(0f, y, 0f), b = new Vector3(0f, y, half),
                r0 = r * 0.65f, r1 = r, label = "body", layers = Layers(),
            });
            var hinge = old.sections.Find(s => s.joint.IsJoint)?.joint.Clone() ?? new SectionJoint { kind = JointKind.Hinge, maxBend = 60f, axis = Vector3.up };
            g.sections.Add(new Section
            {
                parent = 0, attach = 1f, shape = SectionShape.Tube, a = new Vector3(0f, y, half), b = new Vector3(0f, y, len),
                r0 = r, r1 = r * 0.65f, label = "body", layers = Layers(), joint = hinge,
            });
            // Phase 20: no organs. The front section's outer tissue takes things in (it eats with it) and sees (it is the old skin, with
            // the intake and light sense the old mouth and eyes gave). Its other surfaces are plain skin.
            int skinT = g.sections[1].layers[g.sections[1].layers.Count - 1].tissue;
            var front = g.tissues[skinT].Clone();
            front.name = "Front tissue";
            front.intake = MoverIntake;
            front.SetSense(Sense.Light, 1f);
            front.RecalculateDerived();
            g.tissues.Add(front);
            g.sections[1].layers[g.sections[1].layers.Count - 1].tissue = g.tissues.Count - 1;
            // Small, like the rooted founder: every length scales (eyes and nose are sized in metres; mouth, heart and brain are shares).
            float k = MoverScale;
            foreach (var s in g.sections) { s.a *= k; s.b *= k; s.r0 *= k; s.r1 *= k; }
            g.Reattach();
            return g;
        }

        static CreatureForm _rooted;
        /// <summary>The rooted founder as a form (cached; the yardstick for soil uptake and light).</summary>
        public static CreatureForm RootedForm() => _rooted ??= CreatureForm.FromGraph(Rooted());
        /// <summary>Forget the cached yardstick (after changing the founder's settings).</summary>
        public static void Reset() => _rooted = null;
    }
}
