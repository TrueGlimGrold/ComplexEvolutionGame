using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Evolution.Creatures;
using Evolution.Creatures.Trials;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Background trial checks: 50 different bodies (plus 5 exact copies) queued at once and pumped like frames with a
    /// 4 ms budget. Command line: -executeMethod Evolution.EditorTools.TrialTests.Run
    /// </summary>
    public static class TrialTests
    {
        const double FrameBudgetMs = 4.0;
        const double FrameLimitMs = 16.7;   // one frame at 60 fps

        public static void Run()
        {
            var sb = new StringBuilder("[TrialTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            var a = TreeSceneSetup.EnsureAssets();
            var founder = CreatureForm.Create(new CreaturePlan(), a.gut, a.muscle, a.skin);
            founder.alive = 1;
            var rng = new System.Random(7);

            // 1. Trials run in their own physics world: an object in the main world must not move while one runs.
            var probe = new GameObject("Main-world probe", typeof(Rigidbody), typeof(SphereCollider)) { hideFlags = HideFlags.HideAndDontSave };
            probe.transform.position = new Vector3(0f, 50f, 0f);
            Physics.SyncTransforms();
            var queue = new TrialQueue();
            RaceResult founderResult = null;
            bool separate = false;
            var first = new GaitTrial(founder, GaitLab.FreshVariants(founder.GaitJoints, rng), "founder", true, (r, c) => founderResult = r);
            first.Begin();
            separate = first.SeparatePhysics;
            while (!first.Done) first.Step();
            queue.Store(first.Kind, first.Key, first.Complete());
            first.Dispose();
            Check(separate, "trials run in their own physics scene");
            Check(Mathf.Abs(probe.transform.position.y - 50f) < 1e-3f, $"an object in the main world didn't move while a trial ran (y = {probe.transform.position.y:0.###})");
            Object.DestroyImmediate(probe);
            Check(founderResult != null && founderResult.winner != null, $"a gait trial produces a walk ({founderResult?.winner?.raceDistance:0.00} m in 10 s)");

            // 2. 50 different bodies + 5 exact copies of one of them, all queued at once.
            var forms = new List<CreatureForm>();
            for (int i = 0; i < 50; i++)
            {
                var f = founder.CloneDNA();
                CreatureTraits.Mutate(f, rng, 0.25f);
                CreatureTraits.Mutate(f, rng, 0.25f);
                f.parent = founder; f.alive = 1;
                forms.Add(f);
            }
            for (int i = 0; i < 5; i++)
            {
                var copy = forms[3].CloneDNA();
                copy.parent = founder; copy.alive = 1;
                forms.Add(copy);
            }
            int done = 0, fromCache = 0;
            foreach (var f in forms)
            {
                var form = f;
                queue.Enqueue(new GaitTrial(form, GaitLab.Challengers(founder.gait?.genome ?? founderResult.winner.genome, form.GaitJoints, rng), "new body", true,
                                            (r, cached) => { done++; if (cached) fromCache++; form.gait = r?.winner; }));
            }
            Check(queue.Pending == 55, $"55 trials queued ({queue.Pending})");

            // Pump like frames: 4 ms of trials per frame until everything is done.
            var frameTimes = new List<double>();
            var total = Stopwatch.StartNew();
            int frames = 0;
            while (queue.Pending > 0 && frames < 200000)
            {
                var sw = Stopwatch.StartNew();
                queue.Pump(int.MaxValue, FrameBudgetMs);
                frameTimes.Add(sw.Elapsed.TotalMilliseconds);
                frames++;
            }
            double totalMs = total.Elapsed.TotalMilliseconds;
            frameTimes.Sort();
            double max = frameTimes.Count > 0 ? frameTimes[frameTimes.Count - 1] : 0, p99 = frameTimes.Count > 0 ? frameTimes[(int)(0.99 * (frameTimes.Count - 1))] : 0;
            double mean = 0; foreach (var t in frameTimes) mean += t; mean /= Mathf.Max(1, frameTimes.Count);

            Check(done == 55, $"every queued body got a result ({done}/55)");
            Check(fromCache >= 5, $"identical bodies reused the cached result instead of racing again ({fromCache} from cache)");
            Check(p99 <= FrameBudgetMs + 2.0, $"99% of frames stay near the {FrameBudgetMs} ms budget (p99 {p99:0.00} ms)");
            Check(max <= FrameLimitMs, $"no frame spent more than {FrameLimitMs} ms on trials (worst {max:0.00} ms)");
            int moving = 0; foreach (var f in forms) if (f.gait != null && f.gait.Moves) moving++;
            sb.AppendLine($"  {frames} frames, {totalMs / 1000.0:0.0} s total, mean {mean:0.00} ms/frame, {queue.Completed} races run, " +
                          $"{queue.CacheHits} cache hits, {queue.StepsPerSecond:0} physics steps/s, {55.0 / (totalMs / 1000.0):0.0} trials/s; {moving}/55 bodies can walk");

            foreach (var f in forms) f.Destroy();
            founder.Destroy();
            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
