using System.Linq;
using System.Text;
using Evolution.Creatures;
using Evolution.Creatures.Trials;
using Evolution.Organism;
using UnityEditor;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Phase 7 checks: senses (eyes, looking trial, hearing, camouflage), detection, combat odds, and behaviour in a running
    /// simulation (hunt, flee, stand ground, rest, herd). Command line: -executeMethod Evolution.EditorTools.BehaviourTests.Run
    /// </summary>
    public static class BehaviourTests
    {
        public static void Run()
        {
            var sb = new StringBuilder("[BehaviourTest]\n");
            int failures = 0;
            void Check(bool ok, string what) { if (!ok) failures++; sb.AppendLine((ok ? "  PASS " : "  FAIL ") + what); }

            var plain = CreatureForm.CreateDefault();
            CreatureForm With(System.Action<CreatureForm> change) { var f = plain.CloneDNA(); change(f); f.Rebuild(); return f; }
            const float baseRange = 14f, smellBase = 16.8f;
            SenseProfile S(CreatureForm f, LookResult look = null) => SenseProfile.Compute(f.body, baseRange, smellBase, look);

            // 74/75: senses.
            var forward = With(f => f.plan.eyeAngle = 0f);
            var sideways = With(f => f.plan.eyeAngle = 1f);
            var bigEyes = With(f => f.plan.eyeSize = 0.25f);
            var blind = With(f => f.plan.eyeSize = 0f);
            var hearing = With(f => f.skin.SetSense(Sense.Sound, 0.8f));
            var camo = With(f => f.plan.camouflage = 1f);
            var sp = S(plain);
            Check(S(forward).fieldOfView < sp.fieldOfView && S(forward).sightRange > sp.sightRange && S(sideways).fieldOfView > sp.fieldOfView && S(sideways).sightRange < sp.sightRange,
                  $"eye placement: forward eyes see {S(forward).sightRange:0.0} m over {S(forward).fieldOfView:0}°, default {sp.sightRange:0.0} m over {sp.fieldOfView:0}°, side eyes {S(sideways).sightRange:0.0} m over {S(sideways).fieldOfView:0}°");
            Check(S(bigEyes).sightRange > sp.sightRange && S(blind).sightRange == 0f, $"bigger eyes see further ({S(bigEyes).sightRange:0.0} m); a blind creature sees nothing");
            Check(S(hearing).hearingRange > sp.hearingRange * 2f, $"hearing comes from the skin's senses ({sp.hearingRange:0.0} m by default, {S(hearing).hearingRange:0.0} m with good hearing)");
            Check(sp.smellRange > 0f && sp.touchRange > 0.5f * plain.body.plan.length, $"smell ({sp.smellRange:0.0} m) and touch ({sp.touchRange:0.00} m) ranges");
            Check(camo.body.energyUpkeep > plain.body.energyUpkeep && camo.body.camouflageUpkeep > 0f, $"camouflage costs upkeep ({camo.body.camouflageUpkeep:0.000}/day at 100%)");

            var queue = new TrialQueue();
            LookResult Look(CreatureForm f, int seed) { LookResult r = null; queue.RunNow(new LookTrial(f, seed, (res, c) => r = res)); return r; }
            var lp = Look(plain, 1);
            var lps = S(plain, lp);
            Check(lp != null && lp.meanEyeHeight >= SenseProfile.RestEyeHeight(plain.body) * 0.99f && lps.horizon >= 1f && lps.horizon <= 2f && lp.animation != null,
                  $"the looking trial: it lifts its eyes to {lp?.meanEyeHeight * 100f:0} cm on average (lying: {SenseProfile.RestEyeHeight(plain.body) * 100f:0} cm), seeing ×{lps.horizon:0.00} further; the winning look-around is kept as an animation");
            var legged = With(f => f.plan.limbs.Add(new LimbDef { position = 0.5f, angle = -80f, parts = 2, length = 0.35f, thickness = 0.35f }));
            Check(SenseProfile.RestEyeHeight(legged.body) > SenseProfile.RestEyeHeight(plain.body), "standing on legs lifts the eyes");

            // 76: detection.
            var me = S(plain);
            Vector2 o = Vector2.zero;
            var target = plain.body;
            Check(Detection.Notices(me, o, 0f, target, new Vector2(0f, me.sightRange * 0.8f), 0.3f) == Detection.How.Sight, "a creature in front, within range, is seen");
            Check(Detection.Notices(me, o, 0f, target, new Vector2(0f, -me.sightRange * 0.8f), 0.3f) == Detection.How.None, "a quiet creature right behind (outside the field of view) goes unnoticed");
            Check(Detection.Notices(me, o, 0f, target, new Vector2(0f, -0.9f), 0.3f) == Detection.How.Touch, "one right next to it is felt");
            var hearer = S(hearing);
            float hd = hearer.hearingRange * 0.8f;
            Check(Detection.Notices(hearer, o, 0f, target, new Vector2(0f, -hd), 1f) == Detection.How.Hearing && Detection.Notices(hearer, o, 0f, target, new Vector2(0f, -hd), 0.3f) == Detection.How.None,
                  "a moving creature behind it is heard; the same creature resting is not");
            float camoD = me.sightRange * 0.6f;
            Check(Detection.Notices(me, o, 0f, camo.body, new Vector2(0f, camoD), 0.3f) == Detection.How.None, $"camouflage hides it at {camoD:0.0} m, where a plain one is seen");
            var big = With(f => { f.plan.length = 3f; f.plan.radius = 0.3f; });
            float far = me.sightRange * 1.3f;
            Check(Detection.Notices(me, o, 0f, big.body, new Vector2(0f, far), 0.3f) == Detection.How.Sight && Detection.Notices(me, o, 0f, target, new Vector2(0f, far), 0.3f) == Detection.How.None,
                  $"a big creature ({big.body.mass:0} kg) is seen further away than a small one");

            // 79: combat odds.
            var horned = With(f => f.plan.weapons.Add(new WeaponDef { kind = WeaponKind.Horn, length = 1.5f, sharpness = 0.9f }));
            var armoured = With(f => f.plan.chitinThickness = 0.12f);
            AttackProfile Trial(CreatureForm f, int seed) { AttackProfile r = null; queue.RunNow(new AttackTrial(f, seed, (res, c) => r = res)); f.attacks = r; return r; }
            Trial(plain, 2); Trial(horned, 3); Trial(armoured, 4); Trial(big, 5);
            float even = CombatOdds.WinChance(plain, plain), bigOdds = CombatOdds.WinChance(big, plain);
            Check(Mathf.Abs(even - 0.5f) < 1e-3f, "two identical creatures: 50% each");
            Check(bigOdds > 0.6f, $"a big creature expects to beat a small one ({bigOdds * 100f:0}%)");
            var beak = With(f => { f.plan.mouthSharpness = 0.95f; f.plan.mouthOpening = 0.3f; });
            Trial(beak, 8);
            Check(beak.attacks.Best.type == DamageType.Piercing && CombatOdds.TimeToKill(beak, armoured) > CombatOdds.TimeToKill(beak, plain) * 1.3f,
                  $"chitin armour slows a piercing attacker (a beak needs {CombatOdds.TimeToKill(beak, plain):0} s to kill a plain creature, {CombatOdds.TimeToKill(beak, armoured):0} s an armoured one)");

            // 78 (Phase 16): behaviour lives in the brain's weights, which are genes.
            var moody = plain.CloneDNA();
            moody.brain.direct[(int)CreatureActivity.Avoid * CreatureBrain.Inputs + CreatureBrain.Danger] = 0.77f;
            moody.plan.eyeAngle = 0.2f; moody.plan.camouflage = 0.4f;
            moody.Rebuild(); moody.UpdateGenome();
            var back = moody.genome.ToForm();
            Check(back.brain.W(CreatureActivity.Avoid, CreatureBrain.Danger) == 0.77f && back.brain.Hidden == moody.brain.Hidden && back.plan.eyeAngle == 0.2f && back.plan.camouflage == 0.4f,
                  "brain weights, eye placement and camouflage are genes (survive genome -> body -> genome)");
            var rngM = new System.Random(3);
            int changes = 0;
            for (int i = 0; i < 50; i++) if (!plain.CloneDNA().brain.Mutate(rngM, 0.3f, 0f, 4).StartsWith("brain: 0 ")) changes++;
            Check(changes > 40, $"brain weights drift by mutation ({changes}/50 brain mutations changed some)");

            // 77/79/80: behaviour in a running simulation.
            var assets = TreeSceneSetup.EnsureAssets();
            var s = new Evolution.Sim.SimSettings { creatureArrivalYear = 1f, creatureArrivalMinTrees = 0, initialCreatures = 4, creatureAttacks = false };
            var sim = new Evolution.Sim.EvolutionSim(s, new Evolution.Tree.TreeGenome(), assets.roots, assets.bark, assets.leaves, 4);
            sim.creatures = new CreaturePopulation(sim, CreatureForm.Create(new CreaturePlan(), assets.gut, assets.muscle, assets.skin), 4);
            for (int d = 0; d < 400 && sim.creatures.creatures.Count == 0; d++) sim.Advance(1f);
            var pop = sim.creatures;
            Vector2 spot = pop.creatures.Count > 0 ? pop.creatures[0].pos : Vector2.zero;
            var preyForm = pop.founder;

            // An attacker: big, horned, eager to attack moving bodies (its brain learned not to bother with anchored ones).
            var hunterForm = big.CloneDNA();
            hunterForm.plan.weapons.Add(new WeaponDef { kind = WeaponKind.Horn, length = 1.5f, sharpness = 0.9f });
            hunterForm.Rebuild();
            hunterForm.brain.direct[(int)CreatureActivity.Attack * CreatureBrain.Inputs + CreatureBrain.Bias] = 10f;
            hunterForm.brain.direct[(int)CreatureActivity.Attack * CreatureBrain.Inputs + CreatureBrain.Anchored] = -20f;
            hunterForm.attacks = Trial(hunterForm, 6);
            var hunter = pop.Introduce(hunterForm, spot + new Vector2(0f, -3f));
            var prey = pop.Introduce(preyForm, spot + new Vector2(0f, 2f));
            hunter.heading = 0f; prey.heading = 0f;   // the target faces away: it has to hear or smell the attacker coming
            pop.DecideNow(hunter);
            Check(hunter.activity == CreatureActivity.Attack && hunter.aim.body != null && hunter.aim.body.form == preyForm,
                  $"a creature whose brain favours attacking picks Attack aimed at a weaker body it noticed ({hunter.activity} -> {(hunter.aim.body != null ? hunter.aim.body.form.name : "?")})");
            pop.Order(hunter, CreatureActivity.Attack, Target.Of(prey));   // (it may have picked another of the founders' kind nearby)
            pop.DecideNow(prey);
            Check(prey.threat == hunter && prey.activity == CreatureActivity.Avoid && prey.aim.body == hunter,
                  $"the target notices the dangerous body coming closer (by {prey.threatSensed.ToString().ToLower()}) and picks Avoid aimed at it " +
                  $"({prey.activity}; best scores {string.Join(" ", System.Linq.Enumerable.Range(0, CreatureBrain.Outputs).Select(i => (CreatureActivity)i + ":" + prey.brainOutputs[i].ToString("0.0")))})");
            Vector2 p0 = prey.pos;
            pop.Order(hunter, CreatureActivity.Rest, Target.Place(hunter.pos), true); hunter.decisionTimer = 5f;   // hold the attacker still to measure the flight
            for (int k = 0; k < 5; k++) { prey.decisionTimer = 5f; sim.Advance(0.05f); }
            Check((prey.pos - hunter.pos).magnitude > (p0 - hunter.pos).magnitude, $"it moves away ({(p0 - hunter.pos).magnitude:0.0} m apart -> {(prey.pos - hunter.pos).magnitude:0.0} m)");

            // Not running from what it would beat: a strong creature attacked by a weak one doesn't Avoid it.
            var weakHunterForm = plain.CloneDNA();
            weakHunterForm.plan.length = 0.8f; weakHunterForm.plan.radius = 0.08f; weakHunterForm.Rebuild();
            weakHunterForm.attacks = Trial(weakHunterForm, 7);
            var strongForm = big.CloneDNA(); strongForm.Rebuild(); strongForm.attacks = big.attacks;
            var weak = pop.Introduce(weakHunterForm, spot + new Vector2(5f, 0f));
            var strong = pop.Introduce(strongForm, spot + new Vector2(6.5f, 0f));
            strong.heading = 270f;
            pop.Order(weak, CreatureActivity.Attack, Target.Of(strong));
            pop.DecideNow(strong);
            Check(strong.activity != CreatureActivity.Avoid,
                  $"a creature that expects to win ({CombatOdds.WinChance(strongForm, weakHunterForm) * 100f:0}%) doesn't run from a weaker attacker ({strong.activity})");
            var fleer = pop.Introduce(weakHunterForm, spot + new Vector2(9f, 0f));
            hunter.pos = fleer.pos + new Vector2(2f, 0f);
            pop.Order(hunter, CreatureActivity.Attack, Target.Of(fleer));
            pop.DecideNow(fleer);
            Check(fleer.activity == CreatureActivity.Avoid, $"...while one that expects to lose ({CombatOdds.WinChance(weakHunterForm, hunterForm) * 100f:0}%) moves away ({fleer.activity})");

            // With attacks off, an attack that reaches its target ends without a fight.
            int ended = pop.huntsEnded, killed = pop.killed;
            hunter.pos = prey.pos + new Vector2(0f, -0.5f);
            pop.Order(hunter, CreatureActivity.Attack, Target.Of(prey)); hunter.decisionTimer = 5f;
            sim.Advance(0.05f);
            Check(pop.huntsEnded > ended && pop.killed == killed && !prey.dead, "with attacks off, an attack that reaches its target ends without a fight");

            // Resting heals faster.
            var resting = pop.Introduce(preyForm, spot + new Vector2(-6f, 0f));
            var walking = pop.Introduce(preyForm, spot + new Vector2(-8f, 0f));
            foreach (var c in new[] { resting, walking })
            {
                pop.Hurt(c, 60f, DamageType.Bludgeoning);
                c.wounds ??= new float[preyForm.damage.parts.Length];
                for (int i = 0; i < preyForm.damage.segments; i++) c.wounds[i] = 40f;
            }
            pop.Order(resting, CreatureActivity.Rest, Target.Place(resting.pos), true); resting.decisionTimer = 5f;
            pop.Order(walking, CreatureActivity.Approach, Target.Place(walking.pos + new Vector2(-30f, 0f))); walking.decisionTimer = 5f;
            float r0 = resting.wounds.Sum(), w0 = walking.wounds.Sum();
            sim.Advance(0.5f);
            float rHealed = r0 - (resting.wounds?.Sum() ?? 0f), wHealed = w0 - (walking.wounds?.Sum() ?? 0f);
            Check(rHealed > wHealed * 1.5f, $"resting heals faster ({rHealed:0.0} vs {wHealed:0.0} hit points in half a day)");

            // Herding is just Approach aimed at kin: a brain that weights "target kin" follows its own kind.
            var herderForm = plain.CloneDNA(); herderForm.Rebuild(); herderForm.attacks = plain.attacks;
            herderForm.brain.direct[(int)CreatureActivity.Approach * CreatureBrain.Inputs + CreatureBrain.Kin] = 6f;
            var h1 = pop.Introduce(herderForm, spot + new Vector2(20f, 20f));
            var h2 = pop.Introduce(herderForm, spot + new Vector2(20f, 26f));
            h1.heading = 0f;
            pop.DecideNow(h1);
            float before = (h1.pos - h2.pos).magnitude;
            Check(h1.activity == CreatureActivity.Approach && h1.aim.body == h2, $"a herding brain picks Approach aimed at its kin ({h1.activity})");
            for (int k = 0; k < 10; k++) { pop.Order(h2, CreatureActivity.Rest, Target.Place(h2.pos), true); h2.decisionTimer = 5f; h1.decisionTimer = 5f; sim.Advance(0.1f); }
            Check((h1.pos - h2.pos).magnitude < before, $"...and moves towards it ({before:0.0} m -> {(h1.pos - h2.pos).magnitude:0.0} m)");

            // Reproducing is an activity: a well-fed grown creature picks it and has one offspring.
            var mother = pop.Introduce(preyForm, spot + new Vector2(-12f, 0f), 3f);
            mother.decisionTimer = 0f;
            int births = pop.births;
            sim.Advance(0.01f);
            Check(pop.births == births + 1 && mother.children == 1, $"a well-fed creature picks Reproduce and has one offspring ({pop.births - births} births)");
            for (int d = 0; d < 60; d++) sim.Advance(1f);
            sb.AppendLine($"       60 days later: {pop.births} births, {pop.flights} flights, {pop.standoffs} stand-offs, {pop.rests} rests");

            sb.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            if (failures == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
        }
    }
}
