using System.Collections.Generic;
using Evolution.Organism;
using Evolution.Viewing;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// Draws a creature population, with a level of detail (roadmap steps 104 and 105):
    /// <list type="bullet">
    /// <item>Near the camera (within <see cref="detailDistance"/>) a creature is drawn from its sections, posed by its
    /// trial clips.</item>
    /// <item>Further away it is an impostor: an ellipsoid the size of its body, drawn with GPU instancing, turned the right way
    /// and tinted by its health.</item>
    /// <item>Creatures outside the camera's view or beyond <see cref="drawDistance"/> are not drawn at all.</item>
    /// </list>
    /// Forms get slightly different skin colours.
    /// </summary>
    public class CreatureViews
    {
        readonly Transform _root;
        readonly Dictionary<int, FxEvent> _deaths = new Dictionary<int, FxEvent>();
        /// <summary>Step 244: bodies drawn from their sections that have just died (they fall over and sink, as the old rigs did).</summary>
        readonly List<(CreatureForm form, Vector3 center, float heading, float scale, Color tint, float side, float t)> _exactDying = new List<(CreatureForm, Vector3, float, float, Color, float, float)>();
        Dictionary<int, (CreatureForm form, float scale, Color tint)> _exactLast = new Dictionary<int, (CreatureForm, float, Color)>(), _exactNow = new Dictionary<int, (CreatureForm, float, Color)>();
        int _fxSeen;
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
        /// <summary>Designer 2026-12-16, the ladder view: offsets on screen (x, z) of the copies of this population to draw, nearest first
        /// (null: one, where it is), and the height of the ground on screen at a point (for the copies).</summary>
        public List<Vector2> repeats;
        public System.Func<Vector2, float> heightAt;
        /// <summary>Designer 2026-12-15, the ladder view: how many times bigger than life bodies are drawn (a 1 mm chunk fills the screen).</summary>
        public float magnify = 1f;

        /// <summary>Metres from the camera within which creatures are animated rigs.</summary>
        public float detailDistance = 50f;
        /// <summary>Metres beyond which creatures are not drawn.</summary>
        public float drawDistance = 800f;

        public int RigCount => _exact.Count;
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

        /// <summary>Updates the bodies near the camera and the impostor lists, then draws the impostors (call once per frame).</summary>
        public void Sync(CreaturePopulation pop, Camera cam = null)
        {
            Build(pop, cam ?? Camera.main);
            Draw(null);
        }

        /// <summary>Designer 2026-12-16: a body as a film caught it: where, facing which way, doing what and how, how grown and how well.</summary>
        public struct FilmSpot
        {
            public Creature body;
            public Vector2 pos;
            public float heading, growth, health;
            public CreatureState state;
            public CreatureActivity activity;
            public MoveMode moveMode;

            public static FilmSpot Of(Creature c) => new FilmSpot { body = c, pos = c.pos, heading = c.heading, growth = c.growth, health = c.health, state = c.state, activity = c.activity, moveMode = c.moveMode };
        }

        /// <summary>
        /// Designer 2026-12-16: draws bodies as a film caught them (the ladder view's layers below the one shown): each a whole animated
        /// body at its filmed spot, posed by what it was doing then (its filmed state is lent to it for the drawing, on the main thread).
        /// <see cref="placeAt"/> places the spots.
        /// </summary>
        public void SyncReplay(CreaturePopulation pop, IReadOnlyList<FilmSpot> spots, Camera cam = null)
        {
            _dots.Clear();
            _exact.Begin();
            _exactForms.Clear();
            ImpostorCount = 0;
            cam ??= Camera.main;
            float time = Application.isPlaying ? Time.time : 0f;
            Vector3 camPos = Vector3.zero;
            if (cam != null) { camPos = cam.transform.position; GeometryUtility.CalculateFrustumPlanes(cam, _planes); }
            float near2 = detailDistance * detailDistance, far2 = drawDistance * drawDistance;
            if (spots != null)
                foreach (var s in spots)
                {
                    var c = s.body;
                    if (c == null || c.form == null) continue;
                    var now = FilmSpot.Of(c);
                    Lend(c, s);
                    try
                    {
                        var center = placeAt != null ? placeAt(s.pos) : pop.World.At(s.pos);
                        float scale = CreaturePopulation.LengthScale(c) * magnify;
                        float L = c.form.Length;
                        bool far = false;
                        if (cam != null)
                        {
                            float d2 = (center - camPos).sqrMagnitude;
                            if (d2 > far2 || !Instancing.Visible(_planes, center, L * scale + 0.5f)) continue;
                            far = d2 > near2;
                        }
                        if (!_formColors.TryGetValue(c.form, out var skin)) _formColors[c.form] = skin = FormColor(c.form);
                        var color = Color.Lerp(Pale, skin, c.health);
                        color.a = 1f;
                        if (far)
                        {
                            float thick = 2f * c.form.Radius * scale;
                            if (_dotMaterial == null) _dotMaterial = Instancing.InstancedCopy(TissueLook.For(c.form.body.outer), true);
                            _dots.Add(Matrix4x4.TRS(center + Vector3.up * (thick * 0.5f), Quaternion.Euler(0f, H(c.heading), 0f), new Vector3(thick, thick, L * scale)), color);
                            ImpostorCount++;
                            continue;
                        }
                        _exact.Add(c, center, scale, color, time);
                    }
                    finally { Lend(c, now); }
                }
            (_exactLast, _exactNow) = (_exactNow, _exactLast);
            _exactNow.Clear();
            if (_formColors.Count > 2000) _formColors.Clear();
            Draw(null);
        }

        static void Lend(Creature c, in FilmSpot s) { c.heading = s.heading; c.growth = s.growth; c.health = s.health; c.state = s.state; c.activity = s.activity; c.moveMode = s.moveMode; }

        /// <summary>Updates the bodies drawn from sections and the impostor lists for <paramref name="cam"/> (null: every body from its sections).</summary>
        public void Build(CreaturePopulation pop, Camera cam)
        {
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
                var at = placeAt != null ? placeAt(c.pos) : pop.Pos3(c);   // on its cave floor when underground (step 172)
                float scale = CreaturePopulation.LengthScale(c) * magnify;
                float L = c.form.Length;
                int copies = repeats != null ? repeats.Count : 1;
                for (int k = 0; k < copies; k++)
                {
                    // (designer 2026-12-16, the ladder view: a smaller step's bodies are drawn in each copy of its chunk laid over the step
                    // shown; the first copy is the nearest, the only one drawn as a whole body)
                    var center = at;
                    if (repeats != null) { var o = repeats[k]; center.x += o.x; center.z += o.y; if (heightAt != null) center.y = heightAt(new Vector2(center.x, center.z)); }
                    bool far = k > 0;
                    if (cam != null)
                    {
                        float d2 = (center - camPos).sqrMagnitude;
                        if (d2 > far2 || !Instancing.Visible(_planes, center, L * scale + 0.5f)) continue;
                        far |= d2 > near2;
                    }
                    if (far)
                    {
                        // Impostor: an ellipsoid the size of its body, turned its way, in its form's colour (paler when starving).
                        var rot = Quaternion.Euler(0f, H(c.heading), 0f);
                        float thick = 2f * c.form.Radius * scale;
                        if (_dotMaterial == null) _dotMaterial = Instancing.InstancedCopy(TissueLook.For(c.form.body.outer), true);
                        if (!_formColors.TryGetValue(c.form, out var skin)) _formColors[c.form] = skin = FormColor(c.form);
                        var color = Color.Lerp(Pale, skin, c.health) * CaveShade(pop, c, center); color.a = 1f;
                        _dots.Add(Matrix4x4.TRS(center + Vector3.up * (thick * 0.5f), rot, new Vector3(thick, thick, L * scale)), color);
                        ImpostorCount++;
                        continue;
                    }
                    // Every body (step 244: old-model bodies too, from their sections): drawn as it is, posed by its trial clips
                    // through its idle pose. (A body that can't be built from sections isn't drawn.)
                    if (!_formColors.TryGetValue(c.form, out var ecol)) _formColors[c.form] = ecol = FormColor(c.form);
                    var tint = Color.Lerp(Pale, ecol, c.health); tint.a = CaveShade(pop, c, center);   // (alpha: how much light reaches it)
                    if (_exact.Add(c, center, scale, tint, time)) { _exactForms.Add(c.form); _exactNow[c.id] = (c.form, scale, tint); }
                }
            }

            // Step 244: bodies drawn from sections last frame that died: they fall over too.
            foreach (var kv in _deaths)
                if (_exactLast.TryGetValue(kv.Key, out var was))
                    _exactDying.Add((was.form, placeAt != null ? placeAt(kv.Value.pos) : pop.World.At(kv.Value.pos), H(kv.Value.heading), was.scale, was.tint, (kv.Key & 1) == 0 ? 1f : -1f, 0f));
            (_exactLast, _exactNow) = (_exactNow, _exactLast);
            _exactNow.Clear();
            _deaths.Clear();
            AnimateExactDying();

            if (_formColors.Count > 2000) _formColors.Clear();   // forget colours of forms long gone
        }

        /// <summary>The form's bite (its mouth attack), if its attack trial recorded one.</summary>
        public static Attack Bite(CreatureForm f)
        {
            if (f.attacks == null) return null;
            foreach (var a in f.attacks.attacks) if (a.source == AttackSource.Intake) return a;
            return null;
        }

        /// <summary>Seconds a dead creature takes to fall over and sink away.</summary>
        public const float DeathSeconds = 2f;
        public int DyingCount => _exactDying.Count;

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

        /// <summary>Draws the impostors (for every camera, or only <paramref name="camera"/>).</summary>
        public void Draw(Camera camera)
        {
            _exact.Draw(camera);
            if (++_exactPrune % 600 == 0) _exact.Prune(_exactForms);
            if (_dots.Count > 0 && _dotMaterial != null) _dots.Draw(0, Instancing.Sphere, 0, _dotMaterial, camera, false);   // too small at a distance to need shadows
        }

        public void Clear()
        {
            _exact.Clear(); _exactDying.Clear(); _exactLast.Clear(); _exactNow.Clear();
            if (_root != null) Instancing.Kill(_root.gameObject);
            Instancing.Kill(_dotMaterial);
        }
    }
}
