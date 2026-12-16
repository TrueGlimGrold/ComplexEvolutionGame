using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Evolution.Creatures;
using Evolution.Organism;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.Body
{
    /// <summary>
    /// The unified genome (roadmap step 140): a <see cref="BodyGraph"/> as flat genes, the same for a tree, a worm and
    /// everything between. Keys: <c>anchor</c>, <c>seed</c>, <c>t.n</c> and <c>t.3.hardness</c> (tissues), <c>s.n</c> and
    /// <c>s.4.r0</c>, <c>s.4.l.1.outer</c> (sections and their layers), <c>f.n</c> and <c>f.2.size</c> (features). A creature's
    /// brain genes ride along unchanged under <c>brain.</c>.
    /// </summary>
    public sealed class BodyGenome
    {
        public Genes genes;
        /// <summary>Tissue names (IDs for people, not genes), indexed like the tissues.</summary>
        public List<string> names = new List<string>();

        public static readonly string[] Labels =
            { "", BodyConvert.Trunk, BodyConvert.Branch, BodyConvert.Twig, BodyConvert.Root, BodyConvert.Leaves,
              BodyConvert.Segment, BodyConvert.Limb, BodyConvert.Point, BodyConvert.Point };   // (the last two were claw and weapon before Phase 20)

        static int LabelCode(string l) { int i = Array.IndexOf(Labels, l ?? ""); return i < 0 ? 0 : i; }

        public static BodyGenome Of(BodyGraph g, Genes brain = null)
        {
            var x = new Genes();
            x.Put("seed", g.seed);
            x.Put("t.n", g.tissues.Count);
            var names = new List<string>();
            for (int i = 0; i < g.tissues.Count; i++) { x.PutTissue("t." + i, g.tissues[i]); names.Add(g.tissues[i].name); }
            x.Put("s.n", g.sections.Count);
            for (int i = 0; i < g.sections.Count; i++)
            {
                var s = g.sections[i];
                string p = "s." + i;
                x.Put(p + ".parent", s.parent); x.Put(p + ".attach", s.attach); x.Put(p + ".shape", (int)s.shape);
                x.Put(p + ".a.x", s.a.x); x.Put(p + ".a.y", s.a.y); x.Put(p + ".a.z", s.a.z);
                x.Put(p + ".b.x", s.b.x); x.Put(p + ".b.y", s.b.y); x.Put(p + ".b.z", s.b.z);
                x.Put(p + ".r0", s.r0); x.Put(p + ".r1", s.r1); x.Put(p + ".stage", s.appearsAt); x.Put(p + ".label", LabelCode(s.label));
                if (s.aspect != 1f) { x.Put(p + ".aspect", s.aspect); x.Put(p + ".flat.x", s.flatNormal.x); x.Put(p + ".flat.y", s.flatNormal.y); x.Put(p + ".flat.z", s.flatNormal.z); }
                x.Put(p + ".joint", (int)s.joint.kind);
                if (s.joint.IsJoint)
                {
                    x.Put(p + ".joint.bend", s.joint.maxBend); x.Put(p + ".joint.span", s.joint.bendLength);
                    x.Put(p + ".joint.ax", s.joint.axis.x); x.Put(p + ".joint.ay", s.joint.axis.y); x.Put(p + ".joint.az", s.joint.axis.z);
                    if (s.joint.limp) x.Put(p + ".joint.limp", 1);   // (only a wounded body has one)
                }
                x.Put(p + ".l.n", s.layers.Count);
                for (int k = 0; k < s.layers.Count; k++)
                {
                    var l = s.layers[k];
                    string q = $"{p}.l.{k}";
                    x.Put(q + ".t", l.tissue); x.Put(q + ".outer", l.outer);
                    if (l.fill != 1f) x.Put(q + ".fill", l.fill);
                    if (l.cover != 1f) x.Put(q + ".cover", l.cover);
                }
            }
            x.Put("f.n", g.features.Count);
            for (int i = 0; i < g.features.Count; i++)
            {
                var f = g.features[i];
                string p = "f." + i;
                x.Put(p + ".kind", (int)f.kind); x.Put(p + ".section", f.section); x.Put(p + ".size", f.size); x.Put(p + ".value", f.value);
            }
            if (brain != null) foreach (var k in brain.Keys) if (k.StartsWith("brain.")) x.Put(k, brain[k]);
            return new BodyGenome { genes = x, names = names };
        }


        /// <summary>
        /// Designer 2026-12-15, for tuning the founders only (not a rule of the game): a body made a share of the way more like another:
        /// every number of its body genes the other body also has moves that share toward it (counts, indices and kinds stay).
        /// Null if the blend can't be built.
        /// </summary>
        public static BodyGraph Blend(BodyGraph from, BodyGraph toward, float share)
        {
            if (from == null || toward == null) return null;
            if (share <= 0f) return from;
            var a = Of(from); var b = Of(toward);
            var x = a.genes.Clone();
            foreach (var k in a.genes.Keys)
            {
                if (!b.genes.Has(k) || k == "seed" || k.EndsWith(".parent") || k.EndsWith(".shape") || k.EndsWith(".joint") || k.EndsWith(".n")
                    || k.EndsWith(".t") || k.EndsWith(".stage") || k.EndsWith(".label") || k.EndsWith(".limp")) continue;
                // (2026-12-15 finding: tissue types blend too, by index, so the 60% founder's gut became bone and its muscle an odd
                // protein-rich tissue, and its shape grows toward the rooted crown: 118 kg. Kept as is until the designer decides.)
                float va = a.genes.F(k, 0f), vb = b.genes.F(k, va);
                x.Put(k, Mathf.Lerp(va, vb, Mathf.Clamp01(share)));
            }
            try { var g = new BodyGenome { genes = x, names = a.names }.ToGraph(); return g != null && g.Problem(false) == null ? g : null; }
            catch { return null; }
        }
        public BodyGraph ToGraph()
        {
            var x = genes;
            var g = new BodyGraph { seed = x.I("seed", 0) };   // an old "anchor" gene (before step 184) is ignored
            int nt = x.I("t.n", 0);
            for (int i = 0; i < nt; i++) g.tissues.Add(x.GetTissue("t." + i, i < names.Count ? names[i] : "Tissue " + (i + 1)));
            int ns = x.I("s.n", 0);
            for (int i = 0; i < ns; i++)
            {
                string p = "s." + i;
                var s = new Section
                {
                    parent = x.I(p + ".parent", -1), attach = x.F(p + ".attach", 1f), shape = (SectionShape)x.I(p + ".shape", 0),
                    a = new Vector3(x.F(p + ".a.x", 0f), x.F(p + ".a.y", 0f), x.F(p + ".a.z", 0f)),
                    b = new Vector3(x.F(p + ".b.x", 0f), x.F(p + ".b.y", 0f), x.F(p + ".b.z", 0f)),
                    r0 = x.F(p + ".r0", 0.1f), r1 = x.F(p + ".r1", 0.1f), appearsAt = x.I(p + ".stage", 0),
                    label = Labels[Mathf.Clamp(x.I(p + ".label", 0), 0, Labels.Length - 1)],
                    aspect = x.F(p + ".aspect", 1f), flatNormal = new Vector3(x.F(p + ".flat.x", 0f), x.F(p + ".flat.y", 1f), x.F(p + ".flat.z", 0f)),
                    joint = new SectionJoint { kind = (JointKind)x.I(p + ".joint", 0) },
                };
                if (s.joint.IsJoint)
                {
                    s.joint.maxBend = x.F(p + ".joint.bend", 70f); s.joint.bendLength = x.F(p + ".joint.span", 1.6f);
                    s.joint.axis = new Vector3(x.F(p + ".joint.ax", 1f), x.F(p + ".joint.ay", 0f), x.F(p + ".joint.az", 0f));
                    s.joint.limp = x.I(p + ".joint.limp", 0) != 0;
                }
                int nl = x.I(p + ".l.n", 0);
                for (int k = 0; k < nl; k++)
                {
                    string q = $"{p}.l.{k}";
                    s.layers.Add(new SectionLayer { tissue = x.I(q + ".t", 0), outer = x.F(q + ".outer", 1f), fill = x.F(q + ".fill", 1f), cover = x.F(q + ".cover", 1f) });
                }
                g.sections.Add(s);
            }
            int nf = x.I("f.n", 0);
            for (int i = 0; i < nf; i++)
            {
                string p = "f." + i;
                int kind = x.I(p + ".kind", 0), sec = x.I(p + ".section", 0);
                float size = x.F(p + ".size", 0f), value = x.F(p + ".value", 0f);
                if (kind == (int)FeatureKind.Offspring) g.features.Add(new BodyFeature { kind = FeatureKind.Offspring, section = sec, size = size, value = value });
                else ConvertOldFeature(g, kind, sec);
            }
            return g;
        }

        /// <summary>
        /// Phase 20 (step 191): an organ from an old save becomes a trait of the tissue it sat on, where there is one: a mouth makes
        /// that section's outer tissue take things in (intake), eyes make it see (light sense). Noses, hearts, brains, thorns, toxin
        /// and camouflage are dropped (the outer layer's colour already evolves).
        /// </summary>
        public static void ConvertOldFeature(BodyGraph g, int kind, int section)
        {
            if (kind != OldFeature.Mouth && kind != OldFeature.Eyes) return;
            if (section < 0 || section >= g.sections.Count || g.sections[section].layers.Count == 0) return;
            var layer = g.sections[section].layers[g.sections[section].layers.Count - 1];
            var t = g.tissues[layer.tissue].Clone();
            if (kind == OldFeature.Mouth) { t.intake = Mathf.Max(t.intake, OldMouthIntake); if (!t.name.EndsWith(" (takes in)")) t.name += " (takes in)"; }
            else { t.SetSense(Sense.Light, Mathf.Max(t.GetSense(Sense.Light), 1f)); if (!t.name.EndsWith(" (sees)")) t.name += " (sees)"; }
            t.RecalculateDerived();
            g.tissues.Add(t);
            layer.tissue = g.tissues.Count - 1;
        }

        /// <summary>The intake an old mouth turns into.</summary>
        public const float OldMouthIntake = 0.5f;

        /// <summary>The brain genes (a creature's), or null.</summary>
        public Genes Brain()
        {
            Genes b = null;
            foreach (var k in genes.Keys) if (k.StartsWith("brain.")) (b ??= new Genes()).Put(k, genes[k]);
            return b;
        }

        // ---------------- Converters (step 143) ----------------

        public static BodyGenome FromCreature(LegacyCreature c) => Of(BodyConvert.FromCreature(c), LegacyGenome.Flatten(c));

        // ---------------- Bases: compact text against a built-in body ----------------

        /// <summary>Built-in bodies strings are written against: the old default tree (only read, from strings made before Phase 19),
        /// the old default creature, and the two founders (step 187).</summary>
        public const int TreeBase = 0, CreatureBase = 1, RootedBase = 2, MoverBase = 3, EmptyBase = 4;
        static readonly BodyGenome[] _bases = new BodyGenome[5];
        public static BodyGenome Base(int id)
        {
            if (id < 0 || id >= _bases.Length) return null;
            return _bases[id] ??= id switch
            {
                TreeBase => LegacyTree(),
                CreatureBase => FromCreature(LegacyCreature.Default()),
                RootedBase => Of(Founders.Rooted()),
                EmptyBase => new BodyGenome { genes = new Genes(), names = new List<string>() },   // for a body no other base fits
                _ => Of(Founders.Mover(), BrainGenes(LegacyGenome.Flatten(LegacyCreature.Default()))),
            };
        }

        static Genes BrainGenes(Genes all)
        {
            var b = new Genes();
            foreach (var k in all.Keys) if (k.StartsWith("brain.")) b.Put(k, all[k]);
            return b;
        }

        static BodyGenome LegacyTree()
        {
            CompactGenes.TryDecode(LegacyBases.TreeGenes, out _, out var d);
            return new BodyGenome { genes = CompactGenes.Expand(new Genes(), d), names = new List<string>(LegacyBases.TreeNames.Split('|')) };
        }

        /// <summary>The bases new strings may be written against (the old tree base is only read).</summary>
        static readonly int[] WriteBases = { RootedBase, MoverBase, CreatureBase };

        /// <summary>The base this body differs least from (fewest genes to write).</summary>
        int ClosestBase()
        {
            int best = EmptyBase, bestN = int.MaxValue;   // nothing fits: every gene is written out
            foreach (int id in WriteBases)
            {
                bool fits = true;   // a base with genes this body lacks can't be used (a string only adds or changes genes)
                foreach (var k in Base(id).genes.Keys) if (!genes.Has(k)) { fits = false; break; }
                if (!fits) continue;
                int n = CompactGenes.Diff(Base(id).genes, genes).Length;
                if (n < bestN) { bestN = n; best = id; }
            }
            return best;
        }

        /// <summary>Short body strings (2026-12-07, <see cref="ShortGenes"/>), rounded to about 2%. The older exact <c>EVO-B1</c> strings are still read.</summary>
        public const string Prefix = "EVO-B2:", OldPrefix = "EVO-B1:";

        /// <summary>A body as one short line of text: the genes that differ from the closest built-in body, packed and rounded
        /// (<see cref="ShortGenes"/>). The name isn't kept: a body gets a name where it is used.</summary>
        public string Export(string name = null)
        {
            int baseId = ClosestBase();
            var myNames = names;
            return Prefix + ShortGenes.Encode(baseId, Base(baseId).genes, genes, names, Base(baseId).names,
                g => new BodyGenome { genes = g, names = myNames }.ToGraph().Problem() == null);
        }

        /// <summary>The exact (long) form, <c>EVO-B1</c>: every gene as it is. Saves use it, so a loaded world is exactly the saved one.</summary>
        public string ExportExact(string name = null)
        {
            int baseId = ClosestBase();
            var deltas = CompactGenes.Diff(Base(baseId).genes, genes);
            var parts = new List<string> { Clean(name) };
            foreach (var n in names) parts.Add(Clean(n));
            var raw = Encoding.UTF8.GetBytes(string.Join("|", parts) + "|" + CompactGenes.Encode(baseId, deltas));
            using var ms = new MemoryStream();
            using (var z = new DeflateStream(ms, System.IO.Compression.CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
            return OldPrefix + Convert.ToBase64String(ms.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        /// <summary>
        /// Reads any seed string: <c>EVO-B1</c> (a body), and the older <c>EVO-T1</c> (tree) and <c>EVO-C1</c> (creature),
        /// which are converted to bodies.
        /// </summary>
        public static bool TryImport(string text, out BodyGenome body, out string error) => TryImport(text, out body, out error, true);

        /// <param name="strict">False for saves: a body that lived loads even if its parts now just overlap (see <see cref="BodyGraph.Problem(bool)"/>).</param>
        public static bool TryImport(string text, out BodyGenome body, out string error, bool strict)
        {
            body = null; error = null;
            text = text?.Trim() ?? "";
            if (text.StartsWith(Prefix))
            {
                if (!ShortGenes.TryDecode(text.Substring(Prefix.Length), id => Base(id)?.genes, id => Base(id).names,
                                          out _, out var sg, out var sn))
                { error = "The seed string is damaged (it may have been cut short)."; return false; }
                body = new BodyGenome { genes = sg, names = sn };
                var p2 = body.ToGraph().Problem(strict);
                if (p2 != null) { error = "That seed string doesn't make a body: " + p2; body = null; return false; }
                return true;
            }
            if (text.StartsWith(SeedString.TreePrefix) || text.StartsWith(SeedString.OldTreePrefix))
            {
                error = "That is a tree seed string from before Phase 19. Trees are gone (every body is one kind of life now), so it can't be read."; return false;
            }
            if (text.StartsWith(SeedString.CreaturePrefix) || text.StartsWith(SeedString.OldCreaturePrefix))
            {
                if (!SeedString.TryImport(text, out CreatureForm form, out error)) return false;
                body = Of(form.graph, CreatureForm.BrainGenesOf(form.brain)); return true;
            }
            if (!text.StartsWith(OldPrefix)) { error = "That isn't a seed string (it should start with EVO-B2, EVO-C2 or EVO-T2)."; return false; }
            string payload;
            try { payload = Unpack(text.Substring(OldPrefix.Length)); }
            catch { error = "The seed string is damaged (it can't be unpacked)."; return false; }
            var parts = payload.Split('|');
            if (parts.Length < 2) { error = "The seed string is incomplete."; return false; }
            if (!CompactGenes.TryDecode(parts[parts.Length - 1], out int baseId, out var d)) { error = "The genes in the seed string can't be read."; return false; }
            var names = new List<string>();
            for (int i = 1; i < parts.Length - 1; i++) names.Add(parts[i]);
            body = new BodyGenome { genes = CompactGenes.Expand(Base(baseId).genes, d), names = names };
            var problem = body.ToGraph().Problem(strict);
            if (problem != null) { error = "That seed string doesn't make a body: " + problem; body = null; return false; }
            return true;
        }

        static string Clean(string s) => (s ?? "").Replace("|", "/");

        static string Unpack(string s)
        {
            s = s.Trim().Replace('-', '+').Replace('_', '/');
            while (s.Length % 4 != 0) s += "=";
            using var ms = new MemoryStream(Convert.FromBase64String(s));
            using var z = new DeflateStream(ms, CompressionMode.Decompress);
            using var r = new StreamReader(z, Encoding.UTF8);
            return r.ReadToEnd();
        }
    }

    /// <summary>The mutation operators of the unified body (step 140).</summary>
    public enum BodyMutation
    {
        ResizeSection, AddSection, RemoveSection, SplitJoint, FuseJoint,
        AddLayer, RemoveLayer, ThickenLayer, TraitChange, DuplicateBranch, MirrorRepeat, RadialRepeat,
        JointChange, OffspringSpacing, NewTissue,   // (AnchorChange removed, step 184: rooted is where a body's soil tissue is)
        /// <summary>Phase 15: flatten a tube (or round it off again): fins, wings and blades.</summary>
        Flatten,
    }

    /// <summary>
    /// Mutates a body graph with one operator at a time. Every operator either gives a buildable body or nothing, so
    /// evolution never sees a broken one (step 142).
    /// </summary>
    public static class BodyMutator
    {
        public static readonly int Count = Enum.GetValues(typeof(BodyMutation)).Length;

        /// <summary>Step 187: how likely an operator that adds sections is, next to any other operator (1). Bodies stay small
        /// unless more sections pay.</summary>
        public static float AddSectionWeight = 0.2f;

        /// <summary>Whether an operator makes the body more sections.</summary>
        public static bool AddsSections(BodyMutation op) => op == BodyMutation.AddSection || op == BodyMutation.SplitJoint
            || op == BodyMutation.DuplicateBranch || op == BodyMutation.MirrorRepeat || op == BodyMutation.RadialRepeat;

        /// <summary>A random operator, those adding sections rarer (<see cref="AddSectionWeight"/>).</summary>
        public static BodyMutation Pick(System.Random rng)
        {
            float total = 0f;
            for (int i = 0; i < Count; i++) total += AddsSections((BodyMutation)i) ? AddSectionWeight : 1f;
            float x = (float)rng.NextDouble() * total;
            for (int i = 0; i < Count; i++)
            {
                x -= AddsSections((BodyMutation)i) ? AddSectionWeight : 1f;
                if (x < 0f) return (BodyMutation)i;
            }
            return (BodyMutation)(Count - 1);
        }

        /// <summary>One random mutation (up to <paramref name="tries"/> attempts until one gives a buildable body).</summary>
        public static BodyGraph Mutate(BodyGraph g, System.Random rng, out string what, int tries = 12)
        {
            for (int t = 0; t < tries; t++)
            {
                var op = Pick(rng);
                var m = Apply(g, op, rng, out what);
                if (m != null) return m;
            }
            what = null;
            return null;
        }

        /// <summary>Applies one operator with random choices. Null if it can't apply here or the result wouldn't be buildable.</summary>
        public static BodyGraph Apply(BodyGraph src, BodyMutation op, System.Random rng, out string what)
        {
            var g = src.Clone();
            what = null;
            int n = g.sections.Count;
            int Pick() => rng.Next(n);
            float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            switch (op)
            {
                case BodyMutation.ResizeSection:
                {
                    int i = Pick(); var s = g.sections[i];
                    float lf = Rand(0.8f, 1.25f), rf = Rand(0.8f, 1.25f);
                    ScaleSubtree(g, i, lf);   // longer section: everything growing from it moves out
                    s.r0 *= rf; s.r1 *= rf;
                    what = $"section {i} ({s.label}) resized: length ×{lf:0.00}, radius ×{rf:0.00}";
                    break;
                }
                case BodyMutation.AddSection:
                {
                    int i = Pick(); var p = g.sections[i];
                    if (p.shape == SectionShape.Cone) return null;
                    float t = Rand(0.3f, 1f);
                    var at = g.PointOn(i, t);
                    var dir = (p.Direction + RandomDir(rng) * 0.8f).normalized;
                    float r = Mathf.Max(BodyGraph.MinRadius * 2f, p.RadiusAt(t) * Rand(0.3f, 0.7f));
                    var s = new Section { parent = i, attach = t, a = at, b = at + dir * Mathf.Max(r * 4f, p.Length * Rand(0.3f, 0.8f)), r0 = r, r1 = r * Rand(0.4f, 1f), label = p.label };
                    foreach (var l in p.layers) s.layers.Add(l.Clone());
                    g.Add(s);
                    what = $"new {p.label} section from section {i}";
                    break;
                }
                case BodyMutation.RemoveSection:
                {
                    if (n < 2) return null;
                    int i = 1 + rng.Next(n - 1);
                    var sub = g.Subtree(i);
                    if (sub.Count > n / 2) return null;   // losing half the body at once isn't one mutation
                    Remove(g, sub);
                    what = $"section {i} removed" + (sub.Count > 1 ? $" (with {sub.Count - 1} growing from it)" : "");
                    break;
                }
                case BodyMutation.SplitJoint:
                {
                    int i = Pick(); var s = g.sections[i];
                    if (s.shape != SectionShape.Tube || s.Length < 4f * BodyGraph.MinLength) return null;
                    Split(g, i, Rand(0.3f, 0.7f), rng.Next(2) == 0 ? JointKind.Hinge : JointKind.Ball, Rand(20f, 90f));
                    what = $"section {i} ({s.label}) split by a joint";
                    break;
                }
                case BodyMutation.FuseJoint:
                {
                    var joints = new List<int>();
                    for (int i = 0; i < n; i++) if (g.sections[i].joint.IsJoint) joints.Add(i);
                    if (joints.Count == 0) return null;
                    int j = joints[rng.Next(joints.Count)];
                    g.sections[j].joint = new SectionJoint();
                    what = $"joint at section {j} fused";
                    break;
                }
                case BodyMutation.JointChange:
                {
                    var joints = new List<int>();
                    for (int i = 0; i < n; i++) if (g.sections[i].joint.IsJoint) joints.Add(i);
                    if (joints.Count == 0) return null;
                    var jt = g.sections[joints[rng.Next(joints.Count)]].joint;
                    if (rng.Next(3) == 0) { int k0 = Mathf.Clamp((int)jt.kind, 1, 3) - 1; jt.kind = (JointKind)(1 + (k0 + 1 + rng.Next(2)) % 3); what = $"joint became {jt.kind}"; }   // always another kind (it could pick the same one, a mutation that changed nothing)
                    else { jt.maxBend = Mathf.Clamp(jt.maxBend * Rand(0.8f, 1.25f), 5f, 170f); what = $"joint bends up to {jt.maxBend:0}°"; }
                    break;
                }
                case BodyMutation.AddLayer:
                {
                    int i = Pick(); var s = g.sections[i];
                    int k = rng.Next(s.layers.Count + 1);   // where the new layer goes (Count = a new outermost layer)
                    var nl = new SectionLayer { tissue = rng.Next(g.tissues.Count) };
                    if (k < s.layers.Count)
                    {
                        // Takes the inner half of layer k's shell.
                        float inner = k == 0 ? 0f : s.layers[k - 1].outer;
                        if (s.layers[k].outer - inner < 0.02f) return null;
                        nl.outer = Mathf.Lerp(inner, s.layers[k].outer, 0.5f);
                    }
                    else
                    {
                        // A thin new skin: the old outer layer gives up its outer 15%.
                        var last = s.layers[k - 1];
                        float inner = k >= 2 ? s.layers[k - 2].outer : 0f;
                        if (1f - inner < 0.02f) return null;
                        last.outer = Mathf.Lerp(inner, 1f, 0.85f);
                        nl.outer = 1f;
                    }
                    s.layers.Insert(k, nl);
                    if (!Ordered(s)) return null;
                    what = $"section {i} gains a {g.tissues[nl.tissue].name} layer";
                    break;
                }
                case BodyMutation.RemoveLayer:
                {
                    int i = Pick(); var s = g.sections[i];
                    if (s.layers.Count < 2) return null;
                    int k = rng.Next(s.layers.Count);
                    s.layers.RemoveAt(k);
                    s.layers[s.layers.Count - 1].outer = 1f;   // the outer layer always reaches the surface (an inner gap is filled by the layer outside it)
                    what = $"section {i} loses a layer";
                    break;
                }
                case BodyMutation.ThickenLayer:
                {
                    int i = Pick(); var s = g.sections[i];
                    int k = rng.Next(s.layers.Count);
                    var l = s.layers[k];
                    if (k < s.layers.Count - 1)
                    {
                        float inner = k == 0 ? 0f : s.layers[k - 1].outer, next = s.layers[k + 1].outer;
                        l.outer = Mathf.Clamp(Mathf.Lerp(inner, l.outer, Rand(0.75f, 1.3f)), inner + 0.01f, next - 0.01f);
                    }
                    else if (rng.Next(2) == 0) l.fill = Mathf.Clamp(l.fill * Rand(0.75f, 1.3f), 0.0005f, 1f);
                    else l.cover = Mathf.Clamp(l.cover * Rand(0.8f, 1.25f), 0.05f, 1f);
                    what = $"section {i} layer {k} thickness changed";
                    break;
                }
                case BodyMutation.TraitChange:
                {
                    int ti = rng.Next(g.tissues.Count);
                    var t = g.tissues[ti];
                    what = $"{t.name}: " + MutateTrait(t, rng);
                    t.RecalculateDerived();
                    break;
                }
                case BodyMutation.NewTissue:
                {
                    int ti = rng.Next(g.tissues.Count);
                    var t = g.tissues[ti].Clone();
                    t.name = t.name + "'";
                    if (rng.Next(2) == 0) t.type = (TissueType)rng.Next(Enum.GetValues(typeof(TissueType)).Length);
                    MutateTrait(t, rng);
                    t.RecalculateDerived();
                    g.tissues.Add(t);
                    // Some layers made of the old tissue switch to the new one.
                    int i = Pick(); var s = g.sections[i];
                    foreach (int k in g.Subtree(i)) foreach (var l in g.sections[k].layers) if (l.tissue == ti) l.tissue = g.tissues.Count - 1;
                    what = $"new tissue {t.name} ({t.type}) from section {i} on";
                    break;
                }
                case BodyMutation.DuplicateBranch:
                {
                    if (n < 2) return null;
                    int i = 1 + rng.Next(n - 1);
                    var sub = g.Subtree(i);
                    if (n + sub.Count > 600) return null;
                    var s = g.sections[i];
                    var pivot = s.a;
                    var rot = Quaternion.AngleAxis(Rand(20f, 340f), g.sections[s.parent].Direction);
                    Copy(g, sub, v => pivot + rot * (v - pivot));
                    what = $"branch at section {i} duplicated ({sub.Count} sections)";
                    break;
                }
                case BodyMutation.MirrorRepeat:
                {
                    if (n < 2) return null;
                    int i = 1 + rng.Next(n - 1);
                    var sub = g.Subtree(i);
                    if (n + sub.Count > 600 || Mathf.Abs(g.sections[i].b.x - g.sections[i].a.x) < 1e-4f) return null;
                    Copy(g, sub, v => new Vector3(-v.x, v.y, v.z));
                    what = $"branch at section {i} mirrored left/right";
                    break;
                }
                case BodyMutation.RadialRepeat:
                {
                    if (n < 2) return null;
                    int i = 1 + rng.Next(n - 1);
                    var sub = g.Subtree(i);
                    int copies = 2 + rng.Next(3);
                    if (n + sub.Count * copies > 600) return null;
                    var axis = g.sections[g.sections[i].parent].Direction;
                    var pivot = g.sections[i].a;
                    for (int c = 1; c <= copies; c++)
                    {
                        var rot = Quaternion.AngleAxis(360f * c / (copies + 1), axis);
                        Copy(g, sub, v => pivot + rot * (v - pivot));
                    }
                    what = $"branch at section {i} repeated {copies + 1}× around its parent";
                    break;
                }
                case BodyMutation.OffspringSpacing:
                {
                    // How far offspring are put down (the only setting left that isn't tissue, Phase 20).
                    var f = g.Feature(FeatureKind.Offspring);
                    if (f == null) g.features.Add(f = new BodyFeature { kind = FeatureKind.Offspring, section = 0, size = 1f });
                    f.size = Mathf.Clamp(f.size * Rand(0.7f, 1.4f) + 0.05f, 0.1f, 50f);
                    what = $"offspring put down {f.size:0.0} m away";
                    break;
                }
                case BodyMutation.Flatten:
                {
                    int i = Pick(); var s = g.sections[i];
                    if (s.shape != SectionShape.Tube) return null;
                    s.aspect = Mathf.Clamp(s.aspect * Rand(0.6f, 1.8f), 1f, 12f);
                    if (s.aspect < 1.05f) s.aspect = 1f;
                    if (rng.Next(3) == 0) s.flatNormal = Vector3.Cross(s.Direction, RandomDir(rng)).normalized;
                    if (s.flatNormal.sqrMagnitude < 0.5f) s.flatNormal = Vector3.up;
                    what = $"section {i} ({s.label}) flatness {s.aspect:0.0}";
                    break;
                }
            }
            return g.Buildable ? g : null;
        }

        static string MutateTrait(Tissue t, System.Random rng)
        {
            float F() => 0.8f + 0.45f * (float)rng.NextDouble();
            float Step() => rng.Next(2) == 0 ? 0.05f : -0.05f;   // up or down, so a trait can be lost as well as gained
            switch (rng.Next(17))
            {
                case 0: t.density *= F(); return "density";
                case 1: t.hardness *= F(); return "hardness";
                case 2: t.toughness *= F(); return "toughness";
                case 3: t.elasticity = Mathf.Max(0.001f, t.elasticity * F()); return "elasticity";
                case 4: t.tensileStrength = Mathf.Max(0.01f, t.tensileStrength * F()); return "tensile strength";
                case 5: t.grip = Mathf.Clamp01(t.grip * F()); return "grip";
                case 6: t.insulation = Mathf.Clamp01(t.insulation * F() + 0.03f); return "insulation";
                case 7: t.buoyancy = Mathf.Clamp01(t.buoyancy * F() + 0.03f); return "buoyancy";
                case 8: t.slickness = Mathf.Clamp01(t.slickness * F() + 0.03f); return "slickness";
                case 9: t.elasticStorage = Mathf.Max(0f, t.elasticStorage * F() + 5f); return "stored elastic energy";
                case 10: t.contractility = Mathf.Clamp(t.contractility * F() + 0.05f, 0f, 2f); return "contractility";
                case 11: t.waterBreathing = Mathf.Clamp01(t.waterBreathing * F() + 0.05f); return "water breathing";
                case 12: t.intake = Mathf.Clamp01(t.intake * F() + Step()); return "intake";
                case 13: t.SetSense(Sense.Light, Mathf.Clamp01(t.GetSense(Sense.Light) * F() + Step())); return "sight";
                case 14:
                {
                    // Its colour as an outer layer (Phase 20: the only colour that evolves). It starts from the colour its properties give.
                    if (t.hue < 0f) { Color.RGBToHSV(PropertyColour.OfTissue(t), out float h0, out _, out float v0); t.hue = h0; t.shade = v0; }
                    t.hue = Mathf.Repeat(t.hue + ((float)rng.NextDouble() - 0.5f) * 0.08f, 1f);
                    t.shade = Mathf.Clamp01(t.shade + ((float)rng.NextDouble() - 0.5f) * 0.12f);
                    return "outer colour";
                }
                case 15: t.storage = Mathf.Clamp01(t.storage * F() + Step()); return "storage";
                default: t.lifespanDays = Mathf.Max(5f, t.lifespanDays * F()); return "lifespan";
            }
        }

        static Vector3 RandomDir(System.Random rng)
        {
            var v = new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f);
            return v.sqrMagnitude < 1e-6f ? Vector3.up : v.normalized;
        }

        static bool Ordered(Section s)
        {
            float inner = 0f;
            foreach (var l in s.layers) { if (l.outer <= inner + 1e-5f) return false; inner = l.outer; }
            return Mathf.Abs(inner - 1f) < 1e-4f;
        }

        // ---------------- Graph surgery ----------------

        /// <summary>Lengthens section i by factor f; everything growing from it moves with its far end.</summary>
        public static void ScaleSubtree(BodyGraph g, int i, float f)
        {
            var s = g.sections[i];
            var newB = s.a + (s.b - s.a) * f;
            var shift = newB - s.b;
            var sub = g.Subtree(i);
            foreach (int k in sub)
            {
                if (k == i) continue;
                var c = g.sections[k];
                // Children attached part-way along move by their share of the stretch.
                float t = k == i ? 1f : AttachShare(g, k, i);
                c.a += shift * t; c.b += shift * t;
            }
            s.b = newB;
        }

        static float AttachShare(BodyGraph g, int k, int i)
        {
            int x = k;
            while (g.sections[x].parent != i && g.sections[x].parent >= 0) x = g.sections[x].parent;
            return g.sections[x].parent == i ? g.sections[x].attach : 1f;
        }

        /// <summary>Splits section i at fraction t into two sections joined by a joint.</summary>
        public static void Split(BodyGraph g, int i, float t, JointKind kind, float maxBend)
        {
            var s = g.sections[i];
            var mid = Vector3.Lerp(s.a, s.b, t);
            float rm = s.RadiusAt(t);
            var tail = s.Clone();
            tail.parent = i; tail.attach = 1f; tail.a = mid; tail.r0 = rm;
            tail.joint = new SectionJoint { kind = kind, maxBend = maxBend, axis = Vector3.Cross(s.Direction, Vector3.up).sqrMagnitude > 1e-6f ? Vector3.Cross(s.Direction, Vector3.up).normalized : Vector3.right };
            s.b = mid; s.r1 = rm;
            // Insert right after i, and re-point i's old children (and features) beyond t to the tail.
            Insert(g, i + 1, tail);
            int ti = i + 1;
            for (int k = ti + 1; k < g.sections.Count; k++)
            {
                var c = g.sections[k];
                if (c.parent != i) continue;
                if (c.attach >= t) { c.parent = ti; c.attach = (c.attach - t) / Mathf.Max(1e-4f, 1f - t); }
                else c.attach = c.attach / Mathf.Max(1e-4f, t);
            }
        }

        /// <summary>Inserts a section at index <paramref name="at"/>, fixing every parent and feature index.</summary>
        static void Insert(BodyGraph g, int at, Section s)
        {
            foreach (var c in g.sections) if (c.parent >= at) c.parent++;
            foreach (var f in g.features) if (f.section >= at) f.section++;
            g.sections.Insert(at, s);
        }

        static void Remove(BodyGraph g, List<int> sub)
        {
            var gone = new HashSet<int>(sub);
            var map = new int[g.sections.Count];
            var keep = new List<Section>();
            for (int i = 0; i < g.sections.Count; i++)
            {
                if (gone.Contains(i)) { map[i] = -1; continue; }
                map[i] = keep.Count;
                keep.Add(g.sections[i]);
            }
            foreach (var s in keep) if (s.parent >= 0) s.parent = map[s.parent];
            g.sections = keep;
            var fs = new List<BodyFeature>();
            foreach (var f in g.features) if (map[f.section] >= 0) { f.section = map[f.section]; fs.Add(f); }
            g.features = fs;
        }

        /// <summary>Copies a subtree (moved by <paramref name="move"/>) onto the same parent.</summary>
        static void Copy(BodyGraph g, List<int> sub, Func<Vector3, Vector3> move)
        {
            var map = new Dictionary<int, int>();
            foreach (int k in sub)
            {
                var c = g.sections[k].Clone();
                if (map.TryGetValue(c.parent, out int np)) c.parent = np;
                c.a = move(c.a); c.b = move(c.b);
                map[k] = g.Add(c);
            }
        }
    }
}
