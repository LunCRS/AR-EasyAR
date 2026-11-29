using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.Editor
{
    public static class CityBuilderFeedbackChecks
    {
        private static int assertions;
        [MenuItem("Tools/City Builder/Check Colors and Visual Feedback (No PlayMode)")]
        public static void Run()
        {
            assertions = 0;
            var settings = ScriptableObject.CreateInstance<CityBuilderSettings>();
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Mesh mesh = null;
            try
            {
                var colors = settings.GetSelectionColors();
                Check(colors.Length == 12, "twelve selectable hues");
                for (int i = 0; i < colors.Length; i++)
                {
                    Color.RGBToHSV(colors[i], out float h, out float s, out float v);
                    Check(Mathf.Abs(s - CityBuilderSettings.BuildingSaturation) < .0001f, "uniform shader saturation");
                    Check(Mathf.Abs(v - CityBuilderSettings.BuildingValue) < .0001f, "uniform shader value");
                    Check(Mathf.Abs(Mathf.DeltaAngle(h * 360, 10 + i * 30)) < .001f, "retained inner hue");
                    Check(settings.ColorFromSeed(i) == colors[i], "random and selected colors agree");
                }
                foreach (var color in new[] { Color.red, Color.blue, Color.yellow, settings.PaletteWater,
                    settings.PaletteFoundation, settings.PaletteOrnament, Color.white, Color.black })
                {
                    Color.RGBToHSV(CityBuilderSettings.LimitBuildingSaturation(color), out _, out float s, out _);
                    Check(s <= CityBuilderSettings.BuildingSaturation + .0001f, "mixed and legacy colors respect saturation limit");
                }
                var redSeries = MonumentColorPaletteAdapter.Evaluate(Color.red);
                var blueSeries = MonumentColorPaletteAdapter.Evaluate(Color.blue);
                Color.RGBToHSV(redSeries.Architecture, out float redHue, out float redSaturation, out float redValue);
                Color.RGBToHSV(blueSeries.Architecture, out float blueHue, out float blueSaturation, out float blueValue);
                Check(Mathf.Abs(Mathf.DeltaAngle(redHue * 360f, 0f)) < .001f && Mathf.Abs(Mathf.DeltaAngle(blueHue * 360f, 240f)) < .001f, "architecture follows primary hue");
                Check(Mathf.Abs(redSaturation-.25f)<.0001f && Mathf.Abs(redValue-.96f)<.0001f &&
                    Mathf.Abs(blueSaturation-.25f)<.0001f && Mathf.Abs(blueValue-.96f)<.0001f,
                    "main S=.25/V=.96 match the original module generator for every input hue");
                foreach (var selected in colors)
                {
                    Color.RGBToHSV(selected,out float selectedHue,out _,out _);
                    Color.RGBToHSV(MonumentColorPaletteAdapter.Evaluate(selected).Architecture,out float outputHue,out _,out _);
                    Check(Mathf.Abs(Mathf.DeltaAngle(selectedHue*360,outputHue*360))<.001f, "all picker hues match architecture");
                }
                Color.RGBToHSV(redSeries.Accent, out _, out float accentSaturation, out float accentValue);
                Check(accentSaturation >= 0f && accentSaturation <= 1f && accentValue >= 0f && accentValue <= 1f, "derived accent is valid");
                Check(redSeries.Accent != blueSeries.Accent && redSeries.Foundation != blueSeries.Foundation && redSeries.Water != blueSeries.Water && redSeries.Ornament != blueSeries.Ornament, "all five palette roles follow hue");
                mesh = BuildingFeedbackGeometry.CreateWireMesh(cube, false);
                Check(mesh.vertexCount == 12 * 8, "cube has twelve structural edges, no face diagonals");
                Check(mesh.triangles.Length == 12 * 36, "all structure edges are thick beams");
                BuildingFeedbackGeometry.Dispose(mesh); mesh = null;
                foreach (string suffix in new[] { "A", "B", "C" }) CheckPrefab(suffix);
                Debug.Log($"[CityBuilderFeedbackChecks] PASS: {assertions} checks (HSV colors, mesh structure, outlines, preview lifecycle and shaders).");
            }
            finally
            {
                BuildingFeedbackGeometry.Dispose(mesh);
                UnityEngine.Object.DestroyImmediate(cube);
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        private static void CheckPrefab(string suffix)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/CityBuilder/Buildings/Prefabs/BuildingPrototype_House_" + suffix + ".prefab");
            Check(prefab, "prefab exists: " + suffix);
            var previewRoot = new GameObject("Feedback check preview");
            var instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var preview = previewRoot.AddComponent<PlacementStructurePreview>();
                preview.Initialize(prefab);
                Check(previewRoot.GetComponentsInChildren<Collider>(true).Length == 0, "preview cannot intercept input");
                Check(previewRoot.GetComponentsInChildren<MeshRenderer>(true).Length == 3, "preview has frame, ground frame and footprint only");
                var parts = previewRoot.GetComponentsInChildren<MeshFilter>();
                Check(parts[0].sharedMesh.vertexCount > 0, "building structure is generated");
                Check(parts[1].sharedMesh.vertexCount > 0, "ground structure is generated");
                Check(parts[2].sharedMesh.vertexCount == 4, "footprint is a square");
                preview.SetRaised(true);
                Check(!parts[1].GetComponent<Renderer>().enabled, "upper preview hides ground");
                preview.SetRaised(false);
                Check(parts[1].GetComponent<Renderer>().enabled, "ground preview restores ground");
                var sources = instance.GetComponentsInChildren<Renderer>();
                var originalMaterial = sources[0].sharedMaterial;
                var outline = instance.AddComponent<BuildingOutline>(); outline.Initialize(sources);
                outline.SetColor(Color.cyan);
                var hull = sources[0].transform.GetChild(sources[0].transform.childCount - 1).GetComponent<Renderer>();
                Check(hull && hull.enabled, "outline becomes visible");
                Check(sources[0].sharedMaterial == originalMaterial, "original art material is preserved");
                sources[0].enabled = false; outline.SetColor(Color.yellow);
                Check(!hull.enabled, "outline follows hidden building parts");
                sources[0].enabled = true; outline.SetColor(null);
                Check(!hull.enabled, "outline clears on deselection");
                CheckShader(parts[0].GetComponent<Renderer>().sharedMaterial.shader);
                CheckShader(hull.sharedMaterial.shader);
            }
            finally { UnityEngine.Object.DestroyImmediate(previewRoot); UnityEngine.Object.DestroyImmediate(instance); }
        }

        private static void CheckShader(Shader shader)
        {
            Check(shader && shader.isSupported, "feedback shader is supported");
            Check(!ShaderUtil.ShaderHasError(shader), "feedback shader has no compilation errors");
        }

        private static void Check(bool condition, string name)
        {
            assertions++;
            if (!condition) throw new InvalidOperationException("Feedback check failed: " + name);
        }

        public static void RunBatch()
        {
            try { Run(); RenderEvidence(); EditorApplication.Exit(0); }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }

        private static void RenderEvidence()
        {
            var root = new GameObject("Feedback rendering check");
            var material = BuildingFeedbackGeometry.CreateMaterial("StructureLines", "Feedback check neutral surfaces");
            material.SetColor("_Color", new Color(.5f, .55f, .6f));
            var target = new RenderTexture(1200, 700, 24);
            Texture2D image = null;
            var saved = RenderTexture.active;
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CityBuilder/Buildings/Prefabs/BuildingPrototype_House_A.prefab");
                for (int i = 0; i < 2; i++)
                {
                    var building = UnityEngine.Object.Instantiate(prefab, root.transform);
                    building.transform.localPosition = Vector3.right * (i * 1.5f);
                    var sources = building.GetComponentsInChildren<Renderer>();
                    foreach (var renderer in sources) renderer.sharedMaterial = material;
                    var outline = building.AddComponent<BuildingOutline>(); outline.Initialize(sources);
                    outline.SetColor(i == 0 ? new Color(0,.65f,1) : new Color(1,.92f,0));
                }
                var preview = new GameObject("Structure example").AddComponent<PlacementStructurePreview>();
                preview.transform.SetParent(root.transform, false); preview.transform.localPosition = Vector3.right * 3;
                preview.Initialize(prefab);
                var camera = new GameObject("Feedback check camera").AddComponent<Camera>();
                camera.transform.SetParent(root.transform, false);
                camera.transform.position = new Vector3(3.5f, 2.5f, -5);
                camera.transform.LookAt(new Vector3(1.5f, .45f, 0));
                camera.orthographic = true; camera.orthographicSize = 1.45f;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.055f,.075f,.1f);
                camera.targetTexture = target; camera.Render();
                image = new Texture2D(1200, 700, TextureFormat.RGB24, false);
                RenderTexture.active = target; image.ReadPixels(new Rect(0,0,1200,700),0,0); image.Apply();
                File.WriteAllBytes(Path.GetFullPath("Feedback.png"), image.EncodeToPNG());
                Debug.Log("[CityBuilderFeedbackChecks] Rendered Feedback.png: hover / grabbed / structure preview.");
            }
            finally
            {
                RenderTexture.active = saved;
                UnityEngine.Object.DestroyImmediate(root); BuildingFeedbackGeometry.Dispose(image);
                BuildingFeedbackGeometry.Dispose(target); BuildingFeedbackGeometry.Dispose(material);
            }
        }
    }
}
