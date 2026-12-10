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
            var s = new Evolution.Sim.SimSettings { creatureArrivalYear = 1f, creatureArrivalMinBodies = 0, initialCreatures = 4 };
            var sim = new Evolution.Sim.EvolutionSim(s, 4);
            sim.creatures = new CreaturePopulation(sim, CreatureForm.Create(new CreaturePlan(), assets.gut, assets.muscle, assets.skin), 4);
            for (int d = 0; d < 400 && sim.creatures.creatures.Count == 0; d++) sim.Advance(1f);
            var pop = sim.creatures;
            Check(s.creatureAttacks && pop.creatures.Count > 0, "attacks are on");
            Vector2 spot = pop.creatures[0].pos;
            var preyForm = pop.founder;
            var queue = new TrialQueue();
            void Measure(CreatureForm f, int seed) { queue.RunNow(new AttackTrial(f, seed, (r, c) => f.attacks = r)); }

            int makeSeed = 100;
            // Step 216: an exact body's size is its sections': grow the body itself (the old copy's plan no longer sets it).
            void Grow(CreatureForm f, float length) { if (f.graph != null && f.Length > 0f) f.graph.ScaleAll(length / f.Length); }
            CreatureForm Make(System.Action<CreatureForm> change) { var f = preyForm.CloneDNA(); change(f); f.Rebuild(); Measure(f, makeSeed++); return f; }   // fixed seeds: repeatable attack trials
            var predatorForm = Make(f =>
            {
                f.plan.length = 2.4f; f.plan.radius = 0.25f; f.plan.mouthSharpness = 0.9f; f.plan.mouthOpening = 0.9f; Grow(f, 2.4f);   // big, tearing jaws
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

            // Phase 20 (step 194): points are hard tissue in cones on an exact body (the moving founder with three on its back).
            var spikyG = Evolution.Body.Founders.Mover();
            {
                var hard = Organism.TissueDefaults.Skin().Clone(); hard.name = "Hard tissue"; hard.hardness = 8f; hard.RecalculateDerived();
                spikyG.tissues.Add(hard);
                var back = spikyG.sections[0];
                for (int i = 0; i < 3; i++)
                {
                    var at = Vector3.Lerp(back.a, back.b, 0.2f + 0.3f * i) + Vector3.up * back.MaxRadius * 0.9f;
                    var cone = new Evolution.Body.Section { parent = 0, attach = 0.2f + 0.3f * i, shape = Evolution.Body.SectionShape.Cone, a = at, b = at + Vector3.up * back.MaxRadius * 1.5f, r0 = back.MaxRadius * 0.15f, r1 = 0f, label = Evolution.Body.BodyConvert.Point };
                    cone.layers.Add(new Evolution.Body.SectionLayer { tissue = spikyG.tissues.Count - 1 });
                    spikyG.Add(cone);
                }
            }
            var spiky = CreatureForm.FromGraph(spikyG, preyForm.brain); Measure(spiky, makeSeed++);
            var smooth = CreatureForm.FromGraph(Evolution.Body.Founders.Mover(), preyForm.brain); Measure(smooth, makeSeed++);
            float stab = Combat.PointRetaliation(spiky);
            var biter = Make(f => { });
            var fight = Combat.Resolve(new Combatant(biter, null, "biter"), new Combatant(spiky, null, "spiky"), new System.Random(2), 60f, true);
            Check(stab > 0f && fight.log.Any(l => l.Contains("points hit back")), $"sharp points on the skin hit back at whoever attacks (for {stab:0} J a hit)");
            // (The founder mover strikes only once its ability card is measured, so "beating" an attacker is judged by what the attacker suffers and who lives.)
            int spikyLives = 0, plainLives = 0; float hurtBySpiky = 0f, hurtByPlain = 0f;
            var rng = new System.Random(4);
            for (int i = 0; i < 100; i++)
            {
                var r1 = Combat.Resolve(new Combatant(biter, null, "p"), new Combatant(spiky, null, "s"), rng, 120f);
                var r2 = Combat.Resolve(new Combatant(biter, null, "p"), new Combatant(smooth, null, "s"), rng, 120f);
                if (!r1.b.Dead) spikyLives++; if (!r2.b.Dead) plainLives++;
                hurtBySpiky += r1.a.damage.Sum(); hurtByPlain += r2.a.damage.Sum();
            }
            Check(hurtBySpiky > hurtByPlain * 1.5f + 1e-3f && spikyLives >= plainLives, $"hard points help a body against an attacker (the attacker takes {hurtBySpiky / 100f:0.00} damage vs {hurtByPlain / 100f:0.00}; the body lives {spikyLives}/100 vs {plainLives}/100)");

            // 86: competition over food (a living rooted body that others are eating).
            var land = System.Array.FindIndex(sim.world.blocked, x => !x);
            var food = pop.rootedFounder != null ? pop.Introduce(pop.rootedFounder, sim.world.CellCenter(land), 1f) : null;
            if (food != null)
            {
                food.growth = 1f;
                var weakForm = Make(f => { f.plan.length = 0.8f; f.plan.radius = 0.08f; Grow(f, 0.8f); });
                var strongForm = Make(f => { f.plan.length = 2.4f; f.plan.radius = 0.25f; Grow(f, 2.4f); });
                strongForm.brain.direct[(int)CreatureActivity.Attack * CreatureBrain.Inputs + CreatureBrain.Bias] = -10f;
                var weakEater = pop.Introduce(weakForm, food.pos + new Vector2(0.5f + CreaturePopulation.Reach(food) * 0.5f, 0f));
                pop.Order(weakEater, CreatureActivity.Eat, Target.Of(food), true); weakEater.decisionTimer = 10f;
                var bully = pop.Introduce(strongForm, food.pos + new Vector2(0f, -0.3f - CreaturePopulation.Reach(food) * 0.5f - strongForm.Length * 0.5f));   // close by: a new design walks only once its trials have run
                pop.Order(bully, CreatureActivity.Eat, Target.Of(food)); bully.decisionTimer = 10f;
                int chased = pop.chasedOff;
                for (int k = 0; k < 20 && bully.state == CreatureState.Moving; k++) { bully.decisionTimer = 10f; weakEater.decisionTimer = 10f; sim.Advance(0.02f); }
                Check(pop.chasedOff > chased && weakEater.activity == CreatureActivity.Avoid && bully.state == CreatureState.Acting,
                      $"a much stronger body chases a weaker one off its food (weak: {weakEater.activity} {weakEater.state}, strong: {bully.activity} {bully.state}; odds {pop.Odds(bully, weakEater):0.00}, health {strongForm.damage.totalHp:0} vs {weakForm.damage.totalHp:0}, mass {strongForm.body.mass:0.0} vs {weakForm.body.mass:0.0} kg, hits {strongForm.attacks?.Best?.damagePerHit:0.0} vs {weakForm.attacks?.Best?.damagePerHit:0.0} J)");
                var latecomer = pop.Introduce(weakForm, food.pos + new Vector2(0f, CreaturePopulation.Reach(food) * 0.5f + weakForm.Length * 0.5f + 0.06f));
                pop.Order(latecomer, CreatureActivity.Eat, Target.Of(food)); latecomer.decisionTimer = 10f;
                int gave = pop.gaveWay;
                for (int k = 0; k < 20 && latecomer.state == CreatureState.Moving && latecomer.aim.body == food; k++) { bully.decisionTimer = 10f; latecomer.decisionTimer = 10f; sim.Advance(0.02f); }
                Check(pop.gaveWay > gave && latecomer.aim.body != food, "a weaker one arriving at a stronger one's food gives way and looks elsewhere");
            }

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
