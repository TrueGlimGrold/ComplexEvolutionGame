using System;
using UnityEngine;

namespace Evolution.Sim
{
    [Serializable]
    public class SimSettings
    {
        [Header("World")]
        [Tooltip("Side length of the square world, in cells.")]
        [Range(20, 1024)] public int worldCells = 64;
        [Min(0.25f)] public float cellSize = 1f;
        [Tooltip("Days simulated per tick.")]
        [Range(1, 30)] public float dt = 10f;
        [Tooltip("Water the soil supplies per m^2 per day (dry .. wet areas).")]
        public Vector2 waterRange = new Vector2(1.5f, 5.5f);
        [Tooltip("Strength of the poisoned/salty soil patches.")]
        [Range(0, 1)] public float toxicPatchStrength = 1f;

        [Header("Environment")]
        [Tooltip("Build the world with the procedural generator (hills, ponds, rivers, rock with nutrients, a climate). Off = the old flat noise world.")]
        public bool useGeneratedWorld = true;
        [Tooltip("Name of a saved biome (Biomes folder) to generate the world from. Empty = a small temperate landscape.")]
        public string biome = "";
        /// <summary>Tests and tools: generate the world from these settings instead of the biome (not saved).</summary>
        [System.NonSerialized] public Evolution.World.WorldSettings worldOverride;
        /// <summary>Biomes kept in a loaded save: used instead of the biome files, so the world comes back the same (not saved here).</summary>
        [System.NonSerialized] public System.Collections.Generic.Dictionary<string, Evolution.World.WorldSettings> embeddedBiomes;
        [Tooltip("Designer tool 3: a world painted from biomes, region by region (borders blended). Empty or one biome: the biome above.")]
        public Evolution.World.RegionMap regions;
        [Tooltip("Phase 22: run a painted world as biome tiles (one small piece of each biome is simulated and shown on all its squares).")]
        public bool biomeTiles;
        /// <summary>Phase 22: the ground of a biome tile, cut from its biome's world (set by <see cref="TiledWorld"/>; not saved).</summary>
        [System.NonSerialized] public Evolution.World.WorldMap mapOverride;
        [Tooltip("Plant the rooted founders when the world starts (off for biome tiles that start empty and wait for immigrants).")]
        public bool plantFounders = true;
        [Tooltip("Biome tiles (Phase 22): bodies a tile holds per painted square of 8 x 8 cells. Worked out when tiles are made, from maxCreatures over worldCells (the whole world's density).")]
        [Range(2, 200)] public int bodiesPerSquare = 33;
        [Tooltip("Step 207g: a tile steady for tileStableYears sleeps (its calendar skips ahead) until a body arrives or a new form would come up.")]
        public bool tileFastForward = true;
        [Range(2, 50)] public int tileStableYears = 5;
        [Tooltip("Step 207f: awake tiles run their day at once, one per processor core.")]
        public bool tilesParallel = true;
        [Tooltip("Phase 31: each kind of ground's tile keeps its smaller rungs on chunks of their own, standing on the tile as copies.")]
        public bool scaleLadder = true;
        [Tooltip("Phase 31 (step 264): the old caps on bodies (maxCreatures, the birth waiting list, bodies per square). Off: crowding comes only from food, room and upkeep.")]
        public bool populationCaps = false;   // (designer: never cap bodies; the ladder keeps each species to 20 simulated bodies per piece)
        [Tooltip("Phase 31 (step 263): a birth on a tile stands for every birth of the ground the tile stands for, so mutants come at the whole population's rate.")]
        public bool wholePopulationMutants = false;   // (designer 2026-12-14: a chunk is run once, as itself; its births mutate at the ordinary rate)
        [Tooltip("Phase 31 (step 259): each biome gets a tile for each kind of ground it has enough of (off: one tile per 4 squares, as before).")]
        public bool tilesByGround = false;
        [Tooltip("Phase 32 (step 266): bodies decide on all processor cores (the same results on any number of cores).")]
        public bool decideOnAllCores = true;
        [Tooltip("Designer 2026-12-14: every biome is a shifting biome: each tries a small change for 20 years and keeps it if its diversity (species, counted by how different they are) rose more than the other biomes' did, otherwise goes back. Off: the hardening biomes and one Shifting biome.")]
        public bool allShifting = true;
        [Tooltip("Designer 2026-12-18: a world of favourite biomes is judged together: a biome keeps a change only if its part of the whole world's diversity rose (its species, each counted by how unlike it is to every other species in every biome), so the favourites grow apart. Each kept change is a new version of that biome; no save is written over.")]
        public bool judgeAcrossBiomes = false;
        [Tooltip("Designer 2026-12-14: a species with more than 20 bodies on a piece of the ladder moves down a scale at once (20 go on, the rest are the squares' state).")]
        public bool crowdDown = true;
        [Tooltip("Designer 2026-12-14: bodies take up ground: a birth needs a free spot for its grown footprint near its parent, or it fails.")]
        public bool bodiesTakeGround = true;
        [Tooltip("Designer 2026-12-14: what the smaller scales' bodies do (soil taken, light taken, bites) is handed up to the bigger scale each pass.")]
        public bool handUp = true;
        [Tooltip("Designer 2026-12-16: one soil per ladder. A chunk's soil is as drawn down as its tile's, and what its bodies take from it and give back comes off (or onto) the tile's soil.")]
        public bool oneSoil = true;
        [Tooltip("Designer 2026-12-15: each pass, bodies of the bigger scales are drawn into each smaller one as stand-ins (by how many stand on that much ground above): they take turns but never age, grow or breed, and what the small bodies do to them (bites, kills) and what they get there (food digested) is handed up to the bodies they stand for.")]
        public bool standIns = true;
        [Tooltip("Designer 2026-12-15: each smaller scale runs for turns, not time: each day of the world, a chunk runs the share of a day that its longest life is of the longest life on its ladder, so every scale takes about the same turns (and lifetimes) per pass. What it hands up is per day, so it stays the same kind of number.")]
        public bool rungsByTurns = true;
        [Tooltip("Designer 2026-12-17: the evolution scene's ladder runs one layer at a time: each layer (its 4 chunks) runs a turn as long as layerTurnLives of its longest-lived body's lives, up to layerTurnYears, smallest first, then the top; the other layers are kept as seeds (their ground from its map seed, their bodies and forms as a compact record) until their turn. What a layer did is handed to the others between turns (what is taken from a layer is capped by its standing food and its regrowth).")]
        public bool layerTurns = true;
        [Range(1f, 100f)] public float layerTurnLives = 1f;   // (2026-12-18: turns of one life, up to a year, in rotation: the same time for every layer, and a species sent down runs within the year)
        [Range(0.1f, 50f)] public float layerTurnYears = 1f;
        [Tooltip("Designer 2026-12-15: a biome whose rooted bodies are all grazed away goes back to its last good point (saved every 10 years), with its grazers a step slower each time, until a run where both last.")]
        public bool rewindGrazedBare = false;   // (designer 2026-12-15: a tuning aid only, never part of the game)
        [Tooltip("Designer 2026-12-15, tuned: the moving founder of a world is blended this share toward the rooted founder (0.6: the least where grazers and plants both last in the evolving biomes).")]
        [Range(0f, 1f)] public float moverBlend = 0f;   // (0 since 2026-12-15: the blend made a 118 kg protein-needing body, not one between the founders; replaced by moverSize)
        [Tooltip("Designer 2026-12-15: the first grazers are this share of the original moving founder's length (its mass goes as the cube): small enough to sit low on the ladder and not graze bare the plants around them.")]
        [Range(0.05f, 1f)] public float moverSize = 0.25f;
        [Tooltip("Designer 2026-12-12: event time: every body acts at a pace set by its lifespan (this many events per life), and each scale of the ladder steps as finely as its shortest-lived body needs. Off: every body daily (slower ones less often by speed).")]
        public bool eventTime = true;
        [Range(50, 5000)] public int eventsPerLife = 1000;   // (designer 2026-12-15: kept at 1000, but a body also gets a turn when something happens to it: see Creature.woken)
        [Tooltip("Phase 32 (step 267): how many trials run at once in one shared physics world (0 or 1: one at a time). The same trials give the same cards every time, but not exactly the cards they get one at a time.")]
        [Range(0, 8)] public int trialsTogether = 4;   // (designer 2026-12-11: trials share one physics world)
        [Tooltip("Step 229c: every trial runs again on each body's wounded body, and a body 50% or more of the way to dead goes by that wounded card.")]
        public bool woundedCards = true;
        [Tooltip("Phase 31 (step 260): days each biome runs in its turn; every biome's turn is as long. 1: the biomes take one day each in turn.")]
        [Range(1f, 360f)] public float biomeTurnDays = 1f;
        [Tooltip("Phase 31 (step 260): a biome waiting for its turn is kept as text (its bodies and chunks), to hold big worlds in memory.")]
        public bool biomesAsText = false;
        [Tooltip("Phase 23: evolving biomes on a world run as tiles harden (or, Shifting, change) when their time comes.")]
        public bool evolvingBiomes = true;
        /// <summary>Designer 2026-12-16: the biomes of the player's own in this world (the evolution scene's one, or the saved ones painted in
        /// the world scene), each by its key (<see cref="BiomeLevel.biome"/>).</summary>
        public System.Collections.Generic.List<Evolution.World.BiomeLevel> ownBiomes = new System.Collections.Generic.List<Evolution.World.BiomeLevel>();

