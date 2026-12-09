# Environment (Phase 3)

> **Phase 21 note (2026-12-07): temperature, rain and sunlight are the only weather.** Temperature per cell follows the day and the year from the biome, altitude and depth; caves keep their yearly mean and deep water drifts to a steady 4 °C (a swimming body feels the water). **Rain falls per day:** each patch of a few cells gets rain on some days and not others (more rainy days where the year is wetter; the season moves how much falls, 30% more in midwinter by default: `rainSeasonSwing` in the simulation settings). Rain fills the soil's water and the soil drains at a rate set by its surface material (sealed clay holds it for weeks, gravel loses it in days); over the years each cell averages its usual soil water, so rain makes wet and dry spells, not a wetter world. **Sunlight** comes from the sun's angle and is 40% weaker on a rainy day; a cell's light over the year stays what its sun gives, so its clear days are brighter by as much (rain moves light between days; the world's light was set as a yearly mean, clouds and all). Every body that catches light shades what is under it; the light at any height in a cell is kept as four layers (0, 0.5, 2 and 8 m), and a body's brain feels the light at its own height. There are no weather events (storms, droughts, blizzards).

> **Phase 19 update (2026-12-07):** there are no trees. The sections below that talk about trees are history; what replaced them:
>
> - **Light:** every body with light-catching tissue takes in light each day. Taller bodies are lit first; each one takes its share and shades what is below it. The energy is its absorbed light times **Light energy** (`lightEnergy`, default 0.8), so a shaded body earns less.
> - **Soil:** a body with soil-taking tissue in the ground (a rooted body) takes water and the seven soil minerals from the cells under it. It takes up to three times its need from rich soil, less from poor soil, and shares a scarce cell with its neighbours.
> - **Day and night:** the **daily temperature swing** (`dailyTemperatureSwing`, default 10 °C) now counts. Each day is costed at its hottest hour, its coldest hour and twice its mean, so a bigger swing costs more even with the same mean. Caves keep their steady air.
> - **Where founders start:** rooted founders are planted where the ground is warm (a yearly mean at least the bodies' cold limit) and its soil holds at least a third of rich soil of every mineral. Each founder takes the best of a dozen spots around its group's centre.
> - **Water:** a body can live in water only if it can swim.
> - **Dead bodies** rot where they lie and return their nutrients to the soil.

The evolution simulation now runs on a world made by the procedural world generator, with:

- hills and valleys;
- ponds, rivers and a little sea;
- rock and sediment with nutrient pools;
- a cold-to-warm climate.

Pick a saved biome with **Biome** in the simulation's settings. Leave it empty for a small temperate landscape. **Use Generated World** off brings back the old flat noise world.

## Sun, days and seasons

- One sim day is one sun cycle, and a year is 360 days. Midwinter is day 1 and midsummer is day 181.
- The sun's path comes from the **Latitude** setting (default 40°). Summer days are longer and higher.
  - A summer day brings about 1.5× the average sunlight, a winter day about 0.45×.
  - The seasons only share out the same yearly total.
- **Slopes** facing the sun (toward the warm edge of the map) get up to about 1.3× the light. Slopes facing away get as little as about 0.4×. Averaged over the land it is still 1×.
- **Temperature:** each cell has a yearly mean from the world generator (latitude gradient, altitude). The seasons add ±9 °C. The day/night swing of ±5 °C is display only; the simulation uses daily means.
- **In play mode:**
  - The scene's sun follows the time of day and season when the simulation runs at 2 days per second or slower. Faster, it stays at midday.
  - The HUD shows the date, time and season.

## Water

- Open water and ice cells can't hold trees.
- Creatures drink at the water's edge, 3× faster than on the wettest ground. A thirsty creature that can smell water walks straight to it.
- Creatures wade slowly through rivers and shallow water. They walk around deep water.

## Soil nutrients (trees)

- Trees take nitrogen, phosphorus, potassium and calcium from the cells under their roots, in proportion to what their tissues use.
  - A tree whose traits need more nitrogen takes more nitrogen.
  - Where several trees' roots share a scarce cell, stronger root absorption wins a bigger share.
- A tree short of its scarcest nutrient grows slower. With none of it, income drops to 50%.
- Pools refill by rock weathering and nitrogen in rain, and wash away with rain.
- **Litter:** 60% of what a tree takes falls back as dead leaves and bark under its crown.
- **Scale:** real tissue holds far more nutrient than the ground's plant-available pools, because there's no soil life yet. So the soil sees every tree's use scaled by one factor per nutrient. **Tree Nutrient Draw** sets it: a default adult takes 10% of a "fertile" pool per m² per year.

## Decomposition

- Dead trees rot where they stood.
- Dead creatures rot where they lie, returning their body and stores.
- 80% of their nutrients go back into the ground. This builds up soil around old forests.

## Temperature

**Trees**

- Below 2 °C they are dormant: no growth, and upkeep drops to 30%.
- They grow fully from 12 °C to 32 °C, slowing down again toward 46 °C. Upkeep slows with cold the same way growth does, so cold places mean slow trees, not dead trees.
- Below 0 °C frost damages them. Tough leaves and insulating (low-conductivity) bark resist it.
- Above 38 °C heat damages them, much more when they are short of water.

**Creatures**

- A creature's body temperature is the air temperature plus its own body heat. Body heat is metabolism ÷ heat loss through the skin: big bodies and thick, low-conductivity skin run warmer. A default creature runs 12 °C above the air.
- Below a body temperature of 8 °C or above 42 °C it loses extra energy (2026-12-07; before, it took damage). Every 12 °C outside that range costs its upkeep again, growing with the square: 12 °C out costs 2× its upkeep extra, 24 °C 6×, 36 °C 12×. Just outside the range this matches the old cost of shivering, then it climbs quickly. In the cold, the energy it burns warms it again (up to 1.5× its upkeep a day, as shivering did), so a body just outside the range feels fine and one far outside still feels cold. Heat and cold never hurt it directly: a creature drained to no energy starves, and if heat or cold was burning more than its upkeep, the death is counted as Cold or Heat. Setting: **Creature Temperature Cost Degrees** (12).
- Skin conductivity is now an evolvable trait, and insulation costs upkeep. Cold places favour big, insulated bodies; hot places favour small, thin-skinned ones.

**New death causes**

- Trees: Malnutrition (starving while short of soil nutrients), Cold, Heat.
- Creatures: Cold, Heat.

## Seeing it

- **HUD:**
  - Ground buttons: **Soil** (wet/dry/poisoned, hill-shaded), **Temperature** (today), **Nitrogen / Phosphorus / Potassium / Calcium** (deep green = about rich soil; the inspector shows the real kg/m²), **Light now**.
  - A selected tree shows its air temperature, dormancy, nutrient share, and the soil under its roots.
  - A selected creature shows its body temperature.
- The evolution scene draws the ground flat, coloured by height-shading. The terrain isn't shown in 3D there yet.
- **Tests:**
  - **Run Environment Test** (headless only, with `-executeMethod`; removed from the menu 2026-12-07) checks every feature above.
  - The headless test (`EvolutionTests`) prints an **ENVIRONMENT** line each report, and a **REGIONS** table at the end: trees split by temperature, ground water and nitrogen.
  - Switches for comparing: `-env off`, `-temp off`, `-soil off`, `-world off`, `-creaturetemp off`, `-biome <name>`.

## Known results (150-year runs, seeds 1–4)

- **Trees:** survive on every seed. Harsh (cold, nitrogen-poor) worlds grow forests slowly.
- **Regions:** in seed 3, different lines win the cold and the warm ground: short line-A trees (4.5 m) in the cold, taller line-B trees (6 m) in the warm. Other seeds show only small differences. Bark insulation hasn't evolved yet, because mutations of any one material trait are rare.
- **Creatures:** creatures now wait until the forest has 60 trees. In all four seeds they died out within 150 years, mostly from potassium, water and nitrogen shortage. They can only eat bark: leaves are out of reach, and there's no other food. This was already fragile before Phase 3. Phase 4 (balanced diet, other foods) is where it gets fixed.
