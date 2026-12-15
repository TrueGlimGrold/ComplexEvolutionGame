using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Organism;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// The designer's rules of 2026-12-07: strong muscle needs protein and protein only comes from meat; what a body gives when
    /// eaten; heat and cold cost energy, not health; trees and water; remembering other lines.
    /// Command line: -executeMethod Evolution.EditorTools.LifeRulesTests.Run
    /// </summary>
    public static class LifeRulesTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[LifeRulesTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }
            int P = CreatureNutrition.ProteinIndex, N = CreatureNutrition.NitrogenIndex;

            // ---- Strong muscle needs protein; what a body gives when eaten ----
            var plain = OldBodies.Default();
            CreatureForm WithMuscle(float mpa)
            {
                var f = plain.Copy();
                OldBodies.Muscle(f).tensileStrength = mpa;
                OldBodies.Muscle(f).RecalculateDerived();
                f.Rebuild();
                return f;
            }
            var strong = WithMuscle(TissueNutrition.PlainMuscleStrength * 2f);
            var stronger = WithMuscle(TissueNutrition.PlainMuscleStrength * 3f);
            Check(Mathf.Abs(OldBodies.Muscle(plain).tensileStrength - TissueNutrition.PlainMuscleStrength) < 1e-4f && plain.dailyNeeds[P] <= 0f,
                  $"plain muscle ({OldBodies.Muscle(plain).tensileStrength:0.00} MPa) needs no protein ({plain.dailyNeeds[P] * 1000f:0.000} g/day)");
            Check(strong.dailyNeeds[P] > 0f && stronger.dailyNeeds[P] > strong.dailyNeeds[P] * 2f,
                  $"stronger muscle needs protein, more the stronger it is ({strong.dailyNeeds[P] * 1000f:0.0} g/day at 2×, {stronger.dailyNeeds[P] * 1000f:0.0} at 3×)");
            Check(TissueNutrition.NutrientFor(TissueTrait.TensileStrength, false) == Nutrient.Nitrogen,
                  "the strength of every other tissue (bone, skin) uses nitrogen, not protein");
            var meatPlain = CreatureNutrition.MeatFood(plain); var meatStrong = CreatureNutrition.MeatFood(stronger);
            Check(meatStrong[P] > meatPlain[P] && meatPlain[P] > 0f,
                  $"eating a body gives its tissues' nutrients, and strong-muscled bodies give more protein ({meatPlain[P] * 1000f:0.0} vs {meatStrong[P] * 1000f:0.0} g per kg)");
            Check(meatPlain[N] > 0f && CreatureNutrition.MeatEnergyPerKg(plain) > 0f, $"the profile has energy ({CreatureNutrition.MeatEnergyPerKg(plain):0.0} per kg) and minerals ({meatPlain[N] * 1000f:0.0} g nitrogen per kg)");

            // ---- A world to try the rest in ----
            var assets = TreeSceneSetup.EnsureAssets();
            var s = new Evolution.Sim.SimSettings { creatureArrivalYear = 1f, creatureArrivalMinBodies = 0, initialCreatures = 4 };
            var sim = new Evolution.Sim.EvolutionSim(s, 4);
            sim.creatures = new CreaturePopulation(sim, OldBodies.Create(new CreaturePlan(), assets.gut, assets.muscle, assets.skin), 4);
            for (int d = 0; d < 400 && sim.creatures.creatures.Count == 0; d++) sim.Advance(1f);
            var pop = sim.creatures;
            Vector2 spot = pop.creatures.Count > 0 ? pop.creatures[0].pos : Vector2.zero;
            Check(pop.creatures.Count > 0, "creatures have arrived");

            void Hold(Creature c) { pop.Order(c, CreatureActivity.Rest, Target.Place(c.pos), true); c.decisionTimer = 10f; }

            // Protein can't be built from nitrogen.
            var lifter = pop.Introduce(strong, spot + new Vector2(2f, 0f), 2f);
            lifter.stores[P] = 0f;
            lifter.stores[N] = strong.storeCapacity[N];
            float nBefore = lifter.stores[N];
            for (int k = 0; k < 4; k++) { Hold(lifter); lifter.energy = strong.body.cost * 2f; sim.Advance(0.25f); }
            Check(lifter.stores[P] <= 1e-6f && lifter.shortage == P,
                  $"with plenty of nitrogen but no meat, a strong-muscled body runs short of protein (protein {lifter.stores[P]:0.0000} kg, short of {(lifter.shortage >= 0 ? CreatureNutrition.Tracked[lifter.shortage].ToString() : "nothing")})");

            // ---- Heat and cold cost energy, not health ----
            var cold = pop.Introduce(plain.Copy(), spot + new Vector2(-2f, 0f), 3f);
            float Drain(float shift, out float outside, out float healthLost)
            {
                s.temperatureOffset = shift;
                cold.energy = cold.form.body.cost * 3f; cold.health = 1f; cold.wounds = null;
                for (int i = 0; i < cold.stores.Length; i++) cold.stores[i] = cold.form.storeCapacity[i];
                Hold(cold);
                float e0 = cold.energy;
                sim.Advance(0.5f);
                // How far out it is before the energy it burns warms it: air plus its own body heat, against the limit.
                int cell = sim.world.CellOf(cold.pos);
                outside = Mathf.Max(0f, s.creatureColdLimit - (sim.world.Temperature(cell, sim.Day) + cold.form.Warmth(s)));
                healthLost = 1f - cold.health;
                return e0 - cold.energy;
            }
            float baseDrain = Drain(0f, out float out0, out _);
            float drain1 = Drain(-25f, out float out1, out float hurt1);
            float drain2 = Drain(-45f, out float out2, out float hurt2);
            s.temperatureOffset = 0f;
            float extra1 = drain1 - baseDrain, extra2 = drain2 - baseDrain;
            Check(out0 <= 0f && out1 > 0f && out2 > out1, $"the test body is comfortable, then cold, then colder ({out0:0.0}, {out1:0.0}, {out2:0.0} °C below its limit)");
            Check(extra1 > 0f && extra2 / Mathf.Max(1e-6f, extra1) > out2 / Mathf.Max(1e-6f, out1),
                  $"the cold costs energy, rising faster than the degrees ({extra1:0.0} energy at {out1:0.0}°, {extra2:0.0} at {out2:0.0}°)");
            Check(hurt1 <= 1e-4f && hurt2 <= 1e-4f && cold.energy > 0f, $"while it has energy, the cold doesn't hurt it (health lost {hurt1:0.0000}, {hurt2:0.0000})");

            // ---- Trees and water ----
            int water = -1, dry = -1;
            for (int c = 0; c < sim.world.CellCount && (water < 0 || dry < 0); c++)
            {
                if (sim.world.openWater[c] && water < 0) water = c;
                if (!sim.world.blocked[c] && dry < 0) dry = c;
            }
            var rf = sim.creatures.rootedFounder;
            Check(dry >= 0 && sim.creatures.CanLiveAt(rf, dry), "a rooted body can live on dry ground");
            Check(water < 0 || !sim.creatures.CanLiveAt(rf, water), "water holds a body only if it can swim (the rooted founder can't)");

            // ---- Remembering other lines ----
            var lineA = plain.Copy(); var lineB = plain.Copy();
            var a = pop.Introduce(lineA, spot + new Vector2(0f, 3f), 2f);
            var b = pop.Introduce(lineB, spot + new Vector2(0f, 3.5f), 2f);
            var kinA = pop.Introduce(Child(lineA), spot + new Vector2(1f, 3f), 2f);
            var kinB = pop.Introduce(Child(lineB), spot + new Vector2(1f, 3.5f), 2f);
            Check(!pop.Related(lineA, lineB) && pop.Related(lineA, kinA.form), "two separate lines, each with a relative close by");
            int formed = pop.memoriesFormed;
            for (int k = 0; k < 400 && !a.dead && !b.dead; k++) pop.Encounter(a, b, null, (me, them) => CreaturePopulation.EncounterMove.Attack);   // both made to keep attacking until one dies (wounds add up)
            var winner = a.dead ? b : a; var loser = a.dead ? a : b;
            var loserKin = loser == a ? kinA : kinB;
            Check(loser.dead && !winner.dead && pop.Remembered(winner, loser.form) > 0f,
                  $"after a fight, the one still alive remembers the other's line ({pop.Remembered(winner, loser.form):0.00})");
            Check(pop.Remembered(loserKin, winner.form) > 0f && pop.memoriesFormed > formed,
                  $"a relative that saw the kill remembers the killer's line ({pop.Remembered(loserKin, winner.form):0.00})");
            // Its children are born knowing; the killer's descendants are known, other lines aren't.
            int before = pop.creatures.Count;
            sim.settings.bodiesTakeGround = false;   // (memories are checked here, not room on the ground)
            loserKin.energy = loserKin.form.body.cost * 10f;
            pop.GiveBirth(loserKin);
            var baby = pop.creatures.Count > before ? pop.creatures[pop.creatures.Count - 1] : null;
            var killerChild = Child(winner.form);
            var grandChild = Child(killerChild);
            var stranger = pop.Introduce(plain.Copy(), spot + new Vector2(-3f, 3f), 2f);
            pop.Introduce(killerChild, spot + new Vector2(3f, 3f), 2f);
            pop.Introduce(grandChild, spot + new Vector2(3f, 4f), 2f);
            Check(baby != null && pop.Remembered(baby, winner.form) > 0f, $"a newborn has its parent's memories ({(baby != null ? pop.DescribeMemories(baby) : "no baby")})");
            Check(baby != null && pop.Remembered(baby, grandChild) > 0f && pop.Remembered(baby, stranger.form) <= 0f,
                  "it knows every descendant of the remembered line, and no other line");
            var x = new float[CreatureBrain.Inputs];
            var target = pop.creatures.First(o => o.form == grandChild);
            if (baby != null) pop.DescribeCreature(baby, target, x);
            Check(x[CreatureBrain.Remembered] > 0f, $"its brain sees the remembered line as a target number ({x[CreatureBrain.Remembered]:0.00})");
            Check(CreatureBrain.Founder(new System.Random(1)).W(CreatureActivity.Avoid, CreatureBrain.Remembered) == 0f,
                  "the founder doesn't act on it: what to do about a remembered line is left to evolution");

            // Old brains (layout 2, one input fewer) are read with their weights in the right places.
            var g = new Genes();
            g.Put("brain.v", 2); g.Put("brain.hidden", 0);
            g.Put($"brain.d.{(int)CreatureActivity.Avoid * CreatureBrain.InputsV2 + CreatureBrain.Danger}", 2.5f);
            g.Put($"brain.d.{(int)CreatureActivity.Eat * CreatureBrain.InputsV2 + CreatureBrain.Bias}", 4.5f);
            var old = BrainGenes.Get(g);
            Check(old.W(CreatureActivity.Avoid, CreatureBrain.Danger) == 2.5f && old.W(CreatureActivity.Eat, CreatureBrain.Bias) == 4.5f && old.W(CreatureActivity.Avoid, CreatureBrain.Remembered) == 0f,
                  "an old brain keeps its weights when read (the new input starts at 0)");

            sb.AppendLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
            Debug.Log(sb.ToString());

            CreatureForm Child(CreatureForm parent) { var f = parent.Copy(); f.parent = parent; return f; }
        }
    }
}
