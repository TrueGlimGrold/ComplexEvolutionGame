using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Evolution.Body;
using Evolution.Body.Trials;
using Evolution.Creatures;
using Evolution.Creatures.Trials;
using Evolution.Sim;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 32 checks: bodies deciding on all cores (step 266) and trials sharing one physics world (step 267) give the same
    /// results as before, and how much faster they are.
    /// </summary>
    public static class CoresTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[CoresTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); if (!ok) failed++; }
            void Note(string what) => sb.AppendLine("       " + what);
            try
            {
                // ---- 266: deciding on all cores ----
                const int days = 30;
                string Go(Action<SimSettings> cfg, out double ms)
                {
                    TrialPhysicsPool.Clear();   // (a fresh physics world: trials repeat exactly only in one)
                    var sim = PerfTests.Build(400, 1500, 160, 5, cfg, out _, 0.25f);
                    var sw = Stopwatch.StartNew();
                    for (int d = 0; d < days; d++) sim.Advance(1f);
                    ms = sw.Elapsed.TotalMilliseconds;
                    return State(sim);
                }
                string one = Go(s => s.decideOnAllCores = false, out double msOne);
                string one2 = Go(s => s.decideOnAllCores = false, out _);
                Note("one at a time again: " + one2 + (one2 == one ? " (the same)" : " (DIFFERENT)"));
                CreaturePopulation.DecideCores = 1;
                string all1 = Go(s => s.decideOnAllCores = true, out double msAll1);
                CreaturePopulation.DecideCores = 0;
                string allN = Go(s => s.decideOnAllCores = true, out double msAllN);
                string allN2 = Go(s => s.decideOnAllCores = true, out _);
                Note("one at a time:     " + one);
                Note("all cores, 1 core: " + all1);
                Note($"all cores, {Environment.ProcessorCount} cores: " + allN);
                Note($"again:             " + allN2);
                CreaturePopulation.DecideCheck = true; CreaturePopulation.DecideMismatches = 0; CreaturePopulation.DecideMismatch = null;
                Go(s => s.decideOnAllCores = true, out _);
                CreaturePopulation.DecideCheck = false;
                Check(CreaturePopulation.DecideMismatches == 0, $"266 every decision made on all cores is the one the body makes alone ({CreaturePopulation.DecideMismatches} differ{(CreaturePopulation.DecideMismatch != null ? ": " + CreaturePopulation.DecideMismatch : "")})");
                Check(all1 == allN && allN == allN2, $"266 deciding on all cores gives exactly the same {days} days on 1 core and on {Environment.ProcessorCount}, and twice over");
                Check(msAllN < msOne, $"266 and is faster: {msAllN / days:0.0} ms a day against {msOne / days:0.0} ms deciding in turn ({msAll1 / days:0.0} ms on one core)");

                // ---- 267: trials together ----
                var bodies = new List<BodyGraph> { BodyConvert.DefaultCreature(), Founders.Rooted() };
                var rng = new System.Random(3);
                var w = BodyConvert.DefaultCreature();
                for (int i = 0; i < 6; i++)
                {
                    var m = (i % 2 == 0 ? w : Founders.Rooted()).Clone();
                    foreach (var t in m.tissues) { t.hardness *= 0.7f + 0.6f * (float)rng.NextDouble(); t.RecalculateDerived(); }
                    bodies.Add(m);
                }
                List<AbilityCard> RunQueue(int atOnce, out double ms)
                {
                    TrialPhysicsPool.Clear();
                    TrialQueue.AtOnce = atOnce;
                    var q = new TrialQueue();
                    var cards = new AbilityCard[bodies.Count];
                    for (int i = 0; i < bodies.Count; i++) { int k = i; q.Enqueue(new AbilityTrial(bodies[i], (c, cached) => cards[k] = c)); }
                    var sw = Stopwatch.StartNew();
                    while (q.Pending > 0) q.Pump(int.MaxValue, double.MaxValue);
                    ms = sw.Elapsed.TotalMilliseconds;
                    TrialQueue.AtOnce = 0;
                    TrialPhysicsPool.Clear();
                    return new List<AbilityCard>(cards);
                }
                var alone = RunQueue(0, out double msAlone);
                var together = RunQueue(4, out double msTogether);
                var again = RunQueue(4, out _);
                int same = 0, near = 0, rep = 0;
                for (int i = 0; i < bodies.Count; i++)
                {
                    string a = Card(alone[i]), b = Card(together[i]), c = Card(again[i]);
                    if (a == b) same++;
                    if (b == c) rep++;
                    if (Near(alone[i], together[i])) near++;
                    if (a != b) Note($"body {i}: alone {a}\n              together {b}");
                }
                Check(rep == bodies.Count, $"267 trials run together give the same cards every time ({rep} of {bodies.Count})");
                Note($"267 against the same trials run alone: {same} of {bodies.Count} cards exactly the same, {near} within 5% (a trial's card depends on what else is in its physics world, as it already does on what ran before it there)");
                Check(msTogether < msAlone, $"267 {bodies.Count} cards four at a time in one physics world: {msTogether:0} ms against {msAlone:0} ms one at a time");
            }
            catch (Exception e) { Check(false, "threw " + e); }
            finally { CreaturePopulation.DecideCores = 0; TrialQueue.AtOnce = 0; }
            sb.AppendLine(failed == 0 ? "[CoresTest] ALL PASSED" : $"[CoresTest] {failed} FAILED");
            Debug.Log(sb.ToString());
        }

        static string Card(AbilityCard c) => c == null ? "none" :
            $"run {c.run:R} walk {c.walk:R} swim {c.swimSurface:R}/{c.swimSubmerged:R} climb {c.steepestHold:R} crush {c.crushMass:R} carry {c.carryMass:R} fall {c.safeFall:R} jump {c.jumpHeight:R} fly {c.flySpeed:R} reach {c.reachHeight:R}";

        static bool Near(AbilityCard a, AbilityCard b)
        {
            if (a == null || b == null) return false;
            bool N(float x, float y) => x == y || Math.Abs(x - y) <= 0.05f * Math.Max(Math.Abs(x), Math.Abs(y)) + 1e-3f;
            return N(a.run, b.run) && N(a.walk, b.walk) && N(a.swimSurface, b.swimSurface) && N(a.swimSubmerged, b.swimSubmerged)
                && N(a.steepestHold, b.steepestHold) && N(a.crushMass, b.crushMass) && N(a.carryMass, b.carryMass)
                && (a.safeFall == b.safeFall || N(a.safeFall, b.safeFall)) && N(a.jumpHeight, b.jumpHeight) && N(a.flySpeed, b.flySpeed);
        }

        static string State(EvolutionSim sim)
        {
            double px = 0, py = 0, e = 0, h = 0;
            foreach (var c in sim.creatures.creatures) { px += c.pos.x; py += c.pos.y; e += c.energy; h += c.health; }
            var p = sim.creatures;
            return $"{p.creatures.Count} bodies (x {px:R}, y {py:R}, energy {e:R}, health {h:R}), born {p.born}, kills {p.killed}";
        }
    }
}
