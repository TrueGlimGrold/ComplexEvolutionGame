using System.Collections.Generic;
using System.Diagnostics;

namespace Evolution.Creatures.Trials
{
    /// <summary>
    /// Runs trials in the background: new trials wait in a queue, and each <see cref="Pump"/> advances the current one by a
    /// limited number of physics steps and a limited number of milliseconds, so the simulation never stutters.
    /// Results are cached by trial kind + body hash: an identical body never runs the same trial twice.
    /// </summary>
    public class TrialQueue
    {
        readonly Queue<ITrial> _queue = new Queue<ITrial>();
        /// <summary>Trials that only run when nothing else waits (e.g. attack trials, which nothing uses yet, never delay gait races).</summary>
        readonly Queue<ITrial> _low = new Queue<ITrial>();
        readonly Dictionary<(string, ulong), object> _cache = new Dictionary<(string, ulong), object>();
        ITrial _current;

        // Stats
        public int Completed { get; private set; }
        public int CacheHits { get; private set; }
        public int Skipped { get; private set; }
        public long StepsRun { get; private set; }
        public double MsSpent { get; private set; }
        public double LastPumpMs { get; private set; }
        public double MaxPumpMs { get; private set; }
        readonly Queue<double> _completionTimes = new Queue<double>();
        static readonly Stopwatch Clock = Stopwatch.StartNew();

        /// <summary>Trials waiting, plus the one running.</summary>
        public int Pending => _queue.Count + _low.Count + (_current != null ? 1 : 0);
        public int CacheSize => _cache.Count;
        /// <summary>Step 250: measured cards by body shape (size taken out, nearly-equal numbers rounded together), with the mass of
        /// the body that measured each. A near-identical body, or the same shape at another size, takes that card scaled to its mass.</summary>
        public readonly Dictionary<ulong, (object card, float mass)> nearCards = new Dictionary<ulong, (object, float)>();
        public int NearHits;
        public ITrial Current => _current;

        /// <summary>Trials finished per second of real time, over the last 10 seconds.</summary>
        public float TrialsPerSecond
        {
            get
            {
                double now = Clock.Elapsed.TotalSeconds;
                while (_completionTimes.Count > 0 && now - _completionTimes.Peek() > 10.0) _completionTimes.Dequeue();
                return _completionTimes.Count / 10f;
            }
        }

        /// <summary>Physics steps per second of real time spent running trials.</summary>
        public float StepsPerSecond => MsSpent > 0 ? (float)(StepsRun / (MsSpent / 1000.0)) : 0f;

        int _frame = -1;
        double _msThisFrame;

        /// <summary>Milliseconds spent on trials during the current rendered frame (play mode).</summary>
        public double MsThisFrame
        {
            get
            {
                if (UnityEngine.Time.frameCount != _frame) { _frame = UnityEngine.Time.frameCount; _msThisFrame = 0.0; }
                return _msThisFrame;
            }
        }

        public void Enqueue(ITrial trial, bool lowPriority = false) { lock (_lock) { if (lowPriority) _low.Enqueue(trial); else _queue.Enqueue(trial); } }
        /// <summary>Step 207f: tiles running on other threads add trials and read results while the main thread runs them.</summary>
        readonly object _lock = new object();

        /// <summary>Phase 22: hands every waiting trial (and the one not yet finished) to another queue, which runs them from then on.</summary>
        public void TransferTo(TrialQueue other)
        {
            if (other == null || other == this) return;
            if (_current != null) { while (!_current.Done) _current.Step(); FinishCurrent(); }   // one already running finishes here
            while (_queue.Count > 0) other._queue.Enqueue(_queue.Dequeue());
            while (_low.Count > 0) other._low.Enqueue(_low.Dequeue());
            foreach (var kv in _cache) other._cache[kv.Key] = kv.Value;
        }

        public bool TryGetCached(string kind, ulong key, out object result) { lock (_lock) return _cache.TryGetValue((kind, key), out result); }

