using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Sim;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Step 208: what each of steps 207a–207g saves. A tiled world runs to a year, is saved, and is loaded again once per switch:
    /// with all of them on, then each turned off in turn, every run timed over the same few years from the same start, one at a
    /// time (so no run slows another). Also times the whole world from the same seed. Batch: -executeMethod
    /// Evolution.EditorTools.TileSpeedTest.Run [-seed N] [-painted] [-warm YEARS] [-measure YEARS].
    /// </summary>
    public static class TileSpeedTest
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
            int warm = int.TryParse(Arg("-warm"), out int w) ? w : 40;
            int measure = int.TryParse(Arg("-measure"), out int m) ? m : 3;
            bool painted = Environment.GetCommandLineArgs().Contains("-painted");
            var sb = new StringBuilder($"[Speed] seed {seed}{(painted ? ", painted world" : "")}: {warm} years, then {measure} years timed from the same save\n");
            try
            {
                TreeSceneSetup.EnsureAssets();
                var settings = TestWorld.Small(new SimSettings());
                if (painted) { Evolution.World.BiomeLibrary.List(); settings.regions = LongRunTests.PaintedWorld(); }
                var tw = new TiledWorld(settings, settings.regions, seed);
                for (int d = 0; d < warm * (int)EvolutionSim.DaysPerYear; d++) tw.Advance(1f);
                string save = JsonUtility.ToJson(tw.ToSave(seed));
                sb.AppendLine($"  at year {warm}: {tw.AllBodies.Count()} bodies on {tw.tiles.Count} tiles ({tw.tiles.Sum(t => t.Squares)} squares)");

                var runs = new List<(string name, Action<TiledWorld> off)>
                {
                    ("all on", null),
                    ("207a lazy trials off", t => Set(t, x => x.lazyTrials = false)),
                    ("207b slower bodies tick less off", t => Set(t, x => x.tickBySpeed = false)),
                    ("207c lifespan from mass off", t => CreatureForm.LifespanByMass = false),
                    ("207d brains on events off", t => Set(t, x => x.eventBrains = false)),
                    ("207e crowds sleep off", t => Set(t, x => x.crowdSleep = false)),
                    ("207f tiles in parallel off", t => t.settings.tilesParallel = false),
                    ("207g stable tiles sleep off", t => { t.settings.tileFastForward = false; foreach (var x in t.tiles) x.asleep = false; }),
                };
                double baseMs = 0;
                foreach (var (name, off) in runs)
                {
                    CreatureForm.LifespanByMass = true;
                    var back = TiledWorld.FromSave(JsonUtility.FromJson<TiledSave>(save), new SimSettings());
                    off?.Invoke(back);
                    long bodyDays = 0;
                    var sw = Stopwatch.StartNew();
                    for (int d = 0; d < measure * (int)EvolutionSim.DaysPerYear; d++) { back.Advance(1f); bodyDays += back.AllBodies.Count(); }
                    double ms = sw.Elapsed.TotalMilliseconds;
                    if (off == null) baseMs = ms;
                    sb.AppendLine($"  {name}: {ms / 1000.0:0.0} s ({(baseMs > 0 ? ms / baseMs : 1):0.00}x of all on), {bodyDays / (measure * EvolutionSim.DaysPerYear):0} bodies on average, {ms * 1000.0 / Math.Max(1, bodyDays):0.0} µs per body a day");
                }
                CreatureForm.LifespanByMass = true;

                // The whole world from the same seed, timed over the same years after the same warm-up.
                var whole = EvolutionSim.NewWorld(settings, seed);
                for (int d = 0; d < warm * (int)EvolutionSim.DaysPerYear; d++) whole.Advance(1f);
                long wb = 0;
                var ws = Stopwatch.StartNew();
                for (int d = 0; d < measure * (int)EvolutionSim.DaysPerYear; d++) { whole.Advance(1f); wb += whole.creatures.creatures.Count(c => !c.dead); }
                double wms = ws.Elapsed.TotalMilliseconds;
                sb.AppendLine($"  the whole world: {wms / 1000.0:0.0} s ({(baseMs > 0 ? wms / baseMs : 1):0.00}x of tiles), {wb / (measure * EvolutionSim.DaysPerYear):0} bodies on average, {wms * 1000.0 / Math.Max(1, wb):0.0} µs per body a day");
                sb.AppendLine("[Speed] VERDICT: DONE");
                Debug.Log(sb.ToString());
            }
            catch (Exception e) { Debug.LogError(sb + $"[Speed] VERDICT: CRASH {e}"); }
            if (Application.isBatchMode) EditorApplicationExit(0);
        }

        static void Set(TiledWorld t, Action<SimSettings> change) { change(t.settings); foreach (var x in t.tiles) change(x.sim.settings); }

        static void EditorApplicationExit(int code) => UnityEditor.EditorApplication.Exit(code);
    }
}
