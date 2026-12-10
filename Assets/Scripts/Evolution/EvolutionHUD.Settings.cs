using UnityEngine;
using Evolution.Viewing;

namespace Evolution.Sim
{
    /// <summary>
    /// The settings menu (roadmap step 126), the help pages and the first-world tutorial (step 127). Settings are reached
    /// from the main menu and from the Settings button in a running world; help from the Help button or H.
    /// </summary>
    public partial class EvolutionHUD
    {
        Vector2 _settingsScroll, _helpScroll;
        int _helpPage;
        float _prefsDirtyAt = -1f;

        // ---------------- Settings ----------------

        /// <summary>The settings rows; applies and saves whatever changes.</summary>
        void SettingsGUI()
        {
            var p = _run.prefs;
            if (p == null) { GUILayout.Label("Settings are available in play mode.", _small); return; }
            var before = JsonUtility.ToJson(p);

            GUILayout.Label("<b>Graphics</b>", _label);
            var names = QualitySettings.names;
            int q = p.quality < 0 ? QualitySettings.GetQualityLevel() : p.quality;
            q = IntRow("Quality", q, 0, Mathf.Max(0, names.Length - 1), names.Length > 0 ? names[Mathf.Clamp(q, 0, names.Length - 1)] : "-");
            if (q != (p.quality < 0 ? QualitySettings.GetQualityLevel() : p.quality)) p.quality = q;
            p.vSync = ToggleRow("VSync", p.vSync);
            if (!p.vSync)
            {
                int[] caps = { 30, 60, 120, 144, 0 };
                int ci = System.Array.IndexOf(caps, p.frameCap); if (ci < 0) ci = 1;
                ci = IntRow("Frame cap", ci, 0, caps.Length - 1, caps[ci] == 0 ? "none" : caps[ci] + " fps");
                p.frameCap = caps[ci];
            }
            if (!Application.isEditor) p.fullscreen = ToggleRow("Full screen", p.fullscreen);
            p.creatureDetailDistance = Mathf.Round(SliderRow("Animated bodies", p.creatureDetailDistance, 10f, 200f, $"{p.creatureDetailDistance:0} m") / 5f) * 5f;
            p.drawDistance = Mathf.Round(SliderRow("Draw distance", p.drawDistance, 200f, 3000f, $"{p.drawDistance:0} m") / 50f) * 50f;
            p.dayNightLighting = ToggleRow("Day/night light", p.dayNightLighting);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Interface size", _small, GUILayout.Width(110));
            ScaleButtons();
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.Label("<b>Simulation</b>", _label);
            var mult = EvolutionSimulation.SpeedMultipliers;
            int cap = 0;
            for (int i = 0; i < mult.Length; i++) if (mult[i] <= p.maxDaysPerSecond + 1e-3f) cap = i;
            cap = IntRow("Fastest speed", cap, 1, mult.Length - 1, EvolutionSimulation.SpeedNames[Mathf.Clamp(cap, 1, mult.Length - 1)]);
            p.maxDaysPerSecond = mult[Mathf.Clamp(cap, 1, mult.Length - 1)];
            p.allowMax = ToggleRow("Allow Max", p.allowMax);
            p.frameBudgetMs = Mathf.Round(SliderRow("Time per frame", p.frameBudgetMs, 5f, 60f, $"{p.frameBudgetMs:0} ms"));
            p.fastForwardBudgetMs = Mathf.Round(SliderRow("Max frame time", p.fastForwardBudgetMs, 50f, 1000f, $"{p.fastForwardBudgetMs:0} ms") / 10f) * 10f;
            p.autosaveYears = Mathf.Round(SliderRow("Autosave every", p.autosaveYears, 0f, 200f, p.autosaveYears <= 0f ? "never" : $"{p.autosaveYears:0} years") / 5f) * 5f;
            p.showGaitTrials = ToggleRow("Show first race", p.showGaitTrials);
            GUILayout.Label("<i>Time per frame: how much of each frame the simulation may use (more = faster at high speeds, a less smooth picture). " +
                            "Max frame time: the same in Max, where nothing is drawn.</i>", _small);


            GUILayout.Space(6);
            GUILayout.Label("<b>Help</b>", _label);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(p.tutorialDone ? "Show the tutorial again" : "Tutorial is on", _button)) { p.tutorialDone = false; _tutorialStep = 0; }
            if (GUILayout.Button("Back to defaults", _button))
            {
                bool tut = p.tutorialDone;
                _run.prefs = p = new GameSettings { tutorialDone = tut };
            }
            GUILayout.EndHorizontal();
            GUILayout.Label($"<i>Saved in {GameSettings.FilePath}</i>", _small);

