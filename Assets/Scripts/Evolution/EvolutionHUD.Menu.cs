using System.Collections.Generic;
using Evolution.Viewing;
using Evolution.Creatures;
using Evolution.World;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>The main menu (roadmap step 109): new world, load, quit; and the world setup screen (step 110).</summary>
    public partial class EvolutionHUD
    {
        enum MenuScreen { Main, Setup, Load, Settings, Help }
        MenuScreen _menu;
        string _seedField = "";
        string _founderSeed = "";
        string _menuNote;
        Vector2 _menuScroll, _loadScroll;
        Vector2 _mainScroll;
        List<string> _biomes;
        string[] _saves;
        int _founderChoice;   // 0 = default founder, 1 = from seed string, 2 = designed (customFounder)
        string _founderBody;
        int _aheadPick = 100;

        void MenuGUI()
        {
            // A dark backdrop over the (empty) scene.
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture);
            GUI.color = old;
            if (_menu == MenuScreen.Main) MainMenu();
            else if (_menu == MenuScreen.Setup) SetupScreen();
            else if (_menu == MenuScreen.Load) LoadScreen();
            else MenuPage(_menu == MenuScreen.Settings);
        }

        void MainMenu()
        {
            float w = 340f, h = 410f;
            var r = UiKit.Fit(new Rect((W - w) * 0.5f, (H - h) * 0.42f, w, h), W, H);
            GUILayout.BeginArea(r, _box);
            _mainScroll = GUILayout.BeginScrollView(_mainScroll);
            var big = new GUIStyle(_title) { fontSize = 24, alignment = TextAnchor.MiddleCenter };
            GUILayout.Label("Complex Evolution", big);
            GUILayout.Label("Trees and creatures built from layered tissues evolve on a generated world.", new GUIStyle(_small) { alignment = TextAnchor.MiddleCenter });
            GUILayout.Space(14);
            var button = new GUIStyle(_button) { fontSize = 14, fixedHeight = 34 };
            if (GUILayout.Button("New world", button)) { _menu = MenuScreen.Setup; _menuNote = null; }
            if (GUILayout.Button("Load world", button)) { _menu = MenuScreen.Load; _saves = PopulationFile.List(); _menuNote = null; }
            if (System.IO.File.Exists(PopulationFile.PathFor("autosave")) && GUILayout.Button("Continue (autosave)", button)) _run.RequestLoad("autosave");
            if (GUILayout.Button("Settings", button)) _menu = MenuScreen.Settings;
            if (GUILayout.Button("How to play", button)) _menu = MenuScreen.Help;
            if (GUILayout.Button("Quit", button)) _run.QuitGame();
            GUILayout.EndScrollView();
            ScaleButtons();
            GUILayout.EndArea();
        }

        void SetupScreen()
        {
            var s = _run.settings;
            float w = Mathf.Min(760f, W - 20f), h = Mathf.Min(H - 20f, 720f);
            var r = new Rect((W - w) * 0.5f, (H - h) * 0.5f, w, h);
            GUILayout.BeginArea(r, _box);
            GUILayout.Label("New world", _title);
            if (!string.IsNullOrEmpty(_menuNote)) GUILayout.Label("<color=#ffd060>" + _menuNote + "</color>", _small);
            _menuScroll = GUILayout.BeginScrollView(_menuScroll);
            bool oneColumn = w < 620f;   // narrow (or a big interface size): one column
            float colW = oneColumn ? w - 30f : w * 0.5f - 16f;
            if (oneColumn) GUILayout.BeginVertical(); else GUILayout.BeginHorizontal();

            // ---- Left column: the world ----
            GUILayout.BeginVertical(GUILayout.Width(colW));
            GUILayout.Label("<b>World</b>", _label);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Seed", _small, GUILayout.Width(110));
            if (_seedField == "" && _run.seed != 0) _seedField = _run.seed.ToString();
            _seedField = GUILayout.TextField(_seedField, GUILayout.Width(110));
            if (GUILayout.Button("Random", _button, GUILayout.Width(64))) { _seedField = ""; _run.seed = 0; GUI.FocusControl(null); }
            GUILayout.EndHorizontal();
            GUILayout.Label(string.IsNullOrEmpty(_seedField) ? "Empty = a different world every time." : "The same seed and settings always make the same world.", _small);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Size", _small, GUILayout.Width(110));
            foreach (int cells in new[] { 64, 128, 256, 512 })
                if (GUILayout.Button($"{cells} m", s.worldCells == cells ? _buttonOn : _button)) SetWorldSize(s, cells);
            GUILayout.EndHorizontal();
            GUILayout.Label($"Room for {s.maxTrees} trees and {s.maxCreatures} creatures. Big worlds are slower: use Max speed to let them grow.", _small);
            s.useGeneratedWorld = ToggleRow("Generated land", s.useGeneratedWorld);
            if (s.useGeneratedWorld)
            {
                _biomes ??= BiomeLibrary.List();
                GUILayout.Label("Biome", _small);
                GUILayout.BeginHorizontal();
                int col = 0;
                if (GUILayout.Button("Temperate (default)", BiomeOn(s, "") ? _buttonOn : _button)) PickBiome(s, "");
                col++;
                foreach (var b in _biomes)
                {
                    if (col % 3 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                    if (GUILayout.Button(b, BiomeOn(s, b) ? _buttonOn : _button)) PickBiome(s, b);
                    col++;
                }
                GUILayout.EndHorizontal();
                RegionPainter(s);
            }
            GUILayout.Space(6);
            GUILayout.Label("<b>Climate</b>", _label);
            s.latitude = SliderRow("Latitude", s.latitude, 0f, 75f, $"{s.latitude:0}° (seasons)");
            s.seasonTemperatureSwing = SliderRow("Season swing", s.seasonTemperatureSwing, 0f, 30f, $"±{s.seasonTemperatureSwing:0} C");
            s.temperatureOffset = SliderRow("Warmer / colder", s.temperatureOffset, -25f, 25f, $"{s.temperatureOffset:+0;-0;0} C");
            s.rainfallFactor = SliderRow("Rain", s.rainfallFactor, 0.1f, 3f, $"×{s.rainfallFactor:0.00}");
            s.sunlightFactor = SliderRow("Sunlight", s.sunlightFactor, 0.3f, 2f, $"×{s.sunlightFactor:0.00}");
            if (GUILayout.Button("Climate back to normal", _button))
            { s.latitude = 40f; s.seasonTemperatureSwing = 9f; s.temperatureOffset = 0f; s.rainfallFactor = 1f; s.sunlightFactor = 1f; }
            GUILayout.EndVertical();

            // ---- Right column: life ----
            GUILayout.BeginVertical(GUILayout.Width(colW));
            GUILayout.Label("<b>Starting trees</b>", _label);
            s.founderLines = IntRow("Tree lines", s.founderLines, 1, 12);
            s.treesPerFounder = IntRow("Trees per line", s.treesPerFounder, 1, 20);
            s.founderMutations = IntRow("How different", s.founderMutations, 0, 12, $"{s.founderMutations} mutations");
            s.mutationChance = SliderRow("Offspring mutation", s.mutationChance, 0f, 1f, $"{s.mutationChance * 100f:0}%");
            GUILayout.Space(6);
            GUILayout.Label("<b>Starting species (creatures)</b>", _label);
            _run.creaturesEnabled = ToggleRow("Creatures", _run.creaturesEnabled);
            if (_run.creaturesEnabled)
            {
                s.creatureArrivalYear = SliderRow("Arrive in year", s.creatureArrivalYear, 0f, 100f, $"{s.creatureArrivalYear:0}");
                s.initialCreatures = IntRow("How many", s.initialCreatures, 1, 50);
                s.creatureMutationChance = SliderRow("Baby mutation", s.creatureMutationChance, 0f, 1f, $"{s.creatureMutationChance * 100f:0}%");
                s.exactBodies = ToggleRow("Exact bodies", s.exactBodies);
                GUILayout.Label(s.exactBodies ? "Creatures live on their whole designed body: every section counts, and bodies mutate section by section." : "Creatures live on a simpler stand-in for their body (faster).", _small);
                GUILayout.Label("Starting creature", _small);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Default worm", _founderChoice == 0 ? _buttonOn : _button)) { _founderChoice = 0; _run.customFounder = null; }
                if (GUILayout.Button("From a seed string", _founderChoice == 1 ? _buttonOn : _button)) _founderChoice = 1;
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                if (_run.customFounder != null && _founderChoice != 1 && GUILayout.Button("Designed", _founderChoice == 2 ? _buttonOn : _button)) _founderChoice = 2;
                if (GUILayout.Button("Saved body", _founderChoice == 3 ? _buttonOn : _button)) _founderChoice = 3;
                GUILayout.EndHorizontal();
                if (_founderChoice == 1)
                {
                    GUILayout.BeginHorizontal();
                    _founderSeed = GUILayout.TextField(_founderSeed ?? "", GUILayout.MinWidth(160));
                    if (GUILayout.Button("Paste", _button, GUILayout.Width(50))) { _founderSeed = GUIUtility.systemCopyBuffer ?? ""; GUI.FocusControl(null); }
                    GUILayout.EndHorizontal();
                    GUILayout.Label("Paste a creature's seed string (EVO-C1:…), copied from an inspector or the designer.", _small);
                }
                else if (_founderChoice == 3)
                {
                    SavedBodyList(ref _founderBody);
                    GUILayout.Label("A body saved in the Body Editor: every creature lives on exactly that body.", _small);
                }
                else if (_founderChoice == 2 && _run.customFounder != null)
                    GUILayout.Label($"The creature from the designer: {_run.customFounder.body.mass:0.#} kg, {_run.customFounder.Joints} joints, {_run.customFounder.body.limbParts.Length} limb parts.", _small);
            }
            GUILayout.EndVertical();
            if (oneColumn) GUILayout.EndVertical(); else GUILayout.EndHorizontal();
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Back", _button, GUILayout.Width(80))) _menu = MenuScreen.Main;
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Start", new GUIStyle(_buttonOn) { fontSize = 14, fixedHeight = 30 }, GUILayout.Width(160))) StartFromSetup();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        static void SetWorldSize(SimSettings s, int cells)
        {
            s.worldCells = cells;
            // Room grows with the area (about 700 trees and 120 creatures on the default 64 m world).
            float area = cells * cells / (64f * 64f);
            s.maxTrees = Mathf.RoundToInt(700f * area);
            s.maxCreatures = Mathf.Clamp(Mathf.RoundToInt(120f * area), 120, 20000);
            s.creatureArrivalMinTrees = Mathf.RoundToInt(150f * Mathf.Min(area, 4f));
        }

        void StartFromSetup()
        {
            GUI.FocusControl(null);
            var text = (_seedField ?? "").Trim();
            if (text == "") _run.seed = 0;
            else if (int.TryParse(text, out int n)) _run.seed = n;
            else _run.seed = text.GetHashCode() & 0x7fffffff;   // a word works as a seed too
            if (_run.creaturesEnabled && _founderChoice == 1)
            {
                if (!SeedString.TryImport(_founderSeed, out CreatureForm f, out string err)) { _menuNote = err; return; }
                _run.customFounder = f;
            }
            else if (_run.creaturesEnabled && _founderChoice == 3)
            {
                var session = string.IsNullOrEmpty(_founderBody) ? null : BodyEditing.BodyEditSession.Load(_founderBody);
                if (session == null) { _menuNote = "Choose a saved body first."; return; }
                try { var f = CreatureForm.FromGraph(session.body); f.name = _founderBody; _run.customFounder = f; }
                catch (System.Exception e) { _menuNote = $"{_founderBody} can't live yet: {e.Message}"; return; }
            }
            else if (_founderChoice == 0) _run.customFounder = null;
            _menu = MenuScreen.Main;
            _run.StartNewWorld();
        }

        void LoadScreen()
        {
            float w = Mathf.Min(620f, W - 20f), h = Mathf.Min(H - 20f, 560f);
            var r = new Rect((W - w) * 0.5f, (H - h) * 0.5f, w, h);
            GUILayout.BeginArea(r, _box);
            GUILayout.Label("Load world", _title);
            GUILayout.Label($"Saved worlds are in {PopulationFile.Folder}.", _small);
            if (!string.IsNullOrEmpty(_menuNote)) GUILayout.Label("<color=#ffd060>" + _menuNote + "</color>", _small);
            _saves ??= PopulationFile.List();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Simulate a saved game ahead (the +years button: nothing drawn, saved back when done):", _small);
            foreach (int y in AheadYears) if (GUILayout.Button(y + " y", _aheadPick == y ? _buttonOn : _button, GUILayout.Width(48))) _aheadPick = y;
            GUILayout.EndHorizontal();
            _loadScroll = GUILayout.BeginScrollView(_loadScroll);
            if (_saves.Length == 0) GUILayout.Label("No saved worlds yet. In a running world, type a name and press Save (or F5).", _small);
            foreach (var name in _saves)
            {
                var info = PopulationFile.Info(name);
                GUILayout.BeginHorizontal(_box);
                GUILayout.BeginVertical();
                GUILayout.Label($"<b>{name}</b>", _label);
                GUILayout.Label(info == null ? "(saved before world descriptions were kept)"
                    : $"Year {info.year:0.0}: {info.trees} trees, {info.creatures} creatures, {info.species} species. {info.worldCells} m world" +
                      (string.IsNullOrEmpty(info.biome) ? "" : $" ({info.biome})") + $", seed {info.seed}. Saved {info.savedAt}.", _small);
                GUILayout.EndVertical();
                if (GUILayout.Button("Load", _button, GUILayout.Width(60), GUILayout.Height(30))) { _run.RequestLoad(name); _run.saveName = name; _menu = MenuScreen.Main; }
                if (GUILayout.Button(new GUIContent($"+{_aheadPick} y", "Load it, simulate it this many years ahead (nothing drawn), then save it back"), _button, GUILayout.Width(64), GUILayout.Height(30))) { _run.RequestLoadAndSimulate(name, _aheadPick); _run.saveName = name; _menu = MenuScreen.Main; }
                if (GUILayout.Button("Delete", _button, GUILayout.Width(60), GUILayout.Height(30)))
                {
                    if (_confirmDelete == name) { PopulationFile.Delete(name); _saves = PopulationFile.List(); _confirmDelete = null; _menuNote = $"Deleted {name}."; }
                    else { _confirmDelete = name; _menuNote = $"Press Delete again to delete {name} for good."; }
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button("Back", _button, GUILayout.Width(80))) { _menu = MenuScreen.Main; _confirmDelete = null; }
            GUILayout.EndArea();
        }

        string _confirmDelete;
    }
}
