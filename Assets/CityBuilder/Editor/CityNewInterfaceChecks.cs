using System;
using System.IO;
using System.Reflection;
using IndependentFeatures.Recognition;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder.Editor
{
    [InitializeOnLoad]
    public static class CityNewInterfaceChecks
    {
        private const string Request = "Temp/NewCityInterfaceCheck.request";
        private const string Output = "Builds/Validation/NewCityInterface";
        static CityNewInterfaceChecks() { EditorApplication.update += Poll; }
        private static void Poll()
        {
            if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            File.Delete(Request);
            try { Run(); }
            catch (Exception error) { Directory.CreateDirectory(Output); File.WriteAllText(Output + "/result.txt", "FAIL\n" + error); Debug.LogException(error); }
        }
        [MenuItem("Tools/City Builder/Check New UI Integration")]
        public static void Run()
        {
            Directory.CreateDirectory(Output);
            CityBuilderChecks.Run();
            CheckOwnership(); CheckRecognition();
            foreach (string asset in new[] { "detection_hit", "detection_empty", "inventory_button", "inventory_card", "close", "discard", "build_tab", "loot_tab", "choose_build", "choose_loot", "achievement", "community_creation" })
                Require(Resources.Load<Sprite>(CityInterfaceArt.Root + asset), "Runtime sprite " + asset);
            var root = new GameObject("New interface checks");
            try
            {
                var game = root.AddComponent<CityGameController>();
                game.Settings = AssetDatabase.LoadAssetAtPath<CityBuilderSettings>("Assets/CityBuilder/CityBuilderSettings.asset");
                game.HintFont = AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath("c1dd71407fbc31749a98f9deb3eaa6f3"));
                game.WorldRoot = new GameObject("Check world").transform; game.WorldRoot.SetParent(root.transform); game.Initialize();
                game.WorldRoot.gameObject.SetActive(false);
                game.Model.CollectToInventory(0, "check/a", Color.white);
                game.Model.CollectToInventory(1, "check/b", Color.white);
                var bridge = root.AddComponent<EasyARCityBridge>(); bridge.Game = game;
                var recognition = root.AddComponent<CityRecognitionController>(); bridge.Recognition = recognition;
                int changes = 0; recognition.FinalResultChanged += () => changes++;
                recognition.CaptureEnvironment();
                Require(changes == 1 && !recognition.FinalResultHasHits && recognition.FinalResultText.Contains("暂未识别"), "Capture publishes a no-hit final result without a camera");
                var quick = root.AddComponent<QuickCollectionController>(); quick.Bind(bridge);
                typeof(EasyARCityBridge).GetProperty("QuickCollection").SetValue(bridge, quick);
                typeof(CityRecognitionController).GetProperty("FinalResultText").SetValue(recognition, "stone、water、leaf");
                typeof(CityRecognitionController).GetProperty("FinalResultHasHits").SetValue(recognition, true);
                var ui = root.AddComponent<CityModeUI>(); ui.Bind(bridge);
                Invoke(ui, "CreateUI");
                var canvas = root.GetComponentInChildren<Canvas>();
                var pages = root.GetComponent<CityPagesUI>();
                Invoke(ui, "ShowModeSelection"); Render(canvas, "mode-selection");
                Invoke(ui, "ChooseMode", false);
                Require(!quick.Active, "Build choice uses existing build mode");
                Invoke(ui, "CloseTutorial");
                Render(canvas, "build-hud");
                pages.Open("inventory");
                Require(game.UIOverlayOpen, "Inventory blocks world gestures");
                Require(canvas.GetComponentsInChildren<ScrollRect>().Length == 1, "Inventory scroll view");
                Render(canvas, "inventory");
                Invoke(pages, "ConfirmDiscard", game.Model.Slots[0]); Render(canvas, "discard-confirmation");
                pages.Open("community"); Render(canvas, "community");
                pages.Open("profile"); Render(canvas, "profile");
                pages.Open("progress"); Render(canvas, "achievement");
                Invoke(pages, "Close"); Require(!game.UIOverlayOpen, "Close restores world gestures");
                File.WriteAllText(Output + "/result.txt", "PASS: compilation, runtime sprites, frozen result formatting, five-slot inventory/FIFO deletion and rollback protection, modal blocking; seven rendered UI previews.");
                Debug.Log("[CityNewInterfaceChecks] PASS");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        private static void CheckOwnership()
        {
            var model = new CityModel(5);
            var baseItem = model.AddCity(0, Color.white, Vector3Int.zero, true);
            var items = new BuildingRecord[8];
            for (int i = 0; i < items.Length; i++) items[i] = model.CollectToInventory(i, "test/" + i, Color.white);
            Require(!model.DiscardStored(baseItem.Id), "Base protected");
            Require(model.DiscardStored(items[1].Id), "Discard slot"); model.Validate();
            Require(model.Slots[1] == items[5].Id && model.OverflowCount == 2, "FIFO promotion after deletion");
            Require(model.DiscardStored(items[6].Id), "Discard queued item"); model.Validate();
            Require(model.OverflowCount == 1, "Remaining queue preserved");
            model.TryBeginDrag(items[0].Id);
            Require(!model.DiscardStored(items[0].Id) && !model.DiscardStored(items[2].Id), "Reserved inventory protected");
            model.CancelDrag(); model.Validate();
            Require(model.DiscardStored(items[0].Id) && model.Slots[0] == items[7].Id, "Queue order preserved after removal");
            model.Validate();
            var restored = new CityModel(5); restored.RestoreFromSave(model.ExportSaveData(), 5, 123); restored.Validate();
            Require(restored.Count == model.Count && restored.OverflowCount == 0, "Deletion persists through save restore");
        }
        private static void CheckRecognition()
        {
            var profile = new CompanionProfile { labels = new[] {
                new CompanionLabel { label = "stone" }, new CompanionLabel { label = "water" },
                new CompanionLabel { label = "stone" }, new CompanionLabel { label = " " } } };
            var sample = new EnvironmentSnapshot { Samples = 3 }; sample.Hits.AddRange(new[] { 0, 1, 2, -1, 88, 3 });
            Require(CityRecognitionController.FormatFinalResult(sample, profile) == "stone、water", "Actual detected text, deduplication and invalid index filtering");
            sample.Hits.Clear(); Require(CityRecognitionController.FormatFinalResult(sample, profile).Contains("暂未识别"), "No-hit text");
            sample.Hits.Add(0); sample.Samples = 0;
            Require(CityRecognitionController.FormatFinalResult(sample, profile).Contains("暂未识别"), "No stale hits from an empty sample");
            Require(CityRecognitionController.FormatFinalResult(null, null).Contains("暂未识别"), "Unavailable model");
        }
        private static void Invoke(object target, string method, params object[] args)
        { target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args); }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException("New UI check: " + message); }
        private static void Render(Canvas canvas, string name)
        {
            var cameraObject = new GameObject("UI validation camera", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>(); camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = CityInterfaceArt.Ink;
            camera.transform.position = new Vector3(0, 0, -1000);
            var target = new RenderTexture(1080, 1920, 24);
            var pixels = new Texture2D(1080, 1920, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                // Dynamic font atlases can rebuild during the first render in edit mode.
                Canvas.ForceUpdateCanvases(); camera.Render();
                foreach (var text in canvas.GetComponentsInChildren<Text>()) text.SetAllDirty();
                Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1080, 1920), 0, 0); pixels.Apply();
                File.WriteAllBytes(Output + "/" + name + ".png", pixels.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = null;
                camera.targetTexture = null; RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels); UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }
    }
}
