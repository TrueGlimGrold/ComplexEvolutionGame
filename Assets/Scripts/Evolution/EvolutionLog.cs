using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// <summary>
    /// Records a run to a folder:
    ///   events.txt       - extinctions, spreading mutations (as they happen)
    ///   population.csv   - one row per year: bodies alive, and how many catch light, eat and move; forms and species alive
    ///   gait_races.csv   - every gait race: why it ran, all 10 variant distances, whether the walk changed
    ///   gait_animations/ - keyframes of every walk that was saved (one looping cycle per file)
    ///   body_forms.csv   - every body form: parent, mutation, success, abilities
    /// </summary>
    public class EvolutionLog : IDisposable
    {
        public readonly string folder;
        readonly EvolutionSim _sim;
        readonly StreamWriter _events, _population;
        StreamWriter _gaits;
        Creatures.CreaturePopulation _creatures;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string DefaultRoot =>
            Application.isEditor ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "SimulationLogs"))
                                 : Path.Combine(Application.persistentDataPath, "SimulationLogs");

        public EvolutionLog(EvolutionSim sim, string root = null)
        {
            _sim = sim;
            folder = Path.Combine(root ?? DefaultRoot, "Run_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            Directory.CreateDirectory(folder);

            _events = new StreamWriter(Path.Combine(folder, "events.txt"), false, Encoding.UTF8);
            foreach (var e in sim.recentEvents) _events.WriteLine(e);
            sim.OnEvent += (day, msg) => _events.WriteLine($"Year {day / EvolutionSim.DaysPerYear:0.0}: {msg}");

            _population = new StreamWriter(Path.Combine(folder, "population.csv"), false, Encoding.UTF8);
            _population.WriteLine("year,bodies,catch_light,eat,move,forms_alive,species_alive,born,starved,killed");
            sim.OnYear += WriteYear;
            if (sim.creatures != null) AttachCreatures(sim.creatures);
        }

        /// <summary>
        /// Starts recording creature gait races: gait_races.csv (one row per race, all 10 variant distances) and
        /// gait_animations/ (the keyframes of every walk that was saved).
        /// </summary>
        public void AttachCreatures(Creatures.CreaturePopulation pop)
        {
            if (pop == null || _creatures == pop) return;
            _creatures = pop;
            _gaits = new StreamWriter(Path.Combine(folder, "gait_races.csv"), false, Encoding.UTF8);
            _gaits.WriteLine("year,form,parent,reason,winner_variant,animation_changed,previous_best_m,best_m,sim_speed_m_per_day,cycle_m,cycle_s," +
                             string.Join(",", Enumerable.Range(1, Creatures.GaitLab.Variants).Select(i => "variant" + i + "_m")) + ",form_mutation,winning_walk");
            foreach (var r in pop.races) WriteRace(r);
            pop.OnRace += WriteRace;
        }

        void WriteRace(Creatures.GaitRaceRecord r)
        {
            var f = r.form;
            var g = f.gait;
            _gaits.WriteLine(string.Join(",", new[]
            {
                r.year.ToString("0.0", Inv), f.name, f.parent?.name ?? "", r.reason, (r.winner + 1).ToString(Inv), r.changed ? "yes" : "no",
                float.IsNaN(r.oldDistance) ? "" : r.oldDistance.ToString("0.000", Inv), r.newDistance.ToString("0.000", Inv),
                r.speedPerDay.ToString("0.00", Inv), g.cycleDistance.ToString("0.0000", Inv), g.genome.period.ToString("0.000", Inv),
                string.Join(",", Enumerable.Range(0, Creatures.GaitLab.Variants).Select(i => i < r.distances.Length ? r.distances[i].ToString("0.000", Inv) : "")),
                Csv(f.mutation), Csv(g.genome.Describe()),
            }));
            _gaits.Flush();
            if (r.changed) WriteAnimation(f, g, r);
        }

        /// <summary>One looping gait cycle: every segment's bone position and rotation at each keyframe (creature space, +Z forward).</summary>
        void WriteAnimation(Creatures.CreatureForm f, Creatures.Gait g, Creatures.GaitRaceRecord r)
        {
            string dir = Path.Combine(folder, "gait_animations");
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            sb.AppendLine($"# Walk of creature form {f.name}, saved in year {r.year:0.0} ({r.reason}). Race: {r.newDistance:0.00} m in 10 s. " +
                          $"Cycle: {g.genome.period:0.00} s, {g.cycleDistance * 100:0.0} cm forward per cycle. {g.genome.Describe()}");
            sb.AppendLine("frame,time_s,segment,pos_x,pos_y,pos_z,rot_x,rot_y,rot_z,rot_w");
            for (int k = 0; k < Creatures.Gait.Frames; k++)
                for (int s = 0; s < g.segments; s++)
                {
                    var p = g.pos[k * g.segments + s]; var q = g.rot[k * g.segments + s];
                    sb.AppendLine(string.Join(",", k.ToString(Inv), (g.genome.period * k / Creatures.Gait.Frames).ToString("0.0000", Inv), s.ToString(Inv),
                        p.x.ToString("0.0000", Inv), p.y.ToString("0.0000", Inv), p.z.ToString("0.0000", Inv),
                        q.x.ToString("0.00000", Inv), q.y.ToString("0.00000", Inv), q.z.ToString("0.00000", Inv), q.w.ToString("0.00000", Inv)));
                }
            File.WriteAllText(Path.Combine(dir, $"{f.name}_race{g.races}.csv"), sb.ToString());
        }

        void WriteForms()
        {
            if (_creatures == null) return;
            var sb = new StringBuilder("id,name,parent,born_year,status,alive,total_born,mass_kg,sections,joints,height_m,sim_speed_m_per_day,abilities,mutation\n");
            foreach (var f in _creatures.forms)
            {
                var b = f.body;
                sb.AppendLine(string.Join(",", f.id.ToString(Inv), f.name, f.parent?.name ?? "", f.bornYear.ToString("0.0", Inv), f.alive > 0 ? "alive" : "extinct",
                    f.alive.ToString(Inv), f.totalBorn.ToString(Inv), b.mass.ToString("0.##", Inv), (f.graph?.sections.Count ?? 0).ToString(Inv), f.Joints.ToString(Inv),
                    f.height.ToString("0.00", Inv), f.SpeedPerDay(_sim.settings.crawlSecondsPerDay).ToString("0.00", Inv), Csv(f.stats?.Abilities()), Csv(f.mutation)));
            }
            File.WriteAllText(Path.Combine(folder, "body_forms.csv"), sb.ToString());
        }

        void WriteYear()
        {
            var cp = _sim.creatures;
            int alive = 0, light = 0, eat = 0, move = 0;
            if (cp != null)
                foreach (var c in cp.creatures)
                {
                    if (c.dead) continue;
                    alive++;
                    if (c.form.lightCapture > 0f) light++;
                    if (c.form.body.biteRate > 0f) eat++;
                    if (cp.CanMove(c)) move++;
                }
            _population.WriteLine($"{(int)_sim.Years},{alive},{light},{eat},{move},{cp?.FormsAlive ?? 0},{cp?.SpeciesAlive ?? 0},{cp?.born ?? 0},{cp?.starved ?? 0},{cp?.killed ?? 0}");
            if ((int)_sim.Years % 10 == 0) { _population.Flush(); _events.Flush(); }
            if ((int)_sim.Years % 50 == 0) WriteSnapshot();
        }

        /// <summary>Rewrites body_forms.csv with the current state.</summary>
        public void WriteSnapshot()
        {
            _events.Flush();
            _population.Flush();
            WriteForms();
        }

        static string Csv(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        public void Dispose()
        {
            try { WriteSnapshot(); } catch (Exception e) { Debug.LogException(e); }
            _sim.OnYear -= WriteYear;
            _events.Dispose();
            _population.Dispose();
            if (_creatures != null) _creatures.OnRace -= WriteRace;
            _gaits?.Dispose();
        }
    }
}
