using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Evolution.Creatures.Trials
{
    /// <summary>
    /// A private physics world for one trial: its own scene with its own physics scene, stepped by hand. Nothing in a trial
    /// can touch the main world (or another trial), and the main world's physics settings are left alone.
    /// In play mode it is an additive scene with local physics; in edit mode (editor tools, headless tests) a preview scene.
    /// If neither is possible it falls back to the default physics scene in script mode (the old behaviour).
    /// </summary>
    public sealed class TrialPhysics : IDisposable
    {
        static int _counter;

        Scene _scene;
        PhysicsScene _physics;
        readonly bool _separate, _preview;
        readonly SimulationMode _prevMode;
        bool _disposed;

        /// <summary>True when the trial runs in its own physics scene.</summary>
        public bool Separate => _separate;
        /// <summary>False once its scene is gone (loading another scene unloads every other one, trial scenes too).</summary>
        public bool Alive => !_disposed && (!_separate || _preview || (_scene.IsValid() && _scene.isLoaded));

        public TrialPhysics(string name)
        {
            try
            {
                if (Application.isPlaying)
                {
                    _scene = SceneManager.CreateScene($"{name} {++_counter}", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                    _physics = _scene.GetPhysicsScene();
                    _separate = _scene.IsValid() && _physics.IsValid();
                }
#if UNITY_EDITOR
                else
                {
                    _scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
                    _physics = _scene.GetPhysicsScene();
                    _separate = _scene.IsValid() && _physics.IsValid() && _physics != Physics.defaultPhysicsScene;
                    _preview = true;
                }
#endif
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Trials] No separate physics scene, using the default one: " + e.Message);
                _separate = false;
            }

            if (!_separate)
            {
                _prevMode = Physics.simulationMode;
                Physics.simulationMode = SimulationMode.Script;
            }
        }

        /// <summary>Moves a root object (and everything under it) into this trial's world.</summary>
        public void Adopt(GameObject root)
        {
            if (_separate && root != null) SceneManager.MoveGameObjectToScene(root, _scene);
        }

        public void Simulate(float dt)
        {
            if (_separate) _physics.Simulate(dt);
            else Physics.Simulate(dt);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (!_separate) { Physics.simulationMode = _prevMode; return; }
#if UNITY_EDITOR
            if (_preview) { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(_scene); return; }
#endif
            if (_scene.IsValid() && _scene.isLoaded) SceneManager.UnloadSceneAsync(_scene);
        }
    }
}
