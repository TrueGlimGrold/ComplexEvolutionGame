using System;
using System.Text;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>Runs every check suite in one go and lists each verdict (add -only A,B to run some). Headless: -executeMethod Evolution.EditorTools.AllTests.Run</summary>
    public static class AllTests
    {
        static readonly string[] Suites =
        {
            "AbilityTests", "ActivityTests", "BehaviourTests", "BodyEditorTests", "BodyModelTests", "BranchTests",
            "CaveLifeTests", "ChunkTests", "CombatTests", "CreatureNutritionTests", "DesignerToolsSmoke", "EnvironmentTests",
            "EvolvabilityTests", "EvolvingBiomeTests", "ExactBodyTests", "ExactOnlyTests", "FoodTests", "GenomeTests", "InteractionTests", "LifeRulesTests",
            "PerfTests", "PlayerTests", "RegionWorldTests", "ReleaseTests", "ReproductionTests", "SkeletonTests", "TemperatureTrialTests", "AttackTrialTests", "ToleranceTests", "GripWindTests", "FlingTests", "StorageTests", "TrainTests", "CacheTests", "TissueNutritionTests", "TissueTests", "LadderTests", "CoresTests", "WoundedTests", "SunTests", "TwoScenesTests",
            "TrialTests", "VisualsTests", "World3DTests", "WorldEditorTests", "WorldTests",
        };

        public static void Run()
        {
            string only = null;
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-only") only = a[i + 1];
            var summary = new StringBuilder("[Suite]\n");
            foreach (var name in Suites)
            {
                if (only != null && !("," + only + ",").Contains("," + name + ",")) continue;
                string verdict = "no verdict";
                var fails = new StringBuilder();
                void Hook(string msg, string st, LogType t)
                {
                    foreach (var line in msg.Split('\n'))
                    {
                        if (line.Contains("ALL PASSED")) verdict = "PASS";
                        else if (line.Contains(" FAILED")) verdict = line.Trim();
                        if (line.Contains("  FAIL ")) fails.AppendLine("      " + line.Trim());
                    }
                    if (t == LogType.Exception) { verdict = "EXCEPTION"; fails.AppendLine("      " + msg.Split('\n')[0]); }
                }
                Application.logMessageReceived += Hook;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    var type = Type.GetType("Evolution.EditorTools." + name);
                    if (type == null) verdict = "missing";
                    else type.GetMethod("Run", Type.EmptyTypes).Invoke(null, null);
                }
                catch (Exception e) { verdict = "EXCEPTION"; var lines = (e.InnerException ?? e).ToString().Split('\n'); for (int k = 0; k < Math.Min(6, lines.Length); k++) fails.AppendLine("      " + lines[k].Trim()); }
                Application.logMessageReceived -= Hook;
                summary.AppendLine($"  {name}: {verdict} ({sw.ElapsedMilliseconds / 1000.0:0}s)");
                summary.Append(fails);
            }
            Debug.Log(summary.ToString());
        }
    }
}
