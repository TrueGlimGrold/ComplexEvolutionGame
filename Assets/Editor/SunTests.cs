using System.Linq;
using System.Text;
using Evolution.Body;
using Evolution.Creatures;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// 2026-12-10: light-catching tissue takes in the sun on the part of it that faces the sun, hour by hour, at the height it sits;
    /// every body above the ground casts a shadow (as wide as it is, slid away from the sun by its height over the sun's slope) on
    /// the light-catching tissue of the bodies lower than it.
    /// </summary>
    public static class SunTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[SunTests]\n");
            int failed = 0;
            void Check(bool ok, string what) { sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); if (!ok) failed++; }
            try
            {
                // ---- How much of a section faces the sun ----
                var lying = new Section { a = Vector3.zero, b = new Vector3(1f, 0f, 0f), r0 = 0.1f, r1 = 0.1f };
                var standing = new Section { a = Vector3.zero, b = new Vector3(0f, 1f, 0f), r0 = 0.1f, r1 = 0.1f };
                var ball = new Section { shape = SectionShape.Blob, b = Vector3.up, r0 = 0.3f };
                var blade = new Section { a = Vector3.zero, b = new Vector3(1f, 0f, 0f), r0 = 0.1f, r1 = 0.1f, aspect = 6f, flatNormal = Vector3.up };
                Vector3 overhead = Vector3.up, side = new Vector3(0f, 0f, 1f), along = new Vector3(1f, 0f, 0f);
                float lyUp = BodyMeasure.SunShare(lying, 1f, overhead), lyAlong = BodyMeasure.SunShare(lying, 1f, along);
                float stUp = BodyMeasure.SunShare(standing, 1f, overhead), stSide = BodyMeasure.SunShare(standing, 1f, side);
                Check(Mathf.Abs(lyUp - 1f / Mathf.PI) < 0.01f && lyAlong < 0.01f, $"a tube lying down shows its side to a sun overhead ({lyUp:0.000} of its surface) and nothing to a sun along it ({lyAlong:0.000})");
                Check(stUp < 0.01f && Mathf.Abs(stSide - 1f / Mathf.PI) < 0.01f, $"a standing tube shows nothing to a sun overhead ({stUp:0.000}) and its side to a low sun ({stSide:0.000})");
                Check(Mathf.Abs(BodyMeasure.SunShare(ball, 0f, overhead) - 0.25f) < 1e-4f && Mathf.Abs(BodyMeasure.SunShare(ball, 0f, side) - 0.25f) < 1e-4f, "a ball shows a quarter of itself from anywhere");
                float bUp = BodyMeasure.SunShare(blade, 1f, overhead), bSide = BodyMeasure.SunShare(blade, 1f, side);
                Check(bUp > 2f * bSide, $"a flat blade lying face up shows its broad face to a sun overhead ({bUp:0.000}) and its edge to a sun beside it ({bSide:0.000})");

                // ---- The founder's own numbers ----
                var tree = Founders.RootedForm();
                var ts = tree.stats;
                Check(ts.sunFacing != null && ts.sunFacing.Length == BodyStats.SunRows * BodyStats.SunCols && ts.sunFacing.Max() > 0f,
                      $"a body with light-catching tissue keeps how much of it faces the sun from each direction (overhead {ts.SunFacing(90f, 0f):0.###} m², low in front {ts.SunFacing(15f, 0f):0.###} m², of {ts.lightCapture:0.###} m² in all)");
                Check(ts.lightHeight > 0f && ts.lightHeight <= tree.height + 1e-4f && ts.lightLow <= ts.lightHeight,
                      $"and how high it sits: {ts.lightHeight:0.00} m (from {ts.lightLow:0.00} m), the body {tree.height:0.00} m tall");
                Check(CreaturePopulation.AloneSunDaily(tree, 40f) > 0f, $"alone in the open it gets {CreaturePopulation.AloneSunDaily(tree, 40f):0.###} m² of square-on sun a day (that sets what a m² of sun is worth)");
                float inGroup = CreaturePopulation.GroupSunDaily(tree, 40f, 5, CreaturePopulation.FounderGroupRadius);
                Check(inGroup > 0f && inGroup < CreaturePopulation.AloneSunDaily(tree, 40f), $"in a group of five as founders are planted it gets {inGroup:0.###} m² a day, less than alone: a m² of sun is valued so a founder in its group earns its keep");

                // ---- Shadows in a world ----
                var (sim, _) = VisualsTests.World(4, 0, x => { x.worldCells = 128; x.creatureArrivalYear = 1000f; });
                var pop = sim.creatures;
                sim.Advance(0.05f);
                var spot = pop.creatures.First(c => c.form.rooted).pos;
                var tallG = tree.graph.Clone(); tallG.ScaleAll(4f);
                var tall = CreatureForm.FromGraph(tallG, tree.brain);
                Creature Put(CreatureForm f, Vector2 at) { var placed = pop.Place(f, at, 1, true); if (placed.Count == 0) throw new System.Exception($"could not place {f.name} at {at}"); var c = placed[0]; c.pos = at; c.growth = 1f; c.heading = 0f; c.energy = 1e6f; return c; }
                float Measure(System.Func<Creature> setup)
                {
                    foreach (var c in pop.creatures) c.dead = true;
                    pop.RemoveDead();
                    var r = setup();
                    sim.Advance(1f);   // a new day: the light is worked out again
                    sb.AppendLine($"       ({(r.dead ? "died: " + r.deathCause : "alive")}, open {r.sunOpen:0.###}, got {r.sunGot:0.###}, day {r.sunDay}, now {sim.Day:0.00}, {pop.creatures.Count(x => !x.dead)} bodies)");
                    return r.lightShare * r.sunOpen;   // (its crown share times its cast shadows)
                }
                // +z runs towards the warm edge: at this latitude the noon sun stands that way.
                float alone = Measure(() => Put(tree, spot));
                float gap = tall.spread + tree.spread + 0.3f;   // (crowns apart: only the cast shadow counts)
                float sunSide = Measure(() => { var r = Put(tree, spot); Put(tall, spot + new Vector2(0f, gap)); return r; });
                float farSide = Measure(() => { var r = Put(tree, spot); Put(tall, spot + new Vector2(0f, -gap)); return r; });
                Check(alone > 0f && sunSide < 0.85f * alone, $"a tall body on the sun's side shades a lower one ({sunSide:0.###} of {alone:0.###} m² of sun a day)");
                Check(farSide > sunSide, $"the same body on the far side shades it less ({farSide:0.###}: its shadow falls away from it)");
                float tallAlone = Measure(() => Put(tall, spot));
                float tallBeside = Measure(() => { var r = Put(tall, spot); Put(tree, spot + new Vector2(0f, 2f)); return r; });
                Check(tallBeside > 0.97f * tallAlone, $"a lower body casts no shadow on leaves higher than itself ({tallBeside:0.###} vs {tallAlone:0.###} alone)");
                float farAway = Measure(() =>
                {
                    var r = Put(tree, spot);
                    foreach (var off in new[] { new Vector2(0f, 40f), new Vector2(0f, -40f), new Vector2(40f, 0f), new Vector2(-40f, 0f) })
                        if (sim.world.InBounds(spot + off) && pop.Place(tall, spot + off, 1, true).Count > 0) break;
                    return r;
                });
                Check(farAway > 0.97f * alone, $"a shadow reaches only as far as the caster's height over the sun's slope ({farAway:0.###} with the tall body 40 m away)");
                var mover = OldBodies.Default();
                var bigMoverG = mover.graph.Clone(); bigMoverG.ScaleAll(5f);
                var bigMover = CreatureForm.FromGraph(bigMoverG, mover.brain);
                var smallG = tree.graph.Clone(); smallG.ScaleAll(0.3f);
                var small = CreatureForm.FromGraph(smallG, tree.brain);   // leaves lower than the moving body is tall
                float smallAlone = Measure(() => Put(small, spot));
                float underMover = Measure(() =>
                {
                    var r = Put(small, spot);
                    var m = Put(bigMover, spot + new Vector2(0f, 1f));
                    pop.Order(m, CreatureActivity.Rest, Target.Place(m.pos), true); m.decisionTimer = 50f;
                    return r;
                });
                Check(underMover < 0.95f * smallAlone, $"a body without leaves casts a shadow too ({underMover:0.###} of {smallAlone:0.###} for a low body with leaves at {small.stats.lightHeight:0.00} m, beside a moving body {CreaturePopulation.HeightNow(new Creature { form = bigMover, growth = 1f }):0.0} m tall)");
            }
            catch (System.Exception e) { failed++; sb.AppendLine("  FAIL exception " + e); }
            sb.AppendLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
            if (failed == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
