using Evolution.Sim;

namespace Evolution.EditorTools
{
    /// <summary>
    /// The small world the long test runs use for now (designer, 2026-12-07): a 32 m world (a quarter of the default area)
    /// with room for 300 bodies, so runs stay quick. Pass <c>-full</c> on the command line for the game's default world.
    /// </summary>
    public static class TestWorld
    {
        public const int Cells = 32, MaxBodies = 300;

        public static SimSettings Small(SimSettings s)
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-full") >= 0) return s;
            s.worldCells = Cells;
            s.maxCreatures = MaxBodies;
            s.creatureArrivalMinBodies = 30;   // a fifth of the default 150, as the room is a fifth
            s.founderGroups = 3;
            s.foundersPerGroup = 4;
            s.initialCreatures = 10;   // movers in each arriving group (designer, 2026-12-07: 10, so a group can live through its first winters)
            return s;
        }
    }
}
