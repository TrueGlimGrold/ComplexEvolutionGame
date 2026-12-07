using System.Collections.Generic;
using Evolution.Tree;
using Evolution.Viewing;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Draws the simulated trees with GPU instancing (roadmap steps 104 and 105); there are no GameObjects per tree.
    /// <list type="bullet">
    /// <item>Near the camera (within <see cref="detailDistance"/>) a tree uses its full meshes, built once per (variant, life
    /// stage) and shared: every tree of that variant and stage is drawn in one call per layer (roots, bark, leaves).</item>
    /// <item>Further away it is an impostor: one shared trunk (cylinder) and crown (sphere), stretched to the tree's height,
    /// trunk and crown sizes, all distant trees in a handful of calls.</item>
    /// <item>Trees outside the camera's view or beyond <see cref="drawDistance"/> are skipped.</item>
    /// </list>
    /// Each tree keeps its own tint per instance: autumn colours as elders wear down and with the seasons, paler when
    /// sick, darker bark for denser wood. (Leaves no longer carry their line's colour, 2026-12-07.) The instance lists are rebuilt when the trees change or the camera moves, and drawn
    /// every frame.
    /// </summary>
    public class TreeViews
    {
        class Cached { public readonly Mesh[] meshes = new Mesh[3]; public InstanceBatch batch = new InstanceBatch(3); public int seenBuild; }

        readonly Material[] _materials = new Material[3];
        readonly Material _impostorBark, _impostorLeaves;
        readonly Color[] _baseColors = new Color[3];
        readonly Dictionary<long, Cached> _cache = new Dictionary<long, Cached>();
        readonly List<long> _stale = new List<long>();
        // Impostors near enough to cast shadows, and the rest (beyond the shadow distance) drawn without shadow casting.
        readonly InstanceBatch _trunks = new InstanceBatch(1), _crowns = new InstanceBatch(1), _trunksFar = new InstanceBatch(1), _crownsFar = new InstanceBatch(1);
        readonly Plane[] _planes = new Plane[6];
        static readonly Color Autumn = new Color(0.62f, 0.40f, 0.14f);
        static readonly Color Sick = new Color(0.45f, 0.40f, 0.22f);
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly Color ImpostorShade = new Color(0.78f, 0.78f, 0.78f, 1f);

        /// <summary>Metres from the camera within which trees use their full meshes.</summary>
        public float detailDistance = 90f;
        /// <summary>Metres beyond which trees are not drawn.</summary>
        public float drawDistance = 1500f;

        int _build, _lastTreeCount = -1;
        float _lastDay = -1f;
        Vector3 _lastCamPos;
        Quaternion _lastCamRot;
        float _lastDetail = -1f;
        int _framesSinceBuild;

        public int NearCount { get; private set; }
        public int FarCount { get; private set; }
        public int MeshCount => _cache.Count;
        public int DrawCalls { get; private set; }

        public TreeViews(Transform parent, Material roots, Material bark, Material leaves)
        {
            var src = new[] { roots, bark, leaves };
            for (int i = 0; i < 3; i++)
            {
                _materials[i] = Instancing.InstancedCopy(src[i]);
                _baseColors[i] = src[i] != null && src[i].HasProperty(ColorId) ? src[i].GetColor(ColorId) : Color.white;
            }
            _impostorBark = Instancing.InstancedCopy(bark, true);
            _impostorLeaves = Instancing.InstancedCopy(leaves, true);
        }

        /// <summary>Rebuilds the instance lists if anything changed, then draws (call once per frame).</summary>
        public void Sync(EvolutionSim sim, Camera cam = null)
        {
            Prepare(sim, cam);
            Draw(null);
        }

        /// <summary>Rebuilds the instance lists for <paramref name="cam"/> if the trees changed or the camera moved (no drawing).</summary>
        public void Prepare(EvolutionSim sim, Camera cam)
        {
            cam ??= Camera.main;
            bool moved = cam != null && ((cam.transform.position - _lastCamPos).sqrMagnitude > 1f || Quaternion.Angle(cam.transform.rotation, _lastCamRot) > 1.5f);
            bool changed = sim.trees.Count != _lastTreeCount || Mathf.Abs(sim.day - _lastDay) > 1e-3f || _lastDetail != detailDistance;
            if (moved || changed || ++_framesSinceBuild > 30) Rebuild(sim, cam);
        }

        void Rebuild(EvolutionSim sim, Camera cam)
        {
            _build++;
            _framesSinceBuild = 0;
            _lastTreeCount = sim.trees.Count; _lastDay = sim.day; _lastDetail = detailDistance;
            Vector3 camPos = Vector3.zero;
            bool cull = cam != null;
            if (cull)
            {
                camPos = cam.transform.position;
                _lastCamPos = camPos; _lastCamRot = cam.transform.rotation;
                GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            }
            foreach (var c in _cache.Values) c.batch.Clear();
            _trunks.Clear(); _crowns.Clear(); _trunksFar.Clear(); _crownsFar.Clear();
            NearCount = 0; FarCount = 0;
            float near2 = detailDistance * detailDistance, far2 = drawDistance * drawDistance;
            float shadowR = Mathf.Min(QualitySettings.shadowDistance, detailDistance * 1.5f);   // simple trees further out cast no shadows
            float shadow2 = shadowR * shadowR;
            foreach (var t in sim.trees)
            {
                var b = t.body;
                var basePos = sim.world.At(t.pos);
                float r = Mathf.Max(b.crownRadius, b.rootRadius * 0.5f) + 0.5f;
                var mid = basePos + Vector3.up * (b.canopyHeight * 0.5f);
                float d2 = cull ? (mid - camPos).sqrMagnitude : 0f;
                if (cull && (d2 > far2 || !Instancing.Visible(_planes, mid, Mathf.Max(r, b.canopyHeight * 0.6f)))) continue;
                Tints(t, sim, out Color root, out Color bark, out Color leaf);
                if (d2 <= near2)
                {
                    int stageIdx = Mathf.Min((int)t.stage, 2);
                    long key = ((long)t.variant.id << 2) | (uint)stageIdx;
                    var c = Acquire(key, t.variant, stageIdx);
                    c.seenBuild = _build;
                    c.batch.Add(Matrix4x4.TRS(basePos, Quaternion.Euler(0f, t.yaw, 0f), Vector3.one), root, bark, leaf);
                    NearCount++;
                }
                else
                {
                    // Impostor: trunk from the ground to the top of the tree, crown from the lowest leaves to the top.
                    float h = Mathf.Max(0.3f, b.height);
                    float stem = Mathf.Max(0.05f, b.stemRadius * 2f);
                    var trunk = Matrix4x4.TRS(basePos + Vector3.up * (h * 0.5f), Quaternion.identity, new Vector3(stem, h * 0.5f, stem));
                    float low = Mathf.Clamp(b.lowestLeaf, 0f, h * 0.9f);
                    float crownH = Mathf.Max(0.3f, h - low);
                    Vector2 cc = t.CrownCenter;
                    var crown = Matrix4x4.TRS(new Vector3(cc.x, basePos.y + low + crownH * 0.5f, cc.y), Quaternion.Euler(0f, t.yaw, 0f),
                                              new Vector3(b.crownRadius * 2f, crownH, b.crownRadius * 2f));
                    bool shadow = d2 <= shadow2;
                    // (the full meshes carry darker vertex colours: darken the plain impostors to match)
                    (shadow ? _trunks : _trunksFar).Add(trunk, bark * ImpostorShade);
                    (shadow ? _crowns : _crownsFar).Add(crown, leaf * ImpostorShade);
                    FarCount++;
                }
            }
            // Meshes no tree near the camera uses any more are freed (rebuilt if the camera comes back).
            _stale.Clear();
            foreach (var kv in _cache) if (kv.Value.seenBuild != _build) _stale.Add(kv.Key);
            foreach (var k in _stale) { foreach (var m in _cache[k].meshes) Instancing.Kill(m); _cache.Remove(k); }
        }

        /// <summary>Draws the current instance lists (for every camera, or only <paramref name="camera"/>).</summary>
        public void Draw(Camera camera)
        {
            int calls = 0;
            foreach (var c in _cache.Values)
            {
                if (c.batch.Count == 0) continue;
                for (int l = 0; l < 3; l++) c.batch.Draw(l, c.meshes[l], 0, _materials[l], camera);
                calls += 3 * ((c.batch.Count + InstanceBatch.Block - 1) / InstanceBatch.Block);
            }
            _trunks.Draw(0, Instancing.Cylinder, 0, _impostorBark, camera);
            _crowns.Draw(0, Instancing.Sphere, 0, _impostorLeaves, camera);
            _trunksFar.Draw(0, Instancing.Cylinder, 0, _impostorBark, camera, false);
            _crownsFar.Draw(0, Instancing.Sphere, 0, _impostorLeaves, camera, false);
            calls += 2 * ((_trunks.Count + InstanceBatch.Block - 1) / InstanceBatch.Block + (_trunksFar.Count + InstanceBatch.Block - 1) / InstanceBatch.Block);
            DrawCalls = calls;
        }

        /// <summary>Turns the seasons on the leaves (roadmap step 121): autumn colours, dull winter crowns, fresh spring green, snow.</summary>
        public bool seasons = true;

        static readonly Color AutumnRed = new Color(0.72f, 0.20f, 0.08f), AutumnOrange = new Color(0.86f, 0.46f, 0.10f), AutumnYellow = new Color(0.85f, 0.72f, 0.18f);
        static readonly Color WinterDull = new Color(0.36f, 0.34f, 0.22f), SpringGreen = new Color(0.52f, 0.76f, 0.26f);

        /// <summary>A leaf colour for the time of year at this tree (cold places turn in autumn; the tropics stay green).</summary>
        public static Color SeasonLeaf(Color leaf, int treeId, float day, float meanTemperature, float snow)
        {
            float d = Mathf.Repeat(day, 360f);
            float cold = Mathf.InverseLerp(24f, 8f, meanTemperature);   // how much this place has seasons the leaves notice
            float autumn = Mathf.Clamp01(1f - Mathf.Abs(d - 280f) / 50f) * cold;
            float winter = Mathf.Clamp01(1f - Mathf.Min(Mathf.Abs(d - 360f), d) / 50f) * cold;
            float spring = Mathf.Clamp01(1f - Mathf.Abs(d - 115f) / 35f);
            float k = Mathf.Repeat(treeId * 0.618034f, 1f);
            Color fall = k < 0.33f ? AutumnRed : k < 0.66f ? AutumnOrange : AutumnYellow;
            leaf = Color.Lerp(leaf, fall, autumn * 0.8f);
            leaf = Color.Lerp(leaf, WinterDull, winter * 0.55f);
            leaf = Color.Lerp(leaf, SpringGreen, spring * 0.35f);
            leaf = Color.Lerp(leaf, GroundLook.SnowWhite, snow * 0.6f);
            return leaf;
        }

        void Tints(SimTree t, EvolutionSim sim, out Color root, out Color bark, out Color leaf)
        {
            var dna = t.variant.dna;
            leaf = _baseColors[2];   // (2026-12-07) only the outer layer's colour may change: leaves no longer carry their line's colour
            if (t.stage == LifeStage.Elder) leaf = Color.Lerp(leaf, Autumn, (1f - t.vigor) * 0.85f);
            leaf = Color.Lerp(leaf, Sick, (1f - t.health) * 0.5f);
            float snow = 0f;
            if (seasons && sim != null)
            {
                int cell = sim.world.CellOf(t.pos);
                if (cell >= 0)
                {
                    snow = GroundLook.Snow(sim.world, sim.settings, cell, sim.Day);
                    leaf = SeasonLeaf(leaf, t.id, sim.Day, sim.world.temperature[cell], snow);
                }
            }
            float barkShade = dna != null ? Mathf.Lerp(1.2f, 0.65f, Mathf.InverseLerp(300f, 1500f, dna.bark.density)) : 1f;
            bark = Color.Lerp(_baseColors[1] * barkShade, GroundLook.SnowWhite, snow * 0.25f);
            float rootShade = dna != null ? Mathf.Lerp(1.2f, 0.65f, Mathf.InverseLerp(400f, 1800f, dna.roots.density)) : 1f;
            root = _baseColors[0] * rootShade;
            leaf.a = bark.a = root.a = 1f;
        }

        Cached Acquire(long key, Variant variant, int stageIdx)
        {
            if (_cache.TryGetValue(key, out var c)) return c;
            c = new Cached();
            var skel = variant.bodies[stageIdx].skeleton;
            int seed = variant.dna.genome.seed;
            c.meshes[0] = TreeMeshBuilder.BuildTubes(skel, TreeLayer.Roots, seed);
            c.meshes[1] = TreeMeshBuilder.BuildTubes(skel, TreeLayer.Bark, seed);
            c.meshes[2] = TreeMeshBuilder.BuildLeaves(skel, seed);
            _cache[key] = c;
            return c;
        }

        public void Clear()
        {
            foreach (var c in _cache.Values) foreach (var m in c.meshes) Instancing.Kill(m);
            _cache.Clear();
            _trunks.Clear(); _crowns.Clear(); _trunksFar.Clear(); _crownsFar.Clear();
            foreach (var m in _materials) Instancing.Kill(m);
            Instancing.Kill(_impostorBark);
            Instancing.Kill(_impostorLeaves);
        }
    }
}
