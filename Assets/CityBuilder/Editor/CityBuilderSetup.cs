using System;
using System.IO;
using System.Linq;
using ARPlacement;
using easyar;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Build.Player;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CityBuilder.Editor
{
    public static class CityBuilderSetup
    {
        public const string ScenePath = "Assets/Scenes/EasyAR_CityBuilder.unity";
        public const string DemoPath = "Assets/Scenes/EasyAR_HorizontalPlacementTest.unity";
        public const string SettingsPath = "Assets/CityBuilder/CityBuilderSettings.asset";
        private const string ArtPath = "Assets/MonumentRender/Generated/MonumentKit/";

        // Explicit one-time operation. Opening the project never rewrites scenes or art.
        [MenuItem("Tools/City Builder/1. Set Up Android Gameplay Scene")]
        public static void Setup()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(ScenePath))
                throw new InvalidOperationException("Gameplay scene already exists. Open it instead; setup never overwrites authored scenes.");
            var settings = AssetDatabase.LoadAssetAtPath<CityBuilderSettings>(SettingsPath);
            if (!settings) { settings = ScriptableObject.CreateInstance<CityBuilderSettings>(); AssetDatabase.CreateAsset(settings, SettingsPath); }
            settings.ArchitectureMaterial = Load<Material>(ArtPath + "Architecture.mat");
            settings.AccentMaterial = Load<Material>(ArtPath + "Accent.mat");
            settings.FoundationMaterial = Load<Material>(ArtPath + "Foundation.mat");
            settings.MonumentPalette = Load<UnityEngine.Object>(ArtPath + "Palette.asset");
            var paths = new[] { "A", "B", "C" }.Select(s => "Assets/CityBuilder/Buildings/Prefabs/BuildingPrototype_House_" + s + ".prefab").ToArray();
            foreach (var path in paths) BindPrefab(path, settings);
            settings.BuildingPrefabs = paths.Select(Load<GameObject>).ToArray();
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();

            var scene = EditorSceneManager.OpenScene(DemoPath, OpenSceneMode.Single);
            // Save under a new path BEFORE modifying any scene object.
            Require(EditorSceneManager.SaveScene(scene, ScenePath), "Failed to create gameplay scene copy.");
            var placement = UnityEngine.Object.FindObjectOfType<HorizontalPlacementController>();
            Require(placement && placement.Session && placement.ContentRoot && placement.Square, "EasyAR scene references are missing.");
            var host = new GameObject("City Builder - Composition Root");
            var world = new GameObject("GameWorldRoot").transform;
            world.SetParent(placement.ContentRoot, false); world.localScale = Vector3.one;
            world.gameObject.SetActive(false);
            var game = host.AddComponent<CityGameController>(); game.Settings = settings; game.WorldRoot = world;
            var input = host.AddComponent<EasyARHandFrameSource>(); input.Settings = settings; input.Session = placement.Session;
            var hands = host.AddComponent<HandTrackingService>(); hands.InputSource = input;
            var wheel = host.AddComponent<HandColorWheel>(); wheel.Game = game; wheel.Settings = settings;
            var interaction = host.AddComponent<HandInteractionController>();
            interaction.Hands = hands; interaction.Game = game; interaction.Settings = settings; interaction.ColorWheel = wheel;
            var bridge = host.AddComponent<EasyARCityBridge>(); bridge.Placement = placement; bridge.Game = game; bridge.Interaction = interaction;
            bridge.PlacementStatusCard = placement.StatusTitle.transform.parent.gameObject;
            bridge.SessionNote = placement.PlaceButton.transform.parent.Find("Session Note").GetComponent<Text>();
            var diagnostic = host.AddComponent<CityBuilderDiagnostics>();
            diagnostic.InputSource = input; diagnostic.Hands = hands; diagnostic.Interaction = interaction;
            diagnostic.Game = game; diagnostic.Settings = settings; diagnostic.UIFont = placement.StatusDetail.font;
            // Keep the proven placement controls and camera/session configuration.
            var heading = bridge.PlacementStatusCard.transform.Find("Heading").GetComponent<Text>();
            heading.text = "手势城市 · EasyAR";
            CityTutorialSetup.Configure(game, bridge, interaction);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            PrepareAndroid();
            Validate();
            Debug.Log("[CityBuilder] Android gameplay scene created. Original EasyAR demo is preserved.");
        }

        private static void BindPrefab(string path, CityBuilderSettings settings)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (component && component.GetType().Name == "BuildingColorRandomizer") UnityEngine.Object.DestroyImmediate(component);
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    Material material = renderer.name.StartsWith("GroundTile") ? settings.FoundationMaterial :
                        renderer.name.StartsWith("Door") || renderer.name.StartsWith("Window") || renderer.name.StartsWith("Roof_Ridge") ?
                        settings.AccentMaterial : settings.ArchitectureMaterial;
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(_ => material).ToArray();
                }
                // One hit volume per entity; primitive meshes need no extra physics components.
                foreach (var collider in root.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(collider);
                var renderers = root.GetComponentsInChildren<Renderer>(true);
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
                var box = root.AddComponent<BoxCollider>();
                box.center = root.transform.InverseTransformPoint(bounds.center);
                box.size = root.transform.InverseTransformVector(bounds.size);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        [MenuItem("Tools/City Builder/2. Prepare Android APK")]
        public static void PrepareAndroid()
        {
            // Do not touch the application identifier or EasyAR License/config object.
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Low);
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath && s.path != DemoPath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(DemoPath, true));
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Tools/City Builder/3. Validate Gameplay and Android")]
        public static void Validate()
        {
            if (SceneManager.GetActiveScene().path != ScenePath) EditorSceneManager.OpenScene(ScenePath);
            var game = UnityEngine.Object.FindObjectOfType<CityGameController>();
            var bridge = UnityEngine.Object.FindObjectOfType<EasyARCityBridge>();
            var input = UnityEngine.Object.FindObjectOfType<EasyARHandFrameSource>();
            var hands = UnityEngine.Object.FindObjectOfType<HandTrackingService>();
            var interaction = UnityEngine.Object.FindObjectOfType<HandInteractionController>();
            Require(game && bridge && input && hands && interaction, "Gameplay component missing.");
            Require(game.Settings && game.Settings.MonumentPalette && game.WorldRoot && bridge.Placement && bridge.Game == game && bridge.Interaction == interaction &&
                hands.InputSource == input && input.Session == bridge.Placement.Session && interaction.Hands == hands &&
                interaction.Game == game && interaction.ColorWheel && interaction.ColorWheel.Game == game &&
                input.Settings == game.Settings && interaction.Settings == game.Settings && interaction.ColorWheel.Settings == game.Settings,
                "Gameplay references are incomplete.");
            Require(game.WorldRoot.parent == bridge.Placement.ContentRoot && game.WorldRoot.localScale == Vector3.one &&
                !game.WorldRoot.IsChildOf(bridge.Placement.Square), "City must be a scale-one sibling of placement Square.");
            var sources = input.Session.GetComponentsInChildren<FrameSource>(true).Where(s => !(s is FramePlayer)).ToArray();
            Require(sources.Length == 1 && sources[0] is MotionTrackerFrameSource, "Expected a single EasyAR live frame source.");
            Require(UnityEngine.Object.FindObjectsOfType<Camera>(true).Length == 1, "Unexpected additional camera.");
            Require(File.Exists("Assets/StreamingAssets/hand_landmarker.bytes"), "Hand model missing.");
            Require(File.Exists("Assets/Plugins/Android/arm64-v8a/libc++_shared.so"), "Android libc++ missing.");
            Require(File.Exists("Packages/com.github.homuler.mediapipe/Runtime/Plugins/Android/mediapipe_android.aar"), "MediaPipe Android AAR missing.");
            foreach (var prefab in game.Settings.BuildingPrefabs)
            {
                Require(prefab && prefab.GetComponent<Collider>(), "Building prefab or collider missing.");
                Require(!prefab.GetComponentsInChildren<MonoBehaviour>(true).Any(c => c && c.GetType().Name == "BuildingColorRandomizer"),
                    "Old randomizer must not override game color.");
                foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
                    foreach (var material in renderer.sharedMaterials)
                        Require(material && material.HasProperty("_Color") && AssetDatabase.GetAssetPath(material).StartsWith(ArtPath) &&
                            material.shader && !ShaderUtil.ShaderHasError(material.shader), "Art resource reference or shader import failed.");
            }
            Require(game.Settings.BaseFountainPrefab && game.Settings.BaseFountainPrefab.name == "CityFountain_Base" &&
                game.Settings.BaseFountainPrefab.GetComponent<Collider>(),
                "Locked fountain prefab or collision boundary missing.");
            Require(game.Settings.ResidentPrefabs != null && game.Settings.ResidentPrefabs.Length >= 5,
                "At least five resident expression prefabs are required.");
            foreach (var resident in game.Settings.ResidentPrefabs)
                Require(resident && resident.GetComponent<ResidentView>() && resident.GetComponent<ResidentView>().Body &&
                    resident.GetComponent<ResidentView>().Face, "Resident prefab or face binding missing.");
            foreach (var renderer in game.Settings.BaseFountainPrefab.GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.sharedMaterials)
                    Require(material && material.shader && material.shader.name == "MonumentRender/Surface" && !ShaderUtil.ShaderHasError(material.shader),
                        "Locked fountain does not use the Monument architecture shader.");
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0, "Missing script: " + t.name);
            Require(EditorBuildSettings.scenes.First(s => s.enabled).path == ScenePath, "Gameplay must be the first enabled build scene.");
            Require(PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) == ScriptingImplementation.IL2CPP &&
                PlayerSettings.Android.targetArchitectures == AndroidArchitecture.ARM64 && (int)PlayerSettings.Android.minSdkVersion >= 24 &&
                !EditorUserBuildSettings.buildAppBundle, "Android APK settings are not ready.");
            CityBuilderChecks.Run();
            Debug.Log("[CityBuilder] Gameplay references, single camera, art bindings, Android settings and core checks passed.");
        }

        [MenuItem("Tools/City Builder/Validate Android Player Scripts (No APK)")]
        public static void ValidateAndroidScripts()
        {
            Validate();
            const string output = "Library/CityBuilderAndroidScripts";
            Directory.CreateDirectory(output);
            var result = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings {
                group = BuildTargetGroup.Android, target = BuildTarget.Android,
                options = ScriptCompilationOptions.DevelopmentBuild | ScriptCompilationOptions.Assertions
            }, output);
            Require(result.assemblies != null && result.assemblies.Count > 0, "Android player script compilation failed.");
            Require(File.Exists(output + "/Assembly-CSharp.dll") && File.Exists(output + "/CityBuilder.Core.dll") &&
                File.Exists(output + "/Mediapipe.Runtime.dll"), "Expected Android player assemblies were not produced.");
            Debug.Log("[CityBuilder] Android player scripts compiled, including device-only native initialization. No APK built.");
        }

        [MenuItem("Tools/City Builder/4. Build Android APK")]
        public static void BuildAndroidApk()
        {
            PrepareAndroid(); Validate();
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                throw new BuildFailedException("Install Android Build Support for this Unity editor.");
            var easyarSettings = AssetDatabase.FindAssets("t:EasyARSettings").Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<EasyARSettings>).Single();
            if (string.IsNullOrWhiteSpace(easyarSettings.LicenseKey)) throw new BuildFailedException("EasyAR License is empty.");
            Directory.CreateDirectory("Builds/Android");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { ScenePath, DemoPath }, locationPathName = "Builds/Android/CityBuilder-16.apk",
                target = BuildTarget.Android, options = BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded) throw new BuildFailedException("Android gameplay APK build failed. See Editor log.");
            Debug.Log("[CityBuilder] APK: " + report.summary.outputPath);
        }
        private static T Load<T>(string path) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!asset) throw new InvalidOperationException("Asset missing: " + path);
            return asset;
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
