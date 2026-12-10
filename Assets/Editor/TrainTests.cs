using System.Text;
using Evolution.Body;
using Evolution.Body.Trials;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>Phase 28 (steps 239-241): training more, a body going on learning from its parent, and the idle pose.</summary>
    public static class TrainTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[TrainTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }
            try
            {
                var body = Founders.Mover();
                var first = AbilityTrial.RunNow(body, out _);
                Check(first.bestDrive != null, "240 the card keeps the best running movement its trials found");
                Check(first.clips.ContainsKey("idle"), "241 the trials find an idle pose (a clip of the body at rest)");

                // Another round, starting from the best so far.
                var t = new AbilityTrial(body) { StartFrom = first.bestDrive };
                t.Begin();
                while (!t.Done) t.Step();
                var second = (AbilityCard)t.Complete();
                t.Dispose();
                var merged = AbilityCard.Better(first, second, out var improved);
                Check(merged.run >= first.run && merged.run >= second.run, $"239 a round only replaces what it beat: run {first.run:0.###} then {second.run:0.###}, kept {merged.run:0.###}");
                bool none = true;
                for (int k = 0; k < merged.climb.Length; k++) none &= merged.climb[k] >= Mathf.Max(first.climb[k], second.climb[k]) - 1e-6f;
                Check(none && merged.reachHeight >= first.reachHeight && merged.biteKgPerDay >= first.biteKgPerDay, "every speed, reach and the bite are the better of the two rounds");
                Check(second.run >= 0.9f * first.run, $"240 starting from the best so far, the new round runs about as well or better ({second.run:0.###} against {first.run:0.###} m/s)");
                sb.AppendLine("  info improved: " + (improved.Count > 0 ? string.Join(", ", improved) : "nothing"));

                // A slightly changed child starts from its parent's movement.
                var child = body.Clone();
                foreach (var s in child.sections) { s.a *= 1.05f; s.b *= 1.05f; }
                var tc = new AbilityTrial(child) { StartFrom = first.bestDrive };
                tc.Begin();
                while (!tc.Done) tc.Step();
                var cc = (AbilityCard)tc.Complete();
                tc.Dispose();
                Check(cc.run > 0f && cc.run >= 0.7f * first.run, $"240 a 5% larger child, starting from its parent's movement, runs {cc.run:0.###} m/s (its parent {first.run:0.###})");

                var a = Founders.Mover();
                var wrong = new DriveGenome { amp = new float[1], bias = new float[1], phase = new float[1], gripStart = new float[1], gripLength = new float[1] };
                var tw = new AbilityTrial(a) { StartFrom = wrong };
                tw.Begin();
                while (!tw.Done) tw.Step();
                Check(((AbilityCard)tw.Complete()).run > 0f, "a movement saved from a different skeleton is ignored (it starts afresh)");
                tw.Dispose();
            }
            catch (System.Exception e) { failed++; sb.AppendLine("  FAIL exception " + e); }
            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            Debug.Log(sb.ToString());
        }
    }
}
