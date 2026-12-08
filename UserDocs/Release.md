# Polish and release (Phase 13)

> **Phase 19 note (2026-12-07):** there are no trees any more. Every living thing is a body in one population, run by one engine; a body that stays put and lives on light and soil is just a body whose tissues do that. Where this page talks about trees, read "rooted bodies"; the tree engine, its genomes and its drawing are gone.

## Settings menu (step 126)

The settings menu opens from **Settings** on the main menu, or from the **Settings** button in a running world. Changes take effect at once and are saved to `settings.json` in the player's data folder:

- in the editor: `%USERPROFILE%\AppData\LocalLow\DefaultCompany\Complex evolution game`;
- in a build: `…\LocalLow\DefaultCompany\Complex Evolution`.

The settings are loaded when the game starts.

| Group | Settings |
|---|---|
| Graphics | Quality level, VSync, frame cap (when VSync is off), full screen (builds only), full-tree distance, animated-creature distance, draw distance, day/night light, interface size (shadows, particles and sound were removed 2026-12-07) |
| Simulation | **Fastest speed** (the speed buttons above it are greyed out, and a faster speed already running is slowed to it), **Allow Max**, time per frame, Max frame time, autosave interval, show the founder's first race |
| Help | Show the tutorial again, back to defaults |

The **View** menu changes the same day/night setting, and that change is saved too. Old settings files with sound or shadow values still load; those values are ignored.

Code: `GameSettings` (data, load/save, `Apply`) and `EvolutionHUD.Settings.cs` (the screen). `EvolutionSimulation.prefs` holds the settings while playing. Without settings (tests, edit mode) nothing is capped.

## Help and tutorial (step 127)

- **Help** (the button, the **H** key, or **How to play** on the main menu) has seven pages:
  - Getting started
  - Layers: tissues, and why every property costs upkeep
  - Trials: gait race, attack trial, looking trial
  - Evolution: genes, breeding, mutation, selection, species
  - Living together: food, senses and brain, fights
  - The world: climate, biomes
  - Controls
- The old short help is still there as **Quick help**.
- **Tutorial:** in the first world, a card at the bottom walks through six steps:
  1. pause;
  2. inspect a tree;
  3. speed up;
  4. inspect a creature's Trials tab;
  5. open Graphs;
  6. try the Designer.

  Each card moves on by itself when you do the step, or with **Next**. **Skip tutorial** ends it. Once finished or skipped it doesn't come back, unless you turn it on again in Settings.

## Long-run stability (step 128)

**`LongRunTests`** runs one world for many years. It checks:

- no crash;
- the forest never dies;
- no extinction cascade: once creatures have arrived they aren't absent for more than half the time, and they don't die out over and over;
- the managed memory and the time per 25 years stay flat;
- the old world still saves, loads and runs on.

Every 25 years it logs the populations, forms, species, trial cache, event log and memory. At the end it logs the creature death causes, including malnutrition broken down by nutrient.

```
Unity.exe -batchmode -nographics -quit -projectPath <project> -executeMethod Evolution.EditorTools.LongRunTests.Run -years 1000 -seed 1 [-biome "Arid Basin"] [-temp off] [-soil off] [-colour off] -logFile log.txt
```

Look for `[LongRun] VERDICT`. The headless **Run Long-Run Test (300 years)** (headless only, with `-executeMethod`; removed from the menu 2026-12-07) runs a shorter test.

RESULTS_1000

## Climate balance (step 129)

Each biome preset ran for 300 years (seed 1).

RESULTS_BIOMES

### What changed

- **Founder spots:** the founding trees used to be dropped anywhere. In a cold or wet world that meant ice or water, and the whole forest died in its first year. Now, if the spot drawn is poor, other spots are tried and the best is used. A good spot is mostly free land where the yearly mean is at least `seasonTemperatureSwing - 4` °C (5 °C by default), so winters stay within a few degrees of freezing. The extra tries use their own random numbers, so a world whose first spot was already good starts exactly as before.
- **Frozen Highlands:**
  - The preset's warm edge was 2 °C. No land anywhere was warm enough for trees, so it is now 14 °C, with the cold edge at -24 °C.
  - About four fifths of the map is still ice, so the forest stays small (5–15 trees).
  - Creatures need at least 150 trees before they arrive, so this is a trees-only world. Warm it in the world setup screen or add creatures yourself.
  - If you already have `Biomes/Frozen Highlands.json`, it has been updated. In a build, the presets are written fresh.
