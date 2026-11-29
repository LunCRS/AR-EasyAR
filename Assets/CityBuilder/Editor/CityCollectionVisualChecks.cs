using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ARPlacement;
using IndependentFeatures.Recognition;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.Editor
{
    public static class CityCollectionVisualChecks
    {
        private static int assertions;
        public static void ValidateAll() { Run(); RenderAndCompileAndroid(); }
        private static void Check(bool value, string message)
        {
            assertions++;
            if (!value) throw new InvalidOperationException("Collection visuals: " + message);
        }

        [MenuItem("Tools/City Builder/Check Hue, Slime Residents, Stack Supports and Nearby Collection")]
        public static void Run()
        {
            assertions = 0;
            RecognitionIntegrationChecks.Run();
            CityBuilderFeedbackChecks.Run();
            CheckRenderedColors();
            CheckResidentBodies();
            CheckEnvironmentSign();
            CheckStackAndCapture();
            Directory.CreateDirectory("Docs/Validation");
            string result = "PASS " + assertions + " assertions: main S=.25/V=.96, original shading with aligned hue, environment-only sign, default slime body settings, swipe direction, stack lifecycle, nearby positions, repeated capture without tracking.\n" +
                "Unity Editor validation; EasyAR device tracking and hand gestures require phone testing.\n";
            File.WriteAllText("Docs/Validation/CollectionVisualChecks.txt", result);
            Debug.Log("[CityCollectionVisualChecks] " + result);
        }

        public static void RenderAndCompileAndroid()
        {
            var root = new GameObject("Stack support render evidence");
            var target = new RenderTexture(1000, 1000, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var image = new Texture2D(1000,1000,TextureFormat.RGB24,false);
            var previous = RenderTexture.active;
            try
            {
                var catalog = Resources.Load<CityBuildingCatalog>("CityBuilderBuildings/Catalog");
                Color primary = new Color(.72f,.96f,.88f);
                var lower = UnityEngine.Object.Instantiate(catalog.Entries.First(e=>e.BuildingId=="monument.brick-hall").Prefab,root.transform);
                var upper = UnityEngine.Object.Instantiate(catalog.Entries.First(e=>e.BuildingId=="monument.bin-altar").Prefab,root.transform);
                upper.transform.localPosition = Vector3.up;
                lower.GetComponent<NormalizedBuilding>().Tint(primary);
                var upperModel = upper.GetComponent<NormalizedBuilding>();
                upperModel.Tint(new Color(.9f,.77f,.96f));
                var bamboo = new GameObject("Bamboo"); bamboo.transform.SetParent(lower.transform,false);
                bamboo.AddComponent<BuildingStackSupports>().SetColor(primary);
                foreach(var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer=31;
                var camera = new GameObject("Stack evidence camera").AddComponent<Camera>();
                camera.transform.SetParent(root.transform,false);
                camera.transform.position = new Vector3(2.7f,2.1f,-3.5f); camera.transform.LookAt(new Vector3(0,.9f,0));
                camera.cullingMask=1<<31; camera.orthographic=true; camera.orthographicSize=1.35f;
                camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.16f,.19f,.23f);
                camera.allowHDR=false; camera.targetTexture=target;
                camera.Render(); RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,1000,1000),0,0); image.Apply();
                Directory.CreateDirectory("Docs/Validation");
                File.WriteAllBytes("Docs/Validation/StackSupports.png",image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=previous;
                UnityEngine.Object.DestroyImmediate(root);
                target.Release(); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(image);
            }
            CityRecognitionChecks.CompileAndroid();
        }

        private static void CheckRenderedColors()
        {
            var settings = AssetDatabase.LoadAssetAtPath<CityBuilderSettings>("Assets/CityBuilder/CityBuilderSettings.asset");
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var cameraObject = new GameObject("Hue render camera");
            // Read floating-point pixels so low-saturation hue comparisons are
            // not dominated by 8-bit screenshot quantization.
            var target = new RenderTexture(64, 64, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var image = new Texture2D(64, 64, TextureFormat.RGBAFloat, false, true);
            var original = new Material(Shader.Find("MonumentRender/Surface")) { name = "Test_Color0" };
            var reference = ScriptableObject.CreateInstance(settings.MonumentPalette.GetType());
            var generateSeries = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("MonumentRender.Editor.MonumentRenderWindow"))
                .First(t => t != null).GetMethod("GenerateSeries", BindingFlags.NonPublic | BindingFlags.Static);
            float minRenderedS = 1, maxRenderedS = 0, minRenderedV = 1, maxRenderedV = 0;
            var savedTarget = RenderTexture.active;
            try
            {
                cube.layer = 31;
                cube.GetComponent<Renderer>().sharedMaterial = original;
                original.SetColor("_Color", Color.black);
                var normalized = cube.AddComponent<NormalizedBuilding>();
                var camera = cameraObject.AddComponent<Camera>();
                camera.cullingMask = 1 << 31;
                camera.orthographic = true; camera.orthographicSize = 1;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
                camera.allowHDR = false; camera.allowMSAA = false;
                camera.targetTexture = target;
                var directions = new[] { Vector3.back * 3, Vector3.right * 3, new Vector3(0,3,-1) };
                foreach (var color in settings.GetSelectionColors().Concat(new[] { Color.red, Color.blue, new Color(.12f,.51f,.31f) }))
                {
                    normalized.Tint(color, settings.MonumentPalette);
                    var series = MonumentColorPaletteAdapter.Evaluate(color, settings.MonumentPalette);
                    Color architecture = series.Architecture;
                    generateSeries.Invoke(null, new object[] { reference, CityBuilderSettings.NormalizeBuildingColor(color), 0 });
                    var roleNames = new[] { "Architecture", "Accent", "Foundation", "Water", "Ornament" };
                    foreach (string role in roleNames)
                    {
                        Color expected = (Color)reference.GetType().GetField(role.ToLowerInvariant()).GetValue(reference);
                        Color actual = (Color)typeof(MonumentColorPaletteAdapter.Series).GetField(role).GetValue(series);
                        Check(Vector4.Distance(expected, actual)<.00001f, "five-color result matches imported GenerateSeries: " + role);
                    }
                    Color.RGBToHSV(color,out float expectedHue,out _,out _);
                    Color.RGBToHSV(architecture,out float mainHue,out float mainS,out float mainV);
                    Check(Mathf.Abs(Mathf.DeltaAngle(expectedHue*360,mainHue*360))<.001f &&
                        Mathf.Abs(mainS-.25f)<.0001f && Mathf.Abs(mainV-.96f)<.0001f,
                        "main hue follows input while main S=.25/V=.96 match the original generator");
                    foreach (var direction in directions)
                    {
                        camera.transform.position = direction; camera.transform.LookAt(Vector3.zero);
                        var renderer = cube.GetComponent<Renderer>();
                        var shadedMaterial = renderer.sharedMaterial;
                        renderer.sharedMaterial = original;
                        Color baseline = ReadPixel(camera,target,image);
                        renderer.sharedMaterial = shadedMaterial;
                        Color pixel = ReadPixel(camera,target,image);
                        if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                        {
                            baseline = baseline.gamma;
                            pixel = pixel.gamma;
                        }
                        Color.RGBToHSV(baseline,out _,out float baselineS,out float baselineV);
                        Color.RGBToHSV(pixel,out float renderedHue,out float renderedS,out float renderedV);
                        minRenderedS = Mathf.Min(minRenderedS, renderedS); maxRenderedS = Mathf.Max(maxRenderedS, renderedS);
                        minRenderedV = Mathf.Min(minRenderedV, renderedV); maxRenderedV = Mathf.Max(maxRenderedV, renderedV);
                        Check(Mathf.Abs(Mathf.DeltaAngle(renderedHue*360,expectedHue*360)) < 2,
                            "rendered main hue matches input on each shaded face: " + expectedHue + " actual " + renderedHue);
                        Check(Mathf.Abs(renderedS-baselineS)<.015f && Mathf.Abs(renderedV-baselineV)<.015f,
                            "original face/height/AO S/V survives hue correction");
                    }
                }
                var shader = cube.GetComponent<Renderer>().sharedMaterial.shader;
                Check(shader.isSupported && !ShaderUtil.ShaderHasError(shader), "shaded hue shader compiles");
                Check(original.GetColor("_Color") == Color.black && original.shader.name == "MonumentRender/Surface",
                    "source material was never edited");
                var report = new System.Text.StringBuilder("Five-color output matches imported GenerateSeries, Mist preset. Input supplies hue only.\n");
                var example = MonumentColorPaletteAdapter.Evaluate(Color.red, settings.MonumentPalette);
                foreach (string role in new[] { "Architecture", "Accent", "Foundation", "Water", "Ornament" })
                {
                    Color color = (Color)typeof(MonumentColorPaletteAdapter.Series).GetField(role).GetValue(example);
                    Color.RGBToHSV(color, out float h, out float s, out float v);
                    report.AppendLine($"{role}: H={h:F6}, S={s:F6}, V={v:F6}");
                }
                report.AppendLine($"Shaded main pixel range across tested hues/faces: S={minRenderedS:F6}..{maxRenderedS:F6}, V={minRenderedV:F6}..{maxRenderedV:F6}");
                report.AppendLine("Shaded S/V include the original face/height/gradient/AO/shadow multiplication; hue alignment preserves those S/V.");
                Directory.CreateDirectory("Docs/Validation");
                File.WriteAllText("Docs/Validation/BuildingColorRules.txt", report.ToString());
            }
            finally
            {
                RenderTexture.active = savedTarget;
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(cube);
                UnityEngine.Object.DestroyImmediate(original);
                UnityEngine.Object.DestroyImmediate(reference);
                target.Release(); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(image);
            }
        }

        private static Color ReadPixel(Camera camera, RenderTexture target, Texture2D image)
        {
            camera.Render(); RenderTexture.active=target;
            image.ReadPixels(new Rect(0,0,target.width,target.height),0,0); image.Apply();
            return image.GetPixel(target.width/2,target.height/2);
        }

        private static void CheckResidentBodies()
        {
            var settings = AssetDatabase.LoadAssetAtPath<CityBuilderSettings>("Assets/CityBuilder/CityBuilderSettings.asset");
            var bodyMaterial = AssetDatabase.LoadAssetAtPath<Material>(CityResidentAssets.BodyMaterialPath);
            Check(bodyMaterial && bodyMaterial.shader.name=="MonumentRender/Slime", "resident body references imported slime shader directly");
            Check(!ShaderUtil.ShaderHasError(bodyMaterial.shader) && bodyMaterial.GetFloat("_Amplitude")>0 && bodyMaterial.GetFloat("_Speed")>0,
                "slime shader compiles with nonzero vertex animation");
            foreach (var property in new[] { "_Amplitude", "_Speed", "_Frequency", "_Gradient" })
            {
                int index = bodyMaterial.shader.FindPropertyIndex(property);
                float defaultValue = bodyMaterial.shader.GetPropertyDefaultFloatValue(index);
                Check(Mathf.Abs(bodyMaterial.GetFloat(property)-defaultValue)<.00001f,
                    "slime setting matches imported shader default: " + property);
            }
            var population = new CityResidentPopulation(6,settings.ResidentPrefabs.Length,42);
            for(int i=0;i<settings.ResidentPrefabs.Length;i++)
            {
                var source = settings.ResidentPrefabs[i].GetComponent<ResidentView>();
                var sourceFace = source.Face.sharedMaterial;
                var sourceMesh = source.Face.GetComponent<MeshFilter>().sharedMesh;
                var instance = UnityEngine.Object.Instantiate(settings.ResidentPrefabs[i]);
                try
                {
                    var view = instance.GetComponent<ResidentView>();
                    view.Initialize(population.Records[i%population.Count],settings);
                    Check(view.Body.sharedMaterial == bodyMaterial && view.Body.sharedMaterial.GetFloat("_Amplitude") == .035f,
                        "all capsule bodies use the default slime material");
                    Check(view.Face.sharedMaterial == sourceFace && view.Face.sharedMaterial.shader.name!="MonumentRender/Slime" &&
                        view.Face.GetComponent<MeshFilter>().sharedMesh == sourceMesh, "expression shader and mesh remain unchanged");
                    var bodyBlock = new MaterialPropertyBlock(); view.Body.GetPropertyBlock(bodyBlock);
                    var faceBlock = new MaterialPropertyBlock(); view.Face.GetPropertyBlock(faceBlock);
                    Check(bodyBlock.GetFloat("_Phase")>0 && faceBlock.GetFloat("_Phase")==0,
                        "per-resident animation phase is applied to body only");
                }
                finally { UnityEngine.Object.DestroyImmediate(instance); }
            }
            var resident = UnityEngine.Object.Instantiate(settings.ResidentPrefabs[0]);
            var cameraObject = new GameObject("Slime animation check camera");
            var target = new RenderTexture(256,256,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var image = new Texture2D(256,256,TextureFormat.RGB24,false);
            var previous = RenderTexture.active;
            try
            {
                foreach(var part in resident.GetComponentsInChildren<Transform>()) part.gameObject.layer=31;
                var view = resident.GetComponent<ResidentView>();
                view.Initialize(population.Records[0],settings);
                var camera = cameraObject.AddComponent<Camera>();
                camera.transform.position=new Vector3(0,.27f,-2);
                camera.orthographic=true; camera.orthographicSize=.34f;
                camera.cullingMask=1<<31; camera.allowHDR=false; camera.allowMSAA=false;
                camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.16f,.19f,.23f);
                camera.targetTexture=target;
                var properties = new MaterialPropertyBlock(); view.Body.GetPropertyBlock(properties);
                properties.SetFloat("_Phase",0); view.Body.SetPropertyBlock(properties);
                ReadPixel(camera,target,image); var before=image.GetPixels32();
                Directory.CreateDirectory("Docs/Validation");
                File.WriteAllBytes("Docs/Validation/ResidentSlime-Phase0.png",image.EncodeToPNG());
                properties.SetFloat("_Phase",2); view.Body.SetPropertyBlock(properties);
                ReadPixel(camera,target,image); var after=image.GetPixels32();
                File.WriteAllBytes("Docs/Validation/ResidentSlime-Phase2.png",image.EncodeToPNG());
                int changed=0;
                for(int i=0;i<before.Length;i++)
                    if(Math.Abs(before[i].r-after[i].r)+Math.Abs(before[i].g-after[i].g)+Math.Abs(before[i].b-after[i].b)>12) changed++;
                Check(changed>150,"slime animation phases produce visible capsule deformation");
            }
            finally
            {
                RenderTexture.active=previous;
                UnityEngine.Object.DestroyImmediate(cameraObject); UnityEngine.Object.DestroyImmediate(resident);
                target.Release(); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(image);
            }
        }

        private static void CheckEnvironmentSign()
        {
            var host = new GameObject("Environment sign check");
            try
            {
                var game = host.AddComponent<CityGameController>();
                game.Settings = AssetDatabase.LoadAssetAtPath<CityBuilderSettings>("Assets/CityBuilder/CityBuilderSettings.asset");
                game.WorldRoot = new GameObject("World").transform;
                game.WorldRoot.SetParent(host.transform, false);
                var sign = host.AddComponent<CityRecognitionResultSign>(); sign.Game = game;
                var recognition = host.AddComponent<CityRecognitionController>(); recognition.ResultSign = sign;
                // EditMode AddComponent does not invoke this component's Awake.
                typeof(CityRecognitionController).GetProperty("Profile").SetValue(recognition, CompanionProfile.Load());
                var snapshot = new EnvironmentSnapshot { Status = "草地 80%\n本次生成 3/3，池不足补足" };
                snapshot.Hits.AddRange(new[] { 1, 3, 1, -1, 72 });
                typeof(CityRecognitionController).GetProperty("Environment").SetValue(recognition, snapshot);
                typeof(CityGameController).GetProperty("GenerationStatus").SetValue(game, "本次生成 3/3，池不足补足");
                recognition.PresentFrozenResult();
                Check(!sign.Root || !sign.Root.gameObject.activeSelf,
                    "environment sign stays hidden while recognition continues");
                snapshot.Hits.Clear();
                recognition.PresentFrozenResult();
                Check(!sign.Root || !sign.Root.gameObject.activeSelf, "no-hit environment sign also stays hidden");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static void CheckStackAndCapture()
        {
            var host = new GameObject("Collection and stack check");
            QuickCollectionController quick = null;
            CityBuilderSettings runtimeSettings = null;
            try
            {
                var game = host.AddComponent<CityGameController>();
                game.Settings = AssetDatabase.LoadAssetAtPath<CityBuilderSettings>("Assets/CityBuilder/CityBuilderSettings.asset");
                game.WorldRoot = new GameObject("World").transform;
                game.WorldRoot.SetParent(host.transform, false);
                game.Initialize(); runtimeSettings = game.Settings;
                var lower = game.Model.Records.Values.First(b=>!b.IsBase && b.Location == BuildingLocation.City);
                var upper = game.Model.AddCity(3, Color.white, lower.Grid + Vector3Int.up);
                var supports = game.View(lower.Id).GetComponentInChildren<BuildingStackSupports>(true);
                Check(supports && supports.gameObject.activeSelf, "upper building activates lower corner supports");
                Check(game.View(upper.Id).GetComponent<NormalizedBuilding>().Ground.All(r=>r.enabled),
                    "upper platform remains visible for the corner poles to support");
                var bounds = supports.GetComponent<MeshFilter>().sharedMesh.bounds;
                Check(Vector3.Distance(bounds.size, Vector3.one) < .0001f && Mathf.Abs(bounds.min.y) < .0001f,
                    "four corner supports span one full unit cell");
                Check(supports.GetComponentsInChildren<Collider>().Length == 0, "supports do not block grabbing");
                Color chosen = new Color(.12f,.51f,.31f);
                game.ApplyColor(lower.Id, chosen);
                var block = new MaterialPropertyBlock(); supports.GetComponent<Renderer>().GetPropertyBlock(block,0);
                Color expectedMain = MonumentColorPaletteAdapter.Evaluate(chosen,game.Settings.MonumentPalette).Architecture;
                Check(game.Model.Records[lower.Id].Color == chosen && block.GetColor("_Color") == expectedMain,
                    "supports use the building's original-palette main color");
                Check(game.Model.TryBeginDrag(upper.Id) && !supports.gameObject.activeSelf, "supports hide when upper is lifted");
                game.Model.CancelDrag();
                Check(supports.gameObject.activeSelf, "cancel restores supports");
                game.Model.TryBeginDrag(upper.Id); game.Model.Release(upper.Id, null, true);
                Check(!supports.gameObject.activeSelf, "backpack transfer removes supports");

                var camera = new GameObject("Nearby fallback camera").AddComponent<Camera>();
                camera.tag = "MainCamera"; camera.transform.SetParent(host.transform, false);
                var placement = host.AddComponent<HorizontalPlacementController>();
                placement.ContentRoot = new GameObject("EasyAR test coordinates").transform;
                placement.ContentRoot.SetParent(host.transform, false);
                // Explicitly select this camera, independent of an existing scene's MainCamera.
                SetField(placement,"arCamera",camera);
                foreach (float scale in new[] { .25f, 1f, 3f })
                foreach (float pitch in new[] { -70f, 0f, 70f })
                {
                    placement.ContentRoot.position = new Vector3(3,-2,4);
                    placement.ContentRoot.rotation = Quaternion.Euler(0,67,0);
                    placement.ContentRoot.localScale = Vector3.one * scale;
                    camera.transform.position = new Vector3(1,1.6f,-3);
                    camera.transform.rotation = Quaternion.Euler(pitch,123,0);
                    for(int index=0;index<4;index++)
                        Check(placement.IsCollectionPointNearby(placement.CollectionDepthFallback(index)),
                            "fallback stays 0.5-1.0 metres ahead under pitch and scaled coordinates");
                    Vector3 far = placement.ContentRoot.InverseTransformPoint(camera.transform.position + camera.transform.forward * 50);
                    Check(!placement.IsCollectionPointNearby(far) && placement.IsCollectionPointNearby(placement.ConstrainCollectionPoint(far)),
                        "50-metre hit is rejected and final constraint stays near");
                }
                quick = host.AddComponent<QuickCollectionController>();
                SetField(quick,"game",game); SetField(quick,"placement",placement); SetField(quick,"active",true);
                var space = new GameObject("Quick test batch").transform; space.SetParent(placement.ContentRoot,false);
                SetField(quick,"spatialRoot",space);
                for(int batch=0;batch<2;batch++)
                {
                    quick.Capture();
                    Check(quick.VisibleCount == 2 && space.childCount == 2, "button always replaces batch with two buildings without planes");
                    foreach(Transform child in space)
                        Check(placement.IsCollectionPointNearby(child.localPosition), "spawned building uses nearby fallback");
                }
                var bridge = host.AddComponent<EasyARCityBridge>();
                bridge.Game=game; bridge.Placement=placement;
                quick.Bind(bridge);
                SetField(quick,"active",false);
                var swipe = typeof(QuickCollectionController).GetMethod("ApplySwipe",BindingFlags.Instance|BindingFlags.NonPublic);
                swipe.Invoke(quick,new object[]{1f}); Check(!quick.Active,"right swipe does not enter right-hand panel");
                swipe.Invoke(quick,new object[]{-1f}); Check(quick.Active,"left swipe enters quick collection to the right");
                swipe.Invoke(quick,new object[]{-1f}); Check(quick.Active,"continued left swipe does not exit");
                swipe.Invoke(quick,new object[]{1f}); Check(!quick.Active,"right swipe returns to construction");
            }
            finally
            {
                if(quick) SetField(quick,"active",false);
                UnityEngine.Object.DestroyImmediate(host);
                if(runtimeSettings) UnityEngine.Object.DestroyImmediate(runtimeSettings);
            }
        }

        private static void SetField(object target, string name, object value)
        {
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target,value);
        }
    }
}
