using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Evolution.Body;
using Evolution.Body.Trials;
using Evolution.Organism;
using Evolution.Viewing;
using UnityEngine;

namespace Evolution.BodyEditing
{
    public partial class BodyEditor
    {
        enum Popup { None, New, Open, SaveAs, Tissues, Help, ConfirmDiscard }

        Popup _popup;
        Action _afterConfirm;
        SectionShape _drawShape = SectionShape.Tube;
        JointKind _splitJoint = JointKind.Hinge;
        bool _typing;
        float _scale = 1f;
        readonly List<Rect> _uiRects = new List<Rect>();
        Vector2 _leftScroll, _rightScroll, _popupScroll, _cardScroll;
        GUIStyle _small, _title, _rich;
        int _ring = 0, _tissueSel = 0, _dragLine = -1;
        string _saveName = "";
        readonly Dictionary<string, string> _edits = new Dictionary<string, string>();
        string _lastChangeKey;
        Texture2D _crossTex;
        int _crossFor = -1;
        string _crossKey = "";

        bool MouseOverUI()
        {
            var mp = Input.mousePosition;
            var p = new Vector2(mp.x, Screen.height - mp.y) / _scale;
            foreach (var r in _uiRects) if (r.Contains(p)) return true;
            return false;
        }

        void Styles()
        {
            if (_small != null) return;
            _small = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true };
            _title = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold };
            _rich = new GUIStyle(_small) { richText = true };
        }

        void OnGUI()
        {
            if (_s == null) return;
            Styles();
            // The interface size is shared with the game (UI − / + in the top bar); until one is chosen it follows the screen.
            _scale = UiKit.ScaleChosen ? UiKit.Scale : Mathf.Clamp(Screen.height / 900f, 1f, 2.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(_scale, _scale, 1f));
            float w = Screen.width / _scale, h = Screen.height / _scale;
            if (Event.current.type == EventType.Layout) _uiRects.Clear();
            DrawTryLabels();   // steps 236-238: a label over each try while the trials run
            float top = TopBarHeight(w), statusH = 44f;
            TopBar(new Rect(0, 0, w, top));
            float colY = top + 2f, colH = Mathf.Max(60f, h - colY - statusH - 2f);
            float lw = Mathf.Min(250f, w - 12f), rw = Mathf.Min(360f, w - 12f);
            if (_leftOpen) LeftPanel(new Rect(0, colY, lw, colH));
            else if (Tab(new Rect(0, colY, 80, 24), "▸ Tools")) { _leftOpen = true; if (w < lw + rw + 40f) _rightOpen = false; }
            if (_rightOpen) RightPanel(new Rect(w - rw, colY, rw, colH));
            else if (Tab(new Rect(w - 96, colY, 96, 24), "◂ Section")) { _rightOpen = true; if (w < lw + rw + 40f) _leftOpen = false; }
            StatusBar(new Rect(0, h - statusH, w, statusH));
            BranchBanner(UiKit.Fit(new Rect(w * 0.5f - 280, colY + 2f, 560, 56), w, h));
            if (_popup != Popup.None) PopupWindow(UiKit.Fit(new Rect(w * 0.5f - 300, top + 36f, 600, h - top - 90f), w, h));
            _typing = GUIUtility.keyboardControl != 0;
        }

        void Area(Rect r) { _uiRects.Add(r); GUI.Box(r, GUIContent.none); }
        void Change(string key) { if (_lastChangeKey == key) return; _lastChangeKey = key; _s.BeginChange(); }
        void Done() { _lastChangeKey = null; }

        // ---------------- Top bar ----------------

        string _menuOpen;
        bool _leftOpen = true, _rightOpen = true;

        List<UiKit.Item> MenuItems()
        {
            var it = new List<UiKit.Item>();
            switch (_menuOpen)
            {
                case "File":
                    it.Add(new UiKit.Item("New…", () => Guard(() => _popup = Popup.New)));
                    it.Add(new UiKit.Item("Open…", () => Guard(() => _popup = Popup.Open)));
                    it.Add(new UiKit.Item("Save", () => Say("Saved to " + _s.Save())));
                    it.Add(new UiKit.Item("Save as…", () => { _saveName = _s.designName; _popup = Popup.SaveAs; }));
                    break;
                case "Edit":
                    it.Add(new UiKit.Item("Undo", () => _s.Undo(), _s.CanUndo));
                    it.Add(new UiKit.Item("Redo", () => _s.Redo(), _s.CanRedo));
                    it.Add(new UiKit.Item("Tissues…", () => _popup = Popup.Tissues));
                    it.Add(new UiKit.Item("Left/right symmetry", () => _s.symmetry = !_s.symmetry, true, _s.symmetry));
                    break;
                case "View":
                    it.Add(new UiKit.Item("Cut-away", () => { _view.cutAway = !_view.cutAway; _viewDirty = true; }, true, _view.cutAway));
                    it.Add(new UiKit.Item("Frame", Frame));
                    break;
            }
            return it;
        }

        float TopBarHeight(float w)
        {
            var items = MenuItems();
            return 32f + (items.Count > 0 ? UiKit.FlowHeight(w - 16f, items, GUI.skin.button) + 2f : 0f);
        }

        void TopBar(Rect r)
        {
            Area(r);
            GUILayout.BeginArea(new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 6));
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Body Editor — {_s.designName}{(_s.dirty ? " *" : "")}", _title, GUILayout.MaxWidth(Mathf.Min(250f, r.width * 0.3f)));
            foreach (var id in new[] { "File", "Edit", "View" }) UiKit.MenuButton(ref _menuOpen, id, GUI.skin.button, null);
            if (GUILayout.Button("Help")) _popup = Popup.Help;
            GUILayout.FlexibleSpace();
            GUILayout.Label($"UI {_scale * 100f:0}%", _small, GUILayout.Width(52));
            if (GUILayout.Button("−", GUILayout.Width(24))) UiKit.Scale = _scale - 0.1f;
            if (GUILayout.Button("+", GUILayout.Width(24))) UiKit.Scale = _scale + 0.1f;
            GUILayout.EndHorizontal();
            var items = MenuItems();
            if (items.Count > 0) UiKit.Flow(r.width - 16f, items, GUI.skin.button);
            GUILayout.EndArea();
        }

        bool Tab(Rect r, string label) { _uiRects.Add(r); return GUI.Button(r, label); }
        bool HideButton(string label) { GUILayout.BeginHorizontal(); GUILayout.FlexibleSpace(); bool b = GUILayout.Button(label); GUILayout.EndHorizontal(); return b; }

        void Guard(Action a) { if (_s.dirty) { _afterConfirm = a; _popup = Popup.ConfirmDiscard; } else a(); }

        // ---------------- Left: tools and body ----------------

        void LeftPanel(Rect r)
        {
            Area(r);
            GUILayout.BeginArea(new Rect(r.x + 6, r.y + 4, r.width - 12, r.height - 8));
            if (HideButton("Hide ◂")) _leftOpen = false;
            _leftScroll = GUILayout.BeginScrollView(_leftScroll);
            GUILayout.Label("Tools", _title);
            GUI.enabled = !Playing;
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(_tool == BodyTool.Select, "Select", "Button")) SetTool(BodyTool.Select);
            if (GUILayout.Toggle(_tool == BodyTool.Draw, "Draw section", "Button")) SetTool(BodyTool.Draw);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(_tool == BodyTool.MoveEnds, "Move ends", "Button")) SetTool(BodyTool.MoveEnds);
            if (GUILayout.Toggle(_tool == BodyTool.Split, "Split (add joint)", "Button")) SetTool(BodyTool.Split);
            GUILayout.EndHorizontal();
            GUI.enabled = true;
            switch (_tool)
            {
                case BodyTool.Select: GUILayout.Label("Click a section to edit it on the right. Delete removes it and what grows from it.", _small); break;
                case BodyTool.Draw:
                    GUILayout.Label("Press on a section where the new one should grow from, drag out to its end, and let go. " +
                                    "It starts with its parent's tissue rings and no joint.", _small);
                    _drawShape = (SectionShape)GUILayout.Toolbar((int)_drawShape, new[] { "Tube", "Ball", "Cone" });
                    break;
                case BodyTool.MoveEnds:
                    GUILayout.Label("Drag the selected section's ends: blue = its base (slides along the parent), yellow = its tip " +
                                    "(what grows from it comes along). Ends move in the plane facing you: turn the view to move in depth.", _small);
                    break;
                case BodyTool.Split:
                    GUILayout.Label("Click a section where it should bend: it is cut in two there with a joint between the halves.", _small);
                    _splitJoint = (JointKind)GUILayout.Toolbar((int)_splitJoint, new[] { "Fused", "Hinge", "Ball", "Flexible" });
                    break;
            }
            GUILayout.Space(6);
            GUILayout.Label("Sections", _title);
            for (int i = 0; i < _s.body.sections.Count; i++)
            {
                var sec = _s.S(i);
                int depth = 0; for (int p = sec.parent; p >= 0; p = _s.S(p).parent) depth++;
                string j = sec.joint.IsJoint ? $" ◆{sec.joint.kind}" : "";
                if (GUILayout.Toggle(_selected == i, $"{new string(' ', depth * 2)}{i} {sec.shape} {sec.label}{j}", "Button"))
                    if (_selected != i) { _selected = i; _ring = 0; _viewDirty = true; }
            }
            GUILayout.Space(6);
            GUILayout.Label("Whole body", _title);
            GUILayout.Label("Soil-taking tissue in the ground (below the line) roots the body: it stays where it is.", _small);
            var st = _s.Stats;
            if (st != null)
            {
                GUILayout.Label($"Mass {Grams(st.mass)}, height {st.height * 100f:0.#} cm\n" +
                                $"Joints {st.jointCount} ({st.poweredJoints} with muscle)\n" +
                                $"Upkeep {st.energyUpkeep:0.###}/day, lifespan {st.lifespanDays:0} days\n" +
                                $"Eats: {(st.canEat ? $"yes (gut {st.gutVolume * 1e6f:0.#} cm³)" : "no")}, catches light: {st.lightCapture:0.####} m²\n" +
                                $"{(st.Floats ? "Floats" : "Sinks")} in water; grip {st.grip:0.00}\n" +
                                $"It {st.Abilities()}", _small);
                foreach (var a in _s.Advice()) GUILayout.Label("• " + a, _small);
            }
            else GUILayout.Label("<color=#ff8866>Can't be built: " + _s.Problem + "</color>", _rich);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void SetTool(BodyTool t) { if (_tool != t) { _tool = t; _viewDirty = true; } }

        static string Grams(float kg) => kg < 1f ? $"{kg * 1000f:0.#} g" : $"{kg:0.##} kg";

        // ---------------- Right: section, joint, rings, features / trials ----------------

        int _rightTab;

        void RightPanel(Rect r)
        {
            Area(r);
            GUILayout.BeginArea(new Rect(r.x + 6, r.y + 4, r.width - 12, r.height - 8));
            if (HideButton("Hide ▸")) _rightOpen = false;
            _rightTab = GUILayout.Toolbar(_rightTab, new[] { "Section", "Trials" });
            if (_rightTab == 0)
            {
                _rightScroll = GUILayout.BeginScrollView(_rightScroll);
                if (_selected >= 0 && _selected < _s.body.sections.Count) SectionPanel(_selected);
                GUILayout.EndScrollView();
            }
            else TrialsPanel();
            GUILayout.EndArea();
        }

        void SectionPanel(int i)
        {
            var sec = _s.S(i);
            int twin = _s.Twin(i);
            GUILayout.Label($"Section {i}{(twin >= 0 && _s.symmetry ? $" (mirrored on {twin})" : "")}", _title);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Label", GUILayout.Width(60));
            string label = GUILayout.TextField(sec.label);
            if (label != sec.label) { Change("label" + i); sec.label = label; _s.Notify(); }
            GUILayout.EndHorizontal();
            GUILayout.Label(sec.parent < 0 ? "The root section: everything grows from it." : $"Grows from section {sec.parent}, {sec.attach:P0} along it.", _small);

            var shape = (SectionShape)GUILayout.Toolbar((int)sec.shape, new[] { "Tube", "Ball", "Cone" });
            if (shape != sec.shape) { _s.BeginChange(); _s.SetShape(i, shape); }
            float len = Num("len" + i, "Length (cm)", sec.Length * 100f);
            if (Mathf.Abs(len - sec.Length * 100f) > 1e-3f && len > 0.1f) { Change("len" + i); _s.MoveEnd(i, true, sec.a + sec.Direction * len / 100f); }
            if (sec.shape == SectionShape.Blob)
            {
                float rr = Num("r0" + i, "Radius (cm)", sec.r0 * 100f);
                if (rr != sec.r0 * 100f) { Change("r0" + i); _s.SetRadii(i, rr / 100f, sec.r1); }
            }
            else
            {
                float r0 = Num("r0" + i, "Radius at base (cm)", sec.r0 * 100f);
                if (r0 != sec.r0 * 100f) { Change("r0" + i); _s.SetRadii(i, r0 / 100f, sec.r1); }
                if (sec.shape == SectionShape.Tube)
                {
                    float r1 = Num("r1" + i, "Radius at tip (cm)", sec.r1 * 100f);
                    if (r1 != sec.r1 * 100f) { Change("r1" + i); _s.SetRadii(i, sec.r0, r1 / 100f); }
                    float asp = Slider("Flatness (wing, fin)", sec.aspect, 1f, 20f, "0.0");
                    if (asp != sec.aspect) { Change("asp" + i); _s.SetFlat(i, asp, sec.flatNormal); }
                    if (sec.aspect > 1.01f)
                    {
                        GUILayout.BeginHorizontal();
                        GUILayout.Label("Flat side faces:", _small, GUILayout.Width(95));
                        if (GUILayout.Button("Up")) { _s.BeginChange(); _s.SetFlat(i, sec.aspect, Vector3.up); }
                        if (GUILayout.Button("Side")) { _s.BeginChange(); _s.SetFlat(i, sec.aspect, Vector3.right); }
                        if (GUILayout.Button("Front")) { _s.BeginChange(); _s.SetFlat(i, sec.aspect, Vector3.forward); }
                        GUILayout.EndHorizontal();
                    }
                }
            }
            int stage = GUILayout.Toolbar(sec.appearsAt, new[] { "From birth", "Adolescent", "Adult" });
            if (stage != sec.appearsAt) { _s.BeginChange(); _s.Edit(i, (x, _) => x.appearsAt = stage); }
            GUILayout.BeginHorizontal();
            if (i > 0 && GUILayout.Button("Delete")) { _s.BeginChange(); _s.Delete(i); _selected = Mathf.Min(sec.parent, _s.body.sections.Count - 1); return; }
            if (i > 0 && twin < 0 && GUILayout.Button("Mirror copy")) { _s.BeginChange(); int m = _s.MirrorCopy(i); if (m >= 0) Say($"Copied to the other side as section {m}."); }
            GUILayout.EndHorizontal();

            JointPanel(i);
            RingsPanel(i);
            FeaturesPanel(i);
        }

        void JointPanel(int i)
        {
            var sec = _s.S(i);
            GUILayout.Space(6);
            GUILayout.Label("Joint at its base", _title);
            if (sec.parent < 0) { GUILayout.Label("The root has nothing to bend against.", _small); return; }
            var j = sec.joint;
            var kind = (JointKind)GUILayout.Toolbar((int)j.kind, new[] { "Fused", "Hinge", "Ball", "Flexible" });
            if (kind != j.kind) { _s.BeginChange(); _s.SetJoint(i, kind, j.maxBend, j.bendLength, j.axis); }
            GUILayout.Label(j.kind switch
            {
                JointKind.Hinge => "Bends one way, about one axis (a knee).",
                JointKind.Ball => "Bends any way (a hip, a shoulder).",
                JointKind.Flexible => "Soft: bends a little anywhere (a tentacle, a stalk).",
                _ => "No joint: fixed to its parent.",
            }, _small);
            if (!j.IsJoint) return;
            float bend = Slider("Most it bends (°)", j.maxBend, 1f, 180f, "0");
            float span = Slider("Bend spread (radii)", j.bendLength, 0.2f, 6f, "0.0");
            if (bend != j.maxBend || span != j.bendLength) { Change("joint" + i); _s.SetJoint(i, j.kind, bend, span, j.axis); }
            if (j.kind == JointKind.Hinge)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Hinge axis:", _small, GUILayout.Width(70));
                if (GUILayout.Toggle(Vector3.Dot(j.axis, Vector3.right) > 0.9f, "Side (x)", "Button")) SetAxis(i, Vector3.right);
                if (GUILayout.Toggle(Vector3.Dot(j.axis, Vector3.up) > 0.9f, "Up (y)", "Button")) SetAxis(i, Vector3.up);
                if (GUILayout.Toggle(Vector3.Dot(j.axis, Vector3.forward) > 0.9f, "Front (z)", "Button")) SetAxis(i, Vector3.forward);
                GUILayout.EndHorizontal();
            }
            var st = _s.Stats;
            if (st != null && i < st.jointBend.Length)
            {
                GUILayout.Label($"Really bends {st.jointBend[i] * Mathf.Rad2Deg:0}°{(string.IsNullOrEmpty(st.bendLimitedBy[i]) ? "" : $" (held back by {st.bendLimitedBy[i]})")}; " +
                                $"pulls with {st.jointTorque[i]:0.###} N·m{(st.jointTorque[i] <= 0f ? " — nothing pulls it: put muscle in a ring that crosses it" : "")}.", _small);
            }
        }

        void SetAxis(int i, Vector3 axis)
        {
            var j = _s.S(i).joint;
            if (Vector3.Dot(j.axis, axis) > 0.99f) return;
            _s.BeginChange(); _s.SetJoint(i, j.kind, j.maxBend, j.bendLength, axis);
        }

        // ---------------- Tissue rings ----------------

        void RingsPanel(int i)
        {
            var sec = _s.S(i);
            GUILayout.Space(6);
            GUILayout.Label("Tissue rings", _title);
            GUILayout.Label("The lines drawn across the section split it into rings, centre to surface. Drag a line to move it, " +
                            "click a ring to pick it, then choose its tissue.", _small);
            _ring = Mathf.Clamp(_ring, 0, sec.layers.Count - 1);

            // The section seen end-on.
            CrossSection(i);
            var texRect = GUILayoutUtility.GetRect(150, 150, GUILayout.ExpandWidth(false));
            texRect.x += (330 - 150) * 0.5f;
            if (_crossTex != null) GUI.DrawTexture(texRect, _crossTex);

            // The radius bar: rings as coloured spans, lines as handles.
            var bar = GUILayoutUtility.GetRect(320, 30);
            var e = Event.current;
            float inner = 0f;
            for (int k = 0; k < sec.layers.Count; k++)
            {
                var l = sec.layers[k];
                var span = new Rect(bar.x + bar.width * inner, bar.y, bar.width * (l.outer - inner), bar.height);
                var prev = GUI.color;
                GUI.color = _view.tissueColors.Length > l.tissue ? _view.tissueColors[l.tissue] : Color.magenta;
                GUI.DrawTexture(span, Texture2D.whiteTexture);
                GUI.color = prev;
                if (k == _ring) GUI.Box(span, GUIContent.none);
                if (e.type == EventType.MouseDown && span.Contains(e.mousePosition) && _dragLine < 0 && !NearLine(sec, bar, e.mousePosition.x, out _)) { _ring = k; e.Use(); }
                inner = l.outer;
            }
            var lines = BodyEditSession.Lines(sec);
            for (int k = 0; k < lines.Length; k++)
            {
                float x = bar.x + bar.width * lines[k];
                GUI.DrawTexture(new Rect(x - 1.5f, bar.y - 4, 3, bar.height + 8), Texture2D.whiteTexture);
            }
            if (e.type == EventType.MouseDown && bar.Contains(e.mousePosition) && NearLine(sec, bar, e.mousePosition.x, out int nearest))
            { _dragLine = nearest; _s.BeginChange(); e.Use(); }
            if (_dragLine >= 0 && e.type == EventType.MouseDrag)
            { _s.MoveLine(i, _dragLine, Mathf.InverseLerp(bar.x, bar.xMax, e.mousePosition.x)); e.Use(); }
            if (_dragLine >= 0 && e.type == EventType.MouseUp) { _dragLine = -1; e.Use(); }
            GUILayout.Label("centre ←                                        → surface", _small);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Draw a line through this ring"))
            {
                float lo = _ring == 0 ? 0f : sec.layers[_ring - 1].outer, hi = sec.layers[_ring].outer;
                if (hi - lo > 0.05f) { _s.BeginChange(); _s.AddLine(i, (lo + hi) * 0.5f); }
                else Say("That ring is too thin to split.");
            }
            if (sec.layers.Count > 1 && GUILayout.Button("Remove its outer line"))
            {
                _s.BeginChange();
                _s.RemoveLine(i, Mathf.Min(_ring, sec.layers.Count - 2));
                _ring = Mathf.Min(_ring, _s.S(i).layers.Count - 1);
            }
            GUILayout.EndHorizontal();

            var ring = _s.S(i).layers[_ring];
            float lo2 = _ring == 0 ? 0f : _s.S(i).layers[_ring - 1].outer;
            GUILayout.Label($"Ring {_ring + 1} of {_s.S(i).layers.Count}: from {lo2:P0} to {ring.outer:P0} of the radius — <b>{_s.body.tissues[ring.tissue].name}</b>", _rich);
            GUILayout.Label("Fill it with:", _small);
            int cols = 3, n = _s.body.tissues.Count;
            for (int t0 = 0; t0 < n; t0 += cols)
            {
                GUILayout.BeginHorizontal();
                for (int t = t0; t < Mathf.Min(n, t0 + cols); t++)
                {
                    var prev = GUI.backgroundColor;
                    GUI.backgroundColor = _view.tissueColors.Length > t ? _view.tissueColors[t] : Color.white;
                    if (GUILayout.Toggle(ring.tissue == t, _s.body.tissues[t].name, "Button") && ring.tissue != t) { _s.BeginChange(); _s.SetRingTissue(i, _ring, t); }
                    GUI.backgroundColor = prev;
                }
                GUILayout.EndHorizontal();
            }
            if (GUILayout.Button("More tissues…")) _popup = Popup.Tissues;
            float fill = Slider("Solid share", ring.fill, 0.001f, 1f, "0.000");
            float cover = Slider("Goes round", ring.cover, 0.01f, 1f, "0.00");
            if (fill != ring.fill || cover != ring.cover) { Change("fill" + i + "/" + _ring); _s.SetRingFill(i, _ring, fill, cover); }
            GUILayout.Label("Solid share: the rest is air (a leafy crown is mostly air). Goes round: fur only on the back covers part of the way round.", _small);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Same rings below it")) { _s.BeginChange(); Say($"Copied to {_s.CopyRingsTo(i, true, false)} sections."); }
            if (GUILayout.Button("Same rings everywhere")) { _s.BeginChange(); Say($"Copied to {_s.CopyRingsTo(i, false, true)} sections."); }
            GUILayout.EndHorizontal();
        }

        static bool NearLine(Section sec, Rect bar, float x, out int line)
        {
            line = -1; float best = 6f;
            var lines = BodyEditSession.Lines(sec);
            for (int k = 0; k < lines.Length; k++)
            {
                float d = Mathf.Abs(bar.x + bar.width * lines[k] - x);
                if (d < best) { best = d; line = k; }
            }
            return line >= 0;
        }

        /// <summary>Draws the section end-on (an ellipse for a flat section) with its rings in their tissues' colours.</summary>
        void CrossSection(int i)
        {
            var sec = _s.S(i);
            string key = string.Join(",", sec.layers.Select(l => $"{l.tissue}:{l.outer:0.000}:{l.cover:0.00}")) + $"|{sec.aspect:0.00}|{_ring}|{_view.tissueColors.Length}";
            if (_crossTex != null && _crossFor == i && key == _crossKey) return;
            _crossFor = i; _crossKey = key;
            const int N = 128;
            if (_crossTex == null) _crossTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color32[N * N];
            float asp = Mathf.Clamp(sec.aspect, 1f, 6f);   // drawn up to 6:1 so thin wings stay visible
            float sx = asp, sy = 1f / asp, norm = Mathf.Max(sx, sy);
            sx /= norm; sy /= norm;
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                float r = Mathf.Sqrt((u / sx) * (u / sx) + (v / sy) * (v / sy)) / 0.95f;
                Color c = new Color(0, 0, 0, 0);
                if (r <= 1f)
                {
                    float ang = Mathf.Repeat(Mathf.Atan2(v, u) / (2f * Mathf.PI) + 0.25f, 1f);
                    float inner = 0f;
                    for (int k = 0; k < sec.layers.Count; k++)
                    {
                        var l = sec.layers[k];
                        if (r <= l.outer)
                        {
                            bool covered = Mathf.Abs(ang - 0.5f) * 2f <= l.cover + 1e-3f;   // a partial ring covers the top (the back)
                            c = covered ? (l.tissue < _view.tissueColors.Length ? _view.tissueColors[l.tissue] : Color.magenta) : new Color(0.15f, 0.15f, 0.15f, 0.4f);
                            if (k == _ring) c = Color.Lerp(c, Color.white, 0.25f);
                            if (l.outer - r < 0.015f || (k > 0 && r - inner < 0.015f)) c = Color.black;   // the drawn lines
                            break;
                        }
                        inner = l.outer;
                    }
                }
                px[y * N + x] = c;
            }
            _crossTex.SetPixels32(px);
            _crossTex.Apply();
        }

        // ---------------- Features ----------------

        static readonly FeatureKind[] FeatureKinds = (FeatureKind[])Enum.GetValues(typeof(FeatureKind));

        void FeaturesPanel(int i)
        {
            GUILayout.Space(6);
            GUILayout.Label("Offspring (eating and seeing come from tissue traits: Takes in, and the light sense)", _title);
            foreach (var k in FeatureKinds)
            {
                var f = _s.FeatureOn(i, k);
                bool on = GUILayout.Toggle(f != null, " " + FeatureName(k));
                if (on != (f != null)) { _s.BeginChange(); f = _s.SetFeature(i, k, on); }
                if (f == null) continue;
                FeatureSlider(f, "Puts offspring down (m)", ref f.size, 0f, 50f);
            }
        }

        static string FeatureName(FeatureKind k) => k == FeatureKind.Offspring ? "Offspring spread" : k.ToString();

        void FeatureSlider(BodyFeature f, string label, ref float v, float min, float max, float show = 1f)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Space(14);
            GUILayout.Label($"{label}: {(v * show).ToString(show > 1f ? "0.0" : "0.###")}", _small, GUILayout.Width(150));
            float nv = GUILayout.HorizontalSlider(v, min, max);
            GUILayout.EndHorizontal();
            if (!Mathf.Approximately(nv, v)) { Change($"feat{f.section}{f.kind}"); v = nv; _s.Notify(); }
        }

        // ---------------- Trials ----------------

        static readonly string[] ClipOrder = { "run", "walk", "climb30", "climb60", "climb90", "climb180", "swim", "flap", "glide", "hover", "jump", "search", "attack", "righting" };

        void TrialsPanel()
        {
            GUILayout.Label("Ability trials", _title);
            GUILayout.Label("The same trials the game runs on every new body, in its physics: each one tries many ways of moving and keeps the best.", _small);
            if (TrialRunning)
            {
                GUILayout.Label($"All trials: {_trial.Progress:P0}", _small);
                var bar = GUILayoutUtility.GetRect(320, 12);
                GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * _trial.Progress, bar.height), Texture2D.whiteTexture);
                WatchPanel();
                if (GUILayout.Button("Stop")) { StopTrials(); _viewDirty = true; }
                return;
            }
            GUI.enabled = _s.Problem == null;
            if (GUILayout.Button(_card == null ? "Run all trials" : "Run all trials again")) StartTrials();
            // Step 239: another round from its best so far; a result replaces the old one only where it is better.
            if (_card != null && !_cardStale && GUILayout.Button(new GUIContent("Train more", "Runs another round of trials, starting from the best movement found so far. Each number (and its clip) is kept from whichever round did better."))) TrainMore();
            GUI.enabled = true;
            if (_card != null && !_cardStale && _card.tolerance != null && GUILayout.Button(new GUIContent("Run the trials wounded", "Step 229c: every trial again on its wounded body, as it is halfway to dead (crushed joints limp, cut-off sections gone, dents and cuts drawn dark red).")))
                StartWoundedTrials();
            if (_card == null) return;
            if (_cardStale) GUILayout.Label("<color=#ffcc66>The body changed since these results: run the trials again.</color>", _rich);

            GUILayout.Label("Watch a clip:", _small);
            var names = ClipOrder.Where(_card.clips.ContainsKey).Concat(_card.clips.Keys.Where(k => !ClipOrder.Contains(k))).ToList();
            for (int k = 0; k < names.Count; k += 4)
            {
                GUILayout.BeginHorizontal();
                foreach (var n in names.Skip(k).Take(4))
                    if (GUILayout.Toggle(_clipName == n, n, "Button") && _clipName != n) { _clipName = n; _clipTime = 0f; _viewDirty = true; }
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("Run one trial again and watch it:", _small);
            var stages = new List<string> { "run", "climb", "cling", "swim", "fly", "jump", "search", "attack", "carry", "fall", "righting" };
            for (int k = 0; k < stages.Count; k += 5)
            {
                GUILayout.BeginHorizontal();
                foreach (var st in stages.Skip(k).Take(5))
                    if (GUILayout.Button(st)) StartTrials(new[] { st });
                GUILayout.EndHorizontal();
            }
            if (Playing)
            {
                GUILayout.BeginHorizontal();
                _clipSpeed = Slider("Speed", _clipSpeed, 0.1f, 2f, "0.0");
                _clipFollow = GUILayout.Toggle(_clipFollow, "Stay in place", GUILayout.Width(100));
                GUILayout.EndHorizontal();
                if (GUILayout.Button("Stop the clip (back to editing)")) { _clipName = null; _view.RestPose(); _viewDirty = true; }
            }

            _cardScroll = GUILayout.BeginScrollView(_cardScroll);
            GUILayout.Label(CardText(_card, _s.Stats), _rich);
            if (_card.wounded != null) GUILayout.Label("<b>Wounded</b> (50% or more of the way to dead): " + _card.wounded.Summary(), _rich);   // (232)
            // Phase 25 (step 223): its temperature trial, on the card (run again when the card changes).
            if (_tempFor != _card || _tempCard == null)
            {
                _tempFor = _card;
                try { _tempCard = Creatures.TemperatureTrial.Run(Creatures.CreatureForm.FromGraph(_s.body), new Sim.SimSettings()); } catch { _tempCard = null; }
            }
            if (_tempCard != null) GUILayout.Label("<b>Temperature</b>: " + _tempCard.Describe(), _rich);
            bool heatView = GUILayout.Toggle(_showHeat, "Colour by heat (red holds its heat, blue loses it fastest)");
            if (heatView != _showHeat) { _showHeat = heatView; _viewDirty = true; }
            GUILayout.EndScrollView();
        }

        static string Speed(float v) => v <= 0.0005f ? "<color=#ff8866>can't</color>" : $"{v * 100f:0.#} cm/s";

        public static string CardText(AbilityCard c, BodyStats st)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("<b>Moving</b>");
            sb.AppendLine($"Run {Speed(c.run)}, walk {Speed(c.walk)} (cost {c.walkCostPerMetre:0.###}/m)");
            for (int k = 0; k < c.climb.Length; k++) sb.AppendLine($"Climb {c.climbAngles[k]:0}°: {Speed(c.climb[k])}");
            sb.AppendLine($"Steepest it holds {c.steepestHold:0}°; clings to a slick bar: {(c.clingSlickBar < 0 ? "no" : $"{c.clingSlickBar:0.00}")}, hangs {c.hangSeconds:0.#} s");
            sb.AppendLine($"Swim {Speed(c.swimSurface)} at the surface, {Speed(c.swimSubmerged)} under; {c.buoyancy}{(c.holdsDepth ? ", holds its depth" : "")}");
            sb.AppendLine(c.canTakeOff ? $"Flies {Speed(c.flySpeed)}{(c.canHover ? ", hovers" : "")}" : "Can't take off");
            sb.AppendLine(c.glideRatio > 0f ? $"Glides {c.glideRatio:0.0} m forward per m down" : "Doesn't glide");
            sb.AppendLine($"Jumps {c.jumpHeight * 100f:0.#} cm up, {c.jumpDistance * 100f:0.#} cm far{(c.jumpLandingSafe ? "" : " (hard landing)")}");
            sb.AppendLine("<b>Eating and fighting</b>");
            if (st != null) sb.AppendLine(st.canEat ? $"Can eat: mouth {st.mouthOpening * 100f:0.#} cm, gut {st.gutVolume * 1e6f:0.#} cm³" : "<color=#ff8866>Can't eat</color> (needs a mouth on a section with gut)");
            sb.AppendLine($"Reaches {c.reachHeight * 100f:0.#} cm up and {c.reachForward * 100f:0.#} cm forward with its mouth; eyes at {c.eyeHeight * 100f:0.#} cm");
            if (c.attacks.Count == 0) sb.AppendLine("No attacks");
            for (int k = 0; k < c.attacks.Count; k++)
            {
                var a = c.attacks[k];
                sb.AppendLine($"{(k == c.bestAttack ? "★ " : "")}{a.source}: {a.damage:0.##} {a.type} damage, reach {a.reach * 100f:0.#} cm, every {a.cooldown:0.##} s" +
                              (a.holdMass > 0f ? $", holds {Grams(a.holdMass)}" : ""));
            }
            sb.AppendLine("<b>Body</b>");
            sb.AppendLine($"Carries {Grams(c.carryMass)}, takes {Grams(c.crushMass)} on top before it is crushed");
            sb.AppendLine($"Safe fall: {(float.IsPositiveInfinity(c.safeFall) ? "any height" : $"{c.safeFall:0.##} m")} (lands at up to {c.safeImpactSpeed:0.#} m/s)");
            sb.AppendLine($"{(c.rightsItself ? "Rights itself" : "Can't right itself")}");
            if (c.senses.Count > 0)
            {
                sb.AppendLine("<b>Senses</b>");
                foreach (var s in c.senses) sb.AppendLine($"{s.sense}: {s.range:0.##} m, {s.fieldOfView:0}° wide");
            }
            if (c.skipped.Count > 0) sb.AppendLine("<b>Skipped</b>\n" + string.Join(", ", c.skipped));
            if (c.notes.Count > 0) sb.AppendLine("<b>Notes</b>\n" + string.Join("\n", c.notes.Take(30)));
            return sb.ToString();
        }

        // ---------------- Status ----------------

        void StatusBar(Rect r)
        {
            Area(r);
            GUILayout.BeginArea(new Rect(r.x + 6, r.y + 3, r.width - 12, r.height - 6));
            GUILayout.Label(_hover >= 0 ? $"Section {_hover}: {_s.S(_hover).shape} {_s.S(_hover).label}, {_s.S(_hover).Length * 100f:0.#} cm" : "", _small);
            GUILayout.Label(Time.time - _messageTime < 10f ? _message : _s.Summary(), _small);
            GUILayout.EndArea();
        }

        // ---------------- Popups ----------------

        void PopupWindow(Rect r)
        {
            Area(r);
            GUI.Box(r, GUIContent.none);
            GUILayout.BeginArea(new Rect(r.x + 10, r.y + 8, r.width - 20, r.height - 16));
            GUILayout.BeginHorizontal();
            GUILayout.Label(_popup switch { Popup.New => "New body", Popup.Open => "Open a body", Popup.SaveAs => "Save as", Popup.Tissues => "Tissues", Popup.Help => "Body Editor help", _ => "Unsaved changes" }, _title);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Close", GUILayout.Width(60))) { _popup = Popup.None; GUIUtility.keyboardControl = 0; }
            GUILayout.EndHorizontal();
            _popupScroll = GUILayout.BeginScrollView(_popupScroll);
            switch (_popup)
            {
                case Popup.New:
                    GUILayout.Label("Start from:", _small);
                    foreach (var st in BodyEditSession.Starters)
                        if (GUILayout.Button(st)) { _popup = Popup.None; StopTrials(); Use(BodyEditSession.Start(st)); }
                    break;
                case Popup.Open:
                    var list = BodyEditSession.List();
                    if (list.Count == 0) GUILayout.Label("No saved bodies yet (Bodies/Designs).", _small);
                    foreach (var n in list)
                        if (GUILayout.Button(n)) { var s = BodyEditSession.Load(n); _popup = Popup.None; if (s != null) { StopTrials(); Use(s); } else Say("Couldn't open " + n); }
                    break;
                case Popup.SaveAs:
                    _saveName = GUILayout.TextField(_saveName);
                    if (BodyEditSession.List().Contains(BodyEditSession.SafeName(_saveName))) GUILayout.Label("A body with this name exists and will be replaced.", _small);
                    if (GUILayout.Button("Save")) { _s.designName = _saveName; Say("Saved to " + _s.Save()); _popup = Popup.None; }
                    break;
                case Popup.Tissues: TissuesDialog(); break;
                case Popup.Help: HelpText(); break;
                case Popup.ConfirmDiscard:
                    GUILayout.Label("The body has changes that aren't saved. Throw them away?", _small);
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("Save first")) { Say("Saved to " + _s.Save()); var a = _afterConfirm; _popup = Popup.None; a?.Invoke(); }
                    if (GUILayout.Button("Throw away")) { var a = _afterConfirm; _popup = Popup.None; a?.Invoke(); }
                    if (GUILayout.Button("Cancel")) _popup = Popup.None;
                    GUILayout.EndHorizontal();
                    break;
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void TissuesDialog()
        {
            GUILayout.Label("The body's tissues. Rings point at these, so changing one changes every ring made of it. " +
                            "Add a copy of a standard tissue, then change its values.", _small);
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(180));
            for (int t = 0; t < _s.body.tissues.Count; t++)
            {
                var prev = GUI.backgroundColor;
                GUI.backgroundColor = _view.tissueColors.Length > t ? _view.tissueColors[t] : Color.white;
                if (GUILayout.Toggle(_tissueSel == t, $"{_s.body.tissues[t].name} ({_s.TissueUses(t)})", "Button")) _tissueSel = t;
                GUI.backgroundColor = prev;
            }
            GUILayout.Space(6);
            GUILayout.Label("Add:", _small);
            foreach (var (name, make) in BodyEditSession.TissuePresets)
                if (GUILayout.Button("+ " + name)) { _s.BeginChange(); _tissueSel = _s.AddTissue(make()); }
            GUILayout.EndVertical();
            GUILayout.BeginVertical();
            _tissueSel = Mathf.Clamp(_tissueSel, 0, _s.body.tissues.Count - 1);
            TissueEditor(_tissueSel);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        void TissueEditor(int t)
        {
            var x = _s.body.tissues[t];
            bool ch = false;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Name", GUILayout.Width(50));
            string nm = GUILayout.TextField(x.name);
            if (nm != x.name) { Change("tn" + t); x.name = nm; _s.Notify(); }
            GUILayout.EndHorizontal();
            GUILayout.Label($"Kind: {x.type} (sets its starting values; muscle pulls at joints, gut digests)", _small);
            ch |= Field(ref x.density, "Density (kg/m³)", 50f, 3000f, "0");
            ch |= Field(ref x.hardness, "Hardness", 0f, 10f, "0.0");
            ch |= Field(ref x.toughness, "Toughness", 0f, 20f, "0.0");
            ch |= Field(ref x.elasticity, "Stretch (bend room)", 0f, 1f, "0.000");
            ch |= Field(ref x.tensileStrength, "Strength (MPa)", 0f, 300f, "0");
            ch |= Field(ref x.contractility, "Extra pull", 0f, 3f, "0.00");
            ch |= Field(ref x.grip, "Grip", 0f, 2f, "0.00");
            ch |= Field(ref x.slickness, "Slickness", 0f, 1f, "0.00");
            ch |= Field(ref x.insulation, "Insulation", 0f, 1f, "0.00");
            ch |= Field(ref x.buoyancy, "Buoyancy", 0f, 1f, "0.00");
            ch |= Field(ref x.elasticStorage, "Springiness", 0f, 1f, "0.00");
            ch |= Field(ref x.storage, "Storage", 0f, 1f, "0.00");
            ch |= Field(ref x.waterBreathing, "Breathes water", 0f, 1f, "0.00");
            ch |= Field(ref x.intake, "Takes in (intake)", 0f, 1f, "0.00");
            float sun = x.GetAbsorption(Nutrient.Sunlight), sunN = Slider("Catches light", sun, 0f, 1f, "0.00");
            if (sunN != sun) { x.SetAbsorption(Nutrient.Sunlight, sunN); ch = true; }
            float wat = x.GetAbsorption(Nutrient.Water), watN = Slider("Takes in water", wat, 0f, 1f, "0.00");
            if (watN != wat) { x.SetAbsorption(Nutrient.Water, watN); ch = true; }
            float see = x.GetSense(Sense.Light), seeN = Slider("Sees (light sense)", see, 0f, 1f, "0.00");
            if (seeN != see) { x.SetSense(Sense.Light, seeN); ch = true; }
            if (ch) { Change("tissue" + t); _s.TissueChanged(t); }
            GUILayout.Label($"Upkeep {x.energyUpkeepPerKg:0.###}/kg/day, build cost {x.buildCostPerKg:0.###}/kg", _small);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Duplicate")) { _s.BeginChange(); var c = x.Clone(); _tissueSel = _s.AddTissue(c); }
            if (GUILayout.Button("Remove") && !_s.RemoveTissue(t)) Say("Only a tissue no ring uses can be removed.");
            GUILayout.EndHorizontal();
        }

        void HelpText()
        {
            GUILayout.Label(
                "<b>Sections.</b> A body is a tree of sections. Each is a line from a point on its parent to its own end, made into a " +
                "tube, a ball or a cone around that line. Draw section: press on a section, drag out, let go. Move ends drags the " +
                "selected section's base (along its parent) or tip. With left/right symmetry on, a section drawn off the middle " +
                "gets a mirror twin, and edits to one change both.\n\n" +
                "<b>Joints.</b> Each section can bend where it meets its parent: a hinge (one way, about an axis), a ball (any way) " +
                "or flexible (a little anywhere); fused means no joint. A joint only moves if a muscle ring (or tissue with extra " +
                "pull) crosses it. How far it bends also depends on how much its rings can stretch. Split cuts a section in two " +
                "with a joint between the halves.\n\n" +
                "<b>Tissue rings.</b> Lines drawn across a section split it into rings from the centre to the surface; each ring " +
                "is filled with one tissue. The outermost ring touches the world (grip, light, water); a gut ring with a mouth " +
                "lets the body eat; muscle across a joint moves it.\n\n" +
                "<b>Trials.</b> Run all trials puts the body through every test the game runs: running and walking, climbing " +
                "four slopes, clinging, swimming, flying and gliding, jumping, searching, attacking " +
                "and attacking, carrying, falling and righting itself. Results and clips show on the Trials tab.\n\n" +
                "<b>Mouse.</b> Left: use the tool. Right-drag: turn. Middle-drag: pan. Wheel: zoom. Ctrl+Z / Ctrl+Y: undo, redo. Delete: remove the selected section.",
                _rich);
        }

        // ---------------- Fields ----------------

        float Slider(string label, float v, float min, float max, string fmt)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label}: {v.ToString(fmt)}", _small, GUILayout.Width(170));
            v = GUILayout.HorizontalSlider(v, min, max);
            GUILayout.EndHorizontal();
            return v;
        }

        bool Field(ref float v, string label, float min, float max, string fmt)
        {
            float nv = Slider(label, v, min, max, fmt);
            if (Mathf.Approximately(nv, v)) return false;
            v = nv; return true;
        }

        float Num(string key, string label, float value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _small, GUILayout.Width(150));
            string shown = _edits.TryGetValue(key, out var typed) ? typed : value.ToString("0.###", CultureInfo.InvariantCulture);
            GUI.SetNextControlName(key);
            string now = GUILayout.TextField(shown, GUILayout.Width(90));
            GUILayout.EndHorizontal();
            bool focused = GUI.GetNameOfFocusedControl() == key;
            if (now != shown) _edits[key] = now;
            else if (!focused) _edits.Remove(key);
            if (now != shown && float.TryParse(now, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && !float.IsNaN(v) && !float.IsInfinity(v)) return v;
            return value;
        }
    }
}
