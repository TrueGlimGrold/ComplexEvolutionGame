using System.Collections.Generic;
using Evolution.Viewing;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>Panels in the middle of the screen: graphs (step 114), the designer (step 115), the species tree.</summary>
    public partial class EvolutionHUD
    {
        public enum Panel { None, Graphs, Designer, Phylo, Settings, Help }
        public Panel panel = Panel.None;

        void PanelButton(string label, Panel p)
        {
            if (GUILayout.Button(label, panel == p ? _buttonOn : _button)) panel = panel == p ? Panel.None : p;
        }

        /// <summary>The area for a middle panel: between the open side columns, or over them on a narrow screen; above the events.</summary>
        Rect CenterRect(float wantW, float wantH)
        {
            float leftEdge = (_leftOpen ? 350f : 96f) + 16f, rightEdge = (_rightOpen ? 360f : 96f) + 16f;
            float free = W - leftEdge - rightEdge;
            float w = Mathf.Min(wantW, free >= 380f ? free : W - 16f);
            float x = free >= 380f ? leftEdge + (free - w) * 0.5f : (W - w) * 0.5f;
            float eventsH = _eventsOpen ? Mathf.Clamp(H * 0.25f, 70f, 140f) : 24f;
            float y = free >= 380f ? 8f : 40f;   // over the columns: below their tabs (the columns fold while it is open)
            return new Rect(x, y, w, Mathf.Max(60f, Mathf.Min(wantH, H - y - 16f - eventsH)));
        }

        Vector2 _centerScroll;

        void CenterPanel(EvolutionSim sim)
        {
            if (panel == Panel.None) return;
            if (panel == Panel.Phylo)
            {
                if (sim.creatures != null && sim.creatures.arrived) PhyloPanel(sim);
                else { _center = CenterRect(420f, 60f); GUI.Box(_center, GUIContent.none, _box); GUI.Label(new Rect(_center.x + 10, _center.y + 8, _center.width - 20, 40), "No creatures yet, so no species tree.", _small); }
                return;
            }
            _center = CenterRect(panel == Panel.Graphs ? 640f : 560f, panel == Panel.Graphs ? 470f : 800f);
            GUILayout.BeginArea(_center, _box);
            GUILayout.BeginHorizontal();
            GUILayout.Label(panel == Panel.Graphs ? "Graphs" :  panel == Panel.Settings ? "Settings" : panel == Panel.Help ? "Help" : "Designer", _title);
            if (GUILayout.Button("×", _button, GUILayout.Width(24))) panel = Panel.None;
            GUILayout.EndHorizontal();
            _centerScroll = GUILayout.BeginScrollView(_centerScroll);
            if (panel == Panel.Graphs) GraphsPanel(sim);
            else if (panel == Panel.Designer) DesignerPanel(sim);
            else if (panel == Panel.Settings) SettingsGUI();
            else if (panel == Panel.Help) HelpGUI();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void PendingClickBanner()
        {
            if (_run.PendingClick == null) return;
            var r = UiKit.Fit(new Rect((W - 420f) * 0.5f, H - 190f, 420f, 34f), W, H);
            GUI.Box(r, GUIContent.none, _box);
            GUI.Label(new Rect(r.x + 10, r.y + 8, r.width - 90, 20), $"<b>Click on the ground</b> to {_run.PendingClickLabel}.", _label);
            if (GUI.Button(new Rect(r.xMax - 74, r.y + 6, 66, 22), "Cancel", _button)) _run.CancelClick();
        }

        // ---------------- Graphs (roadmap step 114) ----------------

        enum GraphTab { Species, TreeLines, CreatureTraits, TreeTraits }
        GraphTab _graphTab;
        int _creatureTrait = 0, _treeTrait = 0;
        Texture2D _graph;
        string _graphKey;
        const int GraphW = 600, GraphH = 220;
        readonly List<(string label, Color color, float last)> _legend = new List<(string, Color, float)>();
        float _graphMin, _graphMax;
        int _graphStart, _graphEnd;

        void GraphsPanel(EvolutionSim sim)
        {
            GUILayout.BeginHorizontal();
            foreach (GraphTab t in System.Enum.GetValues(typeof(GraphTab)))
            {
                string name = t switch { GraphTab.Species => "Species", GraphTab.TreeLines => "Tree lines", GraphTab.CreatureTraits => "Creature traits", _ => "Tree traits" };
                if (GUILayout.Button(name, _graphTab == t ? _buttonOn : _button)) _graphTab = t;
            }
            GUILayout.EndHorizontal();

            var h = sim.history;
            if (_graphTab == GraphTab.CreatureTraits || _graphTab == GraphTab.TreeTraits)
            {
                var names = _graphTab == GraphTab.CreatureTraits ? SimHistory.CreatureTraitNames : SimHistory.TreeTraitNames;
                ref int sel = ref (_graphTab == GraphTab.CreatureTraits ? ref _creatureTrait : ref _treeTrait);
                int perRow = 5;
                for (int i = 0; i < names.Length; i += perRow)
                {
                    GUILayout.BeginHorizontal();
                    for (int k = i; k < Mathf.Min(names.Length, i + perRow); k++)
                        if (GUILayout.Button(names[k].name, sel == k ? _buttonOn : _button)) sel = k;
                    GUILayout.EndHorizontal();
                }
            }

            string key = $"{_graphTab}/{_creatureTrait}/{_treeTrait}/{(int)sim.Years}/{h.species.Count}";
            if (_graph == null) _graph = new Texture2D(GraphW, GraphH, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, filterMode = FilterMode.Bilinear };
            if (key != _graphKey) { DrawGraph(sim); _graphKey = key; }

            GUILayout.Space(4);
            string title = _graphTab switch
            {
                GraphTab.Species => "Creatures of each species, at the end of each year",
                GraphTab.TreeLines => "Trees of each line, at the end of each year",
                GraphTab.CreatureTraits => $"Average {SimHistory.CreatureTraitNames[_creatureTrait].name.ToLower()} of the living creatures" + Unit(SimHistory.CreatureTraitNames[_creatureTrait].unit),
                _ => $"Average {SimHistory.TreeTraitNames[_treeTrait].name.ToLower()} of the living trees" + Unit(SimHistory.TreeTraitNames[_treeTrait].unit),
            };
            GUILayout.Label($"<b>{title}</b>", _small);
            Rect r = GUILayoutUtility.GetRect(GraphW, GraphH, GUILayout.ExpandWidth(true));
            GUI.DrawTexture(r, _graph, ScaleMode.StretchToFill);
            if (_legend.Count == 0)
            {
                GUI.Label(new Rect(r.x + 10, r.y + 10, r.width - 20, 40), "Nothing recorded yet: the graphs fill in at the end of every simulated year" +
                          (_graphTab == GraphTab.Species || _graphTab == GraphTab.CreatureTraits ? " once the creatures have arrived." : "."), _small);
                return;
            }
            GUI.Label(new Rect(r.x + 4, r.y + 2, 120, 16), Num(_graphMax), _small);
            GUI.Label(new Rect(r.x + 4, r.yMax - 16, 120, 16), Num(_graphMin), _small);
            GUI.Label(new Rect(r.x + 4, r.yMax + 1, 120, 16), $"year {_graphStart}", _small);
            GUI.Label(new Rect(r.xMax - 70, r.yMax + 1, 70, 16), $"year {_graphEnd}", _small);
            GUILayout.Space(18);
            // Legend: biggest first, a few per line.
            var order = new List<int>();
            for (int i = 0; i < _legend.Count; i++) order.Add(i);
            order.Sort((a, b) => _legend[b].last.CompareTo(_legend[a].last));
            for (int i = 0; i < order.Count && i < 24; i += 4)
            {
                GUILayout.BeginHorizontal();
                for (int k = i; k < Mathf.Min(order.Count, i + 4); k++)
                {
                    var (label, color, last) = _legend[order[k]];
                    GUILayout.Label($"<color=#{ColorUtility.ToHtmlStringRGB(color)}>■</color> {label} {Num(last)}", _small, GUILayout.Width(140));
                }
                GUILayout.EndHorizontal();
            }
        }

        static string Unit(string u) => string.IsNullOrEmpty(u) ? "" : $" ({u})";
        static string Num(float v) => Mathf.Abs(v) >= 100f ? v.ToString("0") : Mathf.Abs(v) >= 10f ? v.ToString("0.#") : v.ToString("0.##");

        /// <summary>Draws the chosen graph into the texture: one line per series.</summary>
        void DrawGraph(EvolutionSim sim)
        {
            _legend.Clear();
            var series = new List<(int start, IList<float> values, Color color, string label)>();
            var h = sim.history;
            switch (_graphTab)
            {
                case GraphTab.Species:
                    foreach (var s in h.species)
                    {
                        var v = new List<float>(s.counts.Count);
                        foreach (int c in s.counts) v.Add(c);
                        series.Add((s.start, v, s.color, s.name));
                    }
                    break;
                case GraphTab.TreeLines:
                    foreach (var l in sim.lines)
                    {
                        var v = new List<float>(l.popHistory.Count);
                        foreach (int c in l.popHistory) v.Add(c);
                        int years = Mathf.FloorToInt(sim.Years);
                        series.Add((years - v.Count + 1, v, l.color, "line " + l.name));
                    }
                    break;
                case GraphTab.CreatureTraits:
                    if (_creatureTrait < h.creatureTraits.Count) { var t = h.creatureTraits[_creatureTrait]; series.Add((t.start, t.values, new Color(0.73f, 0.71f, 1f), t.name)); }
                    break;
                case GraphTab.TreeTraits:
                    if (_treeTrait < h.treeTraits.Count) { var t = h.treeTraits[_treeTrait]; series.Add((t.start, t.values, new Color(0.55f, 0.85f, 0.4f), t.name)); }
                    break;
            }
            series.RemoveAll(s => s.values == null || s.values.Count == 0);

            var px = new Color32[GraphW * GraphH];
            var bg = new Color32(20, 26, 22, 255);
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            if (series.Count > 0)
            {
                int start = int.MaxValue, end = int.MinValue;
                float min = float.MaxValue, max = float.MinValue;
                foreach (var s in series)
                {
                    start = Mathf.Min(start, s.start);
                    end = Mathf.Max(end, s.start + s.values.Count - 1);
                    foreach (float v in s.values) { min = Mathf.Min(min, v); max = Mathf.Max(max, v); }
                }
                bool counts = _graphTab == GraphTab.Species || _graphTab == GraphTab.TreeLines;
                if (counts) min = 0f;
                if (max - min < 1e-4f) { max += 0.5f; min -= counts ? 0f : 0.5f; }
                float pad = (max - min) * 0.05f;
                if (!counts) min -= pad;
                max += pad;
                if (end <= start) end = start + 1;
                _graphMin = min; _graphMax = max; _graphStart = start; _graphEnd = end;
                int X(float year) => Mathf.RoundToInt((year - start) / (end - start) * (GraphW - 1));
                int Y(float v) => Mathf.RoundToInt((v - min) / (max - min) * (GraphH - 3)) + 1;
                // Grid: quarter lines.
                for (int q = 1; q < 4; q++) { int gy = (GraphH - 1) * q / 4; for (int x = 0; x < GraphW; x += 3) px[gy * GraphW + x] = new Color32(45, 55, 48, 255); }
                foreach (var s in series)
                {
                    Color32 c = s.color;
                    int x0 = -1, y0 = -1;
                    for (int i = 0; i < s.values.Count; i++)
                    {
                        int x = X(s.start + i), y = Y(s.values[i]);
                        if (x0 >= 0) GraphLine(px, x0, y0, x, y, c);
                        else px[Mathf.Clamp(y, 0, GraphH - 1) * GraphW + Mathf.Clamp(x, 0, GraphW - 1)] = c;
                        x0 = x; y0 = y;
                    }
                    _legend.Add((s.label, s.color, s.values[s.values.Count - 1]));
                }
            }
            _graph.SetPixels32(px);
            _graph.Apply();
        }

        static void GraphLine(Color32[] px, int x0, int y0, int x1, int y1, Color32 c)
        {
            int dx = Mathf.Abs(x1 - x0), dy = -Mathf.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
            while (true)
            {
                if (x0 >= 0 && x0 < GraphW && y0 >= 0 && y0 < GraphH)
                {
                    px[y0 * GraphW + x0] = c;
                    if (y0 + 1 < GraphH) px[(y0 + 1) * GraphW + x0] = c;
                }
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }

        Vector2 _speciesScroll;

        float SliderRow(string label, float value, float min, float max, string shown)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _small, GUILayout.Width(110));
            value = GUILayout.HorizontalSlider(value, min, max, GUILayout.MinWidth(120));
            GUILayout.Label(shown, _small, GUILayout.Width(90));
            GUILayout.EndHorizontal();
            return value;
        }

        int IntRow(string label, int value, int min, int max, string shown = null)
        {
            float v = SliderRow(label, value, min, max, shown ?? value.ToString());
            return Mathf.Clamp(Mathf.RoundToInt(v), min, max);
        }

        bool ToggleRow(string label, bool value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _small, GUILayout.Width(110));
            if (GUILayout.Button(value ? "yes" : "no", value ? _buttonOn : _button, GUILayout.Width(50))) value = !value;
            GUILayout.EndHorizontal();
            return value;
        }
    }
}
