using System.Collections.Generic;
using System.Linq;
using Evolution.Organism;
using Evolution.Viewing;
using Evolution.World;
using UnityEngine;

namespace Evolution.WorldEditing
{
    /// <summary>
    /// The World Editor (designer tools, its own scene: WorldEditorScene). Shows every cell of a design and lets the designer
    /// change it: heights, materials (and new cell types with their own hardness and chemistry), nutrient pools, water, the
    /// gases above each cell, temperature and rain, caves with overhangs, and the biome's sky and climate. A design is saved
    /// to reopen later, and saved as a biome whose worlds have the same kinds of things in a new layout.
    /// Mouse: left = use the tool, right-drag = turn, middle-drag = pan, wheel = zoom. Ctrl+Z / Ctrl+Y undo and redo,
    /// [ and ] change the brush size.
    /// </summary>
    public partial class WorldEditor : MonoBehaviour
    {
        public Material cellMaterial;
        [Tooltip("Size of the design opened at start (cells a side, a multiple of 32).")]
        public int startSize = 64;
        public string startBiome = BiomeLibrary.StarterFirst;

        WorldEditSession _s;
        WorldEditorView _view;
        LineRenderer _brushLine;

        // Previewing a copy of the biome (read-only).
        bool _previewing;
        WorldMap _previewMap;
        CaveGrid _previewCaves;
        int _previewSeed = 1;

        // Tool state.
        EditTool _tool = EditTool.Select;
        float _radius = 2f, _strength = 0.5f, _caveRadius = 1.5f, _caveDepth = 4f;
        PaintLayer _layer = PaintLayer.Surface;
        string _paintType = nameof(GroundType.Sand);
        Nutrient _paintNutrient = Nutrient.Phosphorus;
        float _nutrientValue = 0.005f;
        bool _nutrientMultiply;
        float _waterDepth = 1f;
        string _waterType = nameof(GroundType.FreshWater);
        GasKind _gas = GasKind.Oxygen;
        float _gasValue = 1f;
        ClimateValue _climate = ClimateValue.Temperature;
        float _climateValue = 15f;

        int _hover = -1, _selected = -1, _lastBrushCell = -1;
        float _flattenTarget, _strokeTimer, _rebuildTimer;
        bool _stroking, _viewDirty = true;
        string _message = "";
        float _messageTime;

        public WorldEditSession Session => _s;
        WorldMap ShownMap => _previewing ? _previewMap : _s?.map;
        CaveGrid ShownCaves => _previewing ? _previewCaves : _s?.caves;

        void Start()
        {
            if (cellMaterial == null) cellMaterial = new Material(Shader.Find("Evolution/Editor Cells"));
            _view = new WorldEditorView(transform, cellMaterial);
            var brush = new GameObject("Brush outline");
            brush.transform.SetParent(transform, false);
            _brushLine = brush.AddComponent<LineRenderer>();
            _brushLine.material = new Material(Shader.Find("Sprites/Default"));
            _brushLine.startColor = _brushLine.endColor = new Color(1f, 0.9f, 0.2f);
            _brushLine.widthMultiplier = 0.08f;
            _brushLine.loop = true;
            _brushLine.positionCount = 0;
            BiomeLibrary.List();
            var biome = BiomeLibrary.Exists(startBiome) ? BiomeLibrary.Load(startBiome) : BiomeLibrary.Starting(BiomeLibrary.StarterFirst);
            Use(WorldEditSession.FromBiome(biome, 1, startSize));
        }

        void Use(WorldEditSession s)
        {
            _s = s;
            _s.Changed += () => _viewDirty = true;
            _previewing = false;
            _selected = -1;
            _viewDirty = true;
            FrameCamera();
            Say($"Opened \"{_s.designName}\": {_s.Summary()}");
        }

        void FrameCamera()
        {
            var cam = Camera.main;
            if (cam == null || ShownMap == null) return;
            var orbit = cam.GetComponent<OrbitCamera>();
            if (orbit == null) return;
            var m = ShownMap;
            orbit.target = new Vector3(0f, m.height.Average(), 0f);
            orbit.distance = m.Extent * 1.1f;
            orbit.maxDistance = m.Extent * 3f;
            orbit.minDistance = 2f;
            orbit.pitch = 45f;
            orbit.Apply();
        }

        void Say(string text) { _message = text; _messageTime = Time.time; Debug.Log("[WorldEditor] " + text); }

