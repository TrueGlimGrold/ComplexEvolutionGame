using System.Collections.Generic;
using System.IO;
using Evolution.Organism;
using Evolution.Tree;
using Evolution.Viewing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Evolution.EditorTools
{
    /// <summary>
    /// Shared editor helpers: creates the tissue/render materials (if missing), lighting, cameras. (The Tree scene
    /// it once built was removed in roadmap step 179.)
    /// Existing material assets are kept, so your tweaks to them survive a rebuild.
    /// </summary>
    public static class TreeSceneSetup
    {
        const string RenderDir = "Assets/Materials/Render";
        const string TissueDir = "Assets/Materials/Tissues";

        public struct Assets
        {
            public TissueMaterial roots, bark, leaves;
            public TissueMaterial gut, muscle, skin;
            public Material ground;
        }

        /// <summary>Creates any missing materials/tissues; existing ones are kept (their derived values are refreshed).</summary>
        public static Assets EnsureAssets()
        {
            if (PlayerSettings.colorSpace != ColorSpace.Linear) PlayerSettings.colorSpace = ColorSpace.Linear;

            EnsureFolder("Assets/Materials");
            EnsureFolder(RenderDir);
            EnsureFolder(TissueDir);
            EnsureFolder("Assets/Scenes");

            var rootsMat = RenderMaterial("Roots", Hex("54402F"), 0.12f, 0f);
            var barkMat = RenderMaterial("Bark", Hex("5E4838"), 0.10f, 0f);
            var leafMat = RenderMaterial("Leaves", Hex("5E8F34"), 0.22f, 0.7f);
            var gutMat = RenderMaterial("Gut", Hex("8E2A2E"), 0.55f, 0f);
            var muscleMat = RenderMaterial("Muscle", Hex("C25A55"), 0.35f, 0f);
            var skinMat = RenderMaterial("Skin", Hex("6F6FD8"), 0.45f, 0f);
            return new Assets
            {
                roots = Tissue("Roots", RootsDefaults, rootsMat),
                bark = Tissue("Bark", BarkDefaults, barkMat),
                leaves = Tissue("Leaves", LeafDefaults, leafMat),
                gut = Tissue("Gut", CreatureDefaults.Gut, gutMat),
                muscle = Tissue("Muscle", CreatureDefaults.Muscle, muscleMat),
                skin = Tissue("Skin", CreatureDefaults.Skin, skinMat),
                ground = StandardMaterial("Ground", Hex("6F8A4A"), 0.05f),
            };
        }

        public static void SaveScene(UnityEngine.SceneManagement.Scene scene, string path, bool first)
        {
            EditorSceneManager.SaveScene(scene, path);
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == path);
            if (first) scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            else scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }

        public static OrbitCamera CreateCamera(Vector3 target, float distance, float yaw, float pitch, float far)
        {
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 35f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = far;
            cam.allowHDR = true;
            cam.allowMSAA = true;
            camGo.AddComponent<AudioListener>();
            var orbit = camGo.AddComponent<OrbitCamera>();
            orbit.target = target;
            orbit.distance = distance;
            orbit.yaw = yaw;
            orbit.pitch = pitch;
            orbit.Apply();
            return orbit;
        }

        public static void SetupLighting(float fogDensity)
        {
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.94f, 0.84f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.None;   // no cast shadows (2026-12-03): lit and shaded sides only
            sunGo.transform.rotation = Quaternion.Euler(47f, 110f, 0f);

            var sky = new Material(Shader.Find("Skybox/Procedural"));
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_AtmosphereThickness", 0.85f);
            sky.SetColor("_SkyTint", new Color(0.5f, 0.55f, 0.62f));
            sky.SetColor("_GroundColor", new Color(0.42f, 0.42f, 0.38f));
            sky.SetFloat("_Exposure", 1.15f);
            sky = SaveOrReplace(sky, RenderDir + "/Sky.mat");

            RenderSettings.skybox = sky;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.56f, 0.66f, 0.80f);
            RenderSettings.ambientEquatorColor = new Color(0.44f, 0.48f, 0.44f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.20f, 0.16f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = fogDensity;
            RenderSettings.fogColor = new Color(0.70f, 0.78f, 0.86f);

            QualitySettings.shadows = ShadowQuality.Disable;
            QualitySettings.antiAliasing = 4;
        }

        // ------------------------------------------------------------------------------
        // Default tissue values. Rates are "units per kg per day" (upkeep) and
        // "units per m^2 of effective surface per day" (absorption).

        static void RootsDefaults(TissueMaterial t) => t.CopyFrom(TissueDefaults.Roots());
        static void BarkDefaults(TissueMaterial t) => t.CopyFrom(TissueDefaults.Bark());
        static void LeafDefaults(TissueMaterial t) => t.CopyFrom(TissueDefaults.Leaves());

        // ------------------------------------------------------------------------------

        static TissueMaterial Tissue(string name, System.Action<TissueMaterial> defaults, Material render)
        {
            string path = $"{TissueDir}/{name}.asset";
            var t = AssetDatabase.LoadAssetAtPath<TissueMaterial>(path);
            if (t == null)
            {
                t = ScriptableObject.CreateInstance<TissueMaterial>();
                defaults(t);
                AssetDatabase.CreateAsset(t, path);
            }
            if (t.renderMaterial == null) t.renderMaterial = render;
            t.RecalculateDerived(); // upkeep/heat/build cost follow from the stats
            EditorUtility.SetDirty(t);
            return t;
        }

        static Material RenderMaterial(string name, Color color, float smoothness, float translucency)
        {
            string path = $"{RenderDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Evolution/Tree Layer"));
            m.SetColor("_Color", color);
            m.SetFloat("_Glossiness", smoothness);
            m.SetFloat("_Translucency", translucency);
            m.enableInstancing = true;
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static Material StandardMaterial(string name, Color color, float smoothness)
        {
            string path = $"{RenderDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Standard"));
            m.SetColor("_Color", color);
            m.SetFloat("_Glossiness", smoothness);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static Material SaveOrReplace(Material m, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out var c);
            return c;
        }

        public static string GetArg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
