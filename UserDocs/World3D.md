# The 3D world (Phase 17)

> **Phase 21 note (2026-12-07):** shores have beaches, rocky shores and tide pools; reefs are gone (they named a kind of life).

> **Phase 19 note (2026-12-07):** there are no trees any more. Every living thing is a body in one population, run by one engine; a body that stays put and lives on light and soil is just a body whose tissues do that. Where this page talks about trees, read "rooted bodies"; the tree engine, its genomes and its drawing are gone.

Up to Phase 16 the world was one flat-shaded grid of 1 m cells, each with a single height. Phase 17 gives it vertical structure: chunks, surfaces that face any way, cliffs, caves, deep water, layered air, oxygen, and a way for bodies to find a route through all of it.

Test: **Run 3D World Test** (headless only, with `-executeMethod`; removed from the menu 2026-12-07) (`World3DTests`), and **Run Chunk Test** (`ChunkTests`) for step 164.

---

## 164. Chunks

- The world is stored, simulated and saved as square chunks: **`SimSettings.chunkCells`** (32 cells = 32 m by default) a side. The world size is rounded up to whole chunks.
- Each chunk keeps:
  - its own soil (element-major arrays);
  - its trees, carcasses and surface patches;
  - its cave volume and its share of the navigation graph.
- **Saves (version 4)** write a record per chunk: its trees, carcasses and soil. `EvolutionSim.SaveChunk` / `LoadChunk` save or replace one chunk on its own. Versions 1 and 3 still load.
- Generation is still one pass over the whole map. Endless streaming comes with the block scheduler (the biome tiles, Phase 22).

## 165. Surfaces, not just ground

Every place life can live is a **surface patch** (`SurfacePatch`). Each patch has:

- a position and a normal, which make it a floor, wall or ceiling (a wall starts at 60°);
- a kind and a material;
- light and temperature;
- the cell it is in, and the tree that owns it, if any.

| Kind | Where |
|---|---|
| Ground, Cliff | The bottom of every land cell, by its slope. |
| Cliff walls | Vertical faces, one per metre of drop, wherever neighbouring cells differ by more than 1.5 m. |
| SeaFloor | The bed under deep water. |
| WaterSurface | The top of every open-water cell. |
| CaveFloor, CaveWall, CaveCeiling | Inside caves (step 167). |
| Overhang | Cave ceiling near a mouth, where light reaches. |
| Trunk, Branch | On trees, owned by the tree. |

Patches are built per chunk when first asked for (`SimWorld.Patches(chunk)`). Each creature records the patch kind it is on (`Creature.surface`): climbers are on a cliff, swimmers on the water surface, and bodies in caves on a cave floor.

## 166. Cliffs and mountains

`WorldSettings` adds five settings:

| Setting | Effect |
|---|---|
| `cliffs` | Share of the land cut into terraces (flat ledges, one-cell faces). |
| `cliffHeight` | Height of each terrace step. |
| `canyons` | How many winding, flat-floored canyons cut the land. |
| `canyonDepth` | How deep the canyons are. |
| `peaks` | How sharply the highest ground rises. |

- The coast never moves: land is never cut below 0.3 m above the sea.
- The biome presets use these: Arid Basin has mesas and canyons, Frozen Highlands has cliffs and peaks, Tropical Delta stays flat, and Phosphate Plateau has escarpments.
- Slope decides the movement mode (step 163): walk below 30°, climb above it, and fall down drops steeper than 45° that the body can't hold.
- The view draws the relief: one heightmapped mesh per chunk, with water at its true surface height.

## 167. Caves

- Since 2026-12-07, caves are cave systems placed at random over the whole world. Each is of a cave kind picked at random (see the World Editor guide, "Cave kinds"), and each biome sets only its cave chance (`WorldSettings.caves`; painted worlds blend it per cell, `WorldMap.caveChance`). Tunnels and chambers are carved from 3D noise shaped by the kind. They sit under a solid roof, never under open water, and every system has a sloping entrance from the surface (`SimWorld.CaveSites`). Hillsides open more mouths.
- A chunk with cave but no opening still gets a shaft dug from its steepest hillside.
- Light falls to nothing a few metres past a mouth.
- Inside, the temperature stays at the yearly mean.
- Caves are meshed with surface nets, and the ground mesh has a hole at each mouth.
- **How a cave looks from inside** (2026-12-03, `CaveMesh.cs`, `Shaders/Cave.shader`):
  - **Walls:** the mesh is smoothed three times, so walls curve instead of stepping, and then roughened with small bumps along the normals.
  - **Colour:** walls take the colour of the bedrock they are cut from, with bands, streaks and fine grain. They get darker and damper with depth.
  - **Near mouths:** where daylight reaches the floor, it has a green film.
  - **Seams:** each chunk's mesh looks one voxel into its neighbours, so tunnels run on with no seams or holes. Walls around a mouth are drawn where the ground has its hole.
