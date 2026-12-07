using System;
using System.IO;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// The player's settings (roadmap step 126): graphics and simulation speed caps. (Sound, particles and cast shadows were removed on 2026-12-03.) Kept in settings.json in the
    /// player's data folder (<see cref="Application.persistentDataPath"/>) and applied at start-up and whenever changed.
    /// </summary>
    [Serializable]
    public class GameSettings
    {
        // ---- Graphics ----
        [Tooltip("Unity quality level (-1 = leave the project's default).")]
        public int quality = -1;
        public bool vSync = true;
        [Tooltip("Frames per second cap when vSync is off (0 = no cap).")]
        public int frameCap = 60;
        public bool fullscreen = true;
        public float treeDetailDistance = 90f, creatureDetailDistance = 50f, drawDistance = 1500f;
        public bool dayNightLighting = true;

        // ---- Simulation ----
        [Tooltip("The fastest speed the time buttons go to, in simulated days per real second.")]
        public float maxDaysPerSecond = 1000f;
        [Tooltip("Whether Max (fast-forward without drawing) is allowed.")]
        public bool allowMax = true;
        [Tooltip("Milliseconds of each frame the simulation may use (more = faster at high speeds, but a less smooth picture).")]
        public float frameBudgetMs = 25f;
        public float fastForwardBudgetMs = 250f;
        public float autosaveYears = 25f;
        [Tooltip("Show the founder's gait race before a new world starts.")]
        public bool showGaitTrials = true;

        // ---- Help ----
        [Tooltip("The first-world tutorial has been finished or dismissed.")]
        public bool tutorialDone;

        /// <summary>Tests point this elsewhere so they never touch the player's own settings.</summary>
        [NonSerialized] public static string pathOverride;
        public static string FilePath => pathOverride ?? Path.Combine(Application.persistentDataPath, "settings.json");

        public static GameSettings Load()
        {
            try
            {
                if (File.Exists(FilePath)) return JsonUtility.FromJson<GameSettings>(File.ReadAllText(FilePath)) ?? new GameSettings();
            }
            catch (Exception e) { Debug.LogWarning("Settings could not be read, using defaults: " + e.Message); }
            return new GameSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, JsonUtility.ToJson(this, true));
            }
            catch (Exception e) { Debug.LogWarning("Settings could not be saved: " + e.Message); }
        }

        public GameSettings Clone() => (GameSettings)MemberwiseClone();

        /// <summary>Applies the graphics settings to Unity (quality level, no cast shadows, frame rate, full screen).</summary>
        public void ApplyGraphics()
        {
            if (quality >= 0 && quality < QualitySettings.names.Length && QualitySettings.GetQualityLevel() != quality) QualitySettings.SetQualityLevel(quality, true);
            QualitySettings.shadows = ShadowQuality.Disable;
            QualitySettings.vSyncCount = vSync ? 1 : 0;
            Application.targetFrameRate = vSync || frameCap <= 0 ? -1 : frameCap;
            if (!Application.isEditor) Screen.fullScreenMode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        }

        /// <summary>Applies everything to a running simulation component (and Unity).</summary>
        public void Apply(EvolutionSimulation run, bool graphics = true)
        {
            if (graphics) ApplyGraphics();
            if (run == null) return;
            run.treeDetailDistance = treeDetailDistance;
            run.creatureDetailDistance = creatureDetailDistance;
            run.drawDistance = drawDistance;
            run.dayNightLighting = dayNightLighting;
            run.frameBudgetMs = Mathf.Clamp(frameBudgetMs, 5f, 100f);
            run.fastForwardBudgetMs = Mathf.Clamp(fastForwardBudgetMs, 50f, 1000f);
            run.autosaveYears = Mathf.Max(0f, autosaveYears);
            run.showGaitTrials = showGaitTrials;
            run.ClampSpeed();
        }
    }
}
