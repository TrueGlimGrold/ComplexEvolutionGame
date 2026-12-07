using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Creatures.Trials;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 6 checks: durability per layer and damage type, damage profiles, the attack trial, the combat resolver,
    /// wounds and healing. Command line: -executeMethod Evolution.EditorTools.CombatTests.Run
    /// </summary>
    public static class CombatTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[CombatTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }
            void Info(string what) => sb.AppendLine("       " + what);

            var plain = CreatureForm.CreateDefault();
            CreatureForm With(System.Action<CreatureForm> change) { var f = plain.CloneDNA(); change(f); f.Rebuild(); return f; }
            var armoured = With(f => f.plan.chitinThickness = 0.1f);
            var fatty = With(f => f.plan.fatThickness = 0.2f);
            var horned = With(f => f.plan.weapons.Add(new WeaponDef { kind = WeaponKind.Horn, length = 1.2f, sharpness = 0.9f, angle = 40f }));
            var legged = With(f => f.plan.limbs.Add(new LimbDef { position = 0.5f, angle = -75f, parts = 2, length = 0.3f, thickness = 0.35f, claw = 2f }));

            // 61-63: per-layer resistance.
            var skin = plain.body.Layer(LayerKind.Skin);
            var chitin = armoured.body.Layer(LayerKind.Chitin);
            var fat = fatty.body.Layer(LayerKind.Fat);
            float t = 0.02f;
            string Row(string n, Organism.Tissue tis) =>
                $"{n} 2 cm stops {Durability.Resist(tis, t, DamageType.Bludgeoning):0.0} J blunt, {Durability.Resist(tis, t, DamageType.Piercing):0.0} J piercing, {Durability.Resist(tis, t, DamageType.Slashing):0.0} J slashing";
            Info(Row("skin", skin.tissue)); Info(Row("chitin", chitin.tissue)); Info(Row("fat", fat.tissue)); Info(Row("muscle", plain.body.Layer(LayerKind.Muscle).tissue));
            Check(Durability.Resist(chitin.tissue, t, DamageType.Piercing) > Durability.Resist(skin.tissue, t, DamageType.Piercing) * 1.5f,
                  "hard chitin resists piercing far better than skin (hardness, tensile strength)");
            Check(Durability.Resist(fat.tissue, t, DamageType.Bludgeoning) > 0f && Durability.Resist(fat.tissue, t, DamageType.Piercing) < Durability.Resist(fat.tissue, t, DamageType.Bludgeoning),
                  "soft fat cushions blows better than it stops points");
            var layers = new[] { new LayerHit { tissue = skin.tissue, thickness = 0.02f }, new LayerHit { tissue = plain.body.Layer(LayerKind.Muscle).tissue, thickness = 0.05f } };
            foreach (DamageType dt in System.Enum.GetValues(typeof(DamageType)))
            {
                float need = Durability.Needed(10f, layers, dt);
                Check(Mathf.Abs(Durability.Pass(need, layers, dt) - 10f) < 0.01f, $"{dt}: a {need:0.0} J hit delivers exactly 10 J behind skin and muscle (Pass and Needed agree)");
            }
            Check(Durability.Pass(100f, layers, DamageType.Slashing) < Durability.Pass(100f, layers, DamageType.Piercing),
                  $"a cut stays shallow: 100 J gets {Durability.Pass(100f, layers, DamageType.Slashing):0.0} J through as slashing, {Durability.Pass(100f, layers, DamageType.Piercing):0.0} J as piercing");

            // 64-66: damage profiles.
            var dp = plain.damage;
            int eyes = dp.Find(HitPartKind.Organ, (int)OrganKind.Eyes), heart = dp.Find(HitPartKind.Organ, (int)OrganKind.Heart), brain = dp.Find(HitPartKind.Organ, (int)OrganKind.Brain);
            Check(dp.parts.Length >= 6 && eyes >= 0 && heart >= 0 && brain >= 0 && dp.parts[heart].vital && dp.parts[brain].vital && !dp.parts[eyes].vital,
                  $"the default creature has {dp.parts.Length} parts that can be hit: {string.Join(", ", dp.parts.Select(p => p.name + (p.vital ? "*" : "")))} (* = vital)");
            Check(Mathf.Abs(dp.parts.Where(p => p.host < 0).Sum(p => p.coverage) - 1f) < 1e-3f, "hits land on surface parts by exposed area (coverage adds up to 1)");
            Check(dp.DisableDamage(eyes, DamageType.Piercing) < dp.DisableDamage(heart, DamageType.Piercing),
                  $"eyes are easy to put out ({dp.DisableDamage(eyes, DamageType.Piercing):0.0} J); the heart, inside the body, takes {dp.DisableDamage(heart, DamageType.Piercing):0.0} J piercing");
            for (int k = 0; k < 3; k++) Info($"default creature: one {(DamageType)k} hit kills at {dp.killDamage[k]:0} J (through the {dp.killedBy[k]}); armoured: {armoured.damage.killDamage[k]:0} J; fatty: {fatty.damage.killDamage[k]:0} J");
            Check(armoured.damage.killDamage[(int)DamageType.Piercing] > dp.killDamage[(int)DamageType.Piercing], "chitin armour raises the piercing hit needed to kill");
            Check(armoured.damage.killDamage[(int)DamageType.Slashing] > dp.killDamage[(int)DamageType.Slashing], "chitin armour raises the slashing hit needed to kill");
            int mid = dp.segments / 2;
            float Cushion(DamageProfile p) => p.DisableDamage(mid, DamageType.Bludgeoning) - p.parts[mid].hp;
            Check(Cushion(fatty.damage) > Cushion(dp) * 1.5f,
                  $"a thick fat layer cushions blows to the body: its outer layers stop {Cushion(dp):0.0} -> {Cushion(fatty.damage):0.0} J of a blow to the {dp.parts[mid].name}");
            Check(dp.killDamage[(int)DamageType.Slashing] > dp.killDamage[(int)DamageType.Piercing], "slashing needs a bigger single hit to kill than piercing (cuts don't reach the organs)");
            Check(legged.damage.parts.Count(p => p.kind == HitPartKind.Limb) == 4, "every limb part can be hit");

            // 67-69: attack trial.
            var queue = new TrialQueue();
            AttackProfile Trial(CreatureForm f, int seed) { AttackProfile r = null; queue.RunNow(new AttackTrial(f, seed, (res, c) => r = res)); f.attacks = r; return r; }
            var pa = Trial(plain, 1);
            var bite = pa.attacks.FirstOrDefault(a => a.source == AttackSource.Mouth);
            Check(bite != null && bite.damagePerHit > 0f && bite.hitsPerSecond > 0f && bite.reach > 0f && bite.animation != null && !bite.estimated,
                  $"the default creature's attack trial: {bite?.Describe()}");
            var ph = Trial(horned, 2);
            var horn = ph.attacks.FirstOrDefault(a => a.source == AttackSource.Horn);
            Check(horn != null && horn.type == DamageType.Piercing && horn.damagePerHit > 0f && horn.animation != null, $"horns strike as a piercing attack: {horn?.Describe()}");
            var pl = Trial(legged, 3);
            var claw = pl.attacks.FirstOrDefault(a => a.source == AttackSource.Claw);
            Check(claw != null && claw.type == DamageType.Slashing && claw.damagePerHit > 0f, $"a clawed leg swipes (slashing): {claw?.Describe()}");
            Check(ph.Best != null && pa.Best != null, $"each form fights with its best attack (horned: {ph.Best?.name}, {ph.Best?.Dps:0.0} J/s; plain: {pa.Best?.name}, {pa.Best?.Dps:0.0} J/s)");
            int hits = queue.CacheHits;
            var twin = plain.CloneDNA(); AttackProfile twinRes = null;
            queue.RunNow(new AttackTrial(twin, 9, (r, c) => twinRes = r));
            Check(queue.CacheHits == hits + 1 && twinRes == pa, "an identical body reuses the cached attack profile");
            armoured.attacks = pa; fatty.attacks = pa;

            // 70: the resolver.
            var rng = new System.Random(7);
            int FightsWon(CreatureForm x, CreatureForm y, int n, out float meanHitsTaken)
            {
                int won = 0; float hitsTaken = 0f;
                for (int i = 0; i < n; i++)
                {
                    var a = new Combatant(x, null, "A"); var b = new Combatant(y, null, "B");
                    var r = Combat.Resolve(a, b, rng, 120f);
                    if (r.Winner == a) won++;
                    hitsTaken += a.hitsLanded;
                }
                meanHitsTaken = hitsTaken / n;
                return won;
            }
            int even = FightsWon(plain, plain, 200, out _);
            Check(even > 60 && even < 140, $"two identical creatures win about half each ({even}/200)");
            int vsPlain = FightsWon(horned, plain, 200, out float hitsPlain);
            int vsArmour = FightsWon(horned, armoured, 200, out float hitsArmour);
            Check(hitsArmour > hitsPlain, $"an armoured body takes more horn hits to kill ({hitsArmour:0.0} vs {hitsPlain:0.0}); horned wins {vsPlain}/200 against plain, {vsArmour}/200 against armour");
            var demo = Combat.Resolve(new Combatant(horned, null, "horned"), new Combatant(plain, null, "plain"), new System.Random(3), 120f, true);
            Info($"example fight ({demo.seconds:0.0} s, winner {demo.Winner?.name ?? "none"}):");
            foreach (var line in demo.log.Take(8)) Info("  " + line);

            // 71: wounds change abilities.
            var w = new float[dp.parts.Length];
            w[eyes] = dp.parts[eyes].hp;
            var fx = Wounds.Of(plain.body, dp, w);
            Check(Mathf.Abs(fx.sight - 0.3f) < 0.01f && fx.speed == 1f, $"blinded eyes: sight ×{fx.sight:0.00}, speed unchanged");
            var lw = new float[legged.damage.parts.Length];
            int leg = legged.damage.Find(HitPartKind.Limb, 0);
            lw[leg] = legged.damage.parts[leg].hp;
            var lfx = Wounds.Of(legged.body, legged.damage, lw);
            Check(lfx.speed < 1f, $"a broken leg slows it (speed ×{lfx.speed:0.00})");
            var hw = new float[dp.parts.Length];
            hw[dp.segments - 1] = dp.parts[dp.segments - 1].hp * 0.5f;
            Check(Wounds.Of(plain.body, dp, hw).bite < 1f, $"a wounded head bites less (×{Wounds.Of(plain.body, dp, hw).bite:0.00})");
            var vw = new float[dp.parts.Length];
            vw[heart] = dp.parts[heart].hp;
            Check(Wounds.Fatal(dp, vw) == "heart", "a disabled heart kills");

            // 72: healing.
            var hurt = new float[dp.parts.Length];
            hurt[0] = 50f; hurt[eyes] = dp.parts[eyes].hp;
            float total = hurt.Sum();
            float healed = Wounds.Heal(dp, hurt, 0.05f, 10f, float.MaxValue);
            Check(healed > 0f && hurt.Sum() < total, $"wounds heal over time ({healed:0.0} hit points in 10 days at 5%/day)");
            var broke = new float[dp.parts.Length]; broke[0] = 50f;
            Check(Wounds.Heal(dp, broke, 0.05f, 10f, 0f) == 0f && broke[0] == 50f, "no energy or protein to spare: no healing");

            // In a running simulation: wounds, healing (paid for), a fight to the death, a carcass, save/load.
            var assets = Evolution.EditorTools.TreeSceneSetup.EnsureAssets();
            var s = new Evolution.Sim.SimSettings { creatureArrivalYear = 1f, creatureArrivalMinTrees = 0, initialCreatures = 8 };
            var sim = new Evolution.Sim.EvolutionSim(s, new Evolution.Tree.TreeGenome(), assets.roots, assets.bark, assets.leaves, 4);
            sim.creatures = new CreaturePopulation(sim, CreatureForm.Create(new CreaturePlan(), assets.gut, assets.muscle, assets.skin), 4);
            for (int d = 0; d < 400 && sim.creatures.creatures.Count < 2; d++) sim.Advance(1f);
            var pop = sim.creatures;
            Check(pop.creatures.Count >= 2 && pop.founder.attacks != null && !pop.founder.attacks.estimated,
                  $"founders arrive with a measured attack profile ({pop.founder.attacks?.Best?.Describe()})");
            if (pop.creatures.Count >= 2)
            {
                var c1 = pop.creatures[0]; var c2 = pop.creatures[1];
                var fp = c1.form.damage;
                int head = fp.segments - 1, eyesP = fp.Find(HitPartKind.Organ, (int)OrganKind.Eyes);
                c1.wounds = new float[fp.parts.Length];
                c1.wounds[head] = fp.parts[head].hp * 0.6f; c1.wounds[eyesP] = fp.parts[eyesP].hp;
                c1.fx = Wounds.Of(c1.form.body, fp, c1.wounds);
                float before = c1.wounds.Sum(), e0 = c1.energy;
                float healedBefore = pop.hpHealed;
                Check(c1.fx.sight < 0.5f && c1.fx.bite < 1f, $"a wounded creature sees less (×{c1.fx.sight:0.00}) and bites less (×{c1.fx.bite:0.00})");
                for (int d = 0; d < 10 && !c1.dead; d++) sim.Advance(1f);
                Check(c1.dead || (c1.wounds == null || c1.wounds.Sum() < before) && pop.hpHealed > healedBefore,
                      $"its wounds heal day by day ({before:0} -> {(c1.wounds?.Sum() ?? 0f):0} hit points of damage in 10 days), costing energy and protein ({pop.hpHealed - healedBefore:0} hp healed)");
                string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "evolution_combat_test.json");
                if (!c1.dead && c1.wounds != null)
                {
                    Evolution.Sim.PopulationFile.Save(sim, path);
                    var loaded = Evolution.Sim.PopulationFile.Load(path);
                    var lc = loaded.creatures.creatures.FirstOrDefault(x => x.id == c1.id);
                    Check(lc != null && lc.wounds != null && Mathf.Abs(lc.wounds.Sum() - c1.wounds.Sum()) < 0.01f, "wounds survive save/load");
                    System.IO.File.Delete(path);
                }
                int carcasses = sim.carcasses.Count, killedBefore = pop.killed;
                var fight = pop.Fight(c1, c2, true);
                Check(c1.dead != c2.dead && (c1.dead ? c1 : c2).deathCause.StartsWith("Killed"),
                      $"a fight to the death: {fight.Winner?.name} won after {fight.seconds:0.0} s, {fight.a.hitsLanded}+{fight.b.hitsLanded} hits; the loser died of '{(c1.dead ? c1 : c2).deathCause}'");
                sim.Advance(0.1f);
                Check(pop.killed == killedBefore + 1 && sim.carcasses.Count > carcasses, "the dead fighter is counted as killed and leaves a carcass");
            }

            // Random plans: valid damage profiles.
            var rr = new System.Random(5);
            int bad = 0;
            for (int i = 0; i < 150; i++)
            {
                var f = plain.CloneDNA();
                for (int m = 0; m < 15; m++) CreatureTraits.Mutate(f, rr, 0.6f);
                if (i % 3 == 0) f.plan.limbs.Add(new LimbDef { position = (float)rr.NextDouble(), claw = 1f });
                if (i % 4 == 0) f.plan.weapons.Add(new WeaponDef { kind = (WeaponKind)rr.Next(2), length = 1f });
                while (f.plan.limbs.Count > CreaturePlan.MaxLimbs) f.plan.limbs.RemoveAt(0);
                f.Rebuild();
                var p = f.damage;
                bool ok = p.parts.All(x => x.hp > 0f && !float.IsNaN(x.hp) && !float.IsNaN(x.coverage)) && p.killDamage.All(k => k > 0f && !float.IsNaN(k) && !float.IsInfinity(k))
                          && Mathf.Abs(p.parts.Where(x => x.host < 0).Sum(x => x.coverage) - 1f) < 1e-3f && AttackProfile.Estimate(f.body).Best != null;
                if (!ok) bad++;
            }
            Check(bad == 0, $"150 random body plans all get valid damage and attack profiles ({bad} bad)");

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
