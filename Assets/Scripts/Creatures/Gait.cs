using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// A walking "brain": a repeating pattern of joint bends and skin grip. It is what the gait race varies.
    /// Every joint follows a wave (amplitude, offset, timing); every segment grips the ground for part of each cycle
    /// and slides for the rest.
    /// </summary>
    [Serializable]
    public class GaitGenome
    {
        public const float MinPeriod = 0.4f, MaxPeriod = 3f;

        [Tooltip("Seconds per gait cycle.")] public float period = 1.2f;
        [Tooltip("0 = smooth sine wave, 1 = snappy square wave.")] public float sharpness = 0.3f;
        [Tooltip("Per joint: how far it swings, as a fraction of the most it can bend.")] public float[] amplitude = new float[0];
        [Tooltip("Per joint: resting bend (+ = arch up, - = press down).")] public float[] bias = new float[0];
        [Tooltip("Per joint: timing within the cycle (0..1).")] public float[] phase = new float[0];
        [Tooltip("Per segment (tail first): when in the cycle the skin starts gripping (0..1).")] public float[] gripStart = new float[0];
        [Tooltip("Per segment: for how much of the cycle it grips (0..1).")] public float[] gripLength = new float[0];

        public int Joints => amplitude.Length;

        public GaitGenome Clone()
        {
            var g = (GaitGenome)MemberwiseClone();
            g.amplitude = (float[])amplitude.Clone();
            g.bias = (float[])bias.Clone();
            g.phase = (float[])phase.Clone();
            g.gripStart = (float[])gripStart.Clone();
            g.gripLength = (float[])gripLength.Clone();
            return g;
        }

        /// <summary>Target bend of joint j as a fraction of its limit (-1..1) at a point in the cycle.</summary>
        public float JointTarget(int j, float cycle)
        {
            float x = Mathf.Sin(2f * Mathf.PI * (cycle + phase[j]));
            float k = 0.5f + 6f * sharpness;
            float w = (float)(Math.Tanh(k * x) / Math.Tanh(k));
            return Mathf.Clamp(bias[j] + amplitude[j] * w, -1f, 1f);
        }

        public bool Gripping(int segment, float cycle) => Mathf.Repeat(cycle - gripStart[segment], 1f) < gripLength[segment];

        public static GaitGenome Random(int joints, System.Random rng)
        {
            var g = new GaitGenome
            {
                period = Range(rng, MinPeriod, MaxPeriod),
                sharpness = Range(rng, 0f, 1f),
                amplitude = new float[joints], bias = new float[joints], phase = new float[joints],
                gripStart = new float[joints + 1], gripLength = new float[joints + 1],
            };
            for (int j = 0; j < joints; j++) RandomJoint(g, j, rng);
            for (int s = 0; s <= joints; s++) RandomSegment(g, s, rng);
            return g;
        }

        /// <summary>A random strike pattern for the attack trial: like a walk, but quick (0.3-1.2 s per strike) and full-swing.</summary>
        public static GaitGenome RandomStrike(int joints, System.Random rng)
        {
            var g = Random(joints, rng);
            g.period = Range(rng, 0.3f, 1.2f);
            g.sharpness = Range(rng, 0.4f, 1f);
            for (int j = 0; j < joints; j++) g.amplitude[j] = Range(rng, 0.5f, 1f);
            return g;
        }

        /// <summary>A small random change to every number (strength ~ fraction of each range).</summary>
        public GaitGenome Mutated(System.Random rng, float strength)
        {
            var g = Clone();
            g.period = Mathf.Clamp(period * Mathf.Exp(Gauss(rng) * strength), MinPeriod, MaxPeriod);
            g.sharpness = Mathf.Clamp01(sharpness + Gauss(rng) * strength);
            for (int j = 0; j < Joints; j++)
            {
                g.amplitude[j] = Mathf.Clamp01(amplitude[j] + Gauss(rng) * strength);
                g.bias[j] = Mathf.Clamp(bias[j] + Gauss(rng) * strength * 0.5f, -0.6f, 0.6f);
                g.phase[j] = Mathf.Repeat(phase[j] + Gauss(rng) * strength * 0.5f, 1f);
            }
            for (int s = 0; s < gripStart.Length; s++)
            {
                g.gripStart[s] = Mathf.Repeat(gripStart[s] + Gauss(rng) * strength * 0.5f, 1f);
                g.gripLength[s] = Mathf.Clamp(gripLength[s] + Gauss(rng) * strength * 0.5f, 0.05f, 0.95f);
            }
            return g;
        }

        /// <summary>The same pattern for a body with a different number of joints (new joints/segments get random settings).</summary>
        public GaitGenome Resized(int joints, System.Random rng)
        {
            if (joints == Joints) return Clone();
            var g = Clone();
            Array.Resize(ref g.amplitude, joints); Array.Resize(ref g.bias, joints); Array.Resize(ref g.phase, joints);
            Array.Resize(ref g.gripStart, joints + 1); Array.Resize(ref g.gripLength, joints + 1);
            for (int j = Joints; j < joints; j++) RandomJoint(g, j, rng);
            for (int s = Joints + 1; s <= joints; s++) RandomSegment(g, s, rng);
            return g;
        }

        public string Describe()
        {
            var inv = CultureInfo.InvariantCulture;
            var parts = new List<string> { $"cycle {period.ToString("0.00", inv)} s" };
            for (int j = 0; j < Joints; j++)
                parts.Add($"joint {j + 1}: swing {(amplitude[j] * 100).ToString("0", inv)}%, rest {(bias[j] * 100).ToString("+0;-0", inv)}%, timing {phase[j].ToString("0.00", inv)}");
            for (int s = 0; s < gripStart.Length; s++)
                parts.Add($"{SegmentName(s, gripStart.Length)} grips {(gripLength[s] * 100).ToString("0", inv)}% of the cycle from {gripStart[s].ToString("0.00", inv)}");
            return string.Join("; ", parts);
        }

        public static string SegmentName(int s, int count) => s == 0 ? "tail" : s == count - 1 ? "head" : $"segment {s + 1}";

        static void RandomJoint(GaitGenome g, int j, System.Random rng)
        {
            g.amplitude[j] = Range(rng, 0.2f, 1f);
            g.bias[j] = Range(rng, -0.3f, 0.5f);
            g.phase[j] = Range(rng, 0f, 1f);
        }

        static void RandomSegment(GaitGenome g, int s, System.Random rng)
        {
            g.gripStart[s] = Range(rng, 0f, 1f);
            g.gripLength[s] = Range(rng, 0.2f, 0.8f);
        }

        static float Range(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

        public static float Gauss(System.Random rng)
        {
            double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
        }
    }

    /// <summary>
    /// The winner of a gait race: its controller plus the movement it actually produced in the physics race,
    /// saved as a looping animation (one gait cycle of keyframes for every segment). The evolution simulation
    /// only replays this; it never runs physics.
    /// </summary>
    public class Gait
    {
        public const int Frames = 32;

        public GaitGenome genome;
        public float raceDistance;       // metres the winner covered in the race
        public float raceSeconds;
        public float cycleDistance;      // metres gained per gait cycle (steady state)
        public float workPerMetre;       // joules of muscle work per metre travelled in the race (the walk's cost of transport)
        public int segments;
        public float[] variantDistances; // every variant in the race that produced this gait
        public int races = 1;            // races run for this body (first one included)
        public int improvements;         // how many later races found a better gait

        /// <summary>Keyframes in creature space (heading +Z, tail of a straight body at z = 0, ground at y = 0).
        /// Index [frame * segments + segment]. Each pose is that segment's bone: its pivot (the joint behind it) and rotation.</summary>
        public Vector3[] pos;
        public Quaternion[] rot;

        public float Speed => raceSeconds > 0f ? raceDistance / raceSeconds : 0f;   // metres per second
        public bool Moves => cycleDistance > 0.002f && raceDistance > 0.02f;
        public float CyclesPerSecond => cycleDistance > 1e-4f ? Speed / cycleDistance : 0f;

        public void Sample(float phase, Vector3[] outPos, Quaternion[] outRot)
        {
            float f = Mathf.Repeat(phase, 1f) * Frames;
            int i0 = Mathf.Min(Frames - 1, (int)f), i1 = (i0 + 1) % Frames;
            float t = f - i0;
            for (int s = 0; s < segments; s++)
            {
                outPos[s] = Vector3.Lerp(pos[i0 * segments + s], pos[i1 * segments + s], t);
                outRot[s] = Quaternion.Slerp(rot[i0 * segments + s], rot[i1 * segments + s], t);
            }
        }

        /// <summary>
        /// Cuts one steady-state cycle out of a race recording and turns it into a looping animation.
        /// Recorded poses are world space, sampled every <paramref name="sampleDt"/> seconds.
        /// </summary>
        public static Gait FromRecording(GaitGenome genome, List<Vector3> recPos, List<Quaternion> recRot, int segments,
                                         float sampleDt, float seconds, float distance, float groundY, float[] segLength, float bodyLength, int bodySegments = -1)
        {
            var g = new Gait { genome = genome, raceDistance = distance, raceSeconds = seconds, segments = segments };
            if (bodySegments <= 0 || bodySegments > segments) bodySegments = segments;
            int samples = recPos.Count / segments;
            float T = genome.period;
            float t0 = Mathf.Max(0f, T * Mathf.Floor(seconds / T - 1f));
            if (t0 + T > (samples - 1) * sampleDt) t0 = Mathf.Max(0f, (samples - 1) * sampleDt - T);

            // Reference frame: where the tail segment was, and which way it faced, at the start of the cycle.
            SamplePose(recPos, recRot, segments, sampleDt, t0, 0, out Vector3 p0, out Quaternion q0);
            Vector3 f0 = q0 * Vector3.forward; f0.y = 0f;
            float yaw = f0.sqrMagnitude > 1e-6f ? Mathf.Atan2(f0.x, f0.z) * Mathf.Rad2Deg : 0f;
            Quaternion inv = Quaternion.Euler(0f, -yaw, 0f);
            Vector3 origin = new Vector3(p0.x, groundY, p0.z);

            var lp = new Vector3[(Frames + 1) * segments];
            var lr = new Quaternion[(Frames + 1) * segments];
            for (int k = 0; k <= Frames; k++)
            {
                float t = t0 + T * k / Frames;
                for (int s = 0; s < segments; s++)
                {
                    SamplePose(recPos, recRot, segments, sampleDt, t, s, out Vector3 p, out Quaternion q);
                    lp[k * segments + s] = inv * (p - origin);
                    lr[k * segments + s] = inv * q;
                }
            }

            // Progress over the cycle, removed so the loop plays in place (the simulation supplies the travel).
            Vector3 delta = lp[Frames * segments] - lp[0];
            delta.y = 0f;
            g.cycleDistance = delta.z;
            for (int k = 0; k <= Frames; k++)
                for (int s = 0; s < segments; s++)
                    lp[k * segments + s] -= delta * (k / (float)Frames);

            // Centre: put the body's average midpoint where a straight body's midpoint would be.
            Vector3 mid = Vector3.zero;
            for (int k = 0; k < Frames; k++)
            {
                Vector3 tail = lp[k * segments];
                int last = k * segments + bodySegments - 1;
                Vector3 head = lp[last] + lr[last] * new Vector3(0f, 0f, segLength[bodySegments - 1]);
                mid += (tail + head) * 0.5f;
            }
            mid /= Frames;
            Vector3 shift = new Vector3(-mid.x, 0f, bodyLength * 0.5f - mid.z);

            g.pos = new Vector3[Frames * segments];
            g.rot = new Quaternion[Frames * segments];
            for (int i = 0; i < g.pos.Length; i++) { g.pos[i] = lp[i] + shift; g.rot[i] = lr[i]; }
            return g;
        }

        static void SamplePose(List<Vector3> recPos, List<Quaternion> recRot, int segments, float dt, float t, int s,
                               out Vector3 p, out Quaternion q)
        {
            int samples = recPos.Count / segments;
            float f = Mathf.Clamp(t / dt, 0f, samples - 1);
            int i0 = Mathf.Min(samples - 1, (int)f), i1 = Mathf.Min(samples - 1, i0 + 1);
            float a = f - i0;
            p = Vector3.Lerp(recPos[i0 * segments + s], recPos[i1 * segments + s], a);
            q = Quaternion.Slerp(recRot[i0 * segments + s], recRot[i1 * segments + s], a);
        }
    }
}
