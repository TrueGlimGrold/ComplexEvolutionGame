# Creature body plans (Phase 5)

> **Phase 20 note (2026-12-07):** spikes, horns and claws are not parts any more (a point is hard tissue in a cone shape, in the exact body model). The nose and smell are gone. There are no mouth types or food factors: every food is eaten alike. Camouflage is not a gene. This page describes the old-style body, which exact bodies still build for some of their numbers.

## Layers

A creature is a tube of concentric layers, from the inside out:

| Layer | Always? | What it does | Cost |
|---|---|---|---|
| Gut | yes | eating: its size sets bite rate; its hardness, how well it bites | normal tissue upkeep |
| Bone | optional | a hard ring the muscles pull against: up to ×1.8 joint strength (×1.48 at default hardness). Rigid, so it doesn't limit bending | dense and heavy; cheap to keep |
| Cartilage | optional | lighter, springier support: ×1.15 joint strength | light |
| Muscle | yes | bends the joints | normal |
| Fat | optional | insulation (a poor heat conductor) and an energy store: starvation hurts 1/(1 + 4 × fat share) as much | very cheap per kg, but it's weight to carry |
| Chitin | optional | hard armour (protection in Phase 6). Stiff: it limits how far joints bend, even with soft membranes at joints counted as 4× stretchier | moderate |
| Skin | yes | grip, touch, the outer surface | normal |

- **Thickness:** each optional layer has a thickness gene (a fraction of the body radius); 0 means absent.
  - A mutation can grow a missing layer (from 0 to a thin layer), thicken or thin it, or lose it: a 25% chance whenever that gene is picked.
  - Extra layers **squeeze** the other layers instead of making the body thicker. Adding armour costs gut and muscle space.
- **Materials:** the four new tissues have their own evolvable traits: bone hardness and density, cartilage elasticity, fat conductivity and elasticity, chitin hardness and elasticity. Their tissues are always carried in the DNA, so a layer that reappears keeps its old properties.

## Segments

- Each segment (tail first, up to 4) has its own **thickness**, **muscle**, **fat** and **armour** (bone, cartilage, chitin) multipliers.
- They blend smoothly across each joint, so a creature can evolve a thick muscular front and a thin tail, or a well-padded middle.
- Segment traits are picked at a quarter of the normal mutation chance, so they don't crowd out the main body traits.

## Where it shows

- **HUD:** a selected creature lists its layers with their masses, its bone lever bonus and its fat reserve, plus a line for its mouth type, organs, limbs and weapons.
- **Mesh:** one submesh per layer. Extra layers get default colours unless you register materials: bone ivory, fat yellow, chitin dark brown, cartilage pale blue. They show as rings at the mouth.
- **Gait race:** shaped or layered bodies race with their real per-segment masses and thicknesses, and count as different bodies in the race cache. Plain bodies split their mass evenly, as before (organs add about 1 kg).
- **Headless test:** a LAYERS line shows the share of creatures with each layer, the share with shaped segments, and the mean mass. A PARTS line shows the share with limbs (and how tall they stand), the share with weapons, the mean organ effects, and the mouth types.

## Balance changes made alongside (your options 1 and 4)

- **Smaller founder:** 1.4 m long and 0.15 m radius, i.e. 98 kg with an upkeep of 2.2 per day, instead of 224 kg and 5.05.
- **More founders:** 20 arrive instead of 8. If creatures die out, a new group arrives 10 years later (**Creature Return Years**; 0 turns it off).
- **Seedling refuge:** creatures don't seek out baby trees, so a grazed-down forest can regrow. Without it, seed 1's creatures ate the whole forest by year 50.
- **Your scene:** the evolution scene file was updated: 20 founders, the new body size.

## Test

**Run Body Plan Test** (headless only, with `-executeMethod`; removed from the menu 2026-12-07) (roadmap steps 59 and 60) checks:

- the default creature is still the plain three-layer worm;
- each layer does its job and costs upkeep;
- layers squeeze the others;
- segments have their own thickness;
- genomes round-trip with layers and segments;
- organs work as before by default, cost upkeep, and bigger ones work better;
- the mouth types each favour their foods;
- legs add mass, upkeep and heat loss, lift the body, and run a gait race;
- mutations add, remove and duplicate limbs;
- weapons have the right damage type and material and cost upkeep;
- limbs, weapons, organs and the mouth survive a genome round trip;
- 200 random body plans (with limbs and weapons) build valid bodies, skeletons and meshes;
- random plans, with and without limbs, can run gait races.

## Results (150-year runs, seeds 1–4, with every part available)

| Seed | Creatures at year 150 | What evolved |
|---|---|---|
| 1 | 52 | bone in every creature, reshaped segments; shorter and lighter (77 kg), and 6 times faster (6.1 m/day) |
| 2 | 0 | its forest grows slowly, so creatures only arrived at year 138 and died of potassium shortage 9 years later. A new group would arrive at year 157, after the run. |
| 3 (cold) | 20 | fat in a fifth of them |
| 4 | 81 | small (40 kg), two joints, some chitin; slightly smaller eyes and nose |

