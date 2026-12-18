using System.Collections.Generic;
using System.Linq;
using Evolution.Creatures;
using Evolution.Viewing;
using Evolution.World;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Designer 2026-12-16: the two scenes' setup screens and the evolution scene's own controls.
    /// - Evolution scene: the biome to work on (a new one, N:1, from the paradise with water, or a kept one), whether the environment
    ///   evolves, and (optionally) a new species to let in. Size, climate and seed don't apply: the biome is what it is.
    /// - World scene: kept biomes painted over a grid.
    /// </summary>
    public partial class EvolutionHUD
    {
        string _keptPick;              // the kept biome chosen (null: a new one)
        bool _insertSpecies;
        List<(string file, string shown)> _kept;
        Vector2 _keptScroll;
        RegionMap _worldMap;
        string _ownName = "";
        string _ownNote;

        // ---------------- Evolution scene ----------------

        void OwnBiomeSetup()
        {
            float w = Mathf.Min(620f, W - 20f), h = Mathf.Min(H - 20f, 640f);
            var r = new Rect((W - w) * 0.5f, (H - h) * 0.5f, w, h);
            GUILayout.BeginArea(r, _box);
            GUILayout.Label("Evolve a biome", _title);
            if (!string.IsNullOrEmpty(_menuNote)) GUILayout.Label("<color=#ffd060>" + _menuNote + "</color>", _small);
            _menuScroll = GUILayout.BeginScrollView(_menuScroll);
            _kept ??= EvolutionSimulation.KeptBiomes();
            GUILayout.Label("<b>Biome</b>", _label);
            if (GUILayout.Button($"A new biome ({TiledWorld.NextLineage()}:1): the paradise with water, and the first life", _keptPick == null ? _buttonOn : _button)) _keptPick = null;
            GUILayout.Label("Or one kept before (each version as its ground changed, and those you saved under a name):", _small);
            _keptScroll = GUILayout.BeginScrollView(_keptScroll, GUILayout.Height(Mathf.Min(220f, 30f + 26f * _kept.Count)));
            if (_kept.Count == 0) GUILayout.Label("None kept yet.", _small);
            foreach (var (file, shown) in _kept)
                if (GUILayout.Button(shown, _keptPick == file ? _buttonOn : _button)) _keptPick = file;
            GUILayout.EndScrollView();
            GUILayout.Space(6);
            _run.environmentEvolves = ToggleRow("The environment evolves with the creatures (a change to the ground or climate is kept only if diversity rose: a new version)", _run.environmentEvolves);
            GUILayout.Space(6);
            GUILayout.Label("<b>Species</b>", _label);
            if (_keptPick == null)
            {
                GUILayout.Label("The first life: rooted founders, and moving founders that arrive once they have spread.", _small);
                _run.creaturesEnabled = ToggleRow("Moving founders", _run.creaturesEnabled);
                if (_run.creaturesEnabled) FounderPicker();
            }
            else
            {
                GUILayout.Label("The species already living on the biome.", _small);
                _insertSpecies = ToggleRow("Let in a new species too", _insertSpecies);
                if (_insertSpecies) { _run.settings.initialCreatures = IntRow("How many", _run.settings.initialCreatures, 1, 50); FounderPicker(); }
            }
            _run.settings.creatureMutationChance = SliderRow("Offspring mutation", _run.settings.creatureMutationChance, 0f, 1f, $"{_run.settings.creatureMutationChance * 100f:0}%");
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Back", _button, GUILayout.Width(80))) _menu = MenuScreen.Main;
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Start", new GUIStyle(_buttonOn) { fontSize = 14, fixedHeight = 30 }, GUILayout.Width(160))) StartOwnBiome();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        /// <summary>The moving founder's body: built-in, from a seed string, a saved body, or the designed one.</summary>
        void FounderPicker()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Built-in", _founderChoice == 0 ? _buttonOn : _button)) { _founderChoice = 0; _run.customFounder = null; }
            if (GUILayout.Button("From a seed string", _founderChoice == 1 ? _buttonOn : _button)) _founderChoice = 1;
            if (_run.customFounder != null && _founderChoice != 1 && GUILayout.Button("Designed", _founderChoice == 2 ? _buttonOn : _button)) _founderChoice = 2;
            if (GUILayout.Button("Saved body", _founderChoice == 3 ? _buttonOn : _button)) _founderChoice = 3;
            GUILayout.EndHorizontal();
            if (_founderChoice == 1)
            {
                GUILayout.BeginHorizontal();
                _founderSeed = GUILayout.TextField(_founderSeed ?? "", GUILayout.MinWidth(160));
                if (GUILayout.Button("Paste", _button, GUILayout.Width(50))) { _founderSeed = GUIUtility.systemCopyBuffer ?? ""; GUI.FocusControl(null); }
                GUILayout.EndHorizontal();
                GUILayout.Label("Paste a creature's seed string, copied from an inspector or the designer.", _small);
            }
            else if (_founderChoice == 3) SavedBodyList(ref _founderBody);
            else if (_founderChoice == 2 && _run.customFounder != null)
                GUILayout.Label($"The creature from the designer: {_run.customFounder.body.mass:0.#} kg, {_run.customFounder.graph.sections.Count} sections.", _small);
        }

        /// <summary>The founder chosen (null: the built-in one); false with a note if it can't be made.</summary>
        bool ChosenFounder(out CreatureForm form)
        {
            form = null;
            if (_founderChoice == 1)
            {
                if (!SeedString.TryImport(_founderSeed, out form, out string err)) { _menuNote = err; return false; }
            }
            else if (_founderChoice == 3)
            {
                var session = string.IsNullOrEmpty(_founderBody) ? null : BodyEditing.BodyEditSession.Load(_founderBody);
                if (session == null) { _menuNote = "Choose a saved body first."; return false; }
                try { form = CreatureForm.FromGraph(session.body); form.name = _founderBody; }
                catch (System.Exception e) { _menuNote = $"{_founderBody} can't live yet: {e.Message}"; return false; }
            }
            else if (_founderChoice == 2) form = _run.customFounder;
            return true;
        }

        void StartOwnBiome()
        {
            GUI.FocusControl(null);
            if (_keptPick == null)
            {
                if (_run.creaturesEnabled) { if (!ChosenFounder(out var f)) return; _run.customFounder = f; }
                _menu = MenuScreen.Main;
                _run.StartNewOwnBiome();
            }
            else
            {
                CreatureForm insert = null;
                if (_insertSpecies)
                {
                    if (!ChosenFounder(out insert)) return;
                    insert ??= CreatureForm.FromGraph(Body.Founders.GameMover(_run.settings));
                }
                _menu = MenuScreen.Main;
                _run.StartKeptBiome(_keptPick, insert);
            }
            _kept = null;
        }

        /// <summary>In the running evolution scene: the biome's version, the environment toggle, and saving it under a name.</summary>
        void OwnBiomeControls()
        {
            if (EvolutionSimulation.InWorldScene || _run.Tiles == null) return;
            var lv = _run.OwnLevel;
            if (lv == null) return;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<b>Biome {lv.Version}</b>" + (string.IsNullOrEmpty(lv.ownName) ? "" : $" ({lv.ownName})"), _label, GUILayout.Width(150));
            bool on = GUILayout.Toggle(_run.environmentEvolves, " Environment evolves", GUILayout.Width(170));
            if (on != _run.environmentEvolves) _run.SetEnvironmentEvolves(on);
            _ownName = GUILayout.TextField(_ownName ?? "", GUILayout.Width(120));
            if (GUILayout.Button("Save biome as", _button)) { _ownNote = _run.SaveOwnBiomeAs(_ownName); GUI.FocusControl(null); _kept = null; }
            GUILayout.EndHorizontal();
            if (lv.shifts.Count > 0) GUILayout.Label("Its changes: " + string.Join(", ", lv.shifts.Skip(Mathf.Max(0, lv.shifts.Count - 4))), _small);
            if (!string.IsNullOrEmpty(_ownNote)) GUILayout.Label(_ownNote, _small);
        }

        // ---------------- World scene ----------------

        void WorldSetup()
        {
            float w = Mathf.Min(700f, W - 20f), h = Mathf.Min(H - 20f, 680f);
            var r = new Rect((W - w) * 0.5f, (H - h) * 0.5f, w, h);
            GUILayout.BeginArea(r, _box);
            GUILayout.Label("Paint a world from kept biomes", _title);
            if (!string.IsNullOrEmpty(_menuNote)) GUILayout.Label("<color=#ffd060>" + _menuNote + "</color>", _small);
            _menuScroll = GUILayout.BeginScrollView(_menuScroll);
            _kept ??= EvolutionSimulation.KeptBiomes();
            if (_kept.Count == 0)
            {
                GUILayout.Label("No biomes kept yet: evolve one in the evolution scene first (each version is kept as its ground changes).", _label);
                GUILayout.EndScrollView();
                if (GUILayout.Button("Back", _button, GUILayout.Width(80))) _menu = MenuScreen.Main;
                GUILayout.EndArea();
                return;
            }
            if (_worldMap == null || !_worldMap.Valid || _kept.All(k => _worldMap.biomes.All(b => b != k.file)))
            {
                _worldMap = new RegionMap(4, _kept[0].file);
                _brush = _kept[0].file;
            }
            CurrentWorldPicker();
            GUILayout.Label("<b>Brush</b>: choose a kept biome, then click or drag over the map.", _label);
            GUILayout.BeginHorizontal();
            int col = 0;
            var old = GUI.color;
            foreach (var (file, shown) in _kept)
            {
                if (col > 0 && col % 4 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                GUI.color = Color.Lerp(Color.white, KeptColor(file), 0.6f);
                if (GUILayout.Button(shown, _brush == file ? _buttonOn : _button, GUILayout.Width(150))) _brush = file;
                GUI.color = old;
                col++;
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Grid", _small, GUILayout.Width(60));
            foreach (int n in new[] { 2, 4, 8 })
                if (GUILayout.Button($"{n} × {n}", _worldMap.size == n ? _buttonOn : _button, GUILayout.Width(60))) _worldMap = Resized(_worldMap, n);
            if (GUILayout.Button("Fill with the brush", _button)) for (int i = 0; i < _worldMap.cells.Length; i++) _worldMap.Paint(i % _worldMap.size, i / _worldMap.size, _brush);
            GUILayout.EndHorizontal();
            PaintGrid(_worldMap, 300f);
            _worldMap.blend = IntRow("Border width", _worldMap.blend, 1, 16, $"{_worldMap.blend} cells");
            _run.environmentEvolves = ToggleRow("The environment keeps evolving here: each biome keeps a change only if its species grew more unlike every other biome's (a kept change is a new version of it; no save is written over)", _run.environmentEvolves);
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Back", _button, GUILayout.Width(80))) _menu = MenuScreen.Main;
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Start", new GUIStyle(_buttonOn) { fontSize = 14, fixedHeight = 30 }, GUILayout.Width(160)))
            {
                GUI.FocusControl(null);
                _menu = MenuScreen.Main;
                _menuNote = _run.StartWorldFromKept(_worldMap);
                if (_menuNote != null) { _menu = MenuScreen.Setup; _run.BackToMenu(); }
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        // ---- Designer 2026-12-18: the current world, a set of favourite biomes run against each other ----

        const string CurrentWorldKey = "CurrentWorld";
        HashSet<string> _current;

        /// <summary>The kept biomes chosen as the current world (remembered between runs).</summary>
        HashSet<string> CurrentWorld => _current ??= new HashSet<string>((PlayerPrefs.GetString(CurrentWorldKey, "")).Split('\n').Where(s => s.Length > 0));

        void SaveCurrentWorld() { PlayerPrefs.SetString(CurrentWorldKey, string.Join("\n", _current)); PlayerPrefs.Save(); }

        void CurrentWorldPicker()
        {
            GUILayout.Label("<b>Current world</b>: tick your favourite biomes, then lay them out side by side. As the world runs, each keeps a change to its ground or climate only if its species grew more unlike every other biome's, so your favourites grow apart.", _label);
            var cur = CurrentWorld;
            cur.RemoveWhere(f => _kept.All(k => k.file != f));   // (a save no longer kept drops out)
            GUILayout.BeginHorizontal();
            int col = 0;
            foreach (var (file, shown) in _kept)
            {
                if (col > 0 && col % 3 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                bool on = GUILayout.Toggle(cur.Contains(file), " " + shown, GUILayout.Width(200));
                if (on != cur.Contains(file)) { if (on) cur.Add(file); else cur.Remove(file); SaveCurrentWorld(); }
                col++;
            }
            GUILayout.EndHorizontal();
            GUI.enabled = cur.Count > 0;
            if (GUILayout.Button($"Lay out the current world ({cur.Count} biome{(cur.Count == 1 ? "" : "s")})", _button, GUILayout.Width(260))) _worldMap = LaidOut(_kept.Where(k => cur.Contains(k.file)).Select(k => k.file).ToList(), _worldMap?.blend ?? 4);
            GUI.enabled = true;
            GUILayout.Space(6f);
        }

        /// <summary>The chosen biomes side by side on the smallest grid that gives each a square at least, each in one run of squares.</summary>
        public static RegionMap LaidOut(List<string> files, int blend)
        {
            int n = 2;
            while (n * n < files.Count && n < 8) n *= 2;
            var m = new RegionMap(n, files[0]) { blend = blend };
            int cells = n * n;
            for (int i = 0; i < cells; i++) m.Paint(i % n, i / n, files[Mathf.Min(files.Count - 1, i * files.Count / cells)]);
            return m;
        }

        static RegionMap Resized(RegionMap m, int n)
        {
            var r = new RegionMap(n, m.BiomeAt(0, 0)) { blend = m.blend };
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) r.Paint(x, z, m.BiomeAt(x * m.size / n, z * m.size / n));
            return r;
        }

        Color KeptColor(string file)
        {
            int i = _kept != null ? _kept.FindIndex(k => k.file == file) : -1;
            return RegionColors[(i < 0 ? (file ?? "").Length : i) % RegionColors.Length];
        }

        void PaintGrid(RegionMap m, float side)
        {
            var rect = GUILayoutUtility.GetRect(side, side, GUILayout.Width(side), GUILayout.Height(side));
            float sq = side / m.size;
            var old = GUI.color;
            for (int z = 0; z < m.size; z++)
            for (int x = 0; x < m.size; x++)
            {
                var cell = new Rect(rect.x + x * sq, rect.y + (m.size - 1 - z) * sq, sq - 1f, sq - 1f);
                string b = m.BiomeAt(x, z);
                GUI.color = KeptColor(b);
                GUI.DrawTexture(cell, Texture2D.whiteTexture);
                GUI.color = Color.black;
                if (sq >= 40f) GUI.Label(new Rect(cell.x + 3f, cell.y + 2f, cell.width, 18f), TiledWorld.ShownName(b), _small);
            }
            GUI.color = old;
            var e = Event.current;
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && rect.Contains(e.mousePosition))
            {
                int x = Mathf.Clamp((int)((e.mousePosition.x - rect.x) / sq), 0, m.size - 1);
                int z = m.size - 1 - Mathf.Clamp((int)((e.mousePosition.y - rect.y) / sq), 0, m.size - 1);
                m.Paint(x, z, _brush);
                e.Use();
            }
        }
    }
}