        public void Store(string kind, ulong key, object result)
        {
            if (result != null) lock (_lock) _cache[(kind, key)] = result;
        }

        /// <summary>
        /// Runs up to <paramref name="maxSteps"/> physics steps of queued trials, stopping early once
        /// <paramref name="maxMs"/> milliseconds have passed. Returns the steps run.
        /// </summary>
        public int Pump(int maxSteps, double maxMs)
        {
            var sw = Stopwatch.StartNew();
            int steps = 0;
            while (steps < maxSteps && sw.Elapsed.TotalMilliseconds < maxMs)
            {
                if (_current == null && !StartNext()) break;
                if (_current == null) continue;          // the next one came from the cache or was skipped
                _current.Step();
                steps++;
                if (_current.Done)
                {
                    FinishCurrent();
                    // With a time budget (play mode), finishing one trial and building the next are each a burst of work:
                    // never do both in one frame. (Headless runs have no time budget and are unaffected.)
                    if (maxMs < double.MaxValue) break;
                }
            }
            LastPumpMs = sw.Elapsed.TotalMilliseconds;
            if (LastPumpMs > MaxPumpMs) MaxPumpMs = LastPumpMs;
            _ = MsThisFrame;          // roll over to the current frame if needed
            _msThisFrame += LastPumpMs;
            MsSpent += LastPumpMs;
            StepsRun += steps;
            return steps;
        }

        /// <summary>Runs one trial to the end right now (e.g. the founders' first race, which must finish before they can walk).</summary>
        public void RunNow(ITrial trial)
        {
            if (!Evolution.Sim.SimThread.IsMain) { Enqueue(trial); return; }   // physics only runs on the main thread: off it, the trial waits its turn
            var sw = Stopwatch.StartNew();
            if (trial.UseCache && _cache.TryGetValue((trial.Kind, trial.Key), out var hit))
            {
                trial.CompleteFromCache(hit);
                CacheHits++;
                return;
            }
            trial.Begin();
            int steps = 0;
            while (!trial.Done) { trial.Step(); steps++; }
            Store(trial.Kind, trial.Key, trial.Complete());
            trial.Dispose();
            Completed++;
            StepsRun += steps;
            MsSpent += sw.Elapsed.TotalMilliseconds;
            _completionTimes.Enqueue(Clock.Elapsed.TotalSeconds);
        }

        /// <summary>Finishes everything that's queued (headless tools that don't care about frame time).</summary>
        public void RunAll()
        {
            while (Pending > 0) Pump(int.MaxValue, double.MaxValue);
        }

        bool StartNext()
        {
            while (_queue.Count > 0 || _low.Count > 0)
            {
                var t = _queue.Count > 0 ? _queue.Dequeue() : _low.Dequeue();
                // A body form that died out before its turn doesn't need testing any more.
                if (t.Form != null && t.Form.alive <= 0 && t.Form.parent != null) { Skipped++; t.Dispose(); continue; }
                if (t.UseCache && _cache.TryGetValue((t.Kind, t.Key), out var hit))
                {
                    t.CompleteFromCache(hit);
                    CacheHits++;
                    t.Dispose();
                    _current = null;
                    return true;
                }
                t.Begin();
                _current = t;
                if (t.Done) FinishCurrent();   // nothing to run (e.g. a body with no joints)
                return true;
            }
            return false;
        }

        void FinishCurrent()
        {
            var t = _current;
            _current = null;
            Store(t.Kind, t.Key, t.Complete());
            t.Dispose();
            Completed++;
            _completionTimes.Enqueue(Clock.Elapsed.TotalSeconds);
        }

        /// <summary>Drops everything (when the simulation is torn down).</summary>
        public void Clear()
        {
            _current?.Dispose();
            _current = null;
            while (_queue.Count > 0) _queue.Dequeue().Dispose();
            while (_low.Count > 0) _low.Dequeue().Dispose();
        }
    }
}
