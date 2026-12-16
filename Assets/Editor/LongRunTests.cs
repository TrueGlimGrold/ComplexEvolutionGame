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
    /// Command line: -executeMethod Evolution.EditorTools.LongRunTests.Run -years 1000 -seed 1 [-biome "Paradise (dry)"] [-tag name]
    /// Prints "[LongRun] VERDICT ..." lines at the end.
    /// </summary>
    public static class LongRunTests
    {
        public static void RunMenu() => RunYears(300, 1, null, "menu");

        public static void Run()
        {
            // Test tiers (designer, 2026-12-09): no test runs over an hour. -check quick: 60 years within 15 minutes (the usual check);
            // -check phase: 150 years within 60 minutes (before a push). A run that reaches its time limit stops and fails as timed-out.
            string check = Arg("-check");
            int years = int.TryParse(Arg("-years"), out int y) ? y : check == "phase" ? 150 : 60;
            double minutes = double.TryParse(Arg("-minutes"), NumberStyles.Float, CultureInfo.InvariantCulture, out double m) ? m : check == "quick" ? 15 : 60;
            int seed = int.TryParse(Arg("-seed"), out int s) ? s : 1;
            RunYears(years, seed, Arg("-biome"), Arg("-tag") ?? $"s{seed}", Math.Min(60.0, minutes));
        }

        public class Result
        {
            public bool crashed, forestDied, cascade, memoryGrew, slowedDown, saveFailed, timedOut, climateFailed;
            public int years, minTrees = int.MaxValue, maxTrees, dieOuts, yearsWithout, arrivalYear = -1;
            public float meanCreatures, meanTrees;
            public string error;
            public bool Passed => !timedOut && !crashed && !forestDied && !cascade && !memoryGrew && !slowedDown && !saveFailed && !climateFailed;
        }

        public static Result RunYears(int years, int seed, string biome, string tag, double minutes = 60.0)
        {
            var inv = CultureInfo.InvariantCulture;
            var r = new Result();
            var sb = new StringBuilder($"[LongRun] {tag}: {years} years, seed {seed}, biome {biome ?? "default"}\n");
            var assets = TreeSceneSetup.EnsureAssets();
            var settings = TestWorld.Small(new SimSettings());
            bool regionsWorld = Environment.GetCommandLineArgs().Contains("-biomesworld") || Environment.GetCommandLineArgs().Contains("-painted") || Environment.GetCommandLineArgs().Contains("-ownbiome");
            if (!regionsWorld) biome ??= Evolution.World.EvolvingBiomes.ParadiseWater;   // a whole world is an evolving biome, as the menu offers (paradise by default); "plain" runs the old landscape
            if (biome == "plain") biome = null;
            if (!string.IsNullOrEmpty(biome))
            {
                Evolution.World.BiomeLibrary.List();   // writes the preset biomes the first time
                if (!Evolution.World.BiomeLibrary.Exists(biome)) { Debug.LogError($"[LongRun] VERDICT {tag}: FAIL no biome called {biome}"); return r; }
                settings.biome = biome;
            }
            // Phase 21 (step 202): -painted runs a painted world of all the starter biomes.
            if (Arg("-painted") != null || Environment.GetCommandLineArgs().Contains("-painted"))
            {
                Evolution.World.BiomeLibrary.List();
                settings.regions = PaintedWorld();
                sb.AppendLine("  painted world: " + string.Join(", ", settings.regions.biomes));
            }
            // Phase 23 (step 214): -biomesworld runs the world of evolving biomes (on tiles).
            if (Environment.GetCommandLineArgs().Contains("-biomesworld")) { Evolution.World.BiomeLibrary.List(); settings.regions = TiledWorld.BiomesWorld(); sb.AppendLine("  the world of evolving biomes: " + string.Join(", ", settings.regions.biomes)); }
            // Designer 2026-12-16: -ownbiome runs the evolution scene's world: one biome of the player's own (new, from the paradise with water) on the ladder.
            if (Environment.GetCommandLineArgs().Contains("-ownbiome"))
            {
                var own = TiledWorld.NewOwnBiome("Biome 1", 1);
                settings.ownBiomes = new List<Evolution.World.BiomeLevel> { own };
                settings.biome = own.biome; settings.regions = new Evolution.World.RegionMap(1, own.biome); settings.biomeTiles = true; settings.keepBiomeLevels = false;
                sb.AppendLine("  the evolution scene's world: one biome of its own (1:1) on the ladder");
            }
            // -set name=value[,name=value...]: any simulation setting (numbers and on/off), for balance experiments.
            if (Environment.GetCommandLineArgs().Contains("-nolifemass")) CreatureForm.LifespanByMass = false;   // step 207c off (for comparisons)
            if (Environment.GetCommandLineArgs().Contains("-nocaps")) settings.populationCaps = false;   // Phase 31 (step 264): no caps on bodies
            if (Arg("-moverblend") != null && float.TryParse(Arg("-moverblend"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float moverBlend)) Evolution.Body.Founders.MoverTowardRooted = moverBlend;   // (tuning the moving founder)
            if (Environment.GetCommandLineArgs().Contains("-noladder")) settings.scaleLadder = false;   // (for comparisons)
            if (Arg("-turndays") != null && float.TryParse(Arg("-turndays"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float td)) settings.biomeTurnDays = td;
            { var fr = Evolution.Body.Founders.RootedForm(); var fm = CreatureForm.FromGraph(Evolution.Body.Founders.Mover()); sb.AppendLine($"  founders: still {fr.body.mass:0.###} kg, tissues live {fr.body.lifespanDays:0} days, lives {fr.Lifespan:0}; mover {fm.body.mass:0.###} kg, tissues live {fm.body.lifespanDays:0} days, lives {fm.Lifespan:0}"); }
            if (Arg("-founder") is string founderSets)   // tuning the founders' bodies: -founder MoverIntake=0.25,MoverScale=0.3
            {
                foreach (var kv in founderSets.Split(','))
                {
                    var p = kv.Split('='); var fi = typeof(Evolution.Body.Founders).GetField(p[0].Trim());
                    if (fi == null || p.Length != 2 || fi.FieldType != typeof(float)) { sb.AppendLine($"  unknown founder setting {kv}"); continue; }
                    fi.SetValue(null, float.Parse(p[1], CultureInfo.InvariantCulture));
                    sb.AppendLine($"  founder {p[0]} = {p[1]}");
                }
                Evolution.Body.Founders.Reset();
            }
            if (Arg("-set") is string sets)
                foreach (var kv in sets.Split(','))
                {
                    var p = kv.Split('='); var fi = typeof(SimSettings).GetField(p[0].Trim());
                    if (fi == null || p.Length != 2) { sb.AppendLine($"  unknown setting {kv}"); continue; }
                    if (fi.FieldType == typeof(float)) fi.SetValue(settings, float.Parse(p[1], CultureInfo.InvariantCulture));
                    else if (fi.FieldType == typeof(int)) fi.SetValue(settings, int.Parse(p[1], CultureInfo.InvariantCulture));
                    else if (fi.FieldType == typeof(bool)) fi.SetValue(settings, p[1] == "on" || p[1] == "true");
                    sb.AppendLine($"  setting {p[0]} = {p[1]}");
                }
            if (Arg("-colour") == "off") settings.skinColour = false;
            if (Arg("-temp") == "off") settings.temperatureEffects = false;
            if (Arg("-creatures") == "off") settings.creatureArrivalYear = 100000f;
            if (Arg("-soil") == "off") { settings.soilNutrients = false; settings.decomposition = false; }
            if (Arg("-caves") == "on") settings.creatureCaves = true; else if (Arg("-caves") == "off") settings.creatureCaves = false;
            EvolutionSim sim = null;
            TiledWorld tw = null;   // Phase 22: -tiles runs the world as biome tiles
            bool tiled = Environment.GetCommandLineArgs().Contains("-tiles") || Environment.GetCommandLineArgs().Contains("-biomesworld") || Environment.GetCommandLineArgs().Contains("-ownbiome");
            bool profile = Environment.GetCommandLineArgs().Contains("-profile");   // where the time goes (SimProfiler sections)
            if (profile) { SimProfiler.Reset(); SimProfiler.enabled = true; }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var blockMs = new List<double>();
            var memory = new List<float>();
            long creatureSum = 0, treeSum = 0;
            bool hadCreatures = false, without = false;
            try
            {
                if (tiled) { tw = new TiledWorld(settings, settings.regions, seed); sim = tw.founderTile.sim; sb.AppendLine($"  tiles: {string.Join(", ", tw.tiles.Select(t => t.Name + " (" + t.squares.Count + " squares)"))}; founders in {tw.founderTile.Name}"); }
                else sim = EvolutionSim.NewWorld(settings, seed);
                var block = System.Diagnostics.Stopwatch.StartNew();
                sb.AppendLine($"[LongRun] {tag}: {sim.creatures.creatures.Count} rooted founders on cells at " + string.Join(" ", sim.creatures.creatures.Select(t => sim.world.temperature[sim.world.CellOf(t.pos)].ToString("0", inv)).Distinct()) + " C (yearly mean)");
                for (int year = 1; year <= years; year++)
                {
                    for (int k = 0; k < (int)EvolutionSim.DaysPerYear; k++) { if (tw != null) tw.Advance(1f); else sim.Advance(1f); }
                    r.years = year;
                    if (sw.Elapsed.TotalMinutes > minutes) { r.timedOut = true; sb.AppendLine($"[LongRun] {tag}: TIMED OUT after {minutes:0} minutes in year {year} (the limit for this check)"); break; }
                    var pop = sim.creatures;
                    var bodies = tw != null ? tw.LivingBodies.ToList() : pop.creatures;   // (chunks too: crowds live on the smaller scales)
                    int trees = bodies.Count(c => c.form.lightCapture > 0f), cr = bodies.Count(c => c.form.body.biteRate > 0f);   // "trees": bodies that catch light; "creatures": bodies that eat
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
                        string deaths = $"starved {pop.starved}, malnourished {pop.malnourished}, old age {pop.oldAge}, killed {pop.killed}";
                        sb.AppendLine($"[LongRun] {tag}: every body that catches light died in year {year}. Land {land.Length} of {w.CellCount} cells; mean temperature on land " +
                                      (land.Length > 0 ? $"min {land[0]:0.0}, median {land[land.Length / 2]:0.0}, 90% {land[land.Length * 9 / 10]:0.0}, max {land[land.Length - 1]:0.0} C" : "-") +
                                      $"; deaths: {deaths}");
                        break;
                    }
                    if (year % 10 == 0) Debug.Log($"[LongRun] {tag} progress y{year}: catch light {trees}, eat {cr}, {sw.Elapsed.TotalMinutes:0.0} min");   // shows in the log while it runs
                    if (tw != null && Environment.GetCommandLineArgs().Contains("-tilelog")) { var ft = tw.founderTile; var fp = ft.Pop; Debug.Log($"[LongRun] {tag} tilelog y{year}: still {fp.creatures.Count(c => !c.dead && c.form.rooted)}, movers {fp.creatures.Count(c => !c.dead && !c.form.rooted)}, cap {ft.sim.settings.maxCreatures} ({ft.squaresW}x{ft.squaresH}), waiting {fp.waiting.Count}, mover births lost {fp.moverBirthsLost}, movers starved {fp.moverStarved}, born {fp.born}, arrived {fp.arrived}, asleep {ft.asleep}"); }
                    if (tw != null && Environment.GetCommandLineArgs().Contains("-tilelog")) { var mv = tw.founderTile.Pop.creatures.Where(c => !c.dead && !c.form.rooted).ToList(); if (mv.Count > 0) Debug.Log($"[LongRun] {tag} tilemovers y{year}: " + string.Join("; ", mv.Take(6).Select(c => $"{c.activity}/{c.state} e {c.energy / Mathf.Max(1e-3f, c.form.body.cost):0.00} eaten {c.eatenKg:0.00} dist {c.distance:0} pos {c.pos.x:0},{c.pos.y:0} mode {c.moveMode}"))); }
                    if (year % 25 == 0)
                    {
                        double ms = block.Elapsed.TotalMilliseconds; block.Restart();
                        blockMs.Add(ms);
                        float mb = GC.GetTotalMemory(false) / (1024f * 1024f);
                        memory.Add(mb);
                        int formsAlive = pop.forms.Count(f => f.alive > 0), speciesAlive = pop.species.Count(x => x.alive > 0); int mostSections = pop.creatures.Count > 0 ? pop.creatures.Max(c => c.form.graph?.sections.Count ?? 0) : 0;
                        if (tw != null) sb.AppendLine($"[LongRun] {tag} y{year} tiles: " + string.Join(", ", tw.tiles.Select(t => $"{t.Name} {t.Pop.creatures.Count(c => !c.dead)}/{t.sim.settings.maxCreatures} ({t.squaresW}x{t.squaresH} of {t.squares.Count}, movers {t.Pop.creatures.Count(c => !c.dead && !c.form.rooted)}, starved {t.Pop.moverStarved}, lost {t.Pop.moverBirthsLost}{(t.asleep ? ", asleep" : "")}{(t == tw.founderTile ? ", founders" : "")})")) + $"; grown {tw.grown} (ground made bigger {tw.groundsGrown}), immigrants {tw.immigrants}, visits {tw.visits}, asleep {tw.Asleep} (slept {tw.slept}, woken {tw.woken})");
                        sb.AppendLine($"[LongRun] {tag} y{year}: catch light {trees}, eat {cr} ({formsAlive} forms, {speciesAlive} species alive, most sections {mostSections}; " +
                                      $"{pop.forms.Count} forms and {pop.species.Count} species kept), trial cache {pop.trials.CacheSize}, cards {pop.abilityTrials.CacheSize} (near-identical shared {pop.abilityTrials.NearHits}, pending {pop.abilityTrials.Pending}), pending {pop.trials.Pending}, " +
                                      $"fx {pop.fx.Count}, history {sim.history.species.Count} species lines, managed {mb.ToString("0", inv)} MB, {(ms / 1000.0).ToString("0.0", inv)} s per 25 years");
                        sb.AppendLine($"[LongRun] {tag} y{year} ladder: {pop.LadderText()}" + (tw != null ? $"; chunks {tw.tiles.Sum(t => t.rungs.Count)} now ({tw.chunksMade} made, {tw.rungMoves} bodies moved rung, {tw.mutantsWoken} mutants woke a tile), living {tw.LivingBodies.Count()}" : ""));
                    }
                }
            }
            catch (Exception e)
            {
                r.crashed = true;
                r.error = e.ToString();
                sb.AppendLine($"[LongRun] {tag}: CRASH in year {r.years + 1}: {e}");
            }

            if (profile) { SimProfiler.enabled = false; sb.AppendLine($"[LongRun] {tag}: where the time went over {r.years} years ({sw.Elapsed.TotalMinutes:0.0} min):"); sb.Append(SimProfiler.Report(r.years * EvolutionSim.DaysPerYear)); }
            r.meanTrees = r.years > 0 ? treeSum / (float)r.years : 0f;
            r.meanCreatures = r.years > 0 ? creatureSum / (float)r.years : 0f;
            int afterArrival = r.arrivalYear >= 0 ? r.years - r.arrivalYear + 1 : 0;
            // A cascade: creatures absent for more than half the time since they arrived, or dying out again and again.
            r.cascade = afterArrival > 20 && (r.yearsWithout > afterArrival / 2 || r.dieOuts > Math.Max(3, afterArrival / 150));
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
            if (!r.crashed && tw == null && sim != null && sim.creatures.creatures.Count > 0)
            {
                try
                {
                    string name = "longrun-" + tag;
                    string path = PopulationFile.PathFor(name);
                    PopulationFile.Save(sim, path, null);
                    long bytes = new System.IO.FileInfo(path).Length;
                    var loaded = EvolutionSim.FromSave(PopulationFile.Read(path), new SimSettings { biome = settings.biome });
                    for (int d = 0; d < 30; d++) loaded.Advance(1f);
                    bool same = loaded.creatures.creatures.Count > 0;
                    PopulationFile.Delete(name);
                    sb.AppendLine($"[LongRun] {tag}: the {r.years}-year world saved ({bytes / 1024} KB) and loaded, and runs on");
                    r.saveFailed = !same;
                }
                catch (Exception e) { r.saveFailed = true; sb.AppendLine($"[LongRun] {tag}: SAVE/LOAD FAILED: {e.Message}"); }
            }
            // Step 203: the tiles save and load too.
            if (!r.crashed && tw != null)
            {
                try
                {
                    string json = JsonUtility.ToJson(tw.ToSave(seed));
                    int before = tw.LivingBodies.Count();
                    var back = TiledWorld.FromSave(JsonUtility.FromJson<TiledSave>(json), new SimSettings());
                    int after = back.LivingBodies.Count();
                    for (int d = 0; d < 30; d++) { back.Advance(1f); tw.Advance(1f); }
                    r.saveFailed = after != before || (before > 0 && !back.AllBodies.Any());
                    sb.AppendLine($"[LongRun] {tag}: the tiles saved ({json.Length / 1024} KB, {back.tiles.Count} tiles, {before} bodies) and loaded ({after} bodies), and run on ({back.AllBodies.Count()} bodies 30 days later; {tw.AllBodies.Count()} in the world that was not saved)");
                }
                catch (Exception e) { r.saveFailed = true; sb.AppendLine($"[LongRun] {tag}: TILES SAVE/LOAD FAILED: {e}"); }
                // Step 207: placing a body splits its square off as its own lineage.
                try
                {
                    var big = tw.tiles.FirstOrDefault(t => t.squares.Count > 1 && t.Pop.creatures.Count > 0);
                    if (big != null)
                    {
                        float extent = tw.map.size * 10f;
                        int q = big.squares[big.squares.Count - 1], n = tw.map.size;
                        var pt = new Vector2(-extent * 0.5f + (q % n + 0.5f) * 10f, -extent * 0.5f + (q / n + 0.5f) * 10f);
                        int count = tw.tiles.Count;
                        var t2 = tw.SplitSquare(pt, extent, out var at);
                        foreach (var c in t2.Pop.creatures.Where(c => !c.dead).Take(3).ToList()) c.dead = true;   // room for them (placing keeps to the body limit, as in a whole world)
                        t2.Pop.RemoveDead();
                        var placed = new List<Creature>();
                        foreach (var form in t2.Pop.creatures.Where(c => !c.dead).Select(c => c.form).Distinct().ToList())   // the first form that can live there
                            if ((placed = t2.Pop.Place(form, at, 3, true)).Count > 0) break;
                        for (int d = 0; d < 10; d++) tw.Advance(1f);
                        bool ok = t2 != big && tw.tiles.Count == count + 1 && t2.squares.Count == 1 && !big.squares.Contains(q) && placed.Count > 0 && t2.Pop.creatures.Count > 0;
                        sb.AppendLine($"[LongRun] {tag}: placing on square {q} split {big.Name} into {t2.Name} ({placed.Count} placed, {t2.Pop.creatures.Count} alive 10 days later){(ok ? "" : " SPLIT FAILED")}");
                        if (!ok) r.saveFailed = true;
                    }
                }
                catch (Exception e) { r.saveFailed = true; sb.AppendLine($"[LongRun] {tag}: SPLIT FAILED: {e}"); }
            }

            if (tw != null && tw.levels.Count > 0)
            {
                sb.AppendLine($"[LongRun] {tag}: biome levels: " + string.Join("; ", tw.levels.Values.Select(lv => $"{lv.Name} ({Evolution.World.EvolvingBiomes.Describe(lv)}) {tw.tiles.Where(t => t.biome == lv.biome).Sum(t => t.Pop.creatures.Count(c => !c.dead))} bodies, unique {tw.Uniqueness(lv.biome):0.0}")) + $"; hardened {tw.hardenings} times, Shifting kept {tw.shiftsKept} changes and undid {tw.shiftsUndone}");
                foreach (var line in tw.biomeLog.Take(40)) sb.AppendLine($"[LongRun] {tag}:   {line}");
            }
            if (sim?.creatures != null)
            {
                // Phase 25 (step 224): where the living bodies are comfortable, against the air they live in.
                var wd = sim.world; double airSum = 0; int airN = 0;
                for (int i = 0; i < wd.CellCount; i++) if (!wd.openWater[i] && !wd.blocked[i]) { airSum += wd.temperature[i]; airN++; }
                var live = sim.creatures.creatures.Where(c => !c.dead).ToList();
                float Comfort(Evolution.Creatures.CreatureForm f) => f.TemperatureOf(sim.settings).comfort;
                string Mean(IEnumerable<Evolution.Creatures.Creature> cs) { var l = cs.ToList(); return l.Count == 0 ? "-" : l.Average(c => Comfort(c.form)).ToString("0.0"); }
                sb.AppendLine($"[LongRun] {tag}: comfort temperature: living bodies {Mean(live)} °C (movers {Mean(live.Where(c => !c.form.rooted))}, still {Mean(live.Where(c => c.form.rooted))}); founders {Comfort(sim.creatures.founder):0.0} (mover) / {(sim.creatures.rootedFounder != null ? Comfort(sim.creatures.rootedFounder).ToString("0.0") : "-")} (still); mean land air {(airN > 0 ? airSum / airN : 0):0.0} °C");
                // Step 224, the climate drift test (-climate): each living body's comfort temperature, against its founder's, measured
                // from the yearly mean air where it lives. It passes if, on average, life moved its comfort towards the air around it.
                if (Environment.GetCommandLineArgs().Contains("-climate"))
                {
                    double toward = 0, saved = 0, founderCost = 0; int n = 0;
                    float season = settings.seasonTemperatureSwing, day = settings.dailyTemperatureSwing;
                    // What the temperature costs it through the year where it lives (the coldest and hottest of the seasons and of the
                    // day), as a share of its upkeep: the body against its founder in the same place.
                    float Cost(Evolution.Creatures.CreatureForm f, float air)
                    {
                        var tc = f.TemperatureOf(sim.settings); float sum = 0f;
                        foreach (float ds in new[] { -season, season }) foreach (float dd in new[] { -day, day }) sum += tc.Loss(air + ds + dd);
                        return sum / 4f / Mathf.Max(1e-6f, f.body.energyUpkeep);
                    }
                    foreach (var c in live)
                    {
                        var founder = c.form.rooted ? sim.creatures.rootedFounder : sim.creatures.founder;
                        int cell = wd.CellOf(c.pos);
                        if (founder == null || cell < 0) continue;
                        float air = wd.temperature[cell];
                        toward += Mathf.Abs(Comfort(founder) - air) - Mathf.Abs(Comfort(c.form) - air);
                        float fc = Cost(founder, air);
                        founderCost += fc; saved += fc - Cost(c.form, air);
                        n++;
                    }
                    float drift = n > 0 ? (float)(toward / n) : 0f, save = n > 0 ? (float)(saved / n) : 0f, fcost = n > 0 ? (float)(founderCost / n) : 0f;
                    // Adapted: its comfort moved towards the air, or the temperature costs it less than it cost its founder there.
                    r.climateFailed = n == 0 || (drift <= 0f && save <= 0f);
                    sb.AppendLine($"[LongRun] {tag}: CLIMATE cost: the temperature through the year costs the founders {fcost:P1} of their upkeep where life lives now, and the living bodies {fcost - save:P1}");
                    sb.AppendLine($"[LongRun] {tag}: CLIMATE offset {settings.temperatureOffset:+0;-0;0} °C: over {n} living bodies, comfort moved {drift:+0.00;-0.00} °C towards the air where they live (founders' comfort {Comfort(sim.creatures.founder):0.0} / {(sim.creatures.rootedFounder != null ? Comfort(sim.creatures.rootedFounder).ToString("0.0") : "-")}), living mean {Mean(live)} °C{(r.climateFailed ? " NO DRIFT" : "")}");
                }
            }
            if (sim?.creatures != null) sb.AppendLine($"[LongRun] {tag}: rests {sim.creatures.rests}, dormancies {sim.creatures.dormancies}, trampled {sim.creatures.trampled}, flights {sim.creatures.flights}, falls {sim.creatures.falls}");
            // Step 248: how diverse life ended up (the last year recorded) and at best.
            var dv = sim?.history?.diversity;
            if (dv != null && dv.Count >= 5 && dv[0].values.Count > 0)
            {
                string Last(int k) => dv[k].values[dv[k].values.Count - 1].ToString("0.#");
                float Max(int k) { float m = 0f; foreach (var v in dv[k].values) m = Mathf.Max(m, v); return m; }
                sb.AppendLine($"[LongRun] {tag}: diversity: species {Last(0)} (most {Max(0):0}), body plans {Last(1)} (most {Max(1):0}), tissue mixes {Last(2)}, most sections {Last(3)} (most {Max(3):0}), changes since the founder {Last(4)}");
            }
            if (sim?.creatures != null) { var p = sim.creatures; sb.AppendLine($"[LongRun] {tag}: body deaths: starved {p.starved}, malnourished {p.malnourished}, cold {p.froze}, heat {p.overheated}, old age {p.oldAge}, killed {p.killed}, poisoned {p.poisoned}, thorns {p.thorned}, suffocated {p.suffocated}; born {p.born}; malnutrition by nutrient: " +
                string.Join(", ", Enumerable.Range(0, p.malnutritionDeaths.Length).Where(k => p.malnutritionDeaths[k] > 0).Select(k => $"{CreatureNutrition.Tracked[k]} {p.malnutritionDeaths[k]}"))); }
            if (sim?.creatures != null && settings.creatureCaves) sb.AppendLine($"[LongRun] {tag}: caves: {sim.creatures.caveEntries} entries, {sim.creatures.caveExits} exits, film eaten {sim.caveFilmEaten:0} kg on {sim.caveFilmCells.Length} cave-floor cells, {sim.creatures.creatures.Count(CreaturePopulation.InCave)} in caves at the end");
            sb.AppendLine($"[LongRun] {tag}: mean bodies catching light {r.meanTrees.ToString("0", inv)} (min {(r.minTrees == int.MaxValue ? 0 : r.minTrees)}, max {r.maxTrees} after year 20), mean bodies that eat {r.meanCreatures.ToString("0.0", inv)}, " +
                          $"movers arrived year {r.arrivalYear}, died out {r.dieOuts} times, absent {r.yearsWithout} of {afterArrival} years; {(sw.ElapsedMilliseconds / 60000.0).ToString("0.0", inv)} min");
            sb.AppendLine($"[LongRun] VERDICT {tag}: {(r.Passed ? "PASS" : "FAIL")}" +
                          (r.timedOut ? " timed-out" : "") + (r.crashed ? " crashed" : "") + (r.forestDied ? " light-catchers-died" : "") + (r.cascade ? " extinction-cascade" : "") +
                          (r.memoryGrew ? " memory-grew" : "") + (r.slowedDown ? " slowed-down" : "") + (r.saveFailed ? " save-failed" : "") + (r.climateFailed ? " no-climate-drift" : ""));
            if (r.Passed) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
            return r;
        }

        /// <summary>The painted world of all the biomes (2026-12-10: the evolving biomes, the only ones there are).</summary>
        public static Evolution.World.RegionMap PaintedWorld() => TiledWorld.BiomesWorld();

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
            return null;
        }
    }
}
