# Universal activities (Phase 16)

Creatures no longer have named behaviours such as "seek leaves", "hunt", "court" or "flee". Each one has **eight activities**, and every activity can be aimed at **any target**: a body of any species (its own included), a carcass, water or a place. What a creature does comes from which (activity, target) pair its brain scores highest, given its own state and the target's numbers. Code: `Assets/Scripts/Creatures/CreaturePopulation.Activities.cs` and `CreatureBrain.cs`. Test (headless): `ActivityTests.Run`.

## The eight activities (step 159)

| Activity | Aimed at | What happens |
|---|---|---|
| **Approach** | a body, carcass, water or place | Moves towards it. Wandering, following and herding are all this. |
| **Avoid** | a body or place | Moves away from it, at the flee speed, by the fastest mode it has. |
| **Eat** | a body (alive or dead), a tree or water | Bites what it can reach. A tree gives leaves (if the mouth reaches them) or bark, whichever is worth more. A living body is bitten (it loses health and reacts). A body a tenth of the eater's mass or less is **swallowed whole**. Drinking is eating water. |
| **Attack** | a body or tree | Goes to it the fastest way and uses its best attack: a fight with a creature, damage to a tree. |
| **Reproduce** | here | One offspring (step 162). |
| **Rest** | here | Stays still. Upkeep × `restUpkeep` (0.8), and wounds heal faster. |
| **Warm up** | the warmest place sampled | Goes there and stays. |
| **Cool down** | the coolest place sampled | Goes there and stays. |

Feeding on light, soil and dead matter stays passive (trees). A body that can't move (no working gait) can't Approach or Avoid, and can only Eat or Attack what it already touches.

States are now just **Idle** (about to decide), **Moving** (on the way) and **Acting** (there, and doing it). The HUD shows both, e.g. "Eat (on the way)".

## What it sees of each target (step 160)

Every candidate target is described by the **same 15 numbers**, whatever it is. There is no "tree", "prey", "mate" or "predator" input:

| Number | Meaning |
|---|---|
| distance | how long the trip takes *this* body: log₁₀(1 + days) / 2 (1 day 0.15, 10 days 0.52, 100 days 1) |
| coming closer | 1 if it is moving at me with me as its target; otherwise half how much it heads my way |
| size | log₂(its mass / mine) / 4 |
| same species, kin | genetic clusters (Phase 9) |
| food value | what my mouth and gut would get from what I can reach on it, given what I am short of, after toxins, thorns and hardness (0..1). Less if there is under about four meals of it (a small tree gives little, and each bite hurts it more). Water: how thirsty I am (0 above 80% full) |
| danger | my chance of losing a fight with it (`CombatOdds`), 0 below 35%; kin count only if it is coming for me |
| attack reaches me | its best attack's reach covers the gap |
| alive, moving, anchored | |
| warmer | air there minus here, 10 °C = 1 |
| light, shelter | places: sunlight, tree crowns overhead |
| oxygen | 0 in deep water, otherwise 1 |

A tree is simply a body that is alive, anchored and has food value. A carcass is a body that is not alive.

**Refuge.** Seedlings are never sensed, and trees grazed below 30% health (`BrowseRefuge`) are left alone; an eater stops when its tree drops that low. Without that, booms ate the forest down to a handful of trees.

**Candidates** each time it decides: here, eight places in a ring a few body lengths out (the first roughly ahead), water (the nearest it can sense), the six most promising trees it can see, every creature it notices (sight, hearing, smell, touch) and the carcasses it can smell.

## The brain (step 161)

- **32 inputs.**
  - Own state (15): energy, the 9 store fills (a nutrient it doesn't need reads as full), oxygen (always 1 for now), warmth (body temperature between its cold and heat limits), health, age, ready to reproduce.
  - The target's 15 numbers, plus a bias.
  - **The target's line remembered** (2026-12-07, after the bias): how strongly its own line remembers the target's line, 0–1 (see "Remembering other lines" below). The founder's weights on it are 0, and its connections cost no brain energy (so adding it didn't make every brain dearer). Brains saved before this (layout 2) load with their weights in place and 0 for the new input.
- **8 outputs**, one per activity. One pass per target scores all eight pairs with it. Optional tanh hidden neurons give combinations.
- **Masks.** Pairs the body can't do score −∞:
  - Approach and Avoid without a working gait.
  - Eat with no mouth, or of a target with no food value for it (water when not thirsty).
  - Attack with no attack.
  - Reproduce until it is ready.
  - Eat and Attack of something out of reach when it can't move.
- **Stickiness.** The current pair gets +0.3, so it doesn't flicker between two nearly equal choices.
- **Cost.** Neurons and connections still cost energy each day, as before.
- **Founder instincts** are written only in target numbers:

  | Activity | Instinct |
  |---|---|
  | Eat | Food value; hunger (low energy); thirst (low water store); not far, not dangerous, not moving away, not kin; a rooted body can't fight back. |
  | Avoid | Danger, more if it is coming closer. One hidden neuron fires on "dangerous AND coming closer". |
  | Rest | When hurt, or when full. |
  | Reproduce | When ready. |
  | Warm up, Cool down | Near the cold or heat limit. |
  | Attack | A rare idea. |
  | Approach a place | Only when nothing else is worth doing. |

  Founders have only the one hidden neuron (each extra neuron costs 39 connections a day); mutation adds more.
