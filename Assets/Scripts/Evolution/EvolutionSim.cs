using System;
using System.Collections.Generic;
using Evolution.Organism;
using Evolution.Tree;
using UnityEngine;

namespace Evolution.Sim
{
    public class SimTree
    {
        public int id;
        public Variant variant;
        public Vector2 pos;
        public float yaw;
        public int cell;

        public LifeStage stage;
        public StageBody body;
        public float age, stageAge, energy, health = 1f, vigor = 1f;
        public bool dead;
        public DeathCause deathCause;

        public readonly List<int> canopyCells = new List<int>();
        public readonly List<int> rootCells = new List<int>();
        public float absorptance, footprintArea, rootToxicity;

        // Results of the last tick (per day).
        public float intercept, water, income, upkeep, lightFraction, capPerCell;
        public bool waterLimited;
        /// <summary>0..1: share of its scarcest soil nutrient it got last tick.</summary>
        public float nutrientFactor = 1f;
        /// <summary>Daily air temperature at the tree last tick, C, and whether it was too cold to grow.</summary>
        public float temperature;
        public bool dormant;
        /// <summary>Upkeep as a fraction of normal at this temperature (cold trees slow down: less growth and less upkeep).</summary>
        public float upkeepFactor = 1f;
        public readonly float[] recentDamage = new float[DeathCauses.Count];
        /// <summary>History for the inspector (bookkeeping only): the parent tree (-1 = founder, planted or carried), the day it reached each life stage, litters made, health lost to grazers.</summary>
        public int parentId = -1, reproductions;
        public float grazed;
        public readonly float[] stageDays = { float.NaN, float.NaN, float.NaN, float.NaN };

        public Vector2 CrownCenter =>
            pos + Rotate(body.crownOffset, yaw);

        public static Vector2 Rotate(Vector2 v, float yawDeg)
        {
            Vector3 r = Quaternion.Euler(0f, yawDeg, 0f) * new Vector3(v.x, 0f, v.y);
            return new Vector2(r.x, r.z);
        }
    }

    /// <summary>
    /// The evolution simulation, independent of rendering. Call <see cref="Step"/> to advance one tick (settings.dt days).
    ///
    /// Each tick: canopies are layered per cell by height and light passes down through them (shade);
    /// roots in the same cell split that cell's water; trees turn light + water into energy, pay upkeep,
    /// take damage (pests, poison, drought, starvation), heal, grow to the next life stage
    /// or reproduce when they can afford it.
    /// </summary>
    public partial class EvolutionSim
    {
        public const float DaysPerYear = 360f;

        public readonly SimSettings settings;
        public readonly SimWorld world;
        public readonly List<SimTree> trees = new List<SimTree>();
        public readonly List<Line> lines = new List<Line>();
        public readonly List<Variant> variants = new List<Variant>();
        public readonly int[] deathTotals = new int[DeathCauses.Count];
        public readonly List<string> recentEvents = new List<string>();
        /// <summary>Yearly records for the graphs (species populations, average traits).</summary>
        public SimHistory history = new SimHistory();

        public float day;
        public int births, deaths, seedsFailed;
        public float Years => (day + _tickClock) / DaysPerYear;
        /// <summary>Days since the start, including the part of a tick already run (creatures live in continuous time).</summary>
        public float Day => day + _tickClock;

        /// <summary>Tree-eating creatures (null if none were set up).</summary>
        public Creatures.CreaturePopulation creatures;
        float _tickClock;

        public event Action<float, string> OnEvent;
        public event Action OnYear;

        readonly System.Random _rng;
        int _nextTreeId, _nextVariantId;
        readonly int[] _cellCount, _cellStart, _cellFill;
        readonly float[] _demand;
        int[] _entries = new int[4096];

        struct Seed { public Variant variant; public Vector2 pos; public float energy; public int parentId; }
        readonly List<Seed> _seeds = new List<Seed>();

