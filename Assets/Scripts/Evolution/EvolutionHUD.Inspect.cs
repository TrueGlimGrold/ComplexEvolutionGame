using System.Collections.Generic;
using System.Linq;
using Evolution.Creatures;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>Inspector tabs (roadmap step 112): overview, body and layers, trial results, family, history.</summary>
    public partial class EvolutionHUD
    {
        enum InspectTab { Overview, Body, Trials, Family, History }
        InspectTab _tab;
        static readonly string[] TabNames = { "Overview", "Body", "Trials", "Family", "History" };

        /// <summary>The tab row; true if a tab other than the overview was drawn (the caller then stops).</summary>
        bool InspectorTabs(Creature c, EvolutionSim sim)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < TabNames.Length; i++)
                if (GUILayout.Button(TabNames[i], _tab == (InspectTab)i ? _buttonOn : _button)) _tab = (InspectTab)i;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (c != null)
            {
                if (GUILayout.Button("Copy seed string", _button)) { GUIUtility.systemCopyBuffer = SeedString.Export(c.form); _inspectNote = "Seed string copied: paste it in the designer or share it."; }
                if (GUILayout.Button("Edit in designer", _button)) DesignFrom(c.form);
            }
            if (GUILayout.Button(_run.follow ? "Stop following" : "Follow", _run.follow ? _buttonOn : _button)) _run.follow = !_run.follow;
            GUILayout.EndHorizontal();
            if (c != null && GUILayout.Button("Edit body in the Body Editor (a new branch)…", _button) && !_run.EditAsBranch(c)) _inspectNote = "The Body Editor can't be opened from here.";
            // Step 242: the ability viewer: the same trial views as the Body Editor, for any creature.
            if (c != null && GUILayout.Button("Watch its trials (the ability viewer)…", _button) && !_run.EditAsBranch(c, 1, true)) _inspectNote = "The trials can't be watched from here.";
            if (!string.IsNullOrEmpty(_inspectNote)) GUILayout.Label("<color=#ffd060>" + _inspectNote + "</color>", _small);
            if (_tab == InspectTab.Overview) return false;
            if (_tab == InspectTab.Body) CreatureBodyTab(c, sim);
            else if (_tab == InspectTab.Trials) CreatureTrialsTab(c, sim);
            else if (_tab == InspectTab.Family) CreatureFamilyTab(c, sim);
            else CreatureHistoryTab(c, sim);
            return true;
        }

        string _inspectNote;

        // ---------------- Creatures ----------------

        void CreatureBodyTab(Creature c, EvolutionSim sim)
        {
            var f = c.form;
            var b = f.body;
            GUILayout.Label($"<b>Body</b>: " + PartsText(f), _label);
            GUILayout.Label($"{f.Length:0.00} m long, {f.Radius * 2f:0.00} m thick, {b.mass:0.#} kg as an adult ({b.mass * c.growth:0.#} kg now). Body cost {b.cost:0}, upkeep {b.energyUpkeep:0.0}/day.", _small);
            GUILayout.Label("<b>Temperature</b> (its trial): " + f.TemperatureOf(sim.settings).Describe(), _small);   // Phase 25
            GUILayout.Label("<b>Tissues</b>", _label);
            if (f.stats != null)
                for (int t = 0; t < f.graph.tissues.Count && t < f.stats.layers.Length; t++)
                    if (f.stats.layers[t].mass > 0f) GUILayout.Label($"• {f.graph.tissues[t].name}: {f.stats.layers[t].mass * CreatureBody.KMass:0.##} kg", _small);
            GUILayout.Label(EatenProfile(f), _small);
            var need = f.dailyNeeds;
            int pi = CreatureNutrition.ProteinIndex;
            if (need != null && need[pi] > 0f) GUILayout.Label($"Its tissues need {need[pi] * 1000f:0.#} g of protein a day, which only meat gives.", _small);
            GUILayout.Label("Genome: " + f.Genome.Length + " characters (copy its seed string to share it).", _small);
        }

        /// <summary>What 1 kg of this body gives whoever eats it (2026-12-07): its nutrient profile, from what its tissues are made of.</summary>
        static string EatenProfile(CreatureForm f)
        {
            var food = CreatureNutrition.MeatFood(f);
            var parts = new List<string> { $"{CreatureNutrition.MeatEnergyPerKg(f):0.#} energy" };
            for (int i = 0; i < CreatureNutrition.Count; i++)
            {
                var n = CreatureNutrition.Tracked[i];
                if (n == Nutrient.Oxygen || food[i] <= 0f) continue;
                parts.Add(food[i] >= 0.01f ? $"{food[i] * 1000f:0} g {n.ToString().ToLowerInvariant()}" : $"{food[i] * 1000f:0.0} g {n.ToString().ToLowerInvariant()}");
            }
            return "<b>If eaten</b>, each kg gives " + string.Join(", ", parts) + ".";
        }


        void CreatureTrialsTab(Creature c, EvolutionSim sim)
        {
            var f = c.form;
            GUILayout.Label("<b>Moving</b> (its ability card)", _label);
            GUILayout.Label(f.ability == null ? $"<color=#ffd070>Its trials are still queued; it moves like {f.trialsParent?.name ?? f.parent?.name ?? "the founder"} meanwhile.</color>"
                                              : $"{f.SpeedPerDay(sim.settings.crawlSecondsPerDay):0.0} m/day, {f.MoveCostPerMetre(sim.settings):0.0} energy per metre.", _small);
            GUILayout.Space(4);
            GUILayout.Label("<b>Attacks</b> (its best strike with each weapon)", _label);
            if (f.ability == null) GUILayout.Label("<color=#ffd070>Still queued: using an estimate.</color>", _small);
            if (f.attacks != null)
                foreach (var a in f.attacks.attacks) GUILayout.Label($"• {a.Describe()}", _small);
            if (f.damage != null)
            {
                var k = f.damage.killDamage;
                GUILayout.Label($"One hit kills it at {k[0]:0} J bludgeoning, {k[1]:0} J piercing.", _small);
            }
            GUILayout.Space(4);
            GUILayout.Label("<b>Looking trial</b> (how high it lifts its eyes)", _label);
            var s = f.senses;
            if (s == null) GUILayout.Label("Not worked out yet.", _small);
            else GUILayout.Label($"Sight {s.sightRange:0.#} m over {s.fieldOfView:0}°" + (s.measured ? $" (eyes up to {s.lookEyeHeight * 100f:0} cm: ×{s.horizon:0.00})" : " (estimate)") +
                                 ".", _small);
        }

        void CreatureFamilyTab(Creature c, EvolutionSim sim)
        {
            var cp = sim.creatures;
            var f = c.form;
            var sp = cp.SpeciesOf(f);
            GUILayout.Label($"<b>Species {sp?.name ?? "?"}</b>: {sp?.alive ?? 0} alive, {sp?.totalBorn ?? 0} ever" + (sp?.parent != null ? $", split from {sp.parent.name} in year {sp.bornYear:0}" : ", the first species") + ".", _small);
            GUILayout.Label("<b>Parents</b>", _label);
            if (c.motherId < 0) GUILayout.Label(c.history != null && c.history.Exists(e => e.what == LifeEvent.Placed) ? "Placed in the world by the player." : "A founder: it arrived from outside the map.", _small);
            else
            {
                FamilyLink("Parent", c.motherId, cp);
            }
            // Living children and siblings (by parent ids).
            var kids = new List<Creature>();
            var sibs = new List<Creature>();
            foreach (var o in cp.creatures)
            {
                if (o == c) continue;
                if (o.motherId == c.id) kids.Add(o);
                else if (c.motherId >= 0 && o.motherId == c.motherId) sibs.Add(o);
            }
            GUILayout.Label($"<b>Children</b>: {c.children} born, {kids.Count} alive", _label);
            CreatureList(kids);
            GUILayout.Label($"<b>Brothers and sisters alive</b>: {sibs.Count}", _label);
            CreatureList(sibs);
            GUILayout.Label("<b>Other lines it remembers</b>", _label);
            GUILayout.Label(cp.DescribeMemories(c), _small);
            GUILayout.Label("<b>Form ancestry</b> (newest first)", _label);
            var a = f;
            for (int i = 0; i < 8 && a != null; i++, a = a.parent)
                GUILayout.Label($"<b>{a.name}</b> ({(a.alive > 0 ? $"{a.alive} alive" : "died out")}, year {a.bornYear:0})" + (a.parent2 != null ? $", cross of {a.parent?.name} and {a.parent2.name}" : "") +
                                (string.IsNullOrEmpty(a.mutation) ? "" : ": " + Short(a.mutation, 120)), _small);
        }

        void FamilyLink(string label, int id, CreaturePopulation cp)
        {
            var o = cp.Find(id);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label}: #{id}" + (o != null ? $" ({o.form.name}, {cp.Stage(o)}, age {o.age / EvolutionSim.DaysPerYear:0.0} y)" : " (dead)"), _small);
            if (o != null && GUILayout.Button("Select", _button, GUILayout.Width(56))) _run.SelectedCreature = o;
            GUILayout.EndHorizontal();
        }

        void CreatureList(List<Creature> list)
        {
            for (int i = 0; i < list.Count && i < 8; i++)
            {
                var o = list[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label($"#{o.id} {o.form.name}, age {o.age / EvolutionSim.DaysPerYear:0.0} y, {o.state.ToString().ToLower()}", _small);
                if (GUILayout.Button("Select", _button, GUILayout.Width(56))) _run.SelectedCreature = o;
                GUILayout.EndHorizontal();
            }
            if (list.Count > 8) GUILayout.Label($"…and {list.Count - 8} more.", _small);
        }

        void CreatureHistoryTab(Creature c, EvolutionSim sim)
        {
            GUILayout.Label($"Born in year {c.bornDay / EvolutionSim.DaysPerYear:0.0}; crawled {c.distance:0} m, ate {c.eatenKg:0} kg ({DietText(c.dietKg)}), {c.children} children.", _small);
            if (c.history == null || c.history.Count == 0) { GUILayout.Label("Nothing has happened to it yet (its diary starts when it is born or placed, and after loading a save).", _small); return; }
            GUILayout.Label("<b>Its life</b> (newest first)", _label);
            for (int i = c.history.Count - 1; i >= 0; i--) GUILayout.Label(CreatureHistory.Describe(c.history[i]), _small);
        }

        // ---------------- Skin colour (roadmap step 122) ----------------

        /// <summary>"; dark green skin, matches the ground 80% (seen at ×0.55 the distance)".</summary>
        public static string SkinNote(Creatures.Creature c, Creatures.CreaturePopulation pop)
        {
            Color.RGBToHSV(c.form.OuterColour, out float hh, out _, out float vv);
            string name = ColourName(hh, vv);
            return $"; {name} skin, matching the ground {pop.SkinMatch(c) * 100f:0}% (seen at ×{pop.Hidden(c):0.00} the distance)";
        }

        /// <summary>A plain name for a skin colour: "pale yellow", "dark brown", "black"…</summary>
        public static string ColourName(float hue, float shade)
        {
            if (shade < 0.15f) return "black";
            if (shade > 0.9f) return "white";
            float h = Mathf.Repeat(hue, 1f);
            string n = h < 0.035f || h >= 0.93f ? "red" : h < 0.11f ? (shade < 0.62f ? "brown" : "orange") : h < 0.2f ? "yellow"
                     : h < 0.45f ? "green" : h < 0.55f ? "teal" : h < 0.72f ? "blue" : "purple";
            if (n == "yellow" && shade < 0.45f) n = "olive";
            return (shade < 0.35f ? "dark " : shade > 0.75f ? "pale " : "") + n;
        }

        /// <summary>A small square of colour with a label.</summary>
        void Swatch(Color c, string label)
        {
            GUILayout.BeginHorizontal();
            var r = GUILayoutUtility.GetRect(18, 14, GUILayout.Width(18));
            var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = old;
            GUILayout.Label(label, _small);
            GUILayout.EndHorizontal();
        }
    }
}
