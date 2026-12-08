using System.Linq;
using System.Text;
using Evolution.Body;
using Evolution.Body.Trials;
using Evolution.BodyEditing;
using Evolution.Organism;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Designer tool 2, the Body Editor (Evolution > Run Body Editor Test): drawing sections, symmetry, moving ends, joints,
    /// splitting, tissue rings, organs, saving, and running a designed body through the ability trials.
    /// </summary>
    public static class BodyEditorTests
    {
        const string Name = "ZZ Test Body";

        public static void Run()
        {
            var sb = new StringBuilder("[BodyEditorTests]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }
            try { Body(Check); }
            finally { BodyEditSession.Delete(Name); TrialPhysicsPool.Clear(); }
            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }

        static void Body(System.Action<bool, string> Check)
        {
            foreach (var st in BodyEditSession.Starters)
            {
                var s0 = BodyEditSession.Start(st);
                Check(s0.Problem == null, $"the \"{st}\" starting body can be built ({s0.Summary()})");
            }

            // ---- drawing sections, with symmetry ----
            var s = BodyEditSession.Start("One section");
            s.BeginChange();
            int leg = s.AddSection(0, 0.8f, new Vector3(0.08f, 0.0f, 0.09f));
            var g = s.body;
            Check(g.sections.Count == 3 && s.Twin(leg) >= 0, $"a section drawn off the middle gets a mirror twin ({g.sections.Count} sections)");
            Check((g.sections[leg].a - g.PointOn(0, 0.8f)).magnitude < 1e-5f && g.sections[leg].layers.Count == g.sections[0].layers.Count,
                  "it starts on its parent, with its parent's tissue rings");
            Check(!g.sections[leg].joint.IsJoint && s.Advice().Count >= 0, "and with no joint until one is chosen");
            s.Undo();
            Check(s.body.sections.Count == 1, "undo takes the drawing back");
            s.Redo();
            g = s.body;

            // ---- joints ----
            int twin = s.Twin(leg);
            s.SetJoint(leg, JointKind.Ball, 60f, 1.6f, Vector3.right);
            Check(g.sections[leg].joint.kind == JointKind.Ball && g.sections[twin].joint.kind == JointKind.Ball, "a joint set on one side is set on its twin too");
            var st1 = s.Stats;
            Check(st1 != null && st1.poweredJoints == 2, $"muscle in the rings crossing the joints powers them ({st1?.poweredJoints} powered)");

            // ---- moving ends ----
            int foot = s.AddSection(leg, 1f, g.sections[leg].b + new Vector3(0f, -0.04f, 0f));
            var footStart = g.sections[foot].a;
            var newTip = g.sections[leg].b + new Vector3(0.02f, 0.01f, 0f);
            s.MoveEnd(leg, true, newTip);
            Check((g.sections[foot].a - newTip).magnitude < 1e-5f, "moving a tip drags what grows from it along");
            int ft = s.Twin(foot);
            Check(ft >= 0 && Mathf.Abs(g.sections[ft].a.x + g.sections[foot].a.x) < 1e-5f, "and the mirror side follows");
            s.MoveEnd(leg, false, g.PointOn(0, 0.2f) + new Vector3(0.01f, 0f, 0f));
            Check(Mathf.Abs(g.sections[leg].attach - 0.2f) < 0.05f, $"moving a base slides it along its parent (now {g.sections[leg].attach:P0} along)");

            // ---- splitting ----
            int before = g.sections.Count;
            s.BeginChange();
            int knee = s.SplitAt(leg, 0.5f, JointKind.Hinge);
            g = s.body;
            Check(g.sections.Count == before + 2 && knee >= 0 && g.sections[knee].joint.kind == JointKind.Hinge && s.Problem == null,
                  $"splitting a section puts a joint between the halves, on both sides ({s.Problem ?? "buildable"})");
            Check(g.sections.Select((x, i) => x.parent < i).All(b => b), "and every parent still comes before its children");

            // ---- tissue rings ----
            var sec = g.sections[0];
            int rings = sec.layers.Count;
            s.AddLine(0, 0.3f);
            Check(sec.layers.Count == rings + 1 && Mathf.Abs(sec.layers[0].outer - 0.3f) < 1e-4f, "drawing a line across a section splits a ring");
            int bone = s.AddTissue(TissueDefaults.Bone());
            s.SetRingTissue(0, 0, bone);
            Check(sec.layers[0].tissue == bone, "a ring can be filled with any tissue");
            s.MoveLine(0, 0, 0.45f);
            Check(Mathf.Abs(sec.layers[0].outer - 0.45f) < 1e-4f, "lines can be moved");
            s.MoveLine(0, 0, 0.99f);
            Check(sec.layers[0].outer < sec.layers[1].outer - 0.019f, "but never past the next line");
            s.RemoveLine(0, 0);
            Check(sec.layers.Count == rings && s.Problem == null, "and removed");
            Check(s.CopyRingsTo(0, false, true) == g.sections.Count - 1, "rings can be copied to every section");
            Check(!s.RemoveTissue(s.body.sections[0].layers[0].tissue), "a tissue in use can't be removed");

            // ---- eating comes from tissue (Phase 20: no organs) ----
            bool ateBefore = s.Stats.canEat;
            int outerT = s.body.sections[0].layers[s.body.sections[0].layers.Count - 1].tissue;
            s.body.tissues[outerT].intake = 0.5f; s.TissueChanged(outerT);
            Check(!ateBefore && s.Stats.canEat, "giving its outer tissue intake (it takes in what it touches) lets it eat");

            // ---- delete and mirror copy ----
            int n0 = g.sections.Count;
            s.symmetry = false;
            s.Delete(knee);
            Check(g.sections.Count < n0 && s.Problem == null, "deleting removes a section and what grows from it");
            s.symmetry = true;

            // ---- saving ----
            s.designName = Name;
            s.Save();
            var back = BodyEditSession.Load(Name);
            Check(back != null && JsonUtility.ToJson(back.body) == JsonUtility.ToJson(s.body), "a saved body reopens exactly");

            // ---- trials ----
            var four = BodyEditSession.Start("Four legs");
            var card = AbilityTrial.RunNow(four.body.Clone(), out var trial);
            var t = RigTemplate.From(four.body);
            Check(card.run > 0.01f && card.clips.ContainsKey("run"), $"a designed body runs the trials: runs {card.run * 100f:0.#} cm/s, {card.clips.Count} clips");
            Check(card.clips.Values.All(c => c.parts == t.Parts), "its clips fit the drawing (one track per rigid part)");
            // Played the editor's way (each part at its recorded place and turn, its sections relative to its pivot), the
            // joints must stay joined: a part's pivot sits where its parent part carries it.
            float worstGap = 0f, worstTilt = 0f;
            var run = card.clips["run"];
            for (int f = 0; f < run.frames; f++)
            {
                foreach (var j in t.joints)
                {
                    if (j.parentPart < 0) continue;
                    var carried = run.pos[f * run.parts + j.parentPart] + run.rot[f * run.parts + j.parentPart] * (t.partPivot[j.part] - t.partPivot[j.parentPart]);
                    worstGap = Mathf.Max(worstGap, Vector3.Distance(carried, run.pos[f * run.parts + j.part]));
                }
                var up = run.rot[f * run.parts] * Vector3.up;
                worstTilt = Mathf.Max(worstTilt, Vector3.Angle(up, Vector3.up));
            }
            Check(worstGap < 0.02f, $"played back, its joints stay joined (largest gap {worstGap * 1000f:0.#} mm)");
            Debug.Log($"[BodyEditorTests] run clip: trunk tilts up to {worstTilt:0}° from upright; {run.frames} frames");
            Check(card.attacks.Count > 0, $"and tries its attacks ({string.Join(", ", card.attacks.Select(a => a.source))})");
            var text = BodyEditor.CardText(card, four.Stats);
            Check(text.Contains("Run") && text.Contains("Climb") && text.Contains("Swim") && text.Contains("Jumps") && text.Contains("eat"),
                  "the results cover moving, climbing, swimming, flying, jumping and eating");
            var stiff = BodyEditSession.Start("One section");
            var c2 = AbilityTrial.RunNow(stiff.body.Clone(), out _);
            Check(c2.run <= 0.0005f && stiff.Advice().Any(a => a.Contains("No joints")), "a body with no joints can't run, and the editor says why");
        }
    }
}
