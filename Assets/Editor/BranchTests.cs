using System.Text;
using Evolution.BodyEditing;
using Evolution.Creatures;
using Evolution.Sim;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Designer tool 3, step 4: a creature edited in the Body Editor comes back as a new branch of its own family, released
    /// where it was; a saved body brought in starts a family of its own (even when it is like a living species); exact
    /// bodies survive seed strings and saving; the edited branch lives and breeds.
    /// </summary>
    public static class BranchTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[BranchTests]\n");
            bool ok = true;
            void Check(bool c, string what) { sb.AppendLine((c ? "  PASS " : "  FAIL ") + what); ok &= c; }

            var (sim, _) = VisualsTests.World(4, 3);
            var pop = sim.creatures;
            Check(pop.creatures.Count > 0, $"creatures to edit ({pop.creatures.Count})");
            var c = pop.creatures[0];
            var original = c.form;
            var origSp = pop.SpeciesOf(original);

            // Edit: a longer body (every section stretched), as the Body Editor would hand back.
            var body = original.Exact ? original.graph.Clone() : Body.BodyConvert.FromCreature(original);
            foreach (var s in body.sections) { s.a *= 1.3f; s.b *= 1.3f; }
            var placed = pop.ReleaseBranch(original, body, c.pos, 3);
            Check(placed.Count == 3, $"the edited body is released ({placed.Count} of 3)");
            if (placed.Count > 0)
            {
                var f = placed[0].form;
                var sp = pop.SpeciesOf(f);
                Check(f.Exact && f.parent == original, "it lives on its exact body, as a child of the creature edited");
                Check(sp != null && sp != origSp && sp.parent == origSp, $"it is a new branch: species {sp?.name} split from {origSp?.name}");
                Check(Vector2.Distance(placed[0].pos, c.pos) < 3f, "it is released where the creature was");
            }

            // Bring in a saved body: a new family even though it is the very same body as a living species.
            var copy = Body.BodyConvert.FromCreature(original);
            var brought = pop.BringIn(copy, "Twin", c.pos + new Vector2(4f, 0f), 4);
            if (brought.Count > 0)
            {
                var sp = pop.SpeciesOf(brought[0].form);
                Check(sp != null && sp.parent == null && sp != origSp && brought[0].form.parent == null, $"a body brought in starts its own family ({sp?.name})");
            }
            else Check(false, "a body brought in is placed");

            // Seed strings of exact bodies.
            var ex = placed.Count > 0 ? placed[0].form : null;
            if (ex != null)
            {
                string seed = SeedString.Export(ex);
                bool back = SeedString.TryImport(seed, out CreatureForm f2, out string err);
                Check(seed.StartsWith(Body.BodyGenome.Prefix) && back && f2.Exact && f2.graph.sections.Count == ex.graph.sections.Count,
                      $"an exact body's seed string gives back its body ({(back ? f2.graph.sections.Count.ToString() : err)} sections)");
                Check(SeedString.KindOf(seed) == "creature", "a body seed string reads as a creature");
            }

            // The branch lives on, and saving keeps the families apart.
            for (int d = 0; d < 3 * 360; d++) sim.Advance(1f);
            var branchSp = ex != null ? pop.SpeciesOf(ex) : null;
            sb.AppendLine($"  after 3 more years: branch {branchSp?.name} {branchSp?.alive} alive, {branchSp?.totalBorn} born; {pop.creatures.Count} creatures in all");
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "branch_test.json");
            PopulationFile.Save(sim, path, null);
            var loaded = EvolutionSim.FromSave(PopulationFile.Read(path), new SimSettings());
            System.IO.File.Delete(path);
            var lsp = loaded.creatures.species.Find(s => branchSp != null && s.id == branchSp.id);
            Check(lsp != null && lsp.parent != null && lsp.parent.id == origSp.id, "after loading, the branch still hangs from its family");
            int roots = 0; foreach (var s in loaded.creatures.species) if (s.parent == null) roots++;
            Check(roots >= 2, $"after loading, the families stay apart ({roots} families)");

            sb.AppendLine(ok ? "  ALL PASSED" : "  SOME FAILED");
            Debug.Log(sb.ToString());
        }
    }
}
