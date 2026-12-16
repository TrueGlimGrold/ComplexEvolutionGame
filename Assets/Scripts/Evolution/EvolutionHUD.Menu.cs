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
        string _founderSeed = "";
        string _menuNote;
        Vector2 _menuScroll, _loadScroll;
        Vector2 _mainScroll;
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
            else if (_menu == MenuScreen.Setup) { if (EvolutionSimulation.InWorldScene) WorldSetup(); else OwnBiomeSetup(); }   // (designer 2026-12-16: each scene its own)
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
            bool worldScene = EvolutionSimulation.InWorldScene;
            GUILayout.Label(worldScene ? "Complex Evolution: World" : "Complex Evolution", big);
            GUILayout.Label(worldScene ? "Paint the biomes you evolved side by side and watch them meet." : "Evolve creatures and their biome together, on every scale.", new GUIStyle(_small) { alignment = TextAnchor.MiddleCenter });
            GUILayout.Space(14);
            var button = new GUIStyle(_button) { fontSize = 14, fixedHeight = 34 };
            if (GUILayout.Button(worldScene ? "New world" : "Evolve a biome", button)) { _menu = MenuScreen.Setup; _menuNote = null; _kept = null; }
            if (GUILayout.Button("Load world", button)) { _menu = MenuScreen.Load; _saves = PopulationFile.List(); _menuNote = null; }
            if (System.IO.File.Exists(PopulationFile.PathFor("autosave")) && GUILayout.Button("Continue (autosave)", button)) _run.RequestLoad("autosave");
            if (GUILayout.Button(worldScene ? "Open the evolution scene" : "Open the world scene", button)) _run.OpenOtherScene();
            if (GUILayout.Button("Settings", button)) _menu = MenuScreen.Settings;
            if (GUILayout.Button("How to play", button)) _menu = MenuScreen.Help;
            if (GUILayout.Button("Quit", button)) _run.QuitGame();
            GUILayout.EndScrollView();
            ScaleButtons();
            GUILayout.EndArea();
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
