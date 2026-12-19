using System.Diagnostics;
using System.Text;

namespace Evolution.Sim
{
    /// <summary>
    /// A tiny section timer for the simulation (roadmap step 100). Off by default; when on, each section adds up its
    /// time. Use: <c>long t = SimProfiler.Start(); ...; SimProfiler.Stop(SimProfiler.Section.X, t);</c>
    /// </summary>
    public static class SimProfiler
    {
        public enum Section
        {
            CreatureUpdate, Trials, CreatureGrid, SenseJob, CreatureTicks, Decide, Perceive, FindFood, FindMate, Metabolism, Breed,
            WorldStep, Soil, FoodAge, Act, Eat, Strike, Drift, TakeLight, TakeSoil, Nutrients, Thermo, Count
        }

        public static bool enabled;
        static readonly long[] _ticks = new long[(int)Section.Count];
        static readonly int[] _calls = new int[(int)Section.Count];

        public static long Start() => enabled && SimThread.IsMain ? Stopwatch.GetTimestamp() : 0L;   // times the main thread only (tiles may run on others)

        public static void Stop(Section s, long start)
        {
            if (!enabled || start == 0L) return;
            _ticks[(int)s] += Stopwatch.GetTimestamp() - start;
            _calls[(int)s]++;
        }

        public static void Reset()
        {
            System.Array.Clear(_ticks, 0, _ticks.Length);
            System.Array.Clear(_calls, 0, _calls.Length);
        }

        public static double Ms(Section s) => _ticks[(int)s] * 1000.0 / Stopwatch.Frequency;
        public static int Calls(Section s) => _calls[(int)s];

        /// <summary>One line per section that ran: total ms and ms per simulated day.</summary>
        public static string Report(float days)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < (int)Section.Count; i++)
            {
                if (_calls[i] == 0) continue;
                double ms = Ms((Section)i);
                sb.AppendLine($"  {(Section)i,-15} {ms,9:0.0} ms total  {ms / System.Math.Max(1e-3f, days),8:0.000} ms/day  ({_calls[i]} calls)");
            }
            return sb.ToString();
        }
    }
}