- **Light in caves:** no sun or sky light gets in. A wall is lit only by:
  - daylight from the mouths: the baked cave light at each vertex times the time of day, so a mouth is bright at noon and black at night;
  - the **explorer's lamp:** a warm light around the camera, so the player can look around (**L** toggles it; `EvolutionSimulation.caveLamp`). Creatures get no help from it: what they can see still follows the cave's own light.
  - The underside of the ground (the roof seen from inside) is lit the same way. Creatures in caves are drawn only as bright as the light reaching them.
  - The project uses linear colour, so the "ambient" floor is tiny (0.002): deep in a cave at midday, with the lamp off, the picture is black.
- Checked by `CaveLookTests.Render` (batch mode without `-nographics`; pictures in `SimulationLogs/Caves/`):
  - a deep tunnel at noon is dark without the lamp (brightness 0.02) and lit with it (0.36);
  - just inside a mouth, daylight comes in by day (0.18) and not at night (0.01).
- Queries: `InCave(p)`, `CaveLight(p)` and `TemperatureAt(p, day)`.

## 168–169. Oceans, lakes and rivers

- **Depth.** Every water cell has a bed and a surface, so water is a layer with a top and a bottom.
- **Light zones.** Light fades with depth (e-folding over 8 m), giving bright shallows, a twilight zone and the dark deep.
- **Temperature.** Water drifts towards 4 °C with depth, with a thermocline at about 25 m.
- **Salinity.** The sea is salty and fresh water isn't.
- **Sea floor.** Sand, mud or rock; anything steeper than 25° is bare rock.
- **Currents.**
  - The sea circulates without piling up (about 200 m/day) and runs along the coast more than into it.
  - Lakes stir slowly (about 40 m/day).
  - Rivers flow downhill.
  - Currents carry dissolved nutrients between pools without changing the totals, and carry along any body in deep water that isn't flying.
- **Tides.** Two a day, 1.5 m by default (`tideRange`). Shore cells between the tides are under water at high tide.
- **Shores.** Beaches, rocky shores, tide pools and reefs.

## 170. Air layers

- Air cools with height at 0.98 °C per 100 m.
- (Wind was removed in Phase 18, step 174.)

## 171. Oxygen and breathing

Oxygen is the **11th nutrient** (`Nutrient.Oxygen` = 17; 12 still means the old oxygen, which turns into iron).

- **Where it is.** Values are relative to open air (1):
  - `SimWorld.AirOxygen(p)`: 1 in the open, falling to 0.7 deep in a cave where the air barely moves.
  - `SimWorld.WaterOxygen(cell, depth)`: about a third of air at most, in stirred, lit, cool water near the surface. Still, deep or warm water holds less.
- **Release and use.** Light-catching tissue releases oxygen and every tissue uses it in proportion to its upkeep (1 kg per unit of energy). `oxygenReleased` and `oxygenUsed` keep the world's tally; the air mixes too fast for a forest to change it locally.
- **Breathing.**
  - Bodies take oxygen in through tissue that absorbs it. Lungs and gills are both just that.
  - The tissue's oxygen absorption says how well it breathes. Its new trait **water breathing** (0..1, a gene written only when used) says whether it breathes air or water.
  - Plain skin breathes air at 2× the body's need: enough on land and deep in caves, but not under water.
  - Mutations: "Skin oxygen absorption" and "Skin water breathing" on creatures, and "water breathing" on body-graph tissues.
- **The breath.**
  - The oxygen store holds a short breath that lasts longer for bigger bodies (about half an hour at 12 kg, an hour at 100 kg).
  - An air-breather under water lasts that long. A water-breather on land does too.
- **Suffocation.**
  - When the store is empty, health falls fast and the death cause is **Suffocated**, counted in `suffocated` and shown in the HUD and the long-run report.