            if (JsonUtility.ToJson(p) != before)
            {
                p.Apply(_run);
                p.Save();
            }
        }

        /// <summary>Settings or help as a full page of the main menu.</summary>
        void MenuPage(bool settings)
        {
            float w = Mathf.Min(settings ? 560f : 680f, W - 20f), h = Mathf.Min(H - 20f, 720f);
            var r = new Rect((W - w) * 0.5f, (H - h) * 0.5f, w, h);
            GUILayout.BeginArea(r, _box);
            GUILayout.Label(settings ? "Settings" : "How to play", _title);
            if (settings) { _settingsScroll = GUILayout.BeginScrollView(_settingsScroll); SettingsGUI(); }
            else { _helpScroll = GUILayout.BeginScrollView(_helpScroll); HelpGUI(); }
            GUILayout.EndScrollView();
            if (GUILayout.Button("Back", _button, GUILayout.Width(80))) _menu = MenuScreen.Main;
            GUILayout.EndArea();
        }

        /// <summary>The Look row changes the running world directly: keep the saved settings in step with them.</summary>
        void KeepPrefsInStep()
        {
            var p = _run.prefs;
            if (p == null) return;
            if (p.dayNightLighting != _run.dayNightLighting)
            {
                p.dayNightLighting = _run.dayNightLighting;
                _prefsDirtyAt = Time.unscaledTime;
            }
            if (_prefsDirtyAt >= 0f && Time.unscaledTime - _prefsDirtyAt > 1f) { p.Save(); _prefsDirtyAt = -1f; }
        }

        // ---------------- Help (roadmap step 127) ----------------

        static readonly string[] HelpTitles = { "Getting started", "Layers", "Trials", "Evolution", "Living together", "The world", "Controls" };