        public Evolution.World.BiomeLevel OwnBiome(string biome) => string.IsNullOrEmpty(biome) || ownBiomes == null ? null : ownBiomes.Find(l => l != null && l.biome == biome);
        [Tooltip("Step 210 (Phase 31, step 261): years a hardening biome must hold 20 bodies of one species on one of its chunks before one of its conditions gets 10% harsher.")]
        [Range(2f, 200f)] public float hardenSteadyYears = 20f;
        [Tooltip("Step 213c: years Shifting lives with a change before it is judged.")]
        [Range(1f, 200f)] public float shiftTrialYears = 20f;
        [Tooltip("Step 212: every new level of a biome is kept as a save of its own (Saves/Levels).")]
        public bool keepBiomeLevels = true;
        [Tooltip("Biome tiles: each body's daily chance of sending a young copy to another biome's tile (a quarter of it is used, as the designer set; lineages of the same biome trade a tenth as often).")]
        [Range(0f, 0.05f)] public float tileImmigrationPerBodyPerDay = 0.002f;
        [Tooltip("Biome tiles: a moving body's daily chance of visiting another biome's tile, and how many days it stays.")]
        [Range(0f, 0.05f)] public float tileVisitPerDay = 0.0005f;
        public float tileVisitDays = 10f;
        [Tooltip("The kinds of cave this world draws from (taken from the cave-kind library when a new world begins, and kept in its save). Empty = the built-in kinds.")]
        public System.Collections.Generic.List<Evolution.World.CaveKind> caveKinds = new System.Collections.Generic.List<Evolution.World.CaveKind>();
        [Tooltip("Latitude in degrees: sets how high the sun climbs and how much day length and sunlight change with the seasons.")]
        [Range(0f, 75f)] public float latitude = 40f;
        [Tooltip("Slopes facing the sun get more light, slopes facing away get less.")]
        public bool slopeLight = true;
        [Tooltip("How far the seasons move the temperature above and below the yearly mean, C.")]
        [Range(0f, 30f)] public float seasonTemperatureSwing = 9f;
        [Tooltip("Day/night temperature swing, C: this much hotter at the hottest hour and colder at the coldest. Bodies pay for both ends of the day, so a bigger swing costs more even with the same mean.")]
        [Range(0f, 20f)] public float dailyTemperatureSwing = 10f;
        [Tooltip("Temperature everywhere when the generated world is off, C.")]
        public float flatWorldTemperature = 15f;

