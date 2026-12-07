using System.Collections.Generic;
using System.Linq;
using System.Text;
using Evolution.Organism;
using Evolution.Viewing;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>On-screen panels: run controls, population graph per line, line status, top variants, tree inspector, events.</summary>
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
                Vector3 world = new Vector3(c.pos.x, b.standHeight + b.plan.radius * 2f + 0.4f, c.pos.y);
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
                   $"Births {cp.births} (asexual, one at a time), babies {cp.babiesBorn}; swallowed whole {cp.swallowed}, came out alive {cp.passedThrough}.";
        }

        /// <summary>Life stage, growth, species and partner of one creature.</summary>
        public static string LifeText(Creatures.Creature c, Creatures.CreaturePopulation cp)
        {
            var f = c.form;
            var sp = cp.SpeciesOf(f);
            string s = $"<b>{cp.Stage(c)}</b>, {c.growth * 100f:0}% of adult size ({f.body.mass * c.growth:0} of {f.body.mass:0} kg). " +
                       $"Species {sp?.name ?? "?"}. " +
                       $"Its offspring are born one at a time at {f.plan.birthSize * 100f:0}% size (asexual: copies, sometimes mutated).";
            if (c.insideOf != null) s += $" Swallowed by #{c.insideOf.id}: passing through its gut alive.";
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
        SimTree _lastPickT;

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

            if (_run.Trials != null) { _center = Rect.zero; TrialsPanel(_run.Trials); return; }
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
                if (UiKit.Fold(ref _foldChart, "<b>Population chart</b>", _label)) Chart(sim);
                if (UiKit.Fold(ref _foldLines, "<b>Lines</b>", _label)) Lines(sim);
                GUILayout.EndVertical();
                if (Event.current.type == EventType.Repaint) _leftContent = GUILayoutUtility.GetLastRect().yMax + 26f;
                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            else if (GUI.Button(_left, "▸ Controls", _button)) { _leftOpen = true; if (covered) panel = Panel.None; if (W < 350f + 360f + 24f) _rightOpen = false; }

            // Right column: the inspector (or help, or the leading lines). Folds away; opens again when something is picked.
            if ((_run.SelectedCreature != _lastPickC && _run.SelectedCreature != null) || (_run.Selected != _lastPickT && _run.Selected != null)) OpenRight();
            _lastPickC = _run.SelectedCreature; _lastPickT = _run.Selected;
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
            else if (_run.SelectedCreature != null && !_run.SelectedCreature.dead) CreatureInspector(_run.SelectedCreature, sim);
            else if (_run.Selected != null && !_run.Selected.dead) Inspector(_run.Selected, sim);
            else TopVariants(sim);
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
            GUILayout.Label("Tree Evolution", _title);
            int[] st = new int[4];
            foreach (var t in sim.trees) st[(int)t.stage]++;
            int variantsAlive = 0;
            foreach (var v in sim.variants) if (v.alive > 0) variantsAlive++;
            GUILayout.Label($"Year <b>{sim.Years:0.0}</b>   Trees <b>{sim.trees.Count}</b>   " +
                            $"<color=#9fd8ff>{st[0]} baby</color> · <color=#b8f08a>{st[1]} adolescent</color> · " +
                            $"<color=#ffe07a>{st[2]} adult</color> · <color=#e0a060>{st[3]} elder</color>", _label);
            GUILayout.Label($"Born {sim.births}   Died {sim.deaths}   Variants alive {variantsAlive} / {sim.variants.Count}", _small);
            var cp = sim.creatures;
            if (cp != null)
            {
                string cs = cp.arrived
                    ? $"<color=#b9b6ff>Creatures <b>{cp.creatures.Count}</b></color> (born {cp.born}, starved {cp.starved}, malnourished {cp.malnourished}{MainShortage(cp)}, old age {cp.oldAge}{(cp.suffocated > 0 ? $", suffocated {cp.suffocated}" : "")}), ate {cp.treeKgEaten:0} kg of trees. " +
                      $"Body forms alive {cp.FormsAlive} / {cp.forms.Count}, gait races {cp.races.Count}, better walks found {cp.gaitImprovements}\n" +
                      $"Background trials: <b>{cp.trials.Pending}</b> queued{(cp.trials.Current != null ? $" (running: {cp.trials.Current.Form?.name} {cp.trials.Current.Progress * 100f:0}%)" : "")}, " +
                      $"{cp.trials.TrialsPerSecond:0.0} trials/s, {cp.trials.Completed} done, {cp.trials.CacheHits} reused from cache, " +
                      $"{cp.trials.LastPumpMs:0.0} ms last frame"
                    : $"<color=#b9b6ff>Creatures arrive in year {sim.settings.creatureArrivalYear:0}</color>";
                GUILayout.Label(cs, _small);
                if (cp.arrived) GUILayout.Label(SpeciesSummary(cp), _small);
            }
            var causes = new StringBuilder("Deaths: ");
            for (int i = 0; i < DeathCauses.Count; i++)
                if (sim.deathTotals[i] > 0) causes.Append((DeathCause)i).Append(' ').Append(sim.deathTotals[i]).Append("  ");
            GUILayout.Label(causes.ToString(), _small);
            if (sim.trees.Count == 0) GUILayout.Label("<color=#ff8070><b>Every line has died out.</b> Press New run.</color>", _label);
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
            if (_run.Sim != null) UiKit.MenuButton(ref _leftMenu, "Ground", _button, _buttonOn);
            if (_run.Sim != null) UiKit.MenuButton(ref _leftMenu, "View", _button, _buttonOn);
            UiKit.MenuButton(ref _leftMenu, "Game", _button, _buttonOn);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            var items = new List<UiKit.Item>();
            if (_leftMenu == "Panels")
                foreach (var (label, p) in new[] { ("Graphs", Panel.Graphs), ("Designer", Panel.Designer), ("Species tree", Panel.Phylo), ("Settings", Panel.Settings), ("Help", Panel.Help) })
                    items.Add(new UiKit.Item(label, () => panel = panel == p ? Panel.None : p, true, panel == p));
            else if (_leftMenu == "Ground" && _run.Sim != null)
                foreach (EvolutionSimulation.GroundView gv in System.Enum.GetValues(typeof(EvolutionSimulation.GroundView)))
                {
                    var v = gv;
                    items.Add(new UiKit.Item(v == EvolutionSimulation.GroundView.LightNow ? "Light now" : v == EvolutionSimulation.GroundView.Soil ? "Water" : v.ToString(), () => _run.groundView = v, true, _run.groundView == v));
                }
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


        /// <summary>What a form is like to eat: poisonous, or spiked.</summary>
        public static string DietSourcesText(Creatures.CreatureForm f, Creatures.CreaturePopulation cp)
        {
            var sb = new StringBuilder($"Form {f.name}");
            if (f.plan.toxin > 0f) sb.Append($". Poisonous to eat ({f.plan.toxin * 100f:0}%)");
            float spikes = Creatures.Combat.SpikeRetaliation(f.body);
            if (spikes > 0f) sb.Append($". Spikes stab biters for {spikes:0} J");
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
                      $", hearing {s.hearingRange:0.#} m, smell {s.smellRange:0.#} m, touch {s.touchRange:0.#} m" + (f.plan.camouflage > 0f ? $"; camouflage {f.plan.camouflage * 100f:0}%" : "") + SkinNote(c, pop) + ". ");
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
            if (best != null) sb.Append($"Fights with its {best.Describe()}" + (f.attackPending ? " (its attack trial is still queued)" : "") + ". ");
            if (f.damage != null)
            {
                var k = f.damage.killDamage;
                sb.Append($"One hit kills it at {k[0]:0} J bludgeoning ({f.damage.killedBy[0]}), {k[1]:0} J piercing ({f.damage.killedBy[1]}), {k[2]:0} J slashing ({f.damage.killedBy[2]}).");
            }
            if (c.wounds != null && f.damage != null)
            {
                var hurt = new List<string>();
                for (int i = 0; i < c.wounds.Length && i < f.damage.parts.Length; i++)
                    if (c.wounds[i] > 0f) hurt.Add($"{f.damage.parts[i].name} {Mathf.Clamp01(c.wounds[i] / f.damage.parts[i].hp) * 100f:0}%" + (c.wounds[i] >= f.damage.parts[i].hp ? " (disabled)" : ""));
                sb.Append($" <color=#e07070>Wounded</color>: {string.Join(", ", hurt)} - sight ×{c.fx.sight:0.00}, smell ×{c.fx.smell:0.00}, speed ×{c.fx.speed:0.00}, bite ×{c.fx.bite:0.00}; healing.");
            }
            return sb.ToString();
        }

        /// <summary>Organs, mouth, limbs and weapons of a creature body, in one line.</summary>
        public static string PartsText(Creatures.CreatureBody b)
        {
            var sb = new StringBuilder();
            sb.Append($"Mouth: {b.mouthType.ToString().ToLower()} (sharpness {b.plan.mouthSharpness:0.00}, opening {b.plan.mouthOpening:0.00}, hardness {b.mouthHardness:0.0}; " +
                      $"bites leaves ×{b.foodFactor[0]:0.00}, bark ×{b.foodFactor[1]:0.00}, meat ×{b.foodFactor[2]:0.00}). Organs: ");
            sb.Append(string.Join(", ", b.organs.Select(o => $"{o.kind.ToString().ToLower()} {o.mass * 1000f:0} g (×{o.effect:0.00}, {o.upkeep:0.000}/day)")));
            if (b.limbParts.Length > 0)
            {
                var limbs = b.limbParts.GroupBy(p => p.limb).Select(g =>
                {
                    var d = b.plan.limbs[g.Key];
                    float len = g.Where(p => p.side == g.First().side).Sum(p => p.length);
                    return $"{(d.paired ? "pair" : "one")} at {d.position:0.00}: {d.parts} part{(d.parts == 1 ? "" : "s")}, {len * 100f:0} cm, " +
                           $"{g.Sum(p => p.mass):0.0} kg, hip {g.First().torque:0} N·m ±{g.First().bend * Mathf.Rad2Deg:0}°" + (d.claw > 0f ? ", clawed" : "");
                });
                sb.Append($". Limbs (stands {b.standHeight * 100f:0} cm tall): ").Append(string.Join("; ", limbs));
            }
            if (b.weapons.Length > 0)
                sb.Append(". Weapons: ").Append(string.Join(", ", b.weapons.Select(w => $"{w.def.kind.ToString().ToLower()} {w.length * 100f:0} cm ({w.damage.ToString().ToLower()}, {w.material.ToString().ToLower()})")));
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
            GUILayout.Label("<b>Population of each line</b> (per year)" + (sim.creatures != null ? ", <color=#b9b6ff>creatures</color>" : ""), _small);
            Rect r = GUILayoutUtility.GetRect(ChartW, ChartH, GUILayout.ExpandWidth(false));
            GUI.DrawTexture(r, _chart);
        }

        void DrawChart(EvolutionSim sim)
        {
            var px = new Color32[ChartW * ChartH];
            var bg = new Color32(20, 26, 22, 255);
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            int len = sim.lines.Count > 0 ? sim.lines[0].popHistory.Count : 0;
            int max = 10;
            foreach (var l in sim.lines) foreach (int p in l.popHistory) max = Mathf.Max(max, p);
            var cHist = sim.creatures?.popHistory;
            if (cHist != null) foreach (int p in cHist) max = Mathf.Max(max, p);
            for (int x = 0; x < ChartW; x += 4) { px[(ChartH / 2) * ChartW + x] = new Color32(50, 60, 54, 255); }
            if (len >= 2)
            {
                foreach (var l in sim.lines)
                {
                    Color32 c = l.color;
                    int px0 = -1, py0 = -1;
                    int samples = Mathf.Min(len, ChartW);
                    for (int s = 0; s < samples; s++)
                    {
                        int idx = samples == 1 ? 0 : Mathf.RoundToInt(s * (len - 1) / (float)(samples - 1));
                        int x = samples == 1 ? 0 : Mathf.RoundToInt(s * (ChartW - 1) / (float)(samples - 1));
                        int y = Mathf.RoundToInt(l.popHistory[idx] / (float)max * (ChartH - 3)) + 1;
                        if (px0 >= 0) Line(px, px0, py0, x, y, c);
                        px0 = x; py0 = y;
                    }
                }
                // Creatures: lavender line, aligned to the same years.
                if (cHist != null && cHist.Count >= 2)
                {
                    var cc = new Color32(185, 182, 255, 255);
                    int offset = len - cHist.Count;
                    int samples = Mathf.Min(len, ChartW);
                    int px0 = -1, py0 = -1;
                    for (int s = 0; s < samples; s++)
                    {
                        int idx = Mathf.RoundToInt(s * (len - 1) / (float)(samples - 1)) - offset;
                        if (idx < 0) continue;
                        int x = Mathf.RoundToInt(s * (ChartW - 1) / (float)(samples - 1));
                        int y = Mathf.RoundToInt(cHist[Mathf.Min(idx, cHist.Count - 1)] / (float)max * (ChartH - 3)) + 1;
                        if (px0 >= 0) Line(px, px0, py0, x, y, cc);
                        px0 = x; py0 = y;
                    }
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
            GUILayout.Label("<b>Tree lines</b>", _label);
            foreach (var l in sim.lines)
            {
                GUILayout.BeginHorizontal();
                Rect sw = GUILayoutUtility.GetRect(14, 14, GUILayout.Width(14), GUILayout.Height(16));
                var old = GUI.color;
                GUI.color = l.Extinct ? l.color * 0.45f : l.color;
                GUI.DrawTexture(new Rect(sw.x, sw.y + 2, 12, 12), _white);
                GUI.color = old;
                int variantsAlive = 0;
                foreach (var v in sim.variants) if (v.line == l && v.alive > 0) variantsAlive++;
                string status = l.Extinct
                    ? $"<color=#ff8f80>extinct y{l.extinctDay / EvolutionSim.DaysPerYear:0}</color>, peak {l.peakAlive}"
                    : $"<b>{l.alive}</b> alive, {variantsAlive} variants, gen {l.maxGeneration}";
                GUILayout.Label($"<b>{l.name}</b>  {status}  <color=#999>({l.totalBorn} ever)</color>", _small);
                GUILayout.EndHorizontal();
            }
        }

        void TopVariants(EvolutionSim sim)
        {
            GUILayout.Label("<b>Most common variants</b>", _label);
            GUILayout.Label("Click a tree to inspect it. Space = pause, drag = orbit, scroll = zoom, G = hide ground.", _small);
            foreach (var v in sim.variants.Where(x => x.alive > 0).OrderByDescending(x => x.alive).Take(10))
            {
                GUILayout.Space(3);
                GUILayout.Label($"<color=#{ColorUtility.ToHtmlStringRGB(v.line.color)}>■</color> <b>{v.name}</b>  {v.alive} alive · gen {v.generation} · " +
                                $"{v.totalBorn} ever · {v.reproductions} reproductions", _small);
                GUILayout.Label("   " + Short(v.mutation, 150), _small);
            }
        }

        void Inspector(SimTree t, EvolutionSim sim)
        {
            var v = t.variant;
            var b = t.body;
            var dna = v.dna;
            string col = ColorUtility.ToHtmlStringRGB(v.line.color);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<color=#{col}>■</color> <b>{v.name}</b>  ({t.stage})", _title);
            if (GUILayout.Button("×", _button, GUILayout.Width(24))) _run.Selected = null;
            GUILayout.EndHorizontal();
            if (InspectorTabs(null, t, sim)) return;
            GUILayout.BeginHorizontal();
            GUILayout.EndHorizontal();

            float elderIn = (v.stats.elderAge - t.age) / EvolutionSim.DaysPerYear;
            GUILayout.Label($"Line {v.line.name}, generation {v.generation}. Age {t.age / EvolutionSim.DaysPerYear:0.0} y" +
                            (t.stage == LifeStage.Elder ? $", elder: materials at {t.vigor * 100:0}%" : elderIn > 0 ? $", elder in {elderIn:0.0} y" : ""), _label);

            Bar("Health", t.health, new Color(0.4f, 0.85f, 0.4f));
            float goal = t.stage < LifeStage.Adult ? v.Body(t.stage + 1).cost - b.cost : sim.settings.reproductionCostMultiplier * v.Body(LifeStage.Adult).cost;
            string goalName = t.stage < LifeStage.Adult ? $"grow to {(t.stage + 1)}" : $"make {sim.settings.seedsPerReproduction} offspring";
            Bar($"Energy {t.energy:0} / {goal:0} to {goalName}", goal > 0 ? t.energy / goal : 0f, new Color(1f, 0.8f, 0.3f));

            GUILayout.Space(4);
            GUILayout.Label($"Light reaching canopy <b>{t.lightFraction * 100:0}%</b> (shade from taller trees), water {t.water:0.0}/day (needs {b.waterUpkeep:0.0} + photosynthesis)", _small);
            GUILayout.Label($"Income {t.income:0.0}/day − upkeep {t.upkeep:0.0}/day = <b>{t.income - t.upkeep:+0.0;-0.0}</b>. Limited by <b>{(t.waterLimited ? "water (roots)" : "light (leaves)")}</b>", _small);
            GUILayout.Label($"Height {b.height:0.0} m (buckles above {0.8f * sim.CriticalHeight(t):0.0}), crown radius {b.crownRadius:0.0} m, roots reach {b.rootRadius:0.0} m", _small);
            GUILayout.Label($"Mass {b.mass:0} kg: roots {b.roots.mass:0}, bark {b.bark.mass:0}, leaves {b.leaves.mass:0}. Body cost {b.cost:0}", _small);
            {
                string soil = string.Join(", ", System.Linq.Enumerable.Range(0, TreeSoil.Count).Select(k => $"{TreeSoil.Nutrients[k]} {sim.RootZoneAvailable(t, k):0.####} kg/m²"));
                GUILayout.Label($"Air {t.temperature:0.#} C{(t.dormant ? " (<b>dormant</b>: too cold to grow)" : "")}: growth ×{sim.TreeGrowthFactor(t.temperature):0.00}, upkeep ×{t.upkeepFactor:0.00}. " +
                                $"Soil nutrients got <b>{t.nutrientFactor * 100:0}%</b> of need. Under its roots: {soil}", _small);
            }

            if (dna != null)
            {
                GUILayout.Space(4);
                GUILayout.Label("<b>Materials</b>", _label);
                GUILayout.Label($"Leaves: light absorb {F(dna.leaves.GetAbsorption(Nutrient.Sunlight))}, surface ×{F(dna.leaves.surfaceAreaMultiplier)}, hardness {F(dna.leaves.hardness)}, lifespan {dna.leaves.lifespanDays:0} d", _small);
                GUILayout.Label($"Roots: water absorb {F(dna.roots.GetAbsorption(Nutrient.Water))}, grip {F(dna.roots.grip)}, poison resist {F(dna.roots.chemicalResistance.poison)}, surface ×{F(dna.roots.surfaceAreaMultiplier)}", _small);
                GUILayout.Label($"Bark: tensile {F(dna.bark.tensileStrength)} MPa, toughness {F(dna.bark.toughness)}, density {dna.bark.density:0}, lifespan {dna.bark.lifespanDays / 365f:0} y", _small);
            }

            GUILayout.Space(4);
            GUILayout.Label("<b>Ancestry</b> (newest first)", _label);
            var a = v;
            for (int i = 0; i < 6 && a != null; i++, a = a.parent)
            {
                string state = a.alive > 0 ? $"{a.alive} alive" : "died out";
                GUILayout.Label($"<b>{a.name}</b> ({state}, {a.totalBorn} ever): {Short(a.mutation, 160)}", _small);
            }
        }

        void CreatureInspector(Creatures.Creature c, EvolutionSim sim)
        {
            var f = c.form;
            var b = f.body;
            var g = f.gait;
            Color fc = Creatures.CreatureViews.FormColor(f);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<color=#{ColorUtility.ToHtmlStringRGB(fc)}>■</color> <b>Creature #{c.id}</b>  form {f.name}  ({StateTag(c).Item1})", _title);
            if (GUILayout.Button("×", _button, GUILayout.Width(24))) _run.SelectedCreature = null;
            GUILayout.EndHorizontal();
            if (InspectorTabs(c, null, sim)) return;
            GUILayout.BeginHorizontal();
            GUILayout.EndHorizontal();
            string doing = DoingText(c);
            GUILayout.Label($"Age {c.age / EvolutionSim.DaysPerYear:0.0} of {b.lifespanDays / EvolutionSim.DaysPerYear:0.0} y, {doing}. " +
                            $"Crawled {c.distance:0} m, ate {c.eatenKg:0} kg, {c.children} children.", _label);
            GUILayout.Label(LifeText(c, sim.creatures), _small);
            Bar("Health", c.health, new Color(0.4f, 0.85f, 0.4f));
            {
                var cp = sim.creatures;
                float need = b.cost * (0.5f + cp.LitterCost(f, cp.LitterSize(f)));
                Bar($"Energy {c.energy:0} / {need:0} to breed", c.energy / need, new Color(1f, 0.8f, 0.3f));
            }
            {
                int cell = sim.world.CellOf(c.pos);
                float air = cell >= 0 ? sim.world.Temperature(cell, sim.Day) : 0f;
                GUILayout.Label($"Body {c.bodyTemperature:0.#} C (air {air:0.#} C + {f.Warmth(sim.settings):0.#} from its own heat; skin conducts {f.skin.thermalConductivity:0.##} W/m·K). " +
                                $"Comfortable {sim.settings.creatureColdLimit:0}–{sim.settings.creatureHeatLimit:0} C: colder, it shivers (extra energy) then freezes; hotter, it overheats.", _small);
            }
            GUILayout.Label($"Diet of form {f.name}: {DietText(f.dietKg)}" + (c.gut.Count > 0 ? $". Carrying {c.gut.Count} swallowed bod{(c.gut.Count == 1 ? "y" : "ies")} that resist digestion" : ""), _small);
            GUILayout.Label("Layers (inside out): " + string.Join(", ", System.Array.ConvertAll(b.layers, l => $"{l.kind.ToString().ToLower()} {l.stats.mass:0.#} kg")) +
                            (b.leverBonus > 1f ? $". Bone/cartilage lever ×{b.leverBonus:0.00}" : "") + (b.fatReserve > 0f ? $". Fat reserve ×{1f + b.fatReserve:0.00} against starving" : ""), _small);
            GUILayout.Label(PartsText(b), _small);
            GUILayout.Label(CombatText(c), _small);
            GUILayout.Label(BehaviourText(c, sim.creatures), _small);
            GUILayout.Label(DietSourcesText(c.form, sim.creatures), _small);
            NutrientBars(c, sim);
            BrainPanel(c, sim);
            GUILayout.Label($"Genome: base seed {f.genome.baseSeed} + {f.genome.DeltaCount} changed genes", _small);

            GUILayout.Space(4);
            GUILayout.Label($"<b>Body</b>: {b.boneZ.Length} segments, {f.Joints} joint{(f.Joints == 1 ? "" : "s")}, {b.layers.Length} layers" +
                            (b.limbParts.Length > 0 ? $", {b.limbParts.Length} limb parts" : ""), _label);
            GUILayout.Label($"{b.plan.length:0.0} m long, {b.mass:0} kg: <color=#d06060>gut {b.gutStats.mass:0}</color>, " +
                            $"<color=#e09090>muscle {b.muscleStats.mass:0}</color>, <color=#9a9cf0>skin {b.skinStats.mass:0}</color>. Body cost {b.cost:0}, upkeep {b.energyUpkeep:0.0}/day", _small);
            if (f.Joints > 0)
                GUILayout.Label($"Joint bends up to <b>{b.jointBend[0] * Mathf.Rad2Deg:0}°</b> (limited by the {b.bendLimitedBy[0]}); its muscle can apply {b.jointTorque[0]:0} N·m. Skin grip {F(b.skin.grip)}.", _small);
            GUILayout.Label($"Mouth reaches {b.reach:0.0} m high (rearing up on the joint). Bite {b.biteRate:0} kg/day × gut hardness {F(b.gut.hardness)} ÷ (tissue hardness + 1), digests {b.digestEfficiency * 100:0}%", _small);
            GUILayout.Label(f.parent == null ? "Founder form." : $"Mutated from {f.parent.name} in year {f.bornYear:0}: {f.mutation}. {f.alive} alive, {f.totalBorn} ever.", _small);

            GUILayout.Space(4);
            GUILayout.Label("<b>Walk</b> (learned in 10-second gait races, replayed as an animation)", _label);
            if (f.gaitPending)
                GUILayout.Label($"<color=#ffd070>Its own gait race is still queued; until then it walks like its parent {f.parent?.name}.</color>", _small);
            if (g != null)
            {
                GUILayout.Label($"Best of 10 variants: <b>{g.raceDistance:0.00} m in 10 s</b>. Each {g.genome.period:0.00} s cycle moves it {g.cycleDistance * 100:0} cm. " +
                                $"Crawling {sim.settings.crawlSecondsPerDay:0} s a day → <b>{f.SpeedPerDay(sim.settings.crawlSecondsPerDay):0.0} m/day</b>, costing {f.MoveCostPerMetre(sim.settings):0.0} energy/m (its walk needs {g.workPerMetre / 1000f:0.0} kJ of muscle work per metre).", _small);
                GUILayout.Label($"Races run for this body: {g.races}, better walks found: {g.improvements}. Pattern: {g.genome.Describe()}", _small);
                for (int i = Mathf.Max(0, f.gaitHistory.Count - 4); i < f.gaitHistory.Count; i++) GUILayout.Label("• " + f.gaitHistory[i], _small);
            }
            GUILayout.Space(4);
            GUILayout.Label("Tip: use the Watch speed and Follow to see the walk it learned.", _small);
        }

        /// <summary>What it is doing, in words: the activity and what it is aimed at.</summary>
        public static string DoingText(Creatures.Creature c)
        {
            var a = c.aim;
            string what = a.tree != null ? $"a {a.tree.variant.name} {a.tree.stage.ToString().ToLower()}"
                        : a.body != null ? $"#{a.body.id} ({a.body.form.name})"
                        : a.carcass != null ? $"a carcass of {a.carcass.form.name}"
                        : a.water ? "water" : a.hasPlace ? "a spot nearby" : "nothing";
            bool at = c.state == Creatures.CreatureState.Acting;
            if (c.state == Creatures.CreatureState.Idle) return "about to decide";
            return c.activity switch
            {
                Creatures.CreatureActivity.Approach => a.Ref == null ? $"wandering ({c.moveMode.ToString().ToLower()})" : at ? $"staying near {what}" : $"going to {what}",
                Creatures.CreatureActivity.Avoid => $"moving away from {what} ({c.moveMode.ToString().ToLower()})",
                Creatures.CreatureActivity.Eat => at ? (a.water ? "drinking" : a.tree != null ? $"eating {(c.eatingLeaves ? "leaves" : "bark")} of {what} ({c.lastBiteKgPerDay:0.0} kg/day)" : $"eating {what} ({c.lastBiteKgPerDay:0.0} kg/day)")
                                                     : $"going to eat {what} ({c.moveMode.ToString().ToLower()})",
                Creatures.CreatureActivity.Attack => $"going to attack {what} ({c.moveMode.ToString().ToLower()})",
                Creatures.CreatureActivity.Rest => "resting",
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

        void TrialsPanel(Creatures.GaitTrialsView t)
        {
            var race = t.race;
            float w = Mathf.Min(460, W - 20);
            _left = new Rect(8, 8, w, H - 16);
            _right = _bottom = Rect.zero;
            GUILayout.BeginArea(_left);
            GUILayout.BeginVertical(_box);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Gait trials", _title);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Skip to result", _button)) _run.SkipTrials();
            GUILayout.EndHorizontal();
            _trialsScroll = GUILayout.BeginScrollView(_trialsScroll);
            GUILayout.Label("Before the simulation starts, every organism gets 10 variant ways of moving and 10 seconds of real physics to get as far as it can " +
                            "with the joints and muscles it has. The winner's walk is saved as an animation; the simulation only replays it.", _small);
            GUILayout.Space(4);
            var b = t.form.body;
            GUILayout.Label($"<b>Creature</b>: {t.form.Joints} joint, {b.mass:0} kg, muscle torque {b.jointTorque[0]:0} N·m, joint bends ±{b.jointBend[0] * Mathf.Rad2Deg:0}°", _label);
            Bar($"{race.Time:0.0} / {race.seconds:0} s", race.Time / race.seconds, new Color(0.7f, 0.75f, 1f));
            var order = t.Standings();
            float max = 0.5f;
            for (int i = 0; i < race.Variants; i++) max = Mathf.Max(max, race.Distance(i));
            for (int rank = 0; rank < order.Length; rank++)
            {
                int v = order[rank];
                float d = race.Distance(v);
                GUILayout.BeginHorizontal();
                var old = GUI.color;
                GUILayout.Label($"<color=#{ColorUtility.ToHtmlStringRGB(Creatures.GaitTrialsView.LaneColor(v))}>■</color> {(rank == 0 ? "<b>" : "")}Variant {v + 1}{(rank == 0 ? " (leading)</b>" : "")}", _small, GUILayout.Width(150));
                GUILayout.Label(race.Broken(v) ? "out" : $"{d:+0.00;-0.00} m", _small, GUILayout.Width(60));
                Rect r = GUILayoutUtility.GetRect(100, 8, GUILayout.ExpandWidth(true));
                r.y += 5;
                GUI.color = new Color(1, 1, 1, 0.12f);
                GUI.DrawTexture(r, _white);
                GUI.color = Creatures.GaitTrialsView.LaneColor(v);
                GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(d / max), r.height), _white);
                GUI.color = old;
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(4);
            GUILayout.Label("<b>Trees</b>: no joints and no muscle, so all 10 tree variants stay exactly where they are (0.00 m). Trees stay rooted and get no walking animation.", _small);
            GUILayout.Space(4);
            GUILayout.Label("Each time a creature's body mutates it races again (its inherited walk against 9 new ones), and now and then a form re-races just to look for a better walk.", _small);
            ScaleButtons();
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Speed ×{_run.gaitTrialSpeed:0.##}", _small, GUILayout.Width(70));
            if (GUILayout.Button("−", _button, GUILayout.Width(24))) _run.gaitTrialSpeed = Mathf.Max(0.25f, _run.gaitTrialSpeed * 0.5f);
            if (GUILayout.Button("+", _button, GUILayout.Width(24))) _run.gaitTrialSpeed = Mathf.Min(4f, _run.gaitTrialSpeed * 2f);
            GUILayout.EndHorizontal();
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.EndArea();
        }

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
                "• Trees turn light (leaves) and water (roots) into energy. The lower of the two limits them.\n" +
                "• Canopies stack by height in every 1 m cell: the tallest take light first, so shorter trees underneath starve in the shade.\n" +
                "• Roots in the same cell split its water. Green soil is wet, yellow is dry, grey patches are poisoned.\n" +
                "• Life stages: a baby's body costs ¼ of the adult, an adolescent ½. Growing up means paying the difference.\n" +
                "• Adults reproduce by spending 4× their body cost: 10 babies (2.5×) plus each baby's starting reserve.\n" +
                "• Elders pay the same upkeep while every material stat wears down, until they die.\n" +
                "• Bigger isn't free: light grows with crown area (size²) but cost and upkeep grow with mass (size³), and tall thin trunks buckle.\n" +
                "• Every material stat has a use (hardness vs pests, grip anchors, poison resistance, senses, regeneration, lifespan) and a cost: upkeep rises with the square of each stat.\n" +
                "• 25% of offspring mutate 1-3 traits (shape or material). Each mutation is a new variant; everything is logged in SimulationLogs/.\n" +
                "• Creatures (lavender) arrive later. They have 3 layers — gut (eats), muscle (moves), skin (grips) — and one joint that lets all layers bend. " +
                "How they walk is learned before the simulation in a 10-second physics race between 10 variant walks; the winner is saved as an animation and only replayed here. " +
                "Babies sometimes mutate (body plan or layers): each new body races again, and living forms now and then re-race to look for a better walk. " +
                "They smell trees, rear up on the joint to eat leaves they can reach or bark otherwise. Harder bark slows their bite. " +
                "They reproduce when they've eaten enough and starve when they can't.", _small);
            GUILayout.Space(6);
            GUILayout.Label("<b>Controls</b>", _label);
            GUILayout.Label(
                "• Time: Space pauses; 1-5 pick Watch, 1×, 10×, 100×, 1000× (simulated days per real second); F is Max (nothing drawn, as fast as possible).\n" +
                "• Click a creature or tree to inspect it: Overview, Body, Trials, Family and History tabs. Esc clears the selection.\n" +
                "• C follows the selection with the camera; 'From behind' turns the camera with a creature.\n" +
                "• Graphs: population of every species and tree line, and average traits over the years.\n" +
                "• Designer: build a creature or tree, run its trials, then click on the ground to place it. Seed strings (EVO-C1:… / EVO-T1:…) copy one organism to share or import.\n" +
                "• Save and Load keep the whole world (F5 quick save, F9 quick load, and an autosave every few years). Menu goes back to the main menu.\n" +
                "• Look: the Natural ground shows soil, grass, dry ground and snow; Water, Temperature and the nutrients are data views. Day/night light can be switched off.\n" +
                "• Creatures wear their evolved skin colour; camouflage only works fully when it matches the ground (a pale coat on snow, a green one in grass).", _small);
        }

        static string F(float v) => Mutator.Fmt(v);
        static string Short(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s.Substring(0, n) + "…";
    }
}
