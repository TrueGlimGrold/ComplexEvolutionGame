using System;
using System.Collections.Generic;
using Evolution.Creatures;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>One number recorded once a year (an average trait), from <see cref="start"/> on.</summary>
    [Serializable]
    public class TraitSeries
    {
        public string name, unit;
        public int start = -1;
        public List<float> values = new List<float>();
        public void Add(int year, float v) { if (start < 0) start = year; values.Add(v); }
    }

    /// <summary>A species' head count at the end of each year, from the year it was first seen.</summary>
    [Serializable]
    public class SpeciesSeries
    {
        public int id;
        public string name;
        public Color color;
        public int start;
        public List<int> counts = new List<int>();
        public bool ended;
    }

    /// <summary>
    /// What the graphs show (roadmap step 114): every species' population and the average traits of the living creatures
    /// and trees, recorded at the end of each simulated year. Read-only towards the simulation (it never changes a result)
    /// and saved with the world.
    /// </summary>
    [Serializable]
    public class SimHistory
    {
        public List<SpeciesSeries> species = new List<SpeciesSeries>();
        public List<TraitSeries> creatureTraits = new List<TraitSeries>();
        public List<TraitSeries> treeTraits = new List<TraitSeries>();

        public static readonly (string name, string unit)[] CreatureTraitNames =
        {
            ("Body mass", "kg"), ("Length", "m"), ("Walking speed", "m/day"), ("Sight range", "m"), ("Hearing range", "m"),
            ("Attack readiness", ""), ("Avoid danger", ""), ("Brain neurons", ""), ("Limb parts", ""), ("Weapons", ""),
            ("Litter size", ""), ("Birth size", "%"), ("Lifespan", "years"), ("Camouflage", "%"), ("Skin toxin", "%"),
        };

        public static readonly (string name, string unit)[] TreeTraitNames =
        {
            ("Adult height", "m"), ("Crown radius", "m"), ("Root reach", "m"), ("Wood density", "kg/m³"), ("Leaf light absorption", ""),
            ("Seed dispersal", "m"), ("Thorns", "%"), ("Leaf toxin", "%"), ("Adulthood lasts", "years"),
        };

        static void Ensure(List<TraitSeries> list, (string name, string unit)[] names)
        {
            for (int i = list.Count; i < names.Length; i++) list.Add(new TraitSeries { name = names[i].name, unit = names[i].unit });
        }

        /// <summary>Records this year (call once at the end of each year).</summary>
        public void Record(EvolutionSim sim)
        {
            int year = Mathf.RoundToInt(sim.Years);
            RecordTrees(sim, year);
            if (sim.creatures != null && sim.creatures.arrived) { RecordCreatures(sim, year); RecordSpecies(sim.creatures, year); }
        }

        void RecordTrees(EvolutionSim sim, int year)
        {
            Ensure(treeTraits, TreeTraitNames);
            var sum = new double[TreeTraitNames.Length];
            int n = 0;
            foreach (var v in sim.variants)
            {
                if (v.alive <= 0 || v.dna == null) continue;
                var b = v.Body(LifeStage.Adult);
                var g = v.dna.genome;
                float[] x =
                {
                    b.height, b.crownRadius, b.rootRadius, v.dna.bark.density, v.stats.leafLightAbsorb,
                    g.seedDispersal, g.thorns * 100f, g.leafToxin * 100f, v.stats.elderAge / EvolutionSim.DaysPerYear,
                };
                for (int k = 0; k < x.Length; k++) sum[k] += x[k] * v.alive;
                n += v.alive;
            }
            if (n == 0) return;
            for (int k = 0; k < sum.Length; k++) treeTraits[k].Add(year, (float)(sum[k] / n));
        }

        void RecordCreatures(EvolutionSim sim, int year)
        {
            Ensure(creatureTraits, CreatureTraitNames);
            var cp = sim.creatures;
            var s = sim.settings;
            var sum = new double[CreatureTraitNames.Length];
            int n = 0;
            foreach (var f in cp.forms)
            {
                if (f.alive <= 0) continue;
                var b = f.body;
                var sen = f.senses;   // only read: working it out here could queue a trial and change the run
                float[] x =
                {
                    b.mass, f.plan.length, f.SpeedPerDay(s.crawlSecondsPerDay), sen?.sightRange ?? 0f, sen?.hearingRange ?? 0f,
                    f.brain?.W(CreatureActivity.Attack, CreatureBrain.Bias) ?? 0f, f.brain?.W(CreatureActivity.Avoid, CreatureBrain.Danger) ?? 0f, f.brain?.Hidden ?? 0, b.limbParts.Length, b.weapons.Length,
                    cp.LitterSize(f), f.plan.birthSize * 100f, b.lifespanDays / EvolutionSim.DaysPerYear, f.plan.camouflage * 100f, f.plan.toxin * 100f,
                };
                for (int k = 0; k < x.Length; k++) sum[k] += x[k] * f.alive;
                n += f.alive;
            }
            if (n == 0) return;
            for (int k = 0; k < sum.Length; k++) creatureTraits[k].Add(year, (float)(sum[k] / n));
        }

        void RecordSpecies(CreaturePopulation cp, int year)
        {
            foreach (var sp in cp.species)
            {
                var ser = species.Find(x => x.id == sp.id);
                if (ser == null)
                {
                    if (sp.alive <= 0) continue;
                    ser = new SpeciesSeries { id = sp.id, name = sp.name, start = year, color = CreatureViews.FormColor(sp.type) };
                    species.Add(ser);
                }
                if (ser.ended) { if (sp.alive <= 0) continue; ser.ended = false; }
                // Pad any years it was missing (it came back), then this year's count.
                while (ser.start + ser.counts.Count < year) ser.counts.Add(0);
                ser.counts.Add(sp.alive);
                if (sp.alive <= 0) ser.ended = true;
            }
        }
    }
}
