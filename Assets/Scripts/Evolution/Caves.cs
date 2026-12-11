using System.Collections.Generic;
using Evolution.World;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// The underground of one chunk where it has caves (roadmap step 167): a small voxel volume, one cell wide and one cell
    /// tall per voxel, from a few metres under the lowest ground of the chunk up to its highest ground. A voxel is open (air)
    /// or rock. Open voxels below the ground are the cave; the ones that reach the open air are its mouths.
    ///
    /// Cave systems (2026-12-07) sit at random places over the whole world, whatever the biome: each possible place gets one by
    /// the cave chance of the ground there, and its kind (<see cref="CaveKind"/>) is picked at random by how common each kind is.
    /// Inside a system, tunnels and chambers are carved by noise in world coordinates (so they run on from chunk to chunk),
    /// shaped by its kind. Each system has a sloping entrance from the ground down to a room under its middle, so caves meet the
    /// surface; on hillsides the roof may also thin to nothing, which makes more mouths. A chunk with cave but no mouth still
    /// gets a shaft dug from its steepest hillside.
    ///
    /// Inside, light falls to nothing a few metres past a mouth, the temperature stays at the yearly mean (no seasons, no
    /// night).
    /// </summary>
    public class CaveVolume
    {
        public int chunk;
        /// <summary>First cell column and row of the chunk, and its size in cells.</summary>
        public int x0, z0, nx, nz;
        /// <summary>Height of the bottom of the lowest voxel layer, metres; number of layers; voxel size, metres.</summary>
        public float y0; public int ny; public float voxel;
        /// <summary>Air (true) or rock, index (y × nz + z) × nx + x.</summary>
        public bool[] open;
        /// <summary>Daylight reaching each voxel compared to open ground (1 at a mouth, about 0 five metres in).</summary>
        public float[] light;
        /// <summary>Open voxels under the ground (the cave itself) and the mouths (open voxels that reach the open air).</summary>
        public int caveVoxels, mouths;
        /// <summary>Cells (world index) where a mouth opens through the ground.</summary>
        public readonly List<int> mouthCells = new List<int>();

        public int Index(int x, int y, int z) => (y * nz + z) * nx + x;
        public bool In(int x, int y, int z) => x >= 0 && y >= 0 && z >= 0 && x < nx && y < ny && z < nz;
        public bool Open(int x, int y, int z) => In(x, y, z) && open[Index(x, y, z)];
        public float Y(int y) => y0 + (y + 0.5f) * voxel;
        public int LayerOf(float worldY) => Mathf.FloorToInt((worldY - y0) / voxel);
    }

    public partial class SimWorld
    {
        CaveVolume[] _caves;
        bool[] _caveBuilt;
        bool[] _caveMouth;


        /// <summary>The caves under a chunk, or null if it has none (built the first time they are asked for).</summary>
        public CaveVolume Cave(int ch)
        {
            var built = _caveBuilt;
            if (built != null && built[ch]) return _caves[ch];
            lock (_caveLock) return CaveLocked(ch);   // (Phase 32: asked from every core)
        }
        readonly object _caveLock = new object();

        CaveVolume CaveLocked(int ch)
        {
            EnsureChunks();
            if (_caves == null) { _caves = new CaveVolume[_chunks.Length]; _caveBuilt = new bool[_chunks.Length]; }
            if (!_caveBuilt[ch]) { _caves[ch] = BuildCave(ch); _caveBuilt[ch] = true; }
            return _caves[ch];
        }

        /// <summary>Builds every chunk's caves now (normally they are built when first needed).</summary>
        public int BuildAllCaves()
        {
            int k = 0;
            for (int ch = 0; ch < Chunks.Length; ch++) if (Cave(ch) != null) k++;
            return k;
        }

        /// <summary>A cave mouth opens through the ground in this cell (the ground view leaves a hole there).</summary>
        public bool IsCaveMouth(int cell)
        {
            if (_caveMouth == null)
            {
                _caveMouth = new bool[CellCount];
                for (int ch = 0; ch < Chunks.Length; ch++)
                {
                    var v = Cave(ch);
                    if (v != null) foreach (int c in v.mouthCells) _caveMouth[c] = true;
                }
            }
            return cell >= 0 && _caveMouth[cell];
        }

        /// <summary>Is this point (x, height, z) inside a cave: open air under the ground of its cell?</summary>
        public bool InCave(Vector3 p)
        {
            Vector2 flat = new Vector2(p.x, p.z);
            int cell = CellOf(flat);
            if (cell < 0 || p.y >= height[cell]) return false;
            var v = Cave(ChunkOfCell[cell]);
            if (v == null) return false;
            int x = cell % size - v.x0, z = cell / size - v.z0, y = v.LayerOf(p.y);
            return v.Open(x, y, z);
        }

        /// <summary>Light in a cave at a point (1 = open ground); 1 outside caves.</summary>
        public float CaveLight(Vector3 p)
        {
            Vector2 flat = new Vector2(p.x, p.z);
            int cell = CellOf(flat);
            if (cell < 0 || p.y >= height[cell]) return 1f;
            var v = Cave(ChunkOfCell[cell]);
            if (v == null) return 1f;
            int x = cell % size - v.x0, z = cell / size - v.z0, y = v.LayerOf(p.y);
            return v.Open(x, y, z) ? v.light[v.Index(x, y, z)] : 0f;
        }

        /// <summary>Air temperature at a point now: in a cave the yearly mean, steady through seasons and nights; elsewhere <see cref="TemperatureNow"/>.</summary>
        public float TemperatureAt(Vector3 p, float day)
        {
            int cell = CellOf(new Vector2(p.x, p.z));
            if (cell < 0) return 0f;
            return InCave(p) ? temperature[cell] + TemperatureShift : TemperatureNow(cell, day);
        }

        // ---- noise: hashed value noise in 3D, smooth, -1..1, from the world seed ----

        uint CaveSeed => (uint)(map != null ? map.seed : 0) * 2654435761u + 0x9E3779B9u;

        static float Hash(uint seed, int x, int y, int z)
        {
            uint h = seed ^ (uint)x * 374761393u ^ (uint)y * 668265263u ^ (uint)z * 2147483647u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 8388607.5f - 1f;
        }

        internal static float Noise3(uint seed, float x, float y, float z)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y), iz = Mathf.FloorToInt(z);
            float fx = x - ix, fy = y - iy, fz = z - iz;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
            float L(int dx, int dy, int dz) => Hash(seed, ix + dx, iy + dy, iz + dz);
            float a = Mathf.Lerp(Mathf.Lerp(L(0, 0, 0), L(1, 0, 0), fx), Mathf.Lerp(L(0, 1, 0), L(1, 1, 0), fx), fy);
            float b = Mathf.Lerp(Mathf.Lerp(L(0, 0, 1), L(1, 0, 1), fx), Mathf.Lerp(L(0, 1, 1), L(1, 1, 1), fx), fy);
            return Mathf.Lerp(a, b, fz);
        }

        static float Noise2(uint seed, float x, float z) => Noise3(seed, x, 0.5f, z);

        // ---- cave systems (2026-12-07): sites placed at random over the whole world, each of a cave kind picked at random ----

        /// <summary>One cave system: where it is (world metres from the corner), how far it spreads, its kind and its entrance.</summary>
        public struct CaveSite
        {
            public int index;
            public float x, z, radius;
            public CaveKind kind;
            /// <summary>Where the sloping entrance meets the ground, and the point under the site it leads down to.</summary>
            public Vector3 mouth, bottom;
            /// <summary>The foot of the short straight drop under the mouth, where the sloping passage starts.</summary>
            public Vector3 drop;
        }

        /// <summary>Metres between possible cave sites (each place gets one at most, by the cave chance of the ground there).</summary>
        public const float CaveSiteSpacing = 48f;
        List<CaveSite> _caveSites;
        List<CaveKind> _defaultKinds;

        /// <summary>The cave kinds this world draws from: the game's (from the library when it began) or the built-in ones.</summary>
        public List<CaveKind> CaveKinds => _s.caveKinds != null && _s.caveKinds.Count > 0 ? _s.caveKinds : (_defaultKinds ??= CaveKind.BuiltIn());

        /// <summary>How likely a cave system is at this cell (its biome's cave chance; painted worlds blend their regions').</summary>
        public float CaveChanceAt(int cell) => map == null ? 0f : map.caveChance != null ? map.caveChance[cell] : map.settings.caves;

        /// <summary>Every cave system in the world (worked out once, from the world seed).</summary>
        public List<CaveSite> CaveSites()
        {
            if (_caveSites != null) return _caveSites;
            _caveSites = new List<CaveSite>();
            if (map == null) return _caveSites;
            var kinds = CaveKinds;
            float total = 0f; foreach (var kd in kinds) total += Mathf.Max(0f, kd.commonness);
            if (total <= 0f) return _caveSites;
            uint sd = CaveSeed;
            float half = extent * 0.5f;
            int g = Mathf.CeilToInt(extent / CaveSiteSpacing);
            for (int gz = 0; gz < g; gz++)
            for (int gx = 0; gx < g; gx++)
            {
                float U(uint salt) => 0.5f + 0.5f * Hash(sd + salt, gx, 7, gz);
                float wx = (gx + 0.1f + 0.8f * U(21u)) * CaveSiteSpacing, wz = (gz + 0.1f + 0.8f * U(22u)) * CaveSiteSpacing;
                if (wx >= extent || wz >= extent) continue;
                int cell = CellOf(new Vector2(wx - half, wz - half));
                if (cell < 0 || openWater[cell] || U(23u) >= CaveChanceAt(cell)) continue;
                float pick = U(24u) * total;
                CaveKind kind = kinds[kinds.Count - 1];
                foreach (var kd in kinds) { pick -= Mathf.Max(0f, kd.commonness); if (pick < 0f) { kind = kd; break; } }
                if (kind.commonness <= 0f) continue;
                float r = kind.size * 0.5f;
                // The entrance: on the ground part-way out from the middle (in a random direction), sloping down to under the middle.
                float ang = U(25u) * Mathf.PI * 2f;
                float mx = Mathf.Clamp(wx + Mathf.Cos(ang) * r * 0.45f, 1f, extent - 1f), mz = Mathf.Clamp(wz + Mathf.Sin(ang) * r * 0.45f, 1f, extent - 1f);
                int mc = CellOf(new Vector2(mx - half, mz - half));
                if (mc < 0 || openWater[mc]) mc = cell;
                Vector2 mcc = CellCenter(mc); mx = mcc.x + half; mz = mcc.y + half;   // the middle of its cell, so the hole is in that cell
                float down = Mathf.Min(kind.depth * 0.5f, Mathf.Max(2f, kind.depth - 2f * cellSize));
                _caveSites.Add(new CaveSite
                {
                    index = _caveSites.Count, x = wx, z = wz, radius = r, kind = kind,
                    mouth = new Vector3(mx, height[mc] + cellSize, mz),
                    drop = new Vector3(mx, height[mc] - 2f * cellSize, mz),
                    bottom = new Vector3(wx, height[cell] - down, wz),
                });
            }
            return _caveSites;
        }

        static float SegmentDistance(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return Vector3.Distance(p, a + t * ab);
        }

        CaveVolume BuildCave(int ch)
        {
            if (map == null) return null;
            var k = _chunks[ch];
            float vox = cellSize, half = extent * 0.5f;
            // The cave systems that reach into this chunk.
            float cx0 = k.x0 * cellSize, cz0 = k.z0 * cellSize, cx1 = (k.x0 + k.cellsX) * cellSize, cz1 = (k.z0 + k.cellsZ) * cellSize;
            var sites = new List<CaveSite>();
            float deepest = 0f;
            foreach (var st in CaveSites())
            {
                float reach = Mathf.Max(st.radius, Vector2.Distance(new Vector2(st.x, st.z), new Vector2(st.mouth.x, st.mouth.z))) + 3f * vox;
                if (st.x + reach < cx0 || st.x - reach > cx1 || st.z + reach < cz0 || st.z - reach > cz1) continue;
                sites.Add(st);
                deepest = Mathf.Max(deepest, st.kind.depth);
            }
            if (sites.Count == 0) return null;
            float lo = float.MaxValue, hi = float.MinValue;
            for (int z = 0; z < k.cellsZ; z++)
            for (int x = 0; x < k.cellsX; x++)
            {
                int c = (k.z0 + z) * size + k.x0 + x;
                if (openWater[c]) continue;
                lo = Mathf.Min(lo, height[c]); hi = Mathf.Max(hi, height[c]);
            }
            if (lo > hi) return null;   // all water
            var v = new CaveVolume { chunk = ch, x0 = k.x0, z0 = k.z0, nx = k.cellsX, nz = k.cellsZ, voxel = vox };
            v.y0 = Mathf.Floor((lo - deepest - 2f * vox) / vox) * vox;
            v.ny = Mathf.Max(3, Mathf.CeilToInt((hi + vox - v.y0) / vox));
            int count = v.nx * v.ny * v.nz;
            v.open = new bool[count];
            v.light = new float[count];
            uint sd = CaveSeed;
            float roofFlat = 2f * vox;
            var near = new List<(CaveSite site, float a)>();
            // Carve.
            for (int z = 0; z < v.nz; z++)
            for (int x = 0; x < v.nx; x++)
            {
                int c = (k.z0 + z) * size + k.x0 + x;
                float h = height[c];
                Vector2 p = CellCenter(c);
                float wx = p.x + half, wz = p.y + half;
                bool dry = !openWater[c];   // nothing is carved under open water (it would flood)
                near.Clear();
                if (dry)
                    foreach (var st in sites)
                    {
                        float d = Vector2.Distance(new Vector2(wx, wz), new Vector2(st.x, st.z));
                        float a = Mathf.Clamp01((st.radius - d) / (0.4f * st.radius));
                        near.Add((st, a));
                    }
                // On hillsides the roof can thin to nothing: that's where more entrances are.
                float slope = map.slope[c];
                float roof = Mathf.Lerp(roofFlat, -vox, Mathf.InverseLerp(10f, 30f, slope));
                for (int y = 0; y < v.ny; y++)
                {
                    float wy = v.Y(y);
                    int i = v.Index(x, y, z);
                    if (wy >= h) { v.open[i] = true; continue; }   // open air above the ground
                    if (!dry || y < 1) continue;
                    var at = new Vector3(wx, wy, wz);
                    foreach (var (st, a) in near)
                    {
                        var kd = st.kind;
                        // The entrance passage and the room at its foot: every cave system meets the surface somewhere.
                        float passage = vox * Mathf.Max(0.8f, 0.9f * kd.tunnelWidth);
                        if (SegmentDistance(at, st.mouth, st.drop) < passage || SegmentDistance(at, st.drop, st.bottom) < passage || Vector3.Distance(at, st.bottom) < 1.6f * vox * kd.tunnelWidth) { v.open[i] = true; break; }
                        if (a <= 0f || h - wy < roof || h - wy > kd.depth + 2f * vox) continue;
                        uint ss = sd + (uint)st.index * 97u;
                        float L = kd.bendLength, V = kd.bendLength * (7f / 11f) * kd.height;
                        float n1 = Noise3(ss + 1u, wx / L, wy / V, wz / L);
                        float n2 = Noise3(ss + 2u, wx / L, wy / V, wz / L);
                        float width = 0.16f * a * kd.tunnelWidth;
                        bool tunnel = Mathf.Abs(n1) < width && Mathf.Abs(n2) < width * 1.6f;
                        bool chamber = false;
                        if (kd.chambers > 0.01f)
                        {
                            float n3 = Noise3(ss + 3u, wx / (L * 8f / 11f), wy / (V * 5f / 7f), wz / (L * 8f / 11f));
                            chamber = n3 > 0.9f - 0.56f * kd.chambers - 0.12f * a;
                        }
                        if (tunnel || chamber) { v.open[i] = true; break; }
                    }
                }
            }
            // Keep only cave air connected... first find the mouths: underground air touching open sky air.
            bool Under(int x, int y, int z) => v.Y(y) < height[(k.z0 + z) * size + k.x0 + x];
            int Mouths()
            {
                int m = 0;
                for (int z = 0; z < v.nz; z++)
                for (int x = 0; x < v.nx; x++)
                for (int y = 0; y < v.ny; y++)
                {
                    if (!v.open[v.Index(x, y, z)] || !Under(x, y, z)) continue;
                    if (v.Open(x, y + 1, z) && !Under(x, y + 1, z)) { m++; break; }
                }
                return m;
            }
            int underground = 0;
            for (int z = 0; z < v.nz; z++) for (int x = 0; x < v.nx; x++) for (int y = 0; y < v.ny; y++) if (v.open[v.Index(x, y, z)] && Under(x, y, z)) underground++;
            if (underground < 8) return null;
            if (Mouths() == 0)
            {
                // Dig a shaft from the steepest dry hillside towards the nearest cave air, sloping down, two voxels wide.
                int best = -1; float bestSlope = -1f;
                for (int z = 0; z < v.nz; z++)
                for (int x = 0; x < v.nx; x++)
                {
                    int c = (k.z0 + z) * size + k.x0 + x;
                    if (!openWater[c] && map.slope[c] > bestSlope) { bestSlope = map.slope[c]; best = z * v.nx + x; }
                }
                if (best < 0) return null;
                int sx = best % v.nx, sz = best / v.nx;
                int sy = v.LayerOf(height[(k.z0 + sz) * size + k.x0 + sx]);
                int tx = -1, ty = -1, tz = -1; float bd = float.MaxValue;
                for (int z = 0; z < v.nz; z++) for (int x = 0; x < v.nx; x++) for (int y = 0; y < v.ny; y++)
                {
                    if (!v.open[v.Index(x, y, z)] || !Under(x, y, z)) continue;
                    float d = (x - sx) * (x - sx) + (z - sz) * (z - sz) + (y - sy) * (y - sy);
                    if (d < bd) { bd = d; tx = x; ty = y; tz = z; }
                }
                int steps = Mathf.CeilToInt(Mathf.Sqrt(bd)) * 2 + 1;
                for (int i = 0; i <= steps; i++)
                {
                    float t = (float)i / steps;
                    int cx = Mathf.RoundToInt(Mathf.Lerp(sx, tx, t)), cy = Mathf.RoundToInt(Mathf.Lerp(sy + 1, ty, t)), cz = Mathf.RoundToInt(Mathf.Lerp(sz, tz, t));
                    for (int dy = 0; dy <= 1; dy++)
                    for (int dx = 0; dx <= 1; dx++)
                        if (v.In(cx + dx, cy + dy, cz) && !openWater[(k.z0 + cz) * size + k.x0 + cx + dx]) v.open[v.Index(cx + dx, cy + dy, cz)] = true;   // never under water
                }
            }
            // Light: daylight spreads in from the open air through the cave air, fading by e every 1.5 voxels.
            var dist = new int[count];
            for (int i = 0; i < count; i++) dist[i] = int.MaxValue;
            var q = new Queue<int>();
            for (int z = 0; z < v.nz; z++) for (int x = 0; x < v.nx; x++) for (int y = 0; y < v.ny; y++)
            {
                int i = v.Index(x, y, z);
                if (v.open[i] && !Under(x, y, z)) { dist[i] = 0; q.Enqueue(i); }
            }
            while (q.Count > 0)
            {
                int i = q.Dequeue();
                int x = i % v.nx, z = (i / v.nx) % v.nz, y = i / (v.nx * v.nz);
                for (int d = 0; d < 6; d++)
                {
                    int ax = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ay = y + (d == 2 ? 1 : d == 3 ? -1 : 0), az = z + (d == 4 ? 1 : d == 5 ? -1 : 0);
                    if (!v.Open(ax, ay, az)) continue;
                    int j = v.Index(ax, ay, az);
                    if (dist[j] <= dist[i] + 1) continue;
                    dist[j] = dist[i] + 1;
                    q.Enqueue(j);
                }
            }
            for (int i = 0; i < count; i++)
                v.light[i] = !v.open[i] ? 0f : dist[i] == 0 ? 1f : dist[i] == int.MaxValue ? 0f : Mathf.Exp(-dist[i] / 1.5f);
            // Count and record the mouths.
            v.caveVoxels = 0; v.mouths = 0;
            for (int z = 0; z < v.nz; z++)
            for (int x = 0; x < v.nx; x++)
            {
                bool mouth = false;
                for (int y = 0; y < v.ny; y++)
                {
                    if (!v.open[v.Index(x, y, z)] || !Under(x, y, z)) continue;
                    v.caveVoxels++;
                    if (v.Open(x, y + 1, z) && !Under(x, y + 1, z)) mouth = true;
                }
                if (mouth) { v.mouths++; v.mouthCells.Add((k.z0 + z) * size + k.x0 + x); }
            }
            return v;
        }

        /// <summary>Cave floor, wall and ceiling patches of a chunk (ceilings near a mouth, still lit, are overhangs).</summary>
        void AddCavePatches(int ch, List<SurfacePatch> list)
        {
            var v = Cave(ch);
            if (v == null) return;
            var k = _chunks[ch];
            float half = extent * 0.5f;
            for (int z = 0; z < v.nz; z++)
            for (int x = 0; x < v.nx; x++)
            {
                int c = (k.z0 + z) * size + k.x0 + x;
                float temp = temperature[c];
                for (int y = 0; y < v.ny; y++)
                {
                    int i = v.Index(x, y, z);
                    if (!v.open[i] || v.Y(y) >= height[c]) continue;
                    float light = v.light[i];
                    Vector3 centre = new Vector3((v.x0 + x + 0.5f) * cellSize - half, v.Y(y), (v.z0 + z + 0.5f) * cellSize - half);
                    void Add(Vector3 normal, PatchKind kind) => list.Add(new SurfacePatch
                    {
                        pos = centre - normal * (v.voxel * 0.5f), normal = normal, kind = kind, cell = c, owner = -1,
                        material = map.bedrock[c], light = light, temperature = temp,
                    });
                    if (!v.Open(x, y - 1, z)) Add(Vector3.up, PatchKind.CaveFloor);
                    if (!v.Open(x, y + 1, z)) Add(Vector3.down, light > 0.2f ? PatchKind.Overhang : PatchKind.CaveCeiling);
                    if (!v.Open(x + 1, y, z) && x + 1 < v.nx) Add(Vector3.left, PatchKind.CaveWall);
                    if (!v.Open(x - 1, y, z) && x > 0) Add(Vector3.right, PatchKind.CaveWall);
                    if (!v.Open(x, y, z + 1) && z + 1 < v.nz) Add(Vector3.back, PatchKind.CaveWall);
                    if (!v.Open(x, y, z - 1) && z > 0) Add(Vector3.forward, PatchKind.CaveWall);
                }
            }
        }
    }
}
