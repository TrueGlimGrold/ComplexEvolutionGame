# Tool audit (roadmap step 180)

This lists every tool, panel, menu item and setting left after Phase 18's removals (2026-12-03), with one line on what each does. **Mark each one Keep or Remove.** Whatever is marked Remove gets deleted, and nothing new is added during the audit.

## The marks (2026-12-07)

The designer's answer, and what was done:

- **Anything to do with screenshots:** removed. That is Render Store Screenshots and Trailer Frames, Render Visuals Screenshots, the `-uishots` and `-trialshots` options, and the screenshot parts of the tests.
- **One-off tools not meant for the user:** hidden from the Unity menu. That is Debug Glide, Print Creature Diet Check, the three Build … Scene items, Add Runtime Shaders, and all 29 Run … Test items. They can still be run headless with `-executeMethod`. The menu now has only Open Game, Open World Editor, Open Body Editor and Build > Build for Windows.
- **Particles:** removed.
- **Directional shadows:** removed, with the Shadows and Shadow distance settings. Brighter and darker come only from how each surface faces the sun, and from the time of day.
- **Sound:** all removed, with the Sound, Volume, Ambient and Creatures settings and the M key.
- **Everything else:** kept.

The tables below are the list as it was before the marks.

"Goes in Phase 19" means the item is tied to the tree engine or the classic creature model. It goes when those are replaced, whatever you mark here.

## Unity menu: Evolution

| Item | What it does | Keep? |
|---|---|---|
| Open Game | Opens the game scene and plays it | [ ] |
| Open World Editor | The World Editor (designer tool 1) | [ ] |
| Open Body Editor | The Body Editor (designer tool 2) | [ ] |
| Build Evolution Scene / Build World Editor Scene / Build Body Editor Scene | Rebuild each scene from code | [ ] |
| Build > Build for Windows | Makes the game's .exe | [ ] |
| Build > Add Runtime Shaders to Always Included | Build setup step | [ ] |
| Build > Render Store Screenshots and Trailer Frames | Store pictures (from Phase 13) | [ ] |
| Render Visuals Screenshots | Test pictures of the game's look | [ ] |
| Debug Glide | A one-off tuning tool for the glide trial | [ ] |
| Print Creature Diet Check | A one-off tuning printout | [ ] |
| Run … Test (29 items) | The automated tests; each prints PASS/FAIL | [ ] |

## Game: main menu and new-world setup

| Item | What it does | Keep? |
|---|---|---|
| New world / Load world / Continue (autosave) / Quit | Main menu | [ ] |
| How to play | Help pages and the tutorial | [ ] |
| World: biome buttons, Random seed, Paint regions | Which land to build (painted worlds: designer tool 3) | [ ] |
| Climate sliders: Latitude, Season swing, Warmer/colder, Rain, Sunlight, Back to normal | Shift the chosen biome's climate | [ ] |
| Starting trees: Offspring mutation | How often tree offspring mutate (goes in Phase 19) | [ ] |
| Starting species: Arrive in year, Baby mutation | When creatures arrive; how often their offspring mutate | [ ] |
| Founder: Default worm / From a seed string / Designed / Saved body | What the first creature is (the worm goes in Phase 19) | [ ] |
| Exact bodies (on/off) | Creatures live on their full section bodies (becomes the only way in Phase 19) | [ ] |

## Game: running world, left panel

| Item | What it does | Keep? |
|---|---|---|
| Speed buttons and Max | Time speed; Max runs as fast as possible | [ ] |
| Simulate ahead (10–500 years) / Stop here | Runs ahead with nothing drawn | [ ] |
| UI size − / + / Reset | Scales the interface | [ ] |
| Look: Natural / Soil / Temperature / Nitrogen / Phosphorus / Potassium / Calcium / Light now | Ground colour views | [ ] |
| Day/night light, Particles, Sound volume | Display options | [ ] |
| Graphs panel (species, tree lines, creature traits, tree traits) | Populations and average traits over the years | [ ] |
| Designer panel: Creature / Tree builder, Import, Run its trials, Copy seed string, Use as founder | Old-style builders (the tree builder and the classic creature builder go in Phase 19) | [ ] |
| Designer > Bodies from the Body Editor | Bring saved bodies into the world | [ ] |
| Species tree (family tree browser) | Families, living species, Show me one, Edit as a new branch | [ ] |
| Settings panel | Graphics, speed, autosave, sound (below) | [ ] |
| Help panel | Help text | [ ] |
| Menu / Restart world / Save / Load | World management | [ ] |
| Save logs / Logs folder | Writes the simulation's log files | [ ] |
| First gait race view (Skip to result, − / +) | Shows the first creature's walking race before the world starts | [ ] |
| Status lines (born/died, creatures, trials, species, deaths) | Numbers at the top of the panel | [ ] |

## Game: inspector (click a creature or tree)

| Item | What it does | Keep? |
|---|---|---|
| Tabs: Overview, Body, Trials, Family, History | Everything about the selected one | [ ] |
| Copy seed string / Edit in designer | Copy or edit the selected body (classic designer) | [ ] |
| Edit body in the Body Editor (a new branch)… | Edit and release as a new species | [ ] |
| Brain panel, nutrient bars, behaviour text | Its brain, stores and what it noticed | [ ] |

## Game: Settings panel

| Item | What it does | Keep? |
|---|---|---|
| Quality, Shadows, Shadow distance, VSync, Frame cap, Full screen | Graphics | [ ] |
| Full trees within, Animated creatures, Draw distance, Particles, Day/night light | Drawing detail | [ ] |
| Fastest speed, Allow Max, Time per frame, Max frame time | Speed limits | [ ] |
| Autosave every | Autosave interval | [ ] |
| Show first race | Whether the gait race view shows at the start | [ ] |
| Sound, Volume, Ambient, Creatures | Sound | [ ] |
| Tutorial (Back / Next / Skip) | First-time help | [ ] |

## World Editor

| Item | What it does | Keep? |
|---|---|---|
| New flat… / From biome… / Open design… / Save design / Save as biome… / Preview | Files | [ ] |
| Undo / Redo | | [ ] |
| Tools: Select, Raise, Lower, Flatten, Smooth | Shape the land | [ ] |
| Paint type, Cell types… (make, rename, suggest a name, library) | Ground materials | [ ] |
| Paint nutrient, Water, Gas (oxygen, CO₂) | Per-cell contents | [ ] |
| Climate tool (temperature, rain), All 2 °C colder/warmer, Rain × 0.8 / × 1.25 | Per-cell climate | [ ] |
| Sky & climate… (sunlight, air, temperatures through the day) | Whole-biome climate | [ ] |
| Carve cave / Fill cave, cave slider, cut-away | Caves | [ ] |
| Overlays: Materials, Height, Hardness, Nutrient, Oxygen, CO₂, Temperature, Rainfall, Slope | Data views | [ ] |

## Body Editor

| Item | What it does | Keep? |
|---|---|---|
| New / Open / Save / Save as | Files | [ ] |
| Undo / Redo, Left/right symmetry, Cut-away, Frame | | [ ] |
| Tools: Select, Draw section, Move ends, Split (add joint) | Build the body | [ ] |
| Section panel: shape, size, flatness, life stage, joint, tissue rings, features | Edit one section | [ ] |
| Tissues… | Edit the tissue table | [ ] |
| Trials tab: Run all trials, watch live, speed, re-run one trial, clips | The ability trials | [ ] |
| Release as a new branch / Back without changes | When editing a creature from a game | [ ] |
