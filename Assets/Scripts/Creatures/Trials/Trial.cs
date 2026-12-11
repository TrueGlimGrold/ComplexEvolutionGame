using System;
using System.Collections.Generic;
using UnityEngine;

namespace Evolution.Creatures.Trials
{
    /// <summary>
    /// A physics test that a body form goes through once, whose result is cached and then only replayed by the simulation
    /// (gait races now; attack, durability and looking trials later). Trials are stepped a little at a time by the
    /// <see cref="TrialQueue"/>, so the simulation never stalls while one runs.
    /// </summary>
    public interface ITrial : IDisposable
    {
        /// <summary>What kind of trial this is ("Gait race"). Results are cached per kind.</summary>
        string Kind { get; }
        /// <summary>The body form being tested.</summary>
        CreatureForm Form { get; }
        /// <summary>Hash of everything about the body that matters to this trial: identical bodies share one result.</summary>
        ulong Key { get; }
        /// <summary>Whether a cached result for an identical body may be used instead of running (false for "try again" trials).</summary>
        bool UseCache { get; }
        bool Started { get; }
        bool Done { get; }
        /// <summary>0..1.</summary>
        float Progress { get; }
        /// <summary>Total physics steps the trial takes (for estimates).</summary>
        int TotalSteps { get; }

        /// <summary>Builds the trial in its own physics world.</summary>
        void Begin();
        /// <summary>Advances one fixed physics step.</summary>
        void Step();
        /// <summary>Finishes: works out the result and hands it to whoever asked. Returns the result (for the cache).</summary>
        object Complete();
        /// <summary>Uses a cached result from an identical body instead of running.</summary>
        void CompleteFromCache(object cached);
    }


    /// <summary>
    /// Phase 32 (step 267): a trial that can run beside others in one shared physics world, all of them stepped by one physics
    /// step (the physics engine spreads their bodies over the processor cores). The queue calls <see cref="StepBefore"/> on each,
    /// then <see cref="SimulateShared"/> once, then <see cref="StepAfter"/> on those that stepped.
    /// </summary>
    public interface IBatchedTrial : ITrial
    {
        /// <summary>Its place in the shared world (-1: it runs in a world of its own).</summary>
        int Slot { get; set; }
        /// <summary>Its work before a physics step; false if this step needed no physics (setting up, building, a new wave).</summary>
        bool StepBefore();
        void StepAfter();
        /// <summary>Steps the shared world once (called once a step, on any one of the trials in it).</summary>
        void SimulateShared();
    }
}