- **The brain.**
  - The existing inputs now carry real values: its own oxygen (store fill) and the target's oxygen (could it breathe there).
  - The founder brain heads for breathable places when out of breath.
  - Oxygen is left out of the nine store inputs and the diet factor, so the brain still has 31 inputs.

## 172. Finding the way

- **The navigation graph** (`SimWorld.Nav`, built when first used) has one node per walkable cluster in each 4 × 4 m block:
  - on the ground;
  - on the water;
  - on cave floors.
- **Links.** Each link is tagged with what it needs:
  - **Walk**: gentle slopes and steps.
  - **Climb**: with its angle and rise. Drops it can't hold are falls.
  - **Swim**: water.
- **Paths.**
  - `FindPath` is A\*, with a cost per link supplied by the body.
  - A creature costs each link from its own ability card: walk, climb at that angle or jump the rise, swim, or fly over anything.
  - When the straight way is blocked (a cliff it can't climb, water it can't swim), it follows its own best path, worked out again every 2 days or when its goal moves.
- **Caves.**
  - **Off by default** (`SimSettings.creatureCaves`). With it on, creatures notice cave mouths within 25 m. A mouth is a place target (dark, sheltered, with the cave's steady air and thinner oxygen) that they go to only to warm up or cool down.
  - Why off: in early tests the cave was the warmest spot all winter, with nothing to eat inside, so creatures went in and out hundreds of times instead of eating, and the population died out.
  - **Cave food (2026-12-03, `EvolutionSim.CaveFilm.cs`):** a film of microbes on the lowest cave floor of each cave cell, kept as kg per cell.
    - It grows without light, from rock minerals and from water and dead matter seeping down. It grows logistically toward 0.6 kg per cell, faster under wet ground, and not below freezing.
    - It is mostly water and protein, with a little of each mineral.
    - Creatures in a cave smell it on the floors they can walk to, and walk toward richer patches (the cave places carry its food value). They graze it with a soft-food bite (`Target.film`, `EatFilm`).
    - Checked by `CaveLifeTests`: it can be grazed bare and grows back in the dark, and creatures go in, eat it and come out.
  - **Still off after the food.** 150-year runs, same session (`LongRunTests -caves on|off`):

    | Seed | Creatures, off → on |
    |---|---|
    | 1 | 52.4 → 41.1 |
    | 2 | 23.1 → 23.1 |
    | 3 | 28.7 → 2.0 (died out 7 times: FAIL) |
    | 4 | 38.2 → 38.8 |

    - Creatures went in and out 5,000 to 39,000 times per run, and malnutrition rose (potassium and nitrogen).
    - Offering a mouth only when the cave air was over 4 °C better did not cut the trips, so the cause is elsewhere (still to find).
    - With it off, all four seeds match Phase 17 exactly.
  - From inside a cave, a creature still remembers the trees and water outside and walks out to them.
  - In a cave a creature stands on a cave floor (`Creature.caveY`). It walks the floors a metre at a time (never through rock), more slowly in the dark, and leaves through a mouth.
  - **Light and senses.** It can't see where no light reaches, but hearing, smell and touch still work.
  - **Who meets whom.** Bodies and carcasses on the surface and in a cave never meet: there is rock between them.
  - **Temperature and air.** It feels the cave's year-round temperature and breathes its thinner air.
  - **Trees and water.** In a cave there are no trees and no drinking water, so it has to come out to feed. Offspring are born on the same cave floor, and carcasses lie there.
  - **Saves.** Saves keep whether a creature is in a cave.

## Known limits

- Creatures don't go into caves unless `creatureCaves` is on (see step 172).
- Generation is still one whole-map pass; chunks are saved and loaded one by one, but not streamed.
- Trees anchor only to ground cells, not to cliff faces, cave floors or the sea floor.
- Caves are meshed with surface nets (smooth but blobby). Creatures in caves are drawn on the cave floor, under the ground mesh.
- The navigation graph has no air layer: flying is costed on any link instead.
- Water oxygen is one value per column at mid-depth; there are no dead zones from decay yet.
- The cave film is the only food that grows inside a cave. It is a simple field, ahead of the micro-life fields (step 253).

## Fixed along the way

- **Falls that weren't.** The movement mode was picked for the whole step a body wanted, but a slow body's real step can be shorter. It could then "fall" without leaving the ledge: the fall was counted but did no damage. Now a fall happens only on the step that crosses into the lower cell, and a shorter step stays a walk.
