using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ARPlacement;
using IndependentFeatures.Recognition;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CityBuilder.Editor
{
    public static class CityRecognitionChecks
    {
        private static int assertions;
        private static void Check(bool value, string message)
        { assertions++; if (!value) throw new InvalidOperationException("CityRecognition check: " + message); }
        private static ClassifierSample Sample(long id, double time, float[] scores, long generation = 1, double? completed = null) =>
            new ClassifierSample(id, generation, time, completed ?? time, scores);
        [MenuItem("Tools/City Builder/Recognition/Run Recognition Checks (No PlayMode)")]
        public static void Run()
        {
            assertions = 0; Data(); Images(); FrozenLifecycle(); ServiceInference(); SceneReferences();
            Debug.Log($"[CityRecognitionChecks] PASS: {assertions} assertions. No camera or device test.");
        }
        // Current classifier regressions do not instantiate the retired result-sign/reveal UI.
        public static void RunCurrentClassifierChecks()
        {
            assertions = 0; Data(); Images(); ServiceInference(); SceneReferences();
            Debug.Log($"[CityRecognitionChecks] PASS current classifier: {assertions} assertions.");
        }
        private static void Data()
        {
            var scores = new float[] { .2f, .8f, .8f, .9f, .1f, .1f, .1f, .1f, .1f, .1f };
            var sample = Sample(1, 9, scores); scores[3] = 0;
            Check(sample.Scores[3] == .9f, "reused interpreter scores are copied");
            Check(sample.TopIndices().SequenceEqual(new[] { 3, 1, 2 }), "latest Top3 descending and index-stable ties");
            var window = new CityRecognitionWindow();
            Check(window.Add(Sample(0, 8, new float[10])), "warmup baseline");
            Check(window.Add(Sample(1, 8.999999, new float[10])), "outside left boundary");
            Check(window.Add(Sample(2, 9, Enumerable.Repeat(1f, 10).ToArray())), "inclusive left boundary");
            Check(!window.Add(Sample(2, 9, new float[10])), "same frame only once");
            Check(!window.Add(Sample(1, 9.1, new float[10])), "out of order frame rejected");
            Check(window.Add(Sample(3, 9.5, Enumerable.Repeat(2f, 10).ToArray())), "middle sample");
            Check(window.Add(Sample(4, 10, Enumerable.Repeat(3f, 10).ToArray())), "inclusive right boundary");
            var result = window.Freeze(10, true);
            Check(result.SampleCount == 3 && result.ClassSums.All(v => v == 6), "exact one second sum of all ten classes");
            Check(result.PoolSums.SequenceEqual(new double[] { 12, 6, 18, 6, 6 }), "five pools sum without category averaging");
            Check(result.Pool == BuildingPool.Forest, "pool total beats individual labels");
            Check(window.Freeze(10, true, 7).Pool == BuildingPool.Unrecognized, "configurable minimum pool mean");
            var previous = result.ClassSums[0]; window.Clear();
            Check(result.ClassSums[0] == previous, "frozen data survives history reset");
            Check(window.Freeze(10, true).Pool == BuildingPool.Unrecognized, "empty history never defaults Rock");
            window.Add(Sample(1, 10, new float[10]));
            Check(window.Freeze(10.99, true).Pool == BuildingPool.Unrecognized, "full one second warmup required");
            Check(window.Freeze(11, false).Pool == BuildingPool.Unrecognized, "model unavailable never selects pool");
            window.Clear(); window.Add(Sample(0, 8, new float[10]));
            window.Add(Sample(1, 9.5, Enumerable.Repeat(1f, 10).ToArray(), completed: 10.1));
            Check(window.Freeze(10, true).SampleCount == 0, "inference finishing after lock excluded");
            window.Clear(); window.Add(Sample(0, 8, new float[10]));
            window.Add(Sample(1, 10.01, new float[10]));
            Check(window.Freeze(10, true).SampleCount == 0, "capture after lock excluded");
            window.Clear(); window.Add(Sample(0, 8, new float[10]));
            var unmapped = new float[10]; unmapped[3] = 100; unmapped[9] = 100; unmapped[0] = .1f; unmapped[1] = .2f;
            window.Add(Sample(1, 9.5, unmapped)); result = window.Freeze(10, true);
            Check(result.Pool == BuildingPool.Tidecity && result.ClassSums[3] == 100 && result.ClassSums[9] == 100, "unmapped dominant labels retain mapped residual scores");
            Check(result.PoolSums[(int)BuildingPool.Tidecity] < 1, "non Top3 mapped score retained");
            var tie = new float[10]; tie[0] = tie[1] = tie[2] = tie[5] = tie[7] = 1;
            window.Clear(); window.Add(Sample(0, 8, new float[10])); window.Add(Sample(1, 9.5, tie));
            Check(window.Freeze(10, true).Pool == BuildingPool.Rock, "fixed Rock Tidecity Forest Road Mechanical tie order");
            tie[7] = 2; window.Clear(); window.Add(Sample(0, 8, new float[10])); window.Add(Sample(1, 9.5, tie));
            Check(window.Freeze(10, true).Pool == BuildingPool.Mechanical, "fire shua maps Mechanical");
            Check(window.Add(Sample(0, 10, tie, 2)), "new generation permits repeated frame ID");
            Check(window.Freeze(10.5, true).Pool == BuildingPool.Unrecognized, "new stream resets warmup");
            var bad = new float[10]; bad[0] = float.NaN;
            Check(!window.Add(Sample(2, 10.1, bad, 2)), "invalid scores rejected");
            Check(!window.Add(Sample(2, 10.1, new float[3], 2)), "wrong result count rejected");
            Check(CityRecognitionWindow.LabelsMatch(ClassifierPreprocess.Labels(File.ReadAllText("Assets/StreamingAssets/Classifier/Profiles/legacy10-v1/labels.txt"))), "exact ten labels");
        }
        private static void Images()
        {
            byte[] rgb = { 255,0,0, 0,255,0, 0,0,255, 255,255,255 };
            foreach (int rotation in new[] { 0, 90, 180, 270 })
            {
                var rgba = new byte[16]; FramePixels.Convert(rgb, 2, 2, 2, 2, FramePixelLayout.RGB, rotation, 2, 2, rgba);
                var packet = new HandInputFrame { Rgba = rgba, Width = 2, Height = 2, ClockwiseRotation = rotation, DisplayMirrored = true, CapturedAt = 123, StreamGeneration = 7, FrameId = 42 };
                var frame = CityRecognitionController.Adapt(packet);
                Check(frame.ClockwiseRotation == 0 && !frame.RowsBottomToTop && !frame.VerticallyMirrored, "upright buffer never double rotates or mirrors");
                Check(frame.Timestamp == 123 && frame.StreamGeneration == 7 && frame.Id == 42, "local capture time and identity preserved");
                var input = new float[12]; ClassifierPreprocess.Fill(frame, 2, 2, input);
                for (int i = 0; i < 4; i++) for (int c = 0; c < 3; c++)
                    Check(input[i * 3 + c] == rgba[i * 4 + c] / 255f, "upright top-left RGBA to RGB /255");
            }
            var host = new GameObject("Consumer check"); host.SetActive(false);
            try
            {
                var source = host.AddComponent<EasyARHandFrameSource>(); source.ConsumerReady = false; source.ClassifierConsumerReady = true;
                Check(source.AnyConsumerReady, "classifier supplies frames without MediaPipe");
                source.ClassifierConsumerReady = false; source.ConsumerReady = true; Check(source.AnyConsumerReady, "hand-only consumer still works");
                source.ConsumerReady = false; Check(!source.AnyConsumerReady, "no consumers skips conversion");
                var placement = host.AddComponent<HorizontalPlacementController>(); int locks = 0, unlocks = 0;
                placement.PlacementLocked += t => locks++; placement.PlacementUnlocked += () => unlocks++;
                placement.TogglePlacement(); Check(locks == 0 && !placement.IsPlaced, "invalid placement does not publish successful lock");
                typeof(HorizontalPlacementController).GetField("<IsPlaced>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(placement, true);
                placement.TogglePlacement(); Check(locks == 0 && unlocks == 1 && !placement.IsPlaced, "unlock is never a recognition lock");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
        private static void Call(object target, string name, params object[] arguments) =>
            target.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(target, arguments);
        private static void FrozenLifecycle()
        {
            var host = new GameObject("Freeze checks"); host.SetActive(false);
            try
            {
                var controller = host.AddComponent<CityRecognitionController>();
                Call(controller, "OnResult", Sample(0, 8, new float[10])); Call(controller, "OnResult", Sample(1, 9.5, new float[10]));
                Call(controller, "FreezeAt", 10d); var frozen = controller.Frozen;
                Call(controller, "OnResult", Sample(2, 10.5, Enumerable.Repeat(1f, 10).ToArray()));
                Call(controller, "FreezeAt", 11d); Check(ReferenceEquals(frozen, controller.Frozen), "live changes and repeated lock do not rewrite frozen result");
                Call(controller, "ClearLive"); Check(ReferenceEquals(frozen, controller.Frozen), "pause stream reset retains placed result");
                Call(controller, "Unlock"); Check(controller.Frozen == null, "real unlock clears frozen result");
                Call(controller, "FreezeAt", 12d); Check(controller.Frozen.LockedAt == 12 && !ReferenceEquals(frozen, controller.Frozen), "relock creates new result");
                var game = host.AddComponent<CityGameController>(); game.Settings = AssetDatabase.LoadAssetAtPath<CityBuilderSettings>(CityBuilderSetup.SettingsPath);
                game.WorldRoot = new GameObject("World").transform; game.WorldRoot.SetParent(host.transform, false);
                var sign = host.AddComponent<CityRecognitionResultSign>(); sign.Game = game;
                sign.Show(frozen); var root = sign.Root; sign.Hide(); Check(!root.gameObject.activeSelf, "unlock hides sign");
                sign.Show(controller.Frozen); Check(root == sign.Root && game.WorldRoot.childCount == 1, "one reusable sign under world root");
                Check(root.GetComponentsInChildren<Collider>(true).Length == 0 && root.GetComponentsInChildren<BuildingView>(true).Length == 0, "sign does not intercept gestures");
                Check(root.parent == game.WorldRoot && root.localPosition.x < -game.Settings.CollectionMaxRadius * game.Settings.CellSize, "opposite inventory and outside collection ring");
                game.Initialize();
                var bridge = host.AddComponent<EasyARCityBridge>(); bridge.Game = game;
                Call(bridge, "UpdateReveal", true, false); Check(!game.HasRevealed, "delayed ready defers reveal");
                Call(bridge, "UpdateReveal", true, true);
                Check(!game.HasRevealed && bridge.WaitingForReveal, "locked plane waits for the hand reveal gesture");
                bridge.Placement = host.AddComponent<HorizontalPlacementController>();
                typeof(HorizontalPlacementController).GetField("<IsPlaced>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(bridge.Placement, true);
                game.Ready = true;
                bridge.CompleteRevealGesture();
                Check(game.HasRevealed && !bridge.WaitingForReveal, "explicit gesture completion reveals the existing city");
                var revealTime = typeof(CityGameController).GetField("revealFinishedAt", BindingFlags.NonPublic | BindingFlags.Instance);
                revealTime.SetValue(game, -123f);
                Call(bridge, "UpdateReveal", true, false); Call(bridge, "UpdateReveal", true, true);
                Check((float)revealTime.GetValue(game) == -123f, "tracking recovery does not replay reveal");
                Call(bridge, "UpdateReveal", false, false); Call(bridge, "UpdateReveal", true, true);
                Check((float)revealTime.GetValue(game) == -123f && bridge.WaitingForReveal, "real relock waits for a new reveal gesture");
                bridge.CompleteRevealGesture();
                Check((float)revealTime.GetValue(game) != -123f, "explicit relock gesture replays the original reveal");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
        private static void SceneReferences()
        {
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(CityBuilderSetup.ScenePath); bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(CityBuilderSetup.ScenePath, OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                var components = roots.SelectMany(r => r.GetComponentsInChildren<MonoBehaviour>(true)).ToArray();
                Check(components.All(c => c), "no missing scripts");
                Check(roots.Sum(r => r.GetComponentsInChildren<Camera>(true).Length) == 1, "one camera");
                Check(components.OfType<easyar.MotionTrackerFrameSource>().Count() == 1, "one existing EasyAR MotionTracker source");
                Check(!components.OfType<StandaloneCameraInput>().Any(), "no standalone WebCam in city");
                var recognition = components.OfType<CityRecognitionController>().Single();
                var bridge = components.OfType<EasyARCityBridge>().Single();
                Check(recognition.InputSource == components.OfType<HandTrackingService>().Single().InputSource, "shared converted CPU stream");
                Check(recognition.Classifier.ModelFile == "Classifier/model_unquant.tflite" &&
                    !recognition.Classifier.RequireCityModel && recognition.Classifier.GridSize == 1, "city jhyx40 profile configuration");
                Check(recognition.Placement == bridge.Placement && bridge.Recognition == recognition && recognition.ResultSign.Game == bridge.Game, "lock bridge and sign wired");
                Check(components.OfType<CityBuilderDiagnostics>().Single().Recognition == recognition, "latest Top3 HUD wired");
                Check(bridge.Game.HintFont && bridge.Game.WorldRoot.parent == bridge.Placement.ContentRoot && bridge.Game.WorldRoot != bridge.Placement.Square, "existing Chinese font and unscaled world");
                foreach (var label in new[] { "Rock", "Tidecity", "Forest", "Road", "Mechanical" })
                    Check(Enum.IsDefined(typeof(BuildingPool), label), "pool display mapping " + label);
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); if (previous.isLoaded) SceneManager.SetActiveScene(previous); }
        }
        private static void ServiceInference()
        {
            var host = new GameObject("Synchronous classifier service check");
            try
            {
                var service = host.AddComponent<ElementClassifierService>(); service.StopAllCoroutines(); service.IntervalSeconds = .15f;
                var type = typeof(ElementClassifierService);
                var model = new ElementClassifierModel(File.ReadAllBytes("Assets/StreamingAssets/Classifier/Profiles/legacy10-v1/model_unquant.tflite"),
                    File.ReadAllText("Assets/StreamingAssets/Classifier/Profiles/legacy10-v1/labels.txt"));
                type.GetField("model", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(service, model);
                type.GetField("preview", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(service, new Color32[224 * 224]);
                var preview = new Texture2D(224, 224, TextureFormat.RGBA32, false);
                type.GetProperty("ModelInputPreview").SetValue(service, preview);
                int events = 0, resets = 0; ClassifierSample published = null;
                service.ResultReady += s => { events++; published = s; }; service.StreamReset += () => resets++;
                var frame = new ClassifierFrame { Rgba = new byte[] { 255, 32, 8, 255 }, Width = 1, Height = 1, Id = 42, StreamGeneration = 3, Timestamp = Time.realtimeSinceStartupAsDouble };
                double before = Time.realtimeSinceStartupAsDouble;
                Check(service.TryClassify(frame) && events == 1 && published.Scores.Count == 10, "production service publishes full ten class result");
                double next = (double)type.GetField("nextTime", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(service);
                Check(next >= before + .149 && next < before + .3, "production city cadence uses .15 not .5 minimum");
                Check(published.CapturedAt == frame.Timestamp && published.CompletedAt >= frame.Timestamp && published.StreamGeneration == 3, "published monotonic capture completion and stream identity");
                float saved = published.Scores[0]; service.Scores[0] = -123;
                Check(published.Scores[0] == saved, "published result owns interpreter score copy");
                type.GetField("nextTime", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(service, 0d);
                Check(!service.TryClassify(frame) && events == 1, "service never republishes same stream frame");
                service.ReportInputUnavailable("test disconnect");
                Check(resets == 1 && !service.HasResult && service.Latest == null, "input interruption clears latest and publishes reset");
                type.GetProperty("ModelInputPreview").SetValue(service, null);
                Call(service, "Shutdown"); UnityEngine.Object.DestroyImmediate(preview);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
        [MenuItem("Tools/City Builder/Recognition/Validate Android Scripts (No APK)")]
        public static void CompileAndroid()
        {
            const string output = "Library/CityRecognitionAndroidScripts"; Directory.CreateDirectory(output);
            foreach (string file in Directory.GetFiles(output,"*.dll")) File.Delete(file);
            var result = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings { group = BuildTargetGroup.Android, target = BuildTarget.Android,
                options = ScriptCompilationOptions.DevelopmentBuild | ScriptCompilationOptions.Assertions }, output);
            if (result.assemblies == null || result.assemblies.Count == 0 || !File.Exists(output + "/IndependentFeatures.Recognition.dll") || !File.Exists(output + "/Assembly-CSharp.dll") || !File.Exists(output + "/CityBuilder.Core.dll"))
                throw new InvalidOperationException("Android script compilation failed.");
            Debug.Log("[CityRecognitionChecks] Android Player scripts compiled. No APK/IL2CPP/Gradle or device run.");
        }
        public static void RunBatch()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Use the individual check menus in an interactive editor.");
            EditorSceneManager.OpenScene(CityBuilderSetup.ScenePath, OpenSceneMode.Single);
            Run(); CityBuilderChecks.Run(); IndependentFeatures.Editor.IndependentFeaturesChecks.Run(); CompileAndroid();
        }
    }
}
