using System;
using System.Collections.Generic;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Body
{
    /// <summary>The shape of a section.</summary>
    public enum SectionShape
    {
        /// <summary>A tapered tube (cone frustum) from A to B: trunks, branches, roots, body segments, limbs.</summary>
        Tube,
        /// <summary>A ball of radius r0 centred on B: leaf clumps, heads, eyes, fruit. A porous fill makes it mostly air.</summary>
        Blob,
        /// <summary>A cone from a base of radius r0 at A to a point at B: spikes, horns, claws, thorns.</summary>
        Cone,
    }

    /// <summary>How the link at the base of a section moves.</summary>
    public enum JointKind
    {
        /// <summary>Not a joint: the section is fused to its parent (a tree's branches, a limb part's rigid bone).</summary>
        Fused,
        /// <summary>Bends one way, about one axis (a knee, a worm's segment joint).</summary>
        Hinge,
        /// <summary>Bends any way (a shoulder, a hip).</summary>
        Ball,
        /// <summary>Soft, bends a little anywhere (a stalk, a tentacle, kelp).</summary>
        Flexible,
    }

    /// <summary>
    /// One tissue layer of a section. Layers are concentric shells listed from the inside out: a layer fills the radius
    /// between the previous layer's <see cref="outer"/> and its own (both as fractions of the section's radius).
    /// </summary>
    [Serializable]
    public class SectionLayer
    {
        /// <summary>Index into <see cref="BodyGraph.tissues"/>.</summary>
        public int tissue;
        /// <summary>Outer edge of the layer as a fraction of the section radius (0..1; the last layer ends at 1).</summary>
        public float outer = 1f;
        /// <summary>Share of the layer's shell that really is tissue (a leaf clump is mostly air: ~0.002).</summary>
        public float fill = 1f;
        /// <summary>Share of the section the layer covers (fur only on the back, leaves only on part of a branch: 0..1).</summary>
        public float cover = 1f;

        public SectionLayer Clone() => (SectionLayer)MemberwiseClone();
    }

    /// <summary>The link between a section and its parent. Fused = no joint.</summary>
    [Serializable]
    public class SectionJoint
    {
        public JointKind kind = JointKind.Fused;
        /// <summary>The most the joint itself allows, degrees (the layers crossing it may allow less).</summary>
        public float maxBend = 70f;
        /// <summary>Length of body the bend is spread over, in section radii (longer = gentler stretch on the layers).</summary>
        public float bendLength = 1.6f;
        /// <summary>Hinge axis in body space (ignored for other kinds).</summary>
        public Vector3 axis = Vector3.right;

        public bool IsJoint => kind != JointKind.Fused;
        public SectionJoint Clone() => (SectionJoint)MemberwiseClone();

        /// <summary>Largest bend (radians) a layer allows: a layer at radius r stretches by bend × r / span (as <see cref="JointDef"/>).</summary>
        public float LayerLimit(float elasticity, float layerOuterRadius, float sectionRadius) =>
            elasticity * bendLength * sectionRadius / Mathf.Max(1e-4f, layerOuterRadius);
    }

    /// <summary>
    /// One section: a capsule-like piece of body between two points, wrapped in tissue layers, maybe with a joint at its base.
    /// Points are in body space (metres, ground at y = 0, the body's origin at x = z = 0).
    /// </summary>
    [Serializable]
    public class Section
    {
        /// <summary>The section it grows from (-1 = the root of the body). Always a lower index than this one.</summary>
        public int parent = -1;
        /// <summary>Where along the parent it grows from (0 = the parent's start A, 1 = its end B).</summary>
        public float attach = 1f;
        public SectionShape shape = SectionShape.Tube;
        public Vector3 a, b;
        /// <summary>Radius at A and at B (a blob uses r0 only; a cone ends in a point).</summary>
        public float r0 = 0.1f, r1 = 0.1f;
        /// <summary>Flatness of a tube (Phase 15): 1 = round; above 1 the cross-section is an ellipse aspect × r wide and r / aspect
        /// thick (same area, so the same volume and mass): fins, wings, leaves-as-blades. Its wide side faces <see cref="flatNormal"/>.</summary>
        public float aspect = 1f;
        /// <summary>The direction the flat side of a flattened tube faces (body space; made perpendicular to the section).</summary>
        public Vector3 flatNormal = Vector3.up;
        public List<SectionLayer> layers = new List<SectionLayer>();
        public SectionJoint joint = new SectionJoint();
        /// <summary>The life stage it appears at (0 = baby, 1 = adolescent, 2 = adult). Growth by section (step 139).</summary>
        public int appearsAt;
        /// <summary>Free label for people (trunk, branch, root, segment 2, left leg 1...). Not a gene.</summary>
        public string label = "";

        public float Length => Vector3.Distance(a, b);
        public Vector3 Direction { get { var d = b - a; return d.sqrMagnitude > 1e-12f ? d.normalized : Vector3.up; } }
        public float RadiusAt(float t) => shape == SectionShape.Blob ? r0 : shape == SectionShape.Cone ? r0 * (1f - t) : Mathf.Lerp(r0, r1, t);
        public float MaxRadius => shape == SectionShape.Blob ? r0 : Mathf.Max(r0, r1);

        public Section Clone()
        {
            var c = (Section)MemberwiseClone();
            c.layers = layers.ConvertAll(l => l.Clone());
            c.joint = joint.Clone();
            return c;
        }
    }

    /// <summary>Extra parts that aren't tissue shells: organs and body chemistry, attached to a section.</summary>
    public enum FeatureKind
    {
        /// <summary>size = mouth opening (fraction of the section's radius); value = sharpness 0..1. Needs a gut layer to digest.</summary>
        Mouth,
        /// <summary>size = eye radius in metres (a pair); value = placement (0 forward .. 1 side).</summary>
        Eyes,
        /// <summary>size = nose radius in metres.</summary>
        Nose,
        /// <summary>size = heart relative to the default (1% of body mass).</summary>
        Heart,
        /// <summary>size = brain mass as a fraction of body mass.</summary>
        Brain,
        /// <summary>value = 0..1 thorns on this section's outer tissue (upkeep 0.6 × value² of that tissue's upkeep).</summary>
        Thorns,
        /// <summary>value = 0..1 poison in a tissue. size = upkeep per kg at full strength (0 = 0.6 × the tissue's own upkeep, as for thorns).</summary>
        Toxin,
        /// <summary>value = 0..1 camouflage pattern on the outer tissue.</summary>
        Camouflage,
        /// <summary>How far the offspring are dropped: size = metres. (Called Seeds before step 175; the number is unchanged so saves load.)</summary>
        Offspring,
    }

    [Serializable]
    public class BodyFeature
    {
        public FeatureKind kind;
        public int section;
        public float size, value;
        /// <summary>For thorns, toxin and camouflage: which tissue they sit in (-1 = the section's outer layer).</summary>
        public int tissue = -1;
        public BodyFeature Clone() => (BodyFeature)MemberwiseClone();
    }

    /// <summary>
    /// The one body model for all life (roadmap Phase 14). A body is a tree-shaped graph of <see cref="Section"/>s, each
    /// wrapped in concentric <see cref="SectionLayer"/>s of <see cref="Tissue"/>, sometimes split by joints. Trees, worms
    /// and anything evolution makes from them are all just graphs: "tree" and "creature" are only names for what a body
    /// can do (see <see cref="BodyStats.Kind"/>).
    /// </summary>
    [Serializable]
    public class BodyGraph
    {
        /// <summary>The body's tissues. Layers point into this table, so one tissue gene changes every layer made of it.</summary>
        public List<Tissue> tissues = new List<Tissue>();
        public List<Section> sections = new List<Section>();
        public List<BodyFeature> features = new List<BodyFeature>();
        /// <summary>Anchoring gene (0..1, step 137). Above 0.5 a body with soil-absorbing tissue in the ground is rooted:
        /// it takes water and minerals from the soil, but cannot move.</summary>
        public float anchor;
        /// <summary>A tree's random shape seed (kept so converting back gives the same tree). 0 for other bodies.</summary>
        public int seed;
        /// <summary>A free name for people. Not a gene.</summary>
        public string name = "";

        public int JointCount { get { int n = 0; foreach (var s in sections) if (s.joint.IsJoint) n++; return n; } }

        public BodyGraph Clone()
        {
            var g = (BodyGraph)MemberwiseClone();
            g.tissues = tissues.ConvertAll(t => t.Clone());
            g.sections = sections.ConvertAll(s => s.Clone());
            g.features = features.ConvertAll(f => f.Clone());
            return g;
        }

        public int AddTissue(Tissue t)
        {
            int i = tissues.FindIndex(x => ReferenceEquals(x, t));
            if (i >= 0) return i;
            tissues.Add(t);
            return tissues.Count - 1;
        }

        public int Add(Section s) { sections.Add(s); return sections.Count - 1; }

        public BodyFeature Feature(FeatureKind k) => features.Find(f => f.kind == k);
        public float FeatureValue(FeatureKind k, float fallback = 0f) { var f = Feature(k); return f != null ? f.value : fallback; }

        /// <summary>The sections that grow from section <paramref name="i"/>.</summary>
        public IEnumerable<int> Children(int i) { for (int k = i + 1; k < sections.Count; k++) if (sections[k].parent == i) yield return k; }

        /// <summary>Section <paramref name="i"/> and everything that grows from it (in index order).</summary>
        public List<int> Subtree(int i)
        {
            var list = new List<int> { i };
            var inTree = new HashSet<int> { i };
            for (int k = i + 1; k < sections.Count; k++)
                if (inTree.Contains(sections[k].parent)) { list.Add(k); inTree.Add(k); }
            return list;
        }

        /// <summary>The point on section <paramref name="i"/> at fraction t (A..B; a blob's surface faces up).</summary>
        /// <summary>
        /// The skeleton rule: every section grows from its parent, so its base A always sits on the parent at its attach point.
        /// Puts back any section (with everything growing from it, unbent) whose base has come away. Returns the largest gap closed (m).
        /// </summary>
        public float Reattach()
        {
            float worst = 0f;
            for (int i = 1; i < sections.Count; i++)
            {
                var s = sections[i];
                if (s.parent < 0 || s.parent >= i) continue;
                var d = PointOn(s.parent, s.attach) - s.a;
                float g = d.magnitude;
                if (g < 1e-6f) continue;
                worst = Mathf.Max(worst, g);
                foreach (int k in Subtree(i)) { sections[k].a += d; sections[k].b += d; }
            }
            return worst;
        }

        public Vector3 PointOn(int i, float t)
        {
            var s = sections[i];
            return Vector3.Lerp(s.a, s.b, Mathf.Clamp01(t));
        }

        /// <summary>The outermost tissue of a section (what touches the world: bark, skin, fur, leaves).</summary>
        public Tissue Outer(Section s) => s.layers.Count == 0 ? null : tissues[s.layers[s.layers.Count - 1].tissue];

        /// <summary>The whole body at a life stage (growth by section, step 139): sections that appear later are left out
        /// (with everything growing from them) and the rest is scaled by <paramref name="scale"/> about the origin.</summary>
        public BodyGraph AtStage(int stage, float scale)
        {
            var keep = new bool[sections.Count];
            var map = new int[sections.Count];
            var g = new BodyGraph { tissues = tissues.ConvertAll(t => t.Clone()), anchor = anchor, name = name };
            for (int i = 0; i < sections.Count; i++)
            {
                var s = sections[i];
                keep[i] = s.appearsAt <= stage && (s.parent < 0 || keep[s.parent]);
                if (!keep[i]) { map[i] = -1; continue; }
                var c = s.Clone();
                c.parent = s.parent < 0 ? -1 : map[s.parent];
                c.a *= scale; c.b *= scale; c.r0 *= scale; c.r1 *= scale;
                map[i] = g.Add(c);
            }
            foreach (var f in features)
                if (f.section >= 0 && f.section < map.Length && map[f.section] >= 0) { var c = f.Clone(); c.section = map[f.section]; if (c.kind == FeatureKind.Eyes || c.kind == FeatureKind.Nose) c.size *= scale; g.features.Add(c); }
            return g;
        }

        // ---------------- Checks (step 142: every mutation must keep the body buildable) ----------------

        public const float MinRadius = 0.0005f, MinLength = 0.001f, MaxSize = 200f;

        /// <summary>Null if the body can be built, otherwise what is wrong with it.</summary>
        public string Problem()
        {
            if (sections.Count == 0) return "no sections";
            if (tissues.Count == 0) return "no tissues";
            for (int i = 0; i < sections.Count; i++)
            {
                var s = sections[i];
                if (i == 0 ? s.parent != -1 : s.parent < 0 || s.parent >= i) return $"section {i} has a bad parent ({s.parent})";
                if (!(s.attach >= 0f && s.attach <= 1f)) return $"section {i} attaches outside its parent";
                if (!Finite(s.a) || !Finite(s.b) || s.a.magnitude > MaxSize || s.b.magnitude > MaxSize) return $"section {i} is out of bounds";
                if (!(s.r0 >= MinRadius) || (s.shape == SectionShape.Tube && !(s.r1 >= MinRadius))) return $"section {i} is too thin";
                if (s.shape != SectionShape.Blob && !(s.Length >= MinLength)) return $"section {i} has no length";
                if (s.MaxRadius > MaxSize) return $"section {i} is too thick";
                if (s.layers.Count == 0) return $"section {i} has no tissue";
                float inner = 0f;
                for (int k = 0; k < s.layers.Count; k++)
                {
                    var l = s.layers[k];
                    if (l.tissue < 0 || l.tissue >= tissues.Count) return $"section {i} layer {k} has no tissue";
                    if (!(l.outer > inner + 1e-5f) || l.outer > 1f + 1e-5f) return $"section {i} layer {k} has no thickness";
                    if (!(l.fill > 0f && l.fill <= 1f) || !(l.cover > 0f && l.cover <= 1f)) return $"section {i} layer {k} has a bad fill or cover";
                    inner = l.outer;
                }
                if (Mathf.Abs(inner - 1f) > 1e-4f) return $"section {i}'s outer layer doesn't reach its surface";
                if (s.joint.IsJoint && !(s.joint.maxBend > 0f && s.joint.bendLength > 0f)) return $"section {i} has a joint that can't bend";
            }
            foreach (var f in features)
                if (f.section < 0 || f.section >= sections.Count) return $"a {f.kind} sits on a missing section";
            if (!(anchor >= 0f && anchor <= 1f)) return "anchor gene out of range";
            return SelfIntersection();
        }

        public bool Buildable => Problem() == null;

        static bool Finite(Vector3 v) => !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));

        /// <summary>Two tubes may touch but not run through each other: their axes must stay at least half their radii
        /// apart. Exempt: blobs and cones (leaves in a crown, a head on a neck), parts within a few links of each other (a
        /// limb next to its body), and a chain that runs straight on (only a chain that curls back onto itself counts).</summary>
        string SelfIntersection()
        {
            int n = sections.Count;
            if (n > 400) return null;   // too big to check every pair: trust the mutation operators
            var depth = new int[n];
            var along = new float[n];   // length of the chain from the root to the end of each section
            for (int i = 0; i < n; i++)
            {
                int p = sections[i].parent;
                depth[i] = p < 0 ? 0 : depth[p] + 1;
                along[i] = (p < 0 ? 0f : along[p]) + sections[i].Length;
            }
            for (int i = 0; i < n; i++)
            {
                var s = sections[i];
                if (s.shape != SectionShape.Tube) continue;
                for (int k = i + 1; k < n; k++)
                {
                    var o = sections[k];
                    if (o.shape != SectionShape.Tube) continue;
                    // Path between them through their common ancestor.
                    int x = i, y = k;
                    while (depth[x] > depth[y]) x = sections[x].parent;
                    while (depth[y] > depth[x]) y = sections[y].parent;
                    while (x != y) { x = sections[x].parent; y = sections[y].parent; }
                    int links = depth[i] + depth[k] - 2 * depth[x];
                    if (links <= 4) continue;
                    float d = SegmentDistance(s.a, s.b, o.a, o.b);
                    float need = 0.5f * (Mathf.Min(s.r0, s.r1) + Mathf.Min(o.r0, o.r1));
                    if (d >= need) continue;
                    if (x == i || x == k)
                    {
                        // One grows from the other: only a problem if the chain between them is long, yet they meet (it curled back).
                        float gap = along[k] - o.Length - along[i];
                        if (gap < 2f * need) continue;
                    }
                    return $"sections {i} and {k} run through each other";
                }
            }
            return null;
        }


        /// <summary>Shortest distance between segments PQ and RS.</summary>
        public static float SegmentDistance(Vector3 p, Vector3 q, Vector3 r, Vector3 s)
        {
            Vector3 d1 = q - p, d2 = s - r, w = p - r;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, w);
            float sc, tc;
            if (a <= 1e-12f && e <= 1e-12f) return w.magnitude;
            if (a <= 1e-12f) { sc = 0f; tc = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, w);
                if (e <= 1e-12f) { tc = 0f; sc = Mathf.Clamp01(-c / a); }
                else
                {
                    float bb = Vector3.Dot(d1, d2), den = a * e - bb * bb;
                    sc = den > 1e-12f ? Mathf.Clamp01((bb * f - c * e) / den) : 0f;
                    tc = (bb * sc + f) / e;
                    if (tc < 0f) { tc = 0f; sc = Mathf.Clamp01(-c / a); }
                    else if (tc > 1f) { tc = 1f; sc = Mathf.Clamp01((bb - c) / a); }
                }
            }
            return (p + d1 * sc - (r + d2 * tc)).magnitude;
        }
    }
}
