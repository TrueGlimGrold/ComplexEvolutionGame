using System.Linq;
using System.Text;
using Evolution.Body;
using Evolution.Creatures;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Creatures on their exact bodies (designer tool 3, step 1): the default creature is the same in both models, a designed
    /// body keeps its shape in the sim, it moves as its trials found, its offspring are body-graph mutations, and it saves.
    /// </summary>
    public static class ExactBodyTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[ExactBodyTests]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            // The default creature is the same in both models.
            var classicC = OldBodies.Classic();   // Phase 33: the old creature, only ever converted
            var classic = classicC.Build();
            var exact = CreatureForm.FromLegacy(classicC);
            bool Near(float a, float b) => Mathf.Abs(a - b) <= 0.01f * Mathf.Max(Mathf.Abs(a), Mathf.Abs(b)) + 1e-6f;
            Check(exact.Exact && Near(exact.body.mass, classic.mass) && Near(exact.body.cost, classic.cost) && Near(exact.body.energyUpkeep, classic.energyUpkeep),
                  $"the default creature weighs, costs and burns the same on its exact body ({exact.body.mass:0.0} vs {classic.mass:0.0} kg, upkeep {exact.body.energyUpkeep:0.00} vs {classic.energyUpkeep:0.00})");


            // A designed body keeps its own shape: a four-legged body is not squeezed into the worm model.
            var quad = BodyEditing.BodyEditSession.FourLegs();
            var qf = CreatureForm.FromGraph(quad);
            Check(qf.graph.sections.Count == quad.sections.Count && qf.graph != quad, $"a designed four-legged body runs with all its {quad.sections.Count} sections (a copy, not the editor's)");
            var qm = BodyMeasure.Measure(quad);
            Check(qf.body.mass > 0f && Mathf.Abs(qf.body.mass / qm.mass - exact.body.mass / BodyMeasure.Measure(exact.graph).mass) < 1e-3f, $"its mass is measured from its exact body ({qf.body.mass:0.0} kg)");

            // A whole world on exact bodies: moves, breeds, mutates as body graphs, saves and loads.
            {
                var (sim, _) = VisualsTests.World(4, 20, s => { s.creatureMutationChance = 0.5f; s.maxCreatures = TestWorld.MaxBodies; });
                var pop = sim.creatures;
                Check(pop.founder.Exact && pop.founder.ability != null, "the moving founder runs on its body graph: a trial card");
                Check(pop.founder.SpeedPerDay(sim.settings.crawlSecondsPerDay) > 0.1f, $"and walks ({pop.founder.SpeedPerDay(sim.settings.crawlSecondsPerDay):0.0} m/day)");
                var mutants = pop.forms.Where(f => f != pop.founder && f != pop.rootedFounder).ToList();
                Check(mutants.Count > 0 && mutants.All(f => f.Exact), $"its offspring forms are exact bodies too ({mutants.Count} forms)");
                var changed = mutants.FirstOrDefault(f => f.parent != null && BodyGenome.Of(f.graph).genes.Hash() != BodyGenome.Of(f.parent.graph).genes.Hash());
                Check(changed != null, $"and their bodies change by body-graph mutations ({changed?.mutation})");
                sb.AppendLine($"  20 years, seed 4: {pop.creatures.Count} creatures, {pop.forms.Count} forms, {pop.species.Count} species");
                string path = PopulationFile.PathFor("exact-body-test");
                PopulationFile.Save(sim, path, null);
                var loaded = EvolutionSim.FromSave(PopulationFile.Read(path), new SimSettings());
                PopulationFile.Delete("exact-body-test");
                bool same = loaded.creatures.forms.Count == pop.forms.Count && loaded.creatures.forms.Where(f => f.Exact).Count() == pop.forms.Count(f => f.Exact);
                var lf = loaded.creatures.forms.FirstOrDefault(f => f.id == (changed ?? pop.founder).id);
                same &= lf != null && lf.Exact && BodyGenome.Of(lf.graph).genes.Hash() == BodyGenome.Of((changed ?? pop.founder).graph).genes.Hash();
                Check(same, "a saved world keeps every exact body");
                for (int d = 0; d < 30; d++) loaded.Advance(1f);
                Check(loaded.creatures.creatures.Count > 0 || pop.creatures.Count == 0, "and runs on after loading");
            }

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }

    }
}
