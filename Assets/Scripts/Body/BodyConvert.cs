using System.Collections.Generic;
using Evolution.Creatures;
using Evolution.Organism;
using Evolution.Sim;
using Evolution.Tree;
using UnityEngine;

namespace Evolution.Body
{
    /// <summary>
    /// Converts the two older body models to section graphs and back (roadmap step 141):
    /// <list type="bullet">
    /// <item>a tree's skeleton becomes one tube section per trunk/branch/twig/root segment and one blob per leaf clump;</item>
    /// <item>a creature's body becomes a run of tube sections (split at its joints), plus limb parts, claws, weapons and organs.</item>
    /// </list>
    /// Going back (<see cref="ToTree"/>, <see cref="ToCreature"/>) fits the older model's genes to a graph, so any evolved body
    /// can still run in the tree or creature engine its abilities call for.
    /// </summary>
    public static class BodyConvert
    {
        public const string Trunk = "trunk", Branch = "branch", Twig = "twig", Root = "root", Leaves = "leaves",
                            Segment = "body", Limb = "limb", Claw = "claw", Weapon = "weapon";

        public static BodyGraph DefaultTree() => FromTree(new TreeSeedGenome(0, null).ToDNA());
        public static BodyGraph DefaultCreature() => FromCreature(CreatureForm.CreateDefault());

        // ================= Trees =================

        /// <summary>A tree's adult body as a section graph. Twigs and their leaves appear at the adolescent stage.</summary>
        public static BodyGraph FromTree(TreeDNA dna)
        {
            var body = StageBody.Build(dna, LifeStage.Adult, 1f, null);
            return FromSkeleton(dna, body.skeleton);
        }

        public static BodyGraph FromSkeleton(TreeDNA dna, TreeSkeleton sk)
        {
            var g = new BodyGraph { anchor = 1f, seed = dna.genome.seed };
            int ri = g.AddTissue(dna.roots), bi = g.AddTissue(dna.bark), li = g.AddTissue(dna.leaves);
            var nodeSection = new Dictionary<int, int>();   // node -> section that ends at it
            var nodeStart = new Dictionary<int, int>();     // chain-start node (no section ends there) -> the section that starts at it
            var done = new bool[sk.chains.Count];
            int left = sk.chains.Count, guard = 0;
            while (left > 0 && guard++ < sk.chains.Count + 2)
            {
                for (int c = 0; c < sk.chains.Count; c++)
                {
                    if (done[c]) continue;
                    var ch = sk.chains[c];
                    int parent = -1; float attachT = 0f;
                    if (ch.attach >= 0)
                    {
                        if (nodeSection.TryGetValue(ch.attach, out parent)) attachT = 1f;
                        else if (nodeStart.TryGetValue(ch.attach, out parent)) attachT = 0f;
                        else continue;   // its parent chain isn't built yet
                    }
                    var first = sk.nodes[ch.nodes[0]];
                    Vector3 prevP; float prevR; int start;
                    if (ch.hasStartRing) { prevP = ch.start; prevR = ch.startRadius; start = 0; }
                    else { prevP = first.position; prevR = first.radius; start = 1; }
                    if (parent >= 0 && ch.hasStartRing) attachT = ClosestT(g.sections[parent], ch.start);
                    int prevSection = parent;
                    for (int i = start; i < ch.nodes.Count; i++)
                    {
                        var n = sk.nodes[ch.nodes[i]];
                        bool root = n.layer == TreeLayer.Roots;
                        var s = new Section
                        {
                            parent = prevSection, attach = prevSection == parent ? attachT : 1f,
                            shape = SectionShape.Tube, a = prevP, b = n.position, r0 = prevR, r1 = n.radius,
                            label = root ? Root : n.depth == 0 ? Trunk : n.depth == 1 ? Branch : Twig,
                            appearsAt = !root && n.depth >= 2 ? 1 : 0,
                        };
                        s.layers.Add(new SectionLayer { tissue = root ? ri : bi });
                        if (s.parent < 0 && g.sections.Count > 0) { s.parent = 0; s.attach = 0f; }   // a second root-level chain hangs from the trunk base
                        int idx = g.Add(s);
                        if (i == start && !ch.hasStartRing) nodeStart[ch.nodes[0]] = idx;
                        nodeSection[ch.nodes[i]] = idx;
                        prevSection = idx; prevP = n.position; prevR = n.radius;
                    }
                    done[c] = true; left--;
                }
            }
            foreach (var l in sk.leaves)
            {
                int parent = nodeSection.TryGetValue(l.node, out int p) ? p : nodeStart.TryGetValue(l.node, out p) ? p : 0;
                var s = new Section
                {
                    parent = parent, attach = 1f, shape = SectionShape.Blob, a = g.sections[parent].b, b = l.center, r0 = l.radius, r1 = l.radius,
                    label = Leaves, appearsAt = g.sections[parent].appearsAt,
                };
                s.layers.Add(new SectionLayer { tissue = li, fill = dna.genome.foliageFill });
                g.Add(s);
            }
            var tg = dna.genome;
            if (tg.thorns > 0f) g.features.Add(new BodyFeature { kind = FeatureKind.Thorns, section = 0, value = tg.thorns, tissue = bi });
            if (tg.leafToxin > 0f) g.features.Add(new BodyFeature { kind = FeatureKind.Toxin, section = 0, value = tg.leafToxin, tissue = li });
            g.features.Add(new BodyFeature { kind = FeatureKind.Offspring, section = 0, size = tg.seedDispersal });
            return g;
        }

