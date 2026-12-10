using System.Collections.Generic;
using Evolution.Body;
using Evolution.Body.Trials;
using Evolution.Viewing;
using UnityEngine;

namespace Evolution.BodyEditing
{
    public enum BodyTool { Select, Draw, MoveEnds, Split }

    /// <summary>
    /// The Body Editor (designer tool 2, its own scene: BodyEditorScene). Build any body from sections: draw a section out
    /// of a point on another one, drag its ends, choose its shape and thickness, put a joint at its base, and draw lines
    /// across it to split it into rings, each filled with a tissue. Then run the body through every ability trial the game
    /// runs (running, climbing, clinging, swimming, flying, jumping, searching, attacking and biting, carrying,
    /// falling, righting itself) and watch the clips it recorded.
    /// Mouse: left = use the tool, right-drag = turn, middle-drag = pan, wheel = zoom. Ctrl+Z / Ctrl+Y undo and redo.
    /// </summary>
    public partial class BodyEditor : MonoBehaviour
    {
        public Material bodyMaterial;
        public string starter = "Four legs";

        BodyEditSession _s;
        BodyEditorView _view;
        Transform _bodyRoot;
        LineRenderer _drawLine;
        readonly List<GameObject> _handles = new List<GameObject>();

        BodyTool _tool = BodyTool.Select;
        int _selected = 0, _hover = -1;
        bool _viewDirty = true;
        string _message = "";
        float _messageTime;

        // Drawing and dragging.
        bool _drawing, _dragging;
        int _dragSection = -1;
        bool _dragB;
        float _drawAttach;
        Vector3 _drawStart, _drawEnd, _planePoint;
        int _drawParent = -1;

        // Trials and clips.
        AbilityTrial _trial;
        AbilityCard _card;
        Creatures.TemperatureCard _tempCard; AbilityCard _tempFor; bool _showHeat;   // Phase 25
        BodyGraph _trialBody;
        string _clipName, _shownClip, _prevClip;
        float _switchAt;
        float _clipTime, _clipSpeed = 1f;
        bool _clipFollow = true, _cardStale;
        double _trialMs;

        public BodyEditSession Session => _s;
        public AbilityCard Card => _card;
        public int SelectedSection { get => _selected; set { _selected = value; _viewDirty = true; } }
        /// <summary>Plays one of the last trial run's clips (false if there is none by that name).</summary>
        public bool PlayClip(string name) { if (_card == null || !_card.clips.ContainsKey(name)) return false; _clipName = name; _clipTime = 0f; _viewDirty = true; return true; }
        public bool PlayingClip => Playing;

        void Start()
        {
            if (bodyMaterial == null)
            {
                bodyMaterial = new Material(Shader.Find("Evolution/Editor Cells"));
                bodyMaterial.SetFloat("_Grid", 0f);
            }
            _bodyRoot = new GameObject("Body").transform;
            _bodyRoot.SetParent(transform, false);
            _view = new BodyEditorView(_bodyRoot, bodyMaterial);
            var lineGo = new GameObject("Drawing line");
            lineGo.transform.SetParent(transform, false);
            _drawLine = lineGo.AddComponent<LineRenderer>();
            _drawLine.material = new Material(Shader.Find("Sprites/Default"));
            _drawLine.startColor = _drawLine.endColor = new Color(1f, 0.85f, 0.2f);
            _drawLine.positionCount = 0;
            MakeGround();
            var edit = Sim.BranchEdit.Pending;
            if (edit != null && !edit.done && edit.body != null)
            {
                Use(new BodyEditSession(edit.body.Clone(), (edit.watch ? "Trials of " : "Edit of ") + (edit.formName ?? "a creature")));   // from a running world
                if (edit.watch && !edit.auto) StartTrials();   // step 242: the ability viewer starts watching at once
            }
            else Use(BodyEditSession.Start(starter));
        }

