using System.IO;
using Evolution.BodyEditing;
using Evolution.WorldEditing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Play-mode check of both designer tools (run in batch mode without -quit):
    /// opens each scene, starts Play, drives the tool from code (an edit and a biome preview; the trials and a clip) and exits with 0 if everything worked. Its progress is kept in
    /// SessionState because entering and leaving Play mode reloads the scripts.
    /// </summary>
    public static class DesignerToolsSmoke
    {
        const string K = "DesignerToolsSmoke.";

        static int Stage { get => SessionState.GetInt(K + "stage", -1); set => SessionState.SetInt(K + "stage", value); }
        static int Failures { get => SessionState.GetInt(K + "fail", 0); set => SessionState.SetInt(K + "fail", value); }
        static string Text { get => SessionState.GetString(K + "log", ""); set => SessionState.SetString(K + "log", value); }
        static float Started { get => SessionState.GetFloat(K + "t", 0f); set => SessionState.SetFloat(K + "t", value); }
        static int _frame;

        public static void Run()
        {
            WorldEditorSetup.BuildScene();
            BodyEditorSetup.BuildScene();
            EditorSceneManager.OpenScene(WorldEditorSetup.ScenePath);
            Text = "[DesignerToolsSmoke]\n"; Failures = 0; Stage = 0;
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        static void Hook() { EditorApplication.update += Tick; }

        static void Check(bool ok, string what) { if (!ok) Failures++; Text += (ok ? "  PASS " : "  FAIL ") + what + "\n"; }

        static void Next(int stage) { Stage = stage; _frame = 0; }

        static void Finish()
        {
            string text = Text + (Failures == 0 ? "ALL PASSED" : Failures + " FAILED");
            int code = Failures == 0 ? 0 : 1;
            Stage = -1;
            if (code == 0) Debug.Log(text); else Debug.LogError(text);
            EditorApplication.Exit(code);
        }

        static void Tick()
        {
            int stage = Stage;
            if (stage < 0) return;
            try
            {
                // Between the two scenes (out of Play mode).
                if (stage == 3)
                {
                    if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                    EditorSceneManager.OpenScene(BodyEditorSetup.ScenePath);
                    Next(4);
                    EditorApplication.isPlaying = true;
                    return;
                }
                if (!EditorApplication.isPlaying) return;
                _frame++;
                var we = Object.FindFirstObjectByType<WorldEditor>();
                var be = Object.FindFirstObjectByType<BodyEditor>();
                switch (stage)
                {
                    case 0:
                        if (_frame < 30) return;
                        Check(we != null && we.Session != null, "the World Editor scene starts with a design open" + (we?.Session != null ? $" ({we.Session.Summary()})" : ""));
                        Check(we != null && we.transform.childCount > 4, $"and draws it ({we?.transform.childCount} chunk and helper objects)");
                        if (we?.Session != null)
                        {
                            var s = we.Session;
                            int c = s.map.size / 2 * s.map.size + s.map.size / 2;
                            s.BeginChange(); s.Raise(c, 6f, 6f); s.Carve(c + 7, 2.5f, 1f); s.FitCaves();
                            Check(s.CanUndo, "editing works in play mode");
                        }
                        Next(1);
                        return;
                    case 1:
                        if (_frame < 10) return;
                        we.PreviewCopy(5);
                        Next(2);
                        return;
                    case 2:
                        if (_frame < 10) return;
                        Check(we.Previewing, "a copy of the biome can be previewed");
                        Next(3);
                        EditorApplication.isPlaying = false;
                        return;
                    case 4:
                        if (_frame < 30) return;
                        Check(be != null && be.Session != null && be.Session.Problem == null, "the Body Editor scene starts with a body open" + (be?.Session != null ? $" ({be.Session.Summary()})" : ""));
                        be.SelectedSection = 2;
                        be.StartTrials();
                        Check(be.TrialRunning, "the trials start");
                        Started = (float)EditorApplication.timeSinceStartup;
                        Next(5);
                        return;
                    case 5:
                        float took = (float)EditorApplication.timeSinceStartup - Started;
                        if (be.TrialRunning) { if (took > 300f) { Check(false, "the trials finish within 5 minutes"); Finish(); } return; }
                        Check(be.Card != null && be.Card.clips.Count > 0, $"the trials finish in play mode ({took:0} s, {be.Card?.clips.Count} clips, runs {be.Card?.run * 100f:0.#} cm/s)");
                        Check(be.PlayClip("run") && be.PlayingClip, "a clip plays on the body");
                        Next(6);
                        return;
                    case 6:
                        if (_frame < 45) return;
                        Check(be.PlayingClip, "and keeps playing");
                        Finish();
                        return;
                }
            }
            catch (System.Exception e) { Check(false, "exception: " + e); Finish(); }
        }
    }
}
