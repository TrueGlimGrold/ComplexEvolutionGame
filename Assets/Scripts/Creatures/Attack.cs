using System;
using System.Collections.Generic;
using Evolution.Creatures.Trials;
using UnityEngine;

namespace Evolution.Creatures
{
    public enum AttackSource { Mouth, Horn, Spike, Claw }

    /// <summary>One way a creature can hurt another: a bite, a horn thrust, a spike swing or a claw swipe.</summary>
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
        /// <summary>The strike pattern that won the attack trial, and its recorded animation.</summary>
        public GaitGenome motion;
        public Gait animation;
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

        /// <summary>Everything this body can attack with: the mouth, every weapon (one side of a pair) and every clawed limb.</summary>
        public static List<Attack> Options(CreatureBody b)
        {
            var list = new List<Attack>();
            int segs = b.boneZ.Length, head = segs - 1;
            float headLen = b.plan.length - b.boneZ[head];
            var mouthType = b.mouthType == MouthType.Tearing ? DamageType.Slashing : b.mouthType == MouthType.Piercing ? DamageType.Piercing : DamageType.Bludgeoning;
            list.Add(new Attack
            {
                name = $"{b.mouthType.ToString().ToLower()} bite", source = AttackSource.Mouth, type = mouthType, hardness = b.mouthHardness,
                sharpness = b.plan.mouthSharpness, part = head, localTip = new Vector3(0f, 0f, headLen), strikeMass = 0.5f * PartMass(b, head),
            });
            var seenWeapon = new HashSet<WeaponDef>();
            foreach (var w in b.weapons)
            {
                if (w.side < 0 || !seenWeapon.Add(w.def)) continue;
                b.RestPose(w.segment, out Vector3 segPos, out _);
                list.Add(new Attack
                {
                    name = w.def.kind.ToString().ToLower() + (b.weapons.Length > 2 ? $" {list.Count}" : ""), source = w.def.kind == WeaponKind.Horn ? AttackSource.Horn : AttackSource.Spike,
                    type = w.damage, hardness = w.hardness, sharpness = w.sharpness, part = w.segment,
                    localTip = w.pivot + w.direction * w.length - segPos, strikeMass = 0.5f * PartMass(b, w.segment),
                });
            }
            for (int i = 0; i < b.limbParts.Length; i++)
            {
                var lp = b.limbParts[i];
                if (!lp.tip || lp.claw <= 0f || lp.side < 0) continue;
                list.Add(new Attack
                {
                    name = $"claw (limb {lp.limb + 1})", source = AttackSource.Claw, type = DamageType.Slashing,
                    hardness = ClawHardness(b), sharpness = 0.8f, part = segs + i,
                    localTip = lp.rotation * new Vector3(0f, 0f, lp.length + lp.claw), strikeMass = 0.5f * lp.mass,
                });
            }
            return list;
        }

        static float ClawHardness(CreatureBody b)
        {
            var l = b.Layer(LayerKind.Chitin) ?? b.Layer(LayerKind.Bone) ?? b.Layer(LayerKind.Skin);
            return l.tissue.hardness;
        }

        static float PartMass(CreatureBody b, int part) => part < b.boneZ.Length ? b.segmentMass[part] : b.limbParts[part - b.boneZ.Length].mass;

