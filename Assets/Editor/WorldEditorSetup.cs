using System.IO;
using Evolution.WorldEditing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Evolution > Build World Editor Scene / Open World Editor: the designer's world editor, in its own scene
    /// (Assets/Scenes/WorldEditorScene.unity). It is a designer tool, so it is not added to the game's build.
    /// </summary>
    public static class WorldEditorSetup
    {
        public const string ScenePath = "Assets/Scenes/WorldEditorScene.unity";
        const string MaterialPath = "Assets/Materials/Render/EditorCells.mat";

        public static void BuildScene()
        {
            var mat = EnsureMaterial();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TreeSceneSetup.SetupLighting(0.0008f);
            var go = new GameObject("World Editor");
            var editor = go.AddComponent<WorldEditor>();
            editor.cellMaterial = mat;
            var orbit = TreeSceneSetup.CreateCamera(new Vector3(0f, 3f, 0f), 70f, 30f, 45f, 2000f);
            orbit.minDistance = 2f;
            orbit.maxDistance = 600f;
            orbit.Apply();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[WorldEditor] Built " + ScenePath);
        }

        [MenuItem("Evolution/Open World Editor")]
        public static void Open()
        {
            if (!File.Exists(Path.Combine(Application.dataPath, "..", ScenePath))) BuildScene();
            else if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            else EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.isPlaying = true;
        }

        /// <summary>Opens the scene without starting Play mode (building it first if needed).</summary>
        public static void OpenScene()
        {
            if (!File.Exists(Path.Combine(Application.dataPath, "..", ScenePath))) BuildScene();
            else EditorSceneManager.OpenScene(ScenePath);
        }

        static Material EnsureMaterial()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (m != null) return m;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Application.dataPath, "..", MaterialPath)));
            AssetDatabase.Refresh();
            m = new Material(Shader.Find("Evolution/Editor Cells"));
            AssetDatabase.CreateAsset(m, MaterialPath);
            return m;
        }
    }
}
