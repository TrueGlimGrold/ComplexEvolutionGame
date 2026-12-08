using System.Collections.Generic;
using Evolution.Creatures;
using Evolution.Creatures.Trials;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// The body designer (roadmap step 115): build a body with sliders, run its trials (the same 10-second gait
    /// race, attack trial and looking trial every new form runs), then click to drop it into the world. Also imports and
    /// exports seed strings (step 118).
    /// </summary>
    public partial class EvolutionHUD
    {
        string _designNote, _seedText = "";

        // ---- Creature ----
        CreaturePlan _dPlan;
        CreatureForm _dSource, _dForm;
        bool _dDirty = true;
        string _dError;
        TrialQueue _dTrials;
        RaceResult _dRace;
        bool _dGaitDone, _dAttackDone, _dLookDone;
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
            _dPlan = f.plan.Clone();
            _dPlan.EnsureSegments();
            _dName = "";
            CreatureChanged();
        }

        void CreatureChanged()
        {
            _dDirty = true;
            _dTrials?.Clear();
            _dTrials = null;
            _dRace = null;
            _dGaitDone = _dAttackDone = _dLookDone = false;
        }

        /// <summary>Runs the designer's trials a few milliseconds a frame (each trial has its own physics scene).</summary>
        void PumpDesignerTrials()
        {
            if (_dTrials != null && _dTrials.Pending > 0) _dTrials.Pump(int.MaxValue, 8.0);
        }

        CreatureForm DesignForm()
        {
            if (!_dDirty && _dForm != null) return _dForm;
            _dDirty = false;
            _dError = null;
            try
            {
                var s = _dSource;
                var f = CreatureForm.Create(_dPlan, s.gut, s.muscle, s.skin, s.brain, false, s.bone, s.cartilage, s.fat, s.chitin);
                f.genome = CreatureGenome.Of(f, s.genome.baseSeed);
                f.mutation = "designed by the player";
                if (!string.IsNullOrEmpty(_dName)) f.name = _dName;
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
            if (GUILayout.Button("Default worm", _button)) SetCreatureSource(CreatureForm.CreateDefault());
            GUILayout.EndHorizontal();

            var p = _dPlan;
            bool changed = false;
            float F(string label, float v, float min, float max, string fmt = "0.00", string unit = "")
            {
                float n = SliderRow(label, v, min, max, v.ToString(fmt) + unit);
                if (Mathf.Abs(n - v) > 1e-5f) changed = true;
                return n;
            }
            int I(string label, int v, int min, int max)
            {
                int n = IntRow(label, v, min, max);
                if (n != v) changed = true;
                return n;
            }

            GUILayout.Label("<b>Body</b>", _label);
            p.length = F("Length", p.length, 0.3f, 4f, "0.00", " m");
            p.radius = F("Thickness", p.radius, 0.04f, 0.6f, "0.00", " m");
            int joints = I("Joints", p.joints.Count, 1, 4);
            if (joints != p.joints.Count)
            {
                while (p.joints.Count < joints) p.joints.Add(p.joints[p.joints.Count - 1].Clone());
                while (p.joints.Count > joints) p.joints.RemoveAt(p.joints.Count - 1);
                for (int j = 0; j < p.joints.Count; j++) p.joints[j].position = (j + 1f) / (p.joints.Count + 1f);
                p.EnsureSegments();
            }
            float bend = F("Joint bend", p.joints[0].maxBend, 5f, 170f, "0", "°");
            foreach (var j in p.joints) j.maxBend = bend;
            p.gutFraction = F("Gut share", p.gutFraction, 0.1f, 0.8f);
            p.muscleFraction = F("Muscle share", p.muscleFraction, 0.2f, 0.97f);

            GUILayout.Label("<b>Legs and weapons</b>", _label);
            int legs = I("Leg pairs", p.limbs.Count, 0, CreaturePlan.MaxLimbs);
            if (legs != p.limbs.Count)
            {
                while (p.limbs.Count < legs) p.limbs.Add(p.limbs.Count > 0 ? p.limbs[p.limbs.Count - 1].Clone() : new LimbDef());
                while (p.limbs.Count > legs) p.limbs.RemoveAt(p.limbs.Count - 1);
                for (int k = 0; k < p.limbs.Count; k++) p.limbs[k].position = Mathf.Lerp(0.2f, 0.85f, p.limbs.Count == 1 ? 0.5f : k / (p.limbs.Count - 1f));
            }
            if (p.limbs.Count > 0)
            {
                var l0 = p.limbs[0];
                float len = F("Leg length", l0.length, 0.05f, 1f);
                int parts = I("Leg parts", l0.parts, 1, 3);
                float claw = F("Claws", l0.claw, 0f, 4f, "0.0");
                foreach (var l in p.limbs) { l.length = len; l.parts = parts; l.claw = claw; }
            }
            int spikes = 0, horns = 0;
            foreach (var w in p.weapons) if (w.kind == WeaponKind.Horn) horns++; else spikes++;
            int ns = I("Spike pairs", spikes, 0, 3), nh = I("Horns", horns, 0, 1);
            if (ns != spikes || nh != horns)
            {
                float wl = p.weapons.Count > 0 ? p.weapons[0].length : 0.5f, sh = p.weapons.Count > 0 ? p.weapons[0].sharpness : 0.6f;
                p.weapons.Clear();
                for (int k = 0; k < ns; k++) p.weapons.Add(new WeaponDef { kind = WeaponKind.Spike, position = Mathf.Lerp(0.3f, 0.8f, ns == 1 ? 0.5f : k / (ns - 1f)), length = wl, sharpness = sh });
                if (nh > 0) p.weapons.Add(new WeaponDef { kind = WeaponKind.Horn, paired = true, angle = 30f, length = wl, sharpness = sh });
            }
            if (p.weapons.Count > 0)
            {
                float wl = F("Weapon length", p.weapons[0].length, 0.05f, 3f);
                float sh = F("Sharpness", p.weapons[0].sharpness, 0f, 1f);
                foreach (var w in p.weapons) { w.length = wl; w.sharpness = sh; }
            }

            GUILayout.Label("<b>Senses, mouth, defences</b>", _label);
            p.eyeSize = F("Eyes", p.eyeSize, 0f, 0.4f);
            p.eyeAngle = F("Eyes forward", p.eyeAngle, 0f, 1f);
            p.noseSize = F("Nose", p.noseSize, 0f, 0.4f);
            p.heartSize = F("Heart", p.heartSize, 0.2f, 4f);
            p.mouthSharpness = F("Mouth sharpness", p.mouthSharpness, 0f, 1f);
            p.mouthOpening = F("Mouth opening", p.mouthOpening, 0.2f, 1f);
            p.camouflage = F("Camouflage", p.camouflage, 0f, 1f);
            p.toxin = F("Skin toxin", p.toxin, 0f, 1f);
            p.skinHue = F("Skin hue", p.skinHue, 0f, 1f);
            p.skinShade = F("Skin shade (dark..pale)", p.skinShade, 0f, 1f);
            Swatch(p.SkinColor, ColourName(p.skinHue, p.skinShade) + " skin" + (p.camouflage > 0f ? "" : " (it only hides it with some camouflage)"));
            p.boneThickness = F("Bone", p.boneThickness, 0f, 0.3f);
            p.cartilageThickness = F("Cartilage", p.cartilageThickness, 0f, 0.3f);
            p.fatThickness = F("Fat", p.fatThickness, 0f, 0.3f);
            p.chitinThickness = F("Chitin armour", p.chitinThickness, 0f, 0.3f);
            p.birthSize = F("Birth size", p.birthSize, 0.05f, 0.6f);
            if (changed) CreatureChanged();

            var f = DesignForm();
            GUILayout.Space(4);
            if (f == null) { GUILayout.Label($"<color=#ff8070>This body can't be built: {_dError}</color>", _small); return; }
            var b = f.body;
            GUILayout.Label($"<b>{b.mass:0.#} kg</b>, body cost {b.cost:0}, upkeep {b.energyUpkeep:0.0}/day, lives {b.lifespanDays / EvolutionSim.DaysPerYear:0.0} years, " +
                            $"eats {b.biteRate:0.#} kg/day, reaches {b.reach:0.00} m high. {f.Joints} joint(s), {b.limbParts.Length} limb parts, {b.weapons.Length} weapons.", _small);
            GUILayout.Label(PartsText(b), _small);

            // Trials.
            GUILayout.Space(4);
            GUILayout.Label("<b>Trials</b>", _label);
            if (_dTrials == null)
            {
                if (GUILayout.Button("Run its trials (gait race, attack, looking)", _button)) StartDesignerTrials(f);
                GUILayout.Label("Without trials it walks like the founder until its own race has run in the background.", _small);
            }
            else
            {
                int left = _dTrials.Pending;
                string running = _dTrials.Current != null ? $"{_dTrials.Current.Kind} {_dTrials.Current.Progress * 100f:0}%" : "";
                if (left > 0) Bar($"Running: {3 - left + 1} of 3 {running}", (3 - left + (_dTrials.Current?.Progress ?? 0f)) / 3f, new Color(0.7f, 0.75f, 1f));
                if (_dGaitDone && f.gait != null)
                {
                    GUILayout.Label($"Gait race: best of {_dRace?.distances?.Length ?? 10} walks went <b>{f.gait.raceDistance:0.00} m in 10 s</b> = {f.SpeedPerDay(sim.settings.crawlSecondsPerDay):0.0} m/day " +
                                    $"({f.MoveCostPerMetre(sim.settings):0.0} energy per metre).", _small);
                    if (_dRace?.distances != null)
                        for (int i = 0; i < _dRace.distances.Length; i++)
                            Bar($"Walk {i + 1}: {_dRace.distances[i]:0.00} m" + (_dRace.notes != null && i < _dRace.notes.Length && _dRace.notes[i] != null ? $" ({_dRace.notes[i]})" : "") + (i == _dRace.winnerIndex ? " — winner" : ""),
                                Mathf.Clamp01(_dRace.distances[i] / Mathf.Max(0.1f, f.gait.raceDistance)), i == _dRace.winnerIndex ? new Color(0.5f, 0.9f, 1f) : new Color(0.6f, 0.6f, 0.7f));
                }
                if (_dAttackDone && f.attacks?.Best != null) GUILayout.Label($"Attack trial: fights best with its {f.attacks.Best.Describe()}.", _small);
                if (_dLookDone && f.senses != null)
                    GUILayout.Label($"Looking trial: sees {f.senses.sightRange:0.#} m over {f.senses.fieldOfView:0}°, hears {f.senses.hearingRange:0.#} m, smells {f.senses.smellRange:0.#} m.", _small);
            }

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
                bool done = _dGaitDone && _dAttackDone;
                _run.AskForClick($"place {count} of your creature", pt =>
                {
                    var pop = sim.creatures ?? _run.EnsureCreatures(form, done ? _dRace : null);
                    var placed = pop.Place(form, pt, count, done);
                    _designNote = $"Placed {placed.Count} creatures of form {form.name}" + (done ? "." : "; its trials run in the background.");
                    _dDirty = true;   // further edits make a new form
                });
            }
            if (GUILayout.Button("Copy seed string", _button)) { GUIUtility.systemCopyBuffer = SeedString.Export(f); _designNote = "Seed string copied to the clipboard."; }
            if (GUILayout.Button("Use as founder of new worlds", _button)) { _run.customFounder = f.CloneDNA(); _designNote = "New worlds will start with this creature."; }
            GUILayout.EndHorizontal();
        }

        void StartDesignerTrials(CreatureForm f)
        {
            _dTrials = new TrialQueue();
            var rng = new System.Random(f.genome.ToString().GetHashCode());
            int seed = rng.Next();
            _dTrials.Enqueue(new GaitTrial(f, GaitLab.FreshVariants(f.GaitJoints, rng), "player design", false, (res, cached) =>
            {
                _dRace = res;
                if (res?.winner != null) { res.winner.races = 1; f.gait = res.winner; }
                _dGaitDone = true;
            }));
            _dTrials.Enqueue(new AttackTrial(f, seed, (res, cached) => { if (res != null) f.attacks = res; _dAttackDone = true; }));
            float range = _run.settings.creatureSenseRange;
            float smell = range * (0.5f + f.body.gut.GetSense(Sense.Smell) + 0.5f * f.body.gut.GetSense(Sense.Chemical));
            _dTrials.Enqueue(new LookTrial(f, seed ^ 0x51, (res, cached) => { f.senses = SenseProfile.Compute(f.body, range, smell, res); _dLookDone = true; }));
        }

    }
}
