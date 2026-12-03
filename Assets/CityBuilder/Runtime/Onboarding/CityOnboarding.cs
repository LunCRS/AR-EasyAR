using System;
using System.Collections;
using ARSession = easyar.ARSession;
using EasyARController = easyar.EasyARController;
using InputFrame = easyar.InputFrame;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CityBuilder
{
    // The onboarding scene owns its UI; the existing AR scene stays independent.
    public sealed class CityOnboarding : MonoBehaviour
    {
        public const string PlayerNameKey = "CityBuilder.Onboarding.PlayerName";
        public const string WorldNameKey = "CityBuilder.Onboarding.WorldName";
        private const string PhoneKey = "CityBuilder.Onboarding.Phone";
        private const string CompletedKey = "CityBuilder.Onboarding.Completed";
        private const string AssetRoot = "CityOnboarding/";
        private const string CoverImageResourcePath = "开始界面/iPhone 17 - 252";
        private static readonly Color Ink = new Color(.09f, .10f, .18f);
        private RectTransform canvasRoot;
        private RectTransform safeArea;
        private RawImage background;
        private GameObject page;
        private InputField phone, player, world;
        private Text error;
        private Text loadingStatus;
        private RectTransform[] loadingCharacters;
        private bool loading;
        private ARSession loadingSession;
        private float lastCameraFrame = -100f;
        private Rect lastSafeArea;
        private Vector2Int lastScreen;
        private Font font;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterScene() { SceneManager.sceneLoaded -= SceneLoaded; SceneManager.sceneLoaded += SceneLoaded; }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "City_Onboarding" && !FindObjectOfType<CityOnboarding>())
                new GameObject("City onboarding").AddComponent<CityOnboarding>();
        }

        private void Awake()
        {
            StartCoroutine(ARWeatherHUD.TryGetDeviceLocation());
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!FindObjectOfType<EventSystem>())
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            var canvasObject = new GameObject("Onboarding canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            canvasRoot = canvasObject.GetComponent<RectTransform>();
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 2340);
            scaler.matchWidthOrHeight = .5f;
            var bg = NewRect("Background", canvasObject.transform, Vector2.zero, Vector2.one);
            background = bg.gameObject.AddComponent<RawImage>();
            SetBackground("background");
            background.raycastTarget = false;
            safeArea = NewRect("Safe area", canvasObject.transform, Vector2.zero, Vector2.one);
            RefreshSafeArea();
            ShowCover();
        }

        private void Update()
        {
            if (Screen.safeArea != lastSafeArea || lastScreen.x != Screen.width || lastScreen.y != Screen.height) RefreshSafeArea();
            if (loading && loadingCharacters != null)
                for (int i = 0; i < loadingCharacters.Length; i++)
                    if (loadingCharacters[i])
                    {
                        // One capsule steps at a time.  The staggered positive
                        // hop keeps their baseline fixed, instead of sending the
                        // three characters up and down through one another.
                        float phase = Mathf.Repeat(Time.unscaledTime * 1.45f - i * .33f, 1f);
                        float hop = Mathf.Sin(phase * Mathf.PI) * 32f;
                        loadingCharacters[i].anchoredPosition = new Vector2(0, hop);
                    }
        }

        private void SetBackground(string asset)
        {
            background.texture = Resources.Load<Texture2D>(AssetRoot + asset);
            background.color = background.texture ? Color.white : Ink;
        }

        private void RefreshSafeArea()
        {
            lastSafeArea = Screen.safeArea;
            lastScreen = new Vector2Int(Screen.width, Screen.height);
            if (!safeArea || Screen.width <= 0 || Screen.height <= 0) return;
            safeArea.anchorMin = new Vector2(lastSafeArea.xMin / Screen.width, lastSafeArea.yMin / Screen.height);
            safeArea.anchorMax = new Vector2(lastSafeArea.xMax / Screen.width, lastSafeArea.yMax / Screen.height);
            safeArea.offsetMin = safeArea.offsetMax = Vector2.zero;
        }

        private void NewPage(string title)
        {
            if (page) { page.SetActive(false); Destroy(page); }
            page = NewRect(title, canvasRoot, Vector2.zero, Vector2.one).gameObject;
        }

        private void ShowCover()
        {
            var coverImage = Resources.Load<Texture2D>(CoverImageResourcePath);
            if (coverImage)
            {
                NewPage("Figma cover");
                var image = NewRect("Figma cover image", page.transform, Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
                image.texture = coverImage;
                image.color = Color.white;
                image.raycastTarget = false;
                FigmaStartButton(page.transform);
                return;
            }

            SetBackground("background");
            NewPage("Cover");
            Picture(page.transform, "logo", .14f, .72f, .86f, .82f);
            Picture(page.transform, "tagline", .12f, .675f, .88f, .705f);
            Picture(page.transform, "character_white", .06f, .32f, .32f, .59f);
            Picture(page.transform, "character_teal", .27f, .32f, .50f, .51f);
            Picture(page.transform, "character_pink", .47f, .32f, .73f, .59f);
            Picture(page.transform, "character_smile", .70f, .32f, .94f, .51f);
            ImageButton(page.transform, "start", .23f, .16f, .77f, .255f, ShowRegister);
            if (PlayerPrefs.GetInt(CompletedKey, 0) == 1)
                TextButton(page.transform, "Continue to your world", .22f, .09f, .78f, .14f, EnterGame);
        }

        // The exported PNG is deliberately used as one visual layer. This preserves
        // Figma's exact composition while the existing C# flow owns the interaction.
        private void FigmaStartButton(Transform parent)
        {
            var rect = NewRect("Start", parent, new Vector2(.22f, .13f), new Vector2(.78f, .25f));
            var hitArea = rect.gameObject.AddComponent<Image>();
            hitArea.color = Color.clear;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = hitArea;
            button.onClick.AddListener(ShowRegister);
        }

        private void ShowRegister()
        {
            NewPage("Local registration");
            Back(ShowCover);
            Picture(page.transform, "register_title", .10f, .72f, .90f, .86f);
            phone = Field(page.transform, "Phone number (optional)", PlayerPrefs.GetString(PhoneKey, ""), .15f, .55f, .85f, .625f, true);
            Label(page.transform, "Local setup only — no SMS verification is required.", .12f, .46f, .88f, .53f, 27, Color.white, TextAnchor.MiddleCenter);
            Label(page.transform, "Continue locally", .25f, .36f, .75f, .405f, 28, Color.white, TextAnchor.MiddleCenter);
            ImageButton(page.transform, "confirm", .36f, .245f, .64f, .34f, () => {
                PlayerPrefs.SetString(PhoneKey, phone.text.Trim());
                PlayerPrefs.Save();
                ShowPlayerName();
            });
            Picture(page.transform, "step1", .42f, .10f, .58f, .13f);
        }

        private void ShowPlayerName()
        {
            NewPage("Player name");
            var backgroundTexture = Resources.Load<Texture2D>(
    "命名界面/iPhone 17 - 250"
);

if (backgroundTexture)
{
    var backgroundImage = NewRect(
        "Figma player-name background",
        page.transform,
        Vector2.zero,
        Vector2.one
    ).gameObject.AddComponent<RawImage>();

    backgroundImage.texture = backgroundTexture;
    backgroundImage.color = Color.white;
    backgroundImage.raycastTarget = false;
}
            Back(ShowRegister);
            // Align the live field and confirm control with the exported naming page.
            player = Field(page.transform, "Enter your name", PlayerPrefs.GetString(PlayerNameKey, ""), .15f, .63f, .85f, .705f, false);
            error = Label(page.transform, "", .12f, .56f, .88f, .61f, 26, new Color(1f, .55f, .65f), TextAnchor.MiddleCenter);
            ImageButton(page.transform, "confirm", .33f, .50f, .67f, .61f, () => {
                string value = player.text.Trim();
                if (string.IsNullOrEmpty(value)) { error.text = "Please enter your name."; return; }
                PlayerPrefs.SetString(PlayerNameKey, value); PlayerPrefs.Save(); ShowWorldName();
            });
        }

        private void ShowWorldName()
        {
            NewPage("World name");
            var backgroundTexture = Resources.Load<Texture2D>(
    "命名世界界面/iPhone 17 - 250"
);

if (backgroundTexture)
{
    var backgroundImage = NewRect(
        "Figma world-name background",
        page.transform,
        Vector2.zero,
        Vector2.one
    ).gameObject.AddComponent<RawImage>();

    backgroundImage.texture = backgroundTexture;
    backgroundImage.color = Color.white;
    backgroundImage.raycastTarget = false;
}
            Back(ShowPlayerName);
    
            world = Field(page.transform, "Enter your world name", PlayerPrefs.GetString(WorldNameKey, ""), .15f, .63f, .85f, .705f, false);
            error = Label(page.transform, "", .12f, .56f, .88f, .61f, 26, new Color(1f, .55f, .65f), TextAnchor.MiddleCenter);
            ImageButton(page.transform, "confirm", .33f, .50f, .67f, .61f, () => {
                string value = world.text.Trim();
                if (string.IsNullOrEmpty(value)) { error.text = "Please enter a world name."; return; }
                PlayerPrefs.SetString(WorldNameKey, value); PlayerPrefs.SetInt(CompletedKey, 1); PlayerPrefs.Save(); EnterGame();
            });
         
        }

        private void EnterGame() { ShowTransition(); }

        private void ShowTransition()
        {
            loading = false;
            
            NewPage("Journey to the real world");
            var backgroundTexture = Resources.Load<Texture2D>(
    "到真实世界的界面/iPhone 17 - 250"
);

if (backgroundTexture)
{
    var backgroundImage = NewRect(
        "Figma transition background",
        page.transform,
        Vector2.zero,
        Vector2.one
    ).gameObject.AddComponent<RawImage>();

    backgroundImage.texture = backgroundTexture;
    backgroundImage.color = Color.white;
    backgroundImage.raycastTarget = false;
}
            var swipeArea = NewRect("Swipe up", page.transform, Vector2.zero, Vector2.one);
            var hitArea = swipeArea.gameObject.AddComponent<Image>();
            hitArea.color = new Color(0, 0, 0, 0); hitArea.raycastTarget = true;
            swipeArea.gameObject.AddComponent<CityTransitionSwipe>().OnSwipeUp = BeginLoading;
            
            Label(page.transform, "YOUR WORLD AWAITS", .17f, .71f, .83f, .78f, 44, Color.white, TextAnchor.MiddleCenter);
            Label(page.transform, "Swipe up or tap to enter", .17f, .18f, .83f, .23f, 28, Color.white, TextAnchor.MiddleCenter);
            ImageButton(page.transform, "up_arrow", .35f, .26f, .65f, .43f, BeginLoading);
            Back(ShowWorldName);
        }

        private void BeginLoading()
        {
            if (loading) return;
            loading = true;
            // Use the imported Figma loading background; the animated characters
            // remain live Unity elements above it rather than a prerecorded video.
            var loadingBackground = Resources.Load<Texture2D>("背景界面/iPhone 17 - 253");
            background.texture = loadingBackground ? loadingBackground : Resources.Load<Texture2D>(AssetRoot + "loading_background");
            background.color = background.texture ? Color.white : Ink;
            NewPage("Preparing your world");
            // Keep the original capsule proportions, with a narrow overlap and
            // a shared baseline like the supplied loading animation.
            loadingCharacters = new[] {
                Picture(page.transform, "loading_white", .23f, .39f, .43f, .62f).rectTransform,
                Picture(page.transform, "loading_teal", .40f, .39f, .60f, .60f).rectTransform,
                Picture(page.transform, "loading_pink", .57f, .39f, .77f, .68f).rectTransform
            };
            Label(page.transform, "PREPARING YOUR WORLD", .13f, .27f, .87f, .34f, 35, Ink, TextAnchor.MiddleCenter);
            loadingStatus = Label(page.transform, "Starting...", .10f, .19f, .90f, .25f, 27, Ink, TextAnchor.MiddleCenter);
            StartCoroutine(RequestCameraAndLoad());
        }

        private IEnumerator RequestCameraAndLoad()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
            {
                loadingStatus.text = "Camera access is needed to enter the real world.";
                bool answered = false;
                var callbacks = new UnityEngine.Android.PermissionCallbacks();
                callbacks.PermissionGranted += _ => answered = true;
                callbacks.PermissionDenied += _ => answered = true;
                callbacks.PermissionDeniedAndDontAskAgain += _ => answered = true;
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Camera, callbacks);
                while (!answered && !UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
                    yield return null;
                if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
                {
                    ShowPermissionDenied();
                    yield break;
                }
            }
#elif UNITY_IOS && !UNITY_EDITOR
            if (!Application.HasUserAuthorization(UserAuthorization.WebCam))
            {
                loadingStatus.text = "Camera access is needed to enter the real world.";
                yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);
                if (!Application.HasUserAuthorization(UserAuthorization.WebCam))
                {
                    ShowPermissionDenied();
                    yield break;
                }
            }
