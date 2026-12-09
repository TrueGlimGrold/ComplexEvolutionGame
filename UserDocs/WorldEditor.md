# World Editor (designer tool)

> **Phase 21 note (2026-12-07):** the starter biomes are biome files shipped with the game (Assets/Resources/StarterBiomes), the same files the World Editor saves and opens; there are no biome rules in code. A biome is ground, water, temperature, rain and sunlight.

> **Phase 20 note (2026-12-07):** cell types have no colour picker. A cell's colour comes from its properties: harder is darker, more nutrients greener, more water bluer, denser redder (the legend is shown under the type's values).

The World Editor is for the designer, not the player. It is its own scene, `Assets/Scenes/WorldEditorScene.unity`, and it is not part of the game's build.

**Opening it:** use **Evolution > Open World Editor** in the Unity menu. It starts Play mode in the scene.

## What you see

Every cell (1 m) is a block at its own height:
- Water sits at its surface.
- Walls drop down to lower neighbours, so cliffs show.
- Caves are drawn as rock faces around the open space.

**The top bar** (2026-12-07) is a row of menus: **File**, **Edit**, **Biome**, **Show**, **Preview**, then **Help** and the interface size (**−** / **+**, shared with the game and the Body Editor). Press a menu to open its row of choices, and again to close it. The side panels each have a **Hide** button and come back from the tab left in their place, so everything fits even at 250%.

**Show** colours the blocks by one value at a time. The bar at the bottom gives the range from blue to red. The values are:
- Materials
- Height
- Hardness
- Nutrient (pick the element)
- Oxygen
- Carbon dioxide
- Temperature
- Rainfall
- Slope

**Cut-away** (in the **Show** menu) hides every row past the slider, so you can look at caves and overhangs from the side.

**Mouse and keys:**

| Input | Does |
|---|---|
| Left button | Uses the current tool |
| Right-drag | Turns the view |
| Middle-drag | Pans |
| Wheel | Zooms |
| Ctrl+Z / Ctrl+Y | Undo / redo (20 steps) |
| `[` and `]` | Change the brush size |

## Tools

| Tool | What it does |
|---|---|
| Select | Click a cell to see all its values in the right panel. Every value there can be typed in. |
| Raise / Lower / Flatten / Smooth | Shape the ground with a soft round brush. Flatten pulls toward the height where the stroke started. |
| Cell type | Paints a ground material onto the surface layer, the bedrock or the water. "(none)" strips the loose layer to bare rock, or drains water. Painted cells take that ground's chemistry. |
| Nutrient | Sets (or multiplies) one element's pool in the brushed cells, in kg per m². |
| Water | Fills to a depth (0 drains), with a chosen water type. |
| Gas | Oxygen or carbon dioxide above each cell, × ordinary air. |
| Climate | Yearly mean temperature or rain (mm a year). A cell's soil water follows from its rain and nearby water; the Select panel shows it. |
| Carve cave / Fill cave | Digs (or fills) a ball of open space at a depth under the pointed cell. Drag to make tunnels. A small depth opens a mouth. Digging just under a ledge or cliff top leaves the rock above hanging over the hollow (an overhang). |

## Cell types

Built-in materials (granite, clay, sea water and so on) are fixed. To change one, use one of these:
- **Make an editable cell type** (right panel: "this cell" or "everywhere");
- **Cell types… > New from a built-in type**.

A designed cell type has these values:
- **Name:** "Suggest" builds one from the values, e.g. "Very hard porous phosphorus-rich rock".
- **Behaves like:** the built-in type it acts as. Its kind (rock, loose deposit, water, ice) decides where it can be painted.
- **Colour.**
- **Hardness, clay = 1, up to 1000:** a log slider, so soft and extreme values are both easy to set. The word beside it reads Crumbly, Soft, Firm, Hard, Very hard, Extremely hard or Diamond-hard. Built-in granite is 6.5. Something a hundred or a thousand times harder than clay is allowed. Digging is slower in harder ground: built-in ground digs as it always has; a designed type digs at (0.5 + base hardness) ÷ (0.5 + its hardness) of its base type's speed, at most 1.5× faster. At 1000 that is about 650 times slower than clay: next to impossible. The Hardness overlay shows it on a log scale, and its legend reads in "× clay".
- **Density.**
- **Porosity.**
- **Drainage.**
- **How well it holds nutrients.**
- **Weathering speed.**
- **Contents:** grams of each element per kg.

Changing a type changes every cell made of it. **Save to library** keeps it in `Biomes/CellTypes/` for other designs.

## Sky and climate (whole biome)

| Setting | What it changes |
|---|---|
| Sunlight (× ordinary) | Scales all light |
| Oxygen and carbon dioxide (× ordinary) | Multiplies the per-cell gases |
| Temperature through the day | Degrees added at midnight, dawn, afternoon and evening, on top of the usual day/night swing. Blended smoothly between those times. |
| Whole-map warmer/colder and wetter/drier | All cells at once |
| Sea level and tide range | The sea |

