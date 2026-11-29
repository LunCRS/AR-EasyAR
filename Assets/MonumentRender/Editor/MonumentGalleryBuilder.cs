using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MonumentRender.Editor
{
    internal static class MonumentGalleryBuilder
    {
        private const int Columns = 10;
        private const float Spacing = 4;
        private const string ScenePath = "Assets/Scenes/MonumentGallery.unity";

        [MenuItem("Tools/Monument Render/生成三米建筑样例")]
        public static void CreatePilots()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            string path = AssetDatabase.GenerateUniqueAssetPath("Assets/Scenes/ArchitecturePilots.unity");
            string folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets/Scenes",
                System.IO.Path.GetFileNameWithoutExtension(path)));
            var palette = ScriptableObject.CreateInstance<MonumentPalette>();
            int count = 0;
            try
            {
                for (int i = 0; i < MonumentModuleBuilder.Labels.Length; i++)
                {
                    if (MonumentModuleBuilder.SampleTheme(i) == null) continue;
                    FillColors(palette,i);
                    var item = MonumentModuleBuilder.Create(folder,palette,1729,i,false);
                    item.transform.position = new Vector3((count%2-.5f)*3.5f,0,(count/2-.5f)*3.5f);
                    count++;
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(palette); }
            var camera = new GameObject("Pilot Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.80f,.85f,.88f);
            camera.orthographic = true;
            camera.orthographicSize = 4.75f;
            camera.transform.position = new Vector3(3.25f,8,-9.75f);
            camera.transform.LookAt(Vector3.up * .25f);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene,path)) throw new InvalidOperationException("样例场景保存失败。");
        }

        [MenuItem("Tools/Monument Render/更新总览地块配色")]
        public static void UpdateColors()
        {
            var colors = ScriptableObject.CreateInstance<MonumentPalette>();
            try
            {
                for (int i = 0; i < MonumentModuleBuilder.Labels.Length; i++)
                {
                    string name = MonumentModuleBuilder.PlotName(i);
                    string path = "Assets/Scenes/MonumentGallery/" + name + "_1729/" + name;
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path + ".prefab");
                    if (!prefab) throw new InvalidOperationException("找不到总览地块 " + name);
                    var materials = new Material[5];
                    for (int j = 0; j < materials.Length; j++)
                    {
                        materials[j] = AssetDatabase.LoadAssetAtPath<Material>(path + "_Color" + j + ".mat");
                        if (!materials[j]) throw new InvalidOperationException("找不到总览材质 " + path + "_Color" + j);
                    }
                    FillColors(colors, i);
                    MonumentModuleBuilder.BalanceColors(prefab, materials, colors, 1729, i);
                }
                AssetDatabase.SaveAssets();
            }
            finally { UnityEngine.Object.DestroyImmediate(colors); }
        }

        private static void FillColors(MonumentPalette colors, int kind)
        {
            float hue = MonumentModuleBuilder.ThemeHue(kind);
            int preset = hue <= 120 ? 0 : hue <= 240 ? 2 : 1;
            MonumentRenderWindow.GenerateSeries(colors, Color.HSVToRGB(hue / 360f, .25f, .96f), preset);
        }

        [MenuItem("Tools/Monument Render/生成固有色地块总览")]
        public static void Create() => CreateGallery(ScenePath);

        [MenuItem("Tools/Monument Render/生成精细化地块总览")]
        public static void CreateRefined() => CreateGallery("Assets/Scenes/MonumentGalleryRefined.unity");

        [MenuItem("Tools/Monument Render/生成曲面庭院总览")]
        public static void CreateCourtyards() => CreateGallery("Assets/Scenes/MonumentCourtyards.unity");

        private static void CreateGallery(string targetPath)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()))
                return;

            string scenePath = AssetDatabase.GenerateUniqueAssetPath(targetPath);
            string folderName = System.IO.Path.GetFileNameWithoutExtension(scenePath);
            string folderGuid = AssetDatabase.CreateFolder("Assets/Scenes", folderName);
            if (string.IsNullOrEmpty(folderGuid)) throw new InvalidOperationException("无法创建总览资源目录。");
            string folder = AssetDatabase.GUIDToAssetPath(folderGuid);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var grid = new GameObject("建筑地块 · 固有配色").transform;
            var colors = ScriptableObject.CreateInstance<MonumentPalette>();
            int count = MonumentModuleBuilder.Labels.Length;
            int rows = Mathf.CeilToInt((float)count / Columns);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    FillColors(colors, i);
                    var instance = MonumentModuleBuilder.Create(folder, colors, 1729, i, false);
                    instance.name = MonumentModuleBuilder.Labels[i];
                    instance.transform.SetParent(grid, false);
                    instance.transform.localPosition = new Vector3(
                        (i % Columns - (Columns - 1) * .5f) * Spacing, 0,
                        ((rows - 1) * .5f - i / Columns) * Spacing);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(colors); }

            var camera = new GameObject("Gallery Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.orthographic = true;
            camera.orthographicSize = 27;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.80f, .85f, .88f);
            camera.renderingPath = RenderingPath.Forward;
            camera.transform.position = new Vector3(17, 53, -42);
            camera.transform.LookAt(Vector3.zero);
            camera.farClipPlane = 160;
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, scenePath))
                throw new InvalidOperationException("地块总览场景保存失败。");
        }
    }
}
