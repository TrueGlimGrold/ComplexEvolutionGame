using System.Text;
using Evolution.Body;
using Evolution.Body.Trials;
using Evolution.Creatures;
using Evolution.World;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 26 (steps 227a-227b): the grip trial (anchor in the ground, hold on another body) and wind (one number per biome; a
    /// still body the wind pushes harder than its anchor can't settle; a moving one is slowed).
    /// </summary>
    public static class GripWindTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[GripWindTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }
            try
            {
                TrialPhysicsPool.Clear();
                var rootedG = Founders.Rooted();
                var rc = AbilityTrial.RunNow(rootedG, out _);
                var rf = CreatureForm.FromGraph(rootedG);
                float weight = rf.body.mass * 9.81f;
                Check(rc.anchor > weight, $"227a the rooted founder is anchored by more than its weight: {rc.anchor:0} N (weight {weight:0} N)");
                var mc = AbilityTrial.RunNow(Founders.Mover(), out _);
                Check(mc.hold >= 0f && mc.anchor > 0f, $"the mover holds with {mc.hold:0.#} N and comes up at {mc.anchor:0.#} N (its weight)");

                // 227b: wind
                Check(EvolvingBiomes.BaseWind(EvolvingBiomes.Cold) > EvolvingBiomes.BaseWind(EvolvingBiomes.Heat) && EvolvingBiomes.BaseWind(EvolvingBiomes.ParadiseDry) == 0f,
                      $"227b wind per biome: Cold {EvolvingBiomes.BaseWind(EvolvingBiomes.Cold)} m/s, Heat {EvolvingBiomes.BaseWind(EvolvingBiomes.Heat)}, Paradise {EvolvingBiomes.BaseWind(EvolvingBiomes.ParadiseDry)}");
                var lv = new BiomeLevel { biome = EvolvingBiomes.Cold };
                var c0 = new EvolvingBiomes.Climate(); EvolvingBiomes.SettingsAt(lv, c0);
                var rng = new System.Random(3);
                int tries = 0; while (tries < 50 && c0.wind <= EvolvingBiomes.BaseWind(EvolvingBiomes.Cold)) { EvolvingBiomes.Harden(lv, rng); c0 = new EvolvingBiomes.Climate(); EvolvingBiomes.SettingsAt(lv, c0); tries++; }
                Check(c0.wind > EvolvingBiomes.BaseWind(EvolvingBiomes.Cold), $"a hardening Cold biome gets windier: {c0.wind} m/s at level {lv.level} ({EvolvingBiomes.Describe(lv)})");
                float f5 = rf.WindForce(5f), f10 = rf.WindForce(10f);
                Check(f5 > 0f && Mathf.Abs(f10 / f5 - 4f) < 0.01f, $"wind force grows with the square of its speed: {f5:0.##} N at 5 m/s, {f10:0.##} N at 10");
                rf.ability = rc;
                float knock = Mathf.Sqrt(rc.anchor / Mathf.Max(1e-6f, rf.WindForce(1f)));
                Check(rf.WindForce(knock * 0.9f) <= rc.anchor && rf.WindForce(knock * 1.1f) > rc.anchor, $"the rooted founder is knocked over by wind above {knock:0.#} m/s");
            }
            catch (System.Exception e) { failed++; sb.AppendLine("  FAIL exception " + e); }
            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            Debug.Log(sb.ToString());
        }
    }
}
