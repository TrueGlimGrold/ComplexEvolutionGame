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
        /// <summary>Phase 26: the hit's two scores (the higher is its type and damage), and how long its clip takes to land the first hit.</summary>
        public float blunt, sharp, duration;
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
        /// <summary>Step 227, the bite trial: bites a second on the hanging ball, and kg a day its intake would take from tissue as soft as
        /// the ball's (0 = not measured: it has no intake or never bit it).</summary>
        public float bitesPerSecond, biteKgPerDay;
        /// <summary>Steps 228-231: blunt and sharp tolerance, the wounded body and the crush mass (null = not run).</summary>
        public ToleranceResult tolerance;
        /// <summary>Step 229c: the card of its wounded body (every trial run again on it); null until measured, or when its
        /// wounded body is the whole one (nothing crushed or cut off at half the hits to death).</summary>
        [NonSerialized] public AbilityCard wounded;
        /// <summary>This card is a wounded card (measured on a wounded body): it never gets a wounded card of its own.</summary>
        [NonSerialized] public bool isWounded;
        /// <summary>Step 240: the best running movement its trials found (the network's weights), kept so it, or a child, can go on learning from it.</summary>
        public DriveGenome bestDrive;
        /// <summary>Step 227a, the grip trial: how hard (N) it must be pulled to come out of the ground (its weight plus what its gripping
        /// tissue in the ground holds), and how hard it can hold another body (its strongest hold at its reach).</summary>
        public float anchor, hold;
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
        public AbilityCard ScaledTo(float massRatio) => ScaledTo(massRatio, true);

        AbilityCard ScaledTo(float massRatio, bool withWounded)
        {
            var c = (AbilityCard)MemberwiseClone();
            float m = Mathf.Clamp(massRatio, 0.01f, 100f), l = Mathf.Pow(m, 1f / 3f);
            c.reachHeight *= l; c.reachForward *= l; c.eyeHeight *= l;
            c.jumpHeight *= l; c.jumpDistance *= l;
            if (!float.IsInfinity(c.safeFall)) c.safeFall *= l;
            c.crushMass *= m; c.carryMass *= m;
            c.biteKgPerDay *= Mathf.Pow(m, 2f / 3f);
            c.anchor *= m; c.hold *= m;
            if (c.tolerance != null)
            {
                var tr = c.tolerance.MemberwiseCloneShallow();
                tr.bluntHealth *= m; tr.sharpHealth *= m; tr.crushMass *= m;
                c.tolerance = tr;
            }
            c.runCostPerMetre *= m; c.walkCostPerMetre *= m; c.climbCostPerMetre *= m; c.swimCostPerMetre *= m; c.flyCostPerMetre *= m;
            c.wounded = withWounded && wounded != null && wounded != this ? wounded.ScaledTo(massRatio, false) : null;   // (one level: a wounded card has no wounded card)
            c.key = 0;   // not a measured card: never stored or shared as one
            return c;
        }
        /// <summary>
        /// Step 239: another round of trials only replaces what it beat. Each speed (with its clip) and each reach is kept from
        /// whichever round did better; the best attack, the bite and the hold likewise; the rest (what the body is, not what it
        /// learned: its tolerance, crush mass, buoyancy) comes from the new round. Returns the merged card and what improved.
        /// </summary>
        public static AbilityCard Better(AbilityCard old, AbilityCard neu, out List<string> improved)
        {
            improved = new List<string>();
            if (old == null) { improved.Add("everything (first round)"); return neu; }
            if (neu == null) return old;
            var c = (AbilityCard)neu.MemberwiseClone();
            c.clips = new Dictionary<string, AbilityClip>(neu.clips);
            c.climb = (float[])neu.climb.Clone();
            var imp = improved;
            void Keep(string name, float o, float n, Action useOld, params string[] clips)
            {
                if (n > o + 1e-6f) { imp.Add($"{name} {o:0.###} -> {n:0.###}"); return; }
                useOld();
                foreach (var k in clips) { if (old.clips.TryGetValue(k, out var clip)) c.clips[k] = clip; else c.clips.Remove(k); }
            }
            Keep("run", old.run, neu.run, () => { c.run = old.run; c.runCostPerMetre = old.runCostPerMetre; c.bestDrive = old.bestDrive; }, "run");
            Keep("walk", old.walk, neu.walk, () => { c.walk = old.walk; c.walkCostPerMetre = old.walkCostPerMetre; }, "walk");
            for (int k = 0; k < c.climb.Length && k < old.climb.Length; k++)
            {
                int kk = k;
                Keep($"climb {c.climbAngles[k]}°", old.climb[k], neu.climb[k], () => c.climb[kk] = old.climb[kk], "climb" + c.climbAngles[k].ToString("0", CultureInfo.InvariantCulture));
            }
            Keep("steepest hold", old.steepestHold, neu.steepestHold, () => c.steepestHold = old.steepestHold);
            Keep("swim", Mathf.Max(old.swimSurface, old.swimSubmerged), Mathf.Max(neu.swimSurface, neu.swimSubmerged), () => { c.swimSurface = old.swimSurface; c.swimSubmerged = old.swimSubmerged; c.swimCostPerMetre = old.swimCostPerMetre; }, "swim");
            Keep("fly", old.flySpeed, neu.flySpeed, () => { c.flySpeed = old.flySpeed; c.canTakeOff = old.canTakeOff; c.flyCostPerMetre = old.flyCostPerMetre; }, "flap");
            Keep("glide", old.glideRatio, neu.glideRatio, () => c.glideRatio = old.glideRatio, "glide");
            Keep("jump", old.jumpHeight, neu.jumpHeight, () => { c.jumpHeight = old.jumpHeight; c.jumpDistance = old.jumpDistance; }, "jump");
            Keep("reach up", old.reachHeight, neu.reachHeight, () => c.reachHeight = old.reachHeight);
            Keep("reach out", old.reachForward, neu.reachForward, () => c.reachForward = old.reachForward);
            Keep("best attack", old.Best?.DamagePerSecond ?? 0f, neu.Best?.DamagePerSecond ?? 0f, () => { c.attacks = old.attacks; c.bestAttack = old.bestAttack; c.hold = old.hold; }, "attack");
            Keep("bite", old.biteKgPerDay, neu.biteKgPerDay, () => { c.biteKgPerDay = old.biteKgPerDay; c.bitesPerSecond = old.bitesPerSecond; });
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
            if (b != null) sb.Append($", best attack {b.source}: {F(b.damage)} {(b.type == DamageType.Piercing ? "sharp" : "blunt")} every {F(b.cooldown)} s, reach {F(b.reach)} m");
            if (biteKgPerDay > 0f) sb.Append($", bites {F(biteKgPerDay)} kg a day ({F(bitesPerSecond)} bites a second)");
            if (tolerance != null) sb.Append($", {tolerance.Describe()}");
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
        static TrialPhysics _shared;
        /// <summary>Phase 32 (step 267): the one physics world trials share when they run together (each in its own place).</summary>
        public static TrialPhysics Shared { get { if (_shared == null || !_shared.Alive) { _shared?.Dispose(); _shared = new TrialPhysics("Trials together"); Created++; } return _shared; } }
        /// <summary>How far apart the trials sharing the world are (m).</summary>
        public const float SlotSpacing = 600f;
        public static void Clear() { while (Pool.Count > 0) Pool.Pop().Dispose(); _shared?.Dispose(); _shared = null; }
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
        /// <summary>Phase 26: a ball hanging on a rope in front of the body (centre relative to the lane origin, radius 0 = none).</summary>
        public Vector3 targetCentre;
        public float targetRadius, targetMass;
        /// <summary>The ball falls freely (the tolerance trial's dropped ball) instead of hanging on a rope.</summary>
        public bool targetFree;
    }

    /// <summary>One hit on the hanging ball (step 225): which section struck, when, the impulse it gave and how fast it was moving.</summary>
    public struct HitRecord
    {
        public int section;
        public float time, impulse, speed, along;
    }

    /// <summary>One stage's lanes inside a wave's shared arena.</summary>
    public class StageRun
    {
        public int first;
        public List<LaneSpec> specs;
        public List<RigInstance> lanes;
        public float seconds, Time;
        public float[] tipSpeed, tipReach;
        public List<HitRecord>[] hits;

        public void Bind(RigTrialArena a) => lanes = a.lanes.GetRange(first, specs.Count);

        public void CopyTips(RigTrialArena a)
        {
            tipSpeed = new float[specs.Count]; tipReach = new float[specs.Count];
            Array.Copy(a.tipSpeed, first, tipSpeed, 0, specs.Count);
            Array.Copy(a.tipReach, first, tipReach, 0, specs.Count);
            hits = new List<HitRecord>[specs.Count];
            for (int i = 0; i < specs.Count; i++) hits[i] = a.hits[first + i];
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
        /// <summary>Phase 26: each lane's hanging ball (null = none) and the hits it took.</summary>
        public readonly Rigidbody[] targets;
        public readonly List<HitRecord>[] hits;
        readonly Vector3[] _targetVel;
        readonly int[] _contact;   // the section touching the ball now (-1 = none), so one swing counts as one hit
        /// <summary>Time spent inside the physics engine (the rest is muscles, fluids and tracking).</summary>
        public static long SimTicks, BuildTicks, DisposeTicks;

        /// <summary>Phase 32: its place in the shared trial world (-1: a world of its own).</summary>
        readonly int _slot = -1;
        public bool InShared => _slot >= 0;

        /// <summary>Designer 2026-12-16: this arena's physics step: the step over its substeps (a small body needs finer steps, or its
        /// contacts and joints overshoot each step and the trial reads the jitter as running).</summary>
        public readonly float step;
        public readonly int substeps;

        public RigTrialArena(RigTemplate t, List<LaneSpec> specs, float seconds, int slot = -1, int substeps = 1)
        {
            _t = t;
            this.specs = specs;
            this.seconds = seconds;
            _slot = slot;
            this.substeps = Mathf.Max(1, substeps);
            step = Dt / this.substeps;
            _physics = slot >= 0 ? TrialPhysicsPool.Shared : TrialPhysicsPool.Take();
            _flags = _physics.Separate ? HideFlags.None : HideFlags.HideAndDontSave;
            _root = new GameObject("Ability arena") { hideFlags = _flags };
            _physics.Adopt(_root);
            _root.transform.position = new Vector3(0f, -3000f, Mathf.Max(0, _slot) * TrialPhysicsPool.SlotSpacing);
            _ground = new PhysicsMaterial("ground") { staticFriction = 1f, dynamicFriction = 1f, bounciness = 0f };
            _spacing = Mathf.Max(4f, t.size * 4f + 2f);
            tipSpeed = new float[specs.Count]; tipReach = new float[specs.Count];
            targets = new Rigidbody[specs.Count]; hits = new List<HitRecord>[specs.Count]; _targetVel = new Vector3[specs.Count]; _contact = new int[specs.Count];
            for (int i = 0; i < specs.Count; i++) { hits[i] = new List<HitRecord>(); _contact[i] = -1; }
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
            BoxCollider groundBox = null;
            if (sp.env.ground)
            {
                var g = new GameObject("ground", typeof(BoxCollider)) { hideFlags = _flags };
                g.transform.SetParent(laneRoot.transform, false);
                g.transform.position = origin + new Vector3(0f, -0.5f, 0f);
                var box = g.GetComponent<BoxCollider>();
                box.size = new Vector3(_spacing * 0.9f, 1f, 400f);
                box.sharedMaterial = _ground;
                groundBox = box;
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
            if (sp.targetRadius > 0f) targets[i] = HangBall(laneRoot.transform, origin + sp.targetCentre, sp.targetRadius, sp.targetMass, sp.targetFree);
            if (targets[i] != null && !sp.targetFree && groundBox != null) Physics.IgnoreCollision(targets[i].GetComponent<Collider>(), groundBox);   // (a hanging ball passes through the ground)
            var inst = new RigInstance(t, sp.env, sp.drive, laneRoot.transform, origin, sp.rotation, lift, _ground, _flags, i);
            inst.recordEvery = RigInstance.RecordEvery * substeps;
            inst.checkEnergy = !sp.targetFree && float.IsInfinity(sp.env.waterLevel) && sp.launch == Vector3.zero && !sp.drive.impulse;
            if (sp.launch != Vector3.zero) { foreach (var rb in inst.parts) if (!rb.isKinematic) rb.linearVelocity = sp.launch; inst.Refresh(); }
            lanes.Add(inst);
            Physics.SyncTransforms();
        }

        /// <summary>
        /// Phase 26: a ball on a rope, hanging at rest with its centre at <paramref name="centre"/>. The rope (a limit, not a spring)
        /// is ten times the ball's size, so a hit swings it away instead of bouncing it back.
        /// </summary>
        Rigidbody HangBall(Transform parent, Vector3 centre, float radius, float mass, bool free = false)
        {
            var go = new GameObject("hanging ball", typeof(SphereCollider), typeof(Rigidbody)) { hideFlags = _flags };
            go.transform.SetParent(parent, false);
            go.transform.position = centre;
            go.GetComponent<SphereCollider>().radius = radius;
            go.GetComponent<SphereCollider>().sharedMaterial = _ground;
            var rb = go.GetComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.01f, mass);
            rb.linearDamping = 0f; rb.angularDamping = 0.05f;
            rb.interpolation = RigidbodyInterpolation.None;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            if (free) return rb;
            float rope = 10f * radius;
            var j = go.AddComponent<ConfigurableJoint>();
            j.autoConfigureConnectedAnchor = false;
            j.anchor = Vector3.zero;
            j.connectedAnchor = centre + Vector3.up * rope;
            j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Limited;
            j.linearLimit = new SoftJointLimit { limit = rope };
            return rb;
        }

        readonly Dictionary<int, float> _closing = new Dictionary<int, float>();

        /// <summary>
        /// Step 225: which section is touching the ball, and the push it gives: the ball's change of velocity along the line from
        /// the striking surface to its centre, times its mass, summed over one contact (one swing = one hit).
        /// </summary>
        void WatchBall(int i, RigInstance l)
        {
            var ball = targets[i];
            Vector3 c = ball.worldCenterOfMass;
            float rBall = specs[i].targetRadius;
            int best = -1; float bestGap = float.MaxValue, bestU = 0f; Vector3 bestP = c;
            var g = _t.graph;
            for (int si = 0; si < g.sections.Count; si++)
            {
                Vector3 a = l.SectionWorld(si, false), b = l.SectionWorld(si, true), ab = b - a;
                float u = ab.sqrMagnitude > 1e-10f ? Mathf.Clamp01(Vector3.Dot(c - a, ab) / ab.sqrMagnitude) : 0f;
                Vector3 p = a + ab * u;
                float gap = (c - p).magnitude - g.sections[si].RadiusAt(u) - rBall;
                if (gap < bestGap) { bestGap = gap; best = si; bestU = u; bestP = p; }
            }
            Vector3 n = c - bestP; n = n.sqrMagnitude > 1e-10f ? n.normalized : Vector3.forward;
            Vector3 v = ball.linearVelocity, dv = v - _targetVel[i];
            _targetVel[i] = v;
            float closing = best >= 0 ? Vector3.Dot(l.SectionPointVelocity(best, bestP) - v, n) : 0f;
            bool touching = best >= 0 && bestGap < 0.003f + 0.01f * _t.size && Time >= 0.05f;   // (touches while it settles are not hits)
            if (touching)
            {
                if (_contact[i] != best)
                {
                    _closing.TryGetValue(i, out float before);
                    hits[i].Add(new HitRecord { section = best, time = Time, speed = Mathf.Max(0f, Mathf.Max(before, closing)), along = bestU });
                    _contact[i] = best;
                }
                var h = hits[i][hits[i].Count - 1];
                h.impulse += ball.mass * Mathf.Max(0f, Vector3.Dot(dv, n));
                hits[i][hits[i].Count - 1] = h;
            }
            else _contact[i] = -1;
            _closing[i] = closing;
        }

        readonly List<GameObject> _laneRoots = new List<GameObject>();
        readonly Queue<int> _retired = new Queue<int>();

        /// <summary>Removes a finished lane's bodies, one lane per step (removing many at once would stall a frame).</summary>
        public void Retire(int lane) { lanes[lane].Freeze(); _retired.Enqueue(lane); }

        public void Step() { Before(); if (!InShared) SimulateOwn(); else SimulateShared(); After(); }

        /// <summary>Phase 32: steps the world the trials running together share (once for all of them).</summary>
        public static void SimulateShared()
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            TrialPhysicsPool.Shared.Simulate(Dt);
            SimTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        }

        /// <summary>Phase 32: steps the world it has to itself. Designer 2026-12-16: a body needing a finer step takes all its
        /// substeps here, so one trial step is always 0.01 s of its time (the muscles and the reading back run every substep).</summary>
        public void SimulateOwn()
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int k = 0; k < substeps; k++)
            {
                if (k > 0) foreach (var l in lanes) l.PreStep(step);
                _physics.Simulate(step);
                if (k < substeps - 1) AfterSubstep();
            }
            SimTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        }

        /// <summary>Phase 32: the work before a physics step (building, removing finished lanes, the muscles).</summary>
        public void Before()
        {
            while (!Built) BuildNext();
            if (_retired.Count > 0)
            {
                long td = System.Diagnostics.Stopwatch.GetTimestamp();
                int k = _retired.Dequeue();
                if (_laneRoots[k] != null) { UnityEngine.Object.DestroyImmediate(_laneRoots[k]); _laneRoots[k] = null; lanes[k].ReleaseMaterials(); }
                DisposeTicks += System.Diagnostics.Stopwatch.GetTimestamp() - td;
            }
            foreach (var l in lanes) l.PreStep(step);
        }

        /// <summary>Phase 32: the work after a physics step (reading the bodies back, tips, the balls).</summary>
        public void After() => AfterSubstep();

        void AfterSubstep()
        {
            for (int i = 0; i < lanes.Count; i++)
            {
                var l = lanes[i];
                l.PostStep(step);
                int ts = specs[i].trackSection;
                if (ts >= 0 && !l.broken && !l.frozen)
                {
                    var tip = l.SectionWorld(ts, true);
                    tipSpeed[i] = Mathf.Max(tipSpeed[i], l.SectionPointVelocity(ts, tip).magnitude);
                    var h = tip - l.startCom; h.y = 0f;
                    tipReach[i] = Mathf.Max(tipReach[i], h.magnitude);
                }
                if (targets[i] != null && !l.broken && !l.frozen) WatchBall(i, l);
            }
            Time += step;
        }

        public void Dispose()
        {
            long td = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
            foreach (var l in lanes) l.ReleaseMaterials();
            if (_ground != null) UnityEngine.Object.DestroyImmediate(_ground);
            DisposeTicks += System.Diagnostics.Stopwatch.GetTimestamp() - td;
            if (!InShared) TrialPhysicsPool.Give(_physics);   // (the shared world stays)
        }
    }

    /// <summary>
    /// The universal trial suite as one background trial (steps 144-158): a sequence of stages, each a few lanes of the same
    /// body in some world, stepped one physics step at a time by the <see cref="TrialQueue"/>. Order: movement first, then
    /// senses, then attacks, then the rest. Stages a body can't do are skipped at once and record 0.
    /// </summary>
    public sealed class AbilityTrial : IBatchedTrial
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
        /// <summary>Step 240: the movement to start from (what this body, or its parent, learned before); null = start afresh.</summary>
        public DriveGenome StartFrom;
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

        /// <summary>Step 232: each lane's ball in a stage (null where there is none), and the hits it has taken so far.</summary>
        public List<(Rigidbody ball, float radius, List<HitRecord> hits)> BallsOf(string stage)
        {
            var r = _active.Find(x => x.name == stage)?.run;
            if (r == null || _arena == null) return null;
            var l = new List<(Rigidbody, float, List<HitRecord>)>();
            for (int i = 0; i < r.specs.Count; i++)
            {
                int k = r.first + i;
                l.Add(k < _arena.targets.Length ? (_arena.targets[k], r.specs[i].targetRadius, _arena.hits[k]) : (null, 0f, null));
            }
            return l;
        }
        /// <summary>A hit scored as the attack trial scores it.</summary>
        public AttackAbility Score(HitRecord h) => ScoreHit(h);

        public RigTemplate Template => _t;

        // ---------------- ITrial ----------------

        public void Begin() { if (_wave < 0) NextWave(); }

        public void Step()
        {
            if (Done) return;
            if (!StepBefore()) return;
            if (_arena.InShared) RigTrialArena.SimulateShared(); else _arena.SimulateOwn();
            StepAfter();
        }

        /// <summary>Phase 32 (step 267): its place in the shared trial world when it runs beside others (-1: a world of its own).</summary>
        public int Slot { get => _slot; set => _slot = Substeps > 1 ? -1 : value; }   // (a finer step needs a world of its own)
        int _slot = -1;

        /// <summary>Designer 2026-12-16: physics steps per trial step. A small body needs a finer step: at one step its contacts and
        /// joints overshoot, and the trial read that jitter as running (a quarter-size founder "ran" 7 m/s, 36 lengths a second).
        /// The step shrinks with the square root of the body's size (a body's own time scale), with no limit.</summary>
        public int Substeps => ForceSubsteps > 0 ? ForceSubsteps : Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(SafeSize / Mathf.Max(1e-6f, _t.size)) - 1e-3f));
        /// <summary>The body size (m, across its bounds) that one 0.01 s step still measures truly.</summary>
        public static float SafeSize = 0.8f;
        /// <summary>Checks only: every trial at this many substeps (0: by size).</summary>
        public static int ForceSubsteps;
        string _what;

        /// <summary>Its work before a physics step; false when this step needed none (starting, building a lane, a new wave).</summary>
        public bool StepBefore()
        {
            if (Done) return false;
            _clock.Start();
            _stepWatch.Restart();
            _what = "step";
            bool physics = false;
            if (_wave < 0) { NextWave(); _what = "start"; }
            else if (_arena != null && !_arena.Built)
            {
                _what = "build lane " + _arena.lanes.Count;
                _arena.BuildNext();
                if (_arena.Built) foreach (var s in _active) s.run.Bind(_arena);
            }
            else if (_arena != null) { _arena.Before(); physics = true; }
            if (!physics) EndStep();
            else _clock.Stop();
            return physics;
        }

        public void StepAfter()
        {
            _clock.Start();
            _arena.After();
            Card.stepsRun++;
            bool all = true;
            foreach (var s in _active)
            {
                if (s.finished) continue;
                var r = s.run;
                r.Time = _arena.Time;
                if (r.Time >= r.seconds - 1e-4f || (s.doneEarly != null && r.Time > 0.2f && s.doneEarly(r)))
                {
                    _what = "finish " + s.name;
                    r.CopyTips(_arena);
                    s.finish(r);
                    s.finished = true;
                    Card.stageMs[s.name] = Math.Round(r.Time / RigTrialArena.Dt);   // steps it ran
                    for (int i = 0; i < r.specs.Count; i++) _arena.Retire(r.first + i);   // its bodies stop costing physics time
                }
                else all = false;
            }
            if (all) { _arena.Dispose(); _arena = null; NextWave(); _what = "next wave"; }
            EndStep();
        }

        public void SimulateShared() => RigTrialArena.SimulateShared();

        void EndStep()
        {
            double ms = _stepWatch.Elapsed.TotalMilliseconds;
            if (ms > MaxStepMs) { MaxStepMs = ms; MaxStepWhat = _what; }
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
                _arena = new RigTrialArena(_t, specs, longest, Slot, Substeps);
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
                lanes = () =>
                {
                    // Step 240: a body that has learned before (or whose parent has) starts from what it learned: that movement as it
                    // was, two small changes of it, and two new ones.
                    var l = new List<LaneSpec>();
                    bool from = StartFrom != null && StartFrom.amp != null && StartFrom.amp.Length == Dofs && StartFrom.gripStart != null && StartFrom.gripStart.Length == Parts;
                    for (int i = 0; i < 5; i++)
                        l.Add(new LaneSpec { drive = from && i == 0 ? StartFrom : from && i < 3 ? StartFrom.Mutated(_rng, 0.15f) : RandomDrive(), trackSection = _t.mouthSection });
                    return l;
                },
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
                        Card.bestDrive = _bestRun;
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

            // ---- 155 / 225-226: attacks, measured on a hanging ball ----
            _stages.Add(new Stage
            {
                name = "attack", seconds = 1.5f, skip = () => Immobile,
                lanes = () =>
                {
                    var l = new List<LaneSpec>();
                    foreach (int src in AttackSources())
                        foreach (var spot in BallSpots(src))
                            for (int v = 0; v < AttackPatterns; v++)
                            {
                                var d = v == 0 && _bestRun != null ? _bestRun.Mutated(_rng, 0.3f) : RandomDrive(0.3f, 1.0f);   // (one from its best movement, one new)
                                d.sharpness = 0.8f;
                                for (int k = 0; k < d.amp.Length; k++) { d.amp[k] = Mathf.Max(0.7f, d.amp[k]); d.bias[k] = 0f; }   // (a full swing, centred, so it reaches both sides)
                                l.Add(new LaneSpec { drive = d, trackSection = src, tag = src, targetCentre = spot, targetRadius = BallRadius(src), targetMass = _t.totalMass });
                            }
                    return l;
                },
                finish = a =>
                {
                    // Each source's best hit on the ball (any lane; only hits by that section itself) becomes its attack.
                    var best = new Dictionary<int, AttackAbility>();
                    var bestLane = new Dictionary<int, int>();
                    for (int i = 0; i < a.lanes.Count; i++)
                    {
                        if (a.lanes[i].broken) continue;
                        int src = (int)a.specs[i].tag;
                        var hits = a.hits[i];
                        int n = 0; float first = -1f, last = 0f;
                        AttackAbility top = null;
                        foreach (var h in hits)
                        {
                            if (h.section != src || h.impulse * h.speed <= 1e-6f) continue;   // (a touch that gives no push is not a hit)
                            n++; if (first < 0f) first = h.time; last = h.time;
                            var x = ScoreHit(h);
                            if (top == null || x.damage > top.damage) top = x;
                        }
                        if (top == null) continue;
                        top.section = src;
                        top.source = $"attack (section {src})";
                        // Its clip: one swing (from the start to the first hit), then hits every so often.
                        top.duration = first;
                        top.cooldown = n >= 2 ? Mathf.Max(0.2f, (last - first) / (n - 1)) : Mathf.Max(0.2f, a.specs[i].drive.period);
                        var c = a.specs[i].targetCentre; var com = _t.Com; com.y = 0f; c.y = 0f;
                        top.reach = Mathf.Max(0f, (c - com).magnitude - a.specs[i].targetRadius);
                        Hold(top, src);
                        if (!best.TryGetValue(src, out var had) || top.DamagePerSecond > had.DamagePerSecond) { best[src] = top; bestLane[src] = i; }
                    }
                    MeasureBite(a);
                    foreach (var kv in best)
                    {
                        Card.attacks.Add(kv.Value);
                        _attackClips[kv.Key] = a.lanes[bestLane[kv.Key]].Clip(0f);
                    }
                    TrackReach(a);
                },
            });

            // ---- 241: the idle pose. The body holds its designed pose with its muscles and settles on flat ground; where it comes
            // to rest is its idle animation, the pose every switch of animation passes through ----
            _stages.Add(new Stage
            {
                name = "idle", seconds = 1f,
                lanes = () => new List<LaneSpec> { new LaneSpec { drive = DriveGenome.Pose(Dofs, Parts, _rng, 0f) } },
                finish = a =>
                {
                    var l = a.lanes[0];
                    if (!l.broken) Card.clips["idle"] = l.Clip(0.6f);
                },
            });

            // ---- 228-231: tolerance. A 1 kg ball dropped from 1 m on each main section; the energy each section takes is measured ----
            _stages.Add(new Stage
            {
                name = "tolerance", seconds = 0.7f,
                lanes = () =>
                {
                    var l = new List<LaneSpec>();
                    var g = _t.graph;
                    float lift = LaneLift(), top = float.MinValue;
                    foreach (var s in g.sections) top = Mathf.Max(top, Mathf.Max(s.a.y, s.b.y) + s.MaxRadius);
                    var order = new List<int>();
                    for (int i = 0; i < g.sections.Count; i++) order.Add(i);
                    order.Sort((x, y) => _t.sectionMass[y].CompareTo(_t.sectionMass[x]));
                    for (int k = 0; k < order.Count && k < 4; k++)
                    {
                        var s = g.sections[order[k]];
                        var c = 0.5f * (s.a + s.b); c.y = top + lift + Tolerance.DropHeight + Tolerance.DropRadius;
                        var d = new DriveGenome { amp = new float[Dofs], bias = new float[Dofs], phase = new float[Dofs], gripStart = new float[Parts], gripLength = new float[Parts] };   // (it holds still)
                        l.Add(new LaneSpec { drive = d, tag = order[k], targetCentre = c, targetRadius = Tolerance.DropRadius, targetMass = Tolerance.DropMass, targetFree = true });
                    }
                    return l;
                },
                finish = a =>
                {
                    var shares = new List<float[]>();
                    for (int i = 0; i < a.lanes.Count; i++)
                    {
                        var sh = new float[_t.graph.sections.Count];
                        foreach (var h in a.hits[i]) sh[h.section] += 0.5f * h.impulse * h.speed;
                        float sum = 0f; foreach (var e in sh) sum += e;
                        if (sum > 0f) shares.Add(sh);
                    }
                    float height = 0f; foreach (var s in _t.graph.sections) height = Mathf.Max(height, Mathf.Max(s.a.y, s.b.y) + s.MaxRadius - _t.lowest);
                    Card.tolerance = Tolerance.From(_t.graph, shares, height, _t.rooted);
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

        /// <summary>Calibration of measured hits to this engine's damage (fixed by the moving founder: its best hit does what its old worked-out attack did; see AttackTrialTests).</summary>
        public static float HitDamageScale = 1.8f;
        /// <summary>The contact radius (m) at which a hit is as sharp as it is blunt: smaller points pierce, broader faces bludgeon.</summary>
        public const float SharpRadius = 0.02f;

        /// <summary>How far the body's lowest point is lifted (as the arena does for a body that isn't rooted).</summary>
        float LaneLift()
        {
            if (_t.rooted) return 0f;
            float low = float.MaxValue;
            foreach (var s in _t.graph.sections) low = Mathf.Min(low, s.a.y - s.MaxRadius, s.b.y - s.MaxRadius);
            return -low + 0.003f;
        }

        /// <summary>Step 231: the crush mass comes from the tolerance trial.</summary>
        public static bool MeasuredCrush = true;

        /// <summary>Swing patterns tried at each spot.</summary>
        public static int AttackPatterns = 3;

        float BallRadius(int src) => Mathf.Max(0.5f * _t.graph.sections[src].MaxRadius, 0.15f * _t.size, 0.01f);

        /// <summary>
        /// Step 225: where the ball hangs for one striking section: in front, at the height of its tip, where the tip could swing
        /// to (25 and 50 degrees to each side, just inside the circle the tip sweeps). Spots
        /// that touch the body at the start are left out.
        /// </summary>
        List<Vector3> BallSpots(int src)
        {
            var g = _t.graph;
            var list = new List<Vector3>();
            float lift = LaneLift(), rB = BallRadius(src);
            Vector3 com = _t.Com, tip = g.sections[src].b;
            Vector3 d = tip - com; d.y = 0f;
            float R = Mathf.Max(0.01f, d.magnitude), th0 = Mathf.Atan2(d.x, d.z);
            float y = tip.y + lift;   // (the ball passes through the ground: it hangs level with the tip, whatever its size)
            foreach (float deg in new[] { 25f, -25f, 50f, -50f })
            {
                float Rc = deg == 0f ? R + rB + 0.01f * _t.size : R + 0.7f * rB;
                float th = th0 + deg * Mathf.Deg2Rad;
                var c = new Vector3(com.x + Rc * Mathf.Sin(th), y, com.z + Rc * Mathf.Cos(th));
                bool clear = true;
                foreach (var s in g.sections)
                {
                    Vector3 a = s.a + Vector3.up * lift, ab = s.b - s.a;
                    float u = ab.sqrMagnitude > 1e-10f ? Mathf.Clamp01(Vector3.Dot(c - a, ab) / ab.sqrMagnitude) : 0f;
                    if ((c - (a + ab * u)).magnitude < s.RadiusAt(u) + rB + 0.002f) { clear = false; break; }
                }
                if (clear) list.Add(c);
            }
            return list;
        }

        /// <summary>
        /// Steps 225-226: one hit on the ball, scored. Its energy is the striking part's mass at the speed it struck the ball (plus
        /// any spring in the moving part, released in the strike). The hardness of the striking surface decides how much of it
        /// does harm; the radius of the surface where it struck decides how: a point (or a thin edge) puts it all into one spot
        /// and is sharp, a broad face spreads it and is blunt. Both are scored; the higher is the hit's type.
        /// </summary>
        AttackAbility ScoreHit(HitRecord h)
        {
            var g = _t.graph;
            int si = h.section, p = _t.partOf[si];
            var s = g.sections[si];
            float elastic = 0f;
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
            float energy = 0.5f * _t.partMass[p] * h.speed * h.speed + elastic;   // (the striking part's mass at the speed it struck the ball)
            float hardness = g.Outer(s).hardness;
            if (si == _t.mouthSection) foreach (var l in s.layers) if (g.tissues[l.tissue].type == TissueType.Gut) hardness = Mathf.Max(hardness, g.tissues[l.tissue].hardness);
            float rc = Mathf.Max(0.001f, s.RadiusAt(h.along) / (s.shape == SectionShape.Blob ? 1f : Mathf.Max(1f, s.aspect)));
            float harm = energy * hardness / (hardness + 2f) * HitDamageScale;
            float blunt = harm * Mathf.Min(1f, rc / SharpRadius), sharp = harm * Mathf.Min(4f, SharpRadius / rc) * 0.5f;
            var x = new AttackAbility
            {
                speed = h.speed, energy = energy, blunt = blunt, sharp = sharp,
                type = sharp > blunt ? DamageType.Piercing : DamageType.Bludgeoning, damage = Mathf.Max(blunt, sharp),
            };
            return x;
        }

        /// <summary>
        /// Step 227 / designer 2026-12-16: the trial's hits of the intake section on the ball give its bites a second (how often it takes
        /// a mouthful, for the animation). How much it takes in is not measured here: every tissue that takes things in (roots in
        /// the ground, a mouth above it) takes in by its surface, the same rate per m² (<see cref="Creatures.Soil.IntakePerArea"/>).
        /// </summary>
        void MeasureBite(StageRun a)
        {
            int m = _t.mouthSection;
            if (m < 0) return;
            float bestBites = 0f;
            for (int i = 0; i < a.lanes.Count; i++)
            {
                if (a.lanes[i].broken || (int)a.specs[i].tag != m) continue;
                int n = 0;
                foreach (var h in a.hits[i]) if (h.section == m && h.impulse * h.speed > 1e-6f) n++;
                bestBites = Mathf.Max(bestBites, n / Mathf.Max(0.1f, a.seconds));
            }
            Card.bitesPerSecond = bestBites;
        }

        /// <summary>Holding: the strongest joint behind the striking part, against the weight at the reach; long chains can squeeze.</summary>
        void Hold(AttackAbility x, int si)
        {
            var g = _t.graph;
            int p = _t.partOf[si];
            float sharpness = x.type == DamageType.Piercing ? 0.8f : 0.2f;
            float torque = 0f; int chainJoints = 0; float chainR = 0f;
            foreach (var j in _t.joints) if (j.part == p || IsAncestorPart(j.part, p)) { torque = Mathf.Max(torque, j.torque); chainJoints++; chainR += g.sections[j.section].MaxRadius; }
            x.holdMass = torque / (9.81f * Mathf.Max(0.05f, x.reach)) * Mathf.Clamp01(g.Outer(g.sections[si]).grip + sharpness);
            x.holdDamagePerSecond = chainJoints >= 3 ? torque * chainJoints / Mathf.Max(0.01f, chainR / chainJoints) * 0.001f : 0f;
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
            Card.crushMass = Card.tolerance != null && Card.tolerance.crushMass > 0f && MeasuredCrush ? Card.tolerance.crushMass : crush == float.MaxValue ? 0f : crush;   // (231: measured, when the tolerance trial ran)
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

            // 155: a bite for a mouth that can't move (it eats what comes to it). (Phase 26: no worked-out body slam: only hits on the ball count.)
            if (Immobile && _t.mouthSection >= 0 && st.canEat)
            {
                // (It can't swing, so it is scored as a part closing at 0.3 m/s on what touches it.)
                var x = ScoreHit(new HitRecord { section = _t.mouthSection, impulse = _t.sectionMass[_t.mouthSection] * 0.3f, speed = 0.3f, along = 1f });
                x.section = _t.mouthSection; x.source = $"attack (section {_t.mouthSection})"; x.reach = 0.5f * g.sections[_t.mouthSection].MaxRadius + 0.05f; x.cooldown = 1f;
                Hold(x, _t.mouthSection);
                Card.attacks.Add(x);
            }
            // 227a: the grip trial. Pulled out of the ground: each buried surface holds as its tissue grips (the adhesion the trial
            // physics uses: stress × grip² × (1 - slickness) × area), and its weight comes up with it. Holding another body: its
            // strongest hold (the joints behind a striking part, at its reach, through the grip of what strikes).
            {
                float anchor = _t.totalMass * 9.81f;
                foreach (var s in g.sections)
                {
                    float buried = BodyMeasure.BuriedShare(s);
                    if (buried < BodyMeasure.MinBuried) continue;
                    var o = g.Outer(s);
                    float side = (s.shape == SectionShape.Blob ? 4f * Mathf.PI * s.r0 * s.r0 : 2f * Mathf.PI * s.MaxRadius * s.Length) * buried;
                    anchor += TrialEnv.AdhesionStress * o.grip * o.grip * (1f - o.slickness) * side;
                }
                Card.anchor = anchor;
                float hold = 0f;
                foreach (var a in Card.attacks) hold = Mathf.Max(hold, a.holdMass * 9.81f);
                Card.hold = hold;
            }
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
