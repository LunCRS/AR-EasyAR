using System;
using System.IO;
using System.Reflection;
using ARPlacement;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder.Editor
{
    public static class CityPresentationChecks
    {
        [MenuItem("Tools/City Builder/Check Clean HUD and Readable Dialogue")]
        public static void Run()
        {
            var root = new GameObject("Presentation checks");
            try
            {
                var settings = AssetDatabase.LoadAssetAtPath<CityBuilderSettings>("Assets/CityBuilder/CityBuilderSettings.asset");
                var camera = new GameObject("Check camera").AddComponent<Camera>();
                camera.transform.SetParent(root.transform); camera.tag = "MainCamera";
                var placement = root.AddComponent<HorizontalPlacementController>();
                placement.ContentRoot = new GameObject("Session coordinates").transform;
                placement.ContentRoot.SetParent(root.transform);
                typeof(HorizontalPlacementController).GetField("arCamera", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(placement, camera);
                Require(HorizontalPlacementController.CollectionMaximumDistance == 1f, "one metre maximum");
                foreach (float scale in new[] { .25f, 1f, 3f })
                foreach (float pitch in new[] { -70f, 0f, 70f })
                {
                    placement.ContentRoot.SetPositionAndRotation(new Vector3(3, -2, 4), Quaternion.Euler(0, 67, 0));
                    placement.ContentRoot.localScale = Vector3.one * scale;
                    camera.transform.SetPositionAndRotation(new Vector3(1, 1.6f, -3), Quaternion.Euler(pitch, 123, 0));
                    for (int i = 0; i < 8; i++)
                    {
                        var point = placement.CollectionDepthFallback(i);
                        float distance = Vector3.Distance(camera.transform.position, placement.ContentRoot.TransformPoint(point));
                        Require(distance >= .5f && distance <= 1f, "fallback radial distance under pitch/scale");
                    }
                    var far = placement.ContentRoot.InverseTransformPoint(camera.transform.position + camera.transform.forward * 50);
                    Require(!placement.IsCollectionPointNearby(far), "reject distant real plane");
                    var clamped = placement.ContentRoot.TransformPoint(placement.ConstrainCollectionPoint(far));
                    Require(Vector3.Distance(camera.transform.position, clamped) <= 1f, "constrain distant fallback");
                }

                var game = root.AddComponent<CityGameController>(); game.Settings = settings;
                game.HintFont = AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath("c1dd71407fbc31749a98f9deb3eaa6f3"));
                var content = new GameObject("Inventory text").transform; content.SetParent(root.transform);
                typeof(CityGameController).GetProperty("ContentRoot").SetValue(game, content);
                typeof(CityGameController).GetMethod("CreateRuntimeScenery", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(game, null);
                foreach (var text in game.ContentRoot.GetComponentsInChildren<TextMesh>(true))
                    Require(text.GetComponent<Renderer>().sharedMaterial == text.font.material, "world text binds font atlas material");

                var view = UnityEngine.Object.Instantiate(settings.ResidentPrefabs[0], root.transform).GetComponent<ResidentView>();
                view.transform.localScale = Vector3.one * settings.CellSize;
                camera.transform.position = new Vector3(0, .16f, -.45f); camera.transform.LookAt(new Vector3(0, .10f, 0));
                view.ShowSpeech("居民  \"这里变得更热闹了！\"", Color.white);
                var panel = view.GetComponentInChildren<Canvas>().GetComponent<RectTransform>();
                Require(Vector3.Dot(panel.forward, camera.transform.position - panel.position) < 0, "dialogue faces camera with readable side");
                Require(panel.rect.width * panel.lossyScale.x > .20f, "dialogue enlarged to readable world width");
                Require(panel.GetComponent<Image>().color == new Color(0, 0, 0, .9f), "black dialogue background");
                game.ContentRoot.gameObject.SetActive(false);
                camera.orthographic = true; camera.orthographicSize = .15f;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.25f, .3f, .35f);
                var target = new RenderTexture(1000, 650, 24);
                var pixels = new Texture2D(1000, 650, TextureFormat.RGB24, false);
                var previous = RenderTexture.active;
                try
                {
                    camera.targetTexture = target; Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 1000, 650), 0, 0); pixels.Apply();
                    Directory.CreateDirectory("Docs/Validation");
                    File.WriteAllBytes("Docs/Validation/ReadableNpcDialogue.png", pixels.EncodeToPNG());
                    view.gameObject.SetActive(false); game.ContentRoot.gameObject.SetActive(true);
                    var backpack = game.ContentRoot.Find("Inventory scenery/Backpack area label");
                    camera.transform.position = backpack.position + new Vector3(0, 0, -.8f);
                    camera.transform.LookAt(backpack.position); camera.orthographicSize = .30f;
                    camera.Render(); RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 1000, 650), 0, 0); pixels.Apply();
                    int visibleText = 0;
                    foreach (Color32 pixel in pixels.GetPixels32())
                    {
                        Require(!(pixel.r > 180 && pixel.b > 180 && pixel.g < 80), "no magenta error shader in inventory label");
                        if (pixel.r > 180 && pixel.g > 150 && pixel.b < 120) visibleText++;
                    }
                    Require(visibleText > 100, "inventory lettering actually rendered");
                    File.WriteAllBytes("Docs/Validation/ReadableInventoryLabel.png", pixels.EncodeToPNG());
                }
                finally
                {
                    camera.targetTexture = null; RenderTexture.active = previous;
                    UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
                }
                Debug.Log("[CityPresentationChecks] PASS: nearby collection across 9 camera/scale combinations, font materials, dialogue orientation, size and black background.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Presentation check failed: " + message);
        }
    }
}
