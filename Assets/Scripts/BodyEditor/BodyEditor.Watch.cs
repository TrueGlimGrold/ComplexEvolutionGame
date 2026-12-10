using System.Collections.Generic;
using Evolution.Body.Trials;
using Evolution.Viewing;
using UnityEngine;

namespace Evolution.BodyEditing
{
    /// <summary>
    /// Watching the trials as they run. Every stage (run, climb, swim, fly, jump...) tries several ways of moving
    /// side by side; the editor draws the chosen stage's bodies live, in the trial's own physics, at the chosen speed. Any
    /// stage can be run again on its own to watch it once more. Parts are drawn where the physics has them: they only
    /// ever bend at their joints (<see cref="RigInstance"/> holds them together).
    /// </summary>
    public partial class BodyEditor
    {
        Transform _ground;
        string _watchStage;
        string _framedStage;
        float _watchSpeed = 1f;       // trial seconds per real second; 0 = as fast as possible
        bool _watchFollow = true;
        float _stepDebt;
        HashSet<string> _rerun;       // the stages being run again (null: the whole suite)
        Mesh[] _watchMeshes;
        readonly Dictionary<RigInstance, (Vector3[] pos, Quaternion[] rot)> _lastPose = new Dictionary<RigInstance, (Vector3[], Quaternion[])>();
        Mesh _quad;
        Material _waterMat;
        Mesh _sphere;
        Material _ballMat, _ballHitMat;

        /// <summary>Speeds offered while watching (0 = as fast as the computer can).</summary>
        static readonly float[] WatchSpeeds = { 0.25f, 1f, 4f, 0f };

        /// <summary>The stage that records a clip (clip names and stage names differ for a few).</summary>
        public static string StageOfClip(string clip) =>
            clip == "walk" || clip == "run" ? "run" : clip.StartsWith("climb") ? "climb" : clip == "flap" || clip == "glide" || clip == "hover" ? "fly" : clip;

        public void StartTrials() => StartTrials(null);

        /// <summary>Runs the whole suite, or only the stages named (later stages start from the best running found, so "run" comes too).</summary>
        public void StartTrials(ICollection<string> only)
        {
            if (_s.Problem != null) { Say("The body can't be built yet: " + _s.Problem); return; }
            StopTrials();
            _clipName = null; _view.RestPose();
            _trialBody = _s.body.Clone();
            _rerun = only != null ? new HashSet<string>(only) : null;
            if (_rerun != null) _rerun.Add("run");
            _trial = new AbilityTrial(_trialBody, null, _rerun);
            _trial.Begin();
            _trialMs = 0;
            _stepDebt = 0f;
            _watchStage = null;
            _lastPose.Clear();
            ClearWatchMeshes();
            _watchMeshes = BodyEditorView.PartMeshes(_trialBody, _trial.Template, out _);
            _rightTab = 1;   // the Trials tab: what is running, and which one to watch
            Say(_rerun == null ? "Running the trials: watch them on the right, or pick another trial to watch." : $"Running {string.Join(", ", only)} again...");
        }

        public void StopTrials()
        {
            _trial?.Dispose(); _trial = null;
            _lastPose.Clear();
            ClearWatchMeshes();
            if (_bodyRoot != null) _bodyRoot.gameObject.SetActive(true);
            if (_ground != null) { _ground.localScale = Vector3.one * 0.4f; _ground.gameObject.SetActive(true); }
            _framedStage = null;
        }

        void ClearWatchMeshes()
        {
            if (_watchMeshes != null) foreach (var m in _watchMeshes) if (m != null) Destroy(m);
            _watchMeshes = null;
        }

        void StepTrial()
        {
            if (_trial == null) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (_watchSpeed > 0f)
            {
                // Real-time watching: as many physics steps as the trial clock should advance this frame.
                _stepDebt += Time.deltaTime * _watchSpeed / RigTrialArena.Dt;
                while (_trial.SettingUp && clock.Elapsed.TotalMilliseconds < 25.0) _trial.Step();   // building the bodies takes no trial time
                while (_stepDebt >= 1f && !_trial.Done && clock.Elapsed.TotalMilliseconds < 25.0) { _trial.Step(); _stepDebt -= 1f; }
                _stepDebt = Mathf.Min(_stepDebt, 5f);   // a slow computer watches in slow motion rather than piling up steps
            }
            else while (!_trial.Done && clock.Elapsed.TotalMilliseconds < 25.0) _trial.Step();
            _trialMs += clock.Elapsed.TotalMilliseconds;
            if (!_trial.Done) { DrawTrial(); return; }

            var card = (AbilityCard)_trial.Complete();
            bool partial = _rerun != null && _card != null;
            if (partial)
            {
                // Run again: the new clips of the stages asked for replace the old ones.
                int n = 0;
                foreach (var kv in card.clips) if (_rerun.Contains(StageOfClip(kv.Key))) { _card.clips[kv.Key] = kv.Value; n++; }
                Say($"Ran {string.Join(", ", _rerun)} again in {_trialMs / 1000.0:0.0} s: {n} new clips. (The numbers below are from the last full run.)");
            }
            else
            {
                _card = card;
                _cardStale = false;
                Say($"Trials done in {_trialMs / 1000.0:0.0} s: {_card.clips.Count} clips. Pick one on the right to watch it again.");
            }
            string watched = _watchStage;
            StopTrials();
            _clipName = null;
            if (_card != null)
            {
                // Carry on showing what was being watched, as its clip.
                foreach (var k in _card.clips.Keys) if (StageOfClip(k) == watched) { _clipName = k; break; }
                if (_clipName == null && _card.clips.ContainsKey("run")) _clipName = "run";
            }
            _clipTime = 0f;
            _viewDirty = true;
        }