        static readonly string[] HelpPages =
        {
            "<b>What you are watching</b>\n" +
            "A generated world of rock, soil, water and climate. Small rooted bodies are planted on it at the start; after a few years small moving bodies arrive. " +
            "Nothing is scripted: every body is built from layers of tissue, pays for itself in energy and nutrients, and passes its genes on with small mutations. " +
            "Whatever survives and breeds becomes common.\n\n" +
            "<b>A first look</b>\n" +
            "• Space pauses. 1-5 set the speed (1× is one simulated day per second; 100× is a year in under four seconds).\n" +
            "• Click a body to inspect it; the tabs show its body, trials, family and life story.\n" +
            "• Graphs show the populations and the average traits over the years: that is evolution happening.\n" +
            "• Save often (F5); a world that has run for centuries is worth keeping.",

            "<b>Everything is made of layers</b>\n" +
            "A body is sections of tissue: what it can do comes from them. Tissue that catches light, takes from the soil, digests, pulls a joint or protects can all evolve. " +
            "Each layer is a tissue with real properties: density, strength, elasticity, hardness, how much light or food it takes in, how fast it is built and how long it lasts.\n\n" +
            "<b>Every property has a price</b>\n" +
            "Each tissue property uses one nutrient (water, protein, nitrogen, phosphorus, potassium, calcium, iron, sodium or sulfur) and costs upkeep that grows with the square of the property. " +
            "Strong tissue holds a tall body up but costs calcium; a thick gut digests more but is heavy to carry. So no layer is free, and evolution has to trade one thing against another.\n\n" +
            "<b>Bodies</b>\n" +
            "Sections joined by joints, with features on them (eyes, nose, heart, mouth, weapons). Soil-taking tissue in the ground roots a body where it was born.",

            "<b>Trials: real physics, run once per body</b>\n" +
            "When a new body appears, it is tested in a small physics world of its own, out of sight:\n" +
            "• <b>Gait race</b>: ten ways of moving, ten seconds each, with real joints and muscles. The best walk becomes its walking animation and sets its speed in the world.\n" +
            "• <b>Attack trial</b>: every striking point it has is swung ten ways; the hardest blow per second becomes its attack (bludgeoning from a large point, piercing from a small one).\n" +
            "• <b>Looking trial</b>: how high it can lift its eyes, which sets how far it can see.\n\n" +
            "The results are cached, so the world itself never needs physics: bodies replay their recorded clips. " +
            "Use the Designer to build a body and run its trials yourself, then drop it into the world.",

            "<b>How evolution works here</b>\n" +
            "• <b>Genes</b>: every body is a list of named genes (sizes, layer thicknesses, tissue properties, brain weights, colour).\n" +
            "• <b>Breeding</b>: a body makes offspring, copies of itself (no mates, no sexes), when it has stored enough.\n" +
            "• <b>Mutation</b>: one baby in ten has one or two genes nudged. A new body runs its trials before its walk and attacks are its own.\n" +
            "• <b>Selection</b>: nothing chooses the winners. Bodies that gather more than they spend live longer and leave more young.\n" +
            "• <b>Species</b>: when a group drifts about three mutations away from its type, it becomes a new species. The Species tree shows who came from whom.\n\n" +
            "Watch the Traits graph: when body mass, speed or sight drift steadily one way, that is selection at work.",

            "<b>Food</b>\n" +
            "A body with a mouth and gut eats any body it can reach (alive or dead) and drinks water; what they get depends on their mouth and gut. Each food gives energy and some of the ten nutrients. " +
            "A body that runs out of a nutrient starves even with plenty of energy. Bodies that catch light and take from the soil get their food that way instead.\n\n" +
            "<b>Senses and the brain</b>\n" +
            "Each body has a small evolving neural network. For every target it notices (a body, a carcass, water, a spot nearby) it scores nine activities: approach, avoid, eat, attack, reproduce, rest, warm up, cool down, and go dormant (using a tenth of the energy until something happens). The best pair wins. " +
            "It sees, hears and smells others, within ranges its body allows. Camouflage hides it, best when its skin matches the ground.\n\n" +
            "<b>Fights</b>\n" +
            "A body that attacks another and reaches it fights it: blows land on body parts and are resisted layer by layer. Hard points of tissue hurt the attacker, and poisonous skin sickens whoever eats it. " +
            "The winner eats the carcass; carcasses that nobody eats rot back into the soil.",

            "<b>Climate and soil</b>\n" +
            "Each cell of the world has a rock and soil type with its own nutrients, a temperature, rainfall and slope. Seasons change the light and temperature; " +
            "winters can bring snow and freeze the ponds. Dead things return their nutrients to the soil.\n\n" +
            "<b>Biomes</b>\n" +
            "The setup screen offers different biomes (deserts, frozen highlands, volcanic islands…) and climate sliders. Harsh worlds are hard for life: that is the point.",

            "<b>Keys</b>\n" +
            "• Space: pause.  1-5: Watch, 1×, 10×, 100×, 1000×.  F: Max (fast-forward, nothing drawn).\n" +
            "• Click: inspect a body.  Esc: clear the selection / cancel a click tool.  C: follow the selection.\n" +
            "• F5: quick save.  F9: quick load.  H: this help.  Ctrl +/-: interface size.\n\n" +
            "<b>Camera</b>\n" +
            "Left or right drag turns the camera, middle drag moves it, scroll zooms. W A S D (or the arrows) glide over the land, Shift faster, Q/E lower and raise. V flies anywhere, caves too (scroll sets the speed). G hides the ground.\n\n" +
            "<b>Seed strings</b>\n" +
            "Copy a body as a line of text (EVO-B2:…) from its inspector or the Designer, share it, and import it in any world.",
        };

