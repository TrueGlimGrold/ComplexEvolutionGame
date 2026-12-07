# Player experience (Phase 11)

The game now starts at a main menu. From there you set up a world, watch and inspect it, design your own creatures and trees, and save whole worlds.

## Main menu (step 109)

Pressing Play in the Evolution scene opens the main menu. It has these buttons:

- **New world:** opens the world setup screen.
- **Load world:** lists your saved worlds, with their year, number of trees, creatures and species, and when they were saved. Each has **Load** and **Delete** (press Delete twice to confirm).
- **Continue (autosave):** loads the latest autosave, if there is one.
- **Quit:** stops play mode in the editor, or closes the game in a build.

In a running world, the **Menu** button goes back to the main menu. The world is dropped, so save it first if you want to keep it.

To skip the menu (as before), turn off **Show Main Menu** on the **Evolution Simulation** component.

## World setup (step 110)

**World:**

- **Seed:**
  - a number, or any word;
  - empty or **Random** gives a different world every time;
  - the same seed and settings always make the same world.
- **Size:** 64, 128, 256 or 512 m. Room for trees and creatures grows with the area (700 trees and 120 creatures at 64 m).
- **Generated land** and **Biome:** the default temperate land or any saved biome.

**Climate:**

- latitude (how strong the seasons are) and season swing;
- **Warmer / colder:** degrees added everywhere;
- **Rain:** a multiplier on the water the ground gets;
- **Sunlight:** a multiplier on the light.

**Starting trees:** how many lines, trees per line, how different the lines start, and the seed mutation chance.

**Starting species (creatures):**

- creatures on or off;
- the year they arrive and how many;
- the baby mutation chance;
- one parent (reproduction is asexual since Phase 16);
- **Starting creature:** the default worm, a creature from a seed string, or the one you made in the designer (**Use as founder of new worlds**).

**Start** builds the world.

## Time controls (step 111)

| Button | Key | Speed |
|---|---|---|
| ❚❚ / ▶ | Space | pause / play |
| Watch | 1 | 0.05 days per second: slow enough to see creatures walk |
| 1× | 2 | 1 simulated day per real second |
| 10× | 3 | 10 days per second |
| 100× | 4 | 100 days per second |
| 1000× | 5 | 1,000 days per second (about 3 years) |
| Max | F | fast-forward: nothing is drawn, as fast as the computer can go |

