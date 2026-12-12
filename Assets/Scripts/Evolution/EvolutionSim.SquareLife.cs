using System.Collections.Generic;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Designer 2026-12-11: the life of the scale ladder's lower rungs, as the state of the ground one rung up. A lower rung's chunk is
    /// not simulated here as bodies: each cell holds what its square of that chunk offers the bigger bodies, as numbers: the kg of
    /// it standing there, which grows back toward the chunk's own standing kg per m² at the rate its bodies grew back, and what a kg
    /// of it is made of (the chunk's bodies, by their mass). Bigger bodies see it and graze it like the film on cave floors; what they
    /// take is handed down to the chunk (step 257). The chunk's bodies are kept as monthly frames: the animation of the square, for
    /// showing it.
    /// </summary>
    public partial class EvolutionSim
    {
        public class SquareLayer
        {
            /// <summary>The chunk this layer stands for (a <see cref="TiledWorld.Tile"/>).</summary>
            public object source;
            /// <summary>Kg per m² the chunk holds when nothing above grazes it, and how fast it grows back (of the gap a day).</summary>
            public float capPerM2, regrowPerDay;
            /// <summary>What a kg of it holds (for <see cref="CreatureNutrition"/>), its energy, and how hard it is to bite.</summary>
            public float[] food;
            public float energyPerKg, hardness;
            /// <summary>Kg standing in each cell.</summary>
            public float[] kg;
            /// <summary>Kg eaten from it since it was last handed down.</summary>
            public float eaten;
            /// <summary>Its bodies' crush masses (kg, from their tolerance trials) with the share of its kg each holds, lightest first;
            /// and the kg crushed under bigger bodies since it was last handed down.</summary>
            public readonly List<(float crushMass, float share)> crush = new List<(float, float)>();
            public float crushed;
        }

        /// <summary>The lower rungs' layers on this ground (empty: no rungs below it).</summary>
        public readonly List<SquareLayer> squareLayers = new List<SquareLayer>();

        /// <summary>
        /// Sets the layers for these chunks. A layer kept from before keeps what stands in each cell; a new one starts full.
        /// </summary>
        public void SetSquareLayers(List<SquareLayer> layers)
        {
            int n = world.CellCount;
            float area = world.CellArea;
            foreach (var l in layers)
            {
                var old = squareLayers.Find(o => o.source == l.source);
                if (old != null && old.kg != null && old.kg.Length == n) { l.kg = old.kg; l.eaten = old.eaten; }
                else { l.kg = new float[n]; for (int i = 0; i < n; i++) l.kg[i] = world.blocked[i] ? 0f : l.capPerM2 * area; }
                for (int i = 0; i < n; i++) l.kg[i] = Mathf.Min(l.kg[i], l.capPerM2 * area);
            }
            squareLayers.Clear();
            squareLayers.AddRange(layers);
        }

        /// <summary>Every layer grows back toward its cap.</summary>
        void GrowSquareLayers(float dt)
        {
            if (squareLayers.Count == 0) return;
            float area = world.CellArea;
            int n = world.CellCount;
            foreach (var l in squareLayers)
            {
                float cap = l.capPerM2 * area;
                if (cap <= 0f) continue;
                float k = 1f - Mathf.Exp(-l.regrowPerDay * dt);
                for (int i = 0; i < n; i++)
                    if (!world.blocked[i] && l.kg[i] < cap) l.kg[i] += (cap - l.kg[i]) * k;
            }
        }

        /// <summary>Kg of lower-rung life standing in a cell, all layers together.</summary>
        public float SquareKgAt(int cell)
        {
            if (cell < 0 || squareLayers.Count == 0) return 0f;
            float s = 0f;
            foreach (var l in squareLayers) s += l.kg[cell];
            return s;
        }

        /// <summary>Takes up to <paramref name="kg"/> from a cell, from each layer by what stands of it; adds what a kg of what was
        /// taken holds to <paramref name="food"/> (weighted) and returns the kg and its energy per kg.</summary>
        public float TakeSquareKg(int cell, float kg, float[] food, out float energyPerKg)
        {
            energyPerKg = 0f;
            float here = SquareKgAt(cell);
            if (here <= 0f || kg <= 0f) return 0f;
            float take = Mathf.Min(kg, here), f = take / here;
            if (food != null) System.Array.Clear(food, 0, food.Length);
            foreach (var l in squareLayers)
            {
                float t = l.kg[cell] * f;
                if (t <= 0f) continue;
                l.kg[cell] -= t;
                l.eaten += t;
                energyPerKg += l.energyPerKg * t / take;
                if (food != null && l.food != null) for (int i = 0; i < food.Length && i < l.food.Length; i++) food[i] += l.food[i] * t / take;
            }
            return take;
        }

        /// <summary>What a kg standing in a cell holds (the layers mixed by what stands of each), its energy and hardness.</summary>
        public float[] SquareMix(int cell, out float energyPerKg, out float hardness)
        {
            energyPerKg = 0f; hardness = 0f;
            float here = SquareKgAt(cell);
            if (here <= 0f) return null;
            var food = new float[CreatureNutrition.Count];
            foreach (var l in squareLayers)
            {
                float w = l.kg[cell] / here;
                if (w <= 0f) continue;
                energyPerKg += l.energyPerKg * w;
                hardness += l.hardness * w;
                if (l.food != null) for (int i = 0; i < food.Length && i < l.food.Length; i++) food[i] += l.food[i] * w;
            }
            return food;
        }


        /// <summary>
        /// A bigger body walks into a cell: on the strip its feet tread (a quarter of its width across the cell), the lower-rung life
        /// that can't take its weight (crush mass under it) is crushed.
        /// </summary>
        public void TrampleSquares(int cell, float weight, float width)
        {
            if (cell < 0 || squareLayers.Count == 0 || weight <= 0f) return;
            float trodden = Mathf.Clamp01(0.25f * width * world.cellSize / world.CellArea);
            foreach (var l in squareLayers)
            {
                float under = 0f;
                foreach (var (m, s) in l.crush) if (m < weight) under += s; else break;
                float k = l.kg[cell] * under * trodden;
                if (k <= 0f) continue;
                l.kg[cell] -= k;
                l.crushed += k;
            }
        }
        /// <summary>Step 262: ground a body walks onto fresh from its edge: the layers there as their chunks left them (full).</summary>
        public void RefillSquares(Vector2 p, float radius)
        {
            if (squareLayers.Count == 0) return;
            float area = world.CellArea;
            int r = Mathf.CeilToInt(radius / world.cellSize), here = world.CellOf(p);
            if (here < 0) return;
            int hx = here % world.size, hz = here / world.size;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int x = ((hx + dx) % world.activeW + world.activeW) % world.activeW, z = ((hz + dz) % world.activeH + world.activeH) % world.activeH;
                int c = z * world.size + x;
                foreach (var l in squareLayers) l.kg[c] = l.capPerM2 * area;
            }
        }
    }
}
