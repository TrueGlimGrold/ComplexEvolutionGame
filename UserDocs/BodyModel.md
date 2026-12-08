# One body model for all life (Phase 14)

> **Phase 20 note (2026-12-07):** everything is tissue. The section features (mouth, eyes, nose, heart, brain, thorns, toxin, camouflage, fruit) are gone; only how far offspring are put down is left (its number, 8, is unchanged so saves load). A body eats with tissue that **takes things in** (the intake trait) on a surface above the ground; in the ground the same trait takes water and minerals, and only that roots a body. It sees with tissue that **senses light** on its surface. Old saves turn a mouth into intake and eyes into a light sense on that section's outer tissue; the rest is dropped.

> **Phase 19 note (2026-12-07):** there are no trees any more. Every living thing is a body in one population, run by one engine; a body that stays put and lives on light and soil is just a body whose tissues do that. Where this page talks about trees, read "rooted bodies"; the tree engine, its genomes and its drawing are gone.

A tree and a worm are now the same kind of thing: a **body graph**. Code: `Assets/Scripts/Body/`.

## Sections (step 133)

A `BodyGraph` is a list of `Section`s. Each section grows from a parent with a lower index; the first section is the root of the body.

| Field | Meaning |
|---|---|
| `shape` | **Tube** (a tapered capsule from A to B: trunks, branches, roots, body segments, limbs), **Blob** (a ball at B: leaf clumps, heads), **Cone** (spikes, horns, claws, thorns) |
| `a`, `b`, `r0`, `r1` | End points (metres, ground at y = 0) and the radii at each end |
| `parent`, `attach` | The section it grows from, and where along it (0 = start, 1 = end) |
| `joint` | The link to the parent: **Fused** (no joint), **Hinge** (with an axis), **Ball**, **Flexible** |
| `appearsAt` | The life stage it grows at (0 baby, 1 adolescent, 2 adult) |
| `label` | trunk, branch, twig, root, leaves, body, limb, claw or weapon. Only a name; it changes nothing |
| `aspect`, `flatNormal` | How flat a tube is (1 = round, up to 12) and which way its wide face points. Added in Phase 15 for wings, fins and paddles; round sections store no gene |

A body can't be built, and `Problem()` says why, if:

- a section has no tissue, no length or no radius;
- a layer has no thickness, or the outer layer doesn't reach the surface;
- a parent index is wrong;
- something is out of bounds;
- two tubes run through each other. Parts within a few links of each other, such as a leg beside its body, may overlap. So may a chain that runs straight on. Only a chain that curls back onto itself counts.

## Layers (step 134)

Each section lists its layers from the inside out. Every layer points into the body's tissue table.

| Field | Meaning |
|---|---|
| `outer` | Outer edge of the layer, as a fraction of the section's radius (the last layer ends at 1) |
| `fill` | Share of the shell that really is tissue. A leaf clump is about 0.2% leaf and the rest is air |
| `cover` | Share of the section the layer covers, such as fur only on top |

One tissue can make many layers. A trait change to it changes all of them, just as one bark gene changes the whole tree.

## New traits (step 135)

| Trait | What it does | Nutrient |
|---|---|---|
| `insulation` 0–1 | Trapped air: the layer conducts heat as if it were 1 / (1 + 9 × insulation) as conductive | Sulfur (keratin) |
| `buoyancy` 0–1 | Gas or oil share: lowers the density in water | Nitrogen |
| `slickness` 0–1 | Slippery surface (slime, wax): climbers grip it at (1 − slickness) | Water |
| `elasticStorage` J/kg | Energy it stores when stretched and gives back at once (tongues, jumps) | Protein (nitrogen in plants) |
| `contractility` | Pulling strength: any tissue with contractility powers joints, like muscle | Protein (nitrogen in plants) |

Each trait costs `base upkeep × k × (trait / reference)²`, so a little is cheap and a lot is dear. Every trait starts at 0, costs nothing and adds no gene, so existing genomes, seed strings and runs are unchanged.

**Fur**, **Scale** and **Gland** are new tissue kinds. Like all kinds, they are only a starting mix of traits.

Photosynthesis and soil uptake are not separate traits. They are the existing sunlight and water absorption, counted by *where* the tissue sits (step 138).

## Joints (step 136)

The **split** mutation cuts a tube in two, with a hinge or ball joint between the halves. Children past the cut move to the outer half.

How far a joint bends comes from the layers that cross it: a layer at radius r stretches by bend × r / span, as for creatures. Bone doesn't bend, and hard plates bend 4× through their membranes.

Any layer that **pulls** powers the joint. That is muscle by type, or any tissue with contractility. The torque is pull × tensile strength × area × lever, with bone adding to the lever.

## Anchoring and energy (steps 137, 138)

