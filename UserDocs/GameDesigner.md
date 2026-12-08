# Game designer (designer tool 3)

> **Phase 19 note (2026-12-07):** there are no trees any more. Every living thing is a body in one population, run by one engine; a body that stays put and lives on light and soil is just a body whose tissues do that. Where this page talks about trees, read "rooted bodies"; the tree engine, its genomes and its drawing are gone.

Designer tool 3 is part of the game itself. It joins the World Editor ([WorldEditor.md](WorldEditor.md)) and the Body Editor ([BodyEditor.md](BodyEditor.md)) to running worlds. It covers five things:
1. exact bodies;
2. painted worlds;
3. the free camera and the family tree;
4. bodies from the Body Editor;
5. whole games: saving and simulating ahead.

## From nothing to your creatures in your biome

All of this is in the Unity editor, from the **Evolution** menu.

1. **Make the biome:** **Evolution > Open World Editor**. Shape the land, then **Save as biome…** and give it a name. (Stop Play mode when done.)
2. **Make the creature:** **Evolution > Open Body Editor**. Draw its body, run the trials and watch them, then **Save** it with a name.
3. **Play:** **Evolution > Open Game**. Then **New world**:
   - **Biome:** click your biome's name, or switch on **Paint regions** to paint it next to others.
   - **Starting creature:** **Saved body**, then your creature, so the world starts with it.
   - Optionally switch on **Exact bodies**, so every creature lives on its full designed body.
   - **Start**.
4. **Adding more creatures to a running world:** **Designer > Creature > Bodies from the Body Editor**. Pick one, choose how many, **Bring in…**, then click on the ground. Each starts its own family tree.

## 1. Exact bodies

**Where:** setup screen > Starting species > **Exact bodies**. It is off by default; see "Balance" below.

With it on, every creature lives on its exact body: the same sections, joints and tissues the Body Editor shows.
- **Movement:** speed and the cost of moving come from the body's own ability trials (walking, running, swimming, flying and so on), not from a gait race.
- **Mutation:** a child's body changes section by section, for example a section grows longer or thicker, a tissue ring changes, or a section is added or lost.
- **Saving:** a save keeps every body whole, as a body seed string (`EVO-B1:…`).
- **Drawing:** each body is drawn as it is, with every section in its outer tissue's colour, tinted by its species colour. It is posed by its own trial clips: walking, running, swimming, flapping, gliding, climbing or attacking. A creature that is standing still keeps its designed pose. Starving creatures look pale and creatures in caves look dark, as with the other creatures.

A founder with the default body behaves the same with exact bodies on or off. Its speed, cost of moving, mass, upkeep and lifespan were matched to the classic model.

**Seed strings:** "Copy seed string" on an exact creature gives a body seed string. Pasting it in the designer, or using it to start a world, gives back exactly that body.

## 2. Painted worlds

**Where:** setup screen > World > Generated land > **Paint regions**.

1. Choose a biome with the biome buttons. While painting, they choose the brush.
2. Click or drag over the 8 × 8 map. North is at the top.
3. Each region gets the same kinds of land as its biome (heights, rock, soil, water, climate, caves), laid out anew.

**How borders work:**
- **Border width** sets how many cells neighbouring biomes blend over. Heights, temperature, rain, soil water and the air blend smoothly.
- Ground, water and nutrients come from whichever biome leads at each cell.
- Borders wander along a noisy line, so they never look ruled.

**Fill all with the brush** paints the whole map. A map painted with one biome is the same as choosing that biome.

The same paint and seed always make the same world.

## 3. Free camera and the family tree

**Camera:**

| Input | Does |
|---|---|
| W A S D or arrow keys | glide across the land; the view follows hills and valleys |
| Shift | faster |
| Q / E | lower / raise the view |
| V | fly: the mouse looks around and W A S D moves where you look; the scroll wheel sets the flying speed |
| Mouse drag, scroll | orbit and zoom, as before |

- **Limits:** the camera stays inside the world and above the ground, except in a cave, where you can fly through the tunnels. The **L** lamp lights them.
- **Zoom:** on a big world you can zoom out far enough to see all of it.
- **Following:** moving with the keys, or flying, stops following the selected creature.

