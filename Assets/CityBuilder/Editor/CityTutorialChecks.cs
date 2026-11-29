using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CityBuilder.Editor
{
    public static class CityTutorialChecks
    {
        private static int assertions;
        [MenuItem("Tools/City Builder/Tutorial/Run Tutorial Checks")]
        public static void Run()
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != CityBuilderSetup.ScenePath)
                EditorSceneManager.OpenScene(CityBuilderSetup.ScenePath);
            assertions = 0; Gestures(); Progression(); SceneAndPanels();
            Debug.Log($"[CityTutorialChecks] PASS: {assertions} assertions (thumb geometry, timed confirmation, resumption, completion, scene UI and panel layout).");
        }

        private static void Check(bool condition, string description)
        { assertions++; if (!condition) throw new InvalidOperationException("City tutorial: " + description); }

        private static Vector3[] ThumbPose()
        {
            var p = new Vector3[21];
            p[0] = Vector3.zero; p[1] = new Vector3(-.3f, .25f, 0);
            p[2] = new Vector3(-.55f, .65f, 0); p[3] = new Vector3(-.65f, 1.2f, 0); p[4] = new Vector3(-.75f, 1.8f, 0);
            for (int finger = 0; finger < 4; finger++)
            {
                int mcp = 5 + finger * 4; float x = -.3f + finger * .25f;
                p[mcp] = new Vector3(x, 1, 0); p[mcp + 1] = new Vector3(x, 1.3f, 0);
                p[mcp + 2] = new Vector3(x, .9f, -.15f); p[mcp + 3] = new Vector3(x, .65f, -.2f);
            }
            return p;
        }
        private static Vector2[] ScreenPose(Vector3[] p, bool mirror = false) =>
            p.Select(v => new Vector2(500 + v.x * (mirror ? -120 : 120), 400 + v.y * 120)).ToArray();

        private static void Gestures()
        {
            var p = ThumbPose();
            Check(HandGestureState.IsThumbsUp(p, ScreenPose(p)), "upright thumb and four curled fingers accepted");
            Check(HandGestureState.IsThumbsUp(p, ScreenPose(p, true)), "display mirror retains yes");
            var sideways = ScreenPose(p).Select(v => new Vector2(v.y, -v.x)).ToArray();
            Check(!HandGestureState.IsThumbsUp(p, sideways), "sideways thumb rejected");
            Check(!HandGestureState.IsThumbsUp(p, ScreenPose(p).Select(v => new Vector2(v.x, -v.y)).ToArray()), "thumb down rejected");
            for (int tip = 8; tip <= 20; tip += 4)
            {
                var open = (Vector3[])p.Clone(); open[tip] = open[tip - 2] + Vector3.up * .8f;
                Check(!HandGestureState.IsThumbsUp(open, ScreenPose(open)), "each of the four fingers must curl: " + tip);
            }
            var bent = (Vector3[])p.Clone(); bent[4] = bent[2] + Vector3.right * .2f;
            Check(!HandGestureState.IsThumbsUp(bent, ScreenPose(bent)), "closed fist rejected");
            Check(!HandGestureState.IsThumbsUp(new Vector3[21], new Vector2[21]), "missing hand rejected");
            var settings = ScriptableObject.CreateInstance<CityBuilderSettings>();
            try
            {
                var state = new HandGestureState();
                state.Feed(p, ScreenPose(p), 0, settings); Check(!state.ThumbsUp, "single sample cannot confirm yes");
                state.Feed(p, ScreenPose(p), .05f, settings); Check(state.ThumbsUp && !state.Pinching && !state.Pointing, "yes is distinct from pinch and pointing");
                state.Reset(); Check(!state.ThumbsUp, "lost hand clears yes");
            }
            finally { Object.DestroyImmediate(settings); }
        }

        private static void Progression()
        {
            var progress = new CityTutorialProgress(0); progress.Present(10);
            progress.Feed(false, 10);
            for (int i = 1; i < 60; i++) Check(!progress.Feed(true, 10 + i * .05f), "three second reading lock");
            Check(!progress.Feed(true, 13), "hold begins only after lock");
            Check(!progress.Feed(true, 13.15f), "brief yes rejected");
            Check(progress.Feed(true, 13.35f) && progress.Page == 1, "stable yes advances exactly one page");
            progress.Present(14);
            for (int i = 0; i <= 80; i++) Check(!progress.Feed(true, 14 + i * .05f), "held yes cannot skip the next page");
            progress.Feed(false, 18.1f); progress.Feed(true, 18.2f); progress.LoseHand();
            Check(!progress.Feed(true, 18.6f), "missing hand resets hold");
            progress.Feed(true, 18.8f); Check(progress.Feed(true, 18.95f), "fresh stable hold after hand returns");
            progress.Present(20); progress.Suspend();
            Check(progress.Page == 2 && !progress.Feed(true, 30), "folding never consumes a page");
            progress.Present(40); progress.Feed(false, 40);
            Check(!progress.Feed(true, 41), "resumed panel gets a new reading lock");
            var restored = new CityTutorialProgress(progress.Page);
            Check(restored.Page == 2, "only confirmed pages persist");
            for (int page = 2; page < 4; page++)
            {
                float start = 50 + page * 10; restored.Present(start); restored.Feed(false, start);
                restored.Feed(true, start + 3); restored.Feed(true, start + 3.2f);
                Check(restored.Feed(true, start + 3.4f), "remaining page confirms");
            }
            restored.Present(100); Check(restored.Complete && !restored.Presented, "completed tutorial never reappears");
        }

        private static void Invoke(object target, string method, params object[] args) =>
            target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);

        private static void SceneAndPanels()
        {
            var original = Object.FindObjectOfType<CityGameController>();
            var bridge = original.GetComponent<EasyARCityBridge>();
            var configured = original.GetComponent<CityTutorialController>();
            Check(configured && configured.Game == original && configured.Interaction == bridge.Interaction, "tutorial scene references");
            var diagnostics = original.GetComponent<CityBuilderDiagnostics>();
            Check(diagnostics.enabled && !diagnostics.ShowDebugOverlay && original.Settings.ShowHandDebug, "skeleton enabled while debug overlay stays hidden");
            Invoke(diagnostics, "Start");
            Check(diagnostics.ShowSkeleton && !original.GetComponent<CityDebugPage>() && !original.GetComponent<CityDebugSession>(), "skeleton display never creates debug controls");
            Check(!bridge.Placement.Diagnostics.gameObject.activeSelf && !bridge.SessionNote.gameObject.activeSelf, "old debug text hidden");
            Check(bridge.PlaneSearchHelp && bridge.PlaneSearchHelp.GetComponentInChildren<Text>().color == Color.white, "white plane-search guidance connected");
            var guidance = bridge.PlaneSearchHelp.GetComponentInChildren<Text>();
            Check(guidance.preferredHeight <= guidance.rectTransform.rect.height + 1, "plane guidance text fits");
            var host = new GameObject("Temporary tutorial check");
            var cameraRoot = new GameObject("Tutorial preview camera");
            RenderTexture rt = null; Texture2D image = null;
            try
            {
                var game = host.AddComponent<CityGameController>(); game.enabled = false;
                game.Settings = original.Settings; game.HintFont = original.HintFont;
                game.WorldRoot = new GameObject("Tutorial check world").transform; game.WorldRoot.SetParent(host.transform, false);
                game.Initialize();
                typeof(CityGameController).GetField("<HasRevealed>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(game, true);
                var tutorial = host.AddComponent<CityTutorialController>(); tutorial.Game = game;
                bool hadLegacyProgress = PlayerPrefs.HasKey(CityTutorialController.ProgressKey);
                int legacyProgress = PlayerPrefs.GetInt(CityTutorialController.ProgressKey, 0);
                try
                {
                    PlayerPrefs.SetInt(CityTutorialController.ProgressKey, CityTutorialProgress.PageCount);
                    Invoke(tutorial, "Awake");
                    Check(!tutorial.Progress.Complete, "old completed record cannot suppress a new game tutorial");
                }
                finally
                {
                    if (hadLegacyProgress) PlayerPrefs.SetInt(CityTutorialController.ProgressKey, legacyProgress);
                    else PlayerPrefs.DeleteKey(CityTutorialController.ProgressKey);
                }
                Check(tutorial.Progress.Page == 0 && !tutorial.Progress.Complete, "new game always starts with lesson one");
                Invoke(tutorial, "EnsureCreated");
                Check(tutorial.PanelRoot && tutorial.BackpackSign, "tutorial and permanent backpack sign created");
                Check(tutorial.PanelRoot.GetComponentsInChildren<Collider>(true).Length == 0 &&
                    tutorial.PanelRoot.GetComponentsInChildren<GraphicRaycaster>(true).Length == 0, "tutorial never blocks building gestures");
                Check(tutorial.PanelRoot.GetComponentInChildren<Image>(true).color.a == 1, "light-blue panel is opaque");
                var camera = cameraRoot.AddComponent<Camera>(); game.InteractionCamera = camera;
                camera.nearClipPlane = .01f; camera.farClipPlane = 10;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.13f, .17f, .22f);
                camera.transform.position = new Vector3(.25f, .42f, -.75f); camera.transform.LookAt(new Vector3(.05f, .14f, 0));
                camera.fieldOfView = 42;
                RenderPlacementPreview(bridge, camera);
                rt = new RenderTexture(1080, 1440, 24); camera.targetTexture = rt;
                image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                Directory.CreateDirectory("Logs/CityTutorialPreviews");
                Quaternion signRotation = tutorial.BackpackSign.rotation;
                for (int page = 0; page < 4; page++)
                {
                    float now = page * 10;
                    Invoke(tutorial, "ShowPage", now); tutorial.PanelRoot.localScale = Vector3.one;
                    Invoke(tutorial, "ApplyLayout", now + 4);
                    tutorial.PanelRoot.GetComponentsInChildren<Text>().First(t => t.name == "Thumbs up confirmation").text = "竖起大拇指确认";
                    foreach (var text in tutorial.PanelRoot.GetComponentsInChildren<Text>())
                        Check(text.preferredHeight <= text.rectTransform.rect.height + 1, "page text fits: " + page + "/" + text.name);
                    Check(Vector3.Dot(tutorial.PanelRoot.forward, (tutorial.PanelRoot.position - camera.transform.position).normalized) > .999f, "panel faces player including pitch");
                    Check(tutorial.BackpackSign.rotation == signRotation, "backpack sign rotation stays fixed");
                    Check(game.WorldRoot.GetComponentsInChildren<LineRenderer>().Count(l => l.name.StartsWith("Tutorial") && l.gameObject.activeSelf) == (page == 1 || page == 2 ? 1 : 0), "only the appropriate area is highlighted");
                    if (page == 1)
                    {
                        game.Ready = true;
                        var target = game.Model.Records.Values.First(r => r.Location == BuildingLocation.City && !r.IsBase);
                        var view = game.View(target.Id);
                        Check(game.BeginDrag(view, camera.ScreenPointToRay(camera.WorldToScreenPoint(view.transform.position)), camera), "building can be grabbed while lesson is visible");
                        game.CancelDrag();
                    }
                    Canvas.ForceUpdateCanvases(); camera.Render();
                    var previous = RenderTexture.active; RenderTexture.active = rt;
                    image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); image.Apply(); RenderTexture.active = previous;
                    File.WriteAllBytes($"Logs/CityTutorialPreviews/Lesson-{page + 1}.png", image.EncodeToPNG());
                    tutorial.Progress.Feed(false, now); tutorial.Progress.Feed(true, now + 3);
                    tutorial.Progress.Feed(true, now + 3.2f); Check(tutorial.Progress.Feed(true, now + 3.4f), "advance preview lesson");
                }
                Invoke(tutorial, "Hide");
                Check(!tutorial.PanelRoot.gameObject.activeSelf && tutorial.BackpackSign.gameObject.activeSelf, "backpack sign survives tutorial completion");
                tutorial.RestartTutorial();
                Check(tutorial.Progress.Page == 0 && !tutorial.Progress.Presented && !tutorial.PanelRoot.gameObject.activeSelf, "restart clears completed tutorial state");
                Invoke(tutorial, "ShowPage", 100f);
                Check(tutorial.PanelRoot.gameObject.activeSelf && tutorial.Progress.Page == 0, "restarted tutorial presents its first page");
            }
            finally
            {
                cameraRoot.GetComponent<Camera>().targetTexture = null;
                Object.DestroyImmediate(host); Object.DestroyImmediate(cameraRoot);
                if (rt) Object.DestroyImmediate(rt); if (image) Object.DestroyImmediate(image);
            }
        }

        private static void RenderPlacementPreview(EasyARCityBridge bridge, Camera camera)
        {
            var copy = Object.Instantiate(bridge.PlaneSearchHelp.transform.parent.parent.gameObject);
            var rt = new RenderTexture(1080, 1920, 24);
            var image = new Texture2D(1080, 1920, TextureFormat.RGB24, false);
            try
            {
                var canvas = copy.GetComponent<Canvas>();
                copy.GetComponent<CanvasScaler>().enabled = false;
                canvas.scaleFactor = 1; camera.targetTexture = rt;
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = .1f;
                Canvas.ForceUpdateCanvases(); camera.Render();
                var previous = RenderTexture.active; RenderTexture.active = rt;
                image.ReadPixels(new Rect(0, 0, 1080, 1920), 0, 0); image.Apply(); RenderTexture.active = previous;
                Directory.CreateDirectory("Logs/CityTutorialPreviews");
                File.WriteAllBytes("Logs/CityTutorialPreviews/Plane-Search.png", image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                Object.DestroyImmediate(copy); Object.DestroyImmediate(rt); Object.DestroyImmediate(image);
            }
        }

        public static void ValidateAndroidScripts()
        {
            Run();
            const string output = "Library/CityTutorialAndroidScripts";
            Directory.CreateDirectory(output);
            var compiled = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings {
                group = BuildTargetGroup.Android, target = BuildTarget.Android,
                options = ScriptCompilationOptions.DevelopmentBuild | ScriptCompilationOptions.Assertions
            }, output);
            Check(compiled.assemblies != null && compiled.assemblies.Count > 0 && File.Exists(output + "/Assembly-CSharp.dll"), "Android player compilation");
            Debug.Log("[CityTutorialChecks] Android player scripts compiled successfully.");
        }
    }
}