- **Limbs and weapons appear by mutation but haven't caught on yet.** A legged form raced and competed, but on worlds of slow, bark-eating crawlers they are still a cost. Weapons wait for combat.
- **Mouths:** every surviving creature keeps a grinding mouth. It eats bark and leaves, which are nearly all the food there is.
- **Trees:** tree numbers are identical to the runs before these changes, including seed 4's storm crash to 43 trees just before year 150 (storms were removed in Phase 18).
- **Seed 2:** in the run before, seed 2's late arrivals survived with 16 creatures; this time they died. Its forest only just reaches the arrival threshold, so it is a borderline world either way.

## Limbs (steps 52, 53, 57, 58)

A limb is a chain of 1–3 tapered parts sprouting from the body: legs, arms, tails or fins.

| Gene | What it sets |
|---|---|
| Position | where along the body it sprouts (0 = tail, 1 = head) |
| Angle | direction around the body: −90° straight down, 0° sideways, +90° up |
| Sweep | tilt forwards (+) or backwards (−) |
| Paired | a mirrored left/right pair, or one limb on the midline (a tail) |
| Parts | 1 = a stub, 2 = upper and lower leg, 3 = with a foot |
| Length, thickness, taper | size, as fractions of the body's length and radius |
| Joint bend | the most each limb joint allows |
| Claw | a claw at the tip (see Weapons) |

- **Layers:** a limb has the body's layers without the gut. Bone or cartilage (if the body has them) form its core, then muscle, fat, chitin and skin.
  - So limbs add mass, upkeep and nutrients, and their skin loses heat.
  - Each limb joint's strength comes from the muscle at its base, with the bone lever bonus. Its bend limit comes from the layers, as at body joints.
- **Standing:** legs that reach below the body lift it. The creature stands on them, and its mouth reaches higher leaves (a legged test creature reached 1.16 m instead of 0.76 m).
- **Mutations:** one structural mutation grows a new limb (a small bud), duplicates an existing limb further along the body, or loses one. Each limb's own numbers then mutate like any trait (resize, move, re-angle). Up to 4 limbs, and paired limbs count once.
- **Gait race:** every limb part is its own rigid body, hinged to the part it hangs from.
  - The walking pattern drives every joint: body joints first, then each limb joint. Each part can grip or slide.
  - Legs, crawling or a mix all compete in the same 10-second race, and the cost per metre of the winning walk is charged as before.
  - In the test, a creature with one pair of legs reached 1.0 m in its first race.
- **Mesh and rig:**
  - The skeleton branches: one bone per body segment, then one per limb part, each hanging from its parent.
  - Limbs, claws, weapons and eyes are part of the creature's skinned mesh, drawn with the skin.
  - The recorded walk animates every bone.

## Organs (step 54)

| Organ | Default | What it does | Upkeep |
|---|---|---|---|
| Eyes | radius 12% of the body radius | how far it sees trees and water (bigger eyes see further; blind = 30%) | 0.15 per kg per day (nerve tissue) |
| Nose | 10% of the body radius | how far it smells fruit and carcasses | 0.1 per kg per day |
| Heart and lungs | 1% of body mass | how long it can stay active each day, so distance per day | 0.06 per kg per day |
| Brain | — | its neural network; already costs energy per neuron and connection | (per neuron) |
| Mouth | — | see Mouth types | — |

- **Defaults:** the default organs work exactly as before (×1). Together they add about 3% to the founder's upkeep.
- **Diminishing returns:** a bigger organ helps less and less. Eyes and nose help with the square root of their size, but their mass grows with the cube.
- **Loss:** eyes and a nose can be lost by mutation, and regrown.
- **Damage:** each organ has a durability, and the heart is vital. Damage itself arrives with combat (Phase 6, steps 64 and 71).

## Mouth types (step 55)

The mouth's **opening** (an old gene) and its new **sharpness** gene decide its type. Its **hardness** is the gut's, and chitin mouthparts (mandibles) add half the difference to the chitin's hardness.

| Shape | Type | Good at | Bad at |
|---|---|---|---|
| Blunt and wide | grinding | bark and leaves (up to ×2) | meat |
| Sharp and wide | tearing | meat (up to ×2) | plants |
| Sharp and narrow | piercing | fruit | leaves and bark |

- **Default mouth:** grinding, and it bites every food exactly as before.
- **Trade-off:** specialising is the cost. A mouth that tears meat well grinds bark badly.

## Weapons (step 56)

- **Spikes** sit anywhere on the body; **horns** sit on the head, pointing forwards; **claws** sit on limb tips. Each is a hard cone with a length and a sharpness.
- **Material:** the hardest outer tissue the body has: chitin, else bone, else hardened skin.
- **Damage type:** a small point pierces, a large one bludgeons (2026-12-07: slashing removed).
- **Cost:** every weapon has mass and upkeep.
- **Benefit so far:** only claws help now, by gripping the ground in the gait race (up to ×2). Spikes and horns are pure cost until combat exists, so for now evolution tends to lose them.
