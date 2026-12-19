using System.Collections.Generic;
using Evolution.Organism;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// Phase 16: a few universal activities, many targets.
    ///
    /// Each decision, the creature lists the targets its senses picked up: bodies (trees and creatures), carcasses, water and
    /// places (here and a ring of spots around it). Every target is described by the same numbers (<see cref="Describe"/>),
    /// whatever it is. The brain scores every (activity, target) pair; pairs the body can't do are masked out; the best pair
    /// wins. Then the body carries it out: it moves (picking a movement mode from its ability card), eats, strikes, rests,
    /// reproduces, or goes to the warmest or coolest spot.
    /// </summary>
    public partial class CreaturePopulation
    {
        /// <summary>The founders' instincts, used by every creature when brains are off (fixed, and free).</summary>
        static readonly CreatureBrain Instinct = CreatureBrain.Founder(new System.Random(BrainGenes.FounderSeed));

        /// <summary>Score bonus for carrying on with the same activity and target (so it doesn't dither).</summary>
        public const float Stickiness = 0.3f;

        CreatureBrain BrainOf(Creature c) => _sim.settings.creatureBrains && c.form.brain != null ? c.form.brain : Instinct;

        // Phase 32 (step 266): scratch for deciding, one set per thread (bodies decide on all cores).
        [System.ThreadStatic] static float[] _thinkT;
        [System.ThreadStatic] static List<Target> _placesT;
        [System.ThreadStatic] static List<int> _shelterNearT, _nearCreaturesT, _nearFoodT, _nearSimilarT;
        static float[] _think => _thinkT ??= new float[CreatureBrain.Outputs];
        static List<Target> _places => _placesT ??= new List<Target>();
        static List<int> _shelterNear => _shelterNearT ??= new List<int>();
        static List<int> _nearCreatures => _nearCreaturesT ??= new List<int>();
        static List<int> _nearFood => _nearFoodT ??= new List<int>();
        static List<int> _nearSimilar => _nearSimilarT ??= new List<int>();

        // ---------------- One creature's day ----------------

        void Tick(Creature c, float days) { if (TickStart(c, days)) Decide(c); TickEnd(c, days); }

        /// <summary>Phase 32: the first part of a body's day, up to whether it thinks again (returned). Deciding is apart, so it
        /// can be done for every body on all cores before they act.</summary>
        bool TickStart(Creature c, float days)
        {
            days *= c.pace;   // (designer 2026-12-17: a cold-blooded body short of heat lives its whole life slower; 1 when warm enough)
            var s = _sim.settings;
            c.woken = false;   // (its turn: whatever woke it is answered now)
            var body = c.form.body;
            if (!c.standIn) c.age += days;   // (a stand-in never ages)
            // A young creature's smaller body costs less to keep (upkeep scales with its mass); resting costs least.
            float upkeep = body.energyUpkeep * (Resting(c) ? s.restUpkeep : Dormant(c) ? s.dormantUpkeep : 1f) * Crowding(c);   // step 213a: being different pays
            c.energy -= (upkeep + c.form.BrainEnergyPerDay(s)) * days * UpkeepShare(c);   // (an adult keeps up an adult's upkeep, whatever its size)
            if (c.growth < 1f) Grow(c);
            CheckAim(c);

            float diet = s.creatureNutrition ? CreatureNutrition.DietFactor(c, s.dietComfortFill) : 1f;
            c.decisionTimer -= days;
            if (c.state == CreatureState.Moving && (c.activity == CreatureActivity.Avoid || c.activity == CreatureActivity.Attack))
            {
                c.stateTimer -= days;
                if (c.stateTimer <= 0f)
                {
                    if (c.activity == CreatureActivity.Attack) huntsEnded++;
                    c.state = CreatureState.Idle;
                }
            }
            // Eating carries on until the meal is over; a very thirsty eater, one ready to reproduce, or one that something is
            // coming for (decision timer pushed below zero) thinks again.
            bool eating = c.state == CreatureState.Acting && c.activity == CreatureActivity.Eat && !c.aim.water;
            bool parched = eating && Need(c, Nutrient.Water) > 0.6f;
            bool alarmed = c.decisionTimer < -0.5f;
            if (!OnTimer(c) && c.thoughtEnergy >= 0f && c.decisionTimer > 0f && SomethingChanged(c, diet)) c.decisionTimer = 0f;   // step 207d
            c.tickDiet = diet;
            return c.state == CreatureState.Idle || alarmed || (c.decisionTimer <= 0f && (!eating || parched || ReadyToBreed(c, diet)));
        }

        /// <summary>The rest of a body's day: acting on what it decided, then its metabolism, health and age.</summary>
        void TickEnd(Creature c, float days)
        {
            days *= c.pace;
            var s = _sim.settings;
            var body = c.form.body;
            float diet = c.tickDiet;

            if (c.wounds != null) HealWounds(c, Resting(c) ? days * s.restHealMultiplier : days);
            float vigor = 0.4f + 0.6f * c.health;
            float speed = c.form.SpeedPerDay(s.crawlSecondsPerDay, c.Wounded) * c.fx.speed * SpeedScale(c) * vigor;
            float bite = vigor * c.fx.bite * BiteScale(c);
            long tAct = SimProfiler.Start();
            Act(c, days, speed, bite);
            SimProfiler.Stop(SimProfiler.Section.Act, tAct);
            if (c.dead) return;   // (a fall, thorns or poison)
            long tDrift = SimProfiler.Start();
            Drift(c, days);
            SimProfiler.Stop(SimProfiler.Section.Drift, tDrift);

            // Malnutrition, starvation, healing, old age.
            long tMeta = SimProfiler.Start();
            c.suffocation = 0f;
            long tn = SimProfiler.Start();
            float malnutrition = s.creatureNutrition ? UseNutrients(c, days) : 0f;
            SimProfiler.Stop(SimProfiler.Section.Nutrients, tn); tn = SimProfiler.Start();
            float suffocation = c.suffocation;
            float cold = 0f, heat = 0f;
            if (s.temperatureEffects) Thermoregulate(c, days, out cold, out heat);
            SimProfiler.Stop(SimProfiler.Section.Thermo, tn);
            SimProfiler.Stop(SimProfiler.Section.Metabolism, tMeta);
            float starvation = 0f;
            if (c.energy < 0f)
            {
                starvation = -c.energy / Mathf.Max(1f, body.cost * 0.2f * c.growth) / (1f + body.fatReserve);   // fat tides it over
                c.energy = 0f;
            }
            if (c.standIn) { starvation = 0f; malnutrition = 0f; suffocation = 0f; }   // (a stand-in records what the small bodies do to it: it does not die of its own upkeep here, where its light is not counted)
            c.health -= starvation + malnutrition + suffocation;   // heat and cold cost energy only (2026-12-07), so they hurt through starvation
            // Healing needs building material: a creature short of protein, calcium... heals slower.
            if (starvation <= 0f && malnutrition <= 0f && suffocation <= 0f) c.health = Mathf.Min(1f, c.health + body.regen * diet * (1f - c.health) * days);
            if (c.health <= 0f)
            {
                c.dead = true;
                float worst = Mathf.Max(starvation, malnutrition);
                // Starved while heat or cold was burning more than its own upkeep: the temperature is what drained it.
                bool drained = starvation >= malnutrition && Mathf.Max(cold, heat) > body.energyUpkeep * c.growth * days;
                c.deathCause = suffocation > worst ? "Suffocated" : drained ? (cold > heat ? "Cold" : "Heat")
                    : malnutrition > starvation && c.shortage >= 0 ? $"Malnutrition ({CreatureNutrition.Tracked[c.shortage]})" : "Starvation";
                return;
            }
            if (c.age >= c.form.Lifespan) { c.dead = true; c.deathCause = "OldAge"; }
        }

        /// <summary>
        /// Sets what a creature is doing without asking its brain (for tests, tools and the player). <paramref name="atTarget"/>:
        /// already there and doing it (eating, resting), rather than on the way.
        /// </summary>
        public void Order(Creature c, CreatureActivity activity, Target aim, bool atTarget = false)
        {
            c.activity = activity;
            c.aim = aim;
            c.state = atTarget ? CreatureState.Acting : CreatureState.Moving;
            c.eatTimer = 0f;
            if (activity == CreatureActivity.Avoid) c.stateTimer = _sim.settings.behaviourDays;
            if (activity == CreatureActivity.Attack) c.stateTimer = 2f * _sim.settings.behaviourDays;
        }

        /// <summary>The food value (0..1) of a creature's body to an eater: what the brain sees as "target food value".</summary>
        public float FoodValueOf(Creature eater, CreatureForm body, float kg) => BodyFood(eater, body, kg, body.body.OuterHardness);

        static bool Dormant(Creature c) => c.activity == CreatureActivity.Dormant && c.state == CreatureState.Acting;
        static bool Resting(Creature c) => c.activity == CreatureActivity.Rest && c.state == CreatureState.Acting;
        /// <summary>Drinking: eating water, at the water.</summary>
        static bool DrinkingNow(Creature c) => c.activity == CreatureActivity.Eat && c.aim.water && c.state == CreatureState.Acting;

        /// <summary>A target that is gone (eaten up, dead, rotted) ends the activity; the body thinks again.</summary>
        void CheckAim(Creature c)
        {
            var a = c.aim;
            bool gone = a.body != null && a.body.dead
                     || a.carcass != null && (a.carcass.gone || a.carcass.kg <= 1e-3f)
                     || a.film && _sim.CaveFilmAt(_sim.world.CellOf(a.place), a.y) < 0.01f
                     || a.square && SquareAround(_sim.world.CellOf(a.place)) < 1e-4f;
            if (!gone) return;
            c.aim = default;
            c.state = CreatureState.Idle;
            c.decisionTimer = 0f;
        }

        /// <summary>Step 207d: the bodies the player is watching (null in play mode: all of them). They think on the timer, so they look alive.</summary>
        public System.Predicate<Creature> watched;

        /// <summary>Thinks on the timer (every brainDecisionDays) rather than on events.</summary>
        bool OnTimer(Creature c) => !_sim.settings.eventBrains || (Evolution.Sim.SimThread.Playing && (watched == null || watched(c)));

        /// <summary>
        /// Step 207d: something changed enough since it last decided to think again: it got hungrier, was hurt, got colder or
        /// warmer, got thirsty, or became ready (or stopped being ready) to reproduce.
        /// </summary>
        bool SomethingChanged(Creature c, float diet)
        {
            var s = _sim.settings;
            float e = Mathf.Clamp01(c.energy / Mathf.Max(1f, c.form.body.cost * 2f));
            if (e < c.thoughtEnergy - 0.2f || c.health < c.thoughtHealth - 0.1f) return true;
            float warmth = Mathf.Clamp((c.bodyTemperature - s.creatureColdLimit) / Mathf.Max(1f, s.creatureHeatLimit - s.creatureColdLimit), -1f, 2f);
            if (Mathf.Abs(warmth - c.thoughtWarmth) > 0.15f) return true;
            if (s.creatureNutrition && c.thoughtThirst <= 0.6f && Need(c, Nutrient.Water) > 0.6f) return true;
            return ReadyToBreed(c, diet) != c.thoughtReady;
        }

        /// <summary>Step 207b: every how many days a body is ticked: from its speed (a body that can't move: <see cref="Sim.SimSettings.stillTickDays"/>). Watched bodies tick daily.</summary>
        int TickEvery(Creature c)
        {
            var s = _sim.settings;
            if (!s.tickBySpeed || OnTimer(c) || c.growth < 1f || creatures.Count < s.tickBySpeedMinBodies) return 1;   // a small world follows every body daily
            if (s.eventTime && !OnTimer(c)) return Mathf.Max(1, Mathf.FloorToInt(EventDays(c)));   // (designer 2026-12-12: its pace from its lifespan)
            float speed = c.form.SpeedPerDay(s.crawlSecondsPerDay);
            if (speed <= 1e-4f) return CrowdAsleep(c) ? Mathf.Max(1, s.crowdTickDays) : Mathf.Max(1, s.stillTickDays);
            return Mathf.Clamp(Mathf.FloorToInt(s.slowTickSpeed / speed), 1, Mathf.Max(1, s.stillTickDays - 1));
        }

        /// <summary>
        /// Step 207e, crowds sleep: a grown still body among many of its own settled form (at least <see cref="Sim.SimSettings.crowdMinBodies"/>
        /// alive, the form <see cref="Sim.SimSettings.crowdSettledYears"/> old) is not followed day by day: it is brought up to date
        /// every <see cref="Sim.SimSettings.crowdTickDays"/> days in one go, so its births and deaths come at its form's rates. It wakes
        /// when something acts on it (bitten, struck, a new form born beside it) or the player watches it.
        /// </summary>
        bool CrowdAsleep(Creature c)
        {
            var s = _sim.settings;
            return s.crowdSleep && c.form.alive >= s.crowdMinBodies && _sim.Years - c.form.bornYear >= s.crowdSettledYears
                   && _sim.Day - c.touchedDay > s.crowdTickDays;
        }

        public bool CanMove(Creature c) => c.form.SpeedPerDay(_sim.settings.crawlSecondsPerDay) > 1e-4f;
        static bool CanEat(Creature c) => c.form.body.biteRate > 0f;
        static bool CanStrike(Creature c) => c.form.AttacksFor(c.Wounded)?.Best != null;

        // ---------------- Deciding (roadmap steps 160-161) ----------------

        void Decide(Creature c)
        {
            long t0 = SimProfiler.Start();
            DecideInner(c);
            ApplyDecision(c);
            SimProfiler.Stop(SimProfiler.Section.Decide, t0);
        }

        /// <summary>Phase 32: the pair a decision picked, kept on the body until it is acted on (deciding can run on any core;
        /// starting the pair changes shared things, so it runs on one, in the bodies' order).</summary>
        void Pend(Creature c) { c.pendAct = _bestAct; c.pendAim = _bestAim; c.pendScore = _bestScore; c.pending = true; }

        void ApplyDecision(Creature c)
        {
            if (!c.pending) return;
            c.pending = false;
            Choose(c, c.pendAct, c.pendAim, c.pendScore);
        }

        /// <summary>Phase 32: a body's own random numbers for deciding (the same on any number of cores).</summary>
        static float DecideRand(Creature c, float a, float b)
        {
            ulong h = (ulong)(uint)c.id * 0x9E3779B97F4A7C15UL ^ (ulong)(++c.decisions) * 0xC2B2AE3D27D4EB4FUL;
            h ^= h >> 31; h *= 0xBF58476D1CE4E5B9UL; h ^= h >> 29;
            return a + (h >> 40) / (float)(1UL << 24) * (b - a);
        }

        // The pair picked so far in the current decision.
        [System.ThreadStatic] static CreatureActivity _bestAct;
        [System.ThreadStatic] static Target _bestAim;
        [System.ThreadStatic] static float _bestScore;

        void DecideInner(Creature c)
        {
            var s = _sim.settings;
            var w = _sim.world;
            var brain = BrainOf(c);
            var x = c.brainInputs;
            float diet = s.creatureNutrition ? CreatureNutrition.DietFactor(c, s.dietComfortFill) : 1f;
            bool ready = ReadyToBreed(c, diet);
            FillSelf(c, x, ready);
            c.thoughtEnergy = x[CreatureBrain.Energy]; c.thoughtHealth = c.health; c.thoughtWarmth = x[CreatureBrain.Warmth]; c.thoughtReady = ready;
            c.thoughtThirst = s.creatureNutrition ? Need(c, Nutrient.Water) : 0f;
            for (int o = 0; o < c.brainOutputs.Length; o++) c.brainOutputs[o] = float.NegativeInfinity;
            _bestScore = float.NegativeInfinity;
            _bestAct = CreatureActivity.Rest;
            _bestAim = Target.Place(c.pos);
            c.decisionTimer = OnTimer(c) ? s.brainDecisionDays : s.brainEventMaxDays;
            bool move = CanMove(c), eat = CanEat(c), strike = CanStrike(c);
            const int A = 1 << (int)CreatureActivity.Approach, V = 1 << (int)CreatureActivity.Avoid, E = 1 << (int)CreatureActivity.Eat,
                      K = 1 << (int)CreatureActivity.Attack, P = 1 << (int)CreatureActivity.Reproduce, R = 1 << (int)CreatureActivity.Rest,
                      H = 1 << (int)CreatureActivity.WarmUp, C = 1 << (int)CreatureActivity.CoolDown, D = 1 << (int)CreatureActivity.Dormant;
            int moving = move ? A | V : 0;

            // Places: here, and a ring of spots a few body lengths out (the first one roughly ahead, give or take 60°).
            // Step 172: in a cave the places are spots on the cave floors it can walk to, and the way out; on the open ground,
            // a cave mouth it notices is a place too (a dark, sheltered spot with the cave's steady air).
            bool inCave = InCave(c);
            _places.Clear();
            _places.Add(inCave ? Target.PlaceBelow(c.pos, c.caveY) : Target.Place(c.pos));
            float ahead = c.heading + (s.decideOnAllCores ? DecideRand(c, -60f, 60f) : Rand(-60f, 60f));
            float ring = Mathf.Max(3f, c.form.Length * 2f);
            for (int k = 0; k < 8; k++)
            {
                var p = c.pos + Dir(ahead + k * 45f) * ring;
                if (!w.InBounds(p)) continue;
                if (!inCave) _places.Add(Target.Place(p));
                else if (CaveFloorNear(p, c.caveY, out float fy, 1.5f, 1.5f)) _places.Add(Target.PlaceBelow(p, fy));
            }
            int mouthIdx = -1;
            if (move && s.creatureBehaviour && s.creatureCaves)
            {
                if (inCave && MouthNear(c.pos, 60f, out var way, out _)) _places.Add(Target.Place(way));
                else if (!inCave && MouthNear(c.pos, MouthSenseRange, out var mouth, out float inside)) { mouthIdx = _places.Count; _places.Add(Target.PlaceBelow(mouth, inside)); }
            }
            int warmest = 0, coolest = 0;
            float tw = float.MinValue, tc = float.MaxValue;
            for (int i = 0; i < _places.Count; i++)
            {
                float t = AirAt(_places[i]);
                if (t > tw) { tw = t; warmest = i; }
                if (t < tc) { tc = t; coolest = i; }
            }
            for (int i = 0; i < _places.Count; i++)
            {
                if (i > 0 && !move) break;   // a body that can't move can only do something here (the rest would be masked out)
                var t = _places[i];
                DescribePlace(c, t, x);
                int mask = (i == 0 ? R | (s.dormancy ? D : 0) | (ready ? P : 0) : moving) | (i == warmest ? H : 0) | (i == coolest ? C : 0);
                if (i > 0 && !move) mask &= ~(H | C);
                if (i == mouthIdx) mask &= H | C;   // step 172: it goes into a cave to warm up or cool down (its steady air)
                Consider(c, brain, t, mask);
            }

            // A body that can't move, eat or strike can do nothing with water, other bodies or carcasses: it doesn't look.
            if (!move && !eat && !strike)
            {
                c.threat = null; c.threatLevel = 0f; c.threatSensed = Detection.How.None;
                Pend(c);
                return;
            }

            // Water: the nearest open water it can sense, or else the wettest ground around. From inside a cave it remembers the
            // water and trees outside: going to them takes it out through a mouth first (step 172).
            {
                var t = Target.Water(WaterSpot(c));
                DescribePlace(c, t, x);
                bool there = !inCave && (NearWater(c.pos) || Wetness(c.pos) >= 0.75f);
                Consider(c, brain, t, (eat && (move || there) ? E : 0) | (move && !there ? A : 0));
            }

            // Bodies it notices (roadmap step 76; Phase 20: by sight, or by running into them).
            c.threat = null; c.threatLevel = 0f; c.threatSensed = Detection.How.None;
            if (s.creatureBehaviour)
            {
                var senses = SensesOf(c.form);
                float reach = Mathf.Max(senses.sightRange * 2f, 0.5f * c.form.Length + 3f);
                float reach2 = reach * reach;
                long tp = SimProfiler.Start();
                SensedNear(c, reach, _nearCreatures);
                foreach (int oi in _nearCreatures)
                {
                    var o = creatures[oi];
                    if (o == c || o.dead || (o.pos - c.pos).sqrMagnitude > reach2) continue;
                    if (!SameSpace(InCave(c), c.caveY, InCave(o), o.caveY)) continue;   // step 172: rock between them
                    var how = Detection.Notices(senses, c.pos, c.heading, c.form.Length, o.form.body, o.form.Length, o.pos, Hidden(o));
                    if (how == Detection.How.Sight && inCave && Dark(c)) how = Detection.How.None;   // no light, no sight
                    if (how == Detection.How.None) continue;
                    var aim = Target.Of(o);
                    DescribeCreature(c, o, x);
                    float threat = x[CreatureBrain.Danger] * Mathf.Max(0.5f, x[CreatureBrain.Closing]);
                    if (threat > c.threatLevel) { c.threatLevel = threat; c.threat = o; c.threatSensed = how; }
                    bool inReach = (o.pos - c.pos).magnitude <= Contact(c, aim) + 0.02f;
                    Consider(c, brain, aim, moving | ((move || inReach) ? (eat ? E : 0) | (strike ? K : 0) : 0));
                }
                SimProfiler.Stop(SimProfiler.Section.Perceive, tp);
            }

            // Carcasses it can see (Phase 20: sight only; in the dark, only one it runs into).
            {
                float r = FoodReach(c, inCave && Dark(c)), r2 = r * r;
                _sim.CarcassesNear(c.pos, r, _nearFood);
                foreach (int mi in _nearFood)
                {
                    var m = _sim.carcasses[mi];
                    if (m.kg <= 0.5f || m.gone || (m.pos - c.pos).sqrMagnitude > r2) continue;
                    if (!SameSpace(inCave, c.caveY, m.inCave, m.caveY)) continue;
                    var aim = Target.Of(m);
                    DescribeCarcass(c, m, x);
                    bool inReach = (m.pos - c.pos).magnitude <= Contact(c, aim) + 0.02f;
                    Consider(c, brain, aim, moving | ((move || inReach) && eat ? E : 0));
                }
            }

            // The film on the cave floor right around it (within a step or two: it walks onto it, it needs no light).
            if (inCave && _sim.caveFilm != null) ConsiderFilm(c, brain, x, moving, move, eat ? E : 0);
            // The lower rungs' life on the ground right around it (designer 2026-12-11: square states, not bodies).
            if (!inCave && _sim.squareLayers.Count > 0) ConsiderSquare(c, brain, x, moving, move, eat ? E : 0);

            Pend(c);
        }

        /// <summary>Runs the brain on one target and keeps the best allowed pair.</summary>
        void Consider(Creature c, CreatureBrain brain, Target t, int mask)
        {
            // Nothing in it this body can digest (or a full water store): eating it is not possible.
            if (c.brainInputs[CreatureBrain.Food] <= 0f) mask &= ~(1 << (int)CreatureActivity.Eat);
            if (mask == 0) return;
            brain.Think(c.brainInputs, _think);
            for (int a = 0; a < CreatureBrain.Outputs; a++)
            {
                if ((mask & (1 << a)) == 0) continue;
                var act = (CreatureActivity)a;
                float score = _think[a];
                if (act == c.activity && t.Same(c.aim) && c.state != CreatureState.Idle) score += Stickiness;
                if (score > c.brainOutputs[a]) c.brainOutputs[a] = score;
                if (score > _bestScore) { _bestScore = score; _bestAct = act; _bestAim = t; }
            }
        }

        /// <summary>Starts (or carries on with) the winning pair.</summary>
        void Choose(Creature c, CreatureActivity act, Target t, float score)
        {
            var s = _sim.settings;
            bool same = act == c.activity && t.Same(c.aim) && c.state != CreatureState.Idle;
            c.activity = act;
            c.aim = t;
            c.aimScore = score;
            if (same) return;
            c.eatTimer = 0f;
            c.state = CreatureState.Moving;
            switch (act)
            {
                case CreatureActivity.Avoid:
                    c.stateTimer = s.behaviourDays;
                    if (t.body != null) { flights++; CreatureHistory.Add(c, LifeEvent.Fled, _sim.Day, t.body); }
                    break;
                case CreatureActivity.Attack:
                    c.stateTimer = 2f * s.behaviourDays;
                    if (t.body != null)
                    {
                        if (t.body.aim.body == c && t.body.activity == CreatureActivity.Attack) { standoffs++; CreatureHistory.Add(c, LifeEvent.StoodGround, _sim.Day, t.body); }
                        else CreatureHistory.Add(c, LifeEvent.Hunted, _sim.Day, t.body);
                        t.body.decisionTimer = -1f;   // it gets to react, even mid-meal
                    }
                    break;
                case CreatureActivity.Rest:
                    c.state = CreatureState.Acting;
                    rests++;
                    break;
                case CreatureActivity.Dormant:   // step 213b: it does almost nothing until it thinks again (on its own, or when something happens to it)
                    c.state = CreatureState.Acting;
                    dormancies++;
                    break;
                case CreatureActivity.Reproduce:
                    GiveBirth(c);
                    c.state = CreatureState.Idle;
                    c.decisionTimer = 0.2f;
                    break;
            }
        }

        // ---------------- What a creature sees of each target (step 160) ----------------

        void FillSelf(Creature c, float[] x, bool ready)
        {
            var s = _sim.settings;
            var f = c.form;
            x[CreatureBrain.Energy] = Mathf.Clamp01(c.energy / Mathf.Max(1f, f.body.cost * 2f));
            for (int i = 0; i < CreatureNutrition.StoreInputs; i++)
                x[CreatureBrain.StoreFirst + i] = c.stores == null || f.storeCapacity == null || !s.creatureNutrition || f.dailyNeeds[i] <= 0f ? 1f :   // a nutrient it doesn't need reads as full
                    Mathf.Clamp01(c.stores[i] / Mathf.Max(1e-6f, f.storeCapacity[i]));
            int oi = CreatureNutrition.OxygenIndex;   // step 171: its breath
            x[CreatureBrain.Oxygen] = c.stores == null || f.storeCapacity == null || !s.creatureNutrition ? 1f : Mathf.Clamp01(c.stores[oi] / Mathf.Max(1e-9f, f.storeCapacity[oi]));
            x[CreatureBrain.Warmth] = Mathf.Clamp((c.bodyTemperature - s.creatureColdLimit) / Mathf.Max(1f, s.creatureHeatLimit - s.creatureColdLimit), -1f, 2f);
            x[CreatureBrain.Health] = Mathf.Clamp01(c.health);
            x[CreatureBrain.Age] = Mathf.Clamp01(c.age / Mathf.Max(1f, f.Lifespan));
            x[CreatureBrain.Ready] = ready ? 1f : 0f;
            x[CreatureBrain.Bias] = 1f;
            x[CreatureBrain.SinceAte] = Mathf.Clamp01((c.age - c.ateAtAge) / 10f);   // (designer 2026-12-15: how long since it last ate)
        }

        static void ClearTarget(float[] x)
        {
            for (int i = CreatureBrain.SelfInputs; i < CreatureBrain.Bias; i++) x[i] = 0f;
            x[CreatureBrain.Remembered] = 0f;
        }

        /// <summary>
        /// The distance input: how long the trip takes this body, log10(1 + days) / 2 (half a day 0.09, 1 day 0.15, 10 days 0.52,
        /// 100 days or more 1). Measured in its own travel time, so a slow crawler and a fast runner each see near and far
        /// on their own scale, and a tree 50 m off doesn't look almost as close as one 10 m off.
        /// </summary>
        float Far(Creature c, float d)
        {
            float speed = Mathf.Max(0.05f, c.form.SpeedPerDay(_sim.settings.crawlSecondsPerDay, c.Wounded) * SpeedScale(c));
            return Mathf.Clamp01(Mathf.Log10(1f + d / speed) * 0.5f);
        }

        static float RelSize(float theirKg, float myKg) => Mathf.Clamp(Mathf.Log(Mathf.Max(1e-3f, theirKg) / Mathf.Max(1e-3f, myKg), 2f) / 4f, -1f, 1f);

        /// <summary>The air temperature at a place (on a cave floor: the cave's steady air).</summary>
        float AirAt(Target t) => t.underground ? _sim.world.TemperatureAt(new Vector3(t.place.x, t.y + 0.3f, t.place.y), _sim.Day) : AirAt(t.place);
        float AirHere(Creature c) => InCave(c) ? _sim.world.TemperatureAt(Pos3(c), _sim.Day) : AirAt(c.pos);
        /// <summary>Too dark in its cave to see anything.</summary>
        bool Dark(Creature c) => _sim.world.CaveLight(Pos3(c) + Vector3.up * 0.3f) < 0.1f;

        float AirAt(Vector2 p)
        {
            int cell = _sim.world.CellOf(p);
            return cell >= 0 ? _sim.world.Temperature(cell, _sim.Day) : _sim.settings.flatWorldTemperature;
        }

        /// <summary>How much warmer it is there than here (10 °C = 1), and whether there is air to breathe.</summary>
        void Surroundings(Creature c, Vector2 p, float[] x)
        {
            x[CreatureBrain.Warmer] = Mathf.Clamp((AirAt(p) - AirHere(c)) / 10f, -1f, 1f);
            x[CreatureBrain.TargetOxygen] = Mathf.Clamp01(Breathing.SupplyAt(c, _sim.world, p));   // step 171: could it breathe there?
        }

        public void DescribePlace(Creature c, Target t, float[] x)
        {
            ClearTarget(x);
            var p = t.place;
            x[CreatureBrain.Distance] = Far(c, (p - c.pos).magnitude);
            Surroundings(c, p, x);
            int cell = _sim.world.CellOf(p);
            x[CreatureBrain.Light] = cell >= 0 ? Mathf.Clamp01(LightAt(cell, HeightNow(c)) * 0.5f) : 0f;   // Phase 21: at its own height, under whatever shades it
            x[CreatureBrain.Shelter] = Shelter(p);
            if (t.underground)
            {
                // Step 172: a cave floor: as dark as the cave is there, fully sheltered, its steady air and thinner oxygen.
                var q = new Vector3(p.x, t.y + 0.3f, p.y);
                x[CreatureBrain.Light] = Mathf.Clamp01(_sim.world.CaveLight(q) * 0.5f);
                x[CreatureBrain.Shelter] = 1f;
                x[CreatureBrain.Warmer] = Mathf.Clamp((AirAt(t) - AirHere(c)) / 10f, -1f, 1f);
                x[CreatureBrain.TargetOxygen] = Mathf.Clamp01(c.form.breatheAir * _sim.world.AirOxygen(q));
                // Film it can see on the floor there (lit): a place worth walking to for a grazer.
                if (_sim.caveFilm != null && cell >= 0 && CanEat(c) && _sim.world.CaveLight(q) >= 0.1f) x[CreatureBrain.Food] = FilmFood(c, FilmAround(cell, t.y));
            }
            else if (_sim.squareLayers.Count > 0 && cell >= 0 && CanEat(c)) x[CreatureBrain.Food] = SquareFood(c, cell);   // the lower rungs' life standing there
            if (t.water) x[CreatureBrain.Food] = WaterFood(c);
        }

        public void DescribeCreature(Creature c, Creature o, float[] x)
        {
            ClearTarget(x);
            Vector2 to = o.pos - c.pos;
            float d = to.magnitude;
            x[CreatureBrain.Distance] = Far(c, d);
            // Coming closer: heading for me, or at least moving my way.
            if (o.state == CreatureState.Moving)
                x[CreatureBrain.Closing] = o.aim.body == c && o.activity != CreatureActivity.Avoid ? 1f
                    : d > 1e-3f ? 0.5f * Mathf.Clamp01(Vector2.Dot(Dir(o.heading), -to / d)) : 0f;
            x[CreatureBrain.Size] = RelSize(o.form.body.mass * o.growth, c.form.body.mass * c.growth);
            bool kin = Related(o.form, c.form);
            x[CreatureBrain.SameSpecies] = SpeciesOf(o.form) == SpeciesOf(c.form) ? 1f : 0f;
            x[CreatureBrain.Kin] = kin ? 1f : 0f;
            x[CreatureBrain.Food] = BodyFood(c, o.form, o.form.body.mass * Mathf.Max(0f, o.growth - (o.form.stats?.buriedShare ?? 0f)), o.form.body.OuterHardness);   // only what is above the ground can be eaten
            // Danger: its chance of beating me (own kind doesn't count, unless it is coming for me).
            bool comingForMe = o.aim.body == c && (o.activity == CreatureActivity.Attack || o.activity == CreatureActivity.Eat);
            float theirOdds = Odds(o, c);
            x[CreatureBrain.Danger] = kin && !comingForMe ? 0f : Mathf.Clamp01((theirOdds - 0.35f) * 2f);
            var best = o.form.AttacksFor(o.Wounded)?.Best;
            x[CreatureBrain.Reaches] = best != null && d <= best.reach * LengthScale(o) + 0.5f * (Length(c) + Length(o)) ? 1f : 0f;
            x[CreatureBrain.Alive] = 1f;
            x[CreatureBrain.Moving] = o.state == CreatureState.Moving ? 1f : 0f;
            x[CreatureBrain.Remembered] = Remembered(c, o.form);   // its line, as its own line remembers it
            x[CreatureBrain.Anchored] = CanMove(o) ? 0f : 1f;
            Surroundings(c, o.pos, x);
        }

        public void DescribeCarcass(Creature c, Carcass m, float[] x)
        {
            ClearTarget(x);
            x[CreatureBrain.Distance] = Far(c, (m.pos - c.pos).magnitude);
            x[CreatureBrain.Size] = RelSize(m.kg, c.form.body.mass * c.growth);
            x[CreatureBrain.SameSpecies] = SpeciesOf(m.form) == SpeciesOf(c.form) ? 1f : 0f;
            x[CreatureBrain.Kin] = Related(m.form, c.form) ? 1f : 0f;
            x[CreatureBrain.Food] = BodyFood(c, m.form, m.kg, m.form.body.OuterHardness * 0.5f);
            x[CreatureBrain.Remembered] = Remembered(c, m.form);
            Surroundings(c, m.pos, x);
        }

        /// <summary>0..1: how much of the spot lies under the spread of bodies taller than a metre (shade, cover).</summary>
        float Shelter(Vector2 p)
        {
            CreaturesNear(p, 8f, _shelterNear);
            float best = 0f;
            foreach (int i in _shelterNear)
            {
                var o = creatures[i];
                if (o.dead || HeightNow(o) < 1f) continue;
                float r = o.form.spread * LengthScale(o);
                if (r <= 0f) continue;
                float d = (o.pos - p).magnitude / r;
                if (d < 1f) best = Mathf.Max(best, 1f - d * d);
            }
            return best;
        }

        /// <summary>How far across a body is now: its length, or for a rooted body (which stands at its centre) its spread.</summary>
        public static float Reach(Creature c) => c.form.rooted ? Mathf.Max(Length(c), 2f * c.form.spread * LengthScale(c)) : Length(c);

        /// <summary>
        /// 0..1: what my mouth and gut would get from a body: its tissue's value to me right now (what I'm short of, how hungry I
        /// am), times how well my mouth deals with its hardness, times how much of a meal there is, after its defences.
        /// </summary>
        float FoodValue(Creature c, float[] food, float energyPerKg, float rate, float availableKg, float defended)
        {
            var b = c.form.body;
            if (b.biteRate <= 0f || rate <= 0f) return 0f;
            float v = CreatureNutrition.Value(c, food, energyPerKg) * Mathf.Clamp01(rate / b.biteRate);
            float meal = Mathf.Max(1e-4f, rate * BiteScale(c) * _sim.settings.creatureForageDays);
            // Less than about four meals there counts for less: a small body has little to give, and every bite hurts it more.
            // Need still makes a little food worth it.
            return v / (v + 2f) * Mathf.Clamp01(availableKg / (4f * meal)) * Mathf.Clamp01(defended);
        }

        /// <summary>Food value of a body, alive or dead.</summary>
        float BodyFood(Creature c, CreatureForm f, float kg, float hardness)
        {
            return FoodValue(c, CreatureNutrition.MeatFood(f), CreatureNutrition.MeatEnergyPerKg(f), c.form.body.BiteRateAgainst(hardness), kg, 1f);
        }

        /// <summary>Food value of water: it gives only water, so it is worth how thirsty the body is.</summary>
        float WaterFood(Creature c)
        {
            if (!CanEat(c)) return 0f;
            int wi = CreatureNutrition.WaterIndex;
            if (c.stores == null || c.form.storeCapacity == null || !_sim.settings.creatureNutrition) return 0f;
            // Worth something only to a thirsty body (store below 80%); once it drinks, it drinks to 95%.
            return Mathf.Clamp01(1f - c.stores[wi] / Mathf.Max(1e-6f, 0.8f * c.form.storeCapacity[wi]));
        }

        /// <summary>Where to drink: the edge of the nearest open water it can sense, else the wettest ground a few metres out (or here).</summary>
        Vector2 WaterSpot(Creature c)
        {
            var w = _sim.world;
            int cell = w.CellOf(c.pos);
            if (cell < 0) return c.pos;
            if (NearWater(c.pos) || Wetness(c.pos) >= 0.75f) return c.pos;
            if (w.waterDistance[cell] <= SenseRange(c.form.body) * c.fx.sight)
                return c.pos + Dir(w.HeadingToWater(c.pos, c.heading)) * w.waterDistance[cell];
            return c.pos + Dir(WetterHeading(c)) * Mathf.Max(3f, c.form.Length * 2f);
        }

        // ---------------- Doing it ----------------

        /// <summary>How close it must be to act on a target: touching it (bodies), or standing on it (places).</summary>
        float Contact(Creature c, Target t)
        {
            if (t.body != null) return 0.5f * (Length(c) + Reach(t.body)) + 0.2f;
            if (t.carcass != null) return 0.1f + Length(c) * 0.5f + 0.05f;
            return 0.3f;
        }

        void Act(Creature c, float days, float speed, float bite)
        {
            var s = _sim.settings;
            if (c.state != CreatureState.Moving) c.moveMode = MoveMode.Ground;   // (a body that can't move simply stays: there is no anchored mode, step 184)
            switch (c.activity)
            {
                case CreatureActivity.Approach:
                case CreatureActivity.WarmUp:
                case CreatureActivity.CoolDown:
                    if (c.aim.None) { c.state = CreatureState.Idle; break; }
                    if (GoTo(c, days, speed, false))
                        // Arrived. At a place it was only passing through: think again. At a body or a warm or cool spot: stay.
                        c.state = c.activity == CreatureActivity.Approach && c.aim.Ref == null ? CreatureState.Idle : CreatureState.Acting;
                    break;

                case CreatureActivity.Avoid:
                {
                    if (c.aim.None) { c.state = CreatureState.Idle; break; }
                    Vector2 away = c.pos - c.aim.Pos;
                    if (away.sqrMagnitude < 1e-6f) away = Dir(c.heading);
                    away.Normalize();
                    c.heading = Mathf.Atan2(away.x, away.y) * Mathf.Rad2Deg;
                    if (!CanMove(c)) { c.state = CreatureState.Idle; break; }
                    c.state = CreatureState.Moving;
                    Move(c, away, speed * s.fleeSpeedMultiplier, days, float.MaxValue, true);
                    break;
                }

                case CreatureActivity.Eat:
                    if (c.aim.None) { c.state = CreatureState.Idle; break; }
                    if (c.state != CreatureState.Acting)
                    {
                        // It eats for whatever of this step is left once it gets there: a body that thinks seldom (event time) walks
                        // to its food and eats in the same step, rather than waiting for its next turn to start.
                        var from = c.pos;
                        if (!GoTo(c, days, speed, false))
                        {
                            if (c.aim.None || (c.aim.Pos - c.pos).magnitude - Contact(c, c.aim) > 0.02f) break;
                            days -= (c.pos - from).magnitude / Mathf.Max(1e-4f, speed);
                            if (days <= 1e-3f) break;
                        }
                        if (!StartEating(c)) break;
                    }
                    long tEat = SimProfiler.Start(); EatAim(c, days, bite); SimProfiler.Stop(SimProfiler.Section.Eat, tEat);
                    break;

                case CreatureActivity.Attack:
                    if (c.aim.None) { c.state = CreatureState.Idle; break; }
                    if (GoTo(c, days, speed, true)) { long tStrike = SimProfiler.Start(); Strike(c, days); SimProfiler.Stop(SimProfiler.Section.Strike, tStrike); }
                    break;

                case CreatureActivity.Rest:
                case CreatureActivity.Dormant:
                    c.state = CreatureState.Acting;
                    break;

                default:
                    c.state = CreatureState.Idle;
                    break;
            }
        }

        /// <summary>Moves towards the target (the cheapest way, or the fastest when <paramref name="fast"/>). True once it is there.</summary>
        bool GoTo(Creature c, float days, float speed, bool fast)
        {
            if (InCave(c) != InCave(c.aim) && !CrossOver(c, days, speed, fast)) return false;
            if (c.aim.water && (NearWater(c.pos) || Wetness(c.pos) >= 0.75f)) return true;
            Vector2 to = c.aim.Pos - c.pos;
            float dist = to.magnitude - Contact(c, c.aim);
            // Attacking: the encounter starts once they are within the longer of their two attacks' reaches (measured in the trials,
            // scaled with size), so a body with a long reach can strike while the other is still closing in.
            if (c.activity == CreatureActivity.Attack && c.aim.body != null)
                dist -= Mathf.Max((c.form.AttacksFor(c.Wounded)?.Best?.reach ?? 0f) * LengthScale(c), (c.aim.body.form.AttacksFor(c.aim.body.Wounded)?.Best?.reach ?? 0f) * LengthScale(c.aim.body));
            if (to.sqrMagnitude > 1e-6f) c.heading = Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg;
            if (dist <= 0.02f) return true;
            if (!CanMove(c)) { c.state = CreatureState.Idle; return false; }   // out of reach of a body that can't move
            c.state = CreatureState.Moving;
            Move(c, to / to.magnitude, speed, days, dist, fast);
            return false;
        }

        /// <summary>Arrived at food: a living body others are eating may be contested. False if it gave way.</summary>
        bool StartEating(Creature c)
        {
            // Water: only at the edge of open water or on wet ground. A dry spot on the way there just means "think again"
            // (the next water spot it picks is further along towards wetter ground).
            if (c.aim.water && !NearWater(c.pos) && Wetness(c.pos) < 0.75f) { c.state = CreatureState.Idle; c.decisionTimer = 0f; return false; }
            if (c.aim.body != null && !ContestFood(c, c.aim.body)) return false;
            c.state = CreatureState.Acting;
            c.eatTimer = 0f;
            return true;
        }

        void EatAim(Creature c, float days, float bite)
        {
            var a = c.aim;
            if (a.carcass != null) EatCarcass(c, days, bite);
            else if (a.film) EatFilm(c, days, bite);
            else if (a.square) EatSquare(c, days, bite);
            else if (a.body != null) BiteBody(c, days, bite);
            else if (a.water)
            {
                // Drinking happens in the water store (twice as fast while it is doing nothing else); it stays until it is full.
                if (c.stores == null || !_sim.settings.creatureNutrition ||
                    c.stores[CreatureNutrition.WaterIndex] >= 0.95f * c.form.storeCapacity[CreatureNutrition.WaterIndex])
                { c.state = CreatureState.Idle; c.decisionTimer = 0f; }
            }
            else c.state = CreatureState.Idle;
        }

        void FinishMeal(Creature c, object meal)
        {
            c.lastMeal = meal;
            c.woken = true;   // (designer 2026-12-15: its meal ended, food gone or done: it takes its next turn now)
            c.aim = default;
            c.state = CreatureState.Idle;
            c.decisionTimer = 0f;
        }


        // ---------------- The lower rungs' life (square states) ----------------

        /// <summary>Kg of the lower rungs' life in a cell and the cells round it (a step or two).</summary>
        float SquareAround(int cell)
        {
            if (cell < 0) return 0f;
            var w = _sim.world;
            int cx = cell % w.size, cz = cell / w.size;
            float sum = 0f;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = cx + dx, z = cz + dz;
                if (x < 0 || z < 0 || x >= w.size || z >= w.size) continue;
                sum += _sim.SquareKgAt(z * w.size + x);
            }
            return sum;
        }

        /// <summary>Food value of the lower rungs' life around a cell: what its bodies are made of, as hard to bite as they are.</summary>
        float SquareFood(Creature c, int cell)
        {
            float kg = SquareAround(cell);
            if (kg <= 0f) return 0f;
            var food = _sim.SquareMix(cell, out float energy, out float hardness);
            if (food == null) return 0f;
            return FoodValue(c, food, energy, c.form.body.BiteRateAgainst(hardness), kg, 1f);
        }

        /// <summary>The richest patch of the lower rungs' life within a step or two, offered to the brain as something to eat.</summary>
        void ConsiderSquare(Creature c, CreatureBrain brain, float[] x, int moving, bool move, int eatMask)
        {
            if (eatMask == 0) return;
            var w = _sim.world;
            float r = move ? 1.6f : 0.8f;
            int ri = Mathf.CeilToInt(r / w.cellSize), here = w.CellOf(c.pos);
            if (here < 0) return;
            int hx = here % w.size, hz = here / w.size, best = -1;
            float bestScore = 0f;
            for (int dz = -ri; dz <= ri; dz++)
            for (int dx = -ri; dx <= ri; dx++)
            {
                int gx = hx + dx, gz = hz + dz;
                if (gx < 0 || gz < 0 || gx >= w.size || gz >= w.size) continue;
                float d = Mathf.Sqrt(dx * dx + dz * dz) * w.cellSize;
                if (d > r) continue;
                int cell = gz * w.size + gx;
                if (w.blocked[cell]) continue;
                float kg = _sim.SquareKgAt(cell);
                if (kg < 1e-4f) continue;
                float score = kg / (1f + 0.3f * d);
                if (score > bestScore) { bestScore = score; best = cell; }
            }
            if (best < 0) return;
            var p = w.CellCenter(best);
            var aim = Target.Square(p);
            ClearTarget(x);
            x[CreatureBrain.Distance] = Far(c, (p - c.pos).magnitude);
            x[CreatureBrain.Size] = RelSize(SquareAround(best), c.form.body.mass * c.growth);
            x[CreatureBrain.Food] = SquareFood(c, best);
            Surroundings(c, p, x);
            bool inReach = (p - c.pos).magnitude <= Contact(c, aim) + 0.02f;
            Consider(c, brain, aim, moving | ((move || inReach) ? eatMask : 0));
        }

        [System.ThreadStatic] static float[] _squareFoodT;

        /// <summary>Grazes the lower rungs' life where it stands (and the cells round it); what it takes is handed down to their chunks.</summary>
        void EatSquare(Creature c, float days, float vigor)
        {
            var s = _sim.settings;
            var w = _sim.world;
            int cell = w.CellOf(c.aim.place);
            float hardness = 0f;
            var mix = cell >= 0 ? _sim.SquareMix(cell, out _, out hardness) : null;
            if (mix == null) { FinishMeal(c, null); return; }
            float want = IntakeKg(c, false, hardness, vigor, days);   // (the one intake step)
            var food = _squareFoodT ??= new float[CreatureNutrition.Count];
            var total = new float[CreatureNutrition.Count];
            float kg = 0f, energy = 0f;
            int cx = cell % w.size, cz = cell / w.size;
            for (int dz = -1; dz <= 1 && kg < want; dz++)
            for (int dx = -1; dx <= 1 && kg < want; dx++)
            {
                int x = cx + dx, z = cz + dz;
                if (x < 0 || z < 0 || x >= w.size || z >= w.size) continue;
                float got = _sim.TakeSquareKg(z * w.size + x, want - kg, food, out float e);
                if (got <= 0f) continue;
                for (int i = 0; i < total.Length; i++) total[i] += food[i] * got;
                energy += e * got;
                kg += got;
            }
            if (kg <= 0f) { FinishMeal(c, null); return; }
            for (int i = 0; i < total.Length; i++) total[i] /= kg;
            c.energy += CreatureNutrition.Digest(c, total, energy / kg, 1f, kg);
            if (s.creatureNutrition) Absorb(c, total, kg);
            meatKgEaten += kg;
            Ate(c, FoodKind.Meat, kg);
            c.eatenKg += kg;
            c.lastBiteKgPerDay = days > 0f ? kg / days : 0f;
            c.eatTimer += days;
            if (c.eatTimer >= s.creatureForageDays || SquareAround(cell) < 1e-4f) FinishMeal(c, null);
        }
        // ---------------- The film on cave floors ----------------

        /// <summary>Film in the 3 × 3 cells around a cell, on the floor near height y, kg (what a creature can graze there).</summary>
        float FilmAround(int cell, float y)
        {
            var w = _sim.world;
            int cx = cell % w.size, cz = cell / w.size;
            float sum = 0f;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = cx + dx, z = cz + dz;
                if (x < 0 || z < 0 || x >= w.size || z >= w.size) continue;
                sum += _sim.CaveFilmAt(z * w.size + x, y);
            }
            return sum;
        }

        /// <summary>Food value of the film: soft, wet food for a grazing mouth.</summary>
        float FilmFood(Creature c, float kg) =>
            FoodValue(c, _sim.CaveFilmFood(), EvolutionSim.CaveFilmEnergyPerKg, c.form.body.BiteRateAgainst(FilmHardness), kg, 1f);

        const float FilmHardness = 0.2f;

        /// <summary>The richest patch of film within a step or two on its own cave floor (it walks onto it), offered to the brain as something to eat.</summary>
        void ConsiderFilm(Creature c, CreatureBrain brain, float[] x, int moving, bool move, int eatMask)
        {
            if (eatMask == 0) return;
            var w = _sim.world;
            // Only film it can reach from here (the floors it can walk to); film further off is seen from the places around it, where they are lit.
            float r = move ? 1.6f : 0.8f;
            int ri = Mathf.CeilToInt(r / w.cellSize), here = w.CellOf(c.pos);
            if (here < 0) return;
            int hx = here % w.size, hz = here / w.size, best = -1;
            float bestScore = 0f, bestKg = 0f;
            for (int dz = -ri; dz <= ri; dz++)
            for (int dx = -ri; dx <= ri; dx++)
            {
                int gx = hx + dx, gz = hz + dz;
                if (gx < 0 || gz < 0 || gx >= w.size || gz >= w.size) continue;
                float d = Mathf.Sqrt(dx * dx + dz * dz) * w.cellSize;
                if (d > r) continue;
                int cell = gz * w.size + gx;
                if (_sim.CaveFilmAt(cell, c.caveY) < 0.02f) continue;
                if (cell != here && !CaveFloorNear(w.CellCenter(cell), c.caveY, out _, 1.2f, 1.2f)) continue;
                float kg = FilmAround(cell, c.caveY);
                float score = kg / (1f + 0.3f * d);
                if (score > bestScore) { bestScore = score; best = cell; bestKg = kg; }
            }
            if (best < 0) return;
            var p = w.CellCenter(best);
            var aim = Target.Film(p, _sim.caveFilmY[best]);
            ClearTarget(x);
            x[CreatureBrain.Distance] = Far(c, (p - c.pos).magnitude);
            x[CreatureBrain.Size] = RelSize(bestKg, c.form.body.mass * c.growth);
            x[CreatureBrain.Food] = FilmFood(c, bestKg);
            Surroundings(c, p, x);
            bool inReach = (p - c.pos).magnitude <= Contact(c, aim) + 0.02f;
            Consider(c, brain, aim, moving | ((move || inReach) ? eatMask : 0));
        }

        /// <summary>Grazes the film where it stands (and the cells around): water, protein and the rock's minerals.</summary>
        void EatFilm(Creature c, float days, float vigor)
        {
            var s = _sim.settings;
            var w = _sim.world;
            int cell = w.CellOf(c.aim.place);
            float want = IntakeKg(c, false, FilmHardness, vigor, days);   // (the one intake step)
            float kg = 0f;
            if (cell >= 0)
            {
                kg += _sim.TakeCaveFilm(cell, want);
                int cx = cell % w.size, cz = cell / w.size;
                for (int dz = -1; dz <= 1 && kg < want; dz++)
                for (int dx = -1; dx <= 1 && kg < want; dx++)
                {
                    int x = cx + dx, z = cz + dz;
                    if ((dx == 0 && dz == 0) || x < 0 || z < 0 || x >= w.size || z >= w.size) continue;
                    int n = z * w.size + x;
                    if (_sim.CaveFilmAt(n, c.aim.y) > 0f) kg += _sim.TakeCaveFilm(n, want - kg);
                }
            }
            if (kg <= 0f) { FinishMeal(c, null); return; }
            var food = _sim.CaveFilmFood();
            c.energy += CreatureNutrition.Digest(c, food, EvolutionSim.CaveFilmEnergyPerKg, 1f, kg);
            if (s.creatureNutrition) Absorb(c, food, kg);
            Ate(c, FoodKind.Leaves, kg);
            c.eatenKg += kg;
            c.lastBiteKgPerDay = days > 0f ? kg / days : 0f;
            c.eatTimer += days;
            if (c.eatTimer >= s.creatureForageDays || FilmAround(cell, c.aim.y) < 0.01f) FinishMeal(c, null);
        }

        /// <summary>Eats a carcass: ready-made protein and the dead body's minerals.</summary>
        void EatCarcass(Creature c, float days, float vigor)
        {
            var s = _sim.settings;
            var m = c.aim.carcass;
            float kg = Mathf.Min(m.kg, IntakeKg(c, false, m.form.body.OuterHardness * 0.5f, vigor, days));   // (the one intake step)
            if (kg <= 0f) { FinishMeal(c, null); return; }
            GainBody(c, m.form, kg);
            m.kg -= kg;
            bool own = m.killer == c;
            if (own) killedKgEaten += kg; else scavengedKg += kg;
            c.lastBiteKgPerDay = days > 0f ? kg / days : 0f;
            c.eatTimer += days;
            if (m.kg <= 1e-3f || c.eatTimer >= s.creatureForageDays) FinishMeal(c, null);
        }

        /// <summary>Energy and nutrients from <paramref name="kg"/> of a creature's body (and its poison, if it has any).</summary>
        void GainBody(Creature c, CreatureForm f, float kg)
        {
            var food = CreatureNutrition.MeatFood(f);
            c.energy += CreatureNutrition.Digest(c, food, CreatureNutrition.MeatEnergyPerKg(f), 1f, kg);
            if (_sim.settings.creatureNutrition) Absorb(c, food, kg);
            meatKgEaten += kg;
            c.eatenKg += kg;
            Ate(c, FoodKind.Meat, kg);
        }

        /// <summary>
        /// Bites a living creature: the bite takes part of its body (food), and the body is that much smaller; it grows it back from
        /// its own income (a grazed body that took nothing would feed its eaters whatever it caught). Only what is above the ground can
        /// be reached, and at most <see cref="SimSettings.livingBitePerDay"/> of it per eater per day. The victim gets to react (it may
        /// strike back while it is being eaten). A body with nothing in the ground eaten below <see cref="MinGrazedSize"/> of its full
        /// size dies.
        /// </summary>

        public const float MinGrazedSize = 0.1f;

        /// <summary>
        /// Step 234a: whether an eater can get at a body's stores. High enough: the stores' height is within its reach, or within the
        /// body's own height if it can climb it (it holds a wall and weighs less than the body's crush mass). Through the cover: ten
        /// of its best hits break the tissue around them. Stores underground are out of reach unless it pulls the body out.
        /// </summary>
        bool StoreReachable(Creature c, Creature o)
        {
            var st = o.form.stats; var card = c.form.CardFor(c.Wounded);
            if (st == null || card == null) return false;
            float ls = LengthScale(o);
            float storeH = st.storeHeight * ls;
            float height = 0f; foreach (var s in o.form.graph?.sections ?? new List<Body.Section>()) height = Mathf.Max(height, Mathf.Max(s.a.y, s.b.y) + s.MaxRadius);
            height *= ls;
            float lowY = 0f; foreach (var s in o.form.graph?.sections ?? new List<Body.Section>()) lowY = Mathf.Min(lowY, Mathf.Min(s.a.y, s.b.y) - s.MaxRadius);
            float ground = -lowY * ls;   // its lowest point is this far below the ground
            if (storeH < ground && !PullsOut(c, o)) return false;
            float reach = card.reachHeight * LengthScale(c) + ground;
            bool climbs = card.steepestHold >= 90f && card.clingSlickTrunk >= st.slickness && o.form.ability != null && c.form.body.mass * c.growth < o.form.ability.crushMass * Mathf.Max(0.05f, o.growth);
            if (climbs) reach = Mathf.Max(reach, height);
            if (storeH > reach) return false;
            var best = card.Best;
            return best != null && 10f * best.damage >= st.storeCover * ls * ls;
        }

        /// <summary>Step 270: the share of a body (by volume) that is storage tissue, out of reach of an eater that can't get at it.</summary>
        public static float StoredShare(Creature o) => Mathf.Clamp01(o.form.stats?.storeShare ?? 0f);

        /// <summary>Step 227a: whether an eater holds harder than a body in the ground is anchored (both from their grip trials).</summary>
        bool PullsOut(Creature eater, Creature o)
        {
            if (!_sim.settings.gripTrials) return false;
            var a = eater.form.ability; var b = o.form.ability;
            return a != null && b != null && a.hold * eater.growth > b.anchor * Mathf.Max(0.05f, o.growth);
        }

        void BiteBody(Creature c, float days, float vigor)
        {
            var o = c.aim.body;
            float mass = Mathf.Max(1e-3f, o.form.body.mass * o.growth);
            float buried = o.form.stats?.buriedShare ?? 0f;
            if (PullsOut(c, o)) buried = 0f;   // step 227a: it pulls harder than the body is anchored, so it can reach its buried part too
            float reachable = Mathf.Max(0f, o.growth - buried) * o.form.body.mass;   // an eater above the ground can't reach the rest
            float kg = Mathf.Min(Mathf.Min(mass * _sim.settings.livingBitePerDay * days, reachable), IntakeKg(c, false, o.form.body.OuterHardness, vigor, days));   // (the one intake step)
            if (_sim.settings.crowdHoldsPrey) kg *= Mathf.Clamp01(_sim.settings.upkeepAlone / Mathf.Max(1e-3f, Crowding(c)));   // (designer 2026-12-17: its own crowd holds its prey back)
            if (kg <= 0f) { FinishMeal(c, null); return; }
            // Step 270: what a body holds is in its tissue (an eater gets it with the meat, as always). Storage tissue holds no more,
            // but an eater that can't reach it (too high, under too hard a cover, underground) can't eat that share of the body: each
            // bite is worth that much less to it.
            float hidden = Mathf.Clamp01(o.form.stats?.storeShare ?? 0f);
            if (hidden > 0f && StoreReachable(c, o)) hidden = 0f;
            if (hidden > 0f) storesHidden++; else if ((o.form.stats?.storeShare ?? 0f) > 0f) storesTaken++;
            GainBody(c, o.form, kg * (1f - hidden));
            killedKgEaten += kg;
            c.lastBiteKgPerDay = days > 0f ? kg / days : 0f;
            o.growth = Mathf.Max(buried, o.growth - kg / Mathf.Max(1e-3f, o.form.body.mass));
            if (o.copy) AddTo(copyKgEaten, o.form, kg);   // Phase 31 (step 257): handed down to its chunk
            if (o.standIn) o.standInBitten += kg;   // (handed up to the bodies it stands for)
            if (o.decisionTimer > -1f) o.decisionTimer = -1f;
            o.touchedDay = _sim.Day; o.woken = true;   // step 207e: a sleeping crowd member wakes; any bitten body takes its turn now (2026-12-15)
            Remember(o, c.form, MemoryPerHurt);   // bitten: it remembers the biter's line (2026-12-07)
            if (buried <= 0f && o.growth < MinGrazedSize && !o.dead)
            {
                o.health = 0f; o.dead = true; o.deathCause = "Killed (eaten)"; o.killedBy = c;
                WitnessKill(o, c);
                CreatureHistory.Add(c, LifeEvent.WonFight, _sim.Day, o);
            }
            c.eatTimer += days;
            if (c.eatTimer >= _sim.settings.creatureForageDays && !o.dead) FinishMeal(c, null);
        }

        /// <summary>
        /// Close enough to the body it decided to attack: the encounter is played out (<see cref="Encounter"/>: blows at each one's
        /// attack speed, reach, running away). Afterwards it thinks again, and may attack again.
        /// </summary>
        void Strike(Creature c, float days)
        {
            var s = _sim.settings;
            var t = c.aim.body;
            huntsEnded++;
            if (t != null && !t.dead && s.creatureAttacks) { Encounter(c, t); return; }
            c.aim = default;
            c.state = CreatureState.Idle;
            c.decisionTimer = 0f;
        }

        /// <summary>
        /// Competition over food (roadmap step 86): arriving to eat a living body that unrelated bodies are eating, it sizes them up.
        /// Much stronger: it chases them off (no fight, they run). Much weaker: it gives way and looks for another. Otherwise they share.
        /// Returns false if it gave way.
        /// </summary>
        bool ContestFood(Creature c, Creature t)
        {
            var s = _sim.settings;
            if (!s.creatureBehaviour) return true;
            CreaturesNear(t.pos, Reach(t) + _maxLength + 2f, _nearContest);
            foreach (int oi in _nearContest)
            {
                var o = creatures[oi];
                if (o == c || o.dead || o.aim.body != t || o.state != CreatureState.Acting || o.activity != CreatureActivity.Eat || Related(o.form, c.form)) continue;
                float odds = Odds(c, o) + 0.05f * CreatureBrain.Gauss(_rng);
                if (odds >= s.chaseOffOdds)
                {
                    o.lastMeal = t; o.activity = CreatureActivity.Avoid; o.aim = Target.Of(c); o.state = CreatureState.Moving; o.stateTimer = 0.3f;
                    chasedOff++;
                    CreatureHistory.Add(c, LifeEvent.ChasedOff, _sim.Day, o);
                    CreatureHistory.Add(o, LifeEvent.GaveWay, _sim.Day, c);
                }
                else if (odds <= 1f - s.chaseOffOdds)
                {
                    c.lastMeal = t; c.aim = default; c.state = CreatureState.Idle; c.decisionTimer = 0f;
                    gaveWay++;
                    CreatureHistory.Add(c, LifeEvent.GaveWay, _sim.Day, o);
                    CreatureHistory.Add(o, LifeEvent.ChasedOff, _sim.Day, c);
                    return false;
                }
            }
            return true;
        }

        // ---------------- Moving: position modes (roadmap step 163) ----------------

        /// <summary>
        /// Moves up to <paramref name="speed"/> × <paramref name="days"/> metres (its walking speed) along <paramref name="dir"/>, at
        /// most <paramref name="maxStep"/>. The terrain of the next stretch decides which modes the body could use (walking, wading,
        /// climbing, jumping, falling, swimming, flying); the ability card says how fast and how costly each is compared
        /// to its walk. It takes the cheapest per metre, or the fastest when <paramref name="fast"/> (running away, chasing).
        /// With nothing that works (deep water and no way to swim or fly), it steers around, or turns back.
        /// </summary>
        void Move(Creature c, Vector2 dir, float speed, float days, float maxStep, bool fast)
        {
            float step0 = speed * days;
            if (step0 <= 0f || maxStep <= 0f) return;
            var w = _sim.world;
            var body = c.form.body;
            Vector2 next = c.pos + dir * Mathf.Min(step0, maxStep);
            float e = w.extent * 0.5f - c.form.Length;
            if (Mathf.Abs(next.x) > e || Mathf.Abs(next.y) > e)
            {
                next = new Vector2(Mathf.Clamp(next.x, -e, e), Mathf.Clamp(next.y, -e, e));
                c.heading += 180f + Rand(-45f, 45f);
                dir = next - c.pos;
                if (dir.sqrMagnitude < 1e-8f) return;
                dir.Normalize();
            }
            if (InCave(c)) { MoveUnderground(c, dir, Mathf.Min(step0, maxStep), days); return; }
            int nextCell = w.CellOf(next);
            // It came to drink: it stops at the water's edge.
            if (c.activity == CreatureActivity.Eat && c.aim.water && nextCell >= 0 && w.openWater[nextCell]) return;

            if (!PickMode(c, c.pos, next, fast, out var mode, out float sf, out float cf))
            {
                bool found = false;
                foreach (float turn in SteerAngles)
                {
                    Vector2 d2 = Rotate(dir, turn);
                    Vector2 n2 = c.pos + d2 * Mathf.Min(step0, maxStep);
                    if (!w.InBounds(n2) || !PickMode(c, c.pos, n2, fast, out mode, out sf, out cf)) continue;
                    dir = d2; found = true;
                    if (c.aim.Ref == null && c.activity == CreatureActivity.Approach) c.heading = Mathf.Atan2(d2.x, d2.y) * Mathf.Rad2Deg;
                    break;
                }
                // Step 172: no way straight on: its own best way round over the navigation graph.
                if (!found && !c.aim.None && Waypoint(c, AimPos3(c), out var via))
                {
                    Vector2 d3 = via - c.pos;
                    if (d3.sqrMagnitude > 1e-6f)
                    {
                        d3.Normalize();
                        Vector2 n3 = c.pos + d3 * Mathf.Min(step0, Mathf.Max(maxStep, 0.5f));
                        if (w.InBounds(n3) && PickMode(c, c.pos, n3, fast, out mode, out sf, out cf)) { dir = d3; found = true; }
                    }
                }
                if (!found) { c.heading += 180f + Rand(-60f, 60f); return; }
            }
            float step = Mathf.Min(step0 * sf, maxStep);
            if (step <= 0f) return;
            next = c.pos + dir * step;
            if (mode == MoveMode.Falling)
            {
                // The mode was picked for the whole step it wanted; a shorter step that stays on the ledge is still walking.
                if (w.CellOf(next) != w.CellOf(c.pos)) Fall(c, c.pos, next); else mode = MoveMode.Ground;
            }
            c.moveMode = mode;
            c.distance += step;
            c.energy -= step * c.form.MoveCostPerMetre(_sim.settings) * _sim.settings.moveCostFactor * cf * c.growth;   // (step 245: the slider)
            // The recorded walk advances one cycle per cycleDistance metres, so the feet don't skate (shorter strides when small).
            float perCycle = c.form.CycleDistance * LengthScale(c);
            c.gaitPhase += step / Mathf.Max(1e-3f, perCycle);
            c.Travel(next - c.pos);   // Phase 31: how far it ranges (unwrapped)
            int cellBefore = w.CellOf(c.pos);
            c.pos = w.Wrap(next);   // Phase 22: on a tile, off one edge and in at the other
            if (_sim.squareLayers.Count > 0 && !c.form.rooted && (c.pos - next).sqrMagnitude > 1f) _sim.RefillSquares(c.pos, 3f * Reach(c) + 4f);   // Phase 31 (step 262): fresh ground past the edge
            if (mode != MoveMode.Flying && mode != MoveMode.Swimming && mode != MoveMode.Drifting && w.CellOf(c.pos) != cellBefore) Trample(c);
            c.surface = SurfaceFor(mode, w, w.CellOf(next), c.surface);
        }

        readonly List<int> _trampleNear = new List<int>();

        /// <summary>
        /// Step 234: a body walking or climbing onto a still one heavier than that body's crush mass (its tolerance trial) crushes it:
        /// it takes the weight beyond its crush mass, over a tenth of a metre, as a blunt blow, and may die of it. Checked when it
        /// enters a new cell; a body that can move gets out of the way.
        /// </summary>
        void Trample(Creature c)
        {
            if (_sim.settings.trampling && _sim.squareLayers.Count > 0) _sim.TrampleSquares(_sim.world.CellOf(c.pos), c.form.body.mass * c.growth, Length(c));   // (the lower rungs' life: designer 2026-12-11)
            if (!_sim.settings.trampling || !_gridLive) return;
            float weight = c.form.body.mass * c.growth;
            float r = 0.5f * Length(c);
            CreaturesNear(c.pos, r, _trampleNear);
            foreach (int i in _trampleNear)
            {
                if (i < 0 || i >= creatures.Count) continue;
                var o = creatures[i];
                if (o == c || o.dead || CanMove(o) || o.form.ability == null) continue;
                float crush = o.form.ability.crushMass * Mathf.Max(0.05f, o.growth);
                if (crush <= 0f || weight <= crush) continue;
                if ((o.pos - c.pos).sqrMagnitude > (r + 0.5f * Length(o)) * (r + 0.5f * Length(o))) continue;
                Hurt(o, (weight - crush) * 9.81f * 0.1f, DamageType.Bludgeoning);
                trampled++;
            }
        }

        /// <summary>In deep water, anything not flying is carried along by the current (step 168).</summary>
        void Drift(Creature c, float days)
        {
            var w = _sim.world;
            int cell = w.CellOf(c.pos);
            if (cell < 0 || !w.openWater[cell] || w.wadeable[cell] || c.moveMode == MoveMode.Flying || InCave(c)) return;
            Vector2 u = w.Current(cell);
            if (u.sqrMagnitude < 1e-6f) return;
            float e = w.extent * 0.5f - c.form.Length;
            Vector2 next = c.pos + u * days;
            c.Travel(next - c.pos);
            c.pos = w.wraps ? w.Wrap(next) : new Vector2(Mathf.Clamp(next.x, -e, e), Mathf.Clamp(next.y, -e, e));
            drifted += (u * days).magnitude;
        }

        /// <summary>The patch a body moving in this mode is on (step 165): climbers are on a cliff face, swimmers on the water.</summary>
        public static Evolution.Sim.PatchKind SurfaceFor(MoveMode mode, Evolution.Sim.SimWorld w, int cell, Evolution.Sim.PatchKind last)
        {
            switch (mode)
            {
                case MoveMode.Flying: return last;
                case MoveMode.Climbing: return Evolution.Sim.PatchKind.Cliff;
                case MoveMode.Swimming: case MoveMode.Drifting: return Evolution.Sim.PatchKind.WaterSurface;
            }
            if (cell < 0) return last;
            return Evolution.Sim.SurfacePatch.FacingOf(w.GroundNormal(cell)) == Evolution.Sim.PatchFacing.Floor ? Evolution.Sim.PatchKind.Ground : Evolution.Sim.PatchKind.Cliff;
        }

        /// <summary>Uphill steeper than this needs climbing (or a jump); downhill steeper than this is a drop.</summary>
        public const float WalkSlope = 30f, DropSlope = 45f;

        /// <summary>
        /// The mode it moves in from <paramref name="from"/> to <paramref name="to"/>, with its speed (<paramref name="sf"/>) and
        /// energy per metre (<paramref name="cf"/>) as multiples of its walk. False if it has no way through.
        /// Without an ability card (not run yet, or turned off) it can only walk and wade, as before.
        /// </summary>
        public bool PickMode(Creature c, Vector2 from, Vector2 to, bool fast, out MoveMode mode, out float sf, out float cf)
        {
            var w = _sim.world;
            var card = c.form.CardFor(c.Wounded);   // (229c)
            mode = MoveMode.Ground; sf = 1f; cf = 1f;
            int here = w.CellOf(from), next = w.CellOf(to);
            bool deep = next >= 0 && w.openWater[next] && !w.wadeable[next];
            bool shallow = next >= 0 && w.openWater[next] && w.wadeable[next];
            float rise = here >= 0 && next >= 0 && here != next ? w.height[next] - w.height[here] : 0f;
            float slope = Mathf.Atan2(Mathf.Abs(rise), w.cellSize) * Mathf.Rad2Deg;

            if (card == null)
            {
                if (deep) return false;
                if (shallow) sf = 0.35f;
                return true;
            }

            float walk = fast ? card.run : (card.walk > 0f ? card.walk : card.run);
            float walkCost = fast ? card.runCostPerMetre : (card.walkCostPerMetre > 0f ? card.walkCostPerMetre : card.runCostPerMetre);
            if (walk <= 1e-4f) walk = 1e-4f;
            if (walkCost <= 1e-6f) walkCost = 1f;
            bool any = false;
            MoveMode bm = MoveMode.Ground; float bs = 0f, bc = float.MaxValue;
            void Offer(MoveMode m, float speed, float cost)
            {
                if (speed <= 0f) return;
                bool better = !any || (fast ? speed > bs || speed == bs && cost < bc : cost < bc || cost == bc && speed > bs);
                if (better) { bm = m; bs = speed; bc = cost; any = true; }
            }
            float swim = Mathf.Max(card.swimSurface, card.swimSubmerged);
            float flyCost = card.flyCostPerMetre > 0f ? card.flyCostPerMetre / walkCost : 3f;
            if (card.canTakeOff && card.flySpeed > 0f) Offer(MoveMode.Flying, card.flySpeed / walk, flyCost);
            if (deep || shallow) Offer(MoveMode.Swimming, swim / walk, card.swimCostPerMetre > 0f ? card.swimCostPerMetre / walkCost : 1f);
            if (deep)
            {
                // A floating body with no way to swim can only drift (and only if it is in the water already).
                if (!any && card.buoyancy == "floats" && here >= 0 && w.openWater[here] && !w.wadeable[here]) Offer(MoveMode.Drifting, 0.2f, 1f);
            }
            else if (shallow) Offer(MoveMode.Ground, 0.35f, 1f);
            else
            {
                if (rise > 0f && slope > WalkSlope)
                {
                    float climb = ClimbAt(card, slope);
                    if (climb > 0f) Offer(MoveMode.Climbing, climb / walk, card.climbCostPerMetre > 0f ? card.climbCostPerMetre / walkCost : 2f);
                    if (rise <= card.jumpHeight) Offer(MoveMode.Jumping, 1f, 2f);
                }
                else if (rise < 0f && slope > DropSlope)
                {
                    if (card.steepestHold >= slope) Offer(MoveMode.Climbing, Mathf.Max(ClimbAt(card, slope), 0.2f * walk) / walk, 1f);
                    else Offer(MoveMode.Falling, 1f, 0.2f);
                }
                else Offer(MoveMode.Ground, 1f, 1f);
            }
            if (!any) return false;
            mode = bm; sf = bs; cf = bc;
            return true;
        }

        /// <summary>Climbing speed on a slope, from the climb trial's angles (30°, 60°, 90°).</summary>
        static float ClimbAt(Body.Trials.AbilityCard card, float slope)
        {
            var a = card.climbAngles;
            if (slope <= a[0]) return card.climb[0];
            for (int i = 1; i < 3; i++)
                if (slope <= a[i]) return Mathf.Lerp(card.climb[i - 1], card.climb[i], (slope - a[i - 1]) / (a[i] - a[i - 1]));
            return card.climb[2];
        }

        /// <summary>A drop it couldn't climb down: falling further than the fall trial's safe height hurts, the more the further.</summary>
        void Fall(Creature c, Vector2 from, Vector2 to)
        {
            var w = _sim.world;
            int a = w.CellOf(from), b = w.CellOf(to);
            if (a < 0 || b < 0) return;
            float drop = w.height[a] - w.height[b];
            var card = c.form.CardFor(c.Wounded);   // (229c)
            float safe = card == null || card.safeFall <= 0f ? float.PositiveInfinity : card.safeFall;
            falls++;
            if (drop <= safe) return;
            c.health -= 0.25f * (drop / safe - 1f);
            if (c.health <= 0f && !c.dead) { c.health = 0f; c.dead = true; c.deathCause = "Fall"; }
        }

        public int falls;
        /// <summary>Metres creatures have been carried by currents (step 168).</summary>
        public float drifted;
    }
}
