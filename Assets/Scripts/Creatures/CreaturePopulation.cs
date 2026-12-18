using System;
using System.Collections.Generic;
using System.Globalization;
using Evolution.Organism;
using Evolution.Creatures.Trials;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>Where a creature is in its current activity: nothing to do, on the way (or moving away), or doing it at the target.</summary>
    public enum CreatureState { Idle, Moving, Acting }

    /// <summary>
    /// How the body is moving (roadmap step 163). Picked for each stretch of an Approach or Avoid from what the ability card
    /// says the body can do on that terrain.
    /// </summary>
    public enum MoveMode { Ground, Climbing, Jumping, Falling, Swimming, Flying, Drifting = 8 }   // 6 was burrowing (removed, step 173), 7 anchored (removed, step 184); the numbers stay so old saves load

    /// <summary>
    /// What an activity is aimed at: a body, a carcass, water, or a place. The brain never sees which of these it is, only the
    /// same numbers for every target; the reference is only for the body to act on.
    /// </summary>
    public struct Target
    {
        public Creature body;
        public Carcass carcass;
        public bool water;
        public bool hasPlace;
        public Vector2 place;
        /// <summary>Step 172: a place on a cave floor at height <see cref="y"/> (not on the top surface).</summary>
        public bool underground;
        public float y;
        /// <summary>The film of microbes on the cave floor at <see cref="place"/> (food that needs no light).</summary>
        public bool film;
        /// <summary>Designer 2026-12-11: the lower rungs' life standing on the ground here (square states, not bodies).</summary>
        public bool square;

        public bool None => body == null && carcass == null && !water && !hasPlace;
        public object Ref => (object)body ?? carcass;
        public Vector2 Pos => body != null ? body.pos : carcass != null ? carcass.pos : place;
        public bool Same(Target o) => Ref != null ? Ref == o.Ref : o.Ref == null && water == o.water && film == o.film && square == o.square && hasPlace == o.hasPlace && underground == o.underground && (place - o.place).sqrMagnitude < 0.25f;
        public static Target Place(Vector2 p) => new Target { hasPlace = true, place = p };
        public static Target PlaceBelow(Vector2 p, float floorY) => new Target { hasPlace = true, place = p, underground = true, y = floorY };
        public static Target Water(Vector2 p) => new Target { water = true, hasPlace = true, place = p };
        public static Target Film(Vector2 p, float floorY) => new Target { film = true, hasPlace = true, place = p, underground = true, y = floorY };
        public static Target Square(Vector2 p) => new Target { square = true, hasPlace = true, place = p };
        public static Target Of(Creature c) => new Target { body = c };
        public static Target Of(Carcass c) => new Target { carcass = c };
    }

    /// <summary>An eaten offspring whose tissues resist digestion: it passes through the gut and comes out alive somewhere else.</summary>

    public class Creature
    {
        public int id;
        public CreatureForm form;
        public Vector2 pos;
        public float heading;            // degrees, 0 = +Z
        public CreatureState state;
        /// <summary>What it is doing, and to what (roadmap step 161).</summary>
        public CreatureActivity activity = CreatureActivity.Approach;
        public Target aim;
        /// <summary>How it is moving right now (step 163), and the score of the pair it picked.</summary>
        public MoveMode moveMode;
        /// <summary>The kind of surface patch it is on (step 165): ground, a cliff face, the water surface... Flying keeps the last one.</summary>
        public Evolution.Sim.PatchKind surface;
        /// <summary>Step 172: the height of the cave floor it stands on (NaN: on the open ground, the top surface).</summary>
        public float caveY = float.NaN;
        /// <summary>Step 172: its way over the navigation graph (node ids), the goal node, and the day it was worked out.</summary>
        public List<int> path;
        public int pathGoal = -1;
        public float pathDay;
        public float aimScore;
        public bool eatingLeaves;
        /// <summary>The body it last finished eating (it looks for another one next).</summary>
        public object lastMeal;
        public float energy, health = 1f, age;
        public float gaitPhase, distance, eatTimer;
        public float eatenKg, lastBiteKgPerDay;
        public int children;
        public bool dead;
        public string deathCause;
        /// <summary>kg of each <see cref="CreatureNutrition.Tracked"/> nutrient stored in the body.</summary>
        public float[] stores;
        /// <summary>The nutrient whose store is empty (and hurting the creature), or -1.</summary>
        public int shortage = -1;
        /// <summary>Health lost this step for lack of oxygen (step 171).</summary>
        public float suffocation;
        /// <summary>Phase 19: energy a day its light-catching tissue made today, and the share of full light that reached it (shade).</summary>
        public float lightGained, lightShare;
        /// <summary>2026-12-10: the day its sunlight was last worked out, and that day's light on its sun-facing tissue (m² of square-on sun, a day) in the open and under the shadows of the bodies round it.</summary>
        [System.NonSerialized] public float sunDay = -1f, sunOpen, sunGot;
        /// <summary>Phase 31: where it has been since the start of the year, on a trail that does not wrap round a tile's edges (m).</summary>
        [System.NonSerialized] public Vector2 trail, rangeMin, rangeMax;
        /// <summary>Phase 31: a copy of a lower chunk's body (not simulated), the size its chunk has it at, and how fast it grows back (of full size a day).</summary>
        [System.NonSerialized] public bool copy;
        /// <summary>Designer 2026-12-15: a stand-in for a body of a bigger scale, drawn into this smaller one each pass to record what the small bodies do to it (and it to them). It takes turns but never ages, grows or breeds; it is not saved.</summary>
        [System.NonSerialized] public bool standIn;
        /// <summary>The form (of the bigger scale) it stands for, and what it gained by digesting and lost to bites since it was drawn.</summary>
        [System.NonSerialized] public CreatureForm standInOf;
        [System.NonSerialized] public float standInGain, standInBitten;
        /// <summary>A copy or a stand-in: not one of this piece's own bodies (left out of its counts).</summary>
        public bool Visitor => copy || standIn;
        /// <summary>Designer 2026-12-11: the patch of ground (a chunk-sized square round a bigger body) a copy was laid on.</summary>
        [System.NonSerialized] public long copyBlock;
        /// <summary>Designer 2026-12-14: the body it grows on (null: on the ground), and the surface (m²) of its own the bodies growing on it take up.</summary>
        [System.NonSerialized] public Creature host;
        /// <summary>Designer 2026-12-15: its age (days) when it last ate.</summary>
        [System.NonSerialized] public float ateAtAge;
        [System.NonSerialized] public float carried;
        /// <summary>Phase 32: a decision waiting to be started, and how many decisions it has made (its own random numbers).</summary>
        /// <summary>Step 229c: 50% or more of the way to dead: it goes by its wounded card.</summary>
        public bool Wounded => health <= 0.5f;
        [System.NonSerialized] public bool pending;
        [System.NonSerialized] public CreatureActivity pendAct;
        [System.NonSerialized] public Target pendAim;
        [System.NonSerialized] public float pendScore;
        [System.NonSerialized] public int decisions;
        [System.NonSerialized] public float tickDiet = 1f;
        [System.NonSerialized] public float copyGrowth, copyRegrow;
        public void Travel(Vector2 d) { trail += d; rangeMin = Vector2.Min(rangeMin, trail); rangeMax = Vector2.Max(rangeMax, trail); }
        public float shortageDays;      // how long the current shortage has lasted
        public float decisionTimer;
        /// <summary>Step 207b: days it has not been ticked for yet (a slow body ticks every few days).</summary>
        public float tickOwed;
        /// <summary>Step 207e: the last day something acted on it (bitten, struck, a new form born beside it): a sleeping crowd member wakes.</summary>
        public float touchedDay = -1e9f;
        /// <summary>Designer 2026-12-15: something happened to it (bitten, in a fight, its meal ended: food gone or done): it takes its turn now rather than at its usual pace.</summary>
        [System.NonSerialized] public bool woken;
        /// <summary>Step 213a: its upkeep factor from the bodies around it, and the day it was worked out (-1: not yet).</summary>
        public float crowding = 1f, crowdingDay = -1f;
        /// <summary>Step 207d: how it was when it last decided (energy, health, warmth, thirst inputs; ready to breed). -1: never.</summary>
        public float thoughtEnergy = -1f, thoughtHealth, thoughtWarmth, thoughtThirst;
        public bool thoughtReady;
        /// <summary>Body temperature, C (air plus its own body heat, plus any shivering).</summary>
        public float bodyTemperature = 20f;
        /// <summary>Designer 2026-12-17 (cold-blooded): the pace its life runs at, 0..1, from how far its core is below the core temperature (1: warm enough).</summary>
        [System.NonSerialized] public float pace = 1f;
        /// <summary>Eaten offspring on their way through its gut (only those that resist digestion).</summary>
        /// <summary>What it ate (kg) by <see cref="FoodKind"/>.</summary>
        public readonly float[] dietKg = new float[FoodKinds.Count];
        public readonly float[] brainInputs = new float[CreatureBrain.Inputs];
        /// <summary>The best score of each activity at its last decision (over every target), for the HUD.</summary>
        public readonly float[] brainOutputs = new float[CreatureBrain.Outputs];
        /// <summary>Damage per part of its form's damage profile (null = unhurt).</summary>
        public float[] wounds;
        /// <summary>Who killed it (in a fight, or by eating it).</summary>
        public Creature killedBy;
        /// <summary>Other lines it remembers (2026-12-07): born with its parent's, added to when it is hurt or sees a relative killed.</summary>
        public System.Collections.Generic.List<LineMemory> memories;
        /// <summary>What its wounds do to it (sight, speed, bite multipliers).</summary>
        public Wounds.Effects fx = Wounds.Effects.None;
        /// <summary>The most dangerous creature it noticed at its last decision (for the HUD), and how dangerous.</summary>
        public Creature threat;
        public float threatLevel;
        /// <summary>Days left in the current Avoid or Attack before it thinks again.</summary>
        public float stateTimer;
        /// <summary>How it noticed its threat (sight, hearing...), for the HUD.</summary>
        public Detection.How threatSensed;
        /// <summary>Its mass compared to a full-grown adult of its form (babies start at their form's birth size and grow; roadmap step 94).</summary>
        public float growth = 1f;
        /// <summary>Its index in the population list during the current update (for the spatial grid and the sense job).</summary>
        public int slot = -1;
        /// <summary>Its parent's id (-1 = none: a founder, or a creature placed by the player), and the day it was born.</summary>
        public int motherId = -1;
        public float bornDay;
        /// <summary>Its diary (roadmap step 112): bookkeeping only, never read by the simulation.</summary>
        public List<LifeEntry> history;
    }


    /// <summary>
    /// Every living body (roadmap Phase 19: one population, one engine). Bodies run on continuous time (any number of days
    /// per update), so their movement can be watched in close to real time. What a body does comes only from its tissues,
    /// its shape and its brain: it catches light if it has light-catching tissue, takes from the soil if it has soil tissue in
    /// the ground, eats if it has a mouth and gut, and moves as its ability trials found. Two built-in founders start a
    /// world (<see cref="Founders"/>): a rooted one, planted at the start, and a moving one that arrives later.
    /// </summary>
    public partial class CreaturePopulation
    {
        /// <summary>The moving founder (it arrives after the start, and again if every body that eats dies out).</summary>
        public readonly CreatureForm founder;
        /// <summary>The rooted founder (planted at the start, and again if every body that catches light dies out).</summary>
        public CreatureForm rootedFounder;
        public float rootedReturnYear = -1f;
        /// <summary>False: the moving founder never arrives (a world of rooted bodies only, or whatever the player places).</summary>
        public bool moversArrive = true;
        public readonly List<CreatureForm> forms = new List<CreatureForm>();
        public readonly List<Creature> creatures = new List<Creature>();
        public readonly List<int> popHistory = new List<int>();
        /// <summary>Living species at the end of each year.</summary>
        public readonly List<int> speciesHistory = new List<int>();
        public bool arrived;
        public int born, starved, oldAge, malnourished, froze, overheated, killed;
        /// <summary>Deaths from running out of oxygen (step 171).</summary>
        public int suffocated;
        public int trampled, storesTaken, storesHidden, fights, flights, standoffs, huntsEnded, rests, dormancies, births, poisoned, thorned, chasedOff, gaveWay;
        public float killedKgEaten, scavengedKg, thornDamage;
        /// <summary>Kg of water bodies gave off to cool down (designer 2026-12-14).</summary>
        public float waterShed;
        public float hpHealed;
        /// <summary>Malnutrition deaths per tracked nutrient.</summary>
        public readonly int[] malnutritionDeaths = new int[CreatureNutrition.Count];
        public float meatKgEaten, waterKgDrunk;

        readonly EvolutionSim _sim;
        /// <summary>The world it lives in (views read the ground height from it).</summary>
        public SimWorld World => _sim.world;
        readonly System.Random _rng;
        int _nextId, _nextFormId = 1;
        /// <summary>How many forms have been made here so far (Phase 22: a tile's rate of new forms).</summary>
        public int FormsMade => _nextFormId - 1;

        /// <summary>A population with the built-in founders (step 187): the rooted founder is planted now; the moving founder arrives later.</summary>
        public CreaturePopulation(EvolutionSim sim, int seed, CreaturePopulation shareTrials = null) : this(sim, CreatureForm.FromGraph(Body.Founders.GameMover(sim.settings)), seed, shareTrials) { }

        /// <summary>A population whose moving founder is <paramref name="founder"/>, with the built-in rooted founder planted now.</summary>
        public CreaturePopulation(EvolutionSim sim, CreatureForm founder, int seed, CreaturePopulation shareTrials = null)
        {
            _sim = sim;
            _rng = new System.Random(seed ^ 0x5eed);
            _attackSeed = seed ^ 0x47ac;
            if (shareTrials != null) ShareTrials(shareTrials);   // (its founders' trials come from that queue's results)
            this.founder = founder;
            founder.id = _nextFormId++;
            founder.name = "C" + founder.id;
            founder.bornYear = sim.Years;
            forms.Add(founder);
            // The founders must know how they can move when they arrive, so their trials run right away.
            QueueAttacks(founder);
            QueueAbilityCard(founder, true);
            AssignSpecies(founder);
            SetUpRootedFounder();
            if (sim.settings.plantFounders) PlantRootedFounders("The first");
        }

        /// <summary>Registers the built-in rooted founder as a form of its own family.</summary>
        void SetUpRootedFounder()
        {
            var r = CreatureForm.FromGraph(Body.Founders.Rooted());
            r.id = _nextFormId++;
            r.name = "C" + r.id;
            r.bornYear = _sim.Years;
            r.attacks ??= AttackProfile.Estimate(r);
            forms.Add(r);
            rootedFounder = r;
            QueueAbilityCard(r, true);
            AssignSpecies(r, null, true);
        }

        /// <summary>
        /// Plants groups of the rooted founder (<see cref="SimSettings.founderGroups"/> × <see cref="SimSettings.foundersPerGroup"/>)
        /// on good land: at the start of a world, after every body that catches light has died out, and in place of the trees
        /// of a save from before Phase 19.
        /// </summary>
        /// <summary>How far from its group's centre a rooted founder is planted (m).</summary>
        public const float FounderGroupRadius = 7f;

        public void PlantRootedFounders(string what)
        {
            var s = _sim.settings;
            var w = _sim.world;
            if (rootedFounder == null) SetUpRootedFounder();   // a loaded game registers it when it is first needed
            var r = rootedFounder;
            int planted = 0;
            for (int gi = 0; gi < s.founderGroups; gi++)
            {
                float rr = w.extent * 0.32f;
                var centre = _sim.FounderSpot(new Vector2(Rand(-rr, rr), Rand(-rr, rr)), rr, _attackSeed, gi + 31 * arrivals);
                for (int k = 0; k < s.foundersPerGroup && !Full; k++)
                {
                    // The best of a dozen spots around the group's centre (warm, with soil enough: FounderCellScore).
                    Vector2 best = default; float bestScore = -1f;
                    for (int attempt = 0; attempt < 12; attempt++)
                    {
                        float a = Rand(0f, 360f), d = Mathf.Sqrt(Rand(0f, 1f)) * FounderGroupRadius;
                        var p = centre + Dir(a) * d;
                        int cell = w.InBounds(p) ? w.CellOf(p) : -1;
                        if (!CanLiveAt(r, cell)) continue;
                        float score = _sim.FounderCellScore(cell);
                        if (score > bestScore) { bestScore = score; best = p; }
                    }
                    if (bestScore < 0f) continue;
                    var c = Spawn(best, r.body.cost * 0.6f, r);
                    CreatureHistory.Add(c, LifeEvent.Arrived, _sim.Day);
                    planted++;
                }
            }
            _sim.Log($"{what} {planted} rooted bodies were planted ({r.stats?.Abilities()}; {r.body.mass:0.#} kg, {r.graph.sections.Count} section).");
        }

        /// <summary>
        /// Step 227b: a body that doesn't move settles only where the wind pushes it less hard than it is anchored (its grip trial);
        /// otherwise it is knocked over and its arrival or seedling fails there.
        /// </summary>
        public bool WindLets(CreatureForm f)
        {
            var s = _sim.settings;
            if (!s.windTrials || s.windSpeed <= 0f || f.ability == null || f.ability.run > 0f) return true;
            return f.WindForce(s.windSpeed) <= f.ability.anchor;
        }

        /// <summary>Step 227b: a moving body is slowed by the share of its strength (its weight on its grip) the wind takes.</summary>
        public float WindSlowing(Creature c)
        {
            var s = _sim.settings;
            if (!s.windTrials || s.windSpeed <= 0f) return 1f;
            float g = Mathf.Max(0.01f, c.growth);
            float force = c.form.WindForce(s.windSpeed) * Mathf.Pow(g, 2f / 3f);
            float strength = c.form.body.mass * g * 9.81f * (0.5f + (c.form.stats?.grip ?? 0.2f));
            return Mathf.Clamp(1f - 0.5f * force / Mathf.Max(1e-4f, strength), 0.2f, 1f);
        }

        /// <summary>Whether a body can live in a cell: land, or water if it can swim (step 184; ice and the map's edge hold nothing).</summary>
        public bool CanLiveAt(CreatureForm f, int cell)
        {
            if (cell < 0) return false;
            var w = _sim.world;
            if (!WindLets(f)) return false;   // step 227b
            if (!w.blocked[cell]) return true;
            return w.openWater[cell] && f.ability != null && Mathf.Max(f.ability.swimSurface, f.ability.swimSubmerged) > 0f;
        }

        /// <summary>Gives a form its attacks: the ones its ability card measured, or (until it has one) an estimate or its parent's.</summary>
        void QueueAttacks(CreatureForm f)
        {
            if (f.ability != null) { f.attacks = AttackProfile.FromCard(f.ability, f.stats?.intakeSection ?? -1); return; }
            if (f.attacks == null) f.attacks = AttackProfile.Estimate(f);
        }

        int _attackSeed;

        /// <summary>Background physics trials, with a result cache.</summary>
        public TrialQueue trials { get; private set; } = new TrialQueue();
        /// <summary>Phase 15 ability cards: a queue of their own.</summary>
        public TrialQueue abilityTrials { get; private set; } = new TrialQueue();
        /// <summary>Phase 22: false for a tile that shares another tile's trial queues (only the owner runs them, once a day for all tiles).</summary>
        public bool pumpTrials = true;
        /// <summary>Phase 22: use another population's trial queues and results, so the tiles of a world run each design's trials once.</summary>
        public void ShareTrials(CreaturePopulation owner)
        {
            if (owner == this) return;
            if (trials == owner.trials && abilityTrials == owner.abilityTrials) { pumpTrials = false; return; }   // (already sharing them)
            trials.TransferTo(owner.trials); abilityTrials.TransferTo(owner.abilityTrials);   // what it had queued (a loaded tile) runs there
            trials = owner.trials; abilityTrials = owner.abilityTrials; pumpTrials = false;
        }

        float Rand(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        public int FormsAlive { get { int n = 0; foreach (var f in forms) if (f.alive > 0) n++; return n; } }

        /// <summary>Called once a year: the population's yearly records.</summary>
        public void RecordYear()
        {
            popHistory.Add(creatures.Count);
            RecordSpeciesYear();
            MeasureRooms();   // Phase 31 (step 255): the room each species needs, and the ladder
            PruneKillTimes();
            speciesHistory.Add(SpeciesAlive);
        }


        /// <summary>Year the next group of founders arrives after a die-out (-1 = none scheduled).</summary>
        public float returnYear = -1f;
        /// <summary>How many times founders arrived again after a die-out.</summary>
        public int arrivals;

        /// <summary>Whether any living body's form passes the test.</summary>
        bool AnyAlive(System.Func<CreatureForm, bool> test)
        {
            foreach (var c in creatures) if (!c.dead && test(c.form)) return true;
            return false;
        }

        /// <summary>A group of founders arrives at random dry spots, well fed.</summary>
        void Arrive(int count, string what)
        {
            var s = _sim.settings;
            float e = _sim.world.extent * 0.45f;
            for (int i = 0; i < count; i++)
            {
                var p = new Vector2(Rand(-e, e), Rand(-e, e));
                for (int tries = 0; tries < 20 && _sim.world.CellOf(p) >= 0 && _sim.world.openWater[_sim.world.CellOf(p)]; tries++)
                    p = new Vector2(Rand(-e, e), Rand(-e, e));
                var newcomer = Spawn(p, founder.body.cost * 0.6f, founder);
                CreatureHistory.Add(newcomer, LifeEvent.Arrived, _sim.Day);
            }
            var b = founder.body;
            _sim.Log($"{what} {count} creatures arrived. Each has {founder.graph.sections.Count} sections, {founder.Joints} joint(s), {b.mass:0.#} kg, " +
                     $"and moves as its trials found: {founder.SpeedPerDay(s.crawlSecondsPerDay):0.0} m/day.");
        }
        /// <summary>
        /// Background trials: a few physics steps per simulated day. In play mode never more than a few milliseconds per frame (so it
        /// never stutters); headless runs only use the step budget, so their results are repeatable. Physics runs on the main thread
        /// only: tiles running in parallel (step 207f) pump their shared queue after the day instead.
        /// </summary>
        public void PumpTrials(float days)
        {
            var s = _sim.settings;
            if (trials.Pending > 0)
            {
                long tTrials = SimProfiler.Start();
                double ms = SimThread.Playing ? System.Math.Max(0.0, s.trialMsPerFrame - trials.MsThisFrame) : double.MaxValue;
                if (ms > 0.0) trials.Pump(Mathf.Max(1, Mathf.RoundToInt(s.trialStepsPerDay * days)), ms);
                SimProfiler.Stop(SimProfiler.Section.Trials, tTrials);
            }
            // Ability cards get what is left of the trial time (and the same step budget in headless runs).
            TrialQueue.AtOnce = s.trialsTogether;   // (Phase 32, step 267)
            if (s.abilityCards && abilityTrials.Pending > 0)
            {
                long tCards = SimProfiler.Start();
                double ms = SimThread.Playing ? System.Math.Max(0.0, s.trialMsPerFrame - trials.MsThisFrame - abilityTrials.MsThisFrame) : double.MaxValue;
                if (ms > 0.0) abilityTrials.Pump(Mathf.Max(1, Mathf.RoundToInt(s.trialStepsPerDay * days)), ms);
                SimProfiler.Stop(SimProfiler.Section.Trials, tCards);
            }
        }

        public void Update(float days)
        {
            var s = _sim.settings;
            if (pumpTrials) PumpTrials(days);
            if (!arrived)
            {
                if (moversArrive && _sim.Years >= s.creatureArrivalYear && (Mathf.Max(creatures.Count, ladderBodies) >= s.creatureArrivalMinBodies || filledUp))
                {
                    arrived = true;
                    Arrive(s.initialCreatures, "The first");
                }
            }
            else if (moversArrive && s.creatureReturnYears > 0f && !AnyAlive(f => f.body.biteRate > 0f))
            {
                // Every body that eats died out: after a while, a new group of the moving founder wanders in from outside the map.
                if (returnYear < 0f) returnYear = _sim.Years + s.creatureReturnYears;
                else if (_sim.Years >= returnYear && (Mathf.Max(creatures.Count, ladderBodies) >= s.creatureArrivalMinBodies || filledUp))
                {
                    returnYear = -1f;
                    arrivals++;
                    Arrive(s.initialCreatures, "After every body that eats died out, a new group of");
                }
            }
            if (s.creatureReturnYears > 0f && !AnyAlive(f => f.lightCapture > 0f))
            {
                // Every body that catches light died out: after a while, the rooted founder is planted again.
                if (rootedReturnYear < 0f) rootedReturnYear = _sim.Years + s.creatureReturnYears;
                else if (_sim.Years >= rootedReturnYear)
                {
                    rootedReturnYear = -1f;
                    arrivals++;
                    PlantRootedFounders("After every body that catches light died out,");
                }
            }

            TakeIn(days);   // Phase 19: light and soil for the day, before anyone acts
            try
            {
                BuildGrid(days);
                long tTick = SimProfiler.Start();
                if (_sim.settings.decideOnAllCores && creatures.Count >= DecideParallelMin) TickAll(days);
                else
                for (int i = 0; i < creatures.Count; i++)
                {
                    // Step 207b: slower bodies tick less often, catching up in one go (a body that can't move least often).
                    var c = creatures[i];
                    if (c.copy) { if (!c.dead) RegrowCopy(c, days); continue; }   // Phase 31: a copy is not simulated
                    int every = TickEvery(c);
                    if (every <= 1 && c.tickOwed <= 0f) { Tick(c, days); continue; }
                    c.tickOwed += days;
                    if (c.tickOwed >= every - 1e-3f || c.dead || c.woken) { float owed = c.tickOwed; c.tickOwed = 0f; Tick(c, owed); }
                }
                SimProfiler.Stop(SimProfiler.Section.CreatureTicks, tTick);
            }
            finally { EndGrid(); }   // removing the dead below shifts the indices
            RemoveDead();
            ReleaseWaiting();   // births that waited for room take the places the dead left
        }


        /// <summary>Takes the dead out of the population: carcasses, the killer's meal, death counts.</summary>
        /// <summary>Fights, deaths and births for the views (roadmap steps 123-125; particles and sound were removed 2026-12-03).</summary>
        public readonly FxLog fx = new FxLog();

        public void RemoveDead()
        {
            for (int i = creatures.Count - 1; i >= 0; i--)
            {
                var c = creatures[i];
                if (!c.dead) continue;
                creatures.RemoveAt(i);
                c.form.alive--;
                var csp = SpeciesOf(c.form);
                if (csp != null) csp.alive--;
                if (c.standIn)
                {
                    // A stand-in that died: what it gained and lost goes up to the bodies it stands for (its whole standing mass lost).
                    standInCount--;
                    if (c.standInOf != null)
                    {
                        AddTo(standInGain, c.standInOf, c.standInGain);
                        AddTo(standInLost, c.standInOf, c.standInBitten + (c.deathCause == LeftCause ? 0f : c.form.body.mass * Mathf.Max(0f, c.growth - (c.form.stats?.buriedShare ?? 0f))));
                    }
                    if (c.deathCause == LeftCause) continue;
                    var sc = Rot(c);   // (its body is food here, as any death's)
                    if (sc != null && c.killedBy != null && !c.killedBy.dead)
                    { var kb = c.killedBy; kb.aim = Target.Of(sc); kb.activity = CreatureActivity.Eat; kb.state = CreatureState.Acting; kb.eatTimer = 0f; kb.decisionTimer = _sim.settings.brainDecisionDays; }
                    continue;
                }
                if (c.copy)
                {
                    copyCount--;
                    if (c.deathCause == LeftCause) continue;
                    AddTo(copyKilled, c.form, 1f);   // Phase 31: handed down to its chunk; no death is counted here
                    var cc = Rot(c);
                    if (cc != null && c.killedBy != null && !c.killedBy.dead)
                    { var kb = c.killedBy; kb.aim = Target.Of(cc); kb.activity = CreatureActivity.Eat; kb.state = CreatureState.Acting; kb.eatTimer = 0f; kb.decisionTimer = _sim.settings.brainDecisionDays; }
                    continue;
                }
                if (c.deathCause == LeftCause) continue;   // Phase 22: it went to another tile (no carcass, no death)
                c.deathCause ??= "Unknown";
                if (c.deathCause != ProjectedCause) Tally(c.form, false);
                CreatureHistory.Add(c, LifeEvent.Died, _sim.Day, c.killedBy, 0f, c.deathCause);
                fx.Add(FxKind.Death, c, _sim.Day, 0f, c.deathCause);
                var carcass = Rot(c);
                // A kill: the winner eats it (roadmap step 83).
                var k = c.killedBy;
                if (carcass != null && k != null && !k.dead)
                {
                    k.aim = Target.Of(carcass); k.activity = CreatureActivity.Eat;
                    k.state = CreatureState.Acting; k.eatTimer = 0f; k.decisionTimer = _sim.settings.brainDecisionDays;
                }
                if (c.deathCause == "OldAge") oldAge++;
                else if (c.deathCause == "Cold") froze++;
                else if (c.deathCause == "Heat") overheated++;
                else if (c.deathCause.StartsWith("Killed")) killed++;
                else if (c.deathCause == "Poisoned") poisoned++;
                else if (c.deathCause == "Thorns") thorned++;
                else if (c.deathCause == "Suffocated") suffocated++;
                else if (c.deathCause == ProjectedCause) projectedDied++;
                else if (c.deathCause.StartsWith("Malnutrition"))
                {
                    malnourished++;
                    if (c.shortage >= 0) malnutritionDeaths[c.shortage]++;
                }
                else { starved++; if (!c.form.rooted) moverStarved++; }
                if (c.form.alive == 0 && creatures.Count > 0) _sim.Log($"Creature form {c.form.name} died out.");
                if (creatures.Count == 0) _sim.Log($"The creatures died out (last one: {c.deathCause}).");
            }
        }

        /// <summary>A creature with this id, alive (null if it is dead or unknown).</summary>
        public Creature Find(int id)
        {
            if (id < 0) return null;
            foreach (var c in creatures) if (c.id == id) return c;
            return null;
        }

        /// <param name="storeFill">How full the nutrient stores start (founders arrive well fed; babies get part from the parent).</param>
        Creature Spawn(Vector2 pos, float energy, CreatureForm form, float storeFill = 1f)
        {
            var c = new Creature { id = _nextId++, form = form, pos = _sim.world.Wrap(pos), heading = Rand(0f, 360f), energy = energy, state = CreatureState.Idle, bornDay = _sim.Day };
            EnsureReserves(form);
            c.stores = new float[CreatureNutrition.Count];
            for (int i = 0; i < c.stores.Length; i++) c.stores[i] = form.storeCapacity[i] * storeFill;
            creatures.Add(c);
            c.slot = creatures.Count - 1;
            form.alive++;
            form.totalBorn++;
            born++;
            var sp = SpeciesOf(form);
            if (sp != null) { sp.totalBorn++; sp.alive++; if (sp.Extinct) sp.extinctYear = -1f; }
            c.age = MaturityDays(form);   // (designer 2026-12-12: a body that appears full-grown is an adult; a birth starts its age at 0)
            return c;
        }

        void EnsureReserves(CreatureForm form)
        {
            if (form.storeCapacity == null) form.SetReserves(_sim.settings.nutrientReserveDays, _sim.settings.waterReserveDays);   // step 270: storage tissue holds no more than any body
        }

        /// <summary>
        /// The tissues use up their daily nutrients; burning food releases some water. Fat can be made from energy.
        /// Any other store that runs dry costs health every day it stays empty. Returns the health lost.
        /// </summary>
        float UseNutrients(Creature c, float days)
        {
            var s = _sim.settings;
            var f = c.form;
            EnsureReserves(f);
            float worst = 0f;
            int worstI = -1;
            for (int i = 0; i < CreatureNutrition.Count; i++)
            {
                float daily = f.dailyNeeds[i] * UpkeepShare(c);   // a young, small body needs less; an adult needs an adult's
                if (daily <= 0f) continue;
                if (i == CreatureNutrition.OxygenIndex)
                {
                    // Breathing (step 171): what it takes in where it is, against what its upkeep burns.
                    float supply = Breathing.Supply(c, _sim.world);
                    c.stores[i] += daily * days * supply;
                    c.stores[i] -= daily * days;
                    _sim.world.oxygenUsed += daily * days;
                    if (c.stores[i] >= 0f) { c.stores[i] = Mathf.Min(c.stores[i], f.storeCapacity[i]); continue; }
                    c.suffocation += -c.stores[i] / daily / Breathing.SuffocationDays;
                    c.stores[i] = 0f;
                    continue;
                }
                if (i == CreatureNutrition.WaterIndex)
                {
                    c.stores[i] += f.body.energyUpkeep * c.growth * days * CreatureNutrition.MetabolicWaterPerEnergy;
                    c.stores[i] += Drink(c, days) * f.absorption[i];
                }
                c.stores[i] -= daily * days;
                if (c.stores[i] >= 0f) { c.stores[i] = Mathf.Min(c.stores[i], f.storeCapacity[i]); continue; }

                float shortDays = -c.stores[i] / daily;   // days of need that went unmet this step
                c.stores[i] = 0f;
                if (shortDays > worst) { worst = shortDays; worstI = i; }
            }
            if (worstI >= 0)
            {
                if (c.shortage != worstI) c.shortageDays = 0f;
                c.shortage = worstI;
                c.shortageDays += days;
                return worst / Mathf.Max(0.1f, s.malnutritionDays);
            }
            c.shortage = -1;
            c.shortageDays = 0f;
            return 0f;
        }

        /// <summary>kg of water drunk from the ground under the creature: most on the wettest soil, none on the driest.</summary>
        float Drink(Creature c, float days)
        {
            var s = _sim.settings;
            var w = _sim.world;
            int cell = w.CellOf(c.pos);
            if (cell < 0 || s.creatureDrinkPerDay <= 0f) return 0f;
            // At the edge of a pond, river or the sea it drinks properly; elsewhere it laps up what the ground holds.
            float wet = NearWater(c.pos) ? s.openWaterDrinkMultiplier : Mathf.Max(s.creatureDewFraction, Mathf.InverseLerp(s.waterRange.x, s.waterRange.y, w.water[cell]));
            float missing = Mathf.Max(0f, c.form.storeCapacity[CreatureNutrition.WaterIndex] - c.stores[CreatureNutrition.WaterIndex]);
            // With brains, a creature that chose to drink drinks twice as fast; others lap up half as much as they pass.
            float effort = !s.creatureBrains ? 1f : DrinkingNow(c) ? 2f : 0.5f;
            float kg = Mathf.Min(missing, s.creatureDrinkPerDay * wet * effort * days);
            waterKgDrunk += kg;
            return kg;
        }

        bool StoresAtLeast(Creature c, float fraction)
        {
            if (c.stores == null || c.form.storeCapacity == null) return true;
            for (int i = 0; i < c.stores.Length; i++)
                if (c.form.dailyNeeds[i] > 0f && c.stores[i] < c.form.storeCapacity[i] * fraction) return false;
            return true;
        }

        /// <summary>A mutated body: a new form (one of the body model's mutations, and its brain's).</summary>
        CreatureForm NewForm(CreatureForm parent)
        {
            Body.BodyMutator.AddSectionWeight = _sim.settings.addSectionWeight;   // step 245: the live slider
            var g = Body.BodyMutator.Mutate(parent.graph, _rng, out string what) ?? parent.graph;
            var brain = parent.brain.Clone();
            var s = _sim.settings;
            string m = what ?? "no change";
            if (s.creatureBrains) m += "; " + brain.Mutate(_rng, s.brainMutationStrength, s.brainNeuronMutationChance, s.brainMaxNeurons);
            return RegisterForm(CreatureForm.FromGraph(g, brain), parent, m);
        }

        // ---------------- Wounds and fights (the resolver is used by attacks between creatures in a later phase) ----------------

        /// <summary>Damaged parts mend a little each day, paid for with energy and protein; without them, healing waits.</summary>
        void HealWounds(Creature c, float days)
        {
            var s = _sim.settings;
            var f = c.form;
            if (c.wounds.Length != f.damage.parts.Length) { c.wounds = null; c.fx = Wounds.Effects.None; return; }
            float affordable = float.MaxValue;
            if (s.healEnergyPerHp > 0f) affordable = Mathf.Min(affordable, Mathf.Max(0f, c.energy) / s.healEnergyPerHp);
            // Healing builds new cells from nitrogen (2026-12-07: protein is kept for strong muscle, so plant eaters still heal).
            if (s.healNitrogenPerHp > 0f && c.stores != null)
                affordable = Mathf.Min(affordable, Mathf.Max(0f, c.stores[CreatureNutrition.NitrogenIndex]) / s.healNitrogenPerHp);
            float healed = Wounds.Heal(f.damage, c.wounds, s.healFractionPerDay, days, affordable);
            if (healed > 0f)
            {
                c.energy -= healed * s.healEnergyPerHp;
                if (c.stores != null) c.stores[CreatureNutrition.NitrogenIndex] -= healed * s.healNitrogenPerHp;
                hpHealed += healed;
            }
            if (!Wounds.Any(c.wounds)) { c.wounds = null; c.fx = Wounds.Effects.None; }
            else c.fx = Wounds.Of(f.body, f.damage, c.wounds);
        }

        /// <summary>The creature's wounds as a fighter (its own damage array, so the fight's damage stays on it).</summary>
        public Combatant AsCombatant(Creature c)
        {
            if (c.wounds == null || c.wounds.Length != c.form.damage.parts.Length) c.wounds = new float[c.form.damage.parts.Length];
            return new Combatant(c.form, c.wounds, $"{c.form.name}#{c.id}") { strength = Strength(c), toughness = Toughness(c) * HealthScale(c), attacks = c.form.AttacksFor(c.Wounded) };
        }

        /// <summary>
        /// How much more health a body has than its size alone gives it: 1 + <see cref="SimSettings.rootedHealthScale"/> times the share
        /// of it in the ground (designer, 2026-12-08: rooted bodies naturally get much more health than moving ones, scaled between the
        /// attributes they have, tuned until they hold their own). Grazing and blows both count against it.
        /// </summary>
        public float HealthScale(Creature c) => 1f + _sim.settings.rootedHealthScale * (c.form.stats?.buriedShare ?? 0f);

        /// <summary>What a body does in an encounter, as its own brain decides at each of its moves.</summary>
        public enum EncounterMove { Attack, Flee, CarryOn }

        /// <summary>How an encounter went.</summary>
        public struct EncounterResult
        {
            public float seconds;
            public int hitsA, hitsB;
            public bool aFled, bFled;
            public float gap;
        }

        /// <summary>Seconds at most one encounter lasts; after that both go on with their day (and may meet again).</summary>
        public const float EncounterSeconds = 120f;
        /// <summary>Time step of an encounter (s).</summary>
        public const float EncounterStep = 0.1f;

        /// <summary>
        /// <paramref name="a"/> has decided to attack <paramref name="b"/> (designer, 2026-12-08: there is no fight to the death, only
        /// bodies that decide to attack, to fend another off or to bring it down before eating it). The encounter is played out in
        /// seconds. Each body moves at its own attack speed (its best attack's hits per second, as its ability card measured it), so a
        /// fast striker gets several blows in before a slow one; each blow does its attack's measured damage. Only a body within its
        /// attack's reach can strike; one out of reach closes in at its own speed while the other may already be striking. At each of
        /// its moves each body's brain chooses, from what it sees now (its health, wounds included), to attack, to run away (a body
        /// that can't move stays where it is) or to carry on with what it was doing (eating, say). It ends when one dies, one gets
        /// away, neither wants to attack any more, or after <see cref="EncounterSeconds"/>. Wounds stay on both.
        /// <paramref name="decide"/> replaces the brains (tests).
        /// </summary>
        public EncounterResult Encounter(Creature a, Creature b, List<string> log = null, Func<Creature, Creature, EncounterMove> decide = null)
        {
            var r = new EncounterResult();
            if (a.dead || b.dead || a == b) return r;
            a.touchedDay = b.touchedDay = _sim.Day; a.woken = b.woken = true;   // step 207e: a sleeping crowd member wakes; both fighters take their turns now (2026-12-15)
            bool gate = decide == null && _sim.settings.eventBrains;
            decide ??= EncounterChoice;
            bool wasQuiet = Combat.quiet;
            Combat.quiet = log == null;   // no blow-by-blow text unless someone reads it
            try { return EncounterInner(a, b, log, decide, r, gate); }
            finally { Combat.quiet = wasQuiet; }
        }

        /// <summary>Step 227a: whether <paramref name="h"/> holds <paramref name="o"/> harder than it can pull away (their grip trials).</summary>
        bool Holds(Creature h, Creature o)
        {
            if (!_sim.settings.gripTrials) return false;
            var a = h.form.ability; var b = o.form.ability;
            return a != null && b != null && a.hold * h.growth > Mathf.Max(b.hold, b.anchor) * Mathf.Max(0.05f, o.growth);
        }

        EncounterResult EncounterInner(Creature a, Creature b, List<string> log, Func<Creature, Creature, EncounterMove> decide, EncounterResult r, bool gate)
        {
            var ca = AsCombatant(a); var cb = AsCombatant(b);
            var atkA = ca.Attack; var atkB = cb.Attack;
            float reachA = atkA != null ? atkA.reach * LengthScale(a) : -1f, reachB = atkB != null ? atkB.reach * LengthScale(b) : -1f;
            float iA = atkA != null ? 1f / Mathf.Max(0.05f, atkA.hitsPerSecond) : float.PositiveInfinity;
            float iB = atkB != null ? 1f / Mathf.Max(0.05f, atkB.hitsPerSecond) : float.PositiveInfinity;
            float vA = SpeedPerSecond(a), vB = SpeedPerSecond(b), flee = _sim.settings.fleeSpeedMultiplier;
            float gap = Mathf.Max(0f, (b.pos - a.pos).magnitude - 0.5f * (Length(a) + Length(b)));
            float escape = Mathf.Max(reachA, reachB) + 0.5f * Mathf.Max(Length(a), Length(b));   // out of reach and a body length clear
            var mA = EncounterMove.Attack;
            var mB = decide(b, a);
            float nextA = 0f, nextB = 0f;   // when each may next strike (a body ready to strike strikes as soon as it is in reach)
            // Step 207d in an encounter: a body thinks again when its own wounds have taken a tenth of its health since it last
            // thought, or every 10 s (not after every blow). Tests that pass their own choice still choose at every move.
            float t = 0f;
            float thinkA = 0f, thinkB = 0f, hpA = WoundHealth(a), hpB = WoundHealth(b);
            bool Rethink(Creature c, ref float lastT, ref float lastHp)
            {
                if (!gate) return true;
                float h = WoundHealth(c);
                if (t - lastT < 10f && h > lastHp - 0.1f) return false;
                lastT = t; lastHp = h; return true;
            }
            while (t < EncounterSeconds && !ca.Dead && !cb.Dead)
            {
                // Moving: an attacker out of reach closes in; a body running away moves off; one carrying on stays.
                // Step 227a: a body struck and held by one that holds harder than it can pull can't run while it is in reach.
                bool heldA = r.hitsB > 0 && gap <= reachB && Holds(b, a), heldB = r.hitsA > 0 && gap <= reachA && Holds(a, b);
                float d = 0f;
                if (mA == EncounterMove.Attack && gap > reachA) d -= vA; else if (mA == EncounterMove.Flee && !heldA) d += FleeSpeed(a, vA, flee);
                if (mB == EncounterMove.Attack && gap > reachB) d -= vB; else if (mB == EncounterMove.Flee && !heldB) d += FleeSpeed(b, vB, flee);
                gap = Mathf.Max(0f, gap + d * EncounterStep);
                t += EncounterStep;
                // Striking, each at its own pace; after each of its moves a body thinks again.
                if (t >= nextA && mA == EncounterMove.Attack && atkA != null && gap <= reachA)
                {
                    string w = Combat.Blow(ca, cb, _rng); r.hitsA++;
                    if (log != null) log.Add($"{t:0.0} s: {w}");
                    nextA = t + iA;
                    if (!ca.Dead && !cb.Dead) { AfterWounds(b); if (Rethink(b, ref thinkB, ref hpB)) mB = decide(b, a); }
                    if (!ca.Dead && !cb.Dead && Rethink(a, ref thinkA, ref hpA)) mA = decide(a, b);
                }
                if (ca.Dead || cb.Dead) break;
                if (t >= nextB && mB == EncounterMove.Attack && atkB != null && gap <= reachB)
                {
                    string w = Combat.Blow(cb, ca, _rng); r.hitsB++;
                    if (log != null) log.Add($"{t:0.0} s: {w}");
                    nextB = t + iB;
                    if (!ca.Dead && !cb.Dead) { AfterWounds(a); if (Rethink(a, ref thinkA, ref hpA)) mA = decide(a, b); }
                    if (!ca.Dead && !cb.Dead && Rethink(b, ref thinkB, ref hpB)) mB = decide(b, a);
                }
                bool someoneFled = mA == EncounterMove.Flee || mB == EncounterMove.Flee;
                if (someoneFled && gap > escape) break;   // it got away
                if (mA != EncounterMove.Attack && mB != EncounterMove.Attack) break;   // neither wants to fight on
            }
            r.seconds = t; r.gap = gap; r.aFled = mA == EncounterMove.Flee; r.bFled = mB == EncounterMove.Flee;
            if (log != null) log.Add($"{t:0.0} s: ends: {a.form.name} {(ca.Dead ? "dead" : mA.ToString())}, {b.form.name} {(cb.Dead ? "dead" : mB.ToString())}, {gap:0.0} m apart");

            // Back in the world: where they ended up, what they go on doing, wounds, deaths, memories.
            Vector2 dir = b.pos - a.pos; dir = dir.sqrMagnitude > 1e-8f ? dir.normalized : Dir(a.heading);
            float apart = gap + 0.5f * (Length(a) + Length(b));
            var w0 = _sim.world;
            if (r.bFled && CanMove(b)) { var p = a.pos + dir * apart; if (w0.InBounds(p) && CanLiveAt(b.form, w0.CellOf(p))) b.pos = w0.Wrap(p); }
            else if (r.aFled && CanMove(a)) { var p = b.pos - dir * apart; if (w0.InBounds(p) && CanLiveAt(a.form, w0.CellOf(p))) a.pos = w0.Wrap(p); }
            if (r.hitsA + r.hitsB > 0)
            {
                fights++;
                fx.Add(FxKind.Fight, a, _sim.Day, t);
                fx.Add(FxKind.Fight, b, _sim.Day, t);
            }
            foreach (var (c, k, o) in new[] { (a, ca, b), (b, cb, a) })
            {
                AfterWounds(c);
                if (k.Dead && !c.dead) { c.dead = true; c.deathCause = $"Killed ({k.deathCause})"; c.killedBy = o; }
            }
            if (r.hitsA > 0) Remember(b, a.form, MemoryPerHurt);
            if (r.hitsB > 0) Remember(a, b.form, MemoryPerHurt);
            if (a.dead && !b.dead) WitnessKill(a, b);
            if (b.dead && !a.dead) WitnessKill(b, a);
            if (a.dead || b.dead)
            {
                CreatureHistory.Add(a, !a.dead ? LifeEvent.WonFight : LifeEvent.Fought, _sim.Day, b);
                CreatureHistory.Add(b, !b.dead ? LifeEvent.WonFight : LifeEvent.Fought, _sim.Day, a);
            }
            foreach (var (c, m, o) in new[] { (a, mA, b), (b, mB, a) })
            {
                if (c.dead) continue;
                if (m == EncounterMove.Flee && CanMove(c))
                {
                    c.activity = CreatureActivity.Avoid; c.aim = Target.Of(o); c.state = CreatureState.Moving; c.stateTimer = _sim.settings.behaviourDays;
                    flights++; CreatureHistory.Add(c, LifeEvent.Fled, _sim.Day, o);
                }
                else if (c == a || m == EncounterMove.Attack) { c.state = CreatureState.Idle; c.decisionTimer = 0f; }   // thinks again
            }
            return r;
        }

        /// <summary>
        /// A body's choice in an encounter, from its own brain: it scores attacking the other and running from it, with what it sees
        /// now (its health counts its wounds), against carrying on with what it was doing.
        /// </summary>
        EncounterMove EncounterChoice(Creature self, Creature other)
        {
            var x = self.brainInputs;
            FillSelf(self, x, false);
            x[CreatureBrain.Health] = Mathf.Min(x[CreatureBrain.Health], WoundHealth(self));
            DescribeCreature(self, other, x);
            self.form.brain.Think(x, _think);
            bool canStrike = self.form.AttacksFor(self.Wounded)?.Best != null;
            float attack = canStrike ? _think[(int)CreatureActivity.Attack] : float.NegativeInfinity;
            float run = _think[(int)CreatureActivity.Avoid];
            bool attacking = self.activity == CreatureActivity.Attack && self.aim.body == other;
            float carry = attacking ? attack + Stickiness : self.state == CreatureState.Idle ? float.NegativeInfinity : self.aimScore + Stickiness;
            if (attacking) return run > carry ? EncounterMove.Flee : EncounterMove.Attack;
            if (attack >= run && attack > carry) return EncounterMove.Attack;
            if (run > attack && run > carry) return EncounterMove.Flee;
            return EncounterMove.CarryOn;
        }

        /// <summary>0..1: the share of its body's hit points its wounds leave it.</summary>
        static float WoundHealth(Creature c)
        {
            if (c.wounds == null || c.form.damage?.parts == null) return 1f;
            float hp = 0f, hurt = 0f;
            for (int i = 0; i < c.form.damage.parts.Length && i < c.wounds.Length; i++) { hp += c.form.damage.parts[i].hp; hurt += c.wounds[i]; }
            return hp > 0f ? Mathf.Clamp01(1f - hurt / hp) : 1f;
        }

        /// <summary>
        /// Step 235: how fast a body runs away: its hurrying speed times the flee setting, but never faster than its card's running
        /// speed (an exact body never moves faster than its trials found it can).
        /// </summary>
        float FleeSpeed(Creature c, float v, float flee)
        {
            var card = c.form.CardFor(c.Wounded);   // (229c)
            if (!c.form.Exact || card == null) return v * flee;
            float run = Mathf.Max(card.run, card.walk) * CreatureForm.ExactSpeedScale * c.fx.speed * SpeedScale(c);
            return Mathf.Min(v * flee, Mathf.Max(v, run));
        }

        /// <summary>Metres a second it moves when it hurries (its ability card; wounds slow it).</summary>
        float SpeedPerSecond(Creature c) =>
            c.form.SpeedPerDay(_sim.settings.crawlSecondsPerDay, c.Wounded) / Mathf.Max(1e-3f, _sim.settings.crawlSecondsPerDay) * c.fx.speed * SpeedScale(c);

        /// <summary>Applies one hit to a creature (e.g. from a hazard or a test). Returns what happened.</summary>
        public string Hurt(Creature c, float damage, DamageType type)
        {
            var k = AsCombatant(c);
            string what = Combat.Hit(k, damage, type, _rng);
            AfterWounds(c);
            if (k.Dead && !c.dead) { c.dead = true; c.deathCause = $"Killed ({k.deathCause})"; }
            return what;
        }

        static void AfterWounds(Creature c)
        {
            if (!Wounds.Any(c.wounds)) { c.wounds = null; c.fx = Wounds.Effects.None; }
            else c.fx = Wounds.Of(c.form.body, c.form.damage, c.wounds);
        }

        /// <summary>Nutrients from <paramref name="kg"/> of food go into the stores, as far as the gut can take them in and the body can hold them.</summary>
        static void Absorb(Creature c, float[] food, float kg)
        {
            if (food == null || c.stores == null) return;
            var f = c.form;
            for (int i = 0; i < food.Length; i++)
                c.stores[i] = Mathf.Min(f.storeCapacity[i], c.stores[i] + kg * food[i] * f.absorption[i]);
        }

        /// <summary>How far it sees water and food: the sense range scaled by its sight (1 for the moving founder's). Phase 20: sight
        /// is the only sense.</summary>
        float SenseRange(CreatureBody body) => _sim.settings.creatureSenseRange * body.sight;

        // ---------------- Senses and behaviour towards other creatures (Phase 7) ----------------

        /// <summary>Puts a creature of a given form into the world (registering the form if it's new). For tests, tools and later phases.</summary>
        public Creature Introduce(CreatureForm form, Vector2 pos, float energyFraction = 0.6f)
        {
            QueueAbilityCard(form, true);   // placed by hand: it knows what it can do at once
            if (!forms.Contains(form))
            {
                form.id = _nextFormId++;
                form.name ??= "C" + form.id;
                form.bornYear = _sim.Years;
                form.attacks ??= AttackProfile.Estimate(form);
                forms.Add(form);
                AssignSpecies(form);
                QueueAbilityCard(form);
            }
            return Spawn(pos, form.body.cost * energyFraction, form);
        }

        /// <summary>
        /// Puts creatures the player made (designer or seed string, roadmap steps 115 and 118) into the world around a point.
        /// A new form joins the population and its species; if it hasn't run its trials yet, its trials are queued. Placing creatures before the first ones arrive counts as their arrival.
        /// </summary>
        /// <param name="ownSpecies">Designer tool 3: always a species of its own (a new family, or a new branch of its parent's).</param>
        public List<Creature> Place(CreatureForm form, Vector2 pos, int count, bool trialsDone, bool ownSpecies = false)
        {
            if (!forms.Contains(form))
            {
                form.id = _nextFormId++;
                form.name ??= "C" + form.id;
                form.bornYear = _sim.Years;
                forms.Add(form);
                AssignSpecies(form, null, ownSpecies);
                QueueAttacks(form);
                QueueAbilityCard(form);
            }
            var placed = new List<Creature>();
            var w = _sim.world;
            float step = 0.8f * form.Length;   // (designer 2026-12-16: as small as the body)
            for (int k = 0; placed.Count < count && !Full && k < count * 40; k++)
            {
                // A sunflower spiral out from the spot, skipping water, ice and the world's edge.
                float a = k * 2.39996f, d = step * Mathf.Sqrt(k);
                var p = pos + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
                if (!w.InBounds(p)) continue;
                int cell = w.CellOf(p);
                if (cell < 0 || w.blocked[cell]) continue;
                var c = Spawn(p, form.body.cost * 0.6f, form);
                CreatureHistory.Add(c, LifeEvent.Placed, _sim.Day);
                placed.Add(c);
            }
            if (!arrived && placed.Count > 0) arrived = true;
            if (placed.Count > 0)
                _sim.Log($"The player placed {placed.Count} creatures of form {form.name} ({SpeciesOf(form)?.name}) at ({pos.x:0}, {pos.y:0}).");
            return placed;
        }

        /// <summary>Makes a creature look around and decide right now.</summary>
        public void DecideNow(Creature c) => Decide(c);

        /// <summary>A form's senses: from its body and its ability card (worked out again when the card arrives).</summary>
        public SenseProfile SensesOf(CreatureForm f) => f.senses ??= SenseProfile.Compute(f, _sim.settings.creatureSenseRange);

        /// <summary>Mutations apart (through the family tree) within which two forms count as the same kind.</summary>
        public const int KinGenerations = 6;
        readonly Dictionary<long, bool> _related = new Dictionary<long, bool>();

        /// <summary>
        /// Whether two forms are close relatives (a common ancestor within <see cref="KinGenerations"/> mutations in all):
        /// they recognise each other as their own kind, never as threats or prey, and herd together.
        /// </summary>
        public bool Related(CreatureForm a, CreatureForm b)
        {
            if (a == b) return true;
            long key = a.id < b.id ? ((long)a.id << 32) | (uint)b.id : ((long)b.id << 32) | (uint)a.id;
            bool r;
            lock (_related) if (_related.TryGetValue(key, out r)) return r;   // (Phase 32: asked from every core)
            var depth = new Dictionary<CreatureForm, int>();
            int d = 0;
            for (var x = a; x != null && d <= KinGenerations; x = x.parent, d++) depth[x] = d;
            r = false;
            d = 0;
            for (var y = b; y != null && d <= KinGenerations; y = y.parent, d++)
                if (depth.TryGetValue(y, out int da) && da + d <= KinGenerations) { r = true; break; }
            lock (_related) _related[key] = r;
            return r;
        }

        /// <summary>
        /// How far away a creature can be seen (1 = as far as any). Phase 20 (step 195): camouflage is not a gene: a body blends in
        /// when its outer colour (from its outer tissue) looks like the ground it stands on. A close match lets it be seen up to 70%
        /// less far; a colour no closer than half-way to the ground's hides nothing. With skin colour off, nothing hides.
        /// </summary>
        public float Hidden(Creature o)
        {
            if (!_sim.settings.skinColour) return 1f;
            return 1f - 0.7f * Mathf.Clamp01((SkinMatch(o) - 0.5f) / 0.5f);
        }

        /// <summary>How well a creature's skin matches the ground under it (1 = the same colour).</summary>
        public float SkinMatch(Creature o)
        {
            var w = _sim.world;
            int cell = w.CellOf(o.pos);
            if (cell < 0) return 1f;
            return GroundLook.Match(o.form.OuterColour, w.GroundTone(cell, _sim.Day));
        }

        /// <summary>How empty a nutrient store is, 0 (full) .. 1 (empty). 0 when nutrition is off.</summary>
        float Need(Creature c, Organism.Nutrient n)
        {
            if (c.stores == null || c.form.storeCapacity == null || !_sim.settings.creatureNutrition) return 0f;
            int i = CreatureNutrition.IndexOf(n);
            return i < 0 ? 0f : 1f - Mathf.Clamp01(c.stores[i] / c.form.storeCapacity[i]);
        }

        /// <summary>0 (driest soil in the world) .. 1 (wettest).</summary>
        float Wetness(Vector2 p)
        {
            var w = _sim.world;
            int cell = w.CellOf(p);
            if (cell < 0) return 0f;
            if (w.waterDistance[cell] <= w.cellSize * 1.5f) return 1f;
            return Mathf.InverseLerp(_sim.settings.waterRange.x, _sim.settings.waterRange.y, w.water[cell]);
        }

        /// <summary>The direction (of 8, a few metres out) where the ground is wettest.</summary>
        float WetterHeading(Creature c)
        {
            // Open water it can see: walk straight to the nearest.
            var w = _sim.world;
            int cell = w.CellOf(c.pos);
            if (cell >= 0 && w.waterDistance[cell] <= SenseRange(c.form.body) * c.fx.sight) return w.HeadingToWater(c.pos, c.heading);
            float best = c.heading, bestWet = -1f;
            float d = Mathf.Max(3f, c.form.Length * 2f);
            for (int k = 0; k < 8; k++)
            {
                float h = k * 45f + (_sim.settings.decideOnAllCores ? DecideRand(c, -15f, 15f) : Rand(-15f, 15f));
                float wet = Wetness(c.pos + Dir(h) * d);
                if (wet > bestWet) { bestWet = wet; best = h; }
            }
            return best;
        }

        /// <summary>True at the edge of open water (a pond, river or the sea), where it can drink properly.</summary>
        bool NearWater(Vector2 p)
        {
            var w = _sim.world;
            int cell = w.CellOf(p);
            return cell >= 0 && w.waterDistance[cell] <= w.cellSize * 1.5f;
        }

        /// <summary>
        /// Body temperature = air + the heat its own metabolism keeps in (big, well-insulated bodies run warmer).
        /// Outside its comfortable range (colder than <see cref="SimSettings.creatureColdLimit"/> or hotter than
        /// <see cref="SimSettings.creatureHeatLimit"/>) it takes no damage (2026-12-07): it loses energy instead, faster and
        /// faster the further out it is. Each <see cref="SimSettings.creatureTemperatureCostDegrees"/> degrees out costs its own
        /// upkeep again, growing with the square (x + x²): 1 step out costs 2× its upkeep extra, 2 steps 6×, 3 steps 12×.
        /// Running out of energy is what kills it. <paramref name="cold"/> / <paramref name="heat"/>: the energy lost this step.
        /// </summary>
        /// <summary>Most energy a day, × its upkeep, whose heat warms a cold body (more is still spent, but lost).</summary>
        const float MaxShiver = 1.5f;

        /// <summary>Four points of the daily cycle (sine of the hour): hottest, mean, coldest, mean.</summary>
        static readonly float[] DayPhases = { 1f, 0f, -1f, 0f };

        void Thermoregulate(Creature c, float days, out float cold, out float heat)
        {
            var s = _sim.settings;
            var w = _sim.world;
            var f = c.form;
            cold = heat = 0f;
            c.pace = 1f;
            int cell = w.CellOf(c.pos);
            float air = InCave(c) ? w.TemperatureAt(Pos3(c), _sim.Day) : cell >= 0 ? w.Temperature(cell, _sim.Day) : s.flatWorldTemperature;   // a cave keeps its year-round mean
            // Phase 21 (step 197): a swimming body is in the water: steady through the day, and drifting to 4 C the deeper it swims.
            bool inWater = !InCave(c) && cell >= 0 && w.openWater[cell] && c.moveMode == MoveMode.Swimming;
            if (inWater)
            {
                var card = f.ability;
                float depth = card != null && card.swimSubmerged > card.swimSurface ? 0.5f * w.WaterDepth(cell) : 0f;
                air = w.WaterTemperature(cell, depth, _sim.Day);
            }
            float warmth = f.Warmth(s);
            float body = air + warmth;
            // The day swings around its mean (hotter by day, colder by night; a cave keeps its steady air). The cost grows
            // faster than the gap, so the day is costed at four points of its cycle: the hottest, the coldest and twice the mean.
            // That is the same however long the step is.
            float swing = InCave(c) || inWater ? 0f : s.dailyTemperatureSwing;
            var tcard = s.temperatureTrials ? f.TemperatureOf(s) : null;
            float coldCost = 0f, heatCost = 0f;
            if (s.coreTemperature > 0f && (Evolution.World.EvolvingBiomes.Is(s.biome) || s.OwnBiome(s.biome) != null))   // (the evolving biomes: every world of the game; the plain landscape keeps the old range)
            {
                // Designer 2026-12-11/14: every core aims for the same temperature. Heat flows between core and air at the body's
                // conductance (its surface over how well its layers insulate: surface over mass, since its upkeep goes with its mass).
                // Its upkeep is heat that warms it. Short of heat, the gap costs energy; with heat to spare, it gives off water from its
                // stores to shed it (only once its water runs out does the rest cost energy). Its mass soaks up the day's swing: the
                // bigger it is for its heat flow, the less of the swing reaches its core.
                float made = f.body.energyUpkeep * UpkeepShare(c);                                  // energy a day its upkeep turns to heat
                // Energy a day per degree: its upkeep over its warmth (the degrees its own heat keeps it above the air, from its tissues: surface
                // over insulation, on the game's scale where the default body runs creatureWarmth degrees warm); surface: mass^(2/3).
                float g = Mathf.Max(1e-6f, f.body.energyUpkeep / Mathf.Max(1e-3f, f.Warmth(s)) * Toughness(c));
                float capacity = s.heatCapacityPerKg * f.body.mass * Mathf.Max(0.05f, c.growth); // energy per degree
                float tau = capacity / g;                                                           // days for its core to follow the air
                float felt = swing / Mathf.Sqrt(1f + 4f * Mathf.PI * Mathf.PI * tau * tau);        // the part of the day's swing that reaches it
                int wi = CreatureNutrition.WaterIndex;
                float paceSum = 0f, coreSum = 0f;
                foreach (float phase in DayPhases)
                {
                    float a = air + felt * phase;
                    float net = made - g * (s.coreTemperature - a);                                 // heat a day it must shed (+) or is short of (-)
                    if (net < 0f && s.coldBlooded)
                    {
                        // Designer 2026-12-17: cold-blooded, it does not burn energy to keep warm: its core settles where its own heat
                        // balances what it loses (the air plus made over its conductance), and its life runs slower the colder that is.
                        float core = a + made / g;
                        paceSum += Mathf.Pow(2f, (core - s.coreTemperature) / Mathf.Max(0.1f, s.coldPaceDegrees));
                        coreSum += core;
                        continue;
                    }
                    paceSum += 1f; coreSum += s.coreTemperature;
                    if (net < 0f) { coldCost += 0.25f * days * -net; continue; }
                    float shed = 0.25f * days * net;
                    if (s.creatureNutrition && c.stores != null && wi >= 0 && s.evaporationEnergyPerKg > 0f)
                    {
                        float water = Mathf.Min(c.stores[wi], shed / s.evaporationEnergyPerKg);
                        c.stores[wi] -= water;
                        waterShed += water;
                        shed -= water * s.evaporationEnergyPerKg;
                    }
                    if (shed > 0f) heatCost += shed;
                }
                body = s.coreTemperature;
                if (s.coldBlooded) { c.pace = paceSum / DayPhases.Length; body = coreSum / DayPhases.Length; }
            }
            else
            foreach (float phase in DayPhases)
            {
                float t = body + swing * phase;
                float below = s.creatureColdLimit - t, above = t - s.creatureHeatLimit;   // (designer 2026-12-11: one core temperature for every body)
                float x = Mathf.Max(below, above) / Mathf.Max(0.1f, s.creatureTemperatureCostDegrees);
                if (x <= 0f) continue;
                // Phase 25 (step 222): its own curve from its temperature trial (the old rule is the default body's curve).
                float cost = s.temperatureTrials
                    ? 0.25f * c.growth * days * (below > 0f ? tcard.ColdLoss(below) : tcard.HotLoss(above))
                    : 0.25f * f.body.energyUpkeep * c.growth * (x + x * x) * days;
                if (below > 0f) coldCost += cost; else heatCost += cost;
            }
            if (coldCost + heatCost > 0f)
            {
                float lost = coldCost + heatCost;
                c.energy -= lost;
                heat = heatCost; cold = coldCost;
                if (coldCost > 0f && body < s.creatureColdLimit)
                {
                    // The energy it burns against the cold warms it (as shivering did), up to MaxShiver × its upkeep a day:
                    // just outside the range it feels fine, far outside it still feels cold (what its brain reads as warmth).
                    float perEnergy = warmth / Mathf.Max(1e-3f, f.body.energyUpkeep);
                    body = Mathf.Min(s.creatureColdLimit, body + Mathf.Min(coldCost / Mathf.Max(1e-6f, days * c.growth), MaxShiver * f.body.energyUpkeep) * perEnergy);
                }
            }
            c.bodyTemperature = body;
        }

        /// <summary>A dead creature becomes a carcass where it lies; as it rots its body's and stores' nutrients return to the ground.</summary>
        Carcass Rot(Creature c)
        {
            var content = c.form.soilContent;
            if (content == null) return null;
            var kg = (float[])content.Clone();
            for (int k = 0; k < kg.Length; k++) kg[k] *= c.growth;
            if (c.stores != null)
                for (int k = 0; k < kg.Length; k++)
                {
                    int i = System.Array.IndexOf(CreatureNutrition.Tracked, Soil.Nutrients[k]);
                    if (i >= 0) kg[k] += Mathf.Max(0f, c.stores[i]);
                }
            return _sim.CreatureDied(c, kg);   // a carcass first (meat for others), rotting into the ground over the next weeks
        }

        // ---------- Carcasses and the diet ----------


        /// <summary>Counts what it ate, for itself and for its form (the HUD's diet breakdown).</summary>
        static void Ate(Creature c, FoodKind kind, float kg)
        {
            c.dietKg[(int)kind] += kg;
            if (kg > 0f) c.ateAtAge = c.age;   // (designer 2026-12-15: when it last ate, for its brain)
            c.form.dietKg[(int)kind] += kg;
        }

        /// <summary>Thorns wound the mouth of a creature biting bark (a harder intake tissue suffers less).</summary>
        void Thorns(Creature c, float thorns, float kg)
        {
            if (thorns <= 0f || kg <= 0f || c.dead) return;
            var p = c.form.damage;
            if (c.wounds == null || c.wounds.Length != p.parts.Length) c.wounds = new float[p.parts.Length];
            float dmg = _sim.settings.thornDamagePerKg * thorns * kg * Mathf.Clamp(3f / Mathf.Max(0.1f, c.form.body.intakeHardness), 0.3f, 2f);
            c.wounds[p.segments - 1] += dmg;
            thornDamage += dmg;
            AfterWounds(c);
            string fatal = Wounds.Fatal(p, c.wounds);
            if (fatal != null) { c.dead = true; c.deathCause = "Thorns"; }
        }

        /// <summary>
        /// How far it looks for food (carcasses): as far as it can see (only what it runs into in the dark), but no further than it can crawl in about 10 days
        /// (creatures crawl only a metre or two a day; a long trip to food that may be gone on arrival is a waste of a life).
        /// </summary>
        float FoodReach(Creature c, bool dark) =>
            Mathf.Min(dark ? 0.5f * c.form.Length + 1f : SenseRange(c.form.body) * c.fx.sight, Mathf.Max(2f, c.form.SpeedPerDay(_sim.settings.crawlSecondsPerDay, c.Wounded) * c.fx.speed * 10f));

        static readonly float[] SteerAngles = { 35f, -35f, 70f, -70f, 105f, -105f };

        static Vector2 Rotate(Vector2 v, float degrees)
        {
            float a = -degrees * Mathf.Deg2Rad;   // positive = clockwise, like headings
            float cs = Mathf.Cos(a), sn = Mathf.Sin(a);
            return new Vector2(v.x * cs - v.y * sn, v.x * sn + v.y * cs);
        }

        static Vector2 Dir(float headingDeg)
        {
            float a = headingDeg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a), Mathf.Cos(a));
        }
    }
}