        [Header("Climate shift (world setup)")]
        [Tooltip("Added to the temperature everywhere, C (warmer or colder world).")]
        [Range(-25f, 25f)] public float temperatureOffset = 0f;
        [Tooltip("Multiplies the water the ground gets (rain): below 1 a drier world, above 1 a wetter one.")]
        [Range(0.1f, 3f)] public float rainfallFactor = 1f;
        [Tooltip("The most of a living body's mass one eater can take in a day (step 190): a body survives being grazed and heals between meals.")]
        [Range(0.005f, 0.5f)] public float livingBitePerDay = 0.1f;
        [Tooltip("Extra health from being rooted: a body's health against grazing and blows is multiplied by 1 + this times the share of it in the ground (designer, 2026-12-08: rooted bodies naturally get much more health; tuned for balance).")]
        [Range(0f, 500f)] public float rootedHealthScale = 20f;
        [Tooltip("How much the rain moves with the seasons: 0.3 = 30% more in midwinter and 30% less in midsummer (the yearly total stays the same).")]
        [Range(0f, 1f)] public float rainSeasonSwing = 0.3f;
        [Tooltip("Multiplies the sunlight everywhere (cloudier or clearer skies).")]
        [Range(0.3f, 2f)] public float sunlightFactor = 1f;
        /// <summary>Step 245: how fast the soil's nutrients come back (weathering), × the world's own rate. A live slider.</summary>
        [Range(0f, 3f)] public float soilNutrientFactor = 1f;

