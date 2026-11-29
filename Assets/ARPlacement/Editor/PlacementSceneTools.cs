using System;
using System.IO;
using System.Linq;
using ARPlacement;
using easyar;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;

namespace ARPlacement.Editor
{
    public static class PlacementSceneTools
    {
        public const string ScenePath = "Assets/Scenes/EasyAR_HorizontalPlacementTest.unity";
        public const string DefaultApkPath = "Builds/Android/EasyAR-HorizontalPlacement.apk";
        private const string ArtFolder = "Assets/ARPlacement/Art";
        private const string FontPath = "Assets/ARPlacement/Fonts/NotoSansCJKsc-Regular.otf";
        private static Font uiFont;

        [MenuItem("Tools/AR Placement/Create Test Scene")]
        public static void CreateTestScene()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(ArtFolder);
            Directory.CreateDirectory("Assets/Scenes");
            AssetDatabase.Refresh();
            uiFont = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            if (!uiFont) throw new InvalidOperationException("Chinese UI font is missing: " + FontPath);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            RenderSettings.ambientLight = Color.white;

            var cameraObject = new GameObject("AR Camera", typeof(Camera));
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.035f, 0.055f, 0.075f);
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 100f;
            camera.allowHDR = false;
            camera.allowMSAA = false;

            var sessionObject = ARSessionFactory.CreateSession();
            sessionObject.name = "AR Session - EasyAR SLAM";
            var session = sessionObject.GetComponent<ARSession>();
            session.CenterMode = ARSession.ARCenterMode.SessionOrigin;
            var source = ARSessionFactory.AddFrameSource<MotionTrackerFrameSource>(sessionObject).GetComponent<MotionTrackerFrameSource>();
            source.DesiredTrackingMode = MotionTrackerCameraDeviceTrackingMode.SLAM;
            source.DesiredMinQualityLevel = MotionTrackerCameraDeviceQualityLevel.Limited;
            source.CameraCandidate = camera;
            session.AssembleOptions.FrameSource = AssembleOptions.FrameSourceSelection.Manual;
            session.AssembleOptions.SpecifiedFrameSource = source;

            var origin = ARSessionFactory.CreateOrigin();
            origin.name = "Session Origin";
            var content = new GameObject("Placement Content").transform;
            content.SetParent(origin.transform, false);
            var square = new GameObject("Square - 30 cm", typeof(MeshFilter), typeof(MeshRenderer));
            square.transform.SetParent(content, false);
            square.transform.localScale = Vector3.one * 0.30f;
            square.GetComponent<MeshFilter>().sharedMesh = GetOrCreateSquareMesh();
            var squareRenderer = square.GetComponent<MeshRenderer>();
            squareRenderer.sharedMaterial = GetOrCreateMaterial();
            squareRenderer.shadowCastingMode = ShadowCastingMode.Off;
            squareRenderer.receiveShadows = false;
            squareRenderer.enabled = false;

