using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// A spatial grid over the carcasses (roadmap step 99). Food only changes in the world tick and when a body dies, so the
    /// grid is rebuilt lazily the first time it is asked after the list changed. (Bodies have their own grid in the population.) Queries return list indices in ascending order (see <see cref="SpatialGrid"/>).
    /// With <see cref="SimSettings.spatialGrid"/> off they return every index, which is the old full-list search.
    /// </summary>
    public partial class EvolutionSim
    {
        SpatialGrid _carcassGrid;
        int _foodVersion, _carcassGridVersion = -1;
        Vector2[] _gridPos = new Vector2[256];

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

        /// <summary>Indices into <see cref="carcasses"/> of every carcass that might be within <paramref name="radius"/>.</summary>
        /// <summary>Phase 32: builds the carcass grid now if it is out of date, so bodies deciding on several cores only read it.</summary>
        public void PrepareCarcassGrid() { if (settings.spatialGrid) CarcassesNear(Vector2.zero, 0f, _prepScratch); }
        readonly List<int> _prepScratch = new List<int>();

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
