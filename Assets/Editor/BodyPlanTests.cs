using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Organism;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 5 checks (so far: layers and segments): random body plans always build a valid body, mesh and gait race;
    /// each new layer does its job and costs upkeep. Command line: -executeMethod Evolution.EditorTools.BodyPlanTests.Run
    /// </summary>
    public static class BodyPlanTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[BodyPlanTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            var plain = CreatureForm.CreateDefault();
            Check(plain.plan.IsPlain && plain.body.layers.Length == 3, $"the default creature is the plain three-layer worm ({plain.body.mass:0} kg)");

            // 49/50: each optional layer.
            CreatureForm With(System.Action<CreatureForm> change)
            {
                var f = plain.CloneDNA();
                change(f);
                f.Rebuild();
                return f;
            }
            var boned = With(f => f.plan.boneThickness = 0.1f);
            var carti = With(f => f.plan.cartilageThickness = 0.1f);
            var fatty = With(f => f.plan.fatThickness = 0.15f);
            var armoured = With(f => f.plan.chitinThickness = 0.08f);
            Check(boned.body.layers.Length == 4 && boned.body.Layer(LayerKind.Bone) != null, "a mutation can add a layer (bone: 4 layers)");
            Check(boned.body.jointTorque[0] > plain.body.jointTorque[0] * 0.9f && boned.body.leverBonus > 1.3f,
                  $"bone gives the muscles a better lever (×{boned.body.leverBonus:0.00}; torque {plain.body.jointTorque[0]:0} -> {boned.body.jointTorque[0]:0} N m, though the muscle got thinner)");
            Check(carti.body.leverBonus > 1f && carti.body.leverBonus < boned.body.leverBonus, $"cartilage gives a smaller lever bonus (×{carti.body.leverBonus:0.00})");
            Check(fatty.body.heatConductance < plain.body.heatConductance && fatty.body.fatReserve > 0f,
                  $"fat insulates (loses {fatty.body.heatConductance:0.0} vs {plain.body.heatConductance:0.0} W/K) and stores energy (starvation ÷{1f + fatty.body.fatReserve:0.00})");
            Check(armoured.body.jointBend[0] < plain.body.jointBend[0] && armoured.body.bendLimitedBy[0] == "chitin",
                  $"stiff chitin armour limits bending ({plain.body.jointBend[0] * Mathf.Rad2Deg:0}° -> {armoured.body.jointBend[0] * Mathf.Rad2Deg:0}°, limited by {armoured.body.bendLimitedBy[0]})");
            foreach (var f in new[] { boned, carti, fatty, armoured })
            {
                var extra = f.body.layers.First(l => l.kind != LayerKind.Gut && l.kind != LayerKind.Muscle && l.kind != LayerKind.Skin);
                Check(extra.stats.mass > 0f && extra.tissue.energyUpkeepPerKg > 0f && f.body.cost > 0f,
                      $"{extra.kind} has mass ({extra.stats.mass:0.0} kg) and upkeep ({extra.tissue.energyUpkeepPerKg:0.0000}/kg/day): no layer is free");
            }
            Check(Mathf.Abs(boned.body.plan.radius - plain.body.plan.radius) < 1e-6f, "extra layers squeeze the others instead of making the body thicker");

            // 51: segments with their own thicknesses.
            var shaped = With(f =>
            {
                f.plan.EnsureSegments();
                f.plan.segments[0].radius = 0.7f;
                f.plan.segments[1].radius = 1.4f;
                f.plan.segments[1].muscle = 1.5f;
            });
            Check(shaped.body.segmentMass[1] > shaped.body.segmentMass[0] * 1.5f && shaped.body.segmentRadius[1] > shaped.body.segmentRadius[0],
                  $"each segment has its own thickness ({shaped.body.segmentRadius[0] * 100:0} cm and {shaped.body.segmentRadius[1] * 100:0} cm; {shaped.body.segmentMass[0]:0} kg and {shaped.body.segmentMass[1]:0} kg)");
            Check(!shaped.plan.IsPlain && GaitTrialBodyKeyDiffers(plain, shaped), "a reshaped body is a different body for the gait race cache");

            // Genome round trip with layers and segments.
            var g = shaped.CloneDNA(); g.plan.fatThickness = 0.1f; g.plan.boneThickness = 0.05f; g.Rebuild(); g.UpdateGenome();
            var back = g.genome.ToForm();
            Check(back.body.mass == g.body.mass && back.body.layers.Length == g.body.layers.Length && back.genome.ToString() == g.genome.ToString(),
                  $"layers and segment shapes survive genome -> body -> genome ({g.genome.DeltaCount} changed genes)");

            // 54: organs. The default ones work exactly as before (effect 1) but cost upkeep; bigger ones work better and cost more.
            var eyes = plain.body.OrganOf(OrganKind.Eyes); var nose = plain.body.OrganOf(OrganKind.Nose); var heart = plain.body.OrganOf(OrganKind.Heart);
            Check(eyes != null && nose != null && heart != null && plain.body.sight == 1f && plain.body.smell == 1f && plain.body.endurance == 1f && heart.vital,
                  $"the default creature has eyes, a nose and a heart that work as before (sight, smell, endurance all ×1)");
            Check(eyes.upkeep > 0f && nose.upkeep > 0f && heart.upkeep > 0f,
                  $"organs cost energy (eyes {eyes.upkeep:0.000}, nose {nose.upkeep:0.000}, heart {heart.upkeep:0.000} per day) and can be damaged (durability {eyes.durability:0.0}/{nose.durability:0.0}/{heart.durability:0.0})");
            var bigEyes = With(f => f.plan.eyeSize = 0.25f); var blind = With(f => f.plan.eyeSize = 0f); var bigHeart = With(f => f.plan.heartSize = 2f);
            Check(bigEyes.body.sight > 1.2f && bigEyes.body.energyUpkeep > plain.body.energyUpkeep && blind.body.sight < 0.5f,
                  $"bigger eyes see further (×{bigEyes.body.sight:0.00}) for more upkeep; blind sees ×{blind.body.sight:0.00}");
            Check(bigHeart.body.endurance > 1.3f && bigHeart.body.energyUpkeep > plain.body.energyUpkeep,
                  $"a bigger heart keeps it active longer each day (×{bigHeart.body.endurance:0.00}) for more upkeep");

            // 55: mouth types from geometry plus hardness.
            var beak = With(f => { f.plan.mouthSharpness = 0.9f; f.plan.mouthOpening = 0.3f; });
            var jaws = With(f => { f.plan.mouthSharpness = 0.9f; f.plan.mouthOpening = 0.9f; });
            var grinder = With(f => { f.plan.mouthSharpness = 0.05f; f.plan.mouthOpening = 0.9f; });
            Check(plain.body.foodFactor.All(x => Mathf.Abs(x - 1f) < 1e-5f), $"the default mouth ({plain.body.mouthType}) eats every food as before");
            Check(grinder.body.mouthType == MouthType.Grinding && grinder.body.foodFactor[(int)FoodKind.Bark] > 1.2f && grinder.body.foodFactor[(int)FoodKind.Meat] < 1f,
                  $"blunt and wide = grinding: bark ×{grinder.body.foodFactor[(int)FoodKind.Bark]:0.00}, meat ×{grinder.body.foodFactor[(int)FoodKind.Meat]:0.00}");
            Check(jaws.body.mouthType == MouthType.Tearing && jaws.body.foodFactor[(int)FoodKind.Meat] > 1.5f && jaws.body.foodFactor[(int)FoodKind.Bark] < 1f,
                  $"sharp and wide = tearing: meat ×{jaws.body.foodFactor[(int)FoodKind.Meat]:0.00}, bark ×{jaws.body.foodFactor[(int)FoodKind.Bark]:0.00}");
            Check(beak.body.mouthType == MouthType.Piercing && beak.body.foodFactor[(int)FoodKind.Leaves] < 1f,
                  $"sharp and narrow = piercing: leaves ×{beak.body.foodFactor[(int)FoodKind.Leaves]:0.00}");
            Check(armoured.body.mouthHardness > plain.body.mouthHardness && armoured.body.BiteRateAgainst(5f) > plain.body.BiteRateAgainst(5f) * 0.9f,
                  $"chitin mouthparts are harder ({plain.body.mouthHardness:0.0} -> {armoured.body.mouthHardness:0.0})");

            // 52/53: limbs. A pair of legs (two parts each) pointing down lifts the body and adds mass, upkeep and heat loss.
            var legged = With(f => f.plan.limbs.Add(new LimbDef { position = 0.5f, angle = -75f, parts = 2, length = 0.3f, thickness = 0.35f, claw = 1.5f }));
            var lb = legged.body;
            Check(lb.limbParts.Length == 4 && lb.PartCount == plain.body.PartCount + 4 && lb.GaitJoints == plain.body.GaitJoints + 4,
                  $"a pair of two-part legs = 4 limb parts, each a bone and a gait joint ({lb.PartCount} parts)");
            Check(lb.LimbMass > 0f && lb.mass > plain.body.mass && lb.energyUpkeep > plain.body.energyUpkeep && lb.heatConductance > plain.body.heatConductance,
                  $"legs weigh {lb.LimbMass:0.0} kg, cost upkeep ({plain.body.energyUpkeep:0.00} -> {lb.energyUpkeep:0.00}/day) and lose heat");
            Check(lb.standHeight > 0.05f && lb.reach > plain.body.reach,
                  $"legs lift the body {lb.standHeight * 100:0} cm and reach higher leaves ({plain.body.reach:0.00} -> {lb.reach:0.00} m)");
            Check(lb.limbParts.All(x => x.torque > 0f && x.bend > 0f) && lb.limbParts.Count(x => x.tip && x.gripBonus > 1f) == 2,
                  $"each limb joint has its own muscle torque ({lb.limbParts[0].torque:0.0} N m at the hip) and bend (±{lb.limbParts[0].bend * Mathf.Rad2Deg:0}°); clawed feet grip ×{lb.limbParts[1].gripBonus:0.00}");
            var legRace = GaitLab.Race(lb, GaitLab.FreshVariants(legged.GaitJoints, new System.Random(3)));
            Check(legRace != null && legRace.winner != null && legRace.winner.segments == lb.PartCount && !float.IsNaN(legRace.winner.raceDistance),
                  $"a legged body runs a gait race with its legs as rigid parts (best {legRace?.winner?.raceDistance:0.00} m in 10 s; " +
                  $"variants: {(legRace == null ? "none" : string.Join(", ", legRace.distances.Select((d, i) => d.ToString("0.00") + (legRace.notes[i] != null ? " " + legRace.notes[i] : ""))))})");
            var rngL = new System.Random(11);
            int added = 0, removed = 0, duplicated = 0;
            for (int i = 0; i < 2000; i++)
            {
                var f = legged.CloneDNA();
                int before = f.plan.limbs.Count;
                string what = CreatureTraits.Mutate(f, rngL, 0.5f);
                if (what.Contains("grew a")) added += what.Contains("limb") ? 1 : 0;
                if (what.Contains("lost limb")) removed++;
                if (what.Contains("duplicated (new limb")) duplicated++;
            }
            Check(added > 0 && removed > 0 && duplicated > 0, $"mutations add ({added}), remove ({removed}) and duplicate ({duplicated}) limbs (2000 tries); resize and move via per-limb traits");

            // 56: weapons.
            var horned = With(f => f.plan.weapons.Add(new WeaponDef { kind = WeaponKind.Horn, length = 1f, sharpness = 0.8f, angle = 50f }));
            var clubbed = With(f => f.plan.weapons.Add(new WeaponDef { kind = WeaponKind.Spike, position = 0.2f, length = 0.6f, sharpness = 0.1f, angle = 90f, paired = false }));
            Check(horned.body.weapons.Length == 2 && horned.body.weapons[0].damage == DamageType.Piercing && horned.body.segmentMass[horned.body.segmentMass.Length - 1] > plain.body.segmentMass[plain.body.segmentMass.Length - 1],
                  $"a pair of sharp horns: piercing, {horned.body.weapons[0].mass * 2:0.00} kg on the head, made of {horned.body.weapons[0].material}");
            Check(clubbed.body.weapons.Length == 1 && clubbed.body.weapons[0].damage == DamageType.Bludgeoning && clubbed.body.energyUpkeep > plain.body.energyUpkeep,
                  $"a blunt spike bludgeons, and weapons cost upkeep ({plain.body.energyUpkeep:0.000} -> {clubbed.body.energyUpkeep:0.000})");
            var hornedChitin = With(f => { f.plan.chitinThickness = 0.08f; f.plan.weapons.Add(new WeaponDef { kind = WeaponKind.Horn, length = 1f }); });
            Check(hornedChitin.body.weapons[0].material == LayerKind.Chitin && hornedChitin.body.weapons[0].hardness > horned.body.weapons[0].hardness,
                  $"weapons are made of the hardest outer tissue (chitin {hornedChitin.body.weapons[0].hardness:0} vs skin {horned.body.weapons[0].hardness:0})");

            // Genome round trip with everything.
            var all = legged.CloneDNA();
            all.plan.weapons.Add(new WeaponDef { kind = WeaponKind.Spike, position = 0.3f });
            all.plan.eyeSize = 0.2f; all.plan.mouthSharpness = 0.7f; all.plan.heartSize = 1.4f;
            all.Rebuild(); all.UpdateGenome();
            var allBack = all.genome.ToForm();
            Check(allBack.body.mass == all.body.mass && allBack.body.limbParts.Length == all.body.limbParts.Length && allBack.body.weapons.Length == all.body.weapons.Length
                  && allBack.body.sight == all.body.sight && allBack.genome.ToString() == all.genome.ToString(),
                  $"limbs, weapons, organs and mouth survive genome -> body -> genome ({all.genome.DeltaCount} changed genes)");

            // 59: random body plans always build a valid body and mesh, and can race.
            var rng = new System.Random(5);
            int bad = 0, raced = 0, layersSeen = 0, withLimbs = 0, withWeapons = 0, racedLimbs = 0, maxParts = 0; string firstBad = "";
            for (int i = 0; i < 200; i++)
            {
                var f = plain.CloneDNA();
                for (int m = 0; m < 12; m++) CreatureTraits.Mutate(f, rng, 0.6f);
                // Make sure plenty of plans have limbs and weapons.
                if (i % 3 == 0) for (int m = 0; m < 3; m++) f.plan.limbs.Add(new LimbDef
                {
                    position = (float)rng.NextDouble(), angle = -90f + 180f * (float)rng.NextDouble(), sweep = -60f + 120f * (float)rng.NextDouble(),
                    paired = rng.NextDouble() < 0.7, parts = 1 + rng.Next(3), length = 0.05f + 0.9f * (float)rng.NextDouble(),
                    thickness = 0.1f + 0.7f * (float)rng.NextDouble(), taper = 0.2f + 0.8f * (float)rng.NextDouble(), claw = rng.NextDouble() < 0.5 ? 3f * (float)rng.NextDouble() : 0f,
                });
                if (i % 4 == 1) f.plan.weapons.Add(new WeaponDef { kind = (WeaponKind)rng.Next(2), position = (float)rng.NextDouble(), angle = -90f + 180f * (float)rng.NextDouble(), length = 3f * (float)rng.NextDouble(), sharpness = (float)rng.NextDouble() });
                while (f.plan.limbs.Count > CreaturePlan.MaxLimbs) f.plan.limbs.RemoveAt(0);
                f.Rebuild();
                if (f.body.limbParts.Length > 0) withLimbs++;
                if (f.body.weapons.Length > 0) withWeapons++;
                maxParts = Mathf.Max(maxParts, f.body.PartCount);
                string why = Validate(f);
                Mesh mesh = null;
                try
                {
                    mesh = CreatureMeshBuilder.Build(f.body, out _);
                    if (why == null && mesh.subMeshCount != f.body.layers.Length) why = "submesh count";
                    if (why == null && mesh.bindposes.Length != f.body.PartCount) why = "bone count";
                    if (why == null && mesh.boneWeights.Any(w => w.boneIndex0 >= f.body.PartCount || w.boneIndex1 >= f.body.PartCount)) why = "bad bone index";
                    if (why == null && mesh.vertices.Any(v => float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z))) why = "NaN vertex";
                    int vc = mesh.vertexCount;
                    for (int s = 0; why == null && s < mesh.subMeshCount; s++)
                        if (mesh.GetTriangles(s).Any(t => t < 0 || t >= vc)) why = "bad triangle index";
                }
                catch (System.Exception e) { why = "mesh threw " + e.Message; }
                if (mesh != null) Object.DestroyImmediate(mesh);
                if (why == null && i < 12)
                {
                    var res = GaitLab.Race(f.body, GaitLab.FreshVariants(f.GaitJoints, rng));
                    if (res == null || res.winner == null || float.IsNaN(res.winner.raceDistance) || res.winner.segments != f.body.PartCount) why = "gait race failed";
                    else { raced++; if (f.body.limbParts.Length > 0) racedLimbs++; }
                }
                layersSeen = Mathf.Max(layersSeen, f.body.layers.Length);
                if (why != null) { bad++; if (firstBad == "") firstBad = $" — e.g. {why} ({f.plan.Layers().Count} layers, {f.Joints} joints, {f.body.limbParts.Length} limb parts)"; }
            }
            Check(bad == 0, $"200 random body plans (up to {layersSeen} layers, {maxParts} rigid parts; {withLimbs} with limbs, {withWeapons} with weapons) all build a valid body, skeleton and mesh ({bad} bad){firstBad}");
            Check(raced == 12 && racedLimbs > 0, $"random body plans can run a gait race ({raced}/12, {racedLimbs} of them with limbs)");

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }

        static bool GaitTrialBodyKeyDiffers(CreatureForm a, CreatureForm b) =>
            Evolution.Creatures.Trials.GaitTrial.BodyKey(a.body) != Evolution.Creatures.Trials.GaitTrial.BodyKey(b.body);

        /// <summary>null if the body is valid, otherwise what's wrong.</summary>
        static string Validate(CreatureForm f)
        {
            var b = f.body;
            bool Bad(float v) => float.IsNaN(v) || float.IsInfinity(v);
            if (Bad(b.mass) || b.mass <= 0f) return "mass";
            if (Bad(b.cost) || Bad(b.energyUpkeep) || b.energyUpkeep <= 0f) return "cost/upkeep";
            foreach (var l in b.layers) if (Bad(l.stats.mass) || l.stats.volume < -1e-9f) return $"layer {l.kind} volume";
            if (b.segmentMass.Length != f.Joints + 1 || b.segmentMass.Any(m => Bad(m) || m < 0f)) return "segment masses";
            if (Mathf.Abs(b.segmentMass.Sum() + b.LimbMass - b.mass) > 0.02f * b.mass + 0.01f) return $"segment and limb masses don't add up ({b.segmentMass.Sum() + b.LimbMass:0.0} vs {b.mass:0.0})";
            foreach (var lp in b.limbParts)
            {
                if (Bad(lp.mass) || lp.mass <= 0f || Bad(lp.torque) || lp.torque <= 0f || Bad(lp.bend) || lp.bend <= 0f) return "limb part";
                if (lp.parent < 0 || lp.parent >= b.boneZ.Length + System.Array.IndexOf(b.limbParts, lp)) return "limb parent";
                if (Bad(lp.pivot.x) || Bad(lp.pivot.y) || Bad(lp.pivot.z) || Bad(lp.rotation.w)) return "limb pose";
            }
            foreach (var w in b.weapons) if (Bad(w.mass) || w.mass < 0f || Bad(w.length)) return "weapon";
            if (Bad(b.standHeight) || b.standHeight < 0f || Bad(b.sight) || Bad(b.smell) || Bad(b.endurance)) return "organs/stance";
            foreach (var a in b.jointBend) if (Bad(a) || a <= 0f) return "joint bend";
            foreach (var t in b.jointTorque) if (Bad(t) || t <= 0f) return "joint torque";
            if (Bad(b.heatConductance) || b.heatConductance <= 0f) return "heat";
            return null;
        }
    }
}
