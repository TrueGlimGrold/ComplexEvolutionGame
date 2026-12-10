using System.Collections.Generic;
using Evolution.Body;
using Evolution.Body.Trials;
using Evolution.BodyEditing;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// Draws creatures that run on their exact body (designer tool 3): every section as it is, grouped into the rigid parts
    /// the trials use, posed by the trial clips of what the creature is doing (walking, running, swimming, flapping, gliding,
    /// climbing), or standing still in its designed pose. One mesh per part per form, drawn per creature.
    /// </summary>
    public class ExactBodyViews
    {
        class Look
        {
            public Mesh[] parts;
            public Vector3[] pivots;
            public float lift;   // raises the designed pose so its lowest point is on the ground
            public RigTemplate template;   // its skeleton (null if it couldn't be built)
            public Vector3[] pos; public Quaternion[] rot;
        }

        struct Item
        {
            public CreatureForm form;
            public Look look;
            public Matrix4x4 root;
            public AbilityClip clip, previous, idle;
            public float seconds, since;
            public Color tint;
        }

        readonly Dictionary<CreatureForm, Look> _looks = new Dictionary<CreatureForm, Look>();
        readonly List<Item> _items = new List<Item>();
        readonly HashSet<CreatureForm> _unbuildable = new HashSet<CreatureForm>();
        readonly Dictionary<int, (AbilityClip clip, AbilityClip previous, float at)> _switches = new Dictionary<int, (AbilityClip, AbilityClip, float)>();
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        Material _material;
        static readonly int ColorId = Shader.PropertyToID("_Color");

        public int Count => _items.Count;

        Look LookOf(CreatureForm f)
        {
            if (_looks.TryGetValue(f, out var l)) return l;
            if (_unbuildable.Contains(f)) return null;
            RigTemplate t = null;
            // Step 244: every body is drawn from its sections, an old-model body too (converted once, as its trials convert it).
            BodyGraph graph = f.graph;
            if (graph == null) { try { graph = BodyConvert.FromCreature(f); } catch { graph = null; } }
            if (graph == null) { _unbuildable.Add(f); return null; }
            try { t = RigTemplate.From(graph); } catch { t = null; }
            l = new Look { parts = BodyEditorView.PartMeshes(graph, t, out var pivots), pivots = pivots, template = t };
            l.pos = new Vector3[l.parts.Length]; l.rot = new Quaternion[l.parts.Length];
            float lowest = float.MaxValue;
            foreach (var s in graph.sections) lowest = Mathf.Min(lowest, Mathf.Min(s.a.y, s.b.y) - s.MaxRadius);
            l.lift = lowest == float.MaxValue ? 0f : -lowest;
            _looks[f] = l;
            return l;
        }

        /// <summary>The trial clip for what the creature is doing now (null: its designed pose).</summary>
        static AbilityClip ClipFor(Creature c)
        {
            var card = c.form.ability;
            if (card == null || card.clips == null) return null;
            string name = null;
            if (c.state == CreatureState.Moving)
                name = c.moveMode switch
                {
                    MoveMode.Swimming => "swim",
                    MoveMode.Flying => card.clips.ContainsKey("flap") ? "flap" : "glide",
                    MoveMode.Climbing => "climb",
                    MoveMode.Jumping => "jump",
                    _ => card.clips.ContainsKey("walk") ? "walk" : "run",
                };
            else if (c.activity == CreatureActivity.Attack) name = "attack";
            if (name == null) return card.clips.TryGetValue("idle", out var idle) ? idle : null;   // step 241: at rest, its idle pose
            if (name == "climb")
                foreach (var kv in card.clips) if (kv.Key.StartsWith("climb")) return kv.Value;
            return card.clips.TryGetValue(name, out var clip) ? clip : null;
        }

        public void Begin() => _items.Clear();

        /// <summary>Queues a creature for drawing this frame.</summary>
        public bool Add(Creature c, Vector3 ground, float scale, Color tint, float time)
        {
            var look = LookOf(c.form);
            if (look == null) return false;   // (a body that can't be built from sections: the old rig draws it)
            var clip = ClipFor(c);
            var root = Matrix4x4.TRS(ground, Quaternion.Euler(0f, c.heading, 0f), Vector3.one * scale);
            // Step 241: remember when its animation last changed, and what it was before.
            float now = Time.realtimeSinceStartup;
            if (!_switches.TryGetValue(c.id, out var sw) || sw.clip != clip) { sw = (clip, sw.clip, now); _switches[c.id] = sw; }
            AbilityClip idleClip = null; c.form.ability?.clips?.TryGetValue("idle", out idleClip);
            _items.Add(new Item { form = c.form, look = look, root = root, clip = clip, previous = sw.previous, idle = idleClip, since = now - sw.at, seconds = time + (c.id % 97) * 0.13f, tint = tint });
            return true;
        }

        /// <summary>One pose of a clip (or the designed pose, for no clip), in the creature's own frame, standing on the ground.</summary>
        void PoseOf(Look l, AbilityClip clip, float seconds, Vector3[] pos, Quaternion[] rot)
        {
            int n = l.parts.Length;
            if (clip == null)
            {
                for (int p = 0; p < n; p++) { pos[p] = l.pivots[p] + Vector3.up * l.lift; rot[p] = Quaternion.identity; }
                return;
            }
            int f = Mathf.Clamp((int)(Mathf.Repeat(seconds, clip.Seconds) / clip.dt), 0, clip.frames - 1);
            if (l.template != null) l.template.Pose(clip, f, pos, rot);   // through the skeleton: never apart
            else for (int p = 0; p < n; p++) { pos[p] = clip.pos[f * n + p]; rot[p] = clip.rot[f * n + p]; }
            Vector3 mean = Vector3.zero, start = Vector3.zero;
            for (int p = 0; p < n; p++) { mean += pos[p]; start += clip.pos[p]; }
            Vector3 off = (mean - start) / n; off.y = 0f;   // the clip's travel is taken out: the sim moves the creature
            // The clip starts where the trial put the body; line its first frame up with the standing pose.
            float clipLift = l.pivots[0].y + l.lift - clip.pos[0].y;
            for (int p = 0; p < n; p++) pos[p] = pos[p] - off + Vector3.up * clipLift;
        }

        AbilityClip Usable(AbilityClip c, int n) => c != null && c.parts == n && c.frames > 0 ? c : null;

        /// <summary>Step 241: seconds to go back to the idle pose, and from it into the next clip.</summary>
        public const float ToIdle = 0.15f, FromIdle = 0.15f;
        Vector3[] _pa = new Vector3[0], _pb = new Vector3[0]; Quaternion[] _ra = new Quaternion[0], _rb = new Quaternion[0];

        /// <summary>Queues a body in its rest pose (its idle clip's first frame, or its designed pose) under any root: used for one that has died and falls over.</summary>
        public bool AddRest(CreatureForm form, Matrix4x4 root, Color tint)
        {
            var look = LookOf(form);
            if (look == null) return false;
            AbilityClip idle = null; form.ability?.clips?.TryGetValue("idle", out idle);
            _items.Add(new Item { form = form, look = look, root = root, clip = idle, idle = idle, since = 1f, seconds = 0f, tint = tint });
            return true;
        }

        public void Draw(Camera camera)
        {
            if (_items.Count == 0) return;
            if (_material == null)
            {
                var sh = Shader.Find("Evolution/Body") ?? Shader.Find("Standard");
                _material = new Material(sh) { name = "Exact bodies (runtime)", hideFlags = HideFlags.DontSave, enableInstancing = true };
            }
            foreach (var it in _items)
            {
                var l = it.look;
                int n = l.parts.Length;
                if (_pa.Length < n) { _pa = new Vector3[n]; _pb = new Vector3[n]; _ra = new Quaternion[n]; _rb = new Quaternion[n]; }
                _mpb.SetColor(ColorId, it.tint);
                var clip = Usable(it.clip, n);
                var idle = Usable(it.idle, n);
                // Step 241: a switch of animation goes back to the idle pose first, then on into the new one, so it is never jarring.
                if (it.since < ToIdle + FromIdle && idle != null)
                {
                    bool back = it.since < ToIdle;
                    PoseOf(l, back ? Usable(it.previous, n) : idle, it.seconds, _pa, _ra);
                    PoseOf(l, back ? idle : clip, it.seconds, _pb, _rb);
                    float k = back ? it.since / ToIdle : (it.since - ToIdle) / FromIdle;
                    k = k * k * (3f - 2f * k);
                    for (int p = 0; p < n; p++) { l.pos[p] = Vector3.Lerp(_pa[p], _pb[p], k); l.rot[p] = Quaternion.Slerp(_ra[p], _rb[p], k); }
                }
                else PoseOf(l, clip, it.seconds, l.pos, l.rot);
                for (int p = 0; p < n; p++)
                    Graphics.DrawMesh(l.parts[p], it.root * Matrix4x4.TRS(l.pos[p], l.rot[p], Vector3.one), _material, 0, camera, 0, _mpb);
            }
        }

        /// <summary>Forgets the looks of forms no longer drawn (their meshes are freed).</summary>
        public void Prune(HashSet<CreatureForm> keep)
        {
            var drop = new List<CreatureForm>();
            foreach (var f in _looks.Keys) if (!keep.Contains(f)) drop.Add(f);
            foreach (var f in drop) { foreach (var m in _looks[f].parts) Object.DestroyImmediate(m); _looks.Remove(f); }
        }

        public void Clear()
        {
            foreach (var l in _looks.Values) foreach (var m in l.parts) Object.DestroyImmediate(m);
            _looks.Clear();
            _items.Clear();
            if (_material != null) Object.DestroyImmediate(_material);
        }
    }
}
