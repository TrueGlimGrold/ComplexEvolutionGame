using System.Text;
using Evolution.Body;
using Evolution.Body.Trials;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 26 (steps 228-231): blunt and sharp tolerance. A ball dropped on the body measures where the energy lands; drops (and
    /// stabs) repeat until half the body is no longer joined to its main part. Health in combat is the energy taken until then.
    /// </summary>
    public static class ToleranceTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[ToleranceTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }
            try
            {
                TrialPhysicsPool.Clear();
                var mg = Founders.Mover();
                var mover = AbilityTrial.RunNow(mg, out _);
                var tm = mover.tolerance;
                Check(tm != null && tm.dropShares.Count > 0, $"228 the ball lands on the mover: {tm?.dropShares.Count} drops measured");
                Check(tm != null && tm.bluntHits > 0 && tm.sharpHits > 0, $"the mover: {tm?.Describe()}");
                var defG = BodyConvert.FromCreature(CreatureForm.CreateDefault());
                var dc = AbilityTrial.RunNow(defG, out _);
                var old = DamageProfile.Compute(CreatureForm.CreateDefault().body);
                sb.AppendLine($"  info fit: the old default body's profile killed with {old.killDamage[0]:0.#} blunt / {old.killDamage[1]:0.#} sharp; measured {dc.tolerance?.bluntHealth:0.#} / {dc.tolerance?.sharpHealth:0.#} ({dc.tolerance?.Describe()}); CrushScale {Tolerance.CrushScale}, CutScale {Tolerance.CutScale}");
                var rooted = AbilityTrial.RunNow(Founders.Rooted(), out _);
                var oldR = DamageProfile.Compute(CreatureForm.FromGraph(Founders.Rooted()).body);
                sb.AppendLine($"  info the rooted founder: old {oldR.killDamage[0]:0.#} / {oldR.killDamage[1]:0.#}; measured {rooted.tolerance?.Describe()}");
                var oldM = DamageProfile.Compute(CreatureForm.FromGraph(mg).body);
                sb.AppendLine($"  info the mover: old {oldM.killDamage[0]:0.#} / {oldM.killDamage[1]:0.#}; measured {tm?.bluntHealth:0.#} / {tm?.sharpHealth:0.#}");

                // 229a: dead when half the body by mass is no longer joined.
                int n = mg.sections.Count;
                var mass = new float[n]; for (int i = 0; i < n; i++) mass[i] = 1f;
                var none = new bool[n];
                var b1 = new bool[n]; b1[1] = true;
                Check(Tolerance.JoinedShare(mg, none, none, mass) == 1f && Tolerance.JoinedShare(mg, b1, none, mass) <= 0.5f, "229a a crushed front section leaves half the mover joined: dead");
                Check(tm != null && (tm.woundedCrushed.Count + tm.woundedCut.Count) <= n, $"229b the wounded body: crushed {string.Join(",", tm?.woundedCrushed)}; cut {string.Join(",", tm?.woundedCut)}");
                Check(mover.crushMass > 0f, $"231 crush mass measured: {mover.crushMass:0.#} kg");

                // 230: the form takes its health from the card.
                var f = CreatureForm.FromGraph(mg);
                f.ability = mover;
                Check(f.damage.measuredHealth != null && Mathf.Approximately(f.damage.killDamage[0], tm.bluntHealth), $"230 the form's health is the measured one: {f.damage.killDamage[0]:0.#} blunt, {f.damage.killDamage[1]:0.#} sharp");
            }
            catch (System.Exception e) { failed++; sb.AppendLine("  FAIL exception " + e); }
            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            Debug.Log(sb.ToString());
        }
    }
}