- **Dew:** creatures could only lap water in proportion to how wet the ground is. In a desert away from rivers that was nothing, and they died of thirst. The new setting **Creature Dew Fraction** (0.1) gives even the driest ground a tenth of the wettest ground's water. Set it to 0 to get the old behaviour.
- **Barren Waste** stays an extreme preset: 35–55 °C and 0–60 mm of rain a year. Trees live there, but creatures die of thirst within a few years, again and again.

## Windows build (step 130)

**Evolution → Build → Build for Windows**, or headless:

```
Unity.exe -batchmode -nographics -quit -projectPath <project> -executeMethod Evolution.EditorTools.BuildTools.BuildWindows [-buildDir <dir>] -logFile build.txt
```

The build script:

- adds the shaders the game finds by name (Evolution/Ground, Water, Tree Layer, Sprites/Default, Standard) to **Always Included Shaders**. Without this, a build draws them pink.
- builds only `EvolutionScene` as `Builds/Windows/Complex Evolution.exe`, 64-bit with Mono, about 90 MB.
- sets the product name to **Complex Evolution**, full-screen window, resizable, and runs in the background.

In a build, **saves** go to the player's data folder, because the game folder may be read-only. The same goes for settings, biomes and logs.

### Smoke test

Run the game itself with `-smoketest`:

```
"Complex Evolution.exe" -smoketest 50 -screen-fullscreen 0 -logFile smoke.txt
```

It skips the menu, runs the founder's gait race and fast-forwards 50 years. Then it saves and reloads the world, checks the custom shaders are present and supported, writes `[Smoke] VERDICT PASS/FAIL …` and quits. The exit code is 0 on a pass.

Result on this machine: **PASS**. 50 years in 29 s, 122 trees and 119 creatures, saved and loaded, RTX 4070 Laptop GPU.

**Not done yet: a test on a clean machine.** That needs a PC without Unity installed. Copy the whole `Builds/Windows` folder there (the `_BurstDebugInformation_DoNotShip` folder can be left out), run the smoke test, then play through the checklist below.

### Manual checklist (needs a window)

The IMGUI screens can't be driven headless:

- [ ] Main menu: New world, Load, Continue, Settings, How to play, Quit
- [ ] Settings: every row changes something visible, survives a restart, and Back to defaults works
- [ ] Fastest speed 10×: the 100× and 1000× buttons are greyed out; Allow Max off: the Max button and the F key do nothing
- [ ] Help: all seven pages, the H key, and how they look at interface sizes 0.75–2.5
- [ ] At interface size 250% (1280×720 and 1920×1080): every panel, menu and button in the game, the World Editor and the Body Editor can be reached (columns fold to tabs, menus open and close)
- [ ] Tutorial: all six steps advance by doing them; Skip; it is off on the next start
- [ ] F5 / F9 / autosave in a build, and the files land in the data folder
- [ ] Windowed and full screen, at 1080p and 4K

## Store assets (step 131)

Removed 2026-12-07 with all the other screenshot tools.

## Release (step 132)

Not done. Publishing is up to you. Things to settle first:

- the store account;
- the company name (Player Settings still say **DefaultCompany**, and that name is part of the data-folder path, so change it before the first public build);
- version number, icon, store text and price;
- the clean-machine test above.

## Tests

- `ReleaseTests.Run` (headless; the Run … Test menu items were removed 2026-12-07):
  - settings: defaults, save and load, a broken or old file, applying them, speed caps, clamping;
  - help and tutorial sizes;
  - at 250% on 1280×720, 1920×1080 and 2560×1440 screens, every game panel and tab fits, with the columns above the events;
  - the runtime shaders;
  - the saves folder.
- `LongRunTests`, `BuildTools.BuildWindows` and the `-smoketest` build run, as above.
