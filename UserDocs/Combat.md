# Combat and durability (Phase 6)

> **Phase 20 note (2026-12-07):** a body's attacks are what its ability card measured: every section that can strike (a cone's tip, a free tip, the surface that takes things in, a running body slam). There are no horns, spikes or claws. **Its points hit back:** a body with hard cones of tissue sticking out hurts whoever strikes it. **Eating a living body** takes part of it: the body is that much smaller and grows it back from its own income (a grown body breeds from its energy first and regrows from what is left; at most 10% of it per eater per day, *livingBitePerDay*). An eater above the ground can't reach the part of a body in the ground, so a rooted body grazed bare grows back, and when a rooted body dies its part in the ground rots into the soil: only the part above can be eaten, dead or alive, so killing a body gives no more to eat than grazing it; a body with nothing in the ground dies if eaten below a tenth of its size. **There is no fight to the death** (designer, 2026-12-08). Eating and attacking are separate: anything can be eaten at any time, alive or dead, and nothing has to be killed first. A body that decides to attack another (to fend it off, or to bring it down before eating it) starts an **encounter**, played out in seconds: each body strikes at its own attack speed (its best attack's hits per second, measured in its trial), each blow does its attack's measured damage, and only a body within its attack's reach can strike; one out of reach closes in at its own speed while the other may already be striking. At each of its moves each body's brain chooses, from what it sees now (its health, wounds included), to attack, to run away (a body that can't move stays where it is) or to carry on with what it was doing. It ends when one dies, one gets away, neither wants to attack any more, or after 120 s; wounds stay.

> **2026-12-07 update (designer):** there are only **two kinds of damage**. A blow from a **large point** is **bludgeoning**; a blow from a **small point** (sharpness 0.5 or more) is **piercing**. Slashing is gone. Every attack is just called an attack, named after the part that strikes ("attack (section 2)", "attack (tip of limb 1)", "attack (whole body)"); nothing is called a bite, stab, claw or swipe. The tables below that list slashing are history.

Phase 6 builds the machinery for fights. Creatures don't yet start fights on their own: hunting, fleeing and fighting over food arrive in Phases 7 and 8. Until then, the simulation uses the code below only through `CreaturePopulation.Fight` and `Hurt`, which the tests call.

## Durability (steps 61–63)

Each layer stops part of a hit, depending on its tissue, its thickness and the damage type:

| Damage | What resists it | 2 cm of skin | 2 cm of chitin | 2 cm of fat | 2 cm of muscle |
|---|---|---|---|---|---|
| Bludgeoning | heavy, springy, soft, tough layers (density, elasticity, hardness, toughness) | 4.4 J | 1.5 J | 6.3 J | 5.3 J |
| Piercing | hard, strong layers (hardness, tensile strength) | 7.5 J | 30 J | 0.5 J | 1.5 J |
| Slashing | hard, tough layers (hardness, toughness) | 4.0 J | 12 J | 0.2 J | 1.6 J |

- **Layer by layer:** a hit passes through the layers from the outside in. Each layer takes off what it stops, and what's left goes on.
- **Cuts stay shallow:** a slashing hit also loses half its force at every layer, so cuts rarely reach the organs.
- **Armour trade-off:** hard chitin turns points and edges, but passes blows on. Soft fat cushions blows, but stops points poorly.

## Damage profile (steps 64–66)

Every form gets a `DamageProfile`, worked out from its body whenever the body is built:

- **Parts that can be hit:**
  - every body segment and limb part;
  - the eyes and nose, which sit unprotected on the surface;
  - the heart and the brain, which are inside a segment and behind its muscle, cartilage and bone.
- **Where hits land:** a hit lands on a surface part in proportion to its exposed area. A hit on a segment also reaches an organ inside it some of the time; bigger organs are reached more often.
- **Hit points:** 20 × mass^(2/3) per part, so bigger parts take more damage. The default creature's eyes have about 3 hit points; each body segment has about 270.
- **Disable damage:** for each part and damage type, the single hit needed to disable it. For the default creature, eyes need 2.8 J; the heart needs about 80 J of piercing.
- **Kill damage:** for each type, the single hit that kills, either through a vital organ (heart or brain) or by sheer damage. Sheer damage kills when the body segments together have lost 60% of their hit points.

| One hit that kills (whatever part it lands on) | Bludgeoning | Piercing | Slashing |
|---|---|---|---|
| Default creature | 32 J | 24 J | 57 J |
| With chitin armour (10%) | 31 J | 44 J | 127 J |
| With thick fat (20%) | 36 J | 22 J | 104 J |

## Attacks (steps 67–69)

- **Attack trial:** a new form runs a short physics test for each attack it has: its mouth, every spike or horn, and every clawed limb.
  - Ten random strike patterns each get 2.4 seconds in the gait race's physics.
  - The fastest the striking point moves gives the impact energy. The pattern's cycle gives the hits per second.
  - The pattern with the most damage per second wins, and its movement is kept as the attack animation.