        static float ClosestT(Section s, Vector3 p)
        {
            var d = s.b - s.a;
            float L2 = d.sqrMagnitude;
            return L2 < 1e-12f ? 0f : Mathf.Clamp01(Vector3.Dot(p - s.a, d) / L2);
        }

        /// <summary>
        /// Fits a tree's genes to a graph: its tissues (roots = buried outer tissue, bark = standing tube tissue, leaves = the
        /// porous blob tissue) and its shape, as ratios to the default tree's graph. Lossy: the tree engine only knows trunks,
        /// branches, twigs, roots and clumps.
        /// </summary>
        public static TreeDNA ToTree(BodyGraph g)
        {
            var baseDna = new TreeSeedGenome(0, null).ToDNA();
            var reference = DefaultTreeShape;
            var shape = Shape.Of(g);
            var tg = baseDna.genome.Clone();
            tg.seed = g.seed;
            Tissue roots = shape.rootTissue >= 0 ? g.tissues[shape.rootTissue] : baseDna.roots;
            Tissue bark = shape.barkTissue >= 0 ? g.tissues[shape.barkTissue] : baseDna.bark;
            Tissue leaves = shape.leafTissue >= 0 ? g.tissues[shape.leafTissue] : baseDna.leaves;

            float Ratio(float x, float r) => r > 1e-6f ? x / r : 1f;
            tg.height = baseDna.genome.height * Ratio(shape.trunkTop, reference.trunkTop);
            tg.trunkRadius = baseDna.genome.trunkRadius * Ratio(shape.trunkRadius, reference.trunkRadius);
            tg.branchCount = Mathf.Clamp(shape.branches, 0, 16);
            tg.twigsPerBranch = Mathf.Clamp(shape.branches > 0 ? Mathf.RoundToInt((float)shape.twigs / shape.branches) : 0, 0, 4);
            tg.branchLength = Mathf.Clamp(baseDna.genome.branchLength * Ratio(shape.branchLength, reference.branchLength), 0.1f, 1f);
            tg.rootCount = Mathf.Clamp(shape.roots, 0, 12);
            tg.rootLength = Mathf.Max(0.1f, baseDna.genome.rootLength * Ratio(shape.rootLength, reference.rootLength));
            tg.rootDepth = Mathf.Max(0.05f, baseDna.genome.rootDepth * Ratio(shape.rootDepth, reference.rootDepth));
            tg.leafClumpRadius = Mathf.Max(0.1f, baseDna.genome.leafClumpRadius * Ratio(shape.clumpRadius, reference.clumpRadius));
            if (shape.leafFill > 0f) tg.foliageFill = Mathf.Clamp(shape.leafFill, 0.001f, 0.2f);
            tg.thorns = g.FeatureValue(FeatureKind.Thorns);
            tg.leafToxin = g.FeatureValue(FeatureKind.Toxin);
            var seeds = g.Feature(FeatureKind.Offspring);
            if (seeds != null && seeds.size > 0f) tg.seedDispersal = seeds.size;
            return TreeDNA.From(tg, roots, bark, leaves, false);
        }

