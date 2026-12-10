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
    ///   body_forms.csv   - every body form: parent, mutation, success, abilities
    /// </summary>
    public class EvolutionLog : IDisposable
    {
        public readonly string folder;
        readonly EvolutionSim _sim;
        readonly StreamWriter _events, _population;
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
        /// Follows a creature population (its forms are written with the yearly records).
        /// </summary>
        public void AttachCreatures(Creatures.CreaturePopulation pop)
        {
            if (pop == null || _creatures == pop) return;
            _creatures = pop;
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
        }
    }
}