        public static readonly Color[] LineColors =
        {
            new Color(0.30f, 0.62f, 0.18f), new Color(0.90f, 0.72f, 0.12f), new Color(0.10f, 0.62f, 0.58f),
            new Color(0.80f, 0.18f, 0.14f), new Color(0.55f, 0.26f, 0.68f), new Color(0.95f, 0.45f, 0.08f),
            new Color(0.22f, 0.42f, 0.85f), new Color(0.90f, 0.42f, 0.62f), new Color(0.62f, 0.85f, 0.18f),
            new Color(0.50f, 0.32f, 0.18f), new Color(0.20f, 0.85f, 0.90f), new Color(0.85f, 0.85f, 0.80f),
        };

        /// <summary>The world and bookkeeping only, with no trees (a new run adds founders; a loaded save adds its own).</summary>
        EvolutionSim(SimSettings s, int seed) : this(s, seed, seed) { }

        public EvolutionSim(SimSettings s, TreeGenome baseGenome, TissueMaterial roots, TissueMaterial bark, TissueMaterial leaves, int seed)
            : this(s, TreeDNA.From(baseGenome, roots, bark, leaves), seed) { }

        /// <summary>A new run: every founder line starts from <paramref name="baseDna"/> plus its own random mutations.</summary>
        public EvolutionSim(SimSettings s, TreeDNA baseDna, int seed) : this(s, seed)
        {
            for (int i = 0; i < s.founderLines; i++)
            {
                var line = new Line { id = i, name = ((char)('A' + i)).ToString(), color = LineColors[i % LineColors.Length] };
                lines.Add(line);

                var dna = baseDna.Clone();
                dna.genome.seed = _rng.Next();
                var changes = new List<string>();
                for (int m = 0; m < s.founderMutations; m++) changes.Add(Mutator.Mutate(dna, _rng, 0.4f));
                var v = NewVariant(line, null, dna, "founder: " + string.Join("; ", changes));
                line.founder = v;

                float r = world.extent * 0.32f;
                var center = new Vector2(Rand(-r, r), Rand(-r, r));
                center = FounderSpot(center, r, seed, i);
                float startEnergy = 0.3f * v.Body(LifeStage.Adult).cost;
                for (int k = 0; k < s.treesPerFounder; k++)
                {
                    for (int attempt = 0; attempt < 10; attempt++)
                    {
                        var p = center + RandInCircle(7f);
                        if (Spawn(v, p, LifeStage.Adolescent, startEnergy) != null) break;
                    }
                }
            }
            Log($"Started with {lines.Count} lines, {trees.Count} trees.");
        }

        /// <summary>
        /// Founders need somewhere a tree can live (roadmap step 129): in a frozen or flooded world a random spot is often
        /// ice or water and the forest died in its first year. If the drawn spot is poor, other spots are tried with their
        /// own random numbers (so worlds where the first spot is fine run exactly as before) and the best is used.
        /// </summary>
        Vector2 FounderSpot(Vector2 first, float r, int seed, int line)
        {
            float firstScore = SpotScore(first);
            if (firstScore >= 0.5f) return first;
            var rng = new System.Random(unchecked(seed * 7919 + line * 104729 + 17));
            Vector2 best = first; float bestScore = firstScore;
            for (int k = 0; k < 300 && bestScore < 0.5f; k++)
            {
                float rr = k < 150 ? r : world.extent * 0.45f;   // near the middle first, then anywhere
                var p = new Vector2((float)(rng.NextDouble() * 2 - 1) * rr, (float)(rng.NextDouble() * 2 - 1) * rr);
                float sc = SpotScore(p);
                if (sc > bestScore) { best = p; bestScore = sc; }
            }
            return best;
        }

        readonly List<int> _spotCells = new List<int>();

        /// <summary>A yearly mean warm enough for founders: above dormancy, with winters no more than 4 C below the frost line.</summary>
        float WarmEnough => Mathf.Max(settings.treeDormancyTemp, settings.treeFrostTemp - 4f + settings.seasonTemperatureSwing);

        /// <summary>
        /// Can a tree stand in this cell? (2026-12-07) Water does not rule a tree out by itself: a tree may stand in open water
        /// if it can swim. One that can't swim can't live there. Today's trees have no joints, so none can swim, and in practice
        /// they still keep to dry ground; when trees become bodies (roadmap step 184) their swim trial decides. Glacier ice and
        /// the map's edge hold no trees.
        /// </summary>
        public bool TreeCanStand(int c)
        {
            if (c < 0 || !world.blocked[c]) return c >= 0;
            return world.openWater[c] && TreesCanSwim;
        }