The speed line shows the set speed and, at high speeds, how fast it really runs (a big world can't always keep up).

## Inspecting (step 112)

Click a creature or a tree. The panel on the right has five tabs:

| Tab | Creature | Tree |
|---|---|---|
| **Overview** | what it is doing, health, energy, diet, nutrients, senses, brain (as before) | light, water, income, size, soil, materials (as before) |
| **Body** | segments, joints, every layer and its mass, limbs, weapons, organs, mouth, genome size | height, crown, roots, trunk, each layer's mass, shape genes |
| **Trials** | its gait race (all 10 walks as bars, the winner highlighted, its race history), its attack trial (every attack), what kills it, its looking trial (sight, hearing, smell) | trees have no joints, so no race: their measured strength, buckling height, frost and poison resistance |
| **Family** | species, mother and father, its partner, living children and brothers and sisters (each with **Select**), its form's ancestry | line, parent tree, its living seedlings (**Select**), variant ancestry |
| **History** | its diary: born (to whom), arrived, placed, mated, gave birth (how many, which father), fled from, hunted, chased off, gave way, fought, won, died (of what) | when it sprouted and reached each stage, how often it made seeds, how much grazers took, recent damage |

- **Diary entries:** a creature keeps its last 40. Repeats in a row are merged (for example "fled from #45 ×3").
- **Buttons on every inspector:**
  - **Copy seed string** (see below);
  - **Edit in designer**;
  - **Follow**.
- **Bookkeeping only:** family and history never feed back into the simulation, so recording them doesn't change any run.

## Free camera (designer tool 3)

- **W A S D** or the **arrow keys** glide over the land (Shift: faster); **Q / E** lower and raise the view.
- **V** flies: the mouse looks around, W A S D moves where you look, and the scroll wheel sets the speed. You can fly into caves (L turns the lamp on and off).
- Moving with the keys stops following. See [GameDesigner.md](GameDesigner.md) for painted worlds, exact bodies, the family tree browser, bodies from the Body Editor and simulating a game ahead.

## Follow camera (step 113)

- **Starting it:** **Follow** in the inspector, or the **C** key.
- **What it does:** the camera keeps the selected creature or tree in the middle and first moves in close enough to see it. Scrolling stops the automatic zoom.
- **From behind:** this switch turns the camera with the creature, so you look where it is going. **Keep angle** leaves the camera's angle alone.

## Graphs (step 114)

The **Graphs** button opens four graphs. All of them are recorded at the end of every simulated year:

- **Species:** how many creatures each species has. Each species has a line in its colour, from the year it appeared to its extinction.
- **Tree lines:** how many trees each line has.
- **Creature traits:** the average over all living creatures of the trait you pick:
  - body mass, length, walking speed;
  - sight and hearing range;
  - aggression, fear, brain neurons;
  - limb parts, weapons;
  - litter size, birth size, lifespan;
  - camouflage, skin toxin.
- **Tree traits:** the average adult height, crown radius, root reach, wood density, leaf light absorption, seed dispersal, thorns, leaf toxin, and how long adulthood lasts.

The history is saved with the world.

## God tools (step 116): removed

The god tools (climate panel, carcass drop, wildfire, meteor, great storm, drought, cold snap, heat wave, cull, plague) were removed in Phase 18 (step 178). The climate is set in the world setup screen. Old saves still load; their god-tool record is ignored.

## Designer (step 115)

The **Designer** button has two tabs.

### Creature

1. **Start from:** the founder, the selected creature, or the default worm.
2. **Change the body with sliders:**
   - length and thickness;
   - joints (1–4) and how far they bend;
   - gut and muscle share;
   - leg pairs (0–4), leg length, parts and claws;
   - spike pairs and a horn, with their length and sharpness;
   - eyes, nose, heart, mouth;
   - camouflage, skin toxin;
   - bone, cartilage, fat and chitin layers;
   - birth size.

   Mass, cost, upkeep, lifespan and all body parts update at once.
3. **Run its trials:** the same gait race (10 walks, 10 s of physics), attack trial and looking trial every new form gets. They run a few milliseconds a frame, with a progress bar, then show:
   - every walk's distance and the winner's speed in m/day;
   - its best attack;
   - its senses.
4. **Place N in the world…:** click on the ground.
   - The creatures appear around that spot, skipping water.
   - A new form joins the population (and a species, new or existing).
   - Without trials, its gait race and attack trial queue in the background, and it walks like the founder until they finish.
   - Placing creatures before the first ones arrive counts as their arrival.
   - In a world without creatures, your design becomes the founder.

Other buttons:

- **Copy seed string:** copies the design as a seed string.
- **Use as founder of new worlds:** the setup screen's **Designed** choice will start with this creature.

### Tree

1. **Start from:** the starting tree or the selected tree.
2. **Change it:**
   - height, trunk radius, branches (count, angle, length);
   - leaf clumps and foliage density;
   - roots (count, length, depth);
   - seed dispersal, thorns and leaf toxin.
3. **Read the measurements:** the panel shows the tree as an adult: height, buckling height, crown, roots, mass, cost, upkeep, water need, and how long adulthood lasts. Trees have no joints, so these measurements are their trial.
4. **Plant N as a new line…:** click on the ground. The trees start a new tree line that evolves like the others.

## Saving and loading whole worlds (step 117)

- **Saving:** type a name next to **World name** and press **Save**.
- **What a save keeps:**
  - the soil, every tree and creature (as Phase 2 genomes plus their state) and carcasses;
  - the species and the family tree;
  - the climate;
  - the graphs' history, the camera view and the speed;
  - every creature's parents and birthday, and the trees' stage dates.
- **Not kept:**
  - creatures' diaries (they start again after loading);
  - half-finished targets;
  - the random number stream, so a loaded world doesn't repeat the original run exactly (as before).
- **Shortcuts:**
  - **F5:** quick save (to "quicksave");
  - **F9:** quick load;
  - **Autosave Years** (25) on the component writes "autosave" every so often, and the main menu's **Continue** loads it.
- **Safe writing:** the save goes to a temporary file first, so a crash mid-save never destroys the previous one.
- **Files:** saves are in the project's `Saves` folder. Each has a small `.info` file next to it, which the load list reads.

## Seed strings (step 118)

A seed string is one creature or tree as a line of text. You can copy it, paste it into a chat, and import it into any world.

- **What they look like (shorter since 2026-12-07):** `EVO-C2:` (creatures), `EVO-T2:` (trees) or `EVO-B2:` (bodies) followed by the packed genes. The length depends on how far the body has changed from the built-in one it started from:
  - an unchanged built-in body: about 14 characters;
  - a creature after 20–60 mutations: about 230–340 characters;
  - a big exact body after 20–60 mutations: about 620–980 characters.
- **What's inside:** only the genes that differ from the built-in organism (which every copy of the game has). Changed numbers are rounded to within 1.5% (whole numbers stay exact), which is what makes the strings short. If rounding would break a body, that body is written exactly instead. The text is compressed.
- **Nearly the same genes:** importing gives back the same body, with each number within 1.5%. Small changes, saved one after another, each give a new string; they are not lost to the rounding because each string is rounded from the exact body.
- **Saves are exact:** a saved world keeps every body exactly (as `EVO-B1` text inside the save), so nothing drifts from saving and loading.
- **Old strings:** `EVO-C1`, `EVO-T1` and `EVO-B1` strings still import, exactly.
- **Copying one:** **Copy seed string** in an inspector or in the designer.
- **Importing one:** paste it into the designer's **Seed string** box and press **Import**, then place it. You can also choose **From a seed string** as the starting creature of a new world.
- **Bad strings:** a broken or cut-off string is refused with a reason.

## Checks

**Run Player Experience Test** (headless only, with `-executeMethod`; removed from the menu 2026-12-07) (headless: `-executeMethod Evolution.EditorTools.PlayerTests.Run`):

- seed strings for creatures and trees, broken strings refused;
- the designer's body runs its gait race and attack trial and can be placed (with and without trials);
- a designed tree line can be planted;
- babies know their mother, and diaries are recorded;
- graphs are recorded every year;
- a saved world comes back with its history, view and family data, and delete works.

The menus and panels themselves are on-screen code and were not drawn in the headless checks: try them in the editor.
