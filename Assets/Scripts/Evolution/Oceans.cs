using System.Collections.Generic;
using Evolution.World;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>How much daylight reaches a depth of water (roadmap step 168).</summary>
    public enum WaterZone : byte { Dry, Shallows, Twilight, Deep }

    /// <summary>What the bottom of the water is made of.</summary>
    public enum WaterFloor : byte { None, Sand, Mud, Rock }

    /// <summary>What kind of shore a cell is, if any.</summary>
    public enum ShoreKind : byte { None, Beach, RockyShore, TidePool, Reef }

    /// <summary>
    /// Water as a body with depth (roadmap steps 168 and 169): the sea, lakes and rivers. Each water column has a depth; light
    /// fades with it (bright shallows, a dim twilight zone, a dark deep), the temperature drifts with depth towards a steady
    /// 4 °C, salt comes from the water's sodium, and slow currents carry drifting bodies and nutrients. The sea has tides; its
    /// shores have beaches, rocky shores, tide pools and reefs.
    /// </summary>
    public partial class SimWorld
    {
        /// <summary>Metres of water over which light falls to 1/e. Shallows down to 1×, twilight to 5×, deep below.</summary>
        public const float LightDepth = 8f;
        /// <summary>Temperature of deep, still water, C (water is densest at about 4 °C).</summary>
        public const float DeepWaterTemperature = 4f;
        /// <summary>Metres over which the water's temperature goes from the surface's to the deep's (1/e).</summary>
        public const float ThermoclineDepth = 25f;

        Vector2[] _current;
        ShoreKind[] _shore;
        bool[] _intertidal;

        /// <summary>Metres of water over a cell (0 when dry).</summary>
        public float WaterDepth(int cell) => map != null && openWater[cell] ? map.waterDepth[cell] : 0f;

        /// <summary>Is this cell sea (rather than a lake or river)?</summary>
        public bool IsSea(int cell) => map != null && openWater[cell] && map.water[cell] != WorldMap.NoSurface && map.Water(cell).type == GroundType.Seawater;

        /// <summary>Daylight at a depth compared to the surface.</summary>
        public static float WaterLight(float depth) => depth <= 0f ? 1f : Mathf.Exp(-depth / LightDepth);

        public static WaterZone ZoneAt(float depth) =>
            depth <= 0f ? WaterZone.Dry : depth < LightDepth ? WaterZone.Shallows : depth < 5f * LightDepth ? WaterZone.Twilight : WaterZone.Deep;

        /// <summary>The zone at the bottom of a cell's water.</summary>
        public WaterZone FloorZone(int cell) => ZoneAt(WaterDepth(cell));

        /// <summary>
        /// Water temperature at a depth under a cell now: the surface follows the air (but not below freezing), and deeper
        /// water drifts towards a steady 4 °C, with the seasons damped out.
        /// </summary>
        public float WaterTemperature(int cell, float depth, float day)
        {
            float surface = Mathf.Max(-1.8f, Temperature(cell, day));
            float k = Mathf.Exp(-Mathf.Max(0f, depth) / ThermoclineDepth);
            return DeepWaterTemperature + (surface - DeepWaterTemperature) * k;
        }

        /// <summary>Saltiness of the water (or ground) of a cell, 0..1 (the sea is about 0.9).</summary>
        public float Salinity(int cell) => map != null ? map.Salinity(cell) : 0f;

        /// <summary>The bottom under a water cell: sand, mud or bare rock.</summary>
        public WaterFloor FloorOf(int cell)
        {
            if (map == null || !openWater[cell]) return WaterFloor.None;
            var s = map.Surface(cell);
            if (s == null) return WaterFloor.Rock;
            return s.type == GroundType.Sand || s.type == GroundType.Gravel ? WaterFloor.Sand : s.type == GroundType.Clay ? WaterFloor.Mud : WaterFloor.Rock;
        }

        // ---------------- Currents ----------------

        /// <summary>Speed of the strongest sea currents, metres per day.</summary>
        public const float SeaCurrent = 200f;
        /// <summary>Lakes stir far more slowly than the sea.</summary>
        public const float LakeCurrent = 40f;

        /// <summary>The water's current at a point, metres per day (zero on land).</summary>
        public Vector2 CurrentAt(Vector2 p)
        {
            int c = CellOf(p);
            if (c < 0) return Vector2.zero;
            EnsureCurrents();
            return _current[c];
        }

        public Vector2 Current(int cell) { EnsureCurrents(); return _current[cell]; }

        /// <summary>
        /// Currents: gyres from a smooth stream function, so the water neither piles up nor drains away (no divergence), and
        /// that function fades to zero at the shore, so currents run along coasts rather than into them. Rivers flow downhill
        /// (step 169).
        /// </summary>
        void EnsureCurrents()
        {
            if (_current != null) return;
            int n = CellCount;
            _current = new Vector2[n];
            if (map == null) return;
            var psi = new float[n];
            uint sd = (uint)map.seed * 747796405u + 2891336453u;
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                int c = z * size + x;
                if (!openWater[c] || map.feature[c] == CellFeature.River) continue;
                float shore = Mathf.Clamp01(waterDistanceToLand(c) / 6f);
                Vector2 p = CellCenter(c);
                psi[c] = Noise3(sd, p.x / 30f, 0.5f, p.y / 30f) * shore;
            }
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                int c = z * size + x;
                if (!openWater[c]) continue;
                if (map.feature[c] == CellFeature.River) { _current[c] = RiverFlow(x, z); continue; }
                float dpx = psi[z * size + Mathf.Min(size - 1, x + 1)] - psi[z * size + Mathf.Max(0, x - 1)];
                float dpz = psi[Mathf.Min(size - 1, z + 1) * size + x] - psi[Mathf.Max(0, z - 1) * size + x];
                // u = dψ/dz, v = -dψ/dx: flows along the lines of equal ψ.
                var u = new Vector2(dpz, -dpx) / (2f * cellSize);
                float scale = (IsSea(c) ? SeaCurrent : LakeCurrent) * 30f;   // ψ changes by about 1 over 30 m
                _current[c] = Vector2.ClampMagnitude(u * scale, IsSea(c) ? SeaCurrent : LakeCurrent);
            }
        }

        float[] _landDistance;
        /// <summary>Metres from a water cell to the nearest land (8-neighbour flood fill).</summary>
        float waterDistanceToLand(int cell)
        {
            if (_landDistance == null)
            {
                int n = CellCount;
                _landDistance = new float[n];
                var q = new Queue<int>();
                for (int i = 0; i < n; i++)
                {
                    _landDistance[i] = openWater[i] ? float.MaxValue : 0f;
                    if (!openWater[i]) q.Enqueue(i);
                }
                while (q.Count > 0)
                {
                    int c = q.Dequeue(), cx = c % size, cz = c / size;
                    for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int x = cx + dx, z = cz + dz;
                        if ((dx == 0 && dz == 0) || x < 0 || z < 0 || x >= size || z >= size) continue;
                        int k = z * size + x;
                        float d = _landDistance[c] + (dx != 0 && dz != 0 ? 1.4142f : 1f) * cellSize;
                        if (d < _landDistance[k]) { _landDistance[k] = d; q.Enqueue(k); }
                    }
                }
                for (int i = 0; i < n; i++) if (_landDistance[i] == float.MaxValue) _landDistance[i] = extent;
            }
            return _landDistance[cell];
        }

        /// <summary>A river flows to its lowest water neighbour, at a speed from its slope (step 169).</summary>
        Vector2 RiverFlow(int x, int z)
        {
            int c = z * size + x;
            float best = height[c]; int bx = 0, bz = 0;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, nz = z + dz;
                if ((dx == 0 && dz == 0) || nx < 0 || nz < 0 || nx >= size || nz >= size) continue;
                int k = nz * size + nx;
                if (!openWater[k]) continue;
                if (height[k] < best) { best = height[k]; bx = dx; bz = dz; }
            }
            if (bx == 0 && bz == 0) return Vector2.zero;
            float drop = height[c] - best;
            float speed = Mathf.Clamp(2000f * Mathf.Sqrt(drop / cellSize), 200f, 4000f);   // 0.02-0.05 m/s
            return new Vector2(bx, bz).normalized * speed;
        }

        /// <summary>
        /// Currents carry what is dissolved in the water: each step a share of each water cell's nutrient pools moves to the cell
        /// downstream (as far as the current goes in that time, at most half). Totals are kept.
        /// </summary>
        public void CarryNutrients(float days)
        {
            if (map == null || days <= 0f) return;
            EnsureCurrents();
            CatchUpAll();
            int n = CellCount, slots = WorldMap.ElementCount;
            for (int c = 0; c < n; c++)
            {
                if (!openWater[c]) continue;
                var u = _current[c];
                float speed = u.magnitude;
                if (speed <= 1e-3f) continue;
                int x = c % size, z = c / size;
                int tx = x + Mathf.RoundToInt(u.x / speed), tz = z + Mathf.RoundToInt(u.y / speed);
                if (tx < 0 || tz < 0 || tx >= size || tz >= size) continue;
                int t = tz * size + tx;
                if (!openWater[t] || t == c) continue;
                float share = Mathf.Min(0.5f, speed * days / cellSize * 0.05f);
                for (int s = 0; s < slots; s++)
                {
                    int i = s * n + c, j = s * n + t;
                    float moved = map.available[i] * share;
                    map.available[i] -= moved;
                    map.available[j] += moved;
                }
            }
        }

        // ---------------- Tides and shores ----------------

        /// <summary>Metres between low and high tide.</summary>
        public float TideRange => map != null ? map.settings.tideRange : 0f;

        /// <summary>The sea's height above its mean now (two tides a day, a little over 12 hours apart).</summary>
        public float Tide(float day) => 0.5f * TideRange * Mathf.Sin(2f * Mathf.PI * day * 1.9323f);

        /// <summary>Between low and high tide: under the sea at high tide, dry at low tide.</summary>
        public bool IsIntertidal(int cell) { EnsureShores(); return _intertidal[cell]; }

        /// <summary>Is an intertidal cell under the sea right now?</summary>
        public bool Submerged(int cell, float day)
        {
            if (map == null) return false;
            if (!IsIntertidal(cell)) return openWater[cell];
            return map.height[cell] < map.seaLevel + Tide(day);
        }

        public ShoreKind Shore(int cell) { EnsureShores(); return _shore[cell]; }

        void EnsureShores()
        {
            if (_shore != null) return;
            int n = CellCount;
            _shore = new ShoreKind[n];
            _intertidal = new bool[n];
            if (map == null) return;
            float half = 0.5f * TideRange;
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                int c = z * size + x;
                bool sea = IsSea(c);
                bool nearSea = sea;
                for (int dz = -1; dz <= 1 && !nearSea; dz++)
                for (int dx = -1; dx <= 1 && !nearSea; dx++)
                {
                    int nx = x + dx, nz = z + dz;
                    if (nx >= 0 && nz >= 0 && nx < size && nz < size && IsSea(nz * size + nx)) nearSea = true;
                }
                if (!nearSea) continue;
                float rel = map.height[c] - map.seaLevel;   // the ground (or sea floor) against mean sea level
                _intertidal[c] = Mathf.Abs(rel) <= half && half > 0f;
                var surf = map.Surface(c);
                bool rock = surf == null || map.feature[c] == CellFeature.BareRock;
                if (!sea)
                {
                    if (map.feature[c] == CellFeature.Beach || surf != null && surf.type == GroundType.Sand) _shore[c] = ShoreKind.Beach;
                    else if (rock) _shore[c] = ShoreKind.RockyShore;
                }
                // Tide pools: rocky intertidal hollows, lower than the ground around them, that keep water at low tide.
                if (_intertidal[c] && rock && !sea)
                {
                    bool hollow = true;
                    for (int k = 0; k < 4 && hollow; k++)
                    {
                        int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), nz = z + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (nx < 0 || nz < 0 || nx >= size || nz >= size) continue;
                        int nb = nz * size + nx;
                        if (!IsSea(nb) && map.height[nb] <= map.height[c]) hollow = false;
                    }
                    if (hollow) _shore[c] = ShoreKind.TidePool;
                }
                // Reefs: warm, clear, shallow sea over a hard bottom, away from muddy river mouths.
                if (sea && map.waterDepth[c] > 0.3f && map.waterDepth[c] < LightDepth && temperature[c] > 20f && FloorOf(c) != WaterFloor.Mud
                    && map.flow[c] < 3f)
                    _shore[c] = ShoreKind.Reef;
            }
        }
    }
}
