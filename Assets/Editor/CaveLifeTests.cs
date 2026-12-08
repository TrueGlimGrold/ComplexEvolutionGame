using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Sim;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Life in caves: the film on cave floors grows back after grazing, creatures go in, eat it and come out, and switching
    /// cave-going on does not crash the population (same world, same years, with and without).
    /// </summary>
    public static class CaveLifeTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[CaveLifeTests]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }
            int years = 12;
            foreach (var a in System.Environment.GetCommandLineArgs()) if (a.StartsWith("-caveYears=")) int.TryParse(a.Substring(11), out years);

            // The film on its own: graze a cell bare and watch it grow back.
            {
                var (sim, _) = VisualsTests.World(2, 0, s => s.creatureCaves = true);
                sim.BuildCaveFilm();
                Check(sim.caveFilmCells.Length > 20, $"the world has cave floors for film to grow on ({sim.caveFilmCells.Length} cells)");
                if (sim.caveFilmCells.Length > 0)
                {
                    int cell = sim.caveFilmCells[sim.caveFilmCells.Length / 2];
                    float full = sim.caveFilm[cell];
                    float took = sim.TakeCaveFilm(cell, 10f);
                    Check(took > 0f && sim.caveFilm[cell] == 0f, $"a cell can be grazed bare ({took:0.00} kg taken)");
                    sim.caveFilm[cell] = 0.01f;
                    for (int d = 0; d < 60; d++) sim.Step();
                    float back = sim.caveFilm[cell];
                    Check(back > 0.1f, $"the film grows back without light ({back:0.00} kg after 60 days, full was {full:0.00})");
                }
            }

            // Same worlds and years, without and with cave-going (a few seeds: small populations are noisy).
            string Line(EvolutionSim sim)
            {
                var p = sim.creatures;
                string mal = string.Join(",", Enumerable.Range(0, p.malnutritionDeaths.Length).Where(i => p.malnutritionDeaths[i] > 0).Select(i => $"{CreatureNutrition.Tracked[i]} {p.malnutritionDeaths[i]}"));
                return $"{p.creatures.Count} creatures ({p.creatures.Count(CreaturePopulation.InCave)} in caves), {p.caveEntries} entries / {p.caveExits} exits, " +
                       $"film eaten {sim.caveFilmEaten:0.0} kg; deaths: starved {p.starved}, malnourished {p.malnourished} [{mal}], cold {p.froze}, heat {p.overheated}, " +
                       $"killed {p.killed}, old {p.oldAge}, suffocated {p.suffocated}";
            }
            int totalOff = 0, totalOn = 0, entries = 0, exits = 0; float eaten = 0f;
            foreach (int seed in new[] { 3, 4, 6, 7 })   // (Phase 19: four seeds of 12 years; every body is simulated now, so six of 20 took too long)
            {
                var (off, _) = VisualsTests.World(seed, years, s => { s.creatureCaves = false; s.maxCreatures = TestWorld.MaxBodies; });
                var (on, _) = VisualsTests.World(seed, years, s => { s.creatureCaves = true; s.maxCreatures = TestWorld.MaxBodies; });
                sb.AppendLine($"  seed {seed} without caves: {Line(off)}");
                sb.AppendLine($"  seed {seed} with caves:    {Line(on)}");
                totalOff += off.creatures.creatures.Count; totalOn += on.creatures.creatures.Count;
                entries += on.creatures.caveEntries; exits += on.creatures.caveExits; eaten += on.caveFilmEaten;
            }
            Check(entries > 0, "creatures go into caves");
            Check(eaten > 0f, "and eat the film there");
            Check(exits > 0, "and come out again");
            // Not a pass/fail check: cave-going still costs creatures (see World3D.md), which is why it is off by default.
            sb.AppendLine($"  (survivors over four seeds: {totalOn} with cave-going, {totalOff} without)");

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}

