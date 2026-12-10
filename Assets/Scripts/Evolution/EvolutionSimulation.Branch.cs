using Evolution.Body;
using Evolution.Creatures;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Evolution.Sim
{
    /// <summary>Designer tool 3: editing a creature in the Body Editor, as a new branch released where it was.</summary>
    public partial class EvolutionSimulation
    {
        /// <summary>Saves the world and opens the Body Editor on a copy of the creature's body.</summary>
        public bool EditAsBranch(Creature c, int count = 3, bool watch = false)
        {
            if (Sim == null || c == null || c.dead) return false;
            if (!Application.CanStreamedLevelBeLoaded(BranchEdit.EditorScene)) { Sim.Log("The Body Editor isn't part of this build."); return false; }
            var f = c.form;
            BodyGraph body = f.Exact ? f.graph.Clone() : BodyConvert.FromCreature(f);
            body.name = f.name;
            SavePopulation(BranchEdit.SaveName);
            BranchEdit.Pending = new BranchEdit { formId = f.id, formName = f.name, pos = c.pos, body = body, count = Mathf.Max(1, count), watch = watch };
            SceneManager.LoadScene(BranchEdit.EditorScene);
            return true;
        }

        /// <summary>Back from the Body Editor: reloads the world and releases the edited body (if it was released).</summary>
        bool ResumeBranchEdit()
        {
            var e = BranchEdit.Pending;
            if (e == null || !e.done) return false;
            BranchEdit.Pending = null;
            if (!System.IO.File.Exists(PopulationFile.PathFor(BranchEdit.SaveName))) return false;
            InMenu = false;
            LoadPopulation(BranchEdit.SaveName);
            PopulationFile.Delete(BranchEdit.SaveName);
            if (_branchTest && (!e.release || Sim?.creatures == null)) BranchTestEnd(false, "the edit came back without a release");
            if (!e.release || Sim?.creatures == null) return true;
            var pop = Sim.creatures;
            var original = pop.forms.Find(x => x.id == e.formId);
            if (original == null && _branchTest) BranchTestEnd(false, "the edited form wasn't found again");
            if (original == null) { Sim.Log($"Form {e.formName} wasn't found again, so the edited body wasn't released."); return true; }
            var placed = pop.ReleaseBranch(original, e.body, e.pos, e.count);
            BranchTestCheck(placed, original);
            if (placed.Count > 0)
            {
                SelectedCreature = placed[0]; follow = true;
                Sim.Log($"Released {placed.Count} of the edited {original.name} as form {placed[0].form.name}, a new branch ({pop.SpeciesOf(placed[0].form)?.name}).");
            }
            return true;
        }
    }
}

namespace Evolution.Sim
{
    /// <summary>
    /// The build test of editing a creature as a new branch: "Complex Evolution.exe -branchtest -logFile log.txt" starts a
    /// world, waits for creatures, opens the Body Editor on one, which edits and releases it by itself, and checks that the
    /// edited body came back as a new branch where the creature was. Ends with "[BranchTest] VERDICT".
    /// </summary>
    public partial class EvolutionSimulation
    {
        static bool _branchTest, _branchTestSent;
        static int _branchTestSpecies;

        bool BranchTestStart()
        {
            if (_branchTest || System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-branchtest") < 0) return false;
            _branchTest = true;
            showGaitTrials = false; autosaveYears = 0f; InMenu = false;
            settings.creatureArrivalYear = 1f; settings.creatureArrivalMinBodies = 0;
            NewRun();
            fastForward = true;
            return true;
        }

        void BranchTestUpdate()
        {
            if (!_branchTest || _branchTestSent || Sim == null) return;
            var cp = Sim.creatures;
            if (cp == null || cp.creatures.Count == 0)
            {
                if (Sim.Years > 60f || !Sim.Alive) BranchTestEnd(false, "no creatures to edit");
                return;
            }
            fastForward = false;
            _branchTestSent = true;
            _branchTestSpecies = cp.species.Count;
            if (!EditAsBranch(cp.creatures[0])) { BranchTestEnd(false, "the Body Editor couldn't be opened"); return; }
            BranchEdit.Pending.auto = true;
        }

        /// <summary>Back in the world after the test's edit: was the branch released?</summary>
        void BranchTestCheck(System.Collections.Generic.List<Creature> placed, CreatureForm original)
        {
            if (!_branchTest) return;
            var cp = Sim.creatures;
            var sp = placed.Count > 0 ? cp.SpeciesOf(placed[0].form) : null;
            bool ok = placed.Count > 0 && placed[0].form.Exact && sp != null && sp.parent == cp.SpeciesOf(original) && cp.species.Count == _branchTestSpecies + 1;
            BranchTestEnd(ok, ok ? $"{placed.Count} of the edited {original.name} released as species {sp.name}, split from {sp.parent.name}" : $"released {placed.Count}, species {sp?.name ?? "none"}");
        }

        static void BranchTestEnd(bool ok, string why)
        {
            Debug.Log($"[BranchTest] VERDICT {(ok ? "PASS" : "FAIL")}: {why}.");
            Application.Quit(ok ? 0 : 1);
        }
    }
}