        [Header("Tree nutrients and decomposition")]
        [Tooltip("Trees take nitrogen, phosphorus, potassium and calcium from the ground under their roots; short supply slows their growth.")]
        public bool soilNutrients = true;
        [Tooltip("How much the rooted founder takes per year from each m^2 around it, as a fraction of a rich-soil pool. " +
                 "Bodies whose tissues use more of a nutrient take more of it.")]
        [Range(0f, 2f)] public float soilDraw = 0.1f;
        [Tooltip("Share of what a rooted body takes from the soil that goes back to it as it sheds tissue (around the body).")]
        [Range(0f, 1f)] public float litterReturn = 0.6f;
        [Tooltip("Most of a cell's pool that rooted bodies can take in one day.")]
        [Range(0.05f, 1f)] public float maxPoolTakePerTick = 0.5f;
        [Tooltip("Dead bodies rot and return their nutrients to the ground.")]
        public bool decomposition = true;
        [Tooltip("Share of a dead body's nutrients that returns to the ground.")]
        [Range(0f, 1f)] public float decompositionShare = 0.8f;

        [Header("Temperature")]
        [Tooltip("Temperature affects bodies: body heat, and the energy lost when too hot or too cold.")]
        public bool temperatureEffects = true;
        [Tooltip("Scales a creature's body heat: a default creature runs about this many degrees above the air (big, well-insulated bodies more).")]
        public float creatureWarmth = 12f;
        [Tooltip("A creature's body colder than this (C) loses extra energy, faster the colder it is (it takes no damage from cold).")]
        public float creatureColdLimit = 8f;
        [Tooltip("A creature's body hotter than this (C) loses extra energy, faster the hotter it is (it takes no damage from heat).")]
        public float creatureHeatLimit = 42f;
        [Tooltip("Designer 2026-12-11: every body's core aims for this temperature (C): each degree its body (the air plus the heat its tissues keep in) is below or above it costs energy at the rate its temperature trial measured. 0: the old comfortable range (creatureColdLimit to creatureHeatLimit).")]
        public float coreTemperature = 37f;
        [Tooltip("Designer 2026-12-17: every body is cold-blooded: short of heat, its core is colder than coreTemperature and it lives slower (moves, eats, spends and grows slower) instead of burning energy to keep warm.")]
        public bool coldBlooded = false;
        [Tooltip("Cold-blooded: degrees below the core temperature at which a body runs at half pace (it halves again every as many degrees).")]
        [Range(2f, 30f)] public float coldPaceDegrees = 10f;
        [Tooltip("Energy (game units, close to MJ) a kg of a body takes to warm one degree (water: 0.0042).")]
        public float heatCapacityPerKg = 0.0035f;
        [Tooltip("Energy (game units, close to MJ) a kg of water carries off as it is given off to cool a body (water: 2.4).")]
        public float evaporationEnergyPerKg = 2.4f;
        [Tooltip("Too hot or too cold (2026-12-07): every this many degrees outside the comfortable range costs its upkeep again, growing with the square (x + x²), so the loss climbs quickly. 12 matches the old cost of shivering just outside the range (a default body runs 12 °C above the air).")]
        public float creatureTemperatureCostDegrees = 12f;
        [Tooltip("Phase 25: each body pays its own temperature curve from its temperature trial (off: every body pays the default body's curve).")]
        public bool temperatureTrials = true;
        [Tooltip("Phase 26 (step 227a): grip trials. An eater that holds harder than a body is anchored in the ground can reach its buried part; a body held harder than it can pull can't run from an encounter.")]
        public bool gripTrials = true;
        [Tooltip("Phase 26 (step 227b): wind across this world or tile (m/s; set by its biome). A still body the wind pushes harder than it is anchored can't settle there; a moving one is slowed by the share of its strength the wind takes.")]
        public float windSpeed = 0f;
        public bool windTrials = true;
        [Tooltip("Phase 27 (step 234): a body walking onto a still one heavier than its crush mass crushes it (a blunt blow from the extra weight).")]
        public bool trampling = true;
        [Tooltip("Phase 25: a body's temperature losses stay within this many times the default body's, either way (a body burns or sheds heat only so fast).")]
        [Range(1f, 100f)] public float temperatureLossRange = 4f;

