using System.Collections.Generic;
using Evolution.Organism;
using Evolution.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evolution.WorldEditing
{
    public enum EditorOverlay { Materials, Height, Hardness, Nutrient, Oxygen, CarbonDioxide, Temperature, Rainfall, Slope }

    /// <summary>
    /// Draws a design for the World Editor: every cell as a block at its height (water at its surface), with walls down to
    /// lower neighbours so cliffs show, holes where a cave opens, and the caves' walls as blocks of rock faces. Colours
    /// follow the chosen overlay. A cut-away hides every row past a line, so caves and overhangs can be seen side on.
    /// </summary>
    public class WorldEditorView
    {
        public const int ChunkCells = 32;
        readonly Transform _root;
        readonly Material _material;
        readonly List<GameObject> _ground = new List<GameObject>(), _caves = new List<GameObject>();

        public EditorOverlay overlay = EditorOverlay.Materials;
        public Nutrient nutrient = Nutrient.Phosphorus;
        public bool showCaves = true, showGround = true;
        /// <summary>Rows (z) beyond this are hidden (the cut-away); size or more = nothing hidden.</summary>
        public int cutRow = int.MaxValue;
        /// <summary>The value range the overlay's colours span (for the legend).</summary>
        public float legendMin, legendMax;

        public WorldEditorView(Transform root, Material material) { _root = root; _material = material; }

        public void Clear()
        {
            foreach (var g in _ground) Object.Destroy(g);
            foreach (var g in _caves) Object.Destroy(g);
            _ground.Clear(); _caves.Clear();
        }

        public void Rebuild(WorldMap map, CaveGrid caves)
        {
            Clear();
            if (map == null) return;
            var colours = CellColours(map);
            int chunks = (map.size + ChunkCells - 1) / ChunkCells;
            for (int cz = 0; cz < chunks; cz++)
            for (int cx = 0; cx < chunks; cx++)
            {
                if (showGround) _ground.Add(Make($"Ground {cx},{cz}", BuildGround(map, caves, colours, cx, cz)));
                if (showCaves && caves != null) { var m = BuildCaves(map, caves, cx, cz); if (m != null) _caves.Add(Make($"Caves {cx},{cz}", m)); }
            }
        }

        GameObject Make(string name, Mesh mesh)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = _material;
            return go;
        }

        // ---------------- Colours ----------------

        public Color[] CellColours(WorldMap m)
        {
            int n = m.CellCount;
            var col = new Color[n];
            var val = new float[n];
            bool categorical = overlay == EditorOverlay.Materials;
            for (int c = 0; c < n; c++)
            {
                switch (overlay)
                {
                    case EditorOverlay.Materials:
                        var top = m.TopMaterial(c);
                        col[c] = m.IsWater(c) ? Color.Lerp(top.color, Color.white, Mathf.Clamp01(0.4f - m.waterDepth[c] * 0.05f)) : top.color;
                        break;
                    case EditorOverlay.Height: val[c] = m.SurfaceHeight(c); break;
                    case EditorOverlay.Hardness: val[c] = Mathf.Log10(0.1f + m.GroundAtSurface(c).hardness); break;   // log: up to 1000
                    case EditorOverlay.Nutrient: val[c] = Mathf.Log10(m.Available(c, nutrient) + 1e-6f); break;
                    case EditorOverlay.Oxygen: val[c] = m.airOxygen[c] * m.settings.oxygen; break;
                    case EditorOverlay.CarbonDioxide: val[c] = m.airCO2[c] * m.settings.carbonDioxide; break;
                    case EditorOverlay.Temperature: val[c] = m.temperature[c]; break;
                    case EditorOverlay.Rainfall: val[c] = m.rainfall[c]; break;
                    case EditorOverlay.Slope: val[c] = m.slope[c]; break;
                }
            }
            if (categorical) { legendMin = legendMax = 0f; return col; }
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (float v in val) { lo = Mathf.Min(lo, v); hi = Mathf.Max(hi, v); }
            if (hi - lo < 1e-5f) hi = lo + 1f;
            legendMin = lo; legendMax = hi;
            for (int c = 0; c < n; c++) col[c] = Ramp((val[c] - lo) / (hi - lo));
            return col;
        }

        /// <summary>Dark blue → teal → yellow → red.</summary>
        public static Color Ramp(float t)
        {
            t = Mathf.Clamp01(t);
            var a = new Color(0.12f, 0.15f, 0.45f); var b = new Color(0.1f, 0.6f, 0.6f); var c = new Color(0.95f, 0.85f, 0.25f); var d = new Color(0.8f, 0.15f, 0.1f);
            return t < 0.33f ? Color.Lerp(a, b, t / 0.33f) : t < 0.66f ? Color.Lerp(b, c, (t - 0.33f) / 0.33f) : Color.Lerp(c, d, (t - 0.66f) / 0.34f);
        }

        // ---------------- Ground ----------------

        sealed class MeshData
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> nrm = new List<Vector3>();
            public readonly List<Color> col = new List<Color>();
            public readonly List<int> tri = new List<int>();

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color color)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                for (int k = 0; k < 4; k++) { nrm.Add(n); col.Add(color); }
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v); m.SetNormals(nrm); m.SetColors(col); m.SetTriangles(tri, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        public bool Visible(WorldMap m, int z) => z <= cutRow;

        Mesh BuildGround(WorldMap m, CaveGrid caves, Color[] colours, int cx, int cz)
        {
            var d = new MeshData();
            float half = m.Extent * 0.5f, cs = m.cellSize;
            float floor = Mathf.Min(caves != null ? caves.bottom : float.MaxValue, MinHeight(m)) - 1f;
            for (int z = cz * ChunkCells; z < Mathf.Min(m.size, (cz + 1) * ChunkCells); z++)
            for (int x = cx * ChunkCells; x < Mathf.Min(m.size, (cx + 1) * ChunkCells); x++)
            {
                if (!Visible(m, z)) continue;
                int c = z * m.size + x;
                float top = m.SurfaceHeight(c);
                float x0 = x * cs - half, x1 = x0 + cs, z0 = z * cs - half, z1 = z0 + cs;
                Color col = colours[c];
                bool mouth = caves != null && caves.MouthAt(x, z, m.height[c]) && !m.IsWater(c);
                if (!mouth) d.Quad(new Vector3(x0, top, z0), new Vector3(x0, top, z1), new Vector3(x1, top, z1), new Vector3(x1, top, z0), Vector3.up, col);
                Color side = col * 0.8f; side.a = 1f;
                // Walls down to each lower neighbour (or the bottom at the world's edge and at the cut-away).
                Wall(d, m, x, z, x + 1, z, top, floor, new Vector3(x1, 0, z1), new Vector3(x1, 0, z0), Vector3.right, side);
                Wall(d, m, x, z, x - 1, z, top, floor, new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), Vector3.left, side);
                Wall(d, m, x, z, x, z + 1, top, floor, new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), Vector3.forward, side);
                Wall(d, m, x, z, x, z - 1, top, floor, new Vector3(x1, 0, z0), new Vector3(x0, 0, z0), Vector3.back, side);
            }
            return d.ToMesh($"ground {cx},{cz}");
        }

        void Wall(MeshData d, WorldMap m, int x, int z, int nx, int nz, float top, float floor, Vector3 a, Vector3 b, Vector3 n, Color col)
        {
            float low;
            if (!m.InBounds(nx, nz) || !Visible(m, nz)) low = floor;
            else low = m.SurfaceHeight(nz * m.size + nx);
            if (low >= top - 1e-3f) return;
            d.Quad(new Vector3(a.x, low, a.z), new Vector3(a.x, top, a.z), new Vector3(b.x, top, b.z), new Vector3(b.x, low, b.z), n, col);
        }

        static float MinHeight(WorldMap m) { float lo = float.MaxValue; foreach (float h in m.height) lo = Mathf.Min(lo, h); return lo; }

        // ---------------- Caves ----------------

        static readonly int[] FX = { 1, -1, 0, 0, 0, 0 }, FY = { 0, 0, 1, -1, 0, 0 }, FZ = { 0, 0, 0, 0, 1, -1 };

        Mesh BuildCaves(WorldMap m, CaveGrid g, int cx, int cz)
        {
            var d = new MeshData();
            float half = m.Extent * 0.5f, s = g.voxel;
            for (int y = 0; y < g.layers; y++)
            for (int z = cz * ChunkCells; z < Mathf.Min(m.size, (cz + 1) * ChunkCells); z++)
            for (int x = cx * ChunkCells; x < Mathf.Min(m.size, (cx + 1) * ChunkCells); x++)
            {
                if (!g.Open(x, y, z) || !Visible(m, z)) continue;
                int col = z * m.size + x;
                float yb = g.bottom + y * s;
                if (yb >= m.height[col]) continue;   // open air above the ground isn't cave
                float depth = m.height[col] - yb;
                Color rock = Color.Lerp(new Color(0.62f, 0.55f, 0.48f), new Color(0.25f, 0.22f, 0.24f), Mathf.Clamp01(depth / 15f));
                float x0 = x * s - half, z0 = z * s - half;
                for (int f = 0; f < 6; f++)
                {
                    int ax = x + FX[f], ay = y + FY[f], az = z + FZ[f];
                    bool airBeyond = g.Open(ax, ay, az) || (m.InBounds(ax, az) && ay >= 0 && g.bottom + ay * s >= m.height[az * m.size + ax]);
                    if (airBeyond && Visible(m, az)) continue;
                    FaceQuad(d, f, x0, yb, z0, s, rock);
                }
            }
            return d.v.Count == 0 ? null : d.ToMesh($"caves {cx},{cz}");
        }

        static void FaceQuad(MeshData d, int f, float x0, float y0, float z0, float s, Color c)
        {
            float x1 = x0 + s, y1 = y0 + s, z1 = z0 + s;
            switch (f)
            {
                case 0: d.Quad(new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x1, y0, z1), Vector3.left, c); break;
                case 1: d.Quad(new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0), new Vector3(x0, y0, z0), Vector3.right, c); break;
                case 2: d.Quad(new Vector3(x0, y1, z0), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0), Vector3.down, c * 0.8f); break;
                case 3: d.Quad(new Vector3(x0, y0, z1), new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), Vector3.up, c); break;
                case 4: d.Quad(new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), new Vector3(x0, y0, z1), Vector3.back, c); break;
                default: d.Quad(new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y0, z0), Vector3.forward, c); break;
            }
        }

        // ---------------- Picking ----------------

        /// <summary>The visible cell a screen ray hits first (marching over the blocks), or -1.</summary>
        public int Pick(WorldMap m, Ray ray)
        {
            if (m == null) return -1;
            float half = m.Extent * 0.5f;
            float maxT = 4f * m.Extent + 200f;
            float step = m.cellSize * 0.2f;
            for (float t = 0f; t < maxT; t += step)
            {
                Vector3 p = ray.origin + ray.direction * t;
                int x = Mathf.FloorToInt((p.x + half) / m.cellSize), z = Mathf.FloorToInt((p.z + half) / m.cellSize);
                if (!m.InBounds(x, z) || !Visible(m, z)) { if (p.y < -500f) break; continue; }
                int c = z * m.size + x;
                if (p.y <= m.SurfaceHeight(c)) return c;
            }
            return -1;
        }
    }
}
