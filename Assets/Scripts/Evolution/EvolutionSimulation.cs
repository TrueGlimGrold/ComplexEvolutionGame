using System.Diagnostics;
using Evolution.Creatures;
using Evolution.Organism;
using Evolution.Tree;
using Evolution.Viewing;
using UnityEngine;

namespace Evolution.Sim
{
    /// <summary>
    /// Runs an <see cref="EvolutionSim"/> in play mode, draws it, records it, and lets you click trees to inspect them.
    /// </summary>
    public partial class EvolutionSimulation : MonoBehaviour
    {
        public SimSettings settings = new SimSettings();
        [Tooltip("Every founder line starts from this shape, then gets its own random mutations.")]
        public TreeGenome startingGenome = new TreeGenome();
        public TissueMaterial roots, bark, leaves;

        [Header("Creatures (tree eaters)")]
        public CreaturePlan creaturePlan = new CreaturePlan();
        [Tooltip("Inner layer: mouth and gut.")] public TissueMaterial gut;
        [Tooltip("Middle layer: pulls the joint.")] public TissueMaterial muscle;
        [Tooltip("Outer layer: grip and protection.")] public TissueMaterial skin;

        [Header("Gait trials (before the simulation)")]
        [Tooltip("In play mode, show the founder creature's 10-variant gait race before the simulation starts.")]
        public bool showGaitTrials = true;
        [Tooltip("Where the race track is drawn (beside the forest).")]
        public Vector3 gaitTrackOrigin = new Vector3(-70f, 0f, -14f);
        [Range(0.25f, 4f)] public float gaitTrialSpeed = 1f;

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
        [Tooltip("Trees within this distance of the camera are drawn with their full meshes; further ones as simple trunk-and-crown shapes.")]
        public float treeDetailDistance = 90f;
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
        public SimTree Selected { get; set; }
        public Creature SelectedCreature { get; set; }
        [Tooltip("Camera follows the selected tree or creature.")]
        public bool follow;
        public float ActualYearsPerSecond { get; private set; }
        public int UsedSeed { get; private set; }
        /// <summary>The gait race being shown before the simulation starts (null once it is over).</summary>
        public GaitTrialsView Trials { get; private set; }
        /// <summary>Result of the gait trials shown on screen.</summary>
        public RaceResult TrialResult { get; private set; }

