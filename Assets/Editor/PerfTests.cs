using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Evolution.Creatures;
using Evolution.Sim;
using Evolution.Tree;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Performance runs (roadmap steps 100 and 108). Builds a big world, plants trees and drops in creatures, then times
    /// simulated days section by section. Command line:
    /// -executeMethod Evolution.EditorTools.PerfTests.Run -creatures 1000 -trees 5000 -cells 256 -days 30 [-grid off] [-jobs off] [-sense off] [-chunks 1]
    /// <see cref="Check"/> compares the spatial grid, the sense job, the tree jobs and the soil chunks against the plain code.
    /// </summary>
    public static class PerfTests
    {
        public static void RunMenu() => Measure(1000, 5000, 256, 30, 1, null, "1,000 creatures");

        public static void StressMenu() => Measure(10000, 20000, 512, 10, 1, null, "stress");

        public static void CheckMenu() => Check();

        public static void Run()
        {
            int creatures = Int("-creatures", 1000), trees = Int("-trees", 5000), cells = Int("-cells", 256), days = Int("-days", 30), seed = Int("-seed", 1);
            int chunks = Int("-chunks", -1);
            Measure(creatures, trees, cells, days, seed, s =>
            {
                s.spatialGrid = Arg("-grid") != "off";
                s.useJobs = Arg("-jobs") != "off";
                s.senseJob = Arg("-sense") != "off" && Arg("-jobs") != "off";
                if (chunks > 0) s.idleChunkInterval = chunks;
            }, Arg("-label") ?? "run");
        }

        static int Int(string name, int fallback) => int.TryParse(Arg(name), out int v) ? v : fallback;

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }

        /// <summary>A world of <paramref name="cells"/>² metres with about the given numbers of trees and creatures.</summary>
        /// <param name="strangers">Fraction of the creatures that are a second, unrelated and much bigger form (so there are threats, flights and hunts).</param>
        /// <param name="treeWidth">Fraction of the world (from the west edge) that gets trees.</param>
        public static EvolutionSim Build(int creatures, int trees, int cells, int seed, Action<SimSettings> configure, out string setup, float strangers = 0f, float treeWidth = 1f)
        {
            var assets = TreeSceneSetup.EnsureAssets();
            var s = new SimSettings
            {
                worldCells = cells,
                maxTrees = Mathf.Max(700, Mathf.CeilToInt(trees * 1.15f)),
                maxCreatures = Mathf.Max(120, Mathf.CeilToInt(creatures * 1.2f)),
                creatureArrivalYear = 0f, creatureArrivalMinTrees = 0, initialCreatures = 0, creatureReturnYears = 0f,
            };
            configure?.Invoke(s);
            var sw = Stopwatch.StartNew();
            var sim = new EvolutionSim(s, new TreeGenome(), assets.roots, assets.bark, assets.leaves, seed);
            long worldMs = sw.ElapsedMilliseconds;
            var rng = new System.Random(seed * 7 + 3);
            float half = sim.world.extent * 0.5f;
            int founders = sim.variants.Count;
            for (int tries = 0; sim.trees.Count < trees && tries < trees * 6; tries++)
            {
                var v = sim.variants[rng.Next(founders)];
                var p = new Vector2(-half + (float)rng.NextDouble() * 2f * half * treeWidth * 0.98f, (float)(rng.NextDouble() * 2 - 1) * half * 0.98f);
                var stage = rng.NextDouble() < 0.6 ? LifeStage.Adult : LifeStage.Adolescent;
                sim.Plant(v, p, stage, 0.3f * v.Body(LifeStage.Adult).cost);
            }
            var form = CreatureForm.Create(new CreaturePlan(), assets.gut, assets.muscle, assets.skin);
            var pop = new CreaturePopulation(sim, form, seed);
            sim.creatures = pop;
            pop.arrived = true;
            CreatureForm big = null;
            if (strangers > 0f)
            {
                big = form.CloneDNA();
                big.plan.length = 2.4f; big.plan.radius = 0.26f;
                big.Rebuild(); big.UpdateGenome();
            }
            for (int i = 0; i < creatures; i++)
            {
                Vector2 p = Vector2.zero;
                for (int k = 0; k < 20; k++)
                {
                    p = new Vector2((float)(rng.NextDouble() * 2 - 1) * half * 0.95f, (float)(rng.NextDouble() * 2 - 1) * half * 0.95f);
                    int c = sim.world.CellOf(p);
                    if (c >= 0 && !sim.world.openWater[c]) break;
                }
                var cr = pop.Introduce(big != null && i < creatures * strangers ? big : form, p, 0.8f);
                cr.age = (float)rng.NextDouble() * form.body.lifespanDays * 0.5f;
            }
            setup = $"world {cells}x{cells} m (generated in {worldMs} ms), {sim.trees.Count} trees, {pop.creatures.Count} creatures, " +
                    $"grid {On(s.spatialGrid)}, tree jobs {On(s.useJobs)}, sense job {On(s.senseJob)}, idle soil chunks step every {s.idleChunkInterval} ticks";
            return sim;
        }

        static string On(bool b) => b ? "on" : "off";

        public static void Measure(int creatures, int trees, int cells, int days, int seed, Action<SimSettings> configure, string label)
        {
            var sim = Build(creatures, trees, cells, seed, configure, out string setup);
            Debug.Log($"[Perf] {label}: {setup}. Jobs run as Burst code: {(BurstProbe.RunsAsBurst() ? "yes" : "NO")}, Burst safety checks {(Unity.Burst.BurstCompiler.Options.EnableBurstSafetyChecks ? "on" : "off")}");
            for (int d = 0; d < 3; d++) sim.Advance(1f);   // warm up (first decisions, first grid builds, Burst compile)
            SimProfiler.Reset();
            SimProfiler.enabled = true;
            var sw = Stopwatch.StartNew();
            double worst = 0;
            for (int d = 0; d < days; d++)
            {
                double t0 = sw.Elapsed.TotalMilliseconds;
                sim.Advance(1f);
                worst = Math.Max(worst, sw.Elapsed.TotalMilliseconds - t0);
            }
            double ms = sw.Elapsed.TotalMilliseconds;
            SimProfiler.enabled = false;
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine($"[Perf] {label}: {days} days in {ms.ToString("0", inv)} ms = {(ms / days).ToString("0.00", inv)} ms per simulated day " +
                          $"(worst day {worst.ToString("0.0", inv)} ms, includes a tree tick every {sim.settings.dt:0} days). " +
                          $"End: {sim.trees.Count} trees, {sim.creatures.creatures.Count} creatures, {sim.carcasses.Count} carcasses, " +
                          $"{sim.creatures.trials.Pending} trials waiting.");
            sb.Append(SimProfiler.Report(days));
            Debug.Log(sb.ToString());
        }

        static int _fails;

        static void Expect(bool ok, string what)
        {
            if (!ok) _fails++;
            Debug.Log($"[PerfCheck] {(ok ? "PASS" : "FAIL")}: {what}");
        }

        /// <summary>A fingerprint of the whole population, to compare two runs.</summary>
        static string State(EvolutionSim sim)
        {
            double px = 0, py = 0, e = 0, h = 0, te = 0, th = 0;
            foreach (var c in sim.creatures.creatures) { px += c.pos.x; py += c.pos.y; e += c.energy; h += c.health; }
            foreach (var t in sim.trees) { te += t.energy; th += t.health; }
            var inv = CultureInfo.InvariantCulture;
            var p = sim.creatures;
            return $"{p.creatures.Count} creatures (x {px.ToString("R", inv)}, y {py.ToString("R", inv)}, energy {e.ToString("R", inv)}, health {h.ToString("R", inv)}), " +
                   $"{sim.trees.Count} trees (energy {te.ToString("R", inv)}, health {th.ToString("R", inv)}), born {p.born}, kills {p.killed}, births {p.births}, " +
                   $"flights {p.flights}, chased off {p.chasedOff}";
        }

        static double TreeEnergy(EvolutionSim sim) { double e = 0; foreach (var t in sim.trees) e += t.energy; return e; }
        static double SoilTotal(EvolutionSim sim) { sim.world.CatchUpAll(); double s = 0; foreach (var a in sim.world.map.available) s += a; return s; }

        /// <summary>
        /// The grid and the sense job give exactly the same run as the full-list searches; the tree jobs and the soil chunks give
        /// the same run to rounding. Also checks the grid's queries against brute force.
        /// </summary>
        public static void Check()
        {
            _fails = 0;
            GridQueries();
            const int days = 40;
            EvolutionSim Go(Action<SimSettings> cfg, float treeWidth = 1f, int run = days)
            {
                var sim = Build(400, 2500, 160, 5, cfg, out _, 0.25f, treeWidth);
                for (int d = 0; d < run; d++) sim.Advance(1f);
                return sim;
            }
            void Plain(SimSettings s) { s.spatialGrid = false; s.useJobs = false; s.senseJob = false; s.idleChunkInterval = 1; }

            var plain = Go(Plain);
            string a = State(plain);
            string b = State(Go(s => { Plain(s); s.spatialGrid = true; }));
            Debug.Log($"[PerfCheck] plain: {a}\n[PerfCheck] grid:  {b}");
            Expect(a == b, "the spatial grid gives exactly the same 40 days as searching every tree and creature (400 creatures, 2,500 trees)");
            string c = State(Go(s => { Plain(s); s.spatialGrid = true; s.senseJob = true; }));
            Debug.Log($"[PerfCheck] sense: {c}");
            Expect(a == c, "the sense job (Burst, all cores) gives exactly the same 40 days");

            var jobs = Go(s => { Plain(s); s.useJobs = true; });
            double e0 = TreeEnergy(plain), e1 = TreeEnergy(jobs), s0 = SoilTotal(plain), s1 = SoilTotal(jobs);
            Debug.Log($"[PerfCheck] tree jobs: {State(jobs)}");
            Expect(Math.Abs(jobs.trees.Count - plain.trees.Count) <= plain.trees.Count * 0.03f && Math.Abs(e1 - e0) <= 0.03 * Math.Abs(e0) + 1.0
                   && Math.Abs(s1 - s0) <= 1e-3 * s0,
                   $"the tree jobs (light, water, nutrients, soil in Burst) give the same forest to rounding: {jobs.trees.Count} vs {plain.trees.Count} trees, " +
                   $"tree energy {e1:0} vs {e0:0}, soil {s1:0.000} vs {s0:0.000}");

            // Soil chunks: trees only in the west 40% of the world, 120 days (12 tree ticks), so most chunks are idle.
            var westPlain = Go(Plain, 0.4f, 120);
            var chunked = Go(s => { Plain(s); s.idleChunkInterval = 8; }, 0.4f, 120);
            double s3 = SoilTotal(westPlain), s2 = SoilTotal(chunked), e3 = TreeEnergy(westPlain), e2 = TreeEnergy(chunked);
            Expect(Math.Abs(chunked.trees.Count - westPlain.trees.Count) <= westPlain.trees.Count * 0.03f && Math.Abs(s2 - s3) <= 1e-3 * s3 && Math.Abs(e2 - e3) <= 0.03 * Math.Abs(e3) + 1.0,
                   $"idle soil chunks stepping every 8th tick give the same soil and forest to rounding (120 days): soil {s2:0.000} vs {s3:0.000}, " +
                   $"{chunked.trees.Count} vs {westPlain.trees.Count} trees, tree energy {e2:0} vs {e3:0}");
            Debug.Log($"[PerfCheck] chunked: {State(chunked)}\n[PerfCheck] every chunk every tick: {State(westPlain)}");
            int idle = 0, total = chunked.world.ChunkCount;
            chunked.world.ClearActiveChunks();
            foreach (var t in chunked.trees) { chunked.world.MarkActive(t.rootCells); chunked.world.MarkActive(t.canopyCells); }
            for (int ch = 0; ch < total; ch++) if (!chunked.world.IsChunkActive(ch)) idle++;
            Debug.Log($"[PerfCheck] {idle} of {total} soil chunks have no roots or crowns in this world (they step every 8th tick)");

            Debug.Log(_fails == 0 ? "[PerfCheck] ALL PASSED" : $"[PerfCheck] {_fails} FAILED");
        }

        /// <summary>Random points: every point within the radius comes back, in ascending order.</summary>
        static void GridQueries()
        {
            var rng = new System.Random(11);
            var grid = new SpatialGrid(200f, 8f);
            var pts = new Vector2[3000];
            for (int i = 0; i < pts.Length; i++) pts[i] = new Vector2((float)rng.NextDouble() * 220f - 110f, (float)rng.NextDouble() * 220f - 110f);   // some outside the world
            grid.Build(pts, pts.Length);
            var res = new List<int>();
            bool allFound = true, sorted = true;
            for (int q = 0; q < 300; q++)
            {
                var c = new Vector2((float)rng.NextDouble() * 220f - 110f, (float)rng.NextDouble() * 220f - 110f);
                float r = (float)rng.NextDouble() * 40f;
                grid.Query(c, r, res);
                var set = new HashSet<int>(res);
                for (int i = 0; i < pts.Length; i++) if ((pts[i] - c).sqrMagnitude <= r * r && !set.Contains(i)) allFound = false;
                for (int i = 1; i < res.Count; i++) if (res[i] <= res[i - 1]) sorted = false;
            }
            Expect(allFound && sorted, "spatial grid queries find every point within the radius (even outside the world's edge), in list order");
        }
    }
}
