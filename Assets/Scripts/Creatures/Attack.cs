using System;
using System.Collections.Generic;
using Evolution.Creatures.Trials;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>Where an attack strikes from: the section that takes things in (it eats with it too, so wounds that slow eating
    /// slow it), or any other part of the body (Phase 20: a point is hard tissue in a cone, not a horn, spike or claw).</summary>
    public enum AttackSource { Intake, Body }

    /// <summary>One way a body can hurt another: an attack with one striking point (bludgeoning from a large point, piercing from a small one).</summary>
    public class Attack
    {
        public string name;
        public AttackSource source;
        public DamageType type;
        public float hardness, sharpness;
        /// <summary>The rigid part that carries it, and the striking point in that part's (unrotated) frame.</summary>
        public int part;
        public Vector3 localTip;
        /// <summary>kg that effectively hits (half the striking part: the rest of the body only partly follows through).</summary>
        public float strikeMass;
        public float impactSpeed, impactEnergy;   // m/s, J
        public float damagePerHit, hitsPerSecond, reach;
        public bool estimated;
        public float Dps => damagePerHit * hitsPerSecond;

        /// <summary>How much of the impact energy becomes damage: harder material bites deeper; a sharp point concentrates the force.</summary>
        public float TypeFactor => Mathf.Clamp(hardness / 5f, 0.2f, 2f) * (type == DamageType.Piercing ? 0.5f + sharpness : 1f);

        public string Describe() =>
            $"{name}: {type.ToString().ToLower()}, {damagePerHit:0.0} J a hit ({impactSpeed:0.0} m/s with {strikeMass:0.#} kg), {hitsPerSecond:0.0}/s, reach {reach:0.00} m" + (estimated ? " (estimate)" : "");
    }

    /// <summary>A form's attacks, cached (roadmap step 69). <see cref="Best"/> is the one it fights with.</summary>
    public class AttackProfile
    {
        public readonly List<Attack> attacks = new List<Attack>();
        public bool estimated;

        public Attack Best
        {
            get
            {
                Attack best = null;
                foreach (var a in attacks) if (best == null || a.Dps > best.Dps) best = a;
                return best;
            }
        }


        /// <summary>
        /// Phase 20 (step 194): an exact body's attacks are the ones its ability card measured: every section that can strike (a
        /// cone's tip, a free tip, the surface that takes things in, a running body slam), each with its own damage, reach and speed.
        /// </summary>
        public static AttackProfile FromCard(Body.Trials.AbilityCard card, int intakeSection)
        {
            var p = new AttackProfile();
            if (card?.attacks == null) return p;
            foreach (var a in card.attacks)
            {
                var x = new Attack
                {
                    name = a.source, source = a.section >= 0 && a.section == intakeSection ? AttackSource.Intake : AttackSource.Body, type = a.type,
                    part = Mathf.Max(0, a.section), sharpness = a.type == DamageType.Piercing ? 0.8f : 0.3f, hardness = 5f,
                };
                x.impactSpeed = a.speed; x.impactEnergy = a.energy;
                x.damagePerHit = a.damage; x.hitsPerSecond = 1f / Mathf.Max(0.1f, a.cooldown); x.reach = a.reach;
                p.attacks.Add(x);
            }
            return p;
        }

        /// <summary>
        /// A rough profile before its ability card has measured its attacks: the section it takes food in with strikes at 1 m/s
        /// once a second, with half that section's mass behind it (a body with no intake surface has no attack yet).
        /// </summary>
        public static AttackProfile Estimate(CreatureForm f)
        {
            var p = new AttackProfile { estimated = true };
            var st = f.stats; var g = f.graph;
            int si = st?.intakeSection ?? -1;
            if (g == null || si < 0 || si >= g.sections.Count) return p;
            var s = g.sections[si];
            float all = 0f, mine = 0f;
            for (int k = 0; k < g.sections.Count; k++) { var sk = g.sections[k]; Body.BodyMeasure.Shell(sk, sk.Length, 0f, 1f, out float v, out _); all += v; if (k == si) mine = v; }
            float mass = f.body.mass * (all > 0f ? mine / all : 1f);   // its share of the body by volume
            var a = new Attack
            {
                name = $"attack (section {si + 1})", source = AttackSource.Intake, type = DamageTypes.ForPoint(0.3f), hardness = f.body.intakeHardness,
                sharpness = 0.3f, part = si, localTip = new Vector3(0f, 0f, s.Length), strikeMass = 0.5f * mass, estimated = true,
            };
            Score(a, 1f, 1f, f.Length * 0.5f + s.Length);
            p.attacks.Add(a);
            return p;
        }

        public static void Score(Attack a, float speed, float hitsPerSecond, float reach)
        {
            a.impactSpeed = speed;
            a.impactEnergy = 0.5f * a.strikeMass * speed * speed;
            a.damagePerHit = a.impactEnergy * a.TypeFactor;
            a.hitsPerSecond = hitsPerSecond;
            a.reach = reach;
        }
    }

}
