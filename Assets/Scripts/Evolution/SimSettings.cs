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
        [Min(1)] public int maxTrees = 700;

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
        [Tooltip("The kinds of cave this world draws from (taken from the cave-kind library when a new world begins, and kept in its save). Empty = the built-in kinds.")]
        public System.Collections.Generic.List<Evolution.World.CaveKind> caveKinds = new System.Collections.Generic.List<Evolution.World.CaveKind>();
        [Tooltip("Latitude in degrees: sets how high the sun climbs and how much day length and sunlight change with the seasons.")]
        [Range(0f, 75f)] public float latitude = 40f;
        [Tooltip("Slopes facing the sun get more light, slopes facing away get less.")]
        public bool slopeLight = true;
        [Tooltip("How far the seasons move the temperature above and below the yearly mean, C.")]
        [Range(0f, 30f)] public float seasonTemperatureSwing = 9f;
        [Tooltip("Day/night temperature swing, C (shown on screen; the simulation uses daily means).")]
        [Range(0f, 20f)] public float dailyTemperatureSwing = 5f;
        [Tooltip("Temperature everywhere when the generated world is off, C.")]
        public float flatWorldTemperature = 15f;

        [Header("Climate shift (world setup)")]
        [Tooltip("Added to the temperature everywhere, C (warmer or colder world).")]
        [Range(-25f, 25f)] public float temperatureOffset = 0f;
        [Tooltip("Multiplies the water the ground gets (rain): below 1 a drier world, above 1 a wetter one.")]
        [Range(0.1f, 3f)] public float rainfallFactor = 1f;
        [Tooltip("Multiplies the sunlight everywhere (cloudier or clearer skies).")]
        [Range(0.3f, 2f)] public float sunlightFactor = 1f;

        [Header("Tree nutrients and decomposition")]
        [Tooltip("Trees take nitrogen, phosphorus, potassium and calcium from the ground under their roots; short supply slows their growth.")]
        public bool treeNutrients = true;
        [Tooltip("How much a default adult tree takes per year from each m^2 under its roots, as a fraction of a rich-soil pool. " +
                 "Trees whose tissues use more of a nutrient take more of it.")]
        [Range(0f, 2f)] public float treeNutrientDraw = 0.1f;
        [Tooltip("Share of what a tree takes that comes back as fallen leaves and bark (it lands under the crown).")]
        [Range(0f, 1f)] public float litterReturn = 0.6f;
        [Tooltip("Growth (income) of a tree that gets none of its scarcest nutrient, as a fraction of its full income.")]
        [Range(0f, 1f)] public float minNutrientIncome = 0.5f;
        [Tooltip("Most of a cell's pool that trees can take in one tick.")]
        [Range(0.05f, 1f)] public float maxPoolTakePerTick = 0.5f;
        [Tooltip("Dead trees and creatures rot and return their nutrients to the ground.")]
        public bool decomposition = true;
        [Tooltip("Share of a dead body's nutrients that returns to the ground.")]
        [Range(0f, 1f)] public float decompositionShare = 0.8f;

        [Header("Temperature")]
        [Tooltip("Temperature affects trees (dormancy, growth, frost and heat damage) and creatures (body heat, shivering, cold and heat damage).")]
        public bool temperatureEffects = true;
        [Tooltip("Below this daily temperature (C) trees are dormant: no growth, reduced upkeep.")]
        public float treeDormancyTemp = 2f;
        [Tooltip("Trees grow at full speed from this temperature (C)...")]
        public float treeOptimumTemp = 12f;
        [Tooltip("...up to this one; hotter slows them down again.")]
        public float treeHotTemp = 32f;
        [Tooltip("At this temperature (C) trees can't grow at all.")]
        public float treeMaxTemp = 46f;
        [Tooltip("Below this (C) frost damages trees (leaves first; tough leaves and insulating bark resist it).")]
        public float treeFrostTemp = 0f;
        [Tooltip("Above this (C) heat damages trees, much more when they are short of water.")]
        public float treeHeatDamageTemp = 38f;
        [Tooltip("Health lost per day per degree of frost or heat beyond the limits.")]
        public float treeTemperatureDamage = 0.003f;
        [Tooltip("Upkeep of a dormant tree, as a fraction of normal.")]
        [Range(0f, 1f)] public float dormantUpkeep = 0.3f;
        [Tooltip("Scales a creature's body heat: a default creature runs about this many degrees above the air (big, well-insulated bodies more).")]
        public float creatureWarmth = 12f;
        [Tooltip("A creature's body colder than this (C) loses extra energy, faster the colder it is (it takes no damage from cold).")]
        public float creatureColdLimit = 8f;
        [Tooltip("A creature's body hotter than this (C) loses extra energy, faster the hotter it is (it takes no damage from heat).")]
        public float creatureHeatLimit = 42f;
        [Tooltip("Too hot or too cold (2026-12-07): every this many degrees outside the comfortable range costs its upkeep again, growing with the square (x + x²), so the loss climbs quickly. 12 matches the old cost of shivering just outside the range (a default body runs 12 °C above the air).")]
        public float creatureTemperatureCostDegrees = 12f;

        [Header("Founders")]
        [Range(1, 12)] public int founderLines = 6;
        [Range(1, 20)] public int treesPerFounder = 5;
        [Tooltip("Random mutations each founder line starts with, so the lines differ.")]
        [Range(0, 12)] public int founderMutations = 8;

        [Header("Life stages")]
        [Tooltip("Body cost of baby / adolescent as a fraction of the adult body cost.")]
        public float babyCost = 0.25f;
        public float adolescentCost = 0.5f;
        [Tooltip("Adulthood ends (elder begins) at this fraction of the mass-weighted lifespan of the tissues.")]
        [Range(0.1f, 1f)] public float elderLifespanFactor = 0.5f;
        [Tooltip("How long the elder decline lasts, as a fraction of the elder onset age.")]
        [Range(0.05f, 1f)] public float elderDurationFactor = 0.35f;
        [Tooltip("Energy kept in reserve (days of upkeep) before spending on growth or offspring.")]
        public float reserveDays = 30f;

        [Header("Reproduction")]
        [Tooltip("Reproducing costs this many times the adult body cost...")]
        public float reproductionCostMultiplier = 4f;
        [Tooltip("...and produces this many offspring.")]
        public int seedsPerReproduction = 10;
        [Range(0, 1)] public float mutationChance = 0.25f;
        [Range(0.01f, 1f)] public float mutationStrength = 0.3f;

        [Header("Energy")]
        public float energyPerLight = 1f;
        public float waterPerEnergy = 1.3f;
        [Tooltip("Light extinction coefficient for leaf area (Beer-Lambert).")]
        public float lightExtinction = 0.3f;
        [Range(0.5f, 1f)] public float maxCanopyAbsorption = 0.93f;

        [Header("Hazards")]
        public float pestRate = 0.002f;
        public float toxinRate = 0.012f;
        public float neutralizeRate = 0.004f;
        public float droughtRate = 0.01f;
        [Tooltip("Scales the maximum height a trunk can hold up (default tree reaches about half of it).")]
        public float bucklingConstant = 79f;
        public float bucklingRate = 0.02f;

        [Header("Creatures")]
        [Tooltip("Year the first tree-eating creatures arrive (lets the forest establish first).")]
        public float creatureArrivalYear = 15f;
        [Tooltip("...and only once the forest has at least this many trees (a harsh world can take longer to grow one).")]
        [Min(0)] public int creatureArrivalMinTrees = 150;
        [Range(0, 50)] public int initialCreatures = 20;
        [Tooltip("If the creatures die out, a new group of founders arrives this many years later (0 = never). Like animals wandering in from outside the map.")]
        [Range(0f, 100f)] public float creatureReturnYears = 10f;
        [Range(1, 20000)] public int maxCreatures = 120;
        [Tooltip("How far creatures can smell trees, metres (scaled by the gut's smell/taste senses).")]
        public float creatureSenseRange = 14f;
        [Tooltip("Health a tree loses for each fraction of its bark/leaves eaten.")]
        public float creatureDamage = 1.2f;
        [Tooltip("Days a creature eats from one tree before moving on.")]
        public float creatureForageDays = 6f;

        [Header("Food: carcasses, balanced diet")]
        [Tooltip("Days a swallowed body whose tissues resist digestion stays in the eater's gut before it comes out alive.")]
        [Range(0.2f, 10f)] public float gutPassageDays = 2f;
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
        [Tooltip("Skin colour is an evolvable trait (roadmap step 122): two genes (hue and shade) that mutate like the rest, and camouflage only works fully when the skin matches the ground the creature stands on (snow, sand, grass, soil). Off: no colour mutations and camouflage ignores colour, exactly as before.")]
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
        [Tooltip("Designer tool 3: creatures run on their exact body graph (abilities, movement, looks and offspring all from it; no worm gait races). Off: the founder is the classic worm-with-limbs form (bodies made in the Body Editor still run exact).")]
        public bool exactBodies = false;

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

        [Header("Creature brains")]
        [Tooltip("Creatures choose what to do (wander, seek leaves, seek bark, drink) with an evolvable neural network.")]
        public bool creatureBrains = true;
        [Tooltip("Days between a creature's decisions.")]
        [Range(0.1f, 10f)] public float brainDecisionDays = 1f;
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
        [Tooltip("Find nearby trees, creatures, fruit and carcasses with a grid of buckets instead of searching every one (same results, much faster with many).")]
        public bool spatialGrid = true;
        [Tooltip("Side of a spatial grid bucket, metres.")]
        [Range(2f, 64f)] public float spatialGridCell = 8f;
        [Tooltip("Run the tree tick and the soil as Burst-compiled jobs on all CPU cores (results match the plain code to rounding).")]
        public bool useJobs = true;
        [Tooltip("Before the creatures move, a Burst job on all cores lists who each creature could possibly notice, so looking around and finding a mate only check those (exactly the same results).")]
        public bool senseJob = true;
        [Tooltip("Chunk side in cells (roadmap step 164). The world is made of whole chunks (worldCells is rounded up), each stepped and saved on its own; chunks with no roots and nothing rotting in them step their soil less often (in one go, so the totals come out the same).")]
        [Range(4, 128)] public int chunkCells = 32;
        [Tooltip("An idle soil chunk steps once every this many tree ticks (1 = every chunk every tick).")]
        [Range(1, 32)] public int idleChunkInterval = 8;
    }
}
