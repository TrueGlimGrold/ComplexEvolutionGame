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
            var s = new SimSettings { creatureArrivalYear = 2f, creatureArrivalMinTrees = 0, initialCreatures = 20, skinColour = false };
            var sim = new EvolutionSim(s, new Evolution.Tree.TreeGenome(), assets.roots, assets.bark, assets.leaves, 12);
            sim.creatures = new CreaturePopulation(sim, CreatureForm.CreateDefault(), 12);
            for (int d = 0; d < 12 * 360; d++) sim.Advance(1f);
            var pop = sim.creatures;
            Check(pop.arrived && pop.creatures.Count > 0 && sim.trees.Count > 0, $"a 12-year world to work with: {sim.trees.Count} trees, {pop.creatures.Count} creatures");

            // ---- 118: seed strings ----
            var form = pop.creatures.GroupBy(c => c.form).OrderByDescending(g => g.Count()).First().Key;
            string seed = SeedString.Export(form);
            bool ok = SeedString.TryImport(seed, out CreatureForm back, out string err);
            string worst = null;
            Check(ok && seed.StartsWith(SeedString.CreaturePrefix) && ShortGenes.Close(CreatureGenome.Flatten(form), CreatureGenome.Flatten(back), out worst),
                  $"a creature's seed string ({seed.Length} characters) imports to the same genes, rounded to 1.5%{(ok ? (worst != null ? ": " + worst : "") : ": " + err)}");
            Check(Mathf.Abs(back.body.mass - form.body.mass) <= 0.05f * form.body.mass, $"the imported creature has nearly the same body ({back.body.mass:0.##} kg vs {form.body.mass:0.##})");
            Check(SeedString.Export(CreatureForm.CreateDefault()).Length <= 20, $"an unchanged founder's string is short ({SeedString.Export(CreatureForm.CreateDefault())})");
            {
                // An old exact string (EVO-C1, before 2026-12-07) still imports.
                var raw = System.Text.Encoding.UTF8.GetBytes("Gut|Muscle|Skin||0:");
                var ms = new System.IO.MemoryStream();
                using (var z = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
                string old = "EVO-C1:" + System.Convert.ToBase64String(ms.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                Check(SeedString.TryImport(old, out CreatureForm oldForm, out err) && oldForm != null, $"an old EVO-C1 string still imports {err}");
            }
            var variant = sim.variants.Where(v => v.alive > 0).OrderByDescending(v => v.alive).First();
            string tseed = SeedString.Export(variant.dna, variant.name);
            ok = SeedString.TryImport(tseed, out Evolution.Sim.TreeDNA tback, out err);
            Check(ok && ShortGenes.Close(TreeSeedGenome.Flatten(variant.dna), TreeSeedGenome.Flatten(tback), out worst), $"a tree's seed string ({tseed.Length} characters) imports to the same genes, rounded {worst}");
            Check(!SeedString.TryImport("EVO-C2:not-a-real-seed", out CreatureForm _, out err) && !string.IsNullOrEmpty(err), $"a broken seed string is refused with a reason ({err})");
            Check(!SeedString.TryImport(tseed, out CreatureForm _, out err), "a tree seed string is not taken as a creature");

            var centre = sim.trees[sim.trees.Count / 2].pos;

            // ---- 115: the designer's body, its trials and placing it ----
            var plan = pop.founder.plan.Clone();
            plan.limbs.Add(new LimbDef { position = 0.5f, parts = 2, length = 0.25f });
            plan.weapons.Add(new WeaponDef { kind = WeaponKind.Spike, length = 0.6f });
            plan.eyeSize = 0.2f;
            var src = pop.founder;
            var design = CreatureForm.Create(plan, src.gut, src.muscle, src.skin, src.brain, false, src.bone, src.cartilage, src.fat, src.chitin);
            design.genome = CreatureGenome.Of(design, src.genome.baseSeed);
            design.name = "Designed";
            var q = new TrialQueue();
            RaceResult race = null;
            bool attacked = false;
            q.Enqueue(new GaitTrial(design, GaitLab.FreshVariants(design.GaitJoints, new System.Random(3)), "player design", false, (res, c) => { race = res; design.gait = res?.winner; }));
            q.Enqueue(new AttackTrial(design, 77, (res, c) => { if (res != null) design.attacks = res; attacked = true; }));
            q.RunAll();
            Check(race != null && design.gait != null && race.distances.Length == 10, $"the designed body (legs, a spike) runs its gait race: best walk {design.gait?.raceDistance:0.00} m in 10 s");
            Check(attacked && design.attacks?.Best != null, $"…and its attack trial: {design.attacks?.Best?.Describe()}");
            int formsBefore = pop.forms.Count;
            var placed = pop.Place(design, centre + new Vector2(3f, 3f), 5, true);
            Check(placed.Count == 5 && pop.forms.Contains(design) && pop.forms.Count == formsBefore + 1 && design.alive == 5 && !design.gaitPending,
                  $"placing it adds a new form with 5 creatures that walk with their own race's winner (placed {placed.Count}, forms +{pop.forms.Count - formsBefore}, alive {design.alive}, pending {design.gaitPending})");
            Check(placed.All(c => c.history != null && c.history[0].what == LifeEvent.Placed && c.motherId < 0), "placed creatures know they were placed (no parents)");
            var undesigned = CreatureForm.Create(plan, src.gut, src.muscle, src.skin, src.brain, false, src.bone, src.cartilage, src.fat, src.chitin);
            undesigned.genome = CreatureGenome.Of(undesigned, src.genome.baseSeed);
            undesigned.plan.toxin = 0.3f; undesigned.Rebuild(); undesigned.UpdateGenome();
            int pendingBefore = pop.trials.Pending;
            pop.Place(undesigned, centre, 2, false);
            Check(undesigned.gaitPending && pop.trials.Pending >= pendingBefore + 2, "a body placed without trials queues its gait race and attack trial");
            var treeDna = variant.dna.Clone();
            treeDna.genome.height *= 1.3f;
            int lines0 = sim.lines.Count;
            int planted = sim.PlantDesigned(treeDna, centre, 6);
            Check(planted > 0 && sim.lines.Count == lines0 + 1 && sim.lines[sim.lines.Count - 1].alive == planted, $"a designed tree starts a new line ({planted} planted)");

            // ---- 112: family and history ----
            for (int d = 0; d < 6 * 360; d++) sim.Advance(1f);
            var kid = pop.creatures.FirstOrDefault(c => c.motherId >= 0);
            Check(kid != null && kid.history != null && kid.history[0].what == LifeEvent.Born && kid.history[0].otherId == kid.motherId,
                  "babies know their mother, and their diary starts with their birth");
            var mum = kid != null ? pop.Find(kid.motherId) : null;
            Check(mum == null || mum.history.Any(e => e.what == LifeEvent.GaveBirth), $"mothers' diaries record their litters (mother alive: {mum != null}; {string.Join(" / ", mum?.history?.Select(CreatureHistory.Describe) ?? new string[0])})");
            Check(pop.creatures.All(c => c.history == null || c.history.Count <= CreatureHistory.Cap), "diaries stay short");
            Check(sim.trees.Any(t => t.parentId >= 0) && sim.trees.All(t => !float.IsNaN(t.stageDays[(int)t.stage])), "trees know their parent tree and when they reached their stage");

            // ---- 114: graphs ----
            var h = sim.history;
            int years = Mathf.FloorToInt(sim.Years);
            Check(h.treeTraits.Count == SimHistory.TreeTraitNames.Length && h.treeTraits[0].values.Count >= years - 1, $"tree traits recorded every year ({h.treeTraits[0].values.Count} years)");
            Check(h.creatureTraits.Count == SimHistory.CreatureTraitNames.Length && h.creatureTraits[0].values.Count > 0 && h.creatureTraits[0].values.All(v => v > 0f),
                  $"creature traits recorded once they arrived ({h.creatureTraits[0].values.Count} years of mass, now {h.creatureTraits[0].values.Last():0.#} kg)");
            Check(h.species.Count > 0 && h.species.All(x => x.counts.Count > 0), $"a population line for every species seen ({h.species.Count})");

            // ---- 117: saving and loading whole worlds ----
            string name = "phase11-test";
            string path = PopulationFile.PathFor(name);
            PopulationFile.Save(sim, path, d => { d.hasView = true; d.viewTarget = new Vector3(1, 2, 3); d.yearsPerSecond = 0.5f; });
            var info = PopulationFile.Info(name);
            Check(info != null && info.trees == sim.trees.Count && info.creatures == pop.creatures.Count && Mathf.Abs(info.year - sim.Years) < 0.01f,
                  "saving writes a short description for the load list");
            var data = PopulationFile.Read(path);
            var loaded = EvolutionSim.FromSave(data, new SimSettings());
            Check(loaded.trees.Count == sim.trees.Count && loaded.creatures.creatures.Count == pop.creatures.Count, "the loaded world has the same trees and creatures");
            Check(loaded.history.treeTraits[0].values.Count == h.treeTraits[0].values.Count && loaded.history.species.Count == h.species.Count, "…the graphs' history");
            Check(data.hasView && data.viewTarget == new Vector3(1, 2, 3) && Mathf.Approximately(data.yearsPerSecond, 0.5f), "…the camera view and the speed");
            var lk = loaded.creatures.creatures.FirstOrDefault(c => c.id == kid?.id);
            Check(kid == null || kid.dead || (lk != null && lk.motherId == kid.motherId && Mathf.Abs(lk.bornDay - kid.bornDay) < 1e-3f), "…and every creature's parents and birthday");
            Check(loaded.trees.All(t => !float.IsNaN(t.stageDays[(int)t.stage])), "…and the trees' stage dates");
            for (int d = 0; d < 60; d++) loaded.Advance(1f);
            Check(loaded.trees.Count > 0, "the loaded world runs on");
            Check(PopulationFile.List().Contains(name), "the save shows in the list");
            PopulationFile.Delete(name);
            Check(!File.Exists(path) && PopulationFile.Info(name) == null, "deleting removes the save and its description");

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
