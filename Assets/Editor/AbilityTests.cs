using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Evolution.Body;
using Evolution.Body.Trials;
using Evolution.Creatures;
using Evolution.Creatures.Trials;
using Evolution.Organism;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 15 checks: the universal trial suite on the default worm, the default tree and bodies built to test one ability
    /// each (a tiny climber, a glider, a floater, a horned body), caching, reproducibility and the trial budget.
    /// </summary>
    public static class AbilityTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[AbilityTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }
            void Note(string what) => sb.AppendLine("       " + what);
            try
            {
                // ---- The default worm ----
                var wormG = BodyConvert.DefaultCreature();
                var worm = AbilityTrial.RunNow(wormG, out var wt);
                Note("worm: " + worm.Summary());
                Note($"worm card: {worm.stepsRun} physics steps, {worm.msSpent:0} ms, longest step {wt.MaxStepMs:0.0} ms, skipped: {string.Join(", ", worm.skipped)}");
                Check(worm.run > 0.005f && worm.clips.ContainsKey("run"), $"144 the worm runs ({worm.run:0.###} m/s) and has a run clip");
                Check(worm.walk > 0f && worm.walk <= worm.run + 1e-6f && worm.walkCostPerMetre <= worm.runCostPerMetre + 1e-3f,
                      $"144 walk vs run: walk {worm.walk:0.###} m/s at {worm.walkCostPerMetre:0.#} J/m, run {worm.run:0.###} m/s at {worm.runCostPerMetre:0.#} J/m");
                Check(worm.steepestHold < 90f, $"145 a 99 kg worm can't hold on to a wall (steepest {worm.steepestHold:0}°)");
                Check(worm.clingSlickBar < 0f && worm.clingSlickTrunk < 0f, "146 ...nor hang from a bar or a trunk");
                Check(worm.swimSubmerged > 0f || worm.swimSurface > 0f, $"147 the worm swims ({worm.swimSurface:0.###} / {worm.swimSubmerged:0.###} m/s, {worm.buoyancy})");
                Check(!worm.flyTested && worm.skipped.Contains("fly"), "148 the worm can't fly: its fly trial is skipped at once (no surface could lift it)");
                Check(worm.crushMass > 0f && worm.carryMass >= 0f, $"151 crush mass {worm.crushMass:0} kg, carries {worm.carryMass:0} kg");
                Check(!float.IsPositiveInfinity(worm.safeFall), $"152 a 99 kg worm doesn't survive every fall (safe from {worm.safeFall:0} m; impact at under {worm.safeImpactSpeed:0.#} m/s)");
                Note($"153 rights itself: {worm.rightsItself}");
                Check(worm.GetSense(Sense.Light) != null && worm.GetSense(Sense.Light).range > 0f, $"154 sight {worm.GetSense(Sense.Light)?.range:0.#} m, scan {worm.GetSense(Sense.Light)?.scanSpeed:0} °/s");
                Check(worm.Best != null && worm.attacks.Exists(a => a.source.StartsWith("attack")), $"155 attacks: {Describe(worm.attacks)}; best {worm.Best?.source}");
                Check(worm.reachHeight > 0f && worm.reachForward > 0f, $"156 reach {worm.reachHeight:0.##} m up, {worm.reachForward:0.##} m out");

                // ---- Reproducible and cached ----
                // Physics is repeatable when the same trials run in the same order in a fresh world (as in any one run of a world).
                TrialPhysicsPool.Clear();
                var first = AbilityTrial.RunNow(wormG, out _);
                TrialPhysicsPool.Clear();
                var again = AbilityTrial.RunNow(wormG, out _);
                Check(again.run == first.run && again.swimSubmerged == first.swimSubmerged && again.crushMass == first.crushMass && again.key == worm.key, "the same body gives exactly the same card (own random numbers)");
                var q = new TrialQueue();
                q.Store(AbilityTrial.KindName, worm.key, worm);
                AbilityCard got = null; bool fromCache = false;
                q.Enqueue(new AbilityTrial(wormG, (c, cached) => { got = c; fromCache = cached; }));
                q.RunAll();
                Check(fromCache && got == worm, "157 an identical body gets its card from the cache");
                var mutated = wormG.Clone(); mutated.tissues[0].hardness *= 1.5f; mutated.tissues[0].RecalculateDerived();
                Check(new AbilityTrial(mutated).Key != worm.key, "a changed body has a different card key");

                // ---- The rooted founder ----
                var tree = AbilityTrial.RunNow(Founders.Rooted(), out var tt);
                Note("rooted founder: " + tree.Summary());
                Check(tree.run == 0f && tree.swimSubmerged == 0f && !tree.canTakeOff && tree.skipped.Contains("run"), "rooted bodies run the trials too and score 0 (movement skipped: rooted)");
                Check(tree.crushMass > 0f, $"the rooted founder has a crush mass ({tree.crushMass:0} kg)");
                Note($"rooted card: {tree.msSpent:0} ms, skipped: {string.Join(", ", tree.skipped)}");

                // ---- A tiny worm: adhesion beats weight (square-cube) ----
                var tiny = wormG.AtStage(2, 0.05f);
                var tc = AbilityTrial.RunNow(tiny, out _);
                Note("tiny worm (5 cm): " + tc.Summary());
                // Square-cube: the same sticky skin (grip 1, like a snail's foot) on a 5 cm and a 1.4 m worm.
                var sticky = wormG.Clone();
                foreach (var tis in sticky.tissues) if (tis.type == TissueType.Skin) { tis.grip = 1f; tis.RecalculateDerived(); }
                var bigSticky = AbilityTrial.RunNow(sticky, out _);
                var smallSticky = AbilityTrial.RunNow(sticky.AtStage(2, 0.05f), out _);
                Note("small sticky: " + string.Join("; ", smallSticky.notes));
                Note("big sticky: " + string.Join("; ", bigSticky.notes));
                Check(smallSticky.steepestHold > bigSticky.steepestHold || (smallSticky.clingSlickBar > bigSticky.clingSlickBar),
                      $"145/146 with the same sticky skin a 5 cm worm holds on where a 1.4 m one can't (steepest {smallSticky.steepestHold:0}° vs {bigSticky.steepestHold:0}°, bar slickness {smallSticky.clingSlickBar:0.#} vs {bigSticky.clingSlickBar:0.#}, trunk {smallSticky.clingSlickTrunk:0.#} vs {bigSticky.clingSlickTrunk:0.#})");
                Check(tc.safeFall > worm.safeFall, $"152 small bodies survive bigger falls ({Fmt(tc.safeFall)} m vs {Fmt(worm.safeFall)} m)");

                // ---- A glider: a light body with two wide, flat wings ----
                var glider = Glider();
                var gc = AbilityTrial.RunNow(glider, out _);
                Note("glider: " + gc.Summary());
                Check(gc.flyTested && gc.glideRatio > 0.5f, $"148 a flat-winged body is tested for flight and glides {gc.glideRatio:0.##}:1");

                // ---- A floater ----
                var floater = wormG.Clone();
                foreach (var t in floater.tissues) { t.buoyancy = 0.8f; t.RecalculateDerived(); }
                var fc = AbilityTrial.RunNow(floater, out _);
                Check(fc.buoyancy == "floats", $"147 buoyant tissue floats ({fc.buoyancy}; the plain worm {worm.buoyancy})");

                // ---- A horned, legged body ----
                var rich = CreatureForm.CreateDefault();
                var plan = rich.plan.Clone();
                plan.limbs = new List<LimbDef> { new LimbDef { position = 0.3f }, new LimbDef { position = 0.7f } };
                plan.weapons = new List<WeaponDef> { new WeaponDef { kind = WeaponKind.Horn, position = 0.9f, length = 1.5f, sharpness = 0.9f } };
                plan.boneThickness = 0.08f;
                var richForm = CreatureForm.Create(plan, rich.gut, rich.muscle, rich.skin, rich.brain, false);
                var rc = AbilityTrial.RunNow(BodyConvert.FromCreature(richForm), out var rt);
                Note("legged + horned: " + rc.Summary());
                Note("legged stage steps: " + StageTimes(rc));
                Note($"rig sizes: worm {wt.Template.Parts} parts / {wt.Template.segs.Count} segments / {wt.Template.Dofs} dofs, legged {rt.Template.Parts} / {rt.Template.segs.Count} / {rt.Template.Dofs}, sections {wt.Template.graph.sections.Count} / {rt.Template.graph.sections.Count}");
                Note("worm stage steps: " + StageTimes(worm));
                Check(rc.attacks.Select(a => a.source).Distinct().Count() >= 3, $"155 every damage source is tried: {Describe(rc.attacks)}");

                // ---- 158: budget ----
                // At 10x speed (10 days a second) a world makes about 0.44 new forms a second (2,426 forms in 150 years, Phase 13
                // long run). Trials get 4 ms of each frame (SimSettings.trialMsPerFrame), 240 ms a second at 60 fps, so a card may take about 540 ms.
                const double formsPerSecond = 2426.0 / (150.0 * 365.0 / 10.0), msPerSecond = 4.0 * 60.0;   // trialMsPerFrame = 4 ms at 60 fps
                double allowed = msPerSecond / formsPerSecond;
                double[] times = { worm.msSpent, rc.msSpent, tc.msSpent, gc.msSpent };
                double worst = 0, mean = 0; foreach (var x in times) { worst = Math.Max(worst, x); mean += x / times.Length; }
                Note($"trial time in the physics engine {RigTrialArena.SimTicks * 1000.0 / Stopwatch.Frequency:0} ms, building lanes {RigTrialArena.BuildTicks * 1000.0 / Stopwatch.Frequency:0} ms, removing them {RigTrialArena.DisposeTicks * 1000.0 / Stopwatch.Frequency:0} ms");
                Note($"card times: worm {worm.msSpent:0} ms, legged {rc.msSpent:0} ms, tiny {tc.msSpent:0} ms, glider {gc.msSpent:0} ms, tree {tree.msSpent:0} ms; allowed ~{allowed:0} ms");
                Check(mean <= allowed, $"158 cards fit the 10x budget on average ({mean:0} ms per card, {allowed:0} ms allowed per new form; the slowest, {worst:0} ms, makes the queue lag for a while)");
                double maxStep = Math.Max(Math.Max(wt.MaxStepMs, rt.MaxStepMs), tt.MaxStepMs);
                double p99 = Math.Max(Math.Max(wt.P99StepMs, rt.P99StepMs), tt.P99StepMs);
                Note($"longest steps: worm {wt.MaxStepMs:0.0} ms ({wt.MaxStepWhat}), legged {rt.MaxStepMs:0.0} ms ({rt.MaxStepWhat}), tree {tt.MaxStepMs:0.0} ms ({tt.MaxStepWhat})");
                Check(p99 < 8.0, $"158 a trial step fits in a frame: 99% of steps under {p99:0.0} ms (longest {maxStep:0.0} ms, set-up and pauses included)");
                Check(TrialPhysicsPool.Created <= 4, $"158 physics worlds come from a shared pool ({TrialPhysicsPool.Created} made since the last reset, for all the cards after it)");
            }
            catch (Exception e) { Check(false, "exception: " + e); }
            finally { TrialPhysicsPool.Clear(); }

            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            if (failed == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }

        public static void SimOverhead()
        {
            var ph = TrialPhysicsPool.Take();
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 2000; i++) ph.Simulate(0.01f);
            double empty = sw.Elapsed.TotalMilliseconds / 2000.0;
            TrialPhysicsPool.Give(ph);
            var t = RigTemplate.From(BodyConvert.DefaultCreature());
            string res = $"[SimOverhead] empty scene {empty * 1000:0} us per step";
            foreach (int n in new[] { 1, 4, 16, 48 })
            {
                var specs = new List<LaneSpec>();
                for (int i = 0; i < n; i++) specs.Add(new LaneSpec { drive = DriveGenome.Pose(t.Dofs, t.Parts, new System.Random(i), 0.3f) });
                var a = new RigTrialArena(t, specs, 5f);
                a.Step();
                long s0 = RigTrialArena.SimTicks; var w = Stopwatch.StartNew();
                for (int i = 0; i < 300; i++) a.Step();
                res += $"; {n} worm lanes: {w.Elapsed.TotalMilliseconds / 300.0 * 1000:0} us per step ({(RigTrialArena.SimTicks - s0) * 1000.0 / Stopwatch.Frequency / 300.0 * 1000:0} in the engine)";
                a.Dispose();
            }
            TrialPhysicsPool.Clear();
            Debug.Log(res);
        }

        public static void ClimbDebug()
        {
            var sb = new StringBuilder("[ClimbDebug]\n");
            var g = BodyConvert.DefaultCreature();
            foreach (var tis in g.tissues) if (tis.type == TissueType.Skin) { tis.grip = 1f; tis.RecalculateDerived(); }
            var t = RigTemplate.From(g.AtStage(2, 0.05f));
            sb.AppendLine($"mass {t.totalMass * 1000:0.##} g, size {t.size:0.###} m, parts {t.Parts}, part masses {string.Join(",", t.partMass)}, grip {string.Join(",", t.partGrip)}");
            foreach (var j in t.joints) sb.AppendLine($"  joint axis {j.axes[0]} {j.kind} bend {j.bend:0.##} torque {j.torque:0.######} kp {j.kp:0.######} kd {j.kd:0.######}");
            foreach (var s in t.segs) sb.AppendLine($"  seg {s.shape} a {s.a.ToString("0.0000")} b {s.b.ToString("0.0000")} r {s.r:0.0000} grip {s.grip}");
            foreach (int v in new[] { 0, 1, 2, 3 })
            {
                bool limp = false;
                var d = v == 0 ? DriveGenome.Pose(t.Dofs, t.Parts, new System.Random(1), 0f) : DriveGenome.Pose(t.Dofs, t.Parts, new System.Random(1), 0.2f);
                var env = new TrialEnv();
                if (v == 3) env.adhesion = false;
                sb.AppendLine($"  variant {v}: bias {d.bias[0]:0.###} amp {d.amp[0]:0.###} grip {d.gripLength[0]:0.##}");
                var specs = new List<LaneSpec> { new LaneSpec { drive = d, env = env } };
                var a = new RigTrialArena(t, specs, 2f);
                while (!a.Done)
                {
                    a.Step(); var l = a.lanes[0];
                    if (Mathf.RoundToInt(a.Time * 100f) % 25 == 0)
                        if (Mathf.RoundToInt(a.Time * 100f) % 100 == 0) sb.AppendLine($"  v{v} t {a.Time:0.00} com {(l.Com() - l.startCom).ToString("0.0000")} v {l.ComVelocity().ToString("0.000")} low {l.Lowest():0.0000} p0 {l.parts[0].position.ToString("0.0000")} p1 {(l.parts.Length > 1 ? l.parts[1].position.ToString("0.0000") : "")}");
                }
                a.Dispose();
            }
            TrialPhysicsPool.Clear();
            Debug.Log(sb.ToString());
        }

        public static void GlideDebug()
        {
            var sb = new StringBuilder("[GlideDebug]\n");
            var t = RigTemplate.From(Glider());
            sb.AppendLine($"mass {t.totalMass:0.###} kg, parts {t.Parts}, segs {t.segs.Count}, com {t.Com}");
            foreach (var s in t.segs) sb.AppendLine($"  seg {s.shape} a {s.a} b {s.b} r {s.r:0.###} aspect {s.aspect} n {s.flatNormal} vol {s.volume:0.#####}");
            foreach (float pitch in new[] { 0f, 6f, 12f, 24f })
            {
                var rot = Quaternion.AngleAxis(pitch, Vector3.right);
                var specs = new List<LaneSpec> { new LaneSpec { env = new TrialEnv { airDrag = true, ground = false }, drive = DriveGenome.Limp(t.Dofs, t.Parts), height = 20f, rotation = rot, launch = rot * Vector3.forward * 7f } };
                var a = new RigTrialArena(t, specs, 5f);
                while (!a.Done) { a.Step(); var l = a.lanes[0]; if (l.time > 0f && Mathf.RoundToInt(a.Time * 100f) % 100 == 0) sb.AppendLine($"  pitch {pitch} t {a.Time:0.0} com {l.Com() - l.startCom} v {l.ComVelocity()} fwd {l.parts[0].rotation * Vector3.forward} up {l.parts[0].rotation * Vector3.up}"); }
                a.Dispose();
            }
            TrialPhysicsPool.Clear();
            Debug.Log(sb.ToString());
        }

        static string StageTimes(AbilityCard c)
        {
            var parts = new List<string>();
            foreach (var kv in c.stageMs) parts.Add($"{kv.Key} {kv.Value:0}");   // physics steps each stage ran
            return string.Join(", ", parts);
        }

        static string Fmt(float v) => float.IsPositiveInfinity(v) ? "any" : v.ToString("0.#");

        static string Describe(List<AttackAbility> list)
        {
            var parts = new List<string>();
            foreach (var a in list) parts.Add($"{a.source} {a.damage:0.#} dmg/{a.cooldown:0.##} s reach {a.reach:0.##} m");
            return string.Join("; ", parts);
        }

        /// <summary>
        /// A light 0.8 m body built to glide: a heavy head in front, two wide, very flat, rigid wings (a stretched membrane,
        /// like a flying squirrel's) set at 4 degrees, and a small flat tail behind. The balance point sits just ahead of the
        /// wings' pressure centre, so it is steady in pitch, as a paper dart is.
        /// </summary>
        internal static BodyGraph Glider()
        {
            var g = new BodyGraph();
            var skin = TissueDefaults.Skin(); skin.density = 300f; skin.RecalculateDerived();
            var muscle = TissueDefaults.Muscle(); muscle.density = 500f; muscle.RecalculateDerived();
            int si = g.AddTissue(skin), mi = g.AddTissue(muscle);
            void Layers(Section s) { s.layers.Add(new SectionLayer { tissue = mi, outer = 0.6f }); s.layers.Add(new SectionLayer { tissue = si }); }
            var body = new Section { a = new Vector3(0f, 0.05f, 0f), b = new Vector3(0f, 0.05f, 0.8f), r0 = 0.03f, r1 = 0.03f, label = BodyConvert.Segment };
            Layers(body); g.Add(body);
            var head = new Section { shape = SectionShape.Blob, parent = 0, attach = 1f, a = new Vector3(0f, 0.05f, 0.8f), b = new Vector3(0f, 0.05f, 0.86f), r0 = 0.06f, r1 = 0.06f, label = BodyConvert.Segment };
            Layers(head); g.Add(head);
            float inc = 4f * Mathf.Deg2Rad;
            foreach (float side in new[] { -1f, 1f })
            {
                var w = new Section
                {
                    parent = 0, attach = 0.5f, a = new Vector3(side * 0.03f, 0.05f, 0.4f), b = new Vector3(side * 0.6f, 0.05f, 0.4f),
                    r0 = 0.0175f, r1 = 0.0175f, aspect = 10f, flatNormal = new Vector3(0f, Mathf.Cos(inc), -Mathf.Sin(inc)), label = BodyConvert.Limb,
                };
                Layers(w); g.Add(w);
                var tail = new Section
                {
                    parent = 0, attach = 0.05f, a = new Vector3(side * 0.03f, 0.05f, 0.04f), b = new Vector3(side * 0.22f, 0.05f, 0.04f),
                    r0 = 0.0125f, r1 = 0.0125f, aspect = 6f, flatNormal = Vector3.up, label = BodyConvert.Limb,
                };
                Layers(tail); g.Add(tail);
            }
            return g;
        }
    }
}
