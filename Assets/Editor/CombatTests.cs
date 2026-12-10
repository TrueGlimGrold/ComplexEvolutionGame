using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Body;
using Evolution.Body.Trials;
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
            var legged = With(f => f.plan.limbs.Add(new LimbDef { position = 0.5f, angle = -75f, parts = 2, length = 0.3f, thickness = 0.35f }));

            // 61-63: per-layer resistance.
            var skin = plain.body.Layer(LayerKind.Skin);
            var chitin = armoured.body.Layer(LayerKind.Chitin);
            var fat = fatty.body.Layer(LayerKind.Fat);
            float t = 0.02f;
            string Row(string n, Organism.Tissue tis) =>
                $"{n} 2 cm stops {Durability.Resist(tis, t, DamageType.Bludgeoning):0.0} J blunt, {Durability.Resist(tis, t, DamageType.Piercing):0.0} J piercing";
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

            // 64-66: damage profiles.
            var dp = plain.damage;
            int eyes = dp.Find(HitPartKind.Organ, (int)OrganKind.Eyes), heart = dp.Find(HitPartKind.Organ, (int)OrganKind.Heart), brain = dp.Find(HitPartKind.Organ, (int)OrganKind.Brain);
            Check(dp.parts.Length >= 5 && eyes >= 0 && heart >= 0 && brain >= 0 && dp.parts[heart].vital && dp.parts[brain].vital && !dp.parts[eyes].vital,
                  $"the default creature has {dp.parts.Length} parts that can be hit: {string.Join(", ", dp.parts.Select(p => p.name + (p.vital ? "*" : "")))} (* = vital)");
            Check(Mathf.Abs(dp.parts.Where(p => p.host < 0).Sum(p => p.coverage) - 1f) < 1e-3f, "hits land on surface parts by exposed area (coverage adds up to 1)");
            Check(dp.DisableDamage(eyes, DamageType.Piercing) < dp.DisableDamage(heart, DamageType.Piercing),
                  $"eyes are easy to put out ({dp.DisableDamage(eyes, DamageType.Piercing):0.0} J); the heart, inside the body, takes {dp.DisableDamage(heart, DamageType.Piercing):0.0} J piercing");
            for (int k = 0; k < DamageProfile.Types; k++) Info($"default creature: one {(DamageType)k} hit kills at {dp.killDamage[k]:0} J (through the {dp.killedBy[k]}); armoured: {armoured.damage.killDamage[k]:0} J; fatty: {fatty.damage.killDamage[k]:0} J");
            Check(armoured.damage.killDamage[(int)DamageType.Piercing] > dp.killDamage[(int)DamageType.Piercing], "chitin armour raises the piercing hit needed to kill");
            int mid = dp.segments / 2;
            float Cushion(DamageProfile p) => p.DisableDamage(mid, DamageType.Bludgeoning) - p.parts[mid].hp;
            Check(Cushion(fatty.damage) > Cushion(dp) * 1.5f,
                  $"a thick fat layer cushions blows to the body: its outer layers stop {Cushion(dp):0.0} -> {Cushion(fatty.damage):0.0} J of a blow to the {dp.parts[mid].name}");
            Check(legged.damage.parts.Count(p => p.kind == HitPartKind.Limb) == 4, "every limb part can be hit");

            // 67-69: attack trial.
            var queue = new TrialQueue();
            AttackProfile Trial(CreatureForm f, int seed) { AttackProfile r = null; queue.RunNow(new AttackTrial(f, seed, (res, c) => r = res)); f.attacks = r; return r; }
            var pa = Trial(plain, 1);
            var bite = pa.attacks.FirstOrDefault(a => a.source == AttackSource.Intake);
            Check(bite != null && bite.damagePerHit > 0f && bite.hitsPerSecond > 0f && bite.reach > 0f && bite.animation != null && !bite.estimated,
                  $"the default creature's attack trial: {bite?.Describe()}");
            // Phase 20 (step 194): a point is hard tissue in a cone. An exact body with a small hard cone gets a piercing attack from it
            // (its ability card measures it), and a body struck by it gets hurt back.
            var pointed = Founders.Mover();
            {
                var front = pointed.sections[1];
                var horn = Organism.TissueDefaults.Skin().Clone(); horn.name = "Hard tissue"; horn.hardness = 8f; horn.RecalculateDerived();
                pointed.tissues.Add(horn);
                var cone = new Section { parent = 1, attach = 1f, shape = SectionShape.Cone, a = front.b, b = front.b + front.Direction * 0.15f, r0 = 0.02f, r1 = 0f, label = BodyConvert.Point };   // (Phase 26: big enough to land hits on the ball)
                cone.layers.Add(new SectionLayer { tissue = pointed.tissues.Count - 1 });
                pointed.Add(cone);
            }
            var pointCard = AbilityTrial.RunNow(pointed, out _);
            var pointAtk = AttackProfile.FromCard(pointCard, -1).attacks.FirstOrDefault(a => a.part == pointed.sections.Count - 1);
            Check(pointAtk != null && pointAtk.type == DamageType.Piercing && pointAtk.damagePerHit > 0f, $"a small hard cone of tissue attacks as piercing: {pointAtk?.Describe()} (card: {string.Join("; ", pointCard.attacks.Select(a => $"{a.source} {a.damage:0.###} {a.type} blunt {a.blunt:0.###} sharp {a.sharp:0.###}"))})");
            var pointedForm = CreatureForm.FromGraph(pointed, null);
            Check(Combat.PointRetaliation(pointedForm) > 0f && Combat.PointRetaliation(CreatureForm.FromGraph(Founders.Mover(), null)) == 0f, "its points hurt whoever strikes it; a body without points doesn't");
            Check(pa.Best != null, $"each form fights with its best attack (plain: {pa.Best?.name}, {pa.Best?.Dps:0.0} J/s)");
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
            var horned = With(f => f.plan.mouthSharpness = 0.95f);   // a sharp front (Phase 20: no horns; the front pierces)
            Trial(horned, 2);
            int vsPlain = FightsWon(horned, plain, 200, out float hitsPlain);
            int vsArmour = FightsWon(horned, armoured, 200, out float hitsArmour);
            Check(hitsArmour > hitsPlain, $"an armoured body takes more piercing hits to kill ({hitsArmour:0.0} vs {hitsPlain:0.0}); the sharp one wins {vsPlain}/200 against plain, {vsArmour}/200 against armour");
            var demo = Combat.Resolve(new Combatant(horned, null, "sharp"), new Combatant(plain, null, "plain"), new System.Random(3), 120f, true);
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
            var s = new Evolution.Sim.SimSettings { creatureArrivalYear = 1f, creatureArrivalMinBodies = 0, initialCreatures = 8 };
            var sim = new Evolution.Sim.EvolutionSim(s, 4);
            sim.creatures = new CreaturePopulation(sim, CreatureForm.Create(new CreaturePlan(), assets.gut, assets.muscle, assets.skin), 4);
            for (int d = 0; d < 400 && sim.creatures.creatures.Count(c => !c.form.rooted) < 2; d++) sim.Advance(1f);
            var movers = sim.creatures.creatures.Where(c => !c.form.rooted).ToList();   // Phase 19: rooted founders are bodies too (no eyes)
            var pop = sim.creatures;
            Check(movers.Count >= 2 && pop.founder.attacks != null && !pop.founder.attacks.estimated,
                  $"founders arrive with a measured attack profile ({pop.founder.attacks?.Best?.Describe()})");
            if (movers.Count >= 2)
            {
                var c1 = movers[0]; var c2 = movers[1];
                var fp = c1.form.damage;
                int head = fp.segments - 1, eyesP = fp.Find(HitPartKind.Organ, (int)OrganKind.Eyes);
                c1.wounds = new float[fp.parts.Length];
                c1.wounds[head] = fp.parts[head].hp * 0.6f; if (eyesP >= 0) c1.wounds[eyesP] = fp.parts[eyesP].hp;   // step 215: an exact body has one number of health, no eyes to blind
                c1.fx = Wounds.Of(c1.form.body, fp, c1.wounds);
                float before = c1.wounds.Sum(), e0 = c1.energy;
                float healedBefore = pop.hpHealed;
                Check((eyesP < 0 || c1.fx.sight < 0.5f) && c1.fx.bite < 1f, $"a wounded creature bites less (×{c1.fx.bite:0.00}){(eyesP >= 0 ? $" and sees less (×{c1.fx.sight:0.00})" : " (one number of health: nothing targeted)")}");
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
                // Phase 19: the founders are small (8 kg) and hit softly, so one starts badly wounded or the fight outlasts its time limit.
                c2.wounds = c2.form.damage.parts.Select(p => p.hp * 0.6f).ToArray(); c2.pos = c1.pos + new Vector2(0.3f, 0f);
                c2.fx = Wounds.Of(c2.form.body, c2.form.damage, c2.wounds);
                // Designer, 2026-12-08: no fight to the death; each attacks for as long as its brain decides to. Here both are made to keep attacking.
                int rounds = 0, h1 = 0, h2 = 0;
                var flog = new System.Collections.Generic.List<string>(); for (; rounds < 400 && !c1.dead && !c2.dead; rounds++) { var er = pop.Encounter(c1, c2, flog, (me, them) => CreaturePopulation.EncounterMove.Attack); h1 += er.hitsA; h2 += er.hitsB; }
                Check(c1.dead != c2.dead && (c1.dead ? c1 : c2).deathCause.StartsWith("Killed"),
                      $"two bodies that keep attacking each other: one dies of its wounds after {rounds} encounters, {h1}+{h2} blows; it died of '{(c1.dead ? c1 : c2).deathCause}' [{string.Join(" | ", flog.Take(4))}]");
                sim.Advance(0.1f);
                Check(pop.killed == killedBefore + 1 && sim.carcasses.Count > carcasses, "the dead fighter is counted as killed and leaves a carcass");
            }

            // ---- Encounters (designer, 2026-12-08): no fight to the death; blows at each one's attack speed, reach, running away ----
            if (pop.founder.attacks?.Best != null && pop.rootedFounder != null)
            {
                var land = System.Array.FindIndex(sim.world.blocked, x => !x);
                var spot = sim.world.CellCenter(land);
                Attack Copy(Attack a) => (Attack)typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(a, null);
                CreaturePopulation.EncounterMove Fights(Creature me, Creature them) => CreaturePopulation.EncounterMove.Attack;
                // A fast striker gets more blows in than a slow one: the slow one's attack is the same, a third as often.
                var fast = pop.Introduce(pop.founder, spot, 1f);
                var slowForm = pop.founder.CloneDNA();
                var slow = pop.Introduce(slowForm, spot + new Vector2(0.05f, 0f), 1f);
                var sp = new AttackProfile(); var sb3 = Copy(pop.founder.attacks.Best); sb3.hitsPerSecond /= 3f; sp.attacks.Add(sb3); slow.form.attacks = sp;
                fast.form.attacks = pop.founder.attacks;
                var e1 = pop.Encounter(fast, slow, null, Fights);
                Check(e1.hitsB > 0 ? e1.hitsA >= 2 * e1.hitsB : e1.hitsA > 0,
                      $"in an encounter each strikes at its own attack speed: the fast one landed {e1.hitsA} blows to the slow one's {e1.hitsB} in {e1.seconds:0.0} s");
                // Out of reach: the attacker closes in first.
                var x1 = pop.Introduce(pop.founder, spot + new Vector2(0f, 6f), 1f);
                var x2 = pop.Introduce(pop.founder, spot + new Vector2(0f, 10f), 1f);
                var elog = new System.Collections.Generic.List<string>();
                var e2 = pop.Encounter(x1, x2, elog, (me, them) => me == x1 ? CreaturePopulation.EncounterMove.Attack : CreaturePopulation.EncounterMove.CarryOn);
                float firstBlow = elog.Count > 0 && float.TryParse(elog[0].Split(' ')[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float fb) ? fb : -1f;
                Check(e2.hitsA > 0 && firstBlow > 0.5f && e2.hitsB == 0, $"a body out of reach closes in before it can strike (first blow after {firstBlow:0.0} s; the other, carrying on, struck back {e2.hitsB} times)");
                // Running away: a body that runs gets away (out of reach), alive.
                var y1 = pop.Introduce(pop.founder, spot + new Vector2(0f, -6f), 1f);
                var y2 = pop.Introduce(pop.founder, spot + new Vector2(0f, -6.3f), 1f);
                float gap0 = Mathf.Max(0f, (y2.pos - y1.pos).magnitude - 0.5f * (CreaturePopulation.Length(y1) + CreaturePopulation.Length(y2)));
                var e3 = pop.Encounter(y1, y2, null, (me, them) => me == y1 ? CreaturePopulation.EncounterMove.Attack : CreaturePopulation.EncounterMove.Flee);
                Check(e3.bFled && e3.gap > gap0 + 0.05f, $"a body that runs away moves off at its own speed ({gap0:0.0} -> {e3.gap:0.0} m apart in {e3.seconds:0.0} s, {e3.hitsA} blows taken{(y2.dead ? "; as slow as its attacker, it was caught" : "")})");
                // A body that can't move stays where it is when it would run.
                var tree = pop.Introduce(pop.rootedFounder, spot + new Vector2(3f, 0f), 1f);
                var z1 = pop.Introduce(pop.founder, spot + new Vector2(3f, 0.6f), 1f);
                var at = tree.pos;
                var e4 = pop.Encounter(z1, tree, null, (me, them) => me == z1 ? CreaturePopulation.EncounterMove.Attack : CreaturePopulation.EncounterMove.Flee);
                Check(tree.pos == at && (tree.dead || e4.hitsA > 0), $"a body that can't move stays put when it would run ({e4.hitsA} blows taken{(tree.dead ? ", and died" : "")})");
                foreach (var c in new[] { fast, slow, x1, x2, y1, y2, tree, z1 }) c.dead = true;
                pop.RemoveDead();
            }

            // Random plans: valid damage profiles.
            var rr = new System.Random(5);
            int bad = 0;
            for (int i = 0; i < 150; i++)
            {
                var f = plain.CloneDNA();
                for (int m = 0; m < 15; m++) CreatureTraits.Mutate(f, rr, 0.6f);
                if (i % 3 == 0) f.plan.limbs.Add(new LimbDef { position = (float)rr.NextDouble() });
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
