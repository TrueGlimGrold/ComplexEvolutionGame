using System;
using System.Collections.Generic;
using Evolution.Creatures.Trials;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// How far and how widely a form senses other creatures (roadmap steps 74-75). Sight comes from the eyes (size, placement)
    /// and how high it can lift them (the looking trial). Phase 20 (step 192): sight is the only sense (hearing, smell and touch
    /// are gone).
    /// </summary>
    public class SenseProfile
    {
        public float fieldOfView;         // degrees
        public float sightRange;   // m
        /// <summary>Eye height lying down, and on average while looking around (from the looking trial).</summary>
        public float restEyeHeight, lookEyeHeight;
        /// <summary>How much further it sees by lifting its eyes (horizon grows with the square root of eye height), 1..2.</summary>
        public float horizon = 1f;
        public bool measured;

        /// <summary>
        /// From its body: it sees only with a seeing surface (sight from its size, <see cref="CreatureBody.sight"/>); its eyes rest
        /// at 1.5 times its radius, and its trials measured how high it can hold them (<see cref="Body.Trials.AbilityCard.eyeHeight"/>):
        /// the horizon grows with the square root of that height, up to twice as far.
        /// </summary>
        public static SenseProfile Compute(CreatureForm f, float baseRange)
        {
            var b = f.body;
            var p = new SenseProfile { fieldOfView = b.sees ? b.fieldOfView : 0f, restEyeHeight = RestEyeHeight(f) };
            float look = f.ability != null && f.ability.eyeHeight > 0f ? f.ability.eyeHeight : p.restEyeHeight;
            p.lookEyeHeight = Mathf.Max(p.restEyeHeight, look);
            p.horizon = Mathf.Clamp(Mathf.Sqrt(p.lookEyeHeight / Mathf.Max(0.01f, p.restEyeHeight)), 1f, 2f);
            p.measured = f.ability != null;
            p.sightRange = b.sees ? baseRange * b.sight * p.horizon : 0f;
            return p;
        }

        public static float RestEyeHeight(CreatureForm f) => f.Radius * 1.5f;

    }

    /// <summary>
    /// Can creature A notice creature B (roadmap step 76)? By sight (within range and field of view, further for big targets,
    /// less far for ones that blend in), or by running into it: bodies that overlap meet (contact is not a sense: Phase 20 has
    /// sight alone).
    /// </summary>
    public static class Detection
    {
        public enum How { None, Contact, Sight }

        public static float SizeFactor(CreatureBody b) => Mathf.Clamp(Mathf.Sqrt(b.mass / 100f), 0.3f, 2f);

        /// <param name="hidden">How far B can be seen (1 = fully; less when its outer colour matches the ground). Negative = 1.</param>
        /// <summary>Step 216: with the two bodies' lengths measured from their own sections.</summary>
        public static How Notices(SenseProfile a, Vector2 aPos, float aHeadingDeg, float aLength, CreatureBody bBody, float bLength, Vector2 bPos, float hidden = -1f)
        {
            Vector2 to = bPos - aPos;
            float d = to.magnitude;
            float size = SizeFactor(bBody);
            if (d <= 0.5f * (aLength + bLength)) return How.Contact;
            if (hidden < 0f) hidden = 1f;
            if (a.sightRange > 0f && d <= a.sightRange * size * hidden)
            {
                float bearing = Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(aHeadingDeg, bearing)) <= a.fieldOfView * 0.5f) return How.Sight;
            }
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
            var atk = (attacker.attacks ?? AttackProfile.Estimate(attacker)).Best;
            if (atk == null) return 1e6f;
            var p = defender.damage;
            float perHit = 0f;
            foreach (var part in p.parts)
                if (part.host < 0 && part.kind == HitPartKind.Segment) perHit += part.coverage * (p.measuredHealth != null ? part.hp * atk.damagePerHit / Mathf.Max(1e-6f, p.measuredHealth[(int)atk.type]) : Durability.Pass(atk.damagePerHit, part.layers, atk.type));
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
