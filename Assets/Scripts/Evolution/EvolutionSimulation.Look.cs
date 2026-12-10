using UnityEngine;
using UnityEngine.Rendering;
using Evolution.Viewing;

namespace Evolution.Sim
{
    /// <summary>
    /// How the world looks (roadmap Phase 12): the ground and water, and day and night (sun, moon, sky light). Particles,
    /// sound and cast shadows were removed on 2026-12-03 (tool audit): only lit and shaded sides remain.
    /// </summary>
    public partial class EvolutionSimulation
    {
        /// <summary>What the ground shows. Natural: soil, grass, sand, snow as they would look; the rest are data views.</summary>
        public enum GroundView { Natural, Soil, Temperature, Nitrogen, Phosphorus, Potassium, Calcium, LightNow, Iron, Sodium, Sulfur, Rain, Species }   // (step 246: the last five)

        [Header("Ground and sun")]
        [Tooltip("What the ground colours show: the natural look (soil type, grass, dry ground, snow), the soil's water (wet/dry/poisoned), today's temperature, a soil nutrient, or the light right now.")]
        public GroundView groundView = GroundView.Natural;
        [Tooltip("The scene's sun. It follows the simulated time of day and season when the simulation runs slowly enough to see it.")]
        public Light sun;
        [Tooltip("Show day and night (the sun moves) while the simulation runs at most this many days per second. Faster, it stays at midday.")]
        public float dayNightMaxDaysPerSecond = 2f;

        [Header("Look")]
        [Tooltip("Sky light follows the sun: blue night with a moon, warm dawn and dusk.")]
        public bool dayNightLighting = true;
        [Tooltip("A warm lamp around the camera so people can see inside caves (L). Caves get no other light but what comes in at the mouths.")]
        public bool caveLamp = true;

        GroundViews _groundViews;
        Light _moon;
        float _sunIntensity = -1f;
        bool _ambientSaved;
        AmbientMode _ambientMode;
        Color _ambientSky, _ambientEquator, _ambientGround;

        public GroundViews Ground => _groundViews;

        /// <summary>Daylight now, 0 (night) .. 1 (sun well up); 1 when time runs too fast to show day and night.</summary>
        public float Daylight { get; private set; } = 1f;

        void BuildLook()
        {
            ClearLook();
            _groundViews = new GroundViews(groundParent != null ? groundParent : transform, Sim);
            _groundViews.Paint(groundView, settings);
        }

        void ClearLook()
        {
            _groundViews?.Clear(); _groundViews = null; _rain?.Dispose(); _rain = null;
        }

        /// <summary>Recolours the ground now (e.g. after a god tool changed the rain).</summary>
        public void PaintGround() => _groundViews?.Paint(groundView, settings);

        static readonly int CaveDaylightId = Shader.PropertyToID("_CaveDaylight"), LampPosId = Shader.PropertyToID("_LampPos"),
                            LampRangeId = Shader.PropertyToID("_LampRange"), LampOnId = Shader.PropertyToID("_LampOn");

        /// <summary>The light in caves: daylight at the mouths follows the time of day; the explorer's lamp follows the camera.</summary>
        void UpdateCaveLight(Camera cam)
        {
            if (Input.GetKeyDown(KeyCode.L) && GUIUtility.keyboardControl == 0) caveLamp = !caveLamp;
            var w = Sim.world;
            int centre = w.CellCount / 2 + w.size / 2;
            float day = Mathf.Clamp(w.LightNow(Mathf.Clamp(centre, 0, w.CellCount - 1), Sim.Day) * w.SunFactor, 0f, 1.3f);
            Shader.SetGlobalFloat(CaveDaylightId, day);
            if (cam != null) Shader.SetGlobalVector(LampPosId, cam.transform.position);
            Shader.SetGlobalFloat(LampRangeId, 5f);
            Shader.SetGlobalFloat(LampOnId, caveLamp ? 1f : 0f);
        }

