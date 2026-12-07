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
        static readonly CreatureBrain Instinct = CreatureBrain.Founder(new System.Random(CreatureGenome.FounderBrainSeed));

        /// <summary>Trees the brain looks at per decision: the most promising few (attention is limited).</summary>
        public const int TreesConsidered = 6;
        /// <summary>Score bonus for carrying on with the same activity and target (so it doesn't dither).</summary>
        public const float Stickiness = 0.3f;
        /// <summary>Trees this badly hurt are left alone (as seedlings are), so a grazed-down tree can grow back.</summary>
        public const float BrowseRefuge = 0.3f;

        CreatureBrain BrainOf(Creature c) => _sim.settings.creatureBrains && c.form.brain != null ? c.form.brain : Instinct;

        readonly float[] _think = new float[CreatureBrain.Outputs];
        readonly List<Target> _places = new List<Target>();
        readonly List<int> _shelterTrees = new List<int>();
        readonly List<(SimTree t, float rank, float food, bool leaves)> _treePick = new List<(SimTree, float, float, bool)>();

        // ---------------- One creature's day ----------------

        void Tick(Creature c, float days)
        {
            var s = _sim.settings;
            var body = c.form.body;
            if (c.insideOf != null)
            {
                // Swallowed, and resisting digestion: it rides along in the gut until it comes out (or the eater dies).
                if (c.insideOf.dead) { c.caveY = c.insideOf.caveY; Release(c, c.insideOf.pos); }
                else { c.pos = c.insideOf.pos; return; }
            }
            c.age += days;
            // A young creature's smaller body costs less to keep (upkeep scales with its mass); resting costs least.
            float upkeep = body.energyUpkeep * (Resting(c) ? s.restUpkeep : 1f);
            c.energy -= (upkeep + c.form.BrainEnergyPerDay(s)) * days * c.growth;
            if (c.growth < 1f) Grow(c);
            PassGut(c, days);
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
            if (c.state == CreatureState.Idle || alarmed || (c.decisionTimer <= 0f && (!eating || parched || ReadyToBreed(c, diet))))
                Decide(c);

            if (c.wounds != null) HealWounds(c, Resting(c) ? days * s.restHealMultiplier : days);
            float vigor = 0.4f + 0.6f * c.health;
            float speed = c.form.SpeedPerDay(s.crawlSecondsPerDay) * c.fx.speed * SpeedScale(c) * vigor;
            float bite = vigor * c.fx.bite * BiteScale(c);
            Act(c, days, speed, bite);
            if (c.dead) return;   // (a fall, thorns or poison)
            Drift(c, days);

            // Malnutrition, starvation, healing, old age.
            long tMeta = SimProfiler.Start();
            c.suffocation = 0f;
            float malnutrition = s.creatureNutrition ? UseNutrients(c, days) : 0f;
            float suffocation = c.suffocation;
            float cold = 0f, heat = 0f;
            if (s.temperatureEffects) Thermoregulate(c, days, out cold, out heat);
            SimProfiler.Stop(SimProfiler.Section.Metabolism, tMeta);
            float starvation = 0f;
            if (c.energy < 0f)
            {
                starvation = -c.energy / Mathf.Max(1f, body.cost * 0.2f * c.growth) / (1f + body.fatReserve);   // fat tides it over
                c.energy = 0f;
            }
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
            if (c.age >= body.lifespanDays) { c.dead = true; c.deathCause = "OldAge"; }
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
        public float FoodValueOf(Creature eater, CreatureForm body, float kg) => BodyFood(eater, body, kg, body.skin.hardness);

        static bool Resting(Creature c) => c.activity == CreatureActivity.Rest && c.state == CreatureState.Acting;
        /// <summary>Drinking: eating water, at the water.</summary>
        static bool DrinkingNow(Creature c) => c.activity == CreatureActivity.Eat && c.aim.water && c.state == CreatureState.Acting;

        /// <summary>A target that is gone (eaten up, dead, rotted, or a tree grazed down into the refuge) ends the activity; the creature thinks again.</summary>
        void CheckAim(Creature c)
        {
            var a = c.aim;
            bool gone = a.tree != null && (a.tree.dead || a.tree.health <= 0f || (c.activity == CreatureActivity.Eat && a.tree.health < BrowseRefuge))
                     || a.body != null && (a.body.dead || a.body.insideOf != null)
                     || a.carcass != null && (a.carcass.gone || a.carcass.kg <= 1e-3f)
                     || a.film && _sim.CaveFilmAt(_sim.world.CellOf(a.place), a.y) < 0.01f;
            if (!gone) return;
            c.aim = default;
            c.state = CreatureState.Idle;
            c.decisionTimer = 0f;
        }

        public bool CanMove(Creature c) => c.form.SpeedPerDay(_sim.settings.crawlSecondsPerDay) > 1e-4f;
        static bool CanEat(Creature c) => c.form.body.biteRate > 0f;
        static bool CanStrike(Creature c) => c.form.attacks?.Best != null;

        // ---------------- Deciding (roadmap steps 160-161) ----------------

        void Decide(Creature c)
        {
            long t0 = SimProfiler.Start();
            DecideInner(c);
            SimProfiler.Stop(SimProfiler.Section.Decide, t0);
        }

        // The pair picked so far in the current decision.
        CreatureActivity _bestAct;
        Target _bestAim;
        float _bestScore;

        void DecideInner(Creature c)
        {
            var s = _sim.settings;
            var w = _sim.world;
            var brain = BrainOf(c);
            var x = c.brainInputs;
            float diet = s.creatureNutrition ? CreatureNutrition.DietFactor(c, s.dietComfortFill) : 1f;
            bool ready = ReadyToBreed(c, diet);
            FillSelf(c, x, ready);
            for (int o = 0; o < c.brainOutputs.Length; o++) c.brainOutputs[o] = float.NegativeInfinity;
            _bestScore = float.NegativeInfinity;
            _bestAct = CreatureActivity.Rest;
            _bestAim = Target.Place(c.pos);
            c.decisionTimer = s.brainDecisionDays;
            bool move = CanMove(c), eat = CanEat(c), strike = CanStrike(c);
            const int A = 1 << (int)CreatureActivity.Approach, V = 1 << (int)CreatureActivity.Avoid, E = 1 << (int)CreatureActivity.Eat,
                      K = 1 << (int)CreatureActivity.Attack, P = 1 << (int)CreatureActivity.Reproduce, R = 1 << (int)CreatureActivity.Rest,
                      H = 1 << (int)CreatureActivity.WarmUp, C = 1 << (int)CreatureActivity.CoolDown;
            int moving = move ? A | V : 0;

            // Places: here, and a ring of spots a few body lengths out (the first one roughly ahead, give or take 60°).
            // Step 172: in a cave the places are spots on the cave floors it can walk to, and the way out; on the open ground,
            // a cave mouth it notices is a place too (a dark, sheltered spot with the cave's steady air).
            bool inCave = InCave(c);
            _places.Clear();
            _places.Add(inCave ? Target.PlaceBelow(c.pos, c.caveY) : Target.Place(c.pos));
            float ahead = c.heading + Rand(-60f, 60f);
            float ring = Mathf.Max(3f, c.form.body.plan.length * 2f);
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
                var t = _places[i];
                DescribePlace(c, t, x);
                int mask = (i == 0 ? R | (ready ? P : 0) : moving) | (i == warmest ? H : 0) | (i == coolest ? C : 0);
                if (i > 0 && !move) mask &= ~(H | C);
                if (i == mouthIdx) mask &= H | C;   // step 172: it goes into a cave to warm up or cool down (its steady air)
                Consider(c, brain, t, mask);
            }

            // Water: the nearest open water it can sense, or else the wettest ground around. From inside a cave it remembers the
            // water and trees outside: going to them takes it out through a mouth first (step 172).
            {
                var t = Target.Water(WaterSpot(c));
                DescribePlace(c, t, x);
                bool there = !inCave && (NearWater(c.pos) || Wetness(c.pos) >= 0.75f);
                Consider(c, brain, t, (eat && (move || there) ? E : 0) | (move && !there ? A : 0));
            }

            // Trees it can see (or, in a cave, remembers outside): the most promising few.
            {
                var body = c.form.body;
                float range = SenseRange(body) * c.fx.sight, r2 = range * range;
                _treePick.Clear();
                long tf = SimProfiler.Start();
                _sim.TreesNear(c.pos, range, _nearTrees, true);   // sorted, so ties go the same way every run
                foreach (int ti in _nearTrees)
                {
                    var t = _sim.trees[ti];
                    // Seedlings hide in the undergrowth: they are never sensed (the forest's refuge, so it can regrow).
                    if (t.dead || t.health < BrowseRefuge || t == c.lastMeal || t.stage == LifeStage.Baby) continue;
                    float d2 = (t.pos - c.pos).sqrMagnitude;
                    if (d2 > r2) continue;
                    float food = TreeFood(c, t, out bool leaves);
                    float rank = food / (Mathf.Sqrt(d2) + 3f);
                    if (_treePick.Count < TreesConsidered) _treePick.Add((t, rank, food, leaves));
                    else
                    {
                        int worst = 0;
                        for (int j = 1; j < _treePick.Count; j++) if (_treePick[j].rank < _treePick[worst].rank) worst = j;
                        if (rank > _treePick[worst].rank) _treePick[worst] = (t, rank, food, leaves);
                    }
                }
                SimProfiler.Stop(SimProfiler.Section.FindFood, tf);
                foreach (var (t, _, food, _) in _treePick)
                {
                    var aim = Target.Of(t);
                    DescribeTree(c, t, food, x);
                    bool inReach = (t.pos - c.pos).magnitude <= Contact(c, aim) + 0.02f;
                    Consider(c, brain, aim, moving | ((move || inReach) ? (eat ? E : 0) | (strike ? K : 0) : 0));
                }
            }

            // Creatures it notices (roadmap step 76: sight, hearing, smell, touch).
            c.threat = null; c.threatLevel = 0f; c.threatSensed = Detection.How.None;
            if (s.creatureBehaviour)
            {
                var senses = SensesOf(c.form);
                float reach = Mathf.Max(senses.sightRange * 2f, senses.hearingRange * 2f, senses.smellRange, senses.touchRange + 3f);
                float reach2 = reach * reach;
                long tp = SimProfiler.Start();
                SensedNear(c, reach, _nearCreatures);
                foreach (int oi in _nearCreatures)
                {
                    var o = creatures[oi];
                    if (o == c || o.dead || o.insideOf != null || (o.pos - c.pos).sqrMagnitude > reach2) continue;
                    if (!SameSpace(InCave(c), c.caveY, InCave(o), o.caveY)) continue;   // step 172: rock between them
                    var how = Detection.Notices(senses, c.pos, c.heading, o.form.body, o.pos, Noise(o), Hidden(o));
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

            // Carcasses it can smell.
            {
                float r = SmellReach(c), r2 = r * r;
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

            // The film on the cave floor around it (smell and touch: it needs no light to find).
            if (inCave && _sim.caveFilm != null) ConsiderFilm(c, brain, x, moving, move, eat ? E : 0);

            Choose(c, _bestAct, _bestAim, _bestScore);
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
            x[CreatureBrain.Age] = Mathf.Clamp01(c.age / Mathf.Max(1f, f.body.lifespanDays));
            x[CreatureBrain.Ready] = ready ? 1f : 0f;
            x[CreatureBrain.Bias] = 1f;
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
            float speed = Mathf.Max(0.05f, c.form.SpeedPerDay(_sim.settings.crawlSecondsPerDay) * SpeedScale(c));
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
            x[CreatureBrain.Light] = cell >= 0 ? Mathf.Clamp01(_sim.world.LightNow(cell, _sim.Day) * 0.5f) : 0f;
            x[CreatureBrain.Shelter] = Shelter(p);
            if (t.underground)
            {
                // Step 172: a cave floor: as dark as the cave is there, fully sheltered, its steady air and thinner oxygen.
                var q = new Vector3(p.x, t.y + 0.3f, p.y);
                x[CreatureBrain.Light] = Mathf.Clamp01(_sim.world.CaveLight(q) * 0.5f);
                x[CreatureBrain.Shelter] = 1f;
                x[CreatureBrain.Warmer] = Mathf.Clamp((AirAt(t) - AirHere(c)) / 10f, -1f, 1f);
                x[CreatureBrain.TargetOxygen] = Mathf.Clamp01(c.form.breatheAir * _sim.world.AirOxygen(q));
                // The smell of the film on the floor there: a place worth walking to for a grazer.
                if (_sim.caveFilm != null && cell >= 0 && CanEat(c)) x[CreatureBrain.Food] = FilmFood(c, FilmAround(cell, t.y));
            }
            if (t.water) x[CreatureBrain.Food] = WaterFood(c);
        }

        public void DescribeTree(Creature c, SimTree t, float food, float[] x)
        {
            ClearTarget(x);
            x[CreatureBrain.Distance] = Far(c, (t.pos - c.pos).magnitude);
            x[CreatureBrain.Size] = RelSize(t.body.mass, c.form.body.mass * c.growth);
            x[CreatureBrain.Food] = food;
            x[CreatureBrain.Alive] = 1f;
            x[CreatureBrain.Anchored] = 1f;
            Surroundings(c, t.pos, x);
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
            x[CreatureBrain.Food] = BodyFood(c, o.form, o.form.body.mass * o.growth, o.form.skin.hardness);
            // Danger: its chance of beating me (own kind doesn't count, unless it is coming for me).
            bool comingForMe = o.aim.body == c && (o.activity == CreatureActivity.Attack || o.activity == CreatureActivity.Eat);
            float theirOdds = Odds(o, c);
            x[CreatureBrain.Danger] = kin && !comingForMe ? 0f : Mathf.Clamp01((theirOdds - 0.35f) * 2f);
            var best = o.form.attacks?.Best;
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
            x[CreatureBrain.Food] = BodyFood(c, m.form, m.kg, m.form.skin.hardness * 0.5f);
            x[CreatureBrain.Remembered] = Remembered(c, m.form);
            Surroundings(c, m.pos, x);
        }

        /// <summary>0..1: how much of the spot lies under tree crowns (shade, cover).</summary>
        float Shelter(Vector2 p)
        {
            _sim.TreesNear(p, 8f, _shelterTrees, false);
            float best = 0f;
            foreach (int ti in _shelterTrees)
            {
                var t = _sim.trees[ti];
                if (t.dead || t.body.crownRadius <= 0f) continue;
                float d = (t.CrownCenter - p).magnitude / t.body.crownRadius;
                if (d < 1f) best = Mathf.Max(best, 1f - d * d);
            }
            return best;
        }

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
            // Less than about four meals there counts for less: a small tree has little to give, and every bite hurts it more
            // (as the old food search, which counted a tree's mass up to 50 kg). Need still makes a few leaves worth it.
            return v / (v + 2f) * Mathf.Clamp01(availableKg / (4f * meal)) * Mathf.Clamp01(defended);
        }

        /// <summary>Food value of a tree: its leaves (if the mouth reaches them) or its bark, whichever is worth more.</summary>
        public float TreeFood(Creature c, SimTree t, out bool leaves)
        {
            var body = c.form.body;
            var st = t.variant.stats;
            var dna = t.variant.dna;
            float poisonRes = Mathf.Clamp01(c.form.gut.chemicalResistance.poison);
            float leafE = dna == null ? 2f : dna.leaves.buildCostPerKg;
            float barkE = (dna == null ? 2f : dna.bark.buildCostPerKg) * BarkDigestibility;
            float barkHard = st.barkHard * Mathf.Max(0.2f, t.vigor);
            float thorns = dna?.genome.thorns ?? 0f, toxin = dna?.genome.leafToxin ?? 0f;
            float mouth = Mathf.Clamp(3f / Mathf.Max(0.1f, body.mouthHardness), 0.3f, 2f);
            float vb = FoodValue(c, dna != null ? CreatureNutrition.Food(dna.bark) : null, barkE, body.BiteRateAgainst(barkHard, FoodKind.Bark),
                                 t.body.bark.mass, 1f - 0.3f * thorns * mouth) * t.health;
            leaves = false;
            if (t.body.lowestLeaf > body.reach) return vb;
            float vl = FoodValue(c, dna != null ? CreatureNutrition.Food(dna.leaves) : null, leafE, body.BiteRateAgainst(st.leafHard, FoodKind.Leaves),
                                 t.body.leaves.mass, 1f - 0.6f * toxin * (1f - poisonRes)) * t.health;
            leaves = vl >= vb;
            return Mathf.Max(vl, vb);
        }

        /// <summary>Food value of a creature's body, alive or dead.</summary>
        float BodyFood(Creature c, CreatureForm f, float kg, float hardness)
        {
            float res = Mathf.Clamp01(c.form.gut.chemicalResistance.poison);
            return FoodValue(c, CreatureNutrition.MeatFood(f), CreatureNutrition.MeatEnergyPerKg(f), c.form.body.BiteRateAgainst(hardness, FoodKind.Meat),
                             kg, 1f - 0.6f * f.plan.toxin * (1f - res));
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
            return c.pos + Dir(WetterHeading(c)) * Mathf.Max(3f, c.form.body.plan.length * 2f);
        }

        // ---------------- Doing it ----------------

        /// <summary>How close it must be to act on a target: touching it (bodies), or standing on it (places).</summary>
        float Contact(Creature c, Target t)
        {
            if (t.tree != null) return t.tree.body.stemRadius + Length(c) * 0.5f + 0.05f;
            if (t.body != null) return 0.5f * (Length(c) + Length(t.body)) + 0.2f;
            if (t.carcass != null) return 0.1f + Length(c) * 0.5f + 0.05f;
            return 0.3f;
        }

        void Act(Creature c, float days, float speed, float bite)
        {
            var s = _sim.settings;
            if (c.state != CreatureState.Moving) c.moveMode = CanMove(c) ? MoveMode.Ground : MoveMode.Anchored;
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
                        if (!GoTo(c, days, speed, false)) break;
                        if (!StartEating(c)) break;
                    }
                    EatAim(c, days, bite);
                    break;

                case CreatureActivity.Attack:
                    if (c.aim.None) { c.state = CreatureState.Idle; break; }
                    if (GoTo(c, days, speed, true)) Strike(c);
                    break;

                case CreatureActivity.Rest:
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
            if (to.sqrMagnitude > 1e-6f) c.heading = Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg;
            if (dist <= 0.02f) return true;
            if (!CanMove(c)) { c.state = CreatureState.Idle; return false; }   // out of reach of a body that can't move
            c.state = CreatureState.Moving;
            Move(c, to / to.magnitude, speed, days, dist, fast);
            return false;
        }

        /// <summary>Arrived at food: a tree may be contested; a small living body is swallowed whole. False if it gave way.</summary>
        bool StartEating(Creature c)
        {
            if (c.aim.tree != null && !ContestTree(c, c.aim.tree)) return false;
            // Water: only at the edge of open water or on wet ground. A dry spot on the way there just means "think again"
            // (the next water spot it picks is further along towards wetter ground).
            if (c.aim.water && !NearWater(c.pos) && Wetness(c.pos) < 0.75f) { c.state = CreatureState.Idle; c.decisionTimer = 0f; return false; }
            if (c.aim.body != null && TrySwallow(c, c.aim.body)) return false;
            c.state = CreatureState.Acting;
            c.eatTimer = 0f;
            return true;
        }

        void EatAim(Creature c, float days, float bite)
        {
            var a = c.aim;
            if (a.tree != null) EatTree(c, days, bite);
            else if (a.carcass != null) EatCarcass(c, days, bite);
            else if (a.film) EatFilm(c, days, bite);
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

        /// <summary>Bites a tree: leaves if the mouth reaches them and they are worth more to it right now, otherwise bark.</summary>
        void EatTree(Creature c, float days, float vigor)
        {
            var body = c.form.body;
            var t = c.aim.tree;
            var st = t.variant.stats;
            var dna = t.variant.dna;
            // Bark is mostly indigestible fibre; leaves are soft and nutritious.
            float leafEnergy = dna == null ? 2f : dna.leaves.buildCostPerKg;
            float barkEnergy = dna == null ? 2f * BarkDigestibility : dna.bark.buildCostPerKg * BarkDigestibility;
            float leafHard = st.leafHard, barkHard = st.barkHard * Mathf.Max(0.2f, t.vigor);
            bool leaves = t.body.lowestLeaf <= body.reach;
            if (leaves && _sim.settings.creatureNutrition && dna != null)
            {
                float vl = CreatureNutrition.Value(c, CreatureNutrition.Food(dna.leaves), leafEnergy) * body.BiteRateAgainst(leafHard, FoodKind.Leaves);
                float vb = CreatureNutrition.Value(c, CreatureNutrition.Food(dna.bark), barkEnergy) * body.BiteRateAgainst(barkHard, FoodKind.Bark);
                leaves = vl >= vb;
            }
            c.eatingLeaves = leaves;
            float hardness = leaves ? leafHard : barkHard;
            float kg = body.BiteRateAgainst(hardness, leaves ? FoodKind.Leaves : FoodKind.Bark) * vigor * days;
            float layerMass = Mathf.Max(1f, leaves ? t.body.leaves.mass : t.body.bark.mass);
            kg = Mathf.Min(kg, layerMass * 0.5f);
            float energyPerKg = leaves ? leafEnergy : barkEnergy;
            var food = dna != null ? CreatureNutrition.Food(leaves ? dna.leaves : dna.bark) : null;
            c.energy += CreatureNutrition.Digest(c, food, energyPerKg, 1f, kg);
            if (_sim.settings.creatureNutrition && food != null) Absorb(c, food, kg);
            Ate(c, leaves ? FoodKind.Leaves : FoodKind.Bark, kg);
            // The tree's defences: poisonous leaves sicken, thorny bark wounds the mouth.
            if (dna != null) { if (leaves) Poison(c, dna.genome.leafToxin, kg); else Thorns(c, dna.genome.thorns, kg); }
            c.eatenKg += kg;
            c.lastBiteKgPerDay = days > 0f ? kg / days : 0f;
            treeKgEaten += kg;
            _sim.Graze(t, kg / layerMass * _sim.settings.creatureDamage);

            c.eatTimer += days;
            if (c.eatTimer >= _sim.settings.creatureForageDays) FinishMeal(c, t);
        }

        void FinishMeal(Creature c, object meal)
        {
            c.lastMeal = meal;
            c.aim = default;
            c.state = CreatureState.Idle;
            c.decisionTimer = 0f;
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
            FoodValue(c, _sim.CaveFilmFood(), EvolutionSim.CaveFilmEnergyPerKg, c.form.body.BiteRateAgainst(FilmHardness, FoodKind.Leaves), kg, 1f);

        const float FilmHardness = 0.2f;

        /// <summary>The richest patch of film it can smell or feel on its own cave floor, offered to the brain as something to eat.</summary>
        void ConsiderFilm(Creature c, CreatureBrain brain, float[] x, int moving, bool move, int eatMask)
        {
            if (eatMask == 0) return;
            var w = _sim.world;
            // Only film it can reach from here (the floors it can walk to); film further off is smelt from the places around it.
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
            float want = c.form.body.BiteRateAgainst(FilmHardness, FoodKind.Leaves) * vigor * days;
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
            float kg = Mathf.Min(m.kg, c.form.body.BiteRateAgainst(m.form.skin.hardness * 0.5f, FoodKind.Meat) * vigor * days);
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
            Poison(c, f.plan.toxin, kg);   // a poisonous body sickens whoever eats it
        }

        /// <summary>
        /// Bites a living creature: the bite takes flesh (food) and costs the victim health in proportion to the share of its body
        /// lost. The victim gets to react. If it dies, what's left is a carcass the biter goes on eating.
        /// </summary>
        void BiteBody(Creature c, float days, float vigor)
        {
            var o = c.aim.body;
            float mass = Mathf.Max(1e-3f, o.form.body.mass * o.growth);
            float kg = Mathf.Min(mass * 0.5f, c.form.body.BiteRateAgainst(o.form.skin.hardness, FoodKind.Meat) * vigor * days);
            if (kg <= 0f) { FinishMeal(c, null); return; }
            GainBody(c, o.form, kg);
            killedKgEaten += kg;
            c.lastBiteKgPerDay = days > 0f ? kg / days : 0f;
            o.health -= 2f * kg / mass;
            if (o.decisionTimer > -1f) o.decisionTimer = -1f;
            Remember(o, c.form, MemoryPerHurt);   // bitten: it remembers the biter's line (2026-12-07)
            if (o.health <= 0f && !o.dead)
            {
                o.health = 0f; o.dead = true; o.deathCause = "Killed (eaten)"; o.killedBy = c;
                WitnessKill(o, c);
                CreatureHistory.Add(c, LifeEvent.WonFight, _sim.Day, o);
            }
            c.eatTimer += days;
            if (c.eatTimer >= _sim.settings.creatureForageDays && !o.dead) FinishMeal(c, null);
        }

        /// <summary>
        /// A body small enough for the mouth (a tenth of the eater's mass or less) is swallowed whole. It dies and is digested,
        /// unless its tissues resist digestion (skin acid resistance above 0.5): then it may pass through alive and come out
        /// somewhere new, a few days later.
        /// </summary>
        bool TrySwallow(Creature c, Creature o)
        {
            float mass = o.form.body.mass * o.growth;
            if (mass > 0.1f * c.form.body.mass * c.growth) return false;
            swallowed++;
            CreatureHistory.Add(c, LifeEvent.Swallowed, _sim.Day, o);
            float resist = Mathf.Clamp01((o.form.skin.chemicalResistance.acid - 0.5f) * 2f);
            if (_rng.NextDouble() < resist)
            {
                o.insideOf = c;
                o.state = CreatureState.Idle;
                o.aim = default;
                c.gut.Add(new Swallowed { body = o, timer = _sim.settings.gutPassageDays * Rand(0.5f, 1.5f) });
            }
            else
            {
                GainBody(c, o.form, mass);
                killedKgEaten += mass;
                o.dead = true; o.deathCause = "Killed (swallowed)"; o.killedBy = c; o.eatenWhole = true;
                WitnessKill(o, c);
            }
            c.state = CreatureState.Idle;
            c.aim = default;
            c.decisionTimer = 0f;
            return true;
        }

        /// <summary>Swallowed bodies that resisted digestion come out when their time in the gut is up.</summary>
        void PassGut(Creature c, float days)
        {
            for (int i = c.gut.Count - 1; i >= 0; i--)
            {
                var g = c.gut[i];
                g.timer -= days;
                if (g.timer > 0f && !g.body.dead) { c.gut[i] = g; continue; }
                c.gut.RemoveAt(i);
                if (!g.body.dead) g.body.caveY = c.caveY;
                if (!g.body.dead) Release(g.body, c.pos + new Vector2(Rand(-0.5f, 0.5f), Rand(-0.5f, 0.5f)));
            }
        }

        void Release(Creature o, Vector2 at)
        {
            if (o.insideOf != null) o.insideOf.gut.RemoveAll(g => g.body == o);
            o.insideOf = null;
            o.pos = _sim.world.InBounds(at) ? at : o.pos;
            o.state = CreatureState.Idle;
            o.decisionTimer = 0f;
            passedThrough++;
            CreatureHistory.Add(o, LifeEvent.PassedThrough, _sim.Day);
        }

        /// <summary>Uses its best attack on the target it reached: a fight to the end with a creature, damage to a tree.</summary>
        void Strike(Creature c)
        {
            var s = _sim.settings;
            if (c.aim.body != null)
            {
                if (s.creatureAttacks) Fight(c, c.aim.body);
            }
            else if (c.aim.tree != null)
            {
                // A tree can't fight back: the strike tears off a share of it, by the attack's damage per second against its mass.
                var best = c.form.attacks?.Best;
                treeStrikes++;
                if (best != null) _sim.Graze(c.aim.tree, Mathf.Clamp(best.Dps * 60f * Strength(c) / Mathf.Max(1f, c.aim.tree.body.mass * 100f), 0f, 0.2f) * s.creatureDamage);
            }
            huntsEnded++;
            c.aim = default;
            c.state = CreatureState.Idle;
            c.decisionTimer = 0f;
        }

        /// <summary>How loud a creature is to others: moving 1, eating, fighting or idle 0.6, resting 0.3.</summary>
        static float Noise(Creature o) => o.state switch
        {
            CreatureState.Moving => 1f,
            CreatureState.Acting => o.activity == CreatureActivity.Rest ? 0.3f : 0.6f,
            _ => 0.6f,
        };

        /// <summary>
        /// Competition over food (roadmap step 86): arriving to eat a tree where unrelated creatures are eating, it sizes them up.
        /// Much stronger: it chases them off (no fight, they run). Much weaker: it gives way and looks for another. Otherwise they share.
        /// Returns false if it gave way.
        /// </summary>
        bool ContestTree(Creature c, SimTree t)
        {
            var s = _sim.settings;
            if (!s.creatureBehaviour) return true;
            CreaturesNear(t.pos, t.body.stemRadius + _maxLength + 2f, _nearContest);
            foreach (int oi in _nearContest)
            {
                var o = creatures[oi];
                if (o == c || o.dead || o.aim.tree != t || o.state != CreatureState.Acting || o.activity != CreatureActivity.Eat || Related(o.form, c.form)) continue;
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
            float e = w.extent * 0.5f - body.plan.length;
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
            c.energy -= step * c.form.MoveCostPerMetre(_sim.settings) * cf * c.growth;
            // The recorded walk advances one cycle per cycleDistance metres, so the feet don't skate (shorter strides when small).
            float perCycle = (c.form.gait != null && c.form.gait.Moves ? c.form.gait.cycleDistance : body.stride * body.gripEfficiency) * LengthScale(c);
            c.gaitPhase += step / Mathf.Max(1e-3f, perCycle);
            c.pos = next;
            c.surface = SurfaceFor(mode, w, w.CellOf(next), c.surface);
        }

        /// <summary>In deep water, anything not flying is carried along by the current (step 168).</summary>
        void Drift(Creature c, float days)
        {
            var w = _sim.world;
            int cell = w.CellOf(c.pos);
            if (cell < 0 || !w.openWater[cell] || w.wadeable[cell] || c.moveMode == MoveMode.Flying || InCave(c)) return;
            Vector2 u = w.Current(cell);
            if (u.sqrMagnitude < 1e-6f) return;
            float e = w.extent * 0.5f - c.form.body.plan.length;
            Vector2 next = c.pos + u * days;
            c.pos = new Vector2(Mathf.Clamp(next.x, -e, e), Mathf.Clamp(next.y, -e, e));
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
            var card = c.form.ability;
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
            var card = c.form.ability;
            float safe = card == null || card.safeFall <= 0f ? float.PositiveInfinity : card.safeFall;
            falls++;
            if (drop <= safe) return;
            c.health -= 0.25f * (drop / safe - 1f);
            if (c.health <= 0f && !c.dead) { c.health = 0f; c.dead = true; c.deathCause = "Fall"; }
        }

        public int falls, treeStrikes;
        /// <summary>Metres creatures have been carried by currents (step 168).</summary>
        public float drifted;
    }
}