- **Anchoring:** the `anchor` gene (0–1). A body is **rooted** when anchor > 0.5 and it has water-absorbing tissue below the ground. A rooted body takes water and minerals from the soil but can't move.
- **Light:** comes from the surface area of sunlight-absorbing tissue above the ground. The outer layer counts, and so does any porous layer (fill < 0.5).
- **Soil:** comes from water-absorbing surface tissue below the ground.
- **Eating:** needs a **Mouth** feature on a section that has a gut layer.

What a body *is* comes from what it can do (`BodyStats.Kind`):

- rooted producer (a plant);
- drifting producer;
- mobile producer (an animal with algae in its skin);
- sessile eater (a carnivorous plant, a barnacle);
- mobile eater (an animal).

`BodyStats.Viable` is a rough check: the body has water, and its light or food income covers its upkeep. The income is scaled so the default tree and the default worm each earn twice their upkeep.

## Features

Organs and chemistry that aren't tissue shells. Each sits on a section.

| Feature | Fields | Upkeep |
|---|---|---|
| Mouth | opening, sharpness | — |
| Eyes, Nose | radius in metres | Organ upkeep per kg |
| Heart | Size relative to 1% of body mass | Organ upkeep per kg |
| Brain | Share of body mass | Paid per neuron, by the brain genes |
| Thorns, Toxin, Camouflage | Strength, plus the tissue they sit in | Squared, as before |
| Fruit | Investment and dispersal | — |

## Growth (step 139)

`AtStage(stage, scale)` drops the sections that appear later, along with everything growing from them, and scales the rest. A converted tree's twigs and their leaves appear at the adolescent stage.

## Genome and mutations (step 140)

`BodyGenome` holds a graph as flat genes:

- `anchor`, `seed`;
- tissues: `t.n`, `t.0.hardness`, …;
- sections: `s.n`, `s.4.r0`, `s.4.l.1.outer`, …;
- features: `f.n`, `f.2.size`, …;
- a creature's brain genes, unchanged, as `brain.…`.

As text, it stores only the genes that differ from a built-in tree (base 0) or worm (base 1), compressed: **`EVO-B2:…`** (since 2026-12-07: numbers rounded to within 1.5%, see the Player Guide; saves still use the exact **`EVO-B1:…`** form, see `BodyGenome.ExportExact`). An unchanged built-in body's string is only a few characters long.

`BodyMutator.Apply` (or `Mutate`, which picks at random) has 18 operators:

- resize, add or remove a section;
- split a joint, fuse a joint, change a joint;
- add, remove or thicken a layer;
- change a trait; make a new tissue (a copy, maybe of another kind) for part of the body;
- duplicate, mirror or radially repeat a branch;
- change the anchoring;
- add or remove a feature;
- flatten (Phase 15): make a tube wider and thinner, or turn its wide face.

An operator returns a buildable body or nothing.

## Converters (steps 141, 143)

- `BodyConvert.FromTree(dna)`: one tube per skeleton segment and one blob per leaf clump. The default tree's mass, cost, upkeep, water, turnover, height and crown match `StageBody` exactly.
- `BodyConvert.FromCreature(form)`: the body cut into frustum slices, split at its joints, plus limb parts, claws, weapons and organs. The default worm is within 0.6% on mass, cost and upkeep, and exact on joint bend and torque. Heat loss is within 2.5%.
- `BodyConvert.ToTree(graph)` and `ToCreature(graph)` fit the old engines' genes to any graph. The default tree comes back with bit-identical genes.
- `BodyGenome.TryImport` reads `EVO-B2` and `EVO-B1`, and also `EVO-T2`/`EVO-T1` and `EVO-C2`/`EVO-C1` strings, which it converts. The packing is in `Organism/ShortGenes.cs`.
- **Save v3:** every genome base in a save also carries its body as an `EVO-B1` string. Version 1 saves still load and are converted when loaded.

## Not done yet

The running world still evolves trees and creatures through their old genomes and engines. That is why default runs are identical to before this phase (150 years, seeds 1 and 2, checked year by year).

Phase 15's trials can now measure what any body can do (see `Trials.md`). Living bodies switch to `BodyGenome` and ability cards with Phase 16. Until then, `ToTree` and `ToCreature` are the bridge.

## Tests

**Run Body Model Test** (headless only, with `-executeMethod`; removed from the menu 2026-12-07) (`BodyModelTests.Run`) checks:

- the traits;
- tree and worm stats against the old models;
- a legged, boned, spiked creature;
- growth stages;
- genome and seed-string round trips;
- old strings and save upgrade;
- 1,000+ random mutations, all buildable, with every operator used;
- **reachability**: tree → mobile in 5 viable single mutations (split the trunk, let go of the ground in steps, contractile bark) and back to rooted in 2. A greedy search also finds tree → an eating, moving animal (22 mutations).
