using System.Collections.Generic;
using Evolution.Body;
using Evolution.Body.Trials;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.BodyEditing
{
    /// <summary>
    /// Draws a body for the Body Editor. Each section is drawn as its tissue rings: with the cut-away on, a wedge of each outer
    /// ring is taken out so the rings inside show, like a cut onion. Sections are grouped into the same rigid parts the
    /// trials use (everything between joints moves together), so a trial's recorded clip can be played on the drawing.
    /// </summary>
    public class BodyEditorView
    {
        readonly Transform _root;
        readonly Material _material;
        readonly List<GameObject> _objects = new List<GameObject>();
        Transform[] _parts;
        RigTemplate _template;

        public bool cutAway = true;
        public int selected = -1, hoverSection = -1;
        /// <summary>Colours for each tissue (by index in the body's tissue list).</summary>
        public Color[] tissueColors = new Color[0];
        /// <summary>Phase 25: heat lost per m² by each section (null: drawn in its tissues' colours).</summary>
        public float[] heat;
        public RigTemplate Template => _template;

        public BodyEditorView(Transform root, Material material) { _root = root; _material = material; }

        public void Clear()
        {
            foreach (var g in _objects) Object.Destroy(g);
            _objects.Clear();
            _parts = null;
        }

        /// <summary>A tissue's colour, from its properties (Phase 20 step 195: the same properties always look the same).</summary>
        public static Color TissueColor(Tissue t, int index) => PropertyColour.OfTissue(t);

        public void Rebuild(BodyGraph g, bool buildable)
        {
            Clear();
            if (g == null || g.sections.Count == 0) return;
            tissueColors = new Color[g.tissues.Count];
            for (int t = 0; t < g.tissues.Count; t++) tissueColors[t] = TissueColor(g.tissues[t], t);

            // Parts (rigid groups between joints). Without a buildable body, every section is its own part at the origin.
            _template = null;
            int np;
            int[] partOf;
            Vector3[] pivots;
            if (buildable)
            {
                try { _template = RigTemplate.From(g); } catch { _template = null; }
            }
            if (_template != null) { np = _template.Parts; partOf = _template.partOf; pivots = _template.partPivot; }
            else { np = 1; partOf = new int[g.sections.Count]; pivots = new[] { Vector3.zero }; }

            _parts = new Transform[np];
            for (int p = 0; p < np; p++)
            {
                var go = new GameObject("Part " + p);
                go.transform.SetParent(_root, false);
                go.transform.localPosition = pivots[p];
                _parts[p] = go.transform;
                _objects.Add(go);
            }
            for (int i = 0; i < g.sections.Count; i++)
            {
                int p = partOf[i];
                var mesh = SectionMesh(g, i, pivots[p]);
                var go = new GameObject($"Section {i} {g.sections[i].label}");
                go.transform.SetParent(_parts[p], false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = _material;
                if (i == selected || i == hoverSection)
                {
                    var mpb = new MaterialPropertyBlock();
                    mpb.SetColor("_Color", i == selected ? new Color(1.25f, 1.2f, 0.85f) : new Color(1.1f, 1.1f, 1.1f));
                    r.SetPropertyBlock(mpb);
                }
                else if (heat != null && i < heat.Length)
                {
                    // Phase 25 (step 223): coloured by its heat: red where a section holds its heat, blue where it loses it fastest.
                    float lo = float.MaxValue, hi = 0f;
                    foreach (float h in heat) if (h > 0f) { lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h); }
                    float t = hi > lo ? Mathf.InverseLerp(lo, hi, heat[i]) : 0.5f;
                    var mpb = new MaterialPropertyBlock();
                    mpb.SetColor("_Color", Color.Lerp(new Color(1.6f, 0.5f, 0.3f), new Color(0.4f, 0.7f, 1.6f), t));
                    r.SetPropertyBlock(mpb);
                }
                _objects.Add(go);
            }
        }

        /// <summary>Back to the body as designed (every part at its pivot, unturned).</summary>
        public void RestPose()
        {
            if (_parts == null) return;
            for (int p = 0; p < _parts.Length; p++)
            {
                _parts[p].localPosition = _template != null ? _template.partPivot[p] : Vector3.zero;
                _parts[p].localRotation = Quaternion.identity;
            }
        }

        /// <summary>Poses the drawing at a moment of a clip. With <paramref name="follow"/> the clip's travel is taken out.</summary>
        Vector3[] _posePos; Quaternion[] _poseRot;

        public bool Pose(AbilityClip clip, float seconds, bool follow, out Vector3 travel)
        {
            travel = Vector3.zero;
            if (clip == null || _parts == null || clip.parts != _parts.Length || clip.frames == 0) return false;
            int n = clip.parts;
            int f = Mathf.Clamp((int)(Mathf.Repeat(seconds, clip.Seconds) / clip.dt), 0, clip.frames - 1);
            Vector3 mean = Vector3.zero, start = Vector3.zero;
            for (int p = 0; p < n; p++) { mean += clip.pos[f * n + p]; start += clip.pos[p]; }
            mean /= n; start /= n;
            travel = mean - start;
            var off = follow ? new Vector3(travel.x, 0f, travel.z) : Vector3.zero;
            if (_posePos == null || _posePos.Length != n) { _posePos = new Vector3[n]; _poseRot = new Quaternion[n]; }
            if (_template != null) _template.Pose(clip, f, _posePos, _poseRot);   // through the skeleton: never apart
            else for (int p = 0; p < n; p++) { _posePos[p] = clip.pos[f * n + p]; _poseRot[p] = clip.rot[f * n + p]; }
            for (int p = 0; p < n; p++)
            {
                _parts[p].localPosition = _posePos[p] - off;
                _parts[p].localRotation = _poseRot[p];
            }
            return true;
        }

        Vector3[] _blendPos; Quaternion[] _blendRot;
        /// <summary>Step 241: a pose part way between two clips' poses (k = 0: the first, 1: the second), standing where it is.</summary>
        public bool PoseBetween(AbilityClip a, float ta, AbilityClip b, float tb, float k)
        {
            if (!Pose(a, ta, false, out _)) return false;
            int n = _parts.Length;
            if (_blendPos == null || _blendPos.Length != n) { _blendPos = new Vector3[n]; _blendRot = new Quaternion[n]; }
            for (int p = 0; p < n; p++) { _blendPos[p] = _parts[p].localPosition; _blendRot[p] = _parts[p].localRotation; }
            if (!Pose(b, tb, false, out _)) return false;
            for (int p = 0; p < n; p++)
            {
                _parts[p].localPosition = Vector3.Lerp(_blendPos[p], _parts[p].localPosition, k);
                _parts[p].localRotation = Quaternion.Slerp(_blendRot[p], _parts[p].localRotation, k);
            }
            return true;
        }

        // ---------------- Meshes ----------------

        sealed class MeshData
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Color> c = new List<Color>();
            public readonly List<int> t = new List<int>();
            public void Tri(int a, int b, int d) { t.Add(a); t.Add(b); t.Add(d); }
            public int Add(Vector3 p, Vector3 nrm, Color col) { v.Add(p); n.Add(nrm); c.Add(col); return v.Count - 1; }
            public Mesh ToMesh()
            {
                var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        const int Around = 24, Along = 6;

        /// <summary>The wedge taken out of ring k (0 = innermost) of n: the outer rings lose more, so every ring shows.</summary>
        float CutAngle(int k, int n) => !cutAway || n <= 1 ? 0f : Mathf.Lerp(0f, 110f, (k + 1f) / n) * Mathf.Deg2Rad;

        Mesh SectionMesh(BodyGraph g, int i, Vector3 pivot)
        {
            var s = g.sections[i];
            var d = new MeshData();
            int n = s.layers.Count;
            float inner = 0f;
            for (int k = 0; k < n; k++)
            {
                var l = s.layers[k];
                Color col = l.tissue >= 0 && l.tissue < tissueColors.Length ? tissueColors[l.tissue] : Color.magenta;
                float cut = k == n - 1 && !cutAway ? 0f : CutAngle(k, n);
                if (s.shape == SectionShape.Blob) Ball(d, s, pivot, inner, l.outer, cut, col);
                else Tube(d, s, pivot, inner, l.outer, cut, col);
                inner = l.outer;
            }
            return d.ToMesh();
        }

        /// <summary>Frame of a section: axis along it, and the two cross directions (u along the flat side, w across it).</summary>
        static void Frame(Section s, out Vector3 axis, out Vector3 u, out Vector3 w)
        {
            axis = s.Direction;
            var fn = s.flatNormal.sqrMagnitude > 1e-8f ? s.flatNormal : Vector3.up;
            w = Vector3.ProjectOnPlane(fn, axis);
            if (w.sqrMagnitude < 1e-8f) w = Vector3.ProjectOnPlane(Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.forward, axis);
            w.Normalize();
            u = Vector3.Cross(w, axis).normalized;
        }

        /// <summary>One ring of a tube (or cone) between fractions fi and fo of its radius, its outside surface and its ends,
        /// with a wedge of <paramref name="cut"/> radians taken out (whose two cut faces show the ring's thickness).</summary>
        static void Tube(MeshData d, Section s, Vector3 pivot, float fi, float fo, float cut, Color col)
        {
            Frame(s, out var axis, out var u, out var w);
            float asp = Mathf.Max(1f, s.aspect);
            float a0 = cut * 0.5f, a1 = Mathf.PI * 2f - cut * 0.5f;
            Vector3 P(float t, float ang, float f)
            {
                float r = s.RadiusAt(t) * f;
                var c = Vector3.Lerp(s.a, s.b, t) - pivot;
                return c + u * (Mathf.Cos(ang) * r * asp) + w * (Mathf.Sin(ang) * r / asp);
            }
            Vector3 N(float ang) => (u * (Mathf.Cos(ang) / asp) + w * (Mathf.Sin(ang) * asp)).normalized;
            int segs = Mathf.Max(3, Mathf.CeilToInt(Around * (a1 - a0) / (Mathf.PI * 2f)));
            // Outer surface of the ring.
            int baseIdx = d.v.Count;
            for (int j = 0; j <= Along; j++)
            for (int q = 0; q <= segs; q++)
            {
                float ang = Mathf.Lerp(a0, a1, q / (float)segs);
                d.Add(P(j / (float)Along, ang, fo), N(ang), col);
            }
            for (int j = 0; j < Along; j++)
            for (int q = 0; q < segs; q++)
            {
                int a = baseIdx + j * (segs + 1) + q, b = a + segs + 1;
                d.Tri(a, b, a + 1); d.Tri(a + 1, b, b + 1);
            }
            // The two ends: an annulus from fi to fo.
            Color end = col * 0.9f; end.a = 1f;
            foreach (float t in new[] { 0f, 1f })
            {
                if (s.RadiusAt(t) <= 1e-6f) continue;
                int e0 = d.v.Count;
                var nrm = t == 0f ? -axis : axis;
                for (int q = 0; q <= segs; q++)
                {
                    float ang = Mathf.Lerp(a0, a1, q / (float)segs);
                    d.Add(P(t, ang, fi), nrm, end); d.Add(P(t, ang, fo), nrm, end);
                }
                for (int q = 0; q < segs; q++) { int a = e0 + q * 2; d.Tri(a, a + 1, a + 2); d.Tri(a + 1, a + 3, a + 2); }
            }
            // The two cut faces of the wedge.
            if (cut > 1e-4f)
            {
                Color face = col * 0.8f; face.a = 1f;
                foreach (float ang in new[] { a0, a1 })
                {
                    int c0 = d.v.Count;
                    var nrm = Vector3.Cross(axis, N(ang));
                    for (int j = 0; j <= Along; j++) { float t = j / (float)Along; d.Add(P(t, ang, fi), nrm, face); d.Add(P(t, ang, fo), nrm, face); }
                    for (int j = 0; j < Along; j++) { int a = c0 + j * 2; d.Tri(a, a + 1, a + 2); d.Tri(a + 1, a + 3, a + 2); }
                }
            }
        }

        /// <summary>One ring of a ball (a shell from fi to fo of its radius), centred on B, with a wedge cut out.</summary>
        static void Ball(MeshData d, Section s, Vector3 pivot, float fi, float fo, float cut, Color col)
        {
            var c = s.b - pivot;
            float r = s.r0 * fo, ri = s.r0 * fi;
            float a0 = cut * 0.5f, a1 = Mathf.PI * 2f - cut * 0.5f;
            const int lat = 12;
            int lon = Mathf.Max(4, Mathf.CeilToInt(Around * (a1 - a0) / (Mathf.PI * 2f)));
            int b0 = d.v.Count;
            for (int y = 0; y <= lat; y++)
            {
                float th = Mathf.PI * y / lat;
                for (int x = 0; x <= lon; x++)
                {
                    float ph = Mathf.Lerp(a0, a1, x / (float)lon);
                    var nrm = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    d.Add(c + nrm * r, nrm, col);
                }
            }
            for (int y = 0; y < lat; y++)
            for (int x = 0; x < lon; x++)
            {
                int a = b0 + y * (lon + 1) + x, b = a + lon + 1;
                d.Tri(a, a + 1, b); d.Tri(a + 1, b + 1, b);
            }
            if (cut > 1e-4f)
            {
                Color face = col * 0.8f; face.a = 1f;
                foreach (float ph in new[] { a0, a1 })
                {
                    int f0 = d.v.Count;
                    var dir = new Vector3(Mathf.Cos(ph), 0f, Mathf.Sin(ph));
                    var nrm = Vector3.Cross(Vector3.up, dir);
                    for (int y = 0; y <= lat; y++)
                    {
                        float th = Mathf.PI * y / lat;
                        var p = dir * Mathf.Sin(th) + Vector3.up * Mathf.Cos(th);
                        d.Add(c + p * ri, nrm, face); d.Add(c + p * r, nrm, face);
                    }
                    for (int y = 0; y < lat; y++) { int a = f0 + y * 2; d.Tri(a, a + 1, a + 2); d.Tri(a + 1, a + 3, a + 2); }
                }
            }
        }

        /// <summary>
        /// The game's look of a body (designer tool 3): one mesh per rigid part (as <paramref name="t"/> groups them; all in
        /// one part without a template), each section drawn by its outer tissue only, around the part's pivot.
        /// </summary>
        public static Mesh[] PartMeshes(BodyGraph g, RigTemplate t, out Vector3[] pivots) => PartMeshes(g, t, out pivots, null);

        /// <summary>Step 229d: dents and cuts (0 to 1 per section) drawn into the rings: the outer tissue darkens to a wound's red.</summary>
        public static readonly Color WoundColour = new Color(0.45f, 0.06f, 0.05f);

        public static Mesh[] PartMeshes(BodyGraph g, RigTemplate t, out Vector3[] pivots, float[] wound)
        {
            int np = t != null ? t.Parts : 1;
            pivots = t != null ? (Vector3[])t.partPivot.Clone() : new[] { Vector3.zero };
            var data = new MeshData[np];
            for (int p = 0; p < np; p++) data[p] = new MeshData();
            for (int i = 0; i < g.sections.Count; i++)
            {
                var s = g.sections[i];
                if (s.layers.Count == 0) continue;
                int p = t != null ? t.partOf[i] : 0;
                var l = s.layers[s.layers.Count - 1];
                Color col = l.tissue >= 0 && l.tissue < g.tissues.Count ? TissueColor(g.tissues[l.tissue], l.tissue) : Color.gray;
                if (wound != null && i < wound.Length && wound[i] > 0f) col = Color.Lerp(col, WoundColour, 0.75f * wound[i]);
                const float inner = 0f;   // solid: the ends are closed discs
                if (s.shape == SectionShape.Blob) Ball(data[p], s, pivots[p], inner, l.outer, 0f, col);
                else Tube(data[p], s, pivots[p], inner, l.outer, 0f, col);
            }
            var meshes = new Mesh[np];
            for (int p = 0; p < np; p++) { meshes[p] = data[p].ToMesh(); meshes[p].name = "Body part " + p; meshes[p].hideFlags = HideFlags.DontSave; }
            return meshes;
        }

        // ---------------- Picking ----------------

        /// <summary>The section nearest a screen ray (by distance from the ray to its axis, within its radius), or -1.</summary>
        public static int Pick(BodyGraph g, Ray ray, Transform root, out float along)
        {
            along = 0f;
            int best = -1; float bestT = float.MaxValue;
            var o = root.InverseTransformPoint(ray.origin);
            var dir = root.InverseTransformDirection(ray.direction).normalized;
            for (int i = 0; i < g.sections.Count; i++)
            {
                var s = g.sections[i];
                float r = Mathf.Max(s.MaxRadius * Mathf.Max(1f, s.aspect), 0.004f);
                if (s.shape == SectionShape.Blob)
                {
                    var oc = o - s.b; float bq = Vector3.Dot(oc, dir), cq = oc.sqrMagnitude - r * r, disc = bq * bq - cq;
                    if (disc < 0f) continue;
                    float tt = -bq - Mathf.Sqrt(disc);
                    if (tt > 0f && tt < bestT) { bestT = tt; best = i; along = 1f; }
                    continue;
                }
                // Closest points between the ray and the section's axis.
                Vector3 ab = s.b - s.a, w0 = o - s.a;
                float A = Vector3.Dot(dir, dir), B = Vector3.Dot(dir, ab), C = Vector3.Dot(ab, ab), D = Vector3.Dot(dir, w0), E = Vector3.Dot(ab, w0);
                float den = A * C - B * B;
                float sc = den > 1e-12f ? (B * E - C * D) / den : 0f, tc = den > 1e-12f ? (A * E - B * D) / den : 0f;
                tc = Mathf.Clamp01(tc);
                sc = Mathf.Max(0f, Vector3.Dot(s.a + ab * tc - o, dir));
                float dist = Vector3.Distance(o + dir * sc, s.a + ab * tc);
                if (dist <= Mathf.Max(r, s.RadiusAt(tc) * Mathf.Max(1f, s.aspect)) && sc < bestT) { bestT = sc; best = i; along = tc; }
            }
            return best;
        }
    }
}
