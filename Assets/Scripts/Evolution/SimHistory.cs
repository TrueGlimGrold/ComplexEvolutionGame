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
    /// What the graphs show (roadmap step 114): every species' population and the average traits of the living bodies,
    /// recorded at the end of each simulated year. Read-only towards the simulation (it never changes a result)
    /// and saved with the world.
    /// </summary>
    [Serializable]
    public class SimHistory
    {
        static float ShadeOf(Color c) { Color.RGBToHSV(c, out _, out _, out float v); return v; }

        public List<SpeciesSeries> species = new List<SpeciesSeries>();
        public List<TraitSeries> creatureTraits = new List<TraitSeries>();
        /// <summary>Step 248: how diverse life is, every year (see <see cref="DiversityNames"/>).</summary>
        public List<TraitSeries> diversity = new List<TraitSeries>();

        public static readonly (string name, string unit)[] DiversityNames =
        {
            ("Species alive", ""), ("Body plans (sections and joints)", ""), ("Body plans (tissue mix)", ""), ("Most sections", ""), ("Changes since the founder", "mean"),
        };

        public static readonly (string name, string unit)[] CreatureTraitNames =
        {
            ("Body mass", "kg"), ("Length", "m"), ("Walking speed", "m/day"), ("Sight range", "m"), ("Field of view", "°"),
            ("Attack readiness", ""), ("Avoid danger", ""), ("Brain neurons", ""), ("Limb parts", ""), ("Ways to attack", ""),
            ("Litter size", ""), ("Birth size", "%"), ("Lifespan", "years"), ("Outer shade", "%"), ("Skin toxin", "%"),
        };

        static void Ensure(List<TraitSeries> list, (string name, string unit)[] names)
        {
            for (int i = list.Count; i < names.Length; i++) list.Add(new TraitSeries { name = names[i].name, unit = names[i].unit });
        }

        /// <summary>Records this year (call once at the end of each year).</summary>
        public void Record(EvolutionSim sim)
        {
            int year = Mathf.RoundToInt(sim.Years);
            if (sim.creatures != null) { RecordCreatures(sim, year); RecordSpecies(sim.creatures, year); RecordDiversity(sim.creatures, year); }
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
                    b.mass, f.Length, f.SpeedPerDay(s.crawlSecondsPerDay), sen?.sightRange ?? 0f, sen?.fieldOfView ?? 0f,
                    f.brain?.W(CreatureActivity.Attack, CreatureBrain.Bias) ?? 0f, f.brain?.W(CreatureActivity.Avoid, CreatureBrain.Danger) ?? 0f, f.brain?.Hidden ?? 0, b.limbParts.Length, f.attacks?.attacks.Count ?? 0,
                    cp.LitterSize(f), f.plan.birthSize * 100f, f.Lifespan / EvolutionSim.DaysPerYear, ShadeOf(f.OuterColour) * 100f, f.plan.toxin * 100f,
                };
                for (int k = 0; k < x.Length; k++) sum[k] += x[k] * f.alive;
                n += f.alive;
            }
            if (n == 0) return;
            for (int k = 0; k < sum.Length; k++) creatureTraits[k].Add(year, (float)(sum[k] / n));
        }

        /// <summary>
        /// Step 248: species alive; distinct body plans, by number of sections and joints and by the mix of tissue kinds; the
        /// body with most sections; and how far life has drifted from its founders (the mean number of changes, form to form,
        /// back to a founder, over every living body).
        /// </summary>
        void RecordDiversity(CreaturePopulation cp, int year)
        {
            diversity ??= new List<TraitSeries>();
            Ensure(diversity, DiversityNames);
            int species = 0;
            foreach (var sp in cp.species) if (sp.alive > 0) species++;
            var plans = new HashSet<long>();
            var mixes = new HashSet<string>();
            int most = 0; double drift = 0; int n = 0;
            var kinds = new List<int>();
            foreach (var f in cp.forms)
            {
                if (f.alive <= 0) continue;
                var g = f.graph;
                if (g != null)
                {
                    int joints = 0;
                    foreach (var s in g.sections) if (s.parent >= 0 && s.joint != null && s.joint.kind != Body.JointKind.Fused) joints++;
                    plans.Add((long)g.sections.Count << 32 | (uint)joints);
                    most = Mathf.Max(most, g.sections.Count);
                    kinds.Clear();
                    foreach (var s in g.sections) foreach (var l in s.layers) if (l.tissue >= 0 && l.tissue < g.tissues.Count) { int k = (int)g.tissues[l.tissue].type; if (!kinds.Contains(k)) kinds.Add(k); }
                    kinds.Sort();
                    mixes.Add(string.Join(",", kinds));
                }
                int depth = 0;
                for (var p = f.parent; p != null && depth < 100000; p = p.parent) depth++;
                drift += (double)depth * f.alive; n += f.alive;
            }
            diversity[0].Add(year, species);
            diversity[1].Add(year, plans.Count);
            diversity[2].Add(year, mixes.Count);
            diversity[3].Add(year, most);
            diversity[4].Add(year, n > 0 ? (float)(drift / n) : 0f);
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
