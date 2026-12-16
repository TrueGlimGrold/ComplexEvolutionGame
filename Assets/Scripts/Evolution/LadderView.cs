using System.Collections.Generic;
using Evolution.Creatures;
using Evolution.Viewing;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evolution.Sim
{
    /// <summary>
    /// Designer 2026-12-15, the ladder in the evolution scene: one step of a biome's scale ladder on screen in place of the painted world.
    /// A step below the top is its 4 chunks side by side (2 × 2, each its own variety of the ground, run apart); the top step is the tile.
    /// Every step is drawn magnified to the same size on screen, so the player can go from 1 mm to the top and see what lives at each scale.
    /// Designer 2026-12-16: every step is drawn the same way, the top too. Its ground is one surface: its chunks flow into each other, and
    /// every step below it is laid over it as a texture at its true size (its chunks side by side, again and again), with its bodies
    /// living on it, so the higher the step, the more tiny bodies there are and the more pieces of ground blend into one. Only a step's
    /// own bodies are drawn with it: visitors (stand-ins of bigger bodies, copies) live on the step above and are drawn there.
    /// </summary>
    public class LadderView
    {
        /// <summary>The side of a step on screen (m).</summary>
        public const float ShownSide = 120f;
        /// <summary>Texels and ground mesh squares along the side of the step on screen.</summary>
        public const int TexelsAcross = 256, MeshAcross = 192;
        /// <summary>A step below whose chunks are smaller than this on screen (m) is drawn as ground only (its bodies would be specks).</summary>
        public const float SmallestDrawnChunk = 0.5f;
        /// <summary>Copies of each smaller step's chunks drawn with their bodies, nearest the camera.</summary>
        public const int CopiesDrawn = 36;

        /// <summary>A chunk on screen: where its first copy lies, how much it is magnified, its colours.</summary>
        class Piece
        {
            public TiledWorld.Tile tile;
            public Vector2 corner;   // its corner on screen (the first copy's, on a step below)
            public float magnify, low, each;
            public Color[] own;      // its own ground colours, a cell each
            public Color mean;
            public CreatureViews view;
        }

        /// <summary>A step below the one shown, laid over it again and again: its chunks, and the side of one layout of them on screen.</summary>
        class Below
        {
            public readonly List<Piece> pieces = new List<Piece>();
            public int across;
            public float each, block, margin;
            public Color mean;
            public bool bodies;
        }

        readonly Transform _root;
        readonly List<Piece> _pieces = new List<Piece>();
        readonly List<Below> _below = new List<Below>();
        GameObject _ground;
        Mesh _mesh;
        Texture2D _tex;
        Material _mat;
        Color[] _px;
        float _paintedAt = -999f;
        float _each, _margin;

        // ---- Designer 2026-12-16: the chunks of a step flow into each other, as one ground ----
        // Each piece's ground goes on past its edges. A point is a smooth mix of the pieces around it: its own piece only at its middle,
        // half and half on a seam, so the step reads as one ground, not 4 squares.

        /// <summary>How wide the blend is on each side of a seam, as a share of a piece (½: all the way to the middle).</summary>
        public const float BlendShare = 0.5f;

        static float Soft(float inside, float m) => m <= 0f ? (inside >= 0f ? 1f : 0f) : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((inside + m) / (2f * m)));

        /// <summary>How much a piece counts at a point on screen (1 at its middle, ½ on its edge, 0 past the blend).</summary>
        float Weight(Piece p, Vector2 s) =>
            Soft(s.x - p.corner.x, _margin) * Soft(p.corner.x + _each - s.x, _margin) * Soft(s.y - p.corner.y, _margin) * Soft(p.corner.y + _each - s.y, _margin);

        /// <summary>A point on screen in a piece's own ground; past its edges, its edge goes on (so each piece is continuous where it is blended).</summary>
        static Vector2 Local(Piece p, Vector2 s)
        {
            var w = p.tile.sim.world;
            float x0 = -w.extent * 0.5f, side = w.activeW * w.cellSize;
            float e = Mathf.Min(side * 0.999f, side - 1e-4f);
            return new Vector2(x0 + Mathf.Clamp((s.x - p.corner.x) / p.magnify, 0f, e), x0 + Mathf.Clamp((s.y - p.corner.y) / p.magnify, 0f, e));
        }

        static float OwnHeight(Piece p, Vector2 s) => (p.tile.sim.world.GroundHeight(Local(p, s)) - p.low) * p.magnify;

        static Color OwnColour(Piece p, Vector2 s)
        {
            var w = p.tile.sim.world;
            var q = Local(p, s);
            float x0 = -w.extent * 0.5f;
            int n = w.activeW;
            int x = Mathf.Clamp(Mathf.FloorToInt((q.x - x0) / w.cellSize), 0, n - 1), z = Mathf.Clamp(Mathf.FloorToInt((q.y - x0) / w.cellSize), 0, n - 1);
            return p.own[z * n + x];
        }

        /// <summary>The ground's height on screen at a point: the pieces there, blended.</summary>
        float Height(Vector2 s)
        {
            float sum = 0f, ws = 0f;
            foreach (var p in _pieces)
            {
                if (p.tile.sim == null) continue;
                float wt = Weight(p, s);
                if (wt <= 1e-4f) continue;
                sum += wt * OwnHeight(p, s); ws += wt;
            }
            return ws > 0f ? sum / ws : 0f;
        }

        Color Colour(Vector2 s)
        {
            Color sum = default; float ws = 0f;
            foreach (var p in _pieces)
            {
                if (p.tile.sim == null || p.own == null) continue;
                float wt = Weight(p, s);
                if (wt <= 1e-4f) continue;
                sum += wt * OwnColour(p, s); ws += wt;
            }
            return ws > 0f ? sum / ws : sum;
        }

        static float Wrap(float a, float m) { float r = Mod(a + m * 0.5f, m); return r - m * 0.5f; }

        /// <summary>A step below's ground colour at a point on screen: its chunks laid side by side again and again, blended at their seams
        /// (their average where one layout of them is smaller than a texel or two).</summary>
        static Color BelowColour(Below b, Vector2 s, float texel)
        {
            if (b.block < 2f * texel) return b.mean;
            Color sum = default; float ws = 0f;
            foreach (var p in b.pieces)
            {
                if (p.own == null) continue;
                var mid = p.corner + new Vector2(b.each * 0.5f, b.each * 0.5f);
                var d = new Vector2(Wrap(s.x - mid.x, b.block), Wrap(s.y - mid.y, b.block));   // (the nearest copy of the piece)
                float wt = Soft(b.each * 0.5f - Mathf.Abs(d.x), b.margin) * Soft(b.each * 0.5f - Mathf.Abs(d.y), b.margin);
                if (wt <= 1e-4f) continue;
                sum += wt * OwnColour(p, mid + d); ws += wt;
            }
            return ws > 0f ? sum / ws : b.mean;
        }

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

        static bool OwnBody(Creature c) => !c.dead && !c.Visitor;

        /// <summary>Shows one step of a tile's ladder (rebuilt only when it changes).</summary>
        public void Show(TiledWorld.Tile top, int step, int section = -1)
        {
            var steps = Steps(top);
            step = Mathf.Clamp(step, 0, steps.Count - 1);
            var chunks = EvolutionSimulation.SectionOf(steps[step], section);   // (designer 2026-12-16: one of its 4 chunks, or all)
            var wantBelow = new List<TiledWorld.Tile>();
            for (int j = step - 1; j >= 0; j--) foreach (var t in steps[j]) if (t.sim != null) wantBelow.Add(t);
            var haveBelow = new List<TiledWorld.Tile>();
            foreach (var b in _below) foreach (var p in b.pieces) haveBelow.Add(p.tile);
            bool same = top == Top && step == Step && chunks.Count == _pieces.Count && wantBelow.Count == haveBelow.Count;
            for (int i = 0; same && i < chunks.Count; i++) same = _pieces[i].tile == chunks[i] && _pieces[i].tile.sim != null;
            for (int i = 0; same && i < wantBelow.Count; i++) same = wantBelow[i] == haveBelow[i];
            if (same) return;
            Clear();
            Top = top; Step = step;
            int g = Mathf.CeilToInt(Mathf.Sqrt(chunks.Count) - 1e-4f);
            float each = ShownSide / g;
            _each = each; _margin = chunks.Count > 1 ? BlendShare * each : 0f;
            float magnify = 1f;
            for (int i = 0; i < chunks.Count; i++)
            {
                var t = chunks[i];
                if (t.sim == null) continue;
                var w = t.sim.world;
                float side = w.activeW * w.cellSize;
                Side = side;
                var p = new Piece
                {
                    tile = t, magnify = each / Mathf.Max(1e-9f, side), each = each,
                    corner = new Vector2(-ShownSide * 0.5f + (i % g) * each, -ShownSide * 0.5f + (i / g) * each),
                };
                magnify = p.magnify;
                p.low = float.MaxValue;
                for (int z = 0; z < w.activeH; z++) for (int x = 0; x < w.activeW; x++) p.low = Mathf.Min(p.low, w.height[z * w.size + x]);
                p.view = new CreatureViews(_root) { magnify = p.magnify, show = OwnBody };
                var pc = p;
                p.view.placeAt = q => At(pc, q);
                _pieces.Add(p);
            }
            // The steps below, each at its true size under this step's magnification, its chunks side by side again and again.
            for (int j = step - 1; j >= 0; j--)
            {
                var b = new Below();
                int gb = Mathf.CeilToInt(Mathf.Sqrt(steps[j].Count) - 1e-4f);
                b.across = gb;
                for (int i = 0; i < steps[j].Count; i++)
                {
                    var t = steps[j][i];
                    if (t.sim == null) continue;
                    var w = t.sim.world;
                    b.each = w.activeW * w.cellSize * magnify;
                    var p = new Piece { tile = t, magnify = magnify, corner = new Vector2(-ShownSide * 0.5f + (i % gb) * b.each, -ShownSide * 0.5f + (i / gb) * b.each) };
                    p.each = b.each;
                    b.pieces.Add(p);
                }
                if (b.pieces.Count == 0) continue;
                b.block = gb * b.each;
                b.margin = b.pieces.Count > 1 ? BlendShare * b.each : 0f;
                b.bodies = b.each >= SmallestDrawnChunk;
                if (b.bodies)
                    foreach (var p in b.pieces)
                    {
                        p.view = new CreatureViews(_root) { magnify = magnify, show = OwnBody, repeats = new List<Vector2>(), heightAt = Height };
                        var pc = p;
                        p.view.placeAt = q => AtBelow(pc, q);
                    }
                _below.Add(b);
            }
            BuildGround();
            _paintedAt = -999f;
            Paint();
        }


        /// <summary>Where a point of a piece's own ground is on screen.</summary>
        Vector3 At(Piece p, Vector2 q)
        {
            var w = p.tile.sim.world;
            float x0 = -w.extent * 0.5f, side = w.activeW * w.cellSize;
            float lx = Mod(q.x - x0, side), lz = Mod(q.y - x0, side);
            var s = new Vector2(p.corner.x + lx * p.magnify, p.corner.y + lz * p.magnify);
            return new Vector3(s.x, Height(s), s.y);   // (standing on the blended ground)
        }

        /// <summary>Where a point of a smaller step's chunk is on screen, in its first copy (its other copies are offsets from it).</summary>
        Vector3 AtBelow(Piece p, Vector2 q)
        {
            var w = p.tile.sim.world;
            float x0 = -w.extent * 0.5f, side = w.activeW * w.cellSize;
            var s = new Vector2(p.corner.x + Mod(q.x - x0, side) * p.magnify, p.corner.y + Mod(q.y - x0, side) * p.magnify);
            return new Vector3(s.x, 0f, s.y);   // (the height is the ground's at each copy)
        }

        /// <summary>The height of the ground on screen under a point (for the camera).</summary>
        public float GroundAt(Vector2 s) => _pieces.Count > 0 ? Height(s) : 0f;

        /// <summary>One ground for the whole step (designer 2026-12-16: no seams between its chunks): a mesh over the step on screen,
        /// standing on the blended heights, and one texture.</summary>
        void BuildGround()
        {
            int n = MeshAcross, cw = n + 1;
            float step = ShownSide / n, x0 = -ShownSide * 0.5f;
            var verts = new Vector3[cw * cw];
            var uv = new Vector2[verts.Length];
            for (int z = 0; z <= n; z++)
            for (int x = 0; x <= n; x++)
            {
                var s = new Vector2(x0 + x * step, x0 + z * step);
                verts[z * cw + x] = new Vector3(s.x, Height(s), s.y);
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
            _mesh = new Mesh { name = "Ladder ground", hideFlags = HideFlags.DontSave, indexFormat = verts.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            _mesh.vertices = verts; _mesh.uv = uv; _mesh.triangles = tris;
            _mesh.RecalculateNormals(); _mesh.RecalculateBounds();
            // (the painted world's ground shader: the colour in RGB and snow in A)
            _tex = new Texture2D(TexelsAcross, TexelsAcross, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            _px = new Color[TexelsAcross * TexelsAcross];
            var sh = Shader.Find("Evolution/Ground") ?? Shader.Find("Standard");
            _mat = new Material(sh) { hideFlags = HideFlags.DontSave, mainTexture = _tex, name = "Ladder ground (runtime)" };
            _mat.SetFloat("_DetailScale", 0.6f);
            _ground = new GameObject("Ladder ground") { hideFlags = HideFlags.DontSave };
            _ground.transform.SetParent(_root, false);
            _ground.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var r = _ground.AddComponent<MeshRenderer>();
            r.sharedMaterial = _mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>A chunk's own ground colours as it looks now: soil, grass, dry ground, water; snow in the alpha.</summary>
        static void OwnColours(Piece p)
        {
            var w = p.tile.sim.world;
            var soil = w.SoilColours;
            int n = w.activeW;
            if (p.own == null || p.own.Length != n * n) p.own = new Color[n * n];
            Color sum = default;
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int cell = z * w.size + x;
                var c = GroundLook.Natural(w, p.tile.sim.settings, soil[cell], cell, p.tile.sim.Day, out float snow);
                if (w.openWater[cell]) c = new Color(0.25f, 0.45f, 0.65f);
                c.a = snow;
                p.own[z * n + x] = c;
                sum += c;
            }
            p.mean = sum / Mathf.Max(1, n * n);
        }

        /// <summary>Colours the step's ground as it looks now (at most twice a second): its own chunks blended, and every step below laid
        /// over it, each counting as much as the step itself.</summary>
        void Paint()
        {
            float now = Time.realtimeSinceStartup;
            if (now - _paintedAt < 0.5f || _tex == null) return;
            _paintedAt = now;
            foreach (var p in _pieces) if (p.tile.sim != null) OwnColours(p);
            foreach (var b in _below)
            {
                Color sum = default; int k = 0;
                foreach (var p in b.pieces) if (p.tile.sim != null) { OwnColours(p); sum += p.mean; k++; }
                b.mean = k > 0 ? sum / k : default;
            }
            int n = TexelsAcross;
            float texel = ShownSide / n, x0 = -ShownSide * 0.5f;
            float share = 1f / (1 + _below.Count);
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                var s = new Vector2(x0 + (x + 0.5f) * texel, x0 + (z + 0.5f) * texel);
                var c = Colour(s);
                if (_below.Count > 0)
                {
                    c *= share;
                    foreach (var b in _below) c += share * BelowColour(b, s, texel);
                }
                _px[z * n + x] = c;
            }
            _tex.SetPixels(_px);
            _tex.Apply();
        }

        /// <summary>Bodies drawn on the step shown, its own and the steps' below it (whole bodies and far shapes).</summary>
        public int Drawn
        {
            get
            {
                int n = 0;
                foreach (var p in _pieces) if (p.view != null) n += p.view.RigCount + p.view.ImpostorCount;
                foreach (var b in _below) foreach (var p in b.pieces) if (p.view != null) n += p.view.RigCount + p.view.ImpostorCount;
                return n;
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
            // The steps below: their chunks' copies nearest the point the camera looks at, each with the chunk's bodies on it.
            var focus = Focus(cam);
            foreach (var b in _below)
            {
                if (!b.bodies) continue;
                var blocks = Nearest(b, focus);
                foreach (var p in b.pieces)
                {
                    if (p.tile.sim == null || p.view == null) continue;
                    p.view.repeats.Clear();
                    var first = p.corner + new Vector2(b.each * 0.5f, b.each * 0.5f);
                    foreach (var o in blocks) p.view.repeats.Add(o);
                    p.view.repeats.Sort((u, v) => (first + u - focus).sqrMagnitude.CompareTo((first + v - focus).sqrMagnitude));
                    p.view.detailDistance = detailDistance; p.view.drawDistance = drawDistance;
                    p.view.Sync(p.tile.Pop, cam);
                }
            }
        }

        /// <summary>The point on the ground the camera looks at (the middle of the step without a camera).</summary>
        static Vector2 Focus(Camera cam)
        {
            if (cam == null) return Vector2.zero;
            var t = cam.transform;
            var f = t.forward;
            if (f.y < -0.05f) { float k = -t.position.y / f.y; var g = t.position + f * k; return new Vector2(g.x, g.z); }
            return new Vector2(t.position.x, t.position.z);
        }

        /// <summary>The offsets of the copies of a step below nearest a point, inside the step shown.</summary>
        static List<Vector2> Nearest(Below b, Vector2 focus)
        {
            var list = new List<Vector2>();
            float half = ShownSide * 0.5f;
            int per = Mathf.Max(1, Mathf.RoundToInt(ShownSide / b.block));
            int cx = Mathf.Clamp(Mathf.FloorToInt((focus.x + half) / b.block), 0, per - 1), cz = Mathf.Clamp(Mathf.FloorToInt((focus.y + half) / b.block), 0, per - 1);
            int r = Mathf.CeilToInt(Mathf.Sqrt(CopiesDrawn) * 0.5f) + 1;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int x = cx + dx, z = cz + dz;
                if (x < 0 || z < 0 || x >= per || z >= per) continue;
                list.Add(new Vector2(x * b.block, z * b.block));
            }
            var mid = new Vector2(-half + b.block * 0.5f, -half + b.block * 0.5f);
            list.Sort((u, v) => (mid + u - focus).sqrMagnitude.CompareTo((mid + v - focus).sqrMagnitude));
            if (list.Count > CopiesDrawn) list.RemoveRange(CopiesDrawn, list.Count - CopiesDrawn);
            return list;
        }

        /// <summary>A line about the step shown: its scale, chunks and bodies (its own: visitors are counted apart).</summary>
        public string Describe()
        {
            if (Top == null || _pieces.Count == 0) return "";
            int bodies = 0, ins = 0, forms = 0, eating = 0, fighting = 0, breeding = 0, moving = 0, smaller = 0;
            var seen = new HashSet<CreatureForm>();
            foreach (var p in _pieces)
                foreach (var c in p.tile.Pop.creatures)
                {
                    if (c.dead) continue;
                    if (c.Visitor) { ins++; continue; }
                    bodies++;
                    if (seen.Add(c.form)) forms++;
                    // (designer 2026-12-16: what the bodies on this step are doing right now)
                    if (c.activity == CreatureActivity.Eat && c.state == CreatureState.Acting && !c.form.rooted) eating++;
                    else if (c.activity == CreatureActivity.Attack) fighting++;
                    else if (c.activity == CreatureActivity.Reproduce) breeding++;
                    else if (c.state == CreatureState.Moving) moving++;
                }
            foreach (var b in _below) foreach (var p in b.pieces) foreach (var c in p.tile.Pop.creatures) if (OwnBody(c)) smaller++;
            string side = Side < 0.01f ? $"{Side * 1000f:0.#} mm" : Side < 1f ? $"{Side * 100f:0.#} cm" : $"{Side:0.#} m";
            string doing = eating + fighting + breeding + moving > 0 ? $" — now: {eating} eating, {fighting} attacking, {breeding} breeding, {moving} on the move" : "";
            string under = _below.Count > 0 ? $"; the {_below.Count} smaller step{(_below.Count > 1 ? "s" : "")} laid over its ground ({smaller} bodies, drawn again and again)" : "";
            return $"{side} {(_pieces.Count > 1 ? $"× {_pieces.Count} chunks side by side" : "(the whole biome)")}: {bodies} bodies, {forms} forms" + (ins > 0 ? $" (and {ins} visitors from the steps above, not drawn)" : "") + doing + under
                   + $"; day {(_pieces.Count > 0 ? _pieces[0].tile.sim.Day : 0f):0.#} here";
        }

        public void Clear()
        {
            foreach (var p in _pieces) p.view?.Clear();
            foreach (var b in _below) foreach (var p in b.pieces) p.view?.Clear();
            Instancing.Kill(_ground);
            Instancing.Kill(_mesh);
            Instancing.Kill(_tex);
            Instancing.Kill(_mat);
            _ground = null; _mesh = null; _tex = null; _mat = null;
            _pieces.Clear();
            _below.Clear();
            Top = null;
        }

        static float Mod(float a, float m) { float r = a % m; return r < 0f ? r + m : r; }
    }
}