        void HelpGUI()
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < HelpTitles.Length; i++)
                if (GUILayout.Button(HelpTitles[i], i == _helpPage ? _buttonOn : _button)) { _helpPage = i; _helpScroll = Vector2.zero; }
            GUILayout.EndHorizontal();
            GUILayout.Space(6);
            GUILayout.Label(HelpPages[_helpPage], new GUIStyle(_small) { richText = true, wordWrap = true, fontSize = _small.fontSize + 1 });
        }

        public static int HelpPageCount => HelpPages.Length;

        // ---------------- The first-world tutorial ----------------

        int _tutorialStep;
        Rect _tutorial;

        /// <summary>The tutorial's cards: the text, and when the step counts as done (or Next is pressed).</summary>
        static readonly string[] TutorialCards =
        {
            "Welcome! This world's bodies evolve on their own. Press <b>Space</b> to pause and again to go on.",
            "Click a <b>body</b> to inspect it. Its Body tab shows its layers; Family shows where it came from.",
            "Speed up time with <b>3</b> (10×) or <b>4</b> (100×). Moving bodies arrive after a few years; every new body runs its own physics trials first.",
            "Click a <b>moving body</b> when one comes, then look at its <b>Trials</b> tab: what it can do.",
            "Open <b>Graphs</b> to watch populations and average traits change over the years.",
            "Try the <b>Designer</b>: build a body, run its trials and drop it into the world. Press <b>H</b> any time for help. Have fun!",
        };

        public static int TutorialLength => TutorialCards.Length;

        bool TutorialStepDone(int step)
        {
            switch (step)
            {
                case 0: return _tutorialPaused;
                case 1: return _run.SelectedCreature != null;
                case 2: return !_run.paused && (_run.fastForward || _run.SpeedMultiplier >= 10f);
                case 3: return _run.SelectedCreature != null;
                case 4: return panel == Panel.Graphs;
                case 5: return panel == Panel.Designer;
            }
            return false;
        }

        bool _tutorialPaused;

        void TutorialCard()
        {
            var p = _run.prefs;
            if (p == null || p.tutorialDone || _run.Trials != null) return;
            if (_run.paused) _tutorialPaused = true;
            if (_tutorialStep < TutorialCards.Length && TutorialStepDone(_tutorialStep)) { _tutorialStep++; _tutorialPaused = false; }
            if (_tutorialStep >= TutorialCards.Length) { p.tutorialDone = true; p.Save(); return; }
            float w = Mathf.Min(520f, W - 16f), h = 86f;
            float eventsH = _eventsOpen ? Mathf.Clamp(H * 0.25f, 70f, 140f) : 24f;
            var r = UiKit.Fit(new Rect((W - w) * 0.5f, H - eventsH - 16f - h, w, h), W, H);   // just above the events
            _tutorial = r;
            GUILayout.BeginArea(r, _box);
            GUILayout.Label($"<b>Tutorial {_tutorialStep + 1}/{TutorialCards.Length}</b>  " + TutorialCards[_tutorialStep], new GUIStyle(_small) { richText = true, wordWrap = true });
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Next", _button, GUILayout.Width(70))) { _tutorialStep++; _tutorialPaused = false; }
            if (GUILayout.Button("Skip tutorial", _button, GUILayout.Width(100))) { p.tutorialDone = true; p.Save(); }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
    }
}
