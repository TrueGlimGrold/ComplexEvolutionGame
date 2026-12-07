using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Evolution.Organism;
using Evolution.Viewing;
using Evolution.World;
using UnityEngine;

namespace Evolution.WorldEditing
{
    public partial class WorldEditor
    {
        enum Popup { None, NewFlat, FromBiome, OpenDesign, SaveAsBiome, PickMaterial, CellTypes, CaveKinds, Climate, Help, ConfirmDiscard }

        Popup _popup = Popup.None;
        Action _afterConfirm;
        PaintLayer _pickLayer;
        bool _pickForPaint;
        Vector2 _leftScroll, _rightScroll, _popupScroll, _typeScroll;
        readonly List<Rect> _uiRects = new List<Rect>();
        bool _typing;
        float _scale = 1f;

        // Dialog fields.
        int _newSize = 64, _biomeSeed = 1;
        GroundType _flatBedrock = GroundType.Granite;
        int _flatSurface = (int)GroundType.Sand;   // -1 = bare rock
        string _biomeName = "", _biomeDescription = "";
        string _selectedTypeName;
        string _renameText = "";

        readonly Dictionary<string, string> _edits = new Dictionary<string, string>();
        string _lastChangeKey;
        GUIStyle _small, _title, _box;

        static readonly string[] OverlayNames = Enum.GetNames(typeof(EditorOverlay));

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
            _box = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft };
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