        /// <summary>Draws the watched stage's bodies where the trial's physics has them, side by side.</summary>
        void DrawTrial()
        {
            var running = _trial.RunningNow;
            if (running.Count == 0 || _watchMeshes == null) return;
            if (_watchStage == null || !running.Contains(_watchStage))
            {
                _watchStage = running.Find(n => _rerun == null || _rerun.Count <= 1 || n != "run" || running.Count == 1) ?? running[0];
                if (_rerun != null) foreach (var n in running) if (_rerun.Contains(n) && n != "run") { _watchStage = n; break; }
            }
            var lanes = _trial.LanesOf(_watchStage);
            if (lanes == null) return;
            _bodyRoot.gameObject.SetActive(false);
            if (_ground != null) _ground.localScale = Vector3.one * 4f;   // 40 m of floor to travel over
            float size = Mathf.Max(0.05f, _trial.Template.size);
            float spacing = Mathf.Max(0.6f, size * 2.5f);
            Vector3 mean = Vector3.zero; int counted = 0;
            for (int i = 0; i < lanes.Count; i++)
            {
                var lane = lanes[i];
                int np = lane.parts.Length;
                if (!_lastPose.TryGetValue(lane, out var pose)) { pose = (new Vector3[np], new Quaternion[np]); _lastPose[lane] = pose; }
                var shift = new Vector3((i - (lanes.Count - 1) * 0.5f) * spacing, 0f, 0f);
                for (int p = 0; p < np && p < _watchMeshes.Length; p++)
                {
                    var rb = lane.parts[p];
                    if (rb != null) { pose.pos[p] = rb.position - lane.origin; pose.rot[p] = rb.rotation; }   // a finished stage keeps its last pose
                    var at = shift + pose.pos[p];
                    Graphics.DrawMesh(_watchMeshes[p], transform.localToWorldMatrix * Matrix4x4.TRS(at, pose.rot[p], Vector3.one), bodyMaterial, 0);
                    if (p == 0 && !lane.broken) { mean += at; counted++; }
                }
            }
            // Step 232: the hanging ball (attacks, the bite) and the dropped ball (tolerance), flashing red for a moment when hit.
            var balls = _trial.BallsOf(_watchStage);
            if (balls != null)
            {
                if (_sphere == null) { var sp = GameObject.CreatePrimitive(PrimitiveType.Sphere); _sphere = sp.GetComponent<MeshFilter>().sharedMesh; Destroy(sp); }
                if (_ballMat == null) { _ballMat = new Material(bodyMaterial) { color = new Color(0.75f, 0.7f, 0.55f) }; _ballHitMat = new Material(bodyMaterial) { color = new Color(0.9f, 0.2f, 0.15f) }; }
                float now = _trial.StageTime(_watchStage);
                for (int i = 0; i < balls.Count && i < lanes.Count; i++)
                {
                    var (ball, radius, hits) = balls[i];
                    if (ball == null) continue;
                    var shift = new Vector3((i - (lanes.Count - 1) * 0.5f) * spacing, 0f, 0f);
                    bool justHit = hits != null && hits.Count > 0 && now - hits[hits.Count - 1].time < 0.15f;
                    Graphics.DrawMesh(_sphere, transform.localToWorldMatrix * Matrix4x4.TRS(shift + ball.position - lanes[i].origin, ball.rotation, Vector3.one * radius * 2f), justHit ? _ballHitMat : _ballMat, 0);
                }
            }
            // Each lane's world: its water (a see-through block up to its surface), and the floor only where the trial has ground.
            bool anyGround = false;
            for (int i = 0; i < lanes.Count; i++)
            {
                var env = lanes[i].env;
                anyGround |= env.ground;
                if (float.IsInfinity(env.waterLevel)) continue;
                if (_quad == null) { var q = GameObject.CreatePrimitive(PrimitiveType.Cube); _quad = q.GetComponent<MeshFilter>().sharedMesh; Destroy(q); }
                if (_waterMat == null) _waterMat = new Material(Shader.Find("Sprites/Default")) { color = new Color(0.25f, 0.5f, 0.85f, 0.22f) };
                var shift = new Vector3((i - (lanes.Count - 1) * 0.5f) * spacing, 0f, 0f);
                float depth = Mathf.Max(0.5f, env.waterLevel + size * 2f);
                Graphics.DrawMesh(_quad, Matrix4x4.TRS(shift + new Vector3(0f, env.waterLevel - depth * 0.5f, 0f), Quaternion.identity, new Vector3(spacing * 0.9f, depth, 30f)), _waterMat, 0);
            }
            if (_ground != null) _ground.gameObject.SetActive(anyGround);
            // Frame every try once when a stage is picked; after that the player can zoom as they like.
            if (_framedStage != _watchStage && Camera.main != null)
            {
                var orbit = Camera.main.GetComponent<OrbitCamera>();
                if (orbit != null) { orbit.distance = Mathf.Clamp(Mathf.Max(size * 3f, lanes.Count * spacing * 1.1f), orbit.minDistance, orbit.maxDistance); orbit.pitch = 20f; }
                _framedStage = _watchStage;
            }
            if (_watchFollow && counted > 0 && Camera.main != null)
            {
                var orbit = Camera.main.GetComponent<OrbitCamera>();
                if (orbit != null) { orbit.target = Vector3.Lerp(orbit.target, mean / counted, 1f - Mathf.Exp(-3f * Time.deltaTime)); orbit.Apply(); }
            }
        }

