# The universal trial suite (Phase 15)

> **Phase 19 note (2026-12-07):** there are no trees any more. Every living thing is a body in one population, run by one engine; a body that stays put and lives on light and soil is just a body whose tissues do that. Where this page talks about trees, read "rooted bodies"; the tree engine, its genomes and its drawing are gone.

> **Phase 18 (2026-12-03):** the burrow and wind trials are gone, with digging and wind (steps 173–174). Air drag in the fly trial stays.

Any body graph (Phase 14), whether a tree, a worm or something evolution invents, can now be put through the same physics tests. The results are its **ability card**: what the body can actually do, measured rather than assumed. Code: `Assets/Scripts/Body/Trials/`.

## How a body is built in physics (`BodyRig.cs`)

- **Parts.** Sections linked by fused joints make one rigid part; every real joint (hinge, ball, flexible) starts a new part. A straight run of fused tubes becomes one capsule (a worm's slices between two joints are one shape), which keeps the physics cheap.
- **Mass** comes from the layers, as `BodyMeasure` counts it. Organs ride on their sections.
- **Muscles.** Each joint gets a PD controller, as in the gait race: full force about 11° off target, about critically damped. Its strength comes from `BodyStats.jointTorque`, its range from `jointBend`. Muscles weaken as the joint speeds up (Hill). Tissue with elastic storage that crosses a joint gives a snap release, used by jumps and fast reaches.
- **Movement** is a `DriveGenome`: every joint follows a wave (amplitude, bias, phase) and every part grips for part of each cycle. One controller drives any body; there's no worm, leg or fin code.
- **Grip.** A gripping part uses high friction, from its outer tissue's grip × (1 − slickness); a hard cone (a claw) digs in. **Adhesion** is stick-slip: a gripping segment that touches a surface is held to that spot by a damped spring, up to stress × contact area × grip² × (1 − slickness), and slips beyond that. It resists being pulled off or dragged along, but never presses the body in.
- **Fluids**, per segment:
  - Water: buoyancy from volume (gas spaces in buoyant tissue displace extra water) and drag split into wide, thin and lengthwise parts.
  - Air: the same drag, plus wing behaviour for flat sections (aspect > 1.5). The push rises with the angle of attack (about 2π per radian) until it stalls near 17°, and the centre of pressure moves from the quarter chord back to the middle as the angle grows. That is what makes a wing steady in pitch.
  - Soil: drag that scales with hardness, plus a yield stress. A hard tip helps when pushing forwards.
- **Anchored bodies** (trees) are held by a joint that tears at anchor × buried root area × 20 kPa.

New body genes: `aspect` (how flat a section is) and `flatNormal` (which way its wide face points), with a **Flatten** mutation. Round sections are unchanged and add no genes.

## The trials (`BodyTrials.cs`)

Each trial is a **stage** of a few **lanes**: copies of the body side by side in one physics world, each with its own environment and movement. All stages run at once in two waves. Running goes first, because the other stages start from its best movement. Everything else then runs together.

| Step | Stage | Lanes | Result |
|---|---|---|---|
| 144 | **run** (5 s) | 5 random movements | run speed (the fastest), walk speed (the cheapest per metre), energy per metre, run clip |
| 145 | **climb** (3 s) | gravity tilted to 30°, 60°, 90° and 180° (a ceiling); at each angle, one lane moving and one holding still while gripping | climb speed per angle, steepest angle held, energy per metre, clips |
| 146 | **cling** (3 s) | hanging under a bar and beside a trunk, at slickness 0, 0.4 and 0.8 | the most slickness it sticks to, on a bar and on a trunk; how long it hangs |
| 147 | **swim** (4 s) | one limp lane (floats or sinks?), two under water, one at the surface | speed submerged and at the surface, floats/sinks/neutral, holds a depth, energy per metre, clip |
| 148 | **fly** (5 s) | take-off from the ground; glides from 20 m launched along the nose at the body's own flying speed, at 4 angles; hover | take-off yes/no, flight speed, glide ratio, hover yes/no, clips |
| 149 | **jump** (2 s) | crouch, then snap (springs released) | height, distance, landing speed and whether it survives it, clip |
| 151 | **carry** (3 s) | the best run with 0.5×, 1×, 2× and 4× its own mass on its back | the most it carries at ≥ 30% of its run speed |
| 152 | **fall** (to touch-down) | limp drops from 1, 3, 10 and 30 m | safe fall height (∞ if it survives 30 m: it has reached its top falling speed) |
| 153 | **righting** (3 s) | starts upside down | rights itself yes/no, clip |
| 154 | **search** (3 s) | turning on the spot | scan speed (°/s) |
| 155 | **attack** (2 s) | each damage source swung as hard as it can be | damage, reach, speed, cooldown, energy, clip |

Worked out from the body, not simulated:

- **Crush mass** (151): each rigid part that carries real weight resists with its layers' strength over its side area. The weakest part sets the limit.
- **Senses** (154): sight range and field of view from the eyes (size, placement, how high the eye is held), smell from the nose, hearing, vibration and touch from sensory tissue. All of them use the measured scan speed.
- **Attacks** (155) come from every damage source:
  - the mouth (bite);
  - every cone, which pierces if its point is small (sharpness 0.5 or more) and bludgeons if it is large;
  - the free tip of every jointed chain (a whip, or a fast elastic reach like a tongue);
  - a body slam (mass × run speed).

  Holding is estimated from the strongest joint behind the striking part against the weight at its reach. Chains of 3 or more joints can squeeze. The body's **best attack** (highest damage per second) is the one Phase 16 uses.
- **Reach** (156): how high and how far the mouth gets, tracked across every lane, and the eye height.
- **Safe impact speed**: 6 m/s × √(toughness / 5) × size^(−¼), between 2 and 30 m/s. Small, tough bodies take harder knocks.

## The ability card (step 157)

`AbilityCard` holds every number above, plus clips (`run`, `climb30`, `swim`, `glide`, `jump`, `righting`, the best attack and others), `Summary()`, which stages were skipped, and the time spent.

Cards are cached by a hash of the body's genes, so an identical body never runs the trials twice. Each card uses its own random numbers, seeded from that hash. The simulation's random stream is never touched, and the same body always gets the same card.

**Not used by the simulation yet.** The running world still uses the gait race, the attack trial and the look trial. Phase 16 switches it to cards. Until then:

- **Settings → Background trials → Ability cards** (`SimSettings.abilityCards`, off by default) gives every new creature body a card in its own queue, after the gait races, with what's left of the trial time. It's stored in `CreatureForm.ability`. With it off, nothing changes: a 150-year run on seed 2 is identical to one made with the pre-Phase-14 code.
- Trees get a card through the tool (`AbilityTrial.RunNow(BodyConvert.FromTree(dna), …)`), not one per tree in a running world. Every tree is a new body, and their cards are mostly zeros.

## Budget (step 158)

- **Priority and dependencies:** running first, then everything else side by side in one world. Stages a body can't do are skipped at once and score 0: a rooted body skips all movement, and the fly stage is skipped when all the body's surfaces at 20 m/s couldn't lift its weight.
- **Early exits:** the fall stage stops at touch-down, righting stops once it's up, and cling stops once everything has fallen off.
- **No stalls:**
  - Lanes are built one per step.
  - Finished lanes are removed one per step.
  - Physics worlds come from a shared pool (in the test, 3 worlds serve all the cards).
  - Each part's state is read from the engine once per step.
- **Measured (this machine; timings vary ±30% between runs):**

  | Body | Card time |
  |---|---|
  | Default worm | 250–340 ms |
  | 5 cm worm | 270–340 ms |
  | Glider | 70–90 ms |
  | Tree | 70–80 ms |
  | 10-part, 13-joint legged and horned body | 600–1,000 ms |

  - 99% of steps take under 2 ms.
  - The longest single step, 13–18 ms, is the very first lane of the first card, which includes creating the physics world.
- **At 10× speed** a world makes about 0.44 new forms a second. Trials get 4 ms a frame (`trialMsPerFrame`), so a card may take about 540 ms on average. The test bodies average about 300 ms. Complex bodies take longer, so a burst of them makes the queue lag for a while.

## Tests

**`AbilityTests.Run`** (Run Ability Trial Test, headless only) checks:

- the default worm: it runs, swims and bites; it can't hang from a bar or a trunk and doesn't survive every fall; it skips flight;
- that the same body gives the same card, and that cache hits and keys work;
- square-cube: with the same sticky skin, a 5 cm worm holds a vertical wall where a 1.4 m worm stops at 60°;
- small bodies survive bigger falls;
- a glider (heavy head, flat 4° wings, small tail) glides 4.2:1;
- buoyant tissue floats;
- every damage source on a legged, horned body is tried;
- the budget.

Debug tools: `GlideDebug` (menu), `ClimbDebug`, `SimOverhead`.

## Known limits

- **Movement search:** random wave patterns, about 5 per stage. No evolved gait search yet. Jet pulses and fin sculling are only as good as a wave can make them. No test body jumps or takes off yet: the stages work, but no body built for them has been tried.
- **Climb:** slopes only, as tilted gravity on flat ground. There are no stairs.
- **Senses:** one turning trial gives the scan speed for every sense. There are no separate smell-tracking or sound-tracking runs.
- **Holding and squeezing:** estimated, not simulated by wrapping.