        [Header("Founders")]
        [Tooltip("Groups of the rooted founder planted at the start (step 187).")]
        [Range(0, 12)] public int founderGroups = 6;
        [Tooltip("Rooted founders in each group.")]
        [Range(1, 20)] public int foundersPerGroup = 5;

        [Header("Energy")]
        [Tooltip("Scales the energy every body gets from the light it absorbs.")]
        public float lightEnergy = 0.8f;

        [Header("Creatures")]
        [Tooltip("Year the moving founders arrive (lets the rooted bodies spread first).")]
        public float creatureArrivalYear = 15f;
        [Tooltip("...and only once at least this many bodies are alive (a harsh world can take longer).")]
        [Min(0)] public int creatureArrivalMinBodies = 150;
        [Range(0, 50)] public int initialCreatures = 20;
        [Tooltip("If every body that eats (or every body that catches light) dies out, its founders come back this many years later (0 = never).")]
        [Range(0f, 100f)] public float creatureReturnYears = 10f;
        [Tooltip("Most bodies alive at once (rooted and moving together).")]
        [Range(1, 20000)] public int maxCreatures = 1500;
        [Tooltip("Births that wait for room while the world is full (0 = they are lost). A new birth takes a random place in the list, so every birth has the same chance of getting in.")]
        [Range(0, 20000)] public int birthWaitingList = 300;
        [Tooltip("Days a birth can wait for room before it is dropped.")]
        [Range(1f, 360f)] public float birthWaitDays = 60f;
        [Tooltip("How far bodies can smell, metres (scaled by the gut's smell/taste senses).")]
        public float creatureSenseRange = 14f;
        [Tooltip("Days a body eats from one meal before moving on.")]
        public float creatureForageDays = 6f;

        [Header("Food: carcasses, balanced diet")]
        [Tooltip("Dead creatures stay as carcasses (meat) for a while before they rot into the ground.")]
        public bool carcasses = true;
        [Tooltip("Days a carcass lasts (it shrinks as it rots).")]
        [Range(1f, 120f)] public float carcassDays = 30f;
        [Tooltip("Below this fill (fraction) of its scarcest nutrient store, a creature heals and reproduces more slowly.")]
        [Range(0f, 1f)] public float dietComfortFill = 0.2f;

