using System.Threading;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Step 207f: tiles run their days on several processor cores. Unity's own calls (play mode, the job system, physics) only work
    /// on the main thread; this tells the simulation where it is running, and what play mode was when the parallel step began.
    /// </summary>
    public static class SimThread
    {
        static int _main = -1;
        static bool _playing;

        /// <summary>Called on the main thread before tiles run in parallel.</summary>
        public static void MarkMain() { _main = Thread.CurrentThread.ManagedThreadId; _playing = Application.isPlaying; }

        /// <summary>Phase 32: marks this thread as the main one unless one is already marked (bodies deciding on all cores).</summary>
        public static void MarkMainIfUnset() { if (_main < 0) MarkMain(); }

        public static bool IsMain => _main < 0 || Thread.CurrentThread.ManagedThreadId == _main;

        public static bool Playing => IsMain ? Application.isPlaying : _playing;
    }
}
