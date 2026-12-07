using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// The air above the ground gets colder with height (the lapse rate), on top of the altitude cooling of the ground itself.
    /// There is no wind (removed in roadmap step 174).
    /// </summary>
    public partial class SimWorld
    {
        /// <summary>Air cools this much per metre of height (the dry lapse rate, about 1 C per 100 m).</summary>
        public const float LapseRate = 0.0098f;

        /// <summary>Air temperature at a height above the ground now: the ground's air temperature less the lapse rate.</summary>
        public float AirTemperature(int cell, float heightAboveGround, float day) => TemperatureNow(cell, day) - LapseRate * Mathf.Max(0f, heightAboveGround);
    }
}
