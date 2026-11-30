using System;
using System.IO;
using System.Linq;
using ARPlacement;
using easyar;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build;
using UnityEditor.Build.Player;
using UnityEngine;

namespace CityBuilder.Editor
{
    public static class JHYXFeatureInstaller
    {
        private const string ScenePath = "Assets/Scenes/EasyAR_CityBuilder.unity";
        private const string RootName = "City Builder - Composition Root";

        [MenuItem("Tools/City Builder/Features/Install Detection and Weather")]
        public static void Install()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var settings = AssetDatabase.LoadAssetAtPath<EasyARSettings>("Assets/XR/Settings/EasyAR Settings.asset");
            if (!settings || settings.ARCoreSDK != EasyARSettings.ARCoreType.External)
                throw new InvalidOperationException("JHYX features require EasyAR ARCore SDK mode External.");

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().FirstOrDefault(gameObject => gameObject.name == RootName);
            if (!root || !root.GetComponent<CityRecognitionController>() || !root.GetComponent<EasyARHandFrameSource>())
                throw new InvalidOperationException("The City Builder EasyAR frame pipeline is missing.");

            if (!root.GetComponent<JHYXFeatureRuntime>()) root.AddComponent<JHYXFeatureRuntime>();
            if (!root.GetComponent<JHYXMultiModelClassifier>()) root.AddComponent<JHYXMultiModelClassifier>();
            if (!root.GetComponent<ARWeatherVFX>()) root.AddComponent<ARWeatherVFX>();
            if (!root.GetComponent<ARWeatherHUD>()) root.AddComponent<ARWeatherHUD>();
            if (!root.GetComponent<JHYXFeatureOverlay>()) root.AddComponent<JHYXFeatureOverlay>();
            root.GetComponent<CityRecognitionController>().Classifier.ConfigureProfile(IndependentFeatures.Recognition.CompanionProfile.Load());
            var overlay = new SerializedObject(root.GetComponent<JHYXFeatureOverlay>());
            overlay.FindProperty("showHud").boolValue = true;
            overlay.ApplyModifiedPropertiesWithoutUndo();
            Directory.CreateDirectory("Assets/Resources/JHYXWeather");
            const string materialPath = "Assets/Resources/JHYXWeather/WeatherParticles.mat";
            if (!AssetDatabase.LoadAssetAtPath<Material>(materialPath))
            {
                var shader = Shader.Find("Sprites/Default");
                if (!shader) throw new InvalidOperationException("Weather particle shader is unavailable.");
                AssetDatabase.CreateAsset(new Material(shader) { name = "WeatherParticles" }, materialPath);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[JHYX] Detection and weather features installed in the EasyAR City Builder scene.");
        }

        public static void InstallAndCompileAndroid()
        {
            Install();
            JHYXNoARCoreBuildGuard.CheckConfiguration();
            const string output = "Library/JHYXAndroidScripts";
            Directory.CreateDirectory(output);
            var result = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings {
                group = BuildTargetGroup.Android, target = BuildTarget.Android,
                options = ScriptCompilationOptions.DevelopmentBuild
            }, output);
            if (result.assemblies == null || result.assemblies.Count == 0 || !File.Exists(output + "/Assembly-CSharp.dll"))
                throw new BuildFailedException("Android scripts failed to compile; see the Unity log.");
            Directory.CreateDirectory("Docs/Validation");
            File.WriteAllText("Docs/Validation/JHYX-Compile.txt", DateTime.UtcNow.ToString("O") +
                "\nEditor compilation passed. Android player script compilation passed.\n" +
                "Detection and weather are installed in Assets/Scenes/EasyAR_CityBuilder.unity.\n" +
                "ARCore guard passed. No APK build or physical-device test was run.\n");
            Debug.Log("[JHYX] Installation and Android script compilation passed.");
        }
    }
}
