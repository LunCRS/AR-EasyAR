using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CityBuilder
{
    public sealed class CityRuntimeControls : MonoBehaviour
    {
        private EasyARCityBridge bridge;
        private Canvas canvas;
        private Button resetButton, resetConfirmButton, resetCancelButton, scaleResetButton;
        private GameObject resetModal, revealPrompt, scaleJoystick;
        private Text countdownText, revealText;
        private RectTransform safeArea;
        private RectTransform scaleJoystickRect, scaleJoystickHandle;
        private float scaleJoystickValue;
        private float resetOpenedAt;
        private bool resetOpen, resetFailed, scaleJoystickHeld;
        private const float ResetDelay = 3f;
        private const float ScaleJoystickSpeed = .75f;
        private const float ScaleJoystickTravel = 220f;

        public void Bind(EasyARCityBridge owner) => bridge = owner;

        private void EnsureCreated()
        {
            if (canvas || !bridge || !bridge.Game) return;
            var root = new GameObject("City runtime controls", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1200;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920); scaler.matchWidthOrHeight = .5f;
            EnsureEventSystem();
            safeArea = (RectTransform)new GameObject("Safe area", typeof(RectTransform)).transform;
            safeArea.SetParent(root.transform, false);
            UpdateSafeArea();

            resetButton = MakeButton(safeArea, "Reset save", "重置存档", new Vector2(1, 0),
                new Vector2(1, 0), new Vector2(-32, 34), new Vector2(210, 82), new Color(.12f, .22f, .30f, .94f));
            resetButton.onClick.AddListener(OpenResetMenu);
            scaleResetButton = MakeButton(safeArea, "Reset city scale", "恢复默认缩放", new Vector2(1, 1),
                new Vector2(1, 1), new Vector2(-32, -126), new Vector2(230, 82), new Color(.17f, .34f, .36f, .96f));
            scaleResetButton.onClick.AddListener(() =>
            {
                ResetScaleJoystick();
                bridge.Game.ResetAreaScale();
            });
            BuildScaleJoystick(safeArea);

            revealPrompt = new GameObject("Reveal gesture prompt", typeof(RectTransform));
            var promptRect = (RectTransform)revealPrompt.transform; promptRect.SetParent(safeArea, false);
            promptRect.anchorMin = new Vector2(.08f, .72f); promptRect.anchorMax = new Vector2(.92f, .87f);
            promptRect.offsetMin = promptRect.offsetMax = Vector2.zero;
            var promptPanel = revealPrompt.AddComponent<Image>(); promptPanel.color = new Color(.04f, .12f, .17f, .78f);
            promptPanel.raycastTarget = false;
            revealText = MakeText("Reveal instruction", promptRect, 34, TextAnchor.MiddleCenter,
                Vector2.zero, Vector2.zero, Color.white);
            revealText.rectTransform.anchorMin = Vector2.zero; revealText.rectTransform.anchorMax = Vector2.one;
            revealText.rectTransform.offsetMin = new Vector2(20, 12); revealText.rectTransform.offsetMax = new Vector2(-20, -12);
            revealText.resizeTextForBestFit = true; revealText.resizeTextMinSize = 22; revealText.resizeTextMaxSize = 34;

            BuildResetModal(root.transform);
            Refresh();
        }

        private void BuildScaleJoystick(Transform parent)
        {
            var root = new GameObject("City scale joystick", typeof(RectTransform), typeof(Image), typeof(EventTrigger));
            scaleJoystick = root;
            scaleJoystickRect = (RectTransform)root.transform;
            scaleJoystickRect.SetParent(parent, false);
            scaleJoystickRect.anchorMin = scaleJoystickRect.anchorMax = new Vector2(0, .5f);
            scaleJoystickRect.pivot = new Vector2(.5f, .5f);
            scaleJoystickRect.anchoredPosition = new Vector2(78, 0);
            scaleJoystickRect.sizeDelta = new Vector2(132, 620);
            var background = root.GetComponent<Image>();
            background.color = new Color(.025f, .08f, .09f, .56f);
            background.raycastTarget = true;

            var trigger = root.GetComponent<EventTrigger>();
            trigger.triggers = new List<EventTrigger.Entry>();
            AddScaleJoystickEvent(trigger, EventTriggerType.PointerDown, HandleScaleJoystickPointerDown);
            AddScaleJoystickEvent(trigger, EventTriggerType.Drag, HandleScaleJoystickDrag);
            AddScaleJoystickEvent(trigger, EventTriggerType.PointerUp, HandleScaleJoystickPointerUp);

            var trackObject = new GameObject("Scale track", typeof(RectTransform), typeof(Image));
            var trackRect = (RectTransform)trackObject.transform;
            trackRect.SetParent(scaleJoystickRect, false);
            trackRect.anchorMin = trackRect.anchorMax = new Vector2(.5f, .5f);
            trackRect.pivot = new Vector2(.5f, .5f);
            trackRect.sizeDelta = new Vector2(12, 420);
            var track = trackObject.GetComponent<Image>();
            track.color = new Color(.48f, .74f, .72f, .72f);
            track.raycastTarget = false;

            var handleObject = new GameObject("Scale handle", typeof(RectTransform), typeof(Image));
            scaleJoystickHandle = (RectTransform)handleObject.transform;
            scaleJoystickHandle.SetParent(scaleJoystickRect, false);
            scaleJoystickHandle.anchorMin = scaleJoystickHandle.anchorMax = new Vector2(.5f, .5f);
            scaleJoystickHandle.pivot = new Vector2(.5f, .5f);
            scaleJoystickHandle.sizeDelta = new Vector2(92, 92);
            var handle = handleObject.GetComponent<Image>();
            handle.color = new Color(.21f, .68f, .62f, .96f);
            handle.raycastTarget = false;

            var up = MakeText("Zoom in indicator", scaleJoystickRect, 30, TextAnchor.MiddleCenter,
                new Vector2(0, 274), new Vector2(72, 42), Color.white);
            up.text = "▲";
            var down = MakeText("Zoom out indicator", scaleJoystickRect, 30, TextAnchor.MiddleCenter,
                new Vector2(0, -274), new Vector2(72, 42), Color.white);
            down.text = "▼";
        }

        private static void AddScaleJoystickEvent(EventTrigger trigger, EventTriggerType type,
            UnityEngine.Events.UnityAction<BaseEventData> callback)
        {
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(callback);
            trigger.triggers.Add(entry);
        }

        private void HandleScaleJoystickPointerDown(BaseEventData eventData)
        {
            scaleJoystickHeld = true;
            UpdateScaleJoystick(eventData as PointerEventData);
        }

        private void HandleScaleJoystickDrag(BaseEventData eventData) => UpdateScaleJoystick(eventData as PointerEventData);

        private void HandleScaleJoystickPointerUp(BaseEventData eventData) => ResetScaleJoystick();

        private void UpdateScaleJoystick(PointerEventData eventData)
        {
            if (eventData == null || !scaleJoystickRect) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(scaleJoystickRect, eventData.position,
                eventData.pressEventCamera, out Vector2 localPoint)) return;
            scaleJoystickValue = Mathf.Clamp(localPoint.y / ScaleJoystickTravel, -1f, 1f);
            if (Mathf.Abs(scaleJoystickValue) < .08f) scaleJoystickValue = 0;
            scaleJoystickHandle.anchoredPosition = new Vector2(0, scaleJoystickValue * ScaleJoystickTravel);
        }

        private void ResetScaleJoystick()
        {
            scaleJoystickHeld = false;
            scaleJoystickValue = 0;
            if (scaleJoystickHandle) scaleJoystickHandle.anchoredPosition = Vector2.zero;
        }

        private void BuildResetModal(Transform parent)
        {
            resetModal = new GameObject("Reset save confirmation", typeof(RectTransform), typeof(Image));
            var modalRect = (RectTransform)resetModal.transform; modalRect.SetParent(parent, false);
            modalRect.anchorMin = Vector2.zero; modalRect.anchorMax = Vector2.one;
            modalRect.offsetMin = modalRect.offsetMax = Vector2.zero;
            resetModal.GetComponent<Image>().color = new Color(0, 0, 0, .58f);

            var panel = new GameObject("Confirmation panel", typeof(RectTransform), typeof(Image));
            var panelRect = (RectTransform)panel.transform; panelRect.SetParent(resetModal.transform, false);
            panelRect.anchorMin = panelRect.anchorMax = new Vector2(.5f, .5f); panelRect.pivot = new Vector2(.5f, .5f);
            panelRect.anchorMin = new Vector2(.06f, .5f); panelRect.anchorMax = new Vector2(.94f, .5f);
            panelRect.sizeDelta = new Vector2(0, 430);
            panel.GetComponent<Image>().color = new Color(.91f, .94f, .93f, .98f);
            MakeText("Confirmation title", panelRect, 40, TextAnchor.MiddleCenter,
                new Vector2(0, 135), new Vector2(600, 72), new Color(.07f, .16f, .20f));
            var title = panelRect.Find("Confirmation title").GetComponent<Text>(); title.text = "重置存档？";
            var detail = MakeText("Confirmation detail", panelRect, 26, TextAnchor.MiddleCenter,
                new Vector2(0, 52), new Vector2(600, 70), new Color(.16f, .25f, .28f));
            detail.text = "建筑、背包、居民、教程及其他存档数据将清除。";
            countdownText = MakeText("Reset countdown", panelRect, 30, TextAnchor.MiddleCenter,
                new Vector2(0, -28), new Vector2(600, 54), new Color(.10f, .39f, .44f));
            resetConfirmButton = MakeButton(panelRect, "Confirm reset", "请等待 3 秒", new Vector2(.5f, 0),
                new Vector2(.5f, 0), new Vector2(-150, 34), new Vector2(270, 76), new Color(.72f, .76f, .75f));
            resetConfirmButton.onClick.AddListener(ConfirmReset);
            resetCancelButton = MakeButton(panelRect, "Cancel reset", "取消", new Vector2(.5f, 0),
                new Vector2(.5f, 0), new Vector2(150, 34), new Vector2(220, 76), new Color(.14f, .30f, .34f));
            resetCancelButton.onClick.AddListener(CloseResetMenu);
            resetModal.SetActive(false);
        }

        private void Update()
        {
            EnsureCreated();
            UpdateSafeArea();
            if (scaleJoystickHeld && bridge && bridge.Game && bridge.Game.CanInteractWithCity &&
                !bridge.Game.QuickCollectionActive && !resetOpen)
                bridge.Game.AdjustAreaScale(scaleJoystickValue * ScaleJoystickSpeed * Time.unscaledDeltaTime);
            else if (scaleJoystickHeld) ResetScaleJoystick();
            if (!resetOpen || !countdownText) return;
            int remaining = Mathf.Max(0, Mathf.CeilToInt(ResetDelay - (Time.unscaledTime - resetOpenedAt)));
            bool ready = Time.unscaledTime - resetOpenedAt >= ResetDelay;
            countdownText.text = resetFailed ? "重置失败，请稍后重试" : ready ? "可以确认重置" : $"请等待 {remaining} 秒";
            resetConfirmButton.interactable = ready;
            SetButtonText(resetConfirmButton, ready ? "确认重置" : $"等待 {remaining} 秒");
        }

        public void Refresh()
        {
            if (canvas && bridge && bridge.Game) canvas.gameObject.SetActive(!bridge.Game.QuickCollectionActive && !(bridge.Community && bridge.Community.Active));
            if (!canvas || !bridge || !bridge.Game || !bridge.Placement) return;
            resetButton.gameObject.SetActive(!bridge.Placement.IsPlaced);
            scaleResetButton.gameObject.SetActive(bridge.Game.CanInteractWithCity && bridge.Game.HasCustomAreaScale);
            bool showScaleJoystick = bridge.Game.CanInteractWithCity && !bridge.Game.QuickCollectionActive && !resetOpen;
            scaleJoystick.SetActive(showScaleJoystick);
            if (!showScaleJoystick) ResetScaleJoystick();
            bool showReveal = bridge.WaitingForReveal && bridge.Game.Ready;
            revealPrompt.SetActive(showReveal);
            if (showReveal) revealText.text = bridge.RevealPrompt;
            if (resetOpen && bridge.Placement.IsPlaced) CloseResetMenu();
        }

        private void OpenResetMenu()
        {
            if (!bridge || !bridge.Placement || bridge.Placement.IsPlaced) return;
            resetOpenedAt = Time.unscaledTime; resetOpen = true; resetFailed = false; resetModal.SetActive(true);
            resetConfirmButton.interactable = false;
            countdownText.text = "请等待 3 秒";
            SetButtonText(resetConfirmButton, "等待 3 秒");
        }

        private void ConfirmReset()
        {
            if (!resetOpen || Time.unscaledTime - resetOpenedAt < ResetDelay || !bridge || !bridge.Game ||
                !bridge.Placement || bridge.Placement.IsPlaced || bridge.Game.Ready || bridge.Game.Model == null)
                return;
            if (bridge.Interaction) bridge.Interaction.CancelAll();
            if (!CitySaveStorage.ResetAll())
            {
                resetFailed = true;
                countdownText.text = "重置失败，请稍后重试";
                return;
            }
            if (!bridge.Game.ResetCityToDefaults()) return;
            PlayerPrefs.DeleteKey(CityTutorialController.ProgressKey);
            PlayerPrefs.DeleteKey("CityBuilder.ModeTutorial.Collection");
            PlayerPrefs.DeleteKey("CityBuilder.ModeTutorial.Build");
            PlayerPrefs.Save();
            bridge.ResetAfterSaveReset();
            CloseResetMenu();
        }

        public void CloseResetMenu()
        {
            resetOpen = false;
            if (resetModal) resetModal.SetActive(false);
        }

        private void UpdateSafeArea()
        {
            if (!safeArea || Screen.width <= 0 || Screen.height <= 0) return;
            Rect area = Screen.safeArea;
            safeArea.anchorMin = new Vector2(area.xMin / Screen.width, area.yMin / Screen.height);
            safeArea.anchorMax = new Vector2(area.xMax / Screen.width, area.yMax / Screen.height);
            safeArea.offsetMin = safeArea.offsetMax = Vector2.zero;
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current || FindObjectOfType<EventSystem>()) return;
            var events = new GameObject("City UI EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            events.transform.SetParent(canvas.transform, false);
        }

        private Button MakeButton(Transform parent, string name, string label, Vector2 anchorMin,
            Vector2 anchorMax, Vector2 position, Vector2 size, Color color)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)obj.transform; rect.SetParent(parent, false);
            rect.anchorMin = anchorMin; rect.anchorMax = anchorMax; rect.pivot = anchorMax;
            rect.anchoredPosition = position; rect.sizeDelta = size;
            var image = obj.GetComponent<Image>(); image.color = color;
            var button = obj.GetComponent<Button>(); button.targetGraphic = image;
            var colors = button.colors; colors.normalColor = color; colors.highlightedColor = Color.Lerp(color, Color.white, .13f);
            colors.pressedColor = Color.Lerp(color, Color.black, .12f); colors.disabledColor = new Color(.48f, .52f, .52f, .85f);
            button.colors = colors;
            var text = MakeText("Label", rect, 27, TextAnchor.MiddleCenter, Vector2.zero, size - new Vector2(18, 12), Color.white);
            text.text = label;
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(8, 4); text.rectTransform.offsetMax = new Vector2(-8, -4);
            return button;
        }

        private Text MakeText(string name, Transform parent, int fontSize, TextAnchor alignment,
            Vector2 position, Vector2 size, Color color)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Text));
            var text = obj.GetComponent<Text>(); var rect = text.rectTransform; rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f); rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position; rect.sizeDelta = size;
            text.font = bridge && bridge.Game && bridge.Game.HintFont ? bridge.Game.HintFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize; text.color = color; text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }

        private static void SetButtonText(Button button, string value)
        {
            if (button && button.transform.Find("Label")) button.transform.Find("Label").GetComponent<Text>().text = value;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) ResetScaleJoystick();
        }

        private void OnDisable()
        {
            CloseResetMenu();
            ResetScaleJoystick();
            if (canvas) canvas.gameObject.SetActive(false);
        }

        private void OnEnable() { if (canvas) canvas.gameObject.SetActive(true); }
        private void OnDestroy() { if (canvas) Destroy(canvas.gameObject); }
    }
}
