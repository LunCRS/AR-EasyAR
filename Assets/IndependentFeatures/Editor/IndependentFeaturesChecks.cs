using System;
using System.IO;
using System.Linq;
using IndependentFeatures.Recognition;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IndependentFeatures.Editor
{
    public static class IndependentFeaturesChecks
    {
        private static int assertions;
        public static void Run()
        {
            assertions = 0; Preprocess(); RealModel(); Modules();
            Debug.Log($"[IndependentFeaturesChecks] PASS: {assertions} assertions. Real TFLite CPU inference used synthetic input; camera and model accuracy are not device-verified.");
        }
        private static void Check(bool condition, string message)
        { assertions++; if (!condition) throw new InvalidOperationException("Independent feature check failed: " + message); }
        private static void Preprocess()
        {
            Check(ClassifierPreprocess.Labels("\uFEFF0 stone\n1 water\n2 leaf").SequenceEqual(new[] { "stone", "water", "leaf" }), "ordered numbered labels/BOM");
            bool rejected = false;
            try { ClassifierPreprocess.Labels("0 stone\n2 water"); } catch (ArgumentException) { rejected = true; }
            Check(rejected, "misordered label indices rejected");
            var colors = new[] { new Color32(255, 0, 0, 255), new Color32(0, 255, 0, 255), new Color32(0, 0, 255, 255), new Color32(255, 255, 255, 255) };
            var frame = new ClassifierFrame { Width = 2, Height = 2, Pixels = colors, Id = 1 };
            var rgb = new float[12]; ClassifierPreprocess.Fill(frame, 2, 2, rgb);
            Check(rgb[0] == 1 && rgb[1] == 0 && rgb[2] == 0 && rgb[4] == 1 && rgb[8] == 1, "RGB NHWC [0,1]");
            frame.ClockwiseRotation = 90; ClassifierPreprocess.Fill(frame, 2, 2, rgb);
            Check(rgb[2] == 1 && rgb[3] == 1 && rgb[0] == 0, "known clockwise 90 image corner order");
            frame.ClockwiseRotation = 180; ClassifierPreprocess.Fill(frame, 2, 2, rgb);
            Check(rgb[0] == 1 && rgb[1] == 1 && rgb[2] == 1 && rgb[9] == 1 && rgb[10] == 0, "180 corners");
            frame.ClockwiseRotation = 270; ClassifierPreprocess.Fill(frame, 2, 2, rgb);
            Check(rgb[0] == 0 && rgb[1] == 1 && rgb[9] == 0 && rgb[10] == 0 && rgb[11] == 1, "270 corners");
            frame.ClockwiseRotation = 0; frame.Pixels = new[] { colors[2], colors[3], colors[0], colors[1] }; frame.RowsBottomToTop = true;
            ClassifierPreprocess.Fill(frame, 2, 2, rgb); Check(rgb[0] == 1 && rgb[1] == 0 && rgb[8] == 1, "Unity bottom-up pixels corrected");
            frame.VerticallyMirrored = true; ClassifierPreprocess.Fill(frame, 2, 2, rgb);
            Check(rgb[0] == 0 && rgb[2] == 1, "camera vertical mirror corrected");
            frame.VerticallyMirrored = false;
            var full = new float[224 * 224 * 3]; ClassifierPreprocess.Fill(frame, 224, 224, full);
            Check(full[0] == 1 && full[(224 - 1) * 3 + 1] == 1 && full[(224 * 223) * 3 + 2] == 1, "full image resize retains image corners");
            frame.Pixels = new[] { new Color32(128, 32, 255, 255) }; frame.Width = frame.Height = 1; frame.RowsBottomToTop = false;
            var value = new float[3]; ClassifierPreprocess.Fill(frame, 1, 1, value);
            Check(Mathf.Abs(value[0] - 128 / 255f) < .000001f && value[1] == 32 / 255f && value[2] == 1, "division by 255 without extra normalization");
        }
        private static void RealModel()
        {
            string root = "Assets/StreamingAssets/Classifier/Profiles/legacy10-v1/";
            var bytes = File.ReadAllBytes(root + "model_unquant.tflite");
            using (var model = new ElementClassifierModel(bytes, File.ReadAllText(root + "labels.txt")))
            {
                Check(model.Width == 224 && model.Height == 224 && model.Scores.Length == 10, "real model tensor specification");
                Check(CityRecognitionWindow.LabelsMatch(model.Labels), "real model label mapping");
                for (int sample = 0; sample < 2; sample++)
                {
                    for (int i = 0; i < model.Input.Length; i++) model.Input[i] = sample == 0 ? .5f : (i % 3 == 1 ? 1f : 0f);
                    model.Invoke();
                    Check(model.Scores.All(s => !float.IsNaN(s) && !float.IsInfinity(s) && s >= 0 && s <= 1), "real CPU inference finite scores");
                    Check(Mathf.Abs(model.Scores.Sum() - 1) < .01f && model.Labels.Contains(model.Label), "probability output and top label");
                }
                model.Dispose(); model.Dispose(); // idempotent service shutdown
            }
            bool invalid = false;
            try { using (new ElementClassifierModel(new byte[8], "stone\nwater\nleaf")) { } }
            catch (ArgumentException) { invalid = true; }
            Check(invalid, "invalid model fails before native inference");
            Debug.Log("[IndependentFeaturesChecks] Actual TFLite model loaded and invoked on CPU: Float32 [1,224,224,3] -> [1,10].");
        }
        private static void Modules()
        {
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive); SceneManager.SetActiveScene(scene);
            try
            {
                var host = new GameObject("Workshop checks");
                var history = host.AddComponent<BuildMoveHistory>(); var snap = host.AddComponent<ModuleSnapper>();
                var controller = host.AddComponent<ModuleWorkshopController>(); controller.History = history; controller.Snapper = snap;
                var factory = host.AddComponent<ModuleWorkshopFactory>(); factory.Controller = controller;
                factory.ModulesRoot = new GameObject("Test modules").transform;
                factory.BodyMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/MonumentRender/Generated/MonumentKit/Architecture.mat");
                factory.ResetModules();
                var cube = factory.ModulesRoot.GetChild(0).GetComponent<BuildModule>();
                var cuboid = factory.ModulesRoot.GetChild(1).GetComponent<BuildModule>();
                var cylinder = factory.ModulesRoot.GetChild(2).GetComponent<BuildModule>();
                Check(cube.connectors.Count == 6 && cuboid.connectors.Count == 6 && cylinder.connectors.Count == 2, "original 6/6/2 connectors");
                Check(Vector3.Distance(cube.GetWorldBounds().size, Vector3.one * .1f) < .0001f, "10cm cube");
                Check(Vector3.Distance(cuboid.GetWorldBounds().size, new Vector3(.2f, .1f, .1f)) < .0001f, "20x10x10cm cuboid");
                Check(Mathf.Abs(cylinder.GetWorldBounds().size.y - .1f) < .0001f, "10cm cylinder height");
                Check(BuildBounds.ClampPosition(new Vector3(-2, 1, 2)) == new Vector3(-.5f, .2f, .5f), "original root bounds");
                var target = snap.Position(cube, new Vector3(-.14f, 0, .03f));
                Check(Vector3.Distance(target, new Vector3(-.15f, 0, .03f)) < .0001f, "normal-only face snap retains lateral displacement");
                controller.Select(cube); Vector3 original = cube.transform.position;
                controller.Nudge(1); Check(Mathf.Abs(cube.transform.position.y - .01f) < .00001f, "one cell vertical move");
                controller.Undo(); Check(cube.transform.position == original, "position undo");
                controller.Scale(.01f); Check(Mathf.Abs(cube.transform.localScale.x - 1.01f) < .00001f, "original factor scale step");
                controller.Undo(); Check(cube.transform.localScale == Vector3.one, "scale undo");
                Quaternion rotation = cube.transform.rotation; controller.Rotate();
                Check(Quaternion.Angle(cube.transform.rotation, rotation) > 89.9f, "90 degree yaw");
                controller.Undo(); Check(Quaternion.Angle(cube.transform.rotation, rotation) < .001f, "rotation undo");
                var renderer = cube.GetComponentInChildren<Renderer>(); var shared = renderer.sharedMaterial;
                cube.SetHighlighted(true); cube.SetHighlighted(false); Check(renderer.sharedMaterial == shared, "highlight does not instantiate or mutate art material");
                for (int i = 0; i < 60; i++) history.Push(cube);
                Check(history.Count == 50, "original 50 transform undo limit");
                controller.Select(null);
            }
            finally { EditorSceneManager.CloseScene(scene, true); SceneManager.SetActiveScene(previous); }
        }
    }
}
