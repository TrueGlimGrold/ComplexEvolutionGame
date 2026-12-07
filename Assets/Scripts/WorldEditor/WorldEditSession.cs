using System;
using System.Collections.Generic;
using System.Linq;
using Evolution.Organism;
using Evolution.Sim;
using Evolution.World;
using UnityEngine;

namespace Evolution.WorldEditing
{
    public enum EditTool { Select, Raise, Lower, Flatten, Smooth, PaintType, PaintNutrient, Water, Gas, Climate, CarveCave, FillCave }
    public enum PaintLayer { Surface, Bedrock, Water }
    public enum GasKind { Oxygen, CarbonDioxide }
    public enum ClimateValue { Temperature, Rainfall }

    /// <summary>
    /// Everything the World Editor can do to a design, without any drawing or UI (so it can be tested headless): make or
    /// open a design, edit cells with brushes or exact values, make cell types, carve caves, undo, save the design, save it
    /// as a biome, and make a new world from that biome to see what its copies look like.
    /// </summary>
    public class WorldEditSession
    {
        public WorldMap map;
        public CaveGrid caves;
        public List<CellTypeDef> customTypes = new List<CellTypeDef>();
        public string designName = "New Design", description = "";
        /// <summary>Changed since the last save.</summary>
        public bool dirty;
        /// <summary>Raised whenever cells change (the view rebuilds what it shows).</summary>
        public event Action Changed;

        public int Size => map.size;
        public int CellCount => map.CellCount;

        // ---------------- Making and opening designs ----------------

        /// <summary>A new design generated from a biome (its caves included), to start from.</summary>
        public static WorldEditSession FromBiome(Biome biome, int seed, int size)
        {
            var b = biome.Clone();
            b.settings.size = size;
            var s = new WorldEditSession { designName = b.name + " design", description = b.description };
            s.customTypes = b.cellTypes.Select(t => t.Clone()).ToList();
            s.map = WorldGenerator.Generate(b.settings, seed);
            s.caves = CavesFromGenerator(b.settings, seed, s.map);
            return s;
        }

        /// <summary>A flat new design: the same ground everywhere, ordinary climate, no water and no caves.</summary>
        public static WorldEditSession NewFlat(int size, GroundType bedrock, GroundType? surface, float height = 2f)
        {
            var ws = new WorldSettings
            {
                size = size, reliefMetres = 0.5f, oceanFraction = 0f, edgeFalloff = 0f, riverFraction = 0f, cliffs = 0f, canyons = 0f,
                peaks = 0f, caves = 0f, minVolcanoes = 0, maxVolcanoes = 0, lakeMinDepth = 0.1f,
                coldEdgeTemperature = 14f, warmEdgeTemperature = 16f, minRainfall = 900f, maxRainfall = 1000f,
            };
            var s = new WorldEditSession { designName = "New Design" };
            s.map = WorldGenerator.Generate(ws, 1);
            var m = s.map;
            int b = m.MaterialIndex(bedrock), sf = surface.HasValue ? m.MaterialIndex(surface.Value) : WorldMap.NoSurface;
            for (int c = 0; c < m.CellCount; c++)
            {
                m.height[c] = height; m.waterDepth[c] = 0f; m.water[c] = WorldMap.NoSurface; m.feature[c] = CellFeature.Land;
                m.bedrock[c] = (byte)b; m.surface[c] = (byte)sf; m.surfaceDepth[c] = surface.HasValue ? 0.6f : 0f;
            }
            m.seaLevel = 0f;
            WorldGenerator.RecomputeDerived(m);
            s.caves = EmptyCaves(m, 12f);
            return s;
        }

        public static WorldEditSession Open(string designName)
        {
            var d = BiomeDesign.Load(designName);
            if (d == null) return null;
            var s = new WorldEditSession { designName = d.name, description = d.description, customTypes = d.cellTypes.Select(t => t.Clone()).ToList() };
            s.map = d.ToMap();
            s.caves = d.Caves() ?? EmptyCaves(s.map, 12f);
            return s;
        }

        public static CaveGrid EmptyCaves(WorldMap m, float depth)
        {
            float lo = m.height.Min() - depth - 2f, hi = m.height.Max() + m.waterDepth.Max() + 4f;
            return new CaveGrid(m.size, Mathf.CeilToInt((hi - lo) / m.cellSize), lo, m.cellSize);
        }

