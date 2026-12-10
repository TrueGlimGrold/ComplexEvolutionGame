using System.Collections.Generic;
using Evolution.Organism;
using Evolution.Viewing;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// Draws a creature population, with a level of detail (roadmap steps 104 and 105):
    /// <list type="bullet">
    /// <item>Near the camera (within <see cref="detailDistance"/>) a creature is a full rig: a skinned mesh per form shared by
    /// all its creatures (each with its own bones), replaying its form's recorded gait, eating, resting or rearing up.</item>
    /// <item>Further away it is an impostor: its form's mesh in the straight rest pose, not animated, drawn with GPU instancing
    /// (one call per form for up to 1,023 creatures), still turned the right way, scaled to its size and tinted by its health.</item>
    /// <item>Creatures outside the camera's view or beyond <see cref="drawDistance"/> are not drawn at all.</item>
    /// </list>
    /// Forms get slightly different skin colours.
    /// </summary>
    public class CreatureViews
    {
        class FormView
        {
            public Mesh mesh;
            public readonly Stack<CreatureRig> pool = new Stack<CreatureRig>();
            public Color skin;
            public int inUse;



        }

        readonly Transform _root;
        readonly Dictionary<CreatureForm, FormView> _forms = new Dictionary<CreatureForm, FormView>();
        readonly Dictionary<int, CreatureRig> _rigs = new Dictionary<int, CreatureRig>();
        readonly Dictionary<int, CreatureForm> _rigForm = new Dictionary<int, CreatureForm>();
        readonly Dictionary<int, float> _tint = new Dictionary<int, float>();
        readonly Dictionary<int, float> _lastPhase = new Dictionary<int, float>();
        readonly Dictionary<int, FxEvent> _deaths = new Dictionary<int, FxEvent>();
        readonly List<Dying> _dying = new List<Dying>();
        /// <summary>Step 244: bodies drawn from their sections that have just died (they fall over and sink, as the old rigs did).</summary>
        readonly List<(CreatureForm form, Vector3 center, float heading, float scale, Color tint, float side, float t)> _exactDying = new List<(CreatureForm, Vector3, float, float, Color, float, float)>();
        Dictionary<int, (CreatureForm form, float scale, Color tint)> _exactLast = new Dictionary<int, (CreatureForm, float, Color)>(), _exactNow = new Dictionary<int, (CreatureForm, float, Color)>();
        int _fxSeen;
        readonly HashSet<int> _seen = new HashSet<int>();
        readonly List<int> _stale = new List<int>();
        readonly List<CreatureForm> _staleForms = new List<CreatureForm>();
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        readonly ExactBodyViews _exact = new ExactBodyViews();
        readonly HashSet<CreatureForm> _exactForms = new HashSet<CreatureForm>();
        int _exactPrune;
        /// <summary>Creatures drawn on their exact bodies this frame (designer tool 3).</summary>
        public int ExactCount => _exact.Count;
        readonly Plane[] _planes = new Plane[6];
        // Distant creatures: one shared low-poly ellipsoid stretched to each body (length x thickness), tinted by form and health.
        readonly InstanceBatch _dots = new InstanceBatch(1);
        Material _dotMaterial;
        readonly Dictionary<CreatureForm, Color> _formColors = new Dictionary<CreatureForm, Color>();
        static readonly Color Pale = new Color(0.75f, 0.72f, 0.7f);

        /// <summary>Phase 22, biome tiles on screen: where a body of a tile is drawn in the world (null: where it is), and which
        /// bodies this copy of the tile shows (null: all).</summary>
        public System.Func<Vector2, Vector3> placeAt;
        /// <summary>Phase 22: turns a body's heading the way its copy of the tile is turned (or mirrored). Null: as it is.</summary>
        public System.Func<float, float> turnHeading;
        float H(float h) => turnHeading != null ? turnHeading(h) : h;
        public System.Func<Creature, bool> show;

        /// <summary>Metres from the camera within which creatures are animated rigs.</summary>
        public float detailDistance = 50f;
        /// <summary>Metres beyond which creatures are not drawn.</summary>
        public float drawDistance = 800f;

        public int RigCount => _rigs.Count;
        public int ImpostorCount { get; private set; }

        public CreatureViews(Transform parent)
        {
            _root = new GameObject("Creatures") { hideFlags = HideFlags.DontSave }.transform;
            _root.SetParent(parent, false);
        }

        /// <summary>
        /// A form's colour (roadmap step 122; Phase 20 step 195): its outer colour (<see cref="CreatureForm.OuterColour"/>).
        /// </summary>
        public static Color FormColor(CreatureForm f)
        {
            var c = f.OuterColour;
            c.a = 1f;
            return c;
        }

        FormView View(CreatureForm f)
        {
            if (_forms.TryGetValue(f, out var v)) return v;
            v = new FormView { mesh = CreatureMeshBuilder.Build(f.body, out _), skin = FormColor(f) };

            _forms[f] = v;
            return v;
        }

        /// <summary>Updates the rigs near the camera and the impostor lists, then draws the impostors (call once per frame).</summary>
        public void Sync(CreaturePopulation pop, Camera cam = null)
        {
            Build(pop, cam ?? Camera.main);
            Draw(null);
        }

        /// <summary>Updates rigs and impostor lists for <paramref name="cam"/> (null: everyone is a rig, as before).</summary>
        public void Build(CreaturePopulation pop, Camera cam)
        {
            _seen.Clear();
            _dots.Clear();
            _exact.Begin();
            _exactForms.Clear();
            ImpostorCount = 0;
            _fxSeen = pop.fx.Since(_fxSeen, e => { if (e.kind == FxKind.Death) _deaths[e.id] = e; });
            float time = Application.isPlaying ? Time.time : 0f;
            Vector3 camPos = Vector3.zero;
            if (cam != null) { camPos = cam.transform.position; GeometryUtility.CalculateFrustumPlanes(cam, _planes); }
            float near2 = detailDistance * detailDistance, far2 = drawDistance * drawDistance;
            foreach (var c in pop.creatures)
            {
                if (show != null && !show(c)) continue;
                var center = placeAt != null ? placeAt(c.pos) : pop.Pos3(c);   // on its cave floor when underground (step 172)
                float scale = CreaturePopulation.LengthScale(c);
                float L = c.form.Length;
                if (cam != null)
                {
                    float d2 = (center - camPos).sqrMagnitude;
                    if (d2 > far2 || !Instancing.Visible(_planes, center, L * scale + 0.5f)) continue;
                    if (d2 > near2)
                    {
                        // Impostor: an ellipsoid the size of its body, turned its way, in its form's colour (paler when starving).
                        var rot = Quaternion.Euler(0f, H(c.heading), 0f);
                        float thick = 2f * c.form.Radius * scale;
                        if (_dotMaterial == null) _dotMaterial = Instancing.InstancedCopy(TissueLook.For(c.form.body.skin), true);
                        if (!_formColors.TryGetValue(c.form, out var skin)) _formColors[c.form] = skin = FormColor(c.form);
                        var color = Color.Lerp(Pale, skin, c.health) * CaveShade(pop, c, center); color.a = 1f;
                        _dots.Add(Matrix4x4.TRS(center + Vector3.up * (thick * 0.5f), rot, new Vector3(thick, thick, L * scale)), color);
                        ImpostorCount++;
                        continue;
                    }
                }
                {
                    // Every body (step 244: old-model bodies too, from their sections): drawn as it is, posed by its trial clips
                    // through its idle pose. Only a body that can't be built from sections falls back to the old rig.
                    if (!_formColors.TryGetValue(c.form, out var ecol)) _formColors[c.form] = ecol = FormColor(c.form);
                    var tint = Color.Lerp(Pale, ecol, c.health); tint.a = CaveShade(pop, c, center);   // (alpha: how much light reaches it)
                    if (_exact.Add(c, center, scale, tint, time)) { _exactForms.Add(c.form); _exactNow[c.id] = (c.form, scale, tint); continue; }
                }
                if (!_rigs.TryGetValue(c.id, out var rig))
                {
                    var fv = View(c.form);
                    var body = c.form.body;
                    rig = fv.pool.Count > 0 ? fv.pool.Pop()
                        : new CreatureRig(_root, body, fv.mesh, TissueLook.For(body.gut), TissueLook.For(body.muscle), TissueLook.For(body.skin));
                    rig.root.SetActive(true);
                    fv.inUse++;
                    _rigs[c.id] = rig;
                    _rigForm[c.id] = c.form;
                    _tint[c.id] = -1f;
                }
                rig.SetScale(scale);   // babies and juveniles are drawn smaller
                Pose(rig, c, center, time);
                _lastPhase[c.id] = c.gaitPhase;

                // Starving creatures go pale; in a cave they are only as bright as the light that reaches them.
                float shade = CaveShade(pop, c, center);
                float key = Mathf.Round(c.health * 20f) + Mathf.Round(shade * 20f) * 100f;
                if (_tint[c.id] != key)
                {
                    _tint[c.id] = key;
                    var col = Color.Lerp(Pale, _forms[c.form].skin, c.health) * shade; col.a = 1f;
                    rig.SetSkinTint(_mpb, col);
                }
                _seen.Add(c.id);
            }

            // Rigs of creatures that died, moved away or out of view go back to their form's pool.
            _stale.Clear();
            foreach (var id in _rigs.Keys) if (!_seen.Contains(id)) _stale.Add(id);
            foreach (int id in _stale)
            {
                var rig = _rigs[id];
                var form = _rigForm[id];
                _rigs.Remove(id);
                _rigForm.Remove(id);
                _tint.Remove(id);
                _lastPhase.TryGetValue(id, out float phase);
                _lastPhase.Remove(id); _poseKey.Remove(id); _blendStart.Remove(id);
                if (_deaths.TryGetValue(id, out var death))
                {
                    // It died: it keeps its rig a moment longer, to fall over (roadmap step 123).
                    _dying.Add(new Dying { rig = rig, form = form, center = placeAt != null ? placeAt(death.pos) : pop.World.At(death.pos), heading = H(death.heading), phase = phase, side = (id & 1) == 0 ? 1f : -1f });
                    continue;
                }
                Return(rig, form);
            }
            // Step 244: bodies drawn from sections last frame that died: they fall over too.
            foreach (var kv in _deaths)
                if (_exactLast.TryGetValue(kv.Key, out var was))
                    _exactDying.Add((was.form, placeAt != null ? placeAt(kv.Value.pos) : pop.World.At(kv.Value.pos), H(kv.Value.heading), was.scale, was.tint, (kv.Key & 1) == 0 ? 1f : -1f, 0f));
            (_exactLast, _exactNow) = (_exactNow, _exactLast);
            _exactNow.Clear();
            _deaths.Clear();
            AnimateDying();
            AnimateExactDying();

            // Forms that died out: free their mesh, material and rigs.
            _staleForms.Clear();
            foreach (var kv in _forms) if (kv.Key.alive <= 0 && kv.Value.inUse <= 0) _staleForms.Add(kv.Key);
            foreach (var f in _staleForms) { Release(_forms[f]); _forms.Remove(f); }
            if (_formColors.Count > 2000) _formColors.Clear();   // forget colours of forms long gone
        }

        // ---------------- Animations (roadmap step 123) ----------------

        /// <summary>
        /// Poses a rig for what its creature is doing (roadmap step 159: each activity plays its clip), from its form's cached
        /// trial clips where it has them: eating plays its bite, resting (and basking, cooling) the look-around from its looking
        /// trial, moving plays the clip of the movement mode in use from the ability card (swim, flap or glide, climb, jump;
        /// the walk from its gait race on the ground). When what it does changes, the old pose blends into the new one over
        /// <see cref="BlendSeconds"/> (step 163: starting and stopping, take-off and landing, entering and leaving water).
        /// </summary>
        void Pose(CreatureRig rig, Creature c, Vector3 center, float time)
        {
            int key = (int)c.activity * 100 + (int)c.state * 10 + (c.state == CreatureState.Moving ? (int)c.moveMode : 0);
            if (!_poseKey.TryGetValue(c.id, out int old) || old != key)
            {
                if (_poseKey.ContainsKey(c.id)) { rig.Snapshot(); _blendStart[c.id] = time; }
                _poseKey[c.id] = key;
            }
            PoseNow(rig, c, center, time);
            if (_blendStart.TryGetValue(c.id, out float t0))
            {
                float w = BlendSeconds > 0f ? (time - t0) / BlendSeconds : 1f;
                if (w >= 1f || w < 0f) _blendStart.Remove(c.id);
                else rig.BlendFromSnapshot(w * w * (3f - 2f * w));
            }
        }

        /// <summary>Seconds one pose takes to blend into the next.</summary>
        public const float BlendSeconds = 0.3f;
        readonly Dictionary<int, int> _poseKey = new Dictionary<int, int>();
        readonly Dictionary<int, float> _blendStart = new Dictionary<int, float>();

        /// <summary>The ability card clip for a movement mode, if the card has one that fits this rig.</summary>
        static Body.Trials.AbilityClip ModeClip(CreatureRig rig, CreatureForm f, MoveMode m)
        {
            var clips = f.ability?.clips;
            if (clips == null) return null;
            string[] names = m switch
            {
                MoveMode.Swimming => new[] { "swim" },
                MoveMode.Flying => new[] { "flap", "glide", "hover" },
                MoveMode.Climbing => new[] { "climb60", "climb30", "climb90" },
                MoveMode.Jumping => new[] { "jump" },
                MoveMode.Falling => new[] { "righting" },
                _ => null,
            };
            if (names == null) return null;
            foreach (var n in names) if (clips.TryGetValue(n, out var clip) && rig.Fits(clip)) return clip;
            return null;
        }

        void PoseNow(CreatureRig rig, Creature c, Vector3 center, float time)
        {
            var f = c.form;
            if (c.state == CreatureState.Acting)
            {
                switch (c.activity)
                {
                    case CreatureActivity.Eat:
                    {
                        var bite = Bite(f);
                        if (bite != null && rig.Fits(bite.animation)) rig.PoseGait(center, H(c.heading), Mathf.Repeat(time * 0.7f + c.id * 0.21f, 1f), bite.animation);
                        else rig.PoseEat(center, H(c.heading), time + c.id, c.eatingLeaves ? 1f : 0.55f);
                        return;
                    }
                    case CreatureActivity.Rest:
                    case CreatureActivity.WarmUp:
                    case CreatureActivity.CoolDown:
                    case CreatureActivity.Approach:
                        if (rig.Fits(f.senses?.lookAnimation)) rig.PoseGait(center, H(c.heading), Mathf.Repeat(time * 0.4f + c.id * 0.13f, 1f), f.senses.lookAnimation);   // looks around
                        else rig.PoseCrawl(center, H(c.heading), 0f);
                        return;
                }
            }
            if (c.state == CreatureState.Moving)
            {
                if (c.activity == CreatureActivity.Attack && (c.aim.Pos - c.pos).magnitude < CreaturePopulation.Length(c) * 1.5f)
                {
                    // Closing in: the strike from its attack trial.
                    var a = f.attacks?.Best;
                    if (a != null && rig.Fits(a.animation))
                    { rig.PoseGait(center, H(c.heading), Mathf.Repeat(time * Mathf.Clamp(a.hitsPerSecond, 0.5f, 3f) + c.id * 0.37f, 1f), a.animation); return; }
                }
                var clip = ModeClip(rig, f, c.moveMode);
                if (clip != null)
                {
                    float lift = c.moveMode == MoveMode.Flying ? Mathf.Max(0.5f, f.Length) : 0f;
                    rig.PoseClip(center, H(c.heading), c.gaitPhase, clip, lift);
                    return;
                }
                if (c.moveMode == MoveMode.Falling || c.moveMode == MoveMode.Drifting) { rig.PoseCrawl(center, H(c.heading), 0f); return; }
            }
            rig.PoseGait(center, H(c.heading), c.gaitPhase, f.gait);
        }

        /// <summary>The form's bite (its mouth attack), if its attack trial recorded one.</summary>
        public static Attack Bite(CreatureForm f)
        {
            if (f.attacks == null) return null;
            foreach (var a in f.attacks.attacks) if (a.source == AttackSource.Intake) return a;
            return null;
        }

        class Dying
        {
            public CreatureRig rig;
            public CreatureForm form;
            public Vector3 center;
            public float heading, phase, side, t;
        }

        /// <summary>Seconds a dead creature takes to fall over and sink away.</summary>
        public const float DeathSeconds = 2f;
        public int DyingCount => _dying.Count + _exactDying.Count;

        /// <summary>
        /// The dead: the walk from its gait race runs down like a last twitch, the body rolls onto its side, then sinks into the
        /// ground (where the carcass is drawn).
        /// </summary>
        static readonly int CaveDaylightId = Shader.PropertyToID("_CaveDaylight"), LampPosId = Shader.PropertyToID("_LampPos"), LampOnId = Shader.PropertyToID("_LampOn");

        /// <summary>How bright a creature looks: 1 in the open; in a cave, the daylight that reaches it plus the explorer's lamp.</summary>
        static float CaveShade(CreaturePopulation pop, Creature c, Vector3 center)
        {
            if (!CreaturePopulation.InCave(c)) return 1f;
            float day = pop.World.CaveLight(center + Vector3.up * 0.2f) * Shader.GetGlobalFloat(CaveDaylightId);
            Vector3 lamp = Shader.GetGlobalVector(LampPosId);
            float d = Vector3.Distance(lamp, center) / 5f;
            float lit = Shader.GetGlobalFloat(LampOnId) / (1f + d * d);
            return Mathf.Clamp(day + lit + 0.02f, 0.03f, 1f);
        }

        void AnimateDying()
        {
            float dt = Application.isPlaying ? Time.deltaTime : 1f / 30f;
            for (int i = _dying.Count - 1; i >= 0; i--)
            {
                var d = _dying[i];
                d.t += dt;
                if (d.t >= DeathSeconds || d.rig.root == null) { if (d.rig.root != null) Return(d.rig, d.form); _dying.RemoveAt(i); continue; }
                float twitch = 0.5f * (1f - Mathf.Exp(-d.t * 3f));
                d.rig.PoseGait(d.center, d.heading, Mathf.Repeat(d.phase + twitch, 1f), d.form.gait);
                var fwd = Quaternion.Euler(0f, d.heading, 0f) * Vector3.forward;
                float roll = 85f * Mathf.SmoothStep(0f, 1f, d.t / 0.7f) * d.side;
                var axis = d.center + Vector3.up * d.form.Radius;
                d.rig.root.transform.RotateAround(axis, fwd, roll);
                float sink = Mathf.Clamp01((d.t - 1.2f) / (DeathSeconds - 1.2f));
                if (sink > 0f) d.rig.root.transform.position += Vector3.down * sink * (d.form.Radius * 2.5f + 0.1f);
            }
        }

        void AnimateExactDying()
        {
            float dt = Application.isPlaying ? Time.deltaTime : 1f / 30f;
            for (int i = _exactDying.Count - 1; i >= 0; i--)
            {
                var d = _exactDying[i];
                d.t += dt;
                if (d.t >= DeathSeconds) { _exactDying.RemoveAt(i); continue; }
                _exactDying[i] = d;
                var turn = Quaternion.Euler(0f, d.heading, 0f);
                var fwd = turn * Vector3.forward;
                float roll = 85f * Mathf.SmoothStep(0f, 1f, d.t / 0.7f) * d.side;
                float sink = Mathf.Clamp01((d.t - 1.2f) / (DeathSeconds - 1.2f)) * (d.form.Radius * 2.5f + 0.1f) * d.scale;
                var axis = d.center + Vector3.up * d.form.Radius * d.scale;
                var rot = Quaternion.AngleAxis(roll, fwd);
                var pos = axis + rot * (d.center - axis) + Vector3.down * sink;
                _exact.AddRest(d.form, Matrix4x4.TRS(pos, rot * turn, Vector3.one * d.scale), d.tint);
            }
        }

        void Return(CreatureRig rig, CreatureForm form)
        {
            rig.root.SetActive(false);
            rig.SetScale(1f);
            if (_forms.TryGetValue(form, out var fv)) { fv.pool.Push(rig); fv.inUse--; }
            else rig.Destroy();
        }

        /// <summary>Draws the impostors (for every camera, or only <paramref name="camera"/>).</summary>
        public void Draw(Camera camera)
        {
            _exact.Draw(camera);
            if (++_exactPrune % 600 == 0) _exact.Prune(_exactForms);
            if (_dots.Count > 0 && _dotMaterial != null) _dots.Draw(0, Instancing.Sphere, 0, _dotMaterial, camera, false);   // too small at a distance to need shadows
        }

        static void Release(FormView v)
        {
            foreach (var r in v.pool) r.Destroy();
            v.pool.Clear();
            Instancing.Kill(v.mesh);

        }

        public void Clear()
        {
            _exact.Clear(); _exactDying.Clear(); _exactLast.Clear(); _exactNow.Clear();
            foreach (var d in _dying) d.rig.Destroy();
            _dying.Clear();
            foreach (var r in _rigs.Values) r.Destroy();
            _rigs.Clear();
            _rigForm.Clear();
            foreach (var v in _forms.Values) Release(v);
            _forms.Clear();
            if (_root != null) Instancing.Kill(_root.gameObject);
            Instancing.Kill(_dotMaterial);
        }
    }
}