            var controller = new GameObject("Placement Controller").AddComponent<HorizontalPlacementController>();
            controller.Session = session;
            controller.ContentRoot = content;
            controller.Square = square.transform;
            controller.SquareRenderer = squareRenderer;
            CreateInterface(controller);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("Could not save test scene.");
            ConfigureAndroid();
            AssetDatabase.SaveAssets();
            ValidateScene();
            CaptureInterfacePreview();
            Selection.activeGameObject = controller.gameObject;
            Debug.Log("[ARPlacement] Scene created: " + ScenePath);
        }

        [MenuItem("Tools/AR Placement/Configure Android APK")]
        public static void ConfigureAndroid()
        {
            // Preserve the effective identifier: changing it can invalidate the user's License.
            var identifier = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            if (string.IsNullOrWhiteSpace(identifier)) identifier = "com.DefaultCompany.AREasyAR";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, identifier);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.Android.androidTVCompatibility = false;
            PlayerSettings.Android.useCustomKeystore = false;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Low);
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();

            var settings = LoadEasyARSettings();
            // No ARCore/AREngine libraries or hardware requirements in this self-tracking test.
            settings.ARCoreSDK = EasyARSettings.ARCoreType.External;
            settings.AREngineSDK = EasyARSettings.AREngineType.Disabled;
            EditorBuildSettings.AddConfigObject("EasyAR.Settings", settings, true);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Tools/AR Placement/Validate Scene and Settings")]
        public static void ValidateScene()
        {
            if (SceneManager.GetActiveScene().path != ScenePath) EditorSceneManager.OpenScene(ScenePath);
            var controller = UnityEngine.Object.FindObjectOfType<HorizontalPlacementController>();
            Require(controller && controller.Session && controller.ContentRoot && controller.Square && controller.SquareRenderer,
                "Placement scene references are missing.");
            Require(controller.PlaceButton && controller.ButtonLabel && controller.StatusTitle && controller.StatusDetail && controller.Diagnostics && controller.Reticle,
                "Placement UI references are missing.");
            Require(controller.StatusDetail.font && controller.StatusDetail.font.HasCharacter('平'), "Chinese UI font is not usable.");
            Require(controller.Session.CenterMode == ARSession.ARCenterMode.SessionOrigin, "Expected SessionOrigin.");
            // Match EasyAR's assembler: FramePlayer is a required playback component
            // that is deliberately excluded from live source candidates.
            var sources = controller.Session.GetComponentsInChildren<FrameSource>(true).Where(s => !(s is FramePlayer)).ToArray();
            Require(sources.Length == 1 && sources[0] is MotionTrackerFrameSource, "Expected exactly one EasyAR motion tracker.");
            var source = (MotionTrackerFrameSource)sources[0];
            Require(source.enabled && controller.Session.AssembleOptions.FrameSource == AssembleOptions.FrameSourceSelection.Manual &&
                    controller.Session.AssembleOptions.SpecifiedFrameSource == source, "Expected explicit live source selection.");
            Require(source.DesiredTrackingMode.OnSome && source.DesiredTrackingMode.Value == MotionTrackerCameraDeviceTrackingMode.SLAM,
                "Expected explicit SLAM mode.");
            Require(source.CameraCandidate && !controller.Square.IsChildOf(source.CameraCandidate.transform), "Content must not follow the camera hierarchy.");
            Require(Mathf.Approximately(controller.Square.localScale.x, controller.SquareSize), "Square scale must represent metres.");
            Require(controller.SquareRenderer.sharedMaterial && controller.SquareRenderer.sharedMaterial.shader &&
                    !ShaderUtil.ShaderHasError(controller.SquareRenderer.sharedMaterial.shader), "Placement shader failed to compile.");
            Require(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == ScenePath), "Test scene is not in Build Settings.");
            Require(PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) == ScriptingImplementation.IL2CPP &&
                    PlayerSettings.Android.targetArchitectures == AndroidArchitecture.ARM64, "Expected IL2CPP + ARM64.");
            Require((int)PlayerSettings.Android.minSdkVersion >= 24 && !EditorUserBuildSettings.buildAppBundle, "Expected API 24+ and APK.");
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                    Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject) == 0,
                        "Missing script: " + transform.name);
            Debug.Log("[ARPlacement] Scene and Android settings validation passed.");
        }

        [MenuItem("Tools/AR Placement/Build Android APK")]
        public static void BuildAndroidApk()
        {
            ConfigureAndroid();
            ValidateScene();
            var settings = LoadEasyARSettings();
            if (string.IsNullOrWhiteSpace(settings.LicenseKey))
                throw new BuildFailedException("EasyAR License is empty in Project Settings > EasyAR.");
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                throw new BuildFailedException("Android Build Support is not installed.");
            Directory.CreateDirectory("Builds/Android");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = DefaultApkPath,
                target = BuildTarget.Android,
                options = BuildOptions.Development
            });
            var summary = report.summary;
            File.WriteAllText("Builds/Android/BuildResult.txt",
                $"Result: {summary.result}\nErrors: {summary.totalErrors}\nWarnings: {summary.totalWarnings}\nBytes: {summary.totalSize}\nTime: {summary.totalTime}\nAPK: {summary.outputPath}\n");
            if (summary.result != BuildResult.Succeeded) throw new BuildFailedException("Android APK build failed. See the Unity build log.");
            Debug.Log("[ARPlacement] APK built: " + summary.outputPath);
        }

        // Safe, explicit file requests let a running editor perform work after script import.
        // Nothing runs unless Library/ARPlacement.request exists.
        [InitializeOnLoadMethod]
        private static void RegisterRequests() => EditorApplication.update += ProcessRequest;

        private static void ProcessRequest()
        {
            const string requestPath = "Library/ARPlacement.request";
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(requestPath)) return;
            var command = File.ReadAllText(requestPath).Trim();
            File.Delete(requestPath);
            try
            {
                switch (command)
                {
                    case "create": CreateTestScene(); break;
                    case "create-build": CreateTestScene(); BuildAndroidApk(); break;
                    case "validate": ValidateScene(); break;
                    case "preview": CaptureInterfacePreview(); break;
                    case "configure-package":
                        var packageName = File.ReadAllText("Library/ARPlacement.packageName").Trim();
                        if (!System.Text.RegularExpressions.Regex.IsMatch(packageName, @"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+$"))
                            throw new ArgumentException("Invalid Android package name.");
                        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, packageName);
                        ConfigureAndroid();
                        File.Delete("Library/ARPlacement.packageName");
                        break;
                    case "build": BuildAndroidApk(); break;
                    default: throw new ArgumentException("Unknown placement request.");
                }
                File.WriteAllText("Library/ARPlacement.result", command + ": succeeded");
            }
            catch (Exception exception)
            {
                File.WriteAllText("Library/ARPlacement.result", command + ": failed\n" + exception);
                Debug.LogException(exception);
            }
        }

        private static EasyARSettings LoadEasyARSettings()
        {
            var path = AssetDatabase.FindAssets("t:EasyARSettings").Select(AssetDatabase.GUIDToAssetPath).Single();
            return AssetDatabase.LoadAssetAtPath<EasyARSettings>(path);
        }

        [MenuItem("Tools/AR Placement/Capture Interface Preview")]
        public static void CaptureInterfacePreview()
        {
            var canvas = UnityEngine.Object.FindObjectOfType<HorizontalPlacementController>().PlaceButton.GetComponentInParent<Canvas>();
            var mode = canvas.renderMode;
            var camera = canvas.worldCamera;
            var planeDistance = canvas.planeDistance;
            var previousTarget = RenderTexture.active;
            var previewObject = new GameObject("Temporary UI Preview Camera", typeof(Camera)) { hideFlags = HideFlags.HideAndDontSave };
            var previewCamera = previewObject.GetComponent<Camera>();
            var target = new RenderTexture(540, 960, 24);
            var pixels = new Texture2D(540, 960, TextureFormat.RGB24, false);
            try
            {
                previewCamera.clearFlags = CameraClearFlags.SolidColor;
                previewCamera.backgroundColor = new Color(0.08f, 0.12f, 0.15f);
                previewCamera.orthographic = true;
                previewCamera.orthographicSize = 5;
                previewCamera.nearClipPlane = 0.01f;
                previewCamera.farClipPlane = 10;
                previewCamera.transform.position = new Vector3(0, 0, -100);
                previewCamera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = previewCamera;
                canvas.planeDistance = 1;
                Canvas.ForceUpdateCanvases();
                previewCamera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 540, 960), 0, 0);
                pixels.Apply();
                Directory.CreateDirectory("Builds/Validation");
                File.WriteAllBytes("Builds/Validation/Placement-UI.png", pixels.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode = mode;
                canvas.worldCamera = camera;
                canvas.planeDistance = planeDistance;
                RenderTexture.active = previousTarget;
                previewCamera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(previewObject);
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                Canvas.ForceUpdateCanvases();
            }
        }

        private static Mesh GetOrCreateSquareMesh()
        {
            var path = ArtFolder + "/HorizontalSquare.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh) return mesh;
            mesh = new Mesh
            {
                name = "Unit square in XZ",
                vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(0.5f, 0, -0.5f) },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
                triangles = new[] { 0, 1, 2, 0, 2, 3 }
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static Material GetOrCreateMaterial()
        {
            var path = ArtFolder + "/PlacementSquare.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;
            var shader = Shader.Find("ARPlacement/HorizontalSquare");
            if (!shader) throw new InvalidOperationException("Placement square shader is missing.");
            material = new Material(shader) { name = "Placement square - double sided" };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void CreateInterface(HorizontalPlacementController controller)
        {
            var canvasObject = new GameObject("Placement UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.matchWidthOrHeight = 0.5f;
            var safe = Rect("Safe Area", canvasObject.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            safe.gameObject.AddComponent<SafeAreaPanel>();

            var top = Panel("Status Card", safe, new Vector2(0, 1), Vector2.one, new Vector2(36, -310), new Vector2(-36, -28));
            Label("Heading", top, "水平面放置测试", 30, new Vector2(28, -62), new Vector2(-28, -4), TextAnchor.MiddleLeft);
            controller.StatusTitle = Label("Status Title", top, "请缓慢移动手机", 44, new Vector2(28, -136), new Vector2(-28, -66), TextAnchor.MiddleLeft);
            controller.StatusDetail = Label("Instructions", top, "向下观察有纹理的地面或桌面，并缓慢左右平移。", 30, new Vector2(28, -262), new Vector2(-28, -144), TextAnchor.UpperLeft);
            controller.StatusDetail.color = new Color(0.78f, 0.85f, 0.91f);

            // Reticle stays at the true screen centre, independently of safe-area insets.
            var reticleRect = Rect("Centre Reticle", canvasObject.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-19, -19), new Vector2(19, 19));
            var outline = reticleRect.gameObject.AddComponent<Image>();
            outline.color = new Color(0, 0, 0, 0.7f);
            outline.raycastTarget = false;
            var dotRect = Rect("Centre Dot", reticleRect, Vector2.zero, Vector2.one, new Vector2(6, 6), new Vector2(-6, -6));
            controller.Reticle = dotRect.gameObject.AddComponent<Image>();
            controller.Reticle.color = new Color(1, 0.74f, 0.28f);
            controller.Reticle.raycastTarget = false;

            var bottom = Panel("Controls Card", safe, Vector2.zero, new Vector2(1, 0), new Vector2(36, 28), new Vector2(-36, 346));
            controller.Diagnostics = Label("Diagnostics", bottom, "EasyAR 自有 SLAM\n正在等待相机与空间跟踪", 25, new Vector2(28, -92), new Vector2(-28, -18), TextAnchor.UpperLeft);
            controller.Diagnostics.color = new Color(0.67f, 0.77f, 0.84f);
            var buttonRect = Rect("Fix or Reposition", bottom, Vector2.zero, new Vector2(1, 0), new Vector2(24, 72), new Vector2(-24, 206));
            var image = buttonRect.gameObject.AddComponent<Image>();
            image.color = new Color(0.08f, 0.65f, 0.55f);
            var button = buttonRect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colours = button.colors;
            colours.disabledColor = new Color(0.4f, 0.46f, 0.49f, 0.6f);
            colours.pressedColor = new Color(0.6f, 0.85f, 0.8f);
            button.colors = colours;
            button.interactable = false;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            controller.PlaceButton = button;
            var labelRect = Rect("Button Label", buttonRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            controller.ButtonLabel = AddText(labelRect, "固定当前位置", 38, TextAnchor.MiddleCenter);
            var footnote = Rect("Session Note", bottom, Vector2.zero, new Vector2(1, 0), new Vector2(24, 16), new Vector2(-24, 62));
            AddText(footnote, "30 cm 正方形  ·  仅本次运行保留位置", 24, TextAnchor.MiddleCenter).color = new Color(0.67f, 0.77f, 0.84f);

            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            return rect;
        }

        private static RectTransform Panel(string name, Transform parent, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            var rect = Rect(name, parent, min, max, offsetMin, offsetMax);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.025f, 0.045f, 0.065f, 0.87f);
            image.raycastTarget = false;
            return rect;
        }

        private static Text Label(string name, Transform parent, string value, int size, Vector2 offsetMin, Vector2 offsetMax, TextAnchor alignment)
            => AddText(Rect(name, parent, new Vector2(0, 1), Vector2.one, offsetMin, offsetMax), value, size, alignment);

        private static Text AddText(RectTransform rect, string value, int size, TextAnchor alignment)
        {
            var text = rect.gameObject.AddComponent<Text>();
            text.font = uiFont;
            text.text = value;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = Color.white;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