        static Shape _treeShape;
        static Shape DefaultTreeShape => _treeShape ??= Shape.Of(DefaultTree());

        /// <summary>Counts and sizes read off a graph, by section labels and placement.</summary>
        class Shape
        {
            public int branches, twigs, roots, rootTissue = -1, barkTissue = -1, leafTissue = -1;
            public float trunkTop, trunkRadius, branchLength, rootLength, rootDepth, clumpRadius, leafFill;

            public static Shape Of(BodyGraph g)
            {
                var s = new Shape();
                var vol = new Dictionary<(string, int), float>();
                float branchLen = 0f, rootLen = 0f, clumps = 0f, fill = 0f;
                for (int i = 0; i < g.sections.Count; i++)
                {
                    var x = g.sections[i];
                    string parentLabel = x.parent >= 0 ? g.sections[x.parent].label : "";
                    var outer = x.layers[x.layers.Count - 1];
                    float v = x.MaxRadius * x.MaxRadius * Mathf.Max(x.Length, x.r0);
                    string role = x.shape == SectionShape.Blob ? Leaves : BodyMeasure.BuriedShare(x) > 0.5f ? Root : Trunk;
                    vol.TryGetValue((role, outer.tissue), out float had);
                    vol[(role, outer.tissue)] = had + v;
                    if (x.label == Trunk) { s.trunkTop = Mathf.Max(s.trunkTop, x.b.y); if (x.parent < 0) s.trunkRadius = x.r0; }
                    if (x.label == Branch) { branchLen += x.Length; if (parentLabel != Branch) s.branches++; }
                    if (x.label == Twig && parentLabel != Twig) s.twigs++;
                    if (x.label == Root) { rootLen += x.Length; s.rootDepth = Mathf.Max(s.rootDepth, -Mathf.Min(x.a.y, x.b.y)); if (parentLabel != Root) s.roots++; }
                    if (x.shape == SectionShape.Blob) { clumps++; s.clumpRadius += x.r0; fill += outer.fill; }
                }
                s.branchLength = s.branches > 0 ? branchLen / s.branches : 0f;
                s.rootLength = s.roots > 0 ? rootLen / s.roots : 0f;
                if (clumps > 0) { s.clumpRadius /= clumps; s.leafFill = fill / clumps; }
                s.rootTissue = Most(vol, Root); s.barkTissue = Most(vol, Trunk); s.leafTissue = Most(vol, Leaves);
                return s;
            }

            static int Most(Dictionary<(string, int), float> vol, string role)
            {
                int best = -1; float bv = 0f;
                foreach (var kv in vol) if (kv.Key.Item1 == role && kv.Value > bv) { bv = kv.Value; best = kv.Key.Item2; }
                return best;
            }
        }

        // ================= Creatures =================

        /// <summary>Body tube sections per metre of body (at least two per segment).</summary>
        public const int SlicesPerBody = 24;

        public static BodyGraph FromCreature(CreatureForm f) =>
            FromCreature(f.plan, f.gut, f.muscle, f.skin, f.bone, f.cartilage, f.fat, f.chitin, f.body);

