# Senses and behaviour (Phase 7)

> **Phase 20 note (2026-12-07):** sight is the only sense. Hearing, smell and touch are gone. A body sees with tissue on its surface that senses light: more of it sees further, and spread over the body it sees wider. Bodies that run into each other meet (that is contact, not a sense). Camouflage is not a gene: a body is harder to see when its outer colour matches the ground. Food and water are found by sight too; in a dark cave, only what a body walks onto.

> **Phase 16 update:** the named states (flee, hunt, fight, rest, mate, wander) and the dispositions are gone. Senses, detection, camouflage and combat odds below still apply; behaviour is now the eight universal activities aimed at any target. See `Activities.md`.

Creatures now notice each other, size each other up, and flee, stand their ground, hunt, rest or herd. Hunts don't end in attacks yet: that is Phase 8 (setting **Creature Attacks**, off for now).

## Senses (steps 74–75)

| Sense | Range comes from | Default |
|---|---|---|
| Sight | eye size × eye placement × how high it lifts its eyes (looking trial) | 14 m over 215° |
| Hearing | the skin's sound, vibration and touch senses | 2 m (has to evolve) |
| Smell | the gut's chemical senses × the nose (half its range for food) | 8.4 m |
| Touch | half its length + the skin's touch sense | 0.9 m |

- **Eye placement** is a new gene:
  - forward eyes see 17.5 m over 100°;
  - side eyes see 10.5 m over 330°;
  - the default sits between them.
- **Bigger eyes** see further; a blind creature sees nothing.
- **Looking trial:** ten look-around patterns (rearing up, lifting the head) are tried in a short physics test. The one that holds the eyes highest on average wins, because a higher eye sees further.
  - The horizon grows with the square root of eye height, capped at ×2. The default creature gets ×1.09; legs lift the eyes more.
  - The winning movement becomes the look-around animation, played while resting.
  - The trial runs in the background at low priority, like the attack trial.
- **New skin genes:** hearing, vibration sense and touch can now evolve.

## Detection (step 76)

Creature A notices B if any of these works:

- **Touch:** B is right next to it.
- **Sight:**
  - B is within A's field of view, and within its sight range;
  - big creatures are seen further away (by the square root of mass);
  - camouflaged ones are seen less far, up to −70%.
- **Hearing:**
  - within A's hearing range;
  - louder when B moves (×1), quieter when it eats or stands (×0.6), quietest when it rests (×0.3).
- **Smell:** within A's smell range.

**Camouflage** is a new gene. It costs skin upkeep: 0.14 energy a day at 100% for the default creature.

## Behaviour states (step 77)

| State | What it does |
|---|---|
| Wandering | explores; curious creatures go straighter, herding ones drift towards their kind |
| Seeking / Eating / Drinking | as before |
| Fleeing | runs from a threat at 1.5× walking speed (paying for the distance), towards its herd if it herds |
| Fighting | stands its ground facing the threat (a stand-off) |
| Hunting | chases prey; on catching up, attacks (Phase 8) or, for now, gives up |
| Resting | stays put, heals 3× faster, and is quiet (hard to hear) |
| Mating | a short pause to give birth (finding a partner comes with sexual reproduction, Phase 9) |

- **New brain outputs:** Flee, Hunt and Rest.
- **New brain inputs:** "a threat nearby", "prey nearby" and "own kind nearby".
- **What counts as what:**
  - a creature hunting it is a full threat;
  - a stranger that would probably win a fight is a partial threat;
  - a stranger it would probably beat is prey;
  - its own form is kin.
- **Founder instincts:** flee from threats, rest when hurt (unless hungry or thirsty), and rarely hunt.

## Behaviour weights (steps 78, 80)

Five evolvable dispositions, stored in the genome next to the brain:

| Weight | Default | Effect |
|---|---|---|
| Aggression | 0.1 | more hunting when prey is near; bolder in fight-or-flee |
| Fear | 0.5 | more fleeing when a threat is near; more timid in fight-or-flee |
| Hunger threshold | 0 | hunger below it doesn't count (forages only when really hungry) |
| Curiosity | 0.5 | how straight it wanders: 0.5 turns up to 60°, as before; 1 goes straight |
| Herding | 0 | wandering and fleeing steer towards its own form |

Each one mutates with the brain, with a 20% chance per mutation.

## Fight or flee (step 79)

When a creature decides to flee, it first sizes up the threat:

1. It works out its chance of winning from both creatures' cached combat profiles: how long each would need to kill the other, using its best attack against the other's layers.
2. It adds some noise, plus aggression and minus fear.
3. If the result is over 0.6, it stands its ground; otherwise it runs.

For example, a creature with a 100% chance stands up to a weaker hunter, and one with a 0% chance runs.

## Where it shows (step 81)

- **State tags:** a coloured tag over every creature shows its state: wander, → food, eat, drink, flee!, hunt, fight, rest, mate. Toggle it with **Creature state tags**.
- **HUD:** a selected creature shows its senses, its dispositions, and the threat, prey or kin it noticed (and by which sense).
- **Animations:** resting creatures play their look-around animation; a creature in a stand-off rears up.
- **Headless test:** a BEHAVIOUR line shows the state counts, flights, stand-offs, hunts, rests and births, the mean dispositions, and the mean senses.

## Settings

| Setting | Default | What it does |
|---|---|---|
| Creature Behaviour | on | noticing, fleeing, hunting and herding (off = Phase 6 behaviour) |
| Creature Attacks | off | Phase 8 |
| Flee Speed Multiplier | 1.5 | |
| Behaviour Days | 1 | how long a flight, stand-off or hunt lasts before it thinks again |
| Rest Heal Multiplier | 3 | |

## Test

**Run Behaviour Test** (headless only, with `-executeMethod`; removed from the menu 2026-12-07) checks:

- eye placement, eye size, hearing, smell, touch and camouflage cost;
- the looking trial;
- detection: in front, behind, touch, heard when moving but not when resting, camouflage, size;
- combat odds: even matches, size, and chitin against a beak;
- the dispositions as genes, and their mutation;
- in a live simulation:
  - an aggressive creature hunts, and its prey senses the hunt and flees;
  - a strong creature stands its ground, and a weak one runs;
  - with attacks off, a hunt ends without a fight;
  - resting heals faster;
  - a herding creature drifts to its kind;
  - giving birth pauses.

**Saves:** saves made before this phase load creatures with the brain wiring wrong. The brain gained 3 inputs and 3 outputs, so its genes changed.

## Kin recognition

- **The rule:** two forms within 6 mutations of each other through the family tree count as the same kind. They herd together, and never treat each other as threats or prey.
- **Why:** at first only the identical form counted as kin. A child that differed by one mutation and was a bit bigger then looked like a dangerous stranger, and creatures spent much of their time fleeing their own relatives.

## Results (150-year runs, seeds 1–4)

| Seed | Creatures at year 150 | Trees at year 150 | Notes |
|---|---|---|---|
| 1 | 113 | 170 | ~1,200 flights and 71 hunts, all early on, before the lineages drifted into one kind |
| 2 | 8 | 164 | creatures arrive late (year 138) on this slow world |
| 3 | 15 | 618 | |
| 4 | 91 | 245 | fear evolved down (0.35–0.42); by year 150 most creatures had lost their eyes |

- **Survival:** creatures survived on every seed.
- **Forests:** no forest was grazed flat. Seeds 1 and 4 had boomed and crashed in the Phase 6 runs.
- **Aggression:** it stayed low, because hunting gains nothing until attacks arrive in Phase 8.
