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
        bool InspectorTabs(Creature c, SimTree t, EvolutionSim sim)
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
            else if (t != null && t.variant.dna != null)
            {
                if (GUILayout.Button("Copy seed string", _button)) { GUIUtility.systemCopyBuffer = SeedString.Export(t.variant.dna, t.variant.name); _inspectNote = "Seed string copied: paste it in the designer or share it."; }
                if (GUILayout.Button("Edit in designer", _button)) DesignFrom(t.variant.dna);
            }
            if (GUILayout.Button(_run.follow ? "Stop following" : "Follow", _run.follow ? _buttonOn : _button)) _run.follow = !_run.follow;
            GUILayout.EndHorizontal();
            if (c != null && GUILayout.Button("Edit body in the Body Editor (a new branch)…", _button) && !_run.EditAsBranch(c)) _inspectNote = "The Body Editor can't be opened from here.";
            if (!string.IsNullOrEmpty(_inspectNote)) GUILayout.Label("<color=#ffd060>" + _inspectNote + "</color>", _small);
            if (_tab == InspectTab.Overview) return false;
            if (c != null)
            {
                if (_tab == InspectTab.Body) CreatureBodyTab(c, sim);
                else if (_tab == InspectTab.Trials) CreatureTrialsTab(c, sim);
                else if (_tab == InspectTab.Family) CreatureFamilyTab(c, sim);
                else CreatureHistoryTab(c, sim);
            }
            else
            {
                if (_tab == InspectTab.Body) TreeBodyTab(t, sim);
                else if (_tab == InspectTab.Trials) TreeTrialsTab(t, sim);
                else if (_tab == InspectTab.Family) TreeFamilyTab(t, sim);
                else TreeHistoryTab(t, sim);
            }
            return true;
        }

        string _inspectNote;

        // ---------------- Creatures ----------------

        void CreatureBodyTab(Creature c, EvolutionSim sim)
        {
            var f = c.form;
            var b = f.body;
            GUILayout.Label($"<b>Body</b>: {b.boneZ.Length} segments, {f.Joints} joint{(f.Joints == 1 ? "" : "s")}, {b.layers.Length} layers" + (b.limbParts.Length > 0 ? $", {b.limbParts.Length} limb parts" : ""), _label);
            GUILayout.Label($"{b.plan.length:0.00} m long, {b.plan.radius * 2f:0.00} m thick, {b.mass:0.#} kg as an adult ({b.mass * c.growth:0.#} kg now). Body cost {b.cost:0}, upkeep {b.energyUpkeep:0.0}/day.", _small);
            GUILayout.Label("<b>Layers</b> (inside out)", _label);
            foreach (var l in b.layers)
                GUILayout.Label($"• {l.kind}: {l.stats.mass:0.##} kg ({l.tissue?.name})", _small);
            if (f.Joints > 0)
                GUILayout.Label($"Joints bend up to {b.jointBend[0] * Mathf.Rad2Deg:0}° (limited by the {b.bendLimitedBy[0]}); muscle torque {b.jointTorque[0]:0} N·m.", _small);
            GUILayout.Label(PartsText(b), _small);
            GUILayout.Label($"Mouth reaches {b.reach:0.00} m high; bites {b.biteRate:0.#} kg/day; digests {b.digestEfficiency * 100:0}%.", _small);
            GUILayout.Label(EatenProfile(f), _small);
            var need = f.dailyNeeds;
            int pi = CreatureNutrition.ProteinIndex;
            GUILayout.Label(need != null && need[pi] > 0f
                ? $"Its muscle is stronger than plain muscle ({f.muscle.tensileStrength:0.00} MPa), so it needs {need[pi] * 1000f:0.#} g of protein a day, which only meat gives."
                : "Its muscle is plain, so it needs no protein.", _small);
            GUILayout.Label($"Genome: base {f.genome.baseSeed} + {f.genome.DeltaCount} changed genes.", _small);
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
            var g = f.gait;
            GUILayout.Label("<b>Gait race</b> (10 walks, 10 seconds of physics)", _label);
            if (f.gaitPending) GUILayout.Label($"<color=#ffd070>Its own race is still queued; it walks like {f.parent?.name ?? "the founder"} meanwhile.</color>", _small);
            if (g != null)
            {
                GUILayout.Label($"Winner: <b>{g.raceDistance:0.00} m in 10 s</b> → {f.SpeedPerDay(sim.settings.crawlSecondsPerDay):0.0} m/day, {f.MoveCostPerMetre(sim.settings):0.0} energy per metre. {g.races} races, {g.improvements} better walks found.", _small);
                var d = g.variantDistances;
                if (d != null && d.Length > 0)
                {
                    float max = Mathf.Max(0.1f, d.Max());
                    for (int i = 0; i < d.Length; i++) Bar($"Walk {i + 1}: {d[i]:0.00} m", Mathf.Clamp01(d[i] / max), Mathf.Approximately(d[i], g.raceDistance) ? new Color(0.5f, 0.9f, 1f) : new Color(0.6f, 0.6f, 0.7f));
                }
                for (int i = Mathf.Max(0, f.gaitHistory.Count - 5); i < f.gaitHistory.Count; i++) GUILayout.Label("• " + f.gaitHistory[i], _small);
            }
            GUILayout.Space(4);
            GUILayout.Label("<b>Attack trial</b> (its best strike with each weapon)", _label);
            if (f.attackPending) GUILayout.Label("<color=#ffd070>Still queued: using an estimate.</color>", _small);
            if (f.attacks != null)
                foreach (var a in f.attacks.attacks) GUILayout.Label($"• {a.Describe()}", _small);
            if (f.damage != null)
            {
                var k = f.damage.killDamage;
                GUILayout.Label($"One hit kills it at {k[0]:0} J bludgeoning, {k[1]:0} J piercing, {k[2]:0} J slashing.", _small);
            }
            GUILayout.Space(4);
            GUILayout.Label("<b>Looking trial</b> (how high it lifts its eyes)", _label);
            var s = f.senses;
            if (s == null) GUILayout.Label("Not worked out yet.", _small);
            else GUILayout.Label($"Sight {s.sightRange:0.#} m over {s.fieldOfView:0}°" + (s.measured ? $" (eyes up to {s.lookEyeHeight * 100f:0} cm: ×{s.horizon:0.00})" : " (estimate)") +
                                 $", hearing {s.hearingRange:0.#} m, smell {s.smellRange:0.#} m, touch {s.touchRange:0.#} m.", _small);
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

        // ---------------- Trees ----------------

        void TreeBodyTab(SimTree t, EvolutionSim sim)
        {
            var b = t.body;
            GUILayout.Label($"<b>{t.stage}</b> body: {b.height:0.0} m tall, crown {b.crownRadius:0.0} m, roots {b.rootRadius:0.0} m, trunk {b.stemRadius * 200f:0} cm across.", _small);
            GUILayout.Label("<b>Layers</b>", _label);
            GUILayout.Label($"• Roots {b.roots.mass:0} kg ({t.variant.dna?.roots.name})\n• Bark {b.bark.mass:0} kg ({t.variant.dna?.bark.name})\n• Leaves {b.leaves.mass:0} kg ({t.variant.dna?.leaves.name})", _small);
            GUILayout.Label($"Body cost {b.cost:0}, upkeep {b.energyUpkeep:0.0}/day, water {b.waterUpkeep:0.0}/day.", _small);
            var g = t.variant.dna?.genome;
            if (g != null)
                GUILayout.Label($"Shape genes: height {g.height:0.0} m, trunk {g.trunkRadius:0.00} m, {g.branchCount} branches at {g.branchAngle:0}°, {g.rootCount} roots {g.rootLength:0.0} m long. " +
                                $"Offspring land up to {g.seedDispersal:0.0} m away, thorns {g.thorns * 100f:0}%, leaf toxin {g.leafToxin * 100f:0}%.", _small);
        }

        void TreeTrialsTab(SimTree t, EvolutionSim sim)
        {
            GUILayout.Label("<b>Trials</b>", _label);
            GUILayout.Label("Trees have no joints and no muscle: in the gait trials all 10 tree variants stayed exactly where they were (0.00 m in 10 s). " +
                            "Their 'trials' are the measurements below, made once per variant and life stage.", _small);
            var v = t.variant;
            var a = v.Body(LifeStage.Adult);
            GUILayout.Label($"Adult: {a.height:0.0} m tall; the trunk buckles above {sim.CriticalHeight(t):0.0} m at its current strength. " +
                            $"Frost resistance {v.stats.frostResist * 100f:0}%, poison resistance {v.stats.toxinResist:0.00}. Adulthood lasts {v.stats.elderAge / EvolutionSim.DaysPerYear:0.0} years.", _small);
        }

        void TreeFamilyTab(SimTree t, EvolutionSim sim)
        {
            var v = t.variant;
            GUILayout.Label($"Line <b>{v.line.name}</b>: {v.line.alive} alive, {v.line.totalBorn} ever, {v.line.variantCount} variants, generation up to {v.line.maxGeneration}.", _small);
            if (t.parentId >= 0)
            {
                var parent = sim.trees.Find(x => x.id == t.parentId);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Parent tree: #{t.parentId}" + (parent != null ? $" ({parent.variant.name}, {parent.stage})" : " (dead)"), _small);
                if (parent != null && GUILayout.Button("Select", _button, GUILayout.Width(56))) _run.Selected = parent;
                GUILayout.EndHorizontal();
            }
            else GUILayout.Label("Parent tree: none known (a founder or planted by the player).", _small);
            var kids = sim.trees.Where(x => x.parentId == t.id).ToList();
            GUILayout.Label($"<b>Its offspring alive</b>: {kids.Count} ({t.reproductions} times it made offspring)", _label);
            for (int i = 0; i < kids.Count && i < 6; i++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"#{kids[i].id} {kids[i].variant.name}, {kids[i].stage}", _small);
                if (GUILayout.Button("Select", _button, GUILayout.Width(56))) _run.Selected = kids[i];
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("<b>Variant ancestry</b> (newest first)", _label);
            var a = v;
            for (int i = 0; i < 8 && a != null; i++, a = a.parent)
                GUILayout.Label($"<b>{a.name}</b> ({(a.alive > 0 ? $"{a.alive} alive" : "died out")}, {a.totalBorn} ever): {Short(a.mutation, 140)}", _small);
        }

        void TreeHistoryTab(SimTree t, EvolutionSim sim)
        {
            GUILayout.Label("<b>Its life</b>", _label);
            string[] stages = { "sprouted (baby)", "became an adolescent", "became an adult", "became an elder" };
            for (int s = 0; s < 4; s++)
                if (!float.IsNaN(t.stageDays[s])) GUILayout.Label($"Year {t.stageDays[s] / EvolutionSim.DaysPerYear:0.0}: {stages[s]}", _small);
            GUILayout.Label($"Age {t.age / EvolutionSim.DaysPerYear:0.0} years. Made offspring {t.reproductions} times. Grazers took {t.grazed * 100f:0}% health in all.", _small);
            var dmg = new List<string>();
            for (int k = 0; k < t.recentDamage.Length; k++) if (t.recentDamage[k] > 0.001f) dmg.Add($"{(DeathCause)k} {t.recentDamage[k] * 100f:0}%");
            if (dmg.Count > 0) GUILayout.Label("Recent damage: " + string.Join(", ", dmg), _small);
        }

        // ---------------- Skin colour (roadmap step 122) ----------------

        /// <summary>"; dark green skin, matches the ground 80% (seen at ×0.55 the distance)".</summary>
        public static string SkinNote(Creatures.Creature c, Creatures.CreaturePopulation pop)
        {
            var p = c.form.plan;
            string name = ColourName(p.skinHue, p.skinShade);
            if (p.camouflage <= 0f) return $"; {name} skin";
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
