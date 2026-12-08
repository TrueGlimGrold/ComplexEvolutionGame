using System.Collections.Generic;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.Sim
{
    public partial class EvolutionSim
    {
        readonly List<int> _cellScratch = new List<int>();

        /// <summary>
        /// A dead body rots where it lies: <paramref name="realKg"/> (real kg of each <see cref="Soil.Nutrients"/> in its body
        /// and stores) returns to the ground around it, on the scale the soil uses (<see cref="Soil.PoolPerKg"/>).
        /// </summary>
        public void DecomposeAt(Vector2 pos, float[] realKg, float radius = 1f)
        {
            if (!settings.decomposition || !world.HasNutrients || realKg == null) return;
            world.Disk(pos, Mathf.Max(world.cellSize, radius), _cellScratch);
            if (_cellScratch.Count == 0) return;
            float area = world.CellArea;
            for (int k = 0; k < Soil.Count && k < realKg.Length; k++)
            {
                float kg = realKg[k] * Soil.PoolPerKg(k, settings) * settings.decompositionShare;
                float per = kg / _cellScratch.Count / area;
                foreach (int c in _cellScratch) world.Add(c, Soil.Nutrients[k], per);
            }
        }
    }
}
