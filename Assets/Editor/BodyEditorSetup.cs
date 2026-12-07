using System.IO;
using Evolution.BodyEditing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Evolution > Build Body Editor Scene / Open Body Editor: designer tool 2, in its own scene
    /// (Assets/Scenes/BodyEditorScene.unity). A designer tool, so it is not added to the game's build.
    /// </summary>
    public static class BodyEditorSetup
    {
        public const string ScenePath = "Assets/Scenes/BodyEditorScene.unity";
        const string MaterialPath = "Assets/Materials/Render/BodyEditor.mat";

        public static void BuildScene()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Application.dataPath, "..", MaterialPath)));
                AssetDatabase.Refresh();
                mat = new Material(Shader.Find("Evolution/Editor Cells"));
                mat.SetFloat("_Grid", 0f);
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TreeSceneSetup.SetupLighting(0f);
            var go = new GameObject("Body Editor");
            go.AddComponent<BodyEditor>().bodyMaterial = mat;
            var orbit = TreeSceneSetup.CreateCamera(new Vector3(0f, 0.2f, 0f), 1.5f, 35f, 25f, 200f);
            orbit.minDistance = 0.05f;
            orbit.maxDistance = 50f;
            orbit.Apply();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[BodyEditor] Built " + ScenePath);
        }

        [MenuItem("Evolution/Open Body Editor")]
        public static void Open()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            OpenScene();
            EditorApplication.isPlaying = true;
        }

        /// <summary>Opens the scene without starting Play mode (building it first if needed).</summary>
        public static void OpenScene()
        {
            if (!File.Exists(Path.Combine(Application.dataPath, "..", ScenePath))) BuildScene();
            else EditorSceneManager.OpenScene(ScenePath);
        }
    }
}
