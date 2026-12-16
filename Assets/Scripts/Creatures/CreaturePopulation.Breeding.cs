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
        public float MaturityDays(CreatureForm f) => Mathf.Max(1f, f.Lifespan * _sim.settings.maturityFraction);

        /// <summary>Designer 2026-12-12: days between a body's events: its lifespan over the events every life gets.</summary>
        public float EventDays(Creature c) => Mathf.Max(1e-4f, c.form.Lifespan / Mathf.Max(1, _sim.settings.eventsPerLife));

        /// <summary>The shortest gap between events of any living body here (days): how finely this piece of ground must step.</summary>
        public float ShortestEventDays()
        {
            float m = float.MaxValue;
            foreach (var c in creatures) if (!c.dead && !c.Visitor) m = Mathf.Min(m, EventDays(c));
            return m;
        }

        /// <summary>Grown up: it has reached full size, or is old enough to have (a grazed adult is smaller until it grows back, but
        /// it is still grown up and can still reproduce).</summary>
        /// <remarks>Designer 2026-12-12: a body becomes an adult by age only, whatever its size; as an adult it must keep up an adult's upkeep (<see cref="UpkeepShare"/>).</remarks>
        public bool Grown(Creature c) => c.age >= MaturityDays(c.form);

        /// <summary>The share of its adult form's upkeep and daily needs a body pays: its size while young, all of it once an adult.</summary>
        public float UpkeepShare(Creature c) => Grown(c) ? 1f : c.growth;

        public CreatureStage Stage(Creature c)
        {
            if (!Grown(c) && c.growth < 0.5f) return CreatureStage.Baby;
            if (!Grown(c)) return CreatureStage.Juvenile;
            return c.age >= c.form.Lifespan * _sim.settings.elderFraction ? CreatureStage.Elder : CreatureStage.Adult;
        }

        /// <summary>1 until it's an elder, then falling to 0.5 at the end of its lifespan (slower, weaker).</summary>
        public float Decay(Creature c)
        {
            if (!_sim.settings.creatureLifeStages) return 1f;
            float life = c.form.Lifespan, start = life * _sim.settings.elderFraction;
            if (c.age <= start) return 1f;
            return 1f - 0.5f * Mathf.Clamp01((c.age - start) / Mathf.Max(1f, life - start));
        }

        /// <summary>Its length compared to a grown adult's (mass scales with the cube of length).</summary>
        public static float LengthScale(Creature c) => c.growth >= 0.999f ? 1f : Mathf.Pow(c.growth, 1f / 3f);
        /// <summary>The damage it deals compared to an adult: proportional to its mass, less as an elder.</summary>
        public float Strength(Creature c) => c.growth * Decay(c);
        /// <summary>Hit points compared to an adult (they scale like mass^(2/3), as in the damage profile).</summary>
        public static float Toughness(Creature c) => c.growth >= 0.999f ? 1f : Mathf.Pow(c.growth, 2f / 3f);
        /// <summary>Walking speed compared to an adult: its walk scaled down to its length (the same strides, shorter).</summary>
        public float SpeedScale(Creature c) => LengthScale(c) * Decay(c) * WindSlowing(c);
        /// <summary>Bite rate compared to an adult (mouth area: mass^(2/3)).</summary>
        public float BiteScale(Creature c) => Toughness(c) * Decay(c);
        /// <summary>Its body length now.</summary>
        public static float Length(Creature c) => c.form.Length * LengthScale(c);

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
            KillTime k;
            lock (_killTimes) if (_killTimes.TryGetValue(key, out k) && k.attacks == attacker.attacks && k.damage == defender.damage) return k.seconds;   // (Phase 32: asked from every core)
            k = new KillTime { attacks = attacker.attacks, damage = defender.damage, seconds = CombatOdds.TimeToKill(attacker, defender) };
            lock (_killTimes) _killTimes[key] = k;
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
            if (c.standIn || c.growth >= 1f) return;   // (a stand-in never grows)
            float birth = Mathf.Min(CreatureBody.BirthSize, 1f);
            float target = Grown(c) ? 1f : Mathf.Min(1f, birth + (1f - birth) * c.age / MaturityDays(c.form));
            float want = target - c.growth;
            if (want <= 0f) return;
            float cost = Mathf.Max(1e-3f, c.form.body.cost);
            // Only from energy above a safety reserve (half its current body's cost), so growing never starves it. A grown body that was
            // grazed regrows only from what it has beyond what reproducing needs, so being eaten doesn't stop it reproducing.
            float spare = c.energy - (Grown(c) ? BreedingNeed(c, 1f) : 0.5f * c.growth * cost);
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
        public float LitterCost(CreatureForm f, int n) => n * 3f * (_sim.settings.creatureLifeStages ? CreatureBody.BirthSize : 1f);

        /// <summary>
        /// Ready to reproduce: grown up, well fed (an offspring's cost plus half a body in reserve; more if it's short of some
        /// nutrient), stores at least partly full, and room in the world. This is the brain's "ready to reproduce" input; the
        /// Reproduce activity is masked out until it is true.
        /// </summary>
        /// <summary>Energy it must have to reproduce: its offspring's cost plus half the body it has now in reserve (more if it is
        /// short of some nutrient).</summary>
        float BreedingNeed(Creature c, float diet) => c.form.body.cost * (0.5f * Mathf.Min(1f, c.growth) + LitterCost(c.form, 1)) * (1f + 0.5f * (1f - diet));

        public bool ReadyToBreed(Creature c, float diet)
        {
            var s = _sim.settings;
            if (c.standIn || !Grown(c) || (s.birthWaitingList <= 0 && Full)) return false;   // (a stand-in never breeds)
            float need = BreedingNeed(c, diet);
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
            float birth = s.creatureLifeStages ? CreatureBody.BirthSize : 1f;
            float fill = s.creatureNutrition ? 0.75f : 1f;
            mother.energy -= LitterCost(mf, 1) * body.cost;
            mother.children++;
            if (mother.form.trialsParent != null) StartTrials(mother.form, mother.form.trialsParent);   // step 207a: it had young, so it is followed now
            births++;
            CreatureHistory.Add(mother, LifeEvent.GaveBirth, _sim.Day, null, 1);
            fx.Add(FxKind.Birth, mother, _sim.Day, 1);
            // Behind a moving parent; a rooted parent's seed flies anywhere within SeedFlight times its reach (designer 2026-12-16: seed
            // spread; its reach grows with its size and its evolving spread). Only where the offspring can live (a few tries).
            var w = _sim.world;
            Vector2 pos = mother.pos; bool found = false;
            for (int t = 0; t < 6 && !found; t++)
            {
                pos = mf.rooted ? w.Wrap(mother.pos + Dir(Rand(0f, 360f)) * Reach(mother) * SeedFlight * Mathf.Sqrt(Rand(0f, 1f)))
                                : mother.pos + Dir(mother.heading + 180f + Rand(-40f, 40f)) * mf.Length * 0.6f;
                found = w.InBounds(pos) && CanLiveAt(mf, w.CellOf(pos)) && (!s.bodiesTakeGround || FreeGround(pos, FootprintRadius(mf), mother));
            }
            Creature hostFor = null;
            if (!found && s.bodiesTakeGround && !InCave(mother)) { hostFor = HostFor(mf, mother); if (hostFor != null) { pos = hostFor.pos; found = true; } }   // (designer 2026-12-14: on another body)
            bool dormant = false;
            if (!found && s.bodiesTakeGround && !InCave(mother))   // (designer 2026-12-14: no free ground for it)
            {
                birthsNoGround++;
                if (!w.InBounds(pos) || !CanLiveAt(mf, w.CellOf(pos))) { LoseBirth(new WaitingBirth { parentForm = mf }); return; }
                dormant = true;   // designer 2026-12-16: it lies where it fell and waits for the ground to come free
            }
            if (!found && !dormant) pos = mother.pos;
            if (InCave(mother)) pos = mother.pos;   // born on the same cave floor
            // The parent pays for the offspring's stores now, whether it enters the world now or waits.
            if (s.creatureNutrition)
                for (int i = 0; i < mother.stores.Length; i++) mother.stores[i] = Mathf.Max(0f, mother.stores[i] - mf.storeCapacity[i] * fill * birth);
            var b = new WaitingBirth { parentForm = mf, pos = pos, host = hostFor, caveY = mother.caveY, motherId = mother.id, energy = body.cost * 2f * birth,
                                       fill = fill, growth = birth, heading = mother.heading + Rand(-90f, 90f), day = _sim.Day };
            if (dormant) { dormantSeeds.Add(b); return; }
            if (!Full) { Enter(b, mother); return; }
            // The world is full (step 190, designer 2026-12-07): the birth waits for room. The list has a fixed size and a new
            // birth takes a random place in it, so every birth has the same chance of getting in, however busy its moment was.
            if (s.birthWaitingList <= 0) { LoseBirth(b); return; }
            if (waiting.Count < s.birthWaitingList) waiting.Add(b);
            else { int k = _rng.Next(waiting.Count); LoseBirth(waiting[k]); waiting[k] = b; }
        }



        /// <summary>Bodies born onto another body because there was no free ground (designer 2026-12-14).</summary>
        public int onHosts;

        /// <summary>
        /// Designer 2026-12-14: a rooted body with no free ground may grow on another body near its parent instead: if its grip (its grip
        /// trial's hold) bears its own weight, the host bears it too (its crush mass), and the host's crown has free surface for it.
        /// </summary>
        Creature HostFor(CreatureForm f, Creature mother)
        {
            if (f == null || !f.rooted || f.ability == null || f.ability.hold < f.body.mass * 9.81f) return null;
            float need = Mathf.PI * FootprintRadius(f) * FootprintRadius(f);
            CreaturesNear(mother.pos, Reach(mother) * 2f, _groundNear);
            Creature best = null; float bestD = float.MaxValue;
            foreach (int i in _groundNear)
            {
                if (i < 0 || i >= creatures.Count) continue;
                var o = creatures[i];
                if (o.dead || o.Visitor || !o.form.rooted || o.form.ability == null) continue;
                if (o.form.ability.crushMass * Mathf.Max(0.05f, o.growth) < f.body.mass) continue;
                float crown = o.form.spread * LengthScale(o);
                if (Mathf.PI * crown * crown - o.carried < need) continue;
                float d = _sim.world.Delta(o.pos, mother.pos).sqrMagnitude;
                if (d < bestD) { bestD = d; best = o; }
            }
            return best;
        }
        /// <summary>Births that found no free ground for their footprint (designer 2026-12-14).</summary>
        public int birthsNoGround;

        /// <summary>Designer 2026-12-14: the radius of ground a body of this form covers when grown: a rooted body its base section, a
        /// moving one half its width (its widest section).</summary>
        public static float FootprintRadius(CreatureForm f)
        {
            var g = f?.graph;
            if (g == null || g.sections.Count == 0) return 0.05f;
            if (f.rooted) return Mathf.Max(0.005f, g.sections[0].MaxRadius);
            float r = 0f;
            foreach (var s in g.sections) r = Mathf.Max(r, s.MaxRadius);
            return Mathf.Max(0.005f, r);
        }

        /// <summary>Designer 2026-12-14: bodies take up ground: true if a footprint of this radius at this spot overlaps no living body's
        /// (each taken at its grown size, so a crowd can't grow into the same ground later).</summary>
        bool FreeGround(Vector2 p, float radius, Creature ignore = null)
        {
            CreaturesNear(p, radius + 2f, _groundNear);
            foreach (int i in _groundNear)
            {
                if (i < 0 || i >= creatures.Count) continue;
                var o = creatures[i];
                if (o == ignore || o.dead || o.Visitor || (o.host != null && !o.host.dead)) continue;   // (a body on a host takes no ground)
                float r = radius + FootprintRadius(o.form);
                if (_sim.world.Delta(o.pos, p).sqrMagnitude < r * r) return false;
            }
            return true;
        }
        readonly List<int> _groundNear = new List<int>();
        /// <summary>A birth that is waiting for room in a full world (not saved: a loaded world starts with an empty list).</summary>
        public struct WaitingBirth
        {
            public CreatureForm parentForm;
            public Creature host;   // (designer 2026-12-14: the body it grows on, if it found no ground)
            public Vector2 pos;
            public float caveY, energy, fill, growth, heading, day;
            public int motherId;
        }

        /// <summary>Births waiting for room, and births that never got in (dropped from the list or too old).</summary>
        public readonly List<WaitingBirth> waiting = new List<WaitingBirth>();
        public int birthsLost, birthsWaited;
        /// <summary>Phase 22: births and starvation of bodies that move (a tile grows when these run short of room or food).</summary>
        public int moverBirthsLost, moverStarved;
        void LoseBirth(WaitingBirth b) { birthsLost++; if (!b.parentForm.rooted) moverBirthsLost++; }

        /// <summary>Designer 2026-12-16: how far a rooted body's seed can fly, in reaches of its parent.</summary>
        public static float SeedFlight = 2f;

        /// <summary>
        /// Designer 2026-12-16: offspring that found no free ground. Each lies where it fell, dormant (it neither grows nor eats), and
        /// takes root when the ground there comes free; it dies if it waits longer than its kind lives. (Not saved: a loaded world
        /// starts with none.)
        /// </summary>
        public readonly List<WaitingBirth> dormantSeeds = new List<WaitingBirth>();
        public int seedsWoke, seedsDied;

        void WakeSeeds()
        {
            if (dormantSeeds.Count == 0) return;
            float day = _sim.Day;
            var w = _sim.world;
            for (int i = dormantSeeds.Count - 1; i >= 0; i--)
            {
                var b = dormantSeeds[i];
                if (b.parentForm == null) { dormantSeeds.RemoveAt(i); continue; }
                bool gone = day - b.day > b.parentForm.Lifespan;
                if (!gone && !FreeGround(b.pos, FootprintRadius(b.parentForm))) continue;
                dormantSeeds[i] = dormantSeeds[dormantSeeds.Count - 1]; dormantSeeds.RemoveAt(dormantSeeds.Count - 1);
                if (gone || !CanLiveAt(b.parentForm, w.CellOf(b.pos))) { seedsDied++; LoseBirth(b); continue; }
                seedsWoke++;
                Enter(b, Find(b.motherId));
            }
        }

        /// <summary>Lets waiting births into the room the dead left, chosen at random; those waiting too long are dropped.</summary>
        void ReleaseWaiting()
        {
            WakeSeeds();
            var s = _sim.settings;
            float day = _sim.Day;
            for (int i = waiting.Count - 1; i >= 0; i--)
                if (day - waiting[i].day > s.birthWaitDays) { LoseBirth(waiting[i]); waiting.RemoveAt(i); }
            while (waiting.Count > 0 && !Full)
            {
                int k = PickWaiting();   // step 213a: a birth unlike the bodies around its spot gets in first
                var b = waiting[k];
                waiting[k] = waiting[waiting.Count - 1]; waiting.RemoveAt(waiting.Count - 1);
                var w = _sim.world;
                if (!w.InBounds(b.pos) || !CanLiveAt(b.parentForm, w.CellOf(b.pos))) { LoseBirth(b); continue; }
                birthsWaited++;
                Enter(b, Find(b.motherId));
            }
        }

        /// <summary>An offspring enters the world: a copy of its parent's form, mutated now and then.</summary>
        void Enter(WaitingBirth b, Creature mother)
        {
            var s = _sim.settings;
            var form = _rng.NextDouble() < MutationChance ? NewForm(b.parentForm) : b.parentForm;   // (step 263: at the whole population's rate)
            var baby = Spawn(b.pos, b.energy, form, b.fill);
            if (form != b.parentForm && _sim.settings.crowdSleep)   // step 207e: a new form wakes the sleeping crowd around it
                foreach (var o in creatures) if ((o.pos - b.pos).sqrMagnitude <= _sim.settings.similarRadius * _sim.settings.similarRadius) o.touchedDay = _sim.Day;
            baby.caveY = b.caveY;
            baby.motherId = b.motherId;
            baby.age = 0f;   // (a birth: its age starts now)
            if (b.host != null && !b.host.dead) { baby.host = b.host; b.host.carried += Mathf.PI * FootprintRadius(form) * FootprintRadius(form); onHosts++; }
            if (mother != null) InheritMemories(baby, mother);   // it knows the lines its parent knew
            CreatureHistory.Add(baby, LifeEvent.Born, _sim.Day, mother);
            Tally(b.parentForm, true);   // (designer 2026-12-16: counted for carrying over the time a piece run by turns did not run)
            baby.growth = b.growth;
            baby.heading = b.heading;
            babiesBorn++;
        }

        /// <summary>Gives a new form its id, its trials (moving like its parent meanwhile) and its species.</summary>

        /// <summary>
        /// Designer 2026-12-15: a body made a share of the way more like another (a grazer toward the rooted founder): every number of
        /// its body genes that the other body also has moves that share toward it (counts, indices and kinds stay as they are). It is
        /// a new form, measured by its trials like any other. Null if the blend can't be built.
        /// </summary>
        public CreatureForm BlendedForm(CreatureForm f, Body.BodyGraph toward, float share)
        {
            if (f?.graph == null || toward == null || share <= 0f) return null;
            var a = Body.BodyGenome.Of(f.graph);
            var b = Body.BodyGenome.Of(toward);
            var x = a.genes.Clone();
            foreach (var k in a.genes.Keys)
            {
                if (!b.genes.Has(k) || k == "seed" || k.EndsWith(".parent") || k.EndsWith(".shape") || k.EndsWith(".joint") || k.EndsWith(".n")
                    || k.EndsWith(".t") || k.EndsWith(".stage") || k.EndsWith(".label") || k.EndsWith(".limp")) continue;
                float va = a.genes.F(k, 0f), vb = b.genes.F(k, va);
                x.Put(k, Mathf.Lerp(va, vb, Mathf.Clamp01(share)));
            }
            Body.BodyGraph g;
            try { g = new Body.BodyGenome { genes = x, names = a.names }.ToGraph(); } catch { return null; }
            if (g == null || g.Problem(false) != null) return null;
            var nf = RegisterForm(CreatureForm.FromGraph(g, f.brain.Clone()), f, $"made {share:P0} more like the rooted founder (its biome was grazed bare)");
            return nf;
        }

        /// <summary>Designer 2026-12-15: every body that moves here takes the blended form of its own (one per form).</summary>
        public int BlendGrazers(Body.BodyGraph toward, float share)
        {
            var made = new Dictionary<CreatureForm, CreatureForm>();
            int n = 0;
            foreach (var c in creatures)
            {
                if (c.dead || c.Visitor || c.form.rooted) continue;
                if (!made.TryGetValue(c.form, out var nf)) made[c.form] = nf = BlendedForm(c.form, toward, share);
                if (nf == null) continue;
                var old = c.form;
                old.alive--; var os = SpeciesOf(old); if (os != null) os.alive--;
                c.form = nf;
                nf.alive++; var ns = SpeciesOf(nf); if (ns != null) ns.alive++;
                EnsureReserves(nf);
                n++;
            }
            return n;
        }
        CreatureForm RegisterForm(CreatureForm f, CreatureForm parent, string mutation)
        {
            f.mutation = mutation;
            f.id = _nextFormId++;
            f.name = "C" + f.id;
            f.parent = parent;
            f.bornYear = _sim.Years;
            forms.Add(f);
            // Its attacks and the way it moves: its parent's until its own trials have run.
            f.attacks = parent.attacks;
            if (_sim.settings.lazyTrials)
            {
                // Step 207a: a new form is not followed until one of its bodies has young (most die within weeks): until then
                // it lives on its parent's measurements and runs no trials of its own.
                if (f.ability == null && parent.ability != null) f.ability = parent.body.mass > 0f ? parent.ability.ScaledTo(f.body.mass / parent.body.mass) : parent.ability;   // scaled to its size
                f.trialsParent = parent;
            }
            else StartTrials(f, parent);
            AssignSpecies(f);
            _sim.Log($"New creature form {f.name} ({SpeciesOf(f)?.name}) from {parent.name}: {mutation}. " +
                     $"Until its own trials have run it moves like {parent.name}.");
            return f;
        }

        /// <summary>Queues a form's own trials (its ability card, which measures its attacks too).</summary>
        void StartTrials(CreatureForm f, CreatureForm parent)
        {
            f.trialsParent = null;
            var had = f.ability; f.ability = null; QueueAbilityCard(f); f.ability ??= had ?? parent?.ability;
            QueueAttacks(f);
        }

        /// <summary>
        /// Phase 15: queues the universal trial suite for a new body (only with <see cref="SimSettings.abilityCards"/>), or runs it
        /// at once (<paramref name="now"/>: the founders, which must know how they can move when they arrive). Phase 16 movement reads it.
        /// </summary>
        public void QueueAbilityCard(CreatureForm f, bool now = false)
        {
            if (f == null || f.ability != null) return;
            Body.BodyGraph g;
            g = f.graph;
            // Step 250: a body nearly identical to one already measured, or the same shape at another size, takes that card
            // scaled to its mass instead of running the trials again.
            ulong shape = _sim.settings.nearCardSharing && !now ? ShapeKey(g) : 0UL;
            float mass = f.body?.mass ?? 0f;
            if (shape != 0UL && mass > 0f)
                lock (abilityTrials.nearCards)
                    if (abilityTrials.nearCards.TryGetValue(shape, out var near) && near.card is Body.Trials.AbilityCard nc && near.mass > 0f)
                    {
                        f.ability = nc.ScaledTo(mass / near.mass);
                        f.attacks = AttackProfile.FromCard(f.ability, f.stats?.intakeSection ?? -1);
                        abilityTrials.NearHits++;
                        return;
                    }
            var trial = new Body.Trials.AbilityTrial(g, (card, cached) =>
            {
                f.ability = card;
                if (card != null) f.attacks = AttackProfile.FromCard(card, f.stats?.intakeSection ?? -1);   // Phase 20: its attacks are what its card measured
                if (card != null && shape != 0UL && mass > 0f) lock (abilityTrials.nearCards) abilityTrials.nearCards[shape] = (card, mass);
                if (card != null && card.tolerance != null && card.tolerance.Maimed && card.wounded == null) QueueWoundedCard(card, g);   // step 229c
            });
            trial.StartFrom = f.parent?.ability?.bestDrive;   // step 240: a child goes on learning from what its parent learned
            if (now) abilityTrials.RunNow(trial); else abilityTrials.Enqueue(trial);
        }


        /// <summary>
        /// Step 229c: every trial run again on the body's wounded body (crushed joints limp, cut-off parts gone), at low priority
        /// (it never delays a new form's own card). The result is the card's <see cref="Body.Trials.AbilityCard.wounded"/>, shared
        /// by every form with that card.
        /// </summary>
        void QueueWoundedCard(Body.Trials.AbilityCard card, Body.BodyGraph g)
        {
            if (!_sim.settings.woundedCards || card.isWounded) return;
            var w = Body.Trials.Tolerance.Wounded(g, card.tolerance);
            if (w == null || w.sections.Count == 0) return;
            var trial = new Body.Trials.AbilityTrial(w, (wc, cached) =>
            {
                // (Never a loop: a card that is already some body's own card, or is the card itself, is not taken as a wounded card.)
                if (wc == null || wc == card || card.wounded != null || wc.wounded != null) return;
                wc.isWounded = true;
                card.wounded = wc;
                woundedCards++;
            });
            trial.StartFrom = card.bestDrive;
            abilityTrials.Enqueue(trial, true);
        }

        /// <summary>Wounded cards measured so far (229c).</summary>
        public int woundedCards;
        /// <summary>
        /// Step 250: the key of a body's shape: its genes with its size taken out (scaled so its longest extent is 1 m) and nearly
        /// equal numbers rounded together (<see cref="Organism.Genes.NearHash"/>). The brain is not part of it.
        /// </summary>
        public static ulong ShapeKey(Body.BodyGraph g)
        {
            if (g == null || g.sections.Count == 0) return 0UL;
            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
            foreach (var s in g.sections)
            {
                float r = s.MaxRadius;
                lo = Vector3.Min(lo, Vector3.Min(s.a, s.b) - Vector3.one * r);
                hi = Vector3.Max(hi, Vector3.Max(s.a, s.b) + Vector3.one * r);
            }
            Vector3 ext = hi - lo;
            float size = Mathf.Max(ext.x, Mathf.Max(ext.y, ext.z));
            if (!(size > 1e-6f)) return 0UL;
            var unit = g.Clone();
            unit.ScaleAll(1f / size);
            return Body.BodyGenome.Of(unit).genes.NearHash();
        }

    }
}
