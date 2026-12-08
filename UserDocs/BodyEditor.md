# Body Editor (designer tool 2)

> **Phase 20 note (2026-12-07):** the organ and extras tools are gone (mouth, eyes, nose, heart, brain, thorns, poison, camouflage). Eating and seeing are tissue traits: **Takes in (intake)** and **Sees (light sense)** in the tissue panel. The only section setting left is how far offspring are put down. Colours come from properties; there are no colour controls.

The Body Editor lets the designer build any body by hand, then run it through every ability trial the game runs. It is for the designer, not the player.

- **Scene:** `Assets/Scenes/BodyEditorScene.unity`. It is not part of the game's build.
- **To open it:** use **Evolution > Open Body Editor**. This starts Play mode in the scene.

**The top bar** (2026-12-07) is a row of menus: **File** (New, Open, Save, Save as), **Edit** (Undo, Redo, Tissues…, Left/right symmetry), **View** (Cut-away, Frame), then **Help** and the interface size (**−** / **+**, shared with the game and the World Editor). Press a menu to open its choices and again to close it. Each side panel has a **Hide** button and comes back from its tab, so everything fits even at 250%.

A designed body is the game's own body model, a `BodyGraph`. That means what you build is exactly what the trials, and later the simulation, use.

## Sections

A body is a tree of **sections**. Each section is a line from a point on its parent to its own end point, made into one of three shapes around that line:
- a **tube**, which can taper, and can be flattened into a wing or fin;
- a **ball**;
- a **cone**, such as a spike or claw.

| Tool | What it does |
|---|---|
| **Select** | Click a section to edit it on the right. **Delete** removes it and everything growing from it. |
| **Draw section** | Press on a section where the new one should grow, drag out to its end, and let go. It starts with its parent's tissue rings and no joint. Pick tube, ball or cone first. |
| **Move ends** | Drag the selected section's **base** (blue) or **tip** (yellow). The base slides along the parent. Everything growing from the tip comes along. Ends move in the plane facing you, so turn the view to move them in depth. |
| **Split (add joint)** | Click a section where it should bend. It is cut in two there, with a joint between the halves. |

**Left/right symmetry** (on by default) mirrors your work across the middle line:
- A section drawn off the middle gets a mirror twin.
- Every edit to one twin (ends, shape, joint, rings) changes the other.

**Mirror copy** copies a one-sided limb to the other side.

## Joints

A section can bend where it meets its parent. The joint marker shows at its base, coloured by kind:

| Joint | How it bends | Marker colour |
|---|---|---|
| **Hinge** | One way, about one axis (side, up or front) | Blue |
| **Ball** | Any way | Pink |
| **Flexible** | A little, anywhere | Green |
| **Fused** | Doesn't bend (no joint) | No marker |

The joint panel shows two things:
- **How far it really bends:** its rings must stretch to bend, so a thick stiff ring holds it back.
- **How hard it pulls:** a joint only moves if a ring of **muscle**, or of tissue with extra pull, crosses it.

## Tissue rings (the lines drawn across a section)

Lines drawn across a section split it into **rings**, from the centre to the surface. Each ring is filled with one tissue.

The right panel shows the section end-on (an ellipse if it is flat) and a bar from centre to surface:
- Drag a line on the bar to move it.
- Click a ring to pick it.
- **Draw a line through this ring** splits the ring in two. **Remove its outer line** merges it with the ring outside it.
- **Fill it with** sets the ring's tissue.
- **Solid share:** the rest of the ring is air (a leafy crown is mostly air).
- **Goes round:** fur only on the back, for example.
- **Same rings below it / everywhere** copies the rings to other sections.

What a ring does depends on where it is:
- **The outermost ring** is what touches the world: grip, catching light, taking in water.
- **A gut ring** with a **Mouth** on the same section lets the body eat.
- **Muscle** crossing a joint moves it.

**Tissues…** lists the body's tissues. Add a copy of a standard one (muscle, skin, bone, cartilage, fat, chitin, gut, leaves, bark, roots), then change its values:
- density, hardness, toughness;
- stretch, strength, extra pull;
- grip, slickness, insulation, buoyancy, springiness;
- water breathing;
- light catching and water uptake;
- senses.

A ring points at a tissue, so changing a tissue changes every ring made of it.

**Organs and extras** go on the selected section: mouth, eyes, nose, heart, brain, thorns, poison, camouflage, and offspring spread.

The left panel shows the body's mass, joints, upkeep, whether it can eat, whether it floats, and what it counts as. It also gives plain advice, such as "No joints: nothing can bend, so it can't move."

## Trials

On the **Trials** tab, **Run all trials** runs the same trials the game runs on every new body, in its physics. It takes a few seconds, with a progress bar. The trials are:
- running and walking;
- climbing at 30°, 60°, 90° and 180°;
- clinging;
- swimming;
- flying, gliding and hovering;
- jumping;
- searching (turning to look);
- attacking and biting (each possible weapon);
- carrying;
- falling;
- righting itself.

