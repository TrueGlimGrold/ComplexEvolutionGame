using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Organism;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 9 checks: mixing two parents' genomes, genome distance and compatibility, finding a mate with the senses,
    /// life stages and growth, parental investment, species splits and extinctions, the species family tree, biodiversity
    /// metrics, and saving all of it. Command line: -executeMethod Evolution.EditorTools.ReproductionTests.Run
    /// </summary>
    public static class ReproductionTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[ReproductionTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            var assets = TreeSceneSetup.EnsureAssets();
            var s = new Evolution.Sim.SimSettings { creatureArrivalYear = 1f, creatureArrivalMinBodies = 0, initialCreatures = 4 };
            var sim = new Evolution.Sim.EvolutionSim(s, 4);
            sim.creatures = new CreaturePopulation(sim, CreatureForm.CreateDefault(), 4);
            for (int d = 0; d < 400 && sim.creatures.creatures.Count == 0; d++) sim.Advance(1f);
            var pop = sim.creatures;
            var founder = pop.founder;
            var rng = new System.Random(9);

            // ---- 92: genome distance ----
            CreatureForm Mutant(CreatureForm from, int mutations)
            {
                if (from.Exact)
                {
                    // Phase 19: an exact body mutates as a body graph (as births do), and its brain as always.
                    var g = from.graph; var brain = from.brain.Clone();
                    for (int i = 0; i < mutations; i++)
                    {
                        g = Evolution.Body.BodyMutator.Mutate(g, rng, out _) ?? g;
                        brain.Mutate(rng, s.brainMutationStrength, s.brainNeuronMutationChance, s.brainMaxNeurons);
                    }
                    return CreatureForm.FromGraph(g, brain);
                }
                var f = from.CloneDNA();
                for (int i = 0; i < mutations; i++)
                {
                    CreatureTraits.Mutate(f, rng, s.creatureMutationStrength);
                    f.brain.Mutate(rng, s.brainMutationStrength, s.brainNeuronMutationChance, s.brainMaxNeurons);
                }
                f.Rebuild();
                f.UpdateGenome();
                return f;
            }
            var gF = CreatureGenome.Flatten(founder);
            float one = 0f;
            for (int i = 0; i < 40; i++) one += Genetics.Distance(gF, CreatureGenome.Flatten(Mutant(founder, 1)));
            one /= 40f;
            var far = Mutant(founder, 14);
            float dFar = Genetics.Distance(gF, CreatureGenome.Flatten(far));
            Check(Genetics.Distance(gF, gF) == 0f, "a genome is 0 away from itself");
            Check(one > 0.5f && one < 5f, $"one mutation (body + brain) moves a genome about {one:0.0} units");
            Check(dFar > s.speciesDistance, $"14 mutations move it {dFar:0.0} units, beyond the species distance ({s.speciesDistance:0.#})");
            Check(Mathf.Abs(Genetics.Distance(gF, CreatureGenome.Flatten(far)) - Genetics.Distance(CreatureGenome.Flatten(far), gF)) < 1e-4f, "distance is symmetric");

            // ---- 162: no crossing of genes any more ----
            Check(typeof(Genetics).GetMethod("Cross") == null, "there is no gene crossing (Genetics.Cross is gone): reproduction is asexual");

            // ---- clear the stage: only test creatures from here ----
            foreach (var c in pop.creatures) c.dead = true;
            sim.Advance(0.01f);
            sim.carcasses.Clear();
            var spot = Vector2.zero;
            void Feed(Creature c) { c.energy = c.form.body.cost * 4f; c.health = 1f; for (int i = 0; i < c.stores.Length; i++) c.stores[i] = c.form.storeCapacity[i]; }
            void Hold(params Creature[] cs) { foreach (var c in cs) if (!c.dead) { c.decisionTimer = 10f; c.health = 1f; } }

            // ---- 162: asexual reproduction, one offspring at a time ----
            var mate1 = founder.CloneDNA(); mate1.plan.toxin = 0.3f; mate1.plan.eyeSize = 0.16f; mate1.plan.birthSize = 0.3f; mate1.Rebuild(); mate1.UpdateGenome();
            Check(pop.Compatible(founder, mate1) && !pop.Compatible(founder, far), $"close genomes count as one species (distance {pop.Distance(founder, mate1):0.0}), distant ones don't ({pop.Distance(founder, far):0.0})");
            {
                var parent = pop.Introduce(founder, spot);
                var hungry = pop.Introduce(founder, spot + new Vector2(6f, 0f));
                hungry.energy = 0.1f * founder.body.cost;
                int births0 = pop.births, kids = 0, n0 = pop.creatures.Count;
                float e0 = 0f;
                for (int d = 0; d < 10 && pop.births == births0; d++) { Feed(parent); e0 = parent.energy; parent.decisionTimer = 0f; sim.Advance(0.5f); hungry.energy = 0.1f * founder.body.cost; }
                for (int i = n0; i < pop.creatures.Count; i++) if (pop.creatures[i].motherId == parent.id) kids++;
                Check(pop.births == births0 + 1 && kids == 1, $"a well-fed grown creature picks Reproduce and has one offspring ({pop.births - births0} birth, {kids} offspring)");
                var kid = pop.creatures.FirstOrDefault(c => c.motherId == parent.id);
                Check(kid != null && (kid.form == founder || kid.form.parent == founder) && kid.growth >= kid.form.plan.birthSize - 1e-4f && kid.growth < kid.form.plan.birthSize + 0.02f,   // (it may grow a little in the rest of the step)
                      $"the offspring is a copy of its parent (or a mutant of it) at its birth size ({kid?.growth * 100f:0}%, its form {(kid == null ? "-" : kid.form == founder ? "the parent's" : kid.form.parent == founder ? "a mutant of the parent's" : "unrelated")}, birth size {kid?.form.plan.birthSize * 100f:0}%)");
                Check(parent.energy < e0, $"the parent pays for it ({e0 - parent.energy:0} energy)");
                Check(hungry.activity != CreatureActivity.Reproduce && !pop.ReadyToBreed(hungry, 1f), "a hungry creature can't reproduce (the activity is masked out)");
            }
            {
                // With its brain deciding freely (1-day steps, as in a long run), a lone creature reproduces: no partner needed.
                foreach (var c in pop.creatures) c.dead = true;
                sim.Advance(0.01f);
                var a = pop.Introduce(founder, spot + new Vector2(0f, 8f));
                int before = pop.births;
                for (int d = 0; d < 14 && pop.births == before; d++) { Feed(a); sim.Advance(1f); }
                Check(pop.births > before, $"a lone creature reproduces on its own ({pop.births - before} births)");
            }
            var stranger = pop.Introduce(far, spot + new Vector2(1.5f, 0f));

            // ---- 94: life stages ----
            foreach (var c in pop.creatures) c.dead = true;
            sim.Advance(0.01f);
            var adult = pop.Introduce(founder, spot);
            var baby = pop.Introduce(founder, spot + new Vector2(3f, 0f));
            baby.growth = founder.plan.birthSize; baby.age = 0f;
            Check(pop.Stage(baby) == CreatureStage.Baby && pop.Stage(adult) == CreatureStage.Adult, $"a newborn is a baby ({baby.growth * 100f:0}% size), a grown one an adult");
            Check(pop.SpeedScale(baby) < 1f && pop.BiteScale(baby) < 1f && pop.Strength(baby) < 1f && CreaturePopulation.Toughness(baby) < 1f,
                  $"a baby walks slower (×{pop.SpeedScale(baby):0.00}), bites less (×{pop.BiteScale(baby):0.00}) and fights weaker (×{pop.Strength(baby):0.00} damage, ×{CreaturePopulation.Toughness(baby):0.00} hit points)");
            Check(pop.Odds(adult, baby) > 0.7f, $"an adult would easily beat a baby of its own form ({pop.Odds(adult, baby) * 100f:0}%)");
            Feed(baby);
            Check(!pop.ReadyToBreed(baby, 1f), "a baby can't breed, however well fed");
            // Upkeep: a baby burns less per day.
            float eA = adult.energy = 1000f, eB = baby.energy = 1000f;
            adult.state = CreatureState.Acting; baby.state = CreatureState.Acting;
            float g0 = baby.growth;
            Hold(adult, baby); sim.Advance(0.05f);
            float useA = eA - adult.energy, useB = eB - baby.energy - (baby.growth - g0) * founder.body.cost;
            Check(useB < useA * 0.6f, $"a baby's upkeep is smaller ({useB / 0.05f:0.0} vs {useA / 0.05f:0.0} energy/day)");
            // Growing up costs energy and takes the maturity time.
            var seen = new System.Collections.Generic.HashSet<CreatureStage>();
            float mat = pop.MaturityDays(founder), paid = 0f;
            for (int d = 0; d < Mathf.CeilToInt(mat) + 5 && baby.growth < 1f; d++)
            {
                baby.energy = 1000f; float gBefore = baby.growth;
                Hold(adult, baby); adult.energy = 1000f; baby.state = CreatureState.Acting; adult.state = CreatureState.Acting;
                for (int i = 0; i < baby.stores.Length; i++) baby.stores[i] = founder.storeCapacity[i];
                sim.Advance(1f);
                paid += (baby.growth - gBefore) * founder.body.cost;
                seen.Add(pop.Stage(baby));
            }
            Check(baby.growth >= 1f && seen.Contains(CreatureStage.Juvenile) && seen.Contains(CreatureStage.Adult),
                  $"it grows up through juvenile to adult in about {mat:0} days ({string.Join(" -> ", seen)})");
            Check(paid > founder.body.cost * 0.5f, $"growing costs energy: {paid:0} for {(1f - founder.plan.birthSize) * 100f:0}% of a body costing {founder.body.cost:0}");
            adult.age = founder.body.lifespanDays * 0.95f;
            Check(pop.Stage(adult) == CreatureStage.Elder && pop.Decay(adult) < 0.9f, $"an old creature is an elder: slower and weaker (×{pop.Decay(adult):0.00})");

            // ---- 95: parental investment ----
            var small = founder.CloneDNA(); small.plan.birthSize = 0.06f; small.Rebuild();
            var big = founder.CloneDNA(); big.plan.birthSize = 0.5f; big.Rebuild();
            Check(pop.LitterSize(small) == 1 && pop.LitterSize(big) == 1, "one offspring at a time, whatever its size (Phase 16)");
            Check(pop.LitterCost(small, 1) < pop.LitterCost(big, 1) * 0.2f,
                  $"a small offspring costs its parent far less ({pop.LitterCost(small, 1):0.00} vs {pop.LitterCost(big, 1):0.00} body costs), so small-born forms reproduce more often");
            var sBaby = pop.Introduce(founder, spot); sBaby.growth = 0.06f;
            var bBaby = pop.Introduce(founder, spot); bBaby.growth = 0.5f;
            Check(pop.Odds(bBaby, sBaby) > 0.6f, $"a big baby is safer than a small one (it would win {pop.Odds(bBaby, sBaby) * 100f:0}% of fights between them)");

            // ---- 92/96: species splits, extinction, family tree ----
            int splits = pop.speciations, extinct0 = pop.extinctions;
            far = Mutant(founder, 14);
            far.parent = founder;
            var outsider = pop.Introduce(far, spot + new Vector2(5f, 0f));
            var spF = pop.SpeciesOf(founder);
            var spFar = pop.SpeciesOf(far);
            Check(spFar != null && spFar != spF && spFar.parent == spF && pop.speciations == splits + 1,
                  $"a form too far from its species' first form founds a new species ({spF?.name} -> {spFar?.name})");
            var near = Mutant(founder, 1); near.parent = founder;
            pop.Introduce(near, spot + new Vector2(6f, 0f));
            Check(pop.SpeciesOf(near) == spF, $"a close mutant stays in its parent's species ({pop.SpeciesOf(near)?.name})");
            outsider.dead = true; stranger.dead = true;
            foreach (var c in pop.creatures) if (c.form == far) c.dead = true;
            sim.Advance(0.01f);
            pop.RecordYear();
            Check(spFar != null && spFar.Extinct && pop.extinctions > extinct0, $"when its last creature dies, the species is recorded as extinct (year {spFar?.extinctYear:0.0})");
            string tree = pop.PhyloText();
            Check(tree.Contains(spF.name) && tree.Contains("└ " + spFar.name), "the species family tree shows the split:\n" + tree.TrimEnd());

            // ---- 98: biodiversity ----
            Check(Mathf.Abs(Biodiversity.Shannon(new[] { 10, 10 }) - Mathf.Log(2f)) < 1e-4f && Biodiversity.Shannon(new[] { 20 }) == 0f,
                  "Shannon diversity: one species 0, two equal species ln 2");
            float same = Biodiversity.NicheSpread(new[] { 5, 5 }, new[] { new[] { 1f, 0f, 0f, 0f }, new[] { 1f, 0f, 0f, 0f } });
            float apart = Biodiversity.NicheSpread(new[] { 5, 5 }, new[] { new[] { 1f, 0f, 0f, 0f }, new[] { 0f, 0f, 0f, 1f } });
            Check(same == 0f && Mathf.Abs(apart - 0.5f) < 1e-4f, $"niche spread: same diets 0, two equal species with nothing in common {apart:0.00}");
            var div = pop.Diversity();
            Check(div.count >= 1, $"the HUD line: {Evolution.Sim.EvolutionHUD.SpeciesSummary(pop)}");

            // ---- saving keeps species and growth ----
            var growing = pop.Introduce(founder, spot); growing.growth = 0.3f;
            var bases = new System.Collections.Generic.List<Evolution.Sim.GenomeBaseSave>();
            var save = JsonUtility.FromJson<CreaturePopulationSave>(JsonUtility.ToJson(pop.ToSave(bases)));
            var loaded = new CreaturePopulation(sim, save, 4);
            Check(loaded.species.Count == pop.species.Count && loaded.species.Any(x => x.Extinct)
                  && loaded.creatures.Any(c => Mathf.Abs(c.growth - 0.3f) < 1e-4f),
                  $"a save keeps the species ({loaded.species.Count}), extinctions and growth");

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
