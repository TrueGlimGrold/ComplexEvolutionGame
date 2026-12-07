using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evolution.Viewing
{
    /// <summary>
    /// A growing list of instances (matrix plus one colour per layer) drawn with GPU instancing (roadmap step 105): every
    /// 1,023 instances of a mesh are one draw call, each with its own tint (the "Evolution/Tree Layer" shader reads _Color
    /// per instance).
    /// </summary>
    public sealed class InstanceBatch
    {
        public const int Block = 1023;
        static readonly int ColorId = Shader.PropertyToID("_Color");
        readonly List<Matrix4x4[]> _matrices = new List<Matrix4x4[]>();
        readonly List<Vector4[]>[] _colors;
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        public int Count { get; private set; }
        public readonly int layers;

        public InstanceBatch(int layers)
        {
            this.layers = layers;
            _colors = new List<Vector4[]>[layers];
            for (int i = 0; i < layers; i++) _colors[i] = new List<Vector4[]>();
        }

        public void Clear() => Count = 0;

        /// <summary>Adds one instance; <paramref name="colors"/> has one colour per layer.</summary>
        public void Add(in Matrix4x4 m, Color c0, Color c1 = default, Color c2 = default)
        {
            int b = Count / Block, i = Count % Block;
            if (b == _matrices.Count)
            {
                _matrices.Add(new Matrix4x4[Block]);
                for (int l = 0; l < layers; l++) _colors[l].Add(new Vector4[Block]);
            }
            _matrices[b][i] = m;
            if (layers > 0) _colors[0][b][i] = c0;
            if (layers > 1) _colors[1][b][i] = c1;
            if (layers > 2) _colors[2][b][i] = c2;
            Count++;
        }

        /// <summary>Draws layer <paramref name="layer"/> of every instance with this mesh (submesh) and material, for every camera or one.</summary>
        public void Draw(int layer, Mesh mesh, int submesh, Material material, Camera camera = null, bool shadows = false)
        {
            if (mesh == null || material == null || Count == 0) return;
            for (int b = 0; b * Block < Count; b++)
            {
                int n = Mathf.Min(Block, Count - b * Block);
                _mpb.SetVectorArray(ColorId, _colors[layer][b]);
                Graphics.DrawMeshInstanced(mesh, submesh, material, _matrices[b], n, _mpb,
                    shadows ? ShadowCastingMode.On : ShadowCastingMode.Off, true, 0, camera);
            }
        }
    }

    /// <summary>Shared helpers for the instanced views.</summary>
    public static class Instancing
    {
        static Mesh _cylinder, _sphere;

        /// <summary>Low-poly impostor shapes: a six-sided trunk (2 m tall, 1 m across, like Unity's cylinder; 24 triangles)
        /// and a once-subdivided icosahedron (1 m across; 80 triangles, matching the trees' low-poly look).</summary>
        public static Mesh Cylinder => _cylinder != null ? _cylinder : _cylinder = Prism(6);
        public static Mesh Sphere => _sphere != null ? _sphere : _sphere = Icosphere();

        static Mesh Prism(int sides)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                var p0 = new Vector3(Mathf.Cos(a0) * 0.5f, 0f, Mathf.Sin(a0) * 0.5f);
                var p1 = new Vector3(Mathf.Cos(a1) * 0.5f, 0f, Mathf.Sin(a1) * 0.5f);
                var normal = ((p0 + p1) * 0.5f).normalized;
                int b = v.Count;
                v.Add(p0 + Vector3.down); v.Add(p1 + Vector3.down); v.Add(p1 + Vector3.up); v.Add(p0 + Vector3.up);
                for (int k = 0; k < 4; k++) n.Add(normal);
                tri.Add(b); tri.Add(b + 2); tri.Add(b + 1); tri.Add(b); tri.Add(b + 3); tri.Add(b + 2);
                // Top cap fan.
                int c = v.Count;
                v.Add(Vector3.up); v.Add(p1 + Vector3.up); v.Add(p0 + Vector3.up);
                for (int k = 0; k < 3; k++) n.Add(Vector3.up);
                tri.Add(c); tri.Add(c + 1); tri.Add(c + 2);
            }
            var m = new Mesh { name = "Impostor trunk", hideFlags = HideFlags.DontSave };
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(tri, 0); m.RecalculateBounds();
            return m;
        }

        static Mesh Icosphere()
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var p = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            int[] f =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            var v = new List<Vector3>(); var tri = new List<int>();
            void Tri(Vector3 a, Vector3 b, Vector3 c) { int i = v.Count; v.Add(a); v.Add(b); v.Add(c); tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); }
            for (int i = 0; i < f.Length; i += 3)
            {
                Vector3 a = p[f[i]].normalized * 0.5f, b = p[f[i + 1]].normalized * 0.5f, c = p[f[i + 2]].normalized * 0.5f;
                Vector3 ab = (a + b).normalized * 0.5f, bc = (b + c).normalized * 0.5f, ca = (c + a).normalized * 0.5f;
                Tri(a, ab, ca); Tri(b, bc, ab); Tri(c, ca, bc); Tri(ab, bc, ca);
            }
            var m = new Mesh { name = "Impostor crown", hideFlags = HideFlags.DontSave };
            m.SetVertices(v); m.SetTriangles(tri, 0);
            m.RecalculateNormals();   // flat facets, like the full trees' low-poly leaves
            m.RecalculateBounds();
            return m;
        }

        /// <summary>A copy of a render material that can be instanced (and, for meshes without vertex colours, ignores them).</summary>
        public static Material InstancedCopy(Material source, bool ignoreVertexColor = false)
        {
            if (source == null) return null;
            var m = new Material(source) { enableInstancing = true, hideFlags = HideFlags.DontSave, name = source.name + " (instanced)" };
            if (ignoreVertexColor && m.HasProperty("_VertexColorStrength")) m.SetFloat("_VertexColorStrength", 0f);
            return m;
        }

        /// <summary>True if a sphere is at least partly inside the camera's view (the six frustum planes).</summary>
        public static bool Visible(Plane[] planes, Vector3 center, float radius)
        {
            for (int i = 0; i < planes.Length; i++)
                if (planes[i].GetDistanceToPoint(center) < -radius) return false;
            return true;
        }

        public static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }
    }
}
