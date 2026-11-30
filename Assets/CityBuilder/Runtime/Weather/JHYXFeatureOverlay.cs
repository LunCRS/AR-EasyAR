using IndependentFeatures.Recognition;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    public sealed class JHYXFeatureOverlay : MonoBehaviour
    {
        public Font UIFont;
        [SerializeField] private bool showHud = true;
        private struct WeatherChoice
        {
            public WeatherKind kind;
            public string label;
            public WeatherChoice(WeatherKind kind, string label) { this.kind = kind; this.label = label; }
        }

        private static readonly WeatherChoice[] WeatherChoices =
        {
            new WeatherChoice(WeatherKind.Clear, "晴"),
            new WeatherChoice(WeatherKind.Cloudy, "多云"),
            new WeatherChoice(WeatherKind.Overcast, "阴"),
            new WeatherChoice(WeatherKind.Fog, "雾"),
            new WeatherChoice(WeatherKind.Haze, "霾"),
            new WeatherChoice(WeatherKind.LightRain, "小雨"),
            new WeatherChoice(WeatherKind.Rain, "中雨"),
            new WeatherChoice(WeatherKind.HeavyRain, "大雨"),
            new WeatherChoice(WeatherKind.Thunder, "雷"),
            new WeatherChoice(WeatherKind.Sleet, "雨夹雪"),
            new WeatherChoice(WeatherKind.LightSnow, "小雪"),
            new WeatherChoice(WeatherKind.Snow, "中雪"),
            new WeatherChoice(WeatherKind.HeavySnow, "大雪")
        };

        private static readonly Color PanelColor = new Color(0.025f, 0.08f, 0.095f, 0.92f);
        private static readonly Color ButtonColor = new Color(0.055f, 0.28f, 0.32f, 0.96f);
        private static readonly Color AccentColor = new Color(0.26f, 0.82f, 0.78f, 1f);

        private JHYXMultiModelClassifier classifier;
        private ARWeatherHUD weather;
        private Font font;
        private Text detectionText;
        private Text objectTypeText;
        private readonly Text[] objectLabels = new Text[3];
        private Text textureText;
        private Text weatherText;
        private RectTransform safeRoot;
        private GameObject debugPanel;
        private float nextUiRefresh;
        private Canvas canvas;
        private GameObject detectionPanelObject;
        private CityGameController game;
        private EasyARCityBridge bridge;

        private void Start()
        {
            if (!showHud) return;
            classifier = GetComponent<JHYXMultiModelClassifier>();
            game = GetComponent<CityGameController>();
            bridge = GetComponent<EasyARCityBridge>();
            weather = GetComponent<ARWeatherHUD>();
            if (!weather) weather = FindObjectOfType<ARWeatherHUD>();
            if (weather) weather.WeatherChanged += OnWeatherChanged;
            ResolveFont();
            BuildUi();
            RefreshText();
        }

        private void OnDestroy()
        {
            if (weather) weather.WeatherChanged -= OnWeatherChanged;
            if (canvas) Destroy(canvas.gameObject);
        }

        private void Update()
        {
            if (!canvas) return;
            UpdateSafeArea();
            if (detectionPanelObject) detectionPanelObject.SetActive(!bridge || !bridge.WaitingForReveal);
            if (canvas) canvas.enabled = !game || !game.UIOverlayOpen;
            if (Time.unscaledTime >= nextUiRefresh)
            {
                nextUiRefresh = Time.unscaledTime + 0.25f;
                RefreshText();
            }
        }

        private void ResolveFont()
        {
            if (UIFont) { font = UIFont; return; }
            var diagnostics = GetComponent<CityBuilderDiagnostics>();
            if (diagnostics && diagnostics.UIFont) { font = diagnostics.UIFont; return; }
            var existing = FindObjectOfType<Text>(true);
            font = existing ? existing.font : Resources.GetBuiltinResource<Font>("Arial.ttf");
        }

        private void BuildUi()
        {
            var canvasObject = new GameObject("JHYX Feature HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1250;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;

            safeRoot = CreateRect("Safe Area", canvasObject.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Vector2.zero);
            UpdateSafeArea();

            var detectionPanel = CreatePanel("Detection Panel", safeRoot, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -310f), new Vector2(980f, 244f), PanelColor);
            detectionPanelObject = detectionPanel.gameObject;
            detectionPanel.GetComponent<Image>().raycastTarget = false;
            detectionText = CreateText("Recognized Object Name", detectionPanel, new Vector2(28f, -12f), new Vector2(920f, 70f), 42, TextAnchor.MiddleLeft, AccentColor);
            objectTypeText = CreateText("Recognized Object Type", detectionPanel, new Vector2(28f, -82f), new Vector2(920f, 42f), 26, TextAnchor.MiddleLeft, Color.white);
            for (int i = 0; i < objectLabels.Length; i++)
            {
                var badge = CreatePanel("Object Label " + (i + 1), detectionPanel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(28f + i * 310f, -132f), new Vector2(296f, 52f), ButtonColor);
                badge.GetComponent<Image>().raycastTarget = false;
                objectLabels[i] = CreateText("Object Name", badge, new Vector2(8f, -2f), new Vector2(280f, 48f), 27, TextAnchor.MiddleCenter, Color.white);
            }
            textureText = CreateText("Texture", detectionPanel, new Vector2(28f, -194f), new Vector2(920f, 38f), 24, TextAnchor.MiddleLeft, new Color(0.72f, 0.86f, 0.88f));

            var bottomRight = new Vector2(1f, 0f);
            var weatherDock = CreatePanel("Weather Dock", safeRoot, bottomRight, bottomRight, bottomRight,
                new Vector2(-18f, 132f), new Vector2(420f, 146f), PanelColor);
            weatherText = CreateText("Weather", weatherDock, new Vector2(16f, -8f), new Vector2(388f, 56f), 27, TextAnchor.MiddleLeft, Color.white);
            CreateButton("Refresh Location", weatherDock, "定位天气", new Vector2(16f, -72f), new Vector2(185f, 62f), 26, () =>
            {
                if (weather) weather.RefreshUsingDeviceLocation();
                if (weatherText) weatherText.text = "天气  正在定位";
            });
            CreateButton("Weather Debug Toggle", weatherDock, "天气调试", new Vector2(219f, -72f), new Vector2(185f, 62f), 26, ToggleDebug);

            var panel = CreatePanel("Weather Debug Panel", safeRoot, bottomRight, bottomRight, bottomRight,
                new Vector2(-18f, 296f), new Vector2(980f, 590f), PanelColor);
            debugPanel = panel.gameObject;
            debugPanel.SetActive(false);
            CreateText("Weather Debug Title", panel, new Vector2(24f, -14f), new Vector2(560f, 58f), 36, TextAnchor.MiddleLeft, AccentColor).text = "切换天气";
            CreateButton("Return to Live Weather", panel, "恢复实况", new Vector2(720f, -12f), new Vector2(230f, 72f), 34,
                () => { if (weather) weather.ClearDebugOverride(); HideDebug(); });

            const float buttonWidth = 220f;
            const float buttonHeight = 94f;
            const float gapX = 18f;
            const float gapY = 16f;
            for (int i = 0; i < WeatherChoices.Length; i++)
            {
                int index = i;
                int row = i / 4;
                int column = i % 4;
                var position = new Vector2(24f + column * (buttonWidth + gapX), -100f - row * (buttonHeight + gapY));
                CreateButton("Weather " + WeatherChoices[i].label, panel, WeatherChoices[i].label, position,
                    new Vector2(buttonWidth, buttonHeight), 42, () =>
                    {
                        if (weather) weather.ForceWeather(WeatherChoices[index].kind, WeatherChoices[index].label);
                        HideDebug();
                    });
            }
        }

        private void RefreshText()
        {
            bool hasObjects = classifier && classifier.HasCurrentObjects;
            if (detectionText)
            {
                if (!classifier || !classifier.IsReady) detectionText.text = "物体识别准备中…";
                else if (!hasObjects) detectionText.text = "未识别到物体";
                else detectionText.text = "已识别：" + JHYXMultiModelClassifier.DisplayObjectName(classifier.RecognizedObjects[0].label);
            }
            if (objectTypeText)
            {
                if (!hasObjects) objectTypeText.text = "请将镜头对准物体，保持片刻";
                else
                {
                    var item = classifier.RecognizedObjects[0];
                    objectTypeText.text = $"类型：{JHYXMultiModelClassifier.DisplayObjectType(item.label)}    识别置信度：{item.confidence:P0}";
                }
            }
            for (int i = 0; i < objectLabels.Length; i++)
            {
                if (!objectLabels[i]) continue;
                string name = null;
                if (hasObjects)
                {
                    // Collapse model variants such as 椅子1/椅子3 into one readable object label.
                    int uniqueIndex = 0;
                    for (int j = 0; j < classifier.RecognizedObjects.Length; j++)
                    {
                        string candidate = JHYXMultiModelClassifier.DisplayObjectName(classifier.RecognizedObjects[j].label);
                        bool duplicate = false;
                        for (int k = 0; k < j; k++)
                            if (JHYXMultiModelClassifier.DisplayObjectName(classifier.RecognizedObjects[k].label) == candidate) { duplicate = true; break; }
                        if (duplicate) continue;
                        if (uniqueIndex++ == i) { name = candidate; break; }
                    }
                }
                objectLabels[i].transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(name));
                objectLabels[i].text = name ?? "";
            }
            if (textureText)
            {
                TextureClassifierSample sample = GetComponent<CityRecognitionController>()?.Classifier?.LatestTexture;
                if (sample == null || !sample.HasResult) textureText.text = "纹理  等待识别";
                else
                {
                    int best = 0;
                    for (int i = 1; i < sample.Scores.Count; i++) if (sample.Scores[i] > sample.Scores[best]) best = i;
                    textureText.text = $"纹理  {sample.Labels[best]}  {sample.Scores[best]:P0}";
                }
            }
            if (weatherText && weather) weatherText.text = "天气  " + weather.WeatherText +
                (weather.DebugLocked ? " · 调试" : weather.Refreshing ? " · 刷新中" : " · " + weather.LocationText);
        }

        private void OnWeatherChanged(WeatherKind kind, string text)
        {
            if (weatherText) weatherText.text = "天气  " + text;
        }

        private void ToggleDebug()
        {
            if (debugPanel) debugPanel.SetActive(!debugPanel.activeSelf);
        }

        private void HideDebug()
        {
            if (debugPanel) debugPanel.SetActive(false);
        }

        private void UpdateSafeArea()
        {
            if (!safeRoot || Screen.width <= 0 || Screen.height <= 0) return;
            Rect safe = Screen.safeArea;
            safeRoot.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
            safeRoot.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
            safeRoot.offsetMin = safeRoot.offsetMax = Vector2.zero;
        }

        private RectTransform CreatePanel(string name, Transform parent, Vector2 min, Vector2 max, Vector2 pivot,
            Vector2 position, Vector2 size, Color color)
        {
            var rect = CreateRect(name, parent, min, max, pivot, position, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            return rect;
        }

        private Text CreateText(string name, Transform parent, Vector2 position, Vector2 size, int fontSize,
            TextAnchor alignment, Color color)
        {
            var rect = CreateRect(name, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), position, size);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private void CreateButton(string name, Transform parent, string label, Vector2 position, Vector2 size,
            int fontSize, UnityEngine.Events.UnityAction action)
        {
            var rect = CreateRect(name, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), position, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = ButtonColor;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            var labelRect = CreateRect("Label", rect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var text = labelRect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.text = label;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.raycastTarget = false;
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            return rect;
        }
    }
}
