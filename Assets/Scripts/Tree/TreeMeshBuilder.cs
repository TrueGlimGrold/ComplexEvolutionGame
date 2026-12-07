using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Tree
{
    /// <summary>
    /// Turns a <see cref="TreeSkeleton"/> into one low-poly mesh per layer (one draw call each).
    /// Colour variation lives in vertex colours, so each layer only needs a single material.
    /// </summary>
    public static class TreeMeshBuilder
    {
        public static Mesh BuildTubes(TreeSkeleton s, TreeLayer layer, int seed)
        {
            var verts = new List<Vector3>();
            var colors = new List<Color>();
            var tris = new List<int>();
            var rng = new System.Random(seed * 31 + (int)layer);
            float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            var pts = new List<Vector3>();
            var radii = new List<float>();

            foreach (var chain in s.chains)
            {
                var first = s.nodes[chain.nodes[0]];
                if (first.layer != layer) continue;

                pts.Clear(); radii.Clear();
                if (chain.hasStartRing) { pts.Add(chain.start); radii.Add(chain.startRadius); }
                foreach (int n in chain.nodes) { pts.Add(s.nodes[n].position); radii.Add(s.nodes[n].radius); }
                if (pts.Count < 2) continue;

                int sides = layer == TreeLayer.Roots ? 6 : first.depth == 0 ? 8 : first.depth == 1 ? 6 : 5;
                bool capStart = chain.attach < 0;
                AddTube(pts, radii, sides, capStart, layer, verts, colors, tris, Rand);
            }

            return Finish(layer + " mesh", verts, colors, tris);
        }

        static void AddTube(List<Vector3> pts, List<float> radii, int sides, bool capStart, TreeLayer layer,
                            List<Vector3> verts, List<Color> colors, List<int> tris, System.Func<float, float, float> rand)
        {
            int baseIndex = verts.Count;
            int triStart = tris.Count;
            int rings = pts.Count;

            // Parallel-transport frames keep the rings from twisting along the curve.
            Vector3 prevT = (pts[1] - pts[0]).normalized;
            Vector3 normal = Vector3.Cross(prevT, Mathf.Abs(prevT.y) < 0.9f ? Vector3.up : Vector3.right).normalized;

            for (int i = 0; i < rings; i++)
            {
                Vector3 t = i == 0 ? (pts[1] - pts[0]) :
                            i == rings - 1 ? (pts[i] - pts[i - 1]) :
                            (pts[i + 1] - pts[i - 1]);
                t.Normalize();
                normal = Quaternion.FromToRotation(prevT, t) * normal;
                prevT = t;
                Vector3 binormal = Vector3.Cross(t, normal);

                float ringShade = rand(0.88f, 1.05f);
                for (int j = 0; j < sides; j++)
                {
                    float a = j / (float)sides * Mathf.PI * 2f;
                    float r = radii[i] * rand(0.92f, 1.08f);
                    Vector3 v = pts[i] + (Mathf.Cos(a) * normal + Mathf.Sin(a) * binormal) * r;
                    verts.Add(v);
                    colors.Add(Shade(layer, v, ringShade * rand(0.93f, 1.05f)));
                }
            }

            for (int i = 0; i < rings - 1; i++)
            {
                for (int j = 0; j < sides; j++)
                {
                    int a = baseIndex + i * sides + j;
                    int b = baseIndex + i * sides + (j + 1) % sides;
                    int c = a + sides;
                    int d = b + sides;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(b); tris.Add(d); tris.Add(c);
                }
            }

            // Pointed tip.
            Vector3 lastT = (pts[rings - 1] - pts[rings - 2]).normalized;
            int apex = verts.Count;
            Vector3 apexPos = pts[rings - 1] + lastT * Mathf.Max(radii[rings - 1] * 1.5f, 0.02f);
            verts.Add(apexPos);
            colors.Add(Shade(layer, apexPos, 1f));
            int lastRing = baseIndex + (rings - 1) * sides;
            for (int j = 0; j < sides; j++)
            {
                tris.Add(lastRing + j); tris.Add(lastRing + (j + 1) % sides); tris.Add(apex);
            }

            if (capStart)
            {
                int center = verts.Count;
                verts.Add(pts[0]);
                colors.Add(Shade(layer, pts[0], 0.8f));
                for (int j = 0; j < sides; j++)
                {
                    tris.Add(baseIndex + (j + 1) % sides); tris.Add(baseIndex + j); tris.Add(center);
                }
            }

            // The winding above depends on frame handedness; make sure faces point outwards.
            Vector3 p0 = verts[baseIndex], p1 = verts[baseIndex + 1], p2 = verts[baseIndex + sides];
            Vector3 faceN = Vector3.Cross(p1 - p0, p2 - p0);
            if (Vector3.Dot(faceN, p0 - pts[0]) < 0f)
            {
                for (int k = triStart; k < tris.Count; k += 3)
                {
                    int tmp = tris[k + 1]; tris[k + 1] = tris[k + 2]; tris[k + 2] = tmp;
                }
            }
        }

        static Color Shade(TreeLayer layer, Vector3 p, float v)
        {
            if (layer == TreeLayer.Bark)
            {
                // Slightly darker and mossier near the ground.
                float ground = Mathf.Clamp01(p.y / 1.8f);
                Color c = Color.Lerp(new Color(0.78f, 0.86f, 0.70f), Color.white, ground) * v;
                c.a = 1f;
                return c;
            }
            // Roots: darker where they disappear into the soil.
            float depth = Mathf.Clamp01(-p.y / 0.6f);
            Color rc = Color.Lerp(Color.white, new Color(0.7f, 0.66f, 0.62f), depth) * v;
            rc.a = 1f;
            return rc;
        }

        // ------------------------------------------------------------------------------------
        // Leaves: each clump is a jittered, flat-shaded icosphere (80 triangles).

        public static Mesh BuildLeaves(TreeSkeleton s, int seed)
        {
            var verts = new List<Vector3>();
            var colors = new List<Color>();
            var tris = new List<int>();
            var rng = new System.Random(seed * 17 + 3);
            float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            GetIcosphere(out var baseVerts, out var baseTris);

            Vector3 crown = Vector3.zero;
            foreach (var l in s.leaves) crown += l.center;
            if (s.leaves.Count > 0) crown /= s.leaves.Count;

            var local = new Vector3[baseVerts.Count];
            foreach (var clump in s.leaves)
            {
                Color tint = new Color(Rand(0.86f, 1.06f), Rand(0.9f, 1.06f), Rand(0.8f, 1.0f), 1f);
                Quaternion rot = Quaternion.Euler(Rand(0, 360), Rand(0, 360), Rand(0, 360));
                for (int i = 0; i < baseVerts.Count; i++)
                {
                    Vector3 v = rot * baseVerts[i] * Rand(0.82f, 1.12f);
                    v.y *= 0.82f;
                    local[i] = clump.center + v * clump.radius;
                }

                Vector3 outward = (clump.center - crown);
                outward.y *= 0.5f;
                outward = outward.sqrMagnitude > 1e-4f ? outward.normalized : Vector3.up;

                for (int t = 0; t < baseTris.Count; t += 3)
                {
                    Vector3 a = local[baseTris[t]], b = local[baseTris[t + 1]], c = local[baseTris[t + 2]];
                    Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                    // Fake ambient occlusion: faces pointing into the crown or downwards are darker.
                    float ao = Mathf.Lerp(0.55f, 1f, 0.5f + 0.5f * Vector3.Dot(n, outward));
                    ao *= Mathf.Lerp(0.7f, 1f, 0.5f + 0.5f * n.y);
                    Color col = tint * ao * Rand(0.9f, 1.08f);
                    col.a = 1f;

                    int start = verts.Count;
                    verts.Add(a); verts.Add(b); verts.Add(c);
                    colors.Add(col); colors.Add(col); colors.Add(col);
                    tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
                }
            }

            return Finish("Leaves mesh", verts, colors, tris);
        }

        static List<Vector3> s_icoVerts;
        static List<int> s_icoTris;

        static void GetIcosphere(out List<Vector3> verts, out List<int> tris)
        {
            if (s_icoVerts == null)
            {
                float p = (1f + Mathf.Sqrt(5f)) / 2f;
                var v = new List<Vector3>
                {
                    new Vector3(-1, p, 0), new Vector3(1, p, 0), new Vector3(-1, -p, 0), new Vector3(1, -p, 0),
                    new Vector3(0, -1, p), new Vector3(0, 1, p), new Vector3(0, -1, -p), new Vector3(0, 1, -p),
                    new Vector3(p, 0, -1), new Vector3(p, 0, 1), new Vector3(-p, 0, -1), new Vector3(-p, 0, 1),
                };
                for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
                var t = new List<int>
                {
                    0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                    3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
                };

                // One subdivision: 20 -> 80 triangles.
                var cache = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (cache.TryGetValue(key, out int m)) return m;
                    v.Add(((v[a] + v[b]) * 0.5f).normalized);
                    cache[key] = v.Count - 1;
                    return v.Count - 1;
                }
                var t2 = new List<int>();
                for (int i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    t2.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                s_icoVerts = v;
                s_icoTris = t2;
            }
            verts = s_icoVerts;
            tris = s_icoTris;
        }

        static Mesh Finish(string name, List<Vector3> verts, List<Color> colors, List<int> tris)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
