using System;
using System.IO;
using System.Linq;
using IndependentFeatures.Recognition;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Player;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace IndependentFeatures.Editor
{
    public static class IndependentFeaturesSetup
    {
        public const string AcceptanceScene = "Assets/Scenes/IndependentFeatures_Acceptance.unity";
        public const string WorkshopScene = "Assets/Scenes/ModuleWorkshop_Standalone.unity";
        public const string CityScene = "Assets/Scenes/EasyAR_CityBuilder.unity";
        private const string Art = "Assets/MonumentRender/Generated/MonumentKit/";
        private const string Presentation = "Assets/IndependentFeatures/Presentation/";
        private static Font Font => AssetDatabase.LoadAssetAtPath<Font>("Assets/ARPlacement/Fonts/NotoSansCJKsc-Regular.otf");

        [MenuItem("Tools/Independent Features/1. Create Independent Acceptance Scenes")]
        public static void Setup()
        {
            Directory.CreateDirectory(Presentation); AssetDatabase.Refresh();
            if (!File.Exists(AcceptanceScene)) MakeAcceptanceScene();
            if (!File.Exists(WorkshopScene)) MakeWorkshopScene();
            var scenes = EditorBuildSettings.scenes.ToList();
            // Keep the user's existing startup scene and original demo enable/disable flags.
            if (!scenes.Any(s => s.path == AcceptanceScene)) scenes.Add(new EditorBuildSettingsScene(AcceptanceScene, true));
            if (!scenes.Any(s => s.path == WorkshopScene)) scenes.Add(new EditorBuildSettingsScene(WorkshopScene, false));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("[IndependentFeatures] Created standalone Android classification and Editor module scenes. Existing scenes were not overwritten.");
        }

        private static void InNewScene(string path, Action<Scene> build)
        {
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                build(scene);
                if (!EditorSceneManager.SaveScene(scene, path)) throw new InvalidOperationException("Could not save scene: " + path);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
        }
        private static Camera Camera(string label)
        {
            var camera = new GameObject(label, typeof(Camera)).GetComponent<Camera>();
            camera.tag = "MainCamera"; camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.035f, .055f, .08f); camera.nearClipPlane = .01f;
            camera.farClipPlane = 20; camera.allowHDR = false;
            return camera;
        }
        private static void MakeAcceptanceScene() => InNewScene(AcceptanceScene, scene => {
            var camera = Camera("Standalone UI Camera"); camera.transform.position = new Vector3(0, 0, -10);
            RenderSettings.skybox = null;
            var host = new GameObject("Independent Classification");
            var classifier = host.AddComponent<ElementClassifierService>();
            var input = host.AddComponent<StandaloneCameraInput>(); input.Classifier = classifier;
            var ui = host.AddComponent<AcceptanceSceneUI>(); ui.Classifier = classifier; ui.CameraInput = input;
            var canvas = new GameObject("Acceptance UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920); scaler.matchWidthOrHeight = 0;
            var safeArea = Rect("Safe Area", canvas.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            safeArea.gameObject.AddComponent<SafeAreaView>();
            var viewport = Rect("Viewport", safeArea, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            viewport.gameObject.AddComponent<Image>().color = new Color(.035f, .055f, .08f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var safe = Rect("Content", viewport, new Vector2(0, 1), Vector2.one, new Vector2(0, -1920), Vector2.zero);
            safe.pivot = new Vector2(.5f, 1);
            var scroll = safeArea.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport; scroll.content = safe; scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            Text("Heading", safe, "独立功能验收 · 图像分类", 42, 42, 18, 996, 70);
            Text("Subtitle", safe, "stone / water / leaf · 单相机 · CPU 推理 · 无 AR 依赖", 27, 42, 95, 996, 65);
            var previewArea = TopRect("Camera Preview Area", safe, 42, 180, 996, 660);
            previewArea.gameObject.AddComponent<Image>().color = new Color(.015f, .025f, .04f);
            input.PreviewArea = previewArea;
            var imageRect = Rect("Camera Image", previewArea, Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, Vector2.zero);
            input.Preview = imageRect.gameObject.AddComponent<RawImage>(); input.Preview.raycastTarget = false; input.Preview.enabled = false;
            ui.ResultText = Text("Result", safe, "等待有效分类结果", 48, 42, 866, 996, 90);
            var thumb = TopRect("Actual Model Input", safe, 42, 983, 260, 260);
            ui.ModelInput = thumb.gameObject.AddComponent<RawImage>(); ui.ModelInput.raycastTarget = false; ui.ModelInput.color = Color.white;
            Text("Input Description", safe, "实际输入 224×224\n整幅图缩放 / RGB /255", 25, 42, 1255, 300, 88);
            ui.ScoreTexts = new Text[3];
            ui.ScoreBars = new Image[3];
            var colors = new[] { new Color(.73f, .63f, .48f), new Color(.22f, .6f, .9f), new Color(.3f, .75f, .4f) };
            for (int i = 0; i < 3; i++)
            {
                ui.ScoreTexts[i] = Text("Score Label " + i, safe, new[] { "stone", "water", "leaf" }[i] + "    --", 32, 352, 980 + 73 * i, 650, 44);
                var track = TopRect("Score Track " + i, safe, 352, 1028 + 73 * i, 650, 9);
                track.gameObject.AddComponent<Image>().color = new Color(.15f, .2f, .27f);
                var bar = Rect("Score Fill", track, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
                bar.type = Image.Type.Simple; bar.rectTransform.anchorMax = new Vector2(0, 1); bar.color = colors[i];
                ui.ScoreBars[i] = bar;
            }
            ui.StatusText = Text("Model Status", safe, "Starting", 26, 42, 1360, 996, 100);
            ui.DiagnosticsText = Text("Input Status", safe, "等待相机", 24, 42, 1470, 996, 155);
            Button("Restart Camera", safe, "重启相机", 42, 1640, 310, ui.RetryCamera);
            Button("Switch Camera", safe, "切换相机", 385, 1640, 310, ui.ChangeCamera);
            Button("Reload Model", safe, "重载模型", 728, 1640, 310, ui.RetryModel);
            Button("Open City", safe, "进入已完成的城市玩法", 42, 1748, 996, ui.OpenCity);
            Text("Acceptance Note", safe, "用真实石头、水、树叶观察结果；该场景不发放库存奖励。", 24, 42, 1846, 996, 60);
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        });

        private static void MakeWorkshopScene() => InNewScene(WorkshopScene, scene => {
            RenderSettings.skybox = null; RenderSettings.ambientLight = Color.white;
            var camera = Camera("Module Workshop Camera");
            var host = new GameObject("Module Workshop");
            var history = host.AddComponent<BuildMoveHistory>();
            var snap = host.AddComponent<ModuleSnapper>();
            var controller = host.AddComponent<ModuleWorkshopController>(); controller.WorldCamera = camera; controller.History = history; controller.Snapper = snap;
            var factory = host.AddComponent<ModuleWorkshopFactory>(); factory.Controller = controller;
            factory.BodyMaterial = AssetDatabase.LoadAssetAtPath<Material>(Art + "Architecture.mat");
            factory.ModulesRoot = new GameObject("Modules").transform;
            factory.ResetModules();
            var orbit = camera.gameObject.AddComponent<WorkshopOrbitCamera>(); orbit.Controller = controller; orbit.ApplyPose();
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.name = "BuildGround - 1m";
            ground.transform.localScale = new Vector3(.1f, 1, .1f);
            ground.GetComponent<Renderer>().sharedMaterial = GridMaterial();
            var hud = host.AddComponent<ModuleWorkshopHUD>(); hud.Controller = controller; hud.Factory = factory; hud.UIFont = Font;
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        });
        private static Material GridMaterial()
        {
            string path = Presentation + "WorkshopGrid.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;
            var texture = new Texture2D(16, 16, TextureFormat.RGBA32, false) { name = "1cm grid", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            var colors = new Color[256];
            for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++) colors[y * 16 + x] = x == 0 || y == 0 ? new Color(.5f, .55f, .6f) : new Color(.18f, .22f, .27f);
            texture.SetPixels(colors); texture.Apply(); AssetDatabase.CreateAsset(texture, Presentation + "WorkshopGrid.asset");
            material = new Material(AssetDatabase.LoadAssetAtPath<Material>(Art + "Foundation.mat")) { name = "Workshop Grid (art material reference copy)" };
            material.SetTexture("_MainTex", texture); material.SetTextureScale("_MainTex", Vector2.one * 100);
            AssetDatabase.CreateAsset(material, path); return material;
        }

        [MenuItem("Tools/Independent Features/2. Open Android Acceptance Scene")]
        public static void OpenAcceptance()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(AcceptanceScene);
        }
        [MenuItem("Tools/Independent Features/3. Open Module Workshop (Editor)")]
        public static void OpenWorkshop()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(WorkshopScene);
        }
        [MenuItem("Tools/Independent Features/4. Validate Independent Features")]
        public static void Validate()
        {
            foreach (string path in new[] { AcceptanceScene, WorkshopScene })
            {
                var existing = SceneManager.GetSceneByPath(path);
                bool alreadyLoaded = existing.IsValid() && existing.isLoaded;
                var scene = alreadyLoaded ? existing : EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    var all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
                    foreach (var t in all) Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0, "Missing script: " + t.name);
                    Require(all.Count(t => t.GetComponent<Camera>()) == 1, "Expected one render camera per independent scene.");
                    Require(!all.SelectMany(t => t.GetComponents<MonoBehaviour>()).Any(c => c &&
                        (c.GetType().FullName == "easyar.ARSession" || c.GetType().FullName == "CityBuilder.HandTrackingService")),
                        "Independent scene unexpectedly starts EasyAR/MediaPipe.");
                    if (path == AcceptanceScene)
                    {
                        var ui = all.Select(t => t.GetComponent<AcceptanceSceneUI>()).First(c => c);
                        Require(ui.Classifier && ui.CameraInput && ui.CameraInput.Classifier == ui.Classifier && ui.CameraInput.Preview &&
                            ui.ModelInput && ui.StatusText && ui.ResultText && ui.DiagnosticsText && ui.ScoreBars.Length == 3, "Classification references missing.");
                    }
                    else
                    {
                        var modules = all.Select(t => t.GetComponent<BuildModule>()).Where(c => c).ToArray();
                        Require(modules.Length == 3 && modules.Sum(m => m.connectors.Count) == 14, "Module geometry or connector count missing.");
                        Require(!all.Any(t => t.GetComponent<StandaloneCameraInput>() || t.GetComponent<ElementClassifierService>()), "Workshop must not start image inference.");
                    }
                }
                finally { if (!alreadyLoaded) EditorSceneManager.CloseScene(scene, true); }
            }
            var importer = (PluginImporter)AssetImporter.GetAtPath("Packages/com.github.asus4.tflite/Plugins/Android/tensorflow-lite.aar");
            Require(importer && importer.GetCompatibleWithPlatform(BuildTarget.Android) && importer.GetPlatformData(BuildTarget.Android, "CPU") != "ARMv7", "TFLite AAR must be enabled for ARM64.");
            var helper = (PluginImporter)AssetImporter.GetAtPath("Packages/com.github.asus4.tflite/Plugins/tflite_unity_helper.cpp");
            Require(helper && helper.GetCompatibleWithPlatform(BuildTarget.Android), "Android IL2CPP error reporter helper missing.");
            IndependentFeaturesChecks.Run();
            Debug.Log("[IndependentFeatures] Scene references and independent module checks passed.");
        }
        public static void ValidateAndroidScripts()
        {
            Validate();
            const string output = "Library/IndependentFeaturesAndroidScripts"; Directory.CreateDirectory(output);
            var result = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings {
                group = BuildTargetGroup.Android, target = BuildTarget.Android,
                options = ScriptCompilationOptions.DevelopmentBuild | ScriptCompilationOptions.Assertions
            }, output);
            Require(result.assemblies != null && result.assemblies.Count > 0 && File.Exists(output + "/TensorFlowLite.dll") &&
                File.Exists(output + "/IndependentFeatures.Recognition.dll") && File.Exists(output + "/ModuleWorkshop.Runtime.dll"), "Android player scripts were not produced.");
            Debug.Log("[IndependentFeatures] Android Player scripts compiled. No APK was built.");
        }
        public static void SetupAndValidateBatch()
        {
            Setup(); ValidateAndroidScripts();
        }
        [MenuItem("Tools/Independent Features/5. Build Android Acceptance APK")]
        public static void BuildAcceptanceApk()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android)) throw new BuildFailedException("Android Build Support is not installed.");
            Validate();
            Directory.CreateDirectory("Builds/Android");
            bool previousBundle = EditorUserBuildSettings.buildAppBundle;
            bool previousExport = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            BuildReport report;
            try
            {
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    scenes = new[] { AcceptanceScene, CityScene }, target = BuildTarget.Android,
                    locationPathName = "Builds/Android/IndependentFeatures-Acceptance.apk", options = BuildOptions.Development
                });
            }
            finally
            {
                EditorUserBuildSettings.buildAppBundle = previousBundle;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = previousExport;
            }
            if (report.summary.result != BuildResult.Succeeded) throw new BuildFailedException("Acceptance APK build failed; see Editor log.");
            Debug.Log("[IndependentFeatures] APK: " + report.summary.outputPath);
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); r.SetParent(parent, false);
            r.anchorMin = min; r.anchorMax = max; r.offsetMin = offsetMin; r.offsetMax = offsetMax; return r;
        }
        private static RectTransform TopRect(string name, Transform parent, float x, float y, float width, float height)
            => Rect(name, parent, new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -y - height), new Vector2(x + width, -y));
        private static Text Text(string name, Transform parent, string value, int size, float x, float y, float width, float height)
        {
            var text = TopRect(name, parent, x, y, width, height).gameObject.AddComponent<Text>();
            text.font = Font; text.fontSize = size; text.text = value; text.color = new Color(.86f, .92f, .97f);
            text.raycastTarget = false; text.verticalOverflow = VerticalWrapMode.Overflow; return text;
        }
        private static void Button(string name, Transform parent, string label, float x, float y, float width, UnityEngine.Events.UnityAction action)
        {
            var rect = TopRect(name, parent, x, y, width, 82);
            var image = rect.gameObject.AddComponent<Image>(); image.color = new Color(.1f, .4f, .5f);
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, action);
            var textRect = Rect("Label", rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var text = textRect.gameObject.AddComponent<Text>(); text.font = Font; text.text = label; text.fontSize = 31;
            text.color = Color.white; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
