using System.Linq;
using System.Text;
using Evolution.Body.Trials;
using Evolution.Creatures;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 16 (roadmap steps 159-163): the eight universal activities, the same numbers for every target, the brain
    /// scoring (activity, target) pairs with impossible ones masked out, swallowing whole, and movement modes from the
    /// ability card. Asexual reproduction is tested in <see cref="ReproductionTests"/>.
    /// </summary>
    public static class ActivityTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[ActivityTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            // ---- 159: eight activities, none naming a kind of target ----
            var names = System.Enum.GetNames(typeof(CreatureActivity));
            Check(names.Length == 8 && CreatureBrain.Outputs == 8, "eight activities: " + string.Join(", ", names));
            Check(System.Enum.GetNames(typeof(CreatureState)).Length == 3, "three states: " + string.Join(", ", System.Enum.GetNames(typeof(CreatureState))));
            Check(System.Enum.GetNames(typeof(MoveMode)).Length == 8, "eight movement modes (burrowing removed): " + string.Join(", ", System.Enum.GetNames(typeof(MoveMode))));

            var assets = TreeSceneSetup.EnsureAssets();
            var s = new Evolution.Sim.SimSettings { creatureArrivalYear = 1f, creatureArrivalMinTrees = 0, initialCreatures = 4 };
            var sim = new Evolution.Sim.EvolutionSim(s, new Evolution.Tree.TreeGenome(), assets.roots, assets.bark, assets.leaves, 4);
            sim.creatures = new CreaturePopulation(sim, CreatureForm.Create(new CreaturePlan(), assets.gut, assets.muscle, assets.skin), 4);
            for (int d = 0; d < 400 && sim.creatures.creatures.Count == 0; d++) sim.Advance(1f);
            var pop = sim.creatures;
            var w = sim.world;
            var founder = pop.founder;
            Check(founder.ability != null, $"the founder's ability card is measured at the start (abilityCards on): {founder.ability?.Summary()}");
            foreach (var c in pop.creatures) c.dead = true;
            sim.Advance(0.01f);
            sim.carcasses.Clear();
            void Feed(Creature c) { c.energy = c.form.body.cost * 2f; c.health = 1f; if (c.stores != null && c.form.storeCapacity != null) for (int i = 0; i < c.stores.Length; i++) c.stores[i] = c.form.storeCapacity[i]; }
            Vector2 spot = Vector2.zero;
            for (int i = 0; i < w.CellCount; i++)
                if (!w.openWater[i] && w.waterDistance[i] > w.cellSize * 4f) { spot = w.CellCenter(i); break; }

            // ---- 160: every target is described by the same numbers ----
            {
                var a = pop.Introduce(founder, spot);
                var b = pop.Introduce(founder, spot + new Vector2(3f, 0f));
                var dead = pop.Introduce(founder, spot + new Vector2(-3f, 0f));
                dead.dead = true; dead.deathCause = "Starvation";
                sim.Advance(0.01f);
                var carcass = sim.carcasses.LastOrDefault();
                var tree = sim.trees.Where(t => !t.dead && t.stage != Evolution.Sim.LifeStage.Baby).OrderBy(t => (t.pos - spot).sqrMagnitude).FirstOrDefault();
                float[] Fresh() { var x = new float[CreatureBrain.Inputs]; for (int i = 0; i < CreatureBrain.SelfInputs; i++) x[i] = 7f; x[CreatureBrain.Bias] = 7f; return x; }
                bool SelfKept(float[] x) => Enumerable.Range(0, CreatureBrain.SelfInputs).All(i => x[i] == 7f) && x[CreatureBrain.Bias] == 7f;
                var xp = Fresh(); pop.DescribePlace(a, Target.Place(spot + new Vector2(0f, 5f)), xp);
                var xc = Fresh(); pop.DescribeCreature(a, b, xc);
                var xt = Fresh(); if (tree != null) pop.DescribeTree(a, tree, pop.TreeFood(a, tree, out _), xt);
                var xm = Fresh(); if (carcass != null) pop.DescribeCarcass(a, carcass, xm);
                Check(SelfKept(xp) && SelfKept(xc) && SelfKept(xt) && SelfKept(xm),
                      $"a place, a body, a tree and a carcass all fill the same {CreatureBrain.Inputs - CreatureBrain.SelfInputs - 1} target numbers, and nothing else");
                Check(xc[CreatureBrain.Alive] == 1f && xc[CreatureBrain.Anchored] == 0f && xc[CreatureBrain.Kin] == 1f && xc[CreatureBrain.Danger] == 0f,
                      "another body of its own kind: alive, not anchored, kin, no danger");
                Check(tree == null || (xt[CreatureBrain.Alive] == 1f && xt[CreatureBrain.Anchored] == 1f && xt[CreatureBrain.Food] > 0f),
                      $"a tree is just a body that is alive, anchored and has food value ({xt[CreatureBrain.Food]:0.00}); no \"tree\" input");
                Check(carcass == null || (xm[CreatureBrain.Alive] == 0f && xm[CreatureBrain.Food] > 0f && xm[CreatureBrain.Kin] == 1f),
                      $"a carcass is a body that is not alive, with food value {xm[CreatureBrain.Food]:0.00} (and kin here)");
                Check(xp[CreatureBrain.Alive] == 0f && xp[CreatureBrain.Food] == 0f && xp[CreatureBrain.Distance] > 0f, "a place has a distance but no life or food");
                var xs = Fresh(); xs[CreatureBrain.Bias] = 1f;
                for (int i = 0; i < CreatureBrain.SelfInputs; i++) xs[i] = 1f;
                for (int i = CreatureBrain.SelfInputs; i < CreatureBrain.Bias; i++) xs[i] = xc[i];
                var outA = new float[CreatureBrain.Outputs];
                founder.brain.Think(xs, outA);
                Check(outA.All(v => !float.IsNaN(v)), "one pass of the brain per target scores all eight activities with it: " + string.Join(" ", Enumerable.Range(0, 8).Select(i => (CreatureActivity)i + ":" + outA[i].ToString("0.0"))));
                foreach (var c in pop.creatures) c.dead = true;
                sim.Advance(0.01f);
                sim.carcasses.Clear();
            }

            // ---- 161: masks: a body that can't move never picks Approach or Avoid ----
            {
                var rootedForm = founder.CloneDNA(); rootedForm.Rebuild(); rootedForm.ability = founder.ability; rootedForm.attacks = founder.attacks;
                rootedForm.gait = null;
                rootedForm.brain.direct[(int)CreatureActivity.Approach * CreatureBrain.Inputs + CreatureBrain.Bias] = 20f;
                rootedForm.brain.direct[(int)CreatureActivity.Avoid * CreatureBrain.Inputs + CreatureBrain.Bias] = 20f;
                var rooted = pop.Introduce(rootedForm, spot);
                rootedForm.gait = null;
                var mover = pop.Introduce(rootedForm.CloneDNA(), spot + new Vector2(0f, 6f));
                mover.form.Rebuild(); mover.form.ability = founder.ability;
                mover.form.brain = rootedForm.brain.Clone();
                bool moved = false;
                for (int k = 0; k < 10; k++)
                {
                    Feed(rooted); pop.DecideNow(rooted);
                    if (rooted.activity == CreatureActivity.Approach || rooted.activity == CreatureActivity.Avoid) moved = true;
                }
                Feed(mover); pop.DecideNow(mover);
                Check(!pop.CanMove(rooted) && !moved && pop.CanMove(mover) && (mover.activity == CreatureActivity.Approach || mover.activity == CreatureActivity.Avoid),
                      $"activities the body can't do are masked out: a brain that wants only to move, in a body that can't, picks {rooted.activity}; the same brain in a moving body picks {mover.activity}");
                foreach (var c in pop.creatures) c.dead = true;
                sim.Advance(0.01f);
                sim.carcasses.Clear();
            }

            // ---- 159: drinking is eating water; warming up goes to the warmest spot ----
            {
                int shore = -1;
                for (int i = 0; i < w.CellCount && shore < 0; i++)
                    if (!w.openWater[i] && w.waterDistance[i] > w.cellSize * 3f && w.waterDistance[i] < w.cellSize * 6f) shore = i;
                if (shore >= 0)
                {
                    var thirsty = pop.Introduce(founder, w.CellCenter(shore));
                    Feed(thirsty);
                    thirsty.stores[CreatureNutrition.WaterIndex] = 0f;
                    pop.DecideNow(thirsty);
                    Check(thirsty.activity == CreatureActivity.Eat && thirsty.aim.water,
                          $"a parched creature picks Eat aimed at water ({thirsty.activity}{(thirsty.aim.water ? " water" : "")}; Eat scored {thirsty.brainOutputs[(int)CreatureActivity.Eat]:0.0})");
                    float drunk = pop.waterKgDrunk;
                    for (int k = 0; k < 40 && thirsty.stores[CreatureNutrition.WaterIndex] < 0.5f * founder.storeCapacity[CreatureNutrition.WaterIndex]; k++)
                    {
                        thirsty.energy = founder.body.cost * 2f; thirsty.health = 1f;
                        if (!(thirsty.activity == CreatureActivity.Eat && thirsty.aim.water)) pop.Order(thirsty, CreatureActivity.Eat, Target.Water(w.CellCenter(shore)));
                        sim.Advance(0.05f);
                    }
                    Check(pop.waterKgDrunk > drunk, $"it walks to the water and drinks ({pop.waterKgDrunk - drunk:0.0} kg)");
                }
                else Check(true, "(no shore in this world: drinking test skipped)");

                var cold = pop.Introduce(founder, spot);
                Feed(cold);
                cold.bodyTemperature = s.creatureColdLimit - (s.creatureHeatLimit - s.creatureColdLimit);
                pop.DecideNow(cold);
                Check(cold.activity == CreatureActivity.WarmUp, $"a body far below its cold limit picks WarmUp ({cold.activity}, aimed {(cold.aim.Pos - cold.pos).magnitude:0.0} m away)");
                var hot = pop.Introduce(founder, spot);
                Feed(hot);
                hot.bodyTemperature = s.creatureHeatLimit + 0.5f * (s.creatureHeatLimit - s.creatureColdLimit);
                pop.DecideNow(hot);
                Check(hot.activity == CreatureActivity.CoolDown, $"a body far above its heat limit picks CoolDown ({hot.activity})");
                foreach (var c in pop.creatures) c.dead = true;
                sim.Advance(0.01f);
                sim.carcasses.Clear();
            }

            // ---- 162: a small body is swallowed whole: it dies, unless it resists digestion and passes through ----
            {
                var bigForm = founder.CloneDNA(); bigForm.plan.length = 3f; bigForm.plan.radius = 0.3f; bigForm.Rebuild(); bigForm.ability = founder.ability; bigForm.attacks = founder.attacks;
                var tinyForm = founder.CloneDNA(); tinyForm.plan.length = 0.3f; tinyForm.plan.radius = 0.03f; tinyForm.Rebuild(); tinyForm.ability = founder.ability;
                var tough = tinyForm.CloneDNA(); tough.skin.chemicalResistance.acid = 1f; tough.Rebuild(); tough.ability = founder.ability;
                Check(tinyForm.body.mass < 0.1f * bigForm.body.mass, $"a tiny body ({tinyForm.body.mass:0.00} kg) is under a tenth of a big one ({bigForm.body.mass:0.0} kg)");
                var eater = pop.Introduce(bigForm, spot);
                var tiny = pop.Introduce(tinyForm, spot + new Vector2(0.5f, 0f));
                int sw = pop.swallowed, carc = sim.carcasses.Count;
                pop.Order(eater, CreatureActivity.Eat, Target.Of(tiny));
                for (int k = 0; k < 20 && pop.swallowed == sw; k++) { tiny.decisionTimer = 10f; eater.decisionTimer = 10f; Feed(eater); sim.Advance(0.02f); }
                sim.Advance(0.01f);
                Check(pop.swallowed == sw + 1 && tiny.dead && tiny.eatenWhole && sim.carcasses.Count == carc,
                      $"a big creature eating a tiny one swallows it whole: it dies ({tiny.deathCause}) and leaves no carcass");
                var survivor = pop.Introduce(tough, spot + new Vector2(0.5f, 0f));
                int passed = pop.passedThrough;
                pop.Order(eater, CreatureActivity.Eat, Target.Of(survivor));
                for (int k = 0; k < 20 && survivor.insideOf == null && !survivor.dead; k++) { survivor.decisionTimer = 10f; eater.decisionTimer = 10f; Feed(eater); sim.Advance(0.02f); }
                Check(survivor.insideOf == eater && !survivor.dead, "a tiny body whose tissues resist digestion stays alive inside");
                Vector2 swallowedAt = eater.pos;
                for (int d = 0; d < 20 && survivor.insideOf != null; d++)
                {
                    Feed(eater); pop.Order(eater, CreatureActivity.Approach, Target.Place(spot + new Vector2(-15f, 0f))); eater.decisionTimer = 10f;
                    survivor.energy = tough.body.cost; survivor.health = 1f;
                    sim.Advance(0.5f);
                }
                Check(pop.passedThrough == passed + 1 && survivor.insideOf == null && !survivor.dead,
                      $"...and passes through alive a few days later, {(survivor.pos - swallowedAt).magnitude:0.0} m from where it was swallowed");
                foreach (var c in pop.creatures) c.dead = true;
                sim.Advance(0.01f);
                sim.carcasses.Clear();
            }

            // ---- 163: movement modes from the ability card ----
            {
                var mc = pop.Introduce(founder, spot);
                AbilityCard Card(System.Action<AbilityCard> set) { var k = new AbilityCard { walk = 1f, run = 2f, walkCostPerMetre = 1f, runCostPerMetre = 2f }; set(k); return k; }
                MoveMode Mode(AbilityCard card, Vector2 from, Vector2 to, bool fast, out bool ok, out float sf)
                {
                    mc.form.ability = card;
                    ok = pop.PickMode(mc, from, to, fast, out var m, out sf, out _);
                    return m;
                }
                int deep = -1, flatA = -1, flatB = -1;
                for (int i = 0; i < w.CellCount; i++)
                {
                    if (deep < 0 && w.openWater[i] && !w.wadeable[i]) deep = i;
                    int j = i + 1;
                    if (flatA < 0 && j % w.size != 0 && j < w.CellCount && !w.openWater[i] && !w.openWater[j] && Mathf.Abs(w.height[j] - w.height[i]) < 0.05f * w.cellSize) { flatA = i; flatB = j; }
                }
                var walker = Card(k => { });
                var flier = Card(k => { k.canTakeOff = true; k.flySpeed = 6f; k.flyCostPerMetre = 3f; });
                var swimmer = Card(k => { k.swimSurface = 0.5f; k.swimCostPerMetre = 1.5f; });
                if (flatA >= 0)
                {
                    Vector2 a = w.CellCenter(flatA), b = w.CellCenter(flatB);
                    Check(Mode(walker, a, b, false, out _, out _) == MoveMode.Ground, "on flat ground a walker walks");
                    Check(Mode(flier, a, b, true, out _, out float fs) == MoveMode.Flying && Mode(flier, a, b, false, out _, out _) == MoveMode.Ground,
                          $"a flier flies when it is in a hurry (×{fs:0.0} its walk) and walks when it isn't (flying costs more)");
                }
                if (deep >= 0)
                {
                    Vector2 d = w.CellCenter(deep);
                    Mode(walker, d, d, false, out bool walkerOk, out _);
                    Check(!walkerOk && Mode(swimmer, d, d, false, out bool swimOk, out _) == MoveMode.Swimming && swimOk,
                          "deep water stops a body that can't swim; a swimmer swims");
                    Check(Mode(Card(k => k.buoyancy = "floats"), d, d, false, out bool driftOk, out _) == MoveMode.Drifting && driftOk,
                          "a floating body that can't swim drifts");
                    mc.form.ability = null;
                    Check(!pop.PickMode(mc, d, d, false, out _, out _, out _), "without a card it can only walk and wade (no deep water), as before Phase 16");
                }
                // A steep drop: climbing down if it can hold the slope, otherwise falling (and a long fall hurts, from the fall trial).
                int top = -1, bottom = -1; float bestDrop = 0f;
                for (int i = 0; i < w.CellCount; i++)
                {
                    if (w.openWater[i]) continue;
                    foreach (int j in new[] { i + 1, i - 1, i + w.size, i - w.size })
                    {
                        if (j < 0 || j >= w.CellCount || w.openWater[j]) continue;
                        if ((j == i + 1 && j % w.size == 0) || (j == i - 1 && i % w.size == 0)) continue;
                        float drop = w.height[i] - w.height[j];
                        if (drop > bestDrop) { bestDrop = drop; top = i; bottom = j; }
                    }
                }
                float slope = Mathf.Atan2(bestDrop, w.cellSize) * Mathf.Rad2Deg;
                if (slope > CreaturePopulation.DropSlope)
                {
                    Vector2 a = w.CellCenter(top), b = w.CellCenter(bottom);
                    Check(Mode(Card(k => { k.steepestHold = 90f; k.climb[1] = 0.3f; }), a, b, false, out _, out _) == MoveMode.Climbing,
                          $"down a {slope:0}° drop a good climber climbs down");
                    var faller = Card(k => { k.safeFall = 0.05f; });
                    Check(Mode(faller, a, b, false, out _, out _) == MoveMode.Falling, "one that can't hold the slope falls");
                    var f = pop.Introduce(founder, a + (b - a).normalized * (0.495f * w.cellSize));   // right at the edge: its first step goes over
                    var fForm = founder.CloneDNA(); fForm.Rebuild(); fForm.ability = faller; fForm.attacks = founder.attacks; fForm.gait ??= founder.gait; f.form = fForm;
                    int falls = pop.falls;
                    for (int k = 0; k < 20 && pop.falls == falls; k++) { f.health = 1f; f.energy = founder.body.cost * 2f; pop.Order(f, CreatureActivity.Approach, Target.Place(b)); f.decisionTimer = 10f; sim.Advance(0.02f); }
                    Check(pop.falls > falls && (f.health < 1f || f.dead), $"falling {bestDrop:0.0} m, beyond its safe fall of {faller.safeFall} m, hurts it (health {f.health:0.00}{(f.dead ? ", " + f.deathCause : "")}; falls {pop.falls - falls}, at {f.pos} from {a} to {b}, {f.moveMode}, {f.state}, {f.activity}, moved {f.distance:0.00} m)");
                }
                else Check(true, $"(no drop steeper than {CreaturePopulation.DropSlope}° in this world, steepest {slope:0}°: climbing and falling tests skipped)");
            }

            // ---- the activities in a running world ----
            {
                foreach (var c in pop.creatures) c.dead = true;
                sim.Advance(0.01f);
                // Start them in the densest grove (the test world is mostly bare ground).
                var live = sim.trees.Where(t => !t.dead).ToList();
                if (live.Count > 0) spot = live.OrderByDescending(t => live.Count(u => (u.pos - t.pos).sqrMagnitude < 400f)).First().pos + new Vector2(2f, 0f);
                var started = new System.Collections.Generic.List<Creature>();
                for (int i = 0; i < 6; i++) started.Add(pop.Introduce(founder, spot + new Vector2(i * 2f, 0f)));
                int births = pop.births;
                float tree = pop.treeKgEaten, water = pop.waterKgDrunk;
                var seen = new System.Collections.Generic.HashSet<CreatureActivity>();
                var modes = new System.Collections.Generic.HashSet<MoveMode>();
                var tally = new int[24];
                var aims = new System.Collections.Generic.Dictionary<string, int>();
                for (int d = 0; d < 240; d++)   // an offspring costs 3 x its body: founders need a few months to save up
                {
                    for (int k = 0; k < 4; k++)
                    {
                        sim.Advance(0.25f);
                        foreach (var c in pop.creatures) if (!c.dead) { seen.Add(c.activity); if (c.state == CreatureState.Moving) modes.Add(c.moveMode); tally[(int)c.activity * 3 + (int)c.state]++; if (c.activity == CreatureActivity.Eat) { string ak = c.aim.tree != null ? "tree" : c.aim.water ? "water" : c.aim.body != null ? "body" : c.aim.carcass != null ? "carcass" : "place"; aims[ak] = aims.TryGetValue(ak, out int n) ? n + 1 : 1; } }
                    }
                    if (d % 20 == 19)
                        sb.AppendLine($"       day {d + 1}: " + string.Join(" | ", pop.creatures.Where(c => !c.dead).Take(6).Select(c =>
                            $"E {c.energy / c.form.body.cost:0.00} ready {pop.ReadyToBreed(c, 1f)} grow {c.growth:0.00} T {c.bodyTemperature:0} stores " +
                            string.Join(",", Enumerable.Range(0, c.stores.Length).Select(i => (c.stores[i] / Mathf.Max(1e-6f, c.form.storeCapacity[i])).ToString("0.0"))))));
                }
                sb.AppendLine("       time spent: " + string.Join(", ", Enumerable.Range(0, 24).Where(i => tally[i] > 0).Select(i => $"{(CreatureActivity)(i / 3)}/{(CreatureState)(i % 3)} {tally[i]}")));
                sb.AppendLine("       eat aims: " + string.Join(", ", aims.Select(kv => kv.Key + " " + kv.Value)) + $"; inputs of one: {string.Join(" ", started[0].brainInputs.Select(v => v.ToString("0.00")))}; outputs {string.Join(" ", started[0].brainOutputs.Select(v => v.ToString("0.0")))}");
                sb.AppendLine("       deaths: " + string.Join(", ", started.Where(c => c.dead).Select(c => c.deathCause)) + $"; air here {sim.world.Temperature(sim.world.CellOf(spot), sim.Day):0} C");
                Check(pop.creatures.Count(c => !c.dead) > 0 && pop.births > births && pop.treeKgEaten > tree && pop.waterKgDrunk > water,
                      $"in 240 days six founders eat ({pop.treeKgEaten - tree:0} kg of trees), drink ({pop.waterKgDrunk - water:0} kg) and reproduce ({pop.births - births} births); {pop.creatures.Count(c => !c.dead)} alive");
                Check(seen.Contains(CreatureActivity.Eat) && seen.Contains(CreatureActivity.Reproduce), $"activities they used: {string.Join(", ", seen)}; moving by {string.Join(", ", modes)}");
            }

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