        /// <summary>The generator's caves for this world (worked out by the simulation's cave carver), as a grid. The cave kinds are the library's unless <paramref name="kinds"/> is given.</summary>
        public static CaveGrid CavesFromGenerator(WorldSettings ws, int seed, WorldMap m, List<CaveKind> kinds = null)
        {
            kinds ??= CaveKindLibrary.All();
            float deepest = 0f; foreach (var kd in kinds) deepest = Mathf.Max(deepest, kd.depth);
            var grid = EmptyCaves(m, Mathf.Max(12f, deepest + 4f));
            if (ws.caves <= 0f || m.size % 32 != 0) return grid;
            var settings = new SimSettings { worldCells = m.size, cellSize = m.cellSize, worldOverride = ws, useGeneratedWorld = true, caveKinds = kinds };
            var sw = new SimWorld(settings, seed);
            sw.BuildAllCaves();
            foreach (var k in sw.Chunks)
            {
                var v = sw.Cave(k.index);
                if (v == null) continue;
                for (int y = 0; y < v.ny; y++)
                for (int z = 0; z < v.nz; z++)
                for (int x = 0; x < v.nx; x++)
                    if (v.Open(x, y, z) && v.Y(y) < m.height[(v.z0 + z) * m.size + v.x0 + x]) grid.Set(v.x0 + x, grid.LayerOf(v.Y(y)), v.z0 + z, true);   // cave air only, not the sky above
            }
            return grid;
        }

        // ---------------- Saving ----------------

        public BiomeDesign ToDesign()
        {
            var d = BiomeDesign.FromMap(map, caves, customTypes, designName);
            d.description = description;
            return d;
        }

        public string SaveDesign()
        {
            var d = ToDesign();
            string path = d.Save();
            designName = d.name;
            dirty = false;
            return path;
        }

        /// <summary>
        /// The biome this design stands for: its sky and climate settings, its cell types, and its makeup (so every world made
        /// from it has the same kinds of things in a new layout).
        /// </summary>
        public Biome MakeBiome(string biomeName, string biomeDescription = null)
        {
            var settings = map.settings.Clone();
            settings.makeup = null;
            settings.size = map.size;
            // Climate: the design's spread of temperatures and rain.
            var temps = map.temperature.OrderBy(t => t).ToArray();
            var rain = map.rainfall.OrderBy(r => r).ToArray();
            settings.coldEdgeTemperature = temps[(int)(0.05f * (temps.Length - 1))];
            settings.warmEdgeTemperature = Mathf.Max(settings.coldEdgeTemperature, temps[(int)(0.95f * (temps.Length - 1))]);
            settings.altitudeCooling = 0f;   // the design's temperatures already include its heights
            settings.minRainfall = rain[(int)(0.05f * (rain.Length - 1))];
            settings.maxRainfall = Mathf.Max(settings.minRainfall, rain[(int)(0.95f * (rain.Length - 1))]);
            var makeup = BiomeMakeup.Learn(map, caves);
            makeup.Prepare(settings);
            var used = new HashSet<string>(makeup.kinds.SelectMany(k => new[] { k.bedrock, k.surface, k.water }));
            var b = new Biome
            {
                name = biomeName, description = biomeDescription ?? description, settings = settings, makeup = makeup,
                cellTypes = customTypes.Where(t => used.Contains(t.name)).Select(t => t.Clone()).ToList(), design = designName,
            };
            b.Attach();
            return b;
        }

        /// <summary>Saves the design and a biome made from it. Returns the biome's file.</summary>
        public string SaveAsBiome(string biomeName, string biomeDescription = null)
        {
            SaveDesign();
            return BiomeLibrary.Save(MakeBiome(biomeName, biomeDescription));
        }

        /// <summary>A world from this design's biome, as a copy of it would be made in a game (new layout, same kinds of things).</summary>
        public WorldMap MakeInstance(int seed, out CaveGrid instanceCaves, List<CaveKind> onlyKinds = null)
        {
            var b = MakeBiome(designName + " (preview)");
            if (onlyKinds != null) b.settings.caves = Mathf.Max(b.settings.caves, 0.7f);   // a cave-kind preview: enough of them to see
            var map2 = WorldGenerator.Generate(b.settings, seed);
            instanceCaves = CavesFromGenerator(b.settings, seed, map2, onlyKinds);
            return map2;
        }

