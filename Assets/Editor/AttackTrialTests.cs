using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Evolution.Body;
using Evolution.Body.Trials;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 26 (steps 225-226): attacks are measured on a hanging ball. Each hit's impulse and speed give its energy; the radius
    /// of the surface that struck decides sharp or blunt. The best hit per striking part is its attack, with its clip's numbers.
    /// </summary>
    public static class AttackTrialTests
    {
        static string D(List<AttackAbility> l)
        {
            var inv = CultureInfo.InvariantCulture; var sb = new StringBuilder();
            foreach (var a in l) sb.Append(string.Format(inv, "[{0}: {1:0.###} {2} (blunt {3:0.###}, sharp {4:0.###}), every {5:0.##} s, first hit at {6:0.##} s, reach {7:0.##} m, {8:0.##} m/s] ", a.source, a.damage, a.type, a.blunt, a.sharp, a.cooldown, a.duration, a.reach, a.speed));
            return sb.ToString();
        }

        public static void Run()
        {
            var sb = new StringBuilder("[AttackTrialTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }
            try
            {
                TrialPhysicsPool.Clear();
                var mover = AbilityTrial.RunNow(Founders.Mover(), out _);
                Check(mover.Best != null && mover.attacks.Exists(a => a.source.StartsWith("attack (section")), $"the moving founder hits the ball: {D(mover.attacks)}");
                var def = AbilityTrial.RunNow(BodyConvert.FromCreature(OldBodies.Classic()), out _);
                Check(def.Best != null, $"the old default body: {D(def.attacks)}");
                var mf = CreatureForm.FromGraph(Founders.Mover());
                float oldBite = mf.body.biteRate;
                mf.ability = mover;
                Check(mover.bitesPerSecond > 0f && Mathf.Approximately(mf.body.biteRate, oldBite), $"227 the bite trial gives only how often it takes a mouthful ({mover.bitesPerSecond:0.##} a second); what it takes in stays its intake surface's ({mf.body.biteRate:0.###} kg a day)");
                var df = OldBodies.Default();
                var rf = Founders.RootedForm();
                sb.AppendLine($"  info intake, one rate per m² for roots and mouths ({Soil.IntakePerArea:0.###} kg a day): the moving founder's mouth {mf.body.biteRate:0.###} kg a day ({mf.body.mass:0.##} kg body), the old default body's {df.body.biteRate:0.###} ({df.body.mass:0.##} kg); the rooted founder's roots {rf.soilUptake * Soil.IntakePerArea:0.###} ({rf.body.mass:0.##} kg)");
                bool clip = mover.clips.ContainsKey("attack");
                Check(clip && mover.Best.cooldown > 0f, $"226 the best hit is kept as an attack clip with its numbers (clip {(clip ? "kept" : "missing")})");

                // A pointed part: the mover with a cone on its front.
                var horned = Founders.Mover();
                int front = 1; var fs = horned.sections[front];
                var cone = fs.Clone(); cone.parent = front; cone.attach = 1f; cone.shape = SectionShape.Cone; cone.joint = new SectionJoint();
                cone.a = fs.b; cone.b = fs.b + (fs.b - fs.a).normalized * fs.Length * 0.6f; cone.r0 = fs.r1 * 0.8f; cone.r1 = 0f;
                horned.sections.Add(cone);
                var hc = AbilityTrial.RunNow(horned, out _);
                var pointed = hc.attacks.Find(a => a.section == horned.sections.Count - 1);
                Check(pointed == null || pointed.sharp > 0f, $"a cone can hit with its point: {D(hc.attacks)}");
                bool anySharp = hc.attacks.Exists(a => a.type == DamageType.Piercing) || hc.attacks.Exists(a => a.sharp > 0.5f * a.blunt);
                Check(anySharp, "a thin point scores sharp where a broad face scores blunt");
            }
            catch (System.Exception e) { failed++; sb.AppendLine("  FAIL exception " + e); }
            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            Debug.Log(sb.ToString());
        }
    }
}
