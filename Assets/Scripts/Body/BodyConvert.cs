using System.Collections.Generic;
using Evolution.Creatures;
using Evolution.Organism;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.Body
{
    /// <summary>
    /// Converts the older creature body model to a section graph and back (roadmap step 141): a creature's body becomes a
    /// run of tube sections (split at its joints), plus limb parts and organs. (The tree model and its
    /// conversion went with the tree engine in Phase 19.)
    /// </summary>
    public static class BodyConvert
    {
        public const string Trunk = "trunk", Branch = "branch", Twig = "twig", Root = "root", Leaves = "leaves",
                            Segment = "body", Limb = "limb", Point = "point";

        public static BodyGraph DefaultCreature() => FromCreature(LegacyCreature.Default());

        static float ClosestT(Section s, Vector3 p)
        {
            var d = s.b - s.a;
            float L2 = d.sqrMagnitude;
            return L2 < 1e-12f ? 0f : Mathf.Clamp01(Vector3.Dot(p - s.a, d) / L2);
        }

        // ================= Creatures =================

        /// <summary>Body tube sections per metre of body (at least two per segment).</summary>
        public const int SlicesPerBody = 24;

        public static BodyGraph FromCreature(LegacyCreature f) =>
            FromCreature(f.plan, f.gut, f.muscle, f.skin, f.bone, f.cartilage, f.fat, f.chitin);

        public static BodyGraph FromCreature(CreaturePlan p, Tissue gut, Tissue muscle, Tissue skin, Tissue bone, Tissue cartilage, Tissue fat, Tissue chitin,
                                             LegacyBody built = null)
        {
            built ??= LegacyBody.Build(p, gut, muscle, skin, bone, cartilage, fat, chitin);
            var g = new BodyGraph();
            var kinds = p.Layers();
            var tissue = new int[CreaturePlan.KindCount];
            for (int k = 0; k < tissue.Length; k++) tissue[k] = -1;
            var byKind = new Tissue[CreaturePlan.KindCount];
            byKind[(int)LayerKind.Gut] = gut; byKind[(int)LayerKind.Muscle] = muscle; byKind[(int)LayerKind.Skin] = skin;
            byKind[(int)LayerKind.Bone] = bone; byKind[(int)LayerKind.Cartilage] = cartilage; byKind[(int)LayerKind.Fat] = fat; byKind[(int)LayerKind.Chitin] = chitin;
            foreach (var k in kinds) tissue[(int)k] = g.AddTissue(byKind[(int)k]);

            float R = p.radius, L = p.length;
            var jz = p.JointZ();
            var sorted = new List<JointDef>(p.joints);
            sorted.Sort((x, y) => x.position.CompareTo(y.position));
            var outer = new float[CreaturePlan.KindCount];
            float RadiusAt(float z) => Mathf.Max(BodyGraph.MinRadius * 2f, R * p.Profile(Mathf.Clamp01(z / L)) * p.RadiusScale(z, jz));

            // The body: each segment cut into slices (frustums), the first slice of each segment carrying the joint.
            var segStart = new List<int>();
            var bounds = new List<float> { 0f }; bounds.AddRange(jz); bounds.Add(L);
            int prev = -1;
            for (int seg = 0; seg + 1 < bounds.Count; seg++)
            {
                float z0 = bounds[seg], z1 = bounds[seg + 1];
                int n = Mathf.Max(2, Mathf.RoundToInt(SlicesPerBody * (z1 - z0) / L));
                for (int i = 0; i < n; i++)
                {
                    float za = Mathf.Lerp(z0, z1, (float)i / n), zb = Mathf.Lerp(z0, z1, (float)(i + 1) / n);
                    var s = new Section
                    {
                        parent = prev, attach = 1f, shape = SectionShape.Tube,
                        a = new Vector3(0f, R, za), b = new Vector3(0f, R, zb), r0 = RadiusAt(za), r1 = RadiusAt(zb),
                        label = Segment,
                    };
                    p.Bounds(0.5f * (za + zb), jz, outer);
                    float inner = 0f;
                    foreach (var k in kinds)
                    {
                        float o = outer[(int)k];
                        if (o <= inner + 1e-5f) continue;
                        s.layers.Add(new SectionLayer { tissue = tissue[(int)k], outer = o });
                        inner = o;
                    }
                    s.layers[s.layers.Count - 1].outer = 1f;
                    if (i == 0 && seg > 0)
                    {
                        var j = sorted[seg - 1];
                        // The creature spreads the bend over bendLength body radii; here it is in section radii.
                        s.joint = new SectionJoint { kind = JointKind.Hinge, maxBend = j.maxBend, bendLength = j.bendLength * R / s.r0, axis = Vector3.up };
                    }
                    if (i == 0) segStart.Add(g.sections.Count);
                    prev = g.Add(s);
                }
            }
            int head = g.sections.Count - 1;
            int SliceAt(float z)
            {
                for (int i = 0; i <= head; i++) if (z <= g.sections[i].b.z + 1e-6f) return i;
                return head;
            }

            // Limbs: frustums of the limb layers; a hinge or ball joint at each part's base.
            var limbIndex = new int[built.limbParts.Length];
            int segCount = jz.Count + 1;
            var f = new float[CreaturePlan.KindCount];
            for (int i = 0; i < built.limbParts.Length; i++)
            {
                var lp = built.limbParts[i];
                var d = p.limbs[lp.limb];
                int parent = lp.parent < segCount ? SliceAt(lp.pivot.z) : limbIndex[lp.parent - segCount];
                LimbFractions(p, jz, tissue, lp.pivot.z, outer, f);
                var s = new Section
                {
                    parent = parent, attach = lp.parent < segCount ? ClosestT(g.sections[parent], lp.pivot) : 1f, shape = SectionShape.Tube,
                    a = lp.pivot, b = lp.TipPoint, r0 = lp.radiusBase, r1 = lp.radiusTip, label = Limb,
                    joint = new SectionJoint { kind = lp.parent < segCount ? JointKind.Ball : JointKind.Hinge, maxBend = d.maxBend, bendLength = 1.6f },
                };
                float inner = 0f;
                foreach (var k in LimbKinds)
                {
                    if (tissue[(int)k] < 0) continue;
                    float o = f[(int)k];
                    if (o <= inner + 1e-5f) continue;
                    s.layers.Add(new SectionLayer { tissue = tissue[(int)k], outer = o });
                    inner = o;
                }
                s.layers[s.layers.Count - 1].outer = 1f;
                limbIndex[i] = g.Add(s);
            }


            // Phase 20 (step 191): no organs. The head's outer tissue takes things in where the mouth was, and sees if it had eyes.
            if (p.mouthOpening > 0f) BodyGenome.ConvertOldFeature(g, OldFeature.Mouth, head);
            if (p.eyeSize > 0f) BodyGenome.ConvertOldFeature(g, OldFeature.Eyes, head);
            // A moving body stands on the ground: legs that hang below it in the rest pose are lifted out (Phase 19: a body is rooted only
            // when its soil-taking tissue is in the ground, and an old creature never was).
            float low = 0f;
            foreach (var s in g.sections) low = Mathf.Min(low, Mathf.Min(s.a.y, s.b.y));
            if (low < 0f) foreach (var s in g.sections) { s.a.y -= low; s.b.y -= low; }
            return g;
        }

        static readonly LayerKind[] LimbKinds = { LayerKind.Bone, LayerKind.Cartilage, LayerKind.Muscle, LayerKind.Fat, LayerKind.Chitin, LayerKind.Skin };

        /// <summary>Limb layer fractions, as <see cref="LegacyBody"/> builds them.</summary>
        static void LimbFractions(CreaturePlan p, List<float> jz, int[] tissue, float za, float[] outer, float[] f)
        {
            p.Bounds(za, jz, outer);
            float arm = p.SegmentValue(za, jz, s => s.armour);
            f[(int)LayerKind.Gut] = 0f;
            f[(int)LayerKind.Bone] = tissue[(int)LayerKind.Bone] >= 0 ? Mathf.Min(0.4f, p.boneThickness * 2.5f * arm) : 0f;
            f[(int)LayerKind.Cartilage] = f[(int)LayerKind.Bone] + (tissue[(int)LayerKind.Cartilage] >= 0 ? Mathf.Min(0.3f, p.cartilageThickness * 2.5f * arm) : 0f);
            f[(int)LayerKind.Muscle] = Mathf.Max(f[(int)LayerKind.Cartilage] + 0.1f, outer[(int)LayerKind.Muscle]);
            f[(int)LayerKind.Fat] = f[(int)LayerKind.Muscle] + 0.5f * (outer[(int)LayerKind.Fat] - outer[(int)LayerKind.Muscle]);
            f[(int)LayerKind.Chitin] = f[(int)LayerKind.Fat] + (outer[(int)LayerKind.Chitin] - outer[(int)LayerKind.Fat]);
            float total = f[(int)LayerKind.Chitin] + (1f - outer[(int)LayerKind.Chitin]);
            for (int k = 0; k < 6; k++) f[k] /= total;
            f[(int)LayerKind.Skin] = 1f;
        }

        /// <summary>
        /// Fits a creature's genes to a graph: the run of sections from the root is the body (its joints become body
        /// joints), layer fractions come from its middle section, tissues by type (the pulling tissue is the muscle, the
        /// outermost is the skin), mouth and organs from features, and each chain of limb-like branches a limb. Lossy.
        /// </summary>
        /// <summary>The moving founder's intake and sight surfaces, and the mouth opening and eye size they stand for (the old default
        /// creature's), so the founder sees and eats as it did with organs (Phase 20).</summary>
        static float _refIntake = -1f, _refSight;
        /// <summary>The moving founder's seeing surface (m² × light sense): the yardstick for sight.</summary>
        public static float FounderSight => RefSight;
        const float MouthRef = 0.6f, EyeRef = 0.12f;
        static float RefSight { get { Refs(); return _refSight; } }
        static void Refs()
        {
            if (_refIntake > 0f) return;
            var m = BodyMeasure.Measure(Founders.Mover());
            _refIntake = Mathf.Max(1e-6f, m.intakeArea); _refSight = Mathf.Max(1e-6f, m.sightArea);
        }

    }
}