        /// <summary>-15 C deep blue .. 0 white-blue .. 15 green .. 30+ red.</summary>
        public static Color TemperatureColor(float t)
        {
            if (t < 0f) return Color.Lerp(new Color(0.15f, 0.25f, 0.75f), new Color(0.80f, 0.88f, 1f), Mathf.InverseLerp(-15f, 0f, t));
            if (t < 15f) return Color.Lerp(new Color(0.80f, 0.88f, 1f), new Color(0.45f, 0.75f, 0.35f), t / 15f);
            return Color.Lerp(new Color(0.45f, 0.75f, 0.35f), new Color(0.85f, 0.25f, 0.15f), Mathf.InverseLerp(15f, 32f, t));
        }

        /// <summary>The free camera stays inside the world (with room to look in from outside) and above the ground, except in a cave.</summary>
        Vector3 KeepCamera(Vector3 p)
        {
            var w = Sim?.world;
            if (w == null) return p;
            var orbit = Camera.main != null ? Camera.main.GetComponent<OrbitCamera>() : null;
            float margin = orbit != null && !orbit.flying ? orbit.maxDistance : 10f;
            float half = w.extent * 0.5f + margin;
            p.x = Mathf.Clamp(p.x, -half, half); p.z = Mathf.Clamp(p.z, -half, half);
            p.y = Mathf.Min(p.y, 2000f);
            if (w.InCave(p)) return p;
            float g = w.GroundHeight(new Vector2(p.x, p.z)) + 0.3f;
            if (p.y < g) p.y = g;
            return p;
        }

        void UpdateLook()
        {
            if (Sim == null) return;
            OrbitCamera.Keep = KeepCamera;
            OrbitCamera.GroundAt = p => Sim.world.GroundHeight(new Vector2(p.x, p.z));
            var orbitCam = Camera.main != null ? Camera.main.GetComponent<OrbitCamera>() : null;
            if (orbitCam != null && (orbitCam.KeyMoved || orbitCam.flying)) follow = false;   // the player is steering
            if (orbitCam != null) orbitCam.maxDistance = Mathf.Max(180f, Sim.world.extent * 1.3f);   // room to see a whole painted world
            _groundViews?.Refresh(groundView, settings);
            float daysPerSecond = paused ? 0f : yearsPerSecond * EvolutionSim.DaysPerYear;
            UpdateSun(daysPerSecond);
            var cam = Camera.main;
            UpdateRain(cam);
            UpdateCaveLight(cam);
        }

        RainView _rain;
        float _rainLook;   // 0..1, eases in and out so the sky doesn't flicker when the camera crosses a patch edge

        /// <summary>Phase 21 (step 198): rain falls where and when it is raining, and the sky darkens; dry days are clear.</summary>
        void UpdateRain(Camera cam)
        {
            if (cam == null || Sim?.world == null) return;
            var p = new Vector2(cam.transform.position.x, cam.transform.position.z);
            int cell = Sim.world.CellOf(p);
            bool raining = cell >= 0 && Sim.world.Raining(cell, Sim.Day) && !Sim.world.InCave(cam.transform.position);
            _rainLook = Mathf.MoveTowards(_rainLook, raining ? 1f : 0f, Time.unscaledDeltaTime * 0.8f);
            if (!raining && _rainLook <= 0f) return;
            _rain ??= new RainView();
            _rain.Draw(Sim.world, p, Sim.Day, Time.unscaledTime);
        }

