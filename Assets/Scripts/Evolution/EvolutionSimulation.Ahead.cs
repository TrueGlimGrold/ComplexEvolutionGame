using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Designer tool 3: simulating a whole game ahead. "Simulate N years" fast-forwards (nothing drawn) until the year is
    /// reached, then pauses (and saves, if asked). From the command line, "Complex Evolution.exe -simulate &lt;save&gt; &lt;years&gt;"
    /// loads a saved game, simulates it that many years without a window to watch, saves it back and quits.
    /// </summary>
    public partial class EvolutionSimulation
    {
        float _aheadFrom = -1f, _aheadTo = -1f;
        string _aheadSaveAs;
        bool _aheadQuit;
        System.Diagnostics.Stopwatch _aheadClock;

        public bool SimulatingAhead => _aheadTo >= 0f;
        /// <summary>0..1 of the way to the year being simulated to.</summary>
        public float AheadProgress => SimulatingAhead && Sim != null ? Mathf.Clamp01((Sim.Years - _aheadFrom) / Mathf.Max(1e-4f, _aheadTo - _aheadFrom)) : 0f;
        public float AheadTarget => _aheadTo;

        /// <summary>Simulates <paramref name="years"/> ahead as fast as possible, then pauses (and saves as <paramref name="saveAs"/> if given).</summary>
        public void SimulateAhead(float years, string saveAs = null)
        {
            if (Sim == null || years <= 0f) return;
            if (Trials != null) EndTrials(true);
            _aheadFrom = Sim.Years; _aheadTo = Sim.Years + years; _aheadSaveAs = saveAs;
            _aheadClock = System.Diagnostics.Stopwatch.StartNew();
            fastForward = true; paused = false;
            Sim.Log($"Simulating {years:0} years ahead, to year {_aheadTo:0}…");
        }

        public void StopSimulatingAhead()
        {
            if (!SimulatingAhead) return;
            Sim?.Log($"Stopped simulating ahead in year {Sim.Years:0.0}.");
            _aheadTo = -1f; fastForward = false; paused = true;
            if (_aheadQuit) FinishAhead(false, "stopped");
        }

        /// <summary>Called every frame: ends the run ahead when its year is reached (or life is gone).</summary>
        void UpdateAhead()
        {
            if (!SimulatingAhead || Sim == null) return;
            if (!fastForward) { StopSimulatingAhead(); return; }   // the player turned Max off
            bool over = Sim.trees.Count == 0;
            if (Sim.Years < _aheadTo && !over) return;
            float took = (float)_aheadClock.Elapsed.TotalSeconds;
            _aheadTo = -1f; fastForward = false; paused = true;
            Sim.Log(over ? $"The forest died in year {Sim.Years:0.0} while simulating ahead." : $"Simulated to year {Sim.Years:0.0} in {took:0} s: {Sim.trees.Count} trees, {Sim.creatures?.creatures.Count ?? 0} creatures.");
            if (!string.IsNullOrEmpty(_aheadSaveAs)) SavePopulation(_aheadSaveAs);
            if (_aheadQuit) FinishAhead(!over, over ? "the forest died" : "done");
        }

        void FinishAhead(bool ok, string why)
        {
            Debug.Log($"[Simulate] VERDICT {(ok ? "DONE" : "STOPPED")}: {why}; year {Sim?.Years:0.0}, {Sim?.trees.Count} trees, {Sim?.creatures?.creatures.Count ?? 0} creatures, " +
                      $"{Sim?.creatures?.Diversity().count ?? 0} species alive, saved as \"{_aheadSaveAs}\".");
            Application.Quit(ok ? 0 : 1);
        }

        /// <summary>"-simulate &lt;save&gt; &lt;years&gt;" on the command line: true if it started.</summary>
        bool SimulateFromCommandLine()
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 2; i++)
            {
                if (a[i] != "-simulate" || !float.TryParse(a[i + 2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float years)) continue;
                string name = a[i + 1];
                if (!System.IO.File.Exists(PopulationFile.PathFor(name))) { Debug.Log($"[Simulate] VERDICT STOPPED: no saved game called \"{name}\" in {PopulationFile.Folder}."); Application.Quit(1); return true; }
                autosaveYears = 0f;
                InMenu = false;
                LoadPopulation(name);
                saveName = name;
                _aheadQuit = true;
                SimulateAhead(years, name);
                fastForwardBudgetMs = 1000f;   // nobody is watching: whole seconds of simulation per frame
                return true;
            }
            return false;
        }
    }
}
