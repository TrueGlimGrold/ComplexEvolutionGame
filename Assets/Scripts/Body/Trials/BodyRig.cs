using System;
using System.Collections.Generic;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Body.Trials
{
    /// <summary>One joint of a rig: the part it moves, the part it hangs from, and the axes the muscles turn it about.</summary>
    public class RigJoint
    {
        public int section, part, parentPart;
        public JointKind kind;
        /// <summary>Axes in body space (= the parent part's frame at rest): one for a hinge, two swing axes otherwise.</summary>
        public Vector3[] axes;
        public float bend, torque, kp, kd;
    }

    /// <summary>A run of straight, fused sections of one part, handled as one shape by physics, drag and sticking.</summary>
    public class RigSeg
    {
        public int part;
        public SectionShape shape;
        public Vector3 a, b;                 // body space
        public float r, rMax, aspect = 1f, outerFill = 1f, volume, hardness, grip;
        public Vector3 flatNormal = Vector3.up;
        public readonly List<int> sections = new List<int>();
    }

    /// <summary>
    /// Everything a trial needs to build a body in physics, worked out once per body (roadmap Phase 15): sections grouped
    /// into rigid parts (fused links make one part, joints split them), each part's mass and grip, the joints with their bend
    /// limits and muscle strength, and the degrees of freedom a controller drives.
    /// </summary>
    public partial class RigTemplate
    {
        public BodyGraph graph;
        public BodyStats stats;
        public int[] partOf;                 // section -> part
        public List<int>[] partSections;
        public int[] partRoot;               // the section that starts each part (its pivot is the part's origin)
        public Vector3[] partPivot;          // body space
        public float[] partMass, partGrip, sectionMass, sectionVolume;
        public Vector3[] partCom;            // relative to the pivot
        public RigJoint[] joints;
        /// <summary>The part each part hangs from (-1 for the root): the skeleton. A parent always comes before its children.</summary>
        public int[] partParent;
        public List<RigSeg> segs;
        public int Dofs;
        public int mouthSection = -1, eyeSection = -1;
        public float totalMass, size, lowest;
        public bool rooted;
        /// <summary>Joules of stored elastic energy in tissue crossing the joints (springs for jumps and fast reaches).</summary>
        public float elasticEnergy;

        public int Parts => partRoot.Length;
        /// <summary>Centre of mass in body space.</summary>
        public Vector3 Com { get { Vector3 c = Vector3.zero; float m = 0f; for (int p = 0; p < Parts; p++) { c += (partPivot[p] + partCom[p]) * partMass[p]; m += partMass[p]; } return m > 0f ? c / m : Vector3.zero; } }
        public bool CanMove => !rooted && Dofs > 0 && stats.poweredJoints > 0;

        public const float MaxJointSpeed = 8f;


        public static RigTemplate From(BodyGraph g)
        {
            g.Reattach();   // the skeleton rule: no section starts away from its parent
            var st = BodyMeasure.Measure(g);
            var t = new RigTemplate { graph = g, stats = st, rooted = st.rooted };
            int n = g.sections.Count;
            t.partOf = new int[n];
            t.sectionMass = new float[n];
            t.sectionVolume = new float[n];
            var roots = new List<int>();
            for (int i = 0; i < n; i++)
            {
                var s = g.sections[i];
                if (s.parent < 0 || s.joint.IsJoint) { t.partOf[i] = roots.Count; roots.Add(i); }
                else t.partOf[i] = t.partOf[s.parent];
                // Section mass from its layers (as BodyMeasure counts them).
                float inner = 0f, m = 0f, v = 0f;
                foreach (var l in s.layers)
                {
                    BodyMeasure.Shell(s, s.Length, inner, l.outer, out float lv, out _);
                    lv *= l.fill * l.cover;
                    m += lv * g.tissues[l.tissue].density;
                    var lt = g.tissues[l.tissue];
                    v += lv * lt.density / Mathf.Max(1f, lt.EffectiveDensity);   // gas spaces (buoyancy) displace extra water
                    inner = l.outer;
                }
                t.sectionMass[i] = m; t.sectionVolume[i] = v;
            }
            // Merge straight runs of fused tubes into segments (a worm's slices between two joints become one capsule).
            t.segs = new List<RigSeg>();
            var segOf = new int[n];
            for (int i = 0; i < n; i++)
            {
                var s = g.sections[i];
                var o = g.Outer(s);
                if (s.parent >= 0 && !s.joint.IsJoint && s.shape == SectionShape.Tube && s.attach >= 0.99f)
                {
                    var sg0 = t.segs[segOf[s.parent]];
                    if (sg0.shape == SectionShape.Tube && sg0.b == g.sections[s.parent].b && Mathf.Abs(sg0.aspect - s.aspect) < 0.05f
                        && Vector3.Angle(sg0.b - sg0.a, s.b - s.a) < 12f && Mathf.Abs(o.hardness - sg0.hardness) < 0.5f && Mathf.Abs(o.grip - sg0.grip) < 0.1f)
                    {
                        float l0 = (sg0.b - sg0.a).magnitude, l1 = s.Length;
                        sg0.r = (sg0.r * l0 + 0.5f * (s.r0 + s.r1) * l1) / Mathf.Max(1e-6f, l0 + l1);
                        sg0.rMax = Mathf.Max(sg0.rMax, s.MaxRadius);
                        sg0.b = s.b; sg0.volume += t.sectionVolume[i]; sg0.sections.Add(i);
                        segOf[i] = segOf[s.parent];
                        continue;
                    }
                }
                var sg = new RigSeg
                {
                    part = t.partOf[i], shape = s.shape, a = s.a, b = s.b, r = s.shape == SectionShape.Blob ? s.r0 : 0.5f * (s.r0 + s.r1),
                    rMax = s.shape == SectionShape.Blob ? s.r0 : s.MaxRadius, aspect = s.aspect, outerFill = s.layers[s.layers.Count - 1].fill,
                    volume = t.sectionVolume[i], hardness = o.hardness, grip = o.grip * (1f - o.slickness),
                };
                var nrm = s.flatNormal - Vector3.Dot(s.flatNormal, s.Direction) * s.Direction;
                sg.flatNormal = nrm.sqrMagnitude > 1e-4f ? nrm.normalized : Vector3.Cross(s.Direction, Vector3.right).normalized;
                if (sg.flatNormal.sqrMagnitude < 1e-4f) sg.flatNormal = Vector3.up;
                sg.sections.Add(i);
                segOf[i] = t.segs.Count;
                t.segs.Add(sg);
            }

            int np = roots.Count;
            t.partRoot = roots.ToArray();
            t.partSections = new List<int>[np];
            t.partPivot = new Vector3[np]; t.partMass = new float[np]; t.partGrip = new float[np]; t.partCom = new Vector3[np];
            for (int p = 0; p < np; p++) { t.partSections[p] = new List<int>(); t.partPivot[p] = g.sections[roots[p]].a; }
            var gripArea = new float[np];
            for (int i = 0; i < n; i++)
            {
                int p = t.partOf[i];
                var s = g.sections[i];
                t.partSections[p].Add(i);
                t.partMass[p] += t.sectionMass[i];
                t.partCom[p] += t.sectionMass[i] * (Center(s) - t.partPivot[p]);
                var outer = g.Outer(s);
                BodyMeasure.Shell(s, s.Length, 0f, 1f, out _, out float area);
                // A hard cone at the tip of a part is a claw: it digs in.
                float grip = outer.grip * (1f - outer.slickness);
                if (s.shape == SectionShape.Cone && outer.hardness >= 4f) grip = Mathf.Max(grip, 0.9f);
                t.partGrip[p] += grip * area; gripArea[p] += area;
            }
            float maxMass = 0f;
            for (int p = 0; p < np; p++)
            {
                if (t.partMass[p] > 0f) t.partCom[p] /= t.partMass[p];
                t.partGrip[p] = gripArea[p] > 0f ? t.partGrip[p] / gripArea[p] : 0f;
                maxMass = Mathf.Max(maxMass, t.partMass[p]);
                t.totalMass += t.partMass[p];
            }
            // Very light parts next to heavy ones make the solver jitter: give each at least 1/200 of the heaviest.
            for (int p = 0; p < np; p++) t.partMass[p] = Mathf.Max(t.partMass[p], maxMass / 200f, 1e-4f);

            // Joints and their degrees of freedom.
            var joints = new List<RigJoint>();
            for (int p = 1; p < np; p++)
            {
                int si = roots[p];
                var s = g.sections[si];
                var dir = s.Direction;
                var e1 = Vector3.Cross(dir, Vector3.up);
                if (e1.sqrMagnitude < 1e-4f) e1 = Vector3.Cross(dir, Vector3.right);
                e1.Normalize();
                var e2 = Vector3.Cross(dir, e1).normalized;
                Vector3[] axes;
                if (s.joint.kind == JointKind.Hinge)
                {
                    var ax = s.joint.axis - Vector3.Dot(s.joint.axis, dir) * dir;
                    axes = new[] { ax.sqrMagnitude > 1e-4f ? ax.normalized : e1 };
                }
                else axes = new[] { e1, e2 };
                float bend = Mathf.Max(0.02f, st.jointBend[si]);
                if (s.joint.kind == JointKind.Flexible) bend = Mathf.Min(bend, 25f * Mathf.Deg2Rad);
                float torque = s.joint.limp ? 0f : st.jointTorque[si];   // (229b: a crushed joint drives nothing)
                // Controller gains as the gait race has them: full force at ~11 degrees off, about critically damped.
                int pp = t.partOf[s.parent];
                float li = PartInertia(t, p), lp = PartInertia(t, pp);
                float inertia = Mathf.Max(1e-6f, Mathf.Min(li, lp));
                float kp = Mathf.Min(torque / 0.2f, inertia * 2500f);
                float kd = Mathf.Min(1.4f * Mathf.Sqrt(Mathf.Max(0f, kp) * inertia), inertia / 0.01f * 0.8f);
                joints.Add(new RigJoint { section = si, part = p, parentPart = pp, kind = s.joint.kind, axes = axes, bend = bend, torque = torque, kp = kp, kd = kd });
                t.Dofs += axes.Length;
                // Stored elastic energy in the tissue crossing this joint.
                float inner = 0f;
                foreach (var l in s.layers)
                {
                    BodyMeasure.Shell(s, s.Length, inner, l.outer, out float lv, out _);
                    t.elasticEnergy += g.tissues[l.tissue].elasticStorage * lv * l.fill * l.cover * g.tissues[l.tissue].density;
                    inner = l.outer;
                }
            }
            t.joints = joints.ToArray();
            t.partParent = new int[np];
            for (int p = 0; p < np; p++) t.partParent[p] = -1;
            foreach (var j in t.joints) t.partParent[j.part] = j.parentPart;

            // Phase 20: the surface that takes things in, and the one that sees (tissue traits, not organs).
            t.mouthSection = st.intakeSection;
            t.eyeSection = st.sightSection;
            // Size and lowest point.
            Vector3 lo = Vector3.one * float.MaxValue, hi = Vector3.one * float.MinValue;
            foreach (var s in g.sections)
            {
                float r = s.MaxRadius;
                lo = Vector3.Min(lo, Vector3.Min(s.a, s.b) - Vector3.one * r);
                hi = Vector3.Max(hi, Vector3.Max(s.a, s.b) + Vector3.one * r);
            }
            t.size = Mathf.Max(1e-5f, (hi - lo).magnitude);
            t.lowest = lo.y;
            return t;
        }

        static float PartInertia(RigTemplate t, int p)
        {
            float I = 0f;
            foreach (int i in t.partSections[p])
            {
                var s = t.graph.sections[i];
                float L = Mathf.Max(s.Length, s.MaxRadius);
                I += t.sectionMass[i] * (L * L / 3f + (Center(s) - t.partPivot[p]).sqrMagnitude);
            }
            return Mathf.Max(I, 1e-7f);
        }

        public static Vector3 Center(Section s) => s.shape == SectionShape.Blob ? s.b : 0.5f * (s.a + s.b);

        /// <summary>A hash of what physics depends on, so identical bodies share their ability card.</summary>
        public ulong Key()
        {
            var genome = BodyGenome.Of(graph);
            var x = genome.genes.Clone();
            // Brain genes and names don't change what the body can physically do.
            return x.Hash();
        }
    }

    /// <summary>
    /// A movement pattern for any rig: every degree of freedom follows a wave (amplitude, bias, phase), every part grips
    /// for part of each cycle. With <see cref="impulse"/> it crouches, then snaps to the opposite pose at once (jumps).
    /// </summary>
    [Serializable]
    public class DriveGenome
    {
        public float period = 1f, sharpness = 0.3f;
        public float[] amp, bias, phase, gripStart, gripLength;
        public bool impulse;
        public bool limp;
        public Vector3 jumpDirection = new Vector3(0f, 1f, 1f);

        public static DriveGenome Random(int dofs, int parts, System.Random rng, float minPeriod = 0.4f, float maxPeriod = 2.5f)
        {
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var d = new DriveGenome
            {
                period = R(minPeriod, maxPeriod), sharpness = R(0f, 1f),
                amp = new float[dofs], bias = new float[dofs], phase = new float[dofs], gripStart = new float[parts], gripLength = new float[parts],
            };
            for (int i = 0; i < dofs; i++) { d.amp[i] = R(0.2f, 1f); d.bias[i] = R(-0.4f, 0.4f); d.phase[i] = R(0f, 1f); }
            for (int p = 0; p < parts; p++) { d.gripStart[p] = R(0f, 1f); d.gripLength[p] = R(0.2f, 0.8f); }
            return d;
        }

        public static DriveGenome Pose(int dofs, int parts, System.Random rng, float strength)
        {
            var d = Random(dofs, parts, rng);
            for (int i = 0; i < dofs; i++) { d.amp[i] = 0f; d.bias[i] = ((float)rng.NextDouble() * 2f - 1f) * strength; }
            for (int p = 0; p < parts; p++) { d.gripStart[p] = 0f; d.gripLength[p] = 1f; }
            return d;
        }

        public static DriveGenome Limp(int dofs, int parts) => new DriveGenome
        {
            limp = true, amp = new float[dofs], bias = new float[dofs], phase = new float[dofs], gripStart = new float[parts], gripLength = new float[parts],
        };

        public DriveGenome Mutated(System.Random rng, float k)
        {
            float G() => (float)(rng.NextDouble() * 2.0 - 1.0) * k;
            var d = (DriveGenome)MemberwiseClone();
            d.amp = (float[])amp.Clone(); d.bias = (float[])bias.Clone(); d.phase = (float[])phase.Clone();
            d.gripStart = (float[])gripStart.Clone(); d.gripLength = (float[])gripLength.Clone();
            d.period = Mathf.Clamp(period * (1f + G()), 0.2f, 4f);
            for (int i = 0; i < amp.Length; i++) { d.amp[i] = Mathf.Clamp01(amp[i] + G()); d.bias[i] = Mathf.Clamp(bias[i] + G(), -1f, 1f); d.phase[i] = Mathf.Repeat(phase[i] + G(), 1f); }
            for (int p = 0; p < gripStart.Length; p++) { d.gripStart[p] = Mathf.Repeat(gripStart[p] + G(), 1f); d.gripLength[p] = Mathf.Clamp01(gripLength[p] + G()); }
            return d;
        }

        /// <summary>Target of degree of freedom i, as a fraction of its limit, at time t.</summary>
        public float Target(int i, float t)
        {
            if (impulse)
            {
                // Crouch for 0.4 s, then snap the other way and hold.
                return t < 0.4f ? -bias[i] : Mathf.Clamp(bias[i] * 1.5f, -1f, 1f);
            }
            float x = Mathf.Sin(2f * Mathf.PI * (t / period + phase[i]));
            float k = 0.5f + 6f * sharpness;
            float w = (float)(Math.Tanh(k * x) / Math.Tanh(k));
            return Mathf.Clamp(bias[i] + amp[i] * w, -1f, 1f);
        }

        public bool Gripping(int part, float t) => impulse ? t < 0.4f : Mathf.Repeat(t / period - gripStart[part], 1f) < gripLength[part];
    }

    /// <summary>A surface the body can stick to (adhesion from grip tissue): a plane or a cylinder.</summary>
    public struct StickSurface
    {
        public bool cylinder;
        public Vector3 point, normalOrAxis;
        public float radius, slickness;
    }

    /// <summary>The world one lane of a trial runs in.</summary>
    public class TrialEnv
    {
        public Vector3 gravity = new Vector3(0f, -9.81f, 0f);
        public bool ground = true;
        public float groundSlickness;
        /// <summary>Water fills everything below this height (local to the lane).</summary>
        public float waterLevel = float.NegativeInfinity;
        public List<StickSurface> surfaces = new List<StickSurface>();
        public bool adhesion = true;
        /// <summary>Air drag matters (flying, falling). Off on the ground, where it is negligible and costs time.</summary>
        public bool airDrag;
        /// <summary>Track the lowest point every step (falls, take-offs, jumps).</summary>
        public bool trackLowest;
        public float payloadMass;

        public const float AirDensity = 1.2f, WaterDensity = 1000f;
        /// <summary>Pa of sticking stress per (grip)² of surface pressed on (calibrated: a 100 kg worm can't hang on a wall, a 10 g one can).</summary>
        public const float AdhesionStress = 1500f;

        public TrialEnv Clone()
        {
            var e = (TrialEnv)MemberwiseClone();
            e.surfaces = new List<StickSurface>(surfaces);
            return e;
        }
    }

    /// <summary>One body in one lane: rigid parts, joints, the forces of its environment, and what it did.</summary>
    public partial class RigInstance
    {
        public readonly RigTemplate t;
        public readonly TrialEnv env;
        public readonly DriveGenome drive;
        public readonly Rigidbody[] parts;
        readonly Collider[][] _colliders;
        readonly PhysicsMaterial[] _gripMat;
        readonly PhysicsMaterial _slideMat;
        readonly Vector3[] _secA, _secB;   // per section, in its part's frame
        public readonly Vector3 origin;           // lane origin (world)
        public readonly Quaternion startRotation;
        public bool broken, frozen;
        /// <summary>Stops this body (its stage is over): it no longer costs physics time.</summary>
        public void Freeze() { if (frozen) return; frozen = true; for (int p = 0; p < parts.Length; p++) { parts[p].isKinematic = true; _kin[p] = true; } }
        /// <summary>Frees this body's friction materials (the physics engine holds only so many).</summary>
        public void ReleaseMaterials()
        {
            if (_slideMat != null) UnityEngine.Object.DestroyImmediate(_slideMat);
            if (_gripMat != null) foreach (var m in _gripMat) if (m != null) UnityEngine.Object.DestroyImmediate(m);
        }
        public string note;
        public float work, time;
        /// <summary>Step 235: whether the energy rule applies (off where something outside the body hits it, as the dropped ball does,
        /// or where water lifts it).</summary>
        public bool checkEnergy = true;
        float _ke0, _pe0, _comPath, _velPath; Vector3 _lastCom; int _gapsAtCheck;
        /// <summary>Step 235: tries thrown out for gaining energy, how many while a joint was pulled back together, and the last cause.</summary>
        public static int EnergyBreaks, EnergyBreaksAtJoints; public static string LastEnergyBreak;
        public Vector3 startCom;
        // Tracking (filled while running).
        public float maxHeightGain, maxMouthHeight, maxMouthReach, maxEyeHeight, minLowest = float.MaxValue, maxSpeed;
        public float firstContactSpeed = -1f, landingSpeed;
        public float yaw, lastYaw;
        public bool tookOff;
        /// <summary>Centre of mass at <see cref="SnapAt"/> seconds (for rates measured after a start-up).</summary>
        public Vector3 snapCom, snapVel; public float snapTime = -1f;
        public const float SnapAt = 1.5f;
        public readonly List<Vector3> recPos = new List<Vector3>();
        public readonly List<Quaternion> recRot = new List<Quaternion>();
        public const int RecordEvery = 2;
        /// <summary>Steps between recorded frames: <see cref="RecordEvery"/> times its arena's substeps, so a clip keeps its pace.</summary>
        public int recordEvery = RecordEvery;
        int _step;

        public RigInstance(RigTemplate t, TrialEnv env, DriveGenome drive, Transform root, Vector3 origin, Quaternion rotation, Vector3 lift,
                           PhysicsMaterial groundMat, HideFlags flags, int laneIndex)
        {
            this.t = t; this.env = env; this.drive = drive; this.origin = origin; startRotation = rotation;
            int np = t.Parts;
            parts = new Rigidbody[np];
            _colliders = new Collider[np][];
            int ns = t.graph.sections.Count;
            _secA = new Vector3[ns]; _secB = new Vector3[ns];
            const float muSlide = 0.08f;
            _slideMat = new PhysicsMaterial("slide") { staticFriction = muSlide, dynamicFriction = muSlide, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Multiply, bounceCombine = PhysicsMaterialCombine.Minimum };
            _gripMat = new PhysicsMaterial[np];
            var all = new List<Collider>();
            for (int p = 0; p < np; p++)
            {
                float mu = (0.15f + 1.5f * t.partGrip[p]) * (1f - env.groundSlickness);
                _gripMat[p] = new PhysicsMaterial("grip") { staticFriction = mu, dynamicFriction = mu, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Multiply, bounceCombine = PhysicsMaterialCombine.Minimum };
                var go = new GameObject($"lane {laneIndex} part {p}") { hideFlags = flags };
                go.transform.SetParent(root, false);
                go.transform.position = origin + rotation * t.partPivot[p] + lift;
                go.transform.rotation = rotation;
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = t.partMass[p] + (p == 0 ? env.payloadMass : 0f);
                rb.useGravity = false;
                rb.linearDamping = 0f;
                rb.angularDamping = 0.05f;
                rb.solverIterations = 20;
                rb.solverVelocityIterations = 4;
                rb.maxAngularVelocity = 60f;
                var cols = new List<Collider>();
                foreach (int si in t.partSections[p])
                {
                    var s = t.graph.sections[si];
                    _secA[si] = s.a - t.partPivot[p];
                    _secB[si] = s.b - t.partPivot[p];
                }
                // Physics, drag and sticking work on merged segments (a run of straight fused sections is one capsule).
                for (int k = 0; k < t.segs.Count; k++)
                {
                    var sg = t.segs[k];
                    if (sg.part != p) continue;
                    var col = MakeCollider(go, sg, sg.a - t.partPivot[p], sg.b - t.partPivot[p], flags);
                    if (col != null) { col.sharedMaterial = _slideMat; cols.Add(col); all.Add(col); }
                }
                _colliders[p] = cols.ToArray();
                if (cols.Count > 0)
                {
                    rb.automaticCenterOfMass = false;
                    rb.centerOfMass = t.partCom[p];
                }
                else
                {
                    rb.automaticCenterOfMass = false;
                    rb.centerOfMass = t.partCom[p];
                    rb.automaticInertiaTensor = false;
                    rb.inertiaTensor = Vector3.one * Mathf.Max(1e-6f, rb.mass * 0.01f * t.size * t.size);
                }
                parts[p] = rb;
            }
            // Joints.
            foreach (var j in t.joints)
            {
                var rb = parts[j.part];
                var cj = rb.gameObject.AddComponent<ConfigurableJoint>();
                cj.connectedBody = parts[j.parentPart];
                cj.anchor = Vector3.zero;
                cj.xMotion = cj.yMotion = cj.zMotion = ConfigurableJointMotion.Locked;
                float deg = j.bend * Mathf.Rad2Deg;
                var s = t.graph.sections[j.section];
                if (j.kind == JointKind.Hinge)
                {
                    cj.axis = j.axes[0];
                    cj.secondaryAxis = s.Direction;
                    cj.angularXMotion = ConfigurableJointMotion.Limited;
                    cj.angularYMotion = cj.angularZMotion = ConfigurableJointMotion.Locked;
                    cj.lowAngularXLimit = new SoftJointLimit { limit = -Mathf.Min(deg, 177f) };
                    cj.highAngularXLimit = new SoftJointLimit { limit = Mathf.Min(deg, 177f) };
                }
                else
                {
                    cj.axis = s.Direction;          // twist (locked, or slightly free when flexible)
                    cj.secondaryAxis = j.axes[0];
                    cj.angularXMotion = j.kind == JointKind.Flexible ? ConfigurableJointMotion.Limited : ConfigurableJointMotion.Locked;
                    cj.lowAngularXLimit = new SoftJointLimit { limit = -10f };
                    cj.highAngularXLimit = new SoftJointLimit { limit = 10f };
                    cj.angularYMotion = cj.angularZMotion = ConfigurableJointMotion.Limited;
                    cj.angularYLimit = new SoftJointLimit { limit = Mathf.Min(deg, 177f) };
                    cj.angularZLimit = new SoftJointLimit { limit = Mathf.Min(deg, 177f) };
                }
                cj.enableCollision = false;
            }
            // A body never collides with itself (its parts would jam at the joints).
            for (int a = 0; a < all.Count; a++)
                for (int b = a + 1; b < all.Count; b++)
                    Physics.IgnoreCollision(all[a], all[b]);
            // Rooted bodies are fixed where they grow.
            if (t.rooted) parts[0].isKinematic = true;
            _pos = new Vector3[np]; _vel = new Vector3[np]; _ang = new Vector3[np]; _comW = new Vector3[np]; _rot = new Quaternion[np];
            _mass = new float[np]; _kin = new bool[np]; _matState = new int[np];
            int nk = t.segs.Count; _stuck = new bool[nk]; _anchor = new Vector3[nk]; _anchorLocal = new Vector3[nk]; _segsInPart = new int[np];
            foreach (var sg in t.segs) _segsInPart[sg.part]++;
            for (int p = 0; p < np; p++) { _mass[p] = parts[p].mass; _kin[p] = parts[p].isKinematic; }
            Refresh();
            startCom = Com();
        }

        // The parts' state, read from the engine once per step (each read is a call into native code).
        Vector3[] _pos, _vel, _ang, _comW; Quaternion[] _rot; float[] _mass; bool[] _kin; int[] _matState;
        bool[] _stuck; Vector3[] _anchor, _anchorLocal; int[] _segsInPart;

        /// <summary>Reads every part's pose and velocity from the engine (after each physics step, or after a velocity is set).</summary>
        public void Refresh()
        {
            for (int p = 0; p < parts.Length; p++)
            {
                var rb = parts[p];
                _pos[p] = rb.position; _rot[p] = rb.rotation;
                _vel[p] = rb.linearVelocity; _ang[p] = rb.angularVelocity;
                _comW[p] = _pos[p] + _rot[p] * t.partCom[p];
            }
        }

        Vector3 PointVelocity(int p, Vector3 at) => _vel[p] + Vector3.Cross(_ang[p], at - _comW[p]);
        /// <summary>Velocity of a point fixed to a section.</summary>
        public Vector3 SectionPointVelocity(int si, Vector3 at) => PointVelocity(t.partOf[si], at);
        public Quaternion RootRotation => _rot[0];

        static Collider MakeCollider(GameObject go, RigSeg s, Vector3 a, Vector3 b, HideFlags flags)
        {
            switch (s.shape)
            {
                case SectionShape.Blob:
                {
                    if (s.outerFill < 0.5f) return null;   // a porous clump (foliage) doesn't block
                    var c = go.AddComponent<SphereCollider>();
                    c.center = b; c.radius = s.r;
                    c.contactOffset = Mathf.Clamp(s.r * 0.2f, 1e-6f, 0.01f);   // the 1 cm default is bigger than a small body (no floor: bodies differ by thousands of times in size)
                    return c;
                }
                default:
                {
                    float L = Vector3.Distance(a, b);
                    if (L < 1e-5f) return null;
                    var child = new GameObject("shape") { hideFlags = flags };
                    child.transform.SetParent(go.transform, false);
                    child.transform.localPosition = 0.5f * (a + b);
                    child.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, (b - a) / L);
                    var c = child.AddComponent<CapsuleCollider>();
                    c.direction = 2;
                    float r = s.shape == SectionShape.Cone ? s.r * 0.5f : s.r;
                    if (s.aspect > 1f) r /= Mathf.Sqrt(s.aspect);   // thin side
                    c.radius = Mathf.Max(1e-6f, r * 0.95f);
                    c.height = Mathf.Max(L, 2f * c.radius);
                    c.contactOffset = Mathf.Clamp(c.radius * 0.2f, 1e-6f, 0.01f);
                    return c;
                }
            }
        }

        public void SegWorld(int k, out Vector3 a, out Vector3 b)
        {
            var s = t.segs[k];
            int p = s.part;
            var pv = t.partPivot[p];
            a = _pos[p] + _rot[p] * (s.a - pv);
            b = _pos[p] + _rot[p] * (s.b - pv);
        }

        public Vector3 SectionWorld(int si, bool end)
        {
            int p = t.partOf[si];
            return _pos[p] + _rot[p] * (end ? _secB[si] : _secA[si]);
        }

        public Vector3 Com()
        {
            Vector3 c = Vector3.zero; float m = 0f;
            for (int p = 0; p < parts.Length; p++) { c += _comW[p] * _mass[p]; m += _mass[p]; }
            return m > 0f ? c / m : origin;
        }

        public Vector3 ComVelocity()
        {
            Vector3 v = Vector3.zero; float m = 0f;
            for (int p = 0; p < parts.Length; p++) { v += _vel[p] * _mass[p]; m += _mass[p]; }
            return m > 0f ? v / m : Vector3.zero;
        }

        /// <summary>Lowest point of the body above the lane's ground (y).</summary>
        public float Lowest()
        {
            float low = float.MaxValue;
            for (int k = 0; k < t.segs.Count; k++)
            {
                var s = t.segs[k];
                SegWorld(k, out var pa, out var pb);
                low = Mathf.Min(low, (s.shape == SectionShape.Blob ? pb.y : Mathf.Min(pa.y, pb.y)) - s.rMax);
            }
            return low - origin.y;
        }

        /// <summary>Applies muscles, gravity, fluids and adhesion for this step (before the physics step).</summary>
        public void PreStep(float dt)
        {
            if (broken || frozen) return;
            // Muscles.
            if (!drive.limp)
            {
                int d = 0;
                foreach (var j in t.joints)
                {
                    var child = parts[j.part]; var parent = parts[j.parentPart];
                    var prot = _rot[j.parentPart];
                    var rel = Quaternion.Inverse(prot) * _rot[j.part];
                    rel.ToAngleAxis(out float ang, out Vector3 ax);
                    if (ang > 180f) ang -= 360f;
                    Vector3 rv = float.IsNaN(ax.x) ? Vector3.zero : ax * (ang * Mathf.Deg2Rad);
                    float tq = j.torque;
                    if (drive.impulse && time >= 0.4f && time < 0.6f && t.elasticEnergy > 0f)
                        tq *= 1f + Mathf.Min(4f, t.elasticEnergy / Mathf.Max(1e-3f, j.torque * j.bend * t.joints.Length));   // springs release
                    for (int k = 0; k < j.axes.Length; k++, d++)
                    {
                        Vector3 axisW = prot * j.axes[k];   // the axis in the parent's frame (= body space at rest)
                        float angle = Vector3.Dot(rv, j.axes[k]);
                        float omega = Vector3.Dot(_ang[j.part] - _ang[j.parentPart], axisW);
                        float target = drive.Target(d, time) * j.bend;
                        float tau = Mathf.Clamp(j.kp * (target - angle) - j.kd * omega, -tq, tq);
                        if (tau * omega > 0f) tau *= Mathf.Max(0f, 1f - Mathf.Abs(omega) / RigTemplate.MaxJointSpeed);
                        work += Mathf.Abs(tau * omega) * dt;
                        child.AddTorque(axisW * tau);
                        parent.AddTorque(-axisW * tau);
                    }
                }
                for (int p = 0; p < parts.Length; p++)
                {
                    int want = drive.Gripping(p, time) ? 1 : 0;
                    if (_matState[p] == want) continue;
                    _matState[p] = want;
                    var mat = want == 1 ? _gripMat[p] : _slideMat;
                    foreach (var c in _colliders[p]) c.sharedMaterial = mat;
                }
            }
            // Gravity, buoyancy and drag per section.
            Vector3 g = env.gravity;
            if (g != Vector3.zero) for (int p = 0; p < parts.Length; p++) if (!_kin[p]) parts[p].AddForce(g * _mass[p], ForceMode.Force);
            for (int k = 0; k < t.segs.Count; k++)
            {
                var s = t.segs[k];
                var rb = parts[s.part];
                if (_kin[s.part]) continue;
                bool sticky = env.adhesion && !drive.limp && drive.Gripping(s.part, time);
                if (!sticky && !env.airDrag && float.IsNegativeInfinity(env.waterLevel)) continue;   // nothing acts on it
                SegWorld(k, out var pa, out var pb);
                Vector3 c = s.shape == SectionShape.Blob ? pb : 0.5f * (pa + pb);
                float localY = c.y - origin.y;
                bool inWater = localY < env.waterLevel;
                float rho = inWater ? TrialEnv.WaterDensity : TrialEnv.AirDensity;
                Vector3 v = PointVelocity(s.part, c);
                Vector3 F;
                float L = Mathf.Max(1e-4f, Vector3.Distance(pa, pb));
                if (s.shape == SectionShape.Blob)
                {
                    float porous = Mathf.Min(1f, s.outerFill * 200f);
                    float A = Mathf.PI * s.r * s.r * porous;
                    F = -0.5f * rho * 1.0f * A * v.magnitude * v;
                }
                else
                {
                    Vector3 dir = (pb - pa) / L;
                    float r = s.shape == SectionShape.Cone ? s.r * 0.5f : s.r;
                    Vector3 va = Vector3.Dot(v, dir) * dir, vt = v - va;
                    Vector3 n = _rot[s.part] * s.flatNormal;
                    Vector3 vn = Vector3.Dot(vt, n) * n, ve = vt - vn;
                    float wide = 2f * r * Mathf.Max(1f, s.aspect) * L, thin = 2f * r / Mathf.Max(1f, s.aspect) * L;
                    float axial = Mathf.PI * r * r * 0.1f + 0.01f * 2f * Mathf.PI * r * L;   // nose drag + skin friction
                    const float cAxial = 1f;
                    F = -0.5f * rho * (1.2f * wide * vn.magnitude * vn + 1.2f * thin * ve.magnitude * ve + cAxial * axial * va.magnitude * va);
                    if (s.aspect > 1.5f && vn.sqrMagnitude > 1e-8f)
                    {
                        // A flat surface works as a wing: at small angles of attack the push grows with the angle (about
                        // 2 pi per radian, thin-wing theory), not with its square as for a flat plate; past ~17 degrees it
                        // stalls back to the flat-plate value.
                        float vtm = vt.magnitude, sinA = vn.magnitude / vtm;
                        float cn = 1.2f * sinA + 5f * sinA * Mathf.Max(0f, 1f - sinA / 0.3f);
                        F += 0.5f * rho * 1.2f * wide * vn.magnitude * vn;   // take the flat-plate part back out
                        F -= 0.5f * rho * wide * vtm * vtm * cn * (vn / vn.magnitude);
                    }
                    if (s.aspect > 1.5f && ve.sqrMagnitude > 1e-6f)
                    {
                        // A flat surface: the push acts near the quarter chord at small angles of attack and moves back
                        // towards the middle as the angle grows, which is what keeps a wing steady in pitch.
                        float chord = 2f * r * s.aspect;
                        float sinA = vn.magnitude / Mathf.Max(1e-5f, vt.magnitude);
                        c += ve.normalized * chord * 0.25f * (1f - sinA);
                    }
                }
                // Limit the drag so it can't reverse the velocity within one step (keeps light parts stable in water).
                float maxF = _mass[s.part] * v.magnitude / dt * 0.5f;
                if (F.magnitude > maxF) F = F.normalized * maxF;
                rb.AddForceAtPosition(F, c, ForceMode.Force);
                if (inWater) rb.AddForceAtPosition(-env.gravity * TrialEnv.WaterDensity * s.volume, c, ForceMode.Force);
                // Adhesion to any surface it touches while gripping.
                if (sticky) Adhere(k, s, rb, pa, pb, c, dt); else _stuck[k] = false;
            }
        }

        static Vector3 Soft(Vector3 v) => v / (v.magnitude + 0.02f);


        /// <summary>
        /// Adhesion as stick-slip: a gripping segment that touches a surface gets an anchor there and is held to it by a stiff,
        /// damped spring, up to what its sticky area can bear (stress × contact × (1 − slickness)); past that it slips and the
        /// anchor moves with it. It holds against being pulled off or dragged along, but never presses the body into the
        /// surface (pressing small bodies hard into the ground makes the physics engine creep).
        /// </summary>
        void Adhere(int k, RigSeg s, Rigidbody rb, Vector3 pa, Vector3 pb, Vector3 c, float dt)
        {
            float grip = s.grip;
            if (grip <= 0f) { _stuck[k] = false; return; }
            float r = s.rMax, L = Vector3.Distance(pa, pb);
            float contact = s.shape == SectionShape.Blob ? 0.3f * Mathf.PI * r * r : 0.3f * 2f * r * Mathf.Max(L, r);
            float tol = 0.15f * r + 0.005f;
            // The first surface it touches, the point that touches, and how slick that surface is.
            bool touching = false; float slick = 0f; Vector3 at = c;
            if (env.ground && Mathf.Min(pa.y, pb.y) - origin.y - r < tol)
            {
                touching = true; slick = env.groundSlickness;
                at = pa.y < pb.y ? Vector3.Lerp(pa, pb, 0.25f) : Vector3.Lerp(pa, pb, 0.75f);
                if (s.shape == SectionShape.Blob) at = pb;
                else if (Mathf.Abs(pa.y - pb.y) < 0.5f * r) at = c;
            }
            for (int i = 0; i < env.surfaces.Count && !touching; i++)
            {
                var surf = env.surfaces[i];
                Vector3 sp = origin + surf.point;
                Vector3 best = c; float bestD = float.MaxValue;
                for (int q = 0; q <= 4; q++)
                {
                    Vector3 pt = Vector3.Lerp(pa, pb, q / 4f), rl = pt - sp;
                    float dd = surf.cylinder ? (rl - Vector3.Dot(rl, surf.normalOrAxis) * surf.normalOrAxis).magnitude - surf.radius : Vector3.Dot(rl, surf.normalOrAxis);
                    if (dd < bestD) { bestD = dd; best = pt; }
                }
                if (bestD - r < tol) { touching = true; slick = surf.slickness; at = best; }
            }
            if (!touching) { _stuck[k] = false; return; }
            float cap = TrialEnv.AdhesionStress * grip * grip * (1f - slick) * contact;
            if (cap <= 0f) { _stuck[k] = false; return; }
            if (!_stuck[k]) { _stuck[k] = true; _anchor[k] = at; _anchorLocal[k] = Quaternion.Inverse(_rot[s.part]) * (at - _pos[s.part]); }
            // The anchored point of the body, where it is now.
            Vector3 point = _pos[s.part] + _rot[s.part] * _anchorLocal[k];
            float m = _mass[s.part] / Mathf.Max(1, _segsInPart[s.part]);
            const float w = 40f;   // rad/s: stiff, but stable at the 0.01 s step
            Vector3 off = point - _anchor[k];
            Vector3 F = -m * w * w * off - 2f * m * w * PointVelocity(s.part, point);
            if (F.magnitude > cap)
            {
                F = F.normalized * cap;
                _anchor[k] = point - off * Mathf.Clamp01(cap / Mathf.Max(1e-9f, m * w * w * off.magnitude));   // it slips
            }
            rb.AddForceAtPosition(F, point, ForceMode.Force);
        }

        /// <summary>After the physics step: health checks, tracking and recording.</summary>
        public void PostStep(float dt)
        {
            if (broken || frozen) return;
            time += dt;
            _step++;
            HoldTogether(dt);
            Refresh();
            for (int p = 0; p < parts.Length; p++)
            {
                Vector3 off = _pos[p] - origin;
                if (float.IsNaN(off.x) || off.sqrMagnitude > 1e6f || _vel[p].sqrMagnitude > 1e4f)
                {
                    broken = true; note = float.IsNaN(off.x) ? "NaN" : "blew up";
                    for (int q = 0; q < parts.Length; q++) { parts[q].isKinematic = true; _kin[q] = true; }
                    return;
                }
            }
            // Step 235: nor may it travel further than its parts' speeds carry it (a joint pulled back together moves a part without
            // giving it speed; repeated, that carries a body off at an absurd pace).
            {
                var cNow = Com();
                if (_step > 1) { _comPath += (cNow - _lastCom).magnitude; _velPath += ComVelocity().magnitude * dt; }
                _lastCom = cNow;
                if (checkEnergy && time > 0.3f && _comPath > 1.5f * _velPath + 0.05f * t.size)
                {
                    broken = true;
                    note = $"moved {_comPath:0.###} m where its speed carried it {_velPath:0.###} m (a joint was pulled back together)";
                    EnergyBreaks++; EnergyBreaksAtJoints++; LastEnergyBreak = note;
                    for (int q = 0; q < parts.Length; q++) { parts[q].isKinematic = true; _kin[q] = true; }
                    return;
                }
            }
            // Step 235: no try may gain more energy of motion than its muscles put in (plus what it started with, the height it
            // lost and its springs). A try that does is thrown out, and the cause logged.
            if (checkEnergy)
            {
                float ke = 0f, pe = 0f;
                for (int p = 0; p < parts.Length; p++)
                {
                    if (_kin[p]) continue;
                    ke += 0.5f * _mass[p] * _vel[p].sqrMagnitude;
                    var rb = parts[p];
                    var wl = Quaternion.Inverse(rb.rotation * rb.inertiaTensorRotation) * _ang[p];
                    var it = rb.inertiaTensor;
                    ke += 0.5f * (it.x * wl.x * wl.x + it.y * wl.y * wl.y + it.z * wl.z * wl.z);
                    pe -= _mass[p] * Vector3.Dot(env.gravity, _comW[p]);
                }
                if (_step == 1) { _ke0 = ke; _pe0 = pe; }
                float budget = work + _ke0 + (_pe0 - pe) + t.elasticEnergy;
                float slack = 0.25f * t.totalMass * 9.81f * t.size + 1e-3f;   // (what a fall of a quarter of its size gives: the solver's own jitter)
                if (ke > 1.5f * Mathf.Max(0f, budget) + slack)
                {
                    broken = true;
                    note = $"gained energy: {ke:0.###} J of motion against {budget:0.###} J put in" + (gapsClosed > _gapsAtCheck ? " (a joint was pulled back together)" : " (contact or grip)");
                    EnergyBreaks++; LastEnergyBreak = note;
                    if (gapsClosed > _gapsAtCheck) EnergyBreaksAtJoints++;
                    for (int q = 0; q < parts.Length; q++) { parts[q].isKinematic = true; _kin[q] = true; }
                    return;
                }
                _gapsAtCheck = gapsClosed;
            }
            var com = Com();
            if (snapTime < 0f && time >= SnapAt) { snapCom = com; snapVel = ComVelocity(); snapTime = time; }
            maxHeightGain = Mathf.Max(maxHeightGain, com.y - startCom.y);
            maxSpeed = Mathf.Max(maxSpeed, ComVelocity().magnitude);
            if (env.trackLowest)
            {
                float low = Lowest();
                if (firstContactSpeed < 0f && env.ground && low < 0.02f + 0.02f * t.size && time > 0.02f)
                    firstContactSpeed = ComVelocity().magnitude;
                minLowest = Mathf.Min(minLowest, low);
                if (low > 0.3f + 0.2f * t.size) tookOff = true;
            }
            if (t.mouthSection >= 0)
            {
                var m = SectionWorld(t.mouthSection, true);
                maxMouthHeight = Mathf.Max(maxMouthHeight, m.y - origin.y);
                var h = m - startCom; h.y = 0f;
                maxMouthReach = Mathf.Max(maxMouthReach, h.magnitude);
            }
            if (t.eyeSection >= 0) maxEyeHeight = Mathf.Max(maxEyeHeight, SectionWorld(t.eyeSection, true).y - origin.y);
            // Yaw of the root part (for the turning/search trial).
            var fwd = _rot[0] * Vector3.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude > 1e-4f)
            {
                float a = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                if (_step > 1) yaw += Mathf.DeltaAngle(lastYaw, a);
                lastYaw = a;
            }
            if (_step % recordEvery == 0)
            {
                var inv = Quaternion.Inverse(startRotation);
                for (int p = 0; p < parts.Length; p++)
                {
                    recPos.Add(inv * (_pos[p] - origin));
                    recRot.Add(inv * _rot[p]);
                }
            }
        }

        public AbilityClip Clip(float fromSeconds = 0f)
        {
            int np = parts.Length;
            int frames = recPos.Count / Mathf.Max(1, np);
            int start = Mathf.Clamp(Mathf.RoundToInt(fromSeconds / (RigTrialArena.Dt * RecordEvery)), 0, Mathf.Max(0, frames - 1));
            var c = new AbilityClip { parts = np, dt = RigTrialArena.Dt * RecordEvery, frames = frames - start };
            c.pos = recPos.GetRange(start * np, (frames - start) * np).ToArray();
            c.rot = recRot.GetRange(start * np, (frames - start) * np).ToArray();
            return c;
        }
    }

    /// <summary>A recorded motion: every part's position and rotation, relative to where the body started.</summary>
    [Serializable]
    public class AbilityClip
    {
        public int parts, frames;
        public float dt;
        public Vector3[] pos;
        public Quaternion[] rot;
        public float Seconds => frames * dt;
    }
}