        void Update()
        {
            if (_s == null) return;
            var cam = Camera.main;
            bool overUI = MouseOverUI();
            // The left button belongs to the tools: the camera turns with the right button.
            OrbitCamera.BlockInput = overUI || Input.GetMouseButton(0);
            _hover = !overUI && cam != null ? _view.Pick(ShownMap, cam.ScreenPointToRay(Input.mousePosition)) : -1;

            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (!_typing && !_previewing)
            {
                if (ctrl && Input.GetKeyDown(KeyCode.Z)) { if (_s.Undo()) Say("Undone."); }
                if (ctrl && Input.GetKeyDown(KeyCode.Y)) { if (_s.Redo()) Say("Redone."); }
                if (Input.GetKeyDown(KeyCode.LeftBracket)) _radius = Mathf.Max(0f, _radius - 1f);
                if (Input.GetKeyDown(KeyCode.RightBracket)) _radius = Mathf.Min(40f, _radius + 1f);
            }

            if (!_previewing) Strokes(overUI);
            else if (Input.GetMouseButtonDown(0) && _hover >= 0 && !overUI) _selected = _hover;

            _rebuildTimer -= Time.deltaTime;
            if (_viewDirty && (!_stroking || _rebuildTimer <= 0f))
            {
                _view.Rebuild(ShownMap, ShownCaves);
                _viewDirty = false;
                _rebuildTimer = 0.15f;
            }
            DrawBrush();
        }

        void Strokes(bool overUI)
        {
            if (Input.GetMouseButtonDown(0) && !overUI && _hover >= 0)
            {
                if (_tool == EditTool.Select) { _selected = _hover; return; }
                _s.BeginChange();
                _stroking = true;
                _strokeTimer = 0f;
                _flattenTarget = _s.map.height[_hover];
                _lastBrushCell = -1;
                ApplyBrush(_hover);
            }
            if (_stroking && Input.GetMouseButton(0))
            {
                _strokeTimer += Time.deltaTime;
                bool continuous = _tool == EditTool.Raise || _tool == EditTool.Lower || _tool == EditTool.Smooth || _tool == EditTool.Flatten;
                if (_hover >= 0 && (continuous ? _strokeTimer >= 0.08f : _hover != _lastBrushCell))
                {
                    _strokeTimer = 0f;
                    ApplyBrush(_hover);
                }
            }
            if (_stroking && !Input.GetMouseButton(0))
            {
                _stroking = false;
                _s.FitCaves();
                _viewDirty = true;
            }
        }

        void ApplyBrush(int c)
        {
            _lastBrushCell = c;
            switch (_tool)
            {
                case EditTool.Raise: _s.Raise(c, _radius, _strength * 0.5f); break;
                case EditTool.Lower: _s.Raise(c, _radius, -_strength * 0.5f); break;
                case EditTool.Flatten: _s.Flatten(c, _radius, _flattenTarget, _strength); break;
                case EditTool.Smooth: _s.Smooth(c, _radius, _strength); break;
                case EditTool.PaintType: _s.PaintType(c, _radius, _layer, _paintType == NoneName ? null : _paintType); break;
                case EditTool.PaintNutrient: _s.PaintNutrient(c, _radius, _paintNutrient, _nutrientValue, _nutrientMultiply); break;
                case EditTool.Water: _s.PaintWater(c, _radius, _waterDepth, _waterType); break;
                case EditTool.Gas: _s.PaintGas(c, _radius, _gas, _gasValue); break;
                case EditTool.Climate: _s.PaintClimate(c, _radius, _climate, _climateValue); break;
                case EditTool.CarveCave: _s.Carve(c, _caveRadius, _caveDepth); break;
                case EditTool.FillCave: _s.Carve(c, _caveRadius, _caveDepth, true); break;
            }
        }

        const string NoneName = "(none)";

        void DrawBrush()
        {
            var m = ShownMap;
            if (_hover < 0 || m == null || _previewing || _tool == EditTool.Select) { _brushLine.positionCount = 0; return; }
            float r = (_tool == EditTool.CarveCave || _tool == EditTool.FillCave ? _caveRadius : Mathf.Max(0.5f, _radius + 0.5f)) * m.cellSize;
            var centre = m.CellCenter(_hover);
            const int N = 40;
            _brushLine.positionCount = N;
            for (int i = 0; i < N; i++)
            {
                float a = i * Mathf.PI * 2f / N;
                var p = centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                int c = m.CellOf(p);
                float y = (c >= 0 ? m.SurfaceHeight(c) : m.SurfaceHeight(_hover)) + 0.15f;
                if (_tool == EditTool.CarveCave || _tool == EditTool.FillCave) y = m.height[_hover] - _caveDepth;
                _brushLine.SetPosition(i, new Vector3(p.x, y, p.y));
            }
        }

        void OnDestroy() { _view?.Clear(); OrbitCamera.BlockInput = false; }
    }
}
