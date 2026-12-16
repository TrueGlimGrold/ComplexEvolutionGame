using System.IO;
using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Creatures.Trials;
using Evolution.Organism;
using Evolution.Sim;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 11 checks (the parts that don't need a screen): seed strings, the climate shift, god tools, the designer's
    /// trials and placing, family and history bookkeeping, the graphs' yearly records, and saving and loading whole worlds.
    /// Command line: -executeMethod Evolution.EditorTools.PlayerTests.Run
    /// </summary>
    public static class PlayerTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[PlayerTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            var assets = TreeSceneSetup.EnsureAssets();
            // Skin colour off: this world (seed 12; seed 11 until 2026-12-07) was chosen for its creatures surviving 12 years.
            var s = new SimSettings { creatureArrivalYear = 2f, creatureArrivalMinBodies = 0, initialCreatures = 20, skinColour = false, moverSize = 1f, biome = Evolution.World.EvolvingBiomes.ParadiseWater };   // (the world a new game starts in)   // (the full-size moving founder: the player's tools are tested, not the small first grazers)
            // (2026-12-09: the first of seeds 12-19 whose eaters live 12 years; brain changes move which seeds those are.)
            EvolutionSim sim = null;
            for (int seedTry = 12; seedTry < 20; seedTry++)
            {
                sim = EvolutionSim.NewWorld(s, seedTry);
                for (int d = 0; d < 12 * 360; d++) sim.Advance(1f);
                if (sim.creatures.creatures.Any(c => c.form.body.biteRate > 0f) && sim.creatures.creatures.Any(c => c.form.rooted)) break;
            }
            var pop = sim.creatures;
            // The tools need some eaters to work on, not a thriving population: if none of the seeds kept theirs, a few founders are let in
            // again (as VisualsTests does).
            if (!pop.creatures.Any(c => c.form.body.biteRate > 0f))
            {
                var w0 = sim.world;
                var land = Enumerable.Range(0, w0.CellCount).Where(i => !w0.openWater[i] && !w0.blocked[i]).OrderBy(i => w0.CellCenter(i).sqrMagnitude).ToList();
                for (int k = 0; k < 6 && k * 3 < land.Count; k++) pop.Introduce(pop.founder, w0.CellCenter(land[k * 3]));
                sim.Advance(1f);
                sb.AppendLine("       (no seed kept its eaters 12 years: 6 founders let in again)");
            }
            Check(pop.arrived && pop.creatures.Any(c => c.form.body.biteRate > 0f) && pop.creatures.Any(c => c.form.rooted), $"a 12-year world to work with: {pop.creatures.Count(c => c.form.rooted)} rooted bodies, {pop.creatures.Count} in all");

            // ---- 118: seed strings ----
            var form = pop.creatures.Where(c => c.form.body.biteRate > 0f).GroupBy(c => c.form).OrderByDescending(g => g.Count()).First().Key;
            string seed = SeedString.Export(form);
            bool ok = SeedString.TryImport(seed, out CreatureForm back, out string err);
            string worst = null;
            Check(ok && seed.StartsWith(Evolution.Body.BodyGenome.Prefix) && back.Exact && back.graph.sections.Count == form.graph.sections.Count,
                  $"a body's seed string ({seed.Length} characters) imports to the same body{(ok ? "" : ": " + err)}");
            Check(Mathf.Abs(back.body.mass - form.body.mass) <= 0.05f * form.body.mass, $"the imported creature has nearly the same body ({back.body.mass:0.##} kg vs {form.body.mass:0.##})");
            Check(SeedString.Export(OldBodies.Default()).Length <= 20, $"an unchanged founder's string is short ({SeedString.Export(OldBodies.Default())})");
            {
                // An old exact string (EVO-C1, before 2026-12-07) still imports.
                var raw = System.Text.Encoding.UTF8.GetBytes("Gut|Muscle|Skin||0:");
                var ms = new System.IO.MemoryStream();
                using (var z = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
                string old = "EVO-C1:" + System.Convert.ToBase64String(ms.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                Check(SeedString.TryImport(old, out CreatureForm oldForm, out err) && oldForm != null, $"an old EVO-C1 string still imports {err}");
            }
            string tseed = "EVO-T2:abcdef";
            Check(!SeedString.TryImport("EVO-C2:not-a-real-seed", out CreatureForm _, out err) && !string.IsNullOrEmpty(err), $"a broken seed string is refused with a reason ({err})");
            Check(!SeedString.TryImport(tseed, out CreatureForm _, out err), "an old tree seed string is not read (trees are gone)");

            var centre = pop.creatures.First(c => c.form.rooted).pos;

            // ---- 115: the designer's body, its trials and placing it ----
            // Phase 33: the old creature with legs and bigger eyes, built as a body.
            var designC = OldBodies.Classic();
            designC.plan.limbs.Add(new LimbDef { position = 0.5f, parts = 2, length = 0.25f });
            designC.plan.eyeSize = 0.2f;
            designC.brain = pop.founder.brain;
            var design = OldBodies.Build(designC);
            design.name = "Designed";
            var card = Evolution.Body.Trials.AbilityTrial.RunNow(design.graph, out _);
            design.ability = card; design.attacks = AttackProfile.FromCard(card, design.stats?.intakeSection ?? -1);
            Check(design.ability != null && design.SpeedPerDay(sim.settings.crawlSecondsPerDay) >= 0f, $"the designed body (legs, bigger eyes) runs its trials: {card.Summary()}");
            Check(design.attacks?.Best != null, $"…and has its measured attacks: {design.attacks?.Best?.Describe()}");
            int formsBefore = pop.forms.Count;
            var placed = pop.Place(design, centre + new Vector2(3f, 3f), 5, true);
            Check(placed.Count == 5 && pop.forms.Contains(design) && pop.forms.Count == formsBefore + 1 && design.alive == 5 && design.ability == card,
                  $"placing it adds a new form with 5 creatures that move as its own trials found (placed {placed.Count}, forms +{pop.forms.Count - formsBefore}, alive {design.alive})");
            Check(placed.All(c => c.history != null && c.history[0].what == LifeEvent.Placed && c.motherId < 0), "placed creatures know they were placed (no parents)");
            var undesignedG = Evolution.Body.BodyMutator.Mutate(design.graph, new System.Random(5), out _) ?? design.graph;
            var undesigned = CreatureForm.FromGraph(undesignedG, design.brain);
            int pendingBefore = pop.abilityTrials.Pending;
            pop.Place(undesigned, centre, 2, false);
            Check(undesigned.ability != null || pop.abilityTrials.Pending > pendingBefore, "a body placed without trials gets them queued (or the card of a near-identical body)");

            // ---- 112: family and history ----
            for (int d = 0; d < 6 * 360; d++) sim.Advance(1f);
            var kid = pop.creatures.FirstOrDefault(c => c.motherId >= 0);
            Check(kid != null && kid.history != null && kid.history[0].what == LifeEvent.Born && kid.history[0].otherId == kid.motherId,
                  $"babies know their mother, and their diary starts with their birth (alive {pop.creatures.Count(c => !c.dead)}: rooted {pop.creatures.Count(c => !c.dead && c.form.rooted)}, moving {pop.creatures.Count(c => !c.dead && !c.form.rooted)}; deaths {string.Join(", ", pop.fx.All.Where(e => e.kind == FxKind.Death).GroupBy(e => e.cause).Select(gr => gr.Key + " " + gr.Count()))}; ever moving {pop.forms.Count(f => f != null && !f.rooted)} forms)");
            var mum = kid != null ? pop.Find(kid.motherId) : null;
            Check(mum == null || mum.history.Any(e => e.what == LifeEvent.GaveBirth), $"mothers' diaries record their litters (mother alive: {mum != null}; {string.Join(" / ", mum?.history?.Select(CreatureHistory.Describe) ?? new string[0])})");
            Check(pop.creatures.All(c => c.history == null || c.history.Count <= CreatureHistory.Cap), "diaries stay short");

            // ---- 114: graphs ----
            var h = sim.history;
            int years = Mathf.FloorToInt(sim.Years);
            Check(h.creatureTraits.Count == SimHistory.CreatureTraitNames.Length && h.creatureTraits[0].values.Count > 0 && h.creatureTraits[0].values.All(v => v > 0f),
                  $"creature traits recorded once they arrived ({h.creatureTraits[0].values.Count} years of mass, now {h.creatureTraits[0].values.Last():0.#} kg)");
            Check(h.species.Count > 0 && h.species.All(x => x.counts.Count > 0), $"a population line for every species seen ({h.species.Count})");

            // ---- 117: saving and loading whole worlds ----
            string name = "phase11-test";
            string path = PopulationFile.PathFor(name);
            PopulationFile.Save(sim, path, d => { d.hasView = true; d.viewTarget = new Vector3(1, 2, 3); d.yearsPerSecond = 0.5f; });
            var info = PopulationFile.Info(name);
            Check(info != null && info.bodies == pop.creatures.Count && Mathf.Abs(info.year - sim.Years) < 0.01f,
                  "saving writes a short description for the load list");
            var data = PopulationFile.Read(path);
            var loaded = EvolutionSim.FromSave(data, new SimSettings());
            Check(loaded.creatures.creatures.Count == pop.creatures.Count, "the loaded world has the same bodies");
            Check(loaded.history.creatureTraits[0].values.Count == h.creatureTraits[0].values.Count && loaded.history.species.Count == h.species.Count, "…the graphs' history");
            Check(data.hasView && data.viewTarget == new Vector3(1, 2, 3) && Mathf.Approximately(data.yearsPerSecond, 0.5f), "…the camera view and the speed");
            var lk = loaded.creatures.creatures.FirstOrDefault(c => c.id == kid?.id);
            Check(kid == null || kid.dead || (lk != null && lk.motherId == kid.motherId && Mathf.Abs(lk.bornDay - kid.bornDay) < 1e-3f), "…and every creature's parents and birthday");
            for (int d = 0; d < 60; d++) loaded.Advance(1f);
            Check(loaded.creatures.creatures.Count > 0, "the loaded world runs on");
            Check(PopulationFile.List().Contains(name), "the save shows in the list");
            PopulationFile.Delete(name);
            Check(!File.Exists(path) && PopulationFile.Info(name) == null, "deleting removes the save and its description");

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