        public static BodyGraph FromCreature(CreaturePlan p, Tissue gut, Tissue muscle, Tissue skin, Tissue bone, Tissue cartilage, Tissue fat, Tissue chitin,
                                             CreatureBody built = null)
        {
            built ??= CreatureBody.Build(p, gut, muscle, skin, bone, cartilage, fat, chitin);
            var g = new BodyGraph { anchor = 0f };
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
            int hard = tissue[(int)(byKind[(int)LayerKind.Chitin] != null && tissue[(int)LayerKind.Chitin] >= 0 ? LayerKind.Chitin
                                   : tissue[(int)LayerKind.Bone] >= 0 ? LayerKind.Bone : LayerKind.Skin)];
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
                if (lp.claw > 0f)
                {
                    var c = new Section
                    {
                        parent = limbIndex[i], attach = 1f, shape = SectionShape.Cone, a = lp.TipPoint,
                        b = lp.TipPoint + lp.rotation * Vector3.forward * lp.claw, r0 = lp.radiusTip * 0.5f, r1 = 0f, label = Claw,
                    };
                    c.layers.Add(new SectionLayer { tissue = hard });
                    g.Add(c);
                }
            }

            // Weapons: cones of the hard tissue.
            foreach (var w in built.weapons)
            {
                var s = new Section
                {
                    parent = SliceAt(w.pivot.z), attach = 0.5f, shape = SectionShape.Cone, a = w.pivot, b = w.pivot + w.direction * w.length,
                    r0 = w.baseRadius, r1 = 0f, label = Weapon,
                };
                s.layers.Add(new SectionLayer { tissue = tissue[(int)w.material] });
                g.Add(s);
            }

            // Organs and chemistry.
            int middle = SliceAt(0.5f * L);
            g.features.Add(new BodyFeature { kind = FeatureKind.Mouth, section = head, size = p.mouthOpening, value = p.mouthSharpness });
            g.features.Add(new BodyFeature { kind = FeatureKind.Eyes, section = head, size = p.eyeSize * R, value = p.eyeAngle });
            g.features.Add(new BodyFeature { kind = FeatureKind.Nose, section = head, size = p.noseSize * R });
            g.features.Add(new BodyFeature { kind = FeatureKind.Heart, section = middle, size = p.heartSize });
            g.features.Add(new BodyFeature { kind = FeatureKind.Brain, section = head, size = 0.004f });
            int skinT = tissue[(int)LayerKind.Skin];
            if (p.camouflage > 0f) g.features.Add(new BodyFeature { kind = FeatureKind.Camouflage, section = head, value = p.camouflage, tissue = skinT });
            if (p.toxin > 0f) g.features.Add(new BodyFeature { kind = FeatureKind.Toxin, section = head, value = p.toxin, size = 0.01f, tissue = skinT });
            return g;
        }

        static readonly LayerKind[] LimbKinds = { LayerKind.Bone, LayerKind.Cartilage, LayerKind.Muscle, LayerKind.Fat, LayerKind.Chitin, LayerKind.Skin };

