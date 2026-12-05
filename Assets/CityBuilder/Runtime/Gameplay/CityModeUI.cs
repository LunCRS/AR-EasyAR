using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CityBuilder
{
    // Screen-space controls for the existing collection and city-building flows.
    public sealed class CityModeUI : MonoBehaviour
    {
        public static bool OpenProfileOnNextLoad { get; set; }
        private EasyARCityBridge bridge;
        private RectTransform safe, canvasRoot;
        private RawImage card;
        private GameObject tutorial, modeSelection, modeSelectionBackground, topNavigation, inventoryControl, guide;
        private RawImage modeSwitch;
        private Text counter, inventory;
        private Button collectionButton, buildButton;
        private bool lastCollection, initialized, tutorialCollection, needsRelease;
        private CityPagesUI pages;
        private int page;
        private long lastHand = -1;
        private float shownAt, holdingAt = -1;
        private Sprite placeSprite;
        private Sprite replaceSprite;
        private static Color Ink => CityTheme.Ink;
        private static Color Pink => CityTheme.Accent;
        private static readonly string[] CollectionCards = { "collection_card1", "collection_card2", "collection_card3" };
        private static readonly string[] BuildCards = { "build_card", "build_card2", "build_card3" };
        private const string BuildTutorialSeenKey = "CityBuilder.BuildTutorialSeen";
        private const string LootTutorialSeenKey = "CityBuilder.LootTutorialSeen";

        public void Bind(EasyARCityBridge owner) { bridge = owner; }
        public void SetCommunityHidden(bool value) { if (safe) safe.parent.gameObject.SetActive(!value); }
        public void OpenOnlineProfile()
        {
            if (!pages) return;
            if (modeSelection) modeSelection.SetActive(false);
            if (modeSelectionBackground) modeSelectionBackground.SetActive(false);
            if (topNavigation) topNavigation.SetActive(true);
            if (tutorial) tutorial.SetActive(false);
            pages.Open("profile");
        }

        private void Start()
        {
            if (!bridge || !bridge.Game || !bridge.QuickCollection) return;
            bool openProfile = OpenProfileOnNextLoad;
            OpenProfileOnNextLoad = false;
            CreateUI();
            StylePlacementButton();
            // Initialise controls without consuming a tutorial behind mode selection.
            RefreshMode(false, false);
            tutorial.SetActive(false);
            if (openProfile)
            {
                modeSelection.SetActive(false);
                if (modeSelectionBackground) modeSelectionBackground.SetActive(false);
                if (topNavigation) topNavigation.SetActive(true);
                pages.Open("profile");
            }
            else ShowModeSelection();
        }

        private void CreateUI()
        {
            var root = new GameObject("Mode interface", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            canvasRoot = root.GetComponent<RectTransform>();
            var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 1300;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            // The Figma mobile frames are 2010 x 4370 (the same aspect ratio as the
            // onboarding UI's 1080 x 2340 reference canvas).  Keeping this canvas on
            // that ratio prevents the placement controls and tutorial cards from being
            // vertically cropped on the target phones.
            scaler.referenceResolution = new Vector2(1080, 2340); scaler.matchWidthOrHeight = .5f;
            if (!FindObjectOfType<EventSystem>())
            {
                var events = new GameObject("Mode EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                events.transform.SetParent(root.transform, false);
            }
            var backgroundRect = Rect("Mode selection background", root.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            modeSelectionBackground = backgroundRect.gameObject;
            var backgroundTexture = Resources.Load<Texture2D>("选择模式界面/iPhone 17 - 252");
            if (backgroundTexture)
            {
                var background = modeSelectionBackground.AddComponent<RawImage>();
                background.texture = backgroundTexture;
                background.color = Color.white;
                background.raycastTarget = false;
            }
            modeSelectionBackground.SetActive(false);

            safe = Rect("Safe area", root.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            pages = gameObject.AddComponent<CityPagesUI>();
            pages.Bind(bridge, safe, canvasRoot);

            // Top navigation shared by Build and Loot.  The callbacks below are the
            // existing ones, so this layout change does not alter mode or Home logic.
            // This is visual chrome, not safe-area-only content: parent it to the
            // full canvas so the white header continues around the notch instead
            // of leaving a black strip above the gameplay controls.
            var topBar = Rect("Mode navigation", canvasRoot, new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, new Vector2(0, 290));
            topNavigation = topBar.gameObject;
            topBar.pivot = new Vector2(.5f, 1);
            var topBackground = topBar.gameObject.AddComponent<Image>();
            topBackground.color = Color.white;
            topBackground.raycastTarget = false;
            var home = ImageButton("Home", topBar, "home", new Vector2(0, .5f), new Vector2(94, -35), new Vector2(68, 68));
            home.onClick.AddListener(() => pages.Open("community"));
            var modeSwitchRect = Rect("Mode switch artwork", topBar, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                new Vector2(0, -35), new Vector2(500, 98));
            modeSwitch = modeSwitchRect.gameObject.AddComponent<RawImage>();
            modeSwitch.texture = Resources.Load<Texture2D>("切换模式UI/Group 524");
            modeSwitch.raycastTarget = false;
            collectionButton = ModeSwitchButton("Loot mode", topBar, new Vector2(-125, -35), () => bridge.QuickCollection.SetActive(true));
            buildButton = ModeSwitchButton("Build mode", topBar, new Vector2(125, -35), () => bridge.QuickCollection.SetActive(false));
            var guideButton = GuideButton(topBar);
            guideButton.onClick.AddListener(ShowGuide);
            var inventoryButton = CityInterfaceArt.Button("inventory_button", safe, new Vector2(0, 0), new Vector2(145, 280),
                new Vector2(150, 150), () => pages.Open("inventory"));
            inventoryControl = inventoryButton.gameObject;
            inventory = Label("Inventory count", safe, new Vector2(0, 0), new Vector2(255, 280), new Vector2(90, 56), 30);
            inventory.alignment = TextAnchor.MiddleLeft;

            tutorial = new GameObject("Mode tutorial", typeof(RectTransform)); tutorial.transform.SetParent(safe, false);
            var tutorialRect = (RectTransform)tutorial.transform; tutorialRect.anchorMin = Vector2.zero; tutorialRect.anchorMax = Vector2.one;
            tutorialRect.offsetMin = tutorialRect.offsetMax = Vector2.zero;
            var shade = tutorial.AddComponent<UnityEngine.UI.Image>(); shade.color = CityTheme.Overlay; shade.raycastTarget = true;
            // The tutorial artwork contains the instructional copy.  It must be
            // large enough to read on a phone, rather than a small floating card.
            card = Image("Tutorial card", tutorial.transform, "build_card", new Vector2(.5f, .55f), Vector2.zero, new Vector2(760, 930));
            counter = Label("Tutorial page", tutorial.transform, new Vector2(.5f, .55f), new Vector2(0, -510), new Vector2(220, 54), 32);
            var close = TextButton("Close tutorial", tutorial.transform, "X", new Vector2(.5f, .55f), new Vector2(415, 430), new Vector2(82, 82), Pink);
            close.onClick.AddListener(CloseTutorial);
            tutorial.SetActive(false);
            BuildModeSelection();
        }

        private void BuildModeSelection()
        {
            var rect = Rect("Choose mode", safe, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            rect.offsetMin = rect.offsetMax = Vector2.zero; modeSelection = rect.gameObject;
            CityInterfaceArt.Button("choose_build", rect, new Vector2(.5f, .47f), Vector2.zero,
                new Vector2(790, 325), () => ChooseMode(false));
            CityInterfaceArt.Button("choose_loot", rect, new Vector2(.5f, .24f), Vector2.zero,
                new Vector2(790, 325), () => ChooseMode(true));
            modeSelection.SetActive(false);
        }
        private void ShowModeSelection()
        {
            if (!modeSelection || (pages && pages.IsOpen)) return;
            tutorial.SetActive(false);
            if (topNavigation) topNavigation.SetActive(false);
            if (inventoryControl) inventoryControl.SetActive(false);
            if (inventory) inventory.gameObject.SetActive(false);
            if (modeSelectionBackground) modeSelectionBackground.SetActive(true);
            modeSelection.SetActive(true); modeSelection.transform.SetAsLastSibling();
            bridge.Interaction?.CancelAll(); bridge.Game.CancelDrag(); bridge.Game.UIOverlayOpen = true;
        }

        private void ShowGuide()
        {
            if (guide) { guide.SetActive(true); return; }
            guide = new GameObject("Gameplay guide", typeof(RectTransform));
            guide.transform.SetParent(canvasRoot, false);
            var guideRect = (RectTransform)guide.transform;
            guideRect.anchorMin = Vector2.zero; guideRect.anchorMax = Vector2.one;
            guideRect.offsetMin = guideRect.offsetMax = Vector2.zero;
            var pager = guide.AddComponent<CityGuidePager>();
            pager.Initialize(new[] { "说明书界面/Group 614", "说明书界面/Group 613", "说明书界面/Group 612" });
            pager.OnClose = CloseGuide;
            bridge.Game.UIOverlayOpen = true;
        }

        private void CloseGuide()
        {
            if (guide) guide.SetActive(false);
            if (bridge && bridge.Game) bridge.Game.UIOverlayOpen = false;
        }
        private void ChooseMode(bool collection)
        {
            modeSelection.SetActive(false);
            if (modeSelectionBackground) modeSelectionBackground.SetActive(false);
            if (topNavigation) topNavigation.SetActive(true);
            if (inventoryControl) inventoryControl.SetActive(true);
            if (inventory) inventory.gameObject.SetActive(true);
            bridge.Game.UIOverlayOpen = false;
            bridge.QuickCollection.SetActive(collection); RefreshMode(collection);
        }

        private void StylePlacementButton()
        {
            if (!bridge.Placement || !bridge.Placement.PlaceButton) return;
            var button = bridge.Placement.PlaceButton;
            var image = button.GetComponent<Image>();
            var placeTexture = Resources.Load<Texture2D>("CityModes/build_place");
            // The replacement artwork is intentionally loaded as a Texture2D: it
            // stays usable even when the supplied PNG is imported as a default
            // texture rather than a Unity Sprite.
            var replaceTexture = Resources.Load<Texture2D>("build模式/Group 480");
            if (image && placeTexture)
            {
                placeSprite = Sprite.Create(placeTexture, new Rect(0, 0, placeTexture.width, placeTexture.height), new Vector2(.5f, .5f));
                image.sprite = placeSprite; image.type = UnityEngine.UI.Image.Type.Simple; image.preserveAspect = true; image.color = Color.white;
            }
            if (replaceTexture)
                replaceSprite = Sprite.Create(replaceTexture, new Rect(0, 0, replaceTexture.width, replaceTexture.height), new Vector2(.5f, .5f));
            if (bridge.Placement.ButtonLabel) bridge.Placement.ButtonLabel.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!safe || !bridge || !bridge.QuickCollection) return;
            var area = Screen.safeArea;
            if (Screen.width > 0 && Screen.height > 0)
            {
                safe.anchorMin = new Vector2(area.xMin / Screen.width, area.yMin / Screen.height);
                safe.anchorMax = new Vector2(area.xMax / Screen.width, area.yMax / Screen.height);
                safe.offsetMin = safe.offsetMax = Vector2.zero;
            }
            bool collection = bridge.QuickCollection.Active;
            bool selectingMode = modeSelection && modeSelection.activeSelf;
            bool showInventory = !selectingMode && collection;
            if (inventoryControl) inventoryControl.SetActive(showInventory);
            if (inventory) inventory.gameObject.SetActive(showInventory);
            if (!initialized || collection != lastCollection) RefreshMode(collection);
            if (bridge.Placement && bridge.Placement.PlaceButton && bridge.Placement.ButtonLabel)
            {
                bool placed = bridge.Placement.IsPlaced;
                var image = bridge.Placement.PlaceButton.GetComponent<Image>();
                if (image) image.sprite = placed && replaceSprite ? replaceSprite : placeSprite;
                // REPLACE is part of the supplied artwork.  Keeping the legacy
                // label hidden prevents it from being drawn over the new button.
                bridge.Placement.ButtonLabel.gameObject.SetActive(false);
            }
            if (bridge.Game.Model != null)
            {
                int count = bridge.Game.Model.OverflowCount;
                foreach (int id in bridge.Game.Model.Slots) if (id != 0) count++;
                inventory.text = count.ToString();
            }
            if (!tutorial.activeSelf) return;
            var hands = bridge.Interaction ? bridge.Interaction.Hands : null;
            if (!hands || !hands.Valid) { holdingAt = -1; return; }
            if (hands.Sequence == lastHand) return;
            lastHand = hands.Sequence;
            bool thumbs = HandGestureState.IsThumbsUp(hands.Landmarks, hands.ScreenPoints);
            if (!thumbs) { needsRelease = false; holdingAt = -1; return; }
            if (needsRelease || Time.unscaledTime - shownAt < 3f) return;
            if (holdingAt < 0) holdingAt = Time.unscaledTime;
            if (Time.unscaledTime - holdingAt >= .3f) NextPage();
        }

        private void RefreshMode(bool collection, bool showTutorial = true)
        {
            initialized = true; lastCollection = collection;
            collectionButton.interactable = !collection; buildButton.interactable = collection;
            if (modeSwitch) modeSwitch.texture = Resources.Load<Texture2D>(collection ? "切换模式UI/Group 520" : "切换模式UI/Group 524");
            if (tutorial.activeSelf) tutorial.SetActive(false);
            bridge.Game.UIOverlayOpen = false;
            // Each mode shows its tutorial only on the first entry.
            if (showTutorial && !ModeTutorialWasSeen(collection)) ShowTutorial(collection);
        }

        private void ShowTutorial(bool collection)
        {
            MarkModeTutorialSeen(collection);
            tutorialCollection = collection; page = 0; tutorial.SetActive(true);
            bridge.Game.UIOverlayOpen = true; bridge.Interaction?.CancelAll(); ShowPage();
        }
        private void ShowPage()
        {
            card.texture = Resources.Load<Texture2D>("CityModes/" + (tutorialCollection ? CollectionCards[page] : BuildCards[page]));
            counter.text = (page + 1) + " / " + (tutorialCollection ? CollectionCards.Length : BuildCards.Length);
            shownAt = Time.unscaledTime; holdingAt = -1; lastHand = -1; needsRelease = true;
        }
        private void NextPage()
        {
            page++;
            if (page >= (tutorialCollection ? CollectionCards.Length : BuildCards.Length)) CloseTutorial();
            else ShowPage();
        }
        private void CloseTutorial()
        {
            tutorial.SetActive(false);
            bridge.Game.UIOverlayOpen = false;
            if (!tutorialCollection && page >= BuildCards.Length && !TutorialWasCompleted())
                bridge.Game.MarkTutorialCompleted();
        }

        private bool TutorialWasCompleted()
        {
            return bridge && bridge.Game && CitySaveStorage.Load().TutorialCompleted;
        }

        private bool ModeTutorialWasSeen(bool collection)
        {
            if (!collection && TutorialWasCompleted()) return true;
            return PlayerPrefs.GetInt(collection ? LootTutorialSeenKey : BuildTutorialSeenKey, 0) == 1;
        }

        private static void MarkModeTutorialSeen(bool collection)
        {
            PlayerPrefs.SetInt(collection ? LootTutorialSeenKey : BuildTutorialSeenKey, 1);
            PlayerPrefs.Save();
        }

        private static Button ModeSwitchButton(string name, Transform parent, Vector2 position, UnityEngine.Events.UnityAction action)
        {
            var rect = Rect(name, parent, new Vector2(.5f, .5f), new Vector2(.5f, .5f), position, new Vector2(250, 98));
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.clear;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            return button;
        }

        private static Button GuideButton(Transform parent)
        {
            var rect = Rect("Guide", parent, new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(-90, -35), new Vector2(70, 84));
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = Resources.Load<Texture2D>("说明书界面/Group 402");
            image.color = Color.white;
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            return button;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max, Vector2 pos, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform; rect.SetParent(parent, false);
            rect.anchorMin = min; rect.anchorMax = max; rect.anchoredPosition = pos; rect.sizeDelta = size; return rect;
        }
        private static RawImage Image(string name, Transform parent, string asset, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var rect = Rect(name, parent, anchor, anchor, pos, size); var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = Resources.Load<Texture2D>("CityModes/" + asset); image.raycastTarget = false; return image;
        }
        private static Button ImageButton(string name, Transform parent, string asset, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var image = Image(name, parent, asset, anchor, pos, size); image.raycastTarget = true;
            return image.gameObject.AddComponent<Button>();
        }
        private static Text Label(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize)
        {
            var rect = Rect(name, parent, anchor, anchor, pos, size); var text = rect.gameObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.fontSize = fontSize; text.alignment = TextAnchor.MiddleCenter;
            // These labels sit on top of camera imagery and coloured controls in both
            // themes, so they retain the high-contrast foreground colour.
            text.color = Color.white; text.raycastTarget = false; return text;
        }
        private static Button TextButton(string name, Transform parent, string caption, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
        {
            var rect = Rect(name, parent, anchor, anchor, pos, size); var image = rect.gameObject.AddComponent<Image>(); image.color = color;
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            var colors = button.colors; colors.disabledColor = new Color(color.r, color.g, color.b, .55f); button.colors = colors;
            var label = Label("Label", rect, new Vector2(.5f, .5f), Vector2.zero, size, 27); label.text = caption; label.fontStyle = FontStyle.Bold;
            return button;
        }
        private void OnDestroy() { if (placeSprite) BuildingFeedbackGeometry.Dispose(placeSprite); }
    }

    // Displays the three Figma guide exports and supports horizontal swipes.
    internal sealed class CityGuidePager : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        private string[] resources;
        private RawImage image;
        private Vector2 pointerDown;
        private int index;
        public Action OnClose;

        public void Initialize(string[] resourcePaths)
        {
            resources = resourcePaths;
            var backdrop = gameObject.AddComponent<Image>();
            backdrop.color = Color.clear;
            backdrop.raycastTarget = true;
            image = new GameObject("Guide page", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            image.transform.SetParent(transform, false);
            var rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = new Vector2(0, -290);
            image.raycastTarget = false;
            Show(0);

            var close = new GameObject("Close guide", typeof(RectTransform), typeof(Image), typeof(Button));
            close.transform.SetParent(transform, false);
            var closeRect = close.GetComponent<RectTransform>();
            closeRect.anchorMin = closeRect.anchorMax = new Vector2(1, 1);
            closeRect.anchoredPosition = new Vector2(-70, -395);
            closeRect.sizeDelta = new Vector2(110, 110);
            var closeImage = close.GetComponent<Image>();
            closeImage.color = Color.clear;
            var closeButton = close.GetComponent<Button>();
            closeButton.targetGraphic = closeImage;
            closeButton.onClick.AddListener(() => OnClose?.Invoke());
        }

        public void OnPointerDown(PointerEventData eventData) => pointerDown = eventData.position;

        public void OnPointerUp(PointerEventData eventData)
        {
            float horizontal = eventData.position.x - pointerDown.x;
            if (Mathf.Abs(horizontal) < Screen.width * .07f) return;
            if (horizontal < 0 && index < resources.Length - 1) Show(index + 1);
            else if (horizontal > 0 && index > 0) Show(index - 1);
        }

        private void Show(int pageIndex)
        {
            index = pageIndex;
            var texture = Resources.Load<Texture2D>(resources[index]);
            if (!texture) return;
            image.texture = texture;
            image.color = Color.white;
        }
    }
}