#endif
            yield return LoadGame();
        }

        private void ShowPermissionDenied()
        {
            loading = false;
            loadingStatus.text = "Camera access is off. Enable it in your device settings, then try again.";
            TextButton(page.transform, "Try again", .16f, .12f, .49f, .19f, BeginLoading, 31);
            TextButton(page.transform, "Back", .54f, .12f, .84f, .19f, ShowTransition, 31);
        }

        private IEnumerator LoadGame()
        {
            loadingStatus.text = "Loading your world...";
            float startedAt = Time.unscaledTime;
            DontDestroyOnLoad(gameObject);
            AsyncOperation operation = SceneManager.LoadSceneAsync("EasyAR_CityBuilder");
            while (!operation.isDone) yield return null;

            if (Application.isEditor)
            {
                loadingStatus.text = "Editor preview: opening the AR scene...";
                while (Time.unscaledTime - startedAt < 2.5f) yield return null;
                Destroy(gameObject);
                yield break;
            }

            loadingStatus.text = "Starting the camera...";
            loadingSession = FindObjectOfType<ARSession>();
            lastCameraFrame = -100f;
            if (loadingSession) loadingSession.InputFrameUpdate += CameraFrameReceived;
            float waitStarted = Time.unscaledTime;
            while (true)
            {
                bool cameraReady = EasyARController.IsReady && loadingSession && loadingSession.Assembly != null &&
                    loadingSession.Assembly.Camera && loadingSession.State == ARSession.SessionState.Running &&
                    Time.unscaledTime - lastCameraFrame < 1f;
                if (cameraReady && Time.unscaledTime - startedAt >= 2.5f)
                {
                    DetachSession();
                    Destroy(gameObject);
                    yield break;
                }
                if ((loadingSession && loadingSession.State == ARSession.SessionState.Broken) || Time.unscaledTime - waitStarted >= 15f)
                {
                    DetachSession();
                    loading = false;
                    loadingStatus.text = "The camera is still starting. Check permissions and device support in the next screen.";
                    TextButton(page.transform, "Continue", .25f, .12f, .75f, .19f, FinishLoading, 32);
                    yield break;
                }
                yield return null;
            }
        }

        private void CameraFrameReceived(InputFrame frame) { lastCameraFrame = Time.unscaledTime; }
        private void DetachSession() { if (loadingSession) loadingSession.InputFrameUpdate -= CameraFrameReceived; loadingSession = null; }
        private void FinishLoading() { DetachSession(); Destroy(gameObject); }
        private void OnDestroy() { DetachSession(); }
        private void Back(UnityEngine.Events.UnityAction action) { TextButton(page.transform, "‹", .035f, .91f, .15f, .98f, action, 65); }

        private static RectTransform NewRect(string name, Transform parent, Vector2 min, Vector2 max)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false); rect.anchorMin = min; rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero; return rect;
        }

        private static Image Picture(Transform parent, string name, float x1, float y1, float x2, float y2)
        {
            var rect = NewRect(name, parent, new Vector2(x1, y1), new Vector2(x2, y2));
            var image = rect.gameObject.AddComponent<Image>();
            var texture = Resources.Load<Texture2D>(AssetRoot + name);
            if (texture) image.sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f));
            image.preserveAspect = true; image.raycastTarget = false; return image;
        }

        private static void ImageButton(Transform parent, string asset, float x1, float y1, float x2, float y2, UnityEngine.Events.UnityAction action)
        {
            var image = Picture(parent, asset, x1, y1, x2, y2); image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>(); button.targetGraphic = image; button.onClick.AddListener(action);
        }

        private Text Label(Transform parent, string value, float x1, float y1, float x2, float y2, int size, Color color, TextAnchor align)
        {
            var rect = NewRect("Text", parent, new Vector2(x1, y1), new Vector2(x2, y2));
            var text = rect.gameObject.AddComponent<Text>(); text.font = font; text.text = value; text.fontSize = size;
            text.color = color; text.alignment = align; text.raycastTarget = false;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 16; text.resizeTextMaxSize = size;
            return text;
        }

        private void TextButton(Transform parent, string value, float x1, float y1, float x2, float y2, UnityEngine.Events.UnityAction action, int size = 28)
        {
            var text = Label(parent, value, x1, y1, x2, y2, size, Color.white, TextAnchor.MiddleCenter);
            text.raycastTarget = true; var button = text.gameObject.AddComponent<Button>(); button.targetGraphic = text; button.onClick.AddListener(action);
        }

        private InputField Field(Transform parent, string placeholder, string value, float x1, float y1, float x2, float y2, bool numeric)
        {
            var image = Picture(parent, "field", x1, y1, x2, y2); image.preserveAspect = false; image.raycastTarget = true;
            var input = image.gameObject.AddComponent<InputField>(); input.targetGraphic = image;
            var text = Label(image.transform, value, .09f, .15f, .91f, .85f, 36, Ink, TextAnchor.MiddleLeft);
            var hint = Label(image.transform, placeholder, .09f, .15f, .91f, .85f, 34, new Color(.55f, .55f, .58f), TextAnchor.MiddleLeft);
            input.textComponent = text; input.placeholder = hint; input.characterLimit = numeric ? 24 : 40;
            if (numeric) input.keyboardType = TouchScreenKeyboardType.PhonePad;
            input.text = value; return input;
        }
    }

    public sealed class CityTransitionSwipe : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public Action OnSwipeUp;
        private Vector2 start;
        public void OnPointerDown(PointerEventData eventData) { start = eventData.position; }
        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.position.y - start.y > Screen.height * .07f) OnSwipeUp?.Invoke();
        }
    }
}
