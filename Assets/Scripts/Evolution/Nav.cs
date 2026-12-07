using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>Where a navigation node lies: on the open ground, on a cave floor, or on the water.</summary>
    public enum NavLayer : byte { Ground, Cave, Water }

    /// <summary>What a link asks of the body that takes it (roadmap step 172).</summary>
    public enum NavNeed : byte { Walk, Climb, Swim }

    /// <summary>A place in the coarse navigation graph: a patch of floor a few metres across that a walker can cross without climbing.</summary>
    public struct NavNode
    {
        public Vector3 pos;
        public NavLayer layer;
        public int chunk, cell;
        /// <summary>First link in <see cref="NavGraph.links"/> and how many.</summary>
        public int firstLink, linkCount;
    }

    /// <summary>A way from one node to a neighbour: its length, how much it rises, and what it needs.</summary>
    public struct NavLink
    {
        public int to;
        public NavNeed need;
        public float length, rise;
        /// <summary>Steepest slope on the way, degrees (90 for a wall).</summary>
        public float angle;
    }

    /// <summary>
    /// The coarse navigation graph (roadmap step 172). The world is cut into blocks of <see cref="Block"/> × Block cells in
    /// every chunk; inside a block, the cells a walker can cross between (neighbours less than 30° apart) form one node, so a
    /// terrace above a cliff and the ledge below it are two nodes. Open water is its own layer, and each chunk's cave floors
    /// make nodes too, joined to the ground at the mouths. Links join neighbouring nodes and say what they need: walking,
    /// climbing (with the angle) or swimming. A body's movement
    /// choice (step 163) puts a cost on each link from its ability card, so each body finds its own way.
    /// </summary>
    public class NavGraph
    {
        public const int Block = 4;
        public const float WalkSlope = 30f;
        public readonly List<NavNode> nodes = new List<NavNode>();
        public readonly List<NavLink> links = new List<NavLink>();
        /// <summary>Node index of every ground or water cell, and of every cave floor voxel (by chunk, voxel index).</summary>
        public int[] nodeOfCell;
        public Dictionary<long, int> nodeOfCaveVoxel = new Dictionary<long, int>();
        public int[] firstNodeOfChunk, nodeCountOfChunk;
        readonly SimWorld _w;

        public NavGraph(SimWorld w)
        {
            _w = w;
            Build();
        }

        static long CaveKey(int chunk, int voxel) => ((long)chunk << 32) | (uint)voxel;

        public int NodeAt(Vector3 p)
        {
            var flat = new Vector2(p.x, p.z);
            int cell = _w.CellOf(flat);
            if (cell < 0) return -1;
            if (p.y < _w.height[cell] - 0.5f)
            {
                int ch = _w.ChunkOfCell[cell];
                var v = _w.Cave(ch);
                if (v != null)
                {
                    int x = cell % _w.size - v.x0, z = cell / _w.size - v.z0;
                    for (int dy = 0; dy >= -2; dy--)
                    {
                        int y = v.LayerOf(p.y) + dy;
                        if (v.In(x, y, z) && nodeOfCaveVoxel.TryGetValue(CaveKey(ch, v.Index(x, y, z)), out int n)) return n;
                    }
                }
            }
            return nodeOfCell[cell];
        }

        void Build()
        {
            var w = _w;
            int size = w.size;
            nodeOfCell = new int[w.CellCount];
            for (int i = 0; i < nodeOfCell.Length; i++) nodeOfCell[i] = -1;
            var chunks = w.Chunks;
            firstNodeOfChunk = new int[chunks.Length];
            nodeCountOfChunk = new int[chunks.Length];
            var stack = new Stack<int>();
            // ---- nodes: ground and water clusters inside each block, then cave floors ----
            foreach (var k in chunks)
            {
                firstNodeOfChunk[k.index] = nodes.Count;
                for (int bz = k.z0; bz < k.z0 + k.cellsZ; bz += Block)
                for (int bx = k.x0; bx < k.x0 + k.cellsX; bx += Block)
                {
                    int ex = Mathf.Min(bx + Block, k.x0 + k.cellsX), ez = Mathf.Min(bz + Block, k.z0 + k.cellsZ);
                    for (int z = bz; z < ez; z++)
                    for (int x = bx; x < ex; x++)
                    {
                        int c = z * size + x;
                        if (nodeOfCell[c] >= 0) continue;
                        bool deep = w.openWater[c] && !w.wadeable[c];
                        int id = nodes.Count;
                        Vector3 sum = Vector3.zero; int count = 0;
                        stack.Push(c); nodeOfCell[c] = id;
                        while (stack.Count > 0)
                        {
                            int a = stack.Pop();
                            Vector2 cc = w.CellCenter(a);
                            sum += new Vector3(cc.x, w.height[a], cc.y); count++;
                            int ax = a % size, az = a / size;
                            for (int d = 0; d < 4; d++)
                            {
                                int nx = ax + (d == 0 ? 1 : d == 1 ? -1 : 0), nz = az + (d == 2 ? 1 : d == 3 ? -1 : 0);
                                if (nx < bx || nz < bz || nx >= ex || nz >= ez) continue;
                                int b = nz * size + nx;
                                if (nodeOfCell[b] >= 0) continue;
                                bool bDeep = w.openWater[b] && !w.wadeable[b];
                                if (bDeep != deep) continue;
                                if (!deep && SlopeBetween(a, b) > WalkSlope) continue;
                                nodeOfCell[b] = id; stack.Push(b);
                            }
                        }
                        Vector3 mean = sum / count;
                        nodes.Add(new NavNode { pos = mean, layer = deep ? NavLayer.Water : NavLayer.Ground, chunk = k.index, cell = w.CellOf(new Vector2(mean.x, mean.z)) });
                    }
                }
                // Cave floors: open voxels with rock under them, clustered by block and by steps of at most one voxel.
                var v = w.Cave(k.index);
                if (v != null)
                {
                    bool Floor(int x, int y, int z) => v.Open(x, y, z) && !v.Open(x, y - 1, z) && y > 0 && v.Y(y) < w.height[(v.z0 + z) * size + v.x0 + x];
                    for (int z = 0; z < v.nz; z++)
                    for (int x = 0; x < v.nx; x++)
                    for (int y = 1; y < v.ny; y++)
                    {
                        if (!Floor(x, y, z) || nodeOfCaveVoxel.ContainsKey(CaveKey(k.index, v.Index(x, y, z)))) continue;
                        int id = nodes.Count, bx = x / Block, bz = z / Block;
                        Vector3 sum = Vector3.zero; int count = 0;
                        stack.Push(v.Index(x, y, z)); nodeOfCaveVoxel[CaveKey(k.index, v.Index(x, y, z))] = id;
                        while (stack.Count > 0)
                        {
                            int i = stack.Pop();
                            int ax = i % v.nx, az = (i / v.nx) % v.nz, ay = i / (v.nx * v.nz);
                            sum += new Vector3((v.x0 + ax + 0.5f) * w.cellSize - w.extent * 0.5f, v.y0 + ay * v.voxel, (v.z0 + az + 0.5f) * w.cellSize - w.extent * 0.5f); count++;
                            for (int d = 0; d < 4; d++)
                            {
                                int nx = ax + (d == 0 ? 1 : d == 1 ? -1 : 0), nz = az + (d == 2 ? 1 : d == 3 ? -1 : 0);
                                if (nx / Block != bx || nz / Block != bz || nx < 0 || nz < 0 || nx >= v.nx || nz >= v.nz) continue;
                                for (int dy = -1; dy <= 1; dy++)
                                {
                                    int ny = ay + dy;
                                    if (!Floor(nx, ny, nz)) continue;
                                    long key = CaveKey(k.index, v.Index(nx, ny, nz));
                                    if (nodeOfCaveVoxel.ContainsKey(key)) continue;
                                    nodeOfCaveVoxel[key] = id; stack.Push(v.Index(nx, ny, nz));
                                }
                            }
                        }
                        Vector3 mean = sum / count;
                        nodes.Add(new NavNode { pos = mean, layer = NavLayer.Cave, chunk = k.index, cell = w.CellOf(new Vector2(mean.x, mean.z)) });
                    }
                }
                nodeCountOfChunk[k.index] = nodes.Count - firstNodeOfChunk[k.index];
            }

            // ---- links ----
            var adj = new List<NavLink>[nodes.Count];
            for (int i = 0; i < adj.Length; i++) adj[i] = new List<NavLink>();
            var best = new Dictionary<long, NavLink>();
            void Offer(int a, int b, NavNeed need, float angle)
            {
                if (a == b || a < 0 || b < 0) return;
                long key = ((long)a << 32) | (uint)b;
                Vector3 pa = nodes[a].pos, pb = nodes[b].pos;
                var l = new NavLink { to = b, need = need, length = Vector3.Distance(pa, pb), rise = pb.y - pa.y, angle = angle };
                // Keep the easiest crossing between two nodes: walking before swimming before climbing, then the gentlest.
                if (best.TryGetValue(key, out var old) && (old.need < need || old.need == need && old.angle <= angle)) return;
                best[key] = l;
            }
            // Ground and water: every pair of neighbouring cells in different nodes.
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                int a = z * size + x;
                for (int d = 0; d < 2; d++)
                {
                    int nx = x + (d == 0 ? 1 : 0), nz = z + (d == 1 ? 1 : 0);
                    if (nx >= size || nz >= size) continue;
                    int b = nz * size + nx;
                    int na = nodeOfCell[a], nb = nodeOfCell[b];
                    if (na == nb) continue;
                    bool wa = nodes[na].layer == NavLayer.Water, wb = nodes[nb].layer == NavLayer.Water;
                    float ang = SlopeBetween(a, b);
                    NavNeed need = wa || wb ? NavNeed.Swim : ang <= WalkSlope ? NavNeed.Walk : NavNeed.Climb;
                    Offer(na, nb, need, wa || wb ? 0f : ang);
                    Offer(nb, na, need, wa || wb ? 0f : ang);
                }
            }
            // Caves: neighbouring floor voxels in different nodes (across blocks and chunk borders), and the mouths.
            var byChunk = new Dictionary<int, List<KeyValuePair<long, int>>>();
            foreach (var kv in nodeOfCaveVoxel)
            {
                int ch = (int)(kv.Key >> 32);
                if (!byChunk.TryGetValue(ch, out var list)) byChunk[ch] = list = new List<KeyValuePair<long, int>>();
                list.Add(kv);
            }
            foreach (var k in chunks)
            {
                var v = w.Cave(k.index);
                if (v == null || !byChunk.TryGetValue(k.index, out var mine)) continue;
                foreach (var kv in mine)
                {
                    int i = (int)(kv.Key & 0xFFFFFFFF), na = kv.Value;
                    int ax = i % v.nx, az = (i / v.nx) % v.nz, ay = i / (v.nx * v.nz);
                    int gx = v.x0 + ax, gz = v.z0 + az;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = gx + (d == 0 ? 1 : d == 1 ? -1 : 0), nz = gz + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (nx < 0 || nz < 0 || nx >= size || nz >= size) continue;
                        int cellB = nz * size + nx, chB = w.ChunkOfCell[cellB];
                        var vb = chB == k.index ? v : w.Cave(chB);
                        float floorY = v.y0 + ay * v.voxel;
                        // Out through a mouth: the neighbour's ground is within a step or two of this floor.
                        float groundB = w.height[cellB];
                        if (!w.openWater[cellB] && Mathf.Abs(groundB - floorY) <= 1.5f * v.voxel && v.Open(ax, ay + 1, az))
                        {
                            float ang = Mathf.Atan2(Mathf.Abs(groundB - floorY), w.cellSize) * Mathf.Rad2Deg;
                            NavNeed need = ang <= WalkSlope ? NavNeed.Walk : NavNeed.Climb;
                            Offer(na, nodeOfCell[cellB], need, ang); Offer(nodeOfCell[cellB], na, need, ang);
                        }
                        if (vb == null) continue;
                        int bx = nx - vb.x0, bz = nz - vb.z0;
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int by = vb.LayerOf(floorY + 0.5f * v.voxel) + dy;
                            if (!vb.In(bx, by, bz)) continue;
                            if (!nodeOfCaveVoxel.TryGetValue(CaveKey(chB, vb.Index(bx, by, bz)), out int nb) || nb == na) continue;
                            float ang = Mathf.Abs(dy) * 45f;
                            Offer(na, nb, ang <= WalkSlope ? NavNeed.Walk : NavNeed.Climb, ang);
                        }
                    }
                    // Up out of the cave where its air reaches the open sky in this column.
                    int cellA = gz * size + gx;
                    if (!w.openWater[cellA])
                    {
                        int top = ay;
                        while (v.Open(ax, top + 1, az) && v.Y(top + 1) < w.height[cellA]) top++;
                        if (v.Open(ax, top + 1, az))
                        {
                            float rise = w.height[cellA] - (v.y0 + ay * v.voxel);
                            NavNeed need = rise <= 1.5f * v.voxel ? NavNeed.Walk : NavNeed.Climb;
                            Offer(na, nodeOfCell[cellA], need, need == NavNeed.Walk ? 30f : 90f);
                            Offer(nodeOfCell[cellA], na, need, need == NavNeed.Walk ? 30f : 90f);
                        }
                    }
                }
            }
            foreach (var kv in best) adj[(int)(kv.Key >> 32)].Add(kv.Value);
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                n.firstLink = links.Count; n.linkCount = adj[i].Count;
                nodes[i] = n;
                links.AddRange(adj[i]);
            }
        }

        float SlopeBetween(int a, int b) => Mathf.Atan2(Mathf.Abs(_w.height[a] - _w.height[b]), _w.cellSize) * Mathf.Rad2Deg;

        /// <summary>How a body crosses a link: its cost in walk-metres, or infinity if it can't.</summary>
        public delegate float LinkCost(in NavLink link, in NavNode from);

        readonly List<(float f, int n)> _open = new List<(float, int)>();
        float[] _g; int[] _came; int[] _stamp; int _search;

        /// <summary>
        /// The cheapest way from one node to another for a body (A*), as the nodes to pass through (including both ends), or
        /// false if it has no way there. <paramref name="maxNodes"/> bounds the search.
        /// </summary>
        public bool FindPath(int start, int goal, LinkCost cost, List<int> path, int maxNodes = 4000)
        {
            path.Clear();
            if (start < 0 || goal < 0) return false;
            if (start == goal) { path.Add(start); return true; }
            int n = nodes.Count;
            if (_g == null || _g.Length != n) { _g = new float[n]; _came = new int[n]; _stamp = new int[n]; }
            _search++;
            _open.Clear();
            Vector3 gp = nodes[goal].pos;
            void Touch(int i) { if (_stamp[i] != _search) { _stamp[i] = _search; _g[i] = float.PositiveInfinity; _came[i] = -1; } }
            Touch(start); _g[start] = 0f;
            _open.Add((Vector3.Distance(nodes[start].pos, gp), start));
            int expanded = 0;
            while (_open.Count > 0 && expanded < maxNodes)
            {
                // Pop the lowest f (the open list stays small at this coarse scale).
                int bi = 0;
                for (int i = 1; i < _open.Count; i++) if (_open[i].f < _open[bi].f) bi = i;
                var (f, cur) = _open[bi];
                _open[bi] = _open[_open.Count - 1]; _open.RemoveAt(_open.Count - 1);
                if (cur == goal)
                {
                    for (int at = goal; at >= 0; at = _came[at]) path.Add(at);
                    path.Reverse();
                    return true;
                }
                if (f > _g[cur] + Vector3.Distance(nodes[cur].pos, gp) + 1e-3f) continue;   // stale entry
                expanded++;
                var node = nodes[cur];
                for (int li = node.firstLink; li < node.firstLink + node.linkCount; li++)
                {
                    var l = links[li];
                    float c = cost(in l, in node);
                    if (float.IsInfinity(c) || float.IsNaN(c)) continue;
                    Touch(l.to);
                    float g = _g[cur] + c;
                    if (g >= _g[l.to]) continue;
                    _g[l.to] = g; _came[l.to] = cur;
                    _open.Add((g + Vector3.Distance(nodes[l.to].pos, gp), l.to));
                }
            }
            return false;
        }

        /// <summary>Counts of links by what they need.</summary>
        public int[] NeedCounts()
        {
            var c = new int[3];
            foreach (var l in links) c[(int)l.need]++;
            return c;
        }
    }

    public partial class SimWorld
    {
        NavGraph _nav;
        /// <summary>The navigation graph (built the first time it is asked for).</summary>
        public NavGraph Nav => _nav ??= new NavGraph(this);
    }
}