- **Damage per hit:** impact energy × hardness factor, and a sharpness factor for piercing. The impact energy is ½ × the striking mass × speed², counting half the striking part's mass.
- **Damage type of the mouth:** grinding mouths bludgeon, tearing mouths slash, piercing mouths pierce.
- **Weapons:** sharp spikes and horns pierce, blunt ones bludgeon; claws slash.
- **Attack profile:** the result is cached per form, and identical bodies share it. A form fights with its best attack, the one with the most damage per second.
  - Until a form's own trial has run, it uses its parent's attacks (or an estimate).
  - Attack profiles aren't saved: loading re-queues the trials.
- **Results for the default creature:** a grinding bite of about 15 J, 3 times a second (25 kg of head at 1.4 m/s).
  - A horned creature's horn strikes for about 32 J of piercing, once a second. Its bite still does more damage per second.
  - A claw on a thin leg only manages about 2 J.

## The resolver (step 70)

`Combat.Resolve(a, b, rng)` plays out a fight with no physics:

1. Each side strikes with its best attack at that attack's rate. The longer reach strikes first.
2. Each hit lands on a part chosen by exposed area, loses force in that part's layers, and damages it. If the part is a body segment, the hit may also reach an organ inside it.
3. A wounded attacker hits weaker: a wounded head bites less, and a wounded body or legs strike less hard.
4. The fight ends when one side dies (a vital organ is disabled, or there is too much damage in all), or after 30 seconds.

**Examples:**

- Two default creatures win about half the time each. A fight lasts about 13 seconds and some 40 bites each.
- A horned creature beats a plain one 3 times in 4.
- Chitin armour makes the defender take more hits before it dies.

## Wounds and healing (steps 71–72)

- **What wounds do:** a creature carries its wounds (damage per part):

  | Wound | Effect |
  |---|---|
  | Eyes put out | sees trees and water at 30% of the range |
  | Nose lost | smells fruit and carcasses at 30% of the range |
  | Body wounds | crawls slower (up to half speed) |
  | Leg wounds | crawls slower still (up to −70%) |
  | Wounded head | bites less (down to 30%) |
  | Heart or brain disabled | dies |

- **Healing:** each damaged part heals 5% of its hit points a day.
  - Each hit point costs 0.1 energy and 0.5 g of protein, so a starving creature can't heal.
  - Settings: Heal Fraction Per Day, Heal Energy Per Hp, Heal Protein Per Hp.
- **Death:** a creature killed in a fight dies "Killed (heart)" or "Killed (wounds)" and leaves a carcass.
- **Saving:** wounds are saved and loaded.

## Where it shows

- **HUD:** a selected creature shows its best attack, the single hit of each type that would kill it, and any wounds with their effects.
- **Headless test:** a COMBAT line shows the mean best attack, the share of forms with a measured (not estimated) attack, the mean kill-hit per type, and kills.
- **Setting:** **Attack Trials** turns the attack trials off, which saves physics time.

## Test

**Run Combat Test** (headless only, with `-executeMethod`; removed from the menu 2026-12-07) (step 73) checks:

- layer resistances;
- `Pass` and `Needed` agree;
- cuts stay shallow;
- the damage profiles: parts, coverage, eyes against the heart, and that armour and fat protect;
- attack trials: the bite, a piercing horn, a slashing claw, and the cache;
- fights: even matches come out even, the horned creature wins more, and armour lasts longer;
- wound effects;
- healing, and that it needs energy and protein;
- in a live simulation: wounds, healing, save/load, a fight to the death and its carcass;
- 150 random body plans get valid profiles.

## Effect on the 150-year runs

- **Combat itself:** nothing in the simulation starts fights yet, so combat changed the runs only in two ways:
  - every creature now carries a 0.4 kg brain organ;
  - attack trials run in the background, at low priority, so they never delay a gait race.
- **Attack profiles:** every living form had a trial-measured attack profile.
- **Results:**

  | Seed | Creatures at year 150 | Trees at year 150 | Note |
  |---|---|---|---|
  | 1 | 42 | 45 | creatures hit the 120 cap near year 140, then grazed the forest down |
  | 2 | 17 | 134 | survived this time (died out in the last run) |
  | 3 | 19 | 211 | |
  | 4 | 0 | 146 | hit the cap near year 130, grazed the forest, and died out at year 143. A new group would arrive at year 153. |

- **Boom and bust:** seeds 1 and 4 show the boom and bust that was already starting before Phase 6. Phase 5's seed 4 also grazed its forest down to 43 trees. Once creatures evolve faster walks (about 6 m/day), they fill the 120-creature cap and eat the forest flat.
- **What could fix it:** predators (Phase 8) are the natural check. A balance change is the other option.
