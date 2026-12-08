using System.Linq;
using System.Text;
using Evolution.Organism;
using Evolution.Sim;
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
            var settings = TestWorld.Small(new SimSettings());
            if (Arg("-nutrition") == "off") settings.creatureNutrition = false;
            if (float.TryParse(Arg("-light"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float le)) settings.lightEnergy = le;
            if (int.TryParse(Arg("-cap"), out int cap)) settings.maxCreatures = cap;
            if (float.TryParse(Arg("-swing"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float sw)) settings.dailyTemperatureSwing = sw;
            if (Arg("-env") == "off") { settings.useGeneratedWorld = false; settings.temperatureEffects = false; settings.soilNutrients = false; settings.decomposition = false; settings.slopeLight = false; settings.latitude = 0f; }
            if (Arg("-biome") != null) settings.biome = Arg("-biome");
            if (Arg("-temp") == "off") settings.temperatureEffects = false;
            if (Arg("-creaturetemp") == "off") { settings.creatureColdLimit = -200f; settings.creatureHeatLimit = 200f; }
            if (Arg("-soil") == "off") { settings.soilNutrients = false; settings.decomposition = false; }
            if (Arg("-world") == "off") settings.useGeneratedWorld = false;
            if (Arg("-food") == "off") { settings.carcasses = false; }
            if (Arg("-diet") == "off") settings.dietComfortFill = 0f;
            if (Arg("-colour") == "off") settings.skinColour = false;
            Debug.Log($"[EvoTest] creature nutrition {(settings.creatureNutrition ? "ON" : "OFF")}");
            var rooted = Evolution.Body.BodyMeasure.Measure(Evolution.Body.Founders.Rooted());
            var mover = Evolution.Body.BodyMeasure.Measure(Evolution.Body.Founders.Mover());
            Debug.Log($"[EvoTest] founders: rooted {rooted.Summary()}; moving {mover.Summary()}");

            var t0 = System.Diagnostics.Stopwatch.StartNew();
            var sim = EvolutionSim.NewWorld(settings, seed);

            using (var log = logRoot != null ? new EvolutionLog(sim, logRoot) : null)
            {
                for (int year = 1; year <= years; year++)
                {
                    for (int k = 0; k < (int)EvolutionSim.DaysPerYear; k++) sim.Advance(1f);
                    if (year % 10 == 0 || year <= 5 || (year >= 15 && year <= 22)) Report(sim, year);
                    if (sim.creatures.creatures.Count == 0) { Debug.Log($"[EvoTest] Everything died in year {year}"); break; }
                }
                Debug.Log($"[EvoTest] {years} years in {t0.ElapsedMilliseconds} ms. Log: {log?.folder}");
            }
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
                   $" | births {cp.births} babies {cp.babiesBorn}" +
                   $" | stages {string.Join(" ", stages)} birthSize {cp.creatures.Average(c => c.form.plan.birthSize):0.00}";
        }

        static void Report(EvolutionSim sim, int year)
        {
            var cp = sim.creatures;
            int light = cp.creatures.Count(c => c.form.lightCapture > 0f), rootedN = cp.creatures.Count(c => c.form.rooted), eat = cp.creatures.Count(c => c.form.body.biteRate > 0f);
            string lines = $"bodies {cp.creatures.Count}: catch light {light}, rooted {rootedN}, eat {eat}; waiting {cp.waiting.Count}, got in after waiting {cp.birthsWaited}, lost {cp.birthsLost}; forms alive {cp.forms.Count(f => f.alive > 0)}, species alive {cp.species.Count(x => x.alive > 0)}, most sections {(cp.creatures.Count > 0 ? cp.creatures.Max(c => c.form.graph?.sections.Count ?? 0) : 0)}; mean light share {(light > 0 ? cp.creatures.Where(c => c.form.lightCapture > 0f).Average(c => c.lightShare) : 0f):0.00}";
            if (cp.creatures.Count > 0)
            {
                float ce = cp.creatures.Count == 0 ? 0 : cp.creatures.Average(c => c.energy);
                float ch = cp.creatures.Count == 0 ? 0 : cp.creatures.Average(c => c.health);
                int eating = cp.creatures.Count(c => c.state == Evolution.Creatures.CreatureState.Acting && c.activity == Evolution.Creatures.CreatureActivity.Eat);
                lines += $" | killed {cp.killed}, fights {cp.fights}" + $" | CREATURES {cp.creatures.Count} (eating {eating}) born {cp.born} starved {cp.starved} malnourished {cp.malnourished} [{string.Join(" ", Enumerable.Range(0, cp.malnutritionDeaths.Length).Where(i => cp.malnutritionDeaths[i] > 0).Select(i => $"{Evolution.Creatures.CreatureNutrition.Tracked[i]}:{cp.malnutritionDeaths[i]}"))}] old {cp.oldAge} energy {ce:0} health {ch:0.00}";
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
                        $" kill-hit blunt {cp.creatures.Average(c => c.form.damage.killDamage[0]):0} pierce {cp.creatures.Average(c => c.form.damage.killDamage[1]):0} J" +
                        $" attack trials done {cp.trials.Completed} killed {cp.killed}" +
                        $"\n   BEHAVIOUR activities {string.Join(" ", System.Enum.GetValues(typeof(Evolution.Creatures.CreatureActivity)).Cast<Evolution.Creatures.CreatureActivity>().Where(a => cp.creatures.Any(c => c.activity == a)).Select(a => $"{a}:{cp.creatures.Count(c => c.activity == a)}"))}" +
                        $" modes {string.Join(" ", System.Enum.GetValues(typeof(Evolution.Creatures.MoveMode)).Cast<Evolution.Creatures.MoveMode>().Where(m => cp.creatures.Any(c => c.moveMode == m)).Select(m => $"{m}:{cp.creatures.Count(c => c.moveMode == m)}"))}" +
                        $" | flights {cp.flights} standoffs {cp.standoffs} rests {cp.rests} births {cp.births} falls {cp.falls}" +
                        $" | cards {cp.creatures.Count(c => c.form.ability != null) * 100 / cp.creatures.Count}%" +
                        $"\n   FIGHTS fights {cp.fights} killed {cp.killed} preyKg {cp.killedKgEaten:0} scavengedKg {cp.scavengedKg:0} chasedOff {cp.chasedOff} gaveWay {cp.gaveWay} poisoned {cp.poisoned} thorned {cp.thorned}" +
                        $" | predators(>30% meat) {cp.creatures.Count(c => c.form.dietKg.Sum() > 0f && c.form.dietKg[(int)Evolution.Creatures.FoodKind.Meat] / c.form.dietKg.Sum() > 0.3f) * 100 / cp.creatures.Count}%" +
                        $" toxin {cp.creatures.Average(c => c.form.plan.toxin):0.00} spiky {cp.creatures.Count(c => c.form.body.weapons.Any(w => w.def.kind == Evolution.Creatures.WeaponKind.Spike)) * 100 / cp.creatures.Count}% gutPoisonRes {cp.creatures.Average(c => c.form.gut.chemicalResistance.poison):0.00}" +
                        $" | sight {cp.creatures.Average(c => cp.SensesOf(c.form).sightRange):0.0}m fov {cp.creatures.Average(c => cp.SensesOf(c.form).fieldOfView):0} hear {cp.creatures.Average(c => cp.SensesOf(c.form).hearingRange):0.0}m camo {cp.creatures.Average(c => c.form.plan.camouflage):0.00}" +
                        SpeciesLine(cp);
                if (cp.creatures.Count > 0 && cp.creatures[0].stores != null)
                {
                    var fills = Enumerable.Range(0, Evolution.Creatures.CreatureNutrition.Count).Select(i =>
                        $"{Evolution.Creatures.CreatureNutrition.Tracked[i]}:{cp.creatures.Average(c => c.form.storeCapacity == null ? 0f : c.stores[i] / c.form.storeCapacity[i]) * 100f:0}%");
                    lines += $"\n   STORES (mean fill) {string.Join(" ", fills)}";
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
            if (cp.creatures.Count > 0)
            {
                lines += $"\n   ENVIRONMENT day {sim.Day % 360:0} ({SimWorld.SeasonName(sim.Day)})";
                lines += $" | bodyTemp {cp.creatures.Average(c => c.bodyTemperature):0.0}C warmth {cp.creatures.Average(c => c.form.Warmth(sim.settings)):0.0} " +
                             $"skinK {cp.creatures.Average(c => c.form.skin.thermalConductivity):0.00} froze {cp.froze} overheated {cp.overheated}";
            }
            Debug.Log($"[EvoTest] y{year} | {lines}");
        }

        static string Arg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
