using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CityBuilder
{
    /// <summary>Stable entry points, independent of Figma art and the private mode/tutorial canvas.</summary>
    public sealed class CityOnlineMenu : MonoBehaviour
    {
        private EasyARCityBridge bridge;
        private Canvas canvas;
        private RectTransform safe;
        private GameObject modal, dock;
        private Text identity, status;
        private Button sync, community, profile;
        private bool previousOverlay, busy;
        public bool IsOpen => modal && modal.activeSelf;

        public void Bind(EasyARCityBridge owner) { bridge = owner; }

        private void Start() { EnsureCreated(); }

        private void EnsureCreated()
        {
            if (canvas || !bridge || !bridge.Game) return;
            var root = new GameObject("Online services interface", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Above mode/tutorial pages, below onboarding/loading and community alignment.
            canvas.sortingOrder = 29000;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080,2340); scaler.matchWidthOrHeight = .5f;
            safe = Rect("Safe area", root.transform, Vector2.zero, Vector2.one);
            var dockRect = Rect("Online entry", safe, new Vector2(.55f,.80f), new Vector2(.97f,.835f));
            dock = dockRect.gameObject;
            MakeButton(dockRect,"ONLINE  ·  ACCOUNT / CLOUD", Open);
            // Account functions remain available through the profile and settings
            // flows, but this legacy green floating entry is no longer shown.
            dock.SetActive(false);
            var modalRect = Rect("Online services panel", safe, Vector2.zero, Vector2.one);
            modal = modalRect.gameObject;
            var background = modal.AddComponent<RawImage>();
            background.texture = Resources.Load<Texture2D>("背景界面/iPhone 17 - 253");
            background.color = background.texture ? Color.white : new Color(.98f,.96f,.93f);
            Label(modalRect,"ONLINE SERVICES",new Vector2(.07f,.85f),new Vector2(.93f,.92f),46);
            identity = Label(modalRect,"",new Vector2(.06f,.72f),new Vector2(.94f,.84f),28);
            profile = Action("PROFILE / EDIT NAMES", .60f, OpenProfile);
            Action("SIGN IN / MY CITIES / SWITCH ACCOUNT", .50f, () => BeginReturn(false));
            sync = Action("SYNC CURRENT CITY NOW", .40f, () => { if (!busy) StartCoroutine(Sync()); });
            community = Action("COMMUNITY PLACES / CO-BUILD", .30f, OpenCommunity);
            Action("SIGN OUT", .20f, () => BeginReturn(true));
            status = Label(modalRect,"",new Vector2(.06f,.075f),new Vector2(.94f,.185f),27);
            Action("BACK TO GAME", .015f, Close);
            modal.SetActive(false);
        }

        private Button Action(string title,float y,UnityEngine.Events.UnityAction action)
        { return MakeButton(Rect(title,modal.transform,new Vector2(.07f,y),new Vector2(.93f,y+.075f)),title,action); }

        public void Open()
        {
            EnsureCreated();
            if (!canvas || busy || IsOpen || (bridge.Community && bridge.Community.Active)) return;
            // Do not open over an in-flight profile save/scene transition on the older page.
            var pages = bridge.GetComponent<CityPagesUI>();
            if (pages && pages.AccountBusy) return;
            previousOverlay = bridge.Game.UIOverlayOpen;
            bridge.Interaction?.CancelAll(); bridge.Game.CancelDrag();
            bridge.Game.UIOverlayOpen = true;
            modal.SetActive(true); Refresh();
        }

        public void Close()
        {
            if (busy || !IsOpen) return;
            modal.SetActive(false);
            bridge.Game.UIOverlayOpen = previousOverlay;
        }

        private void Refresh()
        {
            var backend = CityBackendClient.Instance;
            bool signed = backend.HasSession;
            identity.text = signed
                ? (backend.Profile?.display_name ?? backend.Session.user.email) + "\nCity: " + (backend.SelectedCity?.name ?? "Select a city first")
                : "Not signed in. Use SIGN IN / MY CITIES to access your online progress.";
            sync.interactable = !busy && signed && backend.SelectedCity != null && bridge.Game.Model != null;
            community.interactable = !busy && signed && backend.SelectedCity != null && bridge.Game.Model != null;
            profile.interactable = !busy && signed && backend.SelectedCity != null;
            status.text = signed ? CityCloudSaveService.Instance.Status : "Direct AR scene previews use local progress. Sign in before cloud sync or co-building.";
        }

        private void OpenProfile()
        {
            if (busy) return;
            Close();
            var mode = bridge.GetComponent<CityModeUI>();
            if (mode) mode.OpenOnlineProfile();
        }

        private void OpenCommunity()
        {
            if (busy || !CityBackendClient.Instance.HasSession || bridge.Game.Model == null) return;
            Close();
            // Preserve any mode-selection/tutorial overlay; Community.Close restores its prior state.
            bridge.Community.Open();
        }

        private IEnumerator Sync()
        {
            SetBusy(true); bridge.Game.SaveNow(); status.text = "Syncing city...";
            yield return CityCloudSaveService.Instance.Flush();
            SetBusy(false); Refresh();
            if (CityCloudSaveService.Instance.Conflict) status.text += " Return to MY CITIES to choose the progress to keep.";
        }

        private void BeginReturn(bool signOut) { if (!busy) StartCoroutine(ReturnToAccount(signOut)); }

        private IEnumerator ReturnToAccount(bool signOut)
        {
            SetBusy(true); status.text = "Saving before opening your account...";
            bridge.Game.SaveNow();
            yield return CityCloudSaveService.Instance.Suspend();
            var backend = CityBackendClient.Instance;
            while (backend.UserOperationActive) yield return null;
            if (signOut)
            {
                backend.UserOperationActive = true;
                try { yield return backend.SignOut(); }
                finally { backend.UserOperationActive = false; }
            }
            yield return SceneManager.LoadSceneAsync("City_Onboarding");
        }

        private void SetBusy(bool value)
        {
            busy = value;
            foreach (var button in modal.GetComponentsInChildren<Button>()) button.interactable = !value;
        }

        private void LateUpdate()
        {
            EnsureCreated();
            if (!canvas) return;
            var area = Screen.safeArea;
            if (Screen.width > 0 && Screen.height > 0)
            {
                safe.anchorMin = new Vector2(area.xMin/Screen.width,area.yMin/Screen.height);
                safe.anchorMax = new Vector2(area.xMax/Screen.width,area.yMax/Screen.height);
            }
            canvas.enabled = !(bridge.Community && bridge.Community.Active);
            var pages = bridge.GetComponent<CityPagesUI>();
            // The online services panel still supports programmatic account flows,
            // but its legacy green floating launcher must never be displayed.
            dock.SetActive(false);
            if (IsOpen) bridge.Game.UIOverlayOpen = true;
        }

        private void OnDestroy()
        {
            if (bridge && bridge.Game && IsOpen) bridge.Game.UIOverlayOpen = previousOverlay;
        }

        private static RectTransform Rect(string name,Transform parent,Vector2 min,Vector2 max)
        {
            var rect = (RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            rect.SetParent(parent,false); rect.anchorMin=min;rect.anchorMax=max;rect.offsetMin=rect.offsetMax=Vector2.zero;return rect;
        }
        private static Text Label(Transform parent,string caption,Vector2 min,Vector2 max,int size)
        {
            var text=Rect("Label",parent,min,max).gameObject.AddComponent<Text>();
            text.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");text.text=caption;text.fontSize=size;
            text.resizeTextForBestFit=true;text.resizeTextMinSize=18;text.resizeTextMaxSize=size;
            text.alignment=TextAnchor.MiddleCenter;text.color=CityInterfaceArt.Ink;text.raycastTarget=false;text.supportRichText=false;return text;
        }
        private static Button MakeButton(RectTransform rect,string caption,UnityEngine.Events.UnityAction action)
        {
            var image=rect.gameObject.AddComponent<Image>();
            var fill=Resources.Load<Texture2D>("个人主页界面/Rectangle 2138");
            if(fill) { image.sprite=Sprite.Create(fill,new Rect(0,0,fill.width,fill.height),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,new Vector4(24,24,24,24));image.type=Image.Type.Sliced; }
            image.color=caption=="SIGN OUT"?CityInterfaceArt.Pink:CityInterfaceArt.Teal;
            var button=rect.gameObject.AddComponent<Button>();button.targetGraphic=image;button.onClick.AddListener(action);
            Label(rect,caption,new Vector2(.025f,.05f),new Vector2(.975f,.95f),28);return button;
        }
    }
}
