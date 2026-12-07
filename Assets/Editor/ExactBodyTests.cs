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

            // Calibration: the classic founder's gait race against the exact founder's trial card (several seeds).
            float speedRatio = 0f, costRatio = 0f; int n = 0;
            foreach (int seed in new[] { 1, 2, 3, 4 })
            {
                var (sim, _) = VisualsTests.World(seed, 0, s => s.exactBodies = false);
                var f = sim.creatures.founder;
                var card = f.ability;
                if (f.gait == null || card == null) continue;
                float walk = card.walk > 0f ? card.walk : card.run, cost = card.walkCostPerMetre > 0f ? card.walkCostPerMetre : card.runCostPerMetre;
                sb.AppendLine($"  seed {seed}: gait {f.gait.Speed:0.0000} m/s, work {f.gait.workPerMetre:0.000}/m; card walk {walk:0.0000} m/s, cost {cost:0.000}/m");
                if (walk > 0f) { speedRatio += f.gait.Speed / walk; costRatio += cost > 0f ? f.gait.workPerMetre / cost : 1f; n++; }
            }
            if (n > 0) sb.AppendLine($"  calibration: ExactSpeedScale = {speedRatio / n:0.0000}, ExactCostScale = {costRatio / n:0.0000} (now {CreatureForm.ExactSpeedScale}, {CreatureForm.ExactCostScale})");

            // The default creature is the same in both models.
            var classic = CreatureForm.CreateDefault();
            var exact = CreatureForm.FromGraph(BodyConvert.FromCreature(classic), classic.brain);
            bool Near(float a, float b) => Mathf.Abs(a - b) <= 0.01f * Mathf.Max(Mathf.Abs(a), Mathf.Abs(b)) + 1e-6f;
            Check(exact.Exact && Near(exact.body.mass, classic.body.mass) && Near(exact.body.cost, classic.body.cost) && Near(exact.body.energyUpkeep, classic.body.energyUpkeep),
                  $"the default creature weighs, costs and burns the same on its exact body ({exact.body.mass:0.0} vs {classic.body.mass:0.0} kg, upkeep {exact.body.energyUpkeep:0.00} vs {classic.body.energyUpkeep:0.00})");

            {
                var a = classic.body; var b = exact.body;
                sb.AppendLine($"  classic vs exact: bite {a.biteRate:0.000}/{b.biteRate:0.000}, digest {a.digestEfficiency:0.000}/{b.digestEfficiency:0.000}, moveCost {a.moveCostPerMetre:0.000}/{b.moveCostPerMetre:0.000}, endurance {a.endurance:0.000}/{b.endurance:0.000}, reach {a.reach:0.000}/{b.reach:0.000}, stride {a.stride:0.000}/{b.stride:0.000}, lifespan {a.lifespanDays:0}/{b.lifespanDays:0}, warmth {a.warmthRaw:0.000}/{b.warmthRaw:0.000}, fat {a.fatReserve:0.000}/{b.fatReserve:0.000}");
                sb.AppendLine("  needs classic: " + string.Join(", ", classic.dailyNeeds.Select(x => x.ToString("0.0000"))));
                sb.AppendLine("  needs exact:   " + string.Join(", ", exact.dailyNeeds.Select(x => x.ToString("0.0000"))));
                sb.AppendLine("  absorb classic: " + string.Join(", ", classic.absorption.Select(x => x.ToString("0.00"))) + " | exact: " + string.Join(", ", exact.absorption.Select(x => x.ToString("0.00"))));
                sb.AppendLine($"  plan classic: L {classic.plan.length:0.00} R {classic.plan.radius:0.000} gut {classic.plan.gutFraction:0.00} muscle {classic.plan.muscleFraction:0.00} joints {classic.plan.joints.Count} limbs {classic.plan.limbs.Count} mouth {classic.plan.mouthOpening:0.00}/{classic.plan.mouthSharpness:0.00} eyes {classic.plan.eyeSize:0.00} nose {classic.plan.noseSize:0.00} heart {classic.plan.heartSize:0.00}");
                sb.AppendLine($"  plan exact:   L {exact.plan.length:0.00} R {exact.plan.radius:0.000} gut {exact.plan.gutFraction:0.00} muscle {exact.plan.muscleFraction:0.00} joints {exact.plan.joints.Count} limbs {exact.plan.limbs.Count} mouth {exact.plan.mouthOpening:0.00}/{exact.plan.mouthSharpness:0.00} eyes {exact.plan.eyeSize:0.00} nose {exact.plan.noseSize:0.00} heart {exact.plan.heartSize:0.00}");
            }
            {
                var (cs, _) = VisualsTests.World(4, 20, s => s.exactBodies = false);
                sb.AppendLine($"  classic 20 years, seed 4: {cs.creatures.creatures.Count} creatures, {cs.creatures.forms.Count} forms; founder {cs.creatures.founder.SpeedPerDay(cs.settings.crawlSecondsPerDay):0.0} m/day");
            }

            // A designed body keeps its own shape: a four-legged body is not squeezed into the worm model.
            var quad = BodyEditing.BodyEditSession.FourLegs();
            var qf = CreatureForm.FromGraph(quad);
            Check(qf.graph.sections.Count == quad.sections.Count && qf.graph != quad, $"a designed four-legged body runs with all its {quad.sections.Count} sections (a copy, not the editor's)");
            var qm = BodyMeasure.Measure(quad);
            Check(qf.body.mass > 0f && Mathf.Abs(qf.body.mass / qm.mass - exact.body.mass / BodyMeasure.Measure(exact.graph).mass) < 1e-3f, $"its mass is measured from its exact body ({qf.body.mass:0.0} kg)");

            // A whole world on exact bodies: moves, breeds, mutates as body graphs, saves and loads.
            {
                var (sim, _) = VisualsTests.World(4, 20, s => { s.exactBodies = true; s.creatureMutationChance = 0.5f; });
                var pop = sim.creatures;
                Check(pop.founder.Exact && pop.founder.gait == null && pop.founder.ability != null, "with exact bodies on, the founder runs on its body graph: a trial card and no worm gait");
                Check(pop.founder.SpeedPerDay(sim.settings.crawlSecondsPerDay) > 0.1f, $"and walks ({pop.founder.SpeedPerDay(sim.settings.crawlSecondsPerDay):0.0} m/day)");
                var mutants = pop.forms.Where(f => f != pop.founder).ToList();
                Check(mutants.Count > 0 && mutants.All(f => f.Exact), $"its offspring forms are exact bodies too ({mutants.Count} forms)");
                var changed = mutants.FirstOrDefault(f => BodyGenome.Of(f.graph).genes.Hash() != BodyGenome.Of(pop.founder.graph).genes.Hash());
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
