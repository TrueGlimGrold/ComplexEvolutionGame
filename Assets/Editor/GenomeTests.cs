using System.IO;
using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Creatures.Trials;
using Evolution.Organism;
using Evolution.Sim;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 2 checks: genome -> body -> genome round trips give identical stats, genomes are compact, the founders survive their seed strings, a whole
    /// population saves and loads, and the simulation creates no TissueMaterial assets.
    /// Command line: -executeMethod Evolution.EditorTools.GenomeTests.Run
    /// </summary>
    public static class GenomeTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[GenomeTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            var a = TreeSceneSetup.EnsureAssets();

            // 1. Tissue asset <-> plain tissue.
            var gutT = a.gut.ToTissue();
            Check(gutT.energyUpkeepPerKg == a.gut.energyUpkeepPerKg && gutT.buildCostPerKg == a.gut.buildCostPerKg &&
                  gutT.GetComposition(Nutrient.Nitrogen) == a.gut.GetComposition(Nutrient.Nitrogen),
                  "a tissue asset and its plain copy have identical derived values");
            var shown = TissueMaterial.ForInspection(gutT);
            Check(shown.energyUpkeepPerKg == gutT.energyUpkeepPerKg && shown.hideFlags == HideFlags.DontSave, "a tissue can be turned into a temporary asset for inspection");
            Object.DestroyImmediate(shown);

            // 2. Phase 33: the old built-in default creature (genome base 0, from an old save or seed string) still turns into a body, with no assets.
            var fromDefaults = CreatureForm.FromLegacy(new LegacyGenome(0, null).ToLegacy());
            Check(fromDefaults.graph.sections.Count > 0 && fromDefaults.body.mass > 0f, $"an old genome (base 0) turns into a body of {fromDefaults.graph.sections.Count} sections, {fromDefaults.body.mass:0.#} kg, without any assets");

            // 3. Bodies: a long chain of mutations (body + brain), each form round-tripped through its genome text.
            var founder = OldBodies.Default();
            var rng = new System.Random(11);
            var forms = new System.Collections.Generic.List<CreatureForm> { founder };
            int bad = 0, maxChars = 0; long totalChars = 0;
            string firstBad = "";
            CreatureForm Read(string text) => Evolution.Body.BodyGenome.TryImport(text, out var bg, out _, false) ? CreatureForm.FromGraph(bg.ToGraph(), bg.Brain() != null ? BrainGenes.Get(bg.Brain()) : null) : null;
            for (int i = 0; i < 300; i++)
            {
                var parent = forms[rng.Next(forms.Count)];
                var brain = parent.brain.Clone();
                brain.Mutate(rng, 0.3f, 0.25f, 12);
                var f = CreatureForm.FromGraph(Evolution.Body.BodyMutator.Mutate(parent.graph, rng, out _) ?? parent.graph, brain);
                forms.Add(f);
                string text = f.Genome;
                var back = Read(text);
                if (back == null || !SameBody(f, back, out string why) || back.Genome != text) { bad++; if (firstBad == "") firstBad = back == null ? " — unreadable" : SameBody(f, back, out string w2) ? " — text differs" : w2; }
                totalChars += text.Length; maxChars = Mathf.Max(maxChars, text.Length);
            }
            Check(bad == 0, $"300 mutated bodies: genome -> body -> genome gives identical stats and genome ({bad} differ){firstBad}");
            sb.AppendLine($"  mean genome text {totalChars / 300f:0} chars (max {maxChars})");

            // 4. The two founders as exact body strings (step 187): written and read back unchanged.
            var settings = new SimSettings();
            foreach (var (name, g) in new[] { ("rooted founder", Evolution.Body.Founders.Rooted()), ("moving founder", Evolution.Body.Founders.Mover()) })
            {
                var bg = Evolution.Body.BodyGenome.Of(g);
                string exact = bg.ExportExact();
                bool ok = Evolution.Body.BodyGenome.TryImport(exact, out var back, out string err) && back.genes.Hash() == bg.genes.Hash();
                string shortText = bg.Export();
                Check(ok, $"the {name} survives its exact seed string ({exact.Length} chars; short string {shortText.Length} chars){(err != null ? " — " + err : "")}");
            }
            Check(!Evolution.Body.BodyGenome.TryImport("EVO-T2:abc", out _, out string treeErr) && treeErr.Contains("tree"), "an old tree seed string is refused with a reason");

            // 5. A whole population: run, save, load, compare, keep running.
            int assetsBefore = Resources.FindObjectsOfTypeAll<TissueMaterial>().Length;
            settings.creatureArrivalYear = 2f;
            settings.maxCreatures = TestWorld.MaxBodies;   // Phase 19: rooted bodies fill a full world; keep the run short
            settings.creatureArrivalMinBodies = 0;
            var sim = new EvolutionSim(settings, 5);
            sim.creatures = new CreaturePopulation(sim, OldBodies.Create(new CreaturePlan(), a.gut, a.muscle, a.skin), 5);
            for (int d = 0; d < 25 * 360; d++) sim.Advance(1f);
            int assetsAfter = Resources.FindObjectsOfTypeAll<TissueMaterial>().Length;
            Check(assetsAfter == assetsBefore, $"25 simulated years created no TissueMaterial assets ({assetsBefore} before, {assetsAfter} after; " +
                                               $"{sim.creatures.forms.Count} body forms)");

            string path = Path.Combine(Path.GetTempPath(), "evolution_genome_test.json");
            PopulationFile.Save(sim, path);
            long bytes = new FileInfo(path).Length;
            var loaded = PopulationFile.Load(path);
            Check(loaded.creatures != null && loaded.creatures.creatures.Count == sim.creatures.creatures.Count,
                  $"bodies survive save/load ({sim.creatures.creatures.Count} -> {loaded.creatures?.creatures.Count})");
            int fDiff = 0;
            foreach (var f in sim.creatures.forms.Where(f => f.alive > 0))
            {
                var lf = loaded.creatures.forms.FirstOrDefault(x => x.id == f.id);
                if (lf == null || lf.alive != f.alive || !SameBody(f, lf, out _)) fDiff++;
            }
            Check(fDiff == 0, $"every living body form is rebuilt identically ({fDiff} differ)");
            Check(Mathf.Approximately(loaded.Years, sim.Years), $"the clock is restored (year {sim.Years:0.00} -> {loaded.Years:0.00})");
            bool ran = true;
            try { for (int d = 0; d < 2 * 360; d++) loaded.Advance(1f); }
            catch (System.Exception e) { ran = false; sb.AppendLine("  " + e); }
            Check(ran, $"the loaded population keeps running (2 more years: {loaded.creatures?.creatures.Count} bodies)");
            sb.AppendLine($"  save file {bytes / 1024f:0} KB for " +
                          $"{sim.creatures.creatures.Count} bodies, {sim.creatures.forms.Count} forms");
            File.Delete(path);

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }

        static bool SameBody(CreatureForm x, CreatureForm y, out string why)
        {
            var a = x.body; var b = y.body;
            why = "";
            if (a.mass != b.mass) why = $" — mass {a.mass} vs {b.mass}";
            else if (a.cost != b.cost) why = $" — cost {a.cost} vs {b.cost}";
            else if (a.energyUpkeep != b.energyUpkeep) why = $" — upkeep {a.energyUpkeep} vs {b.energyUpkeep}";
            else if (a.biteRate != b.biteRate || a.digestEfficiency != b.digestEfficiency || a.intakeHardness != b.intakeHardness) why = " — intake stats differ";
            else if (a.sight != b.sight || a.moveCostPerMetre != b.moveCostPerMetre) why = " — sight or moving differs";
            else if (!x.dailyNeeds.SequenceEqual(y.dailyNeeds) || !x.absorption.SequenceEqual(y.absorption)) why = " — nutrition differs";
            else if (x.brain.Connections != y.brain.Connections || !x.brain.direct.SequenceEqual(y.brain.direct)) why = " — brain differs";
            return why == "";
        }

    }
}
