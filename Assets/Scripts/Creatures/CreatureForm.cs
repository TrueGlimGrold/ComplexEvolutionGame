using System;
using System.Collections.Generic;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.Creatures
{
    /// <summary>
    /// One heritable kind of body: its section graph (the body genome) and its brain, the numbers measured from them, and its
    /// trial results. Every mutation makes a new form. Phase 33 (steps 218-220): this is the only body model; an old-style
    /// creature from an old save or seed string is turned into a graph once, when it is read (<see cref="FromLegacy"/>).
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
        /// <summary>The numbers the simulation reads, all measured from <see cref="graph"/>.</summary>
        public CreatureBody body;
        /// <summary>Durability: what it takes to kill it (worked out from its sections, then measured by its tolerance trials).</summary>
        public DamageProfile damage;
        /// <summary>Its attacks, from its ability card (its parent's until its own trials have run).</summary>
        public AttackProfile attacks;
        /// <summary>How far and widely it sees other bodies.</summary>
        public SenseProfile senses;
        /// <summary>Its trial results. Step 227: once measured, its bite (kg a day) is the bite trial's.</summary>
        public Body.Trials.AbilityCard ability { get => _ability; set { _ability = value; ApplyBite(); senses = null; } }
        [NonSerialized] Body.Trials.AbilityCard _ability;
        public static bool MeasuredBite = false;   // (designer 2026-12-16: intake comes from the intake surface, never the attack trial)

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
                foreach (var s in graph.sections) _windArea += 2f * s.MaxRadius * Mathf.Max(s.Length, 2f * s.MaxRadius) * (1f - Body.BodyMeasure.BuriedShare(s));
            }
            return 0.6f * speed * speed * _windArea;
        }
        [NonSerialized] float _windArea = -1f;

        /// <summary>Step 230: once its tolerance trials have run, its health is what they measured.</summary>
        public static bool MeasuredHealth = true;
        void ApplyBite()
        {
            if (_ability == null || body == null) return;
            if (MeasuredHealth && _ability.tolerance != null)
                damage = DamageProfile.Measured(_ability.tolerance.bluntHealth, _ability.tolerance.sharpHealth);
            if (body.biteRate <= 0f || !MeasuredBite || _ability.biteKgPerDay <= 0f) return;
            body.biteRate = _ability.biteKgPerDay;
        }

        /// <summary>
        /// Step 207c (designer, 2026-12-09): how long it lives grows in proportion to its mass: its tissues' lifespan times its mass
        /// over <see cref="LifespanReferenceKg"/> (a body of that mass lives as long as its tissues; twice as heavy, twice as long).
        /// </summary>
        public float Lifespan => !LifespanByMass ? body.lifespanDays
            : LifespanMassPower == 1f ? body.lifespanDays * Mathf.Max(1e-3f, body.mass) / LifespanReferenceKg
            : body.lifespanDays * Mathf.Pow(Mathf.Max(1e-12f, body.mass) / LifespanReferenceKg, LifespanMassPower);   // (designer 2026-12-17: tried with the fourth root of its mass)
        public static bool LifespanByMass = true;
        /// <summary>Cached: how well its intake tissue takes in each nutrient from the ground (Soil.GroundAsFood).</summary>
        [NonSerialized] public float[] intakeEfficiency;
        /// <summary>The power of its mass its lifespan goes with (1: in proportion; 0.25: the fourth root, 16 times lighter lives half as long).</summary>
        public static float LifespanMassPower = 1f;
        public static float LifespanReferenceKg = 8f;   // about the founders' mass (still 8.7 kg, mover 7.8 kg): they live as long as their tissues, as before
        /// <summary>Step 207a: its parent, while its own trials wait until one of its bodies has young (null: followed).</summary>
        [NonSerialized] public CreatureForm trialsParent;
        public int alive, totalBorn;
        /// <summary>kg eaten by all bodies of this form, by <see cref="FoodKind"/>.</summary>
        public readonly float[] dietKg = new float[FoodKinds.Count];

        /// <summary>The neural network that chooses what the body does (part of its genes, mutates with the body).</summary>
        public CreatureBrain brain;

        /// <summary>Its body: the truth for everything it is and can do.</summary>
        public Body.BodyGraph graph;
        /// <summary>Kept for old callers: every form runs on its exact body.</summary>
        public bool Exact => graph != null;
        /// <summary>Its length and radius (m), measured from its own sections.</summary>
        public float Length => Mathf.Max(1e-6f, stats.length);   // (designer 2026-12-16: no size floor; only never zero)
        public float Radius => Mathf.Max(1e-7f, stats.radius / 1.04f);
        /// <summary>Its genes as text (the body genome with its brain; exact).</summary>
        public string Genome => Body.BodyGenome.Of(graph, BrainGenesOf(brain)).ExportExact(name);

        public static Genes BrainGenesOf(CreatureBrain brain) { var g = new Genes(); BrainGenes.Put(g, brain); return g; }

        /// <summary>A form that runs on this body (copied), with this brain (or the founder brain).</summary>
        public static CreatureForm FromGraph(Body.BodyGraph g, CreatureBrain brain = null)
        {
            g = g.Clone();
            g.Reattach();   // the skeleton rule: every section hangs from its parent
            var f = new CreatureForm
            {
                graph = g, mutation = "",
                brain = brain != null ? brain.Clone() : CreatureBrain.Founder(new System.Random(BrainGenes.FounderSeed)),
            };
            f.Rebuild();
            return f;
        }

        /// <summary>An unregistered copy (the same body and brain, its own copies of them).</summary>
        public CreatureForm Copy() { var c = FromGraph(graph, brain); c.name = name; c.mutation = mutation; return c; }

        /// <summary>A form from an old-style creature (old saves and seed strings): turned into a graph, once.</summary>
        public static CreatureForm FromLegacy(LegacyCreature c)
        {
            c.bone ??= TissueDefaults.Bone(); c.cartilage ??= TissueDefaults.Cartilage(); c.fat ??= TissueDefaults.Fat(); c.chitin ??= TissueDefaults.Chitin();
            return FromGraph(Body.BodyConvert.FromCreature(c), c.brain);
        }

        /// <summary>Its own measurements of its body.</summary>
        [NonSerialized] public Body.BodyStats stats;
        /// <summary>Phase 19, step 185: its light-catching surface (m² × light absorption, above the ground) and its soil-taking
        /// surface (m² × water absorption, below it), at full size.</summary>
        public float lightCapture, soilUptake;
        /// <summary>Step 184: soil-taking tissue in the ground. It takes water and minerals there, and stays where it is.</summary>
        public bool rooted;
        /// <summary>Height (m) and how far it spreads above and below the ground at full size.</summary>
        public float height, spread, rootSpread;

        /// <summary>
        /// Step 215 (designer, 2026-12-09): its health is one number worked out from its own sections and their tissues: each
        /// tissue's mass times how well it holds together (tough and strong tissue more), the whole growing with size like the old
        /// hit points (mass to the 2/3). The tolerance trials (steps 228-230) measure it once run.
        /// </summary>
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
        /// The outer layer's thickness factor and the health factor of a moving body and of a body in the ground. They were fitted
        /// once (before Phase 33) so each founder stood the blows its old many-part profile stood; the tolerance trials measure
        /// every body's health once they have run.
        /// </summary>
        const float FitMovingLayer = 1.5987798f, FitMovingHp = 0.804901958f, FitRootedLayer = 37.4999924f, FitRootedHp = 10.1111107f;

        DamageProfile ExactDamage()
        {
            bool r = stats.rooted;
            float layer = r ? FitRootedLayer : FitMovingLayer, hp = r ? FitRootedHp : FitMovingHp;
            return DamageProfile.Whole(hp * HitPointsOf(graph, stats), OuterLayer(graph, layer));
        }

        /// <summary>Walking speed (m/s in its trials) to the simulation's speed, and walking cost to work per metre (fitted once on the old default creature).</summary>
        public static float ExactSpeedScale = 1.03f, ExactCostScale = 1.12f;

        /// <summary>Energy per day the brain costs. Phase 19: a brain is a share of its body, so a body smaller than the old default
        /// creature has a smaller (cheaper) brain; a bigger one pays what the default did.</summary>
        public float BrainEnergyPerDay(Sim.SimSettings s) =>
            s.creatureBrains && brain != null ? brain.EnergyPerDay(s.brainEnergyPerNeuron, s.brainEnergyPerConnection) * Mathf.Min(1f, body.mass / CreatureBody.DefaultMass) : 0f;

        /// <summary>kg per day of each <see cref="CreatureNutrition.Tracked"/> nutrient the body uses up.</summary>
        public float[] dailyNeeds;
        /// <summary>Fraction of each tracked nutrient in food that it takes in.</summary>
        public float[] absorption;
        /// <summary>How much of each tracked nutrient the body can store (set by the population from its settings).</summary>
        public float[] storeCapacity;
        /// <summary>Oxygen it can take in from open air and from water, as multiples of its need (step 171).</summary>
        public float breatheAir = Breathing.SkinAir, breatheWater;
        /// <summary>Real kg of each of <see cref="Soil.Nutrients"/> in the body (returned to the ground when it rots).</summary>
        public float[] soilContent;

        /// <summary>The old default creature's raw warmth (the yardstick for <see cref="Sim.SimSettings.creatureWarmth"/>).</summary>
        public static float DefaultWarmthRaw => CreatureBody.DefaultWarmthRaw;

        /// <summary>Degrees its body runs above the air.</summary>
        public float Warmth(Sim.SimSettings s) => s.creatureWarmth * body.warmthRaw / DefaultWarmthRaw;

        /// <summary>Phase 25: what its temperature trial found (run on first use).</summary>
        [NonSerialized] public TemperatureCard temperature;
        public TemperatureCard TemperatureOf(Sim.SimSettings s) => temperature ??= TemperatureTrial.Run(this, s);

        /// <summary>Measures everything again from its body.</summary>
        public void Rebuild()
        {
            var m = stats = Body.BodyMeasure.Measure(graph);
            lightCapture = m.lightCapture;
            soilUptake = m.soilUptake;
            rooted = m.rooted;
            height = m.height; spread = Mathf.Max(0.3f, m.spread); rootSpread = Mathf.Max(0.3f, m.rootSpread);
            body = CreatureBody.Measure(graph, m, Radius);
            damage = ExactDamage();   // step 215
            attacks = null;
            senses = null;
            temperature = null; _windArea = -1f;
            Breathing.Capacity(graph, body.outer, out breatheAir, out breatheWater);
            storeCapacity = null;
            Nutrition();
            ApplyBite();
        }

        /// <summary>
        /// Phase 19: what it needs, whether it can eat, and what is in it, from its own tissues: a body with no intake surface
        /// can't eat, and a body of light-catching tissue needs what that tissue uses.
        /// </summary>
        void Nutrition()
        {
            var m = stats; var g = graph;
            int n = CreatureNutrition.Count;
            dailyNeeds = new float[n];
            for (int i = 0; i < n; i++)
            {
                var nut = CreatureNutrition.Tracked[i];
                if (nut == Nutrient.Oxygen) { dailyNeeds[i] = body.energyUpkeep * Sim.SimWorld.OxygenPerEnergy; continue; }
                float sum = 0f;
                for (int t = 0; t < g.tissues.Count; t++) sum += m.layers[t].mass * CreatureBody.KMass * g.tissues[t].GetMaintenance(nut);
                dailyNeeds[i] = sum;
            }
            var gutTissue = CreatureBody.DigestingTissue(g, m);
            absorption = m.canEat && gutTissue != null ? CreatureNutrition.Efficiencies(gutTissue) : new float[n];
            absorption[CreatureNutrition.OxygenIndex] = 0f;   // nothing breathes through food
            soilContent = new float[Soil.Count];
            for (int k = 0; k < soilContent.Length; k++)
            {
                var nut = Soil.Nutrients[k];
                float sum = 0f;
                for (int t = 0; t < g.tissues.Count; t++) sum += m.layers[t].mass * CreatureBody.KMass * g.tissues[t].GetComposition(nut);
                soilContent[k] = sum;
            }
        }

        public void SetReserves(float reserveDays, float waterDays) =>
            storeCapacity = CreatureNutrition.Capacities(dailyNeeds, reserveDays, waterDays, Breathing.HoldDays(body.mass));

        /// <summary>Joints of its body.</summary>
        public int Joints => stats.jointCount;

        /// <summary>Metres per sim day: its trials' walking (or running) speed times the seconds a day it spends moving.</summary>
        /// <summary>Step 229c: the card a body of this form goes by: its wounded card when it is 50% or more of the way to dead
        /// (once measured), otherwise its card.</summary>
        public Body.Trials.AbilityCard CardFor(bool wounded) => wounded && _ability?.wounded != null ? _ability.wounded : _ability;

        [NonSerialized] AttackProfile _woundedAttacks;
        [NonSerialized] Body.Trials.AbilityCard _woundedFrom;
        /// <summary>Step 229c: its attacks as its wounded card measured them, for a body 50% or more of the way to dead.</summary>
        public AttackProfile AttacksFor(bool wounded)
        {
            var w = wounded ? _ability?.wounded : null;
            if (w == null) return attacks;
            if (_woundedFrom != w) { var p = AttackProfile.FromCard(w, stats?.intakeSection ?? -1); _woundedAttacks = p; _woundedFrom = w; }
            return _woundedAttacks;
        }

        public float SpeedPerDay(float crawlSecondsPerDay, bool wounded)
        {
            var a = CardFor(wounded);
            return a != null ? Mathf.Max(a.walk > 0f ? a.walk : a.run, 0f) * ExactSpeedScale * crawlSecondsPerDay : 0f;
        }

        public float SpeedPerDay(float crawlSecondsPerDay) =>
            ability != null ? Mathf.Max(ability.walk > 0f ? ability.walk : ability.run, 0f) * ExactSpeedScale * crawlSecondsPerDay : 0f;

        /// <summary>Metres its recorded walk covers per cycle (for the animation only, so the feet don't skate).</summary>
        public float CycleDistance => 0.25f * Length;

        /// <summary>
        /// The colour others see (Phase 20 step 195): its outer tissue's, which can evolve (hue and shade), or else the colour that
        /// tissue's properties give.
        /// </summary>
        public Color OuterColour
        {
            get
            {
                var t = graph.sections.Count > 0 ? graph.Outer(graph.sections[0]) : null;
                if (t == null) return Color.grey;
                return t.hue >= 0f ? SkinColorOf(t.hue, t.shade) : PropertyColour.OfTissue(t);
            }
        }

        /// <summary>An evolved outer colour (hue, shade).</summary>
        public static Color SkinColorOf(float hue, float shade) =>
            Color.HSVToRGB(Mathf.Repeat(hue, 1f), Mathf.Lerp(0.55f, 0.15f, Mathf.Abs(shade - 0.5f) * 2f), Mathf.Lerp(0.08f, 0.97f, shade));

        /// <summary>Energy per metre: dragging the body along (mass) plus the muscle work its walk needed per metre in its trials.</summary>
        public float MoveCostPerMetre(Sim.SimSettings s) => body.moveCostPerMetre +
            (ability != null ? (ability.walkCostPerMetre > 0f ? ability.walkCostPerMetre : ability.runCostPerMetre) * ExactCostScale : 0f) * s.energyPerMuscleKJ * 0.001f;
    }
}
