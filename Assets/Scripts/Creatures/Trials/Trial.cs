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

    /// <summary>The 10-second gait race (10 walking variants) as a trial. The result is a <see cref="RaceResult"/>.</summary>
    public sealed class GaitTrial : ITrial
    {
        public const string KindName = "Gait race";

        readonly IList<GaitGenome> _variants;
        readonly Action<RaceResult, bool> _onDone;
        GaitRace _race;

        public string Kind => KindName;
        public CreatureForm Form { get; }
        public ulong Key { get; }
        public bool UseCache { get; }
        public bool Started => _race != null;
        public bool Done { get; private set; }
        public float Progress => Done ? 1f : _race == null ? 0f : _race.Time / _race.seconds;
        public int TotalSteps => Mathf.RoundToInt(GaitLab.RaceSeconds / GaitRace.StepSeconds);
        public readonly string reason;
        public RaceResult Result { get; private set; }
        public bool SeparatePhysics => _race != null && _race.SeparatePhysics;

        /// <param name="onDone">Called with the result; the bool is true when it came from the cache.</param>
        public GaitTrial(CreatureForm form, IList<GaitGenome> variants, string reason, bool useCache, Action<RaceResult, bool> onDone)
        {
            Form = form;
            _variants = variants;
            this.reason = reason;
            UseCache = useCache;
            _onDone = onDone;
            Key = BodyKey(form.body);
        }

        public void Begin()
        {
            if (_race != null || Done) return;
            if (Form.body.jointBend.Length == 0) { Done = true; return; }   // no joints: nothing to race
            _race = new GaitRace(Form.body, _variants, GaitRace.HiddenOrigin, GaitLab.RaceSeconds);
        }

        public void Step()
        {
            if (Done) return;
            if (_race == null) Begin();
            if (_race == null) return;
            _race.StepOnce();
            if (_race.Done) Done = true;
        }

        public object Complete()
        {
            Done = true;
            Result = _race?.Finish();
            _onDone?.Invoke(Result, false);
            return Result;
        }

        public void CompleteFromCache(object cached)
        {
            Done = true;
            Result = cached as RaceResult;
            _onDone?.Invoke(Result, true);
        }

        public void Dispose()
        {
            _race?.Dispose();
            _race = null;
        }

        /// <summary>
        /// Hash of what a gait race depends on: body length, radius and mass, where the joints are, how far they bend,
        /// how hard the muscles pull, and the skin's grip (rounded, so tiny float noise doesn't matter).
        /// </summary>
        public static ulong BodyKey(CreatureBody b)
        {
            ulong h = 1469598103934665603UL;
            void Add(float v)
            {
                long q = (long)Math.Round(v * 10000.0);
                for (int i = 0; i < 8; i++) { h ^= (byte)(q >> (i * 8)); h *= 1099511628211UL; }
            }
            Add(b.plan.length); Add(b.plan.radius); Add(b.mass); Add(b.skin.grip);
            Add(b.boneZ.Length);
            foreach (var z in b.boneZ) Add(z);
            foreach (var a in b.jointBend) Add(a);
            foreach (var t in b.jointTorque) Add(t * 0.001f);
            if (!b.plan.IsPlain)
            {
                // Shaped or layered bodies race with their real segment masses and thicknesses.
                foreach (var m in b.segmentMass) Add(m);
                foreach (var r in b.segmentRadius) Add(r);
                // Limbs race as their own rigid parts.
                Add(b.limbParts.Length); Add(b.standHeight);
                foreach (var lp in b.limbParts)
                {
                    Add(lp.parent); Add(lp.pivot.x); Add(lp.pivot.y); Add(lp.pivot.z);
                    Add(lp.rotation.x); Add(lp.rotation.y); Add(lp.rotation.z); Add(lp.rotation.w);
                    Add(lp.length); Add(lp.radiusBase); Add(lp.radiusTip); Add(lp.mass); Add(lp.bend); Add(lp.torque * 0.001f); Add(lp.gripBonus); Add(lp.claw);
                }
            }
            return h;
        }
    }
}