            float top = TopBarHeight(w), statusH = 44f;
            TopBar(new Rect(0, 0, w, top));
            float colY = top + 2f, colH = Mathf.Max(60f, h - colY - statusH - 2f);
            float lw = Mathf.Min(250f, w - 12f), rw = Mathf.Min(330f, w - 12f);
            if (_leftOpen) LeftPanel(new Rect(0, colY, lw, colH));
            else if (Tab(new Rect(0, colY, 80, 24), "▸ Tools")) { _leftOpen = true; if (w < lw + rw + 40f) _rightOpen = false; }
            if (_rightOpen) RightPanel(new Rect(w - rw, colY, rw, colH));
            else if (Tab(new Rect(w - 80, colY, 80, 24), "◂ Cell")) { _rightOpen = true; if (w < lw + rw + 40f) _leftOpen = false; }
            StatusBar(new Rect(0, h - statusH, w, statusH));
            if (_popup != Popup.None) PopupWindow(UiKit.Fit(new Rect(w * 0.5f - 280, top + 20f, 560, h - top - 100f), w, h));
            _typing = GUIUtility.keyboardControl != 0;
        }

        void Area(Rect r) { _uiRects.Add(r); GUI.Box(r, GUIContent.none); }
        bool Tab(Rect r, string label) { _uiRects.Add(r); return GUI.Button(r, label); }

        /// <summary>A small "Hide" button at the top of a side panel.</summary>
        bool HideButton(string label) { GUILayout.BeginHorizontal(); GUILayout.FlexibleSpace(); bool b = GUILayout.Button(label); GUILayout.EndHorizontal(); return b; }

        // ---------------- Top bar ----------------

        // ---------------- Top bar: menus that open a row of choices (2026-12-07) ----------------

        string _menuOpen;
        bool _leftOpen = true, _rightOpen = true;

        List<UiKit.Item> MenuItems()
        {
            var it = new List<UiKit.Item>();
            switch (_menuOpen)
            {
                case "File":
                    it.Add(new UiKit.Item("New flat…", () => Guard(() => _popup = Popup.NewFlat)));
                    it.Add(new UiKit.Item("From biome…", () => Guard(() => _popup = Popup.FromBiome)));
                    it.Add(new UiKit.Item("Open design…", () => Guard(() => _popup = Popup.OpenDesign)));
                    it.Add(new UiKit.Item("Save design", () => Say("Design saved to " + _s.SaveDesign())));
                    it.Add(new UiKit.Item("Save as biome…", () => { _biomeName = _s.designName; _biomeDescription = _s.description; _popup = Popup.SaveAsBiome; }));
                    break;
                case "Edit":
                    it.Add(new UiKit.Item("Undo", () => _s.Undo(), !_previewing && _s.CanUndo));
                    it.Add(new UiKit.Item("Redo", () => _s.Redo(), !_previewing && _s.CanRedo));
                    break;
                case "Biome":
                    it.Add(new UiKit.Item("Sky & climate…", () => _popup = Popup.Climate));
                    it.Add(new UiKit.Item("Cell types…", () => { _selectedTypeName ??= _s.customTypes.FirstOrDefault()?.name; _popup = Popup.CellTypes; }));
                    it.Add(new UiKit.Item("Cave kinds…", OpenCaveKinds));
                    break;
                case "Show":
                    for (int i = 0; i < OverlayNames.Length; i++)
                    {
                        var o = (EditorOverlay)i;
                        it.Add(new UiKit.Item(OverlayNames[i], () => { _view.overlay = o; _viewDirty = true; }, true, _view.overlay == o));
                    }
                    if (_view.overlay == EditorOverlay.Nutrient)
                        it.Add(new UiKit.Item("Nutrient: " + _view.nutrient, () => { _view.nutrient = NextNutrient(_view.nutrient); _viewDirty = true; }));
                    it.Add(new UiKit.Item("Caves", () => { _view.showCaves = !_view.showCaves; _viewDirty = true; }, true, _view.showCaves));
                    it.Add(new UiKit.Item("Ground", () => { _view.showGround = !_view.showGround; _viewDirty = true; }, true, _view.showGround));
                    break;
                case "Preview":
                    if (!_previewing) it.Add(new UiKit.Item("Preview a copy of this biome", Preview));
                    else
                    {
                        it.Add(new UiKit.Item("Another copy", () => { _previewSeed++; Preview(); }));
                        it.Add(new UiKit.Item("Back to the design", () => { _previewing = false; _viewDirty = true; Say("Back to the design."); }));
                    }
                    break;
            }
            return it;
        }

        /// <summary>The top bar's height: one row of menus, plus the open menu's choices.</summary>
        float TopBarHeight(float w)
        {
            var items = MenuItems();
            float hgt = 32f;
            if (items.Count > 0) hgt += UiKit.FlowHeight(w - 16f, items, GUI.skin.button) + 2f;
            if (_menuOpen == "Show") hgt += 24f;
            return hgt;
        }

        void TopBar(Rect r)
        {
            Area(r);
            GUILayout.BeginArea(new Rect(r.x + 4, r.y + 3, r.width - 8, r.height - 6));
            GUILayout.BeginHorizontal();
            GUILayout.Label($"World Editor — {_s.designName}{(_s.dirty ? " *" : "")}", _title, GUILayout.MaxWidth(Mathf.Min(260f, r.width * 0.3f)));
            foreach (var id in new[] { "File", "Edit", "Biome", "Show", "Preview" }) UiKit.MenuButton(ref _menuOpen, id, GUI.skin.button, null);
            if (GUILayout.Button("Help")) _popup = Popup.Help;
            GUILayout.FlexibleSpace();
            GUILayout.Label($"UI {_scale * 100f:0}%", _small, GUILayout.Width(52));
            if (GUILayout.Button("−", GUILayout.Width(24))) UiKit.Scale = _scale - 0.1f;
            if (GUILayout.Button("+", GUILayout.Width(24))) UiKit.Scale = _scale + 0.1f;
            GUILayout.EndHorizontal();

            var items = MenuItems();
            if (items.Count > 0) UiKit.Flow(r.width - 16f, items, GUI.skin.button);
            if (_menuOpen == "Show")
            {
                GUILayout.BeginHorizontal();
                var m = ShownMap;
                GUILayout.Label("Cut-away", GUILayout.Width(58));
                int cut = Mathf.RoundToInt(GUILayout.HorizontalSlider(Mathf.Min(_view.cutRow, m.size), 0, m.size, GUILayout.Width(Mathf.Min(220f, r.width - 90f))));
                int newCut = cut >= m.size ? int.MaxValue : cut;
                if (newCut != _view.cutRow) { _view.cutRow = newCut; _viewDirty = true; }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }
            GUILayout.EndArea();
        }

        public bool Previewing => _previewing;
        public void PreviewCopy(int seed) { _previewSeed = seed; Preview(); }

        void Preview()
        {
            _previewMap = _s.MakeInstance(_previewSeed, out _previewCaves);
            _previewing = true;
            _viewDirty = true;
            Say($"A copy of this biome (seed {_previewSeed}): same kinds of things, new layout. Nothing here can be edited.");
        }

        void Guard(Action a)
        {
            if (_s.dirty) { _afterConfirm = a; _popup = Popup.ConfirmDiscard; }
            else a();
        }

        static Nutrient NextNutrient(Nutrient n)
        {
            var e = GroundMaterialLibrary.Elements;
            int i = Array.IndexOf(e, n);
            return e[(i + 1) % e.Length];
        }

        // ---------------- Tools ----------------

        static readonly (EditTool tool, string label)[] Tools =
        {
            (EditTool.Select, "Select"), (EditTool.Raise, "Raise"), (EditTool.Lower, "Lower"), (EditTool.Flatten, "Flatten"),
            (EditTool.Smooth, "Smooth"), (EditTool.PaintType, "Cell type"), (EditTool.PaintNutrient, "Nutrient"), (EditTool.Water, "Water"),
            (EditTool.Gas, "Gas"), (EditTool.Climate, "Climate"), (EditTool.CarveCave, "Carve cave"), (EditTool.FillCave, "Fill cave"),
        };

        void LeftPanel(Rect r)
        {
            Area(r);
            GUILayout.BeginArea(new Rect(r.x + 6, r.y + 4, r.width - 12, r.height - 8));
            if (HideButton("Hide ◂")) _leftOpen = false;
            _leftScroll = GUILayout.BeginScrollView(_leftScroll);
            GUILayout.Label("Tools", _title);
            GUI.enabled = !_previewing;
            for (int i = 0; i < Tools.Length; i += 2)
            {
                GUILayout.BeginHorizontal();
                for (int k = i; k < Mathf.Min(i + 2, Tools.Length); k++)
                    if (GUILayout.Toggle(_tool == Tools[k].tool, Tools[k].label, "Button")) _tool = Tools[k].tool;
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(6);
            bool brush = _tool != EditTool.Select && _tool != EditTool.CarveCave && _tool != EditTool.FillCave;
            if (brush)
            {
                _radius = Slider("Brush size (cells)", _radius, 0f, 30f, "0");
                if (_tool == EditTool.Raise || _tool == EditTool.Lower || _tool == EditTool.Flatten || _tool == EditTool.Smooth)
                    _strength = Slider("Strength", _strength, 0.05f, 1f, "0.00");
            }
            switch (_tool)
            {
                case EditTool.Select:
                    GUILayout.Label("Click a cell to see and change all its values on the right.", _small);
                    break;
                case EditTool.Flatten:
                    GUILayout.Label("Pulls the ground toward the height of the cell where the stroke started.", _small);
                    break;
                case EditTool.PaintType:
                    GUILayout.Label("Paint onto:", _small);
                    _layer = (PaintLayer)GUILayout.Toolbar((int)_layer, new[] { "Surface", "Bedrock", "Water" });
                    GUILayout.Label($"Cell type: <b>{_paintType}</b>", new GUIStyle(_small) { richText = true });
                    if (GUILayout.Button("Choose cell type…")) { _pickLayer = _layer; _pickForPaint = true; _popup = Popup.PickMaterial; }
                    GUILayout.Label(_layer == PaintLayer.Surface ? "\"(none)\" strips the loose layer to bare rock." :
                                    _layer == PaintLayer.Water ? "\"(none)\" drains the water." : "Bedrock is the solid rock under everything.", _small);
                    GUILayout.Label("New ground brings its own chemistry: painted cells' nutrient pools go to what it gives.", _small);
                    break;
                case EditTool.PaintNutrient:
                    if (GUILayout.Button("Nutrient: " + _paintNutrient)) _paintNutrient = NextNutrient(_paintNutrient);
                    _nutrientMultiply = GUILayout.Toggle(_nutrientMultiply, "Multiply instead of set");
                    _nutrientValue = Num("nv", _nutrientMultiply ? "× by" : "kg per m²", _nutrientValue);
                    GUILayout.Label($"For reference, rich soil has about {WorldMap.RichSoilLevel(_paintNutrient):0.####} kg/m².", _small);
                    break;
                case EditTool.Water:
                    _waterDepth = Num("wd", "Depth (m, 0 drains)", _waterDepth);
                    if (GUILayout.Button("Water: " + _waterType)) { _pickLayer = PaintLayer.Water; _pickForPaint = false; _popup = Popup.PickMaterial; }
                    break;
                case EditTool.Gas:
                    _gas = (GasKind)GUILayout.Toolbar((int)_gas, new[] { "Oxygen", "Carbon dioxide" });
                    _gasValue = Slider("× ordinary air", _gasValue, 0f, 3f, "0.00");
                    GUILayout.Label(_gas == GasKind.Oxygen ? "Bodies breathe it: below about 0.5 plain skin can't take in enough." :
                                    "Light-catching tissue makes more with more of it (×1.3 at double, ×0.75 at half).", _small);
                    break;
                case EditTool.Climate:
                    _climate = (ClimateValue)GUILayout.Toolbar((int)_climate, new[] { "Temp.", "Rain" });
                    _climateValue = Num("cv", _climate == ClimateValue.Temperature ? "Yearly mean °C" : "mm a year", _climateValue);
                    GUILayout.Label("The temperature through the day is set for the whole biome in Sky & climate.", _small);
                    break;
                case EditTool.CarveCave:
                case EditTool.FillCave:
                    _caveRadius = Slider("Ball size (m)", _caveRadius, 0.5f, 8f, "0.0");
                    _caveDepth = Slider("Depth below ground (m)", _caveDepth, 0f, 30f, "0.0");
                    GUILayout.Label("Drag to carve a tunnel. Near the surface (small depth) it opens a mouth; under a ledge or cliff top " +
                                    "the rock above is left hanging over the hollow. Use the cut-away to look at it from the side.", _small);
                    break;
            }
            GUI.enabled = true;
            GUILayout.Space(8);
            GUILayout.Label("Ctrl+Z / Ctrl+Y undo and redo. [ ] brush size. Right-drag turns, middle-drag pans, wheel zooms.", _small);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        // ---------------- Cell inspector ----------------

        void RightPanel(Rect r)
        {
            Area(r);
            GUILayout.BeginArea(new Rect(r.x + 6, r.y + 4, r.width - 12, r.height - 8));
            if (HideButton("Hide ▸")) _rightOpen = false;
            _rightScroll = GUILayout.BeginScrollView(_rightScroll);
            var m = ShownMap;
            int c = _selected >= 0 && _selected < m.CellCount ? _selected : -1;
            if (c < 0) { GUILayout.Label("No cell selected", _title); GUILayout.Label("Use Select and click a cell.", _small); }
            else CellInspector(m, c);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void CellInspector(WorldMap m, int c)
        {
            bool edit = !_previewing;
            GUI.enabled = edit;
            GUILayout.Label($"Cell {c % m.size}, {c / m.size} — {m.feature[c]}", _title);
            float hNew = Num("h" + c, "Ground height (m)", m.height[c]);
            if (hNew != m.height[c]) { Change("h" + c); _s.SetHeight(c, hNew); }
            GUILayout.Label($"Slope {m.slope[c]:0}°, sea level {m.seaLevel:0.0} m", _small);

            Section("Materials");
            MaterialRow(m, c, PaintLayer.Bedrock, m.Bedrock(c));
            MaterialRow(m, c, PaintLayer.Surface, m.Surface(c));
            if (m.Surface(c) != null || m.surfaceDepth[c] > 0f)
            {
                float sd = Num("sd" + c, "Surface layer (m)", m.surfaceDepth[c]);
                if (sd != m.surfaceDepth[c]) { Change("sd" + c); m.surfaceDepth[c] = Mathf.Max(0f, sd); _s.Notify(); }
            }
            MaterialRow(m, c, PaintLayer.Water, m.Water(c));
            if (m.IsWater(c))
            {
                float wd = Num("wd" + c, "Water depth (m)", m.waterDepth[c]);
                if (wd != m.waterDepth[c]) { Change("wd" + c); _s.PaintWater(c, 0f, wd, m.Water(c).Name); }
            }

            Section("Nutrients available to roots (kg per m²)");
            foreach (var n in GroundMaterialLibrary.Elements)
            {
                float v = m.Available(c, n);
                float nv = Num($"n{c}{n}", n.ToString(), v);
                if (nv != v) { Change($"n{c}{n}"); _s.SetNutrient(c, n, nv); }
            }
            GUILayout.Label($"Salt {m.Salinity(c):0.00}", _small);

            Section("Air above it (× ordinary)");
            float o2 = Num("o" + c, "Oxygen", m.airOxygen[c]);
            if (o2 != m.airOxygen[c]) { Change("o" + c); _s.PaintGas(c, 0f, GasKind.Oxygen, o2); }
            float co2 = Num("co" + c, "Carbon dioxide", m.airCO2[c]);
            if (co2 != m.airCO2[c]) { Change("co" + c); _s.PaintGas(c, 0f, GasKind.CarbonDioxide, co2); }
            GUILayout.Label($"With the biome's air: oxygen {m.airOxygen[c] * m.settings.oxygen:0.00}, CO₂ {m.airCO2[c] * m.settings.carbonDioxide:0.00}", _small);

            Section("Climate");
            float t = Num("t" + c, "Yearly mean °C", m.temperature[c]);
            if (t != m.temperature[c]) { Change("t" + c); _s.PaintClimate(c, 0f, ClimateValue.Temperature, t); }
            float rain = Num("r" + c, "Rain (mm a year)", m.rainfall[c]);
            if (rain != m.rainfall[c]) { Change("r" + c); _s.PaintClimate(c, 0f, ClimateValue.Rainfall, rain); }
            GUILayout.Label($"Soil water {m.soilWater[c]:0.00} (from its rain and nearby water)", _small);

            if (!_previewing)
            {
                Section("Cave below");
                int open = _s.CaveLayersAt(c, out bool mouth);
                GUILayout.Label(open == 0 ? "Solid ground." : $"{open} m of open cave in this column{(mouth ? ", opening to the sky here" : "")}.", _small);
            }
            GUI.enabled = true;
        }

        void Section(string title) { GUILayout.Space(6); GUILayout.Label(title, _title); }

        void MaterialRow(WorldMap m, int c, PaintLayer layer, GroundMaterial mat)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(layer + ":", GUILayout.Width(62));
            var prev = GUI.color;
            if (mat != null) GUI.color = mat.color;
            GUILayout.Label("■", GUILayout.Width(14));
            GUI.color = prev;
            GUILayout.Label(mat != null ? mat.Name : layer == PaintLayer.Surface ? "bare rock" : "none", GUILayout.Width(150));
            if (GUILayout.Button("Change", GUILayout.Width(62))) { _pickLayer = layer; _pickForPaint = false; _popup = Popup.PickMaterial; }
            GUILayout.EndHorizontal();
            if (mat == null) return;
            var custom = _s.CustomType(mat.Name);
            GUILayout.Label($"   hardness {mat.hardness:0.##}× clay, density {mat.density:0}, porosity {mat.porosity:0.00}, drainage {mat.permeability:0.00}", _small);
            if (custom != null)
            {
                if (GUILayout.Button("   Edit cell type \"" + custom.name + "\"…")) { _selectedTypeName = custom.name; _popup = Popup.CellTypes; }
            }
            else if (!_previewing)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("   Make an editable cell type:", _small, GUILayout.Width(150));
                if (GUILayout.Button("this cell"))
                {
                    _s.BeginChange();
                    var t = _s.NewTypeFrom(mat);
                    _s.PaintType(c, 0f, layer, t.name);
                    _selectedTypeName = t.name; _popup = Popup.CellTypes;
                }
                if (GUILayout.Button("everywhere"))
                {
                    _s.BeginChange();
                    var t = _s.NewTypeFrom(mat);
                    _s.ReplaceEverywhere(mat.Name, t.name);
                    _selectedTypeName = t.name; _popup = Popup.CellTypes;
                }
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>One undo step per field being typed into (not one per keystroke).</summary>
        void Change(string key)
        {
            if (_lastChangeKey == key) return;
            _lastChangeKey = key;
            _s.BeginChange();
        }

        // ---------------- Status ----------------

        void StatusBar(Rect r)
        {
            Area(r);
            GUILayout.BeginArea(new Rect(r.x + 6, r.y + 3, r.width - 12, r.height - 6));
            var m = ShownMap;
            string hover = _hover >= 0
                ? $"Cell {_hover % m.size},{_hover / m.size}: {m.TopMaterial(_hover).Name}, height {m.height[_hover]:0.00} m{(m.IsWater(_hover) ? $", water {m.waterDepth[_hover]:0.0} m" : "")}, " +
                  $"{m.temperature[_hover]:0.0} °C, {m.rainfall[_hover]:0} mm"
                : "";
            string legend = _view.overlay == EditorOverlay.Materials ? "" : _view.overlay == EditorOverlay.Hardness ? $"   Hardness (× clay): blue {Mathf.Pow(10f, _view.legendMin) - 0.1f:0.##} → red {Mathf.Pow(10f, _view.legendMax) - 0.1f:0.##}" : $"   {_view.overlay}{(_view.overlay == EditorOverlay.Nutrient ? $" ({_view.nutrient}, log10 kg/m²)" : "")}: blue {_view.legendMin:0.###} → red {_view.legendMax:0.###}";
            GUILayout.Label(hover + legend, _small);
            GUILayout.Label(Time.time - _messageTime < 12f ? _message : (_previewing ? "Previewing a copy of the biome." : _s.Summary()), _small);
            GUILayout.EndArea();
        }

        // ---------------- Popups ----------------

        void PopupWindow(Rect r)
        {
            Area(r);
            GUI.Box(r, GUIContent.none);
            GUILayout.BeginArea(new Rect(r.x + 10, r.y + 8, r.width - 20, r.height - 16));
            GUILayout.BeginHorizontal();
            GUILayout.Label(PopupTitle(), _title);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Close", GUILayout.Width(60))) { _popup = Popup.None; GUIUtility.keyboardControl = 0; }
            GUILayout.EndHorizontal();
            _popupScroll = GUILayout.BeginScrollView(_popupScroll);
            switch (_popup)
            {
                case Popup.NewFlat: NewFlatDialog(); break;
                case Popup.FromBiome: FromBiomeDialog(); break;
                case Popup.OpenDesign: OpenDesignDialog(); break;
                case Popup.SaveAsBiome: SaveAsBiomeDialog(); break;
                case Popup.PickMaterial: PickMaterialDialog(); break;
                case Popup.CellTypes: CellTypesDialog(); break;
                case Popup.CaveKinds: CaveKindsDialog(); break;
                case Popup.Climate: ClimateDialog(); break;
                case Popup.Help: HelpDialog(); break;
                case Popup.ConfirmDiscard:
                    GUILayout.Label("The design has changes that aren't saved. Throw them away?", _small);
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("Save first")) { Say("Design saved to " + _s.SaveDesign()); var a = _afterConfirm; _popup = Popup.None; a?.Invoke(); }
                    if (GUILayout.Button("Throw away")) { var a = _afterConfirm; _popup = Popup.None; a?.Invoke(); }
                    if (GUILayout.Button("Cancel")) _popup = Popup.None;
                    GUILayout.EndHorizontal();
                    break;
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        string PopupTitle() => _popup switch
        {
            Popup.NewFlat => "New flat design",
            Popup.FromBiome => "New design from a biome",
            Popup.OpenDesign => "Open a design",
            Popup.SaveAsBiome => "Save as a biome",
            Popup.PickMaterial => "Choose a cell type — " + _pickLayer,
            Popup.CellTypes => "Cell types",
            Popup.CaveKinds => "Cave kinds (any biome)",
            Popup.Climate => "Sky & climate (whole biome)",
            Popup.Help => "World Editor help",
            _ => "Unsaved changes",
        };

        static readonly int[] Sizes = { 32, 64, 96, 128, 192, 256 };

        void SizeChoice()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Size (cells a side):", GUILayout.Width(130));
            foreach (int s in Sizes) if (GUILayout.Toggle(_newSize == s, s.ToString(), "Button")) _newSize = s;
            GUILayout.EndHorizontal();
        }

        void NewFlatDialog()
        {
            SizeChoice();
            GUILayout.Label("Bedrock:");
            var rocks = Enum.GetValues(typeof(GroundType)).Cast<GroundType>().Where(t => GroundMaterialLibrary.KindOf(t) == GroundKind.Bedrock).ToArray();
            int bi = Array.IndexOf(rocks, _flatBedrock);
            bi = GUILayout.SelectionGrid(Mathf.Max(0, bi), rocks.Select(t => t.ToString()).ToArray(), 3);
            _flatBedrock = rocks[bi];
            GUILayout.Label("Loose surface layer:");
            var seds = new[] { -1 }.Concat(Enum.GetValues(typeof(GroundType)).Cast<GroundType>().Where(t => GroundMaterialLibrary.KindOf(t) == GroundKind.Sediment).Select(t => (int)t)).ToArray();
            int si = Array.IndexOf(seds, _flatSurface);
            si = GUILayout.SelectionGrid(Mathf.Max(0, si), seds.Select(t => t < 0 ? "bare rock" : ((GroundType)t).ToString()).ToArray(), 3);
            _flatSurface = seds[si];
            if (GUILayout.Button("Make it"))
            {
                _popup = Popup.None;
                Use(WorldEditSession.NewFlat(_newSize, _flatBedrock, _flatSurface < 0 ? (GroundType?)null : (GroundType)_flatSurface));
            }
        }

        void FromBiomeDialog()
        {
            SizeChoice();
            _biomeSeed = Mathf.RoundToInt(Num("bs", "Seed", _biomeSeed));
            GUILayout.Label("Generates a world from the biome, caves and all, to start from:", _small);
            foreach (var name in BiomeLibrary.List())
                if (GUILayout.Button(name))
                {
                    _popup = Popup.None;
                    Use(WorldEditSession.FromBiome(BiomeLibrary.Load(name), _biomeSeed, _newSize));
                }
        }

        void OpenDesignDialog()
        {
            var list = BiomeDesign.List();
            if (list.Count == 0) GUILayout.Label("No saved designs yet (Biomes/Designs).", _small);
            foreach (var name in list)
                if (GUILayout.Button(name))
                {
                    var s = WorldEditSession.Open(name);
                    _popup = Popup.None;
                    if (s != null) Use(s); else Say("Couldn't open " + name);
                }
        }

        void SaveAsBiomeDialog()
        {
            GUILayout.Label("Name:");
            _biomeName = GUILayout.TextField(_biomeName);
            GUILayout.Label("Description:");
            _biomeDescription = GUILayout.TextArea(_biomeDescription, GUILayout.Height(50));
            GUILayout.Label("The design is saved too. Worlds made from this biome won't copy the design cell for cell: they have the same " +
                            "kinds of things in a new layout — the same spread of heights, the same share of sea and of each kind of cell " +
                            "(placed low or high, flat or steep as in the design), the same nutrients and gases per kind, about as much " +
                            "cave, and this design's sky and climate.", _small);
            if (BiomeLibrary.Exists(_biomeName)) GUILayout.Label("A biome with this name exists and will be replaced.", _small);
            if (GUILayout.Button("Save"))
            {
                string path = _s.SaveAsBiome(_biomeName, _biomeDescription);
                _popup = Popup.None;
                Say($"Saved the biome to {path}. Pick \"{BiomeLibrary.SafeFileName(_biomeName)}\" in the world setup to play in it.");
            }
        }

        IEnumerable<string> AllTypeNames(PaintLayer layer)
        {
            bool water = layer == PaintLayer.Water;
            foreach (GroundType t in Enum.GetValues(typeof(GroundType)))
            {
                var k = GroundMaterialLibrary.KindOf(t);
                if (water ? k == GroundKind.Water : k != GroundKind.Water && (layer == PaintLayer.Surface || k == GroundKind.Bedrock || k == GroundKind.Ice))
                    yield return t.ToString();
            }
            foreach (var t in _s.customTypes)
                if ((t.Kind == GroundKind.Water) == water) yield return t.name;
        }

        void PickMaterialDialog()
        {
            if (_pickLayer != PaintLayer.Bedrock && GUILayout.Button(NoneName + (_pickLayer == PaintLayer.Surface ? " — bare rock" : " — drain"))) PickedMaterial(NoneName);
            foreach (var name in AllTypeNames(_pickLayer))
            {
                GUILayout.BeginHorizontal();
                var prev = GUI.color;
                var custom = _s.CustomType(name);
                GUI.color = custom != null ? custom.color : (Enum.TryParse(name, out GroundType gt) ? GroundColor(gt) : Color.white);
                GUILayout.Label("■", GUILayout.Width(16));
                GUI.color = prev;
                if (GUILayout.Button(name + (custom != null ? "  (designed)" : ""))) PickedMaterial(name);
                GUILayout.EndHorizontal();
            }
        }

        static readonly Dictionary<GroundType, Color> _groundColors = new Dictionary<GroundType, Color>();
        static Color GroundColor(GroundType t)
        {
            if (!_groundColors.TryGetValue(t, out var c)) { var m = GroundMaterialLibrary.Create(t); c = m.color; DestroyImmediate(m); _groundColors[t] = c; }
            return c;
        }

        void PickedMaterial(string name)
        {
            _popup = Popup.None;
            if (_pickForPaint || (_pickLayer == PaintLayer.Water && _tool == EditTool.Water && _selected < 0))
            {
                if (_pickLayer == PaintLayer.Water && _tool == EditTool.Water) _waterType = name == NoneName ? nameof(GroundType.FreshWater) : name;
                else _paintType = name;
                return;
            }
            if (_selected < 0 || _previewing) return;
            _s.BeginChange();
            _s.PaintType(_selected, 0f, _pickLayer, name == NoneName ? null : name);
        }

        // ---------------- Cell types ----------------

        void CellTypesDialog()
        {
            GUILayout.Label("Cell types made for this design. Each is a ground material with its own hardness, " +
                            "water behaviour and chemistry. Built-in types can't be changed: make a copy from a cell " +
                            "(right panel) or from a built-in type here.", _small);
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(190));
            _typeScroll = GUILayout.BeginScrollView(_typeScroll, GUILayout.Height(260));
            foreach (var t in _s.customTypes)
                if (GUILayout.Toggle(_selectedTypeName == t.name, t.name, "Button")) _selectedTypeName = t.name;
            GUILayout.EndScrollView();
            if (GUILayout.Button("New from a built-in type")) _showBuiltins = !_showBuiltins;
            if (_showBuiltins)
                foreach (GroundType gt in Enum.GetValues(typeof(GroundType)))
                    if (GUILayout.Button("  " + gt))
                    {
                        var mat = GroundMaterialLibrary.Create(gt);
                        var t = _s.NewTypeFrom(mat);
                        DestroyImmediate(mat);
                        _selectedTypeName = t.name; _showBuiltins = false;
                    }
            if (GUILayout.Button("Load from library")) _showLibrary = !_showLibrary;
            if (_showLibrary)
                foreach (var name in CellTypeLibrary.List())
                    if (GUILayout.Button("  " + name))
                    {
                        var t = CellTypeLibrary.Load(name);
                        if (t != null) { t.name = _s.UniqueName(t.name); _s.customTypes.Add(t); _selectedTypeName = t.name; }
                        _showLibrary = false;
                    }
            GUILayout.EndVertical();

            GUILayout.BeginVertical();
            var sel = _s.CustomType(_selectedTypeName);
            if (sel != null) TypeEditor(sel);
            else GUILayout.Label("Pick a cell type on the left, or make one.", _small);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        bool _showBuiltins, _showLibrary;

        void TypeEditor(CellTypeDef t)
        {
            bool changed = false;
            GUILayout.BeginHorizontal();
            if (_renameFor != t.name) { _renameFor = t.name; _renameText = t.name; }
            _renameText = GUILayout.TextField(_renameText);
            if (GUILayout.Button("Suggest", GUILayout.Width(64))) _renameText = _s.UniqueName(CellTypeLibrary.SuggestName(t));
            if (_renameText != t.name && GUILayout.Button("Rename", GUILayout.Width(64)))
            {
                string old = t.name;
                t.name = _s.UniqueName(BiomeLibrary.SafeFileName(_renameText));
                _s.TypeChanged(t, true, old);
                if (_paintType == old) _paintType = t.name;
                _selectedTypeName = _renameFor = t.name; _renameText = t.name;
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("A name from its values: " + CellTypeLibrary.SuggestName(t), _small);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Behaves like:", GUILayout.Width(110));
            if (GUILayout.Button(t.baseType.ToString()))
            {
                var all = (GroundType[])Enum.GetValues(typeof(GroundType));
                t.baseType = all[(Array.IndexOf(all, t.baseType) + 1) % all.Length];
                changed = true;
            }
            GUILayout.EndHorizontal();
            GUILayout.Label($"Kind: {t.Kind} (rock, loose deposit, water or ice decide where it can be painted).", _small);

            float r = Slider("Colour R", t.color.r, 0f, 1f, "0.00"), g = Slider("Colour G", t.color.g, 0f, 1f, "0.00"), b = Slider("Colour B", t.color.b, 0f, 1f, "0.00");
            if (r != t.color.r || g != t.color.g || b != t.color.b) { t.color = new Color(r, g, b); changed = true; }
            changed |= LogField(ref t.hardness, "Hardness (clay = 1)", 0.01f, CellTypeLibrary.MaxHardness);
            GUILayout.Label($"   {CellTypeLibrary.HardnessWord(t.hardness)}: {t.hardness:0.##} × clay (granite is 6.5, the most is 1000 — diamond against clay).", _small);
            changed |= Field(ref t.density, "Density (kg/m³)", 1f, 6000f, "0");
            changed |= Field(ref t.porosity, "Porosity", 0f, 1f, "0.00");
            changed |= Field(ref t.permeability, "Drainage", 0f, 1f, "0.00");
            changed |= Field(ref t.retention, "Holds nutrients", 0f, 0.98f, "0.00");
            float wr = Num("wr" + t.name, "Weathering / year", t.weatheringRate);
            if (wr != t.weatheringRate) { t.weatheringRate = Mathf.Max(0f, wr); changed = true; }
            GUILayout.Label("Contents (g per kg of material):", _small);
            foreach (var n in GroundMaterialLibrary.Elements)
            {
                float v = t.Get(n);
                float nv = Num($"tc{t.name}{n}", n.ToString(), v);
                if (nv != v) { t.Set(n, Mathf.Max(0f, nv)); changed = true; }
            }
            if (changed) { Change("type" + t.name); _s.TypeChanged(t); }

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Paint with it")) { _paintType = t.name; _tool = t.Kind == GroundKind.Water ? EditTool.Water : EditTool.PaintType; if (t.Kind == GroundKind.Water) _waterType = t.name; _popup = Popup.None; }
            if (GUILayout.Button("Duplicate")) { var d = t.Clone(); d.name = _s.UniqueName(t.name); _s.customTypes.Add(d); _selectedTypeName = d.name; }
            if (GUILayout.Button("Save to library")) Say("Cell type saved to " + CellTypeLibrary.Save(t.Clone()));
            GUILayout.EndHorizontal();
        }

        string _renameFor;

        // ---------------- Sky & climate ----------------

        void ClimateDialog()
        {
            var s = ShownMap.settings;
            GUI.enabled = !_previewing;
            bool changed = false;
            GUILayout.Label("For the whole biome. (Per-cell temperature, rain and gases are painted with the Climate and Gas tools.)", _small);
            changed |= Field(ref s.sunlight, "Sunlight (× ordinary)", 0f, 3f, "0.00");
            changed |= Field(ref s.oxygen, "Oxygen (× ordinary)", 0f, 3f, "0.00");
            changed |= Field(ref s.carbonDioxide, "Carbon dioxide (×)", 0f, 5f, "0.00");
            GUILayout.Label("Temperature through the day (degrees added to the yearly mean and the usual day/night swing):", _small);
            changed |= Field(ref s.nightTemperature, "Midnight", -30f, 30f, "0.0");
            changed |= Field(ref s.morningTemperature, "Dawn (6:30)", -30f, 30f, "0.0");
            changed |= Field(ref s.afternoonTemperature, "Afternoon (14:30)", -30f, 30f, "0.0");
            changed |= Field(ref s.eveningTemperature, "Evening (20:00)", -30f, 30f, "0.0");
            GUILayout.Label("Whole-map changes:", _small);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("All 2 °C colder")) _s.ShiftClimate(ClimateValue.Temperature, -2f);
            if (GUILayout.Button("All 2 °C warmer")) _s.ShiftClimate(ClimateValue.Temperature, 2f);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Rain × 0.8")) _s.ShiftClimate(ClimateValue.Rainfall, 0.8f);
            if (GUILayout.Button("Rain × 1.25")) _s.ShiftClimate(ClimateValue.Rainfall, 1.25f);
            GUILayout.EndHorizontal();
            float sea = Num("sea", "Sea level (m)", _s.map.seaLevel);
            if (sea != _s.map.seaLevel) { Change("sea"); _s.map.seaLevel = sea; changed = true; }
            float tide = s.tideRange;
            changed |= Field(ref s.tideRange, "Tide range (m)", 0f, 10f, "0.0");
            GUILayout.Space(6);
            GUILayout.Label("Cave chance of worlds made from this biome (the kinds of cave are set in Biome ▸ Cave kinds…):", _small);
            bool fromDesign = s.caveLikelihood < 0f;
            bool nowFrom = GUILayout.Toggle(fromDesign, " As much as the caves carved here");
            if (nowFrom != fromDesign) { s.caveLikelihood = nowFrom ? -1f : CarvedLikelihood(); changed = true; }
            if (!nowFrom) changed |= Field(ref s.caveLikelihood, "Cave chance", 0f, 1f, "0.00");
            else GUILayout.Label($"   (that is a cave chance of {CarvedLikelihood():0.00})", _small);
            GUILayout.Label("0 = no caves; 1 = a cave system at every place one could be (about one per 48 m square). Each is of a kind picked at random and has an entrance from the ground.", _small);
            if (changed) { Change("climate"); _s.Notify(); }
            GUI.enabled = true;
        }

        float _carved = -1f;
        int _carvedStamp = -1;

        /// <summary>The cave likelihood that matches the caves carved in the design (worked out again after each change).</summary>
        float CarvedLikelihood()
        {
            if (_carvedStamp != _s.ChangeCount)
            {
                var probe = _s.map.settings.Clone();
                var mk = BiomeMakeup.Learn(_s.map, _s.caves);
                probe.caveLikelihood = -1f;
                mk.Prepare(probe);
                _carved = probe.caves;
                _carvedStamp = _s.ChangeCount;
            }
            return _carved;
        }

        // ---------------- Help ----------------

        void HelpDialog()
        {
            GUILayout.Label(
                "<b>What this is.</b> A designer's tool for making biomes by hand. Every block is one cell (1 m). You can change " +
                "its height, its bedrock, its loose surface layer, its water, the nutrients roots can take from it, the gases above " +
                "it, and its temperature and rain. Caves are carved into the rock under the cells.\n\n" +
                "<b>Cell types.</b> Built-in types (granite, clay, sea water...) are fixed. To change one, make an editable copy from " +
                "a cell (right panel) or in Cell types. A designed type has its own name (\"Suggest\" makes one from its values), " +
                "hardness, density, porosity, drainage, how well it holds nutrients, weathering " +
                "speed and contents. Cells made of it get its chemistry.\n\n" +
                "<b>Caves and overhangs.</b> Carve cave opens a ball of open space at a depth under the cell you point at; drag to carve " +
                "tunnels. Carve close under the surface to open a mouth, or just under a cliff top so the rock above hangs over the " +
                "hollow. The cut-away slider hides rows so you can look at caves from the side.\n\n" +
                "<b>Saving.</b> \"Save design\" keeps this exact map (Biomes/Designs) to reopen later. \"Save as biome\" also makes a " +
                "biome (Biomes/) for the world setup. Worlds made from it are new layouts with the same kinds of things: the same " +
                "spread of heights, the same share of sea and of each cell kind (in patches, low or high, flat or steep as you put " +
                "them), the same nutrients and gases per kind, about as much cave, and the sky and climate you set. " +
                "\"Preview a copy\" shows what such a world looks like.\n\n" +
                "<b>Mouse.</b> Left: use the tool. Right-drag: turn. Middle-drag: pan. Wheel: zoom. Ctrl+Z / Ctrl+Y: undo, redo.",
                new GUIStyle(_small) { richText = true });
        }

        // ---------------- Cave kinds (2026-12-07) ----------------
        // Kinds of cave are designed here, apart from biomes: every world picks its caves at random from them, in any biome.
        // A biome only sets how likely caves are (Sky & climate ▸ Cave chance).

        List<CaveKind> _caveKinds;
        int _caveKindAt;
        string _caveKindSavedName;
        Vector2 _caveKindScroll;

        void OpenCaveKinds()
        {
            _caveKinds = CaveKindLibrary.All();
            _caveKindAt = Mathf.Clamp(_caveKindAt, 0, _caveKinds.Count - 1);
            _caveKindSavedName = _caveKinds.Count > 0 ? _caveKinds[_caveKindAt].name : null;
            _popup = Popup.CaveKinds;
        }

        void CaveKindsDialog()
        {
            if (_caveKinds == null) OpenCaveKinds();
            GUILayout.Label("Kinds of cave, used by every biome. Each cave system in a world is one of these, picked at random (more common kinds more often). " +
                            "How many caves a biome has is its cave chance (Biome ▸ Sky & climate).", _small);
            var items = new List<UiKit.Item>();
            for (int i = 0; i < _caveKinds.Count; i++)
            {
                int at = i;
                items.Add(new UiKit.Item(_caveKinds[i].name, () => { _caveKindAt = at; _caveKindSavedName = _caveKinds[at].name; }, true, i == _caveKindAt));
            }
            items.Add(new UiKit.Item("+ New kind", () =>
            {
                var k = _caveKinds.Count > 0 ? _caveKinds[_caveKindAt].Clone() : new CaveKind();
                k.name = UniqueCaveName(k.name);
                _caveKinds.Add(k); _caveKindAt = _caveKinds.Count - 1; _caveKindSavedName = null;
            }));
            UiKit.Flow(Mathf.Max(100f, Screen.width / _scale - 80f), items, GUI.skin.button, _title);
            if (_caveKinds.Count == 0) return;
            var kd = _caveKinds[_caveKindAt];
            _caveKindScroll = GUILayout.BeginScrollView(_caveKindScroll);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Name", _small, GUILayout.Width(60));
            kd.name = GUILayout.TextField(kd.name);
            GUILayout.EndHorizontal();
            kd.commonness = Slider("How common", kd.commonness, 0f, 5f, "0.0");
            kd.size = Slider("Spread (m)", kd.size, 10f, 120f, "0");
            kd.depth = Slider("Reaches down (m)", kd.depth, 2f, 60f, "0");
            kd.tunnelWidth = Slider("Tunnel width ×", kd.tunnelWidth, 0.3f, 3f, "0.0");
            kd.bendLength = Slider("Bends every (m)", kd.bendLength, 4f, 40f, "0");
            kd.chambers = Slider("Chambers", kd.chambers, 0f, 1f, "0.00");
            kd.height = Slider("Tall ÷ wide", kd.height, 0.3f, 3f, "0.0");
            GUILayout.Label("Short bends make twisty tunnels, long ones straight runs. Tall ÷ wide below 1 makes flat galleries, above 1 tall rifts.", _small);
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save kind"))
            {
                if (_caveKindSavedName != null && _caveKindSavedName != kd.name) CaveKindLibrary.Delete(_caveKindSavedName);   // renamed
                Say("Cave kind saved to " + CaveKindLibrary.Save(kd) + ". New worlds use it.");
                _caveKindSavedName = kd.name;
            }
            if (GUILayout.Button("Preview it here"))
            {
                kd.Sanitize();
                _previewMap = _s.MakeInstance(_previewSeed, out _previewCaves, new List<CaveKind> { kd.Clone() });
                _previewing = true; _view.showCaves = true; _viewDirty = true;
                _popup = Popup.None;
                Say($"A copy of this biome with only \"{kd.name}\" caves (seed {_previewSeed}). Preview ▸ Back to the design to return.");
            }
            GUI.enabled = _caveKinds.Count > 1;
            if (GUILayout.Button("Delete kind"))
            {
                if (_caveKindSavedName != null) CaveKindLibrary.Delete(_caveKindSavedName);
                _caveKinds.RemoveAt(_caveKindAt);
                _caveKindAt = Mathf.Clamp(_caveKindAt, 0, _caveKinds.Count - 1);
                _caveKindSavedName = _caveKinds[_caveKindAt].name;
                Say($"Deleted the cave kind \"{kd.name}\".");
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        string UniqueCaveName(string from)
        {
            string name = from; int n = 2;
            while (_caveKinds.Any(k => k.name == name)) name = $"{from} {n++}";
            return name;
        }

        // ---------------- Fields ----------------

        float Slider(string label, float v, float min, float max, string fmt)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label}: {v.ToString(fmt)}", _small, GUILayout.Width(140));
            v = GUILayout.HorizontalSlider(v, min, max);
            GUILayout.EndHorizontal();
            return v;
        }

        /// <summary>A slider on a log scale (for values spanning many powers of ten, like hardness).</summary>
        bool LogField(ref float v, string label, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label}: {v:0.##}", _small, GUILayout.Width(140));
            float lv = GUILayout.HorizontalSlider(Mathf.Log10(Mathf.Clamp(v, min, max)), Mathf.Log10(min), Mathf.Log10(max));
            GUILayout.EndHorizontal();
            float nv = Mathf.Pow(10f, lv);
            nv = nv < 1f ? Mathf.Round(nv * 100f) / 100f : nv < 10f ? Mathf.Round(nv * 10f) / 10f : Mathf.Round(nv);
            if (Mathf.Abs(Mathf.Log10(nv) - Mathf.Log10(Mathf.Clamp(v, min, max))) < 1e-3f) return false;
            v = nv; return true;
        }

        bool Field(ref float v, string label, float min, float max, string fmt)
        {
            float nv = Slider(label, v, min, max, fmt);
            if (Mathf.Approximately(nv, v)) return false;
            v = nv;
            return true;
        }

        /// <summary>A number box: what is typed stays as typed while the box has focus; a valid number is used straight away.</summary>
        float Num(string key, string label, float value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _small, GUILayout.Width(130));
            string shown = _edits.TryGetValue(key, out var typed) ? typed : value.ToString("0.######", CultureInfo.InvariantCulture);
            GUI.SetNextControlName(key);
            string now = GUILayout.TextField(shown, GUILayout.Width(110));
            GUILayout.EndHorizontal();
            bool focused = GUI.GetNameOfFocusedControl() == key;
            if (now != shown) _edits[key] = now;
            else if (!focused) _edits.Remove(key);
            if (now != shown && float.TryParse(now, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && !float.IsNaN(v) && !float.IsInfinity(v)) return v;
            return value;
        }
    }
}
