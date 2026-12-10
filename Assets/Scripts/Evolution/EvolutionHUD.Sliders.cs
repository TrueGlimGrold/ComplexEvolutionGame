using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Step 245: the simulation sliders. One panel, live while the world runs; each slider says what it changes. They act
    /// on the running world's own settings (saved with it), from the next tick.
    /// </summary>
    public partial class EvolutionHUD
    {
        void WorldSliders(EvolutionSim sim)
        {
            var s = sim != null ? sim.settings : _run.settings;
            if (s == null) return;
            void Row(string what) => GUILayout.Label(what, _small);
            s.temperatureOffset = Mathf.Round(SliderRow("Temperature shift", s.temperatureOffset, -25f, 25f, $"{s.temperatureOffset:+0;-0;0} C"));
            Row("Every place's temperature, shifted by this many degrees (the seasons and the day still swing around it).");
            float rain = s.rainfallFactor;
            s.rainfallFactor = SliderRow("Rainfall", s.rainfallFactor, 0.1f, 3f, $"×{s.rainfallFactor:0.00}");
            if (rain != s.rainfallFactor) sim?.world?.ApplyRain();   // the ground's water follows at once
            Row("How much rain falls everywhere, × each biome's own rain: wetter soil, more washing out, more water to drink.");
            s.sunlightFactor = SliderRow("Sunlight", s.sunlightFactor, 0.3f, 2f, $"×{s.sunlightFactor:0.00}");
            Row("How much light reaches the world, × each biome's own: more energy for bodies that catch light.");
            s.soilNutrientFactor = SliderRow("Soil nutrients", s.soilNutrientFactor, 0f, 3f, $"×{s.soilNutrientFactor:0.00}");
            Row("How fast the soil's nutrients come back (the rock weathering), × the world's own rate.");
            s.creatureMutationChance = SliderRow("Mutation rate", s.creatureMutationChance, 0f, 1f, $"{s.creatureMutationChance * 100f:0}%");
            Row("The chance that a newborn body differs from its parent.");
            s.addSectionWeight = SliderRow("New sections", s.addSectionWeight, 0f, 2f, $"×{s.addSectionWeight:0.00}");
            Row("How often a change adds sections, against any other one kind of change (1 = as often as each other kind).");
            s.moveCostFactor = SliderRow("Cost of moving", s.moveCostFactor, 0.1f, 5f, $"×{s.moveCostFactor:0.00}");
            Row("× the energy every body spends moving a metre (what its trials measured).");
            if (!_run.fastForward)
            {
                float max = Mathf.Min(_run.MaxDaysPerSecond, 1000f);
                float lg = Mathf.Log10(Mathf.Max(0.1f, _run.SpeedMultiplier));
                float nl = SliderRow("World speed", lg, -1f, Mathf.Log10(max), $"{_run.SpeedMultiplier:0.##} days/s");
                if (Mathf.Abs(nl - lg) > 1e-3f) _run.SetSpeed(Mathf.Pow(10f, nl));
                Row("Simulated days per real second (the same as the speed buttons).");
            }
            if (GUILayout.Button("Reset these to the defaults", _button))
            {
                var d = new SimSettings();
                s.temperatureOffset = d.temperatureOffset; s.rainfallFactor = d.rainfallFactor; s.sunlightFactor = d.sunlightFactor;
                s.soilNutrientFactor = d.soilNutrientFactor; s.creatureMutationChance = d.creatureMutationChance;
                s.addSectionWeight = d.addSectionWeight; s.moveCostFactor = d.moveCostFactor;
            }
        }
    }
}
