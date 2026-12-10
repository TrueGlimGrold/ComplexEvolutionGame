using System;
using System.Collections.Generic;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>One layer a hit has to get through on its way in.</summary>
    public struct LayerHit
    {
        public LayerKind kind;
        public Tissue tissue;
        public float thickness;   // m
    }

    public enum HitPartKind { Segment, Limb, Organ }

    /// <summary>A part of a body that can be hit and damaged.</summary>
    public class HitPart
    {
        public string name;
        public HitPartKind kind;
        /// <summary>Segment index, limb part index, or (int)<see cref="OrganKind"/>.</summary>
        public int index;
        /// <summary>For an organ inside a segment: that segment's index in <see cref="DamageProfile.parts"/> (-1 = on the surface).</summary>
        public int host = -1;
        /// <summary>Surface parts: the share of hits that land here (by exposed area). Internal organs: the chance a hit on the host reaches it.</summary>
        public float coverage;
        /// <summary>Damage it takes (after its layers) before it stops working.</summary>
        public float hp;
        /// <summary>Losing it kills.</summary>
        public bool vital;
        /// <summary>Layers in front of it, outermost first (for an internal organ: the host's inner layers; the host's outer layers come first).</summary>
        public LayerHit[] layers;
    }

    /// <summary>
    /// The durability trial (roadmap steps 61-63): how much of a hit each layer stops, by damage type, from its tissue.
    /// It is worked out from the numbers directly (layers are concentric tubes; no physics needed).
    /// </summary>
    public static class Durability
    {
        // Calibration: a default creature's skin (2 cm) stops about 5 J of each kind.
        public const float KBlunt = 100f, KPierce = 75f;
        /// <summary>Hit points per kg^(2/3) of a part (bigger parts take more damage before they fail).</summary>
        public const float HpPerKg = 20f;

        /// <summary>
        /// Joules of a hit a layer stops.
        /// Bludgeoning: heavy, springy, soft, tough layers soak up a blow (density, elasticity, hardness, toughness, thickness).
        /// Piercing: hard, strong layers turn a point (hardness, tensile strength, thickness).
        /// </summary>
        public static float Resist(Tissue t, float thickness, DamageType type)
        {
            if (t == null || thickness <= 0f) return 0f;
            switch (type)
            {
                // Soft layers cushion a blow; hard ones pass it on (3 / (1 + hardness)).
                case DamageType.Bludgeoning: return KBlunt * thickness * (t.density / 1000f) * (1f + 2f * t.elasticity) * (0.6f + 0.08f * t.toughness) * 3f / (1f + t.hardness);
                default: return KPierce * thickness * t.hardness * (1f + t.tensileStrength / 10f);   // piercing; tensile strength in MPa
            }
        }

        /// <summary>What is left of a hit after these layers (0 if they stop it).</summary>
        public static float Pass(float damage, LayerHit[] layers, DamageType type)
        {
            if (layers == null) return damage;
            foreach (var l in layers)
            {
                float r = Resist(l.tissue, l.thickness, type);
                if (damage <= r) return 0f;
                damage -= r;
            }
            return damage;
        }

        /// <summary>The hit needed at the surface of these layers to deliver <paramref name="behind"/> behind them (the inverse of <see cref="Pass"/>).</summary>
        public static float Needed(float behind, LayerHit[] layers, DamageType type)
        {
            if (layers == null) return behind;
            float need = behind;
            for (int i = layers.Length - 1; i >= 0; i--)
            {
                need += Resist(layers[i].tissue, layers[i].thickness, type);
            }
            return need;
        }

        public static float Hp(float massKg) => HpPerKg * Mathf.Pow(Mathf.Max(1e-4f, massKg), 2f / 3f);
    }

    /// <summary>
    /// A form's durability, cached (roadmap steps 64-66): every part that can be hit, the layers in front of it, its hit
    /// points, and the damage of each type needed to disable it or to kill.
    /// </summary>
    public class DamageProfile
    {
        public const int Types = 2;
        public HitPart[] parts;
        /// <summary>Total damage to body segments that kills, whatever the parts.</summary>
        public float totalHp;
        /// <summary>Smallest single hit of each <see cref="DamageType"/> that kills (through a vital organ, or by sheer damage).</summary>
        public readonly float[] killDamage = new float[Types];
        /// <summary>What a kill of each type goes through ("heart", "brain", "wounds").</summary>
        public readonly string[] killedBy = new string[Types];
        public int segments;
        /// <summary>Step 215: a body with one number of health (<see cref="Whole"/>).</summary>
        public bool whole;
        public float[] measuredHealth;
        /// <summary>What wounds do to a body with one number of health before it dies: 0 nothing, 1 slower only, 2 slower and bites less (as a wounded head did).</summary>
        public static int WholeEffects = 2;

        public int Find(HitPartKind kind, int index)
        {
            for (int i = 0; i < parts.Length; i++) if (parts[i].kind == kind && parts[i].index == index) return i;
            return -1;
        }

        /// <summary>The single hit of this type (at the surface) that disables the part.</summary>
        public float DisableDamage(int part, DamageType type)
        {
            var p = parts[part];
            float need = Durability.Needed(p.hp, p.layers, type);
            if (p.host >= 0) need = Durability.Needed(need, parts[p.host].layers, type);
            return need;
        }

        /// <summary>
        /// Step 215 (designer, 2026-12-09): a body's health as one number. No part of it is targeted: every blow takes from that
        /// number (after its outer tissue has soaked up what it can, as before), and too much damage in all kills.
        /// </summary>
        public static DamageProfile Whole(float hp, LayerHit[] outer = null)
        {
            hp = Mathf.Max(0.01f, hp);
            var prof = new DamageProfile
            {
                parts = new[] { new HitPart { name = "body", kind = HitPartKind.Segment, index = 0, coverage = 1f, hp = hp, layers = outer ?? new LayerHit[0] } },
                totalHp = hp, segments = 1, whole = true,
            };
            for (int t = 0; t < Types; t++) { prof.killDamage[t] = Durability.Needed(hp, prof.parts[0].layers, (DamageType)t); prof.killedBy[t] = "wounds"; }
            return prof;
        }

        /// <summary>
        /// Phase 26, step 230: health measured by the tolerance trials: the energy of blunt blows, and of sharp ones, the body takes
        /// before it is dead (no layers: its tissues are already in the measure). A hit takes its damage over that type's health.
        /// </summary>
        public static DamageProfile Measured(float blunt, float sharp)
        {
            float b = float.IsInfinity(blunt) || blunt <= 0f ? 1e6f : blunt, s = float.IsInfinity(sharp) || sharp <= 0f ? 1e6f : sharp;
            var prof = Whole(b);
            prof.measuredHealth = new float[Types];
            prof.measuredHealth[(int)DamageType.Bludgeoning] = b;
            prof.measuredHealth[(int)DamageType.Piercing] = s;
            for (int t = 0; t < Types; t++) prof.killDamage[t] = prof.measuredHealth[t];
            return prof;
        }

        /// <summary>Damage a hit of this type does to the health number (its raw damage through the layers, or over the measured health).</summary>
        public float Through(int part, float damage, DamageType type) =>
            measuredHealth != null ? parts[part].hp * damage / Mathf.Max(1e-6f, measuredHealth[(int)type]) : Durability.Pass(damage, parts[part].layers, type);

        /// <summary>
        /// Raw damage that kills a body with this profile, on average, from blows of <paramref name="blow"/> joules of each type in
        /// turn landing where they land (used once, to fit <see cref="Whole"/> to the default body's old many-part profile).
        /// </summary>
        public float EffectiveHp(float blow = 15f, int trials = 40)
        {
            var rng = new System.Random(1234);
            var form = new CreatureForm { damage = this };
            double sum = 0.0;
            bool wasQuiet = Combat.quiet;
            Combat.quiet = true;
            for (int k = 0; k < trials; k++)
            {
                var c = new Combatant(form, new float[parts.Length]);
                float dealt = 0f;
                for (int i = 0; i < 100000 && !c.Dead; i++) { Combat.Hit(c, blow, (DamageType)(i % Types), rng); dealt += blow; }
                sum += dealt;
            }
            Combat.quiet = wasQuiet;
            return (float)(sum / trials);
        }

        public static DamageProfile Compute(CreatureBody b)
        {
            var prof = new DamageProfile();
            var plan = b.plan;
            var list = new List<HitPart>();
            var jz = plan.JointZ();
            int segs = b.boneZ.Length;
            prof.segments = segs;
            var outer = new float[CreaturePlan.KindCount];
            var area = new List<float>();
            float L = plan.length, R = plan.radius;

            // Outer layers (skin, chitin, fat: outermost first) and inner layers (muscle, cartilage, bone) at a point of the body,
            // scaled to a radius.
            LayerHit[] Layers(float z, float radius, bool inner)
            {
                plan.Bounds(z, jz, outer);
                var l = new List<LayerHit>();
                var kinds = inner ? new[] { LayerKind.Muscle, LayerKind.Cartilage, LayerKind.Bone } : new[] { LayerKind.Skin, LayerKind.Chitin, LayerKind.Fat };
                foreach (var k in kinds)
                {
                    var layer = b.Layer(k);
                    if (layer == null) continue;
                    int ki = (int)k;
                    float innerEdge = 0f;
                    for (int j = ki - 1; j >= 0; j--) if (plan.Has(CreaturePlan.Order[j])) { innerEdge = outer[j]; break; }
                    float thick = (outer[ki] - innerEdge) * radius;
                    if (thick > 1e-5f) l.Add(new LayerHit { kind = k, tissue = layer.tissue, thickness = thick });
                }
                return l.ToArray();
            }

            for (int s = 0; s < segs; s++)
            {
                float z0 = b.boneZ[s], z1 = s + 1 < segs ? b.boneZ[s + 1] : L, zm = 0.5f * (z0 + z1);
                float r = R * plan.Profile(zm / L) * plan.RadiusScale(zm, jz);
                list.Add(new HitPart
                {
                    name = GaitGenome.SegmentName(s, segs), kind = HitPartKind.Segment, index = s,
                    hp = Durability.Hp(b.segmentMass[s]), layers = Layers(zm, r, false),
                });
                area.Add(2f * Mathf.PI * r * (z1 - z0));
            }
            for (int i = 0; i < b.limbParts.Length; i++)
            {
                var lp = b.limbParts[i];
                int host = lp.parent;
                while (host >= segs) host = b.limbParts[host - segs].parent;
                float zh = Mathf.Clamp(lp.pivot.z, 0f, L);
                list.Add(new HitPart
                {
                    name = $"limb {lp.limb + 1}{(lp.side < 0 ? " left" : lp.side > 0 ? " right" : "")} part {i + 1}", kind = HitPartKind.Limb, index = i,
                    hp = Durability.Hp(lp.mass), layers = Layers(zh, lp.radiusBase, false),
                });
                area.Add(2f * Mathf.PI * 0.5f * (lp.radiusBase + lp.radiusTip) * lp.length);
            }
            // Organs: eyes and nose are on the surface of the head (unprotected); the heart and brain sit inside a segment,
            // behind its outer and inner layers, and a hit on that segment reaches them only sometimes.
            foreach (var o in b.organs)
            {
                if (o.mass <= 1e-6f) continue;
                var part = new HitPart { name = o.kind.ToString().ToLowerInvariant(), kind = HitPartKind.Organ, index = (int)o.kind, hp = Durability.Hp(o.mass), vital = o.vital };
                if (o.kind == OrganKind.Eyes)
                {
                    float rr = plan.eyeSize * R;
                    part.layers = new LayerHit[0];
                    list.Add(part);
                    area.Add(Mathf.PI * rr * rr * 2f);
                }
                else
                {
                    float z0 = b.boneZ[o.segment], z1 = o.segment + 1 < segs ? b.boneZ[o.segment + 1] : L, zm = 0.5f * (z0 + z1);
                    float r = R * plan.Profile(zm / L) * plan.RadiusScale(zm, jz);
                    part.host = o.segment;
                    part.layers = Layers(zm, r, true);
                    part.coverage = Mathf.Clamp(3f * o.mass / Mathf.Max(0.01f, b.segmentMass[o.segment]), 0.05f, 0.5f);
                    list.Add(part);
                    area.Add(0f);
                }
            }
            float total = 0f;
            for (int i = 0; i < list.Count; i++) if (list[i].host < 0) total += area[i];
            for (int i = 0; i < list.Count; i++) if (list[i].host < 0) list[i].coverage = area[i] / Mathf.Max(1e-6f, total);
            prof.parts = list.ToArray();

            float segHp = 0f;
            for (int s = 0; s < segs; s++) segHp += prof.parts[s].hp;
            prof.totalHp = 0.6f * segHp;
            for (int t = 0; t < Types; t++)
            {
                var type = (DamageType)t;
                float best = float.MaxValue; string by = "wounds";
                for (int s = 0; s < segs; s++)
                {
                    float d = Durability.Needed(prof.totalHp, prof.parts[s].layers, type);
                    if (d < best) { best = d; by = "wounds"; }
                }
                for (int i = 0; i < prof.parts.Length; i++)
                {
                    if (!prof.parts[i].vital) continue;
                    float d = prof.DisableDamage(i, type);
                    if (d < best) { best = d; by = prof.parts[i].name; }
                }
                prof.killDamage[t] = best;
                prof.killedBy[t] = by;
            }
            return prof;
        }
    }

    /// <summary>
    /// A creature's wounds: damage per part of its <see cref="DamageProfile"/> and what they do to it
    /// (roadmap step 71): blinded eyes see less, a lost nose smells less, wounded legs and body crawl slower,
    /// a wounded head bites less. A disabled vital organ, or too much damage in all, kills.
    /// </summary>
    public static class Wounds
    {
        public static float Health(DamageProfile p, float[] dmg, int part) =>
            dmg == null || part < 0 ? 1f : 1f - Mathf.Clamp01(dmg[part] / Mathf.Max(1e-4f, p.parts[part].hp));

        public static float SegmentDamage(DamageProfile p, float[] dmg)
        {
            if (dmg == null) return 0f;
            float s = 0f;
            for (int i = 0; i < p.segments; i++) s += dmg[i];
            return s;
        }

        /// <summary>null if alive, otherwise what killed it.</summary>
        public static string Fatal(DamageProfile p, float[] dmg)
        {
            if (dmg == null) return null;
            for (int i = 0; i < p.parts.Length; i++)
                if (p.parts[i].vital && dmg[i] >= p.parts[i].hp) return p.parts[i].name;
            return SegmentDamage(p, dmg) >= p.totalHp ? "wounds" : null;
        }

        public struct Effects
        {
            public float sight, speed, bite;
            public static readonly Effects None = new Effects { sight = 1f, speed = 1f, bite = 1f };
        }

        /// <summary>Multipliers on sight range, speed and bite rate from the damage.</summary>
        public static Effects Of(CreatureBody b, DamageProfile p, float[] dmg)
        {
            if (dmg == null) return Effects.None;
            var e = Effects.None;
            int eyes = p.Find(HitPartKind.Organ, (int)OrganKind.Eyes);
            if (eyes >= 0 && b.sight > 0f) e.sight = Mathf.Lerp(0.3f, b.sight, Health(p, dmg, eyes)) / b.sight;
            // Body: crawling suffers with the share of the body's hit points lost; legs more so.
            float segLost = 0f, segHp = 0f, limbLost = 0f, limbHp = 0f;
            for (int i = 0; i < p.parts.Length; i++)
            {
                var part = p.parts[i];
                float lost = Mathf.Min(dmg[i], part.hp);
                if (part.kind == HitPartKind.Segment) { segLost += lost; segHp += part.hp; }
                else if (part.kind == HitPartKind.Limb) { limbLost += lost; limbHp += part.hp; }
            }
            e.speed = (1f - 0.5f * segLost / Mathf.Max(1e-4f, segHp)) * (limbHp > 0f ? 1f - 0.7f * limbLost / limbHp : 1f);
            e.bite = Mathf.Lerp(0.3f, 1f, Health(p, dmg, p.segments - 1));
            if (p.whole && DamageProfile.WholeEffects < 2) e.bite = 1f;
            if (p.whole && DamageProfile.WholeEffects < 1) e.speed = 1f;
            return e;
        }

        /// <summary>
        /// Heals for <paramref name="days"/> (roadmap step 72): each damaged part mends a share of its hit points a day, as long as
        /// there is energy and protein to pay for it. Returns the hit points healed (the caller charges the cost).
        /// </summary>
        public static float Heal(DamageProfile p, float[] dmg, float fractionPerDay, float days, float affordable)
        {
            if (dmg == null || affordable <= 0f) return 0f;
            float healed = 0f;
            for (int i = 0; i < dmg.Length && healed < affordable; i++)
            {
                if (dmg[i] <= 0f) continue;
                float h = Mathf.Min(dmg[i], p.parts[i].hp * fractionPerDay * days, affordable - healed);
                dmg[i] -= h;
                healed += h;
            }
            return healed;
        }

        public static bool Any(float[] dmg)
        {
            if (dmg == null) return false;
            foreach (var d in dmg) if (d > 0f) return true;
            return false;
        }
    }

    /// <summary>One side of a fight: a form plus its (current, shared) wounds.</summary>
    public class Combatant
    {
        public readonly string name;
        public readonly CreatureForm form;
        /// <summary>Damage per part of the form's damage profile (changed by the fight; pass a creature's own array to keep it).</summary>
        public readonly float[] damage;
        public string deathCause;
        public bool Dead => deathCause != null;
        public int hitsLanded, partsDisabled;
        /// <summary>Damage it deals compared to a full-grown adult of its form (a baby hits weaker; roadmap step 94).</summary>
        public float strength = 1f;
        /// <summary>How much more damage it takes to wound it than its form's profile says (a baby has fewer hit points: less than 1).</summary>
        public float toughness = 1f;

        public Combatant(CreatureForm form, float[] damage = null, string name = null)
        {
            this.form = form;
            this.name = name ?? form.name ?? "creature";
            this.damage = damage ?? new float[form.damage.parts.Length];
            deathCause = Wounds.Fatal(form.damage, this.damage);
        }

        public Attack Attack => (form.attacks ?? AttackProfile.Estimate(form.body)).Best;
    }

    public class FightResult
    {
        public Combatant a, b;
        public float seconds;
        public readonly List<string> log = new List<string>();
        public Combatant Winner => a.Dead && !b.Dead ? b : b.Dead && !a.Dead ? a : null;
    }

    /// <summary>
    /// The abstract combat resolver (roadmap step 70): two cached attack profiles against two cached damage profiles.
    /// Each side strikes at its best attack's rate (the longer reach strikes first); each hit lands on a part chosen by
    /// exposed area, loses force in that part's layers, damages it and perhaps an organ behind it. No physics.
    /// </summary>
    public static class Combat
    {
        /// <summary>
        /// One blow (designer, 2026-12-08): the attacker lands one hit of its best attack, as its ability card measured it (damage per
        /// hit at its measured impact speed and type; a wounded attacker hits weaker), and the struck body's hard points hit back.
        /// How often blows come (the attack's hits per second), who is in reach and who runs is the encounter's business
        /// (<see cref="CreaturePopulation.Encounter"/>). Returns what happened.
        /// </summary>
        /// <summary>No descriptions: the world's encounters log nothing, and building the text was most of a blow's cost.</summary>
        [ThreadStatic] public static bool quiet;

        public static string Blow(Combatant att, Combatant def, System.Random rng)
        {
            var atk = att.Attack;
            if (atk == null || att.Dead || def.Dead) return null;
            var fx = Wounds.Of(att.form.body, att.form.damage, att.damage);
            float dmg = atk.damagePerHit * att.strength * (atk.source == AttackSource.Intake ? fx.bite : 0.4f + 0.6f * fx.speed);
            string what = Hit(def, dmg, atk.type, rng);
            att.hitsLanded++;
            if (!att.Dead && !def.Dead)
            {
                float spikes = PointRetaliation(def.form) * def.strength;
                if (spikes > 0f) { string back = Hit(att, spikes, DamageType.Piercing, rng); if (!quiet) what += $"; its points hit back ({spikes:0.0} J): " + back; }
            }
            if (quiet) return null;
            return $"{att.name} {atk.name} ({atk.type.ToString().ToLower()}, {dmg:0.0} J): {what}";
        }

        /// <summary>
        /// Two bodies striking each other until one dies (or the time runs out). Not how bodies meet in the world (there each one
        /// attacks for as long as it decides to: <see cref="CreaturePopulation.Encounter"/>); used to measure how long a body takes to bring another down.
        /// </summary>
        public static FightResult Resolve(Combatant a, Combatant b, System.Random rng, float maxSeconds = 30f, bool log = false)
        {
            var res = new FightResult { a = a, b = b };
            var aa = a.Attack; var ab = b.Attack;
            if (aa == null && ab == null) return res;   // neither can hit
            // A body with no attack never hits: it just takes the blows.
            float ia = aa != null ? 1f / Mathf.Max(0.05f, aa.hitsPerSecond) : float.PositiveInfinity, ib = ab != null ? 1f / Mathf.Max(0.05f, ab.hitsPerSecond) : float.PositiveInfinity;
            float ra = aa?.reach ?? -1f, rb = ab?.reach ?? -1f;
            float ta = aa == null ? float.PositiveInfinity : ra >= rb ? 0f : 0.5f * ia, tb = ab == null ? float.PositiveInfinity : rb > ra ? 0f : 0.5f * ib;
            while (!a.Dead && !b.Dead)
            {
                bool aFirst = ta <= tb;
                float t = aFirst ? ta : tb;
                if (t > maxSeconds) break;
                res.seconds = t;
                var (att, def, atk) = aFirst ? (a, b, aa) : (b, a, ab);
                // A wounded attacker hits weaker.
                var fx = Wounds.Of(att.form.body, att.form.damage, att.damage);
                float dmg = atk.damagePerHit * att.strength * (atk.source == AttackSource.Intake ? fx.bite : 0.4f + 0.6f * fx.speed);
                string what = Hit(def, dmg, atk.type, rng);
                att.hitsLanded++;
                // Striking a body with hard points hurts: its points hit back (roadmap step 85; Phase 20: points are hard cones of tissue).
                if (!att.Dead && !def.Dead)
                {
                    float spikes = PointRetaliation(def.form) * def.strength;
                    if (spikes > 0f) what += $"; its points hit back ({spikes:0.0} J): " + Hit(att, spikes, DamageType.Piercing, rng);
                }
                if (log) res.log.Add($"{t:0.0} s: {att.name} {atk.name} ({atk.type.ToString().ToLower()}, {dmg:0.0} J): {what}");
                if (aFirst) ta += ia; else tb += ib;
            }
            return res;
        }

        /// <summary>
        /// Joules of piercing damage a body's points deal back to whoever strikes it: every cone of its exact body that sticks out
        /// (not a jointed limb part), longer against its parent's thickness and harder hurting more. Old-style bodies have none.
        /// </summary>
        public static float PointRetaliation(CreatureForm f)
        {
            var g = f?.graph;
            if (g == null) return 0f;
            float d = 0f;
            for (int i = 0; i < g.sections.Count; i++)
            {
                var s = g.sections[i];
                if (s.shape != Body.SectionShape.Cone || s.parent < 0 || s.layers.Count == 0) continue;
                if (s.joint != null && s.joint.kind != Body.JointKind.Fused) continue;   // a jointed part is a limb, not a point
                float thick = Mathf.Max(0.01f, g.sections[s.parent].MaxRadius);
                float hard = g.Outer(s).hardness;
                d += 2f * (s.Length / thick) * (hard / 5f) * 1.3f;
            }
            return d;
        }

        /// <summary>One hit on a combatant: picks the part, applies the damage through its layers. Returns what happened.</summary>
        public static string Hit(Combatant target, float damage, DamageType type, System.Random rng)
        {
            var p = target.form.damage;
            double roll = rng.NextDouble(), acc = 0.0;
            int part = 0;
            for (int i = 0; i < p.parts.Length; i++)
            {
                if (p.parts[i].host >= 0) continue;
                acc += p.parts[i].coverage;
                if (roll <= acc) { part = i; break; }
                part = i;
            }
            var hp = p.parts[part];
            bool wasOk = target.damage[part] < hp.hp;
            float d1 = p.Through(part, damage, type) / Mathf.Max(0.05f, target.toughness);
            target.damage[part] += d1;
            string what = quiet ? null : d1 <= 0f ? $"stopped by the {hp.name}'s {(hp.layers.Length > 0 ? hp.layers[0].kind.ToString().ToLower() : "surface")}" : $"{hp.name} -{d1:0.0}";
            if (wasOk && target.damage[part] >= hp.hp) { target.partsDisabled++; if (!quiet) what += $" ({hp.name} disabled)"; }
            // Deeper: organs inside this segment.
            if (hp.kind == HitPartKind.Segment && d1 > 0f)
                for (int i = 0; i < p.parts.Length; i++)
                {
                    var o = p.parts[i];
                    if (o.host != part || rng.NextDouble() > o.coverage) continue;
                    float d2 = Durability.Pass(d1, o.layers, type);
                    if (d2 <= 0f) continue;
                    bool ok = target.damage[i] < o.hp;
                    target.damage[i] += d2;
                    if (!quiet) what += $", {o.name} -{d2:0.0}";
                    if (ok && target.damage[i] >= o.hp) { target.partsDisabled++; if (!quiet) what += $" ({o.name} disabled)"; }
                }
            target.deathCause = Wounds.Fatal(p, target.damage);
            if (target.Dead && !quiet) what += $" - {target.name} is killed ({target.deathCause})";
            return what;
        }
    }
}