        /// <summary>A rough profile before the attack trial has run: every attack strikes at 1 m/s once a second.</summary>
        public static AttackProfile Estimate(CreatureBody b)
        {
            var p = new AttackProfile { estimated = true };
            foreach (var a in Options(b))
            {
                a.estimated = true;
                a.impactSpeed = 1f;
                Score(a, 1f, 1f, b.plan.length * 0.5f + a.localTip.magnitude);
                p.attacks.Add(a);
            }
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

    /// <summary>
    /// The attack trial (roadmap steps 67-68): for each attack the body has, ten strike patterns are tried in a short physics
    /// test (the gait race's rigid body, 2.4 s each). The striking point's fastest speed gives the impact energy, the pattern's
    /// cycle gives the hits per second, and the pattern with the most damage per second wins; its movement is kept as the
    /// attack animation. The result is an <see cref="AttackProfile"/>.
    /// </summary>
    public sealed class AttackTrial : ITrial
    {
        public const string KindName = "Attack trial";
        public const float Seconds = 2.4f;
        public const int Variants = 10;
        /// <summary>Faster than this is physics noise, not a strike.</summary>
        public const float MaxSpeed = 8f;

        readonly System.Random _rng;
        readonly Action<AttackProfile, bool> _onDone;
        readonly List<Attack> _options;
        AttackProfile _result;
        GaitRace _race;
        int _option = -1;
        int _steps;

        public string Kind => KindName;
        public CreatureForm Form { get; }
        public ulong Key { get; }
        public bool UseCache => true;
        public bool Started => _option >= 0;
        public bool Done { get; private set; }
        public float Progress => Done ? 1f : _steps / (float)Mathf.Max(1, TotalSteps);
        public int TotalSteps => _options.Count * Mathf.RoundToInt(Seconds / GaitRace.StepSeconds);
        public AttackProfile Result => _result;

        public AttackTrial(CreatureForm form, int seed, Action<AttackProfile, bool> onDone)
        {
            Form = form;
            _rng = new System.Random(seed);
            _onDone = onDone;
            _options = AttackProfile.Options(form.body);
            Key = KeyOf(form.body, _options);
        }

        public static ulong KeyOf(CreatureBody b, List<Attack> options)
        {
            ulong h = GaitTrial.BodyKey(b) ^ 0x9e3779b97f4a7c15UL;
            void Add(float v)
            {
                long q = (long)Math.Round(v * 10000.0);
                for (int i = 0; i < 8; i++) { h ^= (byte)(q >> (i * 8)); h *= 1099511628211UL; }
            }
            foreach (var a in options) { Add((int)a.source); Add((int)a.type); Add(a.hardness); Add(a.sharpness); Add(a.part); Add(a.localTip.x); Add(a.localTip.y); Add(a.localTip.z); Add(a.strikeMass); }
            return h;
        }

        public void Begin()
        {
            if (Started || Done) return;
            _result = new AttackProfile();
            if (Form.body.GaitJoints <= 0) { Done = true; return; }
            NextOption();
        }

        void NextOption()
        {
            _race?.Dispose();
            _race = null;
            _option++;
            if (_option >= _options.Count) { Done = true; return; }
            var variants = new List<GaitGenome>();
            for (int i = 0; i < Variants; i++) variants.Add(GaitGenome.RandomStrike(Form.body.GaitJoints, _rng));
            _race = new GaitRace(Form.body, variants, GaitRace.HiddenOrigin, Seconds);
        }

        public void Step()
        {
            if (Done) return;
            if (!Started) Begin();
            if (_race == null) return;
            _race.StepOnce();
            _steps++;
            if (_race.Done)
            {
                Judge(_options[_option], _race);
                NextOption();
            }
        }

        /// <summary>Picks the strike pattern that does the most damage per second and records it into the attack.</summary>
        void Judge(Attack a, GaitRace race)
        {
            int best = -1; float bestDps = -1f, bestSpeed = 0f, bestReach = 0f;
            float L = Form.body.plan.length;
            for (int v = 0; v < race.Variants; v++)
            {
                if (race.Failed(v)) continue;
                int frames = race.RecordedFrames(v);
                if (frames < 4) continue;
                Vector3 start = race.RecordedPosition(v, 0, 0) + new Vector3(0f, 0f, L * 0.5f);
                Vector3 prev = Tip(race, v, 0, a);
                float top = 0f, reach = 0f;
                int skip = Mathf.RoundToInt(0.2f / GaitRace.RecordDt);
                for (int f = 1; f < frames; f++)
                {
                    Vector3 tip = Tip(race, v, f, a);
                    float speed = (tip - prev).magnitude / GaitRace.RecordDt;
                    prev = tip;
                    reach = Mathf.Max(reach, (tip - start).magnitude);
                    if (f > skip && speed <= MaxSpeed) top = Mathf.Max(top, speed);
                }
                float hits = 1f / race.genomes[v].period;
                float dps = 0.5f * a.strikeMass * top * top * a.TypeFactor * hits;
                if (dps > bestDps) { bestDps = dps; best = v; bestSpeed = top; bestReach = reach; }
            }
            if (best < 0)
            {
                AttackProfile.Score(a, 0.3f, 0.5f, L * 0.5f);   // nothing worked: a feeble lunge
                a.estimated = true;
            }
            else
            {
                AttackProfile.Score(a, bestSpeed, 1f / race.genomes[best].period, bestReach);
                a.motion = race.genomes[best];
                a.animation = race.RecordingAsGait(best);
            }
            _result.attacks.Add(a);
        }

        static Vector3 Tip(GaitRace race, int v, int frame, Attack a) =>
            race.RecordedPosition(v, frame, a.part) + race.RecordedRotation(v, frame, a.part) * a.localTip;

        public object Complete()
        {
            Done = true;
            if (_result == null) _result = AttackProfile.Estimate(Form.body);
            _onDone?.Invoke(_result, false);
            return _result;
        }

        public void CompleteFromCache(object cached)
        {
            Done = true;
            _result = cached as AttackProfile;
            _onDone?.Invoke(_result, true);
        }

        public void Dispose()
        {
            _race?.Dispose();
            _race = null;
        }
    }
}