The results list every number, plus whether it can eat, its mouth's reach, its attacks and its senses. **Watch a clip** plays what the body did in a trial, at any speed. "Stay in place" takes the travel out. If you change the body, the results are marked as out of date until you run the trials again.

### Watching the trials as they run

While the trials run, the editor shows them live, in their own physics. The body you are editing is hidden until they finish, and you can't edit meanwhile.
- **Two waves:** running and walking go first (5 tries side by side). Then all the other trials run at once.
- **Running now** lists every trial in the current wave; click one to watch it. A ✓ marks a trial that has finished: its bodies stay where they stopped.
- **What you see:** each trial shows all its tries side by side, each moving its muscles a different way. Swimming tries are drawn in their water, and trials without ground (swimming, flying, falling) hide the floor. The line under the buttons says what the trial's world is (water, air, wind, a surface to climb, a load to carry).
- **Speed:** ¼×, 1× (real time) or 4×. **Max** runs as fast as the computer can, still drawing.
- **Camera follows the bodies** keeps the camera on them as they travel. The camera zooms out to fit every try when you pick a trial; after that you can zoom as you like.

When the trials finish, the editor goes on showing what you were watching, as its clip.

**Run one trial again and watch it:** the buttons under the clips (run, climb, cling, swim, fly, jump, search, attack, carry, fall, righting) run that one trial again, live.
- Running comes first, because the other trials start from the best way of running found.
- The new clips replace the old ones. The numbers in the results stay from the last full run; **Run all trials again** refreshes them.
- Each run tries new movement patterns, so a re-run can look different.

### The skeleton rule: parts never come apart

A body is held together like a skeleton: every section grows from its parent at one point, and joints only bend.
- **Editing:** after every change (drawing, dragging ends, resizing, splitting, undo, opening a saved body), any section whose base has come away from its parent is put back on it, with everything growing from it. Old saved bodies are mended when opened.
- **Trials:** the physics engine can let a joint stretch under big forces; before this rule, parts of the "Four legs" body drifted up to 1.3 m away. Now, whenever a part drifts more than a joint's normal flex (2 mm plus 2% of the body's size), it is put straight back on its joint, moving with it, along with everything hanging from it. Smaller flex is left alone, because correcting it stiffened crawling: it slowed the default worm 5×.
- **Drawing:** clips, in the editor and on exact bodies in the game, are drawn through the skeleton. Each part is placed on its parent's joint and turned as recorded, so on screen no part is ever apart, even in clips recorded before this rule.

## Saving

**Save** and **Save as…** write the body to `Bodies/Designs/<name>.body.json`. **Open…** reopens a body.

**New…** starts from one of these:
- one section;
- a worm;
- a four-legged body;
- a glider;
- the game's default creature;
- the game's default tree.

**Mouse and keys:**

| Input | Does |
|---|---|
| Left button | Uses the current tool |
| Right-drag | Turns the view |
| Middle-drag | Pans |
| Wheel | Zooms |
| Ctrl+Z / Ctrl+Y | Undo / redo |
| Delete | Removes the selected section |

## Files

| File | Holds |
|---|---|
| `Scripts/BodyEditor/BodyEditSession.cs` | All edits, symmetry, undo, saving and starting bodies (no UI) |
| `Scripts/BodyEditor/BodyEditorView.cs` | Ring meshes with the cut-away, rigid parts for playing clips, and picking |
| `Scripts/BodyEditor/BodyEditor.cs` and `BodyEditor.UI.cs` | The scene component, tools, panels and trial runner |
| `Editor/BodyEditorSetup.cs` | The menu items |
| `Editor/BodyEditorTests.cs` | Run Body Editor Test (headless) |

## Checks

- **Run Body Editor Test** (headless only, with `-executeMethod`; removed from the menu 2026-12-07) checks the editing core, 33 checks. It covers:
  - every starting body can be built;
  - drawing, symmetry, moving ends, joints and splitting;
  - tissue rings, organs, deleting and saving;
  - a full trial run, and that played-back clips keep the joints joined.
- **Run Skeleton Test** (headless only, with `-executeMethod`; removed from the menu 2026-12-07) (`SkeletonTests.Run`) checks the skeleton rule:
  - a detached leg is put back;
  - dragging, stretching and undo never pull a section off;
  - in every frame of every trial clip of four bodies, no part comes off its joint by more than a joint's flex, and as drawn every part sits exactly on it;
  - running one trial again runs just that trial, and its bodies can be watched while it runs.
- `SkeletonExperiment.Run` compares trial speeds with the rule off and at several strengths. This is how its strength was chosen.
- `DesignerToolsSmoke.Run` (batch mode, without `-quit`) opens both designer scenes in Play mode and uses them from code.

The trials keep whatever moves fastest, even if it isn't elegant. For example, the "Four legs" starter tips onto its side and scrambles. Strong legs, a wide stance and a low trunk make a body that stays upright.