        /// <summary>Limb layer fractions, as <see cref="CreatureBody"/> builds them.</summary>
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
        public static CreatureForm ToCreature(BodyGraph g, CreatureBrain brain = null)
        {
            var baseForm = CreatureForm.CreateDefault();
            var p = baseForm.plan.Clone();
            // The spine: follow the first child that continues the body (same label as the root, else the thickest).
            var spine = new List<int> { 0 };
            var onSpine = new HashSet<int> { 0 };
            while (true)
            {
                int cur = spine[spine.Count - 1], next = -1; float best = 0f;
                foreach (int c in g.Children(cur))
                {
                    var s = g.sections[c];
                    if (s.shape != SectionShape.Tube) continue;
                    float score = s.MaxRadius * (s.label == g.sections[0].label ? 10f : 1f) * (s.attach > 0.9f ? 1f : 0.1f);
                    if (score > best) { best = score; next = c; }
                }
                if (next < 0) break;
                spine.Add(next); onSpine.Add(next);
            }
            float L = 0f, rMax = 0f;
            var jointsAt = new List<(float z, SectionJoint j, float r)>();
            foreach (int i in spine)
            {
                var s = g.sections[i];
                if (s.joint.IsJoint && L > 0f) jointsAt.Add((L, s.joint, s.r0));
                L += s.Length;
                rMax = Mathf.Max(rMax, s.MaxRadius);
            }
            p.length = Mathf.Max(0.2f, L);
            p.radius = Mathf.Max(0.03f, rMax / 1.04f);
            p.joints = new List<JointDef>();
            foreach (var (z, j, r) in jointsAt)
                p.joints.Add(new JointDef { position = Mathf.Clamp(z / p.length, 0.1f, 0.9f), maxBend = Mathf.Clamp(j.maxBend, 5f, 170f), bendLength = Mathf.Clamp(j.bendLength * r / p.radius, 0.5f, 4f) });
            p.segments = new List<SegmentShape>();
            p.EnsureSegments();

            // Tissues by role, and layer fractions from the middle of the spine.
            var mid = g.sections[spine[spine.Count / 2]];
            Tissue gut = null, muscle = null, skin = g.Outer(mid), bone = null, cartilage = null, fat = null, chitin = null;
            float inner = 0f;
            foreach (var l in mid.layers)
            {
                var t = g.tissues[l.tissue];
                float th = l.outer - inner;
                if (t.type == TissueType.Gut && gut == null) { gut = t; p.gutFraction = Mathf.Clamp(l.outer, 0.1f, 0.8f); }
                else if (t.Pull > 0f && muscle == null) { muscle = t; p.muscleFraction = Mathf.Clamp(l.outer, 0.2f, 0.97f); }
                else if (t.type == TissueType.Bone && bone == null) { bone = t; p.boneThickness = Mathf.Clamp(th, 0f, 0.3f); }
                else if (t.type == TissueType.Cartilage && cartilage == null) { cartilage = t; p.cartilageThickness = Mathf.Clamp(th, 0f, 0.3f); }
                else if (t.type == TissueType.Fat && fat == null) { fat = t; p.fatThickness = Mathf.Clamp(th, 0f, 0.3f); }
                else if (t.type == TissueType.Chitin && chitin == null) { chitin = t; p.chitinThickness = Mathf.Clamp(th, 0f, 0.3f); }
                inner = l.outer;
            }
            if (bone == null) p.boneThickness = 0f;
            if (cartilage == null) p.cartilageThickness = 0f;
            if (fat == null) p.fatThickness = 0f;
            if (chitin == null) p.chitinThickness = 0f;
            gut ??= baseForm.gut; muscle ??= baseForm.muscle; skin ??= baseForm.skin;

            var mouth = g.Feature(FeatureKind.Mouth);
            if (mouth != null) { p.mouthOpening = Mathf.Clamp(mouth.size, 0.2f, 1f); p.mouthSharpness = Mathf.Clamp01(mouth.value); }
            var eyes = g.Feature(FeatureKind.Eyes);
            p.eyeSize = eyes != null ? Mathf.Clamp(eyes.size / p.radius, 0f, 0.4f) : 0f;
            if (eyes != null) p.eyeAngle = Mathf.Clamp01(eyes.value);
            var nose = g.Feature(FeatureKind.Nose);
            p.noseSize = nose != null ? Mathf.Clamp(nose.size / p.radius, 0f, 0.4f) : 0f;
            var heart = g.Feature(FeatureKind.Heart);
            if (heart != null) p.heartSize = Mathf.Clamp(heart.size, 0.2f, 4f);
            p.camouflage = g.FeatureValue(FeatureKind.Camouflage);
            p.toxin = Mathf.Clamp01(g.FeatureValue(FeatureKind.Toxin));

            // Limbs: chains of tubes branching off the spine.
            p.limbs = new List<LimbDef>();
            var seen = new HashSet<int>();
            for (int i = 0; i < g.sections.Count && p.limbs.Count < CreaturePlan.MaxLimbs; i++)
            {
                var s = g.sections[i];
                if (onSpine.Contains(i) || s.shape != SectionShape.Tube || !onSpine.Contains(s.parent) || BodyMeasure.BuriedShare(s) > 0.5f) continue;
                // A mirrored partner (same z, opposite x) makes this a pair.
                bool paired = false;
                for (int k = 0; k < g.sections.Count; k++)
                {
                    var o = g.sections[k];
                    if (k == i || seen.Contains(k) || o.parent != s.parent || o.shape != SectionShape.Tube) continue;
                    if (Mathf.Abs(o.a.z - s.a.z) < 1e-3f && Mathf.Abs(o.a.x + s.a.x) < 1e-3f && Mathf.Abs(o.a.y - s.a.y) < 1e-3f) { paired = true; seen.Add(k); break; }
                }
                if (seen.Contains(i)) continue;
                seen.Add(i);
                int parts = 1; float len = s.Length; int cur = i; float tipR = s.r1;
                while (parts < 3)
                {
                    int nx = -1;
                    foreach (int c in g.Children(cur)) if (g.sections[c].shape == SectionShape.Tube) { nx = c; break; }
                    if (nx < 0) break;
                    parts++; len += g.sections[nx].Length; tipR = g.sections[nx].r1; cur = nx;
                }
                float claw = 0f;
                foreach (int c in g.Children(cur)) if (g.sections[c].shape == SectionShape.Cone) claw = g.sections[c].Length / Mathf.Max(1e-4f, tipR);
                var dir = s.Direction;
                float zAlong = Mathf.Clamp(s.a.z / p.length, 0.05f, 0.95f);
                float ra = Mathf.Max(1e-4f, p.radius * p.Profile(zAlong));
                p.limbs.Add(new LimbDef
                {
                    position = zAlong,
                    angle = Mathf.Clamp(Mathf.Atan2(dir.y, Mathf.Max(1e-4f, Mathf.Abs(dir.x))) * Mathf.Rad2Deg, -90f, 90f),
                    sweep = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(dir.z, -1f, 1f)) * Mathf.Rad2Deg, -70f, 70f),
                    paired = paired, parts = parts,
                    length = Mathf.Clamp(len / p.length, 0.05f, 1f),
                    thickness = Mathf.Clamp(s.r0 / ra, 0.1f, 0.8f),
                    taper = Mathf.Clamp(tipR / Mathf.Max(1e-4f, s.r0), 0.2f, 1f),
                    maxBend = s.joint.IsJoint ? Mathf.Clamp(s.joint.maxBend, 10f, 150f) : 60f,
                    claw = Mathf.Clamp(claw, 0f, 4f),
                });
            }
            // Weapons: cones on the spine.
            p.weapons = new List<WeaponDef>();
            for (int i = 0; i < g.sections.Count && p.weapons.Count < CreaturePlan.MaxWeapons; i++)
            {
                var s = g.sections[i];
                if (s.shape != SectionShape.Cone || !onSpine.Contains(s.parent) || s.a.x < -1e-4f) continue;
                var dir = s.Direction;
                p.weapons.Add(new WeaponDef
                {
                    kind = WeaponKind.Spike, position = Mathf.Clamp(s.a.z / p.length, 0.05f, 0.95f),
                    angle = Mathf.Clamp(Mathf.Atan2(dir.y, Mathf.Max(1e-4f, Mathf.Abs(dir.x))) * Mathf.Rad2Deg, -90f, 90f),
                    paired = Mathf.Abs(s.a.x) > 1e-4f, length = Mathf.Clamp(s.Length / p.radius, 0.05f, 3f), sharpness = 0.6f,
                });
            }
            return CreatureForm.Create(p, gut, muscle, skin, brain ?? baseForm.brain, false, bone, cartilage, fat, chitin);
        }
    }
}
