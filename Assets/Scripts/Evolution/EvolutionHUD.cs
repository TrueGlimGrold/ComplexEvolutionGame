using System.Collections.Generic;
using System.Linq;
using System.Text;
using Evolution.Organism;
using Evolution.Viewing;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>On-screen panels: run controls, population graph, species, top body forms, the body inspector, events.</summary>
    [RequireComponent(typeof(EvolutionSimulation))]
    public partial class EvolutionHUD : MonoBehaviour
    {
        EvolutionSimulation _run;
        Texture2D _chart, _white;
        int _chartYear = -1;
        EvolutionSim _chartSim;
        GUIStyle _box, _label, _small, _title, _button, _buttonOn;
        Rect _left, _right, _bottom, _center;
        Vector2 _rightScroll;
        bool _showHelp;

        const int ChartW = 320, ChartH = 110;

        [Tooltip("Size of all on-screen panels (also: Ctrl + / Ctrl - / Ctrl 0, or the UI size buttons). Remembered between sessions.")]
        [Range(UiKit.MinScale, UiKit.MaxScale)] public float uiScale = 1f;

        /// <summary>Screen size in UI units (the panels are laid out in these, then scaled up by uiScale).</summary>
        float W => Screen.width / uiScale;
        float H => Screen.height / uiScale;

        void Awake()
        {
            _run = GetComponent<EvolutionSimulation>();
            uiScale = UiKit.Scale;
        }

        public void SetScale(float s)
        {
            UiKit.Scale = s;
            uiScale = UiKit.Scale;
        }

        void ScaleButtons()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"UI size {uiScale * 100f:0}%", _small, GUILayout.Width(90));
            if (GUILayout.Button("−", _button, GUILayout.Width(26))) SetScale(uiScale - 0.1f);
            if (GUILayout.Button("+", _button, GUILayout.Width(26))) SetScale(uiScale + 0.1f);
            if (GUILayout.Button("Reset", _button, GUILayout.Width(50))) SetScale(1f);
            GUILayout.EndHorizontal();
        }

        void Update()
        {
            Vector2 m = Input.mousePosition;
            m.y = Screen.height - m.y;
            m /= uiScale;
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (ctrl && (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus))) SetScale(uiScale + 0.1f);
            if (ctrl && (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus))) SetScale(uiScale - 0.1f);
            if (ctrl && (Input.GetKeyDown(KeyCode.Alpha0) || Input.GetKeyDown(KeyCode.Keypad0))) SetScale(1f);
            PumpDesignerTrials();
            KeepPrefsInStep();
            OrbitCamera.BlockInput = _run.InMenu || _left.Contains(m) || _right.Contains(m) || _bottom.Contains(m) || _center.Contains(m) || _tutorial.Contains(m);
            if (GUIUtility.keyboardControl != 0 || _run.InMenu) return;   // typing in a text field, or in the menus
            if (Input.GetKeyDown(KeyCode.Space)) _run.paused = !_run.paused;
            if (Input.GetKeyDown(KeyCode.F) && _run.MaxAllowed) { _run.fastForward = !_run.fastForward; _run.paused = false; }
            if (Input.GetKeyDown(KeyCode.H)) panel = panel == Panel.Help ? Panel.None : Panel.Help;
        }

        void OnDisable() => OrbitCamera.BlockInput = false;

        void Styles()
        {
            if (_box != null) return;
            _white = Texture2D.whiteTexture;
            var bg = new Texture2D(1, 1) { hideFlags = HideFlags.DontSave };
            bg.SetPixel(0, 0, new Color(0.07f, 0.09f, 0.08f, 0.82f));
            bg.Apply();
            _box = new GUIStyle(GUI.skin.box) { padding = new RectOffset(10, 10, 8, 8) };
            _box.normal.background = bg;
            _label = new GUIStyle(GUI.skin.label) { fontSize = 12, richText = true, wordWrap = true };
            _label.normal.textColor = new Color(0.9f, 0.92f, 0.88f);
            _small = new GUIStyle(_label) { fontSize = 11 };
            _small.normal.textColor = new Color(0.75f, 0.78f, 0.74f);
            _title = new GUIStyle(_label) { fontSize = 15, fontStyle = FontStyle.Bold };
            _button = new GUIStyle(GUI.skin.button) { fontSize = 11 };
            _buttonOn = new GUIStyle(_button) { fontStyle = FontStyle.Bold };
            _buttonOn.normal.textColor = new Color(1f, 0.85f, 0.3f);
        }

        [Tooltip("Show what each creature is doing (a small tag over it).")]
        public bool showStateTags = true;

        /// <summary>A coloured tag over every creature showing its behaviour state (roadmap step 81).</summary>
        void StateTags(EvolutionSim sim)
        {
            var cam = Camera.main;
            if (cam == null) return;
            var style = _small;
            foreach (var c in sim.creatures.creatures)
            {
                var b = c.form.body;
                Vector3 world = new Vector3(c.pos.x, Mathf.Max(c.form.height, c.form.Radius * 2f) * Creatures.CreaturePopulation.LengthScale(c) + 0.4f, c.pos.y);
                Vector3 sp = cam.WorldToScreenPoint(world);
                if (sp.z <= 0f || sp.z > 60f) continue;
                var (tag, col) = StateTag(c);
                float x = sp.x / uiScale, y = (Screen.height - sp.y) / uiScale;
                var r = new Rect(x - 22f, y - 9f, 44f, 16f);
                var old = GUI.color;
                GUI.color = new Color(col.r, col.g, col.b, 0.85f);
                GUI.Box(r, GUIContent.none);
                GUI.color = Color.white;
                GUI.Label(r, $"<color=#{ColorUtility.ToHtmlStringRGB(Color.Lerp(col, Color.white, 0.6f))}><b>{tag}</b></color>", style);
                GUI.color = old;
            }
        }

        /// <summary>A short tag for what it is doing: the activity, and whether it is on the way or at it.</summary>
        public static (string, Color) StateTag(Creatures.Creature c)
        {
            var a = c.activity;
            bool at = c.state == Creatures.CreatureState.Acting;
            if (c.state == Creatures.CreatureState.Idle) return ("idle", new Color(0.6f, 0.6f, 0.6f));
            return a switch
            {
                Creatures.CreatureActivity.Approach => (c.aim.Ref == null ? "wander" : at ? "follow" : "approach", new Color(0.6f, 0.6f, 0.6f)),
                Creatures.CreatureActivity.Avoid => ("avoid!", new Color(1f, 0.85f, 0.2f)),
                Creatures.CreatureActivity.Eat => c.aim.water ? (at ? "drink" : "→ water", new Color(0.3f, 0.6f, 1f)) : (at ? "eat" : "→ food", at ? new Color(0.3f, 0.8f, 0.3f) : new Color(0.5f, 0.75f, 0.4f)),
                Creatures.CreatureActivity.Attack => (at ? "strike" : "attack", new Color(1f, 0.35f, 0.25f)),
                Creatures.CreatureActivity.Reproduce => ("birth", new Color(1f, 0.5f, 0.8f)),
                Creatures.CreatureActivity.Rest => ("rest", new Color(0.55f, 0.45f, 0.85f)),
                Creatures.CreatureActivity.Dormant => ("dormant", new Color(0.4f, 0.4f, 0.6f)),
                Creatures.CreatureActivity.WarmUp => (at ? "basking" : "→ warmth", new Color(1f, 0.6f, 0.3f)),
                Creatures.CreatureActivity.CoolDown => (at ? "cooling" : "→ cool", new Color(0.4f, 0.8f, 0.9f)),
                _ => ("?", Color.gray),
            };
        }

        // ---------------- Species and reproduction (Phase 9) ----------------



        /// <summary>Species, biodiversity and breeding in one paragraph (roadmap steps 96, 98).</summary>
        public static string SpeciesSummary(Creatures.CreaturePopulation cp)
        {
            var (count, shannon, niche) = cp.Diversity();
            return $"<b>Species</b>: {count} alive ({cp.species.Count} ever, {cp.speciations} splits, {cp.extinctions} extinct). " +
                   $"Shannon diversity {shannon:0.00}, niche spread {niche:0.00}. " +
                   $"Births {cp.births} (asexual, one at a time), babies {cp.babiesBorn}.";
        }

        /// <summary>Life stage, growth, species and partner of one creature.</summary>
        public static string LifeText(Creatures.Creature c, Creatures.CreaturePopulation cp)
        {
            var f = c.form;
            var sp = cp.SpeciesOf(f);
            string s = $"<b>{cp.Stage(c)}</b>, {c.growth * 100f:0}% of adult size ({f.body.mass * c.growth:0} of {f.body.mass:0} kg). " +
                       $"Species {sp?.name ?? "?"}. " +
                       $"Its offspring are born one at a time at {Creatures.CreatureBody.BirthSize * 100f:0}% size (asexual: copies, sometimes mutated).";
            return s;
        }


        /// <summary>
        /// The family tree of species over time (roadmap step 97): one row per species, a bar from the year it split off to its
        /// extinction (grey) or now (coloured), joined to the species it split from.
        /// </summary>
        Vector2 _leftScroll;
        float _leftContent = 400f;
        bool _leftOpen = true, _rightOpen = true, _eventsOpen = true, _foldWorld = true, _foldControls = true, _foldChart = true, _foldLines = true;
        Vector2 _eventsScroll;
        Evolution.Creatures.Creature _lastPickC;

        /// <summary>Where the three side panels go (in UI units). Folded panels shrink to a small tab. When the left and right
        /// panels can't both fit, the right one goes over the left. Kept separate from drawing so tests can check it.</summary>
        public struct HudLayout { public Rect left, right, events; }

        public static HudLayout Layout(float W, float H, bool leftOpen, bool rightOpen, bool eventsOpen, float leftWant)
        {
            const float m = 8f, tabW = 96f, tabH = 24f;
            float eventsH = eventsOpen ? Mathf.Clamp(H * 0.25f, 70f, 140f) : tabH;
            float leftW = leftOpen ? Mathf.Min(350f, W - 2f * m) : tabW;
            float rightW = rightOpen ? Mathf.Min(360f, W - 2f * m) : tabW;
            var l = new HudLayout();
            float colH = H - 2f * m - eventsH - m;   // the columns stop above the events
            l.left = new Rect(m, m, leftW, leftOpen ? Mathf.Max(80f, Mathf.Min(colH, leftWant)) : tabH);
            l.right = new Rect(W - m - rightW, m, rightW, rightOpen ? Mathf.Max(80f, Mathf.Min(colH, 700f)) : tabH);
            float evW = eventsOpen ? Mathf.Min(760f, W - 2f * m) : tabW;
            l.events = new Rect((W - evW) * 0.5f, H - m - eventsH, evW, eventsH);
            return l;
        }

        /// <summary>Opens the inspector; on a screen too narrow for both columns, the left one folds.</summary>
        void OpenRight()
        {
            _rightOpen = true;
            if (W < 350f + 360f + 24f) _leftOpen = false;
        }

        void OnGUI()
        {
            if (_run.InMenu)
            {
                Styles();
                GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1f));
                _left = _right = _bottom = _center = Rect.zero;
                MenuGUI();
                return;
            }
            var sim = _run.Sim;
            if (sim == null) return;
            Styles();
            GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1f));

            if (showStateTags && sim.creatures != null && !_run.fastForward) StateTags(sim);
            _center = Rect.zero;
            CenterPanel(sim);
            PendingClickBanner();
            _tutorial = Rect.zero;
            TutorialCard();

            if (_leftOpen && _rightOpen && W < 350f + 360f + 24f) _rightOpen = false;   // no room for both: the inspector waits as a tab
            // A middle panel on a screen too narrow for it and both columns: the columns show as tabs while it is open.
            bool covered = panel != Panel.None && W - (_leftOpen ? 366f : 112f) - (_rightOpen ? 376f : 112f) < 380f;
            bool leftOpen = _leftOpen && !covered, rightOpen = _rightOpen && !covered;
            var lay = Layout(W, H, leftOpen, rightOpen, _eventsOpen, _leftContent + 24f);

            // Left column: folds away, and scrolls when the controls don't fit.
            _left = lay.left;
            if (leftOpen)
            {
                GUILayout.BeginArea(_left, _box);
                GUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Hide ◂", _button)) _leftOpen = false;
                GUILayout.EndHorizontal();
                _leftScroll = GUILayout.BeginScrollView(_leftScroll);
                GUILayout.BeginVertical();
                if (UiKit.Fold(ref _foldWorld, "<b>World</b>", _label)) Header(sim);
                if (UiKit.Fold(ref _foldControls, "<b>Controls</b>", _label)) Controls();
                if (UiKit.Fold(ref _foldChart, "<b>Population chart</b>", _label)) Chart(LayerSim() ?? _run.LifeSim ?? sim);
                if (UiKit.Fold(ref _foldLines, "<b>Species</b>", _label)) Lines(LayerSim() ?? _run.LifeSim ?? sim);
                GUILayout.EndVertical();
                if (Event.current.type == EventType.Repaint) _leftContent = GUILayoutUtility.GetLastRect().yMax + 26f;
                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            else if (GUI.Button(_left, "▸ Controls", _button)) { _leftOpen = true; if (covered) panel = Panel.None; if (W < 350f + 360f + 24f) _rightOpen = false; }

            // Right column: the inspector (or help, or the leading lines). Folds away; opens again when something is picked.
            if ((_run.SelectedCreature != _lastPickC && _run.SelectedCreature != null)) OpenRight();
            _lastPickC = _run.SelectedCreature;
            _right = lay.right;
            if (rightOpen)
            {
                GUILayout.BeginArea(_right);
                GUILayout.BeginVertical(_box);
                GUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Hide ▸", _button)) _rightOpen = false;
                GUILayout.EndHorizontal();
                _rightScroll = GUILayout.BeginScrollView(_rightScroll);
            if (_showHelp) Help();
            else if (_run.SelectedCreature != null && !_run.SelectedCreature.dead) CreatureInspector(_run.SelectedCreature, _run.SimOf(_run.SelectedCreature));
            else if (_run.Tiles != null) LayerSpecies();   // (designer 2026-12-16: every species, layer by layer)
            else TopVariants(_run.LifeSim ?? sim);
                GUILayout.EndScrollView();
                GUILayout.EndVertical();
                GUILayout.EndArea();
            }
            else if (GUI.Button(_right, "◂ Inspector", _button)) { if (covered) panel = Panel.None; OpenRight(); }

            _bottom = lay.events;
            if (_eventsOpen)
            {
                GUILayout.BeginArea(_bottom);
                GUILayout.BeginVertical(_box, GUILayout.ExpandHeight(true));
                GUILayout.BeginHorizontal();
                GUILayout.Label("<b>Events</b>", _label);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Hide ▾", _button)) _eventsOpen = false;
                GUILayout.EndHorizontal();
                _eventsScroll = GUILayout.BeginScrollView(_eventsScroll);
                int n = sim.recentEvents.Count;
                for (int i = Mathf.Max(0, n - 6); i < n; i++) GUILayout.Label(sim.recentEvents[i], _small);
                GUILayout.EndScrollView();
                GUILayout.EndVertical();
                GUILayout.EndArea();
            }
            else if (GUI.Button(_bottom, "▴ Events", _button)) _eventsOpen = true;
        }

        void Header(EvolutionSim sim)
        {
            GUILayout.Label("Evolution", _title);
            var cp = sim.creatures;
            if (cp == null) return;
            // Every body, wherever it lives (in a world of biome tiles they live in the tiles, not the world's own population).
            // Designer 2026-12-16: with the ladder on screen, the layer shown (its chunks); its own bodies only (visitors belong above).
            int alive = 0, light = 0, eat = 0, move = 0, born = 0, starved = 0, malnourished = 0, oldAge = 0, suffocated = 0, killed = 0, eatingNow = 0, movingNow = 0;
            var shownPops = _run.ShownPopulations;
            foreach (var p in shownPops)
            {
                born += p.born; starved += p.starved; malnourished += p.malnourished; oldAge += p.oldAge; suffocated += p.suffocated; killed += p.killed;
                foreach (var c in p.creatures)
                {
                    if (c.dead || c.Visitor) continue;
                    alive++;
                    if (c.form.lightCapture > 0f) light++;
                    if (c.form.body.biteRate > 0f) eat++;
                    if (p.CanMove(c)) move++;
                    if (c.activity == Creatures.CreatureActivity.Eat && c.state == Creatures.CreatureState.Acting && !c.form.rooted) eatingNow++;
                    else if (c.state == Creatures.CreatureState.Moving) movingNow++;
                }
            }
            var life = _run.LadderOn && shownPops.Count > 0 ? shownPops.OrderByDescending(p => p.creatures.Count).First() : _run.LifeSim?.creatures ?? cp;
            if (_run.LadderOn) GUILayout.Label($"<b>Layer {_run.LadderStepShown + 1} of {_run.LadderSteps}</b> (the layer on screen{(shownPops.Count > 1 ? $": its {shownPops.Count} chunks" : "")})", _small);
            GUILayout.Label($"Year <b>{sim.Years:0.0}</b>   Bodies <b>{alive}</b>   " +
                            $"<color=#b8f08a>{light} catch light</color> · <color=#ffb070>{eat} eat</color> · <color=#9fd8ff>{move} move</color>", _label);
            GUILayout.Label($"Now: {eatingNow} eating, {movingNow} on the move", _small);
            GUILayout.Label($"Born {born}   starved {starved}, malnourished {malnourished}{MainShortage(life)}, old age {oldAge}{(suffocated > 0 ? $", suffocated {suffocated}" : "")}, killed {killed}. " +
                            $"Body forms alive {life.FormsAlive} / {life.forms.Count}" + (_run.Tiles != null ? " (in the biome shown)" : "") +
                            (life.arrived || alive > 0 ? "" : $"   <color=#b9b6ff>Moving bodies arrive in year {sim.settings.creatureArrivalYear:0}</color>"), _small);
            GUILayout.Label($"Background trials: <b>{cp.trials.Pending + cp.abilityTrials.Pending}</b> queued, {cp.trials.Completed} done, {cp.trials.CacheHits} reused from cache", _small);
            GUILayout.Label(SpeciesSummary(life), _small);
            var tw = _run.Tiles;   // Phase 23: where each evolving biome stands
            if (tw != null && tw.levels.Count > 0)
                GUILayout.Label("Biomes: " + string.Join(" · ", tw.levels.Values.Where(lv => lv.level > 0).Select(lv => lv.Name)) + (tw.biomeLog.Count > 0 ? "   <i>" + tw.biomeLog[tw.biomeLog.Count - 1] + "</i>" : ""), _small);
            if (alive == 0) GUILayout.Label("<color=#ff8070><b>Every body has died out.</b> Press New run.</color>", _label);
        }

        /// <summary>Designer 2026-12-15: the ladder view (a biome's scale ladder, a step at a time, from 1 mm to its tile).</summary>
        void LadderControls()
        {
            if (_run.Tiles == null) return;
            GUILayout.BeginHorizontal();
            if (EvolutionSimulation.InWorldScene && GUILayout.Button("Ladder view (K)", _run.LadderOn ? _buttonOn : _button)) _run.SetLadder(!_run.LadderOn);   // (designer 2026-12-16: the evolution scene is always the ladder)
            if (_run.LadderOn)
            {
                GUI.enabled = _run.LadderStepShown > 0;
                if (GUILayout.Button("▼ smaller (PgDn)", _button)) _run.LadderStepBy(-1);
                GUI.enabled = _run.LadderStepShown < _run.LadderSteps - 1;
                if (GUILayout.Button("▲ bigger (PgUp)", _button)) _run.LadderStepBy(1);
                GUI.enabled = true;
                if (EvolutionSimulation.InWorldScene && GUILayout.Button("◀ biome", _button)) _run.LadderTileBy(-1);
                if (EvolutionSimulation.InWorldScene && GUILayout.Button("biome ▶", _button)) _run.LadderTileBy(1);
            }
            GUILayout.EndHorizontal();
            if (_run.LadderOn && _run.LadderStepShown < _run.LadderSteps - 1)
            {
                // Designer 2026-12-16: a layer's 4 simulated sections, one at a time or all together (Tab steps through them).
                GUILayout.BeginHorizontal();
                GUILayout.Label("Section (Tab):", _small, GUILayout.Width(90));
                if (GUILayout.Button("All", _run.LadderSection < 0 ? _buttonOn : _button)) _run.SetLadderSection(-1);
                for (int v = 0; v < TiledWorld.Varieties; v++)
                    if (GUILayout.Button((v + 1).ToString(), _run.LadderSection == v ? _buttonOn : _button)) _run.SetLadderSection(v);
                GUILayout.EndHorizontal();
            }
            if (_run.LadderOn) GUILayout.Label(_run.LadderInfo(), _small);
        }

        void Controls()
        {
            GUILayout.Space(4);
            // Time controls (roadmap step 111): pause, Watch, 1×, 10×, 100×, 1000× (simulated days per real second), Max.
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_run.paused ? "▶" : "❚❚", _run.paused ? _buttonOn : _button, GUILayout.Width(30))) _run.paused = !_run.paused;
            var mult = EvolutionSimulation.SpeedMultipliers;
            for (int i = 0; i < mult.Length; i++)
            {
                bool on = !_run.paused && !_run.fastForward && Mathf.Abs(_run.SpeedMultiplier - mult[i]) < mult[i] * 0.01f;
                GUI.enabled = mult[i] <= _run.MaxDaysPerSecond;   // above the settings menu's speed cap
                if (GUILayout.Button(EvolutionSimulation.SpeedNames[i], on ? _buttonOn : _button, GUILayout.Width(i == 0 ? 48 : i == 4 ? 48 : 38))) _run.SetSpeed(mult[i]);
                GUI.enabled = true;
            }
            GUI.enabled = _run.MaxAllowed;
            if (GUILayout.Button("Max", _run.fastForward ? _buttonOn : _button, GUILayout.Width(38))) { _run.fastForward = !_run.fastForward; _run.paused = false; }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            string speed = _run.paused ? "paused"
                : _run.fastForward ? $"fast-forward, nothing drawn: {_run.ActualYearsPerSecond:0.0} years per second ({_run.DaysPerSecond:0} days per second)"
                : $"{_run.SpeedMultiplier:0.##}× ({_run.SpeedMultiplier:0.##} days per second" +
                  (_run.SpeedMultiplier >= 30f ? $"; actual {_run.ActualYearsPerSecond * EvolutionSim.DaysPerYear:0} days per second)" : ")");
            GUILayout.Label("Speed: " + speed + ". Keys: Space pause, 1-5 speeds, F max.", _small);
            AheadControls();
            LadderControls();
            OwnBiomeControls();   // (designer 2026-12-16: the evolution scene's biome)
            if (!_run.fastForward) GUILayout.Label(_run.ViewStats(), _small);
            if (_run.Sim != null)
            {
                var sim0 = _run.Sim;
                float d = sim0.Day;
                float tod = Mathf.Repeat(d, 1f) * 24f;
                GUILayout.Label($"Year {(int)(d / EvolutionSim.DaysPerYear) + 1}, day {(int)Mathf.Repeat(d, EvolutionSim.DaysPerYear) + 1} ({SimWorld.SeasonName(d)}), " +
                                $"{(int)tod:00}:{(int)(Mathf.Repeat(tod, 1f) * 60f):00}. Sunlight today ×{sim0.world.SeasonLight(d):0.00}, " +
                                $"temperature {SimWorld.Season(d) * _run.settings.seasonTemperatureSwing + sim0.world.TemperatureShift:+0;-0} C from the yearly mean" +
                                ClimateNote(sim0), _small);
            }
            // Menus that open a row of choices and close again (2026-12-07), so the panel fits at any interface size.
            GUILayout.BeginHorizontal();
            UiKit.MenuButton(ref _leftMenu, "Panels", _button, _buttonOn);
            if (_run.Sim != null) UiKit.MenuButton(ref _leftMenu, "View", _button, _buttonOn);
            UiKit.MenuButton(ref _leftMenu, "Game", _button, _buttonOn);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            var items = new List<UiKit.Item>();
            if (_leftMenu == "Panels")
                foreach (var (label, p) in new[] { ("Graphs", Panel.Graphs), ("Designer", Panel.Designer), ("Species tree", Panel.Phylo), ("World sliders", Panel.World), ("Settings", Panel.Settings), ("Help", Panel.Help) })
                    items.Add(new UiKit.Item(label, () => panel = panel == p ? Panel.None : p, true, panel == p));
            else if (_leftMenu == "View" && _run.Sim != null)
            {
                items.Add(new UiKit.Item("Day/night light", () => _run.dayNightLighting = !_run.dayNightLighting, true, _run.dayNightLighting));
                items.Add(new UiKit.Item("State tags", () => showStateTags = !showStateTags, true, showStateTags));
                items.Add(new UiKit.Item(_run.follow ? "Following (C)" : "Follow selection (C)", () => _run.follow = !_run.follow, true, _run.follow));
                items.Add(new UiKit.Item(_run.followBehind ? "From behind" : "Keep angle", () => _run.followBehind = !_run.followBehind, true, _run.followBehind));
            }
            else if (_leftMenu == "Game")
            {
                items.Add(new UiKit.Item("Main menu", () => _run.BackToMenu()));
                items.Add(new UiKit.Item("Restart world", () => _run.NewRun()));
                if (_run.Log != null) items.Add(new UiKit.Item("Save logs", () => _run.Log.WriteSnapshot()));
                if (_run.Log != null) items.Add(new UiKit.Item("Logs folder", () => { _run.Log.WriteSnapshot(); Application.OpenURL("file:///" + _run.Log.folder.Replace('\\', '/')); }));
                items.Add(new UiKit.Item("Quick help", () => _showHelp = !_showHelp, true, _showHelp));
            }
            if (items.Count > 0) UiKit.Flow(Mathf.Max(120f, _left.width - 44f), items, _button, _buttonOn);
            // Save and load whole worlds (roadmap step 117).
            GUILayout.BeginHorizontal();
            GUILayout.Label("World name", _small, GUILayout.Width(72));
            _run.saveName = GUILayout.TextField(_run.saveName ?? "", GUILayout.Width(110));
            if (GUILayout.Button("Save", _button)) { _saveNote = "Saved: " + _run.SavePopulation(); GUI.FocusControl(null); }
            if (GUILayout.Button("Load", _button))
            {
                if (System.IO.File.Exists(PopulationFile.PathFor(_run.saveName))) { _run.RequestLoad(_run.saveName); _saveNote = "Loaded " + _run.saveName; }
                else _saveNote = "No save called " + _run.saveName;
                GUI.FocusControl(null);
            }
            GUILayout.EndHorizontal();
            GUILayout.Label((string.IsNullOrEmpty(_saveNote) ? "" : _saveNote + "  ") + $"F5 quick save, F9 quick load; autosave every {_run.autosaveYears:0} years.", _small);
            ScaleButtons();
        }

        static string ClimateNote(EvolutionSim sim)
        {
            var s = sim.settings;
            var parts = new List<string>();
            if (s.temperatureOffset != 0f) parts.Add($"climate {s.temperatureOffset:+0.#;-0.#} C");
            if (s.rainfallFactor != 1f) parts.Add($"rain ×{s.rainfallFactor:0.00}");
            if (s.sunlightFactor != 1f) parts.Add($"sun ×{s.sunlightFactor:0.00}");
            return parts.Count == 0 ? "." : ". " + string.Join(", ", parts) + ".";
        }


        /// <summary>What a form is like to eat: spiked or not.</summary>
        public static string DietSourcesText(Creatures.CreatureForm f, Creatures.CreaturePopulation cp)
        {
            var sb = new StringBuilder($"Form {f.name}");
            float spikes = Creatures.Combat.PointRetaliation(f);
            if (spikes > 0f) sb.Append($". Its points hit back for {spikes:0} J against whoever attacks or eats it");
            return sb.ToString();
        }

        /// <summary>A creature's senses, dispositions and what it noticed (Phase 7).</summary>
        public static string BehaviourText(Creatures.Creature c, Creatures.CreaturePopulation pop)
        {
            var f = c.form;
            var s = pop.SensesOf(f);
            var br = f.brain;
            var sb = new StringBuilder();
            sb.Append($"<b>{StateTag(c).Item1}</b>. Senses: sight {s.sightRange:0.#} m over {s.fieldOfView:0}°" + (s.measured ? $" (lifts its eyes to {s.lookEyeHeight * 100f:0} cm: ×{s.horizon:0.00})" : "") +
                      "" + SkinNote(c, pop) + ". ");
            if (br != null)
                sb.Append($"Doing: {DoingText(c)}. ");
            if (c.threat != null && !c.threat.dead) sb.Append($"Noticed a threat by {c.threatSensed.ToString().ToLower()}: {c.threat.form.name} (level {c.threatLevel:0.00}). ");
            return sb.ToString();
        }

        /// <summary>A creature's best attack, what it takes to kill it, and its wounds.</summary>
        public static string CombatText(Creatures.Creature c)
        {
            var f = c.form;
            var sb = new StringBuilder();
            var best = f.attacks?.Best;
            if (best != null) sb.Append($"Fights with its {best.Describe()}" + ". ");
            if (f.damage != null)
            {
                var k = f.damage.killDamage;
                sb.Append($"One hit kills it at {k[0]:0} J bludgeoning ({f.damage.killedBy[0]}), {k[1]:0} J piercing ({f.damage.killedBy[1]}).");
            }
            if (c.wounds != null && f.damage != null)
            {
                var hurt = new List<string>();
                for (int i = 0; i < c.wounds.Length && i < f.damage.parts.Length; i++)
                    if (c.wounds[i] > 0f) hurt.Add($"{f.damage.parts[i].name} {Mathf.Clamp01(c.wounds[i] / f.damage.parts[i].hp) * 100f:0}%" + (c.wounds[i] >= f.damage.parts[i].hp ? " (disabled)" : ""));
                sb.Append($" <color=#e07070>Wounded</color>: {string.Join(", ", hurt)} - sight ×{c.fx.sight:0.00}, speed ×{c.fx.speed:0.00}, attack and eating ×{c.fx.bite:0.00}; healing.");
            }
            return sb.ToString();
        }

        /// <summary>Its sections, joints, intake and eyes, in one line.</summary>
        public static string PartsText(Creatures.CreatureForm f)
        {
            var b = f.body; var st = f.stats;
            var sb = new StringBuilder($"{f.graph.sections.Count} section{(f.graph.sections.Count == 1 ? "" : "s")}, {f.Joints} joint{(f.Joints == 1 ? "" : "s")}");
            sb.Append(st != null && st.canEat ? $". Takes in food through tissue of hardness {b.intakeHardness:0.0} ({b.biteRate:0.#} kg/day), digests {b.digestEfficiency * 100f:0}%" : ". Can't eat");
            sb.Append(b.sees ? $". Eyes: sees ×{b.sight:0.00} over {b.fieldOfView:0}°" : ". No eyes");
            if (b.outer != null) sb.Append($". Outside: {b.outer.name}");
            return sb.ToString();
        }

        public static string DietText(float[] kg)
        {
            float total = 0f; foreach (var k in kg) total += k;
            if (total <= 0f) return "nothing eaten yet";
            var names = System.Enum.GetNames(typeof(Creatures.FoodKind));
            var parts = Enumerable.Range(0, kg.Length).Where(i => kg[i] > 0f).OrderByDescending(i => kg[i])
                .Select(i => $"{names[i].ToLower()} {kg[i] / total * 100f:0}%");
            return string.Join(", ", parts) + $" ({total:N0} kg)";
        }

        string _saveNote;

        void Chart(EvolutionSim sim)
        {
            if (_chart == null)
            {
                _chart = new Texture2D(ChartW, ChartH, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, filterMode = FilterMode.Point };
                _chartYear = -1;
            }
            int year = (int)sim.Years;
            if (year != _chartYear || _chartSim != sim) { DrawChart(sim); _chartYear = year; _chartSim = sim; }
            GUILayout.Space(6);
            GUILayout.Label("<b>Bodies alive</b> (per year)", _small);
            Rect r = GUILayoutUtility.GetRect(ChartW, ChartH, GUILayout.ExpandWidth(false));
            GUI.DrawTexture(r, _chart);
        }

        void DrawChart(EvolutionSim sim)
        {
            var px = new Color32[ChartW * ChartH];
            var bg = new Color32(20, 26, 22, 255);
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            var cHist = sim.creatures?.popHistory;
            int len = cHist?.Count ?? 0;
            int max = 10;
            if (cHist != null) foreach (int p in cHist) max = Mathf.Max(max, p);
            for (int x = 0; x < ChartW; x += 4) { px[(ChartH / 2) * ChartW + x] = new Color32(50, 60, 54, 255); }
            if (len >= 2)
            {
                var cc = new Color32(185, 182, 255, 255);
                int samples = Mathf.Min(len, ChartW);
                int px0 = -1, py0 = -1;
                for (int s = 0; s < samples; s++)
                {
                    int idx = Mathf.RoundToInt(s * (len - 1) / (float)(samples - 1));
                    int x = Mathf.RoundToInt(s * (ChartW - 1) / (float)(samples - 1));
                    int y = Mathf.RoundToInt(cHist[idx] / (float)max * (ChartH - 3)) + 1;
                    if (px0 >= 0) Line(px, px0, py0, x, y, cc);
                    px0 = x; py0 = y;
                }
            }
            _chart.SetPixels32(px);
            _chart.Apply();
        }

        static void Line(Color32[] px, int x0, int y0, int x1, int y1, Color32 c)
        {
            int dx = Mathf.Abs(x1 - x0), dy = -Mathf.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
            while (true)
            {
                if (x0 >= 0 && x0 < ChartW && y0 >= 0 && y0 < ChartH)
                {
                    px[y0 * ChartW + x0] = c;
                    if (y0 + 1 < ChartH) px[(y0 + 1) * ChartW + x0] = c;
                }
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }

        void Lines(EvolutionSim sim)
        {
            GUILayout.Space(6);
            var cp = sim.creatures;
            if (cp == null) return;
            GUILayout.Label("<b>Species</b>", _label);
            foreach (var sp in cp.species.Where(x => x.alive > 0).OrderByDescending(x => x.alive).Take(12))
                GUILayout.Label($"<b>{sp.name}</b>  <b>{sp.alive}</b> alive, {sp.forms} forms  <color=#999>({sp.totalBorn} ever; {sp.type?.stats?.Abilities()})</color>", _small);
            int extinct = cp.species.Count(x => x.Extinct);
            if (extinct > 0) GUILayout.Label($"<color=#999>{extinct} species died out</color>", _small);
        }

        void TopVariants(EvolutionSim sim)
        {
            GUILayout.Label("<b>Most common body forms</b>", _label);
            GUILayout.Label("Click a body to inspect it. Space = pause, drag = orbit, scroll = zoom, G = hide ground.", _small);
            var cp = sim.creatures;
            if (cp == null) return;
            foreach (var f in cp.forms.Where(x => x.alive > 0).OrderByDescending(x => x.alive).Take(10))
            {
                GUILayout.Space(3);
                GUILayout.Label($"<b>{f.name}</b>  {f.alive} alive · {f.totalBorn} ever · {f.graph?.sections.Count ?? 0} sections · {f.body.mass:0.#} kg", _small);
                GUILayout.Label("   It " + (f.stats?.Abilities() ?? "?"), _small);
            }
        }

        void CreatureInspector(Creatures.Creature c, EvolutionSim sim)
        {
            var f = c.form;
            Color fc = Creatures.CreatureViews.FormColor(f);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<color=#{ColorUtility.ToHtmlStringRGB(fc)}>■</color> <b>Creature #{c.id}</b>  form {f.name}  ({StateTag(c).Item1})", _title);
            if (GUILayout.Button("×", _button, GUILayout.Width(24))) _run.SelectedCreature = null;
            GUILayout.EndHorizontal();
            InspectorTabs(c, sim);
        }

        /// <summary>What it is doing, in words: the activity and what it is aimed at.</summary>
        public static string DoingText(Creatures.Creature c)
        {
            var a = c.aim;
            string what = a.body != null ? $"#{a.body.id} ({a.body.form.name})"
                        : a.carcass != null ? $"a carcass of {a.carcass.form.name}"
                        : a.water ? "water" : a.hasPlace ? "a spot nearby" : "nothing";
            bool at = c.state == Creatures.CreatureState.Acting;
            if (c.state == Creatures.CreatureState.Idle) return "about to decide";
            return c.activity switch
            {
                Creatures.CreatureActivity.Approach => a.Ref == null ? $"wandering ({c.moveMode.ToString().ToLower()})" : at ? $"staying near {what}" : $"going to {what}",
                Creatures.CreatureActivity.Avoid => $"moving away from {what} ({c.moveMode.ToString().ToLower()})",
                Creatures.CreatureActivity.Eat => at ? (a.water ? "drinking" : $"eating {what} ({c.lastBiteKgPerDay:0.0} kg/day)")
                                                     : $"going to eat {what} ({c.moveMode.ToString().ToLower()})",
                Creatures.CreatureActivity.Attack => $"going to attack {what} ({c.moveMode.ToString().ToLower()})",
                Creatures.CreatureActivity.Rest => "resting",
                Creatures.CreatureActivity.Dormant => "dormant (using little energy until something happens)",
                Creatures.CreatureActivity.WarmUp => at ? "warming up" : "going to the warmest spot nearby",
                Creatures.CreatureActivity.CoolDown => at ? "cooling down" : "going to the coolest spot nearby",
                _ => c.activity.ToString(),
            };
        }

        /// <summary>The brain: size, cost, what it wants right now (mode scores) and its strongest instincts.</summary>
        void BrainPanel(Creatures.Creature c, EvolutionSim sim)
        {
            var brain = c.form.brain;
            if (!sim.settings.creatureBrains || brain == null) return;
            GUILayout.Space(4);
            GUILayout.Label($"<b>Brain</b>: {brain.Hidden} hidden neurons, {brain.Connections} connections, costs {c.form.BrainEnergyPerDay(sim.settings):0.00} energy/day. Doing: <b>{c.activity}</b> (score {c.aimScore:0.00}), moving by {c.moveMode}", _small);
            GUILayout.Label("Best score of each activity over every target it noticed (blank: the body can't do it, or no target):", _small);
            var names = System.Enum.GetNames(typeof(Creatures.CreatureActivity));
            float max = float.MinValue, min = float.MaxValue;
            foreach (var v in c.brainOutputs) if (!float.IsInfinity(v)) { max = Mathf.Max(max, v); min = Mathf.Min(min, v); }
            for (int o = 0; o < names.Length; o++)
            {
                float v = c.brainOutputs[o];
                if (float.IsInfinity(v)) { Bar($"{names[o]} -", 0f, new Color(0.4f, 0.4f, 0.45f)); continue; }
                float t = max > min ? (v - min) / (max - min) : 0f;
                Bar($"{names[o]} {v:0.00}", t, o == (int)c.activity ? new Color(0.5f, 0.9f, 1f) : new Color(0.6f, 0.6f, 0.7f));
            }
            GUILayout.Label("Instincts: " + brain.Describe(), _small);
        }

        static string MainShortage(Creatures.CreaturePopulation cp)
        {
            int best = -1;
            for (int i = 0; i < cp.malnutritionDeaths.Length; i++)
                if (cp.malnutritionDeaths[i] > 0 && (best < 0 || cp.malnutritionDeaths[i] > cp.malnutritionDeaths[best])) best = i;
            return best < 0 ? "" : $", mostly {Creatures.CreatureNutrition.Tracked[best].ToString().ToLower()}";
        }

        /// <summary>The creature's nutrient stores, emptiest first (all of them would be a long list).</summary>
        void NutrientBars(Creatures.Creature c, EvolutionSim sim)
        {
            if (!sim.settings.creatureNutrition || c.stores == null || c.form.storeCapacity == null) return;
            var f = c.form;
            if (c.shortage >= 0)
                GUILayout.Label($"<color=#ff7070><b>Out of {Creatures.CreatureNutrition.Tracked[c.shortage].ToString().ToLower()}</b> for {c.shortageDays:0} days: losing health</color>", _small);
            var order = new List<int>();
            for (int i = 0; i < c.stores.Length; i++) if (f.dailyNeeds[i] > 0f) order.Add(i);
            order.Sort((x, y) => (c.stores[x] / f.storeCapacity[x]).CompareTo(c.stores[y] / f.storeCapacity[y]));
            for (int k = 0; k < order.Count && k < 4; k++)
            {
                int i = order[k];
                float frac = c.stores[i] / f.storeCapacity[i];
                float daysLeft = c.stores[i] / f.dailyNeeds[i];
                Bar($"{Creatures.CreatureNutrition.Tracked[i]}: {daysLeft:0} days left (needs {Grams(f.dailyNeeds[i])}/day, absorbs {f.absorption[i] * 100:0}%)",
                    frac, Color.Lerp(new Color(1f, 0.35f, 0.3f), new Color(0.45f, 0.75f, 1f), frac));
            }
        }

        static string Grams(float kg) => kg >= 1f ? $"{kg:0.0} kg" : kg >= 0.001f ? $"{kg * 1000f:0.#} g" : $"{kg * 1e6f:0} mg";

        Vector2 _trialsScroll;
        string _leftMenu = "Panels";

        void Bar(string label, float value, Color c)
        {
            GUILayout.Label(label, _small);
            Rect r = GUILayoutUtility.GetRect(300, 8, GUILayout.ExpandWidth(true));
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, 0.15f);
            GUI.DrawTexture(r, _white);
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value), r.height), _white);
            GUI.color = old;
        }

        void Help()
        {
            GUILayout.Label("<b>How it works</b>", _label);
            GUILayout.Label(
                "• Every living thing is a body: sections of tissue joined together, with a small brain. There is one kind of life, and what a body can do comes only from its tissues and shape.\n" +
                "• A body with light-catching tissue above the ground catches light; the tallest body in each 1 m cell takes light first, so shorter ones under it get less.\n" +
                "• Soil-taking tissue in the ground roots a body where it was born: it takes water and minerals from the soil around it and can't move.\n" +
                "• A body with a mouth and gut eats: other bodies (alive or dead), cave film and water. Muscles and joints let it move, as its trials found.\n" +
                "• A body grows only from what its tissues take in, and makes offspring (on its own, no partner) when it has enough. Offspring sometimes mutate.\n" +
                "• Two founders start a world: small rooted bodies at the start, a small moving one later. Everything else evolves from them.\n" +
                "• Dead bodies rot back into the soil. Everything is logged in SimulationLogs/.", _small);
            GUILayout.Space(6);
            GUILayout.Label("<b>Controls</b>", _label);
            GUILayout.Label(
                "• Time: Space pauses; 1-5 pick Watch, 1×, 10×, 100×, 1000× (simulated days per real second); F is Max (nothing drawn, as fast as possible).\n" +
                "• Click a body to inspect it: Overview, Body, Trials, Family and History tabs. Esc clears the selection.\n" +
                "• C follows the selection with the camera; 'From behind' turns the camera with a body.\n" +
                "• Graphs: population of every species, and average traits over the years.\n" +
                "• Designer: build a body, run its trials, then click on the ground to place it. Seed strings (EVO-B2:…) copy one body to share or import.\n" +
                "• Save and Load keep the whole world (F5 quick save, F9 quick load, and an autosave every few years). Menu goes back to the main menu.\n" +
                "• Look: the ground shows soil, grass, dry ground and snow as they look. Day/night light can be switched off.\n" +
                "• Colour comes from properties: harder is darker, more nutrients greener, more water bluer, denser redder. A body's outer colour can evolve; it blends in when that colour matches the ground.", _small);
        }

        static string F(float v) => v.ToString(Mathf.Abs(v) >= 100f ? "0" : Mathf.Abs(v) >= 1f ? "0.##" : "0.###", System.Globalization.CultureInfo.InvariantCulture);
        static string Short(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s.Substring(0, n) + "…";
    }
}
