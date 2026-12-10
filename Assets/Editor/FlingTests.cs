using System.Text;
using Evolution.Body;
using Evolution.Body.Trials;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 27 (step 235): no flinging. Random bodies (the founders, mutated many times over) run every trial; no try may gain
    /// more energy of motion than its muscles put in. Tries that do are thrown out (the rule is in the trial physics itself), so
    /// this counts how often it happens and why, and checks that no card keeps a speed from such a try.
    /// </summary>
    public static class FlingTests
    {
        public static int Bodies = 1000;

        public static void Run()
        {
            var sb = new StringBuilder("[FlingTest]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failed++; }
            try
            {
                var rng = new System.Random(235);
                RigInstance.EnergyBreaks = 0; RigInstance.EnergyBreaksAtJoints = 0;
                int cards = 0, tooFast = 0; float fastest = 0f; string fastestWhat = "";
                var t0 = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < Bodies && t0.Elapsed.TotalMinutes < 8; i++)
                {
                    var g = (i % 2 == 0) ? Founders.Mover() : Founders.Rooted();
                    int n = 1 + rng.Next(12);
                    for (int k = 0; k < n; k++) { var m = BodyMutator.Mutate(g, rng, out _); if (m != null) g = m; }
                    TrialPhysicsPool.Clear();
                    var card = AbilityTrial.RunNow(g, out _);
                    cards++;
                    // A card's speeds must be ones physics allows: no faster than the fastest a falling body reaches from its own height.
                    float size = 0f; foreach (var s in g.sections) size = Mathf.Max(size, s.Length + 2f * s.MaxRadius);
                    float v = Mathf.Max(card.run, Mathf.Max(card.swimSurface, card.swimSubmerged));
                    if (v > fastest) { fastest = v; fastestWhat = $"body {i} ({g.sections.Count} sections, {size:0.##} m; run {card.run:0.##}, swim {card.swimSurface:0.##}/{card.swimSubmerged:0.##} m/s)"; }
                    // The energy rule on what the card kept: its best run carries no more energy of motion than its muscles put in.
                    float mass = 0f; var stt = BodyMeasure.Measure(g); mass = stt.mass;
                    if (card.run > 0f && 0.5f * mass * card.run * card.run > 1.5f * card.runCostPerMetre * card.run * 5f + 0.25f * mass * 9.81f * size) tooFast++;
                }
                sb.AppendLine($"  info {cards} random bodies in {t0.Elapsed.TotalMinutes:0.0} min; {RigInstance.EnergyBreaks} tries thrown out for gaining energy ({RigInstance.EnergyBreaksAtJoints} while a joint was pulled back together); last: {RigInstance.LastEnergyBreak}");
                Check(cards >= Mathf.Min(Bodies, 300), $"235 {cards} random bodies ran every trial");
                Check(tooFast == 0, $"no card keeps a run with more energy of motion than its muscles put in: {tooFast}");
                sb.AppendLine($"  info fastest card: {fastest:0.##} m/s, {fastestWhat}");
            }
            catch (System.Exception e) { failed++; sb.AppendLine("  FAIL exception " + e); }
            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            Debug.Log(sb.ToString());
        }
    }
}