        // ---------------- Undo ----------------

        sealed class Snapshot
        {
            public float[] height, waterDepth, surfaceDepth, temperature, rainfall, soilWater, airOxygen, airCO2, available, release, lossRate;
            public byte[] bedrock, surface, water;
            public CellFeature[] feature;
            public bool[] caves;
            public float seaLevel;
        }

        readonly List<Snapshot> _undo = new List<Snapshot>(), _redo = new List<Snapshot>();
        public const int UndoSteps = 20;
        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;

        Snapshot Take() => new Snapshot
        {
            height = (float[])map.height.Clone(), waterDepth = (float[])map.waterDepth.Clone(), surfaceDepth = (float[])map.surfaceDepth.Clone(),
            temperature = (float[])map.temperature.Clone(), rainfall = (float[])map.rainfall.Clone(), soilWater = (float[])map.soilWater.Clone(),
            airOxygen = (float[])map.airOxygen.Clone(), airCO2 = (float[])map.airCO2.Clone(), available = (float[])map.available.Clone(),
            release = (float[])map.release.Clone(), lossRate = (float[])map.lossRate.Clone(),
            bedrock = (byte[])map.bedrock.Clone(), surface = (byte[])map.surface.Clone(), water = (byte[])map.water.Clone(),
            feature = (CellFeature[])map.feature.Clone(), caves = (bool[])caves.open.Clone(), seaLevel = map.seaLevel,
        };

        void Restore(Snapshot s)
        {
            Array.Copy(s.height, map.height, s.height.Length); Array.Copy(s.waterDepth, map.waterDepth, s.waterDepth.Length);
            Array.Copy(s.surfaceDepth, map.surfaceDepth, s.surfaceDepth.Length); Array.Copy(s.temperature, map.temperature, s.temperature.Length);
            Array.Copy(s.rainfall, map.rainfall, s.rainfall.Length); Array.Copy(s.soilWater, map.soilWater, s.soilWater.Length);
            Array.Copy(s.airOxygen, map.airOxygen, s.airOxygen.Length); Array.Copy(s.airCO2, map.airCO2, s.airCO2.Length);
            Array.Copy(s.available, map.available, s.available.Length); Array.Copy(s.release, map.release, s.release.Length);
            Array.Copy(s.lossRate, map.lossRate, s.lossRate.Length);
            Array.Copy(s.bedrock, map.bedrock, s.bedrock.Length); Array.Copy(s.surface, map.surface, s.surface.Length);
            Array.Copy(s.water, map.water, s.water.Length); Array.Copy(s.feature, map.feature, s.feature.Length);
            Array.Copy(s.caves, caves.open, s.caves.Length);
            map.seaLevel = s.seaLevel;
            WorldGenerator.RecomputeSlopes(map);
        }

        /// <summary>Call before a change (once per brush stroke or value edit), so it can be undone.</summary>
        public void BeginChange()
        {
            _undo.Add(Take());
            if (_undo.Count > UndoSteps) _undo.RemoveAt(0);
            _redo.Clear();
        }

        public bool Undo()
        {
            if (_undo.Count == 0) return false;
            _redo.Add(Take());
            Restore(_undo[_undo.Count - 1]); _undo.RemoveAt(_undo.Count - 1);
            Notify();
            return true;
        }

        public bool Redo()
        {
            if (_redo.Count == 0) return false;
            _undo.Add(Take());
            Restore(_redo[_redo.Count - 1]); _redo.RemoveAt(_redo.Count - 1);
            Notify();
            return true;
        }

        /// <summary>Goes up by one at every change (for things worked out from the design and cached).</summary>
        public int ChangeCount { get; private set; }
        public void Notify() { dirty = true; ChangeCount++; Changed?.Invoke(); }

        // ---------------- Brushes ----------------