        [Header("Creature evolution and gait races")]
        [Tooltip("Turns gait-race speed (m/s) into simulation speed: seconds per day a creature spends actually crawling " +
                 "(it rests and digests the rest of the day). Keeps creatures on the same scale as the forest.")]
        public float crawlSecondsPerDay = 15f;
        [Tooltip("Energy a creature spends per kilojoule of muscle work its walk needed in the gait race (fast, flailing walks cost more per metre).")]
        public float energyPerMuscleKJ = 0.4f;
        [Tooltip("Chance that a baby creature's body mutates (a new form, which runs its own gait race).")]
        [Range(0, 1)] public float creatureMutationChance = 0.1f;
        [Range(0.01f, 1f)] public float creatureMutationStrength = 0.25f;
        /// <summary>Step 245: how often a mutation adds sections, against the other kinds of change (each of them counts 1). A live slider.</summary>
        [Range(0f, 2f)] public float addSectionWeight = 0.2f;
        /// <summary>Step 245: × the energy every body spends moving a metre. A live slider.</summary>
        [Range(0.1f, 5f)] public float moveCostFactor = 1f;
        [Tooltip("The outer colour is an evolvable trait (roadmap step 122; Phase 20: the outer tissue's colour, the only colour that evolves), and a body blends in when that colour matches the ground it stands on (snow, sand, grass, soil). Off: nothing blends in.")]
        public bool skinColour = true;
        [Tooltip("Chance per year that each living creature form races again, to see if a better walk exists for the same body.")]
        [Range(0, 1)] public float gaitRelearnChance = 0.1f;

        [Header("Background trials")]
        [Tooltip("Physics steps of queued trials (gait races) run per simulated day. One race is 1000 steps.")]
        [Range(1, 2000)] public int trialStepsPerDay = 100;
        [Tooltip("In play mode, at most this many milliseconds per frame are spent on trials, so the simulation never stutters.")]
        [Range(0.5f, 30f)] public float trialMsPerFrame = 4f;
        [Tooltip("Phase 15: every new creature body also runs the universal trial suite (run, climb, cling, swim, fly, jump, " +
                 "carry, fall, righting, senses, attacks) and gets an ability card. Phase 16: movement reads the card (swimming, " +
                 "flying, climbing, jumping, falls); without a card (or with this off) a body can only walk and wade. " +
                 "Cards run in their own queue, after the gait races, with what is left of the trial time.")]
        public bool abilityCards = true;
        [Tooltip("Step 250: a new body nearly identical to one already measured (numbers within about 5%), or the same shape at another size, takes that ability card scaled to its mass instead of running its trials.")]
        public bool nearCardSharing = true;

        [Header("Behaviour towards other creatures")]
        [Tooltip("Creatures notice each other (sight, hearing, smell, touch) and can flee, stand their ground, hunt, rest and herd.")]
        public bool creatureBehaviour = true;
        [Tooltip("Step 172: creatures notice cave mouths and go into caves to warm up or cool down. Off by default: caves now have food (the film on cave floors), but 150-year runs with this on lost creatures (seed 3 died out; creatures went in and out tens of thousands of times). On again once that is fixed.")]
        public bool creatureCaves = false;
        [Tooltip("A hunter that reaches its prey attacks it (combat resolver); the winner eats the loser. Off: hunts end without a fight.")]
        public bool creatureAttacks = true;
        [Tooltip("Health lost per kg of fully poisonous food (a creature's skin toxin, a tree's leaf toxin), less the eater's gut poison resistance.")]
        [Range(0f, 0.05f)] public float poisonPerKg = 0.004f;
        [Tooltip("Damage to the mouth per kg of bark bitten off a fully thorny tree (J).")]
        [Range(0f, 20f)] public float thornDamagePerKg = 4f;
        [Tooltip("A creature that finds an unrelated one eating at its tree chases it off if it expects to win a fight (above this chance), and gives way below 1 minus it.")]
        [Range(0.5f, 1f)] public float chaseOffOdds = 0.65f;
        [Tooltip("Speed while fleeing, compared to walking (it pays for the extra distance as usual).")]
        [Range(1f, 3f)] public float fleeSpeedMultiplier = 1.5f;
        [Tooltip("Days a flight, stand-off or hunt lasts at most before the creature thinks again.")]
        [Range(0.1f, 5f)] public float behaviourDays = 1f;
        [Tooltip("Upkeep while resting, compared to being active (resting is the lowest-upkeep activity).")]
        [Range(0.3f, 1f)] public float restUpkeep = 0.8f;
        [Tooltip("Step 213b: a brain can choose to go dormant.")]
        public bool dormancy = true;
        [Tooltip("Step 213b: share of its upkeep a dormant body spends.")]
        [Range(0.01f, 1f)] public float dormantUpkeep = 0.1f;
        [Tooltip("Resting heals wounds this many times faster.")]
        [Range(1f, 10f)] public float restHealMultiplier = 3f;

