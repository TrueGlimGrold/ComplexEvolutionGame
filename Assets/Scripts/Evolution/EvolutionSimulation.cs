using System.Diagnostics;
using Evolution.Creatures;
using Evolution.Organism;
using Evolution.Viewing;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Runs an <see cref="EvolutionSim"/> in play mode, draws it, records it, and lets you click bodies to inspect them.
    /// </summary>
    public partial class EvolutionSimulation : MonoBehaviour
    {
        public SimSettings settings = new SimSettings();
        [Header("Classic creature tissues (only their looks are used)")]
        public CreaturePlan creaturePlan = new CreaturePlan();
        [Tooltip("Inner layer: mouth and gut.")] public TissueMaterial gut;
        [Tooltip("Middle layer: pulls the joint.")] public TissueMaterial muscle;
        [Tooltip("Outer layer: grip and protection.")] public TissueMaterial skin;

        [Header("Run")]
        [Tooltip("0 = a different random world every run.")]
        public int seed = 0;
        [Range(0f, 20f)] public float yearsPerSecond = 1f;
        public bool paused;
        [Tooltip("Write the run to SimulationLogs/ (events, population, variants, family tree).")]
        public bool writeLogs = true;
        [Tooltip("Most milliseconds per frame spent simulating; higher speeds are capped by this.")]
        public float frameBudgetMs = 25f;

        [Header("Drawing and speed (Phase 10)")]
        [Tooltip("Fast-forward: draw nothing of the world and simulate as fast as the computer can (the HUD still updates a few times a second).")]
        public bool fastForward;
        [Tooltip("Milliseconds of simulation per frame in fast-forward (higher = faster but a jerkier HUD).")]
        [Range(50f, 1000f)] public float fastForwardBudgetMs = 250f;
        [Tooltip("Creatures within this distance of the camera are animated; further ones are drawn unanimated (GPU instancing).")]
        public float creatureDetailDistance = 50f;
        [Tooltip("Nothing beyond this distance from the camera is drawn.")]
        public float drawDistance = 1500f;
        /// <summary>Simulated days per real second in the last frames (fast-forward speed readout).</summary>
        public float DaysPerSecond { get; private set; }

        [Header("Scene")]
        [Tooltip("The world's soil map is parented here, so the camera's G key hides it with the rest of the ground.")]
        public Transform groundParent;

        public EvolutionSim Sim { get; private set; }
        public EvolutionLog Log { get; private set; }
        public Creature SelectedCreature { get; set; }
        [Tooltip("Camera follows the selected body.")]
        public bool follow;
        public float ActualYearsPerSecond { get; private set; }
        public int UsedSeed { get; private set; }

        CreatureViews _creatureViews;
        /// <summary>Phase 22: the biome tiles when the painted world runs as tiles (<see cref="SimSettings.biomeTiles"/>); null otherwise.
        /// <see cref="Sim"/> is then the world's ground, water and calendar, with no bodies of its own.</summary>
        public TiledWorld Tiles { get; private set; }

        /// <summary>The simulation a body lives in: a biome tile's, or the world's own.</summary>
        public EvolutionSim SimOf(Creature c) => TileViews.SimOf(Tiles, c) ?? Sim;

        /// <summary>Where the world draws point <paramref name="p"/> of body <paramref name="c"/>'s ground (a tile body: in the square it is followed in).</summary>
        public Vector2 ShownPos(Creature c, Vector2 p) => Tiles != null && _tileViews != null && TileViews.SimOf(Tiles, c) != null ? (_tileViews.DrawnAt(c, p) ?? p) : p;

        /// <summary>Every population that holds bodies: the world's own and, in a world of biome tiles, each tile's.</summary>
        public System.Collections.Generic.IEnumerable<CreaturePopulation> Populations
        {
            get
            {
                if (Sim?.creatures != null) yield return Sim.creatures;
                if (Tiles != null) foreach (var t in Tiles.tiles) if (t.Pop != null) yield return t.Pop;
            }
        }

        /// <summary>The simulation whose species and forms the panels show: the selected body's, else (biome tiles) the tile with the most bodies, else the world's.</summary>
        public EvolutionSim LifeSim
        {
            get
            {
                if (SelectedCreature != null && !SelectedCreature.dead) return SimOf(SelectedCreature);
                if (Tiles == null) return Sim;
                EvolutionSim best = Sim; int most = Sim?.creatures?.creatures.Count ?? 0;
                foreach (var t in Tiles.tiles) { int n = t.Pop?.creatures.Count ?? 0; if (n > most) { most = n; best = t.sim; } }
                return best;
            }
        }
        TileViews _tileViews;
        /// <summary>Something is alive to simulate.</summary>
        bool Running => Tiles != null || Sim.Alive;
        /// <summary>One step of the world (and its tiles).</summary>
        void StepWorld(float days) { Sim.Advance(days); Tiles?.Advance(days); }
        FoodViews _foodViews;
        LineRenderer _canopyRing, _rootRing;
        float _dayDebt;
        Vector3 _mouseDown;

        /// <summary>Largest slice of days advanced at once (creatures move in slices this size).</summary>
        const float MaxSliceDays = 1f;

        [Header("Player experience (Phase 11)")]
        [Tooltip("In play mode, start at the main menu (new world, load, quit) instead of straight into a run.")]
        public bool showMainMenu = true;
        [Tooltip("Write an autosave every this many simulated years (0 = never). It goes to Saves/autosave.json.")]
        [Range(0f, 500f)] public float autosaveYears = 25f;
        /// <summary>True while the main menu or the world setup is showing (nothing is simulated).</summary>
        public bool InMenu { get; private set; }
        /// <summary>Founder creature for the next new world (from a seed string or the designer); null = built from the plan and tissues above.</summary>
        public CreatureForm customFounder;
        /// <summary>False: the next new world has no creatures at all.</summary>
        public bool creaturesEnabled = true;
        [Tooltip("Follow from behind (the camera turns with the creature) instead of keeping its angle.")]
        public bool followBehind;

        void Start()
        {
            EnsureComponents();
            if (Application.isPlaying) { prefs = GameSettings.Load(); prefs.Apply(this); }
            _smokeYears = SmokeYears();
            if (_smokeYears > 0) { autosaveYears = 0f; NewRun(); fastForward = true; _smokeClock = System.Diagnostics.Stopwatch.StartNew(); return; }
            if (Application.isPlaying && ResumeBranchEdit()) return;   // back from editing a creature in the Body Editor
            if (Application.isPlaying && SimulateFromCommandLine()) return;   // "-simulate <save> <years>"
            if (Application.isPlaying && BranchTestStart()) return;   // "-branchtest"
            if (Application.isPlaying && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-trialshots") >= 0) { UnityEngine.SceneManagement.SceneManager.LoadScene(BranchEdit.EditorScene); return; }
            if (Application.isPlaying && showMainMenu) InMenu = true;
            else NewRun();
        }

        // ---- Build smoke test (roadmap step 130): "Complex Evolution.exe -smoketest 50 -logFile log.txt" starts a world without
        // the menu (the founder's gait race included), fast-forwards it, then saves and reloads it and quits with a verdict. ----
        int _smokeYears;
        System.Diagnostics.Stopwatch _smokeClock;

        static int SmokeYears()
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-smoketest" && int.TryParse(a[i + 1], out int y)) return y;
            return 0;
        }

        void SmokeTest()
        {
            if (_smokeYears <= 0 || Sim == null) return;
            fastForward = true; paused = false;
            if (!Sim.Alive) { SmokeEnd(false, "every body died out"); return; }
            if (Sim.Years < _smokeYears) return;
            bool ok = true; string note = "";
            try
            {
                SavePopulation("smoketest");
                LoadPopulation("smoketest");
                ok = Sim != null && Sim.Alive;
                PopulationFile.Delete("smoketest");
                note = "saved and loaded; ";
            }
            catch (System.Exception e) { ok = false; note = "save/load failed: " + e.Message + "; "; }
            var sh = new[] { "Evolution/Ground", "Evolution/Water" };
            var missing = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(sh, n => Shader.Find(n) == null || !Shader.Find(n).isSupported));
            if (missing.Length > 0) { ok = false; note += "missing shaders: " + string.Join(", ", missing) + "; "; }
            SmokeEnd(ok, note + $"{Sim.creatures?.creatures.Count ?? 0} bodies, {Sim.Years:0} years in {_smokeClock.Elapsed.TotalSeconds:0} s, " +
                         $"GPU {SystemInfo.graphicsDeviceName}, data in {Application.persistentDataPath}");
        }

        void SmokeEnd(bool ok, string why)
        {
            UnityEngine.Debug.Log($"[Smoke] VERDICT {(ok ? "PASS" : "FAIL")}: {why}");
            _smokeYears = 0;
            Application.Quit(ok ? 0 : 1);
        }

        /// <summary>The HUD (and its menus) is added at runtime if the scene doesn't have it.</summary>
        void EnsureComponents()
        {
            if (GetComponent<EvolutionHUD>() == null && Application.isPlaying) gameObject.AddComponent<EvolutionHUD>();
        }

        /// <summary>Starts a new world from the current settings and seed (the world setup screen fills them in).</summary>
        public void StartNewWorld()
        {
            InMenu = false;
            settings.embeddedBiomes = null;   // a new world is built from the biome files as they are now
            settings.caveKinds = Evolution.World.CaveKindLibrary.All();   // and from the cave kinds as they are now
            NewRun();
        }

        /// <summary>Leaves the running world for the main menu (it is dropped; save first to keep it).</summary>
        public void BackToMenu()
        {
            TearDown();
            Sim = null;
            InMenu = true;
            fastForward = false;
        }

        public void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void TearDown()
        {
            Sim?.creatures?.trials.Clear();
            _tileViews?.Clear(); _tileViews = null; Tiles = null; ClearLadder();
            Log?.Dispose();
            Log = null;
            _creatureViews?.Clear();
            _creatureViews = null;
            _foodViews?.Clear();
            _foodViews = null;
            ClearLook();
            RestoreAmbient();
            if (_moon != null) _moon.enabled = false;
            SelectedCreature = null;
            PendingClick = null;
            if (_canopyRing != null) { _canopyRing.enabled = false; _rootRing.enabled = false; }
        }

        // ---------------- Clicking on the ground (the designer) ----------------

        /// <summary>When set, the next click on the ground calls this with the clicked point instead of selecting.</summary>
        public System.Action<Vector2> PendingClick { get; private set; }
        public string PendingClickLabel { get; private set; }

        public void AskForClick(string label, System.Action<Vector2> onClick) { PendingClickLabel = label; PendingClick = onClick; }
        public void CancelClick() { PendingClick = null; PendingClickLabel = null; }

        /// <summary>The point on the ground (y = 0) under the mouse, if any.</summary>
        /// <summary>The point of the ground under the mouse: on the relief when a world is given (Phase 17), else on the plane y = 0.</summary>
        public static bool GroundUnderMouse(out Vector2 p, SimWorld world = null)
        {
            p = default;
            var cam = Camera.main;
            if (cam == null) return false;
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            if (world != null && world.MaxHeight > world.MinHeight + 1e-3f)
            {
                // March along the ray in quarter-cell steps until it goes under the ground, then refine.
                float step = world.cellSize * 0.25f, tMax = cam.farClipPlane;
                float prev = 0f;
                for (float t = 0f; t < tMax; t += step)
                {
                    Vector3 q = ray.origin + ray.direction * t;
                    if (q.y > world.MaxHeight + 1f && ray.direction.y >= 0f) return false;
                    Vector2 flat = new Vector2(q.x, q.z);
                    if (q.y <= world.GroundHeight(flat))
                    {
                        float lo = prev, hi = t;
                        for (int i = 0; i < 8; i++)
                        {
                            float mid = 0.5f * (lo + hi);
                            Vector3 r = ray.origin + ray.direction * mid;
                            if (r.y <= world.GroundHeight(new Vector2(r.x, r.z))) hi = mid; else lo = mid;
                        }
                        Vector3 hit2 = ray.origin + ray.direction * hi;
                        p = new Vector2(hit2.x, hit2.z);
                        return true;
                    }
                    prev = t;
                }
                return false;
            }
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            float tp = -ray.origin.y / ray.direction.y;
            if (tp <= 0f) return false;
            Vector3 hit = ray.origin + ray.direction * tp;
            p = new Vector2(hit.x, hit.z);
            return true;
        }

        /// <summary>Where new things go when no click is asked for: the point the camera looks at.</summary>
        public Vector2 ViewCentre()
        {
            var orbit = Camera.main != null ? Camera.main.GetComponent<OrbitCamera>() : null;
            return orbit != null ? new Vector2(orbit.target.x, orbit.target.z) : Vector2.zero;
        }

        public void NewRun()
        {
            Log?.Dispose();
            Log = null;
            _creatureViews?.Clear();
            _foodViews?.Clear();
            _foodViews = null;
            _creatureViews = null;
            ClearLook();

            RegisterLooks();
            UsedSeed = seed != 0 ? seed : System.Environment.TickCount & 0x7fffffff;
            _lastAutosaveYear = -1f;
            CancelClick();
            _tileViews?.Clear(); _tileViews = null; Tiles = null; ClearLadder();
            bool tiled = settings.biomeTiles && settings.regions != null && settings.regions.Valid;
            var simSettings = settings;
            if (tiled)
            {
                // The painted world is only the ground on screen: its own bodies are the tiles'.
                simSettings = JsonUtility.FromJson<SimSettings>(JsonUtility.ToJson(settings));
                simSettings.regions = settings.regions; simSettings.embeddedBiomes = settings.embeddedBiomes;
                simSettings.plantFounders = false; simSettings.creatureReturnYears = 0f;
            }
            Sim = new EvolutionSim(simSettings, UsedSeed);
            if (writeLogs && Application.isPlaying) Log = new EvolutionLog(Sim);
            // Step 187: the rooted founders are planted now; the moving founder (built-in, or the player's) arrives later.
            var founder = customFounder != null ? customFounder.Copy() : CreatureForm.FromGraph(Body.Founders.GameMover(settings));   // (designer 2026-12-15: the first grazers, small)
            if (customFounder != null) { founder.name = null; founder.mutation = customFounder.mutation; }
            StartCreatures(founder);
            Sim.creatures.moversArrive = creaturesEnabled && !tiled;
            if (tiled)
            {
                // Designer 2026-12-16: the world scene's biomes start from their saves (bodies and all); otherwise new from the founders.
                Tiles = _worldSaves != null ? TiledWorld.FromBiomeSaves(settings, settings.regions, UsedSeed, _worldSaves) : new TiledWorld(settings, settings.regions, UsedSeed);
                Tiles.founderTile.Pop.moversArrive = creaturesEnabled && _worldSaves == null;
                _worldSaves = null;
                _tileViews = new TileViews(transform, Tiles, Sim.world, UsedSeed);
            }
            BuildLook();
            SelectedCreature = null;
            _dayDebt = 0f;
        }

        /// <summary>Tells the views which render material draws each tissue type (the simulation only holds plain tissue data).</summary>
        void RegisterLooks()
        {
            foreach (var t in new[] { gut, muscle, skin }) TissueLook.Register(t);
        }

        [Tooltip("Name used by Save / Load population (file in the project's Saves folder).")]
        public string saveName = "population";

        /// <summary>Writes every body (as genomes plus its state) to Saves/&lt;name&gt;.json. Returns the path.</summary>
        public string SavePopulation(string name = null)
        {
            if (Sim == null) return null;
            string path = PopulationFile.PathFor(string.IsNullOrEmpty(name) ? saveName : name);
            var orbit = Camera.main != null ? Camera.main.GetComponent<OrbitCamera>() : null;
            PopulationFile.Save(Sim, path, d =>
            {
                d.yearsPerSecond = yearsPerSecond;
                if (Tiles != null) d.tiles = Tiles.ToSave(UsedSeed);
                if (orbit == null) return;
                d.hasView = true;
                d.viewTarget = orbit.target; d.viewDistance = orbit.distance; d.viewYaw = orbit.yaw; d.viewPitch = orbit.pitch;
            });
            Sim.Log($"Saved the world to {path}.");
            return path;
        }

        /// <summary>Replaces the running simulation with one loaded from Saves/&lt;name&gt;.json.</summary>
        public void LoadPopulation(string name = null)
        {
            string path = name != null && name.EndsWith(".json") ? name : PopulationFile.PathFor(string.IsNullOrEmpty(name) ? saveName : name);   // (designer 2026-12-16: a kept biome by its path)
            if (!System.IO.File.Exists(path)) { UnityEngine.Debug.LogWarning($"No save at {path}"); return; }
            Sim?.creatures?.trials.Clear();
            Log?.Dispose();
            Log = null;
            _creatureViews?.Clear();
            _foodViews?.Clear();
            _foodViews = null;
            _creatureViews = null;
            ClearLook();

            RegisterLooks();
            var data = PopulationFile.Read(path);
            _tileViews?.Clear(); _tileViews = null; Tiles = null; ClearLadder();
            if (data.tiles != null && data.tiles.Any)
            {
                // Phase 22: the world is its ground (with settings of its own, so it plants nothing) and the bodies live on its tiles.
                Sim = EvolutionSim.FromSave(data, new SimSettings());
                Tiles = TiledWorld.FromSave(data.tiles, settings);
                _tileViews = new TileViews(transform, Tiles, Sim.world, Sim.WorldSeed);
            }
            else Sim = EvolutionSim.FromSave(data, settings);
            UsedSeed = Sim.WorldSeed;
            _lastAutosaveYear = -1f;
            if (data.yearsPerSecond > 0f) yearsPerSecond = data.yearsPerSecond;
            var orbit = Camera.main != null ? Camera.main.GetComponent<OrbitCamera>() : null;
            if (data.hasView && orbit != null)
            {
                orbit.target = data.viewTarget; orbit.distance = data.viewDistance; orbit.yaw = data.viewYaw; orbit.pitch = data.viewPitch;
                orbit.Apply();
            }
            if (writeLogs && Application.isPlaying) Log = new EvolutionLog(Sim);
            if (Sim.creatures != null)
            {
                _creatureViews = new CreatureViews(transform);
                Log?.AttachCreatures(Sim.creatures);
            }
            BuildLook();
            SelectedCreature = null;
            _dayDebt = 0f;
        }

        string _loadRequest;

        /// <summary>Loads at the start of the next frame (safe to call from GUI code).</summary>
        public void RequestLoad(string name) => _loadRequest = name ?? saveName;

        float _loadThenSimulate;
        /// <summary>Loads a saved game, then simulates it ahead (designer tool 3), saving it back when done.</summary>
        public void RequestLoadAndSimulate(string name, float years) { _loadRequest = name; _loadThenSimulate = years; }

        void Update()
        {
            if (_loadRequest != null)
            {
                var n = _loadRequest; _loadRequest = null; LoadPopulation(n); InMenu = false;
                var after = _afterLoad; _afterLoad = null; after?.Invoke();   // (designer 2026-12-16: a kept biome's toggles and inserted species)
                if (_loadThenSimulate > 0f) { SimulateAhead(_loadThenSimulate, n); _loadThenSimulate = 0f; }
            }
            if (InMenu || Sim == null) return;
            Shortcuts();
            KeepFilming();
            SmokeTest();
            Autosave();
            UpdateAhead();
            BranchTestUpdate();
            if (!paused && fastForward && Running)
            {
                // Fast-forward (roadmap step 107): whole days, as many as fit in the budget; nothing of the world is drawn.
                var sw = Stopwatch.StartNew();
                int n = 0;
                while (sw.Elapsed.TotalMilliseconds < fastForwardBudgetMs && Running && (!SimulatingAhead || Sim.Years < _aheadTo)) { StepWorld(1f); n++; }
                _dayDebt = 0f;
                float dps = n / Mathf.Max(1e-4f, Time.deltaTime);
                DaysPerSecond = Mathf.Lerp(DaysPerSecond, dps, 0.3f);
                ActualYearsPerSecond = DaysPerSecond / EvolutionSim.DaysPerYear;
                SetWorldVisible(false);
                HandleSelection();
                return;
            }
            SetWorldVisible(true);
            if (!paused && Running)
            {
                _dayDebt += yearsPerSecond * EvolutionSim.DaysPerYear * Time.deltaTime;
                var sw = Stopwatch.StartNew();
                float done = 0f;
                while (_dayDebt > 1e-6f && sw.Elapsed.TotalMilliseconds < frameBudgetMs)
                {
                    float slice = Mathf.Min(_dayDebt, MaxSliceDays);
                    StepWorld(slice);
                    _dayDebt -= slice;
                    done += slice;
                }
                _dayDebt = Mathf.Min(_dayDebt, settings.dt * 3f); // can't keep up: don't build a backlog
                float yps = done / EvolutionSim.DaysPerYear / Mathf.Max(1e-4f, Time.deltaTime);
                ActualYearsPerSecond = Mathf.Lerp(ActualYearsPerSecond, yps, 0.1f);
            }
            else ActualYearsPerSecond = 0f;

            SyncViews();
            UpdateLook();
            HandleSelection();
            UpdateMarkers();
            FollowSelection();
        }

        /// <summary>Speeds for the time controls (roadmap step 111), in simulated days per real second; 1× = one day a second.</summary>
        public static readonly float[] SpeedMultipliers = { 0.05f, 1f, 10f, 100f, 1000f };
        public static readonly string[] SpeedNames = { "Watch", "1×", "10×", "100×", "1000×" };

        /// <summary>Simulated days per real second at the set speed (not fast-forward).</summary>
        public float SpeedMultiplier => yearsPerSecond * EvolutionSim.DaysPerYear;

        public void SetSpeed(float daysPerSecond)
        {
            yearsPerSecond = Mathf.Min(daysPerSecond, MaxDaysPerSecond) / EvolutionSim.DaysPerYear;
            paused = false;
            fastForward = false;
        }

        /// <summary>The player's settings (roadmap step 126); null outside play mode.</summary>
        [System.NonSerialized] public GameSettings prefs;

        /// <summary>The speed cap from the settings menu (days per second).</summary>
        public float MaxDaysPerSecond => prefs != null ? Mathf.Max(0.05f, prefs.maxDaysPerSecond) : float.MaxValue;
        public bool MaxAllowed => prefs == null || prefs.allowMax;

        /// <summary>Brings the speed within the settings' caps.</summary>
        public void ClampSpeed()
        {
            float dps = yearsPerSecond * EvolutionSim.DaysPerYear;
            if (dps > MaxDaysPerSecond) yearsPerSecond = MaxDaysPerSecond / EvolutionSim.DaysPerYear;
            if (!MaxAllowed) fastForward = false;
        }


        // ---- Designer 2026-12-16: two modes. Simulate runs as fast as it can, nothing filmed or drawn; Watch runs slowly, with every
        // layer's pictures taken anew and the ladder's chunks filmed for the view. Leaving Watch drops the films and pictures, so a run
        // holds video only while it is being watched. ----

        /// <summary>The speed Watch runs at: living speed (a sim day holds settings.crawlSecondsPerDay seconds of the bodies' moving, so a second of it a second).</summary>
        public float WatchSpeed => Sim != null ? 1f / Mathf.Max(1e-6f, Sim.settings.crawlSecondsPerDay) : 0.05f;
        /// <summary>Watch mode (else Simulate). Runs start watched.</summary>
        public bool Watching { get; private set; } = true;

        /// <summary>Simulate: as fast as it can (the fastest speed allowed when Max is off in the settings).</summary>
        public void Simulate()
        {
            Watching = false;
            paused = false;
            if (MaxAllowed) fastForward = true;
            else SetSpeed(MaxDaysPerSecond);
            KeepFilming();
        }

        /// <summary>Watch: pictures and films taken anew, shown on every layer.</summary>
        public void Watch()
        {
            Watching = true;
            SetSpeed(WatchSpeed);
            paused = false;
            KeepFilming();
        }

        /// <summary>Films while watched, none while simulating (each frame: the F key and the menus switch the mode too). On starting,
        /// every layer's pictures are taken and a minute of the bodies' own time filmed at once, so the view has them.</summary>
        void KeepFilming()
        {
            if (Tiles == null) return;
            Tiles.ShowLayer(LadderOn ? ShownChunks : null);   // (designer 2026-12-17: by layer turns, the layer on screen stays loaded)
            if (!Watching) { if (Tiles.filming) Tiles.StopFilming(); return; }
            if (Tiles.filming) return;
            Tiles.StartFilming();
            if (Running) StepWorld(Tiles.FilmDays);   // (a minute of the bodies' own time filmed at once)
        }
        /// <summary>Keys: F5 quick save, F9 quick load, C follow, Esc cancels a pending click.</summary>
        void Shortcuts()
        {
            if (GUIUtility.keyboardControl != 0) return;   // typing in a text field
            // (designer 2026-12-16: two modes only, Simulate and Watch; F switches between them)
            if (Input.GetKeyDown(KeyCode.F5)) SavePopulation("quicksave");
            if (Input.GetKeyDown(KeyCode.F9) && System.IO.File.Exists(PopulationFile.PathFor("quicksave"))) RequestLoad("quicksave");
            if (Input.GetKeyDown(KeyCode.C)) follow = !follow;
            LadderShortcuts();
        }

        float _lastAutosaveYear = -1f;

        void Autosave()
        {
            if (autosaveYears <= 0f || !Application.isPlaying) return;
            if (_lastAutosaveYear < 0f) { _lastAutosaveYear = Sim.Years; return; }
            if (Sim.Years - _lastAutosaveYear < autosaveYears) return;
            _lastAutosaveYear = Sim.Years;
            try { SavePopulation("autosave"); }
            catch (System.Exception e) { UnityEngine.Debug.LogWarning("Autosave failed: " + e.Message); }
        }

        /// <summary>Fast-forward without drawing (used by tools and screenshots).</summary>
        public void SimulateYears(float years)
        {
            int days = Mathf.RoundToInt(years * EvolutionSim.DaysPerYear);
            for (int i = 0; i < days && Running; i++) StepWorld(1f);
        }

        /// <summary>Phase 22: places bodies the player made on a world run as tiles; the square clicked splits off as its own lineage
        /// (step 207). Null when the world is not run as tiles.</summary>
        public System.Collections.Generic.List<Creature> PlaceOnTiles(CreatureForm form, Vector2 point, int count, bool trialsDone)
        {
            if (Tiles == null) return null;
            var t = Tiles.SplitSquare(point, Sim.world.extent, out var at);
            if (t == null) return new System.Collections.Generic.List<Creature>();
            var placed = t.Pop.Place(form, at, count, trialsDone);
            _tileViews?.Clear();
            _tileViews = new TileViews(transform, Tiles, Sim.world, UsedSeed);
            return placed;
        }

        /// <summary>A world started without creatures gets a population now, founded by <paramref name="founder"/> (the designer's or an imported one).</summary>
        public CreaturePopulation EnsureCreatures(CreatureForm founder)
        {
            if (Sim == null) return null;
            if (Sim.creatures == null) StartCreatures(founder);
            return Sim.creatures;
        }

        /// <summary>The founder form a new world would start with (for the designer to edit), without registering anything.</summary>
        public CreatureForm DefaultFounder()
        {
            if (customFounder != null) return customFounder;
            return CreatureForm.FromGraph(Body.Founders.GameMover(settings));   // (designer 2026-12-15: the first grazers, small)
        }

        /// <summary>Creates the creature population.</summary>
        void StartCreatures(CreatureForm founder)
        {
            Sim.creatures = new CreaturePopulation(Sim, founder, UsedSeed);
            _creatureViews = new CreatureViews(transform);
            Log?.AttachCreatures(Sim.creatures);
        }

        public void SyncViews()
        {
            ApplyDrawDistances();
            if (_foodViews == null) _foodViews = new FoodViews(transform);
            _foodViews.Sync(Sim);
            if (_creatureViews != null && Sim.creatures != null) _creatureViews.Sync(Sim.creatures);
            if (!SyncLadder(Camera.main)) _tileViews?.Sync(Camera.main, creatureDetailDistance, drawDistance);   // (designer 2026-12-15: the ladder view instead, when on)
        }

        void ApplyDrawDistances()
        {
            if (_creatureViews != null) { _creatureViews.detailDistance = creatureDetailDistance; _creatureViews.drawDistance = drawDistance; }
        }

        /// <summary>Builds the views for one camera and queues their instanced draw calls for it (offline screenshots).</summary>
        public void DrawViews(Camera cam)
        {
            if (Sim == null) return;
            ApplyDrawDistances();
            if (_creatureViews != null && Sim.creatures != null) { _creatureViews.Build(Sim.creatures, cam); _creatureViews.Draw(cam); }
            _tileViews?.Sync(cam, creatureDetailDistance, drawDistance);
        }

        /// <summary>Numbers for the HUD: bodies animated / unanimated (GPU instancing).</summary>
        public string ViewStats() =>
            $"bodies: {(_creatureViews?.RigCount ?? 0) + (_tileViews?.RigCount ?? 0)} animated, {(_creatureViews?.ImpostorCount ?? 0) + (_tileViews?.ImpostorCount ?? 0)} unanimated" + (Tiles != null ? $"; biome tiles: {Tiles.tiles.Count}, {System.Linq.Enumerable.Count(Tiles.AllBodies)} bodies" : "");

        bool _worldHidden;

        /// <summary>Hides the creature rigs and food in fast-forward (the instanced impostors are simply not drawn).</summary>
        void SetWorldVisible(bool on)
        {
            if (_worldHidden == !on) return;
            _worldHidden = !on;
            foreach (Transform child in transform)
                if (child.name == "Creatures" || child.name == "Food on the ground") child.gameObject.SetActive(on);
        }

        void FollowSelection()
        {
            if (!follow) return;
            var cam = Camera.main;
            var orbit = cam != null ? cam.GetComponent<OrbitCamera>() : null;
            if (orbit == null) return;
            Vector3? goal = null;
            float shownMag = 1f;
            // (designer 2026-12-16: in the ladder view, where its chunk is drawn, magnified)
            if (SelectedCreature != null && !SelectedCreature.dead &&
                ShownAt(SelectedCreature, SelectedCreature.pos, Mathf.Max(SelectedCreature.form.Radius * 2f, 0.5f * Creatures.CreaturePopulation.HeightNow(SelectedCreature)), out var shown, out shownMag))
                goal = shown;
            if (!goal.HasValue) return;
            float k = 1f - Mathf.Exp(-6f * Time.deltaTime);
            orbit.target = Vector3.Lerp(orbit.target, goal.Value, k);
            // Starting to follow: come in close enough to see it (roadmap step 113).
            if (SelectedCreature == null) return;
            float size = Creatures.CreaturePopulation.Reach(SelectedCreature) * shownMag;
            float want = Mathf.Clamp(size * 6f, orbit.minDistance, orbit.maxDistance);
            if (!_followWasOn) _followZoom = true;
            if (_followZoom)
            {
                orbit.distance = Mathf.Lerp(orbit.distance, want, k);
                if (Mathf.Abs(orbit.distance - want) < 0.2f || Input.mouseScrollDelta.y != 0f) _followZoom = false;
            }
            // From behind: the camera swings round to look where the creature is going.
            if (followBehind && SelectedCreature != null && !SelectedCreature.dead)
                orbit.yaw = Mathf.LerpAngle(orbit.yaw, SelectedCreature.heading, 1f - Mathf.Exp(-2.5f * Time.deltaTime));
            orbit.Apply();
        }

        bool _followWasOn, _followZoom;

        void LateUpdate() => _followWasOn = follow && (SelectedCreature != null);

        void OnDestroy() => TearDown();

        // ------------------------------------------------------------------------------------

        void HandleSelection()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) { if (PendingClick != null) CancelClick(); else SelectedCreature = null; }
            if (SelectedCreature != null && SelectedCreature.dead) SelectedCreature = null;
            if (Input.GetMouseButtonDown(0)) _mouseDown = Input.mousePosition;
            if (!Input.GetMouseButtonUp(0) || OrbitCamera.BlockInput) return;
            if ((Input.mousePosition - _mouseDown).sqrMagnitude > 36f) return; // that was a drag
            if (PendingClick != null)
            {
                // A god tool or the designer asked for a spot: this click is the answer, not a selection.
                if (GroundUnderMouse(out var p, Sim.world) && Sim.world.InBounds(p))
                {
                    var act = PendingClick;
                    CancelClick();
                    act(p);
                }
                return;
            }
            var cam = Camera.main;
            if (cam == null) return;

            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            float bestT = float.MaxValue;
            // Bodies: a generous hit sphere (small ones are hard to click).
            Creature bestCreature = null;
            if (Sim.creatures != null)
                foreach (var c in Sim.creatures.creatures)
                {
                    float size = Creatures.CreaturePopulation.Reach(c);
                    var p = Sim.creatures.Pos3(c) + Vector3.up * Mathf.Max(c.form.Radius, 0.5f * Creatures.CreaturePopulation.HeightNow(c));
                    if (RaySphere(ray, p, Mathf.Max(0.6f, size * 0.6f), out float hit) && hit < bestT)
                    { bestT = hit; bestCreature = c; }
                }
            // Phase 22 worlds: the bodies live in the biome tiles, drawn over the painted squares.
            var tileBody = LadderOn ? _ladderView?.Pick(ray, ref bestT) : _tileViews?.Pick(ray, ref bestT);   // (designer 2026-12-16: the ladder view's bodies, as drawn)
            if (tileBody != null) bestCreature = tileBody;
            SelectedCreature = bestCreature;
        }

        internal static bool RaySphere(Ray r, Vector3 c, float radius, out float t)
        {
            Vector3 oc = r.origin - c;
            float b = Vector3.Dot(oc, r.direction);
            float disc = b * b - (oc.sqrMagnitude - radius * radius);
            t = disc < 0f ? 0f : -b - Mathf.Sqrt(disc);
            return disc >= 0f && t > 0f;
        }

        void UpdateMarkers()
        {
            if (_canopyRing == null)
            {
                _canopyRing = Ring("Selected canopy", new Color(1f, 0.9f, 0.25f));
                _rootRing = Ring("Selected roots", new Color(0.95f, 0.55f, 0.2f));
            }
            bool creatureOn = SelectedCreature != null && !SelectedCreature.dead;
            _canopyRing.enabled = creatureOn;
            _rootRing.enabled = false;
            if (creatureOn)
            {
                var c = SelectedCreature;
                // (designer 2026-12-16: in the ladder view, on its chunk as drawn; no rings when it is not on screen)
                if (!ShownAt(c, c.pos, 0.05f, out var at, out float mag)) { _canopyRing.enabled = false; return; }
                SetCircle(_canopyRing, at, Creatures.CreaturePopulation.Reach(c) * 0.7f * mag);
                if (!c.aim.None)
                {
                    // What it is aiming at (any target): a ring around it.
                    var p = c.aim.Pos;
                    float r = c.aim.body != null ? Creatures.CreaturePopulation.Reach(c.aim.body) * 0.7f : 0.5f;
                    if (ShownAt(c, p, 0.06f, out var aimAt, out _)) { _rootRing.enabled = true; SetCircle(_rootRing, aimAt, r * mag); }
                }
            }
        }

        LineRenderer Ring(string name, Color c)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = true;
            lr.positionCount = 48;
            lr.widthMultiplier = 0.08f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.material = new Material(Shader.Find("Sprites/Default"));
            lr.startColor = lr.endColor = c;
            return lr;
        }

        static void SetCircle(LineRenderer lr, Vector3 center, float r)
        {
            for (int i = 0; i < lr.positionCount; i++)
            {
                float a = i / (float)lr.positionCount * Mathf.PI * 2f;
                lr.SetPosition(i, center + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
            }
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }
    }
}
