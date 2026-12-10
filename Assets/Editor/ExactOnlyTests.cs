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
                var def = CreatureForm.CreateDefault();
                float had = def.damage.EffectiveHp();
                var asExact = CreatureForm.FromGraph(BodyConvert.FromCreature(def));
                float now = asExact.damage.EffectiveHp();
                Check(Mathf.Abs(now - had) < 0.02f * had, $"fitted: the default body as an exact body stands {now:0.0} of blows ({asExact.damage.totalHp:0.0} health behind its outer layer), what its old many-part profile stood ({had:0.0})");

                var big = Founders.Mover();
                big.ScaleAll(1.5f);
                var bigF = CreatureForm.FromGraph(big);
                Check(bigF.damage.totalHp > p.totalHp * 1.05f, $"a larger body has more: {bigF.damage.totalHp:0.0} (mass {bigF.body.mass:0.0} kg against {mover.body.mass:0.0})");
                {
                    var oldM = DamageProfile.Compute(mover.body); var oldS = DamageProfile.Compute(still.body); var newM = mover.damage; var newS = still.damage;
                    float T(CreatureForm a, DamageProfile d) { var keep = a == mover ? newM : newS; var tgt = CreatureForm.FromGraph(a == mover ? Founders.Mover() : Founders.Rooted()); tgt.damage = d; return CombatOdds.TimeToKill(mover, tgt); }
                    sb.AppendLine($"  info time for the mover to kill: a mover {T(mover, oldM):0.0} s before, {T(mover, newM):0.0} s now (totalHp {oldM.totalHp:0.0} -> {newM.totalHp:0.0}); a still body {T(still, oldS):0.0} s before, {T(still, newS):0.0} s now (totalHp {oldS.totalHp:0.0} -> {newS.totalHp:0.0}); mover attack {mover.attacks?.Best?.damagePerHit ?? AttackProfile.Estimate(mover.body).Best?.damagePerHit:0.0} J");
                }
                float stillOld = DamageProfile.Compute(still.body).EffectiveHp(), stillNow = still.damage.EffectiveHp();
                Check(Mathf.Abs(stillNow - stillOld) < 0.1f * stillOld, $"a body in the ground is fitted to the rooted founder: it stands {stillNow:0} of blows (its old profile {stillOld:0})");
                sb.AppendLine($"  info the old many-part profile gave in effect: mover {DamageProfile.Compute(mover.body).EffectiveHp():0.0} (now {p.totalHp:0.0}), still body {DamageProfile.Compute(still.body).EffectiveHp():0.0} (now {still.damage.totalHp:0.0}), larger mover {DamageProfile.Compute(bigF.body).EffectiveHp():0.0} (now {bigF.damage.totalHp:0.0})");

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

                // ---- 216: size from the graph ----
                foreach (var f in new[] { mover, still, bigF })
                {
                    var plan = f.plan;
                    if (Mathf.Abs(f.Length - plan.length) > 1e-4f || Mathf.Abs(f.Radius - plan.radius) > 1e-4f)
                        Check(false, $"{f.name}: length {f.Length} / radius {f.Radius} measured, the copy says {plan.length} / {plan.radius}");
                }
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
