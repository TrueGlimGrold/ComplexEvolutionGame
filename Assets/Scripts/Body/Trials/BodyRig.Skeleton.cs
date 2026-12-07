using UnityEngine;

namespace Evolution.Body.Trials
{
    public partial class RigTemplate
    {
        /// <summary>
        /// A clip's frame, rebuilt through the skeleton: the root part where the clip has it, and every other part hung from
        /// its parent at its joint, turned as the clip has it. However a clip was recorded, no part is ever drawn apart.
        /// </summary>
        public void Pose(AbilityClip c, int frame, Vector3[] pos, Quaternion[] rot)
        {
            int n = c.parts, f = Mathf.Clamp(frame, 0, c.frames - 1);
            for (int p = 0; p < n; p++)
            {
                rot[p] = c.rot[f * n + p];
                int pp = partParent != null && p < partParent.Length ? partParent[p] : -1;
                pos[p] = pp < 0 || pp >= p ? c.pos[f * n + p] : pos[pp] + rot[pp] * (partPivot[p] - partPivot[pp]);
            }
        }
    }

    public partial class RigInstance
    {
        /// <summary>Most a part had come away from its joint before being put back (m), and how many times one was.</summary>
        public float worstGap;
        public int gapsClosed;
        /// <summary>Over every body since the last reset (tests).</summary>
        public static float WorstGapEver; public static int GapsEver;
        /// <summary>Tuning: drift allowed before a part is put back (m, plus a share of the body size), and whether its velocity is matched too.</summary>
        public static float HoldTolerance = 0.002f, HoldSizeShare = 0.02f; public static bool HoldVelocity = true, HoldOn = true;   // below this a joint is only flexing (the solver's slack): correcting it would stiffen crawling (SkeletonExperiment)

        /// <summary>
        /// The skeleton rule in the physics: a joint only bends. If the physics engine let a part drift from the point it
        /// hangs from (it can, under big forces), the part and everything hanging from it are put back on the joint, moving
        /// with it. Parents come before children, so a whole limb is fixed in one pass.
        /// </summary>
        void HoldTogether(float dt)
        {
            if (t.partParent == null || !HoldOn) return;
            for (int p = 1; p < parts.Length; p++)
            {
                int pp = t.partParent[p];
                if (pp < 0) continue;
                var rc = parts[p];
                var rp = parts[pp];
                if (rc.isKinematic) continue;
                Vector3 want = rp.position + rp.rotation * (t.partPivot[p] - t.partPivot[pp]);
                Vector3 d = want - rc.position;
                float gap = d.magnitude;
                if (gap < HoldTolerance + HoldSizeShare * t.size) continue;
                worstGap = Mathf.Max(worstGap, gap);
                gapsClosed++;
                WorstGapEver = Mathf.Max(WorstGapEver, gap); GapsEver++;
                // The joint moves with the parent: give it the parent's velocity at that point.
                Vector3 dv = rp.GetPointVelocity(want) - rc.GetPointVelocity(rc.position);
                for (int q = p; q < parts.Length; q++)
                {
                    if (q != p && !HangsFrom(q, p)) continue;
                    var rq = parts[q];
                    if (rq.isKinematic) continue;
                    rq.position += d;
                    if (HoldVelocity) rq.linearVelocity += dv;
                }
            }
        }

        bool HangsFrom(int q, int ancestor)
        {
            for (int a = t.partParent[q]; a >= 0; a = t.partParent[a]) if (a == ancestor) return true;
            return false;
        }
    }
}