        void MakeGround()
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Plane);
            _ground = g.transform;
            g.name = "Ground";
            g.transform.SetParent(transform, false);
            g.transform.localScale = Vector3.one * 0.4f;   // 4 m across
            var mat = new Material(Shader.Find("Evolution/Editor Cells"));
            mat.SetColor("_Color", new Color(0.55f, 0.6f, 0.5f));
            g.GetComponent<MeshRenderer>().sharedMaterial = mat;
            var mesh = g.GetComponent<MeshFilter>().sharedMesh;
            var cols = new Color[mesh.vertexCount];
            for (int i = 0; i < cols.Length; i++) cols[i] = Color.white;
            var m2 = Instantiate(mesh); m2.colors = cols;
            g.GetComponent<MeshFilter>().sharedMesh = m2;
            Destroy(g.GetComponent<Collider>());
        }

        void Use(BodyEditSession s)
        {
            _s = s;
            _s.Changed += OnChanged;
            _selected = 0;
            _card = null; _clipName = null;
            _viewDirty = true;
            Frame();
            Say($"\"{_s.designName}\": {_s.Summary()}");
        }

        void OnChanged() { _viewDirty = true; if (_card != null) _cardStale = true; }

        void Frame()
        {
            var cam = Camera.main;
            var orbit = cam != null ? cam.GetComponent<OrbitCamera>() : null;
            if (orbit == null || _s.body.sections.Count == 0) return;
            Bounds b = new Bounds(_s.body.sections[0].a, Vector3.zero);
            foreach (var sec in _s.body.sections) { b.Encapsulate(sec.a); b.Encapsulate(sec.b); }
            float size = Mathf.Max(0.1f, b.size.magnitude);
            orbit.target = b.center;
            orbit.distance = size * 1.8f;
            orbit.minDistance = size * 0.1f;
            orbit.maxDistance = size * 10f + 5f;
            orbit.Apply();
        }

        void Say(string text) { _message = text; _messageTime = Time.time; Debug.Log("[BodyEditor] " + text); }

        bool Playing => _clipName != null && _card != null && _card.clips.ContainsKey(_clipName);

        void Update()
        {
            if (_s == null) return;
            var cam = Camera.main;
            bool overUI = MouseOverUI();
            OrbitCamera.BlockInput = overUI || Input.GetMouseButton(0);
            var ray = cam != null ? cam.ScreenPointToRay(Input.mousePosition) : default;
            int hover = !overUI && cam != null && !Playing ? BodyEditorView.Pick(_s.body, ray, _bodyRoot, out _) : -1;
            if (hover != _hover) { _hover = hover; _viewDirty = true; }

            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (!_typing)
            {
                if (ctrl && Input.GetKeyDown(KeyCode.Z) && _s.Undo()) Say("Undone.");
                if (ctrl && Input.GetKeyDown(KeyCode.Y) && _s.Redo()) Say("Redone.");
                if (Input.GetKeyDown(KeyCode.Delete) && _selected > 0) { _s.BeginChange(); _s.Delete(_selected); _selected = Mathf.Min(_selected, _s.body.sections.Count - 1); }
            }

            if (!Playing && _trial == null && cam != null) Tools(cam, ray, overUI);   // (no editing while the trials run)
            StepTrial();

            if (_viewDirty)
            {
                _view.selected = _selected; _view.hoverSection = _hover;
                _view.heat = _showHeat ? BodyMeasure.SectionHeatLoss(_s.body) : null;   // Phase 25: coloured by its heat
                _view.Rebuild(_s.body, _s.Problem == null);
                _viewDirty = false;
                Handles();
            }
            if (Playing)
            {
                _clipTime += Time.deltaTime * _clipSpeed;
                // Step 241: a switch of clip passes through the idle pose: back to idle, then on into the new clip.
                if (_shownClip != _clipName) { _prevClip = _shownClip; _shownClip = _clipName; _switchAt = Time.time; }
                float since = Time.time - _switchAt;
                const float half = Evolution.Creatures.ExactBodyViews.ToIdle;
                bool ok;
                if (_card.clips.TryGetValue("idle", out var idle) && since < 2f * half && _clipName != "idle")
                {
                    bool back = since < half && _prevClip != null && _card.clips.ContainsKey(_prevClip);
                    float k = back ? since / half : Mathf.Clamp01((since - half) / half);
                    k = k * k * (3f - 2f * k);
                    ok = back ? _view.PoseBetween(_card.clips[_prevClip], _clipTime, idle, _clipTime, k) : _view.PoseBetween(idle, _clipTime, _card.clips[_clipName], _clipTime, k);
                }
                else ok = _view.Pose(_card.clips[_clipName], _clipTime, _clipFollow, out _);
                if (!ok) { Say("That clip was recorded on a different body: run the trials again."); _clipName = null; _view.RestPose(); }
            }
            else _shownClip = null;
        }

        // ---------------- Tools ----------------

        void Tools(Camera cam, Ray ray, bool overUI)
        {
            var bodyRay = new Ray(_bodyRoot.InverseTransformPoint(ray.origin), _bodyRoot.InverseTransformDirection(ray.direction));
            Vector3 OnPlane(Vector3 through)
            {
                var plane = new Plane(-_bodyRoot.InverseTransformDirection(cam.transform.forward), through);
                return plane.Raycast(bodyRay, out float t) ? bodyRay.GetPoint(t) : through;
            }

            // Dragging an end handle (Move ends).
            if (_dragging)
            {
                if (Input.GetMouseButton(0)) { _s.MoveEnd(_dragSection, _dragB, OnPlane(_planePoint)); }
                else { _dragging = false; Say(_s.Summary()); }
                return;
            }
            // Drawing a new section.
            if (_drawing)
            {
                _drawEnd = OnPlane(_drawStart);
                _drawLine.positionCount = 2;
                _drawLine.widthMultiplier = Mathf.Max(0.002f, _s.S(_drawParent).MaxRadius * 0.3f);
                _drawLine.SetPosition(0, _bodyRoot.TransformPoint(_drawStart));
                _drawLine.SetPosition(1, _bodyRoot.TransformPoint(_drawEnd));
                if (!Input.GetMouseButton(0))
                {
                    _drawing = false; _drawLine.positionCount = 0;
                    if (Vector3.Distance(_drawStart, _drawEnd) > BodyGraph.MinLength * 5f)
                    {
                        _s.BeginChange();
                        _selected = _s.AddSection(_drawParent, _drawAttach, _drawEnd, _drawShape);
                        Say($"Drew section {_selected} from section {_drawParent}. Give it a joint at its base (right panel) if it should bend.");
                    }
                }
                return;
            }
            if (!Input.GetMouseButtonDown(0) || overUI) return;

            if (_tool == BodyTool.MoveEnds && _selected >= 0 && _selected < _s.body.sections.Count)
            {
                // Grab the handle nearest the mouse on screen.
                var sec = _s.S(_selected);
                float da = ScreenDist(cam, sec.a), db = ScreenDist(cam, sec.b);
                float grab = 24f;
                if (Mathf.Min(da, db) < grab)
                {
                    _dragB = db <= da;
                    _dragSection = _selected;
                    _planePoint = _dragB ? sec.b : sec.a;
                    _s.BeginChange();
                    _dragging = true;
                    return;
                }
            }
            int hit = BodyEditorView.Pick(_s.body, ray, _bodyRoot, out float along);
            if (hit < 0) return;
            switch (_tool)
            {
                case BodyTool.Select:
                case BodyTool.MoveEnds:
                    _selected = hit; _viewDirty = true; break;
                case BodyTool.Draw:
                    _drawParent = hit;
                    _drawAttach = _s.S(hit).shape == SectionShape.Blob ? 1f : along;
                    _drawStart = _s.body.PointOn(hit, _drawAttach);
                    _drawEnd = _drawStart;
                    _drawing = true;
                    break;
                case BodyTool.Split:
                    _s.BeginChange();
                    int ni = _s.SplitAt(hit, along, _splitJoint);
                    if (ni >= 0) { _selected = ni; Say($"Split section {hit} at {along:P0} with a {_splitJoint} joint between the halves."); }
                    else Say("A ball can't be split.");
                    break;
            }
        }

        float ScreenDist(Camera cam, Vector3 bodyPoint)
        {
            var sp = cam.WorldToScreenPoint(_bodyRoot.TransformPoint(bodyPoint));
            if (sp.z < 0f) return float.MaxValue;
            return Vector2.Distance(sp, Input.mousePosition);
        }

        /// <summary>Little balls at the selected section's ends (Move ends tool) and at every joint.</summary>
        void Handles()
        {
            foreach (var h in _handles) Destroy(h);
            _handles.Clear();
            if (Playing) return;
            float scale = 0.02f;
            foreach (var sec in _s.body.sections) scale = Mathf.Max(scale, sec.MaxRadius);
            scale = Mathf.Clamp(scale * 0.35f, 0.004f, 0.2f);
            for (int i = 0; i < _s.body.sections.Count; i++)
            {
                var sec = _s.S(i);
                if (sec.joint.IsJoint) Ball(sec.a, scale * 0.9f, JointColor(sec.joint.kind));
            }
            if (_tool == BodyTool.MoveEnds && _selected >= 0 && _selected < _s.body.sections.Count)
            {
                var sec = _s.S(_selected);
                Ball(sec.a, scale * 1.2f, new Color(0.2f, 0.6f, 1f));
                Ball(sec.b, scale * 1.2f, new Color(1f, 0.85f, 0.2f));
            }
        }

        public static Color JointColor(JointKind k) => k switch
        {
            JointKind.Hinge => new Color(0.2f, 0.8f, 1f),
            JointKind.Ball => new Color(1f, 0.4f, 0.9f),
            JointKind.Flexible => new Color(0.5f, 1f, 0.4f),
            _ => Color.gray,
        };

        void Ball(Vector3 at, float r, Color c)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(_bodyRoot, false);
            g.transform.localPosition = at;
            g.transform.localScale = Vector3.one * r * 2f;
            var mat = new Material(Shader.Find("Sprites/Default")) { color = c };
            g.GetComponent<MeshRenderer>().sharedMaterial = mat;
            _handles.Add(g);
        }

        // ---------------- Trials ----------------

        public bool TrialRunning => _trial != null;

        void OnDestroy() { StopTrials(); _view?.Clear(); OrbitCamera.BlockInput = false; }
    }
}
