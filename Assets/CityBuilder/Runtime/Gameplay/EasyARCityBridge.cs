using ARPlacement;
using easyar;
using UnityEngine;

namespace CityBuilder
{
    [DefaultExecutionOrder(-50)]
    public sealed class EasyARCityBridge : MonoBehaviour
    {
        public HorizontalPlacementController Placement;
        public CityGameController Game;
        public HandInteractionController Interaction;
        public CityRecognitionController Recognition;
        public GameObject PlacementStatusCard;
        public GameObject PlaneSearchHelp;
        public UnityEngine.UI.Text SessionNote;
        private bool paused;
        private bool placementWasLocked;
        private bool pendingReveal;
        private CityRuntimeControls runtimeControls;
        private CityHandGestureController handGestures;
        private float lastFrame = -100f;
        public bool WaitingForReveal { get; private set; }
        public string RevealPrompt { get; private set; } = "";
        public QuickCollectionController QuickCollection { get; private set; }
        public CommunityPlaceController Community { get; private set; }

        private void Awake()
        {
            var oldTutorial = GetComponent<CityTutorialController>();
            if (oldTutorial) oldTutorial.enabled = false;
            if (Placement && Placement.Diagnostics) Placement.Diagnostics.gameObject.SetActive(false);
            if (Placement && Placement.PlaceButton && Placement.PlaceButton.transform.parent)
            {
                var oldBackground = Placement.PlaceButton.transform.parent.GetComponent<UnityEngine.UI.Image>();
                if (oldBackground) oldBackground.enabled = false;
            }
            if (SessionNote) SessionNote.gameObject.SetActive(false);
            runtimeControls = GetComponent<CityRuntimeControls>();
            if (!runtimeControls) runtimeControls = gameObject.AddComponent<CityRuntimeControls>();
            runtimeControls.Bind(this);
            handGestures = GetComponent<CityHandGestureController>();
            if (!handGestures) handGestures = gameObject.AddComponent<CityHandGestureController>();
            handGestures.Bind(this);
            QuickCollection = GetComponent<QuickCollectionController>();
            if (!QuickCollection) QuickCollection = gameObject.AddComponent<QuickCollectionController>();
            QuickCollection.Bind(this);
            var modeUI = GetComponent<CityModeUI>();
            if (!modeUI) modeUI = gameObject.AddComponent<CityModeUI>();
            modeUI.Bind(this);
            Community = GetComponent<CommunityPlaceController>();
            if (!Community) Community = gameObject.AddComponent<CommunityPlaceController>();
            Community.Bind(this);
            var online = GetComponent<CityOnlineMenu>();
            if (!online) online = gameObject.AddComponent<CityOnlineMenu>();
            online.Bind(this);
        }
        private void OnEnable()
        {
            if (Placement && Placement.Session) Placement.Session.InputFrameUpdate += OnFrame;
            if (runtimeControls) runtimeControls.enabled = true;
        }
        private void OnFrame(InputFrame frame) => lastFrame = Time.unscaledTime;
        private void LateUpdate()
        {
            if (Community && Community.Active)
            {
                Game.Ready = false;
                Game.WorldRoot.gameObject.SetActive(false);
                if (Placement.SquareRenderer) Placement.SquareRenderer.enabled = false;
                runtimeControls?.Refresh();
                return;
            }
            var session = Placement ? Placement.Session : null;
            bool ready = !paused && session && session.Assembly != null && session.Assembly.Camera &&
                Placement.IsPlaced && session.State != ARSession.SessionState.Paused && session.State != ARSession.SessionState.Broken &&
                session.TrackingStatus.OnSome && session.TrackingStatus.Value != MotionTrackingStatus.NotTracking &&
                Time.unscaledTime - lastFrame < .5f;
            if (Game.Ready && !ready) Interaction.CancelAll();
            Game.Ready = ready;
            if (ready)
            {
                // The existing Square owns the placement pose; its 0.3 scale must never scale the city.
                var root = Game.WorldRoot;
                if (root.parent != Placement.ContentRoot) root.SetParent(Placement.ContentRoot, false);
                root.localPosition = Placement.Square.localPosition;
                root.localRotation = Placement.Square.localRotation;
                root.localScale = Vector3.one;
                Interaction.InteractionCamera = session.Assembly.Camera;
                Game.InteractionCamera = session.Assembly.Camera;
                // EasyAR may recreate or reconfigure this camera at runtime. Keep the near
                // plane small enough to inspect the generated buildings up close.
                session.Assembly.Camera.nearClipPlane = .01f;
            }
            bool placementLocked = Placement && Placement.IsPlaced;
            if (!Game.QuickCollectionActive) UpdateReveal(placementLocked, ready);
            if (placementLocked && Placement.SquareRenderer)
                Placement.SquareRenderer.enabled = !Game.QuickCollectionActive && ready && pendingReveal;
            if (runtimeControls) runtimeControls.Refresh();
            if (Recognition)
            {
                if (Recognition.ResultSign) Recognition.ResultSign.Hide();
            }
            Game.WorldRoot.gameObject.SetActive(ready && !Game.QuickCollectionActive);
            if (PlacementStatusCard) PlacementStatusCard.SetActive(false);
            if (PlaneSearchHelp) PlaneSearchHelp.SetActive(false);
            if (SessionNote) SessionNote.text = WaitingForReveal ? RevealPrompt : ready ?
                "Pinch to build  ·  Point to recolor  ·  Autosave on" : "Scan a flat surface, then tap PLACE";
        }
        private void UpdateReveal(bool placementLocked, bool ready)
        {
            if (placementLocked && !placementWasLocked)
            {
                pendingReveal = true;
                handGestures?.ResetRevealGesture();
            }
            if (!placementLocked)
            {
                pendingReveal = false;
                WaitingForReveal = false; RevealPrompt = "";
                Game.SetRevealWaiting(false);
                if (placementWasLocked) Game.HideCityContent();
            }
            if (pendingReveal && ready)
            {
                WaitingForReveal = true;
                Game.SetRevealWaiting(true);
                RevealPrompt = handGestures && handGestures.WaitingForOpenPalm ? "Now open your hand!" :
                    $"Place your hand inside the square.\nHold a fist, palm up, for {Game.Settings.RevealFistHoldSeconds:0.#} seconds.";
            }
            else if (pendingReveal)
            { WaitingForReveal = false; Game.SetRevealWaiting(true); }
            placementWasLocked = placementLocked;
        }

