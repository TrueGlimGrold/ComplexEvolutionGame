using System.Collections.Generic;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.World
{
    /// <summary>What a cell is, beyond its materials (for display and later for behaviour).</summary>
    public enum CellFeature : byte { Land, Ocean, Lake, River, Floodplain, Beach, Volcano, SaltBasin, Desert, Glacier, BareRock, DryRiverbed }

    /// <summary>
    /// A generated world: a square grid of cells. Every cell has a bedrock material and (usually) a loose surface layer
    /// or water on top, a climate, and a pool of each element that is available to roots right now.
    /// All per-cell data are flat arrays (index = z * size + x) so the whole world stays compact and fast to scan.
    /// </summary>
    public class WorldMap
    {
        public const byte NoSurface = 255;   // bare or broken bedrock at the surface
        public const float DaysPerYear = 360f;

        public readonly int size;
        public readonly float cellSize;
        public readonly int seed;
        public readonly WorldSettings settings;
        public readonly GroundMaterial[] materials;   // the palette that the byte indices point into

        // Shape
        public readonly float[] height;        // metres, ground surface (sea floor / lake bed for water cells)
        public float seaLevel;                 // metres
        public readonly float[] waterDepth;    // metres of water on top (0 = dry)
        public readonly float[] slope;         // degrees
        public readonly float[] flow;          // water collected from upstream, in "cells of average rain"

        // Materials
        public readonly byte[] bedrock;        // material index
        public readonly byte[] surface;        // material index, or NoSurface
        public readonly float[] surfaceDepth;  // metres of the surface layer (for NoSurface: depth of broken rubble)
        public readonly byte[] water;          // material index of the water, or NoSurface when dry
        public readonly CellFeature[] feature;

        // Climate
        public readonly float[] temperature;   // mean yearly C
        public readonly float[] rainfall;      // mm per year
        public readonly float[] soilWater;     // 0..1 how wet the ground stays: from its rain and nearby water (not a weather value; step 176)
        /// <summary>Per cell, how likely a cave system is there (0..1); null = the settings' <see cref="WorldSettings.caves"/> everywhere.
        /// Painted worlds blend their regions' chances (2026-12-07).</summary>
        public float[] caveChance;
        /// <summary>Designer 2026-12-16: how hard the ground is in each cell (0 soft .. 1), from its block substances; null: soft soil everywhere.
        /// Tissue that takes things in from the ground meets it as a mouth meets food.</summary>
        public float[] groundHardness;
        /// <summary>Designer 2026-12-16, a painted world: each cell's share of each biome (blended over the border width, along the wandering
        /// borders), by <see cref="regionBiomes"/>; null in a world of one biome. The views draw each biome's life by these shares.</summary>
        [System.NonSerialized] public float[][] regionWeights;
        [System.NonSerialized] public string[] regionBiomes;

        // Air (designer tools): the gases above each cell, compared to ordinary air (1).
        public readonly float[] airOxygen, airCO2;

        // Nutrients, per element slot (see GroundMaterialLibrary.Elements): index = slot * CellCount + cell
        public readonly float[] available;     // kg per m^2 that roots can take right now
        public readonly float[] release;       // kg per m^2 per year released by weathering (and nitrogen from rain)
        public readonly float[] lossRate;      // fraction of the available pool washed away per year

        public int CellCount => size * size;
        public float Extent => size * cellSize;
        public static int ElementCount => GroundMaterialLibrary.Elements.Length;

        public WorldMap(WorldSettings settings, int seed, GroundMaterial[] materials)
        {
            this.settings = settings;
            this.seed = seed;
            this.materials = materials;
            size = settings.size;
            cellSize = settings.cellSize;
            int n = CellCount;
            height = new float[n]; waterDepth = new float[n]; slope = new float[n]; flow = new float[n];
            bedrock = new byte[n]; surface = new byte[n]; surfaceDepth = new float[n]; water = new byte[n];
            feature = new CellFeature[n];
            temperature = new float[n]; rainfall = new float[n]; soilWater = new float[n];
            airOxygen = new float[n]; airCO2 = new float[n];
            for (int i = 0; i < n; i++) { airOxygen[i] = 1f; airCO2[i] = 1f; }
            available = new float[n * ElementCount]; release = new float[n * ElementCount]; lossRate = new float[n * ElementCount];
        }

        // ---------- Lookups ----------

        public int MaterialIndex(GroundType t)
        {
            for (int i = 0; i < materials.Length; i++) if (materials[i].type == t) return i;
            return -1;
        }

        public GroundMaterial Bedrock(int cell) => materials[bedrock[cell]];
        public GroundMaterial Surface(int cell) => surface[cell] == NoSurface ? null : materials[surface[cell]];
        public GroundMaterial Water(int cell) => water[cell] == NoSurface ? null : materials[water[cell]];
        public bool IsWater(int cell) => water[cell] != NoSurface;

        /// <summary>The material you'd see from above: water, the loose surface layer, or the bedrock.</summary>
        public GroundMaterial TopMaterial(int cell) => Water(cell) ?? Surface(cell) ?? Bedrock(cell);

        /// <summary>The ground material at the surface (under any water).</summary>
        public GroundMaterial GroundAtSurface(int cell) => Surface(cell) ?? Bedrock(cell);

        public float Available(int cell, Nutrient n)
        {
            int slot = GroundMaterialLibrary.SlotOf(n);
            return slot < 0 ? 0f : available[slot * CellCount + cell];
        }

        /// <summary>Removes up to <paramref name="kgPerM2"/> of an element from a cell (a root or a mouth taking it). Returns what was taken.</summary>
        public float Take(int cell, Nutrient n, float kgPerM2)
        {
            int slot = GroundMaterialLibrary.SlotOf(n);
            if (slot < 0 || kgPerM2 <= 0f) return 0f;
            int i = slot * CellCount + cell;
            float got = Mathf.Min(kgPerM2, available[i]);
            available[i] -= got;
            return got;
        }

        /// <summary>Returns an element to a cell (e.g. a dead body decomposing, once that exists).</summary>
        public void Add(int cell, Nutrient n, float kgPerM2)
        {
            int slot = GroundMaterialLibrary.SlotOf(n);
            if (slot >= 0 && kgPerM2 > 0f) available[slot * CellCount + cell] += kgPerM2;
        }

        /// <summary>The pool a cell settles at when nothing takes from it.</summary>
        public float Equilibrium(int cell, int slot)
        {
            int i = slot * CellCount + cell;
            return lossRate[i] > 0f ? release[i] / lossRate[i] : available[i];
        }

        /// <summary>Lets time pass: weathering refills the pools and rain washes them toward their equilibrium (exact for any step length).</summary>
        public void Step(float days, float releaseFactor = 1f)
        {
            float years = days / DaysPerYear;
            int total = available.Length;
            for (int i = 0; i < total; i++)
            {
                float l = lossRate[i];
                if (l <= 0f) { available[i] += release[i] * releaseFactor * years; continue; }
                float eq = release[i] * releaseFactor / l;
                available[i] = eq + (available[i] - eq) * Mathf.Exp(-l * years);
            }
        }

        /// <summary>An available amount (kg/m^2) typical of rich soil (rough real values): a reference scale for uptake and for views.</summary>
        public static float RichSoilLevel(Nutrient n) => n switch
        {
            Nutrient.Nitrogen => 0.005f,
            Nutrient.Phosphorus => 0.003f,
            Nutrient.Potassium => 0.03f,
            Nutrient.Calcium => 0.1f,
            _ => 0.01f,
        };

        /// <summary>Salt stress 0..1 from available sodium (0 below ~0.3 kg/m^2, 1 at ~30 kg/m^2: seawater, salt flats).</summary>
        public float Salinity(int cell)
        {
            float na = Available(cell, Nutrient.Sodium);
            return na <= 0f ? 0f : Mathf.Clamp01((Mathf.Log10(na) + 0.52f) / 2f);
        }

        // ---------- Geometry ----------

        public bool InBounds(int x, int z) => x >= 0 && z >= 0 && x < size && z < size;

        public int CellOf(Vector2 worldXZ)
        {
            int x = Mathf.FloorToInt((worldXZ.x + Extent * 0.5f) / cellSize);
            int z = Mathf.FloorToInt((worldXZ.y + Extent * 0.5f) / cellSize);
            return InBounds(x, z) ? z * size + x : -1;
        }

        public Vector2 CellCenter(int c) =>
            new Vector2((c % size + 0.5f) * cellSize - Extent * 0.5f, (c / size + 0.5f) * cellSize - Extent * 0.5f);

        /// <summary>Top of whatever is in the cell: the water surface for water cells, otherwise the ground.</summary>
        public float SurfaceHeight(int c) => height[c] + waterDepth[c];

        /// <summary>Count of cells per top material, for summaries.</summary>
        public Dictionary<GroundType, int> CountTopMaterials()
        {
            var d = new Dictionary<GroundType, int>();
            for (int c = 0; c < CellCount; c++)
            {
                var t = TopMaterial(c).type;
                d.TryGetValue(t, out int k);
                d[t] = k + 1;
            }
            return d;
        }
    }
}
