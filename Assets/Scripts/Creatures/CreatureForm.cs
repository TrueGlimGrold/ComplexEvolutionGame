using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// One heritable kind of creature body (like a tree Variant): body plan + three tissues + brain, the stats derived
    /// from them, and the walk it learned in its gait races. Every mutation makes a new form, which has to race again.
    /// All plain data: its <see cref="genome"/> (base seed + a few deltas) rebuilds it exactly.
    /// </summary>
    public class CreatureForm
    {
        public int id;
        public string name;
        public CreatureForm parent;
        /// <summary>The other parent, for a form made by crossing two forms (sexual reproduction); null for a mutant.</summary>
        public CreatureForm parent2;
        public string mutation;          // what changed from the parent ("" for the founder)
        public float bornYear;
        public CreaturePlan plan;
        public Tissue gut, muscle, skin;
        /// <summary>Tissues of the optional layers. Always carried in the DNA (so a layer can appear by mutation); only used when the plan has that layer.</summary>
        public Tissue bone, cartilage, fat, chitin;
        public CreatureBody body;
        public Gait gait;
        /// <summary>Durability: every part that can be hit and what it takes to disable it or kill (worked out from the body).</summary>
        public DamageProfile damage;
        /// <summary>Attacks from its attack trial (an estimate, or the parent's, until the trial has run).</summary>
        public AttackProfile attacks;
        public bool attackPending;
        /// <summary>How far and widely it senses other creatures (worked out on first use; its looking trial refines it).</summary>
        public SenseProfile senses;
        /// <summary>Phase 15 ability card (null until its trials have run, and only with SimSettings.abilityCards).</summary>
        /// <summary>Its trial results. Step 227: once measured, its bite (kg a day) is the bite trial's, not worked out from its gut.</summary>
        public Body.Trials.AbilityCard ability { get => _ability; set { _ability = value; ApplyBite(); } }
        [System.NonSerialized] Body.Trials.AbilityCard _ability;
        public static bool MeasuredBite = true;
        /// <summary>
        /// Step 227b: the force (N) wind of <paramref name="speed"/> m/s puts on it: air pressure (½ ρ v², ρ = 1.2) on the side it
        /// shows the wind (each section's length times its width, the part above the ground).
        /// </summary>
        public float WindForce(float speed)
        {
            if (speed <= 0f) return 0f;
            if (_windArea < 0f)
            {
                _windArea = 0f;
                if (graph != null) foreach (var s in graph.sections) _windArea += 2f * s.MaxRadius * Mathf.Max(s.Length, 2f * s.MaxRadius) * (1f - Body.BodyMeasure.BuriedShare(s));
                else _windArea = 2f * Radius * Length;
            }
            return 0.6f * speed * speed * _windArea;
        }
        [System.NonSerialized] float _windArea = -1f;

        /// <summary>Step 230: once its tolerance trials have run, an exact body's health is what they measured.</summary>
        public static bool MeasuredHealth = true;
        void ApplyBite()
        {
            if (_ability == null || body == null) return;
            if (MeasuredHealth && graph != null && _ability.tolerance != null)
                damage = DamageProfile.Measured(_ability.tolerance.bluntHealth, _ability.tolerance.sharpHealth);
            if (body.biteRate <= 0f || !MeasuredBite || _ability.biteKgPerDay <= 0f) return;
            body.biteRate = _ability.biteKgPerDay;
        }
        public bool lookPending;
        /// <summary>The compact genome: which starting creature it descends from plus the genes that differ.</summary>
        public CreatureGenome genome;
        /// <summary>True while its own gait race is still queued: it walks with its parent's gait until then.</summary>
        public bool gaitPending;
        /// <summary>
        /// Step 207c (designer, 2026-12-09): how long it lives grows in proportion to its mass: its tissues' lifespan times its mass
        /// over <see cref="LifespanReferenceKg"/> (a body of that mass lives as long as its tissues; twice as heavy, twice as long).
        /// </summary>
        public float Lifespan => LifespanByMass ? body.lifespanDays * Mathf.Max(1e-3f, body.mass) / LifespanReferenceKg : body.lifespanDays;
        public static bool LifespanByMass = true;
        public static float LifespanReferenceKg = 8f;   // about the founders' mass (still 8.7 kg, mover 7.8 kg): they live as long as their tissues, as before
        /// <summary>Step 207a: its parent, while its own trials wait until one of its bodies has young (null: followed).</summary>
        [System.NonSerialized] public CreatureForm trialsParent;
        public int alive, totalBorn;
        /// <summary>kg eaten by all creatures of this form, by <see cref="FoodKind"/> (leaves, bark, fruit, meat).</summary>
        public readonly float[] dietKg = new float[FoodKinds.Count];
        public readonly List<string> gaitHistory = new List<string>();

        /// <summary>The neural network that chooses what the creature does (part of its DNA, mutates with the body).</summary>
        public CreatureBrain brain;

        /// <summary>
        /// Designer tool 3 / step 1 of the exact-body switch: the creature's exact body. When set, it is the truth: abilities and
        /// movement come from the trials of this body (no worm gait races), offspring are mutations of it, it is drawn as it is,
        /// and its mass, build cost, upkeep, lifespan and healing are measured from it. The plan and tissues above are fitted
        /// to it (<see cref="Body.BodyConvert.ToCreature"/>) only for the numbers that still come from them (layers for nutrition,
        /// damage and senses).
        /// </summary>
        public Body.BodyGraph graph;
        public bool Exact => graph != null;
        /// <summary>Step 216: its length and radius (m), measured from its own sections (an old-style form: its plan's).</summary>
        public float Length => stats != null ? Mathf.Max(0.2f, stats.length) : plan.length;
        public float Radius => stats != null ? Mathf.Max(0.03f, stats.radius / 1.04f) : plan.radius;

        /// <summary>A form that runs on this exact body (copied), with this brain (or the founder brain).</summary>
        public static CreatureForm FromGraph(Body.BodyGraph g, CreatureBrain brain = null)
        {
            g = g.Clone();
            g.Reattach();   // the skeleton rule: every section hangs from its parent
            var f = Body.BodyConvert.ToCreature(g, brain);
            f.graph = g;
            f.Rebuild();
            f.genome = CreatureGenome.Of(f, 0);
            return f;
        }

        static float _kMass = -1f, _kCost, _kUpkeep, _kLife, _kRegen, _kHeat;
        /// <summary>Scales from the body model's measurements to this engine's numbers, fixed by the default creature (so it is the same in both).</summary>
        static void Calibrate()
        {
            if (_kMass > 0f) return;
            _kMass = 1f;   // (guards against re-entry while the default is built)
            var d = CreateDefault();
            var m = Body.BodyMeasure.Measure(Body.BodyConvert.FromCreature(d));
            float K(float a, float b) => b > 1e-9f ? a / b : 1f;
            _kCost = K(d.body.cost, m.cost); _kUpkeep = K(d.body.energyUpkeep, m.energyUpkeep);
            _kLife = K(d.body.lifespanDays, m.lifespanDays); _kRegen = K(d.body.regen, m.regen);
            _kHeat = K(d.body.heatConductance, m.heatConductance);
            _kMass = K(d.body.mass, m.mass);
        }

        /// <summary>Phase 19: the exact body's own measurements (null for a classic form).</summary>
        [System.NonSerialized] public Body.BodyStats stats;
        /// <summary>Phase 19, step 185: its light-catching surface (m² × light absorption, above the ground) and its soil-taking
        /// surface (m² × water absorption, below it), at full size.</summary>
        public float lightCapture, soilUptake;
        /// <summary>Step 184: soil-taking tissue in the ground. It takes water and minerals there, and stays where it is.</summary>
        public bool rooted;
        /// <summary>Height (m) and how far it spreads above and below the ground at full size.</summary>
        public float height, spread, rootSpread;

        void ApplyExact()
        {
            Calibrate();
            var m = stats = Body.BodyMeasure.Measure(graph);
            lightCapture = m.lightCapture;
            soilUptake = m.soilUptake;
            rooted = m.rooted;
            height = m.height; spread = Mathf.Max(0.3f, m.spread); rootSpread = Mathf.Max(0.3f, m.rootSpread);
            body.mass = m.mass * _kMass; body.cost = m.cost * _kCost; body.energyUpkeep = m.energyUpkeep * _kUpkeep;
            body.lifespanDays = m.lifespanDays * _kLife; body.regen = m.regen * _kRegen;
            // Its warmth: the heat its own upkeep makes over what its own surface loses (not the worm model's).
            if (m.heatConductance > 0f) { body.heatConductance = m.heatConductance * _kHeat; body.warmthRaw = body.energyUpkeep / Mathf.Max(1e-4f, body.heatConductance); }
        }

        /// <summary>
        /// Step 215 (designer, 2026-12-09): an exact body's health is one number worked out from its own sections and their
        /// tissues: each tissue's mass times how well it holds together (tough and strong tissue more), the whole growing with size
        /// like the old hit points (mass to the 2/3). Fitted once so the default body has the hit points its old many-part profile
        /// gave it in effect. The tolerance trials (steps 228-229) will measure it instead.
        /// </summary>
        public static bool ExactHealth = true;
        public static bool ExactHealthRooted = true;


        public static float HitPointsOf(Body.BodyGraph g, Body.BodyStats m)
        {
            float held = 0f;
            for (int t = 0; t < g.tissues.Count && t < m.layers.Length; t++)
            {
                var tis = g.tissues[t];
                held += m.layers[t].mass * (0.6f + 0.08f * tis.toughness) * (1f + tis.tensileStrength / 100f);
            }
            return Durability.HpPerKg * Mathf.Pow(Mathf.Max(1e-4f, held), 2f / 3f);
        }

        /// <summary>
        /// The outer tissue of its main section, which soaks up part of every blow before it reaches the health (as skin did),
        /// its thickness times <paramref name="k"/>.
        /// </summary>
        public static LayerHit[] OuterLayer(Body.BodyGraph g, float k = 1f)
        {
            if (g == null || g.sections.Count == 0) return new LayerHit[0];
            var s = g.sections[0];
            int n = s.layers.Count;
            if (n == 0) return new LayerHit[0];
            var l = s.layers[n - 1];
            float inner = n > 1 ? s.layers[n - 2].outer : 0f;
            return new[] { new LayerHit { kind = LayerKind.Skin, tissue = g.tissues[l.tissue], thickness = k * Mathf.Max(0f, l.outer - inner) * s.MaxRadius * l.fill } };
        }

        /// <summary>
        /// The two fitted factors of one kind of body (moving, or in the ground): its outer layer's thickness, so it stops what the
        /// fitting body's old outermost segment stopped (the mean of blunt and sharp), and its health, so that behind that layer it
        /// stands the blows its old many-part profile stood. Fitted once. The tolerance trials (steps 228-229) will measure both.
        /// </summary>
        struct HealthFit { public float layer, hp; }
        static HealthFit _fitMoving, _fitRooted;
        static bool _fitting;

        static HealthFit Fit(Body.BodyGraph g, DamageProfile old)
        {
            var fit = new HealthFit { layer = 1f, hp = 1f };
            var oldLayers = old.parts[0].layers;
            var newLayers = OuterLayer(g);
            float ratio = 1f; int n = 0;
            for (int t = 0; t < DamageProfile.Types; t++)
            {
                float o = Durability.Needed(0f, oldLayers, (DamageType)t), w = Durability.Needed(0f, newLayers, (DamageType)t);
                if (o > 1e-6f && w > 1e-6f) { ratio *= o / w; n++; }
            }
            fit.layer = n > 0 ? Mathf.Pow(ratio, 1f / n) : 1f;
            float raw = HitPointsOf(g, Body.BodyMeasure.Measure(g));
            float had = old.EffectiveHp();
            float eff = DamageProfile.Whole(raw, OuterLayer(g, fit.layer)).EffectiveHp();
            fit.hp = eff > 1e-6f ? had / eff : 1f;
            return fit;
        }

        DamageProfile ExactDamage()
        {
            if (_fitMoving.hp <= 0f && !_fitting)
            {
                _fitting = true;   // (the fitting bodies are built with the factors at 1)
                var d = CreateDefault();
                _fitMoving = Fit(Body.BodyConvert.FromCreature(d), d.damage);
                var rf = FromGraph(Body.Founders.Rooted());
                _fitRooted = Fit(rf.graph, DamageProfile.Compute(rf.body));
                _fitting = false;
            }
            var fit = _fitting ? new HealthFit { layer = 1f, hp = 1f } : (stats ?? Body.BodyMeasure.Measure(graph)).rooted ? _fitRooted : _fitMoving;
            return DamageProfile.Whole(fit.hp * HitPointsOf(graph, stats ?? Body.BodyMeasure.Measure(graph)), OuterLayer(graph, fit.layer));
        }

        /// <summary>Walking speed (m/s in its trials) to this engine's gait-race speed, and walking cost to race work per metre (fixed by the default creature).</summary>
        public static float ExactSpeedScale = 1.03f, ExactCostScale = 1.12f;   // measured by ExactBodyTests (4 seeds)

        /// <summary>
        /// A form from plain parts (copied). With <paramref name="register"/> the parts become a genome base (a
        /// founder), so the form's genome is just that base's seed with no deltas.
        /// </summary>
        public static CreatureForm Create(CreaturePlan plan, Tissue gut, Tissue muscle, Tissue skin, CreatureBrain brain = null, bool register = true,
                                          Tissue bone = null, Tissue cartilage = null, Tissue fat = null, Tissue chitin = null)
        {
            var f = new CreatureForm
            {
                plan = plan.Clone(), gut = gut.Clone(), muscle = muscle.Clone(), skin = skin.Clone(), mutation = "",
                bone = (bone ?? TissueDefaults.Bone()).Clone(), cartilage = (cartilage ?? TissueDefaults.Cartilage()).Clone(),
                fat = (fat ?? TissueDefaults.Fat()).Clone(), chitin = (chitin ?? TissueDefaults.Chitin()).Clone(),
                brain = brain != null ? brain.Clone() : CreatureBrain.Founder(new System.Random(CreatureGenome.FounderBrainSeed)),
            };
            f.Rebuild();
            if (register)
                f.genome = new CreatureGenome(CreatureGenome.RegisterBase(f), null);
            return f;
        }

        /// <summary>A founder from tissue assets (they are only read: the form keeps plain copies).</summary>
        public static CreatureForm Create(CreaturePlan plan, TissueMaterial gut, TissueMaterial muscle, TissueMaterial skin) =>
            Create(plan, gut.ToTissue(), muscle.ToTissue(), skin.ToTissue());

        /// <summary>The built-in default founder (genome base 0), needing no assets at all.</summary>
        public static CreatureForm CreateDefault() => new CreatureGenome(0, null).ToForm();

        /// <summary>An exact copy of the heritable parts (same genome), ready to be mutated.</summary>
        public CreatureForm CloneDNA()
        {
            if (graph != null) { var e = FromGraph(graph, brain); e.genome = genome; return e; }
            var f = Create(plan, gut, muscle, skin, brain, false, bone, cartilage, fat, chitin);
            f.genome = new CreatureGenome(genome.baseSeed, (GeneDelta[])genome.deltas?.Clone());
            return f;
        }

        /// <summary>Recomputes the compact genome after a mutation (against the same base).</summary>
        public void UpdateGenome() => genome = CreatureGenome.Of(this, genome.baseSeed);

        /// <summary>Energy per day the brain costs.</summary>
        /// <summary>Phase 19: a brain is a share of its body, so a body smaller than the old default creature has a smaller (cheaper)
        /// brain; a bigger one pays what the default did.</summary>
        public float BrainEnergyPerDay(Sim.SimSettings s) =>
            s.creatureBrains && brain != null ? brain.EnergyPerDay(s.brainEnergyPerNeuron, s.brainEnergyPerConnection) * BrainScale : 0f;
        static float _defaultMass = -1f;
        float BrainScale => Exact ? Mathf.Min(1f, body.mass / (_defaultMass > 0f ? _defaultMass : (_defaultMass = Mathf.Max(1e-3f, CreateDefault().body.mass)))) : 1f;

        /// <summary>kg per day of each <see cref="CreatureNutrition.Tracked"/> nutrient the body uses up.</summary>
        public float[] dailyNeeds;
        /// <summary>Fraction of each tracked nutrient in food that the gut takes in.</summary>
        public float[] absorption;
        /// <summary>How much of each tracked nutrient the body can store (set by the population from its settings).</summary>
        public float[] storeCapacity;
        /// <summary>Oxygen it can take in from open air and from water, as multiples of its need (step 171).</summary>
        public float breatheAir = Breathing.SkinAir, breatheWater;
        /// <summary>Real kg of each of <see cref="Soil.Nutrients"/> in the body (returned to the ground when it rots).</summary>
        public float[] soilContent;

        static float _defaultWarmth = -1f;
        /// <summary>The default creature's raw warmth (the yardstick for <see cref="Sim.SimSettings.creatureWarmth"/>).</summary>
        public static float DefaultWarmthRaw => _defaultWarmth > 0f ? _defaultWarmth : (_defaultWarmth = Mathf.Max(1e-4f, CreateDefault().body.warmthRaw));

        /// <summary>Degrees its body runs above the air.</summary>
        public float Warmth(Sim.SimSettings s) => s.creatureWarmth * body.warmthRaw / DefaultWarmthRaw;

        /// <summary>Phase 25: what its temperature trial found (run on first use).</summary>
        [System.NonSerialized] public TemperatureCard temperature;
        public TemperatureCard TemperatureOf(Sim.SimSettings s) => temperature ??= TemperatureTrial.Run(this, s);

        public void Rebuild()
        {
            plan.EnsureSegments();
            body = CreatureBody.Build(plan, gut, muscle, skin, bone, cartilage, fat, chitin);
            if (graph != null) ApplyExact();
            damage = graph != null && ExactHealth && (!rooted || ExactHealthRooted) ? ExactDamage() : DamageProfile.Compute(body);   // step 215
            attacks = null;
            senses = null;
            temperature = null; _windArea = -1f;
            dailyNeeds = CreatureNutrition.DailyNeeds(body);
            absorption = CreatureNutrition.Efficiencies(gut);
            absorption[CreatureNutrition.OxygenIndex] = 0f;   // nothing breathes through food
            Breathing.Capacity(body, out breatheAir, out breatheWater);
            storeCapacity = null;
            soilContent = new float[Soil.Count];
            for (int k = 0; k < soilContent.Length; k++)
            {
                var n = Soil.Nutrients[k];
                soilContent[k] = body.LayerSum(l => l.stats.mass * l.tissue.GetComposition(n));
            }
            if (graph != null) ExactNutrition();
        }

        /// <summary>
        /// Phase 19: what an exact body needs, whether it can eat, and what is in it, from its own tissues (not from the worm
        /// fitted to it): a body with no mouth and gut can't eat, and a body of light-catching tissue needs what that tissue uses.
        /// </summary>
        void ExactNutrition()
        {
            var m = stats; var g = graph;
            int n = CreatureNutrition.Count;
            dailyNeeds = new float[n];
            for (int i = 0; i < n; i++)
            {
                var nut = CreatureNutrition.Tracked[i];
                if (nut == Organism.Nutrient.Oxygen) { dailyNeeds[i] = body.energyUpkeep * Sim.SimWorld.OxygenPerEnergy; continue; }
                float sum = 0f;
                for (int t = 0; t < g.tissues.Count; t++) sum += m.layers[t].mass * _kMass * g.tissues[t].GetMaintenance(nut);
                dailyNeeds[i] = sum;
            }
            // Eating needs a mouth with gut tissue behind it; the gut tissue with the most volume does the digesting.
            Tissue gutTissue = null; float most = 0f;
            for (int t = 0; t < g.tissues.Count; t++)
                if (g.tissues[t].type == Organism.TissueType.Gut && m.volume[t] > most) { most = m.volume[t]; gutTissue = g.tissues[t]; }
            if (gutTissue == null && m.canEat)   // Phase 20: with no gut, the tissue that takes things in digests too
                for (int t = 0; t < g.tissues.Count; t++)
                    if (g.tissues[t].intake > 0f && m.volume[t] > most) { most = m.volume[t]; gutTissue = g.tissues[t]; }
            absorption = m.canEat && gutTissue != null ? CreatureNutrition.Efficiencies(gutTissue) : new float[n];
            absorption[CreatureNutrition.OxygenIndex] = 0f;
            body.biteRate = m.canEat ? 10f * Mathf.Pow(Mathf.Max(0f, m.gutVolume) / 0.0367f, 2f / 3f) : 0f;
            ApplyBite();
            for (int k = 0; k < soilContent.Length; k++)
            {
                var nut = Soil.Nutrients[k];
                float sum = 0f;
                for (int t = 0; t < g.tissues.Count; t++) sum += m.layers[t].mass * _kMass * g.tissues[t].GetComposition(nut);
                soilContent[k] = sum;
            }
        }

        public void SetReserves(float reserveDays, float waterDays) =>
            storeCapacity = CreatureNutrition.Capacities(dailyNeeds, reserveDays, waterDays, Breathing.HoldDays(body.mass));

        public int Joints => body.jointBend.Length;
        /// <summary>Joints its walk drives: body joints plus one per limb part (the size of its gait genome).</summary>
        public int GaitJoints => body.GaitJoints;

        /// <summary>Metres per sim day: race speed (m/s) times the seconds per day the creature spends crawling (longer with a bigger heart).</summary>
        public float SpeedPerDay(float crawlSecondsPerDay) =>
            UsesCard ? (ability != null ? Mathf.Max(ability.walk > 0f ? ability.walk : ability.run, 0f) * ExactSpeedScale * crawlSecondsPerDay * body.endurance : 0f)
                     : gait.Moves ? gait.Speed * crawlSecondsPerDay * body.endurance : 0f;

        /// <summary>Moves as its ability card says: every exact body, and (Phase 19: no more gait races) an old-style form without a walk.</summary>
        bool UsesCard => Exact || gait == null;

        /// <summary>
        /// The colour others see (Phase 20 step 195): its outer tissue's, which can evolve (hue and shade), or else the colour that
        /// tissue's properties give. An old-style body shows its skin colour genes.
        /// </summary>
        public Color OuterColour
        {
            get
            {
                if (Exact && graph != null && graph.sections.Count > 0)
                {
                    var t = graph.Outer(graph.sections[0]);
                    if (t != null) return t.hue >= 0f ? CreaturePlan.SkinColorOf(t.hue, t.shade) : Organism.PropertyColour.OfTissue(t);
                }
                return plan.SkinColor;
            }
        }

        /// <summary>Energy per metre: dragging the body along (mass) plus the muscle work its walk needed per metre in the race.</summary>
        public float MoveCostPerMetre(Sim.SimSettings s) => body.moveCostPerMetre +
            (UsesCard ? (ability != null ? (ability.walkCostPerMetre > 0f ? ability.walkCostPerMetre : ability.runCostPerMetre) * ExactCostScale : 0f) : gait.workPerMetre) * s.energyPerMuscleKJ * 0.001f;

        /// <summary>Temporary tissue assets for looking at this form in the Inspector (made on demand, never saved).</summary>
        public TissueMaterial[] InspectTissues() =>
            new[] { TissueMaterial.ForInspection(gut), TissueMaterial.ForInspection(muscle), TissueMaterial.ForInspection(skin) };

        /// <summary>Nothing to free any more (tissues are plain data); kept so callers don't need to change.</summary>
        public void Destroy() { }
    }

    /// <summary>The mutable numbers of a creature: body plan (geometry) and its three layers (materials).</summary>
    public static class CreatureTraits
    {
        sealed class T
        {
            public string name; public float min, max; public bool integer, geometry, layer, additive, colour; public float weight = 1f;
            public Func<CreatureForm, float> get; public Action<CreatureForm, float> set;
            /// <summary>A structural mutation (add/duplicate/remove a part) instead of a number: returns what changed, or null.</summary>
            public Func<CreatureForm, System.Random, string> custom;
        }

        static readonly List<T> All = Build();

        static List<T> Build()
        {
            var list = new List<T>();
            void G(string n, float min, float max, Func<CreatureForm, float> get, Action<CreatureForm, float> set, bool integer = false) =>
                list.Add(new T { name = n, min = min, max = max, integer = integer, geometry = true, get = get, set = set });
            // Values that can be negative (angles): mutated by adding, not multiplying.
            void A(string n, float min, float max, Func<CreatureForm, float> get, Action<CreatureForm, float> set) =>
                list.Add(new T { name = n, min = min, max = max, geometry = true, additive = true, get = get, set = set });
            void M(string n, float min, float max, Func<CreatureForm, float> get, Action<CreatureForm, float> set) =>
                list.Add(new T { name = n, min = min, max = max, geometry = false, get = get, set = set });

            G("Body length", 0.5f, 5f, f => f.plan.length, (f, v) => f.plan.length = v);
            G("Body radius", 0.05f, 0.6f, f => f.plan.radius, (f, v) => f.plan.radius = v);
            G("Gut size", 0.15f, 0.75f, f => f.plan.gutFraction, (f, v) => f.plan.gutFraction = v);
            G("Muscle size", 0.25f, 0.96f, f => f.plan.muscleFraction, (f, v) => f.plan.muscleFraction = v);
            G("Mouth opening", 0.2f, 1f, f => f.plan.mouthOpening, (f, v) => f.plan.mouthOpening = v);
            G("Joint count", 1, 3, f => f.plan.joints.Count, SetJointCount, true);
            G("Joint position", 0.15f, 0.85f, f => f.plan.joints[0].position, (f, v) => f.plan.joints[0].position = v);
            G("Joint max bend", 10f, 150f, f => f.plan.joints[0].maxBend, (f, v) => { foreach (var j in f.plan.joints) j.maxBend = v; });
            G("Joint bend span", 0.5f, 4f, f => f.plan.joints[0].bendLength, (f, v) => { foreach (var j in f.plan.joints) j.bendLength = v; });
            // Optional layers: 0 = absent. A mutation can grow a new layer (from 0) or lose one (see Mutate).
            void Layer(string n, LayerKind k) =>
                list.Add(new T { name = n, min = 0f, max = 0.3f, geometry = true, layer = true, get = f => f.plan.Thickness(k), set = (f, v) => f.plan.SetThickness(k, v) });
            Layer("Bone layer", LayerKind.Bone);
            Layer("Cartilage layer", LayerKind.Cartilage);
            Layer("Fat layer", LayerKind.Fat);
            Layer("Chitin layer", LayerKind.Chitin);
            // Each segment's own shape (tail first; up to 4 segments). Segments the body doesn't have are skipped.
            for (int s = 0; s < 4; s++)
            {
                int seg = s;
                string sn = seg == 0 ? "Tail segment" : $"Segment {seg + 1}";
                float Get(CreatureForm f, Func<SegmentShape, float> g) => seg < f.plan.SegmentCount ? g(f.plan.Segment(seg)) : 1f;
                void Set(CreatureForm f, Action<SegmentShape> a) { f.plan.EnsureSegments(); if (seg < f.plan.segments.Count) a(f.plan.segments[seg]); }
                int first = list.Count;
                G($"{sn} thickness", 0.4f, 2f, f => Get(f, x => x.radius), (f, v) => Set(f, x => x.radius = v));
                G($"{sn} muscle", 0.3f, 3f, f => Get(f, x => x.muscle), (f, v) => Set(f, x => x.muscle = v));
                G($"{sn} fat", 0.05f, 3f, f => Get(f, x => x.fat), (f, v) => Set(f, x => x.fat = v));
                G($"{sn} armour", 0.05f, 3f, f => Get(f, x => x.armour), (f, v) => Set(f, x => x.armour = v));
                for (int k = first; k < list.Count; k++) list[k].weight = 0.25f;   // 16 segment traits: don't let them crowd out the rest
            }

            // Organs and the mouth's shape. Eyes can be lost (and regrown from nothing), like a layer.
            list.Add(new T { name = "Eye size", min = 0f, max = 0.4f, geometry = true, layer = true, get = f => f.plan.eyeSize, set = (f, v) => f.plan.eyeSize = v });
            G("Heart size", 0.2f, 4f, f => f.plan.heartSize, (f, v) => f.plan.heartSize = v);
            G("Mouth sharpness", 0f, 1f, f => f.plan.mouthSharpness, (f, v) => f.plan.mouthSharpness = v);
            A("Eye placement", 0f, 1f, f => f.plan.eyeAngle, (f, v) => f.plan.eyeAngle = v);
            list.Add(new T { name = "Skin toxin", min = 0f, max = 1f, geometry = true, layer = true, get = f => f.plan.toxin, set = (f, v) => f.plan.toxin = v });
            // Skin colour (roadmap step 122): the hue wraps round the colour wheel. Left out of the pool when the setting is off.
            list.Add(new T { name = "Skin hue", min = -0.5f, max = 1.5f, geometry = true, additive = true, colour = true, get = f => f.plan.skinHue, set = (f, v) => f.plan.skinHue = Mathf.Repeat(v, 1f) });
            list.Add(new T { name = "Skin shade", min = 0f, max = 1f, geometry = true, additive = true, colour = true, get = f => f.plan.skinShade, set = (f, v) => f.plan.skinShade = v });
            // Parental investment (roadmap step 95): few big babies or many small ones.
            G("Baby size", 0.05f, 0.6f, f => f.plan.birthSize, (f, v) => f.plan.birthSize = v);

            // Limbs: add / duplicate / remove (one structural trait), then each limb's own numbers (resize, move, reshape).
            list.Add(new T { name = "Limbs", geometry = true, weight = 1f, custom = MutateLimbs });
            for (int i = 0; i < CreaturePlan.MaxLimbs; i++)
            {
                int li = i;
                string ln = $"Limb {li + 1}";
                float Get(CreatureForm f, Func<LimbDef, float> g) => li < f.plan.limbs.Count ? g(f.plan.limbs[li]) : 0f;
                void Set(CreatureForm f, Action<LimbDef> a) { if (li < f.plan.limbs.Count) a(f.plan.limbs[li]); }
                int first = list.Count;
                G($"{ln} position", 0.05f, 0.95f, f => Get(f, l => l.position), (f, v) => Set(f, l => l.position = v));
                A($"{ln} angle", -90f, 90f, f => Get(f, l => l.angle), (f, v) => Set(f, l => l.angle = v));
                A($"{ln} sweep", -70f, 70f, f => Get(f, l => l.sweep), (f, v) => Set(f, l => l.sweep = v));
                G($"{ln} parts", 1, 3, f => Get(f, l => l.parts), (f, v) => Set(f, l => l.parts = Mathf.Clamp(Mathf.RoundToInt(v), 1, 3)), true);
                G($"{ln} length", 0.05f, 1f, f => Get(f, l => l.length), (f, v) => Set(f, l => l.length = v));
                G($"{ln} thickness", 0.1f, 0.8f, f => Get(f, l => l.thickness), (f, v) => Set(f, l => l.thickness = v));
                G($"{ln} taper", 0.2f, 1f, f => Get(f, l => l.taper), (f, v) => Set(f, l => l.taper = v));
                G($"{ln} joint bend", 10f, 150f, f => Get(f, l => l.maxBend), (f, v) => Set(f, l => l.maxBend = v));
                for (int k = first; k < list.Count; k++) list[k].weight = 0.12f;
            }

            M("Muscle tensile strength", 0.05f, 2f, f => f.muscle.tensileStrength, (f, v) => f.muscle.tensileStrength = v);
            M("Muscle elasticity", 0.05f, 1f, f => f.muscle.elasticity, (f, v) => f.muscle.elasticity = v);
            M("Muscle density", 600f, 1600f, f => f.muscle.density, (f, v) => f.muscle.density = v);
            M("Skin grip", 0.02f, 1f, f => f.skin.grip, (f, v) => f.skin.grip = v);
            M("Skin elasticity", 0.05f, 1f, f => f.skin.elasticity, (f, v) => f.skin.elasticity = v);
            M("Skin density", 600f, 1600f, f => f.skin.density, (f, v) => f.skin.density = v);
            M("Skin thermal conductivity", 0.03f, 1.5f, f => f.skin.thermalConductivity, (f, v) => f.skin.thermalConductivity = v);
            M("Gut hardness", 0.2f, 10f, f => f.gut.hardness, (f, v) => f.gut.hardness = v);
            M("Gut elasticity", 0.05f, 1f, f => f.gut.elasticity, (f, v) => f.gut.elasticity = v);
            M("Gut energy absorption", 0.05f, 3f, f => f.gut.GetAbsorption(Nutrient.Sunlight), (f, v) => f.gut.SetAbsorption(Nutrient.Sunlight, v));
            M("Gut protein absorption", 0.02f, 3f, f => f.gut.GetAbsorption(Nutrient.Protein), (f, v) => f.gut.SetAbsorption(Nutrient.Protein, v));
            M("Gut poison resistance", 0f, 1f, f => f.gut.chemicalResistance.poison, (f, v) => f.gut.chemicalResistance.poison = v);
            M("Bone hardness", 1f, 10f, f => f.bone.hardness, (f, v) => f.bone.hardness = v);
            M("Bone density", 1000f, 2500f, f => f.bone.density, (f, v) => f.bone.density = v);
            M("Cartilage elasticity", 0.05f, 1f, f => f.cartilage.elasticity, (f, v) => f.cartilage.elasticity = v);
            M("Fat thermal conductivity", 0.03f, 0.6f, f => f.fat.thermalConductivity, (f, v) => f.fat.thermalConductivity = v);
            M("Fat elasticity", 0.05f, 1f, f => f.fat.elasticity, (f, v) => f.fat.elasticity = v);
            M("Chitin hardness", 1f, 10f, f => f.chitin.hardness, (f, v) => f.chitin.hardness = v);
            M("Chitin elasticity", 0.01f, 0.5f, f => f.chitin.elasticity, (f, v) => f.chitin.elasticity = v);
            // Uptake of the other nutrients the body needs (each costs upkeep, like any absorption).
            // Breathing (step 171): oxygen uptake through the skin (lungs, gills) and how much of it comes from water.
            M("Skin oxygen absorption", 0f, Tissue.ReferenceAbsorption(Nutrient.Oxygen) * 6f, f => f.skin.GetAbsorption(Nutrient.Oxygen), (f, v) => f.skin.SetAbsorption(Nutrient.Oxygen, v));
            M("Skin water breathing", 0f, 1f, f => f.skin.waterBreathing, (f, v) => f.skin.waterBreathing = v);
            foreach (var n in CreatureNutrition.Tracked)
            {
                if (n == Nutrient.Protein || n == Nutrient.Oxygen) continue;
                var nut = n;
                float max = Tissue.ReferenceAbsorption(nut) * 6f;
                M($"Gut {nut.ToString().ToLower()} absorption", 0f, max, f => f.gut.GetAbsorption(nut), (f, v) => f.gut.SetAbsorption(nut, v));
            }
            return list;
        }

        /// <summary>Spreads the joints evenly when one is added or lost.</summary>
        static void SetJointCount(CreatureForm f, float v)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(v), 1, 3);
            var proto = f.plan.joints[0];
            var joints = new List<JointDef>();
            for (int i = 0; i < n; i++)
            {
                var j = proto.Clone();
                j.position = n == 1 ? proto.position : (i + 1f) / (n + 1f);
                joints.Add(j);
            }
            f.plan.joints = joints;
            f.plan.EnsureSegments();
        }

        static float R(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

        /// <summary>Grows a new limb (a small bud), duplicates one (a copy further along the body) or loses one.</summary>
        static string MutateLimbs(CreatureForm f, System.Random rng)
        {
            var limbs = f.plan.limbs;
            double roll = rng.NextDouble();
            if (limbs.Count > 0 && (roll < 0.35 || limbs.Count >= CreaturePlan.MaxLimbs && roll < 0.6))
            {
                int i = rng.Next(limbs.Count);
                limbs.RemoveAt(i);
                return $"lost limb {i + 1}";
            }
            if (limbs.Count >= CreaturePlan.MaxLimbs) return null;
            if (limbs.Count > 0 && roll < 0.6)
            {
                int i = rng.Next(limbs.Count);
                var copy = limbs[i].Clone();
                copy.position = Mathf.Clamp(copy.position + (rng.NextDouble() < 0.5 ? -1f : 1f) * R(rng, 0.12f, 0.3f), 0.05f, 0.95f);
                limbs.Add(copy);
                return $"limb {i + 1} duplicated (new limb {limbs.Count} at {copy.position:0.00} of the body)";
            }
            var l = new LimbDef
            {
                position = R(rng, 0.15f, 0.85f), angle = R(rng, -85f, -20f), sweep = R(rng, -30f, 30f), paired = rng.NextDouble() < 0.8,
                parts = 1 + rng.Next(3), length = R(rng, 0.08f, 0.3f), thickness = R(rng, 0.15f, 0.4f), taper = R(rng, 0.4f, 0.9f), maxBend = R(rng, 30f, 90f),
            };
            limbs.Add(l);
            return $"grew {(l.paired ? "a pair of limbs" : "a limb")} ({l.parts} part{(l.parts == 1 ? "" : "s")}, {l.length * f.plan.length:0.00} m) at {l.position:0.00} of the body";
        }

        /// <summary>Mutates 1-2 traits (body plan or material, 50/50) and rebuilds the body. Returns what changed.</summary>
        /// <param name="colour">Whether the skin colour genes can mutate (off: exactly the choices of the game before they existed).</param>
        public static string Mutate(CreatureForm f, System.Random rng, float strength, bool colour = true)
        {
            int count = 1 + (rng.NextDouble() < 0.3 ? 1 : 0);
            var sb = new StringBuilder();
            int done = 0, attempts = 0;
            while (done < count && attempts++ < 20)
            {
                bool geo = rng.NextDouble() < 0.5;
                var pool = All.FindAll(t => t.geometry == geo && (colour || !t.colour));
                float totalW = 0f; foreach (var x in pool) totalW += x.weight;
                float pick = (float)rng.NextDouble() * totalW;
                var t = pool[pool.Count - 1];
                foreach (var x in pool) { pick -= x.weight; if (pick <= 0f) { t = x; break; } }
                if (t.custom != null)
                {
                    string what = t.custom(f, rng);
                    if (what == null) continue;
                    if (sb.Length > 0) sb.Append("; ");
                    sb.Append(what);
                    done++;
                    continue;
                }
                float old = t.get(f);
                float nv;
                if (t.layer && old > 0f && rng.NextDouble() < 0.25) nv = 0f;   // the layer is lost
                else if (t.integer) nv = old + (rng.NextDouble() < 0.5 ? -1 : 1);
                else if (t.additive) nv = old + GaitGenome.Gauss(rng) * strength * (t.max - t.min) * 0.25f;
                else if (old <= 1e-4f) nv = Mathf.Abs(GaitGenome.Gauss(rng)) * strength * Mathf.Min(t.max - t.min, 1f) * 0.5f;
                else nv = old * Mathf.Exp(GaitGenome.Gauss(rng) * strength);
                nv = Mathf.Clamp(nv, t.min, t.max);
                if (t.integer) nv = Mathf.Round(nv);
                if (t.layer && nv < 0.01f) nv = 0f;   // too thin to be a layer
                t.set(f, nv);
                float actual = t.get(f);
                if (Mathf.Abs(actual - old) < 1e-6f) continue;
                if (sb.Length > 0) sb.Append("; ");
                sb.Append(t.name).Append(' ').Append(Fmt(old)).Append(" -> ").Append(Fmt(actual));
                done++;
            }
            f.gut.RecalculateDerived(); f.muscle.RecalculateDerived(); f.skin.RecalculateDerived();
            f.bone.RecalculateDerived(); f.cartilage.RecalculateDerived(); f.fat.RecalculateDerived(); f.chitin.RecalculateDerived();
            f.Rebuild();
            return sb.ToString();
        }

        static string Fmt(float v)
        {
            float a = Mathf.Abs(v);
            string fmt = a >= 100 ? "0" : a >= 10 ? "0.#" : a >= 1 ? "0.##" : "0.###";
            return v.ToString(fmt, CultureInfo.InvariantCulture);
        }
    }
}