        public void CompleteRevealGesture()
        {
            if (!pendingReveal || !Placement || !Placement.IsPlaced || !Game || !Game.Ready || Game.QuickCollectionActive) return;
            if (Game.HasRevealed) Game.ReplayReveal();
            else Game.BeginReveal();
            pendingReveal = false; WaitingForReveal = false; RevealPrompt = "";
        }

        public void ResetAfterSaveReset()
        {
            pendingReveal = false; WaitingForReveal = false; RevealPrompt = "";
            placementWasLocked = false;
            handGestures?.ResetRevealGesture();
        }
        private void OnApplicationPause(bool value)
        {
            paused = value; lastFrame = -100f;
            if (value) { Game.Ready = false; Interaction.CancelAll(); Game.WorldRoot.gameObject.SetActive(false); }
        }
        private void OnDisable()
        {
            if (Placement && Placement.Session) Placement.Session.InputFrameUpdate -= OnFrame;
            if (Interaction) Interaction.CancelAll();
            if (runtimeControls) runtimeControls.CloseResetMenu();
            if (handGestures) handGestures.ResetRevealGesture();
            if (runtimeControls) runtimeControls.enabled = false;
            if (Game) { Game.Ready = false; if (Game.WorldRoot) Game.WorldRoot.gameObject.SetActive(false); }
        }
    }
}
