using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Organism;
using Evolution.Sim;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 3 checks: sun and seasons, water cells, soil nutrients taken by rooted bodies and returned by rotting ones,
    /// temperature effects on bodies. Command line: -executeMethod Evolution.EditorTools.EnvironmentTests.Run
    /// </summary>
    public static class EnvironmentTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[EnvironmentTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            var a = TreeSceneSetup.EnsureAssets();
            var s = new SimSettings();
            var sim = EvolutionSim.NewWorld(s, 3);
            var w = sim.world;
            int land = Enumerable.Range(0, w.CellCount).First(i => !w.blocked[i]);

            // 29. Day and night.
            float noon = w.LightNow(land, 180.5f), midnight = w.LightNow(land, 180.0f), morning = w.LightNow(land, 180.3f);
            Check(midnight == 0f && noon > morning && morning > 0f, $"light follows the day: midnight {midnight:0.00}, morning {morning:0.00}, noon {noon:0.00}");
            // 30. Seasons.
            Check(w.SeasonLight(180f) > 1.1f && w.SeasonLight(0f) < 0.9f, $"summer days bring more sunlight than winter days (×{w.SeasonLight(180f):0.00} vs ×{w.SeasonLight(0f):0.00})");
            float yearly = Enumerable.Range(0, 36).Average(k => w.SeasonLight(k * 10f + 5f));
            Check(Mathf.Abs(yearly - 1f) < 0.03f, $"seasons share out the same yearly sunlight (mean ×{yearly:0.00})");
            Check(w.Temperature(land, 180f) - w.Temperature(land, 0f) > 10f, $"summer is warmer than winter ({w.Temperature(land, 0f):0.0} -> {w.Temperature(land, 180f):0.0} C)");
            float minL = Enumerable.Range(0, w.CellCount).Where(i => !w.blocked[i]).Min(i => w.lightFactor[i]);
            float maxL = Enumerable.Range(0, w.CellCount).Where(i => !w.blocked[i]).Max(i => w.lightFactor[i]);
            Check(maxL > 1.05f && minL < 0.95f, $"slopes facing the sun get more light than slopes facing away (×{minL:0.00} .. ×{maxL:0.00})");
            float tMin = w.temperature.Min(), tMax = w.temperature.Max();
            Check(tMax - tMin > 8f, $"the world has cold and warm regions ({tMin:0.0} .. {tMax:0.0} C yearly mean)");

            // 33/34. Water cells.
            int water = w.openWater.Count(x => x);
            Check(water > 0, $"the world has open water ({water} cells: ponds, rivers, sea)");
            Check(sim.creatures.creatures.All(c => sim.creatures.CanLiveAt(c.form, w.CellOf(c.pos))), "no body stands where it can't live (water only if it swims; never on ice)");

            // 36. Rooted bodies take nutrients from the soil, which refills.
            int planted = sim.creatures.creatures.Count;
            for (int d = 0; d < 20 * 360; d++) sim.Advance(1f);
            var rooted = sim.creatures.creatures.Where(c => c.form.rooted).ToList();
            Check(rooted.Count >= 20 && sim.creatures.born > planted, $"the rooted bodies survive and reproduce in the generated world ({rooted.Count} rooted, {sim.creatures.born} born in 20 years)");
            int under = rooted.Count > 0 ? w.CellOf(rooted[0].pos) : land;
            float k0 = w.Available(under, Nutrient.Nitrogen);
            w.StepSoil(3600f);
            Check(Mathf.Abs(w.Available(under, Nutrient.Nitrogen) - k0) > 1e-7f, "pools refill or wash out over time (weathering and rain)");

            // 37. Decomposition.
            Vector2 spot = w.CellCenter(land);
            float before = w.Available(land, Nutrient.Phosphorus);
            sim.DecomposeAt(spot, new[] { 0.5f, 0.5f, 0.5f, 0.5f }, 0.5f);
            Check(w.Available(land, Nutrient.Phosphorus) > before, $"a rotting body returns nutrients to the ground (P {before:0.00000} -> {w.Available(land, Nutrient.Phosphorus):0.00000} kg/m2)");

            // 39. Creatures: big, insulated bodies run warmer than small, thin-skinned ones.
            var normal = OldBodies.Build(OldBodies.Classic());
            var bigC = OldBodies.Classic(); bigC.plan.radius *= 1.6f; bigC.skin.thermalConductivity = 0.08f; bigC.skin.RecalculateDerived(); var big = OldBodies.Build(bigC);
            var smallC = OldBodies.Classic(); smallC.plan.radius *= 0.6f; smallC.skin.thermalConductivity = 1.2f; smallC.skin.RecalculateDerived(); var small = OldBodies.Build(smallC);
            Check(big.Warmth(s) > normal.Warmth(s) && normal.Warmth(s) > small.Warmth(s),
                  $"body heat: big insulated {big.Warmth(s):0.0} C > default {normal.Warmth(s):0.0} C > small thin-skinned {small.Warmth(s):0.0} C above the air");
            Check(big.body.outer.energyUpkeepPerKg > normal.body.outer.energyUpkeepPerKg, "insulating skin costs upkeep");

            // ---- Phase 21 (steps 197-201): temperature, rain and sunlight are the only weather values ----
            {
                // 197: deep water keeps a steady temperature through the year.
                int deep = -1; float deepest = 0f;
                for (int c = 0; c < w.CellCount; c++) if (w.WaterDepth(c) > deepest) { deepest = w.WaterDepth(c); deep = c; }
                if (deep >= 0 && deepest > 5f)
                {
                    float top = Mathf.Abs(w.WaterTemperature(deep, 0f, 180f) - w.WaterTemperature(deep, 0f, 0f));
                    float low = Mathf.Abs(w.WaterTemperature(deep, deepest, 180f) - w.WaterTemperature(deep, deepest, 0f));
                    Check(low < top, $"deep water changes less through the year than the surface ({low:0.0} vs {top:0.0} C at {deepest:0} m)");
                }
                // 198: rain per day.
                var landCells = Enumerable.Range(0, w.CellCount).Where(c => !w.blocked[c] && !w.openWater[c]).ToList();
                int wettest = landCells.OrderByDescending(w.YearlyRain).First(), driest = landCells.OrderBy(w.YearlyRain).First();
                int RainyDays(int c) { int n = 0; for (int d = 0; d < 360; d++) if (w.Raining(c, 3600f + d)) n++; return n; }
                int rw = RainyDays(wettest), rd = RainyDays(driest);
                Check(rw > 0 && rw < 360 && rw >= rd, $"it rains on some days and not others, more often where the year is wetter ({rw} rainy days at {w.YearlyRain(wettest):0} mm/year, {rd} at {w.YearlyRain(driest):0})");
                float total = 0f; for (int d = 0; d < 3600; d++) total += w.RainToday(wettest, d);
                Check(Mathf.Abs(total / 10f / w.YearlyRain(wettest) - 1f) < 0.25f, $"the days add up to the yearly rainfall ({total / 10f:0} mm a year vs {w.YearlyRain(wettest):0})");
                float wMin = 9f, wMax = 0f, wSum = 0f; int days = 0;
                float day0 = Mathf.Floor(sim.Day);
                for (int d = 1; d <= 720; d++) { w.StepRain(day0 + d); float x = w.SoilWetness(wettest); wMin = Mathf.Min(wMin, x); wMax = Mathf.Max(wMax, x); wSum += x; days++; }
                Check(wMax > 1.15f && wMin < 0.85f && Mathf.Abs(wSum / days - 1f) < 0.3f, $"rain fills the soil and it drains between rains, around its usual water (wetness {wMin:0.00} .. {wMax:0.00}, mean {wSum / days:0.00})");
                // 199: rainy days are darker; tall bodies shade the ground under them.
                int rainyDay = Enumerable.Range(0, 360).First(d => w.Raining(wettest, d)), dryDay = Enumerable.Range(0, 360).First(d => !w.Raining(wettest, d));
                Check(w.CloudLight(wettest, rainyDay) < w.CloudLight(wettest, dryDay), "less sunlight gets through on a rainy day");
                var catcher = sim.creatures.creatures.FirstOrDefault(c => !c.dead && c.form.lightCapture > 0f);
                if (catcher != null)
                {
                    int cc = w.CellOf(catcher.pos);
                    Check(sim.creatures.ShadeAt(cc, 0f) < 1f && sim.creatures.ShadeAt(cc, 0f) <= sim.creatures.ShadeAt(cc, 50f),
                           $"a body that catches light shades the ground under it (light reaching the ground {sim.creatures.ShadeAt(cc, 0f):0.00} of open sun)");
                }
                // 200: no weather events.
                bool events = typeof(SimWorld).Assembly.GetTypes().Any(t => t.Name.Contains("Storm") || t.Name.Contains("Drought") || t.Name.Contains("Blizzard"))
                              || typeof(SimSettings).GetFields().Any(f => f.Name.ToLower().Contains("storm") || f.Name.ToLower().Contains("drought"));
                Check(!events, "there are no weather events (no storms, droughts or blizzards): dry and hot spells come from rain and temperature");
                // 2026-12-10: the biomes on offer are the evolving biomes only (the two Paradises first among them).
                var offered = Evolution.World.BiomeLibrary.List();
                Check(offered.SequenceEqual(Evolution.World.EvolvingBiomes.All) && offered.Contains(Evolution.World.BiomeLibrary.StarterFirst), $"only the evolving biomes are offered ({string.Join(", ", offered)})");
            }

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
