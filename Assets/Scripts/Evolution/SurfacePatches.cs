using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>What kind of place a surface patch is (roadmap step 165). A description of the place, not of what lives there.</summary>
    public enum PatchKind : byte { Ground, Cliff, Overhang, CaveFloor, CaveWall, CaveCeiling, SeaFloor, Trunk, Branch, WaterSurface }

    /// <summary>Which way a patch faces: up (a floor, under 60°), sideways (a wall) or down (a ceiling).</summary>
    public enum PatchFacing : byte { Floor, Wall, Ceiling }

    /// <summary>
    /// One place life can live on (roadmap step 165): a position, the way it faces, its material, and the light and temperature
    /// there. Every place is a patch: open ground, cliff faces, cave floors, walls and ceilings, the sea floor,
    /// tree trunks and branches, and the water surface. About 1 m² each.
    /// </summary>
    public struct SurfacePatch
    {
        public Vector3 pos;
        /// <summary>Points out of the surface, into the open (air or water).</summary>
        public Vector3 normal;
        public PatchKind kind;
        /// <summary>Ground material index (<see cref="Evolution.World.WorldMap.materials"/>), or 255 for none (water, wood).</summary>
        public byte material;
        /// <summary>Sunlight over a day compared to flat open ground (0 = dark).</summary>
        public float light;
        /// <summary>Mean yearly temperature, C.</summary>
        public float temperature;
        /// <summary>The ground cell it belongs to.</summary>
        public int cell;
        /// <summary>The tree it is part of (trunks and branches), otherwise -1.</summary>
        public int owner;

        public const float WallAngle = 60f;
        public PatchFacing Facing => FacingOf(normal);
        public static PatchFacing FacingOf(Vector3 normal) =>
            normal.y >= Mathf.Cos(WallAngle * Mathf.Deg2Rad) ? PatchFacing.Floor : normal.y <= -Mathf.Cos(WallAngle * Mathf.Deg2Rad) ? PatchFacing.Ceiling : PatchFacing.Wall;
        /// <summary>Degrees from flat: 0 a floor, 90 a wall, 180 a ceiling.</summary>
        public float Tilt => Mathf.Acos(Mathf.Clamp(normal.y, -1f, 1f)) * Mathf.Rad2Deg;
        public override string ToString() => $"{kind} ({Facing}, {Tilt:0}°) at {pos}";
    }

    public partial class SimWorld
    {
        List<SurfacePatch>[] _patches;
        /// <summary>Bumped whenever the patches of any chunk are rebuilt (caves, terrain edits).</summary>
        public int PatchVersion { get; private set; }

        /// <summary>
        /// The fixed patches of a chunk (ground, cliffs, the sea floor, the water surface, and caves where there are any),
        /// built the first time they are asked for. Trunks and branches change as trees grow: see <see cref="EvolutionSim.TreePatches"/>.
        /// </summary>
        public List<SurfacePatch> Patches(int ch)
        {
            EnsureChunks();
            _patches ??= new List<SurfacePatch>[_chunks.Length];
            return _patches[ch] ??= BuildPatches(ch);
        }

        /// <summary>Forgets the built patches (after the ground changes) so they are built again when next asked for.</summary>
        public void InvalidatePatches() { _patches = null; PatchVersion++; }

        /// <summary>Counts of each kind of patch over the whole world.</summary>
        public int[] PatchCounts()
        {
            var counts = new int[System.Enum.GetValues(typeof(PatchKind)).Length];
            for (int ch = 0; ch < Chunks.Length; ch++)
                foreach (var p in Patches(ch)) counts[(int)p.kind]++;
            return counts;
        }

        /// <summary>The patch nearest a point (within <paramref name="maxDistance"/>), optionally only of one facing.</summary>
        public bool NearestPatch(Vector3 p, out SurfacePatch best, float maxDistance = 3f, PatchFacing? facing = null)
        {
            best = default;
            float bd = maxDistance * maxDistance;
            bool found = false;
            Vector2 flat = new Vector2(p.x, p.z);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int ch = ChunkIndexAt(flat + new Vector2(dx, dz) * ChunkCells * cellSize * 0.5f);
                if (ch < 0) continue;
                foreach (var q in Patches(ch))
                {
                    if (facing.HasValue && q.Facing != facing.Value) continue;
                    float d = (q.pos - p).sqrMagnitude;
                    if (d < bd) { bd = d; best = q; found = true; }
                }
            }
            return found;
        }

        /// <summary>Height of the top surface at a point (bilinear between cell centres; the water surface over water).</summary>
        public float GroundHeight(Vector2 p)
        {
            float half = extent * 0.5f;
            float fx = Mathf.Clamp((p.x + half) / cellSize - 0.5f, 0f, size - 1.001f);
            float fz = Mathf.Clamp((p.y + half) / cellSize - 0.5f, 0f, size - 1.001f);
            int x = (int)fx, z = (int)fz;
            float tx = fx - x, tz = fz - z;
            int x1 = Mathf.Min(size - 1, x + 1), z1 = Mathf.Min(size - 1, z + 1);
            float a = Mathf.Lerp(height[z * size + x], height[z * size + x1], tx);
            float b = Mathf.Lerp(height[z1 * size + x], height[z1 * size + x1], tx);
            return Mathf.Lerp(a, b, tz);
        }

        /// <summary>A point on the top surface (plus <paramref name="above"/> metres): where views put things standing at <paramref name="p"/>.</summary>
        public Vector3 At(Vector2 p, float above = 0f) => new Vector3(p.x, GroundHeight(p) + above, p.y);

        float _minH = float.NaN, _maxH;
        /// <summary>Lowest and highest top surface in the world, metres.</summary>
        public float MinHeight { get { HeightRange(); return _minH; } }
        public float MaxHeight { get { HeightRange(); return _maxH; } }
        void HeightRange()
        {
            if (!float.IsNaN(_minH)) return;
            _minH = float.MaxValue; _maxH = float.MinValue;
            foreach (float h in height) { _minH = Mathf.Min(_minH, h); _maxH = Mathf.Max(_maxH, h); }
        }

        /// <summary>Height of the water surface over a cell (sea level, or the lake or river surface), or NaN when dry.</summary>
        public float WaterSurface(int cell)
        {
            if (map == null || !openWater[cell]) return float.NaN;
            return height[cell];
        }

        /// <summary>Normal of the ground surface of a cell.</summary>
        public Vector3 GroundNormal(int cell) => _normal[cell];

        List<SurfacePatch> BuildPatches(int ch)
        {
            var list = new List<SurfacePatch>();
            var k = _chunks[ch];
            for (int z = k.z0; z < k.z0 + k.cellsZ; z++)
            for (int x = k.x0; x < k.x0 + k.cellsX; x++)
            {
                int c = z * size + x;
                Vector2 cc = CellCenter(c);
                float h = height[c];
                byte mat = map == null ? (byte)255 : map.surface[c] == Evolution.World.WorldMap.NoSurface ? map.bedrock[c] : map.surface[c];
                bool sea = map != null && openWater[c] && map.water[c] != Evolution.World.WorldMap.NoSurface && map.Water(c).type == Evolution.World.GroundType.Seawater;
                var n = _normal[c];
                bool wet = openWater[c];
                // The bottom: ground, a cliff, or the sea floor (lake and river beds are ground under water).
                float depth = wet && map != null ? map.waterDepth[c] : 0f;
                float bed = h - depth;
                list.Add(new SurfacePatch
                {
                    pos = new Vector3(cc.x, bed, cc.y), normal = n, cell = c, owner = -1, material = mat,
                    kind = sea ? PatchKind.SeaFloor : SurfacePatch.FacingOf(n) == PatchFacing.Floor ? PatchKind.Ground : PatchKind.Cliff,
                    light = wet ? lightFactor[c] * Mathf.Exp(-depth / 8f) : lightFactor[c],
                    temperature = temperature[c],
                });
                if (wet)
                    list.Add(new SurfacePatch
                    {
                        pos = new Vector3(cc.x, h, cc.y), normal = Vector3.up, cell = c, owner = -1, material = 255,
                        kind = PatchKind.WaterSurface, light = 1f, temperature = temperature[c],
                    });
                // Vertical faces: where a neighbour (+x or +z) is much lower or higher, the drop is a wall, one patch per metre
                // of height, facing the low side. (Each face is added once, by the cell on its -x/-z side.)
                for (int d = 0; d < 2; d++)
                {
                    int nx = x + (d == 0 ? 1 : 0), nz = z + (d == 1 ? 1 : 0);
                    if (nx >= size || nz >= size) continue;
                    int nb = nz * size + nx;
                    float drop = h - height[nb];
                    if (Mathf.Abs(drop) < 1.5f * cellSize) continue;   // under ~56°: the cells' own patches cover it
                    bool lowIsNb = drop > 0f;
                    int low = lowIsNb ? nb : c;
                    Vector3 facingDir = (lowIsNb ? 1f : -1f) * new Vector3(d == 0 ? 1f : 0f, 0f, d == 1 ? 1f : 0f);
                    Vector2 mid = (cc + CellCenter(nb)) * 0.5f;
                    float bottom = Mathf.Min(h, height[nb]), top = Mathf.Max(h, height[nb]);
                    int rows = Mathf.Max(1, Mathf.RoundToInt((top - bottom) / cellSize));
                    // A wall facing the sun's side gets some light; facing away, little. Its light is about half flat ground's.
                    float wallLight = 0.5f * (1f + 0.6f * Vector3.Dot(facingDir, Vector3.back));
                    for (int r = 0; r < rows; r++)
                        list.Add(new SurfacePatch
                        {
                            pos = new Vector3(mid.x, bottom + (r + 0.5f) * (top - bottom) / rows, mid.y), normal = facingDir, cell = low, owner = -1,
                            material = map != null ? map.bedrock[lowIsNb ? c : nb] : (byte)255, kind = PatchKind.Cliff,
                            light = Mathf.Clamp01(wallLight), temperature = temperature[low],
                        });
                }
            }
            AddCavePatches(ch, list);
            return list;
        }
    }

    public partial class EvolutionSim
    {
        /// <summary>
        /// The trunk and branch patches of the living trees in a chunk, as they are now: a trunk patch per metre of stem
        /// (one on each side for thick stems), and a branch patch per few square metres of crown, facing up.
        /// </summary>
        public void TreePatches(int ch, List<SurfacePatch> into)
        {
            into.Clear();
            foreach (var t in trees)
            {
                if (t.dead || t.body == null || world.ChunkOfCell[t.cell] != ch) continue;
                var b = t.body;
                float baseY = world.height[t.cell];
                float stemTop = Mathf.Max(0.3f, b.canopyHeight * 0.6f);
                int rows = Mathf.Clamp(Mathf.RoundToInt(stemTop), 1, 40);
                int sides = b.stemRadius > 0.15f ? 4 : 1;
                float temp = world.temperature[t.cell];
                for (int r = 0; r < rows; r++)
                for (int sIdx = 0; sIdx < sides; sIdx++)
                {
                    float a = sIdx * Mathf.PI * 0.5f;
                    var n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    into.Add(new SurfacePatch
                    {
                        pos = new Vector3(t.pos.x, baseY + (r + 0.5f) * stemTop / rows, t.pos.y) + n * b.stemRadius, normal = n,
                        kind = PatchKind.Trunk, cell = t.cell, owner = t.id, material = 255,
                        light = 0.3f * t.lightFraction, temperature = temp,
                    });
                }
                int boughs = Mathf.Clamp(Mathf.RoundToInt(b.crownProjectedArea / 4f), 1, 30);
                float radius = Mathf.Sqrt(Mathf.Max(0.01f, b.crownProjectedArea) / Mathf.PI);
                for (int i = 0; i < boughs; i++)
                {
                    float a = i * 2.39996f, r = radius * Mathf.Sqrt((i + 0.5f) / boughs);   // sunflower spiral over the crown
                    into.Add(new SurfacePatch
                    {
                        pos = new Vector3(t.pos.x + Mathf.Cos(a) * r, baseY + b.canopyHeight * 0.8f, t.pos.y + Mathf.Sin(a) * r), normal = Vector3.up,
                        kind = PatchKind.Branch, cell = t.cell, owner = t.id, material = 255,
                        light = t.lightFraction, temperature = temp,
                    });
                }
            }
        }
    }
}
