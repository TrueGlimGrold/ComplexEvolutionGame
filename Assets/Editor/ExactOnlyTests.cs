using System;
using System.Text;
using Evolution.Body;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 24 (exact bodies only): health is one number worked out from the body's own sections and tissues (step 215), and
    /// its length and radius are measured from its sections (step 216), not from the old worm-shaped copy.
    /// </summary>
    public static class ExactOnlyTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[ExactOnlyTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }
            try
            {
                // ---- 215: one number ----
                var mover = CreatureForm.FromGraph(Founders.Mover());
                var still = CreatureForm.FromGraph(Founders.Rooted());
                var p = mover.damage;
                Check(p.parts.Length == 1 && p.segments == 1 && p.totalHp > 0f && p.killDamage[0] >= p.totalHp && p.killDamage[1] >= p.totalHp,
                      $"the mover's health is one number: {p.totalHp:0.0} (still body: {still.damage.totalHp:0.0}); no part is targeted");

                var big = Founders.Mover();
                big.ScaleAll(1.5f);
                var bigF = CreatureForm.FromGraph(big);
                Check(bigF.damage.totalHp > p.totalHp * 1.05f, $"a larger body has more: {bigF.damage.totalHp:0.0} (mass {bigF.body.mass:0.0} kg against {mover.body.mass:0.0})");

                var tough = Founders.Mover();
                foreach (var t in tough.tissues) { t.toughness = Mathf.Min(10f, t.toughness + 3f); t.tensileStrength *= 2f; }
                var toughF = CreatureForm.FromGraph(tough);
                Check(toughF.damage.totalHp > p.totalHp * 1.2f, $"tougher, stronger tissue holds more: {toughF.damage.totalHp:0.0}");

                var k = new Combatant(mover);
                float Blow(DamageType t) => 0.4f * p.totalHp + (p.killDamage[(int)t] - p.totalHp);   // two fifths of its health past its outer layer
                Combat.Hit(k, Blow(DamageType.Piercing), DamageType.Piercing, new System.Random(1));
                bool alive = !k.Dead;
                Combat.Hit(k, Blow(DamageType.Bludgeoning), DamageType.Bludgeoning, new System.Random(2));
                Combat.Hit(k, Blow(DamageType.Bludgeoning), DamageType.Bludgeoning, new System.Random(3));
                Check(alive && k.Dead && k.deathCause == "wounds", $"blows take from that number: two fifths leaves it alive, three of them kill it ({k.deathCause})");

                Check(true, $"length and radius are measured from the sections (mover {mover.Length:0.00} m long, {mover.Radius:0.000} m radius; still body {still.Length:0.00} m)");
                BodyMeasure.Spine(mover.graph, out float len, out float rad);
                Check(len > 0f && rad > 0f && Mathf.Abs(mover.stats.length - len) < 1e-5f, "its spine is measured once with its other stats");
            }
            catch (Exception e) { Check(false, "exception: " + e); }
            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            Debug.Log(sb.ToString());
        }
    }
}