        [Header("Reproduction and species")]
        [Tooltip("A form further than this from its species' type form (roughly the number of mutations between them) starts a new species. " +
                 "Reproduction is asexual (Phase 16): one offspring at a time, a copy of the parent, sometimes mutated.")]
        [Range(1f, 40f)] public float speciesDistance = 12f;
        [Tooltip("Creatures are born small and grow (baby, juvenile, adult, elder). Off: babies are born full-size, as before.")]
        public bool creatureLifeStages = true;
        [Tooltip("Fraction of its lifespan a creature takes to grow up (it only breeds once grown).")]
        [Range(0.02f, 0.5f)] public float maturityFraction = 0.15f;
        [Tooltip("Fraction of its lifespan after which it is an elder: it slows down and weakens towards the end.")]
        [Range(0.5f, 1f)] public float elderFraction = 0.8f;

        [Header("Combat (attacks between creatures come in a later phase)")]
        [Tooltip("Every new body form runs an attack trial (its best strike with the mouth and each weapon), in the background.")]
        public bool attackTrials = true;
        [Tooltip("Share of a damaged part's hit points that heal per day (while the creature can pay for it).")]
        [Range(0f, 0.5f)] public float healFractionPerDay = 0.05f;
        [Tooltip("Energy per hit point healed.")]
        [Range(0f, 2f)] public float healEnergyPerHp = 0.1f;
        [Tooltip("kg of nitrogen per hit point healed (new cells are built from it; 2026-12-07, was protein).")]
        [Range(0f, 0.01f)] public float healNitrogenPerHp = 0.00024f;

        [Header("Being different pays (step 213a)")]
        [Tooltip("A body's upkeep rises with how many bodies like it are near it, and falls when it is unlike everything around it.")]
        public bool differencePays = true;
        [Tooltip("How far around a body its neighbours count (m).")]
        [Range(1f, 20f)] public float similarRadius = 4f;
        [Tooltip("Upkeep factor of a body with nothing like it nearby.")]
        [Range(0.1f, 1f)] public float upkeepAlone = 0.5f;
        [Tooltip("Upkeep factor added by each body like it nearby (a half-alike body adds half).")]
        [Range(0f, 1f)] public float upkeepPerSimilar = 0.05f;
        [Range(1f, 10f)] public float upkeepCrowdedMax = 3f;
        [Range(1f, 30f)] public float crowdingRecheckDays = 5f;
        [Tooltip("Designer 2026-12-17: the crowd holds its prey back: what a body takes from a living body falls as its own crowd (the bodies like it nearby) grows: by upkeepAlone over its crowding.")]
        public bool crowdHoldsPrey = false;

