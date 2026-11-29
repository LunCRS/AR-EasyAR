using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ARPlacement;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder.Editor
{
    public static class CityDebugChecks
    {
        private static int checks;
        [MenuItem("Tools/City Builder/Check Mobile Debug Page (No PlayMode)")]
        public static void Run()
        {
            checks = 0;
            PlaneCounters(); BoundedLog(); RuntimePage(false);
            Debug.Log($"[CityDebugChecks] PASS: {checks} checks (plane reasons, counters, bounded threaded log, temporary settings, input protection and mobile UI).");
        }
        private static void PlaneCounters()
        {
            var state = new PlacementDebugState();
            state.BeginQuery(1); state.EndQuery(false, Vector3.zero, 0, 1);
            Check(state.Reason == PlacementDebugReason.NoPlaneHits && state.Queries == 1, "no SDK hit is distinct");
            state.BeginQuery(2); state.ObserveRaw(.2f); state.TooNear++;
            state.EndQuery(false, Vector3.zero, 0, 2);
            Check(state.Reason == PlacementDebugReason.AllHitsRejected && state.TotalNear == 1, "app distance rejection is distinct");
            Check(Mathf.Approximately(state.NearestRawDistance, .2f), "raw point distance is retained");
            state.BeginQuery(3); state.ObserveRaw(.8f); state.Accept(); state.EndQuery(true, Vector3.up, .8f, 3);
            Check(state.SuccessfulQueries == 1 && state.AcceptedHits == 1 && state.RawHits == 1, "successful query statistics");
            Check(Mathf.Abs(state.SuccessRate - 1f/3) < .0001f, "query success ratio");
            state.RecordReset("命中中断"); state.RecordAttempt("固定成功");
            Check(state.StableResets == 1 && state.LastReset == "命中中断", "reset reason is retained");
            state.ResetCounters();
            Check(state.Queries == 0 && state.TotalNear == 0 && state.SuccessRate == 0, "clear counters handles zero division");
            Check(state.LastAcceptedAt == 3 && state.LastAttempt == "固定成功", "clearing statistics preserves placement observations");
        }
        private static void BoundedLog()
        {
            var log = new CityDebugLog(2); log.Add("first"); log.Add("second"); log.Add("third");
            Check(!log.Read().Contains("first") && log.Read().Contains("third"), "bounded history drops oldest entries");
            log.Clear(); log.Capture("ordinary log", "", LogType.Log);
            Check(!log.Read().Contains("ordinary log"), "ordinary Unity logs do not flood history");
            log.Capture("error detail", "stack detail", LogType.Error);
            Check(log.Read().Contains("stack detail"), "error stack is retained");
            Parallel.For(0, 30, i => log.Add("worker " + i));
            Check(log.Read().Split(new[] {'\n'}, StringSplitOptions.RemoveEmptyEntries).Length == 2, "threaded log remains bounded");
        }
        private static void RuntimePage(bool render)
        {
            var host = new GameObject("Temporary debug-page check"); host.SetActive(false);
            var original = ScriptableObject.CreateInstance<CityBuilderSettings>();
            try
            {
                var owner = host.AddComponent<CityBuilderDiagnostics>(); owner.Settings = original;
                owner.UIFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/ARPlacement/Fonts/NotoSansCJKsc-Regular.otf");
                owner.InputSource = host.AddComponent<EasyARHandFrameSource>(); owner.InputSource.Settings = original;
                owner.Hands = host.AddComponent<HandTrackingService>(); owner.Hands.InputSource = owner.InputSource;
                owner.Game = host.AddComponent<CityGameController>(); owner.Game.Settings = original;
                owner.Interaction = host.AddComponent<HandInteractionController>();
                owner.Interaction.Settings = original; owner.Interaction.Game = owner.Game; owner.Interaction.Hands = owner.Hands;
                owner.Interaction.ColorWheel = host.AddComponent<HandColorWheel>();
                owner.Interaction.ColorWheel.Settings = original; owner.Interaction.ColorWheel.Game = owner.Game;
                var placement = host.AddComponent<HorizontalPlacementController>();
                var session = host.AddComponent<CityDebugSession>(); session.Bind(owner, placement);
                Check(owner.Settings != original, "settings asset is cloned");
                Check(owner.Game.Settings == owner.Settings && owner.Interaction.Settings == owner.Settings && owner.InputSource.Settings == owner.Settings,
                    "runtime consumers share the temporary settings copy");
                var radius = session.Parameters.Single(p => p.Label == "抓取球形容差");
                float originalRadius = original.GrabRadius;
                radius.Adjust(1);
                Check(owner.Settings.GrabRadius > originalRadius && original.GrabRadius == originalRadius, "tuning never mutates the source asset");
                session.Parameters.Single(p => p.Label == "松开阈值").Set(.2f);
                session.Parameters.Single(p => p.Label == "捏合开始阈值").Set(.1f);
                session.RestoreDefaults();
                Check(Mathf.Approximately(owner.Settings.PinchStart, original.PinchStart) && Mathf.Approximately(owner.Settings.PinchRelease, original.PinchRelease),
                    "restoring defaults works across constrained start/release values");
                foreach (var parameter in session.Parameters) Check(Mathf.Approximately(parameter.Get(), parameter.Initial), "all startup parameters restored: " + parameter.Label);
                var state = placement.DebugState;
                state.BeginQuery(0); state.EndQuery(false,Vector3.zero,0,0);
                var page = host.AddComponent<CityDebugPage>(); page.Initialize(owner,session);
                Check(!page.IsOpen && !owner.Interaction.DebugInputBlocked, "debug page starts closed");
                page.SetOpen(true);
                Check(page.IsOpen && owner.Interaction.DebugInputBlocked, "opening page protects gameplay");
                Click(host, "手势实测：关");
                Check(!owner.Interaction.DebugInputBlocked, "explicit live test releases protection");
                Click(host, "手势实测：开");
                Check(owner.Interaction.DebugInputBlocked, "live test can be turned off");
                string report = session.BuildReport();
                Check(report.Contains("NoPlaneHits") && report.Contains("SDK 原始"), "report contains actual plane failure and hit metrics");
                Check(report.Contains("当前临时参数") && report.Contains("GPU"), "report contains tuning and device metadata");
                session.BeginRecording(); Check(session.Recording, "recording starts");
                page.SetOpen(false);
                Check(session.Recording && !owner.Interaction.DebugInputBlocked, "closing page resumes gameplay without stopping the recording");
                page.SetOpen(true); Click(host,"手势实测：关"); page.SetOpen(false); page.SetOpen(true);
                Check(owner.Interaction.DebugInputBlocked, "each new opening starts with gameplay protection");
                Click(host,"工具/日志"); Click(host,"冻结读数：关");
                Check(host.GetComponentsInChildren<Text>(true).Any(t => t.text == "冻结读数：开"), "display snapshot can be frozen");
                Click(host,"相机透视：关");
                Check(host.GetComponentsInChildren<Text>(true).Any(t => t.text == "相机透视：开"), "camera-through background can be enabled");
                Click(host,"相机透视：开"); Click(host,"冻结读数：开");
                Check(host.GetComponentsInChildren<ScrollRect>(true).Single().vertical, "mobile page scrolls vertically");
                Check(host.GetComponentsInChildren<Text>(true).All(t => !t.supportRichText), "diagnostic text renders threshold symbols literally");
                if (render)
                {
                    foreach (var component in host.GetComponents<Behaviour>()) component.enabled = false;
                    host.SetActive(true); page.SetOpen(true);
                    RenderPages(host);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(host); UnityEngine.Object.DestroyImmediate(original); }
        }
        private static void Click(GameObject host, string title)
        {
            var button = host.GetComponentsInChildren<Button>(true).First(b => b.GetComponentInChildren<Text>(true).text == title);
            button.onClick.Invoke();
        }
        private static void RenderPages(GameObject host)
        {
            var camera = new GameObject("Debug UI check camera").AddComponent<Camera>();
            camera.transform.SetParent(host.transform,false); camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.09f,.13f,.17f); camera.nearClipPlane = .01f;
            var target = new RenderTexture(1080,1920,24); camera.targetTexture = target;
            var canvas = host.GetComponentInChildren<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera; canvas.planeDistance = 1;
            Texture2D image = null; var previous = RenderTexture.active;
            try
            {
                foreach (var name in new[] { "平面", "手势", "工具/日志" })
                {
                    Click(host,name); Canvas.ForceUpdateCanvases();
                    foreach (var layout in host.GetComponentsInChildren<VerticalLayoutGroup>()) LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)layout.transform);
                    var navigation = host.GetComponentsInChildren<HorizontalLayoutGroup>().First(g => g.name == "Pages");
                    Check(((RectTransform)navigation.transform).rect.height <= 100, "navigation does not consume the scrolling area");
                    Check(host.GetComponentInChildren<ScrollRect>().viewport.rect.height > 500, "portrait view keeps a readable diagnostics area");
                    camera.Render(); RenderTexture.active = target;
                    image = new Texture2D(1080,1920,TextureFormat.RGB24,false);
                    image.ReadPixels(new Rect(0,0,1080,1920),0,0); image.Apply();
                    string filename = name == "平面" ? "Debug-plane.png" : name == "手势" ? "Debug-hand.png" : "Debug-tools.png";
                    File.WriteAllBytes(Path.GetFullPath(filename),image.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(image); image = null;
                }
            }
            finally { RenderTexture.active = previous; camera.targetTexture = null; if (image) UnityEngine.Object.DestroyImmediate(image); UnityEngine.Object.DestroyImmediate(target); }
        }
        public static void RunBatch()
        {
            try
            {
                Run(); RuntimePage(true);
                Debug.Log("[CityDebugChecks] Mobile UI screenshots generated. No native camera or PlayMode required.");
                EditorApplication.Exit(0);
            }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }
        private static void Check(bool condition, string message)
        { checks++; if (!condition) throw new InvalidOperationException("Debug-page check failed: " + message); }
    }
}
