using System.Text;
using Evolution.Body;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>Step 250: near-identical bodies, and the same shape at another size, share one measured ability card.</summary>
    public static class CacheTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[CacheTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }
            try
            {
                var g = Founders.Mover();
                ulong k = CreaturePopulation.ShapeKey(g);
                var big = g.Clone(); big.ScaleAll(2f);
                Check(k != 0UL && CreaturePopulation.ShapeKey(big) == k, "the same shape twice as big has the same shape key");
                var near = g.Clone(); near.sections[0].r0 *= 1.004f;
                Check(CreaturePopulation.ShapeKey(near) == k, "a section 0.4% thicker counts as the same body");
                var far = g.Clone(); far.sections[0].r0 *= 1.6f;
                Check(CreaturePopulation.ShapeKey(far) != k, "a section 60% thicker is a different body");
                var t = g.Clone(); int ti = t.sections[0].layers[0].tissue; t.tissues[ti].hardness = t.tissues[ti].hardness * 3f + 5f; t.tissues[ti].RecalculateDerived();
                Check(CreaturePopulation.ShapeKey(t) != k, "a much harder tissue is a different body");
                var card = new Evolution.Body.Trials.AbilityCard { reachHeight = 1f, crushMass = 10f, runCostPerMetre = 2f };
                var scaled = card.ScaledTo(8f);
                Check(Mathf.Abs(scaled.reachHeight - 2f) < 1e-3f && Mathf.Abs(scaled.crushMass - 80f) < 1e-2f && Mathf.Abs(scaled.runCostPerMetre - 16f) < 1e-2f,
                      $"a card scaled to 8 times the mass: reach x2 ({scaled.reachHeight:0.##}), crush x8 ({scaled.crushMass:0.#}), cost a metre x8 ({scaled.runCostPerMetre:0.#})");
            }
            catch (System.Exception e) { failed++; sb.AppendLine("  FAIL exception " + e); }
            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            Debug.Log(sb.ToString());
        }
    }
}
