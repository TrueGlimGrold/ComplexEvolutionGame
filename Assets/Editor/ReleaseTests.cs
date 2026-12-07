using System.IO;
using System.Text;
using Evolution.Sim;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 13 checks that run headless: the settings file, applying settings to a running world, the speed caps, the
    /// help pages and tutorial, the runtime shader list and where a build keeps its files. (The IMGUI screens themselves
    /// need a window: see UserDocs/Release.md for the manual checklist.)
    /// </summary>
    public static class ReleaseTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[ReleaseTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }

            string tmp = Path.Combine(Path.GetTempPath(), "evo-settings-test.json");
            GameSettings.pathOverride = tmp;
            var go = new GameObject("release test") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                if (File.Exists(tmp)) File.Delete(tmp);
                var d = GameSettings.Load();
                Check(d != null && d.maxDaysPerSecond >= 1000f && d.allowMax && !d.tutorialDone, "no file -> defaults (all speeds, tutorial on)");

                var s = new GameSettings { maxDaysPerSecond = 100f, allowMax = false,
                                           dayNightLighting = false, treeDetailDistance = 40f, creatureDetailDistance = 25f,
                                           drawDistance = 800f, frameBudgetMs = 12f, fastForwardBudgetMs = 600f, autosaveYears = 50f, showGaitTrials = false, tutorialDone = true };
                s.Save();
                var l = GameSettings.Load();
                Check(File.Exists(tmp) && JsonUtility.ToJson(l) == JsonUtility.ToJson(s), "save -> load gives the same settings");
                File.WriteAllText(tmp, "{ not json");
                Check(GameSettings.Load() != null, "a broken settings file falls back to defaults instead of failing");
                File.WriteAllText(tmp, "{\"frameCap\":30}");
                var partial = GameSettings.Load();
                Check(partial.frameCap == 30 && partial.maxDaysPerSecond >= 1000f, "an old file missing new settings keeps their defaults");

                var run = go.AddComponent<EvolutionSimulation>();
                run.enabled = false;
                run.prefs = s;
                run.SetSpeed(1000f);
                run.fastForward = true;
                s.Apply(run, false);
                Check(Mathf.Abs(run.SpeedMultiplier - 100f) < 0.01f, $"speed cap: 1000× is held to 100× ({run.SpeedMultiplier:0.#})");
                Check(!run.fastForward && !run.MaxAllowed, "Max switched off and not allowed");
                run.SetSpeed(10f);
                Check(Mathf.Abs(run.SpeedMultiplier - 10f) < 0.01f, "speeds under the cap are untouched");
                Check(run.treeDetailDistance == 40f && run.creatureDetailDistance == 25f && run.drawDistance == 800f, "draw distances applied");
                Check(!run.dayNightLighting, "lighting applied");
                Check(run.frameBudgetMs == 12f && run.fastForwardBudgetMs == 600f && run.autosaveYears == 50f && !run.showGaitTrials, "simulation budgets, autosave and first race applied");
                var wild = new GameSettings { frameBudgetMs = 9999f, fastForwardBudgetMs = 1f, autosaveYears = -5f };
                wild.Apply(run, false);
                Check(run.frameBudgetMs <= 100f && run.fastForwardBudgetMs >= 50f && run.autosaveYears >= 0f, "out-of-range values are clamped");
                run.prefs = null;
                run.SetSpeed(1000f);
                Check(Mathf.Abs(run.SpeedMultiplier - 1000f) < 0.01f && run.MaxAllowed, "without settings (tests, edit mode) nothing is capped");

                // The interface at 250% (2026-12-07): every panel inside the screen, the columns above the events.
                foreach (var (sw, sh) in new[] { (1280, 720), (1920, 1080), (2560, 1440) })
                {
                    float W = sw / 2.5f, H = sh / 2.5f;
                    bool fits = true;
                    foreach (var (lo, ro, eo) in new[] { (true, true, true), (true, false, true), (false, true, false), (false, false, false) })
                    {
                        var lay = EvolutionHUD.Layout(W, H, lo, ro, eo, 2000f);
                        foreach (var r in new[] { lay.left, lay.right, lay.events })
                            if (r.xMin < 0f || r.yMin < 0f || r.xMax > W + 0.01f || r.yMax > H + 0.01f || r.width < 40f || r.height < 20f) fits = false;
                        if (lay.left.yMax > lay.events.yMin && lay.left.xMax > lay.events.xMin && lay.left.xMin < lay.events.xMax) fits = false;
                        if (lay.right.yMax > lay.events.yMin && lay.right.xMax > lay.events.xMin && lay.right.xMin < lay.events.xMax) fits = false;
                    }
                    Check(fits, $"at 250% on a {sw}×{sh} screen ({W:0}×{H:0} units) every panel and tab fits, above the events");
                }
                var fitted = Evolution.Viewing.UiKit.Fit(new Rect(500f, 300f, 900f, 900f), 512f, 288f);
                Check(fitted.xMin >= 0f && fitted.yMin >= 0f && fitted.xMax <= 512f && fitted.yMax <= 288f, $"a window too big for the screen is shrunk into it ({fitted})");

                Check(EvolutionHUD.HelpPageCount >= 6, $"help has {EvolutionHUD.HelpPageCount} pages (layers, trials, evolution...)");
                Check(EvolutionHUD.TutorialLength >= 5, $"tutorial has {EvolutionHUD.TutorialLength} steps");

                foreach (var name in BuildTools.RuntimeShaders)
                    Check(Shader.Find(name) != null, $"runtime shader {name} exists (the build adds it to Always Included)");
                Check(PopulationFile.Folder.Replace('\\', '/').EndsWith("/Saves"), "saves folder: Saves/ next to Assets in the editor (persistentDataPath in a build)");
            }
            finally
            {
                GameSettings.pathOverride = null;
                if (File.Exists(tmp)) File.Delete(tmp);
                Object.DestroyImmediate(go);
            }

            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            if (failed == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
