# Visuals (Phase 12)

> **Phase 21 note (2026-12-07):** **rain** falls (grey streaks around the camera) where and when it is raining, and the sun and sky darken; dry days are clear. The ground shows the colour its properties give: no grass is painted on it (green comes only from the bodies that are there). Snow, salt and hill shading stay.

> **Phase 20 note (2026-12-07): colour from properties.** One rule colours ground cells and tissues alike, so the same properties always look the same: **hardness** sets how dark (harder = darker); **nutrient density** tints green; **water content** tints blue (for ground: the water it holds, pore space × how well it keeps it; water and ice are all water); **density** tints red. Each tint lifts its own channel from grey, then the brightest channel is scaled to the brightness hardness gives. Nothing is coloured by hand. Only a body's **outer** tissue has a colour that can evolve (hue and shade); a body blends in when that colour matches the ground.

The world looks like a landscape instead of a data map. It changes with the seasons and with day and night, and creatures wear evolved colours and move with their trial clips.

**Removed 2026-12-07:** particles, all sound, and shadows. Nothing casts a shadow: light and dark come only from how much each surface faces the sun (slopes facing away are darker) and from the time of day. This is quicker to draw. The file keeps its old name so links still work.

## Terrain (step 119)

The ground has a new default view, **Natural**. The other ground buttons are still there (**Water**, which used to be called Soil, plus Temperature, the nutrients and Light now).

Each cell's colour is built up in layers:

- **The soil itself:** the surface material from the world generator (sand, clay, gravel, volcanic ash, salt flat…), or broken rubble, or bare rock. These colours are toned towards earth so they look natural.
- **Grass:** covers the soil where the ground is wet. It covers less where the ground is poisoned or salty, and none where it is frozen most of the year. Its colour follows the weather:
  - lush green when it is warm;
  - brown and dormant in the cold;
  - fresh light green in spring;
  - gold where it is hot and dry.
- **Salt and poison:** grey the ground.
- **Hills:** sunny slopes are lighter, shaded ones darker.
- **Snow:** lies wherever today is below freezing. There is none above 1 C, and the ground is fully covered by -4 C. Wetter ground gets more.

The **Evolution/Ground** shader adds world-space detail noise and grass speckle, so the ground doesn't look like blurry squares close up. It lays the snow on in irregular patches that grow as it gets colder.

The natural view is repainted as the days pass, at most twice a second.

## Water (step 120)

Ponds, rivers and the sea are drawn as their own see-through surface (the **Evolution/Water** shader) over a river-bed coloured ground:

- **Depth:** shallow, wadeable edges are clear and blue-green; deep water is dark blue.
- **Waves:** they move all the time and catch the sun. Water reflects more at a glancing angle.
- **Shore:** foam drifts along the edges.
- **Ice:** ponds freeze over below -3 C and rivers below -8 C (today's temperature). They thaw again when it warms up.

## Day, night and seasons (step 121)

The sun already followed the time of day and the season. Now the light around it does too:

- **Sun colour:** warm orange at dawn and dusk, white at noon.
- **Sky light:** blue-grey by day, deep blue at night, with an orange glow at the edges of the day.
- **Moon:** a faint blue moonlight at night, so the world never goes black.
- **Speed limit:** day and night are shown up to 2 days per second (**Day Night Max Days Per Second**). Faster than that, it stays noon.

Trees change with the seasons:

- **Autumn:** leaves turn red, orange or yellow (each tree its own colour). Around day 280 they turn fully in cool places, less in warm ones, and not at all in the tropics.
- **Winter:** leaves go dull.
- **Spring:** leaves are a fresh light green.
- **Snow:** whitens the crowns, and a little the bark.

## Creature colour (step 122)

Skin colour is now an evolvable trait made of two new genes:

- **Skin hue:** the colour wheel (0 = red, 0.08 = brown, 0.17 = yellow, 0.33 = green, 0.6 = blue). It wraps round.
- **Skin shade:** 0 = black, 1 = white.

Creatures are drawn in that colour, with a little of their skin tissue's own colour.

**Only the outer layer changes colour** (designer, 2026-12-07). The evolved colour is the outer layer's: the skin, bark or whatever tissue is outermost. It is there to blend in with the ground (or stand out), which sets how visible the body is. Inner layers always keep their tissue's own colour. Exact bodies are drawn by each section's outer layer only. Tree leaves no longer carry their line's colour.

- **Mutation:** both genes mutate like the others (hue by adding, wrapping round) and are passed on in sexual reproduction.
- **Where they're kept:** in saves and seed strings.
- **Gait races:** a colour change never needs a new gait race, because the race cache ignores colour.
- **Starting colour:** the founder starts brown (hue 0.05, shade 0.55).

**Camouflage now depends on colour:**

| Skin against the ground | Camouflage at full strength (1) is seen at |
|---|---|
| Same colour as the ground under it (snow, gold grass, green grass, sand, dark soil) | ×0.30 of the normal distance (the full 70% effect) |
| Clearly different (e.g. dark brown on snow) | ×0.83 (a quarter of the effect) |

The ground's colour for this is the natural view's colour with its snow, worked out every 5 days. So pale coats pay off in snowy places in winter, and green ones in grassland. A creature without camouflage is seen the same whatever its colour.

- **Inspector:** shows the skin colour by name and, for camouflaged creatures, how well it matches the ground right now.
- **Designer:** has **Skin hue** and **Skin shade (dark..pale)** sliders with a colour swatch.

**Setting:** **Skin Colour** (on). Turned off, the colour never mutates and camouflage ignores colour. Runs are then exactly the same as before Phase 12 (checked: the 150-year runs of seeds 1–4 match Phase 11 year by year).

**What it does to a run:** with it on, the random choices go differently from the first colour mutation, so every run takes a new course. In the 150-year runs creatures survived in all four seeds. The average number alive over the run was:

| Seed | Before Phase 12 | Skin colour on |
|---|---|---|
| 1 | 64 | 54 |
| 2 | 21 | 13 |
| 3 | 39 | 39 |
| 4 | 23 | 15 |

That is one run per seed, and runs this chaotic can differ this much by chance, so these numbers don't prove that colour itself lowers numbers.

## Animations (step 123)

Every pose comes from a clip the form recorded in its own trials:

| Doing | Animation |
|---|---|
| Moving | the walk that won its gait race (as before) |
| Fighting | the strike that won its attack trial, played at its hits per second |
| Eating | its bite (the mouth attack from the attack trial), played more gently |
| Resting | the look-around from its looking trial (as before) |
| Dying | its walk runs down like a last twitch, the body rolls onto its side, then sinks into the ground over 2 seconds (where the carcass is drawn) |

## Controls

- **Ground** menu: Natural, Water, Temperature, the nutrients, Light now.
- **View** menu: **Day/night light**.
- **On the Evolution Simulation component:** Day Night Lighting.

## Checks

Headless only (it is no longer in the menu): `-executeMethod Evolution.EditorTools.VisualsTests.Run`. It checks:

- ground colours: green when wet in summer, snow when cold, gold when hot and dry, exactly back afterwards;
- the camouflage background depends only on the day;
- the water mesh covers every water cell, freezes when cold, and snow is in the texture;
- autumn, tropical and snowy leaves;
- skin colour genes, seed strings, and mutation on and off;
- matching coats hide better, and with the setting off it is exactly as before;
- the event log, the death animation and the bite clip.
