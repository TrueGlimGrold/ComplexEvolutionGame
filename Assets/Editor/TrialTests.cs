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
    /// Background trial checks: 20 different bodies (plus 5 exact copies) queued at once and pumped like frames with a
    /// 4 ms budget. Command line: -executeMethod Evolution.EditorTools.TrialTests.Run
    /// </summary>
    public static class TrialTests
    {
        const double FrameBudgetMs = 4.0;
        const double FrameLimitMs = 16.7;   // one frame at 60 fps
        const int Bodies = 20;

        public static void Run()
        {
            var sb = new StringBuilder("[TrialTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            var founder = OldBodies.Default();
            founder.alive = 1;
            var rng = new System.Random(7);

            // 1. Trials run in their own physics world: an object in the main world must not move while one runs.
            var probe = new GameObject("Main-world probe", typeof(Rigidbody), typeof(SphereCollider)) { hideFlags = HideFlags.HideAndDontSave };
            probe.transform.position = new Vector3(0f, 50f, 0f);
            Physics.SyncTransforms();
            var queue = new TrialQueue();
            Evolution.Body.Trials.AbilityCard founderCard = null;
            var first = new Evolution.Body.Trials.AbilityTrial(founder.graph, (r, c) => founderCard = r);
            first.Begin();
            while (!first.Done) first.Step();
            queue.Store(first.Kind, first.Key, first.Complete());
            first.Dispose();
            Check(Mathf.Abs(probe.transform.position.y - 50f) < 1e-3f, $"an object in the main world didn't move while a trial ran (y = {probe.transform.position.y:0.###})");
            Object.DestroyImmediate(probe);
            Check(founderCard != null, $"a body's trials give its ability card ({founderCard?.Summary()})");

            // 2. Phase 33: 20 different bodies (each mutated twice) + 5 exact copies of one of them, all queued at once.
            var forms = new List<CreatureForm>();
            for (int i = 0; i < Bodies; i++)
            {
                var g = founder.graph;
                for (int m = 0; m < 2; m++) g = Evolution.Body.BodyMutator.Mutate(g, rng, out _) ?? g;
                var f = CreatureForm.FromGraph(g, founder.brain);
                f.parent = founder; f.alive = 1;
                forms.Add(f);
            }
            for (int i = 0; i < 5; i++)
            {
                var copy = forms[3].Copy();
                copy.parent = founder; copy.alive = 1;
                forms.Add(copy);
            }
            int done = 0, fromCache = 0, n = forms.Count;
            foreach (var f in forms)
            {
                var form = f;
                queue.Enqueue(new Evolution.Body.Trials.AbilityTrial(form.graph, (r, cached) => { done++; if (cached) fromCache++; form.ability = r; }));
            }
            Check(queue.Pending == n, $"{n} trials queued ({queue.Pending})");

            // Pump like frames: 4 ms of trials per frame until everything is done.
            var frameTimes = new List<double>();
            var total = Stopwatch.StartNew();
            int frames = 0;
            while (queue.Pending > 0 && frames < 400000)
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

            Check(done == n, $"every queued body got a result ({done}/{n})");
            Check(fromCache >= 5, $"identical bodies reused the cached result instead of running again ({fromCache} from cache)");
            Check(p99 <= FrameBudgetMs + 2.0, $"99% of frames stay near the {FrameBudgetMs} ms budget (p99 {p99:0.00} ms)");
            Check(max <= FrameLimitMs, $"no frame spent more than {FrameLimitMs} ms on trials (worst {max:0.00} ms)");
            int moving = 0; foreach (var f in forms) if (f.ability != null && Mathf.Max(f.ability.walk, f.ability.run) > 0f) moving++;
            sb.AppendLine($"  {frames} frames, {totalMs / 1000.0:0.0} s total, mean {mean:0.00} ms/frame, {queue.Completed} trials run, " +
                          $"{queue.CacheHits} cache hits, {queue.StepsPerSecond:0} physics steps/s, {n / (totalMs / 1000.0):0.0} trials/s; {moving}/{n} bodies can walk");

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
