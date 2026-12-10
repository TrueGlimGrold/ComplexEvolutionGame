using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evolution.Sim
{
    /// <summary>
    /// Draws the simulation's ground and water (roadmap steps 119-121):
    /// <list type="bullet">
    /// <item>The ground: a quad the size of the world with one texel per cell, drawn by the Evolution/Ground shader. In the
    /// natural view the colour comes from <see cref="GroundLook"/> (soil type, grass, dry gold, salt; snow in alpha); the
    /// other views show the soil's water, temperature, a nutrient or the light.</item>
    /// <item>The water: a mesh over the open-water cells (Evolution/Water shader) with the depth, the shore and ice in its
    /// vertex colours. Ponds freeze over below -3 C, rivers below -8 C.</item>
    /// </list>
    /// </summary>
    public class GroundViews
    {
        readonly EvolutionSim _sim;
        readonly GameObject _ground, _water;
        readonly Texture2D _tex;
        readonly Color[] _px;
        readonly Material _groundMat, _waterMat;
        Mesh _waterMesh;
        readonly List<Mesh> _groundMeshes = new List<Mesh>();
        Color[] _waterColors;
        float[] _cornerDepth, _cornerShore;
        int[] _cornerIndex;           // corner grid index -> vertex index (-1 = unused)
        bool[] _frozen;
        int _frozenCount = -1;

        public EvolutionSimulation.GroundView PaintedView { get; private set; } = (EvolutionSimulation.GroundView)(-1);
        public float PaintedDay { get; private set; } = -999f;
        public int WaterCells { get; private set; }
        public int FrozenCells { get; private set; }
        float _paintedAt = -999f;

        public GroundViews(Transform parent, EvolutionSim sim)
        {
            _sim = sim;
            var w = sim.world;
            _tex = new Texture2D(w.size, w.size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave, name = "Ground cells"
            };
            _px = new Color[w.CellCount];

            _ground = new GameObject("World Soil") { hideFlags = HideFlags.DontSave };
            _ground.transform.SetParent(parent, false);
            _ground.transform.position = new Vector3(0f, 0.01f, 0f);
            var sh = Shader.Find("Evolution/Ground") ?? Shader.Find("Standard");
            _groundMat = new Material(sh) { hideFlags = HideFlags.DontSave, mainTexture = _tex, name = "Ground (runtime)" };
            if (sh.name == "Standard") _groundMat.SetFloat("_Glossiness", 0.05f);
            BuildGround();
            BuildCaves();

            var wsh = Shader.Find("Evolution/Water");
            if (wsh != null)
            {
                _waterMat = new Material(wsh) { hideFlags = HideFlags.DontSave, name = "Water (runtime)" };
                _water = new GameObject("Water") { hideFlags = HideFlags.DontSave };
                _water.transform.SetParent(parent, false);
                _water.transform.position = new Vector3(0f, 0.06f, 0f);
                BuildWater();
                if (_waterMesh != null)
                {
                    _water.AddComponent<MeshFilter>().sharedMesh = _waterMesh;
                    var wr = _water.AddComponent<MeshRenderer>();
                    wr.sharedMaterial = _waterMat;
                    wr.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
        }

        /// <summary>
        /// The ground with its relief (Phase 17): one mesh per chunk, a vertex at every cell corner at the mean height of the
        /// cells around it (lake beds and the sea floor under water), the cell texture stretched over the whole world.
        /// </summary>
        void BuildGround()
        {
            var w = _sim.world;
            int size = w.size, cw = size + 1;
            float cs = w.cellSize, half = w.extent * 0.5f;
            var corner = new float[cw * cw];
            for (int z = 0; z <= size; z++)
            for (int x = 0; x <= size; x++)
            {
                float sum = 0f; int k = 0;
                for (int dz = -1; dz <= 0; dz++)
                for (int dx = -1; dx <= 0; dx++)
                {
                    int cx = x + dx, cz = z + dz;
                    if (cx < 0 || cz < 0 || cx >= size || cz >= size) continue;
                    int c = cz * size + cx;
                    sum += w.map != null ? w.map.height[c] : w.height[c];
                    k++;
                }
                corner[z * cw + x] = k > 0 ? sum / k : 0f;
            }
            foreach (var ch in w.Chunks)
            {
                int vx = ch.cellsX + 1, vz = ch.cellsZ + 1;
                var verts = new Vector3[vx * vz];
                var uv = new Vector2[verts.Length];
                for (int z = 0; z < vz; z++)
                for (int x = 0; x < vx; x++)
                {
                    int gx = ch.x0 + x, gz = ch.z0 + z;
                    verts[z * vx + x] = new Vector3(gx * cs - half, corner[gz * cw + gx], gz * cs - half);
                    uv[z * vx + x] = new Vector2((float)gx / size, (float)gz / size);
                }
                var tris = new int[ch.cellsX * ch.cellsZ * 6];
                int t = 0;
                for (int z = 0; z < ch.cellsZ; z++)
                for (int x = 0; x < ch.cellsX; x++)
                {
                    if (w.IsCaveMouth((ch.z0 + z) * size + ch.x0 + x)) continue;   // a hole: the cave opens here (step 167)
                    int a = z * vx + x, b = a + 1, c = a + vx + 1, d = a + vx;
                    tris[t++] = a; tris[t++] = d; tris[t++] = b;
                    tris[t++] = b; tris[t++] = d; tris[t++] = c;
                }
                var mesh = new Mesh { name = $"Ground {ch}", hideFlags = HideFlags.DontSave, indexFormat = verts.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                if (t < tris.Length) System.Array.Resize(ref tris, t);
                mesh.vertices = verts; mesh.uv = uv; mesh.triangles = tris;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                _groundMeshes.Add(mesh);
                var go = new GameObject($"Ground {ch}") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(_ground.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = _groundMat;
            }
        }

        /// <summary>The caves (step 167): a mesh per chunk that has any, in dark rock, under the ground.</summary>
        void BuildCaves()
        {
            var w = _sim.world;
            Material rock = null;
            foreach (var ch in w.Chunks)
            {
                var v = w.Cave(ch.index);
                if (v == null) continue;
                var mesh = CaveMesh.Build(w, v);
                if (mesh == null) continue;
                rock ??= new Material(Shader.Find("Evolution/Cave") ?? Shader.Find("Standard")) { hideFlags = HideFlags.DontSave, name = "Cave rock (runtime)" };
                _groundMeshes.Add(mesh);
                var go = new GameObject($"Caves {ch}") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(_ground.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = rock;
                _caveMat = rock;
            }
        }
        Material _caveMat;

        public Texture2D Texture => _tex;
        public GameObject GroundObject => _ground;

        /// <summary>Repaints if the view changed or time moved on (the natural view at most twice a second, as the day turns).</summary>
        public void Refresh(EvolutionSimulation.GroundView view, SimSettings s, bool force = false)
        {
            float day = _sim.Day, now = Time.realtimeSinceStartup;
            bool stale = force || view != PaintedView
                         || (view == EvolutionSimulation.GroundView.LightNow && Mathf.Abs(day - PaintedDay) > 0.01f)
                         || (view == EvolutionSimulation.GroundView.Natural && Mathf.Abs(day - PaintedDay) >= 1f && now - _paintedAt > 0.5f)
                         || (view != EvolutionSimulation.GroundView.Soil && view != EvolutionSimulation.GroundView.Natural && Mathf.Abs(day - PaintedDay) >= 10f)
                         || ((view == EvolutionSimulation.GroundView.Rain || view == EvolutionSimulation.GroundView.Species) && Mathf.Abs(day - PaintedDay) >= 1f);   // step 246: daily
            if (!stale) return;
            Paint(view, s);
            _paintedAt = now;
        }

        /// <summary>
        /// Step 243: open water in the colour of its own material, paler where it is shallow, exactly as the World Editor draws
        /// it (the fixed blues only where a world has no materials).
        /// </summary>
        static Color WaterColour(SimWorld w, int i, Color shallow, Color sea)
        {
            var m = w.map;
            var mat = m != null && i < m.CellCount ? m.Water(i) : null;
            if (mat == null) return w.wadeable[i] ? shallow : sea;
            var c = Color.Lerp(mat.color, Color.white, Mathf.Clamp01(0.4f - m.waterDepth[i] * 0.05f));
            c.a = 1f;
            return c;
        }

        /// <summary>Step 246: the species with most bodies in each cell (-1: none), from where the bodies are now.</summary>
        int[] SpeciesByCell()
        {
            var w = _sim.world;
            var best = new int[w.CellCount];
            for (int i = 0; i < best.Length; i++) best[i] = -1;
            var pop = _sim.creatures;
            if (pop == null) return best;
            var counts = new Dictionary<long, int>();
            var top = new int[best.Length];
            foreach (var c in pop.creatures)
            {
                if (c.dead) continue;
                int cell = w.CellOf(c.pos);
                if (cell < 0 || cell >= best.Length) continue;
                int sp = pop.SpeciesOf(c.form)?.id ?? 0;
                long key = (long)cell << 32 | (uint)sp;
                counts.TryGetValue(key, out int n); counts[key] = ++n;
                if (n > top[cell]) { top[cell] = n; best[cell] = sp; }
            }
            return best;
        }

        /// <summary>A steady, bright colour for a species (the same species, the same colour, every time).</summary>
        public static Color SpeciesColor(int id)
        {
            float h = Mathf.Repeat(id * 0.6180339f, 1f);
            return Color.HSVToRGB(h, 0.75f, 0.9f);
        }

        /// <summary>Recolours the ground for a view (and freezes or thaws the water).</summary>
        public void Paint(EvolutionSimulation.GroundView view, SimSettings s)
        {
            var w = _sim.world;
            float day = _sim.Day;
            Color dry = new Color(0.66f, 0.62f, 0.38f), wet = new Color(0.30f, 0.46f, 0.20f), toxic = new Color(0.62f, 0.60f, 0.58f);
            Color sea = new Color(0.16f, 0.32f, 0.55f), shallow = new Color(0.30f, 0.50f, 0.66f), ice = new Color(0.90f, 0.93f, 0.97f);
            // Step 246: every ground nutrient has its view (found by name).
            int nut = System.Array.FindIndex(Creatures.Soil.Nutrients, n => n.ToString() == view.ToString());
            int[] speciesAt = view == EvolutionSimulation.GroundView.Species ? SpeciesByCell() : null;
            var soil = view == EvolutionSimulation.GroundView.Natural ? w.SoilColours : null;
            bool water = _waterMesh != null;
            for (int i = 0; i < _px.Length; i++)
            {
                Color c;
                if (view == EvolutionSimulation.GroundView.Natural)
                {
                    c = GroundLook.Natural(w, s, soil[i], i, day, out float snow);
                    if (!water && w.openWater[i]) c = WaterColour(w, i, shallow, sea);   // step 243: as the World Editor draws it
                    c.a = snow;
                    _px[i] = c;
                    continue;
                }
                if (w.openWater[i]) c = water ? GroundLook.RiverBed : w.wadeable[i] ? shallow : sea;
                else if (w.blocked[i]) c = ice;
                else switch (view)
                {
                    case EvolutionSimulation.GroundView.Temperature:
                        c = EvolutionSimulation.TemperatureColor(w.Temperature(i, day));
                        break;
                    case EvolutionSimulation.GroundView.Rain:
                        // Step 246: today's rain: dry ground pale, up to 20 mm a day deep blue.
                        c = Color.Lerp(new Color(0.85f, 0.82f, 0.72f), new Color(0.10f, 0.25f, 0.75f), Mathf.Clamp01(w.RainToday(i, day) / 20f));
                        break;
                    case EvolutionSimulation.GroundView.Species:
                        // Step 246: the species with most bodies in each cell, each its own colour; grey where none lives.
                        c = speciesAt[i] < 0 ? new Color(0.35f, 0.35f, 0.35f) : SpeciesColor(speciesAt[i]);
                        break;
                    case EvolutionSimulation.GroundView.LightNow:
                        float l = Mathf.Clamp01(w.LightNow(i, day) / 3f);
                        c = Color.Lerp(new Color(0.03f, 0.03f, 0.08f), new Color(1f, 0.93f, 0.6f), l);
                        break;
                    default:
                        if (nut >= 0)
                        {
                            // 0 = none (pale), 1 = rich soil (deep green), up to 3x (dark).
                            float f = w.Available(i, Creatures.Soil.Nutrients[nut]) / World.WorldMap.RichSoilLevel(Creatures.Soil.Nutrients[nut]);
                            c = f < 1f ? Color.Lerp(new Color(0.85f, 0.80f, 0.68f), new Color(0.25f, 0.55f, 0.20f), f)
                                       : Color.Lerp(new Color(0.25f, 0.55f, 0.20f), new Color(0.05f, 0.25f, 0.10f), Mathf.Clamp01((f - 1f) / 2f));
                            break;
                        }
                        float wetness = Mathf.InverseLerp(s.waterRange.x, s.waterRange.y, w.water[i]);
                        c = Color.Lerp(Color.Lerp(dry, wet, wetness), toxic, w.toxicity[i] * 0.85f);
                        c *= Mathf.Lerp(0.75f, 1.2f, Mathf.InverseLerp(0.6f, 1.4f, w.lightFactor[i]));   // hill shading
                        break;
                }
                c.a = 0f;   // no snow in the data views
                _px[i] = c;
            }
            _tex.SetPixels(_px);
            _tex.Apply();
            PaintedView = view;
            PaintedDay = day;
            UpdateIce(day);
        }

        // ---------------- Water ----------------

        void BuildWater()
        {
            var w = _sim.world;
            int size = w.size, n = w.CellCount, cw = size + 1;
            WaterCells = 0;
            for (int i = 0; i < n; i++) if (w.openWater[i]) WaterCells++;
            if (WaterCells == 0) return;

            // Corners shared by neighbouring water cells, so depth and shore blend smoothly across the surface.
            _cornerIndex = new int[cw * cw];
            for (int i = 0; i < _cornerIndex.Length; i++) _cornerIndex[i] = -1;
            var verts = new List<Vector3>();
            var tris = new List<int>(WaterCells * 6);
            float cs = w.cellSize, half = w.extent * 0.5f;
            int Corner(int x, int z)
            {
                int k = z * cw + x;
                if (_cornerIndex[k] < 0) { _cornerIndex[k] = verts.Count; verts.Add(new Vector3(x * cs - half, WaterCornerHeight(x, z), z * cs - half)); }
                return _cornerIndex[k];
            }
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                if (!w.openWater[z * size + x]) continue;
                int a = Corner(x, z), b = Corner(x + 1, z), c = Corner(x + 1, z + 1), d = Corner(x, z + 1);
                tris.Add(a); tris.Add(d); tris.Add(b);
                tris.Add(b); tris.Add(d); tris.Add(c);
            }

            // Per corner: how deep (average of the water cells touching it) and how near the shore (share of land cells).
            _cornerDepth = new float[verts.Count];
            _cornerShore = new float[verts.Count];
            var m = w.map;
            for (int z = 0; z <= size; z++)
            for (int x = 0; x <= size; x++)
            {
                int v = _cornerIndex[z * cw + x];
                if (v < 0) continue;
                float depth = 0f; int waterN = 0, landN = 0;
                for (int dz = -1; dz <= 0; dz++)
                for (int dx = -1; dx <= 0; dx++)
                {
                    int cx = x + dx, cz = z + dz;
                    if (cx < 0 || cz < 0 || cx >= size || cz >= size) continue;
                    int cell = cz * size + cx;
                    if (!w.openWater[cell]) { landN++; continue; }
                    waterN++;
                    float dd = m != null ? Mathf.Clamp01(m.waterDepth[cell] / 2.5f) : (w.wadeable[cell] ? 0.15f : 0.75f);
                    if (w.wadeable[cell]) dd = Mathf.Min(dd, 0.3f);
                    depth += dd;
                }
                _cornerDepth[v] = waterN > 0 ? depth / waterN : 0f;
                _cornerShore[v] = landN > 0 ? Mathf.Clamp01(0.5f + landN * 0.25f) : 0f;
                if (landN > 0) _cornerDepth[v] *= 0.4f;   // shallow at the edge
            }
            _waterColors = new Color[verts.Count];
            for (int v = 0; v < verts.Count; v++) _waterColors[v] = new Color(_cornerDepth[v], _cornerShore[v], 0f, 1f);

            _waterMesh = new Mesh { name = "Water", hideFlags = HideFlags.DontSave, indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            _waterMesh.SetVertices(verts);
            _waterMesh.SetTriangles(tris, 0);
            var normals = new Vector3[verts.Count];
            var tangents = new Vector4[verts.Count];
            for (int v = 0; v < verts.Count; v++) { normals[v] = Vector3.up; tangents[v] = new Vector4(1f, 0f, 0f, 1f); }
            _waterMesh.normals = normals;
            _waterMesh.tangents = tangents;
            _waterMesh.colors = _waterColors;
            _waterMesh.RecalculateBounds();
            _frozen = new bool[n];
        }

        /// <summary>The water surface at a cell corner: the mean surface of the water cells around it (Phase 17: water has a height).</summary>
        float WaterCornerHeight(int x, int z)
        {
            var w = _sim.world;
            int size = w.size;
            float sum = 0f; int k = 0;
            for (int dz = -1; dz <= 0; dz++)
            for (int dx = -1; dx <= 0; dx++)
            {
                int cx = x + dx, cz = z + dz;
                if (cx < 0 || cz < 0 || cx >= size || cz >= size) continue;
                int c = cz * size + cx;
                if (!w.openWater[c]) continue;
                sum += w.height[c]; k++;
            }
            return k > 0 ? sum / k : 0f;
        }

        /// <summary>Freezes ponds below -3 C and rivers below -8 C (today's temperature); thaws them again.</summary>
        void UpdateIce(float day)
        {
            if (_waterMesh == null) return;
            var w = _sim.world;
            int size = w.size, cw = size + 1, count = 0;
            bool changed = false;
            for (int i = 0; i < w.CellCount; i++)
            {
                if (!w.openWater[i]) continue;
                bool river = w.map != null && w.map.feature[i] == World.CellFeature.River;
                bool f = w.Temperature(i, day) < (river ? -8f : -3f);
                if (f) count++;
                if (f != _frozen[i]) { _frozen[i] = f; changed = true; }
            }
            FrozenCells = count;
            if (!changed && count == _frozenCount) return;
            _frozenCount = count;
            for (int z = 0; z <= size; z++)
            for (int x = 0; x <= size; x++)
            {
                int v = _cornerIndex[z * cw + x];
                if (v < 0) continue;
                int frozenN = 0, waterN = 0;
                for (int dz = -1; dz <= 0; dz++)
                for (int dx = -1; dx <= 0; dx++)
                {
                    int cx = x + dx, cz = z + dz;
                    if (cx < 0 || cz < 0 || cx >= size || cz >= size) continue;
                    int cell = cz * size + cx;
                    if (!w.openWater[cell]) continue;
                    waterN++;
                    if (_frozen[cell]) frozenN++;
                }
                _waterColors[v].b = waterN > 0 ? frozenN / (float)waterN : 0f;
            }
            _waterMesh.colors = _waterColors;
        }

        public void SetVisible(bool on)
        {
            if (_ground != null) _ground.SetActive(on);
            if (_water != null) _water.SetActive(on);
        }

        public void Clear()
        {
            Kill(_ground); Kill(_water); Kill(_tex); Kill(_groundMat); Kill(_caveMat); Kill(_waterMat); foreach (var gm in _groundMeshes) Kill(gm); _groundMeshes.Clear(); Kill(_waterMesh);
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }
    }
}
