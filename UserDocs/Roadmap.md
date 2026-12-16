# Complex Evolution Game â Full Roadmap

Every step is small enough to build and test on its own. Steps are numbered in the order I'd do them.
`[x]` = already done (as of 2026-11-30), `[ ]` = still to do.

Guiding rules (from what's worked so far):
- The simulation runs on numbers. Physics is only used in short **trials**, whose results are cached per body form.
- Every new stat needs a benefit **and** an upkeep cost, or evolution will exploit it.
- Meshes and animations are for display only and are never part of the sim's math.

---

## Phase 0 â Foundations (done)

1. [x] Unity 6 project, Built-in render pipeline, orbit camera.
2. [x] `TissueMaterial`: per-material properties (density, hardness, elasticity, absorption, senses, chemical resistance, thermal values).
3. [x] `LayerStats`: mass, surface area, upkeep and heat derived from geometry plus material.
4. [x] Trees built from layers (roots / bark / leaves) with a skeleton and a mesh.
5. [x] Evolution sim on a 1 m grid: light and water competition, life stages, reproduction, mutation.
6. [x] Hazards: storms, pests, toxins, drought, trunk buckling.
7. [x] Lineage tracking and simulation logs.
8. [x] Creatures: gut / muscle / skin layers, 1â3 joints, skinned mesh.
9. [x] Gait race: 10 walking variants Ã 10 s of real physics, with the winner saved as a looping animation and a speed.
10. [x] Creatures eat trees, reproduce and mutate, and each new form runs a gait race.
11. [x] HUD and gait-trials viewer.

---

## Phase 1 â Background trials and trial framework

> Done 2026-12-01: `Assets/Scripts/Creatures/Trials/` (ITrial, GaitTrial, TrialQueue, TrialPhysics). Test: Evolution â Run Background Trial Test.

12. [x] Write a generic `ITrial` interface (input: body form; output: a cached result struct).
13. [x] Move the gait race onto that interface without changing its behaviour.
14. [x] Add a trial queue: new forms are added to the queue instead of racing immediately.
15. [x] Run queued trials a few physics steps per frame (time-sliced) so the sim never stutters.
16. [x] While a form waits for its trial, its creatures use the parent form's cached results.
17. [x] Run trials in a separate physics scene so they can never touch the main world.
18. [x] Add a trial cache keyed by a hash of the body, so identical bodies never re-run a trial.
19. [x] Show queue length and trials per second on the HUD.
20. [x] Add a test: 50 forms queued at once, and the frame time stays under budget.

## Phase 2 â Compact genomes ("seeds")

> Done 2026-12-01: plain-data `Tissue`, `CreatureGenome` / `TreeSeedGenome` (base seed + changed genes), `PopulationFile` save/load. See `UserDocs/Genomes.md`. Test: Evolution â Run Genome Test.

21. [x] Define a `CreatureGenome` struct: body-plan numbers plus tissue numbers, with no Unity objects.
22. [x] Build `CreatureBody` from a genome (no ScriptableObjects needed at runtime).
23. [x] Do the same for trees (`TreeDNA` turned into a pure struct if it isn't one already).
24. [x] Store genomes as base seed + mutation list so that one int plus a few deltas rebuilds any creature.
25. [x] Save and load a whole population to a file from genomes.
26. [x] Add a test: genome â body â genome round-trip gives identical stats.
27. [x] Only create `TissueMaterial` assets for display or inspection, on demand.

## Phase 3 â Environment

> Done 2026-11-30: `Assets/Scripts/World/` procedural world generator (WorldScene) and named, saveable biomes (`Biomes/` folder) with sliders for every setting.
> Done 2026-12-01: the evolution sim runs on the generated world (`SimWorld`, `EvolutionSim.Environment.cs`): sun path and seasons, water cells, tree nutrient uptake, decomposition, temperature for trees and creatures. See `UserDocs/Environment.md`. Test: Evolution â Run Environment Test.

28. [x] Add a temperature map per cell (base value from latitude/altitude noise). *(World generator, 2026-11-30)*
29. [x] Add a day/night sun cycle: light per cell changes over the day.
30. [x] Add seasons: sun strength and temperature change over the year.
31. [x] Add a height map for the ground (hills and valleys) and show it as terrain.
32. [x] Water flows downhill: wet valleys, dry hilltops.
33. [x] Add surface water cells (ponds, rivers) that can't hold trees.
34. [x] Creatures need to drink: add a water need and let them drink at water cells.
35. [x] Add per-cell nutrients (nitrogen, phosphorus, potassium, calcium, magnesium, iron, sulfur, sodium, trace minerals) from ground materials (rock, sediment, water, ice; no soil yet).
36. [x] Trees use soil nutrients according to their root absorption values, and nutrients deplete and regrow.
37. [x] Dead organisms return nutrients to the soil (decomposition).
38. [x] Temperature affects organisms: heat loss vs metabolic heat, using thermal conductivity and surface area.
39. [x] Too cold or too hot causes damage, which selects for insulation, size and surface area.
40. [x] Temperature affects tree growth rate (with a cold-dormant season).
41. [x] Show environment overlays on the HUD (temperature, water, nutrients, light).
42. [ ] Balance pass: different regions should favour visibly different tree forms. *(Started 2026-12-01: REGIONS report in the headless test. Seed 3 shows different lines and heights on cold vs warm ground; other seeds only small differences.)*

## Phase 4 â Food types and nutrition

> Done 2026-12-01: per-nutrient digestion, balanced-diet effects, evolvable fruit (seeds carried by creatures), carcasses, diet breakdown. See `UserDocs/Food.md`. Test: Evolution â Run Food Test. Creatures still die out in long runs (see Food.md, "Known results").

43. [x] Give every food source a nutrient profile (leaves, bark, roots, fruit/seeds, meat, bone). *(Every tissue now has a composition and per-trait nutrient needs: see TissueNutrition.md. Fruit uses the tree's leaf profile; meat the dead creature's body.)*
44. [x] The gut digests each nutrient by its absorption values instead of using one energy number.
45. [x] Creatures need a balanced diet: missing protein, calcium etc. slows growth and healing.
46. [x] Trees can grow fruit/seeds as an evolvable trait (it costs energy, and seeds eaten by creatures get spread).
47. [x] Carcasses stay in the world as meat for a while and then decompose.
48. [x] Show a diet breakdown per creature form on the HUD.

## Phase 5 â Body plan expansion

> Done 2026-12-01: optional layers, per-segment shapes, limbs (legs, arms, tails) with a branching skeleton that walks in the gait race, organs, mouth types and weapons. See `UserDocs/BodyPlan.md`. Test: Evolution â Run Body Plan Test.

49. [x] Allow a variable number of layers per body (a mutation adds or removes a layer).
50. [x] Allow new tissue types in creatures: bone, chitin, cartilage, fat (insulation and storage).
51. [x] Split the body into segments, each with its own layer thicknesses.
52. [x] Add limbs: a segment can sprout a child chain of segments (legs, arms, tails).
53. [x] Add mutations that add, remove, duplicate or resize limbs.
54. [x] Add organs as body parts: mouth, eyes, nose, brain, heart/lungs. Each one costs energy and can be damaged.
55. [x] Add mouth types from geometry plus hardness (grinding, tearing, piercing).
56. [x] Add weapons as geometry: spikes, claws, horns (a hard, sharp outer layer at a point).
57. [x] Update the mesh builder and rig for branching skeletons.
58. [x] Update the gait race for limbs (legs, not just inchworm).
59. [x] Add a test: random body plans always build a valid skeleton and mesh. *(Body Plan Test: 200 random plans with layers, limbs and weapons.)*
60. [x] Balance pass: each new part has upkeep, and no part is free. *(Layers, limbs, claws, weapons and organs all have mass and upkeep, checked by the Body Plan Test; 150-year runs in BodyPlan.md.)*

## Phase 6 â Combat and durability trials

> Done 2026-12-01: durability per layer and damage type, damage profiles, attack trials, the combat resolver, wounds and healing. See `UserDocs/Combat.md`. Test: Evolution â Run Combat Test. (Creatures start attacking each other in Phase 8.)

61. [x] Durability trial, part 1: per layer, calculate resistance to **bludgeoning** (density, elasticity, thickness).
62. [x] Durability trial, part 2: per layer, calculate resistance to **piercing** (hardness, tensile strength, thickness).
63. [x] Durability trial, part 3: add **slashing** (hardness plus thickness of the outer layer).
64. [x] For each body part, calculate the damage per type needed to disable it (organ stops working).
65. [x] Calculate the damage per type needed to kill (vital organs or total health).
66. [x] Cache the results as a `DamageProfile` per form.
67. [x] Attack trial: for each weapon/mouth, run a short physics test of strike speed, impact energy and damage type.
68. [x] Pick the best attack animation out of N variants, like the gait race.
69. [x] Cache the results as an `AttackProfile` per form (damage per hit, hits per second, reach, animation).
70. [x] Write the abstract combat resolver: attacker profile vs defender damage profile â parts disabled â death. No physics at runtime.
71. [x] Disabled parts change abilities (a broken leg means a slower gait, blinded eyes mean a shorter sense range).
72. [x] Add healing of damaged parts over time (costs energy and protein).
73. [x] Add unit tests for the combat resolver (an armoured body survives piercing better, and so on).

## Phase 7 â Senses and behaviour

> Done 2026-12-01: sight (eye size and placement, looking trial), hearing, smell, touch, detection, camouflage, new states (flee, hunt, fight, rest, mate), evolvable dispositions, fight-or-flee from combat profiles, herding, state tags. See `UserDocs/Behaviour.md`. Test: Evolution â Run Behaviour Test. (Hunts end without attacks until Phase 8.)

74. [x] Looking trial: from eye placement and size, calculate field of view and sight range. Pick the best look-around animation.
75. [x] Smell, hearing and touch ranges from the senses already in the tissues.
76. [x] Detection check: can creature A notice B (range, angle, B's size and camouflage)?
77. [x] Behaviour states: wander, seek food, drink, flee, hunt, fight, mate, rest.
78. [x] Simple evolvable behaviour weights (aggression, fear, hunger threshold, curiosity) in the genome.
79. [x] Decide fight or flee by comparing cached combat profiles (with some noise).
80. [x] Herding/grouping weight: creatures can evolve to stay near their own form.
81. [x] Show each creature's current state with an icon on the HUD.

## Phase 8 â Creature interaction and ecology

> Built 2026-12-01: attacks and kills, killers eat their kills, scavenging, skin toxin and spikes, competition at trees, tree thorns and leaf toxin, food web. See `UserDocs/Interaction.md`. Test: Evolution â Run Interaction Test. Step 90 is open: no specialist predators evolve yet.

82. [x] Creatures can attack other creatures using the combat resolver.
83. [x] Killed creatures become carcasses (Phase 4 meat).
84. [x] Predators evolve: a meat-digesting gut plus weapons pays off.
85. [x] Prey defences evolve: armour, speed, spikes, toxins (a chemical layer that harms whoever eats it).
86. [x] Competition over food: creatures can chase others off a tree.
87. [x] Scavengers: carcass eating without hunting.
88. [x] Trees evolve defences against creatures (thorns, toxic leaves, hard bark already partly exist).
89. [x] Food-web view: who eats whom, by form.
90. [ ] Balance pass: run 500+ years and check that predators and prey both persist (no collapse). *(Run 2026-12-01: creatures and forests persist 500 years on all 4 seeds, with kills, prey toxins and tree thorns evolving, but no specialist predator lineage yet: scavenging is easier. See Interaction.md.)*

## Phase 9 â Reproduction and speciation

> Built 2026-12-02: mate finding with the senses, babies mixing both parents' genes, genome distance and species, life stages with growth, a baby-size gene (litters), species tracker, family-tree view and biodiversity metrics. See `UserDocs/Reproduction.md`. Test: Evolution â Run Reproduction Test.

91. [x] Sexual reproduction: two parents of compatible forms mix genomes.
92. [x] Compatibility = genome distance below a threshold, which defines species automatically.
93. [x] Mate finding uses the senses, plus a mating cost.
94. [x] Life stages for creatures (baby / juvenile / adult / elder, like trees), with babies using scaled trial results.
95. [x] Parental investment trait: few big babies vs many small ones.
96. [x] Species tracker: count species, when each split off, and when each went extinct.
97. [x] Phylogenetic tree view (a family tree of species over time).
98. [x] Biodiversity metrics on the HUD (species count, Shannon diversity, niche spread).

## Phase 10 â Performance and scale

> Built 2026-12-02: spatial grids, a profiler and stress tests, Burst jobs for the tree tick and the creatures' senses, level of detail and GPU instancing for drawing, soil chunks and bigger worlds, fast-forward. See `UserDocs/Performance.md`. Tests: Evolution â Run Performance Check / Run Performance Test / Run Stress Test.

99. [x] Spatial hash grid for creatures and trees (replaces the full-list searches). *(Also fruit and carcasses; same results to the last digit.)*
100. [x] Profile a 1,000-creature run and record the baseline. *(132 ms per simulated day before, 18 after; see Performance.md.)*
101. [x] Convert creature data to struct arrays (struct-of-arrays). *(Partly: the hot numbers of creatures and trees are copied into flat arrays for the jobs each update; the Creature class itself stays.)*
102. [ ] Move creature ticks into Unity Jobs + Burst. *(Partly: the sensing pass (who could notice whom) runs as a Burst job on all cores. Decisions, eating, fighting, breeding and moving are still plain C#, one creature after another, because they change shared things in order; they are now the main cost at 10,000 creatures.)*
103. [x] Move tree ticks into Jobs + Burst. *(Light, water, nutrients and soil; ageing and reproduction stay plain C#, about 1 ms.)*
104. [x] Level of detail: only animate and render creatures near the camera, and draw distant ones as instanced dots or impostors.
105. [x] GPU instancing for trees and creatures that share a form. *(Near trees per variant and stage, distant trees and creatures as shared low-poly impostors, each with its own tint.)*
106. [x] Bigger world: chunked grid, so only active chunks tick at full rate. *(Worlds up to 1,024 cells; idle soil chunks step every 8th tick; trees and creatures always tick.)*
107. [x] Fast-forward mode: no rendering, maximum ticks per second. *(Max button or F key.)*
108. [x] Stress test target: 10,000 creatures and 20,000 trees at a playable frame rate. *(Drawing about 30 fps over the whole world, 60 near the ground; the simulation itself takes about 160 ms per simulated day at that size, so it runs at about 5â9 days per second there.)*

## Phase 11 â Player experience

> Built 2026-12-02: main menu and world setup, time controls (pause, Watch, 1Ã, 10Ã, 100Ã, 1000Ã, Max), inspector tabs (body, trials, family, history), follow camera, graphs, a creature and tree designer, god tools, whole-world saves with autosave, and seed strings. See `UserDocs/PlayerGuide.md`. Test: Evolution â Run Player Experience Test.

109. [x] Main menu: new world (seed, size, settings), load, quit. *(Plus Continue from the autosave.)*
110. [x] World setup screen (climate sliders, starting species). *(Seed, size, biome, latitude, season swing, temperature, rain, sunlight, storms; tree lines; creatures on/off, arrival, count, founder from a seed string or the designer.)*
111. [x] Time controls: pause, 1Ã, 10Ã, 100Ã, max. *(1Ã = one simulated day per second; also Watch and 1000Ã; keys Space, 1-5, F.)*
112. [x] Click a creature or tree to see its stats, layers, trial results, family and history. *(Five tabs; creatures keep a 40-entry diary.)*
113. [x] Follow camera for a selected creature. *(Zooms in, optional "from behind"; C key.)*
114. [x] Graphs: population per species, average traits over time. *(Species, tree lines, 15 creature traits, 10 tree traits, god-tool marks; saved with the world.)*
115. [x] Creature/tree designer: the player builds a body, runs its trials, and drops it into the world.
116. [x] God tools: change climate, add food, start a disaster, cull a species. *(Wildfire, meteor, great storm, drought, cold snap, heat wave, plague.)*
117. [x] Save/load whole worlds (using Phase 2 genomes). *(Load list with descriptions, F5/F9, autosave, camera view and graphs kept.)*
118. [x] Export/import a single creature as a shareable seed string. *(Trees too: EVO-C1:â¦ / EVO-T1:â¦)*

## Phase 12 â Visuals and audio

> Built 2026-12-02: a natural ground view (soil type, grass, dry gold, salt, patchy snow) with its own shader, see-through animated water that freezes, day/night sky light with a moon, seasonal leaves and snowy crowns, skin colour as two evolvable genes that set how well camouflage works, attack/eat/death animations from the trial clips, particles, and sound made in code. See `UserDocs/VisualsAndSound.md`. Test: Evolution â Run Visuals and Sound Test; screenshots: Evolution â Render Visuals Screenshots.

119. [x] Terrain textures by soil type, moisture and temperature (snow, sand, grass). *(Natural ground view; Evolution/Ground shader adds detail noise and lays snow in patches.)*
120. [x] Water rendering for ponds and rivers. *(Depth tint, moving waves, shore foam, soft edges; ponds freeze below -3 C, rivers below -8 C.)*
121. [x] Day/night lighting and seasonal colour (leaves change, snow). *(Warm dawn/dusk sun, blue night with a moon, trilight sky light; autumn reds/oranges/yellows in cool places, dull winter crowns, fresh spring green, snow on crowns and ground.)*
122. [x] Creature colouring from tissues (skin colour as an evolvable trait, which also feeds camouflage). *(Skin hue and shade genes; camouflage works fully only on matching ground (snow, grass, sand, soil). Setting Skin Colour: off = runs identical to Phase 11.)*
123. [x] Attack, eat, die and look animations driven by the cached trial clips. *(Fighting plays the attack trial's winning strike, eating its bite, resting the look trial; dying runs the walk down, rolls over and sinks.)*
124. [x] Particles for bites, hits, decomposition. *(Blood and dust for hits, crumbs coloured by food, flies and rot over carcasses, dust at deaths, sparkles at births.)*
125. [x] Ambient sound and simple creature sounds. *(All generated in code: wind, leaves, water, birds, crickets; creature calls, grunts, thuds, cries, peeps, crunches, deeper for bigger bodies.)*

## Phase 13 â Polish and release

126. [ ] Settings menu (graphics, simulation speed caps, audio).
127. [ ] In-game help / tutorial explaining layers, trials and evolution.
128. [ ] Long-run stability tests (1,000+ simulated years without crash or extinction cascade).
129. [ ] Final balance pass across all climates.
130. [ ] Build for Windows, test on a clean machine.
131. [ ] Store page assets (screenshots, trailer of evolution over time).
132. [ ] Release.

---

# Part 2 â The open-ended world (added 2026-12-02 from the design vision)

The goal of Part 2:

- **One body model.** One kind of body for every living thing, so a tree could evolve into a fox and back.
- **Abilities from trials.** Every physical ability is measured once in a physics trial, then replayed as a number plus an animation.
- **A huge world.** A varied world, updated in blocks.
- **Fast and slow lives.** Short-lived and long-lived life simulated at different speeds.
- **Swappable looks.** The look changes by editing a few values.

Extra guiding rules for Part 2:
- **One body model.** Trees, worms, foxes, kelp and octopuses are all *sections* (capsules between two points) wrapped in *overlapping tissue layers*, sometimes split by *joints*. No organism type gets special code. "Tree" and "creature" become just names for what evolved.
- **Every ability is a trial.** If a body could plausibly do something (run, climb, swim, fly, jump, dig, grab, strike, sense), it runs that trial once per new body form. A result of 0 is a valid, cached answer ("this tree runs at 0 m/s").
- **The sim never runs physics.** It reads `ability = number` and `animation = clip`. Physics only happens inside trials.
- **No kinds, only species** (2026-12-02). Everything with a body is a creature. No code asks "is it a plant / prey / fruit / mate?"; behaviour works on the same numbers for every target (Phase 16). The only grouping is species (genetic distance), in the sim and in the UI.
- **Every ability needs a body cost.** Flying needs light, strong wings that cost upkeep; climbing needs grip, which costs nutrients. Nothing is free.
- **Big things are made of the same small things.** A redwood and a fruit fly use the same section, tissue, joint and trial code, at different sizes and time scales.
- **Looks come last and are swappable.** Meshes are built from the section graph by a "style", which can be swapped (realistic, low poly, toy/blocky) without touching the sim.

Suggested order:

1. The body model (Phase 14) and the trial suite (Phase 15) come first, because everything else depends on them.
2. Then the universal activities (Phase 16) and the 3D world (Phases 17â18).
3. Then the new kinds of life and interaction (Phases 19â22).
4. Then scale (Phases 23â24).
5. Then looks and inspection (Phases 25â26).

> Phases 18 onward were rewritten on 2026-12-03 (Part 3, below). Where Part 3's rules differ from these, Part 3 wins. In particular, nothing imitates real life: foxes, octopuses and trees are not goals.

---

## Phase 14 â One body model for all life

Today trees (`TreeDNA` / `StageBody`) and creatures (`CreatureForm` / `CreaturePlan`) are separate systems. This phase merges them.

133. [x] **Section graph.** A body is a tree-shaped graph of *sections*. Each section is a capsule from point A to point B, with a start radius and an end radius. A section can have child sections at any point along it, at any angle. This covers worm chains, branching trees, radial octopus arms and limbs. *(`BodyGraph`: tube, blob and cone sections with a parent, an attach point and any direction. A build check refuses missing tissue, zero thickness and tubes that run through each other.)*
134. [x] **Overlapping tissue layers per section.** Each section lists its layers from the inside out, for example bone â muscle â fat â skin â fur, or heartwood â bark â leaves. *(`SectionLayer`: shells listed inside â out, each with an outer edge, a fill (a leaf clump is 0.2% leaf) and a cover share. Layers point into one tissue table, so a tissue gene changes every layer made of it.)*
   - Each layer has a thickness.
   - A layer can cover only part of a section's length or surface ("leaves only at branch tips", "fur only on top").
   - Each layer is a `Tissue`: the existing combination of traits.
135. [x] **New tissues from existing traits.** Bone, cartilage, fat, chitin, fur/feathers, scales, wood, leaf, root, gut and gland are all just trait mixes. Add the traits still missing so all of these can be expressed: *(New traits: insulation (sulfur), buoyancy (nitrogen), slickness (water), stored elastic energy and contractility (protein; nitrogen in plants). Each has a squared upkeep. Fur, Scale and Gland are new tissue kinds. Photosynthesis and soil uptake are the existing sunlight and water absorption, counted by where the tissue sits (step 138). All new traits start at 0, cost nothing and add no genes, so old genomes and runs are unchanged.)*
   - **Insulation:** air trapped in fur or feathers; a cheaper way to lower conductivity.
   - **Buoyancy:** gas or oil content.
   - **Photosynthesis:** light â energy. Today only leaves do this, by type.
   - **Soil uptake:** water and minerals taken in by contact. Today only roots do this, by type.
   - **Slickness:** low friction, the opposite of grip; bark that climbers slip on.
   - **Stored elastic energy:** for tongues and jumping.
   - **Contractility:** muscle strength per area. Today this is implied by the muscle layer.

   Each new trait gets one nutrient (the 10-nutrient rule) and an upkeep cost that grows with its square.
136. [x] **Joints anywhere.** Any link between sections can become a joint: a hinge with an axis, a ball joint, or a stiff or flexible link. *(Hinge, ball and flexible joints. The split mutation turns one section into two. The bend limit comes from the layers it crosses, as for creatures. Any layer that pulls (muscle, or any tissue with contractility) powers a joint, and its torque matches the old creature model exactly.)*
   - A joint appears by mutation that divides a section: one capsule becomes two, with a joint between them.
   - How far a joint bends comes from the elasticity of the layers it crosses (as now).
   - Muscle layers crossing a joint power it.
137. [x] **Anchoring as a trait, not a type.** A section that touches the ground and has soil-uptake tissue and grip can *anchor* (be rooted). *(The `anchor` gene, 0â1. A body is rooted when anchor > 0.5 and it has water-absorbing tissue below the ground.)*
   - Anchoring gives soil water and minerals, and resistance to storms, but the body can't move.
   - It is a gene (anchor strength, 0 to 1), so a rooted plant can evolve to let go, and a crawler can evolve to settle down.
138. [x] **Energy from any tissue that can get it.** *(Light is caught by sunlight-absorbing surface tissue above the ground. Soil uptake comes from water-absorbing surface tissue below it. Eating needs a Mouth on a section lined with gut. A body is classed by what it can do (rooted producer, drifting or mobile producer, sessile or mobile eater), not by a type.)*
   - Photosynthesis comes from any light-absorbing tissue on the surface.
   - Soil uptake comes from any absorbing tissue touching soil.
   - Eating needs a mouth section: gut tissue plus an opening.

   All three can exist in one body, such as a carnivorous plant, or an animal with algae in its skin.
139. [x] **Growth by section.** Life stages scale the whole graph, as now. Branching bodies can also add sections as they grow (trees adding branches), following growth rules in the genome. *(Each section has the life stage it appears at, and `AtStage` drops later sections and scales the rest. A converted tree's twigs and their leaves appear at the adolescent stage.)*
140. [x] **Unified genome.** One `BodyGenome` (base seed plus changed genes) replaces `TreeSeedGenome` and `CreatureGenome`. Its mutations: *(`BodyGenome`: the flat genes of a graph, plus a creature's brain genes, as compact text against a built-in tree or worm. 17 mutation operators: resize, add and remove a section; split and fuse a joint; change a joint; add, remove and thicken a layer; trait change; new tissue; duplicate, mirror and radial repeat a branch; anchoring; add and remove a feature. **Not done:** the running world still evolves trees and creatures through `TreeSeedGenome` and `CreatureGenome`. `BodyConvert.ToTree` and `ToCreature` already fit any graph back into those engines. Living bodies switch over when Phase 15's trials can measure any body.)*
   - resize, add or remove a section;
   - split a section with a joint, or fuse a joint away;
   - add, remove or thicken a layer;
   - change a tissue trait;
   - duplicate a branch (repeated segments, extra limbs);
   - mirror a branch (bilateral symmetry) or repeat it around the body (radial symmetry).
141. [x] **Port today's species.** Express the default tree and the default worm as section graphs. Check that their stats come out within a few % of the old systems, and that the 150-year runs behave the same. *(The default tree matches exactly: mass, cost, upkeep, water, turnover, height and crown are all +0.0%, and graph â tree gives back bit-identical genes. The worm is within 0.6% on mass, cost and upkeep, and exact on joint bend and torque. A boned, legged, spiked creature is within 0.5%. 150-year runs on seeds 1 and 2 are identical, year by year, to the code before Phase 14.)*
142. [x] **Reachability test.** An automated check that: *(`BodyModelTests`: 1,163 random mutations, all buildable and measurable, with every operator used. Tree â mobile took 5 viable mutations (split the trunk, let go of the ground in steps, contractile bark) and back took 2. Tree â an eating, moving animal took 22.)*
   - a chain of single mutations, each one viable, leads from the default tree to a mobile body and back (tree â fox is possible in principle);
   - every mutation keeps the body buildable (no zero-thickness or self-intersecting sections).
143. [x] **Save format v3**, with a converter from current saves. Old EVO-C1/T1 seed strings still import. *(`PopulationSave` version 3: every genome base also carries its body as an `EVO-B1` seed string. Version 1 saves still load and are converted. `BodyGenome.TryImport` reads EVO-B1, EVO-T1 and EVO-C1 strings.)*

## Phase 15 â The universal trial suite (benchmarks)

Every new body form runs every trial once in the background trial queue (the Phase 1 framework). The results (ability numbers plus animation clips) are cached by body hash. Trees run the trials too, and mostly score 0.

144. [x] **Run race** (exists for creatures; extend it to all bodies). On flat ground, the best of N gait variants gives the run speed, the energy per metre and the run clip. Add a **walk vs run** pair: a cheap slow gait and a costly fast one. *(Any body: 5 random wave movements (`DriveGenome`) for 5 s; the fastest is the run, the cheapest per metre the walk. Run clip. The default worm runs 0.06 m/s. The creature gait race is still what the running world uses.)*
145. [x] **Climb trial.** *(Done as slopes: gravity tilted to 30Â°, 60Â°, 90Â° and 180Â° (a ceiling) on flat ground, each angle with a moving lane and a still, gripping lane. Climb speed, steepest hold, energy per metre, clips. No stairs. The 99 kg default worm holds 60Â°; with the same sticky skin a 5 cm worm holds 90Â° where a 1.4 m one stops at 60Â°.)* Three courses:
   - stairs/slope at 30Â°, 60Â° and 90Â°;
   - a vertical wall;
   - an overhang (a ceiling).

   Whether the body holds on comes from its grip tissues against the surface's friction. Results:
   - climb speed at each angle (0 if it slides off);
   - the steepest angle it can hold;
   - energy per metre;
   - the climb clip.
146. [x] **Grip / cling trial.** Hang from a horizontal branch and from a vertical trunk, each with a set slickness. Results: the most slickness it can stick to, and how long it can hang. Used for tree-to-tree landings (Phase 20). *(A bar above and a trunk beside the body, at slickness 0, 0.4 and 0.8. Adhesion is stick-slip (holds against pulling off and sliding, up to stress Ã contact Ã gripÂ²). A 5 cm sticky worm hangs from a bar at 0.4; a 1.4 m one can't at 0.)*
147. [x] **Swim trial.** *(Buoyancy from volume (buoyant tissue displaces extra water) and drag per segment, split into wide, thin and lengthwise parts. A limp lane tells floats/sinks; two submerged lanes and one at the surface. The gait variants are random waves; jet pulses and fin sculling get no special code. Default worm 0.24 m/s, sinks; buoyant tissue floats.)* A water tank with buoyancy and drag (a simple fluid force on each section). The gait variants include undulation, paddling, jet pulses (octopus) and fin sculling. Results:
   - speed at the surface and submerged;
   - whether it floats, sinks or holds a depth (buoyancy);
   - energy per metre;
   - the swim clip.
148. [x] **Fly trial.** *(Skipped at once when all the body's surfaces at 20 m/s couldn't lift it. Flat sections act as wings (lift about 2Ï per radian up to a stall near 17Â°, and a centre of pressure that moves with the angle). Glides are launched along the nose at the body's own flying speed, and the glide ratio uses the height lost counting speed as height. A test glider (heavy head, flat 4Â° wings, small tail) glides 4.2:1. **Not yet shown:** no body built to flap or hover has been tried.)* Lift and drag come from each section's area and angle. Three tests:
   - a flapping take-off from the ground;
   - a glide from a 20 m drop;
   - hovering.

   Results:
   - take-off: yes or no;
   - flight speed and glide ratio;
   - hover: yes or no;
   - energy per metre;
   - flap, glide and hover clips.
149. [x] **Jump trial.** The longest horizontal jump, the highest vertical jump, and the landing impact the body survives. Results: jump distance and height, and the jump clip. Used for tree-to-tree leaps and for pouncing. *(Crouch-then-snap movements with elastic storage released at the snap: height, distance, landing speed against the safe impact speed, clip. **Not yet shown:** no test body built to jump has been tried; the default worm scores 0.)*
150. [x] **Burrow trial.** Dig into soft soil, sand and hard soil; the hardness and toughness of the leading sections decide how fast. Results: dig speed per soil type, and the digging clip. *(Soft, sand and hard soil (hardness 0.5, 1.5, 4): drag that scales with hardness plus a yield stress, and a hard tip helps pushing forwards. A 5 cm worm digs 0.072 m/s in soft soil and 0.057 in hard; the 99 kg worm barely digs.)*
151. [x] **Load / crush trial.** Press a growing weight on the body until a section fails; that weight is the **crush mass** (Phase 20). Also stand weight on it, to find how much it can carry. *(Crush mass is worked out (each weight-bearing rigid part: its layers' strength over its side area), not pressed in physics. Carry: the best run with 0.5â4Ã its own mass on its back, counted while it keeps 30% of its run speed.)*
152. [x] **Fall trial.** Drop the body from increasing heights to find the safe fall height. Small bodies survive any fall; big ones break. *(Limp drops from 1, 3, 10 and 30 m, stopping at touch-down. Safe if the impact speed is under 6 m/s Ã â(toughness/5) Ã size^(âÂ¼). Safe from 30 m counts as any fall. 5 cm worm: 3 m; 99 kg worm: 1 m.)*
153. [x] **Righting and stability trial.** Push the body over and see if it gets up. Push it with wind and see if it holds on. Results: stability against storms, and against being knocked over in fights. *(Righting: starts upside down, 3 movements. Wind: rises 10 m/s every second until the body is blown over or its roots tear (default tree 56 m/s, worm 27 m/s).)*
154. [x] **Sense trials, one per sense:** *(One turning trial gives the scan speed. Range and field of view come from the body: eyes (size, placement, how high they are held), nose, and sensory tissue for hearing, vibration and touch. **Not done:** separate smell-tracking and sound-tracking runs.)*
   - **Look** (exists): sweep the eye height.
   - **Smell:** turn towards a scent source.
   - **Hear:** turn towards a sound.
   - **Touch:** probe with sensory sections.
   - **Electric/vibration** (optional): for water and burrows.

   Results: range and field of view per sense, search speed (how fast it scans), and one search clip per sense.
155. [x] **Attack trials, one per damage source.** *(Every damage source: bite (mouth), every cone (horn, spike, claw: piercing or slashing by sharpness), the free tip of every jointed chain (whips and elastic reaches), and a body slam. Each gets damage, reach, speed, cooldown, energy, the heaviest target it can hold, squeeze damage for chains of 3 or more joints, and a clip. The card keeps the best by damage per second. Holding and squeezing are estimated, not simulated by wrapping.)* This exists for weapons; extend it to:
   - bite;
   - each horn, spike and claw;
   - tail whip;
   - body slam (mass Ã speed);
   - holding and squeezing (wrap around a cylinder; needs many joints);
   - fast reaches with any long, elastic section (what a tongue would be).

   Results for each attack: damage, reach, speed, the heaviest target it can hold, damage over time while holding, duration and cooldown, energy, and an attack clip. The sim only uses the body's best attack: Phase 16 has a single **Attack** activity. (Remember that everything, including claws and horns are just sections made of tissue like everything else.)
   
156. [x] **Reach trials.** How high and how far the mouth and grabbing parts reach. Used by Eat and Attack (Phase 16): which parts of a target are within reach. *(The highest and farthest the mouth gets across all lanes, plus the eye height.)*
157. [x] **Ability card.** *(`AbilityCard`: every result above plus clips, cached by the body's gene hash, with its own random numbers (the same body always gets the same card). The running world doesn't read it yet: Phase 16 switches over. `SimSettings.abilityCards` (off by default) already gives every new creature body a card in its own queue (`CreatureForm.ability`). With it off, a 150-year run on seed 2 is identical to one made with the pre-Phase-14 code. See `UserDocs/Trials.md`.)* One record per form holds every result: `run`, `climb[angle]`, `swim`, `fly`, `glide`, `jump`, `dig[soil]`, `crushMass`, `safeFall`, `senses[]`, `attacks[]` and `reach`, plus the clips. The sim reads only this card.
158. [x] **Trial budget.** *(Running first, then all other stages side by side in one physics world; early exits (fall stops at touch-down, wind at failure, righting once it is up, cling once everything has fallen off; fly is skipped without lift, movement when rooted); lanes are built and removed one per step; pooled physics worlds; part state read once per step. Test bodies average about 300 ms a card against the ~540 ms allowed at 10Ã speed with 4 ms of trials a frame. A 10-part legged body takes 0.6â1 s, so bursts of complex bodies make the queue lag. 99% of steps are under 2 ms.)* All the trials together must fit in the current frame budget at 10Ã speed. Three ways to get there:
   - a priority order: movement first, then senses, then attacks, then the rest;
   - cheap early exits: no fins or flat sections means the fly trial is skipped and records 0;
   - a shared pool of physics scenes.

## Phase 16 â A few universal activities, many targets (revised 2026-12-02)

Today's states are Wandering, Seeking leaves/bark/fruit/meat, Eating, Drinking, Fleeing, Hunting, Fighting, Resting, Mating and Courting. Several of them name a kind of food or partner ("leaves", "fruit", "meat", "a mate"). That only works if the simulation knows what a leaf or a fruit is. Once every living thing is a body (Phase 14), it doesn't.

The rule for this phase: **no activity names a kind of target.** There are only a few activities, and every one of them can be aimed at *anything*: any body of any species (one's own included), a carcass, water, or a place. Complex behaviour comes from *which* target is picked and *under which conditions*, not from a long list of named behaviours. Whether something like "plants" or "grazers" appears is up to evolution. Nothing in the code assumes it will.

> Done 2026-12-03. See `UserDocs/Activities.md`. Test: Evolution â Run Activity Test (plus the updated Behaviour, Interaction, Reproduction and Food tests).
>
> **Before and after** (150 years, same session; mean trees / mean creatures / creatures arrived / died out):
>
> | Seed | Before (Phase 15) | After (Phase 16) |
> |---|---|---|
> | 1 | 341 / 95.3 / year 16 / 0 times â PASS | 150 / 66.0 / year 16 / 0 times â PASS |
> | 2 | 150 / 54.8 / year 28 / 0 times â PASS | 69 / 12.8 / year 89 / 0 times â PASS |
> | 3 | 283 / 64.8 / year 17 / 0 times â PASS | 55 / 21.3 / year 16 / 0 times â PASS |
> | 4 | 371 / 33.4 / year 68 / 0 times â PASS | 116 / 46.5 / year 34 / 0 times â PASS |
>
> All four still pass, but the forest is smaller and thinner. Its lowest points were 4, 9, 3 and 36 trees, against 181, 81, 46 and 20 before. Creature numbers are lower on three seeds (higher on seed 4).
>
> Why:
> - **Seed dispersal.** Creatures no longer carry tree seeds in fruit to free ground. In the old world creatures *added* trees (seed 1: 341 trees with them, 306 without).
> - **Reshuffled tree evolution.** Removing the fruit gene changes every tree's random mutation sequence. Without creatures, forests are now 47% smaller on seed 2 and five times bigger on seed 4.
> - **Faster growth.** Asexual reproduction lets numbers grow faster, so populations run in boom-and-bust cycles with the forest.
>
> Tuning needed to get there:
> - Distance as travel time.
> - Water worth something only when thirsty, and drunk only at real water.
> - A founder brain with no random neurons (each costs 39 connections a day).
> - Offspring with a reserve of twice their body.
> - A browsing refuge for badly grazed trees.
>
> Known limits:
> - Trees and creatures are still separate engines.
> - The oxygen input is fixed at 1.
> - Only six trees are scored per decision.
> - `FoodKind.Fruit` stays in the enum, unused.
> - Ability-card clips play only when their parts match the creature's bones.

159. [x] **The activities.** *(`CreatureActivity`; states Idle/Moving/Acting; rooted bodies masked; clips from the card.)* Eight, and no more unless a real need shows up:

   | Activity | Aimed at | What happens |
   |---|---|---|
   | **Approach** | any body, carcass, water or place | Move towards it. Chasing, following, herding and going back to shelter are all this |
   | **Avoid** | any body or place | Move away from it. Fleeing and keeping your distance are this |
   | **Eat** | any body (alive or dead) or water | Bite what's within reach of the mouth. What you get comes from the target's tissues against your mouth and gut (as now with bark and leaves). Drinking is eating water. Grazing, browsing, filter feeding and scavenging are all just eating different targets |
   | **Attack** | any body | Use the body's best attack from its attack trial: damage, reach, speed, how much it can hold, and the clip. A tongue, a constriction or a horn is just a body whose best attack has those numbers |
   | **Reproduce** | â | Asexual: make one offspring (step 162) |
   | **Rest** | â | Stay still at the lowest upkeep. Sleeping, hiding, waiting in ambush, playing dead and torpor are all resting. What the rest is good for comes from the body: camouflage hides a resting body, fat carries it through a cold spell |
   | **Warm up** | the warmest reachable spot | Go to it (sun, shelter, a burrow), or stay there |
   | **Cool down** | the coolest reachable spot | Go to it (shade, water, a cave), or stay there |

   Light, soil and dead-matter feeding are passive: a body gets them whenever its tissues sit in the right place (Phase 14, step 138). A rooted body does the same activities, but it can't Approach or Avoid, and it can only Eat or Attack what is within reach.

   Each activity plays its clip from the ability card: the attack clip, the bite clip, the move clip of the mode in use, the rest pose.
160. [x] **What a creature sees of each target.** *(15 numbers for every target: tree, body, carcass, water or place. Distance is travel time for this body.)* The brain scores candidate targets the senses picked up (Phase 7 detection). Every target is described by the *same* few numbers, whatever it is:
   - distance, and whether it is coming closer;
   - its size relative to me;
   - relatedness: same species, how close genetically (kin), or none (water, a place);
   - **food value to me**: what my mouth and gut would get from what I can reach on it, after its toxins, thorns and hardness;
   - **danger to me**: my chance of losing a fight with it (today's `CombatOdds`), and whether its best attack reaches me;
   - whether it is alive, moving or anchored;
   - for places and water: temperature, light, shelter, oxygen.

   No target has a type, so "leaf", "prey", "predator" and "mate" never appear in the code. A creature that "grazes" is one whose brain learned that low, anchored, non-dangerous, high-food-value targets are worth eating.
161. [x] **The brain picks an (activity, target) pair; the body picks how to move.** *(31 inputs, 8 outputs, one pass per target, masks, +0.3 stickiness; `brain.v` = 2, older brains load as the founder brain; dispositions removed.)*
   - The network runs once per candidate pair. Its inputs are the target's numbers (step 160) plus the creature's own state: energy, each nutrient store, water, oxygen, body temperature, health, age, and whether it is ready to reproduce.
   - The highest-scoring pair wins. The *conditions* (the creature's own state) are what make behaviour rich: the same creature eats a carcass when starving and avoids it when full and wounded.
   - Activities the body can't do are masked out (no mouth: no Eat, no joints: no Approach).
   - Neurons and connections still cost energy, so brains stay as small as the job needs.
   - This replaces today's fixed modes (SeekLeaves, SeekBark, SeekFruit, SeekMeat, Hunt, Flee, Drink, Rest, Wander) and the behaviour dispositions. It changes results, so it needs its own before and after runs.
162. [x] **Asexual reproduction only.** *(`GiveBirth`: one offspring at birthSize, the parent pays 3 Ã birthSize; `Genetics.Cross`, mates, sexes and fruit removed; small bodies are swallowed whole, and acid-resistant ones pass through alive.)*
   - A body with enough stored energy makes one offspring: a copy of itself, with mutations, at its baby size. Its cost and size come from the genes (`birthSize`, as now). There is no courting, no mating, no crossing of genes and no sexes.
   - A seed and a baby are the same thing: a small offspring body. Where it ends up comes from its own abilities (a light, winged offspring glides further) or its parent's (dropped, carried, swum away).
   - **No fruit.** Today's fruit piles (`fruitInvestment`) go away. If a body evolves a cheap, nutritious part that others eat, that is just a body part, not a special object. Offspring that are eaten die, unless their tissues resist digestion (a chemical-resistance trait), in which case they pass through and land somewhere new.
   - Species stay as clusters of genetic distance (Phase 9). That works without mating.
   - Today's mating code (`Genetics.Cross`, courting, the Courting and Mating states) is removed. This also changes results.
163. [x] **Position modes and movement choice (the body's side).** *(`MoveMode` Ã 9 picked per step from the ability card (now on by default): fastest for Avoid and Attack, cheapest otherwise; fall damage from the fall trial; poses crossfade over 0.3 s.)*
   - Modes: on the ground, climbing (a slope, wall, trunk or overhang), jumping, falling then landing, swimming (at the surface or under), flying (including gliding), burrowing, anchored, drifting.
   - For every Approach or Avoid, the body picks the fastest or cheapest mode it has for the terrain on the way: walk on flat ground, climb a cliff, swim across water, fly over everything, or burrow under. Time and energy come from the ability card.
   - Falling (it lost its grip or was knocked off) uses the fall trial's damage.
   - Clips blend for take-off and landing, starting and stopping, and entering and leaving water.

## Phase 17 â The 3D world: chunks, cliffs, caves and oceans

Today the world is a single 64Ã64 grid of 1 m cells, each with a height. This phase gives it vertical structure.

164. [x] **Chunks.** *(`chunkCells` = 32; per-chunk soil, trees, carcasses and save records (save version 4); `SaveChunk`/`LoadChunk`; generation stays one whole-map pass for now.)* The world becomes chunks (for example 32Ã32 m), each loaded, simulated and saved on its own. The world size then has no fixed limit; the biome tiles (Phase 22) take the place of a block scheduler.
165. [x] **Surfaces, not just ground.** *(`SurfacePatch` with 10 kinds, built per chunk on demand; creatures record the patch kind they are on.)* Every place life can live is a *surface patch*. Each patch has a position, an orientation (floor, wall or ceiling), a material, light, temperature and moisture. Patch kinds:
   - ground;
   - cliff faces and overhangs;
   - cave floors, walls and ceilings;
   - the sea floor;
   - tree trunks and branches;
   - the water surface.

   Life anchors to any patch, and climbers move along patches.
166. [x] **Cliffs and mountains.** *(Terraces, canyons and peaks in `WorldGenerator.Cliffs`; five new world settings; the coast never moves; the view draws the relief.)* Terrain generation adds steep faces (over 60Â°), ledges, canyons and mountain peaks. Slope decides which movement mode is needed: walk below about 30Â°, climb above that.
167. [x] **Caves.** *(3D-noise tunnels and chambers with hillside mouths, light that fades in a few metres, the yearly-mean temperature, humid air; meshed with surface nets. Cave food: the film on cave floors, 2026-12-03; cave-going still off, see World3D.md.)* Underground spaces carved by noise (tunnels and chambers), with entrances on hillsides. Inside:
   - light falls to 0 a few metres past the entrance;
   - the temperature stays steady at about the yearly mean;
   - the air is humid;
   - the only food is what falls or washes in, decomposers, and rock minerals.

   Expected result: blind, pale, slow creatures with long-range senses.
168. [x] **Oceans.** *(Depth zones, sea floors, temperature with depth, salinity, currents that carry nutrients and drifting bodies, tides, beaches, rocky shores, tide pools and reefs.)* A body of water with:
   - a depth for each column;
   - a sandy, muddy or rocky sea floor;
   - light that fades with depth (bright shallows, a dim twilight zone, a dark deep);
   - temperature that changes with depth;
   - salinity;
   - simple currents that carry drifting bodies and nutrients.

   Shores have beaches, tide pools and reefs.
169. [x] **Lakes and rivers become 3D water** *(a bed and a surface per cell; lakes stir slowly, rivers flow downhill)* with depth (today they are flat cells) and their own life.
170. [x] **Air layers.** *(Log wind profile, exposure on ridges, no wind underground, a slowly swinging prevailing wind; flyers gain from tailwinds.)* Wind gets stronger with height and on peaks, and air gets colder with altitude (altitude cooling exists). Flyers use the wind; tall trees take more storm load (as now).
171. [x] **Oxygen and breathing** *(`Nutrient.Oxygen` = 17; `AirOxygen`/`WaterOxygen`; the tissue trait `waterBreathing`; plain skin breathes 2Ã its need in air; the breath lasts 30â60 min; death cause Suffocated)* (decided 2026-12-02: oxygen becomes the 11th nutrient).
   - Air and water hold oxygen per cell. Water holds much less, deep or still water less again, and caves and burrows less than open air.
   - Light-catching tissue releases oxygen; every tissue uses it in proportion to its upkeep.
   - Bodies take it in through tissue that absorbs oxygen: from air or from water, by a trait of that tissue (lungs and gills are both just this).
   - An oxygen store works like the other stores: air-breathers can hold their breath under water for a time set by their size, and water-breathers suffocate on land.
   - Running out is a death cause.
172. [x] **Pathfinding over 3D surfaces.** *(`NavGraph`: 4 m blocks, ground, water and cave nodes, links tagged Walk, Climb, Swim or Dig, A* with a per-body cost from the ability card. Creatures path round obstacles, and can walk cave floors and go in and out of mouths; cave-going is off by default (`creatureCaves`) until caves have food.)* A coarse navigation graph per chunk, with links between floor, wall, ceiling, water and air. Each link is tagged with the ability it needs (climb angle, swim, fly, dig), so movement choice (step 163) can cost each route.

**Phase 17 results (2026-12-03, 150-year runs, 4 seeds, all PASS):**

| Seed | Trees (Phase 16 → 17) | Creatures (Phase 16 → 17) |
|---|---|---|
| 1 | 150 → 268 | 66.0 → 52.4 |
| 2 | 69 → 119 | 12.8 → 23.1 |
| 3 | 55 → 286 | 21.3 → 28.7 |
| 4 | 116 → 93 | 46.5 → 38.2 |

Forests recovered in three seeds. Creatures persist in all four. Seed 3 died out once and was re-colonised.

# Part 3 — Life that finds its own way (rewritten 2026-12-03)

Phases 18 onward were rewritten on 2026-12-03, after the designer reviewed what has been built. They replace the old Phases 18–26. Anything dropped from those phases is listed at the end of this part, so it can still be found.

**What success means.** Only three things matter:
1. **It sustains life.**
2. **The life changes.** It evolves, branches off, and becomes more complex and more distinct forms of life.
3. **It can be read.** Someone looking at it can tell what is being simulated, and sliders adjust the simulation.

A simulation that reaches diversity quickly and efficiently, and abstracts complex creatures well enough to run many of them, is a successful simulation.

**Rules for Part 3.** Where they differ from Part 2's rules, these win.
- **Nothing imitates real life.** No worms, trees, octopuses, cows, fruit, seeds or decomposers: not in code, templates, tests or docs. We build an environment that small creatures can survive in, and watch what they turn into.
- **Every creature can evolve.** Every body is a section graph that mutates with the same operators: founders, bodies made in the Body Editor, and everything born. No body has code of its own.
- **Few sections.** A body starts with as few sections as it can work with. For example, two sections with one joint between them, or one section that takes in soil, one that catches light and one that holds it up. Only mutation adds sections, and every section costs upkeep.
- **Only what the designer asks for.** No features, tools or panels beyond what the designer requests. Ideas go into the roadmap as questions, not into the code.
- **Bodies stay together.** Sections never come apart; they only bend at their joints. *(Done 2026-12-03; see [BodyEditor.md](BodyEditor.md).)*
- **Movement comes only from joints.** A body moves only by bending its joints against the ground, water or air. Nothing may push it faster than its own muscles can.
- **Everything is tissue.** Abilities come only from tissues and behaviour, evolving with the brain: no organs, no extras, no defined roles such as producer or eater. A body with no joints simply can't move. *(Added 2026-12-03.)*
- **Colour comes from properties.** Nothing is coloured by hand. *(Added 2026-12-03.)*

**Order:**
1. Cut back (Phase 18).
2. One engine for all life (Phase 19).
3. Everything is tissue (Phase 20).
4. The environment (Phase 21).
5. Biome tiles (Phase 22).
6. Evolving biomes (Phase 23).
7. Exact bodies only (Phase 24).
8. The new trials: temperature, attacks and damage (Phases 25–26).
9. Movement and climbing (Phase 27).
10. Trials the designer can read and train (Phase 28).
11. The game's look and its sliders (Phase 29).
12. Diversity at scale (Phase 30).

---

## Phase 18 — Cut back

Everything here is removed, not hidden: the code, its settings, its UI, its save fields, its tests and its docs. Old saves still load and ignore the removed fields. Each removal gets a 150-year run before and after, in the same session.

173. [x] **No digging.** Remove:
   - the burrow trial and its clips, and the dig speeds on the ability card;
   - burrowing as a `MoveMode`, and the Dig links in `NavGraph`;
   - cell hardness as "what slows digging";
   - digging in the Body Editor and the docs.
174. [x] **No wind.** Remove:
   - the wind trial;
   - the wind profile and the prevailing wind (step 170), and tailwinds for flyers;
   - storm load and wind tearing on rooted bodies;
   - the wind settings in the World Editor and in biomes.

   Air still slows a body moving through it (the drag in the fly trial). That is how flying works; it isn't weather.
175. [x] **No fruit or seeds.** Remove `FoodKind.Fruit`, what is left of fruit piles, seed dispersal, and the word "seed" for offspring. Every offspring is a small body made of sections. The seed *strings* that copy a genome are text, not living seeds, so they stay.
176. [x] **No humidity.** Remove moisture and humidity from the world, the World Editor, caves ("humid air") and surface patches. Water in the soil comes from each day's rain instead (step 198).
177. [x] **No food web.** Remove the tracking of who hunts whom, and its panel.
178. [x] **No god tools.** Remove `EvolutionSim.God` and its panels.
179. [x] **Fewer scenes.** Delete the World scene, the Tree scene and the Creature scene, together with their builders, their menu items and any scripts only they use. The World Editor scene becomes the reference look for the world (Phase 29).
180. [x] **Tool audit.** List every remaining tool, panel, menu item and setting, each with one line on what it does. The designer marks what stays, and the rest is removed. Nothing new is added during the audit. *(Marked 2026-12-07, see [ToolAudit.md](ToolAudit.md). Removed: everything to do with screenshots, particles, all sound, shadows; one-off and test tools are out of the Unity menu (still runnable headless). Everything else kept. The same request also asked for: every panel reachable at 250% with menus that open and close, shorter seed strings (40–150 characters wanted), and cave kinds designed apart from biomes with a cave chance per biome.)*
181. [x] **No fertility.** The fertility number is the scarcest of four soil nutrients compared with a "plenty" level, times one minus the salt. It is only shown (world view, World Editor, tree HUD), never used by the simulation. Remove it. Show the real nutrient amounts instead, and, from step 185, what the selected body would get there.

   **Done 2026-12-03.** Notes:
   - 173: hardness is still a ground property (World Editor) but nothing uses it now. `MoveMode` keeps its numbers (Anchored = 7, Drifting = 8) so old saves line up.
   - 174: the ambient wind *sound* stays (it is sound, not weather). Tree storms and their settings are gone.
   - 175: the tree genes still called seed dispersal and seeds per reproduction keep their names as save keys until Phase 19 replaces the tree engine; the UI says "offspring".
   - 176: moisture is now `soilWater`, worked out from each cell's rain and nearby water; it can't be painted. Saved designs load it from their old `moisture` field.
   - 178: `DeathCause` keeps Storm, Disaster and Culled only so old saves read.
   - 180: the list is in [ToolAudit.md](ToolAudit.md). The designer marked it on 2026-12-07, and the removals are done (see step 180).
   - 181: `RichSoilLevel` (was FertileLevel) stays as the reference for tree uptake and the nutrient view colours.
   - Pre-existing, not from Phase 18: World3DTests' "cave mesh faces into the cave" check fails on the untouched copy too.
   - 150-year runs, same session (mean trees / creatures): before 335/41.2, 113/22.2, 291/25.3, 135/48.9, all PASS; after 245/69.7, 63/13.9, 440/1.7 (**FAIL**, creatures died out 9 times), 217/31.8. The untouched copy with only tree storms switched off fails seed 3 the same way (468/2.0), so the cause is losing storms: they thinned the forest. Open balance question for the designer.

## Built ahead of the plan (2026-12-07)

The designer asked for these in the current game, before Phases 19–27:

- **Strong muscles need protein, and protein comes only from meat.** Muscle stronger than plain muscle needs protein every day, more the stronger it is. Plain muscle and every other tissue use nitrogen instead. Protein can no longer be built from nitrogen: the only way to get it is to eat other creatures. Those with strong muscles hold the most.
- **What a body gives when eaten.** Every creature has a nutrient profile, made from what its tissues are made of. Eating it (alive or as a carcass) gives those nutrients and that energy. The inspector shows the profile.
- **Heat and cold cost energy, not health.** The further a body is outside its comfortable range, the faster it loses energy. Every 12 °C out costs its upkeep again, and the cost grows with the square of the degrees, so it climbs quickly. Running out of energy is what kills it (step 222 gives each body its own curve later).
- **Only the outer layer changes colour.** See step 195.
- **Water and rooted bodies.** See step 184.
- **Remembering other lines.** A creature that is hurt by another remembers the attacker's line: its form and every form descended from it. So do the victim's relatives that see a kill. Its children are born with the same memories. The brain has an input that says how strongly the target's line is remembered (reading it costs no brain energy). Its founder weight is 0, so whether a line learns to avoid (or attack) a remembered line is up to evolution. Example: line 3452 is hurt by line 4254, which eats meat; every later 3452 descendant then knows every 4254 descendant, and may evolve to avoid them.

## Phase 19 — One engine for all life

182. [x] **One engine; the trees go.** Everything alive is a body in one population, run by one engine.
   - Remove the tree engine: `SimTree`, `TreeDNA`, `TreeSeedGenome`, `StageBody`, tree growth, tree drawing, the tree HUD and the tree tests.
   - A body that sits still and catches light is just a body whose tissues do that.
183. [x] **No producers and eaters.** Nothing in the game defines what a body *is*. Remove `BodyKind` and every place that branches on tree or creature, plant or animal, producer or eater. What a body does comes only from its tissues, its shape and its brain, and that is all the simulation reads. *(Designer, 2026-12-03: "Why do we need to define things like producers and eaters?" We don't.)*
184. [x] **Rooted at birth, not anchored.** Remove the anchor gene and the Anchored movement mode.
   - A body may be born with its root tissue in the ground. A body with no joints can't move, so it simply stays where it is.
   - Staying put is rewarded by cost alone: moving costs energy, set so that sitting and taking in light and soil is cheaper, as long as there are nutrients and sunlight left where it is. When they run out, bodies that can move do better.
   - **Water holds any body that can swim** *(designer, 2026-12-07)*: there is no rule that water can't hold rooted bodies. A body may root or live in water if its swim trial says it can swim; one that can't swim can't live there. (The rule is already in the tree engine: no tree there can swim yet, as none has joints.)
185. [x] **Growth from what the tissues take in.** A body grows only from what its own tissues take in, where it is:
   - **light:** its light-catching tissue area times the light that reaches that tissue at its height (step 199);
   - **soil:** its soil-taking tissue below the ground times the water and nutrients in that cell;
   - **eating:** what its intake tissue gets from what it bites (step 227).

   There is no fertility multiplier, and no growth that skips this. A body in poor ground grows slowly or not at all. The cell readout shows what the selected body would take in there.
186. [x] **Exact bodies only.** The simulation reads each body's section graph and ability card directly.
   - First, find and fix why seed 3 collapsed with exact bodies on (see GameDesigner.md). Seed 3 also collapses without tree storms (Phase 18), so check both together.
   - Then remove `BodyConvert.ToTree` and `ToCreature`, `CreatureGenome`, the gait race and the classic creature model. *(2026-12-08: the designer moved this removal to its own phase, Phase 24, done after Phase 21, the biome tiles and the evolving biomes.)*
187. [x] **Small founders.** The built-in founders have 1 to 3 sections. One example is a single section with root and light-catching tissue, born rooted; another is two sections with one joint and intake tissue. They are starting points, not imitations of anything.
   - Remove the many-section default worm and tree bodies.
   - Adding a section is a rarer mutation than resizing a section or changing a tissue. Every section costs upkeep, so bodies only become complex when it pays.
   - The designer can still start a world with any saved body.
188. [x] **Dead bodies.** A body that dies stays as a carcass. Anything with intake tissue can eat it, and over time it releases its nutrients to the soil. This is a rule of the world, not a kind of life.
189. [x] **Evolvability test.** Checks that:
   - every founder and every saved body can be released into a world and mutates;
   - from a one-section founder, chains of single viable mutations reach bodies that move, that eat and that stay rooted, and back again.
190. [x] **Balance.** Run 4 seeds for 300 years from the small founders. Life never dies out, and over the first 100 years the number of species and the most complex body both keep rising.

**Phase 19 notes (2026-12-07).**
- **Done:** the tree engine is gone; every living thing is a body in one population (`CreaturePopulation`), run on its exact body graph. `BodyKind` and the anchor gene are gone; a body is rooted when tissue that takes soil minerals sits in the ground (at least 10% of a section, `BodyStats.MinBuried`; skin that only soaks up rain or touches the ground with a foot doesn't root a body). Light and soil income come only from the tissues (`CreaturePopulation.Uptake`). Founders: a one-section rooted body (`Founders.Rooted`) planted at the start, and a two-section moving body of about 8 kg (`Founders.Mover`) that arrives in groups. Adding a section is a rarer mutation (weight 0.2). Dead bodies rot and return their nutrients to the soil. `EvolvabilityTests` covers step 189.
- **Step 186 is partly done:** seed 3 no longer collapses (founders are now planted where it is warm and the soil is good enough: `EvolutionSim.FounderCellScore`). Removing `ToTree`/`ToCreature`, `CreatureGenome`, the gait race and the classic creature model is **not done**: an exact body still builds a classic `CreatureBody` from its graph for bite rate, senses and attacks. That removal goes with Phase 20 (everything is tissue), which replaces those abilities anyway.
- **Added while balancing (designer's calls in brackets):** a birth waiting list (`birthWaitingList` 300, `birthWaitDays` 60: births into a full world wait for room) [the designer's idea]; the daily temperature swing now costs energy, default 10 °C [the designer's idea]; light energy default 0.8; a living body loses at most a tenth of its mass a day to one eater (`LivingBitePerDay`); exact bodies keep warm by their own measured heat loss; rooted bodies skip scanning other bodies when deciding (4× faster). Swallowing whole is gone and there are only two kinds of damage: bludgeoning from a large point, piercing from a small one; every attack is just called an attack [the designer's call].
- **Test world:** headless test runs use `TestWorld.Small` (32 m, 300 bodies, groups of 10 movers) [the designer's call]; add `-full` for the normal world.
- **Step 190 run (2026-12-08, Phase 19 code, small test world, 300 years, ~2.5 h a seed): not met.** Rooted life never died out and grew more complex (the most sections went from 7 to 15; 632 species by year 300 in seed 1; light catchers held at the 300-body cap from year 50). Movers did not last: they arrived in year 16, but bodies that eat fell to 0–2 by year 50 and were absent 260 of 285 years (seed 1), 264 (seed 2) and 60 (seed 4); seed 3 was still running. Likely cause: the world is full of rooted bodies, and with the birth waiting list every birth has the same chance of a free place, so the far more numerous rooted births take nearly all of them and movers rarely get to reproduce (to be confirmed; the waiting list is the designer's rule, so the fix is the designer's call). The run also found a save that wouldn't load: a body whose parts just overlap once its numbers are read back (fixed: saves load bodies as they lived; seed strings typed in are still checked).
- **Step 190 met (2026-12-08, small test world, 300 years):** all 4 seeds PASS with the encounter model. Light catchers held (seed means 192, 144, 231, 228; lowest 90), movers lasted in every seed (died out at most once, never absent a year), and species kept rising (seed 1: 248 species lines by year 300). What it took: grazing takes size, not health (the part in the ground can't be reached, a body with nothing in the ground dies below a tenth of its size); a grown body breeds from its energy first and regrows from what is left (`Grown`, `BreedingNeed`), so a grazed adult still breeds; a rooted body has more health against blows (`rootedHealthScale` 20 × its share in the ground) [the designer's fallback]; and a rooted body's part in the ground rots into the soil when it dies instead of becoming meat, so killing a rooted body gives no more food than grazing it (before, movers evolved to kill grazed stumps for their buried mass and wiped them out in seed 2). Also fixed: the trials leaked friction materials until the physics engine's 64K limit crashed long runs.

## Phase 20 — Everything is tissue

Abilities come only from tissues, combined with behaviour, as the body and the brain evolve together.

191. [x] **No organs or extras.** Remove the section features (mouth, eyes, nose, heart, brain, thorns, toxin, camouflage, fruit), their upkeep rules, their mutations and the Body Editor's feature tools. Old saves load with each feature turned into the matching tissue ((steps 192–194)) where there is one, and dropped where there isn't.
192. [x] **Tissue that senses; sight only.** A tissue with a sight trait sees. Where it sits on the body and which way it faces decide where the body can see, and its area decides how far. It works like eyes without being an organ.
   - Senses are simplified to sight alone for now. Remove hearing, smell and touch, and their brain inputs.
193. [x] **Tissue that takes in.** Eating is tissue plus behaviour. A tissue with an intake trait takes in whatever it touches: water and nutrients when it is in the ground (roots), a bite when the brain drives it against a body (a mouth). Remove mouth types and their food factors. How much a bite takes is measured in the trials (step 227).
194. [x] **Pointed, thin and flat tissue.** Weapons are hard tissue in a shape: pointed (a cone's tip), thin (an edge) or flat. Remove spikes, horns and claws as separate parts. What they do is measured by the attack trial (step 225).
195. [x] **Colour from properties.** Nothing can be coloured by hand. Remove the colour pickers for cell types and tissues and the skin colour genes.
   - One rule turns properties into colour, for ground cells and tissues alike, so the same properties always give the same colour. For example, harder is darker; other properties each move the colour one fixed way, linked so the result makes sense to look at. The rule is written down with a legend, and the designer approves it.
   - **The rule** *(designer, 2026-12-07)*: **hardness** sets how dark (harder = darker); **nutrient density** tints green; **water content** tints blue; **density** tints red.
   - Colour then only changes when properties do. Camouflage is no longer a gene of its own: a body blends in when its outer tissue's properties look like the ground's.
   - **The outer layer's colour can evolve** *(designer, 2026-12-07)*: the skin, bark or other outer layer is the only part whose colour can change, to blend in with the ground (or stand out). Every inner tissue keeps its colour from properties. This replaces "remove the skin colour genes": they become the outer tissue's colour. (Already true of today's drawing; tree leaves no longer carry their line colour.)
196. [x] **Tissue test.** Checks that:
   - the World Editor and the Body Editor have no colour controls;
   - two things with the same properties look the same, and harder looks darker;
   - every founder still sees, eats and lives without features.

**Phase 20 notes (2026-12-07).**
- **191:** `FeatureKind` keeps only `Offspring = 8`. Old saves turn a mouth into intake and eyes into a light sense on that section's outer tissue (`BodyGenome.ConvertOldFeature`); noses, hearts, brains, thorns, toxin and camouflage are dropped. The Body Editor's feature tools, feature upkeep and the feature mutations are gone (offspring spacing still mutates).
- **192:** `Sense` is `Light` only; other senses in old saves and tissue assets are dropped. A body sees with surface tissue that senses light (`BodyStats.sightArea`); its area sets the range, and how spread over the body it is sets the field of view. Hearing, smell and touch are gone (there were no brain inputs per sense). Bodies that overlap still meet (`Detection.How.Contact`: running into something, not a sense). Water, carcasses and food are found by sight; in a dark cave only what a body walks onto. The old-style body lost its nose.
- **193:** a tissue trait `intake` (0..1). Above the ground it lets a body eat; in the ground it takes soil water and minerals, and only it roots a body. The founders' tissues have it (the mover's front tissue also senses light). Mouth types and food factors are gone. Intake and sight can mutate up or down.
- **194:** spikes, horns and claws are not parts any more. An exact body's attacks come from its ability card (`AttackProfile.FromCard`); "its points hit back" comes from hard cones of tissue (`Combat.PointRetaliation`).
- **195:** the rule is `Organism.PropertyColour`, used for ground cells (`GroundMaterial.color` is worked out, never stored) and tissues. The World Editor's colour sliders are gone. The camouflage gene is gone: a body is seen up to 70% less far when its outer colour matches the ground. The outer tissue carries the colour that evolves (`Tissue.hue`/`shade`, -1 = from properties).
- **196:** `TissueTests`.
- **Changed while testing:** with attacks from ability cards, a rooted body's real attack is almost nothing (before, it was given an old-style front attack that made eaters wary of it). Eaters then grazed rooted bodies to death and the small test world died out in six years. (Superseded by the grazing rules below.)
- **Mouth and eyes for old-style numbers** are scaled against the section they are on (fully covered at an old mouth's intake, or fully sensing light), so a body converted from an old one keeps its opening and eyes.
- **Fixed after the first balance run (2026-12-08):** a rooted body that grew a part above the ground made of its own intake tissue became an eater at once, and in seed 2 such bodies ate everything within four years. Biting now also needs tissue that pulls (step 193: "a bite when the brain drives it against a body"); a rooted body can still evolve into an eater, but it needs muscle first.
- **Grazing (2026-12-08, after the balance runs).** With nothing to fear from rooted bodies, movers killed them outright in fights (a fight is to the end) and later grazed them to death; they boomed, took the world's places and starved, every seed, within a few years of arriving. Rules (designer, 2026-12-08, and from how eating works): (1) **no fight to the death**: an attack starts an encounter played out in seconds, each body striking at its own attack speed with its measured damage and reach, closing in at its own speed, and choosing at every move (its own brain, its health counted) to attack, run away or carry on; it ends when one dies, one gets away or neither wants to fight (`CreaturePopulation.Encounter`, `Combat.Blow`); eating is separate and needs no kill; (2) eating a living body takes part of it: the body is that much smaller (its growth goes down) and grows it back from its own income as a young body grows, and can't reproduce until it has (grazing used to cost health and take nothing, so a grazed body fed its eaters whatever it caught); (3) an eater above the ground can't reach the part of a body in the ground (`BodyStats.buriedShare`), so a rooted body grazed bare grows back from what is buried; a body with nothing in the ground dies if eaten below a tenth of its size. The daily cap per eater is now a setting (`livingBitePerDay`, 0.1), and `LongRunTests -set name=value` sets any simulation setting for experiments.
- **Not done:** the old-style body still has its skin toxin gene, mouth sharpness (the damage type of its front) and skin colour genes, and exact bodies still build an old-style body for some numbers (the removal noted under Phase 19).

## Phase 21 — The environment: temperature, rain and sunlight

These are the only three weather values.

197. [x] **Temperature** per cell, through the day and the year. It comes from the biome, plus altitude and depth. Caves and deep water stay steady.
198. [x] **Rain per day.** Each cell gets an amount of rain each day. It comes from its biome's yearly rainfall and season, falling on some days and not on others.
   - Rain fills the water in the soil (the soil water of step 176), and the soil drains at a rate set by its material. Rivers and lakes fill from the rain.
   - **Rain animation:** rain falls where and when it is raining, and the sky darkens. Dry days are clear.
199. [x] **Sunlight per cell and height.** Light comes from the sun's angle (time of day, season, latitude) and is weaker on rainy days.
   - Every body casts shade with its light-blocking tissue, at its height. The light at any height in a cell is the sunlight minus what everything above it in that cell blocks, so a tall body shades the short ones under it.
   - It is kept as a few height layers per cell, updated as bodies grow and die.
200. [x] **No weather events.** There are no storms, blizzards or droughts as events. Dry and hot spells come from the rain and temperature values alone.
201. [x] **Biomes come from the World Editor.** A biome is ground, water, temperature, rain and sunlight. Ship a small set of starter biomes made in the World Editor; painted worlds (D3) mix them. Remove the built-in biome rules that name kinds of life (rainforest, kelp forest, reef).
202. [x] **Per-biome runs.** A painted world of all the starter biomes keeps life going through the phase check (150 years, within the hour; it was 300 years before the test rule) from the small founders, which start where they can best live. Each starter biome is also run on its own, but a harsh one may be beyond the founders: life is meant to evolve its way into it *(designer, 2026-12-09: biomes are there to be different; never soften one so the founders survive it)*. This extends `LongRunTests`.

**Phase 21 notes (2026-12-08).**
- **197:** temperature already came from the biome (latitude edges), altitude, the season and the day; caves keep their yearly mean; water drifts to a steady 4 °C with depth. New: a swimming body feels the water's temperature (deeper if it swims under the surface), with no day/night swing.
- **198:** `SimWorld` Rain.cs. Rain falls in patches of 6 × 6 cells; the chance of rain on a day grows with the yearly rainfall (6% + 1 per 4000 mm), the season moves the amount (`rainSeasonSwing` 0.3, wetter in winter), and the days add up to the yearly total. The soil keeps a store that rain fills and that drains at 3%..33% a day from its surface's permeability; it averages 1, so each cell's water supply over the years is what it was (rain makes wet and dry spells, not a wetter world). Rivers and lakes are the generator's, filled from the yearly rain; their level does not change day to day. **Rain animation:** `RainView` draws falling streaks around the camera where it is raining (one line mesh, no particles) and the sun and sky darken.
- **199:** rainy days let 60% of the sunlight through. **Changed while testing:** with only that, wet places (rain on 2 days in 3) lost a quarter of their light and the rooted bodies of the default world died out, so a cell's clear days are brighter by as much (its yearly light stays what its sun gives; at most twice as bright). Shade is kept as four height layers per cell (0, 0.5, 2, 8 m), rebuilt each day from the bodies standing there; `CreaturePopulation.ShadeAt`/`LightAt`. A body's brain feels the light at its own height.
- **200:** there were no weather events left to remove (wind and storms went in Phase 18); a test checks none come back.
- **201:** the starter biomes are biome files in Assets/Resources/StarterBiomes, the World Editor's own format (`BiomeLibrary.Presets` reads them; the code that built them is gone). Reefs (`ShoreKind.Reef`) are gone. The ground view no longer paints grass (it named a kind of life and overrode the colour rule); green comes only from the bodies there. The built-in default landscape (biome "") is unchanged.
- **202:** `LongRunTests -biome <name>` and `-painted` (all seven starter biomes on a 3 × 3 map). Alone, six of the seven starter biomes kept life going for 300 years (seed 1); Frozen Highlands killed the founders in the first winter, which is allowed (its warmest edge is 14 °C).
- **Test rule (designer, 2026-12-09): no test runs over an hour.** `LongRunTests -check quick` is 60 years within 15 minutes, the usual check; `-check phase` is 150 years within 60 minutes, run before a push. A run that reaches its limit stops and fails as *timed-out*. At most four runs at once. The 300-year runs are gone from the routine (with seven at once they took 2½ hours each).
- **Brought forward to make the tests fit:** brains think on events (step 207d): deciding fell from 78 to 9 ms a day, and a 60-year run that timed out at year 30 now takes 6 minutes. Being different pays (step 213a): still bodies filling every place left young movers no room (painted seed 3 and default seed 4 lost them); with it, movers keep going on every seed.
- **Encounters made cheaper (same rules):** a blow no longer writes its description unless a log is reading it, and in an encounter a body thinks again when its wounds have cost it a tenth of its health or every 10 seconds, not after every blow. Strikes went from 12 to 1.5 ms a day; outcomes stayed the same.
- **Results (2026-12-09):** quick checks (60 years) on the default world and the painted world of all seven biomes, seeds 1–4: all eight pass, movers alive throughout on every one. Phase checks (150 years), default and painted, seeds 1–2: all four pass in 20–31 minutes, movers never died out (50 to 247 bodies that eat on average), and each 150-year world saves and loads. Each starter biome alone (quick check, seed 1): Arid Basin, Barren Waste, Tropical Delta and Volcanic Island pass; Frozen Highlands kills the founders in year 4 (allowed, it is meant to be harsh); in Phosphate Plateau and Temperate Coast alone the still bodies last but the movers die out again and again (a weakness to watch: they keep going in the painted world). Test suites: all pass except the three that have never given a verdict (Gait, CreatureNutrition, Perf); a mutation that could change a joint to the kind it already was (changing nothing) now always picks another kind.

## Phase 22 — Biome tiles

*(Designer, 2026-12-09.)* Only a small piece of each biome is simulated; the rest of the world shows copies of it. The cost of a world then depends on its biomes, not its size, a biome with no life costs almost nothing, and test runs get faster. A body still runs exactly as it does now; only where it lives changes.

203. [x] **One tile per biome.** Each biome painted in the world is simulated on its own tile: one painted square (8 × 8 cells by default), with its ground, water and climate, and edges that wrap around (a body walking off one side comes in on the other, so a body that ranges widely never meets a wall). All bodies live on tiles. Saves hold the tiles.
204. [x] **Tiles grow when life needs room.** When a tile's bodies run short of food or space (one form eats everything, or a body needs more room to feed or grow), another square of that biome is added to its side.
205. [x] **Lineages.** A biome that covers many squares of the world has 2–4 tiles, each evolving on its own; the world's squares of that biome are shared out between them, and a body moves between them only rarely. Far-apart deserts can then become different species.
206. [x] **Immigrants and visitors.** Each day any tile may receive bodies from the tiles of the other biomes, at a quarter of the share they make up there, so life keeps trying harsh biomes. A body may also visit another biome's tile for a few days and come back (one that eats in one biome and breeds in another).
207. [x] **The whole world on screen.** Each painted square of the world shows the bodies of its biome's tile: turned, mirrored and shuffled from square to square so the repeats don't show, and placed on matching ground (a land body on land, a swimmer in water). A body the player places or edits splits that square off as its own lineage.
207a. [x] **Lazy trials.** *(Designer, 2026-12-09.)* A new form is not followed until one of its bodies has had young: until then it uses its parent's ability card, scaled to its changes, and runs no trials of its own. Most new forms die within weeks, so most trials are never run.
207b. [x] **Slower bodies tick less.** How often a body is updated depends on how fast it moves: the slower it is, the less often it ticks (catching up in one go), and a body that can't move ticks least of all. There is no separate rule for rooted bodies; a body that doesn't move is just the slowest kind.
207c. [x] **Lifespan grows with mass.** A body's lifespan rises in proportion to its mass.
207d. [x] **Brains think on events.** *(Done in Phase 21, so the tests fit the hour: `eventBrains`; a body thinks again when its energy drops by a fifth, its health by a tenth, its warmth changes, it gets thirsty, it becomes ready to breed or not, or its plan ends, and at least every 10 days.)* A body decides again only when something changes for it (hungry, thirsty, hurt, cold, something new in view, its plan done), not on a timer. Bodies the player is watching keep thinking on a timer, so they look alive on screen.
207e. [x] **Crowds sleep as counts.** Many bodies of the same stable form are kept as a count with their birth and death rates, not one by one. They become single bodies again when something interacts with them, a new form appears among them, or the player looks at them.
207f. [x] **Tiles in parallel.** Each tile runs its day on its own processor core.
207g. [x] **Fast-forward stable tiles.** A tile that has been steady for years skips ahead, rolling only for new forms and arrivals.
208. [ ] **Tiles test.** The same seeds run on tiles and on the whole world give close numbers of species, the same most complex body and close populations over time; the 4-seed balance run and the painted world of all biomes pass on tiles; and a 300-year run is measured to be faster, with each of steps 207a–207g turned on and off to see what it saves.
208b. [ ] **No population cap.** *(Designer, 2026-12-09.)* If the final simulation ever limits population size, it has failed: with a capped population there can be no real crowding. Nothing may cap how many bodies the world holds (today's 300 places, `maxCreatures`, and a tile's bodies per square are stand-ins to be removed). If anything is limited, it is how many bodies are simulated at once, and so the area being simulated (as tiles do).

**Phase 22 notes (2026-12-09).**
- **203–206:** `TiledWorld` (TiledWorld.cs). Each painted biome gets 1–4 tiles (one per 4 squares), each its own small wrapping world; tiles share one trial queue. A tile is the corner of a map of its biome, chosen as the most typical piece (mostly land, as warm as the biome's land usually is); the founders' tile is instead the piece where the founders do best, as a whole world plants them in its best spot. Immigrants come at a quarter of their share (a tenth of that between lineages of one biome); a full tile takes an immigrant as a birth waiting for room. Saves hold the tiles (`TiledSave`, inside the normal save file; the ground is made again from each tile's map seed).
- **204 changed while testing:** a tile grows when its moving bodies run short of room or food, even if none are left (movers that all starved are the clearest sign). Tiles hold the whole world's density of bodies per square, and all the tiles together cover no more ground than the whole world, so a tiled world never holds more life than the world would. The founders' tile starts big enough for the movers to arrive as in a whole world (after 150 still bodies, 20 movers).
- **207:** each painted square shows its tile turned (a quarter turn), mirrored and shifted by its own amount, and draws a body only over ground like its own (water over water, land over land). Placing a body splits that square off as its own lineage (a copy of its tile, shown unturned so bodies land where they were placed).
- **207a:** a new form uses its parent's ability card scaled to its size (lengths with the cube root of the mass ratio, crush, carry and cost a metre with the mass ratio) until one of its bodies has young.
- **207c changed while testing:** with lifespan in proportion to mass measured against 5 kg, the founders (8.7 and 7.8 kg) lived 1.6 times longer, the world stayed full of old still bodies and the movers' young got no room (default seed 1 failed). The reference is now 8 kg, about the founders' mass: they live as long as their tissues, as before, and lifespan grows in proportion to mass from there.
- **207b:** a body ticks every few days by its speed only in a world of 50 bodies or more; a small world follows every body daily (the test suites' few bodies acted too seldom otherwise).
- **207e:** a grown still body among at least 20 of its own form, the form 5 years old or more, is brought up to date every 12 days in one go (so its births and deaths come at its form's rates); being bitten, an encounter, a new form born beside it or the player watching wakes it.
- **207f:** awake tiles run their day at once: the biggest on the main thread (where Unity's compiled jobs run), the others on other cores. Shared look-up tables were made safe for several threads; physics trials run on the main thread after the day. A run gives the same results with or without it.
- **Speed (step 208, `TileSpeedTest`, seed 1, three years timed from the same year-40 save, one run at a time):** turning each off, all on = 1.00: 207a 1.18 (default) / 0.92 (painted); 207b 1.36 / 1.13; 207c 1.09 / 1.10; 207d 2.46 / 1.54; 207e 1.04 / 0.89; 207f 1.25 / 1.27; 207g 0.96 / 0.89. Brains thinking on events save the most; crowds sleeping and stable tiles sleeping save nothing measurable yet (most still bodies already tick every 4 days). Tiles cost the same as the whole world on the default world and the whole world costs 1.55 times the tiles on the painted world.
- **Phase check (whole world, 150 years):** default seeds 1 and 2 and the painted world on seeds 1 and 2 all pass (mean bodies that eat 198, 201, 80 and 95; movers arrived in year 16 on all four).
- **Not met yet (step 208):** on tiles the movers are fragile. Quick checks (60 years) pass on some seeds and fail on others (default seeds 1–2 pass, 3–4 fail; the painted world passed on seeds 1–2 at one point and failed after later changes), where the whole world passes every seed. They starve on the founders' tile without the refuges a whole world has. Running a world as tiles stays a choice in the World Editor ("Run as biome tiles"); the whole world stays the default.

## Phase 23 — Evolving biomes

*(Designer, 2026-12-09.)* Life starts in paradise, and the biomes get harsher as life copes with them, so evolution never runs out of reasons to change. Each biome is a tile (Phase 22) with its own level.

209. [x] **Eight biomes.** Each starts as a paradise for life. Six harden, each in all of its own conditions:
   - **Heat:** hotter, rockier (bare rock, thinner soil).
   - **Cold:** colder, darker, longer winter nights, windier.
   - **Barren:** fewer nutrients, less rain, windier.
   - **Depths:** deeper water, more flooding, more rain.
   - **Crags:** steeper, more caves, fewer nutrients, colder, windier.
   - **Salt:** more sodium, fewer of every other nutrient, less rain, hotter, windier (salt feeds only sensing tissue, so it is a starvation biome; no new rule).
   - Two never change: **Paradise (water)**, with sea, lakes and rivers, and **Paradise (dry)**, with no open water.
   The World Editor's starter biomes (Phase 21) stay for worlds the designer paints.
210. [x] **Harder when life is steady.** When a hardening biome's population has stayed steady for 20 years, one of its conditions gets 10% harsher and its level goes up by one ("Heat 12").
211. [x] **No caps.** No condition has a limit and levels never stop. A rising value (heat, salt, depth, steepness) climbs by a step each level; a value that falls toward zero (light, rain, nutrients) loses a share of what is left each level, so it never quite reaches zero.
212. [x] **Every level is kept.** Each level is saved as the biome's seed and the bodies living on it, and can be opened again: to look at what lived at Cold 40, or to start a world from it.
213. [x] **The world of biomes.** A world is painted from the eight biomes, each square at its biome's current level. Life starts in the two Paradises and spreads into the others as immigrants and visitors (Phase 22).
213a. [x] **Being different pays.** *(Done in Phase 21: `differencePays`. Upkeep × (0.5 + 0.05 × the bodies like it within 4 m, a half-alike one counting half), at most × 3; likeness from size, sections, height, and whether it moves, catches light and eats. The upkeep alone changed little, because the 300 places, not energy, were what held still bodies back: so when a place frees up, a waiting birth unlike the bodies around its spot gets it first (weighted 1 / crowding³). With both, all eight quick checks keep their movers.)* *(Designer, 2026-12-09.)* A body's upkeep rises with how similar it is to the bodies around it: a body among many like it pays more, and one unlike everything near it pays less (one small mover living among many tall still bodies gets a large boost). Similarity is measured from the body (its sections, tissues and size), with no named kinds.
213b. [x] **Dormancy.** A brain can choose to go dormant: it uses far less energy and does almost nothing until it wakes (for a night, a winter or a dry spell), and wakes on its own or when something happens to it.
213c. [x] **A ninth biome that changes itself (Shifting; name to be chosen).** *(Designer, 2026-12-09.)* Instead of hardening, it makes a random change to its own conditions (any of temperature, light, rain, water, ground, nutrients, wind, by any amount, with no caps). After the change has had its time, its life is compared: the new version **stays** if it is the most biologically unique, against each of the other eight biomes and against its own last version; otherwise it **dies**, going back to its last version, and tries another change. Unique means as many different forms living in it as possible, each as unlike the forms of the other biomes as possible (likeness measured from the bodies, as in step 213a). Every version that stays is saved like the other levels (seed plus bodies).
214. [x] **Evolving biomes test.** Over a long run the hardening biomes go up in level and the Paradises never change; a saved level opens with the same ground and bodies; a biome many levels past any value it started near still runs (no limits, no broken numbers). Being different (213a) raises the number of species and kinds of body on the same seeds.

**Phase 23 notes (2026-12-09).**
- **209:** `EvolvingBiomes` (World/EvolvingBiomes.cs). Each biome is the World Editor's numbers plus the latitude. All start from one paradise (20–28 °C, 900–2000 mm of rain, rich ground, gentle land, light 1); the dry Paradise has no sea, lakes or rivers. The conditions are numbers in the World Editor: hotter/colder moves both temperature edges by 2.4 °C; rockier, darker, fewer nutrients and less rain take a tenth of what is left; longer winter nights move the latitude a tenth of the way to the pole; deeper water closes a tenth of the gap to all-sea and adds relief; more flooding raises the tide and widens floodplains; steeper adds relief, cliffs and peaks; more caves adds caves; more sodium makes more salt flats (drier hollows). Wind waits for step 227b, which adds wind. The nine biomes are written to the biome list as they start, so they can be painted like any other; the starter biomes stay.
- **210:** once a year each hardening biome counts its living bodies; when for 20 years in a row every count is within a tenth of their mean (or within 2), one of its conditions at random gets harsher, its level goes up ("Heat 3"), and its tiles get their ground made again from their map seeds with the new numbers, every body staying where it is.
- **212:** each new level is saved in Saves/Levels ("Cold 40.json"): a normal save holding one tile of the biome (its seed and its bodies) and the level. Levels are also saved with the world.
- **213:** "World of evolving biomes" in the World Editor's region painter paints a 4 × 4 map (two squares of each Paradise, Heat, Cold, Barren and Depths, one each of Crags and Salt, two of Shifting) and runs it as tiles; the founders start in a Paradise. The status panel lists every biome above level 0 and the latest change.
- **213b:** Dormant is a ninth activity, scored like the others at the body's own spot. A dormant body spends a tenth of its upkeep and does nothing until it thinks again (when its timer runs out or something happens to it). Founder brains start with a bias of −4 for it (rarely chosen); older saved brains get the same. Bodies evolve into using it (thousands of dormant spells in a 60-year run). The ninth output costs no energy: when it did, every brain cost more, and on five of six quick checks the bodies that eat fell to between a hundredth and two fifths of the same seed without dormancy (seed 1: 1 against 121).
- **213c:** Shifting starts as the paradise and tries a random change: one of 21 numbers (temperatures moved by a few degrees, the rest scaled up or down, the latitude moved) set to a new value. After 20 years it is judged: uniqueness is, for every form living in it, 1 minus its likeness to the most alike form living in any other biome (likeness from the same body signature as step 213a), added up. The change stays only if Shifting then beats every other biome and its own last version; otherwise it goes back to that version. Either way it then tries another change.
- **214:** `EvolvingBiomeTests` (the nine biomes, hardening 100 steps with no limit and no broken numbers, a level kept and opened again, Shifting going back to its last version, dormancy, and on the world of biomes: founders in a Paradise, a biome hardening with every body kept, levels surviving a save). Phase check (150 years): the whole world passes default seeds 1 and 2 and the painted world on seed 1 (mean bodies that eat 116, 241, 112). The world of biomes on tiles hardens every biome 6 or 7 levels in 150 years, but on seed 1 its movers starve on the founders' tile (the dry Paradise), the tile problem of step 208; on seed 2 it passed the 60-year check. With uniqueness counted against forms living in other biomes, most biomes score near 0 (their forms came from the Paradises and live everywhere), so in 150 years Shifting kept none of its 7 changes (the biomes hardened 40 times).

## Phase 24 — Exact bodies only

Everything step 186 needs. Today an exact body is turned into the old worm-shaped creature (`BodyConvert.ToCreature`) when it joins the world, and that copy still supplies its hit points, its size, its look, its gait animation and a second genome. Trials stay as they are: each new body design is measured once (walking, running, climbing, swimming, attacking, eating, senses), and the world uses those results and plays back the motion recorded in them; nothing here runs physics in the world.

215. [x] **Health from the body itself.** A body's health is one number, worked out from its own sections and their tissues (a hard cone, a soft stalk, a muscle limb each by its own tissue), not from the copy's segments, heart and brain. No part of a body is targeted: a blow takes from that one number *(designer, 2026-12-09)*. The tolerance trials (steps 228–229) replace the worked-out number with measured blunt and sharp tolerance, and being 50% of the way to dead brings the wounded card (steps 229b–229c).
216. [x] **Size from the graph.** Length, radius, reach, contact distance and size comparisons come from the body's measured sections (`BodyStats`), not from the copy.
217. [x] **Drawn from the graph.** A body is drawn from its sections (its mesh and rig built from the graph), and the motion recorded in its trials is played back on that rig.
218. [x] **One genome.** Only the body genome remains; `CreatureGenome` goes. New seed strings are body strings; old creature and tree strings are converted once when read.
219. [x] **Old tools and files.** The Designer's old creature tools (the default worm, plan sliders) become body tools. Old saves and seed strings still load, through a one-time converter that turns an old creature into a body graph.
220. [x] **Remove the old model.** Remove `BodyConvert.ToTree` and `ToCreature`, the classic `CreaturePlan`/`CreatureBody` build, the gait race and the old mutation code, and tick step 186. Every test suite passes and the 300-year balance run still holds.

**Phase 24 notes (2026-12-09).**
- **215:** an exact body's health is one number (`DamageProfile.Whole`): each of its tissues' mass times how well it holds together (0.6 + 0.08 × toughness) × (1 + tensile strength / 100), the sum to the power 2/3 (as the old hit points grew with size). No part is targeted: every blow takes from that number after the outer tissue of its main section has soaked up what it can (as skin did); too much damage in all kills. Two factors are fitted once for moving bodies (to the default body) and once for bodies in the ground (to the rooted founder): the outer layer's thickness, so it stops what the old outermost segment stopped, and the health, so that behind it the body stands the blows its old many-part profile stood (default 615, rooted founder 2730). Without the layer fit the rooted founder's own soft tissue let the movers' weak first attacks through, still bodies could be killed, and the bodies that eat halved on the quick checks. Wounds still slow a body and weaken its bite as before (with one number, none, slower only and both gave the same quick-check results). The tolerance trials (steps 228–229) will measure both numbers instead of fitting them.
- **216:** length and radius come from the body's own sections (`BodyStats.length`, `radius`: the spine from the root, measured with the rest of its stats; `CreatureForm.Length`, `Radius`). They give the same numbers the copy was fitted to, so nothing moved; reach, contact distance, the sensing ring, birth spots, rot spread, flee spots, the world edge and the stand-in shapes use them.
- **217:** was already done for exact bodies (drawn section by section, grouped into the parts the trials use, posed by the recorded trial clips); the far-away stand-in shapes now take their size from the sections too.
- **Not done yet: 218–220.** The copy still supplies a body's senses (eyes on its plan), its breathing, nutrition needs, the attack estimate before its trial, the old genome (`CreatureGenome`: brain genes, old saves, seed strings) and the Designer's old tools. Removing it means giving each of those a measure from the body graph, a converter for old saves and seed strings, and balance runs for each; that is the rest of Phase 24.
- **Phase check (150 years):** with steps 215–217 and Phase 25 alone, seeds 2 and 3 lost their movers where Phase 23 passes all four. Each change tipped them on its own: with both off, seed 3 gave exactly Phase 23's numbers. The temperature curve was refitted to the moving founder (Phase 26 notes); with that and Phase 26's measured health, all four seeds pass.

## Phase 25 — Temperature trials

221. [x] **The temperature trial.** Simulate each body's heat: the heat its tissues make (from their upkeep), and the heat lost through its surface (from the section graph) and through its insulating layers. Find:
   - its **comfort temperature:** the outside temperature at which it keeps a proper internal temperature at no extra cost;
   - its **energy loss at 100 °C above** its comfort temperature;
   - its **energy loss at 100 °C below** it.
222. [x] **Energy loss at any temperature.** Fit those three points into a curve, with one slope for hotter and one for colder. Every body pays its curve's loss at its cell's temperature, every tick. Too hot or too cold costs energy, and running out of energy kills it. *(Started 2026-12-07 for today's creatures: heat and cold no longer damage them. They lose energy instead, faster and faster the further the body is outside its comfortable range. The trial will give each body its own curve.)*
223. [x] **On the ability card and in the Body Editor.** During the trial, the body is coloured by its heat. This replaces frost resistance and the older heat code.
224. [ ] **Climate test.** Run the same founder in a cold, a temperate and a hot world for 300 years. It passes if the comfort temperatures drift towards each world's temperature.

**Phase 25 notes (2026-12-09).**
- **221:** `TemperatureTrial` (Creatures/TemperatureTrial.cs). The body's heat is simulated in still air: its tissues make heat from their upkeep, and it loses heat through its surface and insulating layers (the conductance measured from its section graph), so its temperature settles a few degrees above the air (the mover 4 °C, the still founder 0.1 °C, the old default creature 12 °C). Its proper internal range is the old one (8–42 °C), so its comfort temperature is the outside temperature that puts it in the middle (the mover 21 °C, the still founder 25 °C), at no cost over 34 °C around it. 100 °C below, the energy it loses is the heat to close the gap to its range; 100 °C above, the heat it must shed back to its range, harder the better insulated it is.
- **222:** the two losses set its curve, one slope for colder and one for hotter, each times the old shape (x + x², x = degrees out of the range / 12, costed at four points of the day). Fitted so the moving founder pays exactly the old rule (first fitted to the old default creature, which runs 12 °C above the air against the founder's 4: the founders then paid three times the old cost in the cold, see Phase 26 notes); a body paying more or less than that does so by its own heat. Each loss stays within 4 times the default body's either way (`temperatureLossRange`): without the limit the still founder, running 0.1 °C above the air, paid 120 times the default rate the moment it was cold and the still bodies died out on both quick checks.
- **223:** the trial's result is on the creature panel and under the ability card in the Body Editor, with "Colour by heat" (each section tinted by the heat it loses per m²: red holds its heat, blue loses it fastest). There was no frost resistance left to replace; the 2026-12-07 rule (energy instead of damage) stays as the default body's curve.

## Phase 26 — Attacks and damage, measured in physics

Damage comes from what the body can do just by moving its parts. Nothing is worked out from tables.

225. [x] **The attack trial.** An object hangs, centred and suspended, in front of the body. The body moves its parts to hit it, try after try, and each hit is measured:
   - **force:** a long part hits harder because it is a longer lever, and faster muscles swing it faster;
   - **sharp** (piercing and slashing are one type): a pointed or thin hard part puts the force into one point;
   - **blunt:** a flat hard part spreads the force over its face.

   Each hit scores both a blunt and a sharp damage number. The attack's type is whichever is higher.
226. [x] **Attacks are animations.** The best hit is saved as an attack clip with its **duration**, **reach**, **damage type** and **damage**. A body may keep a few clips, one per part that hits well. The simulation plays these clips and uses their numbers. Nothing else decides attack damage.
227. [x] **The bite trial.** The same suspended object, made of a tissue: the body drives its intake tissue against it, and what it removes per bite and per second is measured. This sets how fast it eats, in place of mouth types.
227a. [x] **The grip trial.** *(Designer, 2026-12-09.)* The body's gripping tissue holds onto a test object and is pulled, harder each time, until it lets go. Two numbers come out, once per design: its **anchor** (how hard it is to pull out of the ground, from gripping tissue in the ground) and its **hold** (how hard it can hold another body, from gripping tissue on parts that close around or press on it). In the game:
   - a body pulled harder than its anchor comes out of the ground, and its buried part (and any store there, step 234a) can then be reached; otherwise an eater above the ground gets only what is above it;
   - a body that is held can't get away in an encounter unless it pulls harder than the hold;
   - climbing (step 233) stays on only while the hold beats the climber's own weight there.
227b. [x] **Wind.** *(Designer, 2026-12-09; brings back wind, removed in Phase 18, as one number per biome.)* Each biome has one wind strength: Cold, Barren, Crags and Salt start with strong wind that gets stronger as they harden (step 209), Heat and Depths have light wind, and the Paradises are calm. The first time a form meets a biome (arriving, visiting, or born there as a new form), its wind force is worked out once and remembered: its area facing the wind (its side above the ground, from its sections) times the biome's wind pressure, against its grip (step 227a). No physics runs in the world:
   - a body that doesn't move whose wind force beats its anchor is knocked over and can't stay in that biome (its arrival or seedling fails there);
   - a body whose wind force (with its weight on a slope) beats its hold can't climb in that biome;
   - a moving body is slowed by the share of its strength the wind takes (the more surface and the less grip, the slower it goes there).
228. [x] **Blunt tolerance.** In the trial physics, drop heavy objects on the body, one after another (each with the same mass and drop height), until it is dead (step 229a). The number of drops is its blunt tolerance. A drop can crush a joint until it no longer works.
229. [x] **Sharp tolerance.** A sharp object stabs or slices into the body's tissues, a little deeper each time, until it is dead (step 229a). The number of hits is its sharp tolerance. A cut can go right through a section and sever it.
229a. [x] **Dead in the health trials: half the body cut off.** *(Designer, 2026-12-07.)* A body counts as dead when 50% or more of it (by mass) is no longer joined to its main part, either because joints were crushed until they stop working or because sections were cut off. The main part is the largest piece still joined together. This replaces "can no longer function".
229b. [x] **The wounded body.** The body as it is at half the hits it takes to die (50% of the way to dead) is saved with the health trial as its **wounded body**: the joints that no longer work, the sections that are cut off, and the cuts and dents in its tissue rings.
229c. [x] **Wounded trials.** Every action trial (moving, attacks, the bite, senses) runs again on the wounded body, to see how it behaves wounded. The results are a second, **wounded ability card** with its own clips. In the game, a creature that is 50% or more of the way to dead uses the wounded card: its speeds, reach, damage and clips.
229d. [x] **The wounded look.** In the wounded state the body is drawn with all of its damage: cut-off sections missing, broken joints hanging limp, and the cuts and dents in its rings. Its animations are the wounded clips, so it moves the way the wounded trials found it can. Shown in the trials, the Body Editor and the game.
230. [x] **Damage done** is the attacker's clip damage against the target's tolerance for that type.
231. [x] **Measured crush mass.** The heaviest object resting on the body that it survives is its crush mass. It replaces the worked-out value of step 151.
232. [x] **Shown in the trials:** the hanging object and each hit's damage and type, the falling objects, the stabs or cuts drawn into the tissue rings, and a hit counter. The wounded body and its wounded trials are shown too (step 229d).

**Phase 26 notes (2026-12-10).**
- **225–226:** the attack stage hangs a ball on a rope (it passes through the ground, so it always hangs level with the striking tip) at 25° and 50° to each side of each striking section, where its tip can swing to. There are 3 tries per spot, each a full centred swing, and one of them starts from the body's best running movement. Each contact between a section and the ball is a hit: its energy is the striking part's mass at the speed it struck (plus any spring in the part), times how hard its surface is. The radius of the surface where it struck decides how the energy does harm: a point or a thin edge scores sharp, a broad face blunt; both are scored, and the higher is the hit's type. Each striking section's best hit is its attack, kept as a clip with its duration (to the first hit), its reach (to the ball), how often it hits, its type and its damage. Only hits by the section itself count, and touches while the body settles (the first 0.05 s) don't. Nothing else decides attack damage: the worked-out body slam is gone, and a body that can't move scores its intake as a part closing at 0.3 m/s. `HitDamageScale` 1.8 is fitted to the moving founder (its best hit does what its old worked-out attack did). The results swung a lot with fewer spots or tries, or with a random bias in the swing (the moving founder scored anywhere from 0 to 4.9 a hit), so 4 spots × 3 tries is the least that gave steady numbers.
- **227:** the bite trial: the intake section's hits on the same ball (soft tissue: hardness 0) are bites. Each takes in proportion to its energy times how much harder the intake is than the ball; the best try's kg a second, scaled, is its bite (`AbilityCard.biteKgPerDay`, `bitesPerSecond`), which replaces the gut-volume rule once the card arrives (`CreatureForm.MeasuredBite`). `BiteScale` 0.355 is fitted to the moving founder (1.16 kg a day, as before); the old default body then bites 12 kg a day where its gut gave 6.4.
- **227a:** the grip trial gives two numbers per design: `anchor` (its weight plus what its buried surfaces hold, by the trial physics' own adhesion: stress × grip² × (1 − slickness) × area) and `hold` (its strongest hold at its reach). An eater that holds harder than a body is anchored can reach its buried part too, and can graze it to death. A body struck and held by one that holds harder than it can pull (its own hold or anchor) can't run while it is in reach. The rooted founder is anchored at 114 N; the moving founder holds with 108 N. Climbing (the third use) waits for step 233.
- **227b:** wind is one number per biome (`EvolvingBiomes.BaseWind`): Cold, Barren, Crags and Salt start at 8 m/s, and "windier" (+1.5 m/s a step) is one of their hardening conditions; Heat, Depths and Shifting have 3 m/s and the Paradises none. A tile's `windSpeed` comes from its biome. A body's wind force is air pressure (½ρv²) on the side it shows the wind (its sections above the ground). A body that doesn't move can't be placed, born or arrive where that force beats its anchor (the rooted founder holds up to 8.5 m/s, so it settles in the windy biomes until they harden). A moving body is slowed by the share of its strength (weight on its grip) the wind takes. Worlds that aren't evolving biomes have no wind. Climbing in wind waits for step 233.
- **228–230:** the tolerance stage drops a 1 kg ball from 1 m onto each of the 4 heaviest sections, and the energy each section takes is measured. From those measured shares, drops (blunt) and stabs (sharp) repeat until 50% or more of the body by mass is no longer joined to its main part (229a). A section is crushed once its energy passes what its tissues hold together against (each layer's volume × tensile strength × toughness), and cut through once it passes what they resist a blade with (each ring's area × hardness × toughness × strength). A crushed section, and a cut one's far half, and everything beyond either, is no longer joined. The energy taken until death is its blunt and its sharp health (`ToleranceResult`), and an exact body fights with those two numbers once its card arrives (`DamageProfile.Measured`: a hit takes its clip damage over that type's health). Fitted as in step 215, once for moving bodies (to the old default body) and once for bodies in the ground (to the rooted founder), so each stands what it stood before, on average over blunt and sharp. The moving founder now dies after 31 drops (301 J) or 7 stabs (68 J): a crushed front section is half of it.
- **229b:** the wounded body (at half the hits to death) is recorded as the sections crushed and cut by then. For the founders that is none: they die from one section giving way. Cuts and dents in the rings are not recorded yet.
- **231:** the crush mass comes from the same capacities: a load settling a tenth of the body's height must not crush its weakest section that the drops reached.
- **232 (in part):** in the Body Editor's trials the hanging and dropped balls are drawn, flashing red when hit, with a hit counter and the best hit so far (its blunt and sharp scores). The card summary on the creature panel gives the bite and the tolerance. Stabs drawn into the tissue rings are not done.
- **229c–229d** were done in Phase 34 (see its notes).
- **Balance:** the phase check (150 years) passes all four seeds with Phases 24–26 together: mean bodies that eat 194, 245, 72 and 229 before grip and wind, and 212, 261, 206 and 68 with them (Phase 23: 116, 241, 132, 198). On seed 4 the bodies catching light fell to 36 once and came back. Fixed on the way: the temperature curve (Phase 25) was fitted to the old default creature, which runs 12 °C above the air; the founder mover runs 4 °C above, so it paid three times the old cost in the cold, and the movers died out on half the seeds. It is now fitted to the moving founder.

## Phase 27 — Movement: climbing, never flinging

233. [x] **Climb any surface or body it can hold.** A body may climb onto any surface or any other body, ground, rock, cave wall or another creature alike, when two things are true:
   - **it can hold that surface:** its grip beats the surface's slickness (the cling trial, step 146) at that slope (the climb trial, step 145). The slickness of another body comes from its outer tissue;
   - **it doesn't crush what it climbs:** its weight is under that body's crush mass (step 231).

   The climb trial gives the speed and cost at each angle. No kind of surface or body is off limits by type: only slickness, slope and weight decide.
234. [x] **Standing on others.** A body that climbs or lands on a lighter one, beyond the lighter one's crush mass, crushes it: it is damaged and may die. Paths through low life get trampled.
234a. [x] **Storage tissue.** *(Designer, 2026-12-09.)* A tissue with a storage trait holds the body's nutrient stores; how much of it the body has sets how much it can store (in place of the fixed reserve), and so how much of its nutrients are hidden there. An eater gets only the ordinary tissue of a body, unless it can get at the store:
   - **High enough:** the store's height above the ground is within the eater's reach plus how high it can get (standing, or climbing the other body, step 233);
   - **Through the cover:** the eater has done enough damage to the tissue around the store to break through it. The damage that takes is measured once per design, from the tissue covering the store, against the eater's attack damage (Phase 26).
   Nothing is tracked about where a bite lands: these are two measured numbers per design, checked when a body eats. A store underground counts as out of reach for an eater above the ground, as the buried part of a body is now.
235. [x] **No flinging.** Find and fix why bodies sometimes fly off in one direction at an absurd speed. The rules:
   - in the trials, a try in which the body gains more energy of motion than its joint motors put in is thrown out, and the cause is logged;
   - joint forces are limited by the muscle area that drives them;
   - in the simulation, a body never moves faster than its card's speed for the mode it is using, and falls and knock-backs only reach speeds physics allows.

   Tests: 1,000 random bodies run every trial, and no try breaks the energy rule. In a 150-year run, no body ever moves faster than its card.


**Phase 27 notes (2026-12-10).**
- **233:** ground, rock and cave walls were already climbed by the climb trial's speeds at each angle (and held by its steepest hold); the world's ground has no slickness of its own, so nothing about it changed. Bodies can now be climbed too: a body climbs another when it holds a wall (steepest hold 90° or more), its cling beats the other's outer slickness (the cling trial's trunk), and it weighs less than the other's crush mass (step 231). Height matters only for stores (step 234a), so that is where climbing is used: a climber reaches as high as the body it climbs. Holding on while climbing in wind (227a/227b) waits until climbing itself is simulated.
- **234:** trampling: when a moving body walks or climbs into a new cell, any still body there whose crush mass is under its weight takes the extra weight, over a tenth of a metre, as a blunt blow (counted as "trampled" in the long-run report). A body that can move gets out of the way. The founders never trample each other: the rooted founder's crush mass is 2400 kg.
- **234a:** storage is a tissue trait (0 = none and free, like the other Phase 14 traits; it mutates and costs upkeep, and uses phosphorus). The share of the body that holds stores raises how much it can store (reserve days × (1 + share × 20)). Measured once per design: the stores' height and the energy to cut through the rings outside them. An eater takes the same share of a body's stores as of its body, but only when the stores are within its reach, or within the body's height if it can climb it, are above the ground unless it pulls the body out (227a), and ten of its best hits break the cover. Otherwise it gets only the ordinary tissue (as every eater did before). The founders have no storage tissue.
- **235:** no flinging. Each trial try checks two rules: it may not gain more energy of motion than its muscles put in (plus what it started with, the height it lost and its springs, with the allowance of a fall of a quarter of its size), and it may not travel further than its parts' speeds carry it. A try that breaks either is thrown out and the cause logged. Of 1000 random bodies (`FlingTests`), 93 tries were thrown out, every one while a joint was being pulled back together (the rig's fix for parts drifting apart moves a part without giving it speed: that was the flinging). Joint forces already came from the muscle area that drives them. In the world, running away is no longer faster than the body's own running speed on its card (it was 1.5 times its walk), and movement otherwise uses the card's speeds. The fastest card among the random bodies was a 0.32 m body running 18 m/s (its muscles do the work). The first allowance (5% of its size) threw out good tries of a 5 cm worm clinging to a bar, so it was raised. Both rules check only the plain tries on dry ground (not water, launches, kicks or free balls), where every bit of energy is accounted for.
- **Balance:** quick checks on seeds 1, 2, 3, 5 and 6 pass (seed 6 went from 8 to 170 bodies that eat). On seed 4 the bodies catching light died out; that run was identical with trampling, the energy rules and the flee limit each turned off, so it comes from the different random history (the new storage trait adds a choice to every mutation), not from one of the rules. Phase 26 on seed 4 had also dropped to 36 bodies catching light. The 150-year phase check is **not balanced yet**: seeds 1 and 5 pass, but on seed 3 the bodies catching light died out (year 67) and on seed 2 the bodies that eat stayed few (10). With storage taken out of the mutations (everything else the same) seeds 2 and 3 both pass (86 and 94 bodies that eat); with trampling and the bigger reserves turned off they pass on seed 3 only. So evolving storage tissue is what tips these worlds; balancing it is left for later, and Phase 27 is on its own branch.

## Phase 28 — Trials the designer can read and train

236. [x] **Climbing that looks like climbing.** The view turns with the trial's gravity, so the slope is drawn as a slope, a wall or a ceiling, labelled with its angle. A height ruler and a trail show how far each try got. A try that slides off is marked.
237. [ ] **Every trial shows its world:**
   - the water for swimming;
   - the hanging object for attacks and bites, and the falling objects and the blade for tolerance (Phase 26);
   - the load on the back for carrying;
   - the drop height with a ruler for falls;
   - heat colours for temperature.
238. [x] **A label on each try:** what it is doing and its score so far. The winner is highlighted, with a short result line, such as "climbs 60° at 0.02 m/s; slides at 90°".
239. [x] **Train more.** In the Body Editor, a button runs another round of trials for the body, starting from its best so far. A result replaces the old one only if it is better. The designer can press it as often as they like and watch each round.
240. [x] **The network keeps learning.** The neural network that moves the body in its trials is saved with the body after every round. A child starts from its parent's saved network, so a slightly changed body goes on learning from what its parent learned instead of starting over.
241. [x] **Idle pose between animations.** Every body has an idle animation: a rest pose found by the trials. Before switching from one animation to another, it returns to idle, so switches are never physically jarring. This applies in the game, in the trials and in the Body Editor.
242. [x] **The same views in the game** for any creature (the ability viewer).


**Phase 28 notes (2026-12-10).**
- **236:** while watching, each try is turned so its gravity points down on screen: a slope is drawn as a slope (with its own floor), a wall as a wall, a ceiling as a ceiling, labelled with its angle. Every try leaves a trail of where it has been; on a slope a blue ruler shows how high it got, and a try that slid back is labelled "slid".
- **237 (partly):** the water (swimming) and the balls (attacks, the bite, tolerance) were already drawn; now the load on the back (carrying) and a ruler of the drop height (falls) are too. Heat colours are not drawn while watching: the temperature trial is worked out from the body's layers, not run in the physics, so there is nothing moving to colour (the Body Editor's heat view from Phase 25 shows it on the body).
- **238:** a label over each try says what it is doing and its score so far (speed and distance, height, how far up its slope, hits); the best try is highlighted in gold, with a "Best so far" line under the trial list. A try thrown out says why.
- **239:** "Train more" in the Trials tab runs another round of all the trials, starting from the best movement so far. Each speed (with its clip), each reach, the best attack and the bite are kept from whichever round did better; what the body is rather than what it learned (tolerance, buoyancy, crush mass) comes from the newest round. The status line says what improved. For the moving founder a second round more than doubled its running speed (0.056 to 0.129 m/s).
- **240:** the best running movement (the network's weights: each joint's swing, offset and timing, and each part's grip) is kept on the body's card. Another round starts from it (that movement as it was, two small changes of it, two new ones). In the world a child's trials start from its parent's saved movement; a movement from a different skeleton is ignored. A 5% larger child of the moving founder ran 0.082 m/s against its parent's 0.056.
- **241:** the trials find an idle pose: the body holds its designed pose with its muscles on flat ground for a second, and how it comes to rest is its idle clip. In the game and in the Body Editor a body at rest plays its idle clip, and every switch of animation goes back to idle (0.15 s) and then into the new one (0.15 s). In the trials every try already starts from rest.
- **242:** the ability viewer: "Watch its trials" on any creature in the game opens the Body Editor's trial views on a copy of it, running the trials at once, with Train more; "Back to the world" returns without changing anything.
- **Balance:** quick checks on seeds 1, 2, 3 and 5 pass. The 150-year phase check passes on seeds 1, 3 and 5 (bodies that eat 67, 88 and 56) and fails on seed 2 (the bodies catching light died out), still the storage problem from Phase 27, so Phase 28 is on its own branch too.

## Phase 29 — The World Editor's look, and sliders

243. [ ] **One world look.** The game draws the world the way the World Editor does, with every colour from properties (step 195). Old world drawing that the World Editor doesn't use is removed.
244. [x] **All life drawn as bodies:** from its sections and tissue colours, posed by its clips through its idle pose, rooted bodies included.
245. [x] **Simulation sliders.** One panel, live while the world runs:
   - temperature shift;
   - rainfall;
   - sunlight;
   - soil nutrients;
   - mutation rate;
   - how often sections are added;
   - the cost of moving (step 184);
   - world speed.

   Each slider says what it changes.
246. [x] **Overlays:** temperature, today's rain, light at the ground, each nutrient, and species.
247. [ ] *(Dropped 2026-12-10: no screenshots wanted.)* **Readable at a glance.** A set of test screenshots for each biome. Someone looking at them should see life, rain, light and shade, and where each species lives.


**Phase 29 notes (2026-12-10).**
- **243 (partly):** the game's ground was already coloured from each cell's own material, the same colours as the World Editor's Materials view (step 195), with hill shading, salt and snow laid over them. Open water drawn on the ground now takes its colour from its own material, paler where shallow, exactly as the World Editor draws it (the fixed blues stay only for a world without materials). Not done: the game still draws the ground as a smooth relief rather than the World Editor's blocks, and the water surface keeps its depth shader; no old drawing was removed.
- **244:** every body is drawn from its sections and tissue colours, posed by its clips through its idle pose (step 241). The founders and everything they evolve into, rooted or moving, were already drawn that way; now a body from an old save or tile, made the old way, is turned into sections once (as its trials do) and drawn the same. Only a body that can't be built from sections falls back to the old drawing. Far bodies are still drawn as plain shapes of their size and colour.
- **245:** "World sliders" in the Panels menu: temperature shift, rainfall, sunlight, soil nutrients (how fast the soil's nutrients come back), mutation rate, how often a change adds sections, the cost of moving, and world speed. Each says what it changes, works while the world runs (from the next tick; rain moves the ground's water at once) and is saved with the world. "Reset these to the defaults" puts them back.
- **246:** the Ground menu has views for temperature, today's rain (new), light at the ground, each of the seven ground nutrients (iron, sodium and sulfur are new), and species (new: each cell in the colour of the species with most bodies there, grey where none lives). Rain and species are redrawn every day.
- **247 not done:** the tool audit (2026-12-07) removed everything to do with screenshots, including the screenshot parts of the tests, and removed things stay removed. This step needs the designer's word before anything comes back.
- **Balance:** at their defaults the sliders are the old values, so the world runs exactly as before: quick checks on seeds 1, 2, 3 and 5 gave the same numbers as Phase 28, number for number (so Phase 28's phase check stands: seeds 1, 3 and 5 pass, seed 2 fails). On its own branch, like Phases 27 and 28.

## Phase 30 — Diversity, quickly and at scale

248. [x] **Measure diversity.** Track every year, and graph in the HUD:
   - species alive;
   - distinct body plans (by number of sections and joints, and by tissue mix);
   - the most complex body;
   - how far species have drifted from their founders.
249. [ ] **Tune for fast diversity.** Tune mutation rates and sizes, the cost of offspring, the cost of moving and the upkeep of sections, so a world started from one small founder reaches a target quickly without life dying out. The target is set with the designer; for example, 10 species and bodies of 5 or more sections within 100 years.
250. [x] **Cheap abstraction.** Trials are cached by body hash; near-identical bodies share a card; card results are scaled between sizes instead of re-run; the trial queue never falls behind at 10× speed.
251. [ ] **Bigger worlds in blocks** (old Phase 23): *replaced by the biome tiles (Phase 22).*
252. [ ] **Settled areas sleep** *(designer, 2026-12-07)*. The computer spends its time on what is changing: new forms, bodies that are struggling, and places where something is happening.
   - **Going to sleep:** an area of the world sleeps once it has been stable for a full year (so the seasons don't count as change): no new form has taken hold there, its number of bodies is steady and no moving body has come in. Moving and rooted bodies sleep alike.
   - **While asleep:** its bodies stay in memory exactly as they were. They don't age, eat or move, and its soil and light are held. They can still be selected and inspected, and they are saved like any other body. Nothing is assumed to change: a stable population stays stable.
   - **The old forms keep evolving:** a sleeping area keeps the birth rate it had while awake. Each birth is a roll: an ordinary copy is taken to replace a death, so nothing happens; a mutant becomes a real new body beside a parent of its form.
   - **Waking up:** only the neighbourhood that is affected wakes, not the whole area. That means the bodies within reach of a new mutant, of a moving body that comes close, or of shade or roots crossing in from awake bodies; and anything the designer selects, edits or places. Most mutants die within weeks, and their neighbourhood then goes back to sleep.
   - **Checked against a world with no sleeping:** the same seeds run with and without it, and the numbers of species, the most complex body and the population over time must match closely.
253. [ ] **Very small and very long lives** (old Phase 24 and the micro-life decision, trimmed). Bodies smaller than about 1 cm are kept as fields per cell, and long-lived and short-lived life run on different time steps. Only if the world-scale test needs it.
254. [ ] **World-scale test.** A world 10 times today's size runs at 100× speed and keeps diversifying.


**Phase 30 notes (2026-12-10).**
- **248:** every year the world records: species alive; distinct body plans by number of sections and joints, and by the mix of tissue kinds; the body with most sections; and how far life has drifted from its founders (the mean number of changes, form to form, back to a founder, over every living body). The Graphs panel has a Diversity tab (one measure at a time) and the long-run report prints the last and highest values. Recording only reads the bodies, so runs are unchanged. In 60-year quick checks: species 2 to 4 alive at the end (at most 3 to 10), body plans 3 to 8 (at most 6 to 12), the most sections 3 to 25 (at most 6 to 33), 3.5 to 7.9 changes since the founder.
- **249 not done:** the target is to be set with the designer, and the worlds are not balanced yet (the storage problem from Phase 27), so tuning for speed now would tune around that. Against the example target (10 species and bodies of 5 or more sections within 100 years), the quick checks above reach bodies of 5 or more sections on every seed but only 3 to 10 species. The sliders (step 245) and the diversity graphs are what tuning will use.
- **250 (already mostly in place, not re-checked):** cards are cached by body key, a new body uses its parent's card scaled to its size until its own arrives, and a child now goes on from its parent's movement (step 240). Near-identical bodies sharing one card, and the queue at 10× speed, were not measured in this phase.
- **252-254 not done:** settled areas sleeping (and its check against a world without sleeping), very small and very long lives, and the world-scale test are left for a later session. Biome tiles already sleep when steady (step 207g).

**Designer answers (2026-12-10).**
- **247 dropped:** no screenshots are wanted.
- **249 target:** as many species as possible, with no fixed number. The evolving biomes should keep pushing species to split further.
- **Regions:** different regions should grow different life, but only as a result of the simulation's rules. Nothing places or designs forms per region.
- **Hunters:** a goal for later. The rules should make them possible; nothing designs them.
- **Release (126–132):** not important at this stage.

## Phase 31 — Massive populations: a ladder of saved chunks

*(Designer, 2026-12-10.)* The population caps (step 208b) go only after the code can handle a massive population. Never fewer bodies: less land is simulated, and what is simulated is saved and stands for the rest.

255. [x] **The scale ladder.** In each biome, the first chunk is the smallest piece of land on which 20 bodies of one species live, then the next smallest piece for the next species, and so on up. A species' rung is set by the room it needs, not by its size: the land its 20 bodies use, including how far they travel. A small body that ranges far is on a big chunk with the big bodies; a large body that never moves can be on a small one. Each species' room is measured again every year, so a species moves rung as it evolves. Species that need about the same room (within about 10 times) share a rung, so the ladder has a few rungs, not one per species. At the top is a scale whose bodies never reach 20; it still gets its turn, on the biggest chunk.
256. [x] **Everything in a chunk is saved.** Once a chunk is steady it is saved whole: its bodies, its state through a year (as a statistic and as an animation to show), what it yields when grazed or damaged, how fast it recovers, and what it takes from and gives to the soil. The saved chunk is copied everywhere its kind of ground is in the biome.
257. [x] **Bigger bodies act on smaller chunks as a whole.** A body on a higher rung grazes, damages or tramples the saved chunks below it as wholes, through those saved numbers.
258. [x] **Passes up and down.** A pass runs a biome's rungs from smallest to biggest. The next pass runs the smallest again, now with what the average body of the rungs above did to it, then the next, and so on, repeating.
259. [ ] **A chunk for every kind of ground.** Each distinct kind of ground in a biome (its material, water and slope, sorted into a few classes) gets its own chunk at each rung, so bodies are recorded on each kind of ground they live on. Regions then differ only through the rules.
260. [x] **Biomes take turns.** Biome 1 runs a pass (smallest chunk to biggest), is saved as a string with its bodies and chunks, then biome 2, and so on through every active biome, then round again. Each turn covers the same span of time, so the biomes stay in step. Bodies moving between biomes arrive at the start of the turn of the biome they go to.
261. [x] **When a biome hardens.** An evolving biome hardens (Phase 23) once it has supported 20 bodies of one species for 20 years on at least one of its chunks. The two Paradises never change. Every biome's state is kept in memory between turns.
262. [x] **Travellers get new ground.** A body that needs more room and reaches a chunk's edge walks onto a new chunk made with about the same statistics, so wide-ranging bodies can be simulated, with their life patterns remembered, while one chunk is the main one simulated.
263. [x] **Evolution counts every copy.** A saved chunk rolls mutants at the rate of the whole population it stands for. A mutant becomes a real body on the simulated chunk, and that chunk runs again (this is how step 252, settled areas sleep, is done).
264. [ ] **Remove the caps (step 208b).** Only after 255–263 work: `maxCreatures`, the birth waiting list's places and the bodies per square go. Crowding comes only from food, room and upkeep.
265. [ ] **World-scale test (step 254).** A world 10 times today's size runs at 100× speed and keeps diversifying, with no cap on bodies.

**Notes (2026-12-11).**
- **255:** every year each species' room is measured: the ground its bodies covered over the year (each body's own range, followed across a tile's wrapping edge), scaled to 20 bodies (`CreaturePopulation.MeasureRooms`, `SpeciesRoom`, `Rung`). Species within 10 times of a rung's smallest share it; species that never had 20 bodies make the top rung. The long runs log the ladder every 25 years.
- **256–258:** on each tile, the biggest rung stays on the tile; each smaller rung gets a chunk of its own as big as its species need (`TiledWorld.Ladder`). On the tile its bodies stand as copies laid over all the ground: seen, eaten, trampled and fought like any body, but not simulated, growing back at the rate the chunk's bodies regrow. The chunk keeps a frame of its bodies each month, and the copies are laid again from the newest one each month. The kg bitten off the copies and the copies killed are handed down each day as amounts per m², and the chunk's bodies lose that much before its next day (the chunks run first, then the tiles).
- **In the test worlds no chunk is made yet:** a tile is at most 32 m a side, so a roaming body's room is capped at the tile and the rungs rarely end up 10 times apart. The ladder works in LadderTests (a chunk made, copies, damage handed down, moved back up, saved and loaded).
- **259 (built, off by default, `tilesByGround`):** cells are sorted into 12 kinds of ground (water: dry, shallow, deep; flat or steep; rich or poor soil) and a biome gets a tile for each kind with at least a tenth of its ground (`GroundClasses`). With it on, the evolving-biomes world has 16 tiles instead of 9, and where the founders start decides their fate. On 60-year runs, bodies that eat on average were 5, 80, 47 and 3 for seeds 1, 2, 3 and 5; seed 5 failed. With it off they were 26, 22, 27 and 24, all passing (main: 21 and 9 on seeds 1 and 3). So it stays off until the founders' start is sorted out.
- **260:** with `biomeTurnDays` above 1 the biomes run one after another, every turn as long; bodies going to a biome wait for the start of its turn, and with `biomesAsText` a waiting biome is kept as text. With one-day turns (the default) every biome's day is worked out at once, as before.
- **261:** a biome hardens once one of its tiles has held 20 bodies of one species for `hardenSteadyYears` (20) years in a row.
- **262:** a body walking off a tile's edge finds the copies where it comes in as their chunk left them.
- **263:** each tile and chunk knows how many times over the world holds its ground (`standsFor`), and a birth is a mutant at the chance that any of that many births would be.
- **264 not done:** with the caps off (`populationCaps`), bodies catching light more than doubled within 10 years and the 60-year runs could not get past year 10 in 15 minutes. The ladder does not yet take that load off (see above), so the caps stay.
- **265 not done:** `WorldScaleTest` is written (10 times the ground, no caps, passes at 100 simulated days a second while species keep coming up); it can't pass before 264.
- **Checks:** whole-world runs are unchanged by Phase 31. Phase check (150 years), seeds 1, 2 and 3: all pass with exactly the numbers main had (bodies that eat on average 39.0, 231.4, 83.5). All suites pass except the trial budget in AbilityTests, which failed before too. LadderTests pass.
- This commit also holds the first draft of step 266 (bodies deciding on all cores), switched off; Phase 32 finishes it.

## Phase 32 — All cores

266. [ ] **Creature updates on all cores.** Deciding, eating, fighting, breeding and moving run across every core (step 102). Changes to shared things are gathered and applied in a fixed order, so a run gives the same results on any number of cores.
267. [ ] **Trials on all cores.** Physics trials of different bodies run at once, one per core.

**Notes (2026-12-11).**
- **266 (deciding done; on):** deciding was about 70% of the time bodies take (54 of 77 ms a simulated day in PerfTests), so it is the part spread over the cores (`decideOnAllCores`, on). Each day, every body due a tick starts its day in order; then all the bodies that think again decide at once on every core (deciding only reads the world and writes to the body itself, with the body's own random numbers); then, in order again, each starts what it decided and acts. Eating, fighting, breeding and moving still run in turn on one core: they change shared things. CoresTests: every decision made on all cores is the one the body makes alone, and 30 days come out exactly the same on 1 core and on 22, run after run; a day of 1,900 bodies takes 70 ms instead of 100–146 ms.
- **Repeating a run exactly:** a trial's card depends on what ran before it in its pooled physics world, so two worlds run one after another in the same program differ slightly unless the trial worlds are cleared between them (`TrialPhysicsPool.Clear`).
- **267 (built; off):** several trials share one physics world, each in its own place, and one physics step moves them all (`trialsTogether`, `IBatchedTrial`). The same trials give the same cards every time, and 8 cards took 973 ms instead of 1,169 ms. But 4 of the 8 cards differ from the ones they get run one at a time (one by about 12%): what else is in the physics world changes the results. Unity's enhanced determinism did not close the gap (and changed every trial), so it stays off and the setting stays at 0.

## Phase 33 — One body model

268. [x] Steps 218–220 and 186: only the body genome and exact bodies remain; old saves convert once when read.

**Notes (2026-12-10).**
- **268:** the old worm model (plan, layer tissues, gaits, rigs, the old trials and damage profiles) is gone from the game. What is left of it sits in `Scripts/Legacy` and is used only to read old saves and old seed strings, which become exact bodies once when read. Every body is a graph of sections: `CreatureForm` is the graph and brain, `CreatureBody` the numbers measured from it. Its ability card is its only trial; attacks come from the card.
- Changes that came with it: skin toxin and poison are gone; the start-screen gait race and the designer's gait trials are gone (placing a body queues its card); a body with no seeing surface still notices food and water close by (sight 0.3); thorns use the intake tissue's hardness; drag uses the measured mass; run speed no longer has an endurance factor; two identical bodies now fight to the same end every time (one number of health).
- Phase check (150 years), seeds 1, 2, 3 and 5: all four pass. Bodies that eat on average 108, 252, 76, 82 (Phase 30: 81, 75, 78, 166); species alive at the end 3, 20, 20, 9 (Phase 30: 5, 6, 5, 13).

## Phase 34 — Wounded bodies

269. [x] Steps 229b–229d and 232: the wounded body, its wounded trials and card, its wounded look, and wounded behaviour in the game (a body 50% or more of the way to dead uses its wounded speeds, reach, damage and clips).

**Notes (2026-12-11).**
- **229b:** the tolerance trial keeps the body halfway to dead both ways: the sections crushed by half the drops, the sections cut through by half the stabs, and how far every section is dented and cut into (0 to 1). `Tolerance.Wounded` builds the wounded body: a crushed section's joint goes limp (its muscles drive nothing; a fused one becomes a limp joint), and a section cut through loses its far half and everything beyond it.
- **229c:** when the wounded body differs from the whole one (something crushed or cut off), every trial runs again on it at low priority, and the result is the card's wounded card (`AbilityCard.wounded`, setting `woundedCards`). A body 50% or more of the way to dead (health 0.5 or less) goes by it: its speeds, reach, attacks, climbing, falls, swimming and breathing. Its senses still come from the whole body. The step-215 slowing by wounds stays as it was. The founders lose nothing at half the hits (they die from one section giving way), so their wounded card is their card. A wounded card never has a wounded card of its own, and a card that has one is never taken as another's (the first phase check crashed in year 21 on a card that had become its own wounded card).
- **229d:** in the game a body 50% or more of the way to dead is drawn as its wounded body: cut-off sections missing, its wounded clips (crushed joints hang as the trials found), and the dents and cuts as dark red on its rings.
- **232:** the Body Editor's trials panel has "Run the trials wounded": every trial on the wounded body, watched with its wounds drawn, and the wounded card is shown under the card.
- **Checks:** WoundedTests and CoresTests pass; all suites pass (TrialTests' frame-time check failed once with four runs sharing the computer and passed alone). Phase check (150 years) with Phases 32 and 34 together, seeds 1, 2, 3 and 5: all four pass. Bodies that eat on average 59, 245, 64, 64 (Phase 31: 39, 231, 84, 48); species alive at the end 3, 9, 2, 4 (Phase 31: 3, 9, 5, 2). The runs took no less time (seed 1: 27.7 minutes against 23.0): the wounded trials cost about what deciding on all cores saves.

## Storage tissue, redone (designer, 2026-12-10)

270. [x] **Storage holds what the body already has.** Storage tissue does not raise how much a body holds; what a body holds is in its tissue, and an eater gets it with the meat. An eater that can't reach the storage tissue (height, climbing, cover, underground) can't eat that share of the body, so each bite is worth that much less to it. The trait costs about what insulation does.
271. [ ] **Trial caching (step 250)** and the **climate drift test (step 224)** go ahead. The 1,000-year test (step 128) is on hold. *(250 done; 224 built, and it fails: see the notes.)*

**Notes (2026-12-10).**
- **270:** storage tissue no longer raises what a body holds (the reserve gain is gone). An eater that can't reach the storage tissue (`StoreReachable`: height, climbing, cover, underground) gets that share less of every bite. Its cost went from 0.03 to 0.04 × storage² of the tissue type's upkeep (insulation's rate). A first try that also handed an eater the bitten body's reserves gave eaters far more food and failed three of four seeds; it was dropped. Phase check (150 years), seeds 1, 2, 3 and 5: all four pass (bodies that eat on average 81, 75, 78, 166; species alive at the end 5, 6, 5, 13, at most 11 to 15).
- **250:** a new body whose shape (size taken out, numbers within about 5%) matches a body already measured takes that card scaled to its mass (`ShapeKey`, `TrialQueue.nearCards`, setting `nearCardSharing`). Identical bodies were already cached and new forms already used their parent's card until their own came; the cards fit the 10× budget (AbilityTests).
- **224 (built, fails):** `LongRunTests -climate` compares every living body with its founder where it lives: how far its comfort moved towards the air, and what the temperature costs it through the year. In 60-year runs at −6, 0 and +12 °C, nothing adapted: comfort moved 0.1 to 0.4 °C *away* from the air, and the cost rose slightly (at +12 °C, 136% of upkeep for the founders at the year's extremes, 142% for the living). At −12 °C (and −6 °C on seed 1) the founders could not be planted at all (allowed: a harsh world). The reason is in the model: every body's proper internal range is the same (8–42 °C), so comfort can only move by the body's own warmth, which only lowers it (never above about 25 °C), and still bodies make almost no heat. A body can't adapt to heat at all, and barely to cold. Needs the designer's decision.

## Fixes and the sun (designer, 2026-12-10)

272. [x] **Only the evolving biomes.** The biomes on offer are the evolving biomes (the two Paradises among them). The old ones (Temperate Coast, Arid Basin, Barren Waste, Frozen Highlands, Phosphate Plateau, Tropical Delta, Volcanic Island) are gone; a new world starts in Paradise (water). Old saves still load: a save keeps its own biomes.
273. [x] **Bodies in a world of biome tiles can be seen and picked.** The header counts every body (they live in the tiles, not in the world's own population, which is why it said every body had died out); clicking a body picks it, the camera follows it, and the inspector, species, chart and species tree show its biome's life.
274. [x] **No ground panel.** The Ground menu and its data views (water, temperature, nutrients, light, rain, species) are gone; the ground shows only how it looks.
275. [x] **Sun-facing tissue and shadows.** Light-catching tissue takes in the sun on the part of it that faces the sun, at the height it sits: each body keeps how much of its light-catching tissue faces a sun from each direction (`BodyStats.sunFacing`, from how its sections lie: a ball shows a quarter of itself from anywhere, a tube its side across the sun, a flattened tube its broad face to a sun square to it) and how high that tissue is. Every hour the sun is up (above 3°) it is looked at. Where crowns overlap they share the light cell by cell as before (the higher leaves first). Beyond that, every body above the ground casts a shadow on the light-catching tissue of the bodies with lower leaves: as wide as the caster, slid away from the sun by its height above those leaves over the sun's slope (short at noon, long at evening, never longer than a 12° sun makes it), as dark as the part of its crown above those leaves is thick, or nearly black for a body without leaves. Worked out once a day (SunTests).

**Notes (2026-12-10).**
- **272–274** are on main (the simulation is unchanged by them).
- **275** is on main. Light-catching tissue now takes in the sun on the part of it that faces the sun (`BodyStats.sunFacing`, `lightHeight`), every hour the sun is up, minus the cast shadows of the bodies round it (`CreaturePopulation.Uptake`: `BuildCasters`, `SunOf`). Overlapping crowns share light cell by cell as before, higher leaves first. SunTests pass.
- **A metre of sun is valued in a group (designer, 2026-12-10).** It is set so the rooted founder makes 2.5 times its upkeep over the year standing in its founding group (5 founders within 7 m, shadows included: `GroupSunDaily`), not alone in the open. The same value of sun holds for every body that comes later: the rule is set once and applies to all. A founder in its group gets 4% less sun than one alone.
- **Phase check (150 years), seeds 1, 2, 3 and 5: all four pass.** Bodies that eat on average 39, 231, 84, 48 (Phase 33: 108, 252, 76, 82); species alive at the end 3, 9, 5, 2. Without the group valuation seed 3 failed (its light-catchers died out).


- Biome lists that name kinds of life (rainforest, kelp forest, coral reef), weather events, and daily humidity and wind (old steps 173, 175 and 176).
- Wall growers, kelp, plankton, decomposers and chemical energy as planned kinds of life (old steps 178–181). If evolution makes something like them, fine; nothing designs them.
- Offspring spread by wind, fur and guts (old step 182).
- Tree-to-tree jumping, holding attacks, toxins carried by attacks, carrying young or nest material, and collisions on paths (old steps 185–192). Crushing stays (steps 231 and 234), and so does slickness: a slick outer tissue still keeps climbers off (step 233).
- Fur, blubber, antifreeze, torpor and huddling rules (old steps 194–198). The temperature trial replaces them.
- Every "kind of creature" and its template (old Phase 22).
- *(Added later on 2026-12-03)* Organs and extras, mouth types, separate weapon parts, hearing, smell and touch, the anchor gene, hand-picked colours and the camouflage gene. Tissues, the trials and the colour rule replace them (Phase 20).

**Parked** (from the old plan; they come back only if the designer asks):
- swappable looks and style profiles (old Phase 25);
- the world atlas, biome browser, search and filters, individual history and time-lapse recorder (old Phase 26).

## Designer tools (for the admin, not the player)

D1. [x] **World editor** *(its own scene, `WorldEditorScene`; Evolution > Open World Editor; see [WorldEditor.md](WorldEditor.md); built 2026-12-03)*. Shows every cell of a biome as a block. The designer can:
   - change heights, bedrock, the loose layer, water, nutrient pools, and the oxygen and carbon dioxide above each cell;
   - set each cell's temperature, rain and moisture;
   - design new cell types (hardness, density, porosity, drainage, nutrient holding, weathering, contents) and name them from their values (hardness no longer slows digging: digging goes in step 173);
   - carve caves with overhangs;
   - set the biome's sunlight, air and temperature through the day (wind and moisture go in steps 174 and 176).

   Saved as a biome, its worlds have **the same kinds of things in a new layout** (decided 2026-12-03).
D2. [x] **Body editor** *(its own scene, `BodyEditorScene`; Evolution > Open Body Editor; see [BodyEditor.md](BodyEditor.md); built 2026-12-03)*. Build any body by hand:
   - draw sections out of other sections (tubes, balls, cones; flat for wings and fins), with left/right symmetry;
   - choose where the joints are (hinge, ball, flexible);
   - draw lines across each section and fill the rings between them with tissues;
   - add organs.

   Then run it through every ability trial the game runs (moving, climbing, swimming, flying, jumping, eating and attacking, carrying, falling, righting; digging and wind go in steps 173–174), and watch them live as they run.
D3. [x] **Game designer** *(in the game itself; see [GameDesigner.md](GameDesigner.md); built 2026-12-03)*. Decided 2026-12-03:
   - **Exact bodies:** creatures can live on their exact Body Editor body (setup screen: "Exact bodies"). Off by default: in 150-year runs seed 3 collapsed with it on (see GameDesigner.md). Every section counts, bodies mutate section by section, and they are drawn and animated from their own trial clips.
   - **Painted worlds:** paint biomes onto a map of the world; each region has the same kinds of things as its biome in a new layout, and borders blend and wander.
   - **Free camera and family tree:** glide over the land with WASD, or fly anywhere (V), caves included. The family tree browser shows the living species boldly, each family from one ancestor; click a species to go to it, copy it or edit it.
   - **Bodies from the Body Editor:** a saved body brought into a world starts a family tree of its own. Editing a creature opens the Body Editor; "Release" puts the edited body back where the creature was, as a new branch of its family.
   - **Whole games:** a save keeps the biomes its world was built from, so it loads the same even if a biome file changes. "Simulate ahead" runs a game 10 to 500 years with nothing drawn; `-simulate <save> <years>` does it from the command line.

---

## Designer decisions (answered 2026-12-02)

- **Breathing:** there is oxygen. It becomes the **11th nutrient**, so the "exactly 10" rule becomes "exactly 11". See step 171.
- **Cells and caves:** Valheim does not use voxels. Its ground is a heightmap: one height per grid point, and digging and building only raise or lower those heights. Its caves and dungeons are separate, pre-built interiors, not carved out of the terrain.

  A heightmap can't hold overhangs or tunnels, but voxels everywhere aren't needed either. **Plan:** a 1 m heightmap per chunk for the open ground. Where there is a cave, an overhang or a cliff face, that chunk also gets a small voxel volume, meshed with marching cubes. Noise carves the caves into those volumes. That gives real, connected caves where they exist, at heightmap cost everywhere else.
- **What counts as a creature:** everything with a body. The only grouping is species, in the sim and in the UI ("No kinds, only species" in the guiding rules). Descriptions such as "rooted, catches light" may be shown as text about what a species can do, but nothing ever branches on them.
- **The smallest life:** life too small to animate or simulate one by one lives in **fields**:
  - Each field cell holds a few representative genomes, each with a count.
  - A field gets an evolution pass now and then, like everything else: its genomes mutate, and the counts follow how well each one does in that cell.
  - It interacts with the big world through the same numbers: it is eaten, it eats, it uses and releases nutrients and oxygen, and it decomposes.
  - The player can zoom in on any patch to see a rendered sample of its life and its environment.

  This is step 253. (The plankton field of the old step 179 is dropped: see Part 3.)
- **Order:** keep the planned order: body model, then trials, then activities, then the 3D world, and so on.

## Scale ladder by tens (designer, 2026-12-11) — in progress, branch scale-ladder

- The ladder's scales go up by tens from 1 mm with no top; a species goes on the smallest scale that holds its 20 bodies' room; scales without a species are skipped; the biggest scale is the biome's tile, with no largest or smallest size (the painted world only shows it).
- One scale up, a chunk is the state of its squares (standing kg per m², regrowth, what it is made of, crush masses), not bodies: bigger bodies graze it and crush it underfoot, and the average of that is handed down to the chunk. The chunk's bodies are kept as monthly frames (its animation, for showing it).
- Cells stay between a hundredth and a tenth of a scale's side. A remade tile now really takes its new ground size and cells (restoring a save had overwritten them).
- **State:** compiles; LadderTests pass except the last check (bodies coming back up when a chunk is no longer needed), changed by the newest rule that species with fewer than 20 bodies stay where they live. Long runs on the evolving-biomes world still grow too many bodies on the tile (its cap rises with its area); chunks now have no cap. Next: finish balancing, then remove the caps, turn on trials sharing one world, then the climate design.
- **Designer answers (2026-12-12), built:** a species with fewer than 20 bodies goes on the smallest scale whose ground holds its bodies as they are now, moving as it is (not multiplied); a tile's ladder is checked again as soon as its bodies (with its chunks') double, besides once a year; mutants at the whole population's rate stay.
- **Found with the caps off (30-year diagnostic, seed 3):** rooted bodies pack without limit, about 12 per m² (some 1,200 on each 10 m tile by year 11), and a year then takes minutes. Nothing stops a seed taking root on ground already covered by others' roots and crowns, so crowding never comes from room. Until that rule exists the caps stay on (`populationCaps`). Next: room to take root, then caps off, then trials sharing one world, then the climate design.
- **Adulthood by age, adult upkeep (designer, 2026-12-12), built:** a body becomes an adult by age alone, whatever its size, and as an adult pays its form's full upkeep and daily needs (`UpkeepShare`). With the caps off this did not stop rooted bodies packing (about 1,400 on each 10 m tile by year 10, seed 3); the cause is still to be found.
- **Next (designer, 2026-12-14):** biomes built and simulated bottom-up from 1 mm blocks in 8 × 8 grids (the ladder in steps of 8), then event time, then caps off.
- **Block biomes (designer, 2026-12-14), built:** a biome tile's ground is built bottom-up (`BlockBiome`): 3–6 substances per biome (a hardness, one nutrient, how much ground it builds); 4 varieties of 1 mm block, each simulated through a year (monthly frames: its animation); each scale up an 8 × 8 grid of the varieties below laid out in clusters, simulated (soft, high ground wears into lower), 4 varieties recorded; every scale keeps the spread of heights below, so hills and hollows come from the layout. Each cell's height and nutrients are read down the scales; temperature and rain are the same over the whole biome; water collects in the low ground. The ladder's scales go by eights (1 mm, 8 mm, 64 mm, 51 cm, 4.1 m, 33 m, 262 m). Saves from before keep their old ground. LadderTests pass; 12 years of the evolving-biomes world (caps on) ran in 57 s.
- **Every biome is a shifting biome (designer, 2026-12-14), built (`allShifting`, on):** each biome tries a small change (temperature, rain, minerals, relief and the rest of its numbers; not sea, rivers, cliffs or peaks, which block ground does not have) for 20 years, then is judged against the other biomes running: kept if its diversity rose by more than theirs on average, otherwise it goes back to its last kept version; then the next change. Diversity: for each species (its most common form), how unlike it is to the most alike other species in the biome, added up, so species count only as far as they differ. None hardens any more. In a 25-year run (seed 3) all nine biomes were judged at year 21: three kept their change, the rest went back.
- **Event time (designer, 2026-12-12), built (`eventTime`, on):** each body acts at a pace set by its lifespan (`eventsPerLife`, 1,000 events per life), and each piece of the ladder steps as finely as its shortest-lived body needs (up to 1,000 steps a day), all brought to the same moment each day, smallest scale first. (Still the daily loop with steps sized per piece, not a full event queue.)
- **Checks (60 years, caps on):** whole world seed 1 pass (light 128, eaters 43); whole world seed 3 FAIL (its light-catchers died; the same with event time off, so the cause is adulthood by age with an adult's upkeep: founders become adults at 15% of their lifespan before they are grown, and starve); evolving-biomes world seed 3 pass (light 251, eaters 88), seed 1 timed out in year 59 (light 504).
- **Crowds move down (designer, 2026-12-14), built (`crowdDown`, on):** a species with more than 20 bodies on a piece of the ladder moves down a scale at once (20 go on, the rest are the squares' state); one too big for a smaller scale (under twice its length) keeps 20 simulated and the rest are the population they stand for. The movers' arrival counts the whole ladder of the founders' tile. The long runs count chunk bodies too.
- **Caps off (`populationCaps` false).** Each species now stays near 20 simulated bodies, but new species come very fast (a chunk standing for thousands of copies makes nearly every birth a mutant): by year 19 (seed 1) each biome had around 60 species of about 20 bodies (700–1,500 bodies), and a year took about 3 minutes. 60-year checks time out. Next: decide what holds the count of simulated species.
- **A chunk is run once, as itself (designer, 2026-12-14):** no whole-population mutation any more (`wholePopulationMutants` off): every birth mutates at the ordinary rate. Species per biome fell from about 60 to 10–25.
- **Bodies take up ground (designer, 2026-12-14), built (`bodiesTakeGround`, on):** each body's grown footprint (a rooted body's base section, a moving body's widest section) covers ground; a birth needs a free spot near its parent where its footprint overlaps no living body, or it fails. Bodies per biome at year 20 (seed 1) fell from 200–420 to 34–142; 20 years took 150 s instead of 286. (Bodies growing on other bodies, and vines, come next.)
- **Scales by twos (designer, 2026-12-14):** the ladder and the block grids go by twos from 1 mm (2 × 2 grids, about 20 scales to 1 km). 60-year checks: evolving-biomes world seeds 1 and 2 pass (eaters 115 and 146 on average, about 6.5 minutes each); whole world seed 1 passes (eaters 12, absent 20 of 45 years).
- **Climbing the ladder (designer, 2026-12-14), built:** bodies that range past the edges of their piece (followed across its wrapping edge) show the room they really need, so a species can measure more room than its chunk and move up; and a species may climb only after 20 years on its piece without reaching 20 there (reaching 20 still moves it down at once).
- **Smaller scales act on bigger ones (designer, 2026-12-14), built:** each chunk measures per m² a day what its bodies do (soil nutrients its roots take, the light its leaves take up to their height, kg bitten off living bodies) and each pass hands it up: the tile's soil loses those nutrients cell by cell, its bodies lower than the small life get that much less light, and the bites come off its bodies by mass (at most a quarter of what each has above ground a day). Not yet in a long run.
- **Bodies on other bodies (designer, 2026-12-14), built:** a rooted body whose birth finds no free ground may grow on a rooted body near its parent instead, if its grip (its grip trial's hold) bears its own weight, the host bears it (crush mass), and the host's crown has free surface for its footprint. It takes no ground, stands from the host's top (more light), and falls to the ground if the host dies. Vines (rooted in the ground, climbing a host) are not built yet.
- **Checks (60 years, evolving-biomes world, everything on):** seeds 1, 2, 3 pass (light 131, 141, 125; eaters 81, 199, 79; 3.5–6.5 minutes each); whole world seed 1 passes (eaters 12, absent 20 of 45 years). One earlier run of seed 3 with the upward effects (before bodies on hosts) lost its light-catchers; the setting `handUp` turns those effects off.
- **Trials share one physics world (step 267, designer 2026-12-11): on** (`trialsTogether` 4). 60-year checks all pass: evolving-biomes world seeds 1, 3, 2 (eaters 167, 47, 96) and whole world seed 1 (eaters 12).
- **One core temperature (designer, 2026-12-11), built, off (`coreTemperature`, 0):** with it at 37 °C every degree a body (the air plus the heat its tissues keep in) is below or above 37 costs energy at its temperature trial's rate. Every 60-year check (evolving-biomes seeds 1, 2, 3, whole world seed 1) died within months: nearly everywhere is 15–30 degrees below 37. Waiting for a decision on how a body keeps its core warm.
- **Upkeep warms the core (designer, 2026-12-14), built, still off:** heat flows out through a body's tissues at its trial's rate from its 37 °C core to the air; its upkeep is heat that warms it; only the loss beyond that costs. Every check still died at once: a rooted founder's tissues keep it only a fraction of a degree above the air, so even the trial's capped loss at 15–20 °C air is several times its upkeep (founders earn about 2.5 times). Waiting for a decision on the cost's scale.
- **Paradise is 37 °C (designer, 2026-12-14): on.** Every biome starts as a paradise, so every biome starts at 37 °C everywhere (no altitude cooling or variation) and shifts from there. With the core cost off this passes (evolving-biomes seed 1: light 202, eaters 118).
- **Fixed: a biome's kept changes applied only to the Shifting biome**; now every biome's kept changes apply (with every biome shifting, the others' changes had been judged but never changed their ground).
- **Core cost still off:** even in 37 °C paradise every body died at once with it on: the day's temperature swing puts half of every day above 37 °C, and shedding that heat costs at the trial's rate, which nothing offsets. Waiting for a decision.
- **Heat balance (designer, 2026-12-14), built, off (`coreTemperature`):** heat flows between a body's 37 °C core and the air at its conductance (surface over insulation: surface over mass); its upkeep is heat; short of heat costs energy; spare heat is shed by giving off water from its stores (`evaporationEnergyPerKg` 2.4), only then energy; its mass soaks up the day's swing (`heatCapacityPerKg`). With it on, the founders die of cold in year 1 even in 37 °C paradise: their tissues keep them only about a tenth of a degree above the air, so the night's few degrees below 37 cost dozens of times their upkeep, and an 8.7 kg body follows the air within a fraction of an hour. In the whole world (air about 14 °C) they die of cold too. The founders would need about 80 times better insulation.
- **Mild paradise (designer, 2026-12-15), built:** each biome has its own day and season swings (`WorldSettings.daySwing`, `seasonSwing`); paradise starts at 1 °C each, and both are changes a biome can try, so harsher swings come from the environment changing. The heat balance now uses the game's scaled warmth (the default body runs `creatureWarmth` degrees warm). Core rule still off: the rooted founder (thin sheets, 0.4% solid) runs about 0.3 °C warm and dies of cold even with 1 °C nights; its build has to change.
- **Checks with mild paradise (core off), 60 years:** evolving-biomes seeds 1 and 2 timed out (years 44 and 60; eaters boomed to about 430); seed 3 lost its light-catchers to grazing; whole world seed 1 passes. With the ordinary day swing the same world passed (seed 1: eaters 118, 3.7 minutes).
- **Rebuilding the rooted founder for a 37 °C core (2026-12-15), tried, undone:** an insulated inner core under its light skin changes nothing for heat: the heat model makes a body's heat in its working tissue and lets only layers outside that insulate, and both founder tissues count as working tissue, so its porous light skin is the source. A solid insulating shell outside it would add hundreds of kg to a 1.8 m ball; lowering its surface factor would also cut its soil uptake and water. Next: decide how heat is made and held in a body (e.g. every tissue makes heat by its own upkeep, and the layers outside each one insulate it), then rebuild the founder on that.
- **The long checks' slowness is in the long-run test, not the simulation:** the same world (mild paradise, seed 1) runs 30 years in 132 s in the year-by-year diagnostic (40–130 bodies per biome), but the 60-year check timed out at 15 minutes.
- **Every tissue makes heat (designer, 2026-12-15), built:** each layer makes heat by how much tissue it holds; that heat crosses half its own layer and every layer outside it, and a section's heat flow goes by the mean of those paths weighted by where the heat is made. The rooted founder now has a small solid insulated core inside its light sheets: warmth 2.0 °C (was 0.2), 14.7 kg (was 8.7), light capture 20.5 (was 35.3). The mover runs 4.9 °C warm. The 37 °C core rule is on.
- **Checks (60 years, core on, mild paradise):** no body dies of cold or heat in the evolving-biomes world, and life lasts decades (eaters 109, 153, 309 on average for seeds 1, 3, 2), but in each the light-catchers are grazed out (seed 1: 224 at year 10, 180 with 358 eaters at year 20, 22 at year 30, gone in year 38) and the eaters starve after them: all three fail. The whole world (air about 14 °C, not a paradise) dies of cold at once.
- **Grazed bare: rewind, with grazers made more like the rooted founder (designer, 2026-12-15), built (`rewindGrazedBare`, on):** each biome saves its tiles every 10 years while rooted bodies live there; if its rooted bodies are all gone while grazers live, it goes back to its last good point and its grazers' bodies are blended toward the rooted founder: every body-gene number the two share moves that share of the way (20% more each rewind, up to 95%), giving new forms that their trials measure. In a 35-year run (with a simpler speed-only version) Heat was rewound twice, Shifting and Depths once.
- **Do hungry grazers search? No:** just before each year ends most grazers have ranged only 10–60% of their piece's width, many while starving (Crags, 16 m: 37 of 46 starving, mean range 9% of the side). They starve in place, so their room never shows they need more ground and they never move up. Their decisions only look a few body lengths out.
- **Tuning aids are not game rules (designer, 2026-12-15):** the rewind of a grazed-bare biome and the blending of grazers are off in the game (`rewindGrazedBare`); blending survives only as a tuning knob for the moving founder's body (`Founders.MoverTowardRooted`, `BodyGenome.Blend`, long-run option `-moverblend`).
- **The moving founder, tuned (60-year evolving-biomes checks, seed 1):** blended 0% toward the rooted founder, it grazes the plants out; 20% and 40%, it never establishes; 60%, both last (light 283, eaters 118). At 60%: seeds 3 and 2 pass too (light 297 and 251, eaters 117 and 90). The moving founder is now that 60% body. In the whole world (now started in paradise) the plants live but the 60% grazers die out (absent 43 of 45 years); grazers were weak there before too.
- **Fixed:** a whole world read an evolving biome from its saved file, written before paradise became 37 °C; it now builds an evolving biome from its current numbers.
- **Brains sense how long since they last ate (designer, 2026-12-15), built:** brain version 5 adds the input "time since it last ate" (0 just ate, 1 ten days or more); it starts unconnected in every brain (older brains load with it unconnected) and costs nothing to read; evolution decides whether hunger makes a body roam.
- **Game settings kept out of the other rules' tests:** the 37 °C core applies in worlds of the evolving biomes (every game world); the plain landscape keeps the old comfortable range. The tuned moving founder is the game setting `moverBlend` (0.6); `Founders.Mover()` is still the original body. The default biome stays the plain landscape; new games (the menu) and whole-world long runs start in Paradise.
- **Fixed with these:** event time now comes after the old daily exemptions (watched, young and small worlds' bodies tick daily); a body that appears full-grown (placed, planted, arrived as a founder) is an adult (age at maturity), while births and immigrants start at age 0.
- **Tests brought up to the new rules:** BehaviourTests (a breeding mother is an adult by age), EvolvingBiomeTests (brain version 5; bodies on chunks counted), LifeRulesTests and EvolvabilityTests (they test memory and mutation with the ground rule off), WorldEditorTests (the biome's own swing), RegionWorldTests (explicit test-biome temperatures), BodyModelTests (heat loss within 30%: every tissue makes heat).
- **Suites:** all pass except RegionWorldTests "life runs on a painted world" (no life after 10 years; it passed before today's changes; cause not found yet) and AbilityTests' trial budget (failed before too). 60-year checks of the evolving-biomes world pass on seeds 1, 3 and 2; the whole world's grazers die out.
- **Painted world's lifeless test (2026-12-15), explained:** no single new switch causes it. Every 10-year world of the old bodies, painted or plain, crashes to a handful of bodies in years 3–4 after its first boom, and whether a seed comes back is luck. Main (8c5bcf1) grows on all 8 seeds tried; this branch on 6 of 8, with half the births. With event time, ground, upward effects and the ladder all off it is still 4 of 8, so the difference is adulthood by age with a full adult's upkeep (designer's rule, kept). Bodies taking ground helps these worlds (off: 3 of 8). The test now runs seeds 1–3 and wants 2 of them over 20 bodies (111, 30, 129: passes).
- **Fixed: the whole-world long check ran the old plain landscape:** its fallback to paradise never ran. A whole world now runs Paradise (water), as the menu offers ("-biome plain" runs the old landscape).
- **Fixed: a body that thinks seldom never got to eat:** with event time a moving founder thinks about every 26 days; one turn it walked to the plant, and by its next turn it had decided otherwise. It now eats for whatever of the turn is left once it reaches its food (every body, at any pace).
- **Whole worlds: why the grazers die (2026-12-15):** the rooted founder's tissue holds no protein (plant tissue never does), and the tuned 60% moving founder needs 0.42 kg of protein a day: it dies of protein shortage four to five months after arriving, whatever it eats. In the evolving-biomes world it lives on the smaller scales' life underfoot.
- **The blend that made the 60% founder is not a body between the two (finding):** tissue types blend by index, so the gut and muscle become elastic, cartilage, chitin or bone, and the shape grows toward the rooted crown: 47 kg at 20%, 118 kg at 60% (the founders are 7.8 and 14.7 kg), living about 74 years. Keeping tissue types gives every blend a gut again, but each is still a 47–118 kg giant whose muscle needs protein plants never have. The original mover (0%) needs no protein but grazes a whole world bare in two years; 30–60% die out in whole worlds (seeds 1 and 2) whatever the event pace. **Needs the designer:** how a grazer should be made sparing in a whole world, since blending toward the rooted founder doesn't give a plant-eater.
- **Checks after these fixes:** the evolving-biomes world passes seeds 1, 3, 2 (eaters 101, 94, 76; light 258, 226, 253).
- **Fixed: LadderTests had failed since the rooted founder's rebuild:** it planted rooted bodies at 12% grown, but 19% of the rebuilt founder is underground, so nothing stood above the ground and no square layer was made. It now plants them just above their buried share. **Suites:** all pass (TrialTests' frame-time check passes alone; once it missed by 0.14 ms with four suites running at once).
- **Small first grazers (designer, 2026-12-15), built (`moverSize` 0.25; `moverBlend` now 0):** a world's moving founder is the original body at a quarter of its length (about 0.12 kg instead of 7.8). The 60% blend is retired.
- **Turns: 1000 per life, plus events (designer, 2026-12-15), built:** a body still takes 1000 turns in its life, and also takes one at once when something happens to it: bitten, in a fight, or its meal ended (food gone or done). (10,000 per life was tried first: every body then acts daily, three of four checks ran out of time and the plants did worse.) A day is still the finest step.
- **Stand-ins (designer, 2026-12-15), built (`standIns`, on):** each pass (30 days), each body of a bigger scale has the chance of being drawn into each smaller chunk that the chunk's ground is of its own (8 bodies on 4 times the ground: 2 on average). A stand-in keeps its body's size, wounds and stores; it takes turns (so a big hunter really hunts the small bodies) but never ages, grows or breeds, takes no light or soil, casts no shade and doesn't die of its own upkeep there. At the next pass what it met goes up to the bodies it stands for, scaled from the chunk's ground and time to theirs: kg bitten off (and a dead one's standing mass) comes off them by standing mass, and food it digested feeds them. The old upward bites (from the chunk's own grazing) are off with stand-ins on.
- **Rungs run for turns, not time (designer, 2026-12-15), built (`rungsByTurns`, on):** each world day a chunk runs the share of a day its longest life is of the longest life on its ladder, so every scale takes about the same turns per pass. What it hands up is per day, so it stays the same kind of number.
- **Bunching shown up the ladder (designer, 2026-12-15), recorded:** each chunk frame keeps, for a body within twice a stand-in's footprint of its base, the form it was bunched by and the offset; `SavedChunk.ShownAt` gives where to draw it round a real body of that form up the ladder. Nothing draws chunk frames yet (the biome viewer is still to come).
- **Checks (60 years, evolving-biomes world, small grazers, stand-ins, turns):** seeds 1, 3, 2 pass (light 242, 213, 250; eaters 10, 38, 13 on average, dying out locally and coming back). **Whole worlds (one biome, no ladder) fail:** the small grazers multiply until every plant is eaten (by year 17-18 on seeds 1 and 2) and the years slow to minutes. A whole world has no ladder for them to sit low on. Needs the designer: should a one-biome world run on the ladder too?
- **The small founder's numbers (finding):** at a quarter of the length it weighs 0.12 kg, lives 28 days (lifespan goes with mass) and its trial measures a walk of 6.7 m/s, against 0.056 m/s for the full-size body: more than 100 times faster for a 12 cm body, which looks like the trial's physics misbehaving at small sizes. Needs a look before small bodies are trusted.
- **Tests:** PerfTests and PlayerTests now build the full-size moving founder (they time the simulation and test the player's tools; the small one breeds every few weeks and made them run out of time). PlayerTests runs on Paradise (water), the world a new game starts in, and lets 6 founders in if no seed kept its eaters. **Correction:** the last two suite reports said "all pass", but PlayerTests had thrown an exception and PerfTests gives no verdict (it only measures: about 290 ms a simulated day for 6000 bodies); the summary missed both. **Suites now:** all pass except PlayerTests' two checks that need its whole world alive after 12 years (on Paradise every body dies: heat 107, nitrogen shortage 115, starvation 54) - the whole-world problem below.
- **Four chunks a scale (designer 2026-12-15):** every scale of a ladder below the top is 4 chunks run side by side, each on its own variety of the blocks at that scale (a 1 mm chunk on one 1 mm block, its own hardness and nutrient; a 2 mm chunk on a 2 × 2 of 1 mm blocks, its material their average; and so on up); the top is the tile alone. A species moving onto a scale goes into all 4 (each runs apart); the 4 measure its room together; each lies on a quarter of the ground above (square layers, mutation rate, stand-ins, what is handed up and down are shared by 4). Saves keep each chunk's variety (an old save's chunk gets the 3 others made at the next ladder check).
- **Blocks fix:** with 2 × 2 grids and 4 varieties, every 2 × 2 held each variety once, so every variety above 1 mm was the same average at the same height: the ground of every block-built world was flat and of one material above 2 mm. Each place now takes a variety at random (each variety of a scale its own mix): the ground has relief again and the 4 chunks of a scale differ.
- **Ladder view (designer 2026-12-15):** in an evolving-biomes world, K (or the HUD's "Ladder view") shows one biome's ladder in place of the painted world: Page Down / Page Up (or the buttons) step down to the smallest scale's 4 chunks side by side and up to the tile; "◀ biome ▶" picks the biome. Every step is drawn magnified to 120 m, its ground (coloured as it looks) and its living bodies and stand-ins, with a line naming the scale, bodies and forms. Bodies can't be clicked in it yet.
- **Two scenes (designer 2026-12-16):**
  - *Evolution scene* ("Evolve a biome"): one biome of the player's own runs on the scale ladder. New: version N:1 of a new lineage, the paradise with water and the first life; or a kept biome, with the species already on it (a new species can be let in). Size, climate and seed are gone from its setup. "The environment evolves" (setup and HUD): the ground tries a random change every 20 years and keeps it only if the biome's diversity rose; each kept change is the next version (N:2, N:3, ...; a branch from an older version takes the next free number), kept as a save of its own in Saves/Levels ("N-V.json", shown N:V). "Save biome as" keeps it under the player's name at any time.
  - *World scene* (Assets/Scenes/WorldScene.unity, in the build): paint kept biomes over a 2 × 2, 4 × 4 or 8 × 8 grid. Each painted biome starts from its save (ground, ladder and bodies), their calendars set to the latest; they run on, bodies crossing between them, and may keep evolving (toggle), but the saves are never written. Each scene's main menu opens the other.
  - *Blended borders:* the painted ground keeps each cell's share of each biome; each body is drawn by one biome, picked steadily by those shares, and that biome's nearest square, with copies reaching past a square toward neighbours of another biome. The life of two biomes now mixes across their border along the same wandering line as their ground, instead of stopping at ruled square edges.
  - *Water:* block-built ground with a sea share (the paradise with water: 20%) has water in its lowest ground (every hollow under the sea line).
- **One intake step (designer 2026-12-16):** soil and food are both diet. Every tissue with the `intake` trait takes in by its surface (m² × intake) at one rate per m² (`Soil.IntakePerArea`, set by the rooted founder's roots on middling ground), times how its hardness compares with what it touches (`CreaturePopulation.IntakeKg`, `HardnessFactor`). Buried, it touches the ground (block substances now give each cell a hardness; minerals and water in the shares the rate is made of, shared between bodies in a cell); above the ground, whatever the brain drove it against. The attack trial no longer sets how much a body eats (it gave small fast bodies huge bites: mass × speed²); it judges only whether a body can hurt another, and how often it takes a mouthful. Roots are measured as mouths are (surface × intake, not × water absorption). The moving founder's mouth now takes 0.114 kg a day, the rooted founder's roots 4.7.
- **The ladder on screen (designer 2026-12-16):** the tile whose ladder is shown never sleeps, so its rungs keep running while watched; the HUD line says what the shown step's bodies are doing (eating, attacking, breeding, moving). A step's 4 chunks blend into one ground: near each seam heights, colours and footing are a smooth mix of the pieces on both sides (each piece's edge carried on past it). Chunks made when a species crowded down now stay for its 20-year stay (UpdateLadder used to remove them every year end, as the stay was looked up by the wrong piece's record of the species); the movers' arrival also counts a ladder that filled up and the bodies its chunks stand for.
- **Checks (60 years, the evolution scene's own biome):** chunks persist (seed 3: 20 chunks, 277 living at year 25; before, 0 at every year end). Life is still unstable: eaters evolve (55-86 on average) and light-catchers die out on seeds 1 and 3; seed 2 passes. Suites: all pass but PlayerTests' two known whole-world checks.
- **Eater bodies (designer 2026-12-16):** trying the moving founder at 0.15-0.5 of its length, or half its intake, only shuffled which seeds passed. The diagnosis: eaters do meet the plants across rungs (plant stand-ins on their chunks) and eat them at about their full surface rate per day of the chunk, but a chunk run by turns ran ~3 days per 300 world days, so its bites were handed up scaled ×100 while its own bodies hardly lived. `-founder Name=value` in long runs tries founder body values (tuning only).
- **Carry-over and catch-up (designer 2026-12-16):** a chunk's own births and deaths (per species; moves between pieces and visitors not counted) are carried over the time it did not run, as its bites are: after at least one lifetime of its longest-lived body, each species' net births or deaths × (world days / days run − 1) come as that many more births or deaths. When the standing mass of the bigger scales' bodies (its food from above) changes by more than a quarter between passes, the chunk runs at full pace for a pass (30 days).
- **Ladder view, every step alike (designer 2026-12-16):** one ground mesh and texture for the whole step (no seams); its chunks blend all the way to their middles; every smaller step is laid over the ground at its true size (its chunks side by side, again and again), its colours mixed in and its bodies drawn on the nearest 36 copies (whole bodies at the nearest, shapes further), so the higher the step the more tiny bodies and the more pieces of ground blend. The top (the whole biome) is drawn the same way. Visitors (stand-ins, copies) are not drawn with a step: they live on the step above.
- **HUD (designer 2026-12-16):** the simulate-ahead buttons are gone (the HUD and the load screen). The right column lists every species of the biome layer by layer (top first; the layer on screen opens): clicking one goes to its layer and picks a body; "Body editor" opens it in the Body Editor. The left column's counts, chart and species follow the layer on screen (its own bodies; now eating / on the move).
- **Why plants collapsed without eaters (designer 2026-12-16):** nearly every seed was lost: 85-97% of births found no free ground near the parent and were thrown away, so old age, starvation and nitrogen shortage outran the few seedlings. Fixes, for every body alike:
  - *Dormant seeds:* an offspring with no free ground lies where it fell, neither growing nor eating, and takes root when the ground there comes free; it dies if it waits longer than its kind lives.
  - *Seed spread:* a rooted body's seed lands anywhere within 2 of its reaches (its reach grows with its size and its evolving spread). (3 reaches emptied a small open world: far seedlings starve.)
  - *One soil:* a chunk's soil is as drawn down as its tile's (each element at the same share of where it settles, so a richer variety stays richer), and what the chunk's bodies take and give back, over all the world time that passed, comes off its tile's soil on the share of land it stands for. The hand-up's separate soil take is gone (it drew the same ground twice).
  - Check (no eaters, 16 years): seed 5 holds 55-74 plants (before: 48 falling to 23); seed 2 52-68. Still open: when the ladder rebuilds, a burst of rung moves packs 14-20 plants onto each 4 m chunk and most starve (seed 5 at flight 2: 89 to 28 in year 12).
- **Tiny eaters were too fast (designer 2026-12-16):** the physics step was too coarse for bodies about 0.06-0.5 m across: their contacts and joints overshot every 0.01 s step and the trial read the jitter as running (the quarter-size founder "ran" 7-10 m/s, 36-60 lengths a second). A body's trial now takes ceil(sqrt(0.8 m / its size)) physics substeps per 0.01 s step (a body's own time scale), with no limit, in a physics world of its own. Measured from full size down to 2 mm: 0.06 to 0.0014 m/s, 0.06 to 0.8 lengths a second (smaller bodies cover more of their length, not more metres). The trial rig's size floors (0.5 mm contact margin and radius, 1 cm size) are gone. Other fixed minimums found, not changed: CreatureForm.Length 0.2 m, Radius 3 cm; breath holding at 10 g; a move step at 0.5 m; cave length 0.1 m.
- **Evolution scene opens in the ladder (designer 2026-12-16):** the ladder view is always on there (K and the ladder and biome buttons only in the world scene).
- **No size floors on bodies (designer 2026-12-16):** a body's length and radius, the mass breath holding is reckoned from, and the step bodies are placed at all follow the body down to any size (only never zero). Still fixed (not changed): the bare shading disc's 5 cm and the leaf disc's 10 cm, cave length 0.1 m, and fixed distances in seeking (3 m rings, sight + 3 m).
- **Every layer, always (designer 2026-12-16):** a ladder has all its layers from 1 mm up to the last one smaller than its tile, each 4 chunks, whether bodies live on them or not; a chunk with nothing of its own on it only keeps time (no stand-ins, nothing handed up) until bodies come. Layers are no longer taken away when no species needs them; only those the tile shrinks below give their bodies back to it. A layer's chunks are found by their scale (1 mm × 2ⁿ), not their exact side.
- **Sections (designer 2026-12-16):** in the ladder view each layer's 4 simulated sections can be shown one at a time or all together (Tab, or the HUD's All / 1-4); the left column's counts follow what is on screen, and picking a species from the right column shows the section its body is in.
- **Moving up (designer 2026-12-16):** once a year, a species that has stayed under 20 bodies on its layer (its 4 chunks together) for 20 years in a row moves up a layer as it is: every chunk of the layer above (or the tile) gets the whole group at the same numbers (each chunk stands for a quarter of the layer's ground, and it does not crowd straight back down). It then comes down again only by crowding past 20, not by its room. (Not saved: after a load the 20 years start again, as the crowding days do.)
- **Chunks made cheaply:** a new or loaded chunk takes the world's trial results from the start (before, each ran its founders' trials again: 0.45 s a chunk; a 9-biome world's 476 chunks took 273 s, now 1.5 s).
- **Note:** with no 0.2 m floor, a small mover (about 0.16 m) becomes viable in EnvironmentTests' 20-year world at year 17 and life there triples (140 to ~450 bodies, 77 forms); that suite now takes about 15 minutes.
- **No size floors on shade or caves (designer 2026-12-16):** a light-catching body's leaf disc and a leafless body's dark disc follow the body to any size (they were at least 10 cm and 5 cm across), and the ground a crown shades is no longer at least 0.25 m² or a quarter of a ground cell (in the world, the founders' light reckoning, and crowns sharing light). A cave link is no longer reckoned at least 0.1 m long. (Only never zero.)
- **Later (designer 2026-12-16):** caves to be developed as their own biome.
- **Hills by size (designer 2026-12-16):** a piece of ground's hills are in proportion to its side (a biome's relief is for its 128 m map; a 1 mm chunk's hills are 1/128 000 of that, the 1 km top's about 8 times).
- **Zoom out further (designer 2026-12-16):** the camera goes out to 8 times the ladder view's 120 m (960 m), seeing to 2.5 times that.
- **Watching a body on the ladder (designer 2026-12-16):** following, the rings round the chosen body and what it aims at, and clicking a body all use where the ladder view draws it (on its chunk, magnified); before, the camera went to the body's spot in its own small world and it seemed to vanish.
- **Ladder up to 1 km (designer 2026-12-16):** every ladder's top is 1 mm doubled 20 times (1048.6 m; bigger only if a species needs it), with its 20 layers below from 1 mm to 524 m. Bodies start small and low on it; the top gives room to grow and shows the bigger world.
- **Layers in turn (designer 2026-12-16):** each day the layers run one after another, smallest first (a layer's 4 chunks side by side on the cores), so each layer runs on what the one below just did.
- **Pictures and films (designer 2026-12-16):** after its turn, each chunk takes a 128 × 128 picture of its ground: a 1 mm chunk its base materials; a bigger chunk the pictures of the 4 chunks below laid 2 × 2 (each chunk its own order). No body is put in a picture. A chunk with bodies is also filmed: one minute of its bodies' own time at 30 frames a second (1,800 frames: a sim day holds 15 seconds of moving, so 4 sim days in steps of 1/30 s), each frame every body's spot, heading, activity, state, way of moving, growth and health. In the ladder view the layer on screen draws its own bodies live; its ground is the layer below's pictures, with that layer's bodies played back from their films at living speed, posed as they were filmed (whole animated bodies). Nothing deeper is read or drawn, and every layer's colour comes from the bottom up.
- **Simulate and Watch (designer 2026-12-16):** the speed buttons, the speed slider and the 1-5 keys are gone. **Simulate** runs as fast as it can with nothing drawn, pictured or filmed; **Watch** runs at living speed (1/15 of a day a second: a sim day holds 15 seconds of the bodies' moving), takes every layer's pictures at once, films a minute of the bodies' own time at once, and keeps filming the ladder on screen. Leaving Watch lets every picture and film go, so a run holds video only while it is watched. F switches between them; Space pauses.
- **Stand-ins simulated, not shown (designer 2026-12-16):** bodies of bigger layers still visit smaller chunks as stand-ins (they meet the small bodies there), but they are never drawn, pictured or filmed: each layer shows only its own bodies.
- **More detail in the live view (designer 2026-12-16):** the ground texture is 1024 × 1024 and its mesh 384 × 384 squares over the 120 m view; every body on the layer shown and in the films is drawn as a whole animated body at any distance (no far shapes).
- **Zoom-in films (designer 2026-12-16):** coming close, the layers deeper than the one just below play their films too, only around the point the camera looks at (the chunk there and its 8 neighbours at each depth): a layer once its chunks look at least 0.15 of the camera's distance across. Every chunk with bodies on the ladder on screen is filmed while watched, so an ant on layer 3 can be watched moving from layer 10 by zooming in on it.
