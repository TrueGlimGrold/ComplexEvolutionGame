using System.Collections.Generic;
using Evolution.BodyEditing;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>Designer tool 3: bodies saved in the Body Editor, brought into a world (each starts a family of its own).</summary>
    public partial class EvolutionHUD
    {
        List<string> _savedBodies;
        string _savedPick;
        int _savedCount = 5;

        /// <summary>A list of the Body Editor's saved bodies to choose from; returns the chosen one's name (or null).</summary>
        string SavedBodyList(ref string pick)
        {
            _savedBodies ??= BodyEditSession.List();
            if (_savedBodies.Count == 0) { GUILayout.Label("No bodies saved in the Body Editor yet.", _small); return null; }
            GUILayout.BeginHorizontal();
            int col = 0;
            foreach (var n in _savedBodies)
            {
                if (col > 0 && col % 3 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                if (GUILayout.Button(n, pick == n ? _buttonOn : _button)) pick = n;
                col++;
            }
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Look again", _button, GUILayout.Width(90))) _savedBodies = BodyEditSession.List();
            return pick;
        }

        void SavedBodiesSection(EvolutionSim sim)
        {
            GUILayout.Space(8);
            GUILayout.Label("<b>Bodies from the Body Editor</b>", _label);
            GUILayout.Label("A saved body lives on exactly as designed and starts a family tree of its own.", _small);
            string pick = SavedBodyList(ref _savedPick);
            if (pick == null) return;
            _savedCount = IntRow("How many", _savedCount, 1, 30);
            if (GUILayout.Button($"Bring in {_savedCount} of {pick}…", _button))
            {
                var session = BodyEditSession.Load(pick);
                if (session == null) { _designNote = $"{pick} couldn't be read."; return; }
                CreatureForm test;
                try { test = CreatureForm.FromGraph(session.body.Clone()); }
                catch (System.Exception e) { _designNote = $"{pick} can't live yet: {e.Message}"; return; }
                int count = _savedCount;
                string name = pick;
                _run.AskForClick($"bring in {count} of {name}", pt =>
                {
                    var pop = sim.creatures ?? _run.EnsureCreatures(test, null);
                    var placed = pop.BringIn(session.body.Clone(), name, pt, count);
                    _designNote = placed.Count > 0 ? $"Brought in {placed.Count} of {name}: species {pop.SpeciesOf(placed[0].form)?.name}, a new family." : "There was no room there.";
                });
            }
        }
    }
}