        TreeViews _views;
        CreatureViews _creatureViews;
        FoodViews _foodViews;
        LineRenderer _canopyRing, _rootRing;
        float _dayDebt;
        CreatureForm _pendingFounder;
        Vector3 _camTarget; float _camDistance, _camYaw, _camPitch;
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
            if (_smokeYears > 0) { showGaitTrials = true; autosaveYears = 0f; NewRun(); fastForward = true; _smokeClock = System.Diagnostics.Stopwatch.StartNew(); return; }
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
            if (Trials != null) { if (_smokeClock.Elapsed.TotalSeconds > 300) SmokeEnd(false, "the gait race never finished"); return; }
            fastForward = true; paused = false;
            if (Sim.trees.Count == 0) { SmokeEnd(false, "the forest died"); return; }
            if (Sim.Years < _smokeYears) return;
            bool ok = true; string note = "";
            try
            {
                SavePopulation("smoketest");
                LoadPopulation("smoketest");
                ok = Sim != null && Sim.trees.Count > 0;
                PopulationFile.Delete("smoketest");
                note = "saved and loaded; ";
            }
            catch (System.Exception e) { ok = false; note = "save/load failed: " + e.Message + "; "; }
            var sh = new[] { "Evolution/Ground", "Evolution/Water", "Evolution/Tree Layer" };
            var missing = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(sh, n => Shader.Find(n) == null || !Shader.Find(n).isSupported));
            if (missing.Length > 0) { ok = false; note += "missing shaders: " + string.Join(", ", missing) + "; "; }
            SmokeEnd(ok, note + $"{Sim.trees.Count} trees, {Sim.creatures?.creatures.Count ?? 0} creatures, {Sim.Years:0} years in {_smokeClock.Elapsed.TotalSeconds:0} s, " +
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
            Log?.Dispose();
            Log = null;
            _views?.Clear();
            _views = null;
            _creatureViews?.Clear();
            _creatureViews = null;
            _foodViews?.Clear();
            _foodViews = null;
            EndTrials(false);
            ClearLook();
            RestoreAmbient();
            if (_moon != null) _moon.enabled = false;
            Selected = null;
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
            _views?.Clear();
            _creatureViews?.Clear();
            _foodViews?.Clear();
            _foodViews = null;
            _creatureViews = null;
            EndTrials(false);
            ClearLook();

            RegisterLooks();
            UsedSeed = seed != 0 ? seed : System.Environment.TickCount & 0x7fffffff;
            _lastAutosaveYear = -1f;
            CancelClick();
            Sim = new EvolutionSim(settings, startingGenome, roots, bark, leaves, UsedSeed);
            if (writeLogs && Application.isPlaying) Log = new EvolutionLog(Sim);
            if (creaturesEnabled && (customFounder != null || (gut != null && muscle != null && skin != null)))
            {
                // Gait trials: every organism gets 10 ways of moving and 10 seconds. Trees have no joints, so they can't move at all.
                Sim.Log(TreeTrialNote);
                var founder = customFounder != null ? customFounder.CloneDNA() : CreatureForm.Create(creaturePlan, gut, muscle, skin);
                if (customFounder != null) { founder.name = null; founder.mutation = customFounder.mutation; }
                if (Application.isPlaying && showGaitTrials && !founder.Exact) StartTrials(founder);   // (an exact body moves by its ability card)
                else StartCreatures(founder, null);
            }
            _views = new TreeViews(transform, roots.renderMaterial, bark.renderMaterial, leaves.renderMaterial);
            BuildLook();
            Selected = null;
            SelectedCreature = null;
            _dayDebt = 0f;
        }

        /// <summary>Tells the views which render material draws each tissue type (the simulation only holds plain tissue data).</summary>
        void RegisterLooks()
        {
            foreach (var t in new[] { roots, bark, leaves, gut, muscle, skin }) TissueLook.Register(t);
        }

        [Tooltip("Name used by Save / Load population (file in the project's Saves folder).")]
        public string saveName = "population";

