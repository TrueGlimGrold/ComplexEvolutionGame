using System;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// A limb: a chain of 1-3 tapered parts sprouting from the body (legs, arms, tails, fins). A paired limb is a
    /// mirrored left/right pair. Its layers are the body's layers without the gut: bone or cartilage (if the body has
    /// them) form its core, then muscle, fat, chitin and skin.
    /// </summary>
    [Serializable]
    public class LimbDef
    {
        [Tooltip("Where it sprouts along the body: 0 = tail, 1 = head.")] [Range(0.05f, 0.95f)] public float position = 0.5f;
        [Tooltip("Direction around the body, degrees: -90 = straight down, 0 = sideways, +90 = up.")] [Range(-90f, 90f)] public float angle = -60f;
        [Tooltip("Tilt along the body, degrees: + = forwards, - = backwards.")] [Range(-70f, 70f)] public float sweep = 0f;
        [Tooltip("A mirrored left/right pair (otherwise one limb on the midline, e.g. a tail or a fin).")] public bool paired = true;
        [Tooltip("Number of parts (1 = a stub, 2 = upper + lower leg, 3 = with a foot).")] [Range(1, 3)] public int parts = 2;
        [Tooltip("Total length as a fraction of the body length.")] [Range(0.05f, 1f)] public float length = 0.3f;
        [Tooltip("Base radius as a fraction of the body radius where it sprouts.")] [Range(0.1f, 0.8f)] public float thickness = 0.3f;
        [Tooltip("Tip radius / base radius.")] [Range(0.2f, 1f)] public float taper = 0.6f;
        [Tooltip("Most each limb joint allows, degrees (the layers may allow less).")] [Range(10f, 150f)] public float maxBend = 60f;

        public LimbDef Clone() => (LimbDef)MemberwiseClone();
        public int Sides => paired ? 2 : 1;
    }

    // (WeaponKind and WeaponDef removed, Phase 20 step 194: spikes and horns are not parts; a point is hard tissue in a cone.)

    public enum OrganKind { Eyes, Heart, Brain }   // (Nose removed, Phase 20: smell is gone)
    /// <summary>The two kinds of damage (2026-12-07): a blow from a large contact area is bludgeoning, from a small point piercing.</summary>
    public enum DamageType { Bludgeoning, Piercing }

    public static class DamageTypes
    {
        /// <summary>The damage a striking point does: a small point (sharpness 0.5 or more) pierces, a large one bludgeons.</summary>
        public static DamageType ForPoint(float sharpness) => sharpness >= 0.5f ? DamageType.Piercing : DamageType.Bludgeoning;
    }
    // (MouthType removed, Phase 20 step 193: eating is tissue that takes things in, and every food is eaten alike.)

    /// <summary>An organ of a built body: what it weighs, what it costs, and how well it works.</summary>
    public class Organ
    {
        public OrganKind kind;
        public float mass, upkeep;   // kg, energy per day
        public int segment;          // the body segment it sits in
        /// <summary>How well it works compared to the default creature's (1 = the same; scales sight or endurance).</summary>
        public float effect;
        /// <summary>Losing it kills (used by combat later).</summary>
        public bool vital;
        /// <summary>Damage it can take before it stops working (combat later): mass times toughness, roughly.</summary>
        public float durability;
    }

    /// <summary>One rigid part of a built limb (one bone in the rig, one rigid body in the gait race).</summary>
    public class LimbPart
    {
        public int limb, side;        // which LimbDef, and -1 left / +1 right / 0 midline
        /// <summary>Index of the part it hangs from: 0..segments-1 = a body segment, otherwise segments + index of another limb part.</summary>
        public int parent;
        /// <summary>Rest pose in creature space (tail of a straight body at z = 0, ground at y = 0, before standing up): the joint it turns about and its rotation (+Z along the part).</summary>
        public Vector3 pivot;
        public Quaternion rotation;
        public float length, radiusBase, radiusTip, mass;
        public float bend;            // radians the joint at its base allows
        public string bendLimitedBy;
        public float torque;          // N m the muscle at its base can apply
        public bool tip;              // the last part (touches the ground first)
        public Vector3 TipPoint => pivot + rotation * new Vector3(0f, 0f, length);
    }


    /// <summary>The old-style mouth's default shape (its opening sets how much it takes in a bite; there are no mouth types).</summary>
    public static class Mouth
    {
        public const float DefaultSharpness = 0.3f, DefaultOpening = 0.6f;
    }
}
