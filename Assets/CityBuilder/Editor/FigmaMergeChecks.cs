using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Player;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CityBuilder.Editor
{
    // Exercise the merged runtime UI against an isolated account. No requests or scene transitions.
    public static class FigmaMergeChecks
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [MenuItem("Tools/City Builder/Community/Validate Figma Merge and Android Scripts")]
        public static void ValidateMerge()
        {
            CityOnlineEntryChecks.Run();
            CompileAndroid();
        }

        public static void CompileAndroid()
        {
            const string output = "Library/FigmaMergeAndroidScripts";
            Directory.CreateDirectory(output);
            var result = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings {
                group = BuildTargetGroup.Android, target = BuildTarget.Android,
                options = ScriptCompilationOptions.DevelopmentBuild
            }, output);
            if (result.assemblies == null || result.assemblies.Count == 0 || !File.Exists(output + "/Assembly-CSharp.dll"))
                throw new BuildFailedException("Merged Android scripts failed to compile.");
            Debug.Log("[FigmaMergeChecks] PASS: Android player scripts compiled. No APK or online requests.");
        }

        public static void CheckPages(GameObject host, EasyARCityBridge bridge, CityBackendClient backend, Action<bool, string> check)
        {
            var pages = host.GetComponent<CityPagesUI>();
            bridge.Game.Settings = AssetDatabase.LoadAssetAtPath<CityBuilderSettings>(CityBuilderSetup.SettingsPath);
            var menu = host.GetComponent<CityOnlineMenu>();
            menu.Open();
            Capture((Canvas)typeof(CityOnlineMenu).GetField("canvas", Private).GetValue(menu), "Online-Menu");
            menu.Close();
            backend.GetType().GetField("<Profile>k__BackingField", Private).SetValue(backend,
                new BackendProfile { display_name = "Cloud Player" });
            pages.Open("community");
            var page = Page(pages);
            check(page.GetComponent<RawImage>().texture && page.GetComponentsInChildren<Button>().Any(b => b.name == "Places" && b.interactable),
                "Figma community art retains an enabled co-building entry.");
            check(page.GetComponent<RawImage>().raycastTarget, "Full-screen Figma pages block touches to gameplay controls behind them.");
            Capture(page.GetComponentInParent<Canvas>(true), "Community");

            pages.Open("profile");
            page = Page(pages);
            check(page.GetComponentInChildren<InputField>().text == "Cloud Player", "Figma profile reads the online profile name.");
            foreach (string row in new[] { "Citizen Log", "My Cities", "Album", "Settings" })
                check(page.GetComponentsInChildren<Button>().Any(b => b.name == row + " navigation"), "Profile row is interactive: " + row);
            check(page.GetComponentsInChildren<Button>().Any(b => b.name == "Save name"), "Profile has an explicit online save action.");
            Capture(page.GetComponentInParent<Canvas>(true), "Profile");

            page.GetComponentsInChildren<Button>().Single(b => b.name == "Settings navigation").onClick.Invoke();
            page = Page(pages);
            check(page.name == "Page profile-edit", "Figma Settings opens the account/city editor.");
            foreach (string action in new[] { "Save", "Cities", "Sync", "Sign out" })
                check(page.GetComponentsInChildren<Button>().Any(b => b.name == action), "Account action retained: " + action);
            var inputs = page.GetComponentsInChildren<InputField>();
            check(inputs.Length == 2 && inputs[1].text == backend.SelectedCity.name && inputs[1].characterLimit == 40,
                "Settings includes the selected cloud city name and its length limit.");
            inputs[0].text = "";
            var save = (IEnumerator)typeof(CityPagesUI).GetMethod("SaveOnlineProfile", Private).Invoke(pages, new object[] { true });
            check(!save.MoveNext() && !pages.AccountBusy && !backend.UserOperationActive,
                "Invalid online names stop before a request and leave controls available.");
            inputs[0].text = "Cloud Player";
            Capture(page.GetComponentInParent<Canvas>(true), "Settings");

            typeof(CityPagesUI).GetMethod("SetAccountBusy", Private).Invoke(pages, new object[] { true });
            pages.Open("community");
            check(Page(pages) == page && page.GetComponentsInChildren<Selectable>().All(c => !c.interactable),
                "An in-flight account operation blocks navigation and duplicate submissions.");
            typeof(CityPagesUI).GetMethod("SetAccountBusy", Private).Invoke(pages, new object[] { false });
            pages.Open("profile");
            Page(pages).GetComponentsInChildren<Button>().Single(b => b.name == "Citizen Log navigation").onClick.Invoke();
            check(Page(pages).name == "Page npc-log", "Citizen Log opens the actual observation log.");
            Capture(Page(pages).GetComponentInParent<Canvas>(true), "Citizen-Log");
            pages.Open("profile");
            Page(pages).GetComponentsInChildren<Button>().Single(b => b.name == "Album navigation").onClick.Invoke();
            check(Page(pages).name == "Page album", "Album opens an honest empty state.");
            Capture(Page(pages).GetComponentInParent<Canvas>(true), "Album");
            pages.Open("progress");
            check(Page(pages).Find("Overall progress ring"), "The new progress view remains data driven.");
            Capture(Page(pages).GetComponentInParent<Canvas>(true), "Progress");
            pages.ReturnToGameView();
            check(!pages.IsOpen && !bridge.Game.UIOverlayOpen, "All new account pages return to gameplay.");
            CheckOnboarding(backend, check);
        }

        private static RectTransform Page(CityPagesUI pages) => (RectTransform)typeof(CityPagesUI).GetField("page", Private).GetValue(pages);

        private static void CheckOnboarding(CityBackendClient backend, Action<bool, string> check)
        {
            var host = new GameObject("Merged onboarding checks"); host.SetActive(false);
            var profileField = typeof(CityBackendClient).GetField("<Profile>k__BackingField", Private);
            object profile = profileField.GetValue(backend);
            var citiesField = typeof(CityBackendClient).GetField("<Cities>k__BackingField", Private);
            object cities = citiesField.GetValue(backend);
            try
            {
                var onboarding = host.AddComponent<CityOnboarding>();
                var canvasObject = new GameObject("Onboarding canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvasObject.transform.SetParent(host.transform, false);
                var canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1080, 2340); scaler.matchWidthOrHeight = .5f;
                var bg = new GameObject("Background", typeof(RectTransform), typeof(RawImage)); bg.transform.SetParent(canvasObject.transform, false);
                var bgRect = (RectTransform)bg.transform; bgRect.anchorMin = Vector2.zero; bgRect.anchorMax = Vector2.one; bgRect.offsetMin = bgRect.offsetMax = Vector2.zero;
                var safe = new GameObject("Safe area", typeof(RectTransform)); safe.transform.SetParent(canvasObject.transform, false);
                var safeRect = (RectTransform)safe.transform; safeRect.anchorMin = Vector2.zero; safeRect.anchorMax = Vector2.one; safeRect.offsetMin = safeRect.offsetMax = Vector2.zero;
                Action<string, object> set = (name, value) => typeof(CityOnboarding).GetField(name, Private).SetValue(onboarding, value);
                set("font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
                set("canvasRoot", canvasObject.GetComponent<RectTransform>()); set("safeArea", safeRect); set("background", bg.GetComponent<RawImage>());
                Action<string> show = name => typeof(CityOnboarding).GetMethod(name, Private).Invoke(onboarding, null);
                show("ShowCover");
                check(bg.GetComponent<RawImage>().texture && safe.GetComponentsInChildren<Button>().Any(b => b.name == "Start"),
                    "Imported cover retains its live Start control.");
                Capture(canvas, "Cover");
                profileField.SetValue(backend, null);
                show("RouteAccount");
                check(safe.GetComponentsInChildren<InputField>().Any(i => i.characterLimit == 32), "Restored account without a name routes to online naming.");
                Capture(canvas, "Player-Name");
                profileField.SetValue(backend, profile);
                show("RouteAccount");
                check(safe.GetComponentsInChildren<InputField>().Any(i => i.characterLimit == 80), "Account without cities routes to cloud city creation with a URL field.");
                Capture(canvas, "World-Name");
                ((Text)typeof(CityOnboarding).GetField("error", Private).GetValue(onboarding)).text = "City name must be 1-40 characters.";
                Capture(canvas, "World-Name-Error");
                show("ShowRegister");
                check(safe.GetComponentsInChildren<InputField>().Any(i => i.contentType == InputField.ContentType.Password), "Email authentication keeps a masked password field.");
                Capture(canvas, "Sign-In");
                citiesField.SetValue(backend, new[] {
                    new BackendCity { id = Guid.NewGuid().ToString(), name = "Cloud Garden", slug = "cloud-garden" },
                    new BackendCity { id = Guid.NewGuid().ToString(), name = "My Little World", slug = "little-world" }
                });
                show("RouteAccount");
                check(safe.GetComponentsInChildren<Text>().Any(t => t.text == "Cloud Garden  /cloud-garden"),
                    "Restored named accounts route to their actual online city list.");
                Capture(canvas, "My-Cities");
                show("ShowSaveConflict");
                check(safe.GetComponentsInChildren<Text>().Any(t => t.text == "USE CLOUD PROGRESS") &&
                      safe.GetComponentsInChildren<Text>().Any(t => t.text == "KEEP THIS DEVICE'S PROGRESS"),
                    "Cloud/device conflict resolution keeps both choices.");
                Capture(canvas, "Save-Conflict");
            }
            finally { profileField.SetValue(backend, profile); citiesField.SetValue(backend, cities); Object.DestroyImmediate(host); }
        }

        private static void Capture(Canvas canvas, string name)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var oldParent = canvas.transform.parent;
            int oldSibling = canvas.transform.GetSiblingIndex();
            var cameraObject = new GameObject("UI preview camera");
            var camera = cameraObject.AddComponent<Camera>();
            var target = new RenderTexture(1080, 2340, 24);
            var texture = new Texture2D(1080, 2340, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                canvas.transform.SetParent(null, false);
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.98f, .96f, .93f);
                camera.nearClipPlane = .01f; camera.farClipPlane = 10;
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                Canvas.ForceUpdateCanvases(); camera.Render();
                RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, 1080, 2340), 0, 0); texture.Apply();
                Directory.CreateDirectory("Logs/FigmaMergePreviews");
                File.WriteAllBytes("Logs/FigmaMergePreviews/" + name + ".png", texture.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous; canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = null;
                canvas.transform.SetParent(oldParent, false); canvas.transform.SetSiblingIndex(oldSibling);
                camera.targetTexture = null; Object.DestroyImmediate(texture); Object.DestroyImmediate(target); Object.DestroyImmediate(cameraObject);
            }
        }
    }
}
