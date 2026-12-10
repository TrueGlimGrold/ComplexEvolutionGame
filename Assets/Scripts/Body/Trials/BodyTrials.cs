using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Evolution.Creatures;
using Evolution.Creatures.Trials;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Body.Trials
{
    /// <summary>One attack the body can make (step 155). Everything that strikes is a section like any other.</summary>
    [Serializable]
    public class AttackAbility
    {
        public string source;            // "attack (section 2)", "attack (whole body)"
        public int section = -1;
        public float damage, reach, speed, cooldown, energy;
        public float holdMass, holdDamagePerSecond;
        public DamageType type;
        public float DamagePerSecond => damage / Mathf.Max(0.1f, cooldown);
    }

    [Serializable]
    public class SenseAbility
    {
        public Sense sense;
        public float range, fieldOfView, scanSpeed;
    }

    /// <summary>
    /// Every trial result for one body form (step 157): what it can do, as numbers plus clips. The simulation is meant to read
    /// only this card (the switch-over happens with Phase 16's activities).
    /// </summary>
    [Serializable]
    public class AbilityCard
    {
        public ulong key;
        // Movement (144-150)
        public float run, runCostPerMetre, walk, walkCostPerMetre;
        public float[] climbAngles = { 30f, 60f, 90f, 180f };
        public float[] climb = new float[4];
        public float steepestHold, climbCostPerMetre;
        public float clingSlickBar = -1f, clingSlickTrunk = -1f, hangSeconds;
        public float swimSurface, swimSubmerged, swimCostPerMetre;
        public string buoyancy = "sinks";      // floats / sinks / neutral
        public bool holdsDepth;
        public bool canTakeOff, canHover, flyTested;
        public float flySpeed, glideRatio, flyCostPerMetre;
        public float jumpHeight, jumpDistance, jumpLandingSpeed;
        public bool jumpLandingSafe;
        // Body (151-153)
        public float crushMass, carryMass;
        public float safeFall;                 // m; float.PositiveInfinity = survives any fall; 0 = untested (rooted)
        public float safeImpactSpeed;
        public bool rightsItself;
        // Senses, attacks, reach (154-156)
        public List<SenseAbility> senses = new List<SenseAbility>();
        public List<AttackAbility> attacks = new List<AttackAbility>();
        public int bestAttack = -1;
        public float reachHeight, reachForward, eyeHeight;
        // Clips by name: run, walk, climb30..climb180, swim, flap, glide, hover, jump, search, attack, righting.
        public Dictionary<string, AbilityClip> clips = new Dictionary<string, AbilityClip>();
        /// <summary>Milliseconds each stage took (step 158 budget).</summary>
        public Dictionary<string, double> stageMs = new Dictionary<string, double>();
        /// <summary>Why each lane passed or failed (for tuning; not saved).</summary>
        public List<string> notes = new List<string>();
        // Bookkeeping
        public double msSpent;
        public int stepsRun;
        public List<string> skipped = new List<string>();

        /// <summary>
        /// Step 207a: a parent's card scaled to a new form that has not run its own trials. Its lengths (reach, eye height, jump,
        /// a safe fall) scale with its size (the cube root of the mass ratio), what it can crush and carry with its mass, and its
        /// cost a metre with its mass; speeds and the rest are its parent's. The lists (attacks, senses, clips) are shared, not copied.
        /// </summary>
        public AbilityCard ScaledTo(float massRatio)
        {
            var c = (AbilityCard)MemberwiseClone();
            float m = Mathf.Clamp(massRatio, 0.01f, 100f), l = Mathf.Pow(m, 1f / 3f);
            c.reachHeight *= l; c.reachForward *= l; c.eyeHeight *= l;
            c.jumpHeight *= l; c.jumpDistance *= l;
            if (!float.IsInfinity(c.safeFall)) c.safeFall *= l;
            c.crushMass *= m; c.carryMass *= m;
            c.runCostPerMetre *= m; c.walkCostPerMetre *= m; c.climbCostPerMetre *= m; c.swimCostPerMetre *= m; c.flyCostPerMetre *= m;
            c.key = 0;   // not a measured card: never stored or shared as one
            return c;
        }
        public AttackAbility Best => bestAttack >= 0 ? attacks[bestAttack] : null;
        public SenseAbility GetSense(Sense s) => senses.Find(x => x.sense == s);

        public string Summary()
        {
            var inv = CultureInfo.InvariantCulture;
            string F(float v) => float.IsPositiveInfinity(v) ? "any" : v.ToString("0.##", inv);
            var sb = new StringBuilder();
            sb.Append($"run {F(run)} m/s (walk {F(walk)}), climb {F(climb[0])}/{F(climb[1])}/{F(climb[2])}/{F(climb[3])} m/s at 30/60/90/180°, steepest {F(steepestHold)}°");
            sb.Append($", swim {F(swimSurface)}/{F(swimSubmerged)} m/s ({buoyancy})");
            sb.Append(flyTested ? $", fly: take-off {(canTakeOff ? "yes" : "no")}, glide {F(glideRatio)}:1, hover {(canHover ? "yes" : "no")}" : ", can't fly");
            sb.Append($", jump {F(jumpHeight)} m up / {F(jumpDistance)} m");
            sb.Append($", crush {F(crushMass)} kg, carries {F(carryMass)} kg, safe fall {F(safeFall)} m, {(rightsItself ? "rights itself" : "can't right itself")}");
            var b = Best;
            if (b != null) sb.Append($", best attack {b.source}: {F(b.damage)} dmg every {F(b.cooldown)} s, reach {F(b.reach)} m");
            sb.Append($", reach {F(reachHeight)} m up / {F(reachForward)} m out");
            return sb.ToString();
        }
    }

    /// <summary>A shared pool of physics worlds for trials (step 158), so building one is not paid for every trial.</summary>
    public static class TrialPhysicsPool
    {
        static readonly Stack<TrialPhysics> Pool = new Stack<TrialPhysics>();
        public static int Created { get; private set; }
        public static TrialPhysics Take()
        {
            while (Pool.Count > 0)
            {
                var p = Pool.Pop();
                if (p.Alive) return p;
                p.Dispose();   // its scene went with a scene change (designer tool 3: the Body Editor and back)
            }
            Created++;
            return new TrialPhysics("Ability trials");
        }
        public static void Give(TrialPhysics p) { if (p != null) Pool.Push(p); }
        public static void Clear() { while (Pool.Count > 0) Pool.Pop().Dispose(); }
    }

    /// <summary>One lane of a stage: its world, its movement pattern and where the body starts.</summary>
    public class LaneSpec
    {
        public TrialEnv env = new TrialEnv();
        public DriveGenome drive;
        public Quaternion rotation = Quaternion.identity;
        /// <summary>Extra lift above the ground (the body's lowest point is put at y = 0 first, unless it is rooted).</summary>
        public float height;
        public int trackSection = -1;
        public object tag;
        /// <summary>Starting velocity (world), e.g. a glider launching at its own flying speed.</summary>
        public Vector3 launch;
    }

    /// <summary>One stage's lanes inside a wave's shared arena.</summary>
    public class StageRun
    {
        public int first;
        public List<LaneSpec> specs;
        public List<RigInstance> lanes;
        public float seconds, Time;
        public float[] tipSpeed, tipReach;

        public void Bind(RigTrialArena a) => lanes = a.lanes.GetRange(first, specs.Count);

        public void CopyTips(RigTrialArena a)
        {
            tipSpeed = new float[specs.Count]; tipReach = new float[specs.Count];
            Array.Copy(a.tipSpeed, first, tipSpeed, 0, specs.Count);
            Array.Copy(a.tipReach, first, tipReach, 0, specs.Count);
        }
    }

    /// <summary>Several bodies side by side in one physics world, each in its own lane and environment. Lanes are built one at
    /// a time (<see cref="BuildNext"/>), so setting up a stage never stalls a frame.</summary>
    public class RigTrialArena : IDisposable
    {
        public const float Dt = 0.01f;
        readonly TrialPhysics _physics;
        readonly GameObject _root;
        readonly RigTemplate _t;
        readonly HideFlags _flags;
        readonly float _spacing;
        public readonly List<RigInstance> lanes = new List<RigInstance>();
        public readonly List<LaneSpec> specs;
        public readonly float seconds;
        public float Time { get; private set; }
        public bool Built => lanes.Count == specs.Count;
        public bool Done => Built && Time >= seconds - 1e-4f;
        readonly PhysicsMaterial _ground;
        public readonly float[] tipSpeed, tipReach;
        /// <summary>Time spent inside the physics engine (the rest is muscles, fluids and tracking).</summary>
        public static long SimTicks, BuildTicks, DisposeTicks;

        public RigTrialArena(RigTemplate t, List<LaneSpec> specs, float seconds)
        {
            _t = t;
            this.specs = specs;
            this.seconds = seconds;
            _physics = TrialPhysicsPool.Take();
            _flags = _physics.Separate ? HideFlags.None : HideFlags.HideAndDontSave;
            _root = new GameObject("Ability arena") { hideFlags = _flags };
            _physics.Adopt(_root);
            _root.transform.position = new Vector3(0f, -3000f, 0f);
            _ground = new PhysicsMaterial("ground") { staticFriction = 1f, dynamicFriction = 1f, bounciness = 0f };
            _spacing = Mathf.Max(4f, t.size * 4f + 2f);
            tipSpeed = new float[specs.Count]; tipReach = new float[specs.Count];
        }

        /// <summary>Builds the next lane.</summary>
        public void BuildNext()
        {
            if (Built) return;
            long tb = System.Diagnostics.Stopwatch.GetTimestamp();
            try { BuildLane(); } finally { BuildTicks += System.Diagnostics.Stopwatch.GetTimestamp() - tb; }
        }

        void BuildLane()
        {
            int i = lanes.Count;
            var t = _t;
            var sp = specs[i];
            Vector3 origin = _root.transform.position + new Vector3(i * _spacing, 0f, 0f);
            var laneRoot = new GameObject("lane " + i) { hideFlags = _flags };
            laneRoot.transform.SetParent(_root.transform, false);
            _laneRoots.Add(laneRoot);
            // Lift: the lowest point of the (rotated) body sits on the ground; rooted bodies stay planted.
            float low = float.MaxValue;
            foreach (var s in t.graph.sections)
            {
                float r = s.MaxRadius;
                low = Mathf.Min(low, (sp.rotation * s.a).y - r, (sp.rotation * s.b).y - r);
            }
            var lift = t.rooted ? Vector3.up * sp.height : Vector3.up * (-low + 0.003f + sp.height);
            if (sp.env.ground)
            {
                var g = new GameObject("ground", typeof(BoxCollider)) { hideFlags = _flags };
                g.transform.SetParent(laneRoot.transform, false);
                g.transform.position = origin + new Vector3(0f, -0.5f, 0f);
                var box = g.GetComponent<BoxCollider>();
                box.size = new Vector3(_spacing * 0.9f, 1f, 400f);
                box.sharedMaterial = _ground;
            }
            foreach (var surf in sp.env.surfaces)
            {
                if (!surf.cylinder) continue;
                var c = new GameObject("surface", typeof(CapsuleCollider)) { hideFlags = _flags };
                c.transform.SetParent(laneRoot.transform, false);
                c.transform.position = origin + surf.point;
                c.transform.rotation = Quaternion.FromToRotation(Vector3.up, surf.normalOrAxis);
                var cap = c.GetComponent<CapsuleCollider>();
                cap.direction = 1; cap.radius = surf.radius; cap.height = 50f;
                cap.sharedMaterial = _ground;
            }
            var inst = new RigInstance(t, sp.env, sp.drive, laneRoot.transform, origin, sp.rotation, lift, _ground, _flags, i);
            if (sp.launch != Vector3.zero) { foreach (var rb in inst.parts) if (!rb.isKinematic) rb.linearVelocity = sp.launch; inst.Refresh(); }
            lanes.Add(inst);
            Physics.SyncTransforms();
        }

        readonly List<GameObject> _laneRoots = new List<GameObject>();
        readonly Queue<int> _retired = new Queue<int>();

        /// <summary>Removes a finished lane's bodies, one lane per step (removing many at once would stall a frame).</summary>
        public void Retire(int lane) { lanes[lane].Freeze(); _retired.Enqueue(lane); }

        public void Step()
        {
            while (!Built) BuildNext();
            if (_retired.Count > 0)
            {
                long td = System.Diagnostics.Stopwatch.GetTimestamp();
                int k = _retired.Dequeue();
                if (_laneRoots[k] != null) { UnityEngine.Object.DestroyImmediate(_laneRoots[k]); _laneRoots[k] = null; lanes[k].ReleaseMaterials(); }
                DisposeTicks += System.Diagnostics.Stopwatch.GetTimestamp() - td;
            }
            foreach (var l in lanes) l.PreStep(Dt);
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            _physics.Simulate(Dt);
            SimTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            for (int i = 0; i < lanes.Count; i++)
            {
                var l = lanes[i];
                l.PostStep(Dt);
                int ts = specs[i].trackSection;
                if (ts >= 0 && !l.broken && !l.frozen)
                {
                    var tip = l.SectionWorld(ts, true);
                    tipSpeed[i] = Mathf.Max(tipSpeed[i], l.SectionPointVelocity(ts, tip).magnitude);
                    var h = tip - l.startCom; h.y = 0f;
                    tipReach[i] = Mathf.Max(tipReach[i], h.magnitude);
                }
            }
            Time += Dt;
        }

        public void Dispose()
        {
            long td = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
            foreach (var l in lanes) l.ReleaseMaterials();
            if (_ground != null) UnityEngine.Object.DestroyImmediate(_ground);
            DisposeTicks += System.Diagnostics.Stopwatch.GetTimestamp() - td;
            TrialPhysicsPool.Give(_physics);
        }
    }

    /// <summary>
    /// The universal trial suite as one background trial (steps 144-158): a sequence of stages, each a few lanes of the same
    /// body in some world, stepped one physics step at a time by the <see cref="TrialQueue"/>. Order: movement first, then
    /// senses, then attacks, then the rest. Stages a body can't do are skipped at once and record 0.
    /// </summary>
    public sealed class AbilityTrial : ITrial
    {
        public const string KindName = "Ability card";
        delegate List<LaneSpec> LaneMaker();

        class Stage
        {
            public string name;
            public float seconds;
            public Func<bool> skip;
            public LaneMaker lanes;
            public Action<StageRun> finish;
            /// <summary>Early exit (step 158): the stage has its answer before its time is up.</summary>
            public Func<StageRun, bool> doneEarly;
            /// <summary>Stages of one wave run side by side in one physics world. Wave 0 (running) goes first: the
            /// other stages start from its best movement.</summary>
            public int wave = 1;
            public StageRun run;
            public bool finished;
        }

        readonly RigTemplate _t;
        readonly System.Random _rng;
        readonly List<Stage> _stages = new List<Stage>();
        readonly Action<AbilityCard, bool> _onDone;
        int _wave = -1;
        const int Waves = 2;
        readonly List<Stage> _active = new List<Stage>();
        RigTrialArena _arena;
        readonly Stopwatch _clock = new Stopwatch();
        DriveGenome _bestRun;
        float _vSafe;

        public AbilityCard Card { get; private set; }
        public string Kind => KindName;
        public CreatureForm Form => null;
        public ulong Key { get; }
        public bool UseCache => true;
        public bool Started => _wave >= 0;
        public bool Done { get; private set; }
        public float Progress => Done ? 1f : Mathf.Clamp01((_wave + (_arena != null ? _arena.Time / Mathf.Max(0.01f, _arena.seconds) : 0f)) / Waves);
        public string CurrentStage { get { var n = new List<string>(); foreach (var s in _active) if (!s.finished) n.Add(s.name); return string.Join(", ", n); } }
        public int TotalSteps { get { float[] m = new float[Waves]; foreach (var s in _stages) m[s.wave] = Mathf.Max(m[s.wave], s.seconds); float n = 0f; foreach (var x in m) n += x; return Mathf.RoundToInt(n / RigTrialArena.Dt); } }
        /// <summary>Longest single Step (ms), stage set-up included.</summary>
        public double MaxStepMs { get; private set; }
        public string MaxStepWhat { get; private set; } = "";
        readonly Stopwatch _stepWatch = new Stopwatch();
        readonly List<float> _stepTimes = new List<float>();
        /// <summary>99th-percentile Step time (ms): what a frame usually pays at worst, without one-off pauses.</summary>
        public double P99StepMs { get { if (_stepTimes.Count == 0) return 0; var s = new List<float>(_stepTimes); s.Sort(); return s[Mathf.Min(s.Count - 1, (int)(s.Count * 0.99f))]; } }

        /// <param name="only">Run only these stages (the Body Editor's "run again"); the rest are skipped. Null: all of them.</param>
        public AbilityTrial(BodyGraph body, Action<AbilityCard, bool> onDone = null, ICollection<string> only = null)
        {
            _t = RigTemplate.From(body);
            Key = _t.Key();
            _rng = new System.Random((int)(Key ^ (Key >> 32)));   // own random numbers: the simulation's stream is never touched
            _onDone = onDone;
            Card = new AbilityCard { key = Key };
            BuildStages();
            foreach (var s in _stages) if (s.name == "run") s.wave = 0;
            if (only != null) foreach (var s in _stages) if (!only.Contains(s.name)) s.skip = () => true;
        }

        // ---------------- Watching (the Body Editor shows the trials as they run) ----------------

        /// <summary>Every stage of the suite, in the order they are built.</summary>
        public List<string> StageNames { get { var n = new List<string>(); foreach (var s in _stages) n.Add(s.name); return n; } }
        /// <summary>The stages running side by side now (finished ones included until the wave ends).</summary>
        public List<string> RunningNow { get { var n = new List<string>(); foreach (var s in _active) n.Add(s.name); return n; } }
        public bool Finished(string stage) { var s = _active.Find(x => x.name == stage); return s != null && s.finished; }
        /// <summary>The bodies of a running stage (null until its lanes are built).</summary>
        public List<RigInstance> LanesOf(string stage) => _active.Find(x => x.name == stage)?.run?.lanes;
        public TrialEnv EnvOf(string stage) { var r = _active.Find(x => x.name == stage)?.run; return r != null && r.specs.Count > 0 ? r.specs[0].env : null; }
        /// <summary>True while a wave's bodies are still being built (no trial time passes).</summary>
        public bool SettingUp => !Done && (_arena == null || !_arena.Built);
        public float StageTime(string stage) { var r = _active.Find(x => x.name == stage)?.run; return r != null ? r.Time : 0f; }
        public float StageSeconds(string stage) { var s = _stages.Find(x => x.name == stage); return s != null ? s.seconds : 0f; }

        public RigTemplate Template => _t;

        // ---------------- ITrial ----------------

        public void Begin() { if (_wave < 0) NextWave(); }

        public void Step()
        {
            if (Done) return;
            _clock.Start();
            var sw = _stepWatch; sw.Restart();
            string what = "step";
            if (_wave < 0) { NextWave(); what = "start"; }
            if (_arena != null && !_arena.Built)
            {
                what = "build lane " + _arena.lanes.Count;
                _arena.BuildNext();
                if (_arena.Built) foreach (var s in _active) s.run.Bind(_arena);
            }
            else if (_arena != null)
            {
                _arena.Step();
                Card.stepsRun++;
                bool all = true;
                foreach (var s in _active)
                {
                    if (s.finished) continue;
                    var r = s.run;
                    r.Time = _arena.Time;
                    if (r.Time >= r.seconds - 1e-4f || (s.doneEarly != null && r.Time > 0.2f && s.doneEarly(r)))
                    {
                        what = "finish " + s.name;
                        r.CopyTips(_arena);
                        s.finish(r);
                        s.finished = true;
                        Card.stageMs[s.name] = Math.Round(r.Time / RigTrialArena.Dt);   // steps it ran
                        for (int i = 0; i < r.specs.Count; i++) _arena.Retire(r.first + i);   // its bodies stop costing physics time
                    }
                    else all = false;
                }
                if (all) { _arena.Dispose(); _arena = null; NextWave(); what = "next wave"; }
            }
            double ms = sw.Elapsed.TotalMilliseconds;
            if (ms > MaxStepMs) { MaxStepMs = ms; MaxStepWhat = what; }
            _stepTimes.Add((float)ms);
            _clock.Stop();
        }

        void NextWave()
        {
            _active.Clear();
            while (++_wave < Waves)
            {
                var specs = new List<LaneSpec>();
                float longest = 0f;
                foreach (var s in _stages)
                {
                    if (s.wave != _wave) continue;
                    if (s.skip != null && s.skip()) { Card.skipped.Add(s.name); continue; }
                    var l = s.lanes();
                    if (l == null || l.Count == 0) { Card.skipped.Add(s.name); continue; }
                    s.run = new StageRun { first = specs.Count, specs = l, seconds = s.seconds };
                    specs.AddRange(l);
                    longest = Mathf.Max(longest, s.seconds);
                    _active.Add(s);
                }
                if (_active.Count == 0) continue;
                _arena = new RigTrialArena(_t, specs, longest);
                return;
            }
            Finish();
            Done = true;
        }

        public object Complete()
        {
            while (!Done) Step();
            Card.msSpent = _clock.Elapsed.TotalMilliseconds;
            _onDone?.Invoke(Card, false);
            return Card;
        }

        public void CompleteFromCache(object cached)
        {
            Done = true;
            Card = cached as AbilityCard;
            _onDone?.Invoke(Card, true);
        }

        public void Dispose() { _arena?.Dispose(); _arena = null; }

        /// <summary>Runs the whole suite now (tools and tests).</summary>
        public static AbilityCard RunNow(BodyGraph body, out AbilityTrial trial)
        {
            trial = new AbilityTrial(body);
            trial.Begin();
            while (!trial.Done) trial.Step();
            var card = (AbilityCard)trial.Complete();
            trial.Dispose();
            return card;
        }

        // ---------------- Helpers ----------------

        int Dofs => _t.Dofs;
        int Parts => _t.Parts;
        bool Immobile => !_t.CanMove;
        DriveGenome RandomDrive(float minP = 0.4f, float maxP = 2.5f) => DriveGenome.Random(Dofs, Parts, _rng, minP, maxP);
        DriveGenome Seeded() => _bestRun != null ? _bestRun.Mutated(_rng, 0.15f) : RandomDrive();

        static float Horizontal(Vector3 a, Vector3 b) { var d = a - b; d.y = 0f; return d.magnitude; }
        Vector3 Local(RigInstance l, Vector3 world) => Quaternion.Inverse(l.startRotation) * (world - l.origin);

        float OuterToughness()
        {
            float sum = 0f, area = 0f;
            foreach (var s in _t.graph.sections)
            {
                BodyMeasure.Shell(s, s.Length, 0f, 1f, out _, out float a);
                sum += _t.graph.Outer(s).toughness * a; area += a;
            }
            return area > 0f ? sum / area : 1f;
        }

        // ---------------- The stages ----------------

        void BuildStages()
        {
            // Safe impact speed from the outer tissue's toughness; bigger bodies break more easily (step 152).
            _vSafe = Mathf.Clamp(6f * Mathf.Sqrt(OuterToughness() / 5f) * Mathf.Pow(1f / _t.size, 0.25f), 2f, 30f);
            Card.safeImpactSpeed = _vSafe;

            // ---- 144: run and walk ----
            _stages.Add(new Stage
            {
                name = "run", seconds = 5f, skip = () => Immobile,
                lanes = () => { var l = new List<LaneSpec>(); for (int i = 0; i < 5; i++) l.Add(new LaneSpec { drive = RandomDrive(), trackSection = _t.mouthSection }); return l; },
                finish = a =>
                {
                    int best = -1, cheap = -1; float bestV = 0f, cheapCost = float.MaxValue;
                    var v = new float[a.lanes.Count];
                    for (int i = 0; i < a.lanes.Count; i++)
                    {
                        var l = a.lanes[i];
                        if (l.broken) continue;
                        v[i] = Horizontal(l.Com(), l.startCom) / a.seconds;
                        if (v[i] > bestV) { bestV = v[i]; best = i; }
                    }
                    for (int i = 0; i < a.lanes.Count; i++)
                    {
                        if (a.lanes[i].broken || v[i] < 0.25f * bestV || v[i] <= 1e-3f) continue;
                        float c = a.lanes[i].work / (v[i] * a.seconds);
                        if (c < cheapCost) { cheapCost = c; cheap = i; }
                    }
                    if (best >= 0)
                    {
                        Card.run = bestV; Card.runCostPerMetre = a.lanes[best].work / Mathf.Max(1e-3f, bestV * a.seconds);
                        Card.clips["run"] = a.lanes[best].Clip(2f);
                        _bestRun = a.specs[best].drive;
                    }
                    if (cheap >= 0)
                    {
                        Card.walk = v[cheap]; Card.walkCostPerMetre = cheapCost;
                        Card.clips["walk"] = a.lanes[cheap].Clip(2f);
                    }
                    TrackReach(a);
                },
            });

            // ---- 145: climb (gravity tilted, so the ground becomes a slope, a wall, a ceiling) ----
            _stages.Add(new Stage
            {
                name = "climb", seconds = 3f, skip = () => Immobile,
                lanes = () =>
                {
                    var l = new List<LaneSpec>();
                    for (int k = 0; k < 4; k++)
                    {
                        float th = Card.climbAngles[k] * Mathf.Deg2Rad;
                        var g = 9.81f * new Vector3(0f, -Mathf.Cos(th), -Mathf.Sin(th));
                        l.Add(new LaneSpec { env = new TrialEnv { gravity = g }, drive = Seeded(), tag = k });
                        l.Add(new LaneSpec { env = new TrialEnv { gravity = g }, drive = DriveGenome.Pose(Dofs, Parts, _rng, 0.2f), tag = k });   // holds still, gripping
                    }
                    return l;
                },
                finish = a =>
                {
                    float energy = 0f, dist = 0f;
                    for (int i = 0; i < a.lanes.Count; i++)
                    {
                        var l = a.lanes[i];
                        int k = (int)a.specs[i].tag;
                        // Held: still on the surface and not slid back down it.
                        float slid = Local(l, l.startCom).z - Local(l, l.Com()).z;
                        bool held = !l.broken && l.Lowest() < 0.05f + 0.1f * _t.size && slid < 0.15f * _t.size + 0.02f;
                        Card.notes.Add($"climb {Card.climbAngles[k]}: {(held ? "held" : "lost")} slid {slid:0.###} m, lowest {l.Lowest():0.###} m{(l.broken ? ", " + l.note : "")}");
                        if (!held) continue;
                        Card.steepestHold = Mathf.Max(Card.steepestHold, Card.climbAngles[k]);
                        float up = Local(l, l.Com()).z - Local(l, l.startCom).z;
                        float speed = Mathf.Max(0f, up) / a.seconds;
                        if (speed > Card.climb[k]) { Card.climb[k] = speed; Card.clips["climb" + Card.climbAngles[k].ToString("0", CultureInfo.InvariantCulture)] = l.Clip(1f); }
                        if (up > 0f) { energy += l.work; dist += up; }
                    }
                    Card.climbCostPerMetre = dist > 0f ? energy / dist : 0f;
                },
            });

            // ---- 146: grip / cling on a bar and a trunk ----
            _stages.Add(new Stage
            {
                name = "cling", seconds = 3f, skip = () => _t.rooted,
                lanes = () =>
                {
                    var l = new List<LaneSpec>();
                    float top = 0f, side = 0f;
                    foreach (var s in _t.graph.sections) { top = Mathf.Max(top, Mathf.Max(s.a.y, s.b.y) + s.MaxRadius - _t.lowest); side = Mathf.Max(side, Mathf.Max(s.a.x, s.b.x) + s.MaxRadius); }
                    float R = 0.05f + 0.1f * _t.size;
                    var com = _t.Com;
                    foreach (bool bar in new[] { true, false })
                        foreach (float slick in new[] { 0f, 0.4f, 0.8f })
                        {
                            var env = new TrialEnv { ground = false };
                            env.surfaces.Add(bar
                                ? new StickSurface { cylinder = true, point = new Vector3(com.x, top + 0.003f + R + 2f, com.z), normalOrAxis = Vector3.right, radius = R, slickness = slick }
                                : new StickSurface { cylinder = true, point = new Vector3(side + R + 0.003f, 2f, com.z), normalOrAxis = Vector3.up, radius = R, slickness = slick });
                            l.Add(new LaneSpec { env = env, drive = DriveGenome.Pose(Dofs, Parts, _rng, 0.6f), height = 2f, tag = (bar, slick) });
                        }
                    return l;
                },
                finish = a =>
                {
                    Card.clingSlickBar = Card.clingSlickTrunk = -1f;
                    for (int i = 0; i < a.lanes.Count; i++)
                    {
                        var l = a.lanes[i];
                        var (bar, slick) = ((bool, float))a.specs[i].tag;
                        bool held = !l.broken && l.startCom.y - l.Com().y < 0.25f * _t.size;
                        if (held)
                        {
                            if (bar) Card.clingSlickBar = Mathf.Max(Card.clingSlickBar, slick);
                            else Card.clingSlickTrunk = Mathf.Max(Card.clingSlickTrunk, slick);
                        }
                        if (slick == 0f) Card.hangSeconds = Mathf.Max(Card.hangSeconds, held ? a.seconds : HangTime(l));
                    }
                },
                doneEarly = a => a.lanes.TrueForAll(l => l.broken || l.startCom.y - l.Com().y > 0.25f * _t.size),   // all have fallen off
            });

            // ---- 147: swim ----
            _stages.Add(new Stage
            {
                name = "swim", seconds = 4f, skip = () => _t.rooted,
                lanes = () =>
                {
                    var l = new List<LaneSpec>();
                    float depth = 2f * _t.size + 1f;
                    float mid = -_t.lowest + 0.5f * (_t.size * 0.3f);
                    // One limp body under water shows whether it floats or sinks.
                    l.Add(new LaneSpec { env = new TrialEnv { ground = false, waterLevel = depth * 2f }, drive = DriveGenome.Limp(Dofs, Parts), height = depth, tag = "passive" });
                    if (!Immobile)
                        for (int i = 0; i < 2; i++)
                        {
                            l.Add(new LaneSpec { env = new TrialEnv { ground = false, waterLevel = depth * 2f }, drive = i == 0 ? Seeded() : RandomDrive(0.3f, 2f), height = depth, tag = "under" });
                            l.Add(new LaneSpec { env = new TrialEnv { ground = false, waterLevel = mid + depth }, drive = i == 0 ? Seeded() : RandomDrive(0.3f, 2f), height = depth, tag = "surface" });
                        }
                    return l;
                },
                finish = a =>
                {
                    float energy = 0f, dist = 0f;
                    for (int i = 0; i < a.lanes.Count; i++)
                    {
                        var l = a.lanes[i];
                        if (l.broken) continue;
                        string tag = (string)a.specs[i].tag;
                        float dy = l.Com().y - l.startCom.y;
                        if (tag == "passive") { Card.buoyancy = dy > 0.2f ? "floats" : dy < -0.2f ? "sinks" : "neutral"; continue; }
                        float v = Horizontal(l.Com(), l.startCom) / a.seconds;
                        if (tag == "under")
                        {
                            if (v > Card.swimSubmerged) { Card.swimSubmerged = v; Card.clips["swim"] = l.Clip(2f); }
                            if (v > 0.02f && Mathf.Abs(dy) < 0.5f * _t.size + 0.2f) Card.holdsDepth = true;
                        }
                        else Card.swimSurface = Mathf.Max(Card.swimSurface, v);
                        energy += l.work; dist += v * a.seconds;
                    }
                    Card.swimCostPerMetre = dist > 0.01f ? energy / dist : 0f;
                },
            });

            // ---- 148: fly (skipped at once if no amount of flat surface could carry the weight at 20 m/s) ----
            _stages.Add(new Stage
            {
                name = "fly", seconds = 5f,
                skip = () => _t.rooted || MaxLift() < _t.totalMass * 9.81f,
                lanes = () =>
                {
                    Card.flyTested = true;
                    var l = new List<LaneSpec>();
                    if (!Immobile)
                        for (int i = 0; i < 3; i++) l.Add(new LaneSpec { env = Air(), drive = RandomDrive(0.12f, 0.6f), tag = "takeoff" });
                    // Launched along its nose at the speed its flat surfaces would carry it at (as a glider leaps or dives off).
                    float vLaunch = Mathf.Clamp(Mathf.Sqrt(2f * _t.totalMass * 9.81f / (TrialEnv.AirDensity * 0.6f * Mathf.Max(1e-4f, FlatArea()))), 1f, 30f);
                    foreach (float pitch in new[] { 0f, 6f, 12f, 24f })   // nose down by this much
                    {
                        var rot = Quaternion.AngleAxis(pitch, Vector3.right);
                        l.Add(new LaneSpec { env = new TrialEnv { airDrag = true, ground = false }, drive = DriveGenome.Pose(Dofs, Parts, _rng, 0.3f), height = 20f, rotation = rot, launch = rot * Vector3.forward * vLaunch, tag = "glide" });
                    }
                    if (!Immobile)
                        for (int i = 0; i < 2; i++) l.Add(new LaneSpec { env = Air(), drive = RandomDrive(0.1f, 0.5f), height = 6f, tag = "hover" });
                    return l;
                },
                finish = a =>
                {
                    float energy = 0f, dist = 0f;
                    for (int i = 0; i < a.lanes.Count; i++)
                    {
                        var l = a.lanes[i];
                        if (l.broken) continue;
                        string tag = (string)a.specs[i].tag;
                        if (tag == "takeoff" && l.tookOff && l.maxHeightGain > 0.5f + _t.size && l.Lowest() > 0.2f)
                        {
                            Card.canTakeOff = true;
                            float v = Horizontal(l.Com(), l.startCom) / a.seconds;
                            if (v >= Card.flySpeed) { Card.flySpeed = v; Card.clips["flap"] = l.Clip(1f); }
                            energy += l.work; dist += v * a.seconds;
                        }
                        if (tag == "glide")
                        {
                            // Measured once it has picked up speed (after the first 1.5 s), and only while it is still in the air.
                            if (l.snapTime < 0f) continue;
                            // Height lost counting speed as height (v^2 / 2g), so swooping up and down doesn't count as gliding.
                            float g2 = 2f * 9.81f, eNow = l.Com().y + l.ComVelocity().sqrMagnitude / g2, eThen = l.snapCom.y + l.snapVel.sqrMagnitude / g2;
                            float drop = Mathf.Max(0.05f, eThen - eNow);
                            float ratio = Horizontal(l.Com(), l.snapCom) / drop;
                            if (ratio > Card.glideRatio) { Card.glideRatio = ratio; Card.clips["glide"] = l.Clip(0f); }
                        }
                        if (tag == "hover" && Mathf.Abs(l.Com().y - l.startCom.y) < 1f && l.minLowest > 0.5f)
                        { Card.canHover = true; Card.clips["hover"] = l.Clip(1f); }
                    }
                    Card.flyCostPerMetre = dist > 0.01f ? energy / dist : 0f;
                },
            });

            // ---- 149: jump ----
            _stages.Add(new Stage
            {
                name = "jump", seconds = 2f, skip = () => Immobile,
                lanes = () =>
                {
                    var l = new List<LaneSpec>();
                    for (int i = 0; i < 6; i++)
                    {
                        var d = DriveGenome.Pose(Dofs, Parts, _rng, 1f);
                        d.impulse = true;
                        l.Add(new LaneSpec { env = new TrialEnv { trackLowest = true }, drive = d });
                    }
                    return l;
                },
                finish = a =>
                {
                    foreach (var l in a.lanes)
                    {
                        if (l.broken) continue;
                        bool airborne = l.tookOff || l.maxHeightGain > 0.02f + 0.05f * _t.size;
                        if (!airborne) continue;
                        if (l.maxHeightGain > Card.jumpHeight) { Card.jumpHeight = l.maxHeightGain; Card.clips["jump"] = l.Clip(0f); Card.jumpLandingSpeed = l.maxSpeed; }
                        Card.jumpDistance = Mathf.Max(Card.jumpDistance, Horizontal(l.Com(), l.startCom));
                    }
                    Card.jumpLandingSafe = Card.jumpLandingSpeed < _vSafe;
                },
            });

            // ---- 154: senses (ranges from organs and tissue; search speed from a turning trial) ----
            _stages.Add(new Stage
            {
                name = "search", seconds = 3f, skip = () => Immobile,
                lanes = () => { var l = new List<LaneSpec>(); for (int i = 0; i < 3; i++) l.Add(new LaneSpec { drive = i == 0 ? Seeded() : RandomDrive(), trackSection = _t.mouthSection }); return l; },
                finish = a =>
                {
                    float best = 0f; int bi = -1;
                    for (int i = 0; i < a.lanes.Count; i++)
                    {
                        var l = a.lanes[i];
                        if (l.broken) continue;
                        float rate = Mathf.Abs(l.yaw) / a.seconds;
                        if (rate > best) { best = rate; bi = i; }
                    }
                    _scan = best;
                    if (bi >= 0) Card.clips["search"] = a.lanes[bi].Clip(0f);
                    TrackReach(a);
                },
            });

            // ---- 155: attacks, one per damage source ----
            _stages.Add(new Stage
            {
                name = "attack", seconds = 2f, skip = () => Immobile,
                lanes = () =>
                {
                    var l = new List<LaneSpec>();
                    foreach (int src in AttackSources())
                        for (int v = 0; v < 2; v++)
                        {
                            var d = RandomDrive(0.3f, 1.0f);
                            d.sharpness = 0.8f;
                            for (int k = 0; k < d.amp.Length; k++) d.amp[k] = Mathf.Max(0.6f, d.amp[k]);
                            l.Add(new LaneSpec { drive = d, trackSection = src, tag = src });
                        }
                    return l;
                },
                finish = a =>
                {
                    var bySource = new Dictionary<int, int>();
                    for (int i = 0; i < a.lanes.Count; i++)
                    {
                        if (a.lanes[i].broken) continue;
                        int src = (int)a.specs[i].tag;
                        if (!bySource.TryGetValue(src, out int b) || a.tipSpeed[i] > a.tipSpeed[b]) bySource[src] = i;
                    }
                    foreach (var kv in bySource)
                        Card.attacks.Add(MakeAttack(kv.Key, a.tipSpeed[kv.Value], a.tipReach[kv.Value], a.specs[kv.Value].drive.period));
                    TrackReach(a);
                    // Keep the clip of whichever turns out best (decided in Finish).
                    foreach (var kv in bySource) _attackClips[kv.Key] = a.lanes[kv.Value].Clip(0f);
                },
            });

            // ---- 151: carry (the best run with a load on its back) ----
            _stages.Add(new Stage
            {
                name = "carry", seconds = 3f, skip = () => Immobile || Card.run <= 0.005f,
                lanes = () =>
                {
                    var l = new List<LaneSpec>();
                    foreach (float k in new[] { 0.5f, 1f, 2f, 4f })
                        l.Add(new LaneSpec { env = new TrialEnv { payloadMass = k * _t.totalMass }, drive = _bestRun, tag = k });
                    return l;
                },
                finish = a =>
                {
                    for (int i = 0; i < a.lanes.Count; i++)
                    {
                        var l = a.lanes[i];
                        if (l.broken) continue;
                        float v = Horizontal(l.Com(), l.startCom) / a.seconds;
                        if (v >= 0.3f * Card.run) Card.carryMass = Mathf.Max(Card.carryMass, (float)a.specs[i].tag * _t.totalMass);
                    }
                },
            });

            // ---- 152: fall ----
            _stages.Add(new Stage
            {
                name = "fall", seconds = 4f, skip = () => _t.rooted,
                lanes = () =>
                {
                    var l = new List<LaneSpec>();
                    foreach (float h in FallHeights) l.Add(new LaneSpec { env = Air(), drive = DriveGenome.Limp(Dofs, Parts), height = h, tag = h });
                    return l;
                },
                finish = a =>
                {
                    Card.safeFall = 0f;
                    bool all = true;
                    for (int i = 0; i < a.lanes.Count; i++)
                    {
                        var l = a.lanes[i];
                        float h = (float)a.specs[i].tag;
                        float v = l.firstContactSpeed >= 0f ? l.firstContactSpeed : l.maxSpeed;
                        if (!l.broken && v < _vSafe) Card.safeFall = Mathf.Max(Card.safeFall, h);
                        else all = false;
                    }
                    if (all) Card.safeFall = float.PositiveInfinity;
                },
                doneEarly = a => a.lanes.TrueForAll(l => l.broken || l.firstContactSpeed >= 0f),
            });

            // ---- 153: righting ----
            _stages.Add(new Stage
            {
                name = "righting", seconds = 3f, skip = () => Immobile,
                lanes = () =>
                {
                    var l = new List<LaneSpec>();
                    for (int i = 0; i < 3; i++) l.Add(new LaneSpec { drive = i == 0 ? Seeded() : RandomDrive(), rotation = Quaternion.AngleAxis(180f, Vector3.forward) });
                    return l;
                },
                finish = a =>
                {
                    foreach (var l in a.lanes)
                        if (!l.broken && Vector3.Dot(l.RootRotation * Vector3.up, Vector3.up) > 0.5f) { Card.rightsItself = true; Card.clips["righting"] = l.Clip(0f); break; }
                },
                doneEarly = a => a.lanes.Exists(l => !l.broken && Vector3.Dot(l.RootRotation * Vector3.up, Vector3.up) > 0.8f),
            });
        }

        static TrialEnv Air() => new TrialEnv { airDrag = true, trackLowest = true };
        static readonly float[] FallHeights = { 1f, 3f, 10f, 30f };   // a body safe from 30 m has reached its top falling speed: any fall
        float _scan;
        readonly Dictionary<int, AbilityClip> _attackClips = new Dictionary<int, AbilityClip>();

        float HangTime(RigInstance l) => Mathf.Min(l.time, 5f) * 0.5f;

        void TrackReach(StageRun a)
        {
            foreach (var l in a.lanes)
            {
                if (l.broken) continue;
                Card.reachHeight = Mathf.Max(Card.reachHeight, l.maxMouthHeight);
                Card.reachForward = Mathf.Max(Card.reachForward, l.maxMouthReach);
                Card.eyeHeight = Mathf.Max(Card.eyeHeight, l.maxEyeHeight);
            }
        }

        /// <summary>Area of the wide faces of all flat sections (m2).</summary>
        float FlatArea()
        {
            float area = 0f;
            foreach (var s in _t.graph.sections)
                if (s.shape != SectionShape.Blob && s.aspect > 1.5f)
                    area += 2f * (s.shape == SectionShape.Cone ? s.r0 * 0.5f : 0.5f * (s.r0 + s.r1)) * s.aspect * s.Length;
            return area;
        }

        /// <summary>Most lift all the flat (and round) surfaces could make at 20 m/s, face on.</summary>
        float MaxLift()
        {
            float area = 0f;
            foreach (var s in _t.graph.sections)
            {
                if (s.shape == SectionShape.Blob) continue;
                float r = s.shape == SectionShape.Cone ? s.r0 * 0.5f : 0.5f * (s.r0 + s.r1);
                area += 2f * r * Mathf.Max(1f, s.aspect) * s.Length;
            }
            return 0.5f * TrialEnv.AirDensity * 400f * 1.2f * area;
        }

        /// <summary>Sections that can strike: the surface that takes things in, every cone (a point of tissue), and the free tips of jointed chains.</summary>
        List<int> AttackSources()
        {
            var g = _t.graph;
            var list = new List<int>();
            if (_t.mouthSection >= 0) list.Add(_t.mouthSection);
            for (int i = 0; i < g.sections.Count && list.Count < 3; i++)
                if (g.sections[i].shape == SectionShape.Cone && !list.Contains(i)) list.Add(i);
            for (int i = g.sections.Count - 1; i >= 0 && list.Count < 3; i--)
            {
                bool leaf = true;
                foreach (int c in g.Children(i)) { leaf = false; break; }
                if (!leaf || list.Contains(i) || g.sections[i].shape != SectionShape.Tube) continue;
                if (_t.partOf[i] != 0) list.Add(i);   // on a part that a joint moves
            }
            return list;
        }

        AttackAbility MakeAttack(int si, float tipSpeed, float reach, float period)
        {
            var g = _t.graph;
            var s = g.sections[si];
            int p = _t.partOf[si];
            // Springs in the moving part add speed (what a tongue or a mantis strike would use).
            float elastic = 0f, partMass = _t.partMass[p];
            foreach (int k in _t.partSections[p])
            {
                float inner = 0f;
                foreach (var l in g.sections[k].layers)
                {
                    BodyMeasure.Shell(g.sections[k], g.sections[k].Length, inner, l.outer, out float lv, out _);
                    elastic += g.tissues[l.tissue].elasticStorage * lv * l.fill * l.cover * g.tissues[l.tissue].density;
                    inner = l.outer;
                }
            }
            float v = tipSpeed + Mathf.Sqrt(2f * elastic / Mathf.Max(1e-4f, partMass));
            float energy = 0.5f * partMass * v * v;
            var outer = g.Outer(s);
            float hardness = outer.hardness, sharp;
            DamageType type;
            string name;
            if (si == _t.mouthSection)
            {
                sharp = 0.3f;   // (mouth types are gone, Phase 20: the shape of the part decides; a surface is a large point)
                foreach (var l in s.layers) if (g.tissues[l.tissue].type == TissueType.Gut) hardness = Mathf.Max(hardness, g.tissues[l.tissue].hardness);
                type = DamageTypes.ForPoint(sharp);
                name = $"attack (section {si})";
            }
            else if (s.shape == SectionShape.Cone)
            {
                sharp = Mathf.Clamp01(1f - s.r0 / Mathf.Max(1e-4f, s.Length));
                type = DamageTypes.ForPoint(sharp);
                name = $"attack (section {si})";
            }
            else { sharp = 0.2f; type = DamageType.Bludgeoning; name = $"attack (section {si})"; }
            float damage = energy * hardness / (hardness + 2f) * (0.5f + sharp);
            // Holding: the strongest joint behind the striking part, against the weight at the reach.
            float torque = 0f; int chainJoints = 0; float chainR = 0f;
            foreach (var j in _t.joints) if (j.part == p || IsAncestorPart(j.part, p)) { torque = Mathf.Max(torque, j.torque); chainJoints++; chainR += g.sections[j.section].MaxRadius; }
            float hold = torque / (9.81f * Mathf.Max(0.05f, reach)) * Mathf.Clamp01(outer.grip + sharp);
            // Long chains can wrap and squeeze (holding attacks): torque along the chain over its thickness.
            float squeeze = chainJoints >= 3 ? torque * chainJoints / Mathf.Max(0.01f, chainR / chainJoints) * 0.001f : 0f;
            return new AttackAbility
            {
                source = name, section = si, damage = damage, reach = reach, speed = v, cooldown = Mathf.Max(0.2f, period), energy = energy,
                holdMass = hold, holdDamagePerSecond = squeeze, type = type,
            };
        }

        bool IsAncestorPart(int jointPart, int p)
        {
            // Is jointPart on the chain from part p back to the root?
            int si = _t.partRoot[p];
            while (si >= 0)
            {
                if (_t.partOf[si] == jointPart) return true;
                si = _t.graph.sections[si].parent;
            }
            return false;
        }

        // ---------------- Finishing: things worked out from the body, then the best attack ----------------

        void Finish()
        {
            var g = _t.graph;
            var st = _t.stats;
            // 151: crush mass. Each section that carries real weight resists a press by its layers' strength over its side area.
            // Each rigid part that carries real weight resists the press with its layers' strength over its side area.
            float crush = float.MaxValue;
            for (int p = 0; p < _t.Parts; p++)
            {
                if (_t.partMass[p] < 0.1f * _t.totalMass) continue;
                float force = 0f;
                foreach (int i in _t.partSections[p])
                {
                    var s = g.sections[i];
                    float inner = 0f, stress = 0f;
                    foreach (var l in s.layers)
                    {
                        var tis = g.tissues[l.tissue];
                        stress += (l.outer - inner) * l.fill * 2e5f * tis.hardness * Mathf.Sqrt(Mathf.Max(0.01f, tis.toughness) / 5f);
                        inner = l.outer;
                    }
                    float side = s.shape == SectionShape.Blob ? Mathf.PI * s.r0 * s.r0 : 2f * s.MaxRadius * Mathf.Max(s.Length, s.MaxRadius);
                    force += stress * side;
                }
                crush = Mathf.Min(crush, force / 9.81f);
            }
            Card.crushMass = crush == float.MaxValue ? 0f : crush;
            if (_t.rooted) Card.safeFall = 0f;

            // 154: senses. Phase 20 (step 192): sight only, from tissue that senses light on the surface. More of it sees further; it
            // sees widest when that tissue is spread over the body rather than on one section.
            const float SightBase = 12f;
            if (st.sightArea > 0f)
            {
                float effect = Mathf.Min(3f, 0.3f + 0.7f * Mathf.Sqrt(st.sightArea / BodyConvert.FounderSight));
                float horizon = Card.eyeHeight > 0f ? Mathf.Clamp(Mathf.Sqrt(Card.eyeHeight / 0.3f), 0.5f, 2f) : 1f;
                float spreadShare = 0f;   // how much of the seeing surface is off its main section
                if (st.sightSection >= 0)
                {
                    float main = 0f; var ms = g.sections[st.sightSection];
                    BodyMeasure.Shell(ms, ms.Length, 0f, 1f, out _, out float ma);
                    main = ma * g.Outer(ms).GetSense(Organism.Sense.Light);
                    spreadShare = Mathf.Clamp01(1f - main / st.sightArea);
                }
                Card.senses.Add(new SenseAbility { sense = Organism.Sense.Light, range = SightBase * effect * (1.25f - 0.5f * spreadShare) * horizon, fieldOfView = 100f + 230f * spreadShare, scanSpeed = _scan });
            }

            // 155: a body slam from running, and a bite for a mouth that can't move (it eats what comes to it).
            if (Card.run > 0f)
            {
                var o = g.Outer(g.sections[0]);
                float e = 0.5f * _t.totalMass * Card.run * Card.run;
                Card.attacks.Add(new AttackAbility { source = "attack (whole body)", section = 0, damage = e * o.hardness / (o.hardness + 2f) * 0.5f, reach = 0.5f * _t.size, speed = Card.run, cooldown = 1f, energy = e, type = DamageType.Bludgeoning });
            }
            if (Immobile && _t.mouthSection >= 0 && st.canEat)
                Card.attacks.Add(MakeAttack(_t.mouthSection, 0.3f, 0.5f * g.sections[_t.mouthSection].MaxRadius + 0.05f, 1f));
            float best = 0f;
            for (int i = 0; i < Card.attacks.Count; i++)
                if (Card.attacks[i].DamagePerSecond > best) { best = Card.attacks[i].DamagePerSecond; Card.bestAttack = i; }
            var ba = Card.Best;
            if (ba != null && _attackClips.TryGetValue(ba.section, out var clip)) Card.clips["attack"] = clip;

            // 156: reach without moving (the body as it stands), if no trial moved it higher.
            if (_t.mouthSection >= 0)
            {
                var m = g.sections[_t.mouthSection];
                Card.reachHeight = Mathf.Max(Card.reachHeight, Mathf.Max(m.b.y, m.a.y) - _t.lowest);
                var h = m.b; h.y = 0f;
                Card.reachForward = Mathf.Max(Card.reachForward, h.magnitude);
            }
            if (_t.eyeSection >= 0) Card.eyeHeight = Mathf.Max(Card.eyeHeight, g.sections[_t.eyeSection].b.y - _t.lowest);
        }
    }
}
