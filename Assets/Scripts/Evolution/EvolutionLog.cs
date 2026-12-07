using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Records a run to a folder:
    ///   events.txt       - extinctions, spreading mutations (as they happen)
    ///   population.csv   - one row per year: totals, life stages, and population of every line
    ///   lines.csv        - summary per tree line
    ///   variants.csv     - every variant (genotype): parent, mutation, success, causes of death, all trait values
    ///   family_tree.txt  - readable tree of which variants came from which, and which survived
    ///   gait_races.csv   - every creature gait race: why it ran, all 10 variant distances, whether the walk changed
    ///   gait_animations/ - keyframes of every walk that was saved (one looping cycle per file)
    ///   creature_forms.csv - every creature body form: parent, mutation, success, walk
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
            _population.WriteLine("year,total,babies,adolescents,adults,elders,variants_alive,creatures,tree_kg_eaten," +
                                  string.Join(",", sim.lines.Select(l => "line_" + l.name)));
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
            var sb = new StringBuilder("id,name,parent,born_year,status,alive,total_born,mass_kg,joints,body_length_m,joint_bend_deg,race_best_m,sim_speed_m_per_day,races,walk_improvements,mutation\n");
            foreach (var f in _creatures.forms)
            {
                var b = f.body;
                sb.AppendLine(string.Join(",", f.id.ToString(Inv), f.name, f.parent?.name ?? "", f.bornYear.ToString("0.0", Inv), f.alive > 0 ? "alive" : "extinct",
                    f.alive.ToString(Inv), f.totalBorn.ToString(Inv), b.mass.ToString("0", Inv), f.Joints.ToString(Inv), b.plan.length.ToString("0.00", Inv),
                    (b.jointBend.Length > 0 ? b.jointBend[0] * Mathf.Rad2Deg : 0f).ToString("0", Inv), (f.gait?.raceDistance ?? 0f).ToString("0.000", Inv),
                    f.SpeedPerDay(_sim.settings.crawlSecondsPerDay).ToString("0.00", Inv), (f.gait?.races ?? 0).ToString(Inv), (f.gait?.improvements ?? 0).ToString(Inv), Csv(f.mutation)));
            }
            File.WriteAllText(Path.Combine(folder, "creature_forms.csv"), sb.ToString());
        }

        void WriteYear()
        {
            int[] stages = new int[4];
            foreach (var t in _sim.trees) stages[(int)t.stage]++;
            int variantsAlive = _sim.variants.Count(v => v.alive > 0);
            var cp = _sim.creatures;
            _population.WriteLine($"{(int)_sim.Years},{_sim.trees.Count},{stages[0]},{stages[1]},{stages[2]},{stages[3]},{variantsAlive}," +
                                  $"{(cp != null ? cp.creatures.Count : 0)},{(cp != null ? cp.treeKgEaten : 0):0}," +
                                  string.Join(",", _sim.lines.Select(l => l.alive)));
            if ((int)_sim.Years % 10 == 0) { _population.Flush(); _events.Flush(); }
            if ((int)_sim.Years % 50 == 0) WriteSnapshot();
        }

        /// <summary>Rewrites lines.csv, variants.csv and family_tree.txt with the current state.</summary>
        public void WriteSnapshot()
        {
            _events.Flush();
            _population.Flush();
            WriteLines();
            WriteVariants();
            WriteFamilyTree();
            WriteForms();
        }

        void WriteLines()
        {
            var sb = new StringBuilder();
            sb.AppendLine("line,status,extinct_year,alive,peak_alive,total_trees,variants,max_generation,best_variant");
            foreach (var l in _sim.lines)
            {
                var best = _sim.variants.Where(v => v.line == l).OrderByDescending(v => v.totalBorn).FirstOrDefault();
                sb.AppendLine($"{l.name},{(l.Extinct ? "extinct" : "alive")},{(l.Extinct ? (l.extinctDay / EvolutionSim.DaysPerYear).ToString("0.0", Inv) : "")}," +
                              $"{l.alive},{l.peakAlive},{l.totalBorn},{l.variantCount},{l.maxGeneration},{best?.name}");
            }
            File.WriteAllText(Path.Combine(folder, "lines.csv"), sb.ToString());
        }

        void WriteVariants()
        {
            var sb = new StringBuilder();
            sb.Append("id,name,line,parent,generation,born_year,extinct_year,status,alive,peak_alive,total_trees,reached_adult,reproductions,seeds_planted,");
            sb.Append(string.Join(",", Enum.GetNames(typeof(DeathCause)).Select(n => "died_" + n)));
            sb.Append(",mutation,");
            sb.AppendLine(string.Join(",", Traits.All.Select(t => Csv(t.name))));
            foreach (var v in _sim.variants)
            {
                sb.Append(v.id).Append(',').Append(v.name).Append(',').Append(v.line.name).Append(',').Append(v.parent?.name).Append(',')
                  .Append(v.generation).Append(',').Append((v.bornDay / EvolutionSim.DaysPerYear).ToString("0.0", Inv)).Append(',')
                  .Append(v.Extinct ? (v.extinctDay / EvolutionSim.DaysPerYear).ToString("0.0", Inv) : "").Append(',')
                  .Append(v.Extinct ? "extinct" : "alive").Append(',')
                  .Append(v.alive).Append(',').Append(v.peakAlive).Append(',').Append(v.totalBorn).Append(',')
                  .Append(v.reachedAdult).Append(',').Append(v.reproductions).Append(',').Append(v.offspring).Append(',');
                sb.Append(string.Join(",", v.deaths)).Append(',');
                sb.Append(Csv(v.mutation)).Append(',');
                sb.AppendLine(string.Join(",", v.traits.Select(x => x.ToString("0.#####", Inv))));
            }
            File.WriteAllText(Path.Combine(folder, "variants.csv"), sb.ToString());
        }

        void WriteFamilyTree()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Family tree after {_sim.Years:0.0} years. {_sim.trees.Count} trees alive, {_sim.births} born, {_sim.deaths} died.");
            sb.AppendLine("Variants are shown if they are alive, had at least 5 trees, or lead to one that did. '*' = still alive.");
            sb.AppendLine();
            foreach (var l in _sim.lines)
            {
                sb.AppendLine($"LINE {l.name}: {(l.Extinct ? $"EXTINCT in year {l.extinctDay / EvolutionSim.DaysPerYear:0.0}" : $"ALIVE ({l.alive} trees)")}, " +
                              $"peak {l.peakAlive}, {l.totalBorn} trees, {l.variantCount} variants, {l.maxGeneration} generations");
                Write(sb, l.founder, 1);
                sb.AppendLine();
            }
            File.WriteAllText(Path.Combine(folder, "family_tree.txt"), sb.ToString());
        }

        static bool Worth(Variant v) => v.alive > 0 || v.totalBorn >= 5 || v.children.Any(Worth);

        static void Write(StringBuilder sb, Variant v, int depth)
        {
            if (!Worth(v)) return;
            string pad = new string(' ', depth * 2);
            string status = v.alive > 0 ? $"* ALIVE {v.alive}" : $"died out y{v.extinctDay / EvolutionSim.DaysPerYear:0}";
            string deaths = string.Join(" ", Enumerable.Range(0, v.deaths.Length).Where(i => v.deaths[i] > 0)
                                                       .Select(i => $"{(DeathCause)i}:{v.deaths[i]}"));
            sb.AppendLine($"{pad}{v.name}  [{status}] born y{v.bornDay / EvolutionSim.DaysPerYear:0}, peak {v.peakAlive}, {v.totalBorn} trees, " +
                          $"{v.reachedAdult} adults, {v.reproductions} reproductions | deaths {deaths}");
            if (!string.IsNullOrEmpty(v.mutation)) sb.AppendLine($"{pad}    {v.mutation}");
            foreach (var c in v.children) Write(sb, c, depth + 1);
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
