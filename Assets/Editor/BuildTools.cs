using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Windows build (roadmap step 130). Makes sure the shaders the game finds by name at runtime are in the build, builds
    /// only the game scene (EvolutionScene) and writes a report.
    /// Command line: -executeMethod Evolution.EditorTools.BuildTools.BuildWindows [-buildDir path]
    /// Output: Builds/Windows/Complex Evolution.exe (next to the Assets folder) unless -buildDir is given.
    /// </summary>
    public static class BuildTools
    {
        public const string GameScene = "Assets/Scenes/EvolutionScene.unity";
        public const string ExeName = "Complex Evolution.exe";

        /// <summary>Shaders looked up with Shader.Find at runtime: without these in "Always Included Shaders" the build
        /// draws them pink or falls back to Standard.</summary>
        public static readonly string[] RuntimeShaders =
            { "Evolution/Ground", "Evolution/Water", "Evolution/Tree Layer", "Evolution/Cave", "Evolution/Body", "Sprites/Default", "Standard" };

        public static void IncludeShaders()
        {
            var gs = AssetDatabase.LoadAssetAtPath<GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
            var so = new SerializedObject(gs);
            var list = so.FindProperty("m_AlwaysIncludedShaders");
            var have = new HashSet<Shader>();
            for (int i = 0; i < list.arraySize; i++) { var s = list.GetArrayElementAtIndex(i).objectReferenceValue as Shader; if (s != null) have.Add(s); }
            int added = 0;
            foreach (var name in RuntimeShaders)
            {
                var sh = Shader.Find(name);
                if (sh == null) { Debug.LogError($"[Build] shader {name} not found"); continue; }
                if (have.Contains(sh)) continue;
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = sh;
                have.Add(sh); added++;
            }
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            Debug.Log($"[Build] always-included shaders: {added} added, {list.arraySize} in the list");
        }

        [MenuItem("Evolution/Build/Build for Windows")]
        public static void BuildWindowsMenu() => BuildWindows();

        public static void BuildWindows()
        {
            string dir = Arg("-buildDir") ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Windows"));
            IncludeShaders();
            PlayerSettings.productName = "Complex Evolution";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;   // the world keeps evolving when the window loses focus
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { GameScene, BodyEditorSetup.ScenePath },   // the Body Editor: creatures are edited into new branches mid-game
                locationPathName = Path.Combine(dir, ExeName),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            var sw = System.Diagnostics.Stopwatch.StartNew();
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            long bytes = Directory.Exists(dir) ? Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0;
            string msg = $"[Build] VERDICT {s.result}: {s.totalErrors} errors, {s.totalWarnings} warnings, {bytes / (1024 * 1024)} MB in {dir}, {sw.Elapsed.TotalMinutes:0.0} min";
            if (s.result == BuildResult.Succeeded) Debug.Log(msg); else Debug.LogError(msg);
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
            return null;
        }
    }
}
