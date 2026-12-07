using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evolution.Sim
{
    /// <summary>
    /// Meshes a chunk's cave volume (roadmap step 167) with surface nets, the table-free cousin of marching cubes: one vertex
    /// per little cube of voxel centres that has both air and rock at its corners (at the mean of its crossing edges), and a
    /// quad across every voxel-to-voxel edge between cave air and rock, facing the air. Only the cave is meshed: the ground
    /// above is the heightmap, which leaves holes where the mouths are.
    /// </summary>
    public static class CaveMesh
    {
        public static Mesh Build(SimWorld w, CaveVolume v)
        {
            int nx = v.nx, ny = v.ny, nz = v.nz;
            float half = w.extent * 0.5f, cs = w.cellSize;
            // Voxels are looked up across the whole world, not just this chunk: a chunk meshes every air-rock edge that
            // starts in it, including the ones that end in its neighbour, so tunnels run on from chunk to chunk without seams.
            // Volumes share the same layers (their floors are whole numbers of voxels), so a layer means the same height everywhere.
            int CellAt(int x, int z)
            {
                int gx = v.x0 + x, gz = v.z0 + z;
                return gx < 0 || gz < 0 || gx >= w.size || gz >= w.size ? -1 : gz * w.size + gx;
            }
            bool Air(int x, int y, int z)
            {
                if (v.In(x, y, z)) return v.open[v.Index(x, y, z)];
                int c = CellAt(x, z);
                if (c < 0) return false;
                float wy = v.Y(y);
                var o = (x >= 0 && z >= 0 && x < nx && z < nz) ? v : w.Cave(w.ChunkOfCell[c]);
                if (o == null) return wy >= w.height[c];
                int ox = c % w.size - o.x0, oz = c / w.size - o.z0, oy = o.LayerOf(wy);
                if (oy < 0) return false;
                if (oy >= o.ny) return true;
                return o.open[o.Index(ox, oy, oz)];
            }
            bool Sky(int x, int y, int z) { int c = CellAt(x, z); return c >= 0 && v.Y(y) >= w.height[c]; }
            bool Mouth(int x, int z) => w.IsCaveMouth(CellAt(x, z));
            Vector3 Centre(int x, int y, int z) => new Vector3((v.x0 + x + 0.5f) * cs - half, v.Y(y), (v.z0 + z + 0.5f) * cs - half);
            // Cube (x, y, z) spans voxel centres x..x+1, y..y+1, z..z+1, for x from -1 to nx-1 (one row into each neighbour).
            int cx = nx + 1, cy = ny + 1, cz = nz + 1;
            var vertOf = new int[cx * cy * cz];
            var verts = new List<Vector3>();
            for (int i = 0; i < vertOf.Length; i++) vertOf[i] = -1;
            int VertexAt(int x, int y, int z)
            {
                if (x < -1 || y < -1 || z < -1 || x >= nx || y >= ny || z >= nz) return -1;
                int id = ((y + 1) * cz + z + 1) * cx + x + 1;
                if (vertOf[id] >= 0) return vertOf[id];
                Vector3 sum = Vector3.zero; int k = 0;
                // The 12 edges of the cube: where air meets rock, the crossing is at the middle (the field is just air or rock).
                for (int a = 0; a < 8; a++)
                for (int d = 0; d < 3; d++)
                {
                    int ax = x + (a & 1), ay = y + ((a >> 1) & 1), az = z + ((a >> 2) & 1);
                    int bx = ax + (d == 0 ? 1 : 0), by = ay + (d == 1 ? 1 : 0), bz = az + (d == 2 ? 1 : 0);
                    if (bx > x + 1 || by > y + 1 || bz > z + 1) continue;
                    if (Air(ax, ay, az) == Air(bx, by, bz)) continue;
                    sum += (Centre(ax, ay, az) + Centre(bx, by, bz)) * 0.5f; k++;
                }
                if (k == 0) sum = Centre(x, y, z) + new Vector3(cs, v.voxel, cs) * 0.5f; else sum /= k;
                vertOf[id] = verts.Count;
                verts.Add(sum);
                return vertOf[id];
            }
            var tris = new List<int>();
            for (int z = 0; z < nz; z++)
            for (int y = 0; y < ny; y++)
            for (int x = 0; x < nx; x++)
            for (int d = 0; d < 3; d++)
            {
                int bx = x + (d == 0 ? 1 : 0), by = y + (d == 1 ? 1 : 0), bz = z + (d == 2 ? 1 : 0);
                bool aAir = Air(x, y, z), bAir = Air(bx, by, bz);
                if (aAir == bAir) continue;
                // The rest of the edges, the ones going back into the neighbour (-x, -z), belong to the neighbour, except
                // at the edge of the world or beside a chunk without caves (which meshes nothing).
                // Walls whose air side is open sky are the heightmap's job, except around a mouth, where the ground has a hole.
                int ax = aAir ? x : bx, ay = aAir ? y : by, az = aAir ? z : bz, rx = aAir ? bx : x, rz = aAir ? bz : z;
                if (Sky(ax, ay, az) && !Mouth(ax, az) && !Mouth(rx, rz)) continue;
                AddQuad(x, y, z, d, aAir);
            }
            // Edges coming in from a neighbour that meshes nothing (no caves there, or outside the world): this chunk draws them.
            for (int z = 0; z < nz; z++)
            for (int y = 0; y < ny; y++)
            for (int x = 0; x < nx; x++)
            for (int d = 0; d < 2; d++)
            {
                int px = d == 0 ? x - 1 : x, pz = d == 1 ? z - 1 : z;
                if (d == 0 ? x != 0 : z != 0) continue;
                int pc = CellAt(px, pz);
                if (pc >= 0 && w.Cave(w.ChunkOfCell[pc]) != null) continue;
                bool pAir = Air(px, y, pz), here = Air(x, y, z);
                if (pAir == here) continue;
                int ax = pAir ? px : x, az = pAir ? pz : z, rx = pAir ? x : px, rz = pAir ? z : pz;
                if (Sky(ax, y, az) && !Mouth(ax, az) && !Mouth(rx, rz)) continue;
                AddQuad(px, y, pz, d == 0 ? 0 : 2, pAir);
            }

            void AddQuad(int x, int y, int z, int d, bool aAir)
            {
                // The four cubes around this edge.
                int q0, q1, q2, q3;
                if (d == 0) { q0 = VertexAt(x, y - 1, z - 1); q1 = VertexAt(x, y, z - 1); q2 = VertexAt(x, y, z); q3 = VertexAt(x, y - 1, z); }
                else if (d == 1) { q0 = VertexAt(x - 1, y, z - 1); q1 = VertexAt(x - 1, y, z); q2 = VertexAt(x, y, z); q3 = VertexAt(x, y, z - 1); }
                else { q0 = VertexAt(x - 1, y - 1, z); q1 = VertexAt(x, y - 1, z); q2 = VertexAt(x, y, z); q3 = VertexAt(x - 1, y, z); }
                if (q0 < 0 || q1 < 0 || q2 < 0 || q3 < 0) return;
                // Face the air: Unity draws a triangle (a, b, c) from the side Cross(b - a, c - a) points to.
                Vector3 axis = d == 0 ? Vector3.right : d == 1 ? Vector3.up : Vector3.forward;
                Vector3 airDir = aAir ? -axis : axis;
                Vector3 nrm = Vector3.Cross(verts[q1] - verts[q0], verts[q2] - verts[q0]);
                if (Vector3.Dot(nrm, airDir) >= 0f) { tris.Add(q0); tris.Add(q1); tris.Add(q2); tris.Add(q0); tris.Add(q2); tris.Add(q3); }
                else { tris.Add(q0); tris.Add(q2); tris.Add(q1); tris.Add(q0); tris.Add(q3); tris.Add(q2); }
            }
            if (tris.Count == 0) return null;
            // Seam vertices (cubes reaching into a neighbour) stay put, so both chunks place them alike.
            var pinned = new bool[verts.Count];
            for (int y = -1; y < ny; y++)
            for (int z = -1; z < nz; z++)
            for (int x = -1; x < nx; x++)
            {
                if (!(x == -1 || z == -1 || x == nx - 1 || z == nz - 1)) continue;
                int id = vertOf[((y + 1) * cz + z + 1) * cx + x + 1];
                if (id >= 0) pinned[id] = true;
            }
            return Finish(w, v, verts, tris, pinned);
        }

        /// <summary>
        /// Makes the raw surface-nets mesh look like rock: a few rounds of smoothing (so walls curve instead of stepping), a
        /// little roughness pushed along the normals, and colours from the rock it is cut from (darker and damper deeper in,
        /// a film of green where daylight from a mouth reaches). Each vertex's alpha is the daylight there (1 at a mouth, 0
        /// in the dark), which the cave shader multiplies by the time of day: nothing else lights a cave.
        /// </summary>
        static Mesh Finish(SimWorld w, CaveVolume v, List<Vector3> verts, List<int> tris, bool[] pinned)
        {
            int n = verts.Count;
            var nbr = new List<int>[n];
            for (int i = 0; i < n; i++) nbr[i] = new List<int>(6);
            void Link(int a, int b) { if (!nbr[a].Contains(b)) nbr[a].Add(b); if (!nbr[b].Contains(a)) nbr[b].Add(a); }
            for (int t = 0; t < tris.Count; t += 3) { Link(tris[t], tris[t + 1]); Link(tris[t + 1], tris[t + 2]); Link(tris[t + 2], tris[t]); }
            var tmp = new Vector3[n];
            for (int round = 0; round < 3; round++)
            {
                for (int i = 0; i < n; i++)
                {
                    if (pinned[i] || nbr[i].Count == 0) { tmp[i] = verts[i]; continue; }
                    Vector3 m = Vector3.zero;
                    foreach (int j in nbr[i]) m += verts[j];
                    tmp[i] = Vector3.Lerp(verts[i], m / nbr[i].Count, 0.55f);
                }
                for (int i = 0; i < n; i++) verts[i] = tmp[i];
            }
            var mesh = new Mesh { name = $"Caves {v.chunk}", hideFlags = HideFlags.DontSave, indexFormat = n > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            var normals = mesh.normals;
            // Roughness: bumps of a few centimetres up to a fifth of a voxel, in and out along the normal.
            for (int i = 0; i < n; i++)
            {
                if (pinned[i]) continue;
                var p = verts[i];
                float bump = 0.14f * SimWorld.Noise3(9001u, p.x / 0.9f, p.y / 0.7f, p.z / 0.9f) + 0.06f * SimWorld.Noise3(9002u, p.x / 0.25f, p.y / 0.25f, p.z / 0.25f);
                verts[i] = p + normals[i] * bump * v.voxel;
            }
            mesh.SetVertices(verts);
            mesh.RecalculateNormals();
            normals = mesh.normals;
            var cols = new Color[n];
            var moss = new Color(0.22f, 0.36f, 0.14f);
            for (int i = 0; i < n; i++)
            {
                var p = verts[i];
                int cell = w.CellOf(new Vector2(p.x, p.z));
                Color rock = cell >= 0 && w.map != null ? w.map.Bedrock(cell).color : new Color(0.4f, 0.37f, 0.33f);
                float depth = cell >= 0 ? Mathf.Max(0f, w.height[cell] - p.y) : 3f;
                // Bands and streaks in the rock, a little desaturated, darker (damp) with depth.
                float band = 0.5f + 0.5f * Mathf.Sin(p.y * 2.3f + 1.7f * SimWorld.Noise3(9003u, p.x / 3f, 0f, p.z / 3f));
                float streak = 0.88f + 0.22f * SimWorld.Noise3(9004u, p.x / 0.6f, p.y / 2.5f, p.z / 0.6f);
                float grey = rock.r * 0.3f + rock.g * 0.59f + rock.b * 0.11f;
                Color c = Color.Lerp(rock, new Color(grey, grey, grey), 0.25f) * (0.8f + 0.2f * band) * streak;
                c *= Mathf.Lerp(1f, 0.62f, Mathf.Clamp01(depth / 12f));
                float light = LightNear(w, v, p);
                if (normals[i].y > 0.35f && light > 0.04f) c = Color.Lerp(c, moss, Mathf.Clamp01(light * 1.4f) * 0.7f);   // green film on lit floors
                if (normals[i].y < -0.5f) c *= 0.92f;   // ceilings a touch darker
                c.a = light;
                cols[i] = c;
            }
            mesh.SetColors(cols);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>The daylight at a point of a cave wall: the brightest open voxel next to it (1 under open sky).</summary>
        static float LightNear(SimWorld w, CaveVolume v, Vector3 p)
        {
            float half = w.extent * 0.5f, cs = w.cellSize;
            int gx = Mathf.FloorToInt((p.x + half) / cs) - v.x0, gz = Mathf.FloorToInt((p.z + half) / cs) - v.z0, gy = v.LayerOf(p.y);
            float best = 0f;
            for (int dz = -1; dz <= 1; dz++)
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = gx + dx, y = gy + dy, z = gz + dz;
                if (!v.In(x, y, z)) continue;
                int c = (v.z0 + z) * w.size + v.x0 + x;
                // Only light that travelled through the cave counts (not open air on the far side of the rock).
                float l = v.Y(y) < w.height[c] && v.Open(x, y, z) ? v.light[v.Index(x, y, z)] : 0f;
                if (l > best) best = l;
            }
            return best;
        }
    }
}
