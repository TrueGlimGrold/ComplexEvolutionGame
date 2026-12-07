using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Spatial grids over the trees, carcasses (roadmap step 99). Trees only appear and disappear in the
    /// tree tick, food only in the tree tick and when a creature dies, so each grid is rebuilt lazily the first time it is
    /// asked after its list changed. Queries return list indices in ascending order (see <see cref="SpatialGrid"/>).
    /// With <see cref="SimSettings.spatialGrid"/> off they return every index, which is the old full-list search.
    /// </summary>
    public partial class EvolutionSim
    {
        SpatialGrid _treeGrid, _carcassGrid;
        int _treeVersion, _treeGridVersion = -1, _foodVersion, _carcassGridVersion = -1;
        Vector2[] _gridPos = new Vector2[256];

        /// <summary>Call after adding or removing trees (the grid is rebuilt on its next use).</summary>
        public void TreesChanged() => _treeVersion++;
        /// <summary>Call after adding or removing carcasses.</summary>
        public void FoodChanged() => _foodVersion++;

        Vector2[] GridPositions(int n)
        {
            if (_gridPos.Length < n) _gridPos = new Vector2[Mathf.NextPowerOfTwo(n)];
            return _gridPos;
        }

        SpatialGrid NewGrid() => new SpatialGrid(world.extent, settings.spatialGridCell);

        static void All(int count, List<int> result)
        {
            result.Clear();
            for (int i = 0; i < count; i++) result.Add(i);
        }

        /// <summary>Indices into <see cref="trees"/> of every tree that might be within <paramref name="radius"/> of <paramref name="p"/> (check the distance yourself).</summary>
        /// <param name="sorted">False: in bucket order (cheaper), for callers whose result does not depend on the order.</param>
        public void TreesNear(Vector2 p, float radius, List<int> result, bool sorted = true)
        {
            if (!settings.spatialGrid) { All(trees.Count, result); return; }
            if (_treeGrid == null || _treeGridVersion != _treeVersion || _treeGrid.Count != trees.Count)
            {
                long t0 = SimProfiler.Start();
                _treeGrid ??= NewGrid();
                var pos = GridPositions(trees.Count);
                for (int i = 0; i < trees.Count; i++) pos[i] = trees[i].pos;
                _treeGrid.Build(pos, trees.Count);
                _treeGridVersion = _treeVersion;
                SimProfiler.Stop(SimProfiler.Section.TreeGrid, t0);
            }
            _treeGrid.Query(p, radius, result, sorted);
        }

        /// <summary>Indices into <see cref="carcasses"/> of every carcass that might be within <paramref name="radius"/>.</summary>
        public void CarcassesNear(Vector2 p, float radius, List<int> result)
        {
            if (!settings.spatialGrid) { All(carcasses.Count, result); return; }
            if (_carcassGrid == null || _carcassGridVersion != _foodVersion || _carcassGrid.Count != carcasses.Count)
            {
                _carcassGrid ??= NewGrid();
                var pos = GridPositions(carcasses.Count);
                for (int i = 0; i < carcasses.Count; i++) pos[i] = carcasses[i].pos;
                _carcassGrid.Build(pos, carcasses.Count);
                _carcassGridVersion = _foodVersion;
            }
            _carcassGrid.Query(p, radius, result);
        }
    }
}
