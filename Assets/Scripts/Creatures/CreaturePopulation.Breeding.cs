using System.Collections.Generic;
using Evolution.Creatures.Trials;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// Reproduction: life stages and growth (Phase 9), and asexual offspring (Phase 16, step 162).
    /// </summary>
    public partial class CreaturePopulation
    {
        public int babiesBorn;

        // ---------------- Life stages (roadmap step 94) ----------------

        /// <summary>Days a form takes to grow from birth to full size.</summary>
        public float MaturityDays(CreatureForm f) => Mathf.Max(1f, f.body.lifespanDays * _sim.settings.maturityFraction);

        public CreatureStage Stage(Creature c)
        {
            if (c.growth < 0.5f) return CreatureStage.Baby;
            if (c.growth < 0.999f) return CreatureStage.Juvenile;
            return c.age >= c.form.body.lifespanDays * _sim.settings.elderFraction ? CreatureStage.Elder : CreatureStage.Adult;
        }

        /// <summary>1 until it's an elder, then falling to 0.5 at the end of its lifespan (slower, weaker).</summary>
        public float Decay(Creature c)
        {
            if (!_sim.settings.creatureLifeStages) return 1f;
            float life = c.form.body.lifespanDays, start = life * _sim.settings.elderFraction;
            if (c.age <= start) return 1f;
            return 1f - 0.5f * Mathf.Clamp01((c.age - start) / Mathf.Max(1f, life - start));
        }

        /// <summary>Its length compared to a grown adult's (mass scales with the cube of length).</summary>
        public static float LengthScale(Creature c) => c.growth >= 0.999f ? 1f : Mathf.Pow(c.growth, 1f / 3f);
        /// <summary>The damage it deals compared to an adult: proportional to its mass, less as an elder.</summary>
        public float Strength(Creature c) => c.growth * Decay(c);
        /// <summary>Hit points compared to an adult (they scale like mass^(2/3), as in the damage profile).</summary>
        public static float Toughness(Creature c) => c.growth >= 0.999f ? 1f : Mathf.Pow(c.growth, 2f / 3f);
        /// <summary>Walking speed compared to an adult: the gait race's walk scaled down to its length (the same strides, shorter).</summary>
        public float SpeedScale(Creature c) => LengthScale(c) * Decay(c);
        /// <summary>Bite rate compared to an adult (mouth area: mass^(2/3)).</summary>
        public float BiteScale(Creature c) => Toughness(c) * Decay(c);
        /// <summary>Its body length now.</summary>
        public static float Length(Creature c) => c.form.body.plan.length * LengthScale(c);

        /// <summary>A side's chance of winning a fight, counting how grown each side is.</summary>
        public float Odds(Creature me, Creature them) =>
            CombatOdds.WinChanceFromTimes(TimeToKill(me.form, them.form), TimeToKill(them.form, me.form), Strength(me), Toughness(me), Strength(them), Toughness(them));

        struct KillTime { public AttackProfile attacks; public DamageProfile damage; public float seconds; }
        readonly Dictionary<long, KillTime> _killTimes = new Dictionary<long, KillTime>();

        /// <summary>
        /// <see cref="CombatOdds.TimeToKill"/>, cached per pair of forms (roadmap step 100: sizing others up was the biggest cost
        /// with thousands of creatures). The cache entry is checked against the forms' current attack and damage profiles, so a
        /// finished attack trial is picked up straight away.
        /// </summary>
        float TimeToKill(CreatureForm attacker, CreatureForm defender)
        {
            if (attacker.id <= 0 || defender.id <= 0 || attacker.attacks == null) return CombatOdds.TimeToKill(attacker, defender);
            long key = ((long)attacker.id << 32) | (uint)defender.id;
            if (_killTimes.TryGetValue(key, out var k) && k.attacks == attacker.attacks && k.damage == defender.damage) return k.seconds;
            k = new KillTime { attacks = attacker.attacks, damage = defender.damage, seconds = CombatOdds.TimeToKill(attacker, defender) };
            _killTimes[key] = k;
            return k.seconds;
        }

        /// <summary>Drops cached kill times of forms that died out (called yearly).</summary>
        void PruneKillTimes()
        {
            if (_killTimes.Count < 20000) return;
            _killTimes.Clear();
        }

        /// <summary>
        /// A young creature grows towards the size for its age, paying for the new tissue with energy (at most half of what it
        /// has at a time): a hungry baby stops growing until it has eaten.
        /// </summary>
        void Grow(Creature c)
        {
            if (c.growth >= 1f) return;
            float birth = Mathf.Min(c.form.plan.birthSize, 1f);
            float target = Mathf.Min(1f, birth + (1f - birth) * c.age / MaturityDays(c.form));
            float want = target - c.growth;
            if (want <= 0f) return;
            float cost = Mathf.Max(1e-3f, c.form.body.cost);
            // Only from energy above a safety reserve (half its current body's cost), so growing never starves it.
            float spare = c.energy - 0.5f * c.growth * cost;
            if (spare <= 0f) return;
            float g = Mathf.Min(want, spare * 0.5f / cost);
            if (g <= 0f) return;
            c.energy -= g * cost;
            c.growth += g;
            if (c.growth >= 0.999f) c.growth = 1f;
        }

        // ---------------- Reproduction (roadmap step 162: asexual only) ----------------

        /// <summary>Offspring per Reproduce: always one (step 162). Kept as a method for the HUD and the history tables.</summary>
        public int LitterSize(CreatureForm f) => 1;

        /// <summary>What <paramref name="n"/> offspring cost the parent, as a fraction of its body's cost: each is its body at birth size plus a starting reserve of twice that. (With one parent per offspring instead of two,
        /// this keeps the cost of an offspring to the population where the old litters had it, so numbers grow about as fast as before.)</summary>
        public float LitterCost(CreatureForm f, int n) => n * 3f * (_sim.settings.creatureLifeStages ? f.plan.birthSize : 1f);

        /// <summary>
        /// Ready to reproduce: grown up, well fed (an offspring's cost plus half a body in reserve; more if it's short of some
        /// nutrient), stores at least partly full, and room in the world. This is the brain's "ready to reproduce" input; the
        /// Reproduce activity is masked out until it is true.
        /// </summary>
        public bool ReadyToBreed(Creature c, float diet)
        {
            var s = _sim.settings;
            if (c.growth < 0.999f || creatures.Count >= s.maxCreatures || c.insideOf != null) return false;
            float need = c.form.body.cost * (0.5f + LitterCost(c.form, 1)) * (1f + 0.5f * (1f - diet));
            return c.energy >= need && (!s.creatureNutrition || StoresAtLeast(c, s.breedingStoreFraction));
        }

        /// <summary>
        /// Reproduce: one offspring, a copy of the parent (mutated now and then) at its birth size, dropped beside it. The parent
        /// pays for its body, a starting reserve, and a share of its stores. There are no mates, no crossing and no sexes; a seed
        /// and a baby are the same thing.
        /// </summary>
        public void GiveBirth(Creature mother)
        {
            var s = _sim.settings;
            var mf = mother.form;
            var body = mf.body;
            float birth = s.creatureLifeStages ? mf.plan.birthSize : 1f;
            mother.energy -= LitterCost(mf, 1) * body.cost;
            mother.children++;
            births++;
            CreatureHistory.Add(mother, LifeEvent.GaveBirth, _sim.Day, null, 1);
            fx.Add(FxKind.Birth, mother, _sim.Day, 1);
            if (creatures.Count >= s.maxCreatures) return;
            var form = _rng.NextDouble() < s.creatureMutationChance ? NewForm(mf) : mf;
            var pos = mother.pos + Dir(mother.heading + 180f + Rand(-40f, 40f)) * body.plan.length * 0.6f;
            if (!_sim.world.InBounds(pos)) pos = mother.pos;
            if (InCave(mother)) pos = mother.pos;   // born on the same cave floor
            var baby = Spawn(pos, body.cost * 2f * birth, form, s.creatureNutrition ? 0.75f : 1f);
            baby.caveY = mother.caveY;
            baby.motherId = mother.id;
            InheritMemories(baby, mother);   // it knows the lines its parent knew
            CreatureHistory.Add(baby, LifeEvent.Born, _sim.Day, mother);
            baby.growth = birth;
            baby.heading = mother.heading + Rand(-90f, 90f);
            babiesBorn++;
            if (s.creatureNutrition)
                for (int i = 0; i < mother.stores.Length; i++) mother.stores[i] = Mathf.Max(0f, mother.stores[i] - baby.stores[i] * birth);
        }

        /// <summary>Mutates a form's body and brain in place (not yet registered). Returns what changed.</summary>
        string MutateDNA(CreatureForm f)
        {
            var s = _sim.settings;
            string m = CreatureTraits.Mutate(f, _rng, s.creatureMutationStrength, s.skinColour);
            if (s.creatureBrains) m += "; " + f.brain.Mutate(_rng, s.brainMutationStrength, s.brainNeuronMutationChance, s.brainMaxNeurons);
            f.UpdateGenome();
            return m;
        }

        /// <summary>Gives a new form its id, gait race (walking like its parent meanwhile), attack trial and species.</summary>
        CreatureForm RegisterForm(CreatureForm f, CreatureForm parent, string mutation)
        {
            f.mutation = mutation;
            f.id = _nextFormId++;
            f.name = "C" + f.id;
            f.parent = parent;
            f.bornYear = _sim.Years;
            forms.Add(f);
            if (f.Exact)
            {
                // Its own trials run in the background; until then it moves as its parent did.
                QueueAbilityCard(f);
                f.ability ??= parent.ability;
            }
            else
            {
                f.gait = parent.gait;
                QueueBodyRace(f, parent);
            }
            // Its attacks: the parent's until its own attack trial has run.
            f.attacks = parent.attacks;
            QueueAttackTrial(f, false);
            AssignSpecies(f);
            _sim.Log($"New creature form {f.name} ({SpeciesOf(f)?.name}) from {parent.name}: {mutation}. " +
                     $"Its gait race is queued; until then it walks like {parent.name}.");
            return f;
        }

        /// <summary>
        /// Phase 15: queues the universal trial suite for a new body (only with <see cref="SimSettings.abilityCards"/>), or runs it
        /// at once (<paramref name="now"/>: the founders, which must know how they can move when they arrive). Phase 16 movement reads it.
        /// </summary>
        public void QueueAbilityCard(CreatureForm f, bool now = false)
        {
            if (f == null || f.ability != null || (!_sim.settings.abilityCards && !f.Exact)) return;
            Body.BodyGraph g;
            try { g = f.Exact ? f.graph : Body.BodyConvert.FromCreature(f); } catch (System.Exception) { return; }
            var trial = new Body.Trials.AbilityTrial(g, (card, cached) => f.ability = card);
            if (now) abilityTrials.RunNow(trial); else abilityTrials.Enqueue(trial);
        }

        /// <summary>Queues a new body's gait race (in the background); until it finishes, it walks with the walk it has.</summary>
        void QueueBodyRace(CreatureForm f, CreatureForm parent)
        {
            var s = _sim.settings;
            QueueAbilityCard(f);
            f.gaitPending = true;
            trials.Enqueue(new GaitTrial(f, GaitLab.Challengers(parent.gait?.genome, f.GaitJoints, _rng), "new body", true, (res, cached) =>
            {
                f.gaitPending = false;
                var rec = Apply(f, res, !cached, cached ? "same body as before" : "new body");
                _sim.Log($"Creature form {f.name} (from {parent.name}) finished its gait race" + (cached ? " (an identical body had raced before: reused its walk)" : "") +
                         $": {rec?.Summary()} ({f.SpeedPerDay(s.crawlSecondsPerDay):0.0} m/day).");
            }));
        }
    }
}
