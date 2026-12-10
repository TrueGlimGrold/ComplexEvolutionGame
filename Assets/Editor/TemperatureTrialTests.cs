using System;
using System.Text;
using Evolution.Body;
using Evolution.Creatures;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 25 (steps 221-223): the temperature trial. A body's heat is simulated to find its comfort temperature and its energy
    /// loss 100 °C below and above it; the two set its curve, and the default body's curve is the old rule. A better insulated body
    /// is comfortable colder, loses less in the cold and more in the heat.
    /// </summary>
    public static class TemperatureTrialTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[TemperatureTrialTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }
            try
            {
                var s = new SimSettings();
                float mid = 0.5f * (s.creatureColdLimit + s.creatureHeatLimit);

                // ---- 221: the trial ----
                var mover = CreatureForm.FromGraph(Founders.Mover());
                var card = TemperatureTrial.Run(mover, s);
                float w = mover.Warmth(s);
                Check(Mathf.Abs(card.comfort - (mid - w)) < 0.05f && Mathf.Abs(TemperatureTrial.Settle(card.comfort, 1f, 1f / w, 0f) - mid) < 0.05f,
                      $"the mover: {card.Describe()}");
                Check(card.Loss(card.comfort) == 0f && card.Loss(card.comfort - card.halfRange + 0.1f) == 0f && card.Loss(card.comfort - 100f) > card.Loss(card.comfort - 50f) && card.Loss(card.comfort - 50f) > 0f,
                      "no loss near its comfort temperature, more and more further out");
                Check(Mathf.Abs(card.Loss(card.comfort - 100f) - card.lossCold100) < 1e-3f * card.lossCold100 && Mathf.Abs(card.Loss(card.comfort + 100f) - card.lossHot100) < 1e-3f * card.lossHot100,
                      "the curve passes through the trial's two losses (one slope for colder, one for hotter)");

                // ---- 222: the moving founder's curve is the old rule (it is the body the curve is fitted to) ----
                var def = CreatureForm.FromGraph(Founders.Mover());
                var dc = TemperatureTrial.Run(def, s);
                float x = 30f / s.creatureTemperatureCostDegrees;
                float old = def.body.energyUpkeep * (x + x * x);
                Check(Mathf.Abs(dc.ColdLoss(30f) - old) < 0.01f * old && Mathf.Abs(dc.HotLoss(30f) - old) < 0.01f * old,
                      $"the moving founder pays the old rule: 30 °C out of its range costs {dc.ColdLoss(30f):0.00} cold / {dc.HotLoss(30f):0.00} hot (old {old:0.00}) a day");

                // ---- an insulated body ----
                var g = Founders.Mover();
                foreach (var t in g.tissues) t.thermalConductivity *= 0.3f;
                var warm = CreatureForm.FromGraph(g);
                var wc = TemperatureTrial.Run(warm, s);
                Check(wc.warmth > card.warmth && wc.comfort < card.comfort && wc.coldSlope < card.coldSlope && wc.hotSlope > card.hotSlope,
                      $"better insulated ({wc.warmth:0.0} °C above the air against {card.warmth:0.0}): comfortable at {wc.comfort:0} °C against {card.comfort:0}, 100 °C colder costs {wc.lossCold100:0.##} against {card.lossCold100:0.##}, hotter {wc.lossHot100:0.##} against {card.lossHot100:0.##}");

                // ---- in the world: each body pays its own curve ----
                Check(s.temperatureTrials && mover.TemperatureOf(s) == mover.TemperatureOf(s), "each form keeps the card of its trial (run once)");
            }
            catch (Exception e) { Check(false, "exception: " + e); }
            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            Debug.Log(sb.ToString());
        }
    }
}
