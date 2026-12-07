using System.IO;
using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Creatures.Trials;
using Evolution.Organism;
using Evolution.Sim;
using Evolution.Tree;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 2 checks: genome -> body -> genome round trips give identical stats, genomes are compact, a whole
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

            // 2. Built-in default creature: no assets at all.
            var def = CreatureForm.CreateDefault();
            var fromDefaults = CreatureForm.Create(new CreaturePlan(), TissueDefaults.Gut(), TissueDefaults.Muscle(), TissueDefaults.Skin());
            Check(fromDefaults.genome.baseSeed == 0 && fromDefaults.genome.DeltaCount == 0, $"the default creature is genome '{fromDefaults.genome}' (base 0, no deltas)");
            Check(SameBody(def, fromDefaults, out string why0), "seed 0 rebuilds the default creature without any assets" + why0);

            // 3. Creatures: a long chain of mutations (body + brain), each form round-tripped.
            var founder = CreatureForm.Create(new CreaturePlan(), a.gut, a.muscle, a.skin);
            Check(founder.genome.DeltaCount == 0, $"a founder is just its base seed ({founder.genome})");
            var rng = new System.Random(11);
            var forms = new System.Collections.Generic.List<CreatureForm> { founder };
            int bad = 0, textBad = 0, maxDeltas = 0; long totalDeltas = 0, totalChars = 0;
            string firstBad = "";
            for (int i = 0; i < 300; i++)
            {
                var parent = forms[rng.Next(forms.Count)];
                var f = parent.CloneDNA();
                CreatureTraits.Mutate(f, rng, 0.3f);
                f.brain.Mutate(rng, 0.3f, 0.25f, 12);
                f.UpdateGenome();
                forms.Add(f);

                var back = f.genome.ToForm();
                if (!SameBody(f, back, out string why) || back.genome.ToString() != f.genome.ToString()) { bad++; if (firstBad == "") firstBad = why; }
                string text = f.genome.ToString();
                if (!CreatureGenome.TryParse(text, out var parsed) || !SameBody(f, parsed.ToForm(), out _)) textBad++;
                totalDeltas += f.genome.DeltaCount; totalChars += text.Length;
                maxDeltas = Mathf.Max(maxDeltas, f.genome.DeltaCount);
            }
            int genes = CreatureGenome.Flatten(founder).Count;
            Check(bad == 0, $"300 mutated creatures: genome -> body -> genome gives identical stats and genome ({bad} differ){firstBad}");
            Check(textBad == 0, $"the text form of every creature genome rebuilds it exactly ({textBad} differ)");
            sb.AppendLine($"  creature genes {genes}; mean {totalDeltas / 300f:0.0} deltas (max {maxDeltas}), mean text {totalChars / 300f:0} chars. " +
                          $"Example 1-mutation genome: {forms[1].genome}");

            // 4. Trees.
            var settings = new SimSettings();
            var baseDna = TreeDNA.From(new TreeGenome(), a.roots, a.bark, a.leaves);
            var dnas = new System.Collections.Generic.List<TreeDNA> { baseDna };
            int treeBad = 0; long treeDeltas = 0;
            string firstTreeBad = "";
            for (int i = 0; i < 120; i++)
            {
                var d = dnas[rng.Next(dnas.Count)].Clone();
                if (i == 0) d.genome.seed = rng.Next();
                Mutator.Mutate(d, rng, 0.3f);
                dnas.Add(d);
                var code = d.Code();
                var back = code.ToDNA();
                var v1 = new Variant { dna = d }; v1.Build(settings);
                var v2 = new Variant { dna = back }; v2.Build(settings);
                string why = SameTree(v1, v2);
                if (why != null || v2.code.ToString() != code.ToString()) { treeBad++; if (firstTreeBad == "") firstTreeBad = " — " + (why ?? "genome text differs"); }
                treeDeltas += code.DeltaCount;
            }
            Check(treeBad == 0, $"120 mutated trees: genome -> body -> genome gives identical stats ({treeBad} differ){firstTreeBad}");
            var defTree = new TreeSeedGenome(0, null).ToDNA();
            Check(defTree.bark.energyUpkeepPerKg == TissueDefaults.Bark().energyUpkeepPerKg, "seed 0 rebuilds the default tree without any assets");
            sb.AppendLine($"  tree genes {TreeSeedGenome.Flatten(baseDna).Count}; mean {treeDeltas / 120f:0.0} deltas per tree");

            // 5. A whole population: run, save, load, compare, keep running.
            int assetsBefore = Resources.FindObjectsOfTypeAll<TissueMaterial>().Length;
            settings.creatureArrivalYear = 2f;
            settings.creatureArrivalMinTrees = 0;
            var sim = new EvolutionSim(settings, new TreeGenome(), a.roots, a.bark, a.leaves, 5);
            sim.creatures = new CreaturePopulation(sim, CreatureForm.Create(new CreaturePlan(), a.gut, a.muscle, a.skin), 5);
            for (int d = 0; d < 25 * 360; d++) sim.Advance(1f);
            int assetsAfter = Resources.FindObjectsOfTypeAll<TissueMaterial>().Length;
            Check(assetsAfter == assetsBefore, $"25 simulated years created no TissueMaterial assets ({assetsBefore} before, {assetsAfter} after; " +
                                               $"{sim.variants.Count} tree variants, {sim.creatures.forms.Count} creature forms)");

            string path = Path.Combine(Path.GetTempPath(), "evolution_genome_test.json");
            PopulationFile.Save(sim, path);
            long bytes = new FileInfo(path).Length;
            var loaded = PopulationFile.Load(path);
            Check(loaded.trees.Count == sim.trees.Count, $"trees survive save/load ({sim.trees.Count} -> {loaded.trees.Count})");
            Check(loaded.creatures != null && loaded.creatures.creatures.Count == sim.creatures.creatures.Count,
                  $"creatures survive save/load ({sim.creatures.creatures.Count} -> {loaded.creatures?.creatures.Count})");
            int vDiff = 0;
            foreach (var v in sim.variants.Where(v => v.alive > 0))
            {
                var lv = loaded.variants.FirstOrDefault(x => x.id == v.id);
                if (lv == null || lv.alive != v.alive || SameTree(v, lv) != null) vDiff++;
            }
            Check(vDiff == 0, $"every living tree variant is rebuilt identically from its genome ({vDiff} differ)");
            int fDiff = 0;
            foreach (var f in sim.creatures.forms.Where(f => f.alive > 0))
            {
                var lf = loaded.creatures.forms.FirstOrDefault(x => x.id == f.id);
                if (lf == null || lf.alive != f.alive || !SameBody(f, lf, out _) || (f.gait != null && lf.gait == null)) fDiff++;
            }
            Check(fDiff == 0, $"every living creature form is rebuilt identically, walk included ({fDiff} differ)");
            Check(Mathf.Approximately(loaded.Years, sim.Years), $"the clock is restored (year {sim.Years:0.00} -> {loaded.Years:0.00})");
            bool ran = true;
            try { for (int d = 0; d < 2 * 360; d++) loaded.Advance(1f); }
            catch (System.Exception e) { ran = false; sb.AppendLine("  " + e); }
            Check(ran, $"the loaded population keeps running (2 more years: {loaded.trees.Count} trees, {loaded.creatures?.creatures.Count} creatures)");
            sb.AppendLine($"  save file {bytes / 1024f:0} KB for {sim.trees.Count} trees, {sim.variants.Count} variants, " +
                          $"{sim.creatures.creatures.Count} creatures, {sim.creatures.forms.Count} forms");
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
            else if (a.biteRate != b.biteRate || a.digestEfficiency != b.digestEfficiency || a.reach != b.reach) why = " — mouth stats differ";
            else if (!a.jointTorque.SequenceEqual(b.jointTorque) || !a.jointBend.SequenceEqual(b.jointBend)) why = " — joints differ";
            else if (GaitTrial.BodyKey(a) != GaitTrial.BodyKey(b)) why = " — gait-race body key differs";
            else if (!x.dailyNeeds.SequenceEqual(y.dailyNeeds) || !x.absorption.SequenceEqual(y.absorption)) why = " — nutrition differs";
            else if (x.brain.Connections != y.brain.Connections || !x.brain.direct.SequenceEqual(y.brain.direct)) why = " — brain differs";
            else if (CreatureTraitsDiffer(x, y)) why = " — traits differ";
            return why == "";
        }

        static bool CreatureTraitsDiffer(CreatureForm x, CreatureForm y) =>
            x.gut.nutritionReport != y.gut.nutritionReport || x.skin.grip != y.skin.grip || x.muscle.tensileStrength != y.muscle.tensileStrength;

        /// <summary>null if identical, otherwise what differs.</summary>
        static string SameTree(Variant x, Variant y)
        {
            for (int s = 0; s < 3; s++)
            {
                var a = x.bodies[s]; var b = y.bodies[s];
                if (a.mass != b.mass || a.cost != b.cost || a.energyUpkeep != b.energyUpkeep || a.waterUpkeep != b.waterUpkeep || a.height != b.height)
                    return $"stage {s}: mass {a.mass} vs {b.mass}, cost {a.cost} vs {b.cost}";
            }
            if (!x.traits.SequenceEqual(y.traits)) return "trait values differ";
            if (x.stats.elderAge != y.stats.elderAge || x.stats.regen != y.stats.regen) return "variant stats differ";
            return null;
        }
    }
}