        [Header("Creature brains")]
        [Tooltip("Creatures choose what to do (wander, seek leaves, seek bark, drink) with an evolvable neural network.")]
        public bool creatureBrains = true;
        [Tooltip("Days between a creature's decisions.")]
        [Range(0.1f, 10f)] public float brainDecisionDays = 1f;
        [Tooltip("Step 207d: a body decides again only when something changes for it (energy, health, warmth, thirst, ready to breed, its plan done), or after brainEventMaxDays. Bodies the player watches keep the timer.")]
        public bool eventBrains = true;
        [Tooltip("Step 207a: a new form runs its own trials only once one of its bodies has young; until then it uses its parent's.")]
        public bool lazyTrials = true;
        [Tooltip("Step 207b: slower bodies tick less often. A body that can't move ticks every stillTickDays; a moving one slower than slowTickSpeed (m/day) every slowTickSpeed / speed days.")]
        public bool tickBySpeed = true;
        [Range(1, 10)] public int stillTickDays = 4;
        [Tooltip("Step 207b: with fewer bodies than this every body is ticked daily (slow ticking only pays in a big world).")]
        [Range(0, 1000)] public int tickBySpeedMinBodies = 50;
        [Range(0f, 100f)] public float slowTickSpeed = 20f;
        [Tooltip("Step 207e: grown still bodies among many of their own settled form are brought up to date every crowdTickDays in one go; they wake when acted on, beside a new form, or watched.")]
        public bool crowdSleep = true;
        [Range(2, 500)] public int crowdMinBodies = 20;
        [Range(0f, 50f)] public float crowdSettledYears = 5f;
        [Range(2, 60)] public int crowdTickDays = 12;
        [Range(1f, 60f)] public float brainEventMaxDays = 10f;
        [Tooltip("Energy per day for each neuron (hidden and output) of the brain.")]
        [Range(0f, 1f)] public float brainEnergyPerNeuron = 0.04f;
        [Tooltip("Energy per day for each connection of the brain.")]
        [Range(0f, 0.05f)] public float brainEnergyPerConnection = 0.002f;
        [Tooltip("How much a mutation changes the brain's weights.")]
        [Range(0f, 2f)] public float brainMutationStrength = 0.3f;
        [Tooltip("Chance that a mutation adds or removes a hidden neuron.")]
        [Range(0f, 1f)] public float brainNeuronMutationChance = 0.25f;
        [Range(0, 64)] public int brainMaxNeurons = 12;

        [Header("Creature nutrition")]
        [Tooltip("Creatures must get every nutrient their tissues use (protein, calcium, sodium, vitamins...) from food, or die of malnutrition.")]
        public bool creatureNutrition = true;
        [Tooltip("How many days of each nutrient a creature can store in its body (calcium in tissue, fat, protein...).")]
        [Range(2, 365)] public float nutrientReserveDays = 120f;
        [Tooltip("How many days of water a creature can store.")]
        [Range(1, 30)] public float waterReserveDays = 10f;
        [Tooltip("Days a creature survives with a completely empty nutrient store (it loses health each day the store is empty).")]
        [Range(1, 120)] public float malnutritionDays = 20f;
        [Tooltip("Water a creature can drink per day from the wettest ground (puddles, dew); less on drier ground.")]
        [Range(0, 50)] public float creatureDrinkPerDay = 8f;
        [Tooltip("At the edge of open water (ponds, rivers, sea) a creature drinks this many times faster than on the wettest ground.")]
        [Range(1, 10)] public float openWaterDrinkMultiplier = 3f;
        [Tooltip("Even the driest ground gives this share of the wettest ground's water (dew, night moisture), so deserts away from rivers are hard but not impossible. 0 = none (before step 129).")]
        [Range(0, 1)] public float creatureDewFraction = 0.1f;
        [Tooltip("Stores must be at least this full (fraction) before a creature can reproduce.")]
        [Range(0, 1)] public float breedingStoreFraction = 0.15f;

        [Header("Performance")]
        [Tooltip("Find nearby bodies and carcasses with a grid of buckets instead of searching every one (same results, much faster with many).")]
        public bool spatialGrid = true;
        [Tooltip("Side of a spatial grid bucket, metres.")]
        [Range(2f, 64f)] public float spatialGridCell = 8f;
        [Tooltip("Before the creatures move, a Burst job on all cores lists who each body could possibly notice, so looking around only checks those (exactly the same results).")]
        public bool senseJob = true;
        [Tooltip("Chunk side in cells (roadmap step 164). The world is made of whole chunks (worldCells is rounded up), each stepped and saved on its own; chunks with no rooted bodies in them step their soil less often (in one go, so the totals come out the same).")]
        [Range(4, 128)] public int chunkCells = 32;
        [Tooltip("An idle soil chunk steps once every this many tree ticks (1 = every chunk every tick).")]
        [Range(1, 32)] public int idleChunkInterval = 8;
    }
}
