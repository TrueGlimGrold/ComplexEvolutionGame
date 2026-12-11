using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Evolution.Sim;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 31 (step 265, step 254): the world-scale test. The world of evolving biomes on 10 times today's ground, run as tiles with
    /// the scale ladder and no caps on bodies, for some years. It passes if it runs at 100× (100 simulated days a real second, nothing
    /// drawn) and keeps diversifying (new species still come up in its second half, and as many species live at the end as early on).
    /// Batch: -executeMethod Evolution.EditorTools.WorldScaleTest.Run [-seed N] [-years N] [-caps].
    /// </summary>
    public static class WorldScaleTest
    {
        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        public static void Run()
        {
            int seed = int.TryParse(Arg("-seed"), out int s) ? s : 1;
            int years = int.TryParse(Arg("-years"), out int y) ? y : 40;
            var sb = new StringBuilder();
            bool ok = false;
            try
            {
                TreeSceneSetup.EnsureAssets();
                Evolution.World.BiomeLibrary.List();
                var settings = new SimSettings();
                int today = settings.worldCells;
                settings.worldCells = Mathf.RoundToInt(today * Mathf.Sqrt(10f));   // 10 times the ground
                settings.maxCreatures = Mathf.RoundToInt(settings.maxCreatures * 10f);   // (the density tiles are made at; no cap with caps off)
                settings.populationCaps = Environment.GetCommandLineArgs().Contains("-caps");
                settings.regions = TiledWorld.BiomesWorld();
                sb.AppendLine($"[WorldScale] seed {seed}: {settings.worldCells} x {settings.worldCells} cells (today {today} x {today}), {(settings.populationCaps ? "with" : "no")} caps on bodies, {years} years");
                var sw = Stopwatch.StartNew();
                var tw = new TiledWorld(settings, settings.regions, seed);
                sb.AppendLine($"  made in {sw.Elapsed.TotalSeconds:0.0} s: {tw.tiles.Count} tiles ({string.Join(", ", tw.tiles.Select(t => t.Name))})");
                int SpeciesMade() => tw.tiles.Where(t => t.sim != null).Sum(t => t.Pop.species.Count) + tw.tiles.Sum(t => t.rungs.Sum(r => r.Pop.species.Count));
                int SpeciesAlive() => tw.tiles.Where(t => t.sim != null).Sum(t => t.Pop.species.Count(x => x.alive > 0));
                double runMs = 0;
                int earlyAlive = -1, madeHalf = 0, most = 0;
                for (int yr = 1; yr <= years; yr++)
                {
                    var t0 = Stopwatch.StartNew();
                    for (int d = 0; d < (int)EvolutionSim.DaysPerYear; d++) tw.Advance(1f);
                    runMs += t0.Elapsed.TotalMilliseconds;
                    int alive = SpeciesAlive(), living = tw.LivingBodies.Count();
                    most = Mathf.Max(most, living);
                    if (yr == 5) earlyAlive = alive;
                    if (yr == years / 2) madeHalf = SpeciesMade();
                    if (yr % 5 == 0 || yr == years)
                        sb.AppendLine($"  y{yr}: {living} living bodies ({tw.AllBodies.Count()} shown), {alive} species alive, {SpeciesMade()} made, " +
                                      $"{tw.tiles.Sum(t => t.rungs.Count)} chunks, {tw.Asleep} tiles asleep, {t0.Elapsed.TotalSeconds:0.0} s this year");
                    if (runMs > 50 * 60 * 1000.0) { sb.AppendLine($"  stopped at year {yr}: the 50-minute limit"); years = yr; break; }
                }
                double daysPerSecond = years * EvolutionSim.DaysPerYear / (runMs / 1000.0);
                int endAlive = SpeciesAlive(), madeEnd = SpeciesMade();
                bool fast = daysPerSecond >= 100.0, diversifying = madeEnd > madeHalf && endAlive >= Mathf.Max(1, earlyAlive);
                ok = fast && diversifying;
                sb.AppendLine($"  speed: {daysPerSecond:0} simulated days a second (100× needs 100): {(fast ? "fast enough" : "TOO SLOW")}");
                sb.AppendLine($"  diversity: {earlyAlive} species alive at year 5, {endAlive} at the end; {madeEnd - madeHalf} new species in the second half: {(diversifying ? "still diversifying" : "NOT DIVERSIFYING")}");
                sb.AppendLine($"  most living bodies at once: {most}");
            }
            catch (Exception e) { sb.AppendLine("  CRASH " + e); }
            sb.AppendLine($"[WorldScale] VERDICT: {(ok ? "PASS" : "FAIL")}");
            if (ok) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
