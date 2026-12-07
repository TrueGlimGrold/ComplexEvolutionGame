using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// A uniform grid of buckets over the square world (roadmap step 99): "what is near this point" without looking at every
    /// tree or creature. Built from a position array (a counting sort, so each bucket keeps the items in their list order);
    /// a query returns the indices of everything in the buckets that overlap the circle's bounding square, sorted ascending.
    /// Callers still check the exact distance, so with the indices sorted they visit the same items in the same order as a
    /// full-list search would, and the simulation gives exactly the same results.
    /// </summary>
    public sealed class SpatialGrid
    {
        readonly float _cell, _half;
        readonly int _dim;
        readonly int[] _start;     // per bucket: first slot in _items (plus one sentinel at the end)
        int[] _items = new int[256];
        int[] _bucketOf = new int[256];
        public int Count { get; private set; }

        /// <param name="worldExtent">World width in metres (the grid covers -extent/2 .. extent/2; positions outside are clamped to the edge buckets).</param>
        public SpatialGrid(float worldExtent, float cellSize)
        {
            _cell = Mathf.Max(0.5f, cellSize);
            _dim = Mathf.Max(1, Mathf.CeilToInt(worldExtent / _cell));
            _half = worldExtent * 0.5f;
            _start = new int[_dim * _dim + 1];
        }

        public float CellSize => _cell;
        public int Dim => _dim;
        public float Half => _half;
        /// <summary>Per bucket: first slot in <see cref="Items"/> (plus a sentinel at the end) — for jobs that walk the grid themselves.</summary>
        public int[] Starts => _start;
        public int[] Items => _items;

        int Coord(float v)
        {
            int i = (int)Mathf.Floor((v + _half) / _cell);
            return i < 0 ? 0 : i >= _dim ? _dim - 1 : i;
        }

        /// <summary>Rebuilds the buckets from the first <paramref name="count"/> positions.</summary>
        public void Build(Vector2[] positions, int count)
        {
            Count = count;
            if (_items.Length < count) { _items = new int[count * 2]; _bucketOf = new int[count * 2]; }
            System.Array.Clear(_start, 0, _start.Length);
            for (int i = 0; i < count; i++)
            {
                int b = Coord(positions[i].y) * _dim + Coord(positions[i].x);
                _bucketOf[i] = b;
                _start[b + 1]++;
            }
            for (int b = 0; b < _dim * _dim; b++) _start[b + 1] += _start[b];
            // Fill using a moving cursor per bucket (borrowing the next bucket's start, restored afterwards).
            for (int i = 0; i < count; i++) _items[_start[_bucketOf[i]]++] = i;
            for (int b = _dim * _dim; b > 0; b--) _start[b] = _start[b - 1];
            _start[0] = 0;
        }

        /// <summary>
        /// Indices of the items in every bucket overlapping the square around <paramref name="center"/> of half-size
        /// <paramref name="radius"/>, ascending. <paramref name="result"/> is cleared first.
        /// </summary>
        public void Query(Vector2 center, float radius, List<int> result, bool sorted = true)
        {
            result.Clear();
            int x0 = Coord(center.x - radius), x1 = Coord(center.x + radius);
            int z0 = Coord(center.y - radius), z1 = Coord(center.y + radius);
            int buckets = 0;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int b = z * _dim + x;
                int s = _start[b], e = _start[b + 1];
                if (s == e) continue;
                buckets++;
                for (int k = s; k < e; k++) result.Add(_items[k]);
            }
            if (sorted && buckets > 1) result.Sort();
        }
    }
}
