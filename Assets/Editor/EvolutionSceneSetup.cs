using System.IO;
using Evolution.Sim;
using Evolution.Viewing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>Evolution > Build Evolution Scene: a lit world with the simulation, HUD and camera.</summary>
    public static class EvolutionSceneSetup
    {
        const string ScenePath = "Assets/Scenes/EvolutionScene.unity";

        public static void BuildScene()
        {
            var assets = TreeSceneSetup.EnsureAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TreeSceneSetup.SetupLighting(0.0035f);

            var ground = new GameObject("Ground");
            var outer = GameObject.CreatePrimitive(PrimitiveType.Plane);
            outer.name = "Outer ground";
            outer.transform.SetParent(ground.transform, false);
            outer.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            outer.transform.localScale = new Vector3(80f, 1f, 80f);
            outer.GetComponent<MeshRenderer>().sharedMaterial = assets.ground;

            var simGo = new GameObject("Evolution Simulation");
            var run = simGo.AddComponent<EvolutionSimulation>();
            run.roots = assets.roots;
            run.bark = assets.bark;
            run.leaves = assets.leaves;
            run.groundParent = ground.transform;
            run.gut = assets.gut;
            run.muscle = assets.muscle;
            run.skin = assets.skin;
            simGo.AddComponent<EvolutionHUD>();

            var orbit = TreeSceneSetup.CreateCamera(new Vector3(0f, 2f, 0f), 85f, 35f, 30f, 800f);
            orbit.maxDistance = 180f;
            orbit.ground = ground;
            orbit.Apply();

            TreeSceneSetup.SaveScene(scene, ScenePath, true);
            Debug.Log("[EvoScene] Built " + ScenePath);
        }

        /// <summary>Opens the game scene and plays it (the World Editor and Body Editor have their own Open items).</summary>
        [MenuItem("Evolution/Open Game")]
        public static void Open()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            if (!File.Exists(Path.Combine(Application.dataPath, "..", ScenePath))) BuildScene();
            else EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.isPlaying = true;
        }
    }
}
