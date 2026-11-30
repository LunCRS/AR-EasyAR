using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using System.Collections;
using UnityEngine.UI;

namespace CityBuilder
{
    // Screen-space controls for the existing collection and city-building flows.
    public sealed class CityModeUI : MonoBehaviour
    {
        private EasyARCityBridge bridge;
        private RectTransform safe;
        private RawImage header, card;
        private GameObject tutorial, modeSelection;
        private Image collectionTab, buildTab;
        private Text counter, inventory, placementHint;
        private Button collectionButton, buildButton;
        private bool lastCollection, initialized, tutorialCollection, needsRelease;
        private CityPagesUI pages;
        private int page;
        private long lastHand = -1;
        private float shownAt, holdingAt = -1;
        private Sprite placeSprite;
        private Sprite originalPlaceSprite;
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
            if (tutorial) tutorial.SetActive(false);
            pages.Open("profile");
        }

        private void Start()
        {
            if (!bridge || !bridge.Game || !bridge.QuickCollection) return;
            CreateUI();
            StylePlacementButton();
            RefreshMode(false);
            tutorial.SetActive(false);
            ShowModeSelection();
        }

        private void CreateUI()
        {
            var root = new GameObject("Mode interface", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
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
            safe = Rect("Safe area", root.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            header = Image("Mode title", safe, "build_header", new Vector2(.5f, 1), new Vector2(0, -90), new Vector2(410, 66));
            header.raycastTarget = true;
            header.gameObject.AddComponent<Button>().onClick.AddListener(ShowModeSelection);
            // The mode title artwork is replaced by the compact mode switcher.
            // Keep the header object for compatibility, but do not render the
            // oversized BUILD/LOOT wordmark above the play area.
            header.gameObject.SetActive(false);
            pages = gameObject.AddComponent<CityPagesUI>();
            pages.Bind(bridge, safe);
            var community = TextButton("Community", safe, "COMMUNITY", new Vector2(.5f, 1), new Vector2(-140, -180), new Vector2(250, 60), Ink);
            community.onClick.AddListener(() => pages.Open("community"));
            // Community is now opened from the home icon, so the duplicate text
            // button should not remain on the build screen.
            community.gameObject.SetActive(false);
            var npcLog = TextButton("NPC log", safe, "NPC LOG", new Vector2(1, 1), new Vector2(-160, -255), new Vector2(250, 56), Pink);
            npcLog.onClick.AddListener(() => pages.Open("npc-log"));
            var home = ImageButton("Home", safe, "home", new Vector2(0, 1), new Vector2(80, -85), new Vector2(75, 75));
            home.onClick.AddListener(() => pages.Open("community"));
            var modeTrack = CityInterfaceArt.Art("mode_track", safe, new Vector2(.5f, 0), new Vector2(0, 95), new Vector2(640, 126));
            MoveModeTrackToTop(modeTrack);
            buildButton = CityInterfaceArt.Button("build_tab", safe, new Vector2(.5f, 0), new Vector2(-155, 95),
                new Vector2(290, 85), () => bridge.QuickCollection.SetActive(false));
            collectionButton = CityInterfaceArt.Button("loot_tab", safe, new Vector2(.5f, 0), new Vector2(155, 95),
                new Vector2(290, 85), () => bridge.QuickCollection.SetActive(true));
            MoveModeButtonToTop(buildButton, -155);
            MoveModeButtonToTop(collectionButton, 155);
            buildTab = buildButton.GetComponent<Image>(); collectionTab = collectionButton.GetComponent<Image>();
            placementHint = Label("Placement hint", safe, new Vector2(.5f, 1), new Vector2(-165, -255), new Vector2(600, 70), 25);
            placementHint.text = "Scan a flat surface, then tap PLACE";
            CityInterfaceArt.Button("inventory_button", safe, new Vector2(0, 0), new Vector2(85, 220),
                new Vector2(112, 112), () => pages.Open("inventory"));
            inventory = Label("Inventory count", safe, new Vector2(0, 0), new Vector2(185, 220), new Vector2(90, 56), 30);
            inventory.alignment = TextAnchor.MiddleLeft;
            var detection = gameObject.AddComponent<CityDetectionLabel>(); detection.Bind(bridge, safe);

            tutorial = new GameObject("Mode tutorial", typeof(RectTransform)); tutorial.transform.SetParent(safe, false);
            var tutorialRect = (RectTransform)tutorial.transform; tutorialRect.anchorMin = Vector2.zero; tutorialRect.anchorMax = Vector2.one;
            tutorialRect.offsetMin = tutorialRect.offsetMax = Vector2.zero;
            var shade = tutorial.AddComponent<UnityEngine.UI.Image>(); shade.color = CityTheme.Overlay; shade.raycastTarget = true;
            card = Image("Tutorial card", tutorial.transform, "build_card", new Vector2(.5f, .55f), Vector2.zero, new Vector2(460, 580));
            counter = Label("Tutorial page", tutorial.transform, new Vector2(.5f, .55f), new Vector2(0, -330), new Vector2(180, 40), 26);
            var close = TextButton("Close tutorial", tutorial.transform, "X", new Vector2(.5f, .55f), new Vector2(250, 275), new Vector2(68, 68), Pink);
            close.onClick.AddListener(CloseTutorial);
            tutorial.SetActive(false);
            BuildModeSelection();
        }

        private static void MoveModeButtonToTop(Button button, float x)
        {
            if (!button) return;
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
            rect.pivot = new Vector2(.5f, 1f);
            rect.anchoredPosition = new Vector2(x, -170f);
        }

        private static void MoveModeTrackToTop(Image track)
        {
            if (!track) return;
            var rect = track.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
            rect.pivot = new Vector2(.5f, 1f);
            rect.anchoredPosition = new Vector2(0, -165f);
        }

        private IEnumerator ReturnHome()
        {
            bridge.Interaction?.CancelAll();
            bridge.Game.UIOverlayOpen = true;
            bridge.Game.SaveNow();
            yield return CityCloudSaveService.Instance.Suspend();
            yield return SceneManager.LoadSceneAsync("City_Onboarding");
        }

        private void BuildModeSelection()
        {
            var rect = Rect("Choose mode", safe, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            rect.offsetMin = rect.offsetMax = Vector2.zero; modeSelection = rect.gameObject;
            var background = modeSelection.AddComponent<Image>();
            background.sprite = Resources.Load<Sprite>(CityInterfaceArt.Root + "choose_background");
            background.color = Color.white; background.raycastTarget = true;
            CityInterfaceArt.Art("choose_title", rect, new Vector2(.5f, .75f), Vector2.zero, new Vector2(740, 335));
            CityInterfaceArt.Button("choose_build", rect, new Vector2(.5f, .47f), Vector2.zero,
                new Vector2(790, 325), () => ChooseMode(false));
            CityInterfaceArt.Button("choose_loot", rect, new Vector2(.5f, .24f), Vector2.zero,
                new Vector2(790, 325), () => ChooseMode(true));
            modeSelection.SetActive(false);
        }
        private void ShowModeSelection()
        {
            if (!modeSelection || (pages && pages.IsOpen)) return;
            tutorial.SetActive(false); modeSelection.SetActive(true); modeSelection.transform.SetAsLastSibling();
            bridge.Interaction?.CancelAll(); bridge.Game.CancelDrag(); bridge.Game.UIOverlayOpen = true;
        }
        private void ChooseMode(bool collection)
        {
            modeSelection.SetActive(false); bridge.Game.UIOverlayOpen = false;
            bridge.QuickCollection.SetActive(collection); RefreshMode(collection);
        }

        private void StylePlacementButton()
        {
            if (!bridge.Placement || !bridge.Placement.PlaceButton) return;
            var button = bridge.Placement.PlaceButton;
            var image = button.GetComponent<Image>();
            var texture = Resources.Load<Texture2D>("CityModes/build_place");
            if (image && texture)
            {
                originalPlaceSprite = image.sprite;
                placeSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f));
                image.sprite = placeSprite; image.type = UnityEngine.UI.Image.Type.Simple; image.preserveAspect = true; image.color = Color.white;
            }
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
            if (placementHint) placementHint.gameObject.SetActive(!collection && bridge.Placement && !bridge.Placement.IsPlaced);
            if (!initialized || collection != lastCollection) RefreshMode(collection);
            if (bridge.Placement && bridge.Placement.PlaceButton && bridge.Placement.ButtonLabel)
            {
                bool placed = bridge.Placement.IsPlaced;
                var image = bridge.Placement.PlaceButton.GetComponent<Image>();
                if (image) image.sprite = placed ? originalPlaceSprite : placeSprite;
                bridge.Placement.ButtonLabel.gameObject.SetActive(placed);
                if (placed) bridge.Placement.ButtonLabel.text = "REPOSITION";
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

        private void RefreshMode(bool collection)
        {
            initialized = true; lastCollection = collection;
            header.texture = Resources.Load<Texture2D>(CityInterfaceArt.Root + (collection ? "loot_title" : "build_title"));
            collectionButton.interactable = !collection; buildButton.interactable = collection;
            collectionTab.color = collection ? Color.white : new Color(1, 1, 1, .55f);
            buildTab.color = collection ? new Color(1, 1, 1, .55f) : Color.white;
            if (tutorial.activeSelf) tutorial.SetActive(false);
            bridge.Game.UIOverlayOpen = false;
            // Each mode shows its tutorial only on the first entry.
            if (!ModeTutorialWasSeen(collection)) ShowTutorial(collection);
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
}
