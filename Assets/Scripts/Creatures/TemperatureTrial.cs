using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// Phase 25 (step 221): what a body's temperature trial found. Outside temperatures are in °C; losses are energy a day at full
    /// size, beyond its upkeep. A body pays <see cref="Loss"/> at the temperature around it: nothing near its comfort temperature,
    /// more and more the further out (step 222).
    /// </summary>
    public class TemperatureCard
    {
        /// <summary>The outside temperature at which it keeps a proper internal temperature at no extra cost (the middle of that range).</summary>
        public float comfort;
        /// <summary>Half the width of the range of outside temperatures it stands at no cost (its proper internal range).</summary>
        public float halfRange;
        /// <summary>How many degrees its own heat keeps it above the air.</summary>
        public float warmth;
        /// <summary>Energy a day it loses 100 °C below and 100 °C above its comfort temperature.</summary>
        public float lossCold100, lossHot100;
        /// <summary>The curve's two slopes: energy a day per unit of the shared shape (one for colder, one for hotter).</summary>
        public float coldSlope, hotSlope;
        /// <summary>Degrees of the shared shape (x + x², x = degrees beyond the range / this).</summary>
        public float shapeDegrees;

        static float Shape(float degreesOut, float k) { float x = Mathf.Max(0f, degreesOut) / Mathf.Max(0.1f, k); return x + x * x; }

        /// <summary>Energy a day lost at this body temperature beyond its range (below: positive coldOut, above: positive hotOut).</summary>
        public float ColdLoss(float degreesBelow) => coldSlope * Shape(degreesBelow, shapeDegrees);
        public float HotLoss(float degreesAbove) => hotSlope * Shape(degreesAbove, shapeDegrees);

        /// <summary>Energy a day it loses at this outside temperature (at full size, steady air).</summary>
        public float Loss(float outside)
        {
            float d = outside - comfort;
            return d < 0f ? ColdLoss(-d - halfRange) : HotLoss(d - halfRange);
        }

        public string Describe() =>
            $"comfortable at {comfort:0} °C (no cost from {comfort - halfRange:0} to {comfort + halfRange:0} °C; it runs {warmth:0.0} °C above the air); " +
            $"100 °C colder costs {lossCold100:0.##} energy a day, 100 °C hotter {lossHot100:0.##}";
    }

    /// <summary>
    /// Phase 25 (step 221): the temperature trial. The body's heat is simulated: its tissues make heat from their upkeep, and it
    /// loses heat through its surface and insulating layers (the conductance measured from its section graph). Held in still air
    /// at an outside temperature, its body temperature settles where the heat it makes equals the heat it loses. If that is below
    /// its proper internal range it must burn extra energy to stay warm (the heat to close the gap); above, extra energy to shed
    /// the heat (harder the better it is insulated). Three outside temperatures are tried: its comfort temperature, 100 °C below
    /// and 100 °C above, and the two losses set the slopes of its curve (one for colder, one for hotter), fitted so that the
    /// default body pays what every body paid before the trial (2026-12-07 rule: x + x², x = degrees out / 12).
    /// </summary>
    public static class TemperatureTrial
    {
        /// <summary>Steps of the heat simulation (each a twentieth of the time the body takes to settle).</summary>
        const int Steps = 400;

        /// <summary>Body temperature the body settles at in still air at <paramref name="outside"/>, by simulating its heat.</summary>
        public static float Settle(float outside, float heatPerDay, float conductance, float start)
        {
            // dT/dt = (heat made - conductance × (T - outside)) / heat capacity; time in units of the body's own settling time.
            float t = start, dt = 1f / 20f;
            for (int i = 0; i < Steps; i++) t += dt * (heatPerDay / Mathf.Max(1e-6f, conductance) - (t - outside));
            return t;
        }

        /// <summary>
        /// The warmth (degrees above the air) of the body that pays exactly the old rule: the moving founder (fitted to it, as its
        /// health is; the old default creature ran 12 degrees above the air, the founder runs 4, so fitting to the old creature
        /// charged the founders three times the old cost in the cold and they died out on half the 150-year checks).
        /// </summary>
        public static float ReferenceWarmth(Sim.SimSettings s)
        {
            if (_refWarmth < 0f) { _refWarmth = s.creatureWarmth; _refWarmth = Mathf.Max(0.01f, CreatureForm.FromGraph(Body.Founders.Mover()).Warmth(s)); }
            return _refWarmth;
        }
        static float _refWarmth = -1f;
        public static bool FitToFounder = true;

        public static TemperatureCard Run(CreatureForm f, Sim.SimSettings s)
        {
            float upkeep = Mathf.Max(1e-6f, f.body.energyUpkeep);
            float warmth = Mathf.Max(0.01f, f.Warmth(s));
            float refW = FitToFounder ? ReferenceWarmth(s) : s.creatureWarmth;
            // In the engine's units: it makes 'upkeep' energy of heat a day and that keeps it 'warmth' degrees above the air.
            float conductance = upkeep / warmth;   // energy a day per degree
            float lo = s.creatureColdLimit, hi = s.creatureHeatLimit, mid = 0.5f * (lo + hi);
            var card = new TemperatureCard { warmth = warmth, halfRange = 0.5f * (hi - lo), shapeDegrees = Mathf.Max(0.1f, s.creatureTemperatureCostDegrees) };
            // Comfort: the outside temperature at which it settles in the middle of its proper range.
            float comfort = mid - warmth;
            float check = Settle(comfort, upkeep, conductance, mid);
            card.comfort = comfort + (mid - check);   // (the simulation agrees to within rounding)
            float gap = 100f - card.halfRange;
            // 100 °C below: it settles 100 °C under the middle of its range; the heat to close the gap to the range is its extra cost.
            float cold = Settle(card.comfort - 100f, upkeep, conductance, mid);
            float heatNeeded = conductance * Mathf.Max(0f, lo - cold);
            // 100 °C above: the heat it has to shed to come back to the top of its range; the better insulated, the harder.
            float hot = Settle(card.comfort + 100f, upkeep, conductance, mid);
            float heatToShed = conductance * Mathf.Max(0f, hot - hi) * (warmth / refW) * (warmth / refW);
            // The reference body (the moving founder): its losses are the old rule's, upkeep × shape(gap).
            float shape = TemperatureCardShape(gap, card.shapeDegrees);
            float kCold = refW * shape / Mathf.Max(1e-6f, gap);   // heatNeeded of the reference body = upkeep × gap / its warmth
            card.lossCold100 = heatNeeded * kCold;
            card.lossHot100 = heatToShed * kCold;
            // A body can burn heat, or shed it, only so fast: each loss stays within a range of the default body's (its upkeep times the shape)
            // (a still body that runs 0.1 degrees above the air would otherwise pay 120 times the default rate the moment it is cold).
            float r = Mathf.Max(1f, s.temperatureLossRange);
            card.lossCold100 = Mathf.Clamp(card.lossCold100, upkeep * shape / r, upkeep * shape * r);
            card.lossHot100 = Mathf.Clamp(card.lossHot100, upkeep * shape / r, upkeep * shape * r);
            card.coldSlope = card.lossCold100 / Mathf.Max(1e-6f, shape);
            card.hotSlope = card.lossHot100 / Mathf.Max(1e-6f, shape);
            return card;
        }

        static float TemperatureCardShape(float degreesOut, float k) { float x = Mathf.Max(0f, degreesOut) / Mathf.Max(0.1f, k); return x + x * x; }
    }
}
