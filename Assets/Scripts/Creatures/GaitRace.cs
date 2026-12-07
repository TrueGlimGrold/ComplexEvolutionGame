using System;
using System.Collections.Generic;
using Evolution.Creatures.Trials;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Evolution.Creatures
{
    /// <summary>Result of one gait race: every variant's distance and the winner's recorded walk.</summary>
    public class RaceResult
    {
        public GaitGenome[] genomes;
        public float[] distances;
        public string[] notes;          // "fell over", "physics blew up", or null
        public int winnerIndex;
        public Gait winner;
    }

    /// <summary>
    /// A 10-second physics race. Each variant is the same body (one rigid capsule per segment, hinged at every joint)
    /// driven by a different <see cref="GaitGenome"/>. The muscle can only apply as much torque as its tensile strength
    /// and cross-section allow, the joint can only bend as far as the layers allow, and the skin's grip sets the
    /// friction while a segment is gripping. Whoever ends furthest forward wins, and its movement is recorded.
    ///
    /// Uses Unity physics in script-simulation mode, far away from the visible world, and cleans up after itself.
    /// Can be stepped a little each frame (to watch it) or run to the end at once.
    /// </summary>
    public class GaitRace : IDisposable
    {
        public const float StepSeconds = 0.01f;
        public const int RecordEvery = 2;
        public static readonly Vector3 HiddenOrigin = new Vector3(0f, -2000f, 0f);

        public readonly float seconds;
        public readonly GaitGenome[] genomes;
        public readonly CreatureBody body;
        public readonly Vector3 origin;
        public readonly float laneSpacing;
        public float Time { get; private set; }
        public bool Done => Time >= seconds - 1e-4f;
        public int Variants => _runners.Length;

        class Runner
        {
            public GaitGenome genome;
            public Rigidbody[] seg;
            public Collider[] col;
            public Vector3 lane;
            public float startZ;
            public bool broken;
            public string note;
            public float distance;
            public float work;            // joules of muscle work (positive and negative) so far
            public readonly List<Vector3> recPos = new List<Vector3>();
            public readonly List<Quaternion> recRot = new List<Quaternion>();
        }

        readonly Runner[] _runners;
        readonly GameObject _root;
        readonly PhysicsMaterial _grip, _slide, _groundMat;
        readonly TrialPhysics _physics;
        readonly HideFlags _flags;
        /// <summary>True when this race runs in its own physics scene (it can never touch the main world).</summary>
        public bool SeparatePhysics => _physics.Separate;
        readonly float[] _segLength, _segMass, _bend, _torque, _kp, _kd;
        /// <summary>Body segments, and all rigid parts (body segments then limb parts).</summary>
        readonly int _segments, _parts;
        readonly float _lift;
        PhysicsMaterial[] _partGrip;
        int _step;
        bool _disposed;

        /// <summary>Highest angular speed a muscle can drive a joint at (rad/s); torque falls off towards it.</summary>
        const float MaxJointSpeed = 6f;

        public GaitRace(CreatureBody body, IList<GaitGenome> variants, Vector3 origin, float seconds = 10f)
        {
            this.body = body;
            this.seconds = seconds;
            this.origin = origin;
            genomes = new GaitGenome[variants.Count];
            for (int i = 0; i < genomes.Length; i++) genomes[i] = variants[i];

            float R = body.plan.radius, L = body.plan.length;
            _segments = body.boneZ.Length;
            _parts = body.PartCount;
            _segLength = new float[_parts];
            _segMass = new float[_parts];
            for (int s = 0; s < _segments; s++)
            {
                _segLength[s] = (s + 1 < _segments ? body.boneZ[s + 1] : L) - body.boneZ[s];
                // Plain bodies split their mass evenly (as always); shaped or layered bodies use each segment's real mass.
                _segMass[s] = Mathf.Max(0.05f, body.plan.IsPlain || body.segmentMass == null ? body.mass * _segLength[s] / L : body.segmentMass[s]);
            }
            for (int p = _segments; p < _parts; p++)
            {
                var lp = body.limbParts[p - _segments];
                _segLength[p] = lp.length;
                _segMass[p] = Mathf.Max(0.02f, lp.mass);
            }
            // Legs that reach below the body: start standing on them.
            _lift = body.standHeight > 0f ? body.standHeight + 0.005f : 0f;
            int joints = _parts - 1;
            _bend = new float[joints]; _torque = new float[joints]; _kp = new float[joints]; _kd = new float[joints];
            for (int j = 0; j < joints; j++)
            {
                if (j + 1 < _segments)
                {
                    _bend[j] = body.jointBend[j];
                    _torque[j] = body.jointTorque[j];
                    float inertia = Mathf.Min(_segMass[j] * _segLength[j] * _segLength[j], _segMass[j + 1] * _segLength[j + 1] * _segLength[j + 1]) / 3f;
                    _kp[j] = _torque[j] / 0.2f;                                  // full force at ~11 degrees of error
                    _kd[j] = 1.4f * Mathf.Sqrt(_kp[j] * Mathf.Max(1e-3f, inertia)); // about critically damped
                }
                else
                {
                    // A limb joint turns a light part: keep the controller stiff enough to hold, but stable at this time step.
                    var lp = body.limbParts[j + 1 - _segments];
                    _bend[j] = lp.bend;
                    _torque[j] = lp.torque;
                    float inertia = Mathf.Max(1e-5f, _segMass[j + 1] * lp.length * lp.length / 3f);
                    _kp[j] = Mathf.Min(_torque[j] / 0.2f, inertia * 2500f);
                    _kd[j] = Mathf.Min(1.4f * Mathf.Sqrt(_kp[j] * inertia), inertia / StepSeconds * 0.8f);
                }
            }

            _physics = new TrialPhysics("Gait race");
            _flags = _physics.Separate ? HideFlags.None : HideFlags.HideAndDontSave;

            _root = new GameObject("Gait race") { hideFlags = _flags };
            _physics.Adopt(_root);
            _root.transform.position = origin;
            float muGrip = 0.15f + 1.5f * body.skin.grip;   // skin gripping the ground
            const float muSlide = 0.08f;                     // skin sliding (bristles/scales laid flat)
            _grip = new PhysicsMaterial("Grip") { staticFriction = muGrip, dynamicFriction = muGrip, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Multiply, bounceCombine = PhysicsMaterialCombine.Minimum };
            _slide = new PhysicsMaterial("Slide") { staticFriction = muSlide, dynamicFriction = muSlide, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Multiply, bounceCombine = PhysicsMaterialCombine.Minimum };
            _groundMat = new PhysicsMaterial("Ground") { staticFriction = 1f, dynamicFriction = 1f, bounciness = 0f };
            // Gripping material per part: the skin's grip, more for clawed feet.
            _partGrip = new PhysicsMaterial[_parts];
            for (int p = 0; p < _parts; p++)
            {
                float bonus = p < _segments ? 1f : body.limbParts[p - _segments].gripBonus;
                _partGrip[p] = bonus <= 1f ? _grip
                    : new PhysicsMaterial("Claw grip") { staticFriction = muGrip * bonus, dynamicFriction = muGrip * bonus, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Multiply, bounceCombine = PhysicsMaterialCombine.Minimum };
            }

            laneSpacing = Mathf.Max(2.5f, R * 8f + 1f);
            int n = genomes.Length;
            var ground = new GameObject("Track", typeof(BoxCollider)) { hideFlags = _flags };
            ground.transform.SetParent(_root.transform, false);
            var box = ground.GetComponent<BoxCollider>();
            box.size = new Vector3(laneSpacing * n + 20f, 1f, 80f + L * 4f);
            box.center = new Vector3(laneSpacing * (n - 1) * 0.5f, -0.5f, 10f);
            box.sharedMaterial = _groundMat;

            _runners = new Runner[n];
            for (int i = 0; i < n; i++) _runners[i] = BuildRunner(i);
            Physics.SyncTransforms();
        }

        Runner BuildRunner(int index)
        {
            float R = body.plan.radius;
            var r = new Runner { genome = genomes[index], seg = new Rigidbody[_parts], col = new Collider[_parts], lane = new Vector3(index * laneSpacing, 0f, 0f) };
            int capacity = Mathf.CeilToInt(seconds / StepSeconds / RecordEvery + 2) * _parts;
            r.recPos.Capacity = capacity;
            r.recRot.Capacity = capacity;
            for (int s = 0; s < _segments; s++)
            {
                var go = new GameObject($"Variant {index + 1} segment {s + 1}") { hideFlags = _flags };
                go.transform.SetParent(_root.transform, false);
                go.transform.localPosition = r.lane + new Vector3(0f, R + _lift, body.boneZ[s]);
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = _segMass[s];
                rb.linearDamping = 0f;
                rb.angularDamping = 0.05f;
                rb.solverIterations = 12;
                // The joints only bend up and down, so the race is in the vertical plane: a round body would otherwise just roll over.
                rb.constraints = RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezeRotationY | RigidbodyConstraints.FreezeRotationZ;
                var cap = go.AddComponent<CapsuleCollider>();
                cap.direction = 2;
                cap.radius = (body.segmentRadius != null && s < body.segmentRadius.Length ? body.segmentRadius[s] : R) * 0.95f;
                cap.height = Mathf.Max(_segLength[s], 2f * cap.radius);
                cap.center = new Vector3(0f, 0f, _segLength[s] * 0.5f);
                cap.sharedMaterial = _slide;
                r.seg[s] = rb;
                r.col[s] = cap;
                if (s > 0)
                {
                    var hinge = go.AddComponent<HingeJoint>();
                    hinge.connectedBody = r.seg[s - 1];
                    hinge.anchor = Vector3.zero;
                    hinge.axis = Vector3.right;
                    hinge.useLimits = true;
                    float deg = _bend[s - 1] * Mathf.Rad2Deg;
                    hinge.limits = new JointLimits { min = -deg, max = deg };
                    hinge.enableCollision = false;
                }
            }
            // Limb parts: a rigid body at the joint at its base (unrotated, like the body segments, so it turns about the same
            // axis), with its capsule on a child pointing along the limb. Hinged to the part it hangs from.
            for (int p = _segments; p < _parts; p++)
            {
                var lp = body.limbParts[p - _segments];
                var go = new GameObject($"Variant {index + 1} limb part {p - _segments + 1}") { hideFlags = _flags };
                go.transform.SetParent(_root.transform, false);
                go.transform.localPosition = r.lane + lp.pivot + Vector3.up * _lift;
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = _segMass[p];
                rb.linearDamping = 0f;
                rb.angularDamping = 0.05f;
                rb.solverIterations = 20;
                // No constraints of its own: the hinge (about X) on a body that only turns about X keeps it in the race plane.
                // (Rotation locks on a body whose capsule is turned fight the hinge and blow the race up.)
                var shape = new GameObject("shape") { hideFlags = _flags };
                shape.transform.SetParent(go.transform, false);
                shape.transform.localRotation = lp.rotation;
                var cap = shape.AddComponent<CapsuleCollider>();
                cap.direction = 2;
                cap.radius = Mathf.Max(0.004f, 0.5f * (lp.radiusBase + lp.radiusTip) * 0.95f);
                float len = lp.length + (lp.tip ? lp.claw * 0.5f : 0f);
                cap.height = Mathf.Max(len, 2f * cap.radius);
                cap.center = new Vector3(0f, 0f, len * 0.5f);
                cap.sharedMaterial = _slide;
                r.seg[p] = rb;
                r.col[p] = cap;
                var hinge = go.AddComponent<HingeJoint>();
                hinge.connectedBody = r.seg[lp.parent];
                hinge.anchor = Vector3.zero;
                hinge.axis = Vector3.right;
                hinge.useLimits = true;
                float deg = lp.bend * Mathf.Rad2Deg;
                hinge.limits = new JointLimits { min = -deg, max = deg };
                hinge.enableCollision = false;
            }
            // Limbs don't collide with their own body or each other (they'd jam at the joints); only with the ground.
            for (int p = _segments; p < _parts; p++)
                for (int q = 0; q < p; q++)
                    Physics.IgnoreCollision(r.col[p], r.col[q]);
            r.startZ = Progress(r);
            return r;
        }

        /// <summary>How far forward the body's middle is (along +Z, the way it faces at the start).</summary>
        float Progress(Runner r)
        {
            Vector3 tail = r.seg[0].position;
            var last = r.seg[_segments - 1];
            Vector3 head = last.position + last.rotation * new Vector3(0f, 0f, _segLength[_segments - 1]);
            return (tail.z + head.z) * 0.5f;
        }

        public float Distance(int variant) => _runners[variant].distance;
        public bool Broken(int variant) => _runners[variant].broken;
        public Transform Segment(int variant, int segment) => _runners[variant].seg[segment].transform;
        public Vector3 LaneStart(int variant) => origin + _runners[variant].lane;

        public void StepOnce()
        {
            if (Done || _disposed) return;
            float cycleTime = Time;
            foreach (var r in _runners)
            {
                if (r.broken) continue;
                Drive(r, cycleTime);
            }
            _physics.Simulate(StepSeconds);
            Time += StepSeconds;
            _step++;
            bool record = _step % RecordEvery == 0;
            foreach (var r in _runners)
            {
                if (r.broken) continue;
                string sick = Unhealthy(r);
                if (sick != null) { Break(r, "physics blew up" + (_parts > _segments ? $" ({sick} at {Time:0.00} s)" : "")); continue; }
                r.distance = Progress(r) - r.startZ;
                if (record)
                    for (int s = 0; s < _parts; s++) { r.recPos.Add(r.seg[s].position); r.recRot.Add(r.seg[s].rotation); }
            }
        }

        public void Advance(float secondsToRun)
        {
            int steps = Mathf.RoundToInt(secondsToRun / StepSeconds);
            for (int i = 0; i < steps && !Done; i++) StepOnce();
        }

        void Drive(Runner r, float t)
        {
            var g = r.genome;
            float cycle = t / g.period;
            for (int j = 0; j < _segments - 1; j++)
            {
                Rigidbody rear = r.seg[j], front = r.seg[j + 1];
                Vector3 axis = rear.rotation * Vector3.right;
                float angle = Vector3.SignedAngle(rear.rotation * Vector3.forward, front.rotation * Vector3.forward, axis) * Mathf.Deg2Rad;
                float omega = Vector3.Dot(front.angularVelocity - rear.angularVelocity, axis);
                float target = g.JointTarget(j, cycle) * _bend[j];
                float tau = Mathf.Clamp(_kp[j] * (target - angle) - _kd[j] * omega, -_torque[j], _torque[j]);
                // Muscles are weaker the faster they contract (Hill): no force left at MaxJointSpeed.
                if (tau * omega > 0f) tau *= Mathf.Max(0f, 1f - Mathf.Abs(omega) / MaxJointSpeed);
                r.work += Mathf.Abs(tau * omega) * StepSeconds;
                front.AddTorque(axis * tau);
                rear.AddTorque(-axis * tau);
            }
            // Limb joints: every part only turns about X (it started unrotated), so its angle is read straight off its rotation.
            for (int j = _segments - 1; j < _parts - 1; j++)
            {
                Rigidbody child = r.seg[j + 1], parent = r.seg[body.limbParts[j + 1 - _segments].parent];
                float angle = Mathf.DeltaAngle(PitchDeg(parent.rotation), PitchDeg(child.rotation)) * Mathf.Deg2Rad;
                float omega = child.angularVelocity.x - parent.angularVelocity.x;
                float target = g.JointTarget(j, cycle) * _bend[j];
                float tau = Mathf.Clamp(_kp[j] * (target - angle) - _kd[j] * omega, -_torque[j], _torque[j]);
                if (tau * omega > 0f) tau *= Mathf.Max(0f, 1f - Mathf.Abs(omega) / MaxJointSpeed);
                r.work += Mathf.Abs(tau * omega) * StepSeconds;
                child.AddTorque(Vector3.right * tau);
                parent.AddTorque(-Vector3.right * tau);
            }
            for (int s = 0; s < _parts; s++)
            {
                var mat = g.Gripping(s, cycle) ? _partGrip[s] : _slide;
                if (r.col[s].sharedMaterial != mat) r.col[s].sharedMaterial = mat;
            }
        }

        /// <summary>Rotation about X (degrees) of a rotation that only turns about X.</summary>
        static float PitchDeg(Quaternion q) => 2f * Mathf.Atan2(q.x, q.w) * Mathf.Rad2Deg;

        /// <summary>null if every part is sane, otherwise which part went wrong and how.</summary>
        string Unhealthy(Runner r)
        {
            for (int i = 0; i < r.seg.Length; i++)
            {
                var rb = r.seg[i];
                Vector3 p = rb.position - origin - r.lane;
                string part = null;
                bool nan = float.IsNaN(p.x), far = p.sqrMagnitude > 1e4f, fast = rb.linearVelocity.sqrMagnitude > 2500f;
                if (!nan && !far && !fast) continue;
                part = i < _segments ? $"segment {i + 1}" : $"limb part {i - _segments + 1}";
                if (nan) return part + " NaN";
                if (far) return part + " flew away";
                return $"{part} at {rb.linearVelocity.magnitude:0} m/s";
            }
            return null;
        }

        static void Break(Runner r, string note)
        {
            r.broken = true;
            r.note = note;
            r.distance = 0f;
            foreach (var rb in r.seg) rb.isKinematic = true;
        }

        /// <summary>Runs whatever is left, picks the winner and turns its recording into a looping animation.</summary>
        public RaceResult Finish()
        {
            while (!Done) StepOnce();
            var res = new RaceResult { genomes = genomes, distances = new float[_runners.Length], notes = new string[_runners.Length], winnerIndex = -1 };
            float best = float.MinValue;
            for (int i = 0; i < _runners.Length; i++)
            {
                var r = _runners[i];
                // A walk that ends upside down can't be replayed as a walk.
                if (!r.broken && Vector3.Dot(r.seg[0].rotation * Vector3.up, Vector3.up) < 0f) { r.note = "fell over"; r.distance = 0f; }
                res.distances[i] = r.distance;
                res.notes[i] = r.note;
                if (!r.broken && r.note == null && r.distance > best) { best = r.distance; res.winnerIndex = i; }
            }
            if (res.winnerIndex < 0) res.winnerIndex = 0;
            var w = _runners[res.winnerIndex];
            if (w.recPos.Count >= _parts * 4)
            {
                res.winner = Gait.FromRecording(genomes[res.winnerIndex], w.recPos, w.recRot, _parts, StepSeconds * RecordEvery,
                                                Time, res.distances[res.winnerIndex], origin.y, _segLength, body.plan.length, _segments);
                res.winner.variantDistances = res.distances;
                res.winner.workPerMetre = w.work / Mathf.Max(0.05f, res.distances[res.winnerIndex]);
            }
            return res;
        }

        // ---------------- Recordings (used by other trials, e.g. the attack trial) ----------------

        /// <summary>Seconds between recorded frames.</summary>
        public const float RecordDt = StepSeconds * RecordEvery;
        public int Parts => _parts;
        public int RecordedFrames(int variant) => _runners[variant].recPos.Count / _parts;
        public Vector3 RecordedPosition(int variant, int frame, int part) => _runners[variant].recPos[frame * _parts + part];
        public Quaternion RecordedRotation(int variant, int frame, int part) => _runners[variant].recRot[frame * _parts + part];
        /// <summary>Mass of a rigid part as raced (kg).</summary>
        public float PartMass(int part) => _segMass[part];
        public float WorkDone(int variant) => _runners[variant].work;
        /// <summary>True if the variant broke or ended upside down.</summary>
        public bool Failed(int variant) => _runners[variant].broken || Vector3.Dot(_runners[variant].seg[0].rotation * Vector3.up, Vector3.up) < 0f;

        /// <summary>The recorded movement of one variant as a looping animation (null if too short).</summary>
        public Gait RecordingAsGait(int variant)
        {
            var r = _runners[variant];
            if (r.recPos.Count < _parts * 4) return null;
            return Gait.FromRecording(genomes[variant], r.recPos, r.recRot, _parts, RecordDt, Time, r.distance, origin.y, _segLength, body.plan.length, _segments);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Kill(_root);
            Kill(_grip); Kill(_slide); Kill(_groundMat);
            if (_partGrip != null) foreach (var m in _partGrip) if (m != _grip) Kill(m);
            _physics.Dispose();
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }
    }

    /// <summary>Runs gait races without showing them.</summary>
    public static class GaitLab
    {
        public const int Variants = 10;
        public const float RaceSeconds = 10f;

        public static RaceResult Race(CreatureBody body, IList<GaitGenome> variants)
        {
            if (body.jointBend.Length == 0) return null;
            using (var race = new GaitRace(body, variants, GaitRace.HiddenOrigin, RaceSeconds)) return race.Finish();
        }

        /// <summary>First race for a brand-new kind of body: ten random walking patterns.</summary>
        public static List<GaitGenome> FreshVariants(int joints, System.Random rng)
        {
            var list = new List<GaitGenome>();
            for (int i = 0; i < Variants; i++) list.Add(GaitGenome.Random(joints, rng));
            return list;
        }

        /// <summary>
        /// The current walk (variant 1, so it has to be beaten fairly) plus nine challengers:
        /// mostly small and large tweaks of it, and a couple of completely new ideas.
        /// </summary>
        public static List<GaitGenome> Challengers(GaitGenome current, int joints, System.Random rng)
        {
            var baseline = current != null ? current.Resized(joints, rng) : GaitGenome.Random(joints, rng);
            var list = new List<GaitGenome> { baseline };
            for (int i = 1; i < Variants; i++)
            {
                if (i >= Variants - 2) list.Add(GaitGenome.Random(joints, rng));
                else list.Add(baseline.Mutated(rng, i <= 4 ? 0.12f : 0.3f));
            }
            return list;
        }
    }
}
