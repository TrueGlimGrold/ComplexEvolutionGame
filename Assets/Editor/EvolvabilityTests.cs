using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Evolution.Body;
using Evolution.BodyEditing;
using Evolution.Creatures;
using Evolution.Sim;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Roadmap step 189: every founder and every saved body can be released into a world and mutates; from the one-section
    /// rooted founder, chains of single viable mutations reach bodies that move, that eat and that stay rooted, and back.
    /// </summary>
    public static class EvolvabilityTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[EvolvabilityTests]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            try
            {
                // ---- Every founder and every saved body: released, alive, and mutating ----
                var bodies = new List<(string name, BodyGraph g)>
                {
                    ("rooted founder", Founders.Rooted()), ("moving founder", Founders.Mover()),
                    ("one section", BodyEditSession.OneSection()), ("worm", BodyEditSession.Worm()),
                    ("four legs", BodyEditSession.FourLegs()), ("glider", BodyEditSession.Glider()),
                };
                foreach (var name in BodyEditSession.List())
                {
                    var saved = BodyEditSession.Load(name);
                    if (saved?.body != null) bodies.Add(("saved \"" + name + "\"", saved.body));
                }
                var s = new SimSettings { founderGroups = 0, creatureMutationChance = 1f, bodiesTakeGround = false };   // (mutation is checked here, not room on the ground)
                var sim = EvolutionSim.NewWorld(s, 2);
                var pop = sim.creatures;
                pop.moversArrive = false;
                var w = sim.world;
                foreach (var (name, g) in bodies)
                {
                    var form = CreatureForm.FromGraph(g);
                    int cell = Enumerable.Range(0, w.CellCount).FirstOrDefault(c => pop.CanLiveAt(form, c) && w.waterDistance[c] > w.cellSize * 3f);
                    var placed = pop.Place(form, w.CellCenter(cell), 3, false);
                    bool released = placed.Count == 3 && placed.All(c => !c.dead);
                    // Up to five births: a mutation can be too small to change a stored gene (a thickness by less than its step).
                    var mother = placed.FirstOrDefault();
                    CreatureForm kidForm = null; bool mutated = false;
                    for (int tryBirth = 0; tryBirth < 5 && mother != null && !mutated; tryBirth++)
                    {
                        int formsBefore = pop.forms.Count;
                        mother.energy = form.body.cost * 10f; pop.GiveBirth(mother);
                        kidForm = pop.forms.Count > formsBefore ? pop.forms[pop.forms.Count - 1] : null;
                        mutated = kidForm != null && kidForm.Exact
                                  && BodyGenome.Of(kidForm.graph).genes.Hash() != BodyGenome.Of(form.graph).genes.Hash()
                                  && kidForm.graph.Buildable;
                    }
                    Check(released && mutated, $"{name} ({g.sections.Count} sections): released ({placed.Count}, alive {placed.Count(c => !c.dead)}) and its offspring mutates ({kidForm?.mutation}; exact {kidForm?.Exact}, buildable {kidForm?.graph?.Buildable})");
                    foreach (var c in pop.creatures) c.dead = true;
                    sim.Advance(0.01f);
                }

                // ---- From the one-section founder: move, eat, stay rooted, and back ----
                var start = Founders.Rooted();
                Check(start.sections.Count == 1, "the rooted founder is a single section");
                var path = new List<string>();
                float soil0 = Mathf.Max(1e-6f, BodyMeasure.Measure(start).soilUptake);
                var mobile = BodyModelTests.Walk(start, x => x.Mobile, x => (x.jointCount > 0 ? 1f : 0f) + (x.poweredJoints > 0 ? 2f : 0f) + (x.rooted ? 0.9f * (1f - Mathf.Clamp01(x.soilUptake / soil0)) : 1f),
                                                 new System.Random(7), path, out _, 150);
                Check(mobile != null, $"one section -> a body that moves in {path.Count} viable single mutations: {string.Join(" / ", path)}");
                List<string> eatPath = null; BodyGraph eater = null;
                for (int sd = 9; sd < 15 && eater == null; sd++)
                {
                    var p = new List<string>();
                    eater = BodyModelTests.Walk(start, x => x.canEat, x => (x.mouthOpening > 0f ? 1f : 0f) + (x.gutAnywhere > 0f ? 1f : 0f) + (x.canEat ? 3f : 0f),
                                                new System.Random(sd), p, out _, 150);
                    if (eater != null) eatPath = p;
                }
                Check(eater != null, eater != null ? $"one section -> a body that eats in {eatPath.Count}: {string.Join(" / ", eatPath)}" : "one section -> a body that eats: not found");
                foreach (var (what, from) in new[] { ("moving", mobile), ("eating", eater) })
                {
                    if (from == null) continue;
                    var back = new List<string>();
                    var rooted = BodyModelTests.Walk(from, x => x.rooted && x.lightCapture > 0f && !x.Mobile && !x.canEat,
                                                     x => (x.rooted ? 3f : 0f) + (x.lightCapture > 0f ? 1f : 0f) + (x.Mobile ? 0f : 1f) + (x.canEat ? 0f : 1f),
                                                     new System.Random(21), back, out _, 150);
                    Check(rooted != null, $"... and from the {what} body back to one that stays rooted and catches light in {back.Count}: {string.Join(" / ", back)}");
                }
            }
            catch (Exception e) { Check(false, "exception: " + e); }

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