**Family tree** (the species tree button):
- Every family comes from one ancestor, marked ◆. A body brought in from the Body Editor starts a family of its own; a line separates the families.
- **Living lines** (the default) shows the living species and all their ancestors back to the root. Dead side branches are hidden, and their number is shown. **Everything** shows every species that ever lived.
- **Living species** are drawn in their colour; the thicker the bar, the more are alive. **Dead species** are thin and grey.

Click a species to see:
- where it split off and when;
- how many are alive, and how many were born in all;
- its type's body.

Then:
- **Show me one** selects one of its creatures and follows it.
- **Copy seed string** copies its type.
- **Edit as a new branch…** opens the Body Editor (see below).

## 4. Bodies from the Body Editor

**Bringing a body in:** Designer > Creature > **Bodies from the Body Editor**.
1. Pick a saved body.
2. Choose how many.
3. Click **Bring in…**, then click on the ground.

The body lives exactly as designed and starts its own family tree. This holds even when it matches a species that is already alive. A saved body can also be a new world's founder: setup screen > Starting creature > **Saved body**.

**Editing a creature as a new branch:** in a creature's inspector, click **Edit body in the Body Editor (a new branch)…**. The family tree has the same button.
1. The game saves itself, as `_branch edit`, and opens the Body Editor on a copy of the creature's body.
2. Edit the body with all the usual tools and trials. The banner at the top sets how many to release.
3. **Release as a new branch** goes back to the world and puts the edited body where the creature was. It is a new species that splits off the creature's species, and it lives on its exact body. The camera follows it.
4. **Back without changes** returns to the world as it was.

A body that can't make a creature can't be released: the Body Editor says why.

## 5. Whole games

**Saving:** a save keeps everything a game needs. Since save version 5, that includes the settings of every biome its world was built from, including painted regions. A saved game therefore loads the same world even if a biome file is changed or deleted later. A new world always uses the biome files as they are now. Older saves still load.

**Simulate ahead** (left panel, under the speed buttons):
- Choose 10, 50, 100 or 500 years. The game runs at full speed with nothing drawn, shows its progress, then pauses when it reaches that year.
- **Stop here** stops early. Turning **Max** off also stops it.

**From the load screen:**
1. Choose a number of years.
2. Click a save's **+years** button.

The game loads, simulates that many years ahead, and saves back under the same name.

**From the command line:**

```
"Complex Evolution.exe" -simulate <save name> <years> -logFile log.txt
```

This loads the save, simulates it with nobody watching, saves it back and quits. The log ends with a line like this:

```
[Simulate] VERDICT DONE: done; year 412.0, 803 trees, 96 creatures, 7 species alive, saved as "<save name>".
```

Exit code 0 means it got there. Exit code 1 means it stopped: the forest died, or there was no save with that name.

## Tests

| Test | Checks |
|---|---|
| `ExactBodyTests.Run` | the default body's numbers match the classic model; exact children mutate; saving keeps bodies |
| `ExactBodyTests.Render` | pictures of exact bodies in the game (SimulationLogs/ExactBodies) |
| `RegionWorldTests.Run` | two biomes keep their climates; the border has no cliff; the same paint gives the same world; one biome gives the plain world; life runs; saves keep painted worlds; a save loads the same world with its biome files gone |
| `BranchTests.Run` | an edited creature comes back as a new branch where it was; a body brought in starts its own family; body seed strings round-trip; families survive saving |

## Balance (150-year runs, 2026-12-03)

The same four seeds were run with exact bodies off and on, in the same session:

| Seed | Off: mean trees / creatures | On: mean trees / creatures |
|---|---|---|
| 1 | 268 / 52.4, PASS | 330 / 48.8, PASS |
| 2 | 119 / 23.1, PASS | 161 / 17.0, PASS |
| 3 | 286 / 28.7, PASS | 364 / 4.1, **FAIL** (creatures died out 6 times) |
| 4 | 93 / 38.2, PASS | 207 / 48.4, PASS |

With exact bodies on, three seeds pass, but seed 3 collapses. **Exact bodies therefore stay off by default** until that is understood. Turn them on in the setup screen to play with them.

Small groups released from the Body Editor (3 to 5 creatures) can die out within a few years. Release more of them for a better chance.
