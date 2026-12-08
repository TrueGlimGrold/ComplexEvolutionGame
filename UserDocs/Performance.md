# Performance and scale (Phase 10)

> **Phase 19 note (2026-12-07):** there are no trees any more. Every living thing is a body in one population, run by one engine; a body that stays put and lives on light and soil is just a body whose tissues do that. Where this page talks about trees, read "rooted bodies"; the tree engine, its genomes and its drawing are gone.

The simulation and the drawing were made faster, so much bigger worlds can run: 10,000 creatures and 20,000 trees on a 512 × 512 m world. Every speed-up can be switched off in the settings (**Performance** header). The checks below show that each one gives the same simulation as the plain code.

## Spatial grid (step 99)

- **The problem:** to find food, threats, mates or a crowded tree, every creature used to look at every tree, creature, fruit pile and carcass in the world.
- **The fix:** the world is now divided into square buckets (**Spatial Grid Cell**, 8 m). A search only looks in the buckets near the creature.
  - Trees, fruit and carcasses: the grid is rebuilt only after the list changes.
  - Creatures: the grid is rebuilt once per update. The search area is widened by the furthest anyone can move during the update. Babies born during the update are always included.
- **Same results:** candidates are visited in the same order as the old search. Where only the best one counts, a tie goes to the earlier one in the list, as before. The check runs 40 days with and without the grid and gets the **same numbers to the last digit**.
- **Setting:** **Spatial Grid** (on).

## Measuring (steps 100 and 108)

**Run Performance Test (1,000 creatures)** (headless only, with `-executeMethod`; removed from the menu 2026-12-07) and **Run Stress Test (10,000 creatures, 20,000 trees)** (headless only, with `-executeMethod`; removed from the menu 2026-12-07):

- **Setup:** the test builds a big generated world, plants trees at random and drops in creatures of different ages.
- **Output:** it times 30 simulated days, split into parts (creature decisions, looking around, food search, mate search, light, water, nutrients, soil...).
- **Command line:** `-executeMethod Evolution.EditorTools.PerfTests.Run -creatures 1000 -trees 5000 -cells 256 -days 30`.
  - Add `-grid off`, `-jobs off`, `-sense off` or `-chunks 1` to compare.
- **Drawing:** `PerfTests.Render` (needs graphics, so no `-nographics`) times real frames from a camera. (Its screenshots were removed 2026-12-07.)

### Results

Measured on this computer (RTX 4070 Laptop GPU), in the editor. Each "day" includes a tree tick every 10 days. These timings vary by 10–20% from run to run.

| World | Plain code (Phase 9) | Grid only | Everything on |
|---|---|---|---|
| 1,000 creatures, 5,000 trees, 256 m | 132 ms per day (worst day 474 ms) | 37 ms per day | **18 ms per day** (worst day 49 ms) |
| 10,000 creatures, 20,000 trees, 512 m | too slow to measure fully | 260–280 ms per day (worst 820–950 ms) | **150–170 ms per day** (worst about 400 ms) |

Where the time goes now (10,000 creatures, everything on, per simulated day):

| Part | ms per day |
|---|---|
| Creature updates (all) | about 130 |
| … looking around (threats, prey, kin) | about 45 |
| … food search | about 13 |
| … mate search | about 6 |
| Sense job (Burst, all cores) | about 11 |
| Background physics trials | about 9 |
| Tree tick (every 10 days; per day) | about 9 (90 ms per tick, was 470) |

### Drawing (10,000 creatures, 20,000 trees)

| View | Frame time | What is drawn |
|---|---|---|
| Overview of the whole world | about 30–40 ms | 19,000 simple trees in 38 draw calls; 9,700 creatures as dots |
| Close to the ground | about 15–25 ms | 400 full trees, 7,200 simple ones, 34 animated creatures, 3,800 dots |

These frame times include about 9 ms the test spends reading the picture back. Shadows are the biggest cost of drawing.

### What "playable" means here

- **Drawing:** the frame rate stays playable (about 30 frames per second over the whole world, 60 near the ground).
- **Simulation:** at that size, one simulated day takes about 160 ms. The simulation never takes more than **Frame Budget Ms** (25 ms) per frame, so the frame rate stays smooth, but the world runs at about 5–9 days per second rather than a year per second.
- **Fast-forward:** gets about 6 days per second at this size (a year in about a minute).
- **Default world:** at the default size (64 m, about 700 trees, 120 creatures), the simulation is many times faster than real time.

## Struct-of-arrays data and Burst jobs (steps 101–103)

Unity's Burst compiler and job system (packages `com.unity.burst`, `com.unity.collections` and `com.unity.mathematics`, the versions that come with the editor) now run the heaviest number crunching on all CPU cores.

- **The data:** each tree tick copies the trees' numbers into flat arrays (struct-of-arrays):
  - canopy and root cells as one long list with start offsets;
  - canopy heights, light absorption, water capacity, nutrient needs and root uptake;
  - the soil pools.

  Each creature update does the same for positions and the per-form sense and body numbers.
- **Tree jobs** (setting **Use Jobs**):
  - **Light:** canopy entries are sorted by cell; then all cores work one cell at a time, tallest crown first; then all cores add up each tree's shares in cell order (exactly like the plain code).
  - **Water:** roots share each cell's water by demand.
  - **Nutrients:** one core per nutrient (they use separate soil pools). Trees claim, take and drop litter in the same order as the plain code.
  - **Soil:** weathering and wash-out of every pool, on all cores.
  - **Stays plain C#:** ageing, damage causes, growing up and reproduction (they use the random generator). This takes about 1 ms for 20,000 trees.
