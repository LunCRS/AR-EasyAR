using System;
using System.Collections.Generic;
using ARPlacement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CityBuilder
{
    public sealed class CityDebugPage : MonoBehaviour
    {
        public bool IsOpen { get; private set; }
        public CityDebugSession Session { get; private set; }
        private CityBuilderDiagnostics owner;
        private GameObject canvasRoot, shade, panel, tools;
        private Text body, notice, entryLabel, recordingLabel, liveLabel, skeletonLabel, freezeLabel, cameraLabel;
        private ScrollRect scroll;
        private Button recordingButton;
        private readonly List<Button> tabs = new List<Button>();
        private readonly List<Text> values = new List<Text>();
        private readonly List<CityDebugParameter> parameters = new List<CityDebugParameter>();
        private Font font;
        private int page;
        private bool liveGestures, frozen, seeCamera;
        private string[] frozenPages;
        private string frozenReport;
        private float nextRefresh;

        public void Initialize(CityBuilderDiagnostics owner, CityDebugSession session)
        {
            this.owner = owner; Session = session;
            font = owner.UIFont ? owner.UIFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            canvasRoot = new GameObject("CityBuilder Mobile Debug", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasRoot.transform.SetParent(transform, false);
            var canvas = canvasRoot.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32000;
            var scaler = canvasRoot.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920); scaler.matchWidthOrHeight = .5f;
            if (!EventSystem.current && !FindObjectOfType<EventSystem>())
            {
                var events = new GameObject("Debug EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                events.transform.SetParent(canvasRoot.transform, false);
            }
            var shadeRect = Rect("Modal touch blocker", canvasRoot.transform);
            Stretch(shadeRect); shade = shadeRect.gameObject;
            shade.AddComponent<Image>().color = new Color(0,0,0,.35f);
            var safe = Rect("Safe area", canvasRoot.transform); Stretch(safe); safe.gameObject.AddComponent<SafeAreaPanel>();
            var panelRect = Rect("Debug page", safe); panel = panelRect.gameObject;
            panelRect.anchorMin = Vector2.zero; panelRect.anchorMax = new Vector2(1,.84f);
            panelRect.offsetMin = new Vector2(12,12); panelRect.offsetMax = new Vector2(-12,-12);
            panel.AddComponent<Image>().color = new Color(.035f,.055f,.08f,.97f);
            var layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(20,20,18,18); layout.spacing = 14;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            Label("运行时调试 · Android", panel.transform, 42, 62);
            var navigation = Row("Pages", panel.transform, 88);
            string[] names = { "概览", "平面", "手势", "工具/日志" };
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                tabs.Add(Button(names[i], navigation, () => SelectPage(index), out _));
            }
            var actions = Row("Quick actions", panel.transform, 88);
            Button("复制报告", actions, () => Session.CopyReport(frozen ? frozenReport : null), out _);
            recordingButton = Button("记录 30 秒", actions, () => Session.BeginRecording(), out recordingLabel);
            Button("手势实测：关", actions, ToggleLiveGestures, out liveLabel);
            notice = Label("", panel.transform, 27, 112);
            notice.color = new Color(.95f,.83f,.48f);
            notice.verticalOverflow = VerticalWrapMode.Truncate;

            var scrollRoot = Rect("Scrollable diagnostics", panel.transform);
            scrollRoot.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
            scrollRoot.gameObject.AddComponent<Image>().color = new Color(1,1,1,.025f);
            scroll = scrollRoot.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 45;
            var viewport = Rect("Viewport", scrollRoot); Stretch(viewport); viewport.gameObject.AddComponent<RectMask2D>();
            var content = Rect("Content", viewport);
            content.anchorMin = new Vector2(0,1); content.anchorMax = Vector2.one;
            content.pivot = new Vector2(.5f,1); content.sizeDelta = Vector2.zero;
            var vertical = content.gameObject.AddComponent<VerticalLayoutGroup>(); vertical.spacing = 18;
            vertical.padding = new RectOffset(12,12,12,18); vertical.childControlWidth = vertical.childControlHeight = true;
            vertical.childForceExpandHeight = false; vertical.childForceExpandWidth = true;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>(); fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content; scroll.viewport = viewport;
            tools = Rect("Runtime tools", content).gameObject;
            var toolLayout = tools.AddComponent<VerticalLayoutGroup>(); toolLayout.spacing = 14;
            toolLayout.childControlHeight = toolLayout.childControlWidth = true;
            toolLayout.childForceExpandHeight = false; toolLayout.childForceExpandWidth = true;
            var toolRow = Row("Snapshots", tools.transform, 88);
            Button("保存报告", toolRow, () => Session.SaveReport(frozen ? frozenReport : null), out _);
            Button("冻结读数：关", toolRow, ToggleFreeze, out freezeLabel);
            var recovery = Row("Recovery", tools.transform, 88);
            Button("取消当前抓取", recovery, () => Session.CancelInteraction(), out _);
            Button("重新扫描平面", recovery, () => Session.UnlockPlacement(), out _);
            var options = Row("Options", tools.transform, 88);
            Button("手部骨架：关", options, ToggleSkeleton, out skeletonLabel);
            Button("相机透视：关", options, ToggleCamera, out cameraLabel);
            Button("清空诊断统计", options, () => Session.ClearStatistics(), out _);
            Button("恢复启动参数", Row("Defaults", tools.transform, 88), () => Session.RestoreDefaults(), out _);
            Label("临时参数 · 每次只改一个，再关闭页面测试\n捏合开始值始终小于松开值；不保存到项目资源。", tools.transform, 30, 100);
            foreach (var parameter in Session.Parameters) AddParameter(parameter, tools.transform);
            body = Label("", content, 32, -1);
            body.gameObject.AddComponent<LayoutElement>().minHeight = 120;
            var entry = Button("调试", safe, () => SetOpen(!IsOpen), out entryLabel);
            var entryRect = (RectTransform)entry.transform;
            entryRect.anchorMin = entryRect.anchorMax = new Vector2(1,1); entryRect.pivot = new Vector2(1,1);
            entryRect.sizeDelta = new Vector2(190,90); entryRect.anchoredPosition = new Vector2(-16,-14);
            SetOpen(false); RefreshLabels();
        }
        public void SetOpen(bool open)
        {
            IsOpen = open; liveGestures = false; frozen = false; frozenPages = null; frozenReport = null;
            if (shade) shade.SetActive(open); if (panel) panel.SetActive(open);
            if (entryLabel) entryLabel.text = open ? "关闭调试" : "调试";
            if (owner && owner.Interaction)
            {
                owner.Interaction.CancelAll();
                owner.Interaction.DebugInputBlocked = open && !liveGestures;
            }
            if (Session) Session.Log.Add(open ? "[面板] 已打开" : "[面板] 已关闭");
            RefreshLabels();
        }
        private void SelectPage(int index)
        {
            page = Mathf.Clamp(index,0,3);
            if (tools) tools.SetActive(page == 3);
            for (int i = 0; i < tabs.Count; i++) tabs[i].GetComponent<Image>().color = i == page ? new Color(.10f,.40f,.62f) : new Color(.13f,.18f,.24f);
            if (scroll) scroll.verticalNormalizedPosition = 1;
            RefreshLabels();
        }
        private void ToggleLiveGestures()
        {
            liveGestures = !liveGestures;
            if (owner.Interaction)
            { owner.Interaction.CancelAll(); owner.Interaction.DebugInputBlocked = IsOpen && !liveGestures; }
            Session.Log.Add(liveGestures ? "[面板] 手势实测开启，建筑会响应手势" : "[面板] 手势实测关闭，保护建筑交互");
            RefreshLabels();
        }
        private void ToggleSkeleton() { Session.SetSkeleton(!owner.ShowSkeleton); RefreshLabels(); }
        private void ToggleCamera()
        {
            seeCamera = !seeCamera;
            panel.GetComponent<Image>().color = new Color(.035f,.055f,.08f,seeCamera ? .52f : .97f);
            shade.GetComponent<Image>().color = new Color(0,0,0,seeCamera ? 0 : .35f);
            RefreshLabels();
        }
        private void ToggleFreeze()
        {
            frozen = !frozen;
            if (frozen) { frozenReport = Session.BuildReport(); frozenPages = (string[])Session.Pages.Clone(); }
            else { frozenReport = null; frozenPages = null; }
            RefreshLabels();
        }
        private void Update()
        {
            if (IsOpen && Input.GetKeyDown(KeyCode.Escape)) SetOpen(false);
            if (IsOpen && Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + .25f; RefreshLabels(); }
        }
        private void RefreshLabels()
        {
            if (!Session || !body) return;
            body.text = frozen && frozenPages != null ? frozenPages[page] : Session.Pages[page];
            notice.text = (frozen ? "已冻结：复制/保存使用快照，后台记录继续。\n" : "") + Session.Notice + "\n" + Session.RecordingState + " · 上下滑动查看";
            recordingLabel.text = Session.Recording ? "记录中 " + Session.RecordingRemaining.ToString("0") + "s" : "记录 30 秒";
            recordingButton.interactable = !Session.Recording;
            liveLabel.text = liveGestures ? "手势实测：开" : "手势实测：关";
            skeletonLabel.text = owner.ShowSkeleton ? "手部骨架：开" : "手部骨架：关";
            cameraLabel.text = seeCamera ? "相机透视：开" : "相机透视：关";
            freezeLabel.text = frozen ? "冻结读数：开" : "冻结读数：关";
            for (int i = 0; i < values.Count; i++) values[i].text = parameters[i].Display;
            if (tools.activeSelf != (page == 3)) SelectPage(page);
        }
        private void AddParameter(CityDebugParameter parameter, Transform parent)
        {
            var row = Row(parameter.Label, parent, 92);
            var name = Label(parameter.Label, row, 30, -1);
            name.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            var value = Label(parameter.Display, row, 30, -1);
            value.alignment = TextAnchor.MiddleCenter; value.gameObject.AddComponent<LayoutElement>().preferredWidth = 180;
            var minus = Button("−", row, () => { parameter.Adjust(-1); RefreshLabels(); }, out _);
            minus.GetComponent<LayoutElement>().preferredWidth = 82;
            var plus = Button("+", row, () => { parameter.Adjust(1); RefreshLabels(); }, out _);
            plus.GetComponent<LayoutElement>().preferredWidth = 82;
            values.Add(value); parameters.Add(parameter);
        }
        private Text Label(string text, Transform parent, int size, float height)
        {
            var rect = Rect(text.Length > 24 ? "Diagnostic text" : text, parent);
            var label = rect.gameObject.AddComponent<Text>(); label.font = font; label.fontSize = size;
            label.text = text; label.color = new Color(.9f,.94f,.98f); label.supportRichText = false;
            label.alignment = TextAnchor.UpperLeft; label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow; label.raycastTarget = false;
            if (height >= 0) rect.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return label;
        }
        private Button Button(string title, Transform parent, UnityEngine.Events.UnityAction action, out Text label)
        {
            var rect = Rect(title, parent);
            rect.gameObject.AddComponent<LayoutElement>().minHeight = 82;
            var image = rect.gameObject.AddComponent<Image>(); image.color = new Color(.13f,.18f,.24f);
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            button.onClick.AddListener(action); button.navigation = new Navigation { mode = Navigation.Mode.None };
            label = Label(title, rect, 32, -1); Stretch((RectTransform)label.transform);
            label.alignment = TextAnchor.MiddleCenter;
            ((RectTransform)label.transform).offsetMin = new Vector2(8,4); ((RectTransform)label.transform).offsetMax = new Vector2(-8,-4);
            return button;
        }
        private static RectTransform Row(string label, Transform parent, float height)
        {
            var rect = Rect(label,parent);
            var element = rect.gameObject.AddComponent<LayoutElement>();
            element.preferredHeight = height; element.flexibleHeight = 0;
            var layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>(); layout.spacing = 12;
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = true;
            return rect;
        }
        private static RectTransform Rect(string label, Transform parent)
        {
            var rect = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false); return rect;
        }
        private static void Stretch(RectTransform rect)
        { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        private void OnDisable()
        {
            IsOpen = false;
            if (entryLabel) entryLabel.text = "调试";
            if (shade) shade.SetActive(false); if (panel) panel.SetActive(false);
            if (owner && owner.Interaction) owner.Interaction.DebugInputBlocked = false;
            if (canvasRoot) canvasRoot.SetActive(false);
        }
        private void OnEnable() { if (canvasRoot) canvasRoot.SetActive(true); }
        private void OnDestroy() { if (canvasRoot) BuildingFeedbackGeometry.Dispose(canvasRoot); }
    }
}
