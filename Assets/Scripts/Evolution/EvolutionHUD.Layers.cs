using System.Collections.Generic;
using System.Linq;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Designer 2026-12-16: every species of a biome, layer by layer of its ladder (the top first), in the right column. A species is
    /// listed on each layer it lives on (by its most common form there). Clicking it shows that layer and picks one of its bodies; the
    /// Body Editor button opens that body in the Body Editor.
    /// </summary>
    public partial class EvolutionHUD
    {
        readonly HashSet<int> _layersOpen = new HashSet<int>();
        TiledWorld.Tile _layersTop;
        int _layersShownStep = -1;

        void LayerSpecies()
        {
            var tw = _run.Tiles;
            var top = _run.LadderOn ? _run.LadderTop : tw?.founderTile;
            if (top == null || top.sim == null) { TopVariants(_run.LifeSim ?? _run.Sim); return; }
            var steps = LadderView.Steps(top);
            int shown = _run.LadderOn ? _run.LadderStepShown : steps.Count - 1;
            if (top != _layersTop || shown != _layersShownStep) { _layersOpen.Add(shown); _layersTop = top; _layersShownStep = shown; }   // (the layer on screen opens)
            GUILayout.Label($"<b>Species by layer</b>  ({top.Name})", _label);
            GUILayout.Label("Click a species to go to its layer and pick one of its bodies. Space = pause, drag = orbit, scroll = zoom.", _small);
            for (int k = steps.Count - 1; k >= 0; k--)
            {
                var pieces = steps[k].Where(t => t.sim != null && t.Pop != null).ToList();
                if (pieces.Count == 0) continue;
                var w = pieces[0].sim.world;
                float side = w.activeW * w.cellSize;
                // Its own bodies only (visitors live on the layer above), grouped by species name across its chunks.
                var groups = new Dictionary<string, List<(Creature c, CreaturePopulation p)>>();
                foreach (var t in pieces)
                    foreach (var c in t.Pop.creatures)
                    {
                        if (c.dead || c.Visitor) continue;
                        string name = t.Pop.SpeciesOf(c.form)?.name ?? c.form.name;
                        if (!groups.TryGetValue(name, out var l)) groups[name] = l = new List<(Creature, CreaturePopulation)>();
                        l.Add((c, t.Pop));
                    }
                int bodies = groups.Values.Sum(l => l.Count);
                bool open = _layersOpen.Contains(k);
                string head = $"{(open ? "▾" : "▸")} Layer {k + 1}: {SideText(side)}{(pieces.Count > 1 ? $" × {pieces.Count} chunks" : " (the whole biome)")} — {bodies} bodies, {groups.Count} species" + (_run.LadderOn && k == shown ? "  <color=#ffd060>(on screen)</color>" : "");
                if (GUILayout.Button(head, _run.LadderOn && k == shown ? _buttonOn : _button)) { if (open) _layersOpen.Remove(k); else _layersOpen.Add(k); }
                if (!open) continue;
                foreach (var kv in groups.OrderByDescending(g => g.Value.Count))
                {
                    var form = kv.Value.GroupBy(x => x.c.form).OrderByDescending(g => g.Count()).First().Key;
                    var pick = kv.Value.FirstOrDefault(x => x.c.form == form).c;
                    GUILayout.BeginHorizontal();
                    Color fc = CreatureViews.FormColor(form);
                    if (GUILayout.Button($"<color=#{ColorUtility.ToHtmlStringRGB(fc)}>■</color> <b>{kv.Key}</b>  {kv.Value.Count} alive · {form.graph?.sections.Count ?? 0} sections · {MassText(form.body.mass)}", _button))
                    {
                        _run.LadderGoTo(top, k);
                        _run.SelectedCreature = pick;
                        var at = pieces.FirstOrDefault(t => t.Pop.creatures.Contains(pick));   // (one section on screen: the one it is in)
                        if (_run.LadderSection >= 0 && at != null) _run.SetLadderSection(steps[k].IndexOf(at));
                    }
                    if (GUILayout.Button("Body editor", _button, GUILayout.Width(84)) && !_run.EditAsBranch(pick)) _inspectNote = "The Body Editor can't be opened from here.";
                    GUILayout.EndHorizontal();
                    GUILayout.Label("   It " + (form.stats?.Abilities() ?? "?"), _small);
                }
            }
        }

        /// <summary>The simulation of the layer on screen (its chunk with the most bodies; null with the ladder off).</summary>
        EvolutionSim LayerSim()
        {
            if (!_run.LadderOn || _run.LadderTop == null) return null;
            var steps = LadderView.Steps(_run.LadderTop);
            return _run.ShownChunks.Where(t => t.sim != null && t.Pop != null).OrderByDescending(t => t.Pop.creatures.Count).FirstOrDefault()?.sim;
        }

        static string SideText(float side) => side < 0.01f ? $"{side * 1000f:0.#} mm" : side < 1f ? $"{side * 100f:0.#} cm" : $"{side:0.#} m";
        static string MassText(float kg) => kg < 0.001f ? $"{kg * 1e6f:0.#} mg" : kg < 1f ? $"{kg * 1000f:0.#} g" : $"{kg:0.#} kg";
    }
}
