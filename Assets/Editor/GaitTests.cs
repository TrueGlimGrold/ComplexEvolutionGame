using System.Linq;
using System.Text;
using Evolution.Creatures;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>Headless gait races for checking the physics. Command line: -executeMethod Evolution.EditorTools.GaitTests.Run</summary>
    public static class GaitTests
    {
        public static void Run()
        {
            var assets = TreeSceneSetup.EnsureAssets();
            var body = CreatureBody.Build(new CreaturePlan(), assets.gut.ToTissue(), assets.muscle.ToTissue(), assets.skin.ToTissue());
            Debug.Log($"[GaitTest] body: mass {body.mass:0} kg, bend {body.jointBend[0] * Mathf.Rad2Deg:0} deg, torque {body.jointTorque[0]:0} N m, grip {body.skin.grip}");

            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int seed = 1; seed <= 3; seed++)
            {
                var rng = new System.Random(seed);
                var res = GaitLab.Race(body, GaitLab.FreshVariants(1, rng));
                Report($"seed {seed} fresh", res);
                var rev = new System.Collections.Generic.List<GaitGenome>(res.genomes); rev.Reverse();
                Report($"seed {seed} REVERSED", GaitLab.Race(body, rev));
                // Three rounds of re-learning from the winner.
                var g = res.winner;
                for (int round = 1; round <= 8; round++)
                {
                    var r2 = GaitLab.Race(body, GaitLab.Challengers(g.genome, 1, rng));
                    if (r2.winnerIndex != 0 && r2.winner != null && r2.winner.raceDistance > g.raceDistance) g = r2.winner;
                    Report($"seed {seed} relearn {round}", r2);
                }
                Debug.Log($"[GaitTest] seed {seed} final: {g.raceDistance:0.00} m in 10 s, cycle {g.cycleDistance:0.000} m, period {g.genome.period:0.00} s, work {g.workPerMetre:0} J/m -> {g.genome.Describe()}");
                var sb = new StringBuilder("[GaitTest] frames (tail pos / tail pitch / joint angle):\n");
                for (int k = 0; k < Gait.Frames; k += 4)
                {
                    var p = g.pos[k * 2]; var q0 = g.rot[k * 2]; var q1 = g.rot[k * 2 + 1];
                    float joint = Vector3.SignedAngle(q0 * Vector3.forward, q1 * Vector3.forward, q0 * Vector3.right);
                    sb.AppendLine($"  {k}: ({p.x:0.00},{p.y:0.00},{p.z:0.00}) pitch {q0.eulerAngles.x:0} joint {joint:0}");
                }
                Debug.Log(sb.ToString());
            }
            Debug.Log($"[GaitTest] {3 * 7} races in {sw.ElapsedMilliseconds} ms; physics mode back to {Physics.simulationMode}");
        }

        static void Report(string label, RaceResult r)
        {
            string d = string.Join(" ", r.distances.Select((x, i) => (i == r.winnerIndex ? "*" : "") + x.ToString("0.00") + (r.notes[i] != null ? "!" + r.notes[i] : "")));
            Debug.Log($"[GaitTest] {label}: {d}  winner {r.winnerIndex + 1} cycle {r.winner?.cycleDistance:0.000}");
        }
    }
}
