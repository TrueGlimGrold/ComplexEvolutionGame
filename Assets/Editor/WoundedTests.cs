using System;
using System.Linq;
using System.Text;
using Evolution.Body;
using Evolution.Body.Trials;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 34 checks (steps 229b-229d, 232): the wounded body, its trials and card, and a badly hurt body going by that card.
    /// </summary>
    public static class WoundedTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[WoundedTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); if (!ok) failed++; }
            void Note(string what) => sb.AppendLine("       " + what);
            try
            {
                var g = BodyConvert.DefaultCreature();
                var card = AbilityTrial.RunNow(g, out _);
                var tol = card.tolerance;
                Check(tol != null && tol.woundedDents != null && tol.woundedCuts != null && tol.woundedDents.Length == g.sections.Count,
                      $"229b the tolerance trial keeps how far each section is dented and cut into halfway to dead (most: dent {tol?.woundedDents?.Max():0.00}, cut {tol?.woundedCuts?.Max():0.00})");
                Note($"the moving founder halfway to dead: crushed {string.Join(",", tol.woundedCrushed)}; cut off {string.Join(",", tol.woundedCut)}");

                // A body halfway to dead with one joint crushed and one limb cut off (made by hand: the founders break all at once).
                int joint = -1, limb = -1;
                for (int i = 1; i < g.sections.Count; i++) if (g.sections[i].joint.IsJoint) { if (joint < 0) joint = i; else if (limb < 0 && g.Children(i).Any()) limb = i; }
                if (limb < 0) limb = g.sections.Count - 1;
                var r = new ToleranceResult { woundedDents = new float[g.sections.Count], woundedCuts = new float[g.sections.Count] };
                r.woundedCrushed.Add(joint); r.woundedCut.Add(limb); r.woundedCuts[limb] = 1f; r.woundedDents[joint] = 1f;
                var w = Tolerance.Wounded(g, r, out var from);
                int lost = g.Subtree(limb).Count - 1;
                Check(w != null && w.sections.Count == g.sections.Count - lost && w.Problem(false) == null,
                      $"229b the wounded body loses what is beyond the cut ({lost} sections) and is still a body ({w?.Problem(false) ?? "no problem"})");
                int wj = Array.IndexOf(from, joint);
                Check(wj >= 0 && w.sections[wj].joint.limp, "229b its crushed joint hangs limp");
                var rig = RigTemplate.From(w);
                var j = Array.Find(rig.joints, x => x.section == wj);
                Check(j != null && j.torque == 0f, $"229b a limp joint drives nothing in the trials (torque {j?.torque:0.##} N·m)");
                Check(rig.Key() != RigTemplate.From(g).Key(), "a wounded body is a different body to the trials (its own card)");
                Check(Tolerance.Wounded(g, new ToleranceResult()) == null, "a body with nothing crushed or cut off at half the hits has no wounded body of its own");

                var wc = AbilityTrial.RunNow(w, out _);
                Note("229c wounded card: " + wc.Summary());
                Check(wc.clips.Count > 0, $"229c every trial runs on the wounded body: {wc.clips.Count} clips");

                var f = CreatureForm.FromGraph(g);
                f.ability = card;
                card.wounded = wc;
                Check(f.CardFor(true) == wc && f.CardFor(false) == card, "229c a body 50% or more of the way to dead goes by its wounded card");
                Check(Mathf.Approximately(f.SpeedPerDay(100f, true), Mathf.Max(wc.walk > 0f ? wc.walk : wc.run, 0f) * CreatureForm.ExactSpeedScale * 100f),
                      $"229c its wounded speed: {f.SpeedPerDay(100f, true):0.0} m/day against {f.SpeedPerDay(100f, false):0.0} whole");
                Check(f.AttacksFor(true) != null && f.AttacksFor(true) == f.AttacksFor(true), "229c and its wounded attacks (worked out once)");
                var scaled = card.ScaledTo(2f);
                Check(scaled.wounded != null && scaled.wounded != wc, "a card scaled to another size scales its wounded card too");

                var shares = Tolerance.WoundShares(r, w.sections.Count, from);
                Check(shares[wj] > 0.99f, "229d the dents and cuts are kept for drawing (by the wounded body's sections)");
                var meshes = BodyEditing.BodyEditorView.PartMeshes(w, rig, out _, shares);
                Check(meshes.Length == rig.Parts, $"229d the wounded body is drawn ({meshes.Length} parts)");
                foreach (var m in meshes) UnityEngine.Object.DestroyImmediate(m);
            }
            catch (Exception e) { Check(false, "threw " + e); }
            sb.AppendLine(failed == 0 ? "[WoundedTest] ALL PASSED" : $"[WoundedTest] {failed} FAILED");
            Debug.Log(sb.ToString());
        }
    }
}
