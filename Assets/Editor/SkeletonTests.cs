using System.Collections.Generic;
using System.Text;
using Evolution.Body;
using Evolution.Body.Trials;
using Evolution.BodyEditing;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// The skeleton rule: no part of a body ever comes away from the part it grows from, in the Body Editor or in the trials.
    /// Every recorded frame of every clip is checked against the skeleton; a single trial can be run again on its own.
    /// </summary>
    public static class SkeletonTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[SkeletonTests]\n");
            bool ok = true;
            void Check(bool c, string what) { sb.AppendLine((c ? "  PASS " : "  FAIL ") + what); ok &= c; }

            // 1. A body whose leg was pulled away is put back together; editing never pulls one off.
            var broken = BodyEditSession.FourLegs();
            var leg = broken.sections.FindIndex(s => s.parent >= 0 && s.joint.IsJoint);
            broken.sections[leg].a += new Vector3(0.3f, 0.2f, 0f);
            broken.sections[leg].b += new Vector3(0.3f, 0.2f, 0f);
            float closed = broken.Reattach();
            Check(closed > 0.3f && MaxGap(broken) < 1e-4f, $"a detached leg is put back on its body (gap {closed:0.00} m closed)");
            var session = new BodyEditSession(BodyEditSession.FourLegs(), "test");
            session.MoveEnd(leg, false, new Vector3(2f, 2f, 2f));      // drag a leg's base far away
            session.MoveEnd(session.body.sections[leg].parent, true, new Vector3(0f, 0.4f, 1.2f));   // stretch its parent
            session.SetRadii(0, 0.2f, 0.05f);
            session.Undo();
            Check(MaxGap(session.body) < 1e-4f, $"after dragging, stretching and undoing in the editor, every section still grows from its parent (worst {MaxGap(session.body) * 1000f:0.0} mm)");

            // 2. Every frame of every trial clip keeps every part on its joint.
            RigInstance.WorstGapEver = 0f; RigInstance.GapsEver = 0;
            foreach (var (name, g) in new[] { ("Four legs", BodyEditSession.FourLegs()), ("Glider", BodyEditSession.Glider()), ("Worm", BodyEditSession.Worm()), ("Default creature", BodyConvert.DefaultCreature()) })
            {
                var card = AbilityTrial.RunNow(g, out var trial);
                var t = trial.Template;
                float worst = 0f; string where = ""; int frames = 0;
                foreach (var kv in card.clips)
                {
                    var c = kv.Value;
                    if (c.parts != t.Parts) continue;
                    for (int f = 0; f < c.frames; f++, frames++)
                        for (int p = 1; p < c.parts; p++)
                        {
                            int pp = t.partParent[p];
                            if (pp < 0) continue;
                            var want = c.pos[f * c.parts + pp] + c.rot[f * c.parts + pp] * (t.partPivot[p] - t.partPivot[pp]);
                            float gap = (c.pos[f * c.parts + p] - want).magnitude;
                            if (gap > worst) { worst = gap; where = $"{kv.Key} frame {f} part {p}"; }
                        }
                }
                float allowed = RigInstance.HoldTolerance + RigInstance.HoldSizeShare * t.size + 0.002f;
                Check(worst < allowed, $"{name}: {card.clips.Count} clips, {frames} frames: in the physics no part comes more than {allowed * 1000f:0} mm off its joint (a joint's flex; worst {worst * 1000f:0.0} mm{(where != "" ? " at " + where : "")})");
                // As drawn (through the skeleton): exactly on.
                float drawn = 0f;
                var pos = new Vector3[t.Parts]; var rot = new Quaternion[t.Parts];
                foreach (var c in card.clips.Values)
                {
                    if (c.parts != t.Parts) continue;
                    for (int f = 0; f < c.frames; f++)
                    {
                        t.Pose(c, f, pos, rot);
                        for (int p = 1; p < c.parts; p++) { int pp = t.partParent[p]; if (pp >= 0) drawn = Mathf.Max(drawn, (pos[p] - (pos[pp] + rot[pp] * (t.partPivot[p] - t.partPivot[pp]))).magnitude); }
                    }
                }
                Check(drawn < 1e-4f, $"{name}: as drawn in the editor and the game, every part sits exactly on its joint ({drawn * 1000f:0.000} mm)");
            }
            sb.AppendLine($"  (the physics let a part drift {RigInstance.GapsEver} times, at most {RigInstance.WorstGapEver * 1000f:0.0} mm, and each time it was put straight back)");

            // 3. One trial run again on its own.
            var only = new AbilityTrial(BodyEditSession.FourLegs(), null, new HashSet<string> { "run", "swim" });
            only.Begin();
            var seen = new HashSet<string>();
            int watched = 0;
            while (!only.Done)
            {
                only.Step();
                foreach (var st in only.RunningNow) { seen.Add(st); var lanes = only.LanesOf(st); if (lanes != null && lanes.Count > 0 && lanes[0].parts[0] != null) watched++; }
            }
            var oc = (AbilityCard)only.Complete();
            only.Dispose();
            Check(seen.SetEquals(new[] { "run", "swim" }), $"running one trial again runs just it (and the running it starts from): {string.Join(", ", seen)}");
            Check(oc.clips.ContainsKey("swim") && !oc.clips.ContainsKey("jump"), "it records that trial's clip and no others");
            Check(watched > 100, $"its bodies can be watched while it runs ({watched} steps with bodies to draw)");

            sb.AppendLine(ok ? "  ALL PASSED" : "  SOME FAILED");
            Debug.Log(sb.ToString());
        }

        static float MaxGap(BodyGraph g)
        {
            float worst = 0f;
            for (int i = 1; i < g.sections.Count; i++) worst = Mathf.Max(worst, (g.PointOn(g.sections[i].parent, g.sections[i].attach) - g.sections[i].a).magnitude);
            return worst;
        }
    }
}
