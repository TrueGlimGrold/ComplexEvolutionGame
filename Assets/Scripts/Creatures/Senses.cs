using System;
using System.Collections.Generic;
using Evolution.Creatures.Trials;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// How far and how widely a form senses other creatures (roadmap steps 74-75). Sight comes from the eyes (size, placement)
    /// and how high it can lift them (the looking trial); hearing, vibration and touch from the skin's senses; smell from the
    /// gut's chemical senses and the nose.
    /// </summary>
    public class SenseProfile
    {
        public float fieldOfView;         // degrees
        public float sightRange, hearingRange, smellRange, touchRange;   // m
        /// <summary>Eye height lying down, and on average while looking around (from the looking trial).</summary>
        public float restEyeHeight, lookEyeHeight;
        /// <summary>How much further it sees by lifting its eyes (horizon grows with the square root of eye height), 1..2.</summary>
        public float horizon = 1f;
        public Gait lookAnimation;
        public bool measured;

        public static SenseProfile Compute(CreatureBody b, float baseRange, float smellBase, LookResult look = null)
        {
            var skin = b.skin;
            var p = new SenseProfile
            {
                fieldOfView = b.plan.eyeSize > 0f ? b.fieldOfView : 0f,
                restEyeHeight = RestEyeHeight(b),
            };
            p.lookEyeHeight = look != null ? look.meanEyeHeight : p.restEyeHeight;
            p.horizon = Mathf.Clamp(Mathf.Sqrt(p.lookEyeHeight / Mathf.Max(0.01f, p.restEyeHeight)), 1f, 2f);
            p.lookAnimation = look?.animation;
            p.measured = look != null;
            p.sightRange = b.plan.eyeSize > 0f ? baseRange * b.sight * b.eyeRangeFactor * p.horizon : 0f;
            p.hearingRange = baseRange * (skin.GetSense(Sense.Sound) + 0.5f * skin.GetSense(Sense.Vibration) + 0.2f * skin.GetSense(Sense.Touch));
            p.smellRange = smellBase * b.smell * 0.5f;
            p.touchRange = 0.5f * b.plan.length + 0.3f * skin.GetSense(Sense.Touch);
            return p;
        }

        public static float RestEyeHeight(CreatureBody b) => b.plan.radius * 1.5f + b.standHeight;

        /// <summary>Where the eyes are on the head part, in its (unrotated) frame.</summary>
        public static Vector3 EyePoint(CreatureBody b)
        {
            int head = b.boneZ.Length - 1;
            return new Vector3(0f, b.plan.radius * 0.5f, b.plan.length * 0.88f - b.boneZ[head]);
        }
    }

    public class LookResult
    {
        public float meanEyeHeight;
        public Gait animation;
    }

    /// <summary>
    /// The looking trial (roadmap step 74): ten look-around patterns (rearing, lifting the head) in a short physics test.
    /// The one that holds the eyes highest on average wins: a higher eye sees further. Its movement is kept as the
    /// look-around animation (played while resting).
    /// </summary>
    public sealed class LookTrial : ITrial
    {
        public const string KindName = "Looking trial";
        public const float Seconds = 2.4f;

        readonly System.Random _rng;
        readonly Action<LookResult, bool> _onDone;
        GaitRace _race;
        LookResult _result;
        int _steps;

        public string Kind => KindName;
        public CreatureForm Form { get; }
        public ulong Key { get; }
        public bool UseCache => true;
        public bool Started => _race != null || Done;
        public bool Done { get; private set; }
        public float Progress => Done ? 1f : _steps / (float)TotalSteps;
        public int TotalSteps => Mathf.RoundToInt(Seconds / GaitRace.StepSeconds);

        public LookTrial(CreatureForm form, int seed, Action<LookResult, bool> onDone)
        {
            Form = form;
            _rng = new System.Random(seed);
            _onDone = onDone;
            Key = GaitTrial.BodyKey(form.body) ^ 0x1f83d9abfb41bd6bUL;
        }

        public void Begin()
        {
            if (Started) return;
            if (Form.body.GaitJoints <= 0) { Done = true; return; }
            var variants = new List<GaitGenome>();
            for (int i = 0; i < 10; i++)
            {
                // Slow, held movements: lift the front and look about.
                var g = GaitGenome.RandomStrike(Form.body.GaitJoints, _rng);
                g.period = 0.8f + (float)_rng.NextDouble() * 1.4f;
                variants.Add(g);
            }
            _race = new GaitRace(Form.body, variants, GaitRace.HiddenOrigin, Seconds);
        }

        public void Step()
        {
            if (Done) return;
            if (!Started) Begin();
            if (_race == null) return;
            _race.StepOnce();
            _steps++;
            if (_race.Done) { Judge(); Done = true; }
        }

        void Judge()
        {
            var b = Form.body;
            int head = b.boneZ.Length - 1;
            var eye = SenseProfile.EyePoint(b);
            float ground = GaitRace.HiddenOrigin.y;
            int best = -1; float bestH = 0f;
            for (int v = 0; v < _race.Variants; v++)
            {
                if (_race.Failed(v)) continue;
                int frames = _race.RecordedFrames(v), from = Mathf.RoundToInt(0.4f / GaitRace.RecordDt);
                if (frames <= from + 2) continue;
                float sum = 0f;
                for (int f = from; f < frames; f++)
                    sum += (_race.RecordedPosition(v, f, head) + _race.RecordedRotation(v, f, head) * eye).y - ground;
                float h = sum / (frames - from);
                if (h > bestH) { bestH = h; best = v; }
            }
            _result = new LookResult { meanEyeHeight = best >= 0 ? bestH : SenseProfile.RestEyeHeight(b), animation = best >= 0 ? _race.RecordingAsGait(best) : null };
        }

        public object Complete()
        {
            Done = true;
            _result ??= new LookResult { meanEyeHeight = SenseProfile.RestEyeHeight(Form.body) };
            _onDone?.Invoke(_result, false);
            return _result;
        }

        public void CompleteFromCache(object cached)
        {
            Done = true;
            _result = cached as LookResult;
            _onDone?.Invoke(_result, true);
        }

        public void Dispose() { _race?.Dispose(); _race = null; }
    }

    /// <summary>
    /// Can creature A notice creature B (roadmap step 76)? By touch (right next to it), sight (within range and field of view,
    /// further for big targets, less far for camouflaged ones), hearing (a moving target is loud, a resting one quiet) or smell.
    /// </summary>
    public static class Detection
    {
        public enum How { None, Touch, Sight, Hearing, Smell }

        public static float SizeFactor(CreatureBody b) => Mathf.Clamp(Mathf.Sqrt(b.mass / 100f), 0.3f, 2f);

        /// <param name="noise">How loud B is: 1 moving, 0.6 eating or standing, 0.3 resting.</param>
        /// <param name="hidden">How far B can be seen compared to an uncamouflaged body: 1 - 0.7 x its camouflage (x how well its skin matches the ground, when skin colour is on).</param>
        public static How Notices(SenseProfile a, Vector2 aPos, float aHeadingDeg, CreatureBody bBody, Vector2 bPos, float noise, float hidden = -1f)
        {
            Vector2 to = bPos - aPos;
            float d = to.magnitude;
            float size = SizeFactor(bBody);
            if (d <= a.touchRange + 0.5f * bBody.plan.length) return How.Touch;
            if (hidden < 0f) hidden = 1f - 0.7f * bBody.plan.camouflage;
            if (a.sightRange > 0f && d <= a.sightRange * size * hidden)
            {
                float bearing = Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(aHeadingDeg, bearing)) <= a.fieldOfView * 0.5f) return How.Sight;
            }
            if (d <= a.hearingRange * noise * size) return How.Hearing;
            if (d <= a.smellRange) return How.Smell;
            return How.None;
        }
    }

    /// <summary>
    /// Sizing up another creature from the cached combat profiles (roadmap step 79): how long each would take to kill the other
    /// with its best attack against the other's layers, and so the chance of winning.
    /// </summary>
    public static class CombatOdds
    {
        /// <summary>Seconds the attacker needs to kill the defender by wounds (its best attack, through the defender's layers).</summary>
        public static float TimeToKill(CreatureForm attacker, CreatureForm defender)
        {
            var atk = (attacker.attacks ?? AttackProfile.Estimate(attacker.body)).Best;
            if (atk == null) return 1e6f;
            var p = defender.damage;
            float perHit = 0f;
            foreach (var part in p.parts)
                if (part.host < 0 && part.kind == HitPartKind.Segment) perHit += part.coverage * Durability.Pass(atk.damagePerHit, part.layers, atk.type);
            float dps = perHit * atk.hitsPerSecond;
            return dps <= 1e-4f ? 1e6f : p.totalHp / dps;
        }

        /// <summary>0..1: the chance that <paramref name="me"/> beats <paramref name="them"/> in a fight.</summary>
        public static float WinChance(CreatureForm me, CreatureForm them) => WinChance(me, them, 1f, 1f, 1f, 1f);

        /// <summary>
        /// The same for creatures that aren't full-grown: a side's strength scales the damage it deals, its toughness the damage
        /// it can take (a baby is weaker on both counts; roadmap step 94).
        /// </summary>
        public static float WinChance(CreatureForm me, CreatureForm them, float myStrength, float myToughness, float theirStrength, float theirToughness) =>
            WinChanceFromTimes(TimeToKill(me, them), TimeToKill(them, me), myStrength, myToughness, theirStrength, theirToughness);

        /// <summary>The same from the two full-grown kill times (<see cref="TimeToKill"/> me→them and them→me), which can be cached per pair of forms.</summary>
        public static float WinChanceFromTimes(float myTimeToKill, float theirTimeToKill, float myStrength, float myToughness, float theirStrength, float theirToughness)
        {
            float mine = myTimeToKill * theirToughness / Mathf.Max(0.05f, myStrength);
            float theirs = theirTimeToKill * myToughness / Mathf.Max(0.05f, theirStrength);
            if (mine >= 1e6f && theirs >= 1e6f) return 0.5f;
            return theirs / (mine + theirs);
        }
    }
}
