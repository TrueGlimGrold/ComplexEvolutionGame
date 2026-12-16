using System.Collections.Generic;
using Evolution.Creatures;
using Evolution.Viewing;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evolution.Sim
{
    /// <summary>
    /// Designer 2026-12-15, the ladder in the evolution scene: one step of a biome's scale ladder on screen in place of the painted world.
    /// A step below the top is its 4 chunks side by side (2 × 2, each its own variety of the ground, run apart); the top step is the tile
    /// alone. Every step is drawn magnified to the same size on screen, its ground and its bodies, so the player can go from 1 mm to the
    /// top and see what lives at each scale.
    /// </summary>
    public class LadderView
    {
        /// <summary>The side of a step on screen (m).</summary>
        public const float ShownSide = 120f;

        class Piece
        {
            public TiledWorld.Tile tile;
            public Vector2 corner;   // its corner on screen
            public float magnify, low;
            public GameObject ground;
            public Mesh mesh;
            public Color[] px;
            public Texture2D tex;
            public Material mat;
            public CreatureViews view;
        }

        readonly Transform _root;
        readonly List<Piece> _pieces = new List<Piece>();
        float _paintedAt = -999f;

        public TiledWorld.Tile Top { get; private set; }
        public int Step { get; private set; }
        public float Side { get; private set; }

        public LadderView(Transform parent)
        {
            _root = new GameObject("Ladder view") { hideFlags = HideFlags.DontSave }.transform;
            _root.SetParent(parent, false);
        }

        /// <summary>The steps of a biome's ladder, smallest first (each its chunks; the last, the tile).</summary>
        public static List<List<TiledWorld.Tile>> Steps(TiledWorld.Tile top) => TiledWorld.Scales(top);

        /// <summary>Shows one step of a tile's ladder (rebuilt only when it changes).</summary>
        public void Show(TiledWorld.Tile top, int step)
        {
            var steps = Steps(top);
            step = Mathf.Clamp(step, 0, steps.Count - 1);
            var chunks = steps[step];
            bool same = top == Top && step == Step && chunks.Count == _pieces.Count;
            for (int i = 0; same && i < chunks.Count; i++) same = _pieces[i].tile == chunks[i] && _pieces[i].tile.sim != null;
            if (same) return;
            Clear();
            Top = top; Step = step;
            int g = Mathf.CeilToInt(Mathf.Sqrt(chunks.Count) - 1e-4f);
            float each = ShownSide / g;
            for (int i = 0; i < chunks.Count; i++)
            {
                var t = chunks[i];
                if (t.sim == null) continue;
                var w = t.sim.world;
                float side = w.activeW * w.cellSize;
                Side = side;
                var p = new Piece
                {
                    tile = t, magnify = each / Mathf.Max(1e-9f, side),
                    corner = new Vector2(-ShownSide * 0.5f + (i % g) * each, -ShownSide * 0.5f + (i / g) * each),
                };
                p.low = float.MaxValue;
                for (int z = 0; z < w.activeH; z++) for (int x = 0; x < w.activeW; x++) p.low = Mathf.Min(p.low, w.height[z * w.size + x]);
                BuildGround(p);
                p.view = new CreatureViews(_root) { magnify = p.magnify };
                var pc = p;
                p.view.placeAt = q => At(pc, q);
                _pieces.Add(p);
            }
            _paintedAt = -999f;
        }

        /// <summary>Where a point of a piece's own ground is on screen.</summary>
        Vector3 At(Piece p, Vector2 q)
        {
            var w = p.tile.sim.world;
            float x0 = -w.extent * 0.5f, side = w.activeW * w.cellSize;
            float lx = Mod(q.x - x0, side), lz = Mod(q.y - x0, side);
            float h = (w.GroundHeight(new Vector2(x0 + lx, x0 + lz)) - p.low) * p.magnify;
            return new Vector3(p.corner.x + lx * p.magnify, h, p.corner.y + lz * p.magnify);
        }

        /// <summary>The height of the ground on screen under a point (for the camera).</summary>
        public float GroundAt(Vector2 s)
        {
            foreach (var p in _pieces)
            {
                float each = p.tile.sim.world.activeW * p.tile.sim.world.cellSize * p.magnify;
                if (s.x < p.corner.x || s.y < p.corner.y || s.x >= p.corner.x + each || s.y >= p.corner.y + each) continue;
                var w = p.tile.sim.world;
                float x0 = -w.extent * 0.5f;
                return (w.GroundHeight(new Vector2(x0 + (s.x - p.corner.x) / p.magnify, x0 + (s.y - p.corner.y) / p.magnify)) - p.low) * p.magnify;
            }
            return 0f;
        }

        void BuildGround(Piece p)
        {
            var w = p.tile.sim.world;
            int n = w.activeW, cw = n + 1;
            var verts = new Vector3[cw * cw];
            var uv = new Vector2[verts.Length];
            float x0 = -w.extent * 0.5f;
            for (int z = 0; z <= n; z++)
            for (int x = 0; x <= n; x++)
            {
                var q = new Vector2(x0 + Mathf.Min(x, n - 0.001f) * w.cellSize, x0 + Mathf.Min(z, n - 0.001f) * w.cellSize);
                float h = (w.GroundHeight(q) - p.low) * p.magnify;
                verts[z * cw + x] = new Vector3(p.corner.x + x * w.cellSize * p.magnify, h, p.corner.y + z * w.cellSize * p.magnify);
                uv[z * cw + x] = new Vector2((float)x / n, (float)z / n);
            }
            var tris = new int[n * n * 6];
            int t = 0;
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int a = z * cw + x, b = a + 1, c = a + cw + 1, d = a + cw;
                tris[t++] = a; tris[t++] = d; tris[t++] = b;
                tris[t++] = b; tris[t++] = d; tris[t++] = c;
            }
            p.mesh = new Mesh { name = "Ladder ground", hideFlags = HideFlags.DontSave, indexFormat = verts.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            p.mesh.vertices = verts; p.mesh.uv = uv; p.mesh.triangles = tris;
            p.mesh.RecalculateNormals(); p.mesh.RecalculateBounds();
            // (the painted world's ground shader: a texel per cell, the colour in RGB and snow in A)
            p.tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            p.px = new Color[n * n];
            var sh = Shader.Find("Evolution/Ground") ?? Shader.Find("Standard");
            p.mat = new Material(sh) { hideFlags = HideFlags.DontSave, mainTexture = p.tex, name = "Ladder ground (runtime)" };
            p.mat.SetFloat("_DetailScale", 0.6f);
            p.ground = new GameObject("Ladder piece " + p.tile.variety) { hideFlags = HideFlags.DontSave };
            p.ground.transform.SetParent(_root, false);
            p.ground.AddComponent<MeshFilter>().sharedMesh = p.mesh;
            var r = p.ground.AddComponent<MeshRenderer>();
            r.sharedMaterial = p.mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Colours each piece's ground as it looks now (at most twice a second): soil, grass, dry ground, water; snow in the alpha.</summary>
        void Paint()
        {
            float now = Time.realtimeSinceStartup;
            if (now - _paintedAt < 0.5f) return;
            _paintedAt = now;
            foreach (var p in _pieces)
            {
                if (p.tile.sim == null) continue;
                var w = p.tile.sim.world;
                var soil = w.SoilColours;
                int n = w.activeW;
                for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int cell = z * w.size + x;
                    var c = GroundLook.Natural(w, p.tile.sim.settings, soil[cell], cell, p.tile.sim.Day, out float snow);
                    if (w.openWater[cell]) c = new Color(0.25f, 0.45f, 0.65f);
                    c.a = snow;
                    p.px[z * n + x] = c;
                }
                p.tex.SetPixels(p.px);
                p.tex.Apply();
            }
        }

        public void Sync(Camera cam, float detailDistance, float drawDistance)
        {
            Paint();
            foreach (var p in _pieces)
            {
                if (p.tile.sim == null) continue;
                p.view.detailDistance = detailDistance; p.view.drawDistance = drawDistance;
                p.view.Sync(p.tile.Pop, cam);
            }
        }

        /// <summary>A line about the step shown: its scale, chunks and bodies.</summary>
        public string Describe()
        {
            if (Top == null || _pieces.Count == 0) return "";
            int bodies = 0, ins = 0, forms = 0;
            var seen = new HashSet<CreatureForm>();
            foreach (var p in _pieces)
                foreach (var c in p.tile.Pop.creatures)
                {
                    if (c.dead) continue;
                    if (c.Visitor) { ins++; continue; }
                    bodies++;
                    if (seen.Add(c.form)) forms++;
                }
            string side = Side < 0.01f ? $"{Side * 1000f:0.#} mm" : Side < 1f ? $"{Side * 100f:0.#} cm" : $"{Side:0.#} m";
            return $"{side} {(_pieces.Count > 1 ? $"× {_pieces.Count} chunks side by side" : "(the biome's tile)")}: {bodies} bodies, {forms} forms" + (ins > 0 ? $", {ins} stand-ins of bigger bodies" : "");
        }

        public void Clear()
        {
            foreach (var p in _pieces)
            {
                p.view?.Clear();
                Instancing.Kill(p.ground);
                Instancing.Kill(p.mesh);
                Instancing.Kill(p.tex);
                Instancing.Kill(p.mat);
            }
            _pieces.Clear();
            Top = null;
        }

        static float Mod(float a, float m) { float r = a % m; return r < 0f ? r + m : r; }
    }
}