- **Creature sense job** (setting **Sense Job**):
  - **What it does:** before the creatures move, one Burst job works out, for every creature, the short list of others it could possibly notice during this update. It allows for the senses' ranges and how far both could move, and ignores which way it faces and how loud the other is.
  - **How it's used:** looking around and finding a mate then do the exact checks on that list only, instead of on everyone in the nearby buckets.
  - **Same results:** it never drops anyone the exact check would accept, so the results are exactly the same.
- **What is not in jobs:** each creature's decisions, eating, fighting, breeding and moving still run as plain C#, one creature after another. They change shared things (trees being eaten, carcasses, partners, the random generator) in a fixed order, so moving them into parallel jobs would change the simulation and needs a deeper rewrite. They are now the main cost at 10,000 creatures (see the table above).
- **Smaller savings:**
  - fight odds between two forms are cached (they only depend on the two forms' bodies and attack trial results);
  - the kin check, nutrient lookups and fruit and carcass checks no longer search lists.
- **Same results:** the check runs 40 days with and without the tree jobs and gets the same forest (tree count, total energy and soil agree to about 9 digits).

## Level of detail and GPU instancing (steps 104–105)

There are no longer GameObjects per tree, and only creatures near the camera have rigs.

| | Near the camera | Further away | Out of view or beyond **Draw Distance** |
|---|---|---|---|
| **Trees** (within **Tree Detail Distance**, 90 m) | full meshes, one draw call per variant, stage and layer for up to 1,023 trees | one shared low-poly trunk and crown, stretched to each tree's height, trunk and crown | not drawn |
| **Creatures** (within **Creature Detail Distance**, 50 m) | animated rigs, as before | a low-poly ellipsoid the size and colour of its body, turned its way, in one draw call per 1,023 creatures | not drawn |

- **Tints:** each instance keeps its own colour: autumn colours for elders (leaves no longer carry their line's colour, 2026-12-07), paler when sick or starving, darker bark for denser wood. The tree shader (`Shaders/TreeLayer.shader`) now reads its colour per instance.
- **Shadows:** simple trees only cast shadows within 1.5 × the detail distance, and distant creatures cast none (shadows were the biggest drawing cost).
- **When lists are rebuilt:**
  - tree lists: when the trees change or the camera moves;
  - creature lists: every frame.
- **Settings:** the distances are on the **Evolution Simulation** component (**Drawing and speed**).
- **HUD:** the controls show how many trees are drawn full and simple, how many draw calls, and how many creatures are animated.

## Bigger worlds and soil chunks (step 106)

- **Bigger worlds:** **World Cells** now goes up to 1,024 (a 1 km world) and **Max Creatures** up to 20,000.
- **Soil chunks:** the soil is cut into square chunks (**Soil Chunk Cells**, 32).
  - **Active chunk** (any roots or crown in it): steps every tree tick.
  - **Idle chunk:** steps only every **Idle Chunk Interval** ticks (8), all its waiting time at once. Weathering and wash-out have an exact formula, so this gives the same pools.
  - **Never stale:** anything that reads, takes from or adds to an idle chunk (a carcass rotting there, a seed sprouting) first brings that chunk up to date, and saving brings every chunk up to date.
  - **Same results:** the check runs 120 days with 9 of 25 chunks idle and gets the same soil and forest.
- **What still ticks everywhere:** trees and creatures always tick at full rate wherever they are (they are what makes a chunk active). A truly empty area costs only its idle soil.

## Fast-forward (step 107)

- **Starting it:** the **Max** button next to the speed buttons, or the **F** key.
- **What it does:** nothing of the world is drawn. The simulation runs whole days for **Fast Forward Budget Ms** (250 ms) per frame, so the HUD still updates about 4 times a second.
- **Readout:** the speed line shows years and days per second.
- **Stopping it:** press **Max** or **F** again, or pick any speed.

## Checks

**Run Performance Check (grid, jobs, chunks)** (headless only, with `-executeMethod`; removed from the menu 2026-12-07):

- **Grid queries:** match a brute-force search, including points outside the world's edge, in list order.
- **Spatial grid:** gives exactly the same 40 days. The test world has 400 creatures (a quarter of them a bigger, unrelated form, so there are flights and chase-offs) and 2,500 trees.
- **Sense job:** gives exactly the same 40 days.
- **Tree jobs:** give the same forest and soil to rounding.
- **Soil chunks:** with trees on only 40% of the world, idle soil chunks give the same soil and forest over 120 days.

## How to try a big world

1. On the **Evolution Simulation** component, set:
   - **World Cells** (e.g. 512);
   - **Max Trees** (e.g. 25,000);
   - **Max Creatures** (e.g. 12,000);
   - **Initial Creatures** (up to 50; more come from breeding).
2. Keep **Spatial Grid**, **Use Jobs** and **Sense Job** on.
3. Use **Max** (fast-forward) to let the forest grow, then watch at a slow speed.

## Balance check: 150-year runs

The four test worlds were run for 150 years with everything on (the defaults):

| Seed | Result compared with Phase 9 |
|---|---|
| 2, 3, 4 | exactly the same (creatures, trees, matings, species) |
| 1 | 492 trees instead of 465, 14,201 matings instead of 14,206, still 120 creatures and one species |

The tree jobs round very slightly differently, and over 150 years that can change which tree wins a close contest. So a run can drift from the plain code's, as seed 1 did, without anything working differently.