        /// <summary>Whether trees can swim: none can yet (a body with no joints can't move itself through water).</summary>
        public static bool TreesCanSwim => false;

        /// <summary>How good a 7 m patch is for founder trees: the share of free land cells warm enough not to freeze, plus a
        /// little for warmth so that, in a world with nowhere good, the warmest land still wins.</summary>
        float SpotScore(Vector2 p)
        {
            if (!world.InBounds(p)) return -1f;
            world.Disk(p, 7f, _spotCells);
            if (_spotCells.Count == 0) return -1f;
            int good = 0, land = 0; float warm = 0f;
            foreach (int c in _spotCells)
            {
                if (!TreeCanStand(c)) continue;
                land++;
                warm += world.temperature[c];
                if (!settings.temperatureEffects || world.temperature[c] >= WarmEnough) good++;
            }
            if (land == 0) return -1f;
            float share = good / (float)_spotCells.Count;
            return share > 0f ? share : -0.5f + 0.001f * Mathf.Clamp(warm / land, -100f, 100f);   // nowhere warm: the warmest land
        }

        float Rand(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        Vector2 RandInCircle(float r)
        {
            float a = Rand(0f, Mathf.PI * 2f), d = Mathf.Sqrt((float)_rng.NextDouble()) * r;
            return new Vector2(Mathf.Cos(a) * d, Mathf.Sin(a) * d);
        }

        public void Log(string msg)
        {
            string line = $"Year {Years:0.0}: {msg}";
            recentEvents.Add(line);
            if (recentEvents.Count > 60) recentEvents.RemoveAt(0);
            OnEvent?.Invoke(day, msg);
        }

        // --------------------------------------------------------------------------------------

        Variant NewVariant(Line line, Variant parent, TreeDNA dna, string mutation)
        {
            var v = new Variant
            {
                id = _nextVariantId++,
                name = $"{line.name}-{line.variantCount++}",
                line = line,
                parent = parent,
                generation = parent == null ? 0 : parent.generation + 1,
                mutation = mutation,
                bornDay = day,
                dna = dna,
            };
            v.Build(settings);
            line.maxGeneration = Mathf.Max(line.maxGeneration, v.generation);
            parent?.children.Add(v);
            variants.Add(v);
            return v;
        }

        SimTree Spawn(Variant v, Vector2 pos, LifeStage stage, float energy)
        {
            if (trees.Count >= settings.maxTrees || !world.InBounds(pos)) return null;
            int c = world.CellOf(pos);
            if (c < 0 || world.occupant[c] >= 0 || !TreeCanStand(c)) return null;

            var t = new SimTree { id = _nextTreeId++, variant = v, pos = pos, yaw = Rand(0f, 360f), energy = energy, cell = c };
            world.occupant[c] = t.id;
            SetStage(t, stage);
            trees.Add(t);
            _treeVersion++;

            births++;
            v.alive++; v.totalBorn++; v.peakAlive = Mathf.Max(v.peakAlive, v.alive);
            var line = v.line;
            line.alive++; line.totalBorn++; line.peakAlive = Mathf.Max(line.peakAlive, line.alive);
            if (!v.announcedSpread && v.parent != null && v.alive >= 10)
            {
                v.announcedSpread = true;
                Log($"{v.name} is spreading ({v.alive} alive). Its mutation: {v.mutation}");
            }
            return t;
        }

        void SetStage(SimTree t, LifeStage stage)
        {
            t.stage = stage;
            t.stageDays[(int)stage] = day;
            t.stageAge = 0f;
            t.body = t.variant.Body(stage);
            world.Disk(t.CrownCenter, t.body.crownRadius, t.canopyCells);
            world.Disk(t.pos, t.body.rootRadius, t.rootCells);
            // The crown only covers part of the cells it touches: light capture uses its true projected area,
            // so a tiny crown can't claim a whole cell.
            t.footprintArea = t.canopyCells.Count * world.CellArea;
            float crownArea = t.body.crownProjectedArea;
            float coverage = t.footprintArea > 0f ? Mathf.Clamp01(crownArea / t.footprintArea) : 0f;
            float lai = crownArea > 0f ? t.body.leaves.effectiveSurfaceArea / crownArea : 0f;
            t.absorptance = coverage * Mathf.Min(settings.maxCanopyAbsorption, 1f - Mathf.Exp(-settings.lightExtinction * lai));
            float tox = 0f;
            foreach (int c in t.rootCells) tox += world.toxicity[c];
            t.rootToxicity = t.rootCells.Count > 0 ? tox / t.rootCells.Count : 0f;
        }

        // --------------------------------------------------------------------------------------

        /// <summary>
        /// Advance by any number of days (keep it to about a day per call). Creatures move continuously;
        /// the trees take a tick every settings.dt days.
        /// </summary>
        public void Advance(float days)
        {
            long tc = SimProfiler.Start();
            creatures?.Update(days);
            SimProfiler.Stop(SimProfiler.Section.CreatureUpdate, tc);
            _tickClock += days;
            if (_tickClock >= settings.dt)
            {
                _tickClock -= settings.dt;
                long ts = SimProfiler.Start();
                Step();
                SimProfiler.Stop(SimProfiler.Section.TreeStep, ts);
            }
        }

        /// <summary>A creature took a bite: the tree loses this much health (recorded as "Eaten" if it dies).</summary>
        public void Graze(SimTree t, float healthLoss) { t.grazed += healthLoss; Damage(t, DeathCause.Eaten, healthLoss); }

        public void Step()
        {
            float dt = settings.dt;
            foreach (var t in trees)
            {
                t.temperature = world.Temperature(t.cell, day);
                t.dormant = settings.temperatureEffects && t.temperature < settings.treeDormancyTemp;
                t.upkeepFactor = TreeUpkeepFactor(t.temperature);
            }
            // Phase 10: soil chunks with roots or crowns step every tick; with jobs on, light, water, nutrients and soil run as
            // Burst jobs on flat copies of the trees' numbers (EvolutionSim.Jobs.cs), otherwise as the plain code below.
            bool jobs = UseJobs;
            long tp = SimProfiler.Start();
            MarkActiveChunks();
            if (jobs) { FlattenTrees(); BeginSoil(); }
            SimProfiler.Stop(SimProfiler.Section.TreeFlatten, tp); tp = SimProfiler.Start();
            try
            {
                if (jobs) AllocateLightJob(); else AllocateLight();
                SimProfiler.Stop(SimProfiler.Section.TreeLight, tp); tp = SimProfiler.Start();
                if (jobs) AllocateWaterJob(); else AllocateWater();
                SimProfiler.Stop(SimProfiler.Section.TreeWater, tp); tp = SimProfiler.Start();
                if (jobs) AllocateNutrientsJob(dt); else AllocateNutrients(dt);
                SimProfiler.Stop(SimProfiler.Section.TreeNutrients, tp); tp = SimProfiler.Start();
                UpdateTrees(dt);
                SimProfiler.Stop(SimProfiler.Section.TreeUpdate, tp); tp = SimProfiler.Start();
                if (jobs) StepSoilJob(dt); else world.StepSoilChunked(dt);
            }
            finally { EndSoil(); }
            world.CarryNutrients(dt);   // step 168: currents carry what is dissolved in the water
            SimProfiler.Stop(SimProfiler.Section.Soil, tp); tp = SimProfiler.Start();

            if (settings.creatureCaves && creatures != null) { EnsureCaveFilm(); GrowCaveFilm(dt); }   // food on cave floors
            // Seeds first (their parent variant is still alive), then remove the dead.
            AgeFood(dt);
            foreach (var s in _seeds) PlantSeed(s);
            _seeds.Clear();
            for (int i = trees.Count - 1; i >= 0; i--) if (trees[i].dead) Remove(i);
            SimProfiler.Stop(SimProfiler.Section.FoodAge, tp);

            int prevYear = (int)Years;
            day += dt;
            if ((int)Years != prevYear)
            {
                foreach (var l in lines) l.popHistory.Add(l.alive);
                creatures?.RecordYear();
                history.Record(this);
                OnYear?.Invoke();
            }
        }

        void AllocateLight()
        {
            int n = world.CellCount;
            Array.Clear(_cellCount, 0, n);
            foreach (var t in trees)
            {
                t.intercept = 0f;
                foreach (int c in t.canopyCells) _cellCount[c]++;
            }
            int total = 0;
            for (int c = 0; c < n; c++) { _cellStart[c] = total; _cellFill[c] = total; total += _cellCount[c]; }
            if (_entries.Length < total) _entries = new int[total * 2];
            for (int i = 0; i < trees.Count; i++)
                foreach (int c in trees[i].canopyCells) _entries[_cellFill[c]++] = i;

            float area = world.CellArea;
            for (int c = 0; c < n; c++)
            {
                int s = _cellStart[c], cnt = _cellCount[c];
                if (cnt == 0) continue;
                // Tallest canopy first.
                for (int a = s + 1; a < s + cnt; a++)
                {
                    int key = _entries[a];
                    float h = trees[key].body.canopyHeight;
                    int j = a - 1;
                    while (j >= s && trees[_entries[j]].body.canopyHeight < h) { _entries[j + 1] = _entries[j]; j--; }
                    _entries[j + 1] = key;
                }
                float light = world.DailyLight(c, day);
                for (int a = s; a < s + cnt; a++)
                {
                    var t = trees[_entries[a]];
                    t.intercept += light * t.absorptance * area;
                    light *= 1f - t.absorptance;
                }
            }
        }

        void AllocateWater()
        {
            Array.Clear(_demand, 0, _demand.Length);
            foreach (var t in trees)
            {
                var st = t.variant.stats;
                float vig = t.vigor, hf = 0.3f + 0.7f * t.health;
                float cap = st.rootWaterAbsorb * vig * (1f + 0.25f * st.moistureSense * vig) * t.body.roots.effectiveSurfaceArea * hf;
                t.capPerCell = cap / Mathf.Max(1, t.rootCells.Count);
                foreach (int c in t.rootCells) _demand[c] += t.capPerCell;
            }
            float area = world.CellArea;
            foreach (var t in trees)
            {
                float w = 0f;
                foreach (int c in t.rootCells)
                    w += t.capPerCell * Mathf.Min(1f, world.water[c] * area / Mathf.Max(1e-6f, _demand[c]));
                t.water = w;
            }
        }

        static float Vulnerability(float hardness) => Mathf.Pow(1f - Mathf.Clamp01(hardness / 10f), 1.5f);

        void UpdateTree(SimTree t, float dt)
        {
            var b = t.body;
            var st = t.variant.stats;
            float vig = t.vigor;
            float hf = 0.3f + 0.7f * t.health;

            // Energy: light-limited or water-limited, whichever is lower.
            float pLight = t.intercept * st.leafLightAbsorb * vig * (1f + 0.25f * st.lightSense * vig) * settings.energyPerLight * hf;
            // Cold slows growth (dormant below the dormancy temperature), so does heat. Dormant trees use less water and energy.
            float growth = TreeGrowthFactor(t.temperature);
            pLight *= growth;
            float waterUpkeep = b.waterUpkeep * t.upkeepFactor;
            float spare = t.water - waterUpkeep;
            float pWater = Mathf.Max(0f, spare) / settings.waterPerEnergy;
            float p = Mathf.Min(pLight, pWater) * world.CarbonFactor(t.cell);   // designer tools: the carbon dioxide over it (1 normally)
            t.waterLimited = pWater < pLight;
            // Short of its scarcest soil nutrient: it can only build part of what its light and water would allow.
            p *= Mathf.Lerp(settings.minNutrientIncome, 1f, Mathf.Clamp01(t.nutrientFactor));
            float upkeep = (b.energyUpkeep + b.turnover) * t.upkeepFactor;
            float potential = t.footprintArea * t.absorptance * world.SeasonLight(day);
            t.income = p;
            t.upkeep = upkeep;
            t.lightFraction = potential > 0f ? t.intercept / potential : 0f;
            t.energy += (p - upkeep) * dt;
            world.oxygenReleased += p * dt * SimWorld.OxygenPerEnergy;   // step 171: light-catching tissue releases oxygen
            world.oxygenUsed += upkeep * dt * SimWorld.OxygenPerEnergy;

            for (int k = 0; k < t.recentDamage.Length; k++) t.recentDamage[k] *= 0.8f; // remembers ~a month: the final blow decides the cause

            // Damage.
            float pest = settings.pestRate * dt * (st.leafAreaFrac * Vulnerability(st.leafHard * vig)
                                                 + st.rootAreaFrac * Vulnerability(st.rootHard * vig)
                                                 + st.barkAreaFrac * Vulnerability(st.barkHard * vig));
            float tox = t.rootToxicity <= 0f ? 0f : Mathf.Max(0f,
                t.rootToxicity * settings.toxinRate * (1f - st.toxinResist * vig) * (1f - 0.4f * st.chemicalSense * vig)
                - st.neutralization * vig * settings.neutralizeRate) * dt;
            // Self-buckling: a trunk can only hold up so much height for its thickness and stiffness.
            float hc = CriticalHeight(t);
            float collapse = b.height > 0.8f * hc ? settings.bucklingRate * (b.height / hc - 0.8f) * dt : 0f;
            float drought = spare < 0f ? settings.droughtRate * Mathf.Clamp01(-spare / Mathf.Max(1e-4f, waterUpkeep)) * dt : 0f;
            // Frost hurts leaves and thin bark; heat hurts most when the tree is short of water to cool itself.
            float cold = 0f, heat = 0f;
            if (settings.temperatureEffects)
            {
                if (t.temperature < settings.treeFrostTemp)
                    cold = settings.treeTemperatureDamage * (settings.treeFrostTemp - t.temperature) * (1f - st.frostResist * vig) * dt;
                if (t.temperature > settings.treeHeatDamageTemp)
                    heat = settings.treeTemperatureDamage * (t.temperature - settings.treeHeatDamageTemp) * (t.waterLimited ? 1f : 0.35f) * dt;
            }
            float starve = 0f;
            if (t.energy < 0f)
            {
                starve = -t.energy / Mathf.Max(1e-3f, b.cost * 0.25f);
                t.energy = 0f;
            }

            // Healing costs energy.
            float heal = st.regen * vig * (1f - t.health) * dt;
            float healCost = heal * b.cost * 0.1f;
            if (healCost > t.energy && healCost > 0f) { heal *= t.energy / healCost; healCost = t.energy; }
            t.energy -= healCost;

            Damage(t, DeathCause.Pests, pest);
            Damage(t, DeathCause.Toxins, tox);
            Damage(t, DeathCause.Drought, drought);
            Damage(t, DeathCause.Collapse, collapse);
            Damage(t, DeathCause.Cold, cold);
            Damage(t, DeathCause.Heat, heat);
            Damage(t, t.lightFraction < 0.4f ? DeathCause.Shade : t.nutrientFactor < 0.6f ? DeathCause.Malnutrition
                     : t.dormant ? DeathCause.Cold : DeathCause.Starvation, starve);
            t.health = Mathf.Min(1f, t.health + heal);
            if (t.health <= 0f) { Kill(t, null); return; }

            // Ageing, growth and reproduction.
            t.age += dt; t.stageAge += dt;
            float reserve = upkeep * settings.reserveDays;
            if (t.stage < LifeStage.Adult)
            {
                var next = t.variant.Body(t.stage + 1);
                float need = next.cost - b.cost;
                if (t.energy >= need + reserve)
                {
                    t.energy -= need;
                    SetStage(t, t.stage + 1);
                    if (t.stage == LifeStage.Adult) t.variant.reachedAdult++;
                }
            }
            else
            {
                if (t.stage == LifeStage.Adult && t.age >= st.elderAge) t.stage = LifeStage.Elder;
                if (t.stage == LifeStage.Elder)
                {
                    // Elders keep paying full upkeep while every stat of their materials wears down.
                    t.vigor -= dt / st.elderDuration;
                    if (t.vigor <= 0f) { t.vigor = 0f; Kill(t, DeathCause.OldAge); return; }
                }
                float cost = settings.reproductionCostMultiplier * t.variant.Body(LifeStage.Adult).cost;
                if (t.energy >= cost + reserve)
                {
                    t.energy -= cost;
                    Reproduce(t, cost);
                }
            }
        }

        static void Damage(SimTree t, DeathCause cause, float amount)
        {
            if (amount <= 0f) return;
            t.health -= amount;
            t.recentDamage[(int)cause] += amount;
        }

        void Kill(SimTree t, DeathCause? cause)
        {
            t.dead = true;
            if (cause.HasValue) t.deathCause = cause.Value;
            else
            {
                int best = 0;
                for (int k = 1; k < t.recentDamage.Length; k++) if (t.recentDamage[k] > t.recentDamage[best]) best = k;
                t.deathCause = (DeathCause)best;
            }
            if (t.stage == LifeStage.Elder && t.vigor < 0.6f && t.deathCause != DeathCause.Storm && t.deathCause != DeathCause.Eaten && t.deathCause < DeathCause.Disaster)
                t.deathCause = DeathCause.OldAge;
        }

        void Reproduce(SimTree t, float cost)
        {
            var v = t.variant;
            v.reproductions++;
            t.reproductions++;
            int n = settings.seedsPerReproduction;
            float babyCost = v.Body(LifeStage.Baby).cost;
            float leftover = Mathf.Max(0f, cost - n * babyCost);   // what.s left after building the babies
            // The rest is the seedlings' starting reserve (every offspring is a small body).
            float seedEnergy = leftover / n;
            for (int i = 0; i < n; i++)
            {
                float a = Rand(0f, Mathf.PI * 2f);
                float d = v.dna.genome.seedDispersal * Mathf.Sqrt(Rand(0.05f, 1f));
                var pos = t.pos + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
                _seeds.Add(new Seed { variant = v, pos = pos, energy = seedEnergy, parentId = t.id });
            }
        }

        void PlantSeed(Seed s)
        {
            int c = world.InBounds(s.pos) ? world.CellOf(s.pos) : -1;
            if (c < 0 || world.occupant[c] >= 0 || !TreeCanStand(c) || trees.Count >= settings.maxTrees) { seedsFailed++; return; }
            var v = s.variant;
            if (v.dna == null) { seedsFailed++; return; }
            s.variant.offspring++;
            if (_rng.NextDouble() < settings.mutationChance)
            {
                var dna = v.dna.Clone();
                string change = Mutator.Mutate(dna, _rng, settings.mutationStrength);
                v = NewVariant(v.line, v, dna, change);
            }
            var sprout = Spawn(v, s.pos, LifeStage.Baby, s.energy);
            if (sprout != null) sprout.parentId = s.parentId;
        }

        /// <summary>Greenhill's critical height: radius^(2/3) x (stiffness/density)^(1/3). Elders lose stiffness as they wear down.</summary>
        public float CriticalHeight(SimTree t)
        {
            var st = t.variant.stats;
            float stiffness = Mathf.Max(1e-3f, st.barkTensile * t.vigor) / Mathf.Max(1f, st.barkDensity);
            return settings.bucklingConstant * Mathf.Pow(t.body.stemRadius, 2f / 3f) * Mathf.Pow(stiffness, 1f / 3f);
        }

        void Remove(int i)
        {
            var t = trees[i];
            world.occupant[t.cell] = -1;
            Decompose(t);
            trees[i] = trees[trees.Count - 1];
            trees.RemoveAt(trees.Count - 1);
            _treeVersion++;

            deaths++;
            deathTotals[(int)t.deathCause]++;
            var v = t.variant;
            v.alive--;
            v.deaths[(int)t.deathCause]++;
            var line = v.line;
            line.alive--;

            if (v.alive == 0)
            {
                v.Retire(day);
                if (v.peakAlive >= 10)
                    Log($"{v.name} died out (peak {v.peakAlive} alive, {v.totalBorn} trees). Main cause: {MainCause(v.deaths)}.");
            }
            if (line.alive == 0 && !line.Extinct)
            {
                line.extinctDay = day;
                Log($"LINE {line.name} WENT EXTINCT. Peak {line.peakAlive}, {line.totalBorn} trees, {line.variantCount} variants, " +
                    $"{line.maxGeneration} generations.");
            }
        }

        public static string MainCause(int[] deaths)
        {
            int best = 0;
            for (int k = 1; k < deaths.Length; k++) if (deaths[k] > deaths[best]) best = k;
            return ((DeathCause)best).ToString();
        }
    }
}