        /// <summary>The trials tab while trials run: which stage to watch, how fast, and stop.</summary>
        void WatchPanel()
        {
            var running = _trial.RunningNow;
            if (_trial.SettingUp) GUILayout.Label("Setting up the next trials…", _small);
            GUILayout.Label($"<b>Watching:</b> {_watchStage ?? "(setting up)"}" + (_watchStage != null ? $"  {_trial.StageTime(_watchStage):0.0} of {_trial.StageSeconds(_watchStage):0} s" + (_trial.Finished(_watchStage) ? " (done)" : "") : ""), _rich);
            GUILayout.Label("Running now (pick one to watch):", _small);
            for (int k = 0; k < running.Count; k += 4)
            {
                GUILayout.BeginHorizontal();
                for (int i = k; i < Mathf.Min(k + 4, running.Count); i++)
                {
                    string n = running[i];
                    string label = _trial.Finished(n) ? n + " ✓" : n;
                    if (GUILayout.Toggle(_watchStage == n, label, "Button") && _watchStage != n) _watchStage = n;
                }
                GUILayout.EndHorizontal();
            }
            var env = _watchStage != null ? _trial.EnvOf(_watchStage) : null;
            if (env != null) GUILayout.Label(EnvText(env), _small);
            var lanes = _watchStage != null ? _trial.LanesOf(_watchStage) : null;
            if (lanes != null) GUILayout.Label($"{lanes.Count} tries side by side, each moving its muscles a different way; the best is kept.", _small);
            // Step 232: a hit counter and the best hit so far, with its blunt and sharp scores.
            var balls = _watchStage != null ? _trial.BallsOf(_watchStage) : null;
            if (balls != null && balls.Exists(b => b.ball != null))
            {
                int n = 0; AttackAbility best = null;
                foreach (var b in balls)
                    if (b.hits != null)
                        foreach (var h in b.hits)
                        {
                            if (h.impulse * h.speed <= 1e-6f) continue;
                            n++;
                            var x = _trial.Score(h);
                            if (best == null || x.damage > best.damage) best = x;
                        }
                string what = _watchStage == "tolerance" ? "a 1 kg ball dropped from 1 m on each main section; where it lands sets how many drops and stabs it takes" : "a ball hanging in front of it, struck try after try";
                GUILayout.Label($"{what}. Hits so far: {n}" + (best != null ? $"; best {best.damage:0.##} ({best.type}: blunt {best.blunt:0.##}, sharp {best.sharp:0.##}) at {best.speed:0.##} m/s" : ""), _small);
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label("Speed", GUILayout.Width(44));
            foreach (float sp in WatchSpeeds)
                if (GUILayout.Toggle(Mathf.Approximately(_watchSpeed, sp), sp <= 0f ? "Max" : sp < 1f ? "¼×" : $"{sp:0}×", "Button")) _watchSpeed = sp;
            GUILayout.EndHorizontal();
            _watchFollow = GUILayout.Toggle(_watchFollow, "Camera follows the bodies");
        }

        static string EnvText(TrialEnv e)
        {
            var w = new List<string>();
            if (!float.IsInfinity(e.waterLevel)) w.Add($"in water (surface at {e.waterLevel:0.##} m)");
            if (!e.ground) w.Add("in the air, no ground");
            if (e.gravity.y > -9f) w.Add("light gravity");
            if (e.groundSlickness > 0.01f) w.Add("on slippery ground");
            if (e.surfaces.Count > 0) w.Add("on a surface to climb");
            if (e.payloadMass > 0f) w.Add($"carrying {e.payloadMass:0.#} kg");
            return w.Count == 0 ? "On flat ground." : char.ToUpper(w[0][0]) + string.Join(", ", w).Substring(1) + ".";
        }
    }
}
