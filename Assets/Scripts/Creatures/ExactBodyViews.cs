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
            public AbilityClip clip;
            public float seconds;
            public Color tint;
        }

        readonly Dictionary<CreatureForm, Look> _looks = new Dictionary<CreatureForm, Look>();
        readonly List<Item> _items = new List<Item>();
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        Material _material;
        static readonly int ColorId = Shader.PropertyToID("_Color");

        public int Count => _items.Count;

        Look LookOf(CreatureForm f)
        {
            if (_looks.TryGetValue(f, out var l)) return l;
            RigTemplate t = null;
            try { t = RigTemplate.From(f.graph); } catch { t = null; }
            l = new Look { parts = BodyEditorView.PartMeshes(f.graph, t, out var pivots), pivots = pivots, template = t };
            l.pos = new Vector3[l.parts.Length]; l.rot = new Quaternion[l.parts.Length];
            float lowest = float.MaxValue;
            foreach (var s in f.graph.sections) lowest = Mathf.Min(lowest, Mathf.Min(s.a.y, s.b.y) - s.MaxRadius);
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
            if (name == null) return null;
            if (name == "climb")
                foreach (var kv in card.clips) if (kv.Key.StartsWith("climb")) return kv.Value;
            return card.clips.TryGetValue(name, out var clip) ? clip : null;
        }

        public void Begin() => _items.Clear();

        /// <summary>Queues a creature for drawing this frame.</summary>
        public void Add(Creature c, Vector3 ground, float scale, Color tint, float time)
        {
            var look = LookOf(c.form);
            var clip = ClipFor(c);
            var root = Matrix4x4.TRS(ground, Quaternion.Euler(0f, c.heading, 0f), Vector3.one * scale);
            _items.Add(new Item { form = c.form, look = look, root = root, clip = clip, seconds = time + (c.id % 97) * 0.13f, tint = tint });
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
                _mpb.SetColor(ColorId, it.tint);
                var clip = it.clip != null && it.clip.parts == n && it.clip.frames > 0 ? it.clip : null;
                int f = 0; Vector3 off = Vector3.zero; float clipLift = 0f;
                if (clip != null)
                {
                    f = Mathf.Clamp((int)(Mathf.Repeat(it.seconds, clip.Seconds) / clip.dt), 0, clip.frames - 1);
                    if (l.template != null) l.template.Pose(clip, f, l.pos, l.rot);   // through the skeleton: never apart
                    else for (int p = 0; p < n; p++) { l.pos[p] = clip.pos[f * n + p]; l.rot[p] = clip.rot[f * n + p]; }
                    Vector3 mean = Vector3.zero, start = Vector3.zero;
                    for (int p = 0; p < n; p++) { mean += l.pos[p]; start += clip.pos[p]; }
                    off = (mean - start) / n; off.y = 0f;   // the clip's travel is taken out: the sim moves the creature
                    // The clip starts where the trial put the body; line its first frame up with the standing pose.
                    clipLift = l.pivots[0].y + l.lift - clip.pos[0].y;
                }
                for (int p = 0; p < n; p++)
                {
                    Vector3 pos; Quaternion rot;
                    if (clip != null) { pos = l.pos[p] - off + Vector3.up * clipLift; rot = l.rot[p]; }
                    else { pos = l.pivots[p] + Vector3.up * l.lift; rot = Quaternion.identity; }
                    Graphics.DrawMesh(l.parts[p], it.root * Matrix4x4.TRS(pos, rot, Vector3.one), _material, 0, camera, 0, _mpb);
                }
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
