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

            var plain = OldBodies.Default();
            // Phase 33: varied bodies are the old default creature with its plan changed, built as bodies.
            CreatureForm With(System.Action<LegacyCreature> change) { var c = OldBodies.Classic(); change(c); return OldBodies.Build(c); }
            const float baseRange = 14f;
            SenseProfile S(CreatureForm f) => SenseProfile.Compute(f, baseRange);
            AttackProfile Trial(CreatureForm f, int seed) { var card = Evolution.Body.Trials.AbilityTrial.RunNow(f.graph, out _); f.ability = card; f.attacks = AttackProfile.FromCard(card, f.stats?.intakeSection ?? -1); f.senses = null; return f.attacks; }

            // 74/75: senses.
            var bigEyes = With(c => c.plan.radius *= 2f);   // (a body's eyes are its seeing surface: a bigger body has bigger ones)
            var normalEyes = With(c => { });
            var blind = With(c => c.plan.eyeSize = 0f);
            var sp = S(plain);
            Check(S(bigEyes).sightRange > S(normalEyes).sightRange && !blind.body.sees, $"bigger eyes (on a thicker body) see further ({S(bigEyes).sightRange:0.0} m vs {S(normalEyes).sightRange:0.0} m); a body without eyes has none");
            Check(typeof(SenseProfile).GetField("hearingRange") == null && typeof(SenseProfile).GetField("smellRange") == null && typeof(SenseProfile).GetField("touchRange") == null && System.Enum.GetValues(typeof(Sense)).Length == 1,
                  "sight is the only sense (Phase 20: no hearing, smell or touch)");
            Check(typeof(CreaturePlan).GetField("camouflage") == null, "camouflage is not a gene (Phase 20: a body blends in when its outer colour matches the ground)");

            Trial(plain, 1);
            var lps = S(plain);
            Check(lps.measured && lps.lookEyeHeight >= SenseProfile.RestEyeHeight(plain) * 0.99f && lps.horizon >= 1f && lps.horizon <= 2f,
                  $"its trials measure how high it holds its eyes ({lps.lookEyeHeight * 100f:0} cm; lying: {SenseProfile.RestEyeHeight(plain) * 100f:0} cm), seeing ×{lps.horizon:0.00} further");

            // 76: detection.
            var me = S(plain);
            Vector2 o = Vector2.zero;
            var target = plain.body;
            float L = plain.Length, sz = Detection.SizeFactor(target);   // (sight reaches further for bigger bodies)
            Detection.How N(CreatureBody b, float bLen, Vector2 at, float hidden = -1f) => Detection.Notices(me, o, 0f, L, b, bLen, at, hidden);
            Check(N(target, L, new Vector2(0f, me.sightRange * sz * 0.8f)) == Detection.How.Sight, "a creature in front, within range, is seen");
            Check(N(target, L, new Vector2(0f, -me.sightRange * sz * 0.8f)) == Detection.How.None, "a creature right behind (outside the field of view) goes unnoticed");
            Check(N(target, L, new Vector2(0f, -0.5f * L)) == Detection.How.Contact, "one it runs into (bodies overlapping) meets it, even from behind");
            float camoD = me.sightRange * sz * 0.6f;
            Check(N(target, L, new Vector2(0f, camoD), 0.3f) == Detection.How.None, $"a body that blends in (seen at ×0.3 the distance) is hidden at {camoD:0.0} m, where a plain one is seen");
            var big = With(c => { c.plan.length = 3f; c.plan.radius = 0.3f; });
            float far = me.sightRange * sz * 1.3f;
            Check(N(big.body, big.Length, new Vector2(0f, far)) == Detection.How.Sight && N(target, L, new Vector2(0f, far)) == Detection.How.None,
                  $"a big creature ({big.body.mass:0} kg) is seen further away than a small one");

            // 79: combat odds.
            var armoured = With(c => c.plan.chitinThickness = 0.12f);
            Trial(plain, 2); Trial(armoured, 4); Trial(big, 5);
            float even = CombatOdds.WinChance(plain, plain), bigOdds = CombatOdds.WinChance(big, plain);
            Check(Mathf.Abs(even - 0.5f) < 1e-3f, "two identical creatures: 50% each");
            Check(bigOdds > 0.6f, $"a big creature expects to beat a small one ({bigOdds * 100f:0}%)");
            var beak = With(c => { c.plan.mouthSharpness = 0.95f; c.plan.mouthOpening = 0.3f; });
            Trial(beak, 8);
            Check(beak.attacks.Best != null && CombatOdds.TimeToKill(beak, armoured) > CombatOdds.TimeToKill(beak, normalEyes),
                  $"chitin armour slows an attacker (a sharp-fronted body needs {CombatOdds.TimeToKill(beak, normalEyes):0} s to kill the old default body, {CombatOdds.TimeToKill(beak, armoured):0} s an armoured one)");

            // 78 (Phase 16): behaviour lives in the brain's weights, which are genes.
            var moody = plain.Copy();
            moody.brain.direct[(int)CreatureActivity.Avoid * CreatureBrain.Inputs + CreatureBrain.Danger] = 0.77f;
            Evolution.Body.BodyGenome.TryImport(moody.Genome, out var moodyG, out _, false);
            var back = CreatureForm.FromGraph(moodyG.ToGraph(), BrainGenes.Get(moodyG.Brain()));
            Check(back.brain.W(CreatureActivity.Avoid, CreatureBrain.Danger) == 0.77f && back.brain.Hidden == moody.brain.Hidden,
                  "brain weights are genes (survive genome -> body -> genome)");
            var rngM = new System.Random(3);
            int changes = 0;
            for (int i = 0; i < 50; i++) if (!plain.Copy().brain.Mutate(rngM, 0.3f, 0f, 4).StartsWith("brain: 0 ")) changes++;
            Check(changes > 40, $"brain weights drift by mutation ({changes}/50 brain mutations changed some)");

            // 77/79/80: behaviour in a running simulation.
            var assets = TreeSceneSetup.EnsureAssets();
            var s = new Evolution.Sim.SimSettings { creatureArrivalYear = 1f, creatureArrivalMinBodies = 0, initialCreatures = 4, creatureAttacks = false };
            var sim = new Evolution.Sim.EvolutionSim(s, 4);
            sim.creatures = new CreaturePopulation(sim, OldBodies.Create(new CreaturePlan(), assets.gut, assets.muscle, assets.skin), 4);
            for (int d = 0; d < 400 && sim.creatures.creatures.Count == 0; d++) sim.Advance(1f);
            var pop = sim.creatures;
            Vector2 spot = pop.creatures.Count > 0 ? pop.creatures[0].pos : Vector2.zero;
            var preyForm = pop.founder;

            // An attacker: big, with a sharp front, eager to attack moving bodies (its brain learned not to bother with anchored ones).
            var hunterForm = With(c => { c.plan.mouthSharpness = 0.95f; c.plan.length = 4f; c.plan.radius = 0.4f; });   // (no horns since Phase 20: size makes it dangerous)
            hunterForm.brain.direct[(int)CreatureActivity.Attack * CreatureBrain.Inputs + CreatureBrain.Bias] = 10f;
            hunterForm.brain.direct[(int)CreatureActivity.Attack * CreatureBrain.Inputs + CreatureBrain.Anchored] = -20f;
            hunterForm.attacks = Trial(hunterForm, 6);
            var hunter = pop.Introduce(hunterForm, spot + new Vector2(0f, -3f));
            var prey = pop.Introduce(preyForm, spot + new Vector2(0f, 2f));
            hunter.heading = 0f; prey.heading = 180f;   // the target faces the attacker: sight is the only sense (Phase 20)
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

            // Phase 33: clear the moving bodies of the checks above (big bodies nearby are threats to the small founder kind).
            void ClearMovers() { foreach (var c in pop.creatures) if (!c.form.rooted && c != hunter && c != prey) c.dead = true; pop.RemoveDead(); }
            ClearMovers();
            hunter.pos = spot + new Vector2(-60f, 0f); prey.pos = spot + new Vector2(-60f, 30f);   // out of the way for the next check
            pop.Order(hunter, CreatureActivity.Rest, Target.Place(hunter.pos), true);
            // Not running from what it would beat: a strong creature attacked by a weak one doesn't Avoid it.
            var weakHunterForm = With(c => { c.plan.length = 0.8f; c.plan.radius = 0.08f; });
            weakHunterForm.attacks = Trial(weakHunterForm, 7);
            var strongForm = big.Copy(); strongForm.attacks = big.attacks; strongForm.ability = big.ability;
            var weak = pop.Introduce(weakHunterForm, spot + new Vector2(5f, 0f));
            var strong = pop.Introduce(strongForm, spot + new Vector2(6.5f, 0f));
            strong.heading = 270f;
            pop.Order(weak, CreatureActivity.Attack, Target.Of(strong));
            pop.DecideNow(strong);
            Check(strong.activity != CreatureActivity.Avoid,
                  $"a creature that expects to win ({CombatOdds.WinChance(strongForm, weakHunterForm) * 100f:0}%) doesn't run from a weaker attacker ({strong.activity})");
            weak.dead = true; strong.dead = true; pop.RemoveDead();
            prey.pos = spot + new Vector2(0f, 20f);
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

            hunter.dead = true; prey.dead = true;
            ClearMovers();
            // Herding is just Approach aimed at kin: a brain that weights "target kin" follows its own kind.
            var herderForm = plain.Copy(); herderForm.Rebuild(); herderForm.attacks = plain.attacks;
            herderForm.brain.direct[(int)CreatureActivity.Approach * CreatureBrain.Inputs + CreatureBrain.Kin] = 20f;
            for (int oi = 0; oi < CreatureBrain.Outputs; oi++)   // (nothing else draws it: not food, not warmth; a body is food too)
                if (oi != (int)CreatureActivity.Approach) herderForm.brain.direct[oi * CreatureBrain.Inputs + CreatureBrain.Bias] = -20f;
            var h1 = pop.Introduce(herderForm, spot + new Vector2(4f, -4f));   // near the first body (a rooted founder, on good land since Phase 19)
            var h2 = pop.Introduce(herderForm, spot + new Vector2(4f, -1f));   // in sight, a few lengths ahead
            h1.heading = 0f;
            pop.DecideNow(h1);
            float before = (h1.pos - h2.pos).magnitude;
            Check(h1.activity == CreatureActivity.Approach && h1.aim.body == h2, $"a herding brain picks Approach aimed at its kin ({h1.activity} -> {(h1.aim.body == null ? "nothing" : h1.aim.body == h2 ? "the other herder" : h1.aim.body.form.name + (h1.aim.body.form.rooted ? ", rooted" : ""))}; sight {pop.SensesOf(h1.form).sightRange:0.0} m)");
            for (int k = 0; k < 10; k++) { pop.Order(h2, CreatureActivity.Rest, Target.Place(h2.pos), true); h2.decisionTimer = 5f; h1.decisionTimer = 5f; sim.Advance(0.1f); }
            Check((h1.pos - h2.pos).magnitude < before, $"...and moves towards it ({before:0.0} m -> {(h1.pos - h2.pos).magnitude:0.0} m)");

            // Reproducing is an activity: a well-fed grown creature picks it and has one offspring.
            var mother = pop.Introduce(preyForm, spot + new Vector2(-12f, 0f), 3f);
            mother.age = pop.MaturityDays(mother.form);   // (designer 2026-12-12: an adult by age)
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