        /// <summary>The cells within <paramref name="radius"/> cells of a centre cell, with a soft falloff weight 0..1.</summary>
        public IEnumerable<(int cell, float weight)> Brush(int centre, float radius)
        {
            if (centre < 0) yield break;
            int cx = centre % Size, cz = centre / Size, r = Mathf.CeilToInt(radius);
            for (int z = cz - r; z <= cz + r; z++)
            for (int x = cx - r; x <= cx + r; x++)
            {
                if (!map.InBounds(x, z)) continue;
                float d = Mathf.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz));
                if (d > radius + 0.01f) continue;
                float w = radius <= 0.5f ? 1f : Mathf.Clamp01(1.25f - d / radius);
                yield return (z * Size + x, Mathf.Min(1f, w));
            }
        }

        /// <summary>Raises (or with a negative amount lowers) the ground by up to <paramref name="metres"/> at the centre.</summary>
        public void Raise(int centre, float radius, float metres)
        {
            foreach (var (c, w) in Brush(centre, radius)) map.height[c] += metres * w;
            AfterShapeChange();
        }

        /// <summary>Moves the ground toward a height (full strength 1 = straight to it).</summary>
        public void Flatten(int centre, float radius, float targetHeight, float strength)
        {
            foreach (var (c, w) in Brush(centre, radius)) map.height[c] = Mathf.Lerp(map.height[c], targetHeight, Mathf.Clamp01(strength * Mathf.Min(1f, w * 2f)));
            AfterShapeChange();
        }

        /// <summary>Evens out bumps: each cell moves toward the mean of its neighbours.</summary>
        public void Smooth(int centre, float radius, float strength)
        {
            var cells = Brush(centre, radius).ToList();
            var next = new Dictionary<int, float>();
            foreach (var (c, w) in cells)
            {
                int x = c % Size, z = c / Size; float sum = 0f; int k = 0;
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (map.InBounds(x + dx, z + dz)) { sum += map.height[(z + dz) * Size + x + dx]; k++; }
                next[c] = Mathf.Lerp(map.height[c], sum / k, Mathf.Clamp01(strength * w));
            }
            foreach (var kv in next) map.height[kv.Key] = kv.Value;
            AfterShapeChange();
        }

        public void SetHeight(int cell, float h) { map.height[cell] = h; AfterShapeChange(); }

        void AfterShapeChange()
        {
            WorldGenerator.RecomputeSlopes(map);
            Notify();
        }

        /// <summary>Material number of a type by name (adding a designed type to the palette if it isn't there yet). -1 if unknown.</summary>
        public int MaterialIndex(string name)
        {
            for (int i = 0; i < map.materials.Length; i++) if (map.materials[i].Name == name) return i;
            var t = customTypes.FirstOrDefault(c => c.name == name);
            if (t == null || map.materials.Length >= 255) return -1;
            AddToPalette(t.ToMaterial());
            return map.materials.Length - 1;
        }

        void AddToPalette(GroundMaterial m)
        {
            var list = map.materials.ToList();
            list.Add(m);
            var bigger = new WorldMap(map.settings, map.seed, list.ToArray());
            CopyMap(map, bigger);
            map = bigger;
        }

        static void CopyMap(WorldMap a, WorldMap b)
        {
            b.seaLevel = a.seaLevel;
            Array.Copy(a.height, b.height, a.height.Length); Array.Copy(a.waterDepth, b.waterDepth, a.waterDepth.Length);
            Array.Copy(a.slope, b.slope, a.slope.Length); Array.Copy(a.flow, b.flow, a.flow.Length);
            Array.Copy(a.bedrock, b.bedrock, a.bedrock.Length); Array.Copy(a.surface, b.surface, a.surface.Length);
            Array.Copy(a.surfaceDepth, b.surfaceDepth, a.surfaceDepth.Length); Array.Copy(a.water, b.water, a.water.Length);
            Array.Copy(a.feature, b.feature, a.feature.Length); Array.Copy(a.temperature, b.temperature, a.temperature.Length);
            Array.Copy(a.rainfall, b.rainfall, a.rainfall.Length); Array.Copy(a.soilWater, b.soilWater, a.soilWater.Length);
            Array.Copy(a.airOxygen, b.airOxygen, a.airOxygen.Length); Array.Copy(a.airCO2, b.airCO2, a.airCO2.Length);
            Array.Copy(a.available, b.available, a.available.Length); Array.Copy(a.release, b.release, a.release.Length);
            Array.Copy(a.lossRate, b.lossRate, a.lossRate.Length);
        }

        /// <summary>
        /// Paints a cell type onto a layer. New ground brings its own chemistry: the painted cells' nutrient pools go to what
        /// the new material gives at rest. Painting "none" on the surface strips it to bare rock; on water, drains it.
        /// </summary>
        public void PaintType(int centre, float radius, PaintLayer layer, string typeName)
        {
            int mi = typeName == null ? WorldMap.NoSurface : MaterialIndex(typeName);
            if (typeName != null && mi < 0) return;
            var painted = new HashSet<int>();
            foreach (var (c, w) in Brush(centre, radius))
            {
                if (w < 0.35f) continue;
                switch (layer)
                {
                    case PaintLayer.Bedrock:
                        if (mi == WorldMap.NoSurface) continue;
                        if (map.materials[mi].IsWater) continue;
                        map.bedrock[c] = (byte)mi; break;
                    case PaintLayer.Surface:
                        if (mi != WorldMap.NoSurface && map.materials[mi].IsWater) continue;
                        map.surface[c] = (byte)mi;
                        map.surfaceDepth[c] = mi == WorldMap.NoSurface ? 0f : Mathf.Max(map.surfaceDepth[c], 0.5f);
                        break;
                    case PaintLayer.Water:
                        if (mi == WorldMap.NoSurface) { Drain(c); break; }
                        if (!map.materials[mi].IsWater) continue;
                        map.water[c] = (byte)mi;
                        if (map.waterDepth[c] <= 0f) map.waterDepth[c] = 1f;
                        map.feature[c] = map.materials[mi].type == GroundType.Seawater ? CellFeature.Ocean : CellFeature.Lake;
                        break;
                }
                painted.Add(c);
            }
            Rederive(painted);
            Notify();
        }

        void Drain(int c)
        {
            map.water[c] = WorldMap.NoSurface; map.waterDepth[c] = 0f;
            if (map.feature[c] == CellFeature.Ocean || map.feature[c] == CellFeature.Lake || map.feature[c] == CellFeature.River) map.feature[c] = CellFeature.Land;
        }

        /// <summary>Puts water on cells (or drains them with depth 0): its depth over the ground, and fresh or sea water.</summary>
        public void PaintWater(int centre, float radius, float depth, string waterType)
        {
            int mi = MaterialIndex(waterType ?? nameof(GroundType.FreshWater));
            var painted = new HashSet<int>();
            foreach (var (c, w) in Brush(centre, radius))
            {
                if (w < 0.35f) continue;
                if (depth <= 0f) Drain(c);
                else
                {
                    map.waterDepth[c] = depth;
                    if (mi >= 0 && map.materials[mi].IsWater) map.water[c] = (byte)mi;
                    else map.water[c] = (byte)map.MaterialIndex(GroundType.FreshWater);
                    map.feature[c] = map.Water(c).type == GroundType.Seawater ? CellFeature.Ocean : CellFeature.Lake;
                }
                painted.Add(c);
            }
            Rederive(painted);
            Notify();
        }

        /// <summary>Sets (or with <paramref name="multiply"/>, scales) a nutrient's pool in the brushed cells, kg per m².</summary>
        public void PaintNutrient(int centre, float radius, Nutrient n, float value, bool multiply)
        {
            int slot = GroundMaterialLibrary.SlotOf(n);
            if (slot < 0) return;
            foreach (var (c, w) in Brush(centre, radius))
            {
                int i = slot * CellCount + c;
                float target = multiply ? map.available[i] * value : value;
                SetPool(i, Mathf.Max(0f, Mathf.Lerp(map.available[i], target, w)));
            }
            Notify();
        }

        public void SetNutrient(int cell, Nutrient n, float kgPerM2)
        {
            int slot = GroundMaterialLibrary.SlotOf(n);
            if (slot < 0) return;
            SetPool(slot * CellCount + cell, Mathf.Max(0f, kgPerM2));
            Notify();
        }

        void SetPool(int i, float v) { map.available[i] = v; map.release[i] = v * map.lossRate[i]; }

        /// <summary>Sets the gas above the brushed cells, compared to ordinary air (1).</summary>
        public void PaintGas(int centre, float radius, GasKind gas, float value)
        {
            var arr = gas == GasKind.Oxygen ? map.airOxygen : map.airCO2;
            foreach (var (c, w) in Brush(centre, radius)) arr[c] = Mathf.Max(0f, Mathf.Lerp(arr[c], value, w));
            Notify();
        }

        /// <summary>Sets a cell's yearly mean temperature (°C) or rain (mm a year). Its soil water follows (step 176).</summary>
        public void PaintClimate(int centre, float radius, ClimateValue what, float value)
        {
            var arr = what == ClimateValue.Temperature ? map.temperature : map.rainfall;
            foreach (var (c, w) in Brush(centre, radius))
            {
                float near = WorldGenerator.NearWaterOf(map, c);
                float v = Mathf.Lerp(arr[c], value, w);
                arr[c] = what == ClimateValue.Temperature ? v : Mathf.Max(0f, v);
                map.soilWater[c] = WorldGenerator.SoilWaterFrom(map, c, near);
            }
            RederiveKeepPools();   // weathering and rain loss follow the climate; the pools stay
            Notify();
        }

        /// <summary>Shifts the whole map's temperature (adds) or rain (multiplies); the soil water follows.</summary>
        public void ShiftClimate(ClimateValue what, float by)
        {
            BeginChange();
            var arr = what == ClimateValue.Temperature ? map.temperature : map.rainfall;
            for (int c = 0; c < arr.Length; c++)
            {
                float near = WorldGenerator.NearWaterOf(map, c);
                arr[c] = what == ClimateValue.Temperature ? arr[c] + by : Mathf.Max(0f, arr[c] * by);
                map.soilWater[c] = WorldGenerator.SoilWaterFrom(map, c, near);
            }
            RederiveKeepPools();
            Notify();
        }

        /// <summary>Recomputes weathering and rain loss for every cell; the painted cells' pools go to their new resting level.</summary>
        void Rederive(HashSet<int> resetPools)
        {
            var keep = (float[])map.available.Clone();
            WorldGenerator.RecomputeDerived(map);
            int E = WorldMap.ElementCount;
            for (int c = 0; c < CellCount; c++)
            {
                if (resetPools.Contains(c)) continue;
                for (int e = 0; e < E; e++) SetPool(e * CellCount + c, keep[e * CellCount + c]);
            }
        }

        void RederiveKeepPools() => Rederive(new HashSet<int>());

        // ---------------- Caves ----------------

        /// <summary>
        /// Carves (or fills) a ball of cave: centred under <paramref name="centre"/> at <paramref name="depth"/> metres below the
        /// top of the ground there, <paramref name="radius"/> metres across. Carving near the surface opens a mouth; carving
        /// under a ledge leaves the rock above overhanging.
        /// </summary>
        public int Carve(int centre, float radius, float depth, bool fill = false)
        {
            if (centre < 0) return 0;
            int cx = centre % Size, cz = centre / Size;
            float cy = map.height[centre] - depth;
            int r = Mathf.CeilToInt(radius / caves.voxel), changed = 0;
            int ly = caves.LayerOf(cy);
            for (int y = ly - r; y <= ly + r; y++)
            for (int z = cz - r; z <= cz + r; z++)
            for (int x = cx - r; x <= cx + r; x++)
            {
                if (!caves.In(x, y, z)) continue;
                float dx = (x - cx) * caves.voxel, dz = (z - cz) * caves.voxel, dy = caves.Y(y) - cy;
                if (dx * dx + dy * dy + dz * dz > radius * radius + 0.01f) continue;
                int col = z * Size + x;
                if (!fill && caves.Y(y) > map.height[col]) continue;          // only rock can be carved
                if (!fill && map.IsWater(col)) continue;                       // never under open water
                if (caves.Open(x, y, z) == !fill) continue;
                caves.Set(x, y, z, !fill);
                changed++;
            }
            if (changed > 0) Notify();
            return changed;
        }

        /// <summary>Makes sure the cave grid still reaches deep and high enough after the ground was raised or lowered.</summary>
        public void FitCaves()
        {
            float lo = map.height.Min() - 14f, hi = map.height.Max() + map.waterDepth.Max() + 4f;
            if (lo >= caves.bottom && hi <= caves.bottom + caves.layers * caves.voxel) return;
            float bottom = Mathf.Min(lo, caves.bottom);
            int layers = Mathf.CeilToInt((Mathf.Max(hi, caves.bottom + caves.layers * caves.voxel) - bottom) / caves.voxel);
            var g = new CaveGrid(Size, layers, bottom, caves.voxel);
            int shift = Mathf.RoundToInt((caves.bottom - bottom) / caves.voxel);
            for (int y = 0; y < caves.layers; y++)
            for (int z = 0; z < Size; z++)
            for (int x = 0; x < Size; x++)
                if (caves.Open(x, y, z)) g.Set(x, y + shift, z, true);
            caves = g;
        }

        /// <summary>Open cave layers in a column below the ground, and whether the cave opens to the sky there.</summary>
        public int CaveLayersAt(int cell, out bool mouth)
        {
            int x = cell % Size, z = cell / Size, k = 0;
            for (int y = 0; y < caves.layers; y++) if (caves.Open(x, y, z) && caves.Y(y) < map.height[cell]) k++;
            mouth = caves.MouthAt(x, z, map.height[cell]);
            return k;
        }

        // ---------------- Cell types ----------------

        public CellTypeDef CustomType(string name) => customTypes.FirstOrDefault(t => t.name == name);

        /// <summary>A new designed cell type, copied from an existing material, with a name made from its values (unique in this design).</summary>
        public CellTypeDef NewTypeFrom(GroundMaterial from)
        {
            var t = CellTypeDef.From(from);
            t.name = UniqueName(CellTypeLibrary.SuggestName(t));
            customTypes.Add(t);
            return t;
        }

        public string UniqueName(string wanted)
        {
            string n = wanted; int k = 2;
            while (customTypes.Any(t => t.name == n) || Enum.GetNames(typeof(GroundType)).Contains(n)) n = $"{wanted} {k++}";
            return n;
        }

        /// <summary>Replaces one material by another in every cell that uses it (on any layer).</summary>
        public void ReplaceEverywhere(string fromName, string toName)
        {
            int from = -1;
            for (int i = 0; i < map.materials.Length; i++) if (map.materials[i].Name == fromName) { from = i; break; }
            int to = MaterialIndex(toName);
            if (from < 0 || to < 0) return;
            var painted = new HashSet<int>();
            for (int c = 0; c < CellCount; c++)
            {
                if (map.bedrock[c] == from) { map.bedrock[c] = (byte)to; painted.Add(c); }
                if (map.surface[c] == from) { map.surface[c] = (byte)to; painted.Add(c); }
                if (map.water[c] == from) { map.water[c] = (byte)to; painted.Add(c); }
            }
            Rederive(painted);
            Notify();
        }

        /// <summary>
        /// After a designed type's values changed: the palette's material is updated, and the cells made of it get the new
        /// chemistry (their pools go to its new resting level).
        /// </summary>
        public void TypeChanged(CellTypeDef t, bool renamedFrom = false, string oldName = null)
        {
            string match = oldName ?? t.name;
            var painted = new HashSet<int>();
            for (int i = 0; i < map.materials.Length; i++)
            {
                var m = map.materials[i];
                if (m.Name != match) continue;
                m.displayName = t.name; m.name = t.name; m.type = t.baseType; m.kind = t.Kind; m.color = t.color;
                m.density = t.density; m.hardness = t.hardness; m.porosity = t.porosity; m.permeability = t.permeability;
                m.weatheringRate = t.weatheringRate; m.retention = t.retention; m.content = new List<NutrientContent>(t.content);
                for (int c = 0; c < CellCount; c++)
                    if (map.bedrock[c] == i || map.surface[c] == i || map.water[c] == i) painted.Add(c);
            }
            if (painted.Count > 0) Rederive(painted);
            Notify();
        }

        // ---------------- Summary ----------------

        public string Summary()
        {
            int water = 0, sea = 0;
            for (int c = 0; c < CellCount; c++) if (map.IsWater(c)) { water++; if (map.Water(c).type == GroundType.Seawater) sea++; }
            int cave = caves.OpenCount();
            var kinds = new HashSet<string>();
            for (int c = 0; c < CellCount; c++) kinds.Add(map.Bedrock(c).Name + "/" + (map.Surface(c)?.Name ?? "-"));
            return $"{Size}×{Size} cells, heights {map.height.Min():0.0}–{map.height.Max():0.0} m, water {water} cells ({sea} sea), " +
                   $"{kinds.Count} ground kinds, {customTypes.Count} designed types, {cave} m³ of cave";
        }
    }
}
