using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>Tuning aid for Phase 16: runs the default world and reports what creatures spend their time on, year by year.</summary>
    public static class ActivityDiag
    {
        public static void Run()
        {
            var sb = new StringBuilder("[ActivityDiag]\n");
            var assets = TreeSceneSetup.EnsureAssets();
            var s = new SimSettings();
            var sim = new EvolutionSim(s, new Evolution.Tree.TreeGenome(), assets.roots, assets.bark, assets.leaves, 1);
            sim.creatures = new CreaturePopulation(sim, CreatureForm.Create(new CreaturePlan(), assets.gut, assets.muscle, assets.skin), 1);
            var pop = sim.creatures;
            int day = 0;
            while (!pop.arrived && day < 365 * 40) { sim.Advance(1f); day++; }
            sb.AppendLine($"arrived day {day}, {pop.creatures.Count} creatures, {sim.trees.Count} trees");
            var tr = pop.creatures[0];
            int wi = CreatureNutrition.WaterIndex;
            for (int d = 0; d < 40 && !tr.dead; d++)
            {
                sim.Advance(1f);
                sb.AppendLine($"   d{d}: {tr.activity}/{tr.state} aim {(tr.aim.tree != null ? "tree" : tr.aim.water ? "water" : tr.aim.Ref != null ? "other" : "place")} {(tr.aim.Pos - tr.pos).magnitude:0.0} m, water {tr.stores[wi] / tr.form.storeCapacity[wi]:0.00} (need {tr.form.dailyNeeds[wi]:0.0}/day, cap {tr.form.storeCapacity[wi]:0}), E {tr.energy / tr.form.body.cost:0.00}, H {tr.health:0.00}, timer {tr.decisionTimer:0.0}, eatT {tr.eatTimer:0.0}, scores {string.Join(" ", tr.brainOutputs.Select(v => v.ToString("0.0")))}");
            }
            for (int year = 0; year < 4; year++)
            {
                var tally = new int[24];
                var deaths = new System.Collections.Generic.Dictionary<string, int>();
                var aims = new System.Collections.Generic.Dictionary<string, int>();
                float tree0 = pop.treeKgEaten, water0 = pop.waterKgDrunk; int births0 = pop.births;
                float eSum = 0f; int eN = 0, ready = 0, leafN = 0, barkN = 0, switches = 0, arrivals = 0, trips = 0;
                var lastAim = new System.Collections.Generic.Dictionary<Creature, object>();
                var lastState = new System.Collections.Generic.Dictionary<Creature, CreatureState>();
                for (int d = 0; d < 365; d++)
                {
                    for (int k = 0; k < 1; k++)
                    {
                        var before = new System.Collections.Generic.List<Creature>(pop.creatures);
                        sim.Advance(1f);
                        foreach (var g in before) if (g.dead) { string why = g.deathCause + (g.aim.water ? "@water" : g.activity == CreatureActivity.Eat ? "@eat" : "@" + g.activity) + $"(w{g.stores[CreatureNutrition.WaterIndex] / g.form.storeCapacity[CreatureNutrition.WaterIndex]:0.0},g{g.growth:0.0})"; deaths[why] = deaths.TryGetValue(why, out int dn) ? dn + 1 : 1; }
                        foreach (var c in pop.creatures)
                        {
                            if (c.dead) continue;
                            tally[(int)c.activity * 3 + (int)c.state]++;
                            if (c.state == CreatureState.Acting && c.aim.tree != null) { if (c.eatingLeaves) leafN++; else barkN++; }
                            if (lastAim.TryGetValue(c, out var la) && lastState[c] == CreatureState.Moving)
                            {
                                if (c.state == CreatureState.Acting) arrivals++;
                                else if (c.state == CreatureState.Moving && c.aim.Ref != la && la != null) switches++;
                            }
                            if (c.state == CreatureState.Moving && c.aim.Ref != null && (!lastAim.TryGetValue(c, out var lb) || lb != c.aim.Ref)) trips++;
                            lastAim[c] = c.aim.Ref; lastState[c] = c.state;
                            string ak = c.aim.tree != null ? "tree" : c.aim.water ? "water" : c.aim.body != null ? "body" : c.aim.carcass != null ? "carcass" : "place";
                            string key = c.activity + ":" + ak;
                            aims[key] = aims.TryGetValue(key, out int n) ? n + 1 : 1;
                            eSum += c.energy / c.form.body.cost; eN++;
                            if (pop.ReadyToBreed(c, 1f)) ready++;
                        }
                    }
                }
                int total = tally.Sum();
                sb.AppendLine($"year {year + 1}: {pop.creatures.Count} alive, births {pop.births - births0}, tree kg {pop.treeKgEaten - tree0:0}, water kg {pop.waterKgDrunk - water0:0}, " +
                              $"mean energy {eSum / Mathf.Max(1, eN):0.00} body costs, ready {100f * ready / Mathf.Max(1, eN):0}% of samples; trips {trips}, arrivals {arrivals}, switched mid-trip {switches}, eating leaves {100f * leafN / Mathf.Max(1, leafN + barkN):0}%");
                sb.AppendLine("   states: " + string.Join(", ", Enumerable.Range(0, 24).Where(i => tally[i] > 0).Select(i => $"{(CreatureActivity)(i / 3)}/{(CreatureState)(i % 3)} {100f * tally[i] / total:0}%")));
                sb.AppendLine("   aims: " + string.Join(", ", aims.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {100f * kv.Value / total:0}%")));
                sb.AppendLine("   deaths: " + string.Join(", ", deaths.OrderByDescending(kv => kv.Value).Take(10).Select(kv => kv.Key + " " + kv.Value)));
                var c0 = pop.creatures.FirstOrDefault(c => !c.dead);
                var alive = pop.creatures.Where(c => !c.dead).ToList();
                var adults = alive.Where(c => c.growth >= 0.999f).ToList();
                if (alive.Count > 0)
                    sb.AppendLine($"   end of year: {adults.Count} grown of {alive.Count}; growth {string.Join(" ", alive.Take(12).Select(c => c.growth.ToString("0.00")))}; adult energy {string.Join(" ", adults.Take(12).Select(c => (c.energy / c.form.body.cost).ToString("0.00")))}; " +
                                  $"need {(adults.Count > 0 ? adults[0].form.body.cost * (0.5f + 1.5f * adults[0].form.plan.birthSize) / adults[0].form.body.cost : 0f):0.00}; birthSize {pop.founder.plan.birthSize:0.00}, maturity {pop.MaturityDays(pop.founder):0} days, lifespan {pop.founder.body.lifespanDays:0} days");
                if (c0 != null)
                    sb.AppendLine($"   one: inputs {string.Join(" ", c0.brainInputs.Select(v => v.ToString("0.00")))}; best scores {string.Join(" ", c0.brainOutputs.Select(v => v.ToString("0.0")))}; speed/day {c0.form.SpeedPerDay(s.crawlSecondsPerDay):0.0} m; cost {c0.form.body.cost:0}, upkeep {c0.form.body.energyUpkeep:0.00}/day, brain {c0.form.BrainEnergyPerDay(s):0.00}/day, move {c0.form.MoveCostPerMetre(s):0.00}/m, hidden {c0.form.brain.Hidden}, card walk {c0.form.ability?.walk:0.000} run {c0.form.ability?.run:0.000}");
                if (pop.creatures.Count == 0) break;
            }
            Debug.Log(sb.ToString());
        }
    }
}
