using Evolution.Creatures;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// The designer panel (roadmap steps 115 and 118): pick a body (the founder, the selected one, or one from a seed string),
    /// then click to drop it into the world, copy its seed string, or make it the founder of new worlds. Bodies are built
    /// and changed section by section in the body editor.
    /// </summary>
    public partial class EvolutionHUD
    {
        string _designNote, _seedText = "";

        // ---- Creature ----
        CreatureForm _dSource, _dForm;
        bool _dDirty = true;
        string _dError;
        int _dCount = 6;
        string _dName = "";

        /// <summary>Opens the designer on a copy of this creature's form.</summary>
        public void DesignFrom(CreatureForm f)
        {
            panel = Panel.Designer;
            SetCreatureSource(f);
        }

        void SetCreatureSource(CreatureForm f)
        {
            _dSource = f;
            _dName = "";
            _dDirty = true;
        }

        /// <summary>Kept for the HUD's frame loop: the designer has no trials of its own any more (a placed body runs its own).</summary>
        void PumpDesignerTrials() { }

        CreatureForm DesignForm()
        {
            if (!_dDirty && _dForm != null) return _dForm;
            _dDirty = false;
            _dError = null;
            try
            {
                var f = _dSource.Copy();
                f.name = string.IsNullOrEmpty(_dName) ? null : _dName;
                f.mutation = "designed by the player";
                _dForm = f;
            }
            catch (System.Exception e) { _dError = e.Message; _dForm = null; }
            return _dForm;
        }

        void DesignerPanel(EvolutionSim sim)
        {
            if (!string.IsNullOrEmpty(_designNote)) GUILayout.Label("<color=#ffd060>" + _designNote + "</color>", _small);

            // Seed strings: paste one to load it into the designer.
            GUILayout.BeginHorizontal();
            GUILayout.Label("Seed string", _small, GUILayout.Width(72));
            _seedText = GUILayout.TextField(_seedText ?? "", GUILayout.MinWidth(200));
            if (GUILayout.Button("Import", _button, GUILayout.Width(56)))
            {
                GUI.FocusControl(null);
                if (string.IsNullOrWhiteSpace(_seedText)) _seedText = GUIUtility.systemCopyBuffer ?? "";
                string kind = SeedString.KindOf(_seedText);
                if (kind == "body" && SeedString.TryImport(_seedText, out CreatureForm cf, out string err1)) { DesignFrom(cf); _designNote = "Imported a body from its seed string."; }
                else _designNote = kind == null ? "That isn't a seed string (they start with EVO-B2:)." : kind == "tree" ? "That is a tree seed string from before Phase 19: trees are gone, so it can't be read." : "That seed string couldn't be read.";
            }
            if (GUILayout.Button("Paste", _button, GUILayout.Width(50))) { _seedText = GUIUtility.systemCopyBuffer ?? ""; GUI.FocusControl(null); }
            GUILayout.EndHorizontal();

            CreatureDesigner(sim);
            SavedBodiesSection(sim);
        }

        // ---------------- Creature designer ----------------

        void CreatureDesigner(EvolutionSim sim)
        {
            if (_dSource == null) SetCreatureSource(sim.creatures?.founder ?? _run.DefaultFounder());
            GUILayout.BeginHorizontal();
            GUILayout.Label("Start from:", _small, GUILayout.Width(72));
            if (GUILayout.Button("Founder", _button)) SetCreatureSource(sim.creatures?.founder ?? _run.DefaultFounder());
            if (_run.SelectedCreature != null && GUILayout.Button($"Selected ({_run.SelectedCreature.form.name})", _button)) SetCreatureSource(_run.SelectedCreature.form);
            GUILayout.EndHorizontal();

            var f = DesignForm();
            GUILayout.Space(4);
            if (f == null) { GUILayout.Label($"<color=#ff8070>This body can't be built: {_dError}</color>", _small); return; }
            var b = f.body;
            GUILayout.Label($"<b>{b.mass:0.#} kg</b>, body cost {b.cost:0}, upkeep {b.energyUpkeep:0.0}/day, lives {f.Lifespan / EvolutionSim.DaysPerYear:0.0} years, " +
                            $"eats {b.biteRate:0.#} kg/day. {f.graph.sections.Count} sections, {f.Joints} joint(s).", _small);
            GUILayout.Label(f.ability != null ? "Its trials have run." : "Its trials run in the background once it is placed; until then it moves like the founder.", _small);

            // Placing.
            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Name", _small, GUILayout.Width(40));
            string nm = GUILayout.TextField(_dName ?? "", GUILayout.Width(90));
            if (nm != _dName) { _dName = nm; if (_dForm != null && !(sim.creatures?.forms.Contains(_dForm) ?? false)) _dForm.name = string.IsNullOrEmpty(nm) ? null : nm; }
            _dCount = IntRow("How many", _dCount, 1, 30);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"Place {_dCount} in the world…", _button))
            {
                var form = f;
                int count = _dCount;
                bool done = form.ability != null;
                _run.AskForClick($"place {count} of your creature", pt =>
                {
                    var placed = _run.PlaceOnTiles(form, pt, count, done);   // on tiles the square splits off as its own lineage
                    if (placed == null) { var pop = sim.creatures ?? _run.EnsureCreatures(form); placed = pop.Place(form, pt, count, done); }
                    _designNote = $"Placed {placed.Count} creatures of form {form.name}" + (done ? "." : "; its trials run in the background.");
                    _dDirty = true;   // further edits make a new form
                });
            }
            if (GUILayout.Button("Copy seed string", _button)) { GUIUtility.systemCopyBuffer = SeedString.Export(f); _designNote = "Seed string copied to the clipboard."; }
            if (GUILayout.Button("Use as founder of new worlds", _button)) { _run.customFounder = f.Copy(); _designNote = "New worlds will start with this creature."; }
            GUILayout.EndHorizontal();
        }
    }
}
