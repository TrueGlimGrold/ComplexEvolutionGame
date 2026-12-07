using System;
using System.Collections.Generic;
using System.Text;
using Evolution.Body;
using Evolution.Creatures;
using Evolution.Organism;
using Evolution.Sim;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 14 checks: the new tissue traits, the tree and worm as section graphs (stats within a few % of the old
    /// models), growth by section, the unified genome and seed strings, save v3, every mutation buildable, and the
    /// reachability test (tree → mobile → back through viable single mutations).
    /// </summary>
    public static class BodyModelTests
    {
        const float Tol = 0.03f;   // "within a few %"

        public static void Run()
        {
            var sb = new StringBuilder("[BodyModelTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }
            void Note(string what) => sb.AppendLine("       " + what);
            bool Near(float a, float b, float tol = Tol) => Mathf.Abs(a - b) <= tol * Mathf.Max(Mathf.Abs(a), Mathf.Abs(b), 1e-9f);
            string Pct(float a, float b) => $"{a:0.####} vs {b:0.####} ({(b != 0f ? (a / b - 1f) * 100f : 0f):+0.0;-0.0}%)";

            try
            {
                // ---- Step 135: tissue traits ----
                var leaf = TissueDefaults.Leaves();
                float before = leaf.energyUpkeepPerKg;
                Check(leaf.insulation == 0f && leaf.buoyancy == 0f && leaf.slickness == 0f && leaf.elasticStorage == 0f && leaf.contractility == 0f,
                      "new traits start at 0 on every built-in tissue");
                var fur = TissueDefaults.Skin(); fur.insulation = 0.5f; fur.RecalculateDerived();
                var skin = TissueDefaults.Skin();
                Check(fur.energyUpkeepPerKg > skin.energyUpkeepPerKg, $"insulation costs upkeep ({skin.energyUpkeepPerKg:0.#####} -> {fur.energyUpkeepPerKg:0.#####}/kg/day)");
                Check(fur.EffectiveConductivity < skin.EffectiveConductivity * 0.25f, "insulation 0.5 cuts heat conduction to under a quarter");
                Check(TissueNutrition.NutrientFor(TissueTrait.Insulation, false) == Nutrient.Sulfur, "insulation is paid in sulfur (keratin)");
                var cost2 = TissueDefaults.Skin(); cost2.slickness = 1f; cost2.RecalculateDerived();
                var cost1 = TissueDefaults.Skin(); cost1.slickness = 0.5f; cost1.RecalculateDerived();
                float d1 = cost1.energyUpkeepPerKg - skin.energyUpkeepPerKg, d2 = cost2.energyUpkeepPerKg - skin.energyUpkeepPerKg;
                Check(Near(d2, 4f * d1, 0.01f), "trait upkeep is squared (double the slickness = 4x the cost)");
                var bark = TissueDefaults.Bark(); bark.contractility = 0.5f; bark.RecalculateDerived();
                Check(bark.Pull > 0f && TissueDefaults.Bark().Pull == 0f && TissueDefaults.Muscle().Pull == 1f, "any tissue with contractility pulls (muscle by type)");
                var g0 = TreeSeedGenome.Base(0).genes;
                bool clean = true; foreach (var k in g0.Keys) if (k.Contains("insulation") || k.Contains("contractility")) clean = false;
                Check(clean, "unused traits don't add genes (old genomes and seed strings are unchanged)");
                Check(Enum.IsDefined(typeof(TissueType), "Fur") && (int)TissueType.Fat == 12, "new tissue kinds appended (Fur, Scale, Gland); old values unchanged");

                // ---- Step 141: the default tree as a section graph ----
                var dna = new TreeSeedGenome(0, null).ToDNA();
                var adult = StageBody.Build(dna, LifeStage.Adult, 1f, null);
                var tree = BodyConvert.FromTree(dna);
                Check(tree.Buildable, $"default tree converts to a buildable graph ({tree.sections.Count} sections) {tree.Problem()}");
                var ts = BodyMeasure.Measure(tree);
                Check(Near(ts.mass, adult.mass), "tree mass " + Pct(ts.mass, adult.mass));
                Check(Near(ts.cost, adult.cost), "tree cost " + Pct(ts.cost, adult.cost));
                Check(Near(ts.energyUpkeep, adult.energyUpkeep), "tree energy upkeep " + Pct(ts.energyUpkeep, adult.energyUpkeep));
                Check(Near(ts.waterUpkeep, adult.waterUpkeep), "tree water upkeep " + Pct(ts.waterUpkeep, adult.waterUpkeep));
                Check(Near(ts.turnover, adult.turnover), "tree turnover " + Pct(ts.turnover, adult.turnover));
                Check(Near(ts.height, adult.height), "tree height " + Pct(ts.height, adult.height));
                Check(Near(ts.crownRadius, adult.crownRadius, 0.1f), "tree crown radius " + Pct(ts.crownRadius, adult.crownRadius));
                Check(ts.Kind == BodyKind.RootedProducer && ts.anchored && ts.soilUptake > 0f && ts.lightCapture > 0f,
                      $"the tree is rooted and catches light: {ts.Summary()}");
                Check(ts.Viable, $"the tree pays for itself (balance {ts.Balance:0.00})");

                // Back to the tree engine.
                var back = BodyConvert.ToTree(tree);
                var backBody = StageBody.Build(back, LifeStage.Adult, 1f, null);
                Check(Near(backBody.mass, adult.mass) && Near(backBody.cost, adult.cost) && Near(backBody.height, adult.height),
                      $"tree -> graph -> tree: mass {Pct(backBody.mass, adult.mass)}, height {Pct(backBody.height, adult.height)}");
                var tg1 = Evolution.Sim.TreeSeedGenome.Flatten(back); var tg0 = Evolution.Sim.TreeSeedGenome.Flatten(dna);
                Check(tg1.Hash() == tg0.Hash(), "...and its genes are exactly the default tree's (the tree engine runs it identically)");

                // ---- Step 141: the default worm ----
                var worm = CreatureForm.CreateDefault();
                var wg = BodyConvert.FromCreature(worm);
                Check(wg.Buildable, $"default creature converts to a buildable graph ({wg.sections.Count} sections, {wg.JointCount} joints) {wg.Problem()}");
                var ws = BodyMeasure.Measure(wg);
                var wb = worm.body;
                Check(Near(ws.mass, wb.mass), "worm mass " + Pct(ws.mass, wb.mass));
                Check(Near(ws.cost, wb.cost), "worm cost " + Pct(ws.cost, wb.cost));
                Check(Near(ws.energyUpkeep, wb.energyUpkeep), "worm energy upkeep " + Pct(ws.energyUpkeep, wb.energyUpkeep));
                Check(Near(ws.lifespanDays, wb.lifespanDays), "worm tissue lifespan " + Pct(ws.lifespanDays, wb.lifespanDays));
                Check(ws.jointCount == wb.jointBend.Length, $"worm joints {ws.jointCount} vs {wb.jointBend.Length}");
                float minBend = float.MaxValue; foreach (var b in ws.jointBend) if (b > 0f) minBend = Mathf.Min(minBend, b);
                float oldBend = float.MaxValue; foreach (var b in wb.jointBend) oldBend = Mathf.Min(oldBend, b);
                if (wb.jointBend.Length > 0) Check(Near(minBend, oldBend, 0.1f), "worm tightest joint bend " + Pct(minBend, oldBend));
                float oldTorque = float.MaxValue; foreach (var t in wb.jointTorque) oldTorque = Mathf.Min(oldTorque, t);
                if (wb.jointTorque.Length > 0) Check(Near(ws.minJointTorque, oldTorque, 0.1f), "worm weakest joint torque " + Pct(ws.minJointTorque, oldTorque));
                Check(Near(ws.heatConductance, wb.heatConductance, 0.1f), "worm heat loss " + Pct(ws.heatConductance, wb.heatConductance));
                Check(ws.Kind == BodyKind.MobileEater && !ws.anchored, $"the worm eats and moves: {ws.Summary()}");
                Check(ws.Viable, $"the worm pays for itself (balance {ws.Balance:0.00})");
                var wback = BodyConvert.ToCreature(wg);
                Check(Near(wback.body.mass, wb.mass) && Near(wback.body.energyUpkeep, wb.energyUpkeep),
                      $"creature -> graph -> creature: mass {Pct(wback.body.mass, wb.mass)}, upkeep {Pct(wback.body.energyUpkeep, wb.energyUpkeep)}");

                // A creature with limbs, bone and weapons converts too.
                var rich = worm.plan.Clone();
                rich.boneThickness = 0.08f; rich.fatThickness = 0.05f;
                rich.limbs = new List<LimbDef> { new LimbDef { position = 0.3f, claw = 1f }, new LimbDef { position = 0.7f } };
                rich.weapons = new List<WeaponDef> { new WeaponDef { position = 0.6f } };
                var richForm = CreatureForm.Create(rich, worm.gut, worm.muscle, worm.skin, worm.brain, false);
                var rg = BodyConvert.FromCreature(richForm);
                var rs = BodyMeasure.Measure(rg);
                Check(rg.Buildable && Near(rs.mass, richForm.body.mass) && Near(rs.energyUpkeep, richForm.body.energyUpkeep),
                      $"a boned, legged, spiked creature: mass {Pct(rs.mass, richForm.body.mass)}, upkeep {Pct(rs.energyUpkeep, richForm.body.energyUpkeep)} {rg.Problem()}");

                // ---- Step 139: growth by section ----
                var baby = tree.AtStage(0, 0.5f);
                Check(baby.Buildable && baby.sections.Count < tree.sections.Count, $"a baby tree lacks its twigs ({baby.sections.Count} of {tree.sections.Count} sections)");
                Check(BodyMeasure.Measure(baby).mass < ts.mass * 0.2f, "and is much lighter");

                // ---- Step 140: the unified genome ----
                var tgen = BodyGenome.Of(tree);
                var tgen2 = BodyGenome.Of(tgen.ToGraph());
                Check(tgen.genes.Hash() == tgen2.genes.Hash(), $"tree graph -> genes -> graph -> genes is exact ({tgen.genes.Count} genes)");
                var wgen = BodyGenome.FromCreature(worm);
                Check(wgen.Brain() != null && wgen.Brain().Count > 10, "a creature's brain genes ride along in its body genome");
                string seed = wgen.Export("Worm");
                Check(BodyGenome.TryImport(seed, out var wimp, out var err) && wimp.genes.Hash() == wgen.genes.Hash(),
                      $"EVO-B2 seed string round-trips ({seed.Length} chars) {err}");
                string tseed = BodyGenome.Base(BodyGenome.TreeBase).Export();
                Check(tseed.Length < 40, $"the default tree's EVO-B2 string is tiny ({tseed.Length} chars: only differences are stored)");

                // ---- Step 143: old seed strings still import ----
                Check(BodyGenome.TryImport(SeedString.Export(dna, "Oak"), out var fromT, out err) && fromT.ToGraph().Buildable, $"an EVO-T2 tree string imports as a body {err}");
                Check(BodyGenome.TryImport(SeedString.Export(worm), out var fromC, out err) && fromC.ToGraph().Buildable, $"an EVO-C2 creature string imports as a body {err}");
                Check(SeedString.TryImport(SeedString.Export(dna), out TreeDNA _, out _), "EVO-T2 strings import as trees");
                Check(!BodyGenome.TryImport("EVO-B2:garbage!!", out _, out err), "a damaged string is refused: " + err);
                var save = new PopulationSave();
                save.bases.Add(new GenomeBaseSave { kind = "tree", id = 0, names = new[] { "Roots", "Bark", "Leaves" } });
                save.bases.Add(new GenomeBaseSave { kind = "creature", id = 0, names = new[] { "Gut", "Muscle", "Skin" } });
                save.version = 1;
                PopulationFile.Upgrade(save);
                Check(save.version >= 3 && save.bases.TrueForAll(b => !string.IsNullOrEmpty(b.body) && BodyGenome.TryImport(b.body, out _, out _)),
                      "a version 1 save upgrades to version 3 (every base gets its body)");

                // ---- Step 142: every mutation stays buildable ----
                var rng = new System.Random(14);
                var ok = new int[BodyMutator.Count];
                int made = 0, nulls = 0, broken = 0, nan = 0;
                foreach (var start in new[] { tree, wg })
                {
                    for (int chain = 0; chain < 6; chain++)
                    {
                        var g = start;
                        for (int step = 0; step < 120; step++)
                        {
                            var op = (BodyMutation)rng.Next(BodyMutator.Count);
                            var m = BodyMutator.Apply(g, op, rng, out _);
                            if (m == null) { nulls++; continue; }
                            made++; ok[(int)op]++;
                            if (!m.Buildable) broken++;
                            var st = BodyMeasure.Measure(m);
                            if (float.IsNaN(st.mass) || float.IsInfinity(st.mass) || float.IsNaN(st.energyUpkeep) || st.mass <= 0f) nan++;
                            if (!BodyGenome.Of(m).ToGraph().Buildable) broken++;
                            g = m;
                        }
                    }
                }
                Check(broken == 0 && nan == 0, $"{made} mutations: all buildable, all measurable, all survive genes and back ({nulls} attempts refused as unbuildable)");
                var missing = new List<string>();
                for (int i = 0; i < ok.Length; i++) if (ok[i] == 0) missing.Add(((BodyMutation)i).ToString());
                Check(missing.Count == 0, "every operator works: " + (missing.Count == 0 ? "resize, add, remove, split, fuse, layers, traits, duplicate, mirror, radial..." : "never applied: " + string.Join(", ", missing)));

                // ---- Step 142: reachability ----
                var path = new List<string>();
                var mobile = Walk(tree, s => s.Mobile, s => (s.jointCount > 0 ? 1f : 0f) + (s.poweredJoints > 0 ? 2f : 0f) + (s.anchored ? 0f : 1f) + 0.5f * (1f - s.anchor), new System.Random(7), path, out var reached);
                Check(mobile != null, $"tree -> mobile in {path.Count} viable single mutations: {string.Join(" / ", path)}");
                if (mobile != null)
                {
                    var ms = BodyMeasure.Measure(mobile);
                    Note($"reached: {ms.Summary()}, balance {ms.Balance:0.00}");
                    var path2 = new List<string>();
                    var rooted = Walk(mobile, s => s.Kind == BodyKind.RootedProducer, s => s.anchored ? 3f : s.anchor, new System.Random(8), path2, out _);
                    Check(rooted != null, $"... and back to a rooted plant in {path2.Count}: {string.Join(" / ", path2)}");
                }
                // The long way: tree -> an eating, moving animal (a mouth on a section lined with gut tissue). One path is
                // enough to show it's reachable, so a few search seeds are tried.
                List<string> path3 = null; int tried = 0;
                for (int sd = 9; sd < 15 && path3 == null; sd++)
                {
                    tried++;
                    var p3 = new List<string>();
                    var eater = Walk(tree, s => s.Kind == BodyKind.MobileEater,
                                     s => (s.jointCount > 0 ? 1f : 0f) + (s.poweredJoints > 0 ? 2f : 0f) + (s.anchored ? 0f : 1f) + 0.5f * (1f - s.anchor)
                                          + (s.mouthOpening > 0f ? 1f : 0f) + (s.gutAnywhere > 0f ? 1f : 0f) + (s.canEat ? 3f : 0f),
                                     new System.Random(sd), p3, out _, 150);
                    if (eater != null) path3 = p3;
                }
                Check(path3 != null, path3 != null ? $"tree -> an eating, moving animal in {path3.Count} (search {tried}): {string.Join(" / ", path3)}"
                                                   : $"tree -> an eating, moving animal: not found in {tried} searches of 150 steps");
            }
            catch (Exception e) { Check(false, "exception: " + e); }

            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            if (failed == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }

        /// <summary>
        /// A greedy walk: at every step try many random single mutations, keep only buildable and viable ones, and take the
        /// one that gets closest to the goal (ties: the best energy balance). Null if the goal isn't reached.
        /// </summary>
        static BodyGraph Walk(BodyGraph start, Func<BodyStats, bool> goal, Func<BodyStats, float> progress, System.Random rng, List<string> path,
                              out BodyStats reached, int maxSteps = 40, int samples = 160)
        {
            var g = start;
            reached = BodyMeasure.Measure(g);
            for (int step = 0; step < maxSteps; step++)
            {
                if (goal(reached)) return g;
                BodyGraph best = null; BodyStats bestS = null; string bestWhat = null; float bestScore = float.MinValue;
                float here = progress(reached);
                for (int i = 0; i < samples; i++)
                {
                    var m = BodyMutator.Apply(g, (BodyMutation)rng.Next(BodyMutator.Count), rng, out var what);
                    if (m == null) continue;
                    var s = BodyMeasure.Measure(m);
                    if (!s.Viable) continue;
                    float score = progress(s) * 10f + Mathf.Min(s.Balance, 3f) + (rng.Next(1000) * 1e-5f);
                    if (score > bestScore) { bestScore = score; best = m; bestS = s; bestWhat = what; }
                }
                if (best == null) return null;
                // Neutral drift is allowed (anchoring creeps down, contractility creeps up), but never backwards.
                if (progress(bestS) < here) continue;
                g = best; reached = bestS; path.Add(bestWhat);
            }
            return goal(reached) ? g : null;
        }
    }
}