        /// <summary>Writes every tree and creature (as genomes plus their state) to Saves/&lt;name&gt;.json. Returns the path.</summary>
        public string SavePopulation(string name = null)
        {
            if (Sim == null) return null;
            string path = PopulationFile.PathFor(string.IsNullOrEmpty(name) ? saveName : name);
            var orbit = Camera.main != null ? Camera.main.GetComponent<OrbitCamera>() : null;
            PopulationFile.Save(Sim, path, d =>
            {
                d.yearsPerSecond = yearsPerSecond;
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
            string path = PopulationFile.PathFor(string.IsNullOrEmpty(name) ? saveName : name);
            if (!System.IO.File.Exists(path)) { UnityEngine.Debug.LogWarning($"No save at {path}"); return; }
            Sim?.creatures?.trials.Clear();
            Log?.Dispose();
            Log = null;
            _views?.Clear();
            _creatureViews?.Clear();
            _foodViews?.Clear();
            _foodViews = null;
            _creatureViews = null;
            EndTrials(false);
            ClearLook();

            RegisterLooks();
            var data = PopulationFile.Read(path);
            Sim = EvolutionSim.FromSave(data, settings);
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
            _views = new TreeViews(transform, roots.renderMaterial, bark.renderMaterial, leaves.renderMaterial);
            BuildLook();
            Selected = null;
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
                if (_loadThenSimulate > 0f) { SimulateAhead(_loadThenSimulate, n); _loadThenSimulate = 0f; }
            }
            if (InMenu || Sim == null) return;
            Shortcuts();
            SmokeTest();
            Autosave();
            UpdateAhead();
            BranchTestUpdate();
            if (Trials != null)
            {
                Trials.Advance(Time.deltaTime * gaitTrialSpeed);
                if (Trials.race.Done) EndTrials(true);
            }
            if (Trials == null && !paused && fastForward && Sim.trees.Count > 0)
            {
                // Fast-forward (roadmap step 107): whole days, as many as fit in the budget; nothing of the world is drawn.
                var sw = Stopwatch.StartNew();
                int n = 0;
                while (sw.Elapsed.TotalMilliseconds < fastForwardBudgetMs && Sim.trees.Count > 0 && (!SimulatingAhead || Sim.Years < _aheadTo)) { Sim.Advance(1f); n++; }
                _dayDebt = 0f;
                float dps = n / Mathf.Max(1e-4f, Time.deltaTime);
                DaysPerSecond = Mathf.Lerp(DaysPerSecond, dps, 0.3f);
                ActualYearsPerSecond = DaysPerSecond / EvolutionSim.DaysPerYear;
                SetWorldVisible(false);
                HandleSelection();
                return;
            }
            SetWorldVisible(true);
            if (Trials == null && !paused && Sim.trees.Count > 0)
            {
                _dayDebt += yearsPerSecond * EvolutionSim.DaysPerYear * Time.deltaTime;
                var sw = Stopwatch.StartNew();
                float done = 0f;
                while (_dayDebt > 1e-6f && sw.Elapsed.TotalMilliseconds < frameBudgetMs)
                {
                    float slice = Mathf.Min(_dayDebt, MaxSliceDays);
                    Sim.Advance(slice);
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

        /// <summary>Keys: 1-5 speeds, F5 quick save, F9 quick load, C follow, Esc cancels a pending click.</summary>
        void Shortcuts()
        {
            if (GUIUtility.keyboardControl != 0) return;   // typing in a text field
            for (int i = 0; i < SpeedMultipliers.Length; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) SetSpeed(SpeedMultipliers[i]);
            if (Input.GetKeyDown(KeyCode.F5)) SavePopulation("quicksave");
            if (Input.GetKeyDown(KeyCode.F9) && System.IO.File.Exists(PopulationFile.PathFor("quicksave"))) RequestLoad("quicksave");
            if (Input.GetKeyDown(KeyCode.C)) follow = !follow;
        }

        float _lastAutosaveYear = -1f;

        void Autosave()
        {
            if (autosaveYears <= 0f || !Application.isPlaying || Trials != null) return;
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
            for (int i = 0; i < days && Sim.trees.Count > 0; i++) Sim.Advance(1f);
        }

        public const string TreeTrialNote =
            "Gait trials: trees have no joints and no muscle, so all 10 tree variants stayed exactly where they were (0 m in 10 s). Trees stay rooted and get no walking animation.";

        /// <summary>Shows the founder creature's gait race (10 variants, 10 seconds) on a track beside the forest.</summary>
        void StartTrials(CreatureForm founder)
        {
            _pendingFounder = founder;
            var rng = new System.Random(UsedSeed ^ 0x6a17);
            Trials = new GaitTrialsView(founder, GaitLab.FreshVariants(founder.GaitJoints, rng), gaitTrackOrigin, transform);
            var orbit = Camera.main != null ? Camera.main.GetComponent<OrbitCamera>() : null;
            if (orbit != null)
            {
                _camTarget = orbit.target; _camDistance = orbit.distance; _camYaw = orbit.yaw; _camPitch = orbit.pitch;
                orbit.target = Trials.Center; orbit.distance = 17f; orbit.pitch = 24f; orbit.yaw = 235f;
                orbit.Apply();
            }
        }

        /// <summary>Skip button: finish the race instantly.</summary>
        public void SkipTrials() { if (Trials != null) EndTrials(true); }

        void EndTrials(bool useResult)
        {
            if (Trials == null) return;
            var trials = Trials;
            Trials = null;
            if (useResult)
            {
                TrialResult = trials.Finish();
                StartCreatures(_pendingFounder, TrialResult);
                var orbit = Camera.main != null ? Camera.main.GetComponent<OrbitCamera>() : null;
                if (orbit != null) { orbit.target = _camTarget; orbit.distance = _camDistance; orbit.yaw = _camYaw; orbit.pitch = _camPitch; orbit.Apply(); }
            }
            trials.Dispose();
            _pendingFounder = null;
        }

        /// <summary>A world started without creatures gets a population now, founded by <paramref name="founder"/> (the designer's or an imported one).</summary>
        public CreaturePopulation EnsureCreatures(CreatureForm founder, RaceResult race)
        {
            if (Sim == null) return null;
            if (Sim.creatures == null) StartCreatures(founder, race);
            return Sim.creatures;
        }

        /// <summary>The founder form a new world would start with (for the designer to edit), without registering anything.</summary>
        public CreatureForm DefaultFounder()
        {
            if (customFounder != null) return customFounder;
            if (gut != null && muscle != null && skin != null) return CreatureForm.Create(creaturePlan, gut.ToTissue(), muscle.ToTissue(), skin.ToTissue());
            return CreatureForm.CreateDefault();
        }

        /// <summary>The DNA every founder tree line starts from (for the designer).</summary>
        public TreeDNA DefaultTreeDNA() => TreeDNA.From(startingGenome, roots, bark, leaves);

        /// <summary>Creates the creature population. Without a race result the founder's gait race runs now, unseen.</summary>
        void StartCreatures(CreatureForm founder, RaceResult race)
        {
            Sim.creatures = new CreaturePopulation(Sim, founder, UsedSeed, race);
            var g = founder.gait;
            if (g != null)
                Sim.Log($"Gait trials: the creature's 10 walking variants went {string.Join(", ", System.Array.ConvertAll(g.variantDistances, d => d.ToString("0.00")))} m in 10 s. " +
                        $"The winner's walk is saved as its animation: {g.cycleDistance * 100:0} cm per {g.genome.period:0.00} s cycle = {founder.SpeedPerDay(settings.crawlSecondsPerDay):0.0} m/day in the simulation.");
            _creatureViews = new CreatureViews(transform);
            Log?.AttachCreatures(Sim.creatures);
        }

        public void SyncViews()
        {
            ApplyDrawDistances();
            _views.Sync(Sim);
            if (_foodViews == null) _foodViews = new FoodViews(transform);
            _foodViews.Sync(Sim);
            if (_creatureViews != null && Sim.creatures != null) _creatureViews.Sync(Sim.creatures);
        }

        void ApplyDrawDistances()
        {
            if (_views != null) { _views.detailDistance = treeDetailDistance; _views.drawDistance = drawDistance; }
            if (_creatureViews != null) { _creatureViews.detailDistance = creatureDetailDistance; _creatureViews.drawDistance = drawDistance; }
        }

        /// <summary>Builds the views for one camera and queues their instanced draw calls for it (offline screenshots).</summary>
        public void DrawViews(Camera cam)
        {
            if (Sim == null || _views == null) return;
            ApplyDrawDistances();
            _views.Prepare(Sim, cam);
            _views.Draw(cam);
            if (_creatureViews != null && Sim.creatures != null) { _creatureViews.Build(Sim.creatures, cam); _creatureViews.Draw(cam); }
        }

        /// <summary>Numbers for the HUD: trees near (full meshes) / far (impostors), creatures animated / impostors, instanced draw calls.</summary>
        public string ViewStats() =>
            _views == null ? "" : $"trees drawn: {_views.NearCount} full, {_views.FarCount} simple ({_views.MeshCount} meshes, {_views.DrawCalls} draw calls); " +
                                  $"creatures: {_creatureViews?.RigCount ?? 0} animated, {_creatureViews?.ImpostorCount ?? 0} unanimated";

        bool _worldHidden;

        /// <summary>Hides the creature rigs and food in fast-forward (the instanced trees and impostors are simply not drawn).</summary>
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
            if (SelectedCreature != null && !SelectedCreature.dead)
                goal = Sim.world.At(SelectedCreature.pos, SelectedCreature.form.plan.radius * 2f);
            else if (Selected != null && !Selected.dead)
                goal = Sim.world.At(Selected.pos, Selected.body.canopyHeight * 0.5f);
            if (!goal.HasValue) return;
            float k = 1f - Mathf.Exp(-6f * Time.deltaTime);
            orbit.target = Vector3.Lerp(orbit.target, goal.Value, k);
            // Starting to follow: come in close enough to see it (roadmap step 113).
            float size = SelectedCreature != null ? SelectedCreature.form.plan.length * Mathf.Max(0.3f, SelectedCreature.growth) : Selected.body.height;
            float want = Mathf.Clamp(size * (SelectedCreature != null ? 6f : 2.5f), orbit.minDistance, orbit.maxDistance);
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

        void LateUpdate() => _followWasOn = follow && (SelectedCreature != null || Selected != null);

        void OnDestroy() => TearDown();

        // ------------------------------------------------------------------------------------

        void HandleSelection()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) { if (PendingClick != null) CancelClick(); else { Selected = null; SelectedCreature = null; } }
            if (Selected != null && Selected.dead) Selected = null;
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
            SimTree best = null;
            float bestT = float.MaxValue;
            foreach (var t in Sim.trees)
            {
                var b = t.body;
                Vector2 cc = t.CrownCenter;
                float gy = Sim.world.GroundHeight(t.pos);
                var crown = new Vector3(cc.x, gy + b.canopyHeight, cc.y);
                if (RaySphere(ray, crown, Mathf.Max(0.4f, b.crownRadius * 0.85f), out float hit) && hit < bestT) { bestT = hit; best = t; }
                // Trunk: a few spheres up the stem.
                for (float y = 0.5f; y < b.canopyHeight; y += 1f)
                    if (RaySphere(ray, new Vector3(t.pos.x, gy + y, t.pos.y), Mathf.Max(0.35f, b.stemRadius * 1.5f), out hit) && hit < bestT) { bestT = hit; best = t; }
            }

            // Creatures are small: give them a generous hit sphere and let them win close calls.
            Creature bestCreature = null;
            if (Sim.creatures != null)
                foreach (var c in Sim.creatures.creatures)
                {
                    var p = Sim.creatures.Pos3(c) + Vector3.up * c.form.plan.radius;
                    if (RaySphere(ray, p, Mathf.Max(0.6f, c.form.plan.length * 0.6f), out float hit) && hit < bestT + 2f)
                    { bestT = hit; bestCreature = c; }
                }
            SelectedCreature = bestCreature;
            Selected = bestCreature == null ? best : null;
        }

        static bool RaySphere(Ray r, Vector3 c, float radius, out float t)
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
            bool on = Selected != null && !Selected.dead;
            bool creatureOn = SelectedCreature != null && !SelectedCreature.dead;
            _canopyRing.enabled = on || creatureOn;
            _rootRing.enabled = on;
            if (creatureOn)
            {
                var c = SelectedCreature;
                SetCircle(_canopyRing, Sim.world.At(c.pos, 0.05f), c.form.plan.length * 0.7f);
                if (!c.aim.None)
                {
                    // What it is aiming at (any target): a ring around it.
                    _rootRing.enabled = true;
                    var p = c.aim.Pos;
                    float r = c.aim.tree != null ? c.aim.tree.body.stemRadius + 0.3f : c.aim.body != null ? Creatures.CreaturePopulation.Length(c.aim.body) * 0.7f : 0.5f;
                    SetCircle(_rootRing, Sim.world.At(p, 0.06f), r);
                }
                return;
            }
            if (!on) return;
            var b = Selected.body;
            Vector2 cc = Selected.CrownCenter;
            SetCircle(_canopyRing, new Vector3(cc.x, Sim.world.GroundHeight(Selected.pos) + b.canopyHeight, cc.y), b.crownRadius);
            SetCircle(_rootRing, Sim.world.At(Selected.pos, 0.06f), b.rootRadius);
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
