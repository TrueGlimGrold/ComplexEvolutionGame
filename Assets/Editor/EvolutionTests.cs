using System.Linq;
using System.Text;
using Evolution.Organism;
using Evolution.Sim;
using Evolution.Tree;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>Headless runs for balancing. Command line: -executeMethod Evolution.EditorTools.EvolutionTests.Run -years 200 -logRoot &lt;dir&gt;</summary>
    public static class EvolutionTests
    {
        public static void RunMenu() => RunYears(200, null, 1);

        public static void Run()
        {
            int years = int.TryParse(Arg("-years"), out int y) ? y : 200;
            int seed = int.TryParse(Arg("-seed"), out int s) ? s : 1;
            RunYears(years, Arg("-logRoot"), seed);
        }

        static void RunYears(int years, string logRoot, int seed)
        {
            var assets = TreeSceneSetup.EnsureAssets();
            var roots = assets.roots;
            var bark = assets.bark;
            var leaves = assets.leaves;
            var settings = new SimSettings();
            if (Arg("-nutrition") == "off") settings.creatureNutrition = false;
            if (Arg("-env") == "off") { settings.useGeneratedWorld = false; settings.temperatureEffects = false; settings.treeNutrients = false; settings.decomposition = false; settings.slopeLight = false; settings.latitude = 0f; }
            if (Arg("-biome") != null) settings.biome = Arg("-biome");
            if (Arg("-temp") == "off") settings.temperatureEffects = false;
            if (Arg("-creaturetemp") == "off") { settings.creatureColdLimit = -200f; settings.creatureHeatLimit = 200f; }
            if (Arg("-soil") == "off") { settings.treeNutrients = false; settings.decomposition = false; }
            if (Arg("-world") == "off") settings.useGeneratedWorld = false;
            if (Arg("-food") == "off") { settings.carcasses = false; }
            if (Arg("-diet") == "off") settings.dietComfortFill = 0f;
            if (Arg("-colour") == "off") settings.skinColour = false;
            Debug.Log($"[EvoTest] creature nutrition {(settings.creatureNutrition ? "ON" : "OFF")}");
            var genome = new TreeGenome();

            // Describe the default tree.
            var dna = TreeDNA.From(genome, roots, bark, leaves);
            var v = new Variant { dna = dna };
            v.Build(settings);
            var sb = new StringBuilder("[EvoTest] Default tree\n");
            foreach (var m in new[] { dna.roots, dna.bark, dna.leaves })
                sb.AppendLine($"  {m.name}: upkeep {m.energyUpkeepPerKg:0.0000}/kg/d, water {m.waterUpkeepPerKg:0.0000}/kg/d, build {m.buildCostPerKg:0.00}/kg, life {m.lifespanDays}");
            foreach (var b in v.bodies)
                sb.AppendLine($"  {b.stage}: mass {b.mass:0} kg (r {b.roots.mass:0} b {b.bark.mass:0} l {b.leaves.mass:0}), cost {b.cost:0}, upkeep {b.energyUpkeep:0.00}+turnover {b.turnover:0.00}/d, " +
                              $"water {b.waterUpkeep:0.0}/d, height {b.height:0.0}, canopyH {b.canopyHeight:0.0}, crownR {b.crownRadius:0.0}, rootR {b.rootRadius:0.0}, stemR {b.stemRadius:0.00}, " +
                              $"leafEff {b.leaves.effectiveSurfaceArea:0}, rootEff {b.roots.effectiveSurfaceArea:0}");
            sb.AppendLine($"  elder at {v.stats.elderAge / 360f:0.0} y, elder lasts {v.stats.elderDuration / 360f:0.0} y, regen {v.stats.regen:0.000}");
            Debug.Log(sb.ToString());

            var t0 = System.Diagnostics.Stopwatch.StartNew();
            var sim = new EvolutionSim(settings, genome, roots, bark, leaves, seed);
            var form = Evolution.Creatures.CreatureForm.Create(new Evolution.Creatures.CreaturePlan(), assets.gut, assets.muscle, assets.skin);
            var cbody = form.body;
            var tRace = System.Diagnostics.Stopwatch.StartNew();
            sim.creatures = new Evolution.Creatures.CreaturePopulation(sim, form, seed);
            Debug.Log($"[EvoTest] founder gait race ({tRace.ElapsedMilliseconds} ms): {string.Join(" ", form.gait.variantDistances.Select(d => d.ToString("0.00")))} m -> " +
                      $"{form.gait.raceDistance:0.00} m in 10 s, cycle {form.gait.cycleDistance:0.000} m / {form.gait.genome.period:0.00} s, sim speed {form.SpeedPerDay(settings.crawlSecondsPerDay):0.00} m/day");
            Debug.Log($"[EvoTest] creature: mass {cbody.mass:0}, cost {cbody.cost:0}, upkeep {cbody.energyUpkeep:0.00}/d, torque {cbody.jointTorque[0]:0} N m, " +
                      $"bite {cbody.biteRate:0.0} kg/d (vs default bark {cbody.BiteRateAgainst(4f):0.0}), digest {cbody.digestEfficiency:0.00}, life {cbody.lifespanDays:0} d");
            var probe = sim.trees[0];

            using (var log = logRoot != null ? new EvolutionLog(sim, logRoot) : null)
            {
                for (int year = 1; year <= years; year++)
                {
                    for (int k = 0; k < (int)EvolutionSim.DaysPerYear; k++) sim.Advance(1f);
                    if (year % 10 == 0 || year <= 5 || (year >= 15 && year <= 22)) Report(sim, year);
                    if (sim.trees.Count == 0) { Debug.Log($"[EvoTest] Everything died in year {year}"); break; }
                }
                Debug.Log($"[EvoTest] {years} years in {t0.ElapsedMilliseconds} ms. Log: {log?.folder}");
            }
            Regions(sim);
            var ev = new StringBuilder("[EvoTest] Events:\n");
            foreach (var e in sim.recentEvents) ev.AppendLine("  " + e);
            Debug.Log(ev.ToString());
        }

        /// <summary>Phase 9: species, biodiversity, breeding, life stages and parental investment.</summary>
        static string SpeciesLine(Evolution.Creatures.CreaturePopulation cp)
        {
            var (count, shannon, niche) = cp.Diversity();
            var stages = System.Enum.GetValues(typeof(Evolution.Creatures.CreatureStage)).Cast<Evolution.Creatures.CreatureStage>()
                .Select(st => $"{st}:{cp.creatures.Count(c => cp.Stage(c) == st)}");
            var top = cp.species.Where(x => x.alive > 0).OrderByDescending(x => x.alive).Take(4).Select(x => $"{x.name}:{x.alive}");
            return $"\n   SPECIES alive {count} ever {cp.species.Count} splits {cp.speciations} extinct {cp.extinctions} shannon {shannon:0.00} niche {niche:0.00} [{string.Join(" ", top)}]" +
                   $" | births {cp.births} babies {cp.babiesBorn} swallowed {cp.swallowed} passedThrough {cp.passedThrough}" +
                   $" | stages {string.Join(" ", stages)} birthSize {cp.creatures.Average(c => c.form.plan.birthSize):0.00}";
        }

        static void Report(EvolutionSim sim, int year)
        {
            int[] st = new int[4];
            foreach (var t in sim.trees) st[(int)t.stage]++;
            var alive = sim.trees;
            string M(string trait)
            {
                int i = Traits.IndexOf(trait);
                return alive.Count == 0 ? "-" : Mutator.Fmt(alive.Average(t => t.variant.traits[i]));
            }
            float inc = alive.Count == 0 ? 0 : alive.Average(t => t.income);
            float upk = alive.Count == 0 ? 0 : alive.Average(t => t.upkeep);
            float hp = alive.Count == 0 ? 0 : alive.Average(t => t.health);
            float wl = alive.Count == 0 ? 0 : alive.Count(t => t.waterLimited) * 100f / alive.Count;
            float wlA = alive.Count(t => t.stage >= LifeStage.Adult) == 0 ? 0 :
                alive.Count(t => t.stage >= LifeStage.Adult && t.waterLimited) * 100f / alive.Count(t => t.stage >= LifeStage.Adult);
            string lines = string.Join(" ", sim.lines.Select(l => $"{l.name}:{l.alive}"));
            var cp = sim.creatures;
            if (cp != null && cp.arrived)
            {
                float ce = cp.creatures.Count == 0 ? 0 : cp.creatures.Average(c => c.energy);
                float ch = cp.creatures.Count == 0 ? 0 : cp.creatures.Average(c => c.health);
                int eating = cp.creatures.Count(c => c.state == Evolution.Creatures.CreatureState.Acting && c.activity == Evolution.Creatures.CreatureActivity.Eat);
                lines += $" | CREATURES {cp.creatures.Count} (eating {eating}) born {cp.born} starved {cp.starved} malnourished {cp.malnourished} [{string.Join(" ", Enumerable.Range(0, cp.malnutritionDeaths.Length).Where(i => cp.malnutritionDeaths[i] > 0).Select(i => $"{Evolution.Creatures.CreatureNutrition.Tracked[i]}:{cp.malnutritionDeaths[i]}"))}] old {cp.oldAge} ate {cp.treeKgEaten:0}kg energy {ce:0} health {ch:0.00} barkHard {M("Bark hardness")}";
                float spd = cp.creatures.Count == 0 ? 0 : cp.creatures.Average(c => c.form.SpeedPerDay(sim.settings.crawlSecondsPerDay));
                float len = cp.creatures.Count == 0 ? 0 : cp.creatures.Average(c => c.form.plan.length);
                float jn = cp.creatures.Count == 0 ? 0 : (float)cp.creatures.Average(c => c.form.Joints);
                lines += $"\n   CREATURE EVOLUTION forms {cp.FormsAlive}/{cp.forms.Count} races {cp.races.Count} betterWalks {cp.gaitImprovements} meanSpeed {spd:0.00} m/d meanLength {len:0.00} meanJoints {jn:0.00}";
                if (cp.creatures.Count > 0)
                    lines += " | LAYERS " + string.Join(" ", new[] { Evolution.Creatures.LayerKind.Bone, Evolution.Creatures.LayerKind.Cartilage, Evolution.Creatures.LayerKind.Fat, Evolution.Creatures.LayerKind.Chitin }
                        .Select(k => $"{k}:{cp.creatures.Count(c => c.form.plan.Has(k)) * 100 / cp.creatures.Count}%")) +
                        $" shaped {cp.creatures.Count(c => !c.form.plan.IsPlain) * 100 / cp.creatures.Count}% mass {cp.creatures.Average(c => c.form.body.mass):0}kg" +
                        $"\n   PARTS limbs {cp.creatures.Count(c => c.form.body.limbParts.Length > 0) * 100 / cp.creatures.Count}% (mean {cp.creatures.Average(c => c.form.body.limbParts.Length):0.0} parts, stand {cp.creatures.Average(c => c.form.body.standHeight) * 100:0}cm)" +
                        $" weapons {cp.creatures.Count(c => c.form.body.weapons.Length > 0) * 100 / cp.creatures.Count}%" +
                        $" eyes x{cp.creatures.Average(c => c.form.body.sight):0.00} nose x{cp.creatures.Average(c => c.form.body.smell):0.00} heart x{cp.creatures.Average(c => c.form.body.endurance):0.00}" +
                        $" mouth {string.Join(" ", System.Enum.GetValues(typeof(Evolution.Creatures.MouthType)).Cast<Evolution.Creatures.MouthType>().Select(m => $"{m}:{cp.creatures.Count(c => c.form.body.mouthType == m) * 100 / cp.creatures.Count}%"))}" +
                        $"\n   COMBAT best attack {cp.creatures.Average(c => c.form.attacks?.Best?.damagePerHit ?? 0f):0.0} J x {cp.creatures.Average(c => c.form.attacks?.Best?.hitsPerSecond ?? 0f):0.00}/s" +
                        $" (trial-measured {cp.creatures.Count(c => c.form.attacks != null && !c.form.attacks.estimated) * 100 / cp.creatures.Count}%)" +
                        $" kill-hit blunt {cp.creatures.Average(c => c.form.damage.killDamage[0]):0} pierce {cp.creatures.Average(c => c.form.damage.killDamage[1]):0} slash {cp.creatures.Average(c => c.form.damage.killDamage[2]):0} J" +
                        $" attack trials done {cp.trials.Completed} killed {cp.killed}" +
                        $"\n   BEHAVIOUR activities {string.Join(" ", System.Enum.GetValues(typeof(Evolution.Creatures.CreatureActivity)).Cast<Evolution.Creatures.CreatureActivity>().Where(a => cp.creatures.Any(c => c.activity == a)).Select(a => $"{a}:{cp.creatures.Count(c => c.activity == a)}"))}" +
                        $" modes {string.Join(" ", System.Enum.GetValues(typeof(Evolution.Creatures.MoveMode)).Cast<Evolution.Creatures.MoveMode>().Where(m => cp.creatures.Any(c => c.moveMode == m)).Select(m => $"{m}:{cp.creatures.Count(c => c.moveMode == m)}"))}" +
                        $" | flights {cp.flights} standoffs {cp.standoffs} rests {cp.rests} births {cp.births} falls {cp.falls}" +
                        $" | cards {cp.creatures.Count(c => c.form.ability != null) * 100 / cp.creatures.Count}%" +
                        $"\n   FIGHTS fights {cp.fights} killed {cp.killed} preyKg {cp.killedKgEaten:0} scavengedKg {cp.scavengedKg:0} chasedOff {cp.chasedOff} gaveWay {cp.gaveWay} poisoned {cp.poisoned} thorned {cp.thorned}" +
                        $" | predators(>30% meat) {cp.creatures.Count(c => c.form.dietKg.Sum() > 0f && c.form.dietKg[(int)Evolution.Creatures.FoodKind.Meat] / c.form.dietKg.Sum() > 0.3f) * 100 / cp.creatures.Count}%" +
                        $" toxin {cp.creatures.Average(c => c.form.plan.toxin):0.00} spiky {cp.creatures.Count(c => c.form.body.weapons.Any(w => w.def.kind == Evolution.Creatures.WeaponKind.Spike)) * 100 / cp.creatures.Count}% gutPoisonRes {cp.creatures.Average(c => c.form.gut.chemicalResistance.poison):0.00}" +
                        $" | trees thorns {M("Thorns")} leafToxin {M("Leaf toxin")}" +
                        $" | sight {cp.creatures.Average(c => cp.SensesOf(c.form).sightRange):0.0}m fov {cp.creatures.Average(c => cp.SensesOf(c.form).fieldOfView):0} hear {cp.creatures.Average(c => cp.SensesOf(c.form).hearingRange):0.0}m camo {cp.creatures.Average(c => c.form.plan.camouflage):0.00}" +
                        SpeciesLine(cp);
                if (cp.creatures.Count > 0 && cp.creatures[0].stores != null)
                {
                    var fills = Enumerable.Range(0, Evolution.Creatures.CreatureNutrition.Count).Select(i =>
                        $"{Evolution.Creatures.CreatureNutrition.Tracked[i]}:{cp.creatures.Average(c => c.form.storeCapacity == null ? 0f : c.stores[i] / c.form.storeCapacity[i]) * 100f:0}%");
                    float leafShare = cp.creatures.Count(c => c.state == Evolution.Creatures.CreatureState.Acting && c.aim.tree != null && c.eatingLeaves) * 100f /
                                      Mathf.Max(1, cp.creatures.Count(c => c.state == Evolution.Creatures.CreatureState.Acting && c.aim.tree != null));
                    lines += $"\n   STORES (mean fill) {string.Join(" ", fills)} | eating leaves {leafShare:0}% of eaters";
                }
                var diet = new float[Evolution.Creatures.FoodKinds.Count];
                foreach (var f in cp.forms) for (int k = 0; k < diet.Length; k++) diet[k] += f.dietKg[k];
                lines += $"\n   DIET {EvolutionHUD.DietText(diet)} | water drunk {cp.waterKgDrunk:0}kg | carcasses {sim.carcasses.Count} meat eaten {cp.meatKgEaten:0}kg";
                lines += $"\n   TRIALS queued {cp.trials.Pending} done {cp.trials.Completed} cacheHits {cp.trials.CacheHits} skipped {cp.trials.Skipped} " +
                         $"stepsPerSec {cp.trials.StepsPerSecond:0} maxPumpMs {cp.trials.MaxPumpMs:0.0} formsWaiting {cp.GaitsPending}";
                if (cp.creatures.Count > 0 && sim.settings.creatureBrains)
                {
                    lines += $"\n   BRAINS hidden neurons {cp.creatures.Average(c => c.form.brain.Hidden):0.0} " +
                             $"(max {cp.creatures.Max(c => c.form.brain.Hidden)}) cost {cp.creatures.Average(c => c.form.BrainEnergyPerDay(sim.settings)):0.00}/day" +
                             $" | mean pair score {cp.creatures.Average(c => c.aimScore):0.00}";
                }
            }
            if (alive.Count > 0)
            {
                var w = sim.world;
                float meanT = alive.Average(t => t.temperature);
                float dormant = alive.Count(t => t.dormant) * 100f / alive.Count;
                float nf = alive.Average(t => t.nutrientFactor);
                string soil = string.Join(" ", Enumerable.Range(0, TreeSoil.Count).Select(k =>
                    $"{TreeSoil.Nutrients[k]}:{alive.Average(t => sim.RootZoneAvailable(t, k) / Evolution.World.WorldMap.RichSoilLevel(TreeSoil.Nutrients[k])):0.00}"));
                lines += $"\n   ENVIRONMENT day {sim.Day % 360:0} ({SimWorld.SeasonName(sim.Day)}) treeTemp {meanT:0.0}C dormant {dormant:0}% " +
                         $"nutrientFactor {nf:0.00} (limited<0.6: {alive.Count(t => t.nutrientFactor < 0.6f) * 100f / alive.Count:0}%) rootZone (x rich soil) {soil}";
                if (cp != null && cp.arrived && cp.creatures.Count > 0)
                    lines += $" | creatures bodyTemp {cp.creatures.Average(c => c.bodyTemperature):0.0}C warmth {cp.creatures.Average(c => c.form.Warmth(sim.settings)):0.0} " +
                             $"skinK {cp.creatures.Average(c => c.form.skin.thermalConductivity):0.00} froze {cp.froze} overheated {cp.overheated}";
            }
            string deaths = string.Join(" ", System.Enum.GetNames(typeof(DeathCause)).Select((n, i) => $"{n}:{sim.deathTotals[i]}"));
            Debug.Log($"[EvoTest] y{year} pop {sim.trees.Count} (B{st[0]} Y{st[1]} A{st[2]} E{st[3]}) | lines {lines} | variants alive {sim.variants.Count(v => v.alive > 0)}/{sim.variants.Count} " +
                      $"| births {sim.births} seedsFailed {sim.seedsFailed} | income {inc:0.0} upkeep {upk:0.0} health {hp:0.00} waterLimited {wl:0}% (adults {wlA:0}%)\n" +
                      $"   deaths {deaths}\n" +
                      $"   mean: height {M("Height")} trunkR {M("Trunk radius")} branches {M("Branch count")} clumpR {M("Leaf clump radius")} rootLen {M("Root length")} " +
                      $"dispersal {M("Seed dispersal")} leafLight {M("Leaves Sunlight absorption")} rootWater {M("Roots Water absorption")} barkTensile {M("Bark tensile strength")} " +
                      $"leafHard {M("Leaves hardness")} rootPoisonRes {M("Roots poison resistance")} barkLife {M("Bark lifespan")}");
        }

        /// <summary>Roadmap step 42: do different regions favour different trees? Splits the living trees by climate and soil.</summary>
        public static string Regions(EvolutionSim sim)
        {
            var sb = new StringBuilder("[EvoTest] REGIONS (living trees)\n");
            var w = sim.world;
            var alive = sim.trees;
            if (alive.Count < 9) { Debug.Log(sb.Append("  too few trees").ToString()); return sb.ToString(); }
            string[] traits = { "Height", "Trunk radius", "Leaf clump radius", "Root length", "Leaves toughness", "Bark thermal conductivity",
                                "Roots Nitrogen absorption", "Roots Water absorption", "Leaves Sunlight absorption", "Seed dispersal" };
            void Split(string what, System.Func<SimTree, float> key)
            {
                var sorted = alive.OrderBy(key).ToList();
                int third = sorted.Count / 3;
                var groups = new[] { sorted.Take(third).ToList(), sorted.Skip(third).Take(sorted.Count - 2 * third).ToList(), sorted.Skip(sorted.Count - third).ToList() };
                string[] names = { "low", "mid", "high" };
                sb.AppendLine($"  by {what}:");
                for (int g = 0; g < 3; g++)
                {
                    var grp = groups[g];
                    if (grp.Count == 0) continue;
                    var top = grp.GroupBy(t => t.variant.line.name).OrderByDescending(x => x.Count()).First();
                    string vals = string.Join(" ", traits.Select(n =>
                    {
                        int i = Traits.IndexOf(n);
                        return i < 0 ? "" : $"{n.Replace(" absorption", "Abs")}={Mutator.Fmt(grp.Average(t => t.variant.traits[i]))}";
                    }));
                    sb.AppendLine($"    {names[g]} ({grp.Count} trees, {what} {grp.Average(key):0.00}, main line {top.Key} {top.Count() * 100 / grp.Count}%): {vals}");
                }
            }
            Split("temperature", t => w.temperature[t.cell]);
            Split("ground water", t => w.water[t.cell]);
            Split("nitrogen", t => sim.RootZoneAvailable(t, 0));
            Debug.Log(sb.ToString());
            return sb.ToString();
        }

        static string Arg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
