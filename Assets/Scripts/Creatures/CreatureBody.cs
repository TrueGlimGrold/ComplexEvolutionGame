using System;
using System.Collections.Generic;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>The layers a creature body can have, from the inside out. Gut, muscle and skin are always there.</summary>
    public enum LayerKind { Gut, Bone, Cartilage, Muscle, Fat, Chitin, Skin }

    /// <summary>The shape of one body segment (between two joints), as multipliers on the body plan.</summary>
    [Serializable]
    public class SegmentShape
    {
        [Tooltip("Segment thickness compared to the body radius.")] [Range(0.4f, 2f)] public float radius = 1f;
        [Tooltip("Muscle layer thickness in this segment.")] [Range(0.3f, 3f)] public float muscle = 1f;
        [Tooltip("Fat layer thickness in this segment.")] [Range(0f, 3f)] public float fat = 1f;
        [Tooltip("Bone, cartilage and chitin thickness in this segment.")] [Range(0f, 3f)] public float armour = 1f;

        public SegmentShape Clone() => (SegmentShape)MemberwiseClone();
        public static readonly SegmentShape Default = new SegmentShape();
    }

    /// <summary>
    /// The body plan of a worm-like creature: a round body of concentric layers (gut inside, then optional bone and
    /// cartilage, muscle, optional fat and chitin, skin outside), split into segments by joints. Each segment can be
    /// thicker or thinner and have its own layer thicknesses.
    /// </summary>
    [Serializable]
    public class CreaturePlan
    {
        [Min(0.2f)] public float length = 1.4f;
        [Min(0.03f)] public float radius = 0.15f;
        [Tooltip("Outer radius of the gut (eating layer) as a fraction of the body radius.")]
        [Range(0.1f, 0.8f)] public float gutFraction = 0.45f;
        [Tooltip("Outer radius of the muscle layer as a fraction of the body radius. Skin fills the rest.")]
        [Range(0.2f, 0.97f)] public float muscleFraction = 0.85f;
        [Tooltip("Mouth size as a fraction of the body radius.")]
        [Range(0.2f, 1f)] public float mouthOpening = 0.6f;
        public List<JointDef> joints = new List<JointDef> { new JointDef() };

        [Header("Optional layers (thickness as a fraction of the body radius; 0 = no such layer)")]
        [Tooltip("A bone ring around the gut: muscles pull against it (stronger joints). Rigid, heavy.")]
        [Range(0f, 0.3f)] public float boneThickness;
        [Tooltip("Cartilage around the gut: lighter, springier support than bone.")]
        [Range(0f, 0.3f)] public float cartilageThickness;
        [Tooltip("Fat under the skin: insulation and an energy store.")]
        [Range(0f, 0.3f)] public float fatThickness;
        [Tooltip("Chitin armour under the skin: hard and stiff.")]
        [Range(0f, 0.3f)] public float chitinThickness;
        [Tooltip("Shape of each segment (tail first). Missing entries are plain (all 1).")]
        public List<SegmentShape> segments = new List<SegmentShape>();

        [Header("Limbs, weapons, organs, mouth")]
        [Tooltip("Limbs sprouting from the body (legs, arms, tails). Up to 4 entries; paired ones count twice.")]
        public List<LimbDef> limbs = new List<LimbDef>();
        [Tooltip("Spikes and horns. Up to 4 entries.")]
        public List<WeaponDef> weapons = new List<WeaponDef>();
        [Tooltip("Eye radius as a fraction of the body radius (0 = blind). Bigger eyes see further.")]
        [Range(0f, 0.4f)] public float eyeSize = 0.12f;
        [Tooltip("Nose size as a fraction of the body radius (0 = none). A bigger nose smells fruit and carcasses further away.")]
        [Range(0f, 0.4f)] public float noseSize = 0.1f;
        [Tooltip("Heart and lungs compared to the default (1% of the body's mass). A bigger heart lets it stay active longer each day.")]
        [Range(0.2f, 4f)] public float heartSize = 1f;
        [Tooltip("Mouth sharpness: 0 = blunt grinding plates, 1 = sharp teeth or a beak. With the opening, it sets the mouth type.")]
        [Range(0f, 1f)] public float mouthSharpness = Mouth.DefaultSharpness;

        [Tooltip("Where the eyes sit: 0 = facing forwards (narrow view, sees further), 1 = on the sides (sees almost all round, less far).")]
        [Range(0f, 1f)] public float eyeAngle = 0.5f;
        [Tooltip("Camouflage pattern on the skin: harder to see (up to 70%), costs skin upkeep (pigment cells).")]
        [Range(0f, 1f)] public float camouflage;
        [Tooltip("Poison in the skin: whoever eats this creature is sickened (up to fully). Costs skin upkeep.")]
        [Range(0f, 1f)] public float toxin;
        [Tooltip("Skin colour: hue around the colour wheel (0 = red, 0.08 = brown, 0.17 = yellow, 0.33 = green, 0.6 = blue). With the shade, it is what others see, and how well the camouflage matches the ground.")]
        [Range(0f, 1f)] public float skinHue = DefaultSkinHue;
        [Tooltip("Skin colour: 0 = black, 1 = white. Pale coats hide on snow and sand, dark ones on bare soil and in forests.")]
        [Range(0f, 1f)] public float skinShade = DefaultSkinShade;
        public const float DefaultSkinHue = 0.05f, DefaultSkinShade = 0.55f;
        /// <summary>The skin's colour from its two genes (with a fixed, earthy saturation).</summary>
        public Color SkinColor => SkinColorOf(skinHue, skinShade);
        public static Color SkinColorOf(float hue, float shade) =>
            Color.HSVToRGB(Mathf.Repeat(hue, 1f), Mathf.Lerp(0.55f, 0.15f, Mathf.Abs(shade - 0.5f) * 2f), Mathf.Lerp(0.08f, 0.97f, shade));
        [Tooltip("Parental investment: a baby's size at birth as a fraction of the adult's mass. Small babies come in bigger litters " +
                 "(many cheap, vulnerable young); big ones in small litters (few, well-provisioned young).")]
        [Range(0.05f, 0.6f)] public float birthSize = 0.25f;

        public const int MaxLimbs = 4, MaxWeapons = 4;

        public static readonly LayerKind[] Order = { LayerKind.Gut, LayerKind.Bone, LayerKind.Cartilage, LayerKind.Muscle, LayerKind.Fat, LayerKind.Chitin, LayerKind.Skin };
        public const int KindCount = 7;

        public CreaturePlan Clone()
        {
            var c = (CreaturePlan)MemberwiseClone();
            c.joints = joints.ConvertAll(j => j.Clone());
            c.segments = segments.ConvertAll(s => s.Clone());
            c.limbs = (limbs ?? new List<LimbDef>()).ConvertAll(l => l.Clone());
            c.weapons = (weapons ?? new List<WeaponDef>()).ConvertAll(w => w.Clone());
            return c;
        }

        public int SegmentCount => joints.Count + 1;

        /// <summary>No extra layers, limbs or weapons and every segment plain: shaped like the original three-layer worm.</summary>
        public bool IsPlain
        {
            get
            {
                if (boneThickness > 0f || cartilageThickness > 0f || fatThickness > 0f || chitinThickness > 0f) return false;
                if ((limbs != null && limbs.Count > 0) || (weapons != null && weapons.Count > 0)) return false;
                foreach (var s in segments) if (s.radius != 1f || s.muscle != 1f || s.fat != 1f || s.armour != 1f) return false;
                return true;
            }
        }
        public SegmentShape Segment(int i) => i >= 0 && i < segments.Count ? segments[i] : SegmentShape.Default;

        /// <summary>One shape entry per segment (new segments copy their neighbour).</summary>
        public void EnsureSegments()
        {
            while (segments.Count < SegmentCount) segments.Add(segments.Count > 0 ? segments[segments.Count - 1].Clone() : new SegmentShape());
            while (segments.Count > SegmentCount) segments.RemoveAt(segments.Count - 1);
        }

        public float Thickness(LayerKind k) => k switch
        {
            LayerKind.Bone => boneThickness,
            LayerKind.Cartilage => cartilageThickness,
            LayerKind.Fat => fatThickness,
            LayerKind.Chitin => chitinThickness,
            _ => 1f,
        };

        public void SetThickness(LayerKind k, float v)
        {
            switch (k)
            {
                case LayerKind.Bone: boneThickness = v; break;
                case LayerKind.Cartilage: cartilageThickness = v; break;
                case LayerKind.Fat: fatThickness = v; break;
                case LayerKind.Chitin: chitinThickness = v; break;
            }
        }

        public bool Has(LayerKind k) => k == LayerKind.Gut || k == LayerKind.Muscle || k == LayerKind.Skin || Thickness(k) > 0f;

        /// <summary>The layers this body has, inside out.</summary>
        public List<LayerKind> Layers()
        {
            var l = new List<LayerKind>();
            foreach (var k in Order) if (Has(k)) l.Add(k);
            return l;
        }

        /// <summary>Body radius multiplier along the body (u: 0 = tail, 1 = mouth). Rounded tail, narrowing mouth.</summary>
        public float Profile(float u)
        {
            float p = 1f;
            if (u < 0.18f)
            {
                float x = (0.18f - u) / 0.18f;
                p = Mathf.Sqrt(Mathf.Max(0f, 1f - x * x));
            }
            if (u > 0.82f)
            {
                float t = (u - 0.82f) / 0.18f;
                p = Mathf.Lerp(1f, mouthOpening, t * t * (3f - 2f * t));
            }
            return p * (1f + 0.04f * Mathf.Sin(u * Mathf.PI));
        }

        /// <summary>Joint positions along the body, tail to head, in metres.</summary>
        public List<float> JointZ()
        {
            var z = new List<float>();
            foreach (var j in joints) z.Add(Mathf.Clamp01(j.position) * length);
            z.Sort();
            return z;
        }

        /// <summary>A segment value at z, blended smoothly across each joint (over the joint's bend span).</summary>
        public float SegmentValue(float z, List<float> jz, Func<SegmentShape, float> get)
        {
            if (segments.Count == 0) return get(SegmentShape.Default);
            int seg = 0;
            while (seg < jz.Count && z >= jz[seg]) seg++;
            float v = get(Segment(seg));
            float half = 0.5f * (joints.Count > 0 ? joints[0].bendLength : 1.6f) * radius;
            // Blend with the neighbour across the nearest joint.
            if (seg > 0 && z - jz[seg - 1] < half)
            {
                float t = 0.5f + 0.5f * (z - jz[seg - 1]) / half;
                return Mathf.Lerp(get(Segment(seg - 1)), v, t * t * (3f - 2f * t));
            }
            if (seg < jz.Count && jz[seg] - z < half)
            {
                float t = 0.5f + 0.5f * (jz[seg] - z) / half;
                return Mathf.Lerp(get(Segment(seg + 1)), v, t * t * (3f - 2f * t));
            }
            return v;
        }

        public int SegmentAt(float z, List<float> jz)
        {
            int seg = 0;
            while (seg < jz.Count && z >= jz[seg]) seg++;
            return seg;
        }

        /// <summary>
        /// Outer radius of every layer kind at z, as a fraction of the local body radius (indexed like <see cref="Order"/>;
        /// a missing layer gets the same value as the one inside it). Extra layers squeeze the others: the skin is always at 1.
        /// </summary>
        public void Bounds(float z, List<float> jz, float[] outer)
        {
            float g = gutFraction;
            float mf = Mathf.Max(muscleFraction, g + 0.02f);
            float ms = SegmentValue(z, jz, s => s.muscle), fs = SegmentValue(z, jz, s => s.fat), arm = SegmentValue(z, jz, s => s.armour);
            float bone = boneThickness * arm, cart = cartilageThickness * arm;
            float core = g + bone + cart;
            float mOuter = bone + cart == 0f && ms == 1f ? mf : core + (mf - g) * ms;
            float fat = mOuter + fatThickness * fs;
            float chitin = fat + chitinThickness * arm;
            float skin = chitin + (1f - mf);
            outer[0] = g; outer[1] = g + bone; outer[2] = core; outer[3] = mOuter; outer[4] = fat; outer[5] = chitin; outer[6] = 1f;
            if (Mathf.Abs(skin - 1f) > 1e-6f)
                for (int i = 0; i < 6; i++) outer[i] /= skin;
        }

        /// <summary>Local radius multiplier from the segment shapes (1 for a plain body).</summary>
        public float RadiusScale(float z, List<float> jz) => SegmentValue(z, jz, s => s.radius);
    }

    /// <summary>One layer of a built body.</summary>
    public class BodyLayer
    {
        public LayerKind kind;
        public Tissue tissue;
        public LayerStats stats;
    }

    /// <summary>Everything the simulation needs about a creature, derived from its plan and its layer tissues.</summary>
    public class CreatureBody
    {
        public const float GaitConstant = 28f;      // calibrates gait cycles per day
        public const float MoveCostPerKgMetre = 0.004f;
        public const float MuscleLever = 0.25f;   // only the muscle on the inside of a bend pulls, about a quarter of the radius from the axis

        public CreaturePlan plan;
        public Tissue gut, muscle, skin;
        public LayerStats gutStats, muscleStats, skinStats;
        /// <summary>Every layer it has, inside out (gut, [bone], [cartilage], muscle, [fat], [chitin], skin).</summary>
        public BodyLayer[] layers;
        public float mass, cost, energyUpkeep;

        public float[] boneZ;          // start of each segment (bone), tail first
        public float[] segmentMass;    // kg of each segment
        public float[] segmentRadius;  // m, each segment's radius at its middle
        public float[] jointBend;      // max bend per joint, radians (limited by joint and layers)
        public string[] bendLimitedBy; // which layer (or the joint itself) sets each limit
        public float stride;           // metres gained per gait cycle
        public float gripEfficiency;   // fraction of the stride that doesn't slip
        public float muscleForce;      // N, weakest joint
        public float[] jointTorque;    // N m each joint's muscle can apply (used by the gait race)
        public float leverBonus = 1f;  // how much bone/cartilage strengthen the muscles' pull
        public float cyclesPerDay, speed; // speed in metres/day
        public float moveCostPerMetre;
        public float reach;            // how high the mouth can rear up, metres
        public float biteRate;         // kg/day against tissue of hardness 0
        public float digestEfficiency; // fraction of a food's energy that is kept
        public float lifespanDays, regen;
        /// <summary>W per degree the body loses through its outer layers (more surface = more loss; thick fat, low-conductivity skin = less).</summary>
        public float heatConductance;
        /// <summary>How far its own metabolism lifts its body above the air, before scaling by the settings (energy upkeep / conductance).</summary>
        public float warmthRaw;
        /// <summary>Fat as an energy store: starvation hurts 1 / (1 + this) as much.</summary>
        public float fatReserve;

        /// <summary>Every limb part (all limbs, both sides), each one rigid part with a joint at its base.</summary>
        public LimbPart[] limbParts = new LimbPart[0];
        public BuiltWeapon[] weapons = new BuiltWeapon[0];
        public Organ[] organs = new Organ[0];
        /// <summary>How high its legs hold the body's underside off the ground at rest (0 without legs that reach down).</summary>
        public float standHeight;
        /// <summary>Organ effects compared to the default creature (1 = the same): sight range, smell range, active time per day.</summary>
        public float sight = 1f, smell = 1f, endurance = 1f;
        /// <summary>Field of view, degrees (from eye placement), and how far the eyes see compared to side-placed default eyes.</summary>
        public float fieldOfView = 215f, eyeRangeFactor = 1f;
        /// <summary>Energy per day its camouflage pattern costs.</summary>
        public float camouflageUpkeep, toxinUpkeep;
        public float mouthHardness;
        public MouthType mouthType;
        /// <summary>Bite-rate multiplier per <see cref="FoodKind"/> from the mouth's shape.</summary>
        public float[] foodFactor = { 1f, 1f, 1f };

        /// <summary>Rigid parts in the gait race and bones in the rig: body segments, then limb parts.</summary>
        public int PartCount => boneZ.Length + limbParts.Length;
        /// <summary>Joints the gait has to drive: the body's joints, then one at the base of every limb part.</summary>
        public int GaitJoints => PartCount - 1;
        public float LimbMass { get { float m = 0f; foreach (var l in limbParts) m += l.mass; return m; } }
        public Organ OrganOf(OrganKind k) { foreach (var o in organs) if (o.kind == k) return o; return null; }

        /// <summary>Rest pose of a part (body segment or limb part) in creature space.</summary>
        public void RestPose(int part, out Vector3 pos, out Quaternion rot)
        {
            if (part < boneZ.Length) { pos = new Vector3(0f, plan.radius, boneZ[part]); rot = Quaternion.identity; return; }
            var lp = limbParts[part - boneZ.Length];
            pos = lp.pivot; rot = lp.rotation;
        }

        public int ParentOf(int part) => part == 0 ? -1 : part < boneZ.Length ? part - 1 : limbParts[part - boneZ.Length].parent;

        /// <summary>Sum of a value over every layer: gut, muscle and skin first (the same order as a plain body), then the extra layers.</summary>
        public float LayerSum(Func<BodyLayer, float> f)
        {
            float s = f(Layer(LayerKind.Gut)) + f(Layer(LayerKind.Muscle)) + f(Layer(LayerKind.Skin));
            foreach (var l in layers)
                if (l.kind != LayerKind.Gut && l.kind != LayerKind.Muscle && l.kind != LayerKind.Skin) s += f(l);
            return s;
        }

        public BodyLayer Layer(LayerKind k)
        {
            foreach (var l in layers) if (l.kind == k) return l;
            return null;
        }

        public static CreatureBody Build(CreaturePlan p, Tissue gut, Tissue muscle, Tissue skin,
                                         Tissue bone = null, Tissue cartilage = null, Tissue fat = null, Tissue chitin = null)
        {
            var kinds = p.Layers();
            var tissues = new Tissue[CreaturePlan.KindCount];
            tissues[(int)LayerKind.Gut] = gut; tissues[(int)LayerKind.Muscle] = muscle; tissues[(int)LayerKind.Skin] = skin;
            tissues[(int)LayerKind.Bone] = p.Has(LayerKind.Bone) ? bone ?? TissueDefaults.Bone() : null;
            tissues[(int)LayerKind.Cartilage] = p.Has(LayerKind.Cartilage) ? cartilage ?? TissueDefaults.Cartilage() : null;
            tissues[(int)LayerKind.Fat] = p.Has(LayerKind.Fat) ? fat ?? TissueDefaults.Fat() : null;
            tissues[(int)LayerKind.Chitin] = p.Has(LayerKind.Chitin) ? chitin ?? TissueDefaults.Chitin() : null;
            foreach (var k in kinds) tissues[(int)k].RecalculateDerived();

            var b = new CreatureBody { plan = p, gut = gut, muscle = muscle, skin = skin };
            float R = p.radius, L = p.length;
            var jz = p.JointZ();
            int segCount = jz.Count + 1;
            var outer = new float[CreaturePlan.KindCount];

            // Integrate the concentric layers along the body.
            const int n = 64;
            float dz = L / n;
            var vol = new float[CreaturePlan.KindCount];
            var area = new float[CreaturePlan.KindCount];
            var segMass = new float[segCount];
            for (int i = 0; i < n; i++)
            {
                float z = (i + 0.5f) * dz;
                float r = R * p.Profile((i + 0.5f) / n) * p.RadiusScale(z, jz);
                p.Bounds(z, jz, outer);
                int seg = p.SegmentAt(z, jz);
                float inner = 0f;
                foreach (var k in kinds)
                {
                    float ro = r * outer[(int)k];
                    float v = Mathf.PI * (ro * ro - inner * inner) * dz;
                    vol[(int)k] += v;
                    area[(int)k] += 2f * Mathf.PI * ro * dz;
                    segMass[seg] += v * tissues[(int)k].density;
                    inner = ro;
                }
            }

            // Bone (and cartilage) give the muscles something firm to pull against: a better lever (body and limbs).
            if (tissues[(int)LayerKind.Bone] != null) b.leverBonus += 0.4f * Mathf.Clamp(tissues[(int)LayerKind.Bone].hardness / 5f, 0f, 2f);
            if (tissues[(int)LayerKind.Cartilage] != null) b.leverBonus += 0.15f;

            // Limbs, claws and weapons add their tissue to the layers (so their mass, upkeep and heat loss count).
            BuildLimbs(b, p, tissues, jz, vol, area);
            BuildWeapons(b, p, tissues, jz, vol, segMass);

            b.layers = new BodyLayer[kinds.Count];
            for (int i = 0; i < kinds.Count; i++)
            {
                var k = kinds[i];
                b.layers[i] = new BodyLayer { kind = k, tissue = tissues[(int)k], stats = LayerStats.Compute(tissues[(int)k], vol[(int)k], area[(int)k]) };
            }
            b.gutStats = b.Layer(LayerKind.Gut).stats;
            b.muscleStats = b.Layer(LayerKind.Muscle).stats;
            b.skinStats = b.Layer(LayerKind.Skin).stats;

            // Totals: the three main layers first (same sums as a plain body), then the extra layers.
            b.mass = b.gutStats.mass + b.muscleStats.mass + b.skinStats.mass;
            b.cost = b.gutStats.mass * gut.buildCostPerKg + b.muscleStats.mass * muscle.buildCostPerKg + b.skinStats.mass * skin.buildCostPerKg;
            b.energyUpkeep = b.gutStats.mass * gut.energyUpkeepPerKg + b.muscleStats.mass * muscle.energyUpkeepPerKg + b.skinStats.mass * skin.energyUpkeepPerKg;
            float life = b.gutStats.mass * gut.lifespanDays + b.muscleStats.mass * muscle.lifespanDays + b.skinStats.mass * skin.lifespanDays;
            float regen = b.gutStats.mass * gut.regenerationRate + b.muscleStats.mass * muscle.regenerationRate + b.skinStats.mass * skin.regenerationRate;
            foreach (var l in b.layers)
            {
                if (l.kind == LayerKind.Gut || l.kind == LayerKind.Muscle || l.kind == LayerKind.Skin) continue;
                float m = l.stats.mass;
                b.mass += m;
                b.cost += m * l.tissue.buildCostPerKg;
                b.energyUpkeep += m * l.tissue.energyUpkeepPerKg;
                life += m * l.tissue.lifespanDays;
                regen += m * l.tissue.regenerationRate;
            }
            float mt = Mathf.Max(1e-4f, b.mass);
            b.lifespanDays = life / mt;
            b.regen = regen / mt;
            var fatLayer = b.Layer(LayerKind.Fat);
            b.fatReserve = fatLayer != null ? 4f * fatLayer.stats.mass / mt : 0f;
            BuildOrgans(b, p, jz, segMass, muscle);

            // Segments and joints.
            b.boneZ = new float[jz.Count + 1];
            for (int i = 0; i < jz.Count; i++) b.boneZ[i + 1] = jz[i];
            b.segmentMass = segMass;
            b.segmentRadius = new float[segCount];
            for (int s = 0; s < segCount; s++)
            {
                float z0 = b.boneZ[s], z1 = s + 1 < segCount ? b.boneZ[s + 1] : L;
                float zm = 0.5f * (z0 + z1);
                b.segmentRadius[s] = R * p.RadiusScale(zm, jz);
            }
            b.jointBend = new float[jz.Count];
            b.bendLimitedBy = new string[jz.Count];
            b.jointTorque = new float[jz.Count];
            b.muscleForce = jz.Count == 0 ? 0f : float.MaxValue;

            var sorted = new List<JointDef>(p.joints);
            sorted.Sort((x, y) => x.position.CompareTo(y.position));
            for (int i = 0; i < jz.Count; i++)
            {
                var j = sorted[i];
                float rs = p.RadiusScale(jz[i], jz);
                float r = R * p.Profile(jz[i] / L) * rs;
                p.Bounds(jz[i], jz, outer);
                float limit = j.maxBend * Mathf.Deg2Rad;
                string by = "joint";
                // Every layer stretches on the outside of the bend, except bone: it doesn't bend at all, the joint between bones does.
                Check(j.LayerLimit(gut.elasticity, r * outer[(int)LayerKind.Gut], R), "gut", ref limit, ref by);
                if (tissues[(int)LayerKind.Cartilage] != null)
                    Check(j.LayerLimit(tissues[(int)LayerKind.Cartilage].elasticity, r * outer[(int)LayerKind.Cartilage], R), "cartilage", ref limit, ref by);
                Check(j.LayerLimit(muscle.elasticity, r * outer[(int)LayerKind.Muscle], R), "muscle", ref limit, ref by);
                if (tissues[(int)LayerKind.Fat] != null)
                    Check(j.LayerLimit(tissues[(int)LayerKind.Fat].elasticity, r * outer[(int)LayerKind.Fat], R), "fat", ref limit, ref by);
                if (tissues[(int)LayerKind.Chitin] != null)
                    // Armour plates have soft membranes between them at a joint (like an insect's): 4x the stretch of solid chitin.
                    Check(j.LayerLimit(tissues[(int)LayerKind.Chitin].elasticity * 4f, r * outer[(int)LayerKind.Chitin], R), "chitin", ref limit, ref by);
                Check(j.LayerLimit(skin.elasticity, r, R), "skin", ref limit, ref by);
                b.jointBend[i] = limit;
                b.bendLimitedBy[i] = by;

                // Inchworm: bending pulls the two neighbouring segments' ends together by this much.
                float l1 = jz[i] - b.boneZ[i];
                float l2 = (i + 1 < jz.Count ? jz[i + 1] : L) - jz[i];
                b.stride += l1 + l2 - Mathf.Sqrt(l1 * l1 + l2 * l2 + 2f * l1 * l2 * Mathf.Cos(limit));

                float rg = r * outer[(int)LayerKind.Cartilage], rm = r * outer[(int)LayerKind.Muscle];   // muscle sits between the core and its outer radius
                float muscleArea = Mathf.PI * (rm * rm - rg * rg);
                b.muscleForce = Mathf.Min(b.muscleForce, muscle.tensileStrength * 1e6f * muscleArea * 0.001f * b.leverBonus);
                // Muscle stress over the cross-section; only the inner side of the bend contracts.
                b.jointTorque[i] = muscle.tensileStrength * 1e6f * muscleArea * rm * MuscleLever * b.leverBonus;
            }

            b.gripEfficiency = skin.grip / (skin.grip + 0.2f);
            b.cyclesPerDay = jz.Count == 0 ? 0f : GaitConstant * Mathf.Sqrt(b.muscleForce / (b.mass * Mathf.Max(b.stride, 0.005f)));
            b.speed = b.stride * b.gripEfficiency * b.cyclesPerDay;
            b.moveCostPerMetre = b.mass * MoveCostPerKgMetre;

            float lastSeg = jz.Count == 0 ? 0f : L - jz[jz.Count - 1];
            b.reach = 2f * R + (jz.Count == 0 ? 0f : lastSeg * Mathf.Sin(b.jointBend[jz.Count - 1]));

            // Share of a food's stored energy (sugar, starch, fibre) the gut gets out: set by its energy (sunlight) absorption.
            // Protein is digested separately, by the protein absorption (see CreatureNutrition.Digest).
            b.digestEfficiency = CreatureNutrition.CarbEfficiency(gut);
            b.biteRate = 10f * Mathf.Pow(b.gutStats.volume / 0.0367f, 2f / 3f);
            // Mouth: its shape (opening, sharpness) decides what it's good at; chitin mouthparts (mandibles) make it harder.
            b.mouthHardness = gut.hardness;
            var chit = tissues[(int)LayerKind.Chitin];
            if (chit != null) b.mouthHardness += 0.5f * Mathf.Max(0f, chit.hardness - gut.hardness);
            b.mouthType = Mouth.TypeOf(p.mouthSharpness, p.mouthOpening);
            for (int k = 0; k < b.foodFactor.Length; k++) b.foodFactor[k] = Mouth.FoodFactor((FoodKind)k, p.mouthSharpness, p.mouthOpening);

            // Standing: legs that reach below the body lift it off the ground.
            float lowest = 0f;
            foreach (var lp in b.limbParts) lowest = Mathf.Min(lowest, lp.TipPoint.y - lp.radiusTip, lp.pivot.y - lp.radiusBase);
            foreach (var w in b.weapons) lowest = Mathf.Min(lowest, (w.pivot + w.direction * w.length).y);
            for (int s = 0; s < segCount; s++) lowest = Mathf.Min(lowest, R - b.segmentRadius[s] * 0.95f);
            b.standHeight = Mathf.Max(0f, -lowest);
            b.reach += b.standHeight;   // standing tall reaches higher leaves

            // Body heat: metabolism makes heat; it leaves through the layers outside the muscle (fat, chitin, skin), then into the air.
            p.Bounds(L * 0.5f, jz, outer);
            float resistance = 1f / LayerStats.ConvectionCoefficient;
            float innerFrac = outer[(int)LayerKind.Muscle];
            foreach (var k in new[] { LayerKind.Fat, LayerKind.Chitin, LayerKind.Skin })
            {
                var t = tissues[(int)k];
                if (t == null) continue;
                float thick = Mathf.Max(0.002f, R * (outer[(int)k] - innerFrac));
                resistance += thick / Mathf.Max(0.01f, t.thermalConductivity);
                innerFrac = outer[(int)k];
            }
            b.heatConductance = b.skinStats.effectiveSurfaceArea / resistance;
            b.warmthRaw = b.energyUpkeep / Mathf.Max(1e-4f, b.heatConductance);
            return b;
        }

        static void Check(float layerLimit, string name, ref float limit, ref string by)
        {
            if (layerLimit < limit) { limit = layerLimit; by = name; }
        }

        /// <summary>kg/day this mouth can take from tissue of the given hardness (ignoring the mouth's shape).</summary>
        public float BiteRateAgainst(float tissueHardness) =>
            biteRate * Mathf.Clamp(mouthHardness / (tissueHardness + 1f), 0.1f, 2f);

        /// <summary>kg/day this mouth can take of a food: hardness against hardness, times how well its shape suits that food.</summary>
        public float BiteRateAgainst(float tissueHardness, FoodKind food) => BiteRateAgainst(tissueHardness) * foodFactor[(int)food];

        // ---------------- Limbs, weapons, organs ----------------

        /// <summary>The material a weapon or claw is made of: the hardest outer tissue the body has.</summary>
        static LayerKind HardTissue(Tissue[] tissues) =>
            tissues[(int)LayerKind.Chitin] != null ? LayerKind.Chitin : tissues[(int)LayerKind.Bone] != null ? LayerKind.Bone : LayerKind.Skin;

        static readonly LayerKind[] LimbKinds = { LayerKind.Bone, LayerKind.Cartilage, LayerKind.Muscle, LayerKind.Fat, LayerKind.Chitin, LayerKind.Skin };

        static void BuildLimbs(CreatureBody b, CreaturePlan p, Tissue[] tissues, List<float> jz, float[] vol, float[] area)
        {
            if (p.limbs == null || p.limbs.Count == 0) return;
            float R = p.radius, L = p.length;
            var outer = new float[CreaturePlan.KindCount];
            var f = new float[CreaturePlan.KindCount];
            var parts = new List<LimbPart>();
            int segCount = jz.Count + 1;
            var muscle = tissues[(int)LayerKind.Muscle];
            var hard = HardTissue(tissues);
            for (int li = 0; li < p.limbs.Count && li < CreaturePlan.MaxLimbs; li++)
            {
                var d = p.limbs[li];
                float za = Mathf.Clamp(d.position, 0.05f, 0.95f) * L;
                float ra = R * p.Profile(za / L) * p.RadiusScale(za, jz);
                int seg = p.SegmentAt(za, jz);

                // Layer fractions of the limb radius: a core of bone/cartilage (if any), then the body's muscle, fat, chitin and skin.
                p.Bounds(za, jz, outer);
                float arm = p.SegmentValue(za, jz, s => s.armour);
                f[(int)LayerKind.Gut] = 0f;
                f[(int)LayerKind.Bone] = tissues[(int)LayerKind.Bone] != null ? Mathf.Min(0.4f, p.boneThickness * 2.5f * arm) : 0f;
                f[(int)LayerKind.Cartilage] = f[(int)LayerKind.Bone] + (tissues[(int)LayerKind.Cartilage] != null ? Mathf.Min(0.3f, p.cartilageThickness * 2.5f * arm) : 0f);
                f[(int)LayerKind.Muscle] = Mathf.Max(f[(int)LayerKind.Cartilage] + 0.1f, outer[(int)LayerKind.Muscle]);
                f[(int)LayerKind.Fat] = f[(int)LayerKind.Muscle] + 0.5f * (outer[(int)LayerKind.Fat] - outer[(int)LayerKind.Muscle]);
                f[(int)LayerKind.Chitin] = f[(int)LayerKind.Fat] + (outer[(int)LayerKind.Chitin] - outer[(int)LayerKind.Fat]);
                float total = f[(int)LayerKind.Chitin] + (1f - outer[(int)LayerKind.Chitin]);
                for (int k = 0; k < 6; k++) f[k] /= total;
                f[(int)LayerKind.Skin] = 1f;

                // Bend limit of the limb joints: every layer but bone stretches (chitin plates with membranes: 4x).
                float bend = d.maxBend * Mathf.Deg2Rad; string by = "joint";
                foreach (var k in LimbKinds)
                {
                    var t = tissues[(int)k];
                    if (t == null || k == LayerKind.Bone) continue;
                    float e = k == LayerKind.Chitin ? t.elasticity * 4f : t.elasticity;
                    Check(1.6f * e / Mathf.Max(0.05f, f[(int)k]), k.ToString().ToLowerInvariant(), ref bend, ref by);
                }

                int nParts = Mathf.Clamp(d.parts, 1, 3);
                float partLen = Mathf.Max(0.02f, d.length * L) / nParts;
                float rb = Mathf.Max(0.005f, d.thickness * ra);
                float a = d.angle * Mathf.Deg2Rad, sw = d.sweep * Mathf.Deg2Rad;
                for (int side = d.paired ? -1 : 0; side <= (d.paired ? 1 : 0); side += d.paired ? 2 : 1)
                {
                    Vector3 dir = side != 0
                        ? new Vector3(side * Mathf.Cos(a) * Mathf.Cos(sw), Mathf.Sin(a) * Mathf.Cos(sw), Mathf.Sin(sw))
                        : new Vector3(0f, (a >= 0f ? 1f : -1f) * Mathf.Cos(sw), Mathf.Sin(sw));
                    dir.Normalize();
                    Vector3 radial = new Vector3(dir.x, dir.y, 0f);
                    radial = radial.sqrMagnitude > 1e-4f ? radial.normalized : Vector3.down;
                    Vector3 pivot = new Vector3(0f, R, za) + radial * ra * 0.7f;
                    var rot = Quaternion.LookRotation(dir, Mathf.Abs(dir.y) > 0.98f ? Vector3.forward : Vector3.up);
                    int parent = seg;
                    for (int k = 0; k < nParts; k++)
                    {
                        float r0 = rb * Mathf.Lerp(1f, d.taper, k / (float)nParts), r1 = rb * Mathf.Lerp(1f, d.taper, (k + 1f) / nParts);
                        var lp = new LimbPart
                        {
                            limb = li, side = side, parent = parent, pivot = pivot, rotation = rot,
                            length = partLen, radiusBase = r0, radiusTip = r1, bend = bend, bendLimitedBy = by, tip = k == nParts - 1,
                        };
                        // Frustum of concentric layers.
                        float V = Mathf.PI * partLen / 3f * (r0 * r0 + r0 * r1 + r1 * r1);
                        float ravg = 0.5f * (r0 + r1);
                        float inner = 0f;
                        foreach (var kind in LimbKinds)
                        {
                            var t = tissues[(int)kind];
                            if (t == null) continue;
                            float fo = f[(int)kind];
                            if (fo <= inner) continue;
                            float v = V * (fo * fo - inner * inner);
                            vol[(int)kind] += v;
                            area[(int)kind] += 2f * Mathf.PI * ravg * fo * partLen;
                            lp.mass += v * t.density;
                            inner = fo;
                        }
                        // The muscle at its base (between the core and the muscle's outer radius) turns this joint.
                        float rc = r0 * f[(int)LayerKind.Cartilage], rm = r0 * f[(int)LayerKind.Muscle];
                        lp.torque = muscle.tensileStrength * 1e6f * Mathf.PI * (rm * rm - rc * rc) * rm * MuscleLever * b.leverBonus;
                        if (lp.tip && d.claw > 0f)
                        {
                            lp.claw = d.claw * r1;
                            float cr = r1 * 0.5f, cv = Mathf.PI * cr * cr * lp.claw / 3f;
                            vol[(int)hard] += cv;
                            lp.mass += cv * tissues[(int)hard].density;
                            lp.gripBonus = 1f + Mathf.Min(1f, d.claw * 0.4f) * Mathf.Clamp01(tissues[(int)hard].hardness / 5f + 0.3f);
                        }
                        parts.Add(lp);
                        parent = segCount + parts.Count - 1;
                        pivot += dir * partLen;
                    }
                }
            }
            b.limbParts = parts.ToArray();
        }

        static void BuildWeapons(CreatureBody b, CreaturePlan p, Tissue[] tissues, List<float> jz, float[] vol, float[] segMass)
        {
            if (p.weapons == null || p.weapons.Count == 0) return;
            float R = p.radius, L = p.length;
            var hard = HardTissue(tissues);
            var t = tissues[(int)hard];
            var list = new List<BuiltWeapon>();
            for (int wi = 0; wi < p.weapons.Count && wi < CreaturePlan.MaxWeapons; wi++)
            {
                var d = p.weapons[wi];
                float u = d.kind == WeaponKind.Horn ? 0.9f : Mathf.Clamp(d.position, 0.05f, 0.95f);
                float z = u * L;
                float rw = R * p.Profile(u) * p.RadiusScale(z, jz);
                float a = d.angle * Mathf.Deg2Rad;
                float forward = d.kind == WeaponKind.Horn ? 0.6f : 0f;   // horns point forwards
                for (int side = d.paired ? -1 : 0; side <= (d.paired ? 1 : 0); side += d.paired ? 2 : 1)
                {
                    Vector3 radial = side != 0 ? new Vector3(side * Mathf.Cos(a), Mathf.Sin(a), 0f) : new Vector3(0f, a >= 0f ? 1f : -1f, 0f);
                    Vector3 dir = (radial + Vector3.forward * forward).normalized;
                    float len = d.length * R;
                    var w = new BuiltWeapon
                    {
                        def = d, side = side, segment = p.SegmentAt(z, jz), pivot = new Vector3(0f, R, z) + radial * rw * 0.9f, direction = dir,
                        length = len, baseRadius = Mathf.Min(rw * 0.6f, len * (0.45f - 0.3f * d.sharpness)), material = hard,
                        hardness = t.hardness, sharpness = d.sharpness,
                        damage = d.sharpness >= 0.5f ? DamageType.Piercing : DamageType.Bludgeoning,
                    };
                    float v = Mathf.PI * w.baseRadius * w.baseRadius * len / 3f;
                    vol[(int)hard] += v;
                    w.mass = v * t.density;
                    segMass[w.segment] += w.mass;
                    list.Add(w);
                }
            }
            b.weapons = list.ToArray();
        }

        /// <summary>Upkeep per kg per day of organ tissue (nerve tissue is expensive).</summary>
        public const float EyeUpkeepPerKg = 0.15f, NoseUpkeepPerKg = 0.1f, HeartUpkeepPerKg = 0.06f;
        /// <summary>The default creature's eye and nose radius (m): the yardstick for sight and smell.</summary>
        const float DefaultEyeRadius = 0.018f, DefaultNoseRadius = 0.015f;

        static void BuildOrgans(CreatureBody b, CreaturePlan p, List<float> jz, float[] segMass, Tissue muscle)
        {
            float R = p.radius;
            int head = jz.Count, middle = p.SegmentAt(p.length * 0.5f, jz);
            const float density = 1050f;
            float tube = b.mass;
            var list = new List<Organ>();
            float er = p.eyeSize * R, nr = p.noseSize * R;
            float eyeMass = 2f * 4f / 3f * Mathf.PI * er * er * er * density;
            list.Add(new Organ { kind = OrganKind.Eyes, mass = eyeMass, upkeep = eyeMass * EyeUpkeepPerKg, segment = head,
                                 effect = Mathf.Min(3f, 0.3f + 0.7f * Mathf.Sqrt(er / DefaultEyeRadius)), durability = eyeMass * 40f });
            float noseMass = 4f / 3f * Mathf.PI * nr * nr * nr * density;
            list.Add(new Organ { kind = OrganKind.Nose, mass = noseMass, upkeep = noseMass * NoseUpkeepPerKg, segment = head,
                                 effect = Mathf.Min(3f, 0.3f + 0.7f * Mathf.Sqrt(nr / DefaultNoseRadius)), durability = noseMass * 40f });
            float heartMass = 0.01f * tube * Mathf.Max(0.05f, p.heartSize);
            list.Add(new Organ { kind = OrganKind.Heart, mass = heartMass, upkeep = heartMass * HeartUpkeepPerKg, segment = middle,
                                 effect = Mathf.Clamp(Mathf.Sqrt(p.heartSize), 0.3f, 2f), vital = true, durability = heartMass * 20f });
            // The brain: its energy is already paid per neuron and connection (CreatureBrain), so no extra upkeep here. Vital.
            float brainMass = 0.004f * tube;
            list.Add(new Organ { kind = OrganKind.Brain, mass = brainMass, upkeep = 0f, segment = head, effect = 1f, vital = true, durability = brainMass * 20f });
            foreach (var o in list)
            {
                b.mass += o.mass;
                b.energyUpkeep += o.upkeep;
                b.cost += o.mass * muscle.buildCostPerKg;
                segMass[o.segment] += o.mass;
            }
            // Eye placement: forward eyes overlap (a narrow view that judges distance far off); side eyes see nearly all round.
            float side = Mathf.Clamp01(p.eyeAngle);
            b.fieldOfView = 100f + 230f * side;
            b.eyeRangeFactor = 1.25f - 0.5f * side;
            // Camouflage: pigment cells in the skin, cheap but not free.
            b.camouflageUpkeep = 0.005f * p.camouflage * p.camouflage * b.skinStats.mass;
            b.energyUpkeep += b.camouflageUpkeep;
            // Skin toxin: costly to make (squared), sickens whoever eats it.
            b.toxinUpkeep = 0.01f * p.toxin * p.toxin * b.skinStats.mass;
            b.energyUpkeep += b.toxinUpkeep;
            b.organs = list.ToArray();
            b.sight = list[0].effect;
            b.smell = list[1].effect;
            b.endurance = list[2].effect;
        }
    }
}
