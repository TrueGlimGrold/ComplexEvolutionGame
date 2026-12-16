using Evolution.World;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Designer tool 3: painting a world from biomes. Designer 2026-12-16: in the world scene, from kept biomes (<see cref="WorldSetup"/>).
    /// </summary>
    public partial class EvolutionHUD
    {
        string _brush = "";

        static readonly Color[] RegionColors =
        {
            new Color(0.45f, 0.62f, 0.35f), new Color(0.80f, 0.68f, 0.40f), new Color(0.85f, 0.88f, 0.95f), new Color(0.65f, 0.45f, 0.30f),
            new Color(0.35f, 0.55f, 0.70f), new Color(0.30f, 0.70f, 0.55f), new Color(0.55f, 0.35f, 0.35f), new Color(0.55f, 0.55f, 0.55f),
        };
    }
}
