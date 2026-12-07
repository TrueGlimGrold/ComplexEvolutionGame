using Evolution.Organism;

namespace Evolution.EditorTools
{
    /// <summary>Starting values for the creature's three layers (the values themselves live in <see cref="TissueDefaults"/>).</summary>
    public static class CreatureDefaults
    {
        public static void Gut(TissueMaterial t) => t.CopyFrom(TissueDefaults.Gut());
        public static void Muscle(TissueMaterial t) => t.CopyFrom(TissueDefaults.Muscle());
        public static void Skin(TissueMaterial t) => t.CopyFrom(TissueDefaults.Skin());
    }
}
