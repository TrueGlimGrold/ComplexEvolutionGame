using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Creatures.Trials;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 8 checks: attacks and kills, the killer eating its kill, scavenging, prey defences (toxin, spikes), competition
    /// at trees, tree defences (thorns, leaf toxin) . Command line: -executeMethod Evolution.EditorTools.InteractionTests.Run
    /// </summary>
    public static class InteractionTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[InteractionTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            var assets = TreeSceneSetup.EnsureAssets();
            var s = new Evolution.Sim.SimSettings { creatureArrivalYear = 1f, creatureArrivalMinTrees = 0, initialCreatures = 4 };
            var sim = new Evolution.Sim.EvolutionSim(s, new Evolution.Tree.TreeGenome(), assets.roots, assets.bark, assets.leaves, 4);
            sim.creatures = new CreaturePopulation(sim, CreatureForm.Create(new CreaturePlan(), assets.gut, assets.muscle, assets.skin), 4);
            for (int d = 0; d < 400 && sim.creatures.creatures.Count == 0; d++) sim.Advance(1f);
            var pop = sim.creatures;
            Check(s.creatureAttacks && pop.creatures.Count > 0, "attacks are on");
            Vector2 spot = pop.creatures[0].pos;
            var preyForm = pop.founder;
            var queue = new TrialQueue();
            void Measure(CreatureForm f, int seed) { queue.RunNow(new AttackTrial(f, seed, (r, c) => f.attacks = r)); }

            int makeSeed = 100;
            CreatureForm Make(System.Action<CreatureForm> change) { var f = preyForm.CloneDNA(); change(f); f.Rebuild(); Measure(f, makeSeed++); return f; }   // fixed seeds: repeatable attack trials
            var predatorForm = Make(f =>
            {
                f.plan.length = 2.4f; f.plan.radius = 0.25f; f.plan.mouthSharpness = 0.9f; f.plan.mouthOpening = 0.9f;   // big, tearing jaws
                f.plan.weapons.Add(new WeaponDef { kind = WeaponKind.Horn, length = 1.2f, sharpness = 0.9f });
                f.gut.SetAbsorption(Organism.Nutrient.Protein, 2f);
            });
            predatorForm.brain.direct[(int)CreatureActivity.Attack * CreatureBrain.Inputs + CreatureBrain.Bias] = 10f;

            // 82/83 (Phase 16: Attack aimed at a body): an attack ends in a fight; the loser becomes a carcass that the winner eats.
            var predator = pop.Introduce(predatorForm, spot + new Vector2(0f, -1.6f));
            var prey = pop.Introduce(preyForm, spot + new Vector2(0f, 0.2f));
            predator.heading = 0f;
            pop.Order(prey, CreatureActivity.Rest, Target.Place(prey.pos), true); prey.decisionTimer = 10f;
            pop.Order(predator, CreatureActivity.Attack, Target.Of(prey));
            int killed = pop.killed, fights = pop.fights;
            for (int k = 0; k < 40 && !prey.dead && !predator.dead; k++)
            {
                prey.decisionTimer = 10f; predator.decisionTimer = 10f;
                if (predator.activity != CreatureActivity.Attack || predator.state == CreatureState.Idle) pop.Order(predator, CreatureActivity.Attack, Target.Of(prey));
                sim.Advance(0.02f);
            }
            sim.Advance(0.01f);
            Check(pop.fights > fights, $"a creature that attacks another and reaches it fights it (fights {pop.fights - fights})");
            Check(prey.dead && prey.deathCause.StartsWith("Killed") && prey.killedBy == predator && pop.killed > killed, $"the target is killed ({prey.deathCause})");
            var carcass = sim.carcasses.FirstOrDefault(m => m.killer == predator);
            Check(carcass != null && predator.aim.carcass == carcass && predator.activity == CreatureActivity.Eat && predator.state == CreatureState.Acting, "it leaves a carcass, and the killer eats it");
            float preyKg = pop.killedKgEaten;
            for (int k = 0; k < 10; k++) { predator.decisionTimer = 10f; sim.Advance(0.1f); }
            Check(pop.killedKgEaten > preyKg, $"the killer eats its kill ({pop.killedKgEaten - preyKg:0.0} kg of meat in a day)");

            // 87: scavenging - eating a carcass it didn't kill.
            if (carcass != null && carcass.kg > 1f)
            {
                var scav = pop.Introduce(preyForm, carcass.pos + new Vector2(0.5f, 0f));
                pop.Order(scav, CreatureActivity.Eat, Target.Of(carcass), true); scav.decisionTimer = 10f;
                float before = pop.scavengedKg;
                sim.Advance(0.2f);
                Check(pop.scavengedKg > before, $"another creature scavenges the carcass ({pop.scavengedKg - before:0.0} kg), counted apart from kills");
            }

            // 85: prey defences.
            var toxicForm = Make(f => f.plan.toxin = 1f);
            Check(toxicForm.body.toxinUpkeep > 0f, $"a skin toxin costs upkeep ({toxicForm.body.toxinUpkeep:0.00}/day at 100%)");
            var eater = pop.Introduce(preyForm, spot + new Vector2(12f, 0f));
            var resistantForm = preyForm.CloneDNA(); resistantForm.gut.chemicalResistance.poison = 0.9f; resistantForm.Rebuild(); resistantForm.attacks = preyForm.attacks;
            var resistant = pop.Introduce(resistantForm, spot + new Vector2(14f, 0f));
            var dead = pop.Introduce(toxicForm, spot + new Vector2(13f, 1f));
            dead.dead = true; dead.deathCause = "Starvation";
            sim.Advance(0.01f);
            var toxicMeat = sim.carcasses.LastOrDefault(m => m.form == toxicForm);
            if (toxicMeat != null)
            {
                eater.health = 1f; resistant.health = 1f;
                foreach (var c in new[] { eater, resistant }) { pop.Order(c, CreatureActivity.Eat, Target.Of(toxicMeat), true); c.decisionTimer = 10f; }
                sim.Advance(0.3f);
                Check(eater.health < resistant.health, $"eating a poisonous creature sickens (health {eater.health:0.00}); a poison-resistant gut suffers less ({resistant.health:0.00})");
            }
            eater.energy = resistant.energy = 0.3f * preyForm.body.cost;
            float plainValue = pop.FoodValueOf(eater, preyForm, preyForm.body.mass);
            float toxicValue = pop.FoodValueOf(eater, toxicForm, toxicForm.body.mass);
            float resistValue = pop.FoodValueOf(resistant, toxicForm, toxicForm.body.mass);
            Check(toxicValue < plainValue * 0.7f && resistValue > toxicValue, $"a poisonous body has less food value (the brain's \"target food value\": {plainValue:0.00} -> {toxicValue:0.00}; {resistValue:0.00} to a poison-resistant gut)");

            var spiky = Make(f => { f.plan.chitinThickness = 0.06f; for (int i = 0; i < 3; i++) f.plan.weapons.Add(new WeaponDef { kind = WeaponKind.Spike, position = 0.2f + 0.3f * i, length = 1.2f, sharpness = 0.9f, angle = 70f }); });
            float stab = Combat.SpikeRetaliation(spiky.body);
            var biter = Make(f => { });
            var fight = Combat.Resolve(new Combatant(biter, null, "biter"), new Combatant(spiky, null, "spiky"), new System.Random(2), 60f, true);
            Check(stab > 0f && fight.log.Any(l => l.Contains("spikes stab back")), $"spikes stab whoever bites (for {stab:0} J a bite)");
            int spikyWins = 0, plainWins = 0;
            var rng = new System.Random(4);
            for (int i = 0; i < 100; i++)
            {
                if (Combat.Resolve(new Combatant(biter, null, "p"), new Combatant(spiky, null, "s"), rng, 120f).Winner?.name == "s") spikyWins++;
                if (Combat.Resolve(new Combatant(biter, null, "p"), new Combatant(preyForm, null, "s"), rng, 120f).Winner?.name == "s") plainWins++;
            }
            Check(spikyWins > plainWins + 15, $"spines and armour help prey beat an attacker that bites ({spikyWins}/100 vs {plainWins}/100 for plain prey)");

            // 86: competition over a tree.
            var tree = sim.trees.Where(t => !t.dead && t.stage != Evolution.Sim.LifeStage.Baby).OrderByDescending(t => t.body.bark.mass).FirstOrDefault();
            if (tree != null)
            {
                var weakForm = Make(f => { f.plan.length = 0.8f; f.plan.radius = 0.08f; });
                var strongForm = Make(f => { f.plan.length = 2.4f; f.plan.radius = 0.25f; });
                strongForm.brain.direct[(int)CreatureActivity.Attack * CreatureBrain.Inputs + CreatureBrain.Bias] = -10f;
                var weakEater = pop.Introduce(weakForm, tree.pos + new Vector2(0.5f, 0f));
                pop.Order(weakEater, CreatureActivity.Eat, Target.Of(tree), true); weakEater.decisionTimer = 10f;
                var bully = pop.Introduce(strongForm, tree.pos + new Vector2(0f, -1.5f));
                pop.Order(bully, CreatureActivity.Eat, Target.Of(tree)); bully.decisionTimer = 10f;
                int chased = pop.chasedOff;
                for (int k = 0; k < 20 && bully.state == CreatureState.Moving; k++) { bully.decisionTimer = 10f; weakEater.decisionTimer = 10f; sim.Advance(0.02f); }
                Check(pop.chasedOff > chased && weakEater.activity == CreatureActivity.Avoid && bully.state == CreatureState.Acting,
                      $"a much stronger creature chases a weaker one off its tree (weak: {weakEater.activity} {weakEater.state}, strong: {bully.activity} {bully.state})");
                var latecomer = pop.Introduce(weakForm, tree.pos + new Vector2(0f, tree.body.stemRadius + weakForm.body.plan.length * 0.5f + 0.06f));
                pop.Order(latecomer, CreatureActivity.Eat, Target.Of(tree)); latecomer.decisionTimer = 10f;
                int gave = pop.gaveWay;
                for (int k = 0; k < 20 && latecomer.state == CreatureState.Moving && latecomer.aim.tree == tree; k++) { bully.decisionTimer = 10f; latecomer.decisionTimer = 10f; sim.Advance(0.02f); }
                Check(pop.gaveWay > gave && latecomer.aim.tree != tree, "a weaker one arriving at a stronger one's tree gives way and looks elsewhere");

                // 88: tree defences.
                var g = tree.variant.dna.genome;
                float up0 = tree.variant.Body(Evolution.Sim.LifeStage.Adult).energyUpkeep;
                var thornyDna = tree.variant.dna.Clone(); thornyDna.genome.thorns = 1f; thornyDna.genome.leafToxin = 1f; thornyDna.Recalculate();
                var thornyBody = Evolution.Sim.StageBody.Build(thornyDna, Evolution.Sim.LifeStage.Adult, 1f, null);
                Check(thornyBody.energyUpkeep > up0, $"thorns and leaf toxin cost the tree upkeep ({up0:0.00} -> {thornyBody.energyUpkeep:0.00}/day)");
                g.thorns = 1f; g.leafToxin = 1f;
                var chewer = pop.Introduce(preyForm, tree.pos + new Vector2(-0.5f, 0f));
                pop.Order(chewer, CreatureActivity.Eat, Target.Of(tree), true); chewer.decisionTimer = 10f;
                bully.dead = true;
                float thorn0 = pop.thornDamage;
                sim.Advance(0.3f);
                Check(pop.thornDamage > thorn0 && (chewer.wounds?.Sum() ?? 0f) > 0f, $"thorny bark wounds the mouth of a creature biting it ({pop.thornDamage - thorn0:0.0} J)");
                g.thorns = 0f; g.leafToxin = 0f;
            }


            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
