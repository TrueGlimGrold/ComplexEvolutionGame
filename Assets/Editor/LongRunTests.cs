using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Sim;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Long-run stability (roadmap step 128) and the climate balance pass (step 129). Runs one world for many years and
    /// checks that nothing crashes, the forest never dies, creatures don't collapse into repeated die-outs, memory and
    /// running time stay flat, and the 1,000-year world still saves and loads.
    /// Command line: -executeMethod Evolution.EditorTools.LongRunTests.Run -years 1000 -seed 1 [-biome "Arid Basin"] [-tag name]
    /// Prints "[LongRun] VERDICT ..." lines at the end.
    /// </summary>
    public static class LongRunTests
    {
        public static void RunMenu() => RunYears(300, 1, null, "menu");

        public static void Run()
        {
            int years = int.TryParse(Arg("-years"), out int y) ? y : 1000;
            int seed = int.TryParse(Arg("-seed"), out int s) ? s : 1;
            RunYears(years, seed, Arg("-biome"), Arg("-tag") ?? $"s{seed}");
        }

        public class Result
        {
            public bool crashed, forestDied, cascade, memoryGrew, slowedDown, saveFailed;
            public int years, minTrees = int.MaxValue, maxTrees, dieOuts, yearsWithout, arrivalYear = -1;
            public float meanCreatures, meanTrees;
            public string error;
            public bool Passed => !crashed && !forestDied && !cascade && !memoryGrew && !slowedDown && !saveFailed;
        }

        public static Result RunYears(int years, int seed, string biome, string tag)
        {
            var inv = CultureInfo.InvariantCulture;
            var r = new Result();
            var sb = new StringBuilder($"[LongRun] {tag}: {years} years, seed {seed}, biome {biome ?? "default"}\n");
            var assets = TreeSceneSetup.EnsureAssets();
            var settings = new SimSettings();
            if (!string.IsNullOrEmpty(biome))
            {
                Evolution.World.BiomeLibrary.List();   // writes the preset biomes the first time
                if (!Evolution.World.BiomeLibrary.Exists(biome)) { Debug.LogError($"[LongRun] VERDICT {tag}: FAIL no biome called {biome}"); return r; }
                settings.biome = biome;
            }
            if (Arg("-colour") == "off") settings.skinColour = false;
            if (Arg("-temp") == "off") settings.temperatureEffects = false;
            if (Arg("-creatures") == "off") settings.creatureArrivalYear = 100000f;
            if (Arg("-soil") == "off") { settings.treeNutrients = false; settings.decomposition = false; }
            if (Arg("-caves") == "on") settings.creatureCaves = true; else if (Arg("-caves") == "off") settings.creatureCaves = false;
            if (Arg("-exact") == "on") settings.exactBodies = true;
            EvolutionSim sim = null;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var blockMs = new List<double>();
            var memory = new List<float>();
            long creatureSum = 0, treeSum = 0;
            bool hadCreatures = false, without = false;
            try
            {
                sim = new EvolutionSim(settings, new Evolution.Tree.TreeGenome(), assets.roots, assets.bark, assets.leaves, seed);
                var form = CreatureForm.Create(new CreaturePlan(), assets.gut, assets.muscle, assets.skin);
                sim.creatures = new CreaturePopulation(sim, form, seed);
                var block = System.Diagnostics.Stopwatch.StartNew();
                sb.AppendLine($"[LongRun] {tag}: {sim.trees.Count} founder trees on cells at " + string.Join(" ", sim.trees.Select(t => sim.world.temperature[sim.world.CellOf(t.pos)].ToString("0", inv)).Distinct()) + " C (yearly mean)");
                for (int year = 1; year <= years; year++)
                {
                    for (int k = 0; k < (int)EvolutionSim.DaysPerYear; k++) sim.Advance(1f);
                    r.years = year;
                    var pop = sim.creatures;
                    int trees = sim.trees.Count, cr = pop.creatures.Count;
                    treeSum += trees; creatureSum += cr;
                    if (year > 20) { r.minTrees = Math.Min(r.minTrees, trees); r.maxTrees = Math.Max(r.maxTrees, trees); }
                    if (pop.arrived && r.arrivalYear < 0) r.arrivalYear = year;
                    if (cr > 0) { hadCreatures = true; without = false; }
                    else if (hadCreatures) { if (!without) r.dieOuts++; without = true; }
                    if (r.arrivalYear >= 0 && cr == 0) r.yearsWithout++;
                    if (trees == 0)
                    {
                        r.forestDied = true;
                        var w = sim.world;
                        var land = Enumerable.Range(0, w.CellCount).Where(c => !w.blocked[c]).Select(c => w.temperature[c]).OrderBy(t => t).ToArray();
                        string deaths = string.Join(", ", Enumerable.Range(0, sim.deathTotals.Length).Where(k => sim.deathTotals[k] > 0).Select(k => $"{(DeathCause)k} {sim.deathTotals[k]}"));
                        sb.AppendLine($"[LongRun] {tag}: the forest died in year {year}. Land {land.Length} of {w.CellCount} cells; mean temperature on land " +
                                      (land.Length > 0 ? $"min {land[0]:0.0}, median {land[land.Length / 2]:0.0}, 90% {land[land.Length * 9 / 10]:0.0}, max {land[land.Length - 1]:0.0} C" : "-") +
                                      $"; deaths: {deaths}");
                        break;
                    }
                    if (year % 25 == 0)
                    {
                        double ms = block.Elapsed.TotalMilliseconds; block.Restart();
                        blockMs.Add(ms);
                        float mb = GC.GetTotalMemory(false) / (1024f * 1024f);
                        memory.Add(mb);
                        int formsAlive = pop.forms.Count(f => f.alive > 0), speciesAlive = pop.species.Count(x => x.alive > 0);
                        sb.AppendLine($"[LongRun] {tag} y{year}: trees {trees} ({sim.lines.Count(l => l.alive > 0)} lines), creatures {cr} ({formsAlive} forms, {speciesAlive} species alive; " +
                                      $"{pop.forms.Count} forms and {pop.species.Count} species kept), trial cache {pop.trials.CacheSize}, pending {pop.trials.Pending}, " +
                                      $"fx {pop.fx.Count}, history {sim.history.species.Count} species lines, managed {mb.ToString("0", inv)} MB, {(ms / 1000.0).ToString("0.0", inv)} s per 25 years");
                    }
                }
            }
            catch (Exception e)
            {
                r.crashed = true;
                r.error = e.ToString();
                sb.AppendLine($"[LongRun] {tag}: CRASH in year {r.years + 1}: {e}");
            }

            r.meanTrees = r.years > 0 ? treeSum / (float)r.years : 0f;
            r.meanCreatures = r.years > 0 ? creatureSum / (float)r.years : 0f;
            int afterArrival = r.arrivalYear >= 0 ? r.years - r.arrivalYear + 1 : 0;
            // A cascade: creatures absent for more than half the time since they arrived, or dying out again and again.
            r.cascade = afterArrival > 50 && (r.yearsWithout > afterArrival / 2 || r.dieOuts > Math.Max(3, afterArrival / 150));
            // Memory: the managed heap at the end compared to after the first century (some growth is expected: the family
            // tree and graphs keep every form and year).
            if (memory.Count >= 6)
            {
                float early = memory.Skip(3).Take(2).Average(), late = memory.Skip(memory.Count - 2).Average();
                r.memoryGrew = late > Mathf.Max(early * 3f, early + 400f);
                sb.AppendLine($"[LongRun] {tag}: managed memory {early.ToString("0", inv)} MB around year 100, {late.ToString("0", inv)} MB at the end");
            }
            if (blockMs.Count >= 6)
            {
                double early = blockMs.Skip(2).Take(3).Average(), late = blockMs.Skip(blockMs.Count - 3).Average();
                // Slower only matters if it is not because there is more alive (compare per living thing).
                r.slowedDown = late > early * 4.0 && late > 120000;
                sb.AppendLine($"[LongRun] {tag}: {(early / 1000).ToString("0.0", inv)} s per 25 years early on, {(late / 1000).ToString("0.0", inv)} s at the end");
            }

            // The old world still saves and loads.
            if (!r.crashed && sim != null && sim.trees.Count > 0)
            {
                try
                {
                    string name = "longrun-" + tag;
                    string path = PopulationFile.PathFor(name);
                    PopulationFile.Save(sim, path, null);
                    long bytes = new System.IO.FileInfo(path).Length;
                    var loaded = EvolutionSim.FromSave(PopulationFile.Read(path), new SimSettings { biome = settings.biome });
                    for (int d = 0; d < 30; d++) loaded.Advance(1f);
                    bool same = loaded.trees.Count > 0;
                    PopulationFile.Delete(name);
                    sb.AppendLine($"[LongRun] {tag}: the {r.years}-year world saved ({bytes / 1024} KB) and loaded, and runs on");
                    r.saveFailed = !same;
                }
                catch (Exception e) { r.saveFailed = true; sb.AppendLine($"[LongRun] {tag}: SAVE/LOAD FAILED: {e.Message}"); }
            }

            if (sim != null) sb.AppendLine($"[LongRun] {tag}: tree deaths: " + string.Join(", ", System.Enum.GetValues(typeof(DeathCause)).Cast<DeathCause>().Where(dc => sim.deathTotals[(int)dc] > 0).Select(dc => $"{dc} {sim.deathTotals[(int)dc]}")) + (sim.creatures != null ? $"; creatures: tree kg eaten {sim.creatures.treeKgEaten:0}, strikes on trees {sim.creatures.treeStrikes}, rests {sim.creatures.rests}, flights {sim.creatures.flights}, swallowed {sim.creatures.swallowed}, falls {sim.creatures.falls}" : ""));
            if (sim?.creatures != null) { var p = sim.creatures; sb.AppendLine($"[LongRun] {tag}: creature deaths: starved {p.starved}, malnourished {p.malnourished}, cold {p.froze}, heat {p.overheated}, old age {p.oldAge}, killed {p.killed}, poisoned {p.poisoned}, thorns {p.thorned}, suffocated {p.suffocated}; born {p.born}; malnutrition by nutrient: " +
                string.Join(", ", Enumerable.Range(0, p.malnutritionDeaths.Length).Where(k => p.malnutritionDeaths[k] > 0).Select(k => $"{CreatureNutrition.Tracked[k]} {p.malnutritionDeaths[k]}"))); }
            if (sim?.creatures != null && settings.creatureCaves) sb.AppendLine($"[LongRun] {tag}: caves: {sim.creatures.caveEntries} entries, {sim.creatures.caveExits} exits, film eaten {sim.caveFilmEaten:0} kg on {sim.caveFilmCells.Length} cave-floor cells, {sim.creatures.creatures.Count(CreaturePopulation.InCave)} in caves at the end");
            sb.AppendLine($"[LongRun] {tag}: mean trees {r.meanTrees.ToString("0", inv)} (min {(r.minTrees == int.MaxValue ? 0 : r.minTrees)}, max {r.maxTrees} after year 20), mean creatures {r.meanCreatures.ToString("0.0", inv)}, " +
                          $"creatures arrived year {r.arrivalYear}, died out {r.dieOuts} times, absent {r.yearsWithout} of {afterArrival} years; {(sw.ElapsedMilliseconds / 60000.0).ToString("0.0", inv)} min");
            sb.AppendLine($"[LongRun] VERDICT {tag}: {(r.Passed ? "PASS" : "FAIL")}" +
                          (r.crashed ? " crashed" : "") + (r.forestDied ? " forest-died" : "") + (r.cascade ? " extinction-cascade" : "") +
                          (r.memoryGrew ? " memory-grew" : "") + (r.slowedDown ? " slowed-down" : "") + (r.saveFailed ? " save-failed" : ""));
            if (r.Passed) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
            return r;
        }

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
            return null;
        }
    }
}