**How the gases act:**
- **Oxygen:** bodies breathe the air's oxygen times these factors.
- **Carbon dioxide:** light-catching tissue makes more with more of it. It gives ×1 at ordinary air, about ×1.3 at double and ×0.75 at half.

## Cave kinds (2026-12-07)

Kinds of cave are designed apart from biomes, in **Biome ▸ Cave kinds…**. Every world uses them, whatever its biomes.

**How caves are placed:**
- The world is split into squares about 48 m across. Each square may hold one cave system, at a random spot in it.
- Whether it does is a roll against the **cave chance** of the ground there. Each biome has its own cave chance (**Biome ▸ Sky & climate… ▸ Cave chance**). In a painted world the chance blends across region borders like everything else.
- Each cave system is one cave kind, picked at random. Kinds with a higher **How common** are picked more often.
- Every cave system meets the surface. It has an entrance: a short drop from the ground part-way out from its middle, then a sloping passage down to a room under its middle. Where the roof thins on steep slopes, there are more mouths.
- Nothing is carved under open water.

**A cave kind's settings:**

| Setting | What it does |
|---|---|
| Name | What it is called (also its file name) |
| How common | How often it is picked, compared to the other kinds (0 = never) |
| Spread (m) | How far one cave system reaches across |
| Reaches down (m) | How deep under the ground it goes |
| Tunnel width × | How wide its tunnels are, compared to the usual (about 2 m) |
| Bends every (m) | Short = twisty tunnels, long = straight runs |
| Chambers | 0 = only tunnels, 1 = mostly open chambers |
| Tall ÷ wide | Below 1: flat galleries; above 1: tall rifts |

**The window:** pick a kind from the row of names, or **+ New kind** (a copy of the one shown). Then:
- **Save kind** writes it to the library.
- **Preview it here** shows a copy of the current biome with only that kind of cave (at least 0.7 cave chance, so there are enough to see). Turn **Show ▸ Caves** on and use the cut-away to look inside. **Preview ▸ Back to the design** returns.
- **Delete kind** removes it. The last kind can't be deleted.

**Library:** the kinds are kept as JSON files in the project's `Caves` folder (in a build, the player's data folder). The first time, it is filled with three built-in kinds: Winding tunnels, Wide chambers and Deep rifts. A new world takes the kinds as they are when it starts and keeps them in its save, so later edits don't change a saved world.

Carving caves by hand (**Carve cave** / **Fill cave**) still shapes the design itself. Worlds made from the design use the cave kinds instead.

## Saving

- **Save design** keeps the exact map, cell for cell, in `Biomes/Designs/<name>.design.json`. **Open design…** reopens it. This covers heights, materials, designed types, pools, gases, climate and caves.
- **Save as biome…** also saves a biome in `Biomes/`. You can pick it in the world setup like any other biome.

Worlds made from a designed biome do not copy the design. They have **the same kinds of things in a new layout**:
- **Heights:** the same spread, from the design's height quantiles, laid out as new terrain.
- **Sea and fresh water:** about the same share of each.
- **Kinds of ground:** each kind of cell (its bedrock, surface and water together) keeps about its share of the land. The world places it in patches, low or high and flat or steep as it was in the design.
- **Per kind:** each kind keeps its nutrient pools, gases and surface depth.
- **Caves:** a cave chance that gives about as much cave as the design has. Or set it yourself in **Sky & climate…**: untick "As much as the caves carved here" and set **Cave chance** (0 = no caves, 1 = a cave system at every place one could be). The caves themselves are of the cave kinds (below), not copied from the design.
- **Sky and climate:** the design's settings.

**Preview a copy of this biome** shows such a world, with **Another copy** for another seed. It cannot be edited.

Ordinary (non-designed) biomes are generated exactly as before.

## Files

| File | Holds |
|---|---|
| `Scripts/World/CellTypes.cs` | Cell type definitions, the library and name suggestions |
| `Scripts/World/BiomeDesign.cs` | The saved design and the cave voxel grid |
| `Scripts/World/CaveKind.cs` | Cave kinds and their library (`Caves` folder) |
| `Scripts/Evolution/Caves.cs` | Where cave systems go and how each kind is carved (shared with the game) |
| `Scripts/World/BiomeMakeup.cs` | What a design is made of, and how the generator rebuilds that in a new layout |
| `Scripts/WorldEditor/WorldEditSession.cs` | All editing operations, undo and saving (no UI) |
| `Scripts/WorldEditor/WorldEditorView.cs` | Meshes, overlays, cut-away and picking |
| `Scripts/WorldEditor/WorldEditor.cs` and `WorldEditor.UI.cs` | The scene component and its panels |
| `Shaders/EditorCells.shader` | The block material |
| `Editor/WorldEditorSetup.cs` | Menu items that build and open the scene |
| `Editor/WorldEditorTests.cs` | Run World Editor Test (headless) |