        void UpdateSun(float daysPerSecond)
        {
            if (sun == null) sun = RenderSettings.sun;
            if (sun == null)
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional && l != _moon) { sun = l; break; }
            if (sun == null) return;
            sun.shadows = LightShadows.None;   // no cast shadows: lit and shaded sides only (2026-12-03)
            if (_sunIntensity < 0f) _sunIntensity = sun.intensity;
            float day = Sim.Day;
            bool showDayNight = daysPerSecond <= dayNightMaxDaysPerSecond;
            float timeOfDay = showDayNight ? Mathf.Repeat(day, 1f) : 0.5f;
            Vector3 dir = Sim.world.SunDirection(timeOfDay, SimWorld.Season(day));
            float up = dir.y;
            Daylight = Mathf.Clamp01(up * 4f);
            if (up > 0.02f)
            {
                sun.transform.rotation = Quaternion.LookRotation(-dir, Vector3.up);
                sun.intensity = _sunIntensity * Daylight * Mathf.Lerp(1f, 0.45f, _rainLook);
            }
            else sun.intensity = 0f;   // night
            if (!dayNightLighting) { RestoreAmbient(); if (_moon != null) _moon.enabled = false; return; }

            // Warm, low sun at dawn and dusk; white at noon.
            sun.color = Color.Lerp(new Color(1f, 0.55f, 0.30f), new Color(1f, 0.96f, 0.90f), Mathf.Clamp01(up * 3f));
            RenderSettings.sun = sun;

            // A faint blue moon opposite the sun, so the night isn't black.
            if (_moon == null)
            {
                var go = new GameObject("Moon") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                _moon = go.AddComponent<Light>();
                _moon.type = LightType.Directional;
                _moon.color = new Color(0.55f, 0.65f, 1f);
                _moon.shadows = LightShadows.None;
            }
            float night = 1f - Mathf.Clamp01((up + 0.05f) * 6f);
            _moon.intensity = 0.18f * night;
            _moon.enabled = night > 0.01f;
            var moonDir = new Vector3(-dir.x, Mathf.Max(0.35f, -dir.y), -dir.z).normalized;
            _moon.transform.rotation = Quaternion.LookRotation(-moonDir, Vector3.up);

            // Sky light: blue-grey by day, deep blue at night, orange at the edges of the day.
            if (!_ambientSaved)
            {
                _ambientSaved = true;
                _ambientMode = RenderSettings.ambientMode;
                _ambientSky = RenderSettings.ambientSkyColor; _ambientEquator = RenderSettings.ambientEquatorColor; _ambientGround = RenderSettings.ambientGroundColor;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            float d = Mathf.Clamp01((up + 0.08f) * 4f);
            float dusk = Mathf.Clamp01(1f - Mathf.Abs(up - 0.05f) * 8f) * (showDayNight ? 1f : 0f);
            Color sky = Color.Lerp(new Color(0.05f, 0.07f, 0.14f), new Color(0.56f, 0.64f, 0.76f), d);
            Color equator = Color.Lerp(new Color(0.03f, 0.04f, 0.08f), new Color(0.46f, 0.46f, 0.43f), d);
            Color ground = Color.Lerp(new Color(0.02f, 0.02f, 0.03f), new Color(0.26f, 0.23f, 0.19f), d);
            equator = Color.Lerp(equator, new Color(0.75f, 0.45f, 0.30f), dusk * 0.5f);
            // Rain: a grey, darker sky.
            sky = Color.Lerp(sky, new Color(0.32f, 0.34f, 0.37f) * Mathf.Max(0.2f, d), _rainLook * 0.8f);
            equator = Color.Lerp(equator, new Color(0.28f, 0.29f, 0.30f) * Mathf.Max(0.2f, d), _rainLook * 0.8f);
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = ground;
            if (RenderSettings.fog) RenderSettings.fogColor = Color.Lerp(new Color(0.04f, 0.05f, 0.09f), new Color(0.70f, 0.76f, 0.84f), d);
        }

        /// <summary>Puts the scene's own sky light back (when leaving the world).</summary>
        void RestoreAmbient()
        {
            if (!_ambientSaved) return;
            RenderSettings.ambientMode = _ambientMode;
            RenderSettings.ambientSkyColor = _ambientSky; RenderSettings.ambientEquatorColor = _ambientEquator; RenderSettings.ambientGroundColor = _ambientGround;
            _ambientSaved = false;
        }
    }
}
