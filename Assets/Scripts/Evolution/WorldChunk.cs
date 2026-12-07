using System.Collections.Generic;
using Evolution.World;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// One square chunk of the world (roadmap step 164): <see cref="SimSettings.chunkCells"/> × chunkCells ground cells
    /// (32 × 32 m by default). The world is made of whole chunks; each steps its soil on its own (an idle chunk, with nothing
    /// growing in it, catches up all at once on its turn) and is saved as its own record (<see cref="ChunkSave"/>), which can
    /// be loaded back on its own.
    /// </summary>
    public class WorldChunk
    {
        public int index, cx, cz;
        /// <summary>First cell column and row, and the number of columns and rows (the last chunk may be cut by the world edge).</summary>
        public int x0, z0, cellsX, cellsZ;
        /// <summary>The chunk's ground in world metres (x, and y = world z).</summary>
        public Rect bounds;

        public int CellCount => cellsX * cellsZ;
        public bool Contains(Vector2 p) => p.x >= bounds.xMin && p.x < bounds.xMax && p.y >= bounds.yMin && p.y < bounds.yMax;
        public override string ToString() => $"chunk ({cx}, {cz})";
    }

    public partial class SimWorld
    {
        WorldChunk[] _chunks;

        /// <summary>World size in cells for these settings: <see cref="SimSettings.worldCells"/> rounded up to whole chunks.</summary>
        public static int CellsFor(SimSettings s)
        {
            int cc = Mathf.Max(1, s.chunkCells);
            return Mathf.Max(cc, (s.worldCells + cc - 1) / cc * cc);
        }

        /// <summary>The chunks, row by row (index = cz × <see cref="ChunkSide"/> + cx).</summary>
        public WorldChunk[] Chunks { get { EnsureChunks(); return _chunks; } }
        public int ChunkSide { get { EnsureChunks(); return _chunkSide; } }
        public int ChunkCells { get { EnsureChunks(); return _chunkCells; } }

        /// <summary>Index of the chunk holding a point, or -1 outside the world.</summary>
        public int ChunkIndexAt(Vector2 p) { int c = CellOf(p); return c < 0 ? -1 : ChunkOfCell[c]; }

        /// <summary>The chunk holding a point, or null outside the world.</summary>
        public WorldChunk ChunkAt(Vector2 p) { int ch = ChunkIndexAt(p); return ch < 0 ? null : _chunks[ch]; }

        /// <summary>Index of the chunk a point belongs to, clamped to the world (things just past the edge go to the nearest chunk).</summary>
        public int ChunkIndexClamped(Vector2 p)
        {
            EnsureChunks();
            float half = extent * 0.5f;
            int x = Mathf.Clamp(Mathf.FloorToInt((p.x + half) / cellSize), 0, size - 1);
            int z = Mathf.Clamp(Mathf.FloorToInt((p.y + half) / cellSize), 0, size - 1);
            return _chunkOfCell[z * size + x];
        }

        /// <summary>The cells of a chunk, row by row.</summary>
        public void CellsOf(int ch, List<int> cells)
        {
            var k = Chunks[ch];
            cells.Clear();
            for (int z = k.z0; z < k.z0 + k.cellsZ; z++)
            for (int x = k.x0; x < k.x0 + k.cellsX; x++)
                cells.Add(z * size + x);
        }

        /// <summary>Has something growing in it this tick (it steps every tick), or is idle (it catches up on its turn).</summary>
        public bool IsChunkActive(int ch) => _chunkActive != null && _chunkActive[ch];

        /// <summary>Years of soil weathering a chunk still owes (an idle chunk waiting for its turn).</summary>
        public float ChunkPendingYears(int ch) => _chunkPendingYears != null ? _chunkPendingYears[ch] : 0f;

        /// <summary>A chunk's nutrient pools, brought up to date: every element for each of its cells (element-major, cells row by row).</summary>
        public float[] SoilOf(int ch)
        {
            if (map == null) return new float[0];
            EnsureChunks();
            if (_chunkPendingYears[ch] > 0f) StepChunk(ch, _chunkPendingYears[ch]);
            var k = _chunks[ch];
            int n = CellCount, cells = k.CellCount, slots = WorldMap.ElementCount;
            var a = new float[slots * cells];
            int j = 0;
            for (int s = 0; s < slots; s++)
            for (int z = k.z0; z < k.z0 + k.cellsZ; z++)
            for (int x = k.x0; x < k.x0 + k.cellsX; x++)
                a[j++] = map.available[s * n + z * size + x];
            return a;
        }

        /// <summary>Puts back a chunk's nutrient pools saved by <see cref="SoilOf"/>. False if they don't fit this chunk.</summary>
        public bool SetSoil(int ch, float[] a)
        {
            if (map == null || a == null) return false;
            EnsureChunks();
            var k = _chunks[ch];
            int n = CellCount, slots = WorldMap.ElementCount;
            if (a.Length != slots * k.CellCount) return false;
            _chunkPendingYears[ch] = 0f;
            int j = 0;
            for (int s = 0; s < slots; s++)
            for (int z = k.z0; z < k.z0 + k.cellsZ; z++)
            for (int x = k.x0; x < k.x0 + k.cellsX; x++)
                map.available[s * n + z * size + x] = a[j++];
            return true;
        }

        void BuildChunkViews()
        {
            _chunks = new WorldChunk[_chunkSide * _chunkSide];
            float half = extent * 0.5f;
            for (int cz = 0; cz < _chunkSide; cz++)
            for (int cx = 0; cx < _chunkSide; cx++)
            {
                int x0 = cx * _chunkCells, z0 = cz * _chunkCells;
                int w = Mathf.Min(_chunkCells, size - x0), h = Mathf.Min(_chunkCells, size - z0);
                _chunks[cz * _chunkSide + cx] = new WorldChunk
                {
                    index = cz * _chunkSide + cx, cx = cx, cz = cz, x0 = x0, z0 = z0, cellsX = w, cellsZ = h,
                    bounds = new Rect(x0 * cellSize - half, z0 * cellSize - half, w * cellSize, h * cellSize),
                };
            }
        }
    }
}
