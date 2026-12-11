using System.Collections.Generic;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Step 207, the whole world on screen: each painted square of the world shows the bodies of its biome's tile, laid over the
    /// world's own ground. A square bigger than its tile shows the tile several times side by side (it wraps, so the copies meet
    /// without a seam), and each square's copies are shifted by their own amount so the repeats don't line up from square to square.
    /// </summary>
    public class TileViews
    {
        class Copy
        {
            public CreatureViews view;
            public TiledWorld.Tile tile;
            public Vector2 origin;   // the square's corner in the world (m)
            public Vector2 shift;    // 0..1 of the tile, per square
            public int ix, iz;       // which copy inside the square
            public int turn;         // quarter turns (0-3) of the square's copies
            public bool mirror;      // the square's copies are mirrored left to right
        }

        readonly List<Copy> _copies = new List<Copy>();
        readonly SimWorld _world;
        readonly float _square;

        public TileViews(Transform root, TiledWorld tiles, SimWorld world, int seed)
        {
            _world = world;
            int n = tiles.map.size;
            _square = world.extent / n;
            // Enough copies to cover a square with the smallest tile (one painted square of SquareCells cells).
            float smallest = TiledWorld.SquareCells * world.cellSize;
            int k = Mathf.Max(1, Mathf.CeilToInt(_square / smallest - 1e-3f));
            foreach (var t in tiles.tiles)
                foreach (int q in t.squares)
                {
                    var origin = new Vector2(-world.extent * 0.5f + (q % n) * _square, -world.extent * 0.5f + (q / n) * _square);
                    var rng = new System.Random(unchecked(seed ^ 0x7e11 ^ q * 7919));   // each square its own (a split square leaves the rest as they were)
                    var shift = new Vector2((float)rng.NextDouble(), (float)rng.NextDouble());
                    int turn = rng.Next(4); bool mirror = rng.Next(2) == 0;
                    if (t.playerMade) { shift = Vector2.zero; turn = 0; mirror = false; }
                    for (int iz = 0; iz < k; iz++)
                    for (int ix = 0; ix < k; ix++)
                    {
                        var c = new Copy { tile = t, origin = origin, shift = shift, ix = ix, iz = iz, turn = turn, mirror = mirror, view = new CreatureViews(root) };
                        c.view.placeAt = p => _world.At(Place(c, p));
                        c.view.show = b => { var at = Place(c, b.pos); return Inside(c, at) && SameGround(c, b.pos, at); };
                        c.view.turnHeading = h => Turn(c, h);
                        _copies.Add(c);
                    }
                }
        }

        /// <summary>Where a point of a tile is drawn by one copy (world metres, on the ground plane).</summary>
        static Vector2 Place(Copy c, Vector2 p)
        {
            var w = c.tile.sim.world;
            float sx = w.activeW * w.cellSize, sz = w.activeH * w.cellSize, x0 = -w.extent * 0.5f;
            float lx = Mod(p.x - x0 + c.shift.x * sx, sx), lz = Mod(p.y - x0 + c.shift.y * sz, sz);
            if (c.mirror) lx = sx - lx;
            int turn = Turns(c, sx, sz);
            for (int i = 0; i < turn; i++) { float t = lx; lx = lz; lz = sx - t; }   // a quarter turn (only on a square tile)
            if (turn == 0 && c.turn == 2) { lx = sx - lx; lz = sz - lz; }          // a long tile turns only by a half
            return c.origin + new Vector2(c.ix * sx + lx, c.iz * sz + lz);
        }

        /// <summary>Quarter turns a copy makes: any on a square tile; on a long one, none (a half turn is done apart).</summary>
        static int Turns(Copy c, float sx, float sz) => Mathf.Abs(sx - sz) < 1e-3f ? c.turn : 0;

        /// <summary>A body's heading as its copy draws it (mirrored, then turned like the ground under it).</summary>
        static float Turn(Copy c, float h)
        {
            var w = c.tile.sim.world;
            float sx = w.activeW * w.cellSize, sz = w.activeH * w.cellSize;
            if (c.mirror) h = -h;
            int q = Turns(c, sx, sz);
            return h + 90f * (q > 0 ? q : c.turn == 2 ? 2 : 0);
        }

        bool Inside(Copy c, Vector2 q) => q.x >= c.origin.x && q.x < c.origin.x + _square && q.y >= c.origin.y && q.y < c.origin.y + _square;

        /// <summary>A body is drawn only on ground like its own: one on water over the world's water, one on land over land.</summary>
        bool SameGround(Copy c, Vector2 tilePos, Vector2 at)
        {
            var tw = c.tile.sim.world;
            int a = tw.CellOf(tilePos), b = _world.CellOf(at);
            if (a < 0 || b < 0) return true;
            return tw.openWater[a] == _world.openWater[b];
        }

        static float Mod(float a, float m) { float r = a % m; return r < 0f ? r + m : r; }

        public int RigCount { get { int n = 0; foreach (var c in _copies) n += c.view.RigCount; return n; } }
        public int ImpostorCount { get { int n = 0; foreach (var c in _copies) n += c.view.ImpostorCount; return n; } }

        public void Sync(Camera cam, float detailDistance, float drawDistance)
        {
            foreach (var c in _copies)
            {
                c.view.detailDistance = detailDistance; c.view.drawDistance = drawDistance;
                if (c.tile.sim != null) c.view.Sync(c.tile.Pop, cam);   // (a biome kept as text shows nothing until its turn)
            }
        }

        public void Clear() { foreach (var c in _copies) c.view.Clear(); _copies.Clear(); }

        int _picked = -1;   // the copy the selected body was clicked in (it is followed there)

        /// <summary>The tile body under a click (a generous sphere round each drawn copy), nearer than <paramref name="bestT"/>.</summary>
        public Creature Pick(Ray ray, ref float bestT)
        {
            Creature best = null;
            for (int i = 0; i < _copies.Count; i++)
            {
                var c = _copies[i];
                if (c.tile.sim == null) continue;
                foreach (var b in c.tile.Pop.creatures)
                {
                    if (b.dead) continue;
                    var at = Place(c, b.pos);
                    if (!Inside(c, at) || !SameGround(c, b.pos, at)) continue;
                    var p = _world.At(at, Mathf.Max(b.form.Radius, 0.5f * CreaturePopulation.HeightNow(b)));
                    if (EvolutionSimulation.RaySphere(ray, p, Mathf.Max(0.6f, CreaturePopulation.Reach(b) * 0.6f), out float t) && t < bestT)
                    { bestT = t; best = b; _picked = i; }
                }
            }
            return best;
        }

        /// <summary>Where a point <paramref name="p"/> of tile body <paramref name="b"/>'s tile is drawn, in the copy it is followed in
        /// (the one it was clicked in while it stays there, else another that shows it); null if no copy shows it.</summary>
        public Vector2? DrawnAt(Creature b, Vector2 p)
        {
            bool Shows(Copy c) => c.tile.sim != null && c.tile.Pop.creatures.Contains(b) && Inside(c, Place(c, b.pos));
            if (_picked >= 0 && _picked < _copies.Count && Shows(_copies[_picked])) return Place(_copies[_picked], p);
            for (int i = 0; i < _copies.Count; i++)
                if (Shows(_copies[i])) { _picked = i; return Place(_copies[i], p); }
            return null;
        }

        /// <summary>The tile simulation a body lives in (null if none of the tiles holds it).</summary>
        public static EvolutionSim SimOf(TiledWorld tiles, Creature b)
        {
            if (tiles == null || b == null) return null;
            foreach (var t in tiles.tiles) if (t.Pop != null && t.Pop.creatures.Contains(b)) return t.sim;
            return null;
        }
    }
}
