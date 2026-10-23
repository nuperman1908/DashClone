using System.IO;
using System.Linq;
using System.Reflection;
using DashClone.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DashClone.EditorTools
{
    /// <summary>
    /// Dựng lại toàn bộ phần dự án không phải mã (TECH_PLAN M0): URP asset, material sprite,
    /// PhysicsConfig, LevelCatalog, scene Main và Build Settings. Chạy lại bao nhiêu lần cũng được.
    /// </summary>
    public static class ProjectSetup
    {
        const string DataDir = "Assets/_Project/Data";
        const string RenderingDir = "Assets/_Project/Data/Rendering";
        const string MaterialPath = "Assets/_Project/Art/SpriteUnlit.mat";
        const string PhysicsPath = "Assets/_Project/Data/Physics/PhysicsConfig.asset";
        const string CatalogPath = "Assets/_Project/Data/LevelCatalog.asset";
        const string LevelsDir = "Assets/_Project/Data/Levels";
        public const string ScenePath = "Assets/_Project/Scenes/Main.unity";

        [MenuItem("DashClone/Setup Project", priority = 0)]
        public static void Run()
        {
            EnsureFolder(RenderingDir);
            EnsureRenderPipeline();
            var mat = EnsureMaterial();
            var physics = EnsureAsset<PhysicsConfigAsset>(PhysicsPath);
            var catalog = EnsureAsset<LevelCatalog>(CatalogPath);
            RefreshCatalog(catalog);
            EnsureScene(physics, catalog, mat);
            AssetDatabase.SaveAssets();
            Debug.Log("[DashClone] Setup xong: URP, material, PhysicsConfig, LevelCatalog, scene Main.");
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static T EnsureAsset<T>(string path) where T : ScriptableObject
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a != null) return a;
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            a = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }

        // ------------------------------------------------------------------ URP

        static void EnsureRenderPipeline()
        {
            var current = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            bool qualityOk = QualitySettings.renderPipeline == null || QualitySettings.renderPipeline is UniversalRenderPipelineAsset;
            if (current != null && qualityOk)
                return;

            string assetPath = RenderingDir + "/URP_Pipeline.asset";
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
            if (asset == null)
            {
                string rendererPath = RenderingDir + "/URP_Renderer.asset";
                var renderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(rendererPath);
                if (renderer == null)
                {
                    renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                    AssetDatabase.CreateAsset(renderer, rendererPath);
                    // Nạp tài nguyên mặc định nếu phiên bản URP có hàm nội bộ này.
                    var reload = typeof(ScriptableRendererData).Assembly.GetType("UnityEngine.Rendering.ResourceReloader");
                    reload?.GetMethod("ReloadAllNullIn", BindingFlags.Public | BindingFlags.Static)
                        ?.Invoke(null, new object[] { renderer, "Packages/com.unity.render-pipelines.universal" });
                }
                asset = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(asset, assetPath);
            }

            GraphicsSettings.defaultRenderPipeline = asset;
            int current0 = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            QualitySettings.SetQualityLevel(current0, false);
            Debug.Log("[DashClone] Đã tạo và gán URP asset: " + assetPath);
        }

        static Material EnsureMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat != null) return mat;
            var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
            mat = new Material(shader) { name = "SpriteUnlit" };
            EnsureFolder("Assets/_Project/Art");
            AssetDatabase.CreateAsset(mat, MaterialPath);
            return mat;
        }

        // ------------------------------------------------------------------ Level catalog

        [MenuItem("DashClone/Refresh Level Catalog", priority = 20)]
        static void RefreshCatalogMenu()
        {
            RefreshCatalog(EnsureAsset<LevelCatalog>(CatalogPath));
            AssetDatabase.SaveAssets();
        }

        public static void RefreshCatalog(LevelCatalog catalog)
        {
            var levels = AssetDatabase.FindAssets("t:TextAsset", new[] { LevelsDir })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".json") && Path.GetDirectoryName(p).Replace('\\', '/') == LevelsDir)
                .OrderBy(p => p, System.StringComparer.Ordinal)
                .ToArray();
            catalog.levels = levels.Select(AssetDatabase.LoadAssetAtPath<TextAsset>).ToArray();
            catalog.replays = levels
                .Select(p => LevelsDir + "/Replays/" + Path.GetFileNameWithoutExtension(p) + ".replay.json")
                .Select(AssetDatabase.LoadAssetAtPath<TextAsset>)
                .ToArray();
            EditorUtility.SetDirty(catalog);
        }

        // ------------------------------------------------------------------ Scene

        static void EnsureScene(PhysicsConfigAsset physics, LevelCatalog catalog, Material mat)
        {
            EnsureFolder("Assets/_Project/Scenes");
            var scene = File.Exists(ScenePath)
                ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cam = Object.FindAnyObjectByType<Camera>();
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            cam.orthographic = true;
            cam.orthographicSize = 5.6f;
            cam.transform.position = new Vector3(0f, 4f, -10f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.1f, 0.16f, 0.33f);

            var app = Object.FindAnyObjectByType<GameApp>();
            if (app == null)
                app = new GameObject("GameApp").AddComponent<GameApp>();
            var so = new SerializedObject(app);
            so.FindProperty("physics").objectReferenceValue = physics;
            so.FindProperty("catalog").objectReferenceValue = catalog;
            so.FindProperty("spriteMaterial").objectReferenceValue = mat;
            so.ApplyModifiedPropertiesWithoutUndo();

            if (Object.FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }

            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
