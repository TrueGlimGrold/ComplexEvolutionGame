using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Evolution.Body;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.BodyEditing
{
    /// <summary>
    /// Everything the Body Editor (designer tool 2) can do to a body, without any UI: add sections (lines from a point on a
    /// parent section to a new end point), move their ends, set their shape and thickness, put joints at their bases, and fill
    /// the rings between the lines drawn across a section with tissues. Undo, mirror symmetry, saving and loading.
    /// A body is the game's own <see cref="BodyGraph"/>, so what is designed here is exactly what the trials and the
    /// simulation use.
    /// </summary>
    public class BodyEditSession
    {
        public BodyGraph body;
        public string designName = "New Body";
        public bool dirty;
        /// <summary>Edits to a section are copied to its mirror image across x = 0 (left/right symmetry).</summary>
        public bool symmetry = true;
        public event Action Changed;

        public BodyEditSession(BodyGraph g, string name) { body = g; designName = name; body?.Reattach(); }   // parts always hang together

        // ---------------- Starting bodies ----------------

        public static readonly string[] Starters = { "One section", "Worm", "Four legs", "Glider", "Default creature", "Default tree" };

        public static BodyEditSession Start(string starter) => new BodyEditSession(starter switch
        {
            "Worm" => Worm(),
            "Four legs" => FourLegs(),
            "Glider" => Glider(),
            "Default creature" => BodyConvert.DefaultCreature(),
            "Default tree" => BodyConvert.DefaultTree(),
            _ => OneSection(),
        }, starter);

        static (int muscle, int skin) BasicTissues(BodyGraph g)
        {
            return (g.AddTissue(TissueDefaults.Muscle()), g.AddTissue(TissueDefaults.Skin()));
        }

        static void Fill(Section s, int muscle, int skin, float split = 0.75f)
        {
            s.layers.Clear();
            s.layers.Add(new SectionLayer { tissue = muscle, outer = split });
            s.layers.Add(new SectionLayer { tissue = skin, outer = 1f });
        }

        public static BodyGraph OneSection()
        {
            var g = new BodyGraph { name = "One section" };
            var (m, k) = BasicTissues(g);
            var s = new Section { a = new Vector3(0f, 0.05f, -0.15f), b = new Vector3(0f, 0.05f, 0.15f), r0 = 0.04f, r1 = 0.04f, label = BodyConvert.Segment };
            Fill(s, m, k);
            g.Add(s);
            return g;
        }

        /// <summary>Six segments in a row, each bending at a hinge from the one behind; a gut-lined mouth at the front.</summary>
        public static BodyGraph Worm()
        {
            var g = new BodyGraph { name = "Worm" };
            var (m, k) = BasicTissues(g);
            int gut = g.AddTissue(TissueDefaults.Gut());
            const int n = 6; const float len = 0.06f, r = 0.02f;
            for (int i = 0; i < n; i++)
            {
                var s = new Section
                {
                    parent = i - 1, attach = 1f, a = new Vector3(0f, r, i * len), b = new Vector3(0f, r, (i + 1) * len), r0 = r, r1 = r,
                    label = BodyConvert.Segment,
                    joint = i == 0 ? new SectionJoint() : new SectionJoint { kind = JointKind.Hinge, maxBend = 40f, axis = Vector3.up },
                };
                s.layers.Add(new SectionLayer { tissue = gut, outer = 0.35f });
                s.layers.Add(new SectionLayer { tissue = m, outer = 0.85f });
                s.layers.Add(new SectionLayer { tissue = k, outer = 1f });
                g.Add(s);
            }
            g.features.Add(new BodyFeature { kind = FeatureKind.Mouth, section = n - 1, size = 0.6f, value = 0.3f });
            g.features.Add(new BodyFeature { kind = FeatureKind.Eyes, section = n - 1, size = 0.004f, value = 0.5f });
            return g;
        }

        /// <summary>A trunk with a head and four two-part legs (ball hips, hinge knees), muscle inside, bone at the core.</summary>
        public static BodyGraph FourLegs()
        {
            var g = new BodyGraph { name = "Four legs" };
            var (m, k) = BasicTissues(g);
            int bone = g.AddTissue(TissueDefaults.Bone()), gut = g.AddTissue(TissueDefaults.Gut());
            void Limb(Section s) { s.layers.Add(new SectionLayer { tissue = bone, outer = 0.3f }); s.layers.Add(new SectionLayer { tissue = m, outer = 0.85f }); s.layers.Add(new SectionLayer { tissue = k }); }
            float hip = 0.22f;
            var trunk = new Section { a = new Vector3(0f, hip, -0.15f), b = new Vector3(0f, hip, 0.15f), r0 = 0.06f, r1 = 0.06f, label = BodyConvert.Segment };
            trunk.layers.Add(new SectionLayer { tissue = gut, outer = 0.4f }); trunk.layers.Add(new SectionLayer { tissue = m, outer = 0.85f }); trunk.layers.Add(new SectionLayer { tissue = k });
            g.Add(trunk);
            var head = new Section { shape = SectionShape.Blob, parent = 0, attach = 1f, a = new Vector3(0f, hip, 0.15f), b = new Vector3(0f, hip + 0.03f, 0.22f), r0 = 0.05f, label = BodyConvert.Segment,
                joint = new SectionJoint { kind = JointKind.Ball, maxBend = 40f } };
            head.layers.Add(new SectionLayer { tissue = gut, outer = 0.4f }); head.layers.Add(new SectionLayer { tissue = m, outer = 0.8f }); head.layers.Add(new SectionLayer { tissue = k });
            g.Add(head);
            foreach (float z in new[] { -0.13f, 0.13f })
            foreach (float x in new[] { -1f, 1f })
            {
                float t = (z + 0.15f) / 0.3f;
                var top = new Section { parent = 0, attach = t, a = new Vector3(x * 0.05f, hip, z), b = new Vector3(x * 0.07f, hip * 0.5f, z), r0 = 0.018f, r1 = 0.015f, label = BodyConvert.Limb,
                    joint = new SectionJoint { kind = JointKind.Ball, maxBend = 60f } };
                Limb(top); int ti = g.Add(top);
                var low = new Section { parent = ti, attach = 1f, a = top.b, b = new Vector3(x * 0.07f, 0.01f, z), r0 = 0.014f, r1 = 0.01f, label = BodyConvert.Limb,
                    joint = new SectionJoint { kind = JointKind.Hinge, maxBend = 80f, axis = Vector3.right } };
                Limb(low); g.Add(low);
            }
            g.features.Add(new BodyFeature { kind = FeatureKind.Mouth, section = 1, size = 0.5f, value = 0.5f });
            g.features.Add(new BodyFeature { kind = FeatureKind.Eyes, section = 1, size = 0.008f, value = 0.6f });
            g.features.Add(new BodyFeature { kind = FeatureKind.Brain, section = 1, size = 0.01f });
            return g;
        }

        /// <summary>A light body with two wide, flat wings on ball joints and a flat tail.</summary>
        public static BodyGraph Glider()
        {
            var g = new BodyGraph { name = "Glider" };
            var skin = TissueDefaults.Skin(); skin.density = 300f; skin.RecalculateDerived();
            var muscle = TissueDefaults.Muscle(); muscle.density = 500f; muscle.RecalculateDerived();
            int si = g.AddTissue(skin), mi = g.AddTissue(muscle);
            void L(Section s) { s.layers.Add(new SectionLayer { tissue = mi, outer = 0.6f }); s.layers.Add(new SectionLayer { tissue = si }); }
            var body = new Section { a = new Vector3(0f, 0.05f, 0f), b = new Vector3(0f, 0.05f, 0.8f), r0 = 0.03f, r1 = 0.03f, label = BodyConvert.Segment };
            L(body); g.Add(body);
            var head = new Section { shape = SectionShape.Blob, parent = 0, attach = 1f, a = new Vector3(0f, 0.05f, 0.8f), b = new Vector3(0f, 0.05f, 0.86f), r0 = 0.06f, label = BodyConvert.Segment };
            L(head); g.Add(head);
            foreach (float side in new[] { -1f, 1f })
            {
                var w = new Section { parent = 0, attach = 0.5f, a = new Vector3(side * 0.03f, 0.05f, 0.4f), b = new Vector3(side * 0.6f, 0.05f, 0.4f), r0 = 0.0175f, r1 = 0.0175f,
                    aspect = 10f, flatNormal = Vector3.up, label = BodyConvert.Limb, joint = new SectionJoint { kind = JointKind.Ball, maxBend = 50f } };
                L(w); g.Add(w);
                var tail = new Section { parent = 0, attach = 0.05f, a = new Vector3(side * 0.03f, 0.05f, 0.04f), b = new Vector3(side * 0.22f, 0.05f, 0.04f), r0 = 0.0125f, r1 = 0.0125f,
                    aspect = 6f, flatNormal = Vector3.up, label = BodyConvert.Limb };
                L(tail); g.Add(tail);
            }
            return g;
        }

        // ---------------- Undo ----------------

        public const int UndoSteps = 40;
        readonly List<BodyGraph> _undo = new List<BodyGraph>(), _redo = new List<BodyGraph>();
        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;

        /// <summary>Call before an edit (once per drag or typed field) so it can be undone as one step.</summary>
        public void BeginChange()
        {
            _undo.Add(body.Clone());
            if (_undo.Count > UndoSteps) _undo.RemoveAt(0);
            _redo.Clear();
        }

        public bool Undo()
        {
            if (_undo.Count == 0) return false;
            _redo.Add(body.Clone());
            body = _undo[_undo.Count - 1]; _undo.RemoveAt(_undo.Count - 1);
            Notify(); return true;
        }

        public bool Redo()
        {
            if (_redo.Count == 0) return false;
            _undo.Add(body.Clone());
            body = _redo[_redo.Count - 1]; _redo.RemoveAt(_redo.Count - 1);
            Notify(); return true;
        }

        public void Notify() { body.Reattach(); dirty = true; _stats = null; _problemDone = false; Changed?.Invoke(); }

        // ---------------- Measuring ----------------

        BodyStats _stats;
        string _problem;
        bool _problemDone;

        /// <summary>Null if the body can be built, otherwise what is wrong (from the game's own check).</summary>
        public string Problem { get { if (!_problemDone) { _problem = body.Problem(); _problemDone = true; } return _problem; } }

        /// <summary>The game's measurements of the body (null while it can't be built).</summary>
        public BodyStats Stats { get { if (_stats == null && Problem == null) _stats = BodyMeasure.Measure(body); return _stats; } }

        /// <summary>Plain-language notes on why the body may not do what the designer wants.</summary>
        public List<string> Advice()
        {
            var list = new List<string>();
            var st = Stats;
            if (st == null) return list;
            if (body.JointCount == 0) list.Add("No joints: nothing can bend, so it can't move. Give a section a joint at its base.");
            else if (st.poweredJoints == 0) list.Add("No joint has pulling tissue (muscle, or tissue with contractility) crossing it, so it can't move.");
            if (st.anchored) list.Add("It is anchored (anchor gene above 0.5 with soil-absorbing tissue in the ground): it can't move.");
            if (!st.canEat && st.lightCapture <= 0f && st.soilUptake <= 0f) list.Add("It has no way to get energy: add a mouth on a section with gut tissue, or light-catching tissue outside.");
            if (st.gutAnywhere > 0f && !st.canEat) list.Add("It has gut tissue but no mouth on a section with gut: add a Mouth there to eat.");
            if (body.Feature(FeatureKind.Eyes) == null && body.Feature(FeatureKind.Nose) == null) list.Add("No eyes or nose: it can only find things by touch.");
            return list;
        }

        // ---------------- Sections ----------------

        public Section S(int i) => body.sections[i];

        static Vector3 Mirror(Vector3 v) => new Vector3(-v.x, v.y, v.z);
        const float TwinEps = 1e-3f;

        /// <summary>The section that is this one's mirror image across x = 0 (-1 if none, or if it lies on the middle line).</summary>
        public int Twin(int i)
        {
            if (i < 0 || i >= body.sections.Count) return -1;
            var s = S(i);
            if (Mathf.Abs(s.a.x) < TwinEps && Mathf.Abs(s.b.x) < TwinEps) return -1;
            for (int j = 0; j < body.sections.Count; j++)
            {
                if (j == i) continue;
                var o = S(j);
                if ((o.a - Mirror(s.a)).sqrMagnitude < TwinEps * TwinEps && (o.b - Mirror(s.b)).sqrMagnitude < TwinEps * TwinEps) return j;
            }
            return -1;
        }

        /// <summary>
        /// Draws a new section from a point on <paramref name="parent"/> (fraction <paramref name="attach"/> along it) to
        /// <paramref name="end"/>. It starts with the parent's tissue rings, a bit thinner, fused (no joint) until one is chosen.
        /// With symmetry on, a section drawn off the middle gets its mirror image too. Returns the new section's index.
        /// </summary>
        public int AddSection(int parent, float attach, Vector3 end, SectionShape shape = SectionShape.Tube)
        {
            int i = AddOne(parent, attach, end, shape);
            if (symmetry && parent >= 0)
            {
                var s = S(i);
                if (Mathf.Abs(s.a.x) > TwinEps || Mathf.Abs(s.b.x) > TwinEps)
                {
                    int tp = Mathf.Abs(S(parent).a.x) < TwinEps && Mathf.Abs(S(parent).b.x) < TwinEps ? parent : Twin(parent);
                    if (tp >= 0)
                    {
                        float tAttach = tp == parent ? attach : attach;
                        var m = AddOne(tp, tAttach, Mirror(end), shape);
                        S(m).a = Mirror(s.a);   // exact mirror, so the two stay twins
                    }
                }
            }
            Notify();
            return i;
        }

        int AddOne(int parent, float attach, Vector3 end, SectionShape shape)
        {
            var s = new Section { shape = shape, label = parent < 0 ? BodyConvert.Segment : BodyConvert.Limb };
            if (parent < 0)
            {
                s.a = end - Vector3.forward * 0.1f; s.b = end; s.r0 = s.r1 = 0.03f;
                int m = body.AddTissue(TissueDefaults.Muscle()), k = body.AddTissue(TissueDefaults.Skin());
                Fill(s, m, k);
                body.sections.Insert(0, s);
                return 0;
            }
            var p = S(parent);
            s.parent = parent;
            s.attach = Mathf.Clamp01(attach);
            s.a = body.PointOn(parent, s.attach);
            s.b = end;
            float pr = Mathf.Max(BodyGraph.MinRadius * 4f, p.RadiusAt(s.attach) * 0.7f);
            s.r0 = pr; s.r1 = shape == SectionShape.Cone ? pr : pr * 0.8f;
            if (shape == SectionShape.Blob) s.r0 = Mathf.Max(pr, s.Length * 0.5f);
            s.layers = p.layers.ConvertAll(l => l.Clone());
            s.appearsAt = p.appearsAt;
            return body.Add(s);
        }

        /// <summary>Removes a section and everything growing from it (and its mirror image, with symmetry on).</summary>
        public void Delete(int i)
        {
            if (i <= 0 || i >= body.sections.Count) return;   // the root stays: a body needs one section
            int twin = symmetry ? Twin(i) : -1;
            var gone = new HashSet<int>(body.Subtree(i));
            if (twin > 0) foreach (int k in body.Subtree(twin)) gone.Add(k);
            var map = new int[body.sections.Count];
            var keep = new List<Section>();
            for (int k = 0; k < body.sections.Count; k++)
            {
                if (gone.Contains(k)) { map[k] = -1; continue; }
                map[k] = keep.Count; keep.Add(S(k));
            }
            foreach (var s in keep) if (s.parent >= 0) s.parent = map[s.parent];
            body.sections = keep;
            body.features.RemoveAll(f => map[f.section] < 0);
            foreach (var f in body.features) f.section = map[f.section];
            Notify();
        }

        /// <summary>Copies a section and what grows from it to the other side (mirror image across x = 0).</summary>
        public int MirrorCopy(int i)
        {
            if (i <= 0 || Twin(i) >= 0) return -1;
            var sub = body.Subtree(i);
            var map = new Dictionary<int, int>();
            foreach (int k in sub)
            {
                var c = S(k).Clone();
                c.a = Mirror(c.a); c.b = Mirror(c.b);
                c.flatNormal = Mirror(c.flatNormal);
                c.joint.axis = new Vector3(c.joint.axis.x, -c.joint.axis.y, -c.joint.axis.z);
                if (k == i) { int tp = Twin(c.parent); if (tp >= 0) c.parent = tp; }
                else c.parent = map[c.parent];
                map[k] = body.Add(c);
            }
            foreach (var f in body.features.Where(f => map.ContainsKey(f.section)).ToList())
            { var c = f.Clone(); c.section = map[f.section]; body.features.Add(c); }
            Notify();
            return map[i];
        }

        /// <summary>
        /// Moves a section's end. Moving B drags along everything that grows from the section (each child keeps its place
        /// along it). Moving A of a section that grows from another slides its base along the parent instead (to the
        /// nearest point on it); moving A of the root section just moves it.
        /// </summary>
        public void MoveEnd(int i, bool endB, Vector3 to)
        {
            int t = symmetry ? Twin(i) : -1;   // found before the move: twins are matched by position
            MoveOne(i, endB, to);
            if (t >= 0) MoveOne(t, endB, Mirror(to));
            Notify();
        }

        void MoveOne(int i, bool endB, Vector3 to)
        {
            var s = S(i);
            if (endB) s.b = to;
            else if (s.parent < 0) s.a = to;
            else
            {
                s.attach = NearestOn(s.parent, to);
                var na = body.PointOn(s.parent, s.attach);
                var d = na - s.a;
                Translate(body.Subtree(i), d, i);
                s.a = na;
            }
            FollowChildren(i);
        }

        /// <summary>Re-seats every section growing from <paramref name="i"/> at its place along it, moving its subtree with it.</summary>
        public void FollowChildren(int i)
        {
            foreach (int c in body.Children(i).ToList())
            {
                var cs = S(c);
                var na = body.PointOn(i, cs.attach);
                var d = na - cs.a;
                if (d.sqrMagnitude < 1e-14f) continue;
                Translate(body.Subtree(c), d, -1);
            }
        }

        void Translate(List<int> ids, Vector3 d, int skipA)
        {
            foreach (int k in ids)
            {
                var s = S(k);
                if (k != skipA) s.a += d;
                s.b += d;
            }
        }

        public float NearestOn(int i, Vector3 p)
        {
            var s = S(i);
            if (s.shape == SectionShape.Blob) return 1f;
            var ab = s.b - s.a;
            return Mathf.Clamp01(Vector3.Dot(p - s.a, ab) / Mathf.Max(1e-9f, ab.sqrMagnitude));
        }

        /// <summary>Changes one section (and its mirror image): the action gets the section and whether it is the twin.</summary>
        public void Edit(int i, Action<Section, bool> change)
        {
            int t = symmetry ? Twin(i) : -1;
            change(S(i), false);
            FollowChildren(i);
            if (t >= 0) { change(S(t), true); FollowChildren(t); }
            Notify();
        }

        public void SetShape(int i, SectionShape shape) => Edit(i, (s, _) =>
        {
            s.shape = shape;
            if (shape == SectionShape.Blob && s.r0 < s.Length * 0.3f) s.r0 = Mathf.Max(BodyGraph.MinRadius, s.Length * 0.5f);
        });

        public void SetRadii(int i, float r0, float r1) => Edit(i, (s, _) =>
        {
            s.r0 = Mathf.Clamp(r0, BodyGraph.MinRadius, 5f);
            s.r1 = Mathf.Clamp(r1, BodyGraph.MinRadius, 5f);
        });

        public void SetFlat(int i, float aspect, Vector3 normal) => Edit(i, (s, twin) =>
        {
            s.aspect = Mathf.Clamp(aspect, 1f, 40f);
            s.flatNormal = twin ? Mirror(normal) : normal;
        });

        /// <summary>Joint at the base of a section (where it meets its parent). Fused = no joint.</summary>
        public void SetJoint(int i, JointKind kind, float maxBend, float bendLength, Vector3 axis)
        {
            if (S(i).parent < 0) return;   // the root has nothing to bend against
            Edit(i, (s, twin) =>
            {
                s.joint.kind = kind;
                s.joint.maxBend = Mathf.Clamp(maxBend, 1f, 180f);
                s.joint.bendLength = Mathf.Clamp(bendLength, 0.1f, 10f);
                var ax = axis.sqrMagnitude > 1e-8f ? axis.normalized : Vector3.right;
                s.joint.axis = twin ? new Vector3(ax.x, -ax.y, -ax.z) : ax;
            });
        }

        /// <summary>Splits a section in two at fraction t with a joint between the halves (to put a knee in a straight leg).</summary>
        public int SplitAt(int i, float t, JointKind joint = JointKind.Hinge)
        {
            int twin = symmetry ? Twin(i) : -1;
            var twinSection = twin >= 0 ? S(twin) : null;
            int r = SplitOne(i, t, joint);
            var made = r >= 0 ? S(r) : null;
            // Splitting reorders sections, so the twin is found again by reference.
            if (twinSection != null) SplitOne(body.sections.IndexOf(twinSection), t, joint);
            Notify();
            return made != null ? body.sections.IndexOf(made) : -1;
        }

        int SplitOne(int i, float t, JointKind joint)
        {
            var s = S(i);
            if (s.shape == SectionShape.Blob) return -1;
            t = Mathf.Clamp(t, 0.1f, 0.9f);
            var mid = Vector3.Lerp(s.a, s.b, t);
            float rm = s.RadiusAt(t);
            var tail = s.Clone();
            tail.parent = i; tail.attach = 1f; tail.a = mid; tail.r0 = Mathf.Max(BodyGraph.MinRadius, rm);
            tail.joint = new SectionJoint { kind = joint, maxBend = 70f, axis = Vector3.right };
            var oldB = s.b;
            s.b = mid;
            if (s.shape == SectionShape.Cone) { s.shape = SectionShape.Tube; s.r1 = rm; } else s.r1 = rm;
            // Children further along than t move to the new half; the rest stay, re-measured along the shorter first half.
            int ni = body.Add(tail);
            foreach (int c in body.Children(i).ToList())
            {
                if (c == ni) continue;
                var cs = S(c);
                if (cs.attach > t) { cs.parent = ni; cs.attach = (cs.attach - t) / (1f - t); }
                else cs.attach = cs.attach / t;
            }
            // Keep parents before children: the new section went to the end, so any moved child with a lower index must follow it.
            Reorder();
            return body.sections.IndexOf(tail);
        }

        /// <summary>Puts sections back in an order where every parent comes before its children (fixing features too).</summary>
        void Reorder()
        {
            int n = body.sections.Count;
            var order = new List<int>();
            var placed = new bool[n];
            void Place(int k)
            {
                if (placed[k]) return;
                if (S(k).parent >= 0) Place(S(k).parent);
                placed[k] = true; order.Add(k);
            }
            for (int k = 0; k < n; k++) Place(k);
            var map = new int[n];
            for (int k = 0; k < n; k++) map[order[k]] = k;
            var list = order.Select(k => S(k)).ToList();
            foreach (var s in list) if (s.parent >= 0) s.parent = map[s.parent];
            body.sections = list;
            foreach (var f in body.features) f.section = map[f.section];
        }

        // ---------------- Tissue rings ----------------

        /// <summary>
        /// The lines drawn across a section: the radii (fractions of its radius) where one tissue ring ends and the next
        /// starts, inside out. Ring k lies between line k-1 (0 for the first) and line k (1 for the last, the surface).
        /// </summary>
        public static float[] Lines(Section s) => s.layers.Take(s.layers.Count - 1).Select(l => l.outer).ToArray();

        /// <summary>Draws a new line across ring k at fraction r of the radius, splitting it into two rings of the same tissue.</summary>
        public void AddLine(int i, float r) => EditRings(i, s =>
        {
            float inner = 0f;
            for (int k = 0; k < s.layers.Count; k++)
            {
                var l = s.layers[k];
                if (r > inner + 0.01f && r < l.outer - 0.01f)
                {
                    var c = l.Clone(); c.outer = r;
                    s.layers.Insert(k, c);
                    return;
                }
                inner = l.outer;
            }
        });

        /// <summary>Moves line k (between ring k and ring k+1), keeping every ring at least 2% of the radius thick.</summary>
        public void MoveLine(int i, int k, float r) => EditRings(i, s =>
        {
            if (k < 0 || k >= s.layers.Count - 1) return;
            float lo = (k == 0 ? 0f : s.layers[k - 1].outer) + 0.02f, hi = s.layers[k + 1].outer - 0.02f;
            s.layers[k].outer = Mathf.Clamp(r, lo, Mathf.Max(lo, hi));
        });

        /// <summary>Removes line k: rings k and k+1 become one, of the outer ring's tissue.</summary>
        public void RemoveLine(int i, int k) => EditRings(i, s =>
        {
            if (k < 0 || k >= s.layers.Count - 1) return;
            s.layers.RemoveAt(k);
        });

        /// <summary>Fills ring k with tissue t (an index into the body's tissue list).</summary>
        public void SetRingTissue(int i, int k, int t) => EditRings(i, s => { if (k >= 0 && k < s.layers.Count && t >= 0 && t < body.tissues.Count) s.layers[k].tissue = t; });

        public void SetRingFill(int i, int k, float fill, float cover) => EditRings(i, s =>
        {
            if (k < 0 || k >= s.layers.Count) return;
            s.layers[k].fill = Mathf.Clamp(fill, 0.001f, 1f);
            s.layers[k].cover = Mathf.Clamp(cover, 0.01f, 1f);
        });

        void EditRings(int i, Action<Section> change)
        {
            int t = symmetry ? Twin(i) : -1;
            change(S(i));
            if (t >= 0) S(t).layers = S(i).layers.ConvertAll(l => l.Clone());
            Notify();
        }

        /// <summary>Gives other sections the same rings as this one: its mirror image, everything growing from it, or the whole body.</summary>
        public int CopyRingsTo(int i, bool subtree, bool all)
        {
            var src = S(i).layers;
            var targets = all ? Enumerable.Range(0, body.sections.Count) : subtree ? body.Subtree(i) : Enumerable.Empty<int>();
            int n = 0;
            foreach (int k in targets) if (k != i) { S(k).layers = src.ConvertAll(l => l.Clone()); n++; }
            Notify();
            return n;
        }

        // ---------------- Tissues ----------------

        public static readonly (string name, Func<Tissue> make)[] TissuePresets =
        {
            ("Muscle", TissueDefaults.Muscle), ("Skin", TissueDefaults.Skin), ("Bone", TissueDefaults.Bone), ("Cartilage", TissueDefaults.Cartilage),
            ("Fat", TissueDefaults.Fat), ("Chitin", TissueDefaults.Chitin), ("Gut", TissueDefaults.Gut), ("Leaves", TissueDefaults.Leaves),
            ("Bark", TissueDefaults.Bark), ("Roots", TissueDefaults.Roots),
        };

        /// <summary>Adds a tissue to the body's list (a fresh copy, so editing it changes nothing else). Returns its index.</summary>
        public int AddTissue(Tissue t)
        {
            t.name = UniqueTissueName(string.IsNullOrEmpty(t.name) ? t.type.ToString() : t.name);
            body.tissues.Add(t);
            Notify();
            return body.tissues.Count - 1;
        }

        public string UniqueTissueName(string wanted)
        {
            string n = wanted; int k = 2;
            while (body.tissues.Any(x => x.name == n)) n = $"{wanted} {k++}";
            return n;
        }

        public int TissueUses(int t) => body.sections.Sum(s => s.layers.Count(l => l.tissue == t));

        /// <summary>Removes a tissue nobody uses (false if some ring still uses it).</summary>
        public bool RemoveTissue(int t)
        {
            if (t < 0 || t >= body.tissues.Count || TissueUses(t) > 0 || body.tissues.Count <= 1) return false;
            body.tissues.RemoveAt(t);
            foreach (var s in body.sections) foreach (var l in s.layers) if (l.tissue > t) l.tissue--;
            foreach (var f in body.features) if (f.tissue > t) f.tissue--; else if (f.tissue == t) f.tissue = -1;
            Notify();
            return true;
        }

        /// <summary>After a tissue's values are changed: recompute what they cost and give.</summary>
        public void TissueChanged(int t) { body.tissues[t].RecalculateDerived(); Notify(); }

        // ---------------- Features ----------------

        public BodyFeature FeatureOn(int section, FeatureKind k) => body.features.Find(f => f.section == section && f.kind == k);

        /// <summary>Adds (or moves here) an organ or body chemistry feature on a section, with sensible starting values.</summary>
        public BodyFeature SetFeature(int section, FeatureKind k, bool on)
        {
            var f = FeatureOn(section, k);
            if (!on) { if (f != null) body.features.Remove(f); Notify(); return null; }
            if (f == null)
            {
                bool single = k == FeatureKind.Heart || k == FeatureKind.Brain || k == FeatureKind.Offspring;
                if (single) body.features.RemoveAll(x => x.kind == k);
                float r = S(section).MaxRadius;
                f = new BodyFeature { kind = k, section = section };
                switch (k)
                {
                    case FeatureKind.Mouth: f.size = 0.5f; f.value = 0.5f; break;
                    case FeatureKind.Eyes: f.size = Mathf.Max(0.001f, r * 0.2f); f.value = 0.5f; break;
                    case FeatureKind.Nose: f.size = Mathf.Max(0.001f, r * 0.15f); break;
                    case FeatureKind.Heart: f.size = 1f; break;
                    case FeatureKind.Brain: f.size = 0.01f; break;
                    case FeatureKind.Offspring: f.size = 2f; break;
                    default: f.value = 0.5f; break;
                }
                body.features.Add(f);
            }
            Notify();
            return f;
        }

        // ---------------- Saving ----------------

        public static string Folder =>
            Application.isEditor ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Bodies", "Designs"))
                                 : Path.Combine(Application.persistentDataPath, "Bodies", "Designs");

        public static string SafeName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim();
            return name.Length == 0 ? "Body" : name;
        }

        static string PathFor(string name) => Path.Combine(Folder, SafeName(name) + ".body.json");

        public string Save()
        {
            Directory.CreateDirectory(Folder);
            body.name = designName;
            string path = PathFor(designName);
            File.WriteAllText(path, JsonUtility.ToJson(body, true));
            dirty = false;
            return path;
        }

        public static BodyEditSession Load(string name)
        {
            string path = PathFor(name);
            if (!File.Exists(path)) return null;
            var g = JsonUtility.FromJson<BodyGraph>(File.ReadAllText(path));
            if (g == null) return null;
            foreach (var t in g.tissues) t.RecalculateDerived();
            return new BodyEditSession(g, name);
        }

        public static List<string> List()
        {
            if (!Directory.Exists(Folder)) return new List<string>();
            return Directory.GetFiles(Folder, "*.body.json").Select(p => Path.GetFileName(p).Replace(".body.json", "")).OrderBy(n => n).ToList();
        }

        public static bool Delete(string name) { string p = PathFor(name); if (!File.Exists(p)) return false; File.Delete(p); return true; }

        public string Summary()
        {
            var st = Stats;
            if (st == null) return $"{body.sections.Count} sections — can't be built yet: {Problem}";
            return $"{body.sections.Count} sections, {body.JointCount} joints ({st.poweredJoints} with muscle), {body.tissues.Count} tissues, " +
                   $"{st.mass * 1000f:0} g, {BodyStats.KindName(st.Kind)}";
        }
    }
}
