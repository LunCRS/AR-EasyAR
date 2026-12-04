using System;
using System.Collections;
using ARSession = easyar.ARSession;
using EasyARController = easyar.EasyARController;
using InputFrame = easyar.InputFrame;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace CityBuilder
{
    // The onboarding scene owns its UI; the existing AR scene stays independent.
    public sealed class CityOnboarding : MonoBehaviour
    {
        public const string PlayerNameKey = "CityBuilder.Onboarding.PlayerName";
        public const string WorldNameKey = "CityBuilder.Onboarding.WorldName";
        public static bool OpenCitiesOnNextLoad { get; set; }
        public static bool ShowProfileBackOnNextLoad { get; set; }
        private const string AssetRoot = "CityOnboarding/";
        private const string CoverImageResourcePath = "开始界面/iPhone 17 - 252";
        private static readonly Color Ink = new Color(.09f, .10f, .18f);
        private RectTransform canvasRoot;
        private RectTransform safeArea;
        private RawImage background;
        private GameObject page;
        private InputField email, password, player, world, slug;
        private bool busy;
        private int cityPage;
        private CityBackendClient Backend => CityBackendClient.Instance;
        private Text error;
        private Text loadingStatus;
        private RectTransform[] loadingCharacters;
        private VideoPlayer loadingVideo;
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
            CityCloudSaveService.Instance.Deactivate();
            CitySaveStorage.UseScope(null, null);
            bool openCities = OpenCitiesOnNextLoad;
            OpenCitiesOnNextLoad = false;
            if (openCities && Backend.HasSession) ShowCities();
            else if (openCities) StartCoroutine(OpenCitiesAfterSceneLoad());
            else ShowCover();
        }

        private IEnumerator OpenCitiesAfterSceneLoad()
        {
            yield return RestoreAccount();
            if (Backend.HasSession) ShowCities();
            else ShowCover();
        }

        private void Update()
        {
            if (Screen.safeArea != lastSafeArea || lastScreen.x != Screen.width || lastScreen.y != Screen.height) RefreshSafeArea();
            if (loading && loadingCharacters != null && loadingCharacters.Length == 3)
            {
                // The reference animation keeps the cyan and white characters
                // still in a vertical column while only the pink centre one
                // swings around its own centre.
                if (loadingCharacters[0]) loadingCharacters[0].localRotation = Quaternion.identity;
                if (loadingCharacters[2]) loadingCharacters[2].localRotation = Quaternion.identity;
                if (loadingCharacters[1])
                    loadingCharacters[1].localRotation = Quaternion.Euler(0, 0, Mathf.Sin(Time.unscaledTime * 2.4f) * 28f);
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
            if (page) { page.SetActive(false); BuildingFeedbackGeometry.Dispose(page); }
            page = NewRect(title, safeArea, Vector2.zero, Vector2.one).gameObject;
            background.texture = Resources.Load<Texture2D>("背景界面/iPhone 17 - 253");
            background.color = background.texture ? Color.white : new Color(.98f, .96f, .93f);
            error = null;
        }

        private void ShowCover()
        {
            var coverImage = Resources.Load<Texture2D>(CoverImageResourcePath);
            if (coverImage)
            {
                NewPage("Figma cover");
                background.texture = coverImage;
                background.color = Color.white;
                FigmaStartButton(page.transform);
                error = Label(page.transform, "", .08f, .015f, .92f, .075f, 26, Ink, TextAnchor.MiddleCenter);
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
            ImageButton(page.transform, "start", .23f, .16f, .77f, .255f, BeginAccount);
            error = Label(page.transform, "", .08f, .015f, .92f, .085f, 26, Color.white, TextAnchor.MiddleCenter);
        }

        private void BeginAccount() { Run(RestoreAccount(), RouteAccount); }

        private IEnumerator RestoreAccount()
        {
            yield return Backend.RestoreSession();
            if (Backend.Error == null && Backend.HasSession) yield return Backend.LoadAccount();
        }

        private void RouteAccount()
        {
            if (!Backend.HasSession) ShowRegister();
            else if (string.IsNullOrWhiteSpace(Backend.Profile?.display_name)) ShowPlayerName();
            else if (Backend.Cities.Length == 0) ShowWorldName();
            else ShowCities();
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
            button.onClick.AddListener(BeginAccount);
        }

        private void ShowRegister()
        {
            NewPage("Email account");
            Back(ShowCover);
            // Use the exported Figma components while retaining live inputs and
            // the existing sign-in/sign-up backend flow.
            // Use the supplied Figma title at its intended prominent scale.
            // Its transparent artwork includes the underline and needs a taller
            // placement box than a one-line heading.
            var title = ResourceImage(page.transform, "注册界面/Group 571", .12f, .69f, 1.06f, .92f);
            title.preserveAspect = true;
            if (!title.sprite) Label(page.transform, "READY FOR CREATING?", .10f, .68f, .90f, .84f, 45, Ink, TextAnchor.MiddleCenter);
            email = Field(page.transform, "Enter Email", "", .12f, .61f, .88f, .68f, false);
            email.characterLimit = 254; email.keyboardType = TouchScreenKeyboardType.EmailAddress;
            password = Field(page.transform, "Enter Password", "", .12f, .50f, .88f, .57f, false);
            password.characterLimit = 128; password.contentType = InputField.ContentType.Password;
            error = Label(page.transform, "", .08f, .41f, .92f, .45f, 26, Ink, TextAnchor.MiddleCenter);
            TextButton(page.transform, "SIGN IN", .15f, .37f, .47f, .44f, () => Authenticate(false), 32);
            TextButton(page.transform, "REGISTER", .53f, .37f, .85f, .44f, () => Authenticate(true), 32);
            var characters = ResourceImage(page.transform, "注册界面/Group 572", 0f, .04f, 1f, .34f);
            characters.raycastTarget = false;
        }

        private void Authenticate(bool register)
        {
            string address = email.text.Trim(); string secret = password.text;
            if (!address.Contains("@") || address.Length > 254 || secret.Length < (register ? 6 : 1))
            { error.text = register ? "Enter a valid email and a password of at least 6 characters." : "Enter your email and password."; return; }
            Run(AuthenticateRequest(address, secret, register), () => {
                password.text = "";
                if (register) error.text = "Registration submitted. Check your email (including spam), confirm it, then sign in. Test email delivery depends on the backend SMTP setup.";
                else RouteAccount();
            });
        }

        private IEnumerator AuthenticateRequest(string address, string secret, bool register)
        {
            if (register) yield return Backend.SignUp(address, secret);
            else
            {
                yield return Backend.SignIn(address, secret);
                if (Backend.Error == null) yield return Backend.LoadAccount();
            }
        }

        private void ShowPlayerName()
        {
            NewPage("Player name");
            Back(ShowAccountMenu);
            background.texture = Resources.Load<Texture2D>("命名界面/iPhone 17 - 250");
            if (!background.texture) Picture(page.transform, "player_title", .10f, .72f, .90f, .86f);
            player = Field(page.transform, "Enter your name", Backend.Profile?.display_name ?? "", .15f, .53f, .85f, .605f, false);
            player.characterLimit = 32;
            error = Label(page.transform, "", .12f, .46f, .88f, .51f, 26, new Color(.8f, .12f, .26f), TextAnchor.MiddleCenter);
            ImageButton(page.transform, "confirm", .33f, .36f, .67f, .445f,
                () => Run(Backend.SavePlayerName(player.text), () => { if (Backend.Cities.Length == 0) ShowWorldName(); else ShowCities(); }));

        }

        private void ShowWorldName()
        {
            NewPage("World name");
            Back(ShowAccountMenu);
            background.texture = Resources.Load<Texture2D>("命名世界界面/iPhone 17 - 250");
            if (!background.texture) Picture(page.transform, "world_title", .10f, .72f, .90f, .86f);
            world = Field(page.transform, "Enter your world name", "", .15f, .63f, .85f, .705f, false);
            // The server still requires a stable URL slug, but it is generated
            // automatically so players only need to name their world.
            string generatedSlug = "city-" + Guid.NewGuid().ToString("N").Substring(0, 12);
            error = Label(page.transform, "", .08f, .56f, .92f, .61f, 26, new Color(.8f, .12f, .26f), TextAnchor.MiddleCenter);
            ImageButton(page.transform, "confirm", .33f, .50f, .67f, .61f,
                () => Run(Backend.CreateCity(world.text, generatedSlug), () => { cityPage = 0; ShowCities(); }));

        }

        private void ShowAccountMenu()
        {
            NewPage("Account");
            Label(page.transform, Backend.Session?.user?.email ?? "Account", .10f, .72f, .90f, .82f, 38, Ink, TextAnchor.MiddleCenter);
            error = Label(page.transform, "", .10f, .25f, .90f, .38f, 28, Ink, TextAnchor.MiddleCenter);
            TextButton(page.transform, "CONTINUE", .15f, .53f, .85f, .62f, () => Run(Backend.LoadAccount(), RouteAccount), 36);
            TextButton(page.transform, "SIGN OUT", .15f, .40f, .85f, .49f, () => Run(Backend.SignOut(), ShowRegister), 32);
        }

        private void ShowCities()
        {
            NewPage("My cities");
            bool showProfileBack = ShowProfileBackOnNextLoad;
            ShowProfileBackOnNextLoad = false;
            if (showProfileBack) Back(ReturnToProfile);
            var title = ResourceImage(page.transform, "新建世界/My Cities", .15f, .84f, .85f, .88f);
            // The exported title has generous transparent padding. Stretching it
            // across the Figma heading width prevents the lettering looking narrow.
            if (title.sprite) title.color = Ink;
            else Label(page.transform, "MY CITIES", .10f, .84f, .90f, .91f, 48, Ink, TextAnchor.MiddleCenter);

            // The Figma design uses visual city slots rather than exposing account
            // identifiers or URLs. It scrolls vertically instead of paging.
            var viewport = NewRect("City slots viewport", page.transform, new Vector2(.08f, .20f), new Vector2(.92f, .80f));
            var viewportImage = viewport.gameObject.AddComponent<Image>();
            viewportImage.color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = NewRect("City slots content", viewport, new Vector2(0, 1), new Vector2(1, 1));
            content.pivot = new Vector2(.5f, 1f);
            int cityCount = Backend.Cities.Length;
            content.sizeDelta = new Vector2(0, Mathf.Max(1, cityCount) * 350 + 24);
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            for (int i = 0; i < cityCount; i++)
            {
                BackendCity city = Backend.Cities[i];
                CitySlot(content, city, i + 1, i);
            }
            error = Label(page.transform, "", .10f, .185f, .90f, .205f, 22, Ink, TextAnchor.MiddleCenter);

            // Keep the Figma red add affordance without restoring the removed
            // New Slot panel. It opens the existing new-world flow directly.
            var addCity = ResourceImage(page.transform, "新建世界/Group 568", .41f, .055f, .59f, .145f);
            addCity.preserveAspect = true;
            addCity.raycastTarget = true;
            var addCityButton = addCity.gameObject.AddComponent<Button>();
            addCityButton.targetGraphic = addCity;
            addCityButton.onClick.AddListener(ShowWorldName);

        }

        private void ReturnToProfile()
        {
            CityModeUI.OpenProfileOnNextLoad = true;
            SceneManager.LoadSceneAsync("EasyAR_CityBuilder");
        }

        private void CitySlot(RectTransform parent, BackendCity city, int slot, int index)
        {
            var card = ResourceImage(parent, "新建世界/Group 596", 0, 0, 1, 1);
            var cardRect = card.rectTransform;
            cardRect.anchorMin = new Vector2(.05f, 1f);
            cardRect.anchorMax = new Vector2(.95f, 1f);
            cardRect.pivot = new Vector2(.5f, 1f);
            cardRect.anchoredPosition = new Vector2(0, -24 - index * 350);
            cardRect.sizeDelta = new Vector2(0, 310);
            if (!card.sprite) card.color = new Color(.58f, .58f, .60f);
            card.raycastTarget = true;
            var button = card.gameObject.AddComponent<Button>();
            button.targetGraphic = card;
            button.onClick.AddListener(() => { if (!busy) StartCoroutine(OpenCity(city)); });

            // Group 596 is the supplied city preview. Cover its baked sample
            // caption so every real city is presented as a numbered Figma slot.
            var caption = NewRect("Slot caption", card.transform, new Vector2(.04f, .08f), new Vector2(.80f, .31f));
            var captionBackground = caption.gameObject.AddComponent<Image>();
            captionBackground.color = new Color(.38f, .24f, .45f, 1f);
            captionBackground.raycastTarget = false;
            string worldName = string.IsNullOrWhiteSpace(city.name) ? "WORLD " + slot : city.name;
            Label(caption, worldName, .06f, .05f, .94f, .95f, 34, Color.white, TextAnchor.MiddleLeft);

            // Keep delete above every other card child.  This is deliberately a
            // solid, separate target rather than part of the preview artwork.
            var delete = NewRect("Delete city", card.transform, new Vector2(.74f, .70f), new Vector2(.96f, .93f));
            var deleteImage = delete.gameObject.AddComponent<Image>();
            deleteImage.color = new Color(.99f, .22f, .37f, 1f);
            var deleteButton = delete.gameObject.AddComponent<Button>();
            deleteButton.targetGraphic = deleteImage;
            deleteButton.onClick.AddListener(() =>
            {
                if (busy) return;
                if (error) error.text = "Deleting...";
                Run(Backend.DeleteCity(city), ShowCities);
            });
            Label(delete, "DELETE", .04f, .08f, .96f, .92f, 22, Color.white, TextAnchor.MiddleCenter);
        }

        private void Run(IEnumerator operation, Action success)
        {
            if (!busy) StartCoroutine(RunRequest(operation, success));
        }

        private IEnumerator RunRequest(IEnumerator operation, Action success)
        {
            SetBusy(true);
            while (CityCloudSaveService.Instance.IsSyncing) yield return null;
            Backend.UserOperationActive = true;
            if (error) error.text = "Connecting...";
            yield return operation;
            Backend.UserOperationActive = false;
            SetBusy(false);
            if (Backend.Error != null) { if (error) error.text = Backend.Error; }
            else success?.Invoke();
        }

        private IEnumerator OpenCity(BackendCity city)
        {
            SetBusy(true);
            if (error) error.text = "Loading city save...";
            var cloud = CityCloudSaveService.Instance;
            yield return cloud.PrepareCity(city);
            SetBusy(false);
            if (cloud.Conflict) ShowSaveConflict();
            else if (cloud.Error != null)
            {
                if (error) error.text = cloud.Status;
                if (cloud.CanEnter)
                    TextButton(page.transform, "CONTINUE WITH LOCAL SAVE", .12f, .265f, .88f, .32f, EnterGame, 28);
            }
            else if (cloud.CanEnter) EnterGame();
        }

        private void ShowSaveConflict()
        {
            NewPage("Save conflict");
            Back(ShowCities);
            Label(page.transform, "CHOOSE CITY PROGRESS", .08f, .73f, .92f, .83f, 42, Ink, TextAnchor.MiddleCenter);
            error = Label(page.transform, "This device and the cloud have different progress. Keep the version you want to continue. A recovery copy will be retained.", .09f, .48f, .91f, .69f, 30, Ink, TextAnchor.MiddleCenter);
            TextButton(page.transform, "USE CLOUD PROGRESS", .12f, .34f, .88f, .43f,
                () => { if (!busy) StartCoroutine(ResolveSave(true)); }, 34);
            TextButton(page.transform, "KEEP THIS DEVICE'S PROGRESS", .08f, .20f, .92f, .29f,
                () => { if (!busy) StartCoroutine(ResolveSave(false)); }, 30);
        }

        private IEnumerator ResolveSave(bool useCloud)
        {
            SetBusy(true);
            yield return CityCloudSaveService.Instance.ResolveConflict(useCloud);
            SetBusy(false);
            if (CityCloudSaveService.Instance.Error != null) error.text = CityCloudSaveService.Instance.Error;
            else EnterGame();
        }

        private void SetBusy(bool value)
        {
            busy = value;
            if (page) foreach (var selectable in page.GetComponentsInChildren<Selectable>()) selectable.interactable = !value;
        }

        private void EnterGame()
        {
            if (Backend.HasSession && Backend.SelectedCity != null) ShowTransition();
            else ShowRegister();
        }

        private void ShowTransition()
        {
            loading = false;

            NewPage("Journey to the real world");
            var transition = Resources.Load<Texture2D>("到真实世界的界面/iPhone 17 - 250");
            background.texture = transition ? transition : Resources.Load<Texture2D>(AssetRoot + "transition_background");
            // Keep the gesture target below the navigation bar so it cannot
            // intercept taps intended for the back button.
            var swipeArea = NewRect("Swipe up", page.transform, Vector2.zero, new Vector2(1f, .88f));
            var hitArea = swipeArea.gameObject.AddComponent<Image>();
            hitArea.color = new Color(0, 0, 0, 0); hitArea.raycastTarget = true;
            swipeArea.gameObject.AddComponent<CityTransitionSwipe>().OnSwipeUp = BeginLoading;

            ImageButton(page.transform, "up_arrow", .35f, .26f, .65f, .43f, BeginLoading);
            Back(ShowCities);
        }

        private void BeginLoading()
        {
            if (loading) return;
            loading = true;
            // Use the imported Figma loading background; the animated characters
            // remain live Unity elements above it rather than a prerecorded video.
            var loadingBackground = Resources.Load<Texture2D>("背景界面/iPhone 17 - 253");
            NewPage("Preparing your world");
            background.texture = loadingBackground ? loadingBackground : Resources.Load<Texture2D>(AssetRoot + "loading_background");
            background.color = background.texture ? Color.white : Ink;
            var loadingClip = Resources.Load<VideoClip>(AssetRoot + "loading_animation");
            if (loadingClip)
            {
                // Phone recordings are stored as landscape frames plus a
                // rotation tag, which Unity's VideoPlayer does not apply.
                // Render that native landscape frame, then rotate its UI layer
                // to cover the portrait 1080 x 2340 reference canvas.
                var videoRect = NewRect("Loading animation", page.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f));
                videoRect.sizeDelta = new Vector2(2340, 1080);
                videoRect.localRotation = Quaternion.Euler(0, 0, 90);
                var videoImage = videoRect.gameObject.AddComponent<RawImage>();
                var videoTexture = new RenderTexture(2340, 1080, 0);
                videoTexture.Create();
                videoImage.texture = videoTexture;
                videoImage.raycastTarget = false;
                loadingVideo = videoRect.gameObject.AddComponent<VideoPlayer>();
                loadingVideo.playOnAwake = false;
                loadingVideo.source = VideoSource.VideoClip;
                loadingVideo.clip = loadingClip;
                loadingVideo.renderMode = VideoRenderMode.RenderTexture;
                loadingVideo.targetTexture = videoTexture;
                loadingVideo.isLooping = true;
                loadingVideo.audioOutputMode = VideoAudioOutputMode.None;
                loadingVideo.Play();
                loadingCharacters = null;
            }
            else
            {
                // Fallback for builds where the optional video asset is absent.
                loadingCharacters = new[] {
                    Picture(page.transform, "loading_teal", .43f, .60f, .57f, .69f).rectTransform,
                    Picture(page.transform, "loading_pink", .39f, .43f, .61f, .57f).rectTransform,
                    Picture(page.transform, "loading_white", .43f, .27f, .57f, .36f).rectTransform
                };
            }
            loadingStatus = Label(page.transform, "", .10f, .10f, .90f, .16f, 27, Ink, TextAnchor.MiddleCenter);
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

        private static Image ResourceImage(Transform parent, string resourcePath, float x1, float y1, float x2, float y2)
        {
            var rect = NewRect(resourcePath, parent, new Vector2(x1, y1), new Vector2(x2, y2));
            var image = rect.gameObject.AddComponent<Image>();
            var texture = Resources.Load<Texture2D>(resourcePath);
            if (texture) image.sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f));
            image.preserveAspect = false;
            image.raycastTarget = false;
            return image;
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
            text.supportRichText = false;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 16; text.resizeTextMaxSize = size;
            return text;
        }

        private void TextButton(Transform parent, string value, float x1, float y1, float x2, float y2, UnityEngine.Events.UnityAction action, int size = 28)
        {
            var face = Picture(parent, "field", x1, y1, x2, y2);
            face.name = value; face.preserveAspect = false; face.raycastTarget = true;
            Label(face.transform, value, .025f, .05f, .975f, .95f, size, Ink, TextAnchor.MiddleCenter);
            var button = face.gameObject.AddComponent<Button>(); button.targetGraphic = face; button.onClick.AddListener(action);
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