- **Old saves and genomes.** Brain genes now carry `brain.v = 2`. An older brain (the mode brain with dispositions) is replaced by the founder brain when loaded. The behaviour dispositions (aggression, fear, curiosity, herding, hunger threshold) are gone: all of that lives in the weights now.
- **Drinking.** It drinks only at the edge of open water or on wet ground. A dry spot on the way just makes it think again and head on towards wetter ground. Once drinking it stays until its store is 95% full.
- **Gene distance.** Each brain weight counts less towards genetic distance than before (1/45 for direct weights, 1/20 for hidden ones), because there are more of them. One mutation still moves a genome about as far as it used to.

## Asexual reproduction (step 162)

- A grown creature that is **ready** has enough energy: half a body plus the offspring's cost, more if it is short of a nutrient. Its stores must also be partly full. It can then pick **Reproduce**: one offspring, a copy of itself (mutated with `creatureMutationChance`), at its `birthSize`, beside it.
- The parent pays the offspring's body plus a starting reserve of twice that (3 × birthSize × body cost). With one parent per offspring instead of two, this keeps an offspring's cost to the population about where the old litters had it. At half the reserve, numbers grew twice as fast, overgrazed the forest and crashed. Small-born forms still reproduce more often.
- There are no mates, no courting, no crossing (`Genetics.Cross` is gone) and no sexes. `sexualReproduction`, `mateSearchDays`, `mateCostFraction` and `litterInvestment` are removed. Species are still clusters of genetic distance.
- **No fruit.** `SimFruit`, fruit piles, `fruitInvestment`, the "Drop fruit" tool and seeds carried in guts are gone. A tree puts everything it saves into its offspring. Phase 18 removed `FoodKind.Fruit` too (old saves map their diet records); burrowing is gone with digging (step 173).
- **Swallowed whole.** An offspring (or any body) eaten whole dies, leaves no carcass and feeds the eater. The exception is a body whose tissues resist digestion (skin acid resistance above 0.5, chance (acid − 0.5) × 2). It rides inside for `gutPassageDays` × 0.5–1.5 and comes out alive wherever the eater has gone. The HUD counts swallowed and passed-through bodies.

## Movement modes (step 163)

Every step of a move picks a **mode** from the ability card (Phase 15), now on by default (`abilityCards`). The founder's card is measured when the world starts.

| Mode | When it is offered |
|---|---|
| Ground | flat or gentle ground (< 30°), or wading in shallow water at 0.35× |
| Climbing | up a slope over 30° at the climb trial's speed for that angle; down a drop over 45° if it holds that slope |
| Jumping | up a step no higher than its jump |
| Falling | down a drop over 45° it can't hold |
| Swimming | deep or shallow water, if it can swim |
| Flying | anywhere, if it can take off |
| Drifting | deep water, a floating body that can't swim and is already in it |
| Anchored | a body that can't move |

- **Fastest or cheapest.** Avoid and Attack take the **fastest** mode; everything else takes the **cheapest** per metre. Speeds and costs are taken relative to the card's walk (or run, when fast), then scaled onto the creature's usual gait speed.
- **No way through.** If no mode works (deep water with no swimming), it steers around.
- **Without a card**, a body walks and wades only, as before.
- **Falling** further than the fall trial's safe height costs health: 0.25 × (drop / safe − 1). It can kill (cause "Fall").

**Animation.** The pose comes from the activity, state and mode:
- the bite clip while eating;
- a look-around while resting or warming;
- the attack clip close to the target;
- otherwise the clip for the mode (swim, flap, glide or hover, climb at the nearest angle, jump), or the usual gait.

Poses crossfade over 0.3 s. Card clips are used only when their part count matches the creature's bones.

## Known limits

- Trees and creatures are still separate engines. Trees are targets that are alive and anchored, not brains of their own.
- The oxygen input is always 1 (no oxygen stores until water life).
- Only the six most promising trees in view are scored each decision (for speed).
- The founders' instincts are hand-set starting weights. A founder needs food in view: dropped on bare ground, it wanders and may starve before it finds a grove.

## Results

See the before/after table in the roadmap note for Phase 16.

## Remembering other lines (2026-12-07)

Creatures can treat another creature by the line it comes from.

- **Forming a memory.** A creature remembers the line of a creature that hurts it: in a fight (both fighters), or when it is bitten. A creature that is killed is seen by its relatives within their sight range (up to 40 m), and they remember the killer's line too.
- **What a line is.** A memory is of a body form, and it covers that form and every form descended from it, up to 64 forms down. So it covers the creature that did it, its siblings of the same form, and all of their descendants.
- **Passed on.** A newborn starts with its parent's memories. So every descendant of the creature that was hurt "knows" every descendant of the one that hurt it.
- **Strength.** Being hurt adds 0.5, seeing a kill adds 0.3, up to 1. A creature keeps up to 8 lines; a stronger new memory pushes out the weakest. Its own kin are never remembered as another line.
- **What it does.** The brain reads it as the input "target's line remembered". The founder ignores it (weight 0), so whether a line learns to avoid a remembered line, attack it or ignore it is up to evolution. Example: line 3452 is hurt by line 4254, which eats meat. Every later descendant of 3452 then sees every descendant of 4254 as remembered, and may evolve to avoid them.
- **Shown** in the inspector's Family tab ("Other lines it remembers"). Kept in saves.
- Code: `Creatures/CreaturePopulation.Memory.cs`. Test: `LifeRulesTests.Run` (headless).