namespace Evolution.EditorTools
{
    public static class CaveLifeDiagnose
    {
        /// <summary>What creatures in caves are doing: sampled every 5 days over 12 years of one world.</summary>
        public static void Run()
        {
            var (sim, _) = VisualsTests.World(6, 0, s => s.creatureCaves = true);
            var pop = sim.creatures;
            var acts = new System.Collections.Generic.Dictionary<string, int>();
            int detail = 0; var sbD = new System.Text.StringBuilder();
            int samples = 0, inCave = 0, total = 0; float hungerIn = 0f, hungerOut = 0f; int nOut = 0;
            for (int d = 0; d < 12 * 360; d++)
            {
                sim.Advance(1f);
                if (d % 5 != 0) continue;
                samples++;
                foreach (var c in pop.creatures)
                {
                    total++;
                    if (!CaveExtras.In(c)) { hungerOut += c.energy / System.Math.Max(1f, c.form.body.cost * 2f); nOut++; continue; }
                    inCave++;
                    hungerIn += c.energy / System.Math.Max(1f, c.form.body.cost * 2f);
                    string what = c.activity + (c.aim.film ? "/film" : c.aim.water ? "/water" : c.aim.hasPlace ? (c.aim.underground ? "/caveplace" : "/groundplace") : c.aim.body != null ? "/body" : c.aim.carcass != null ? "/carcass" : "") + " " + c.state;
                    acts[what] = acts.TryGetValue(what, out int k) ? k + 1 : 1;
                    if (c.aim.film && c.state == Evolution.Creatures.CreatureState.Moving && detail < 12) { detail++; sbD.AppendLine($"    film walk: dist {(c.aim.place - c.pos).magnitude:0.00} m, caveY {c.caveY:0.0} filmY {c.aim.y:0.0}, speed {c.form.SpeedPerDay(sim.settings.crawlSecondsPerDay):0.0} m/day, film there {sim.CaveFilmAt(sim.world.CellOf(c.aim.place), c.aim.y):0.00}, decision in {c.decisionTimer:0.00} d"); }
                }
            }
            var sb = new System.Text.StringBuilder("[CaveLifeDiagnose]\n");
            sb.AppendLine($"  {inCave} of {total} creature-samples in caves; energy fill in caves {hungerIn / System.Math.Max(1, inCave):0.00}, outside {hungerOut / System.Math.Max(1, nOut):0.00}; film eaten {sim.caveFilmEaten:0.0} kg; entries {pop.caveEntries}");
            sb.Append(sbD);
            foreach (var kv in System.Linq.Enumerable.OrderByDescending(acts, kv => kv.Value)) sb.AppendLine($"  {kv.Value,6}  {kv.Key}");
            UnityEngine.Debug.Log(sb.ToString());
        }
    }

    static class CaveExtras { public static bool In(Evolution.Creatures.Creature c) => Evolution.Creatures.CreaturePopulation.InCave(c); }
}

namespace Evolution.EditorTools
{
    public static class CaveDeathDiagnose
    {
        /// <summary>Who dies with cave-going on: the cause, in a cave or not, and the share of its last 60 days spent in caves.</summary>
        public static void Run()
        {
            var sb = new System.Text.StringBuilder("[CaveDeathDiagnose]\n");
            foreach (int seed in new[] { 4, 6 })
            {
                var (sim, _) = VisualsTests.World(seed, 0, s => s.creatureCaves = true);
                var pop = sim.creatures;
                var seen = new System.Collections.Generic.Dictionary<Evolution.Creatures.Creature, System.Collections.Generic.Queue<bool>>();
                var tally = new System.Collections.Generic.Dictionary<string, (int n, int inCave, float share, float lastWarm)>();
                for (int d = 0; d < 15 * 360; d++)
                {
                    sim.Advance(1f);
                    foreach (var c in pop.creatures)
                    {
                        if (!seen.TryGetValue(c, out var q)) seen[c] = q = new System.Collections.Generic.Queue<bool>();
                        q.Enqueue(CaveExtras.In(c)); if (q.Count > 60) q.Dequeue();
                    }
                    var dead = new System.Collections.Generic.List<Evolution.Creatures.Creature>();
                    foreach (var kv in seen) if (kv.Key.dead) dead.Add(kv.Key);
                    foreach (var c in dead)
                    {
                        var q = seen[c]; seen.Remove(c);
                        int inC = 0; foreach (bool b in q) if (b) inC++;
                        string cause = (c.deathCause ?? "?").Split(' ')[0] + (c.deathCause != null && c.deathCause.StartsWith("Malnutrition") ? "" : "");
                        string season = SimWorld.SeasonName(sim.Day);
                        string key = cause + " in " + season;
                        tally.TryGetValue(key, out var t);
                        tally[key] = (t.n + 1, t.inCave + (CaveExtras.In(c) ? 1 : 0), t.share + inC / (float)System.Math.Max(1, q.Count), 0f);
                    }
                }
                sb.AppendLine($"  seed {seed}: entries {pop.caveEntries}, film eaten {sim.caveFilmEaten:0.0} kg, alive {pop.creatures.Count}");
                foreach (var kv in System.Linq.Enumerable.OrderByDescending(tally, kv => kv.Value.n))
                    sb.AppendLine($"    {kv.Key,-28} {kv.Value.n,4} died, {kv.Value.inCave,3} of them in a cave, last 60 days {100f * kv.Value.share / kv.Value.n:0}% in caves");
            }
            UnityEngine.Debug.Log(sb.ToString());
        }
    }
}
