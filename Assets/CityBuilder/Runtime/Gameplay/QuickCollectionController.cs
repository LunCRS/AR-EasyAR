using System.Collections.Generic;
using ARPlacement;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    // Uses the existing EasyAR session/camera and shared hand service; no XR/ARCore subsystem.
    [DefaultExecutionOrder(30)]
    public sealed class QuickCollectionController : MonoBehaviour
    {
        private sealed class Item
        {
            public GameObject Object;
            public BuildingDraw Draw;
            public Vector3 Ground, FlightStart;
            public float Born, FlightAt = -1;
        }
        private EasyARCityBridge bridge;
        private CityGameController game;
        private HorizontalPlacementController placement;
        private HandTrackingService hands;
        private readonly List<Item> items = new List<Item>();
        private readonly HandGestureState gesture = new HandGestureState();
        private readonly System.Random random = new System.Random();
        private Transform spatialRoot;
        private Canvas ui, placementUi;
        private bool placementUiWasEnabled, active, paused, mustRelease = true;
        private Button capture;
        private Text toast;
        private Sprite circle;
        private float toastUntil, swipeAt, lastHand = -100;
        private Vector2 swipeStart;
        private bool swiping;
        private Item dragging;
        private Plane dragPlane;
        private Vector3 grabOffset;
        private long processed = -1;
        private int revision = -1;
        public bool Active => active;
        public int VisibleCount => items.Count;

        public void Bind(EasyARCityBridge owner)
        {
            bridge=owner; game=owner.Game; placement=owner.Placement;
            hands=owner.Interaction ? owner.Interaction.Hands : null;
        }
        private void Update()
        {
            if (!game || !placement) return;
            if (game.UIOverlayOpen) { swiping = false; if (active) CancelGrab(); return; }
            ReadSwipe();
            if (!active) return;
            if (revision != placement.SpaceRevision)
            { ClearItems(); revision=placement.SpaceRevision; Notify("Space reset. Please capture again."); }
            // Plane hits improve placement, but limited tracking must not disable the capture button or prevent camera-relative fallback placement.
            bool ready=!paused && game.Model != null;
            if (spatialRoot) spatialRoot.gameObject.SetActive(ready);
            capture.interactable=ready;
            if (!ready) CancelGrab();
            else { ProcessHand(); Animate(); }
            if (toast && Time.unscaledTime > toastUntil) toast.text="";
        }
        private void LateUpdate()
        {
            if (!active) return;
            if (placement.SquareRenderer) placement.SquareRenderer.enabled=false;
            if (placementUi) placementUi.enabled=false;
        }
        private void ReadSwipe()
        {
            Vector2 point=default; bool began=false,ended=false;
            if (Input.touchCount > 0)
            {
                Touch touch=Input.GetTouch(0); point=touch.position;
                began=touch.phase==TouchPhase.Began; ended=touch.phase==TouchPhase.Ended;
                if (touch.phase==TouchPhase.Canceled) swiping=false;
            }
            else
            {
                point=Input.mousePosition; began=Input.GetMouseButtonDown(0); ended=Input.GetMouseButtonUp(0);
            }
            if (began) { swipeStart=point;swipeAt=Time.unscaledTime;swiping=true; }
            if (!ended || !swiping) return;
            swiping=false; Vector2 delta=point-swipeStart;
            if (Time.unscaledTime-swipeAt>1 || Mathf.Abs(delta.x)<Screen.width*.18f || Mathf.Abs(delta.x)<Mathf.Abs(delta.y)*1.5f) return;
            ApplySwipe(delta.x);
        }

        private void ApplySwipe(float horizontalDelta)
        {
            // The collection panel is to the right of the construction panel.
            if (!active && horizontalDelta < 0) SetActive(true);
            else if (active && horizontalDelta > 0) SetActive(false);
        }
        public void SetActive(bool value)
        {
            if (active==value) return;
            EnsureUI(); active=value; game.QuickCollectionActive=value; placement.CollectionMode=value;
            bridge.Interaction?.CancelAll(); gesture.Reset(); mustRelease=true;
            if (value)
            {
                placementUi=placement.PlaceButton ? placement.PlaceButton.GetComponentInParent<Canvas>() : null;
                if(placementUi) { placementUiWasEnabled=placementUi.enabled; placementUi.enabled=false; }
                revision=placement.SpaceRevision;
                spatialRoot=new GameObject("Quick collection session space").transform;
                spatialRoot.SetParent(placement.ContentRoot,false);
                Notify("Tap to capture, then pinch and release to collect.",4);
            }
            else
            {
                ClearItems(); if(spatialRoot) BuildingFeedbackGeometry.Dispose(spatialRoot.gameObject); spatialRoot=null;
                if(placementUi) placementUi.enabled=placementUiWasEnabled;
            }
            ui.gameObject.SetActive(value);
        }
        public void Capture()
        {
            if(!active || paused || game.Model==null || game.UIOverlayOpen) return;
            ClearItems();
            var draws=game.DrawQuickBuildings(2); // Freeze the recognition sample at capture time.
            // DrawQuickBuildings repairs stale entries and fills from the installed catalog.
            // The only unrecoverable state is an actually empty catalog.
            if(draws.Count<2) { Notify("No building models are available.",4); return; }
            var points=new List<Vector3>();
            bool usedPlane=false;
            if (placement.TrackingReady)
            {
                for(int attempt=0;attempt<48 && points.Count<2;attempt++)
                {
                    var viewport=new Vector2(Mathf.Lerp(.12f,.88f,(float)random.NextDouble()),Mathf.Lerp(.15f,.65f,(float)random.NextDouble()));
                    if(!placement.TryCollectionGround(viewport,out var point) || !placement.IsCollectionPointNearby(point)) continue;
                    if(points.Count>0 && placement.CollectionPointDistance(points[0],point)<Mathf.Clamp(game.Settings.CellSize*3,.20f,.35f)) continue;
                    points.Add(point); usedPlane=true;
                }
            }
            // Always commit exactly two positions. Missing plane hits are filled with
            // camera-relative depth estimates in the same EasyAR session space.
            for (int i=points.Count; i<2; i++)
            {
                var fallback=placement.CollectionDepthFallback(i);
                float minimumSeparation = Mathf.Clamp(game.Settings.CellSize*3,.20f,.35f);
                for (int attempt = 1; points.Count > 0 && attempt < 8 &&
                    placement.CollectionPointDistance(points[0],fallback) < minimumSeparation; attempt++)
                {
                    fallback = placement.CollectionDepthFallback(i + attempt);
                }
                points.Add(placement.ConstrainCollectionPoint(fallback));
            }
            for(int i=0;i<2;i++)
            {
                var obj=Instantiate(game.Settings.BuildingPrefabs[draws[i].Definition],spatialRoot);
                obj.name="Quick collectible "+draws[i].StableId;
                obj.transform.localPosition=points[i]; obj.transform.localScale=Vector3.zero;
                obj.GetComponent<NormalizedBuilding>()?.Tint(draws[i].Color, game.Settings.MonumentPalette);
                items.Add(new Item {Object=obj,Draw=draws[i],Ground=points[i],Born=Time.unscaledTime});
            }
            mustRelease=true; Notify(usedPlane ? "Pinch and release a building to collect it." : "Buildings placed using camera depth.",2.5f);
        }
        private void ProcessHand()
        {
            if(!hands || !hands.Valid)
            { if(Time.unscaledTime-lastHand>game.Settings.LostHandGrace) CancelGrab(); return; }
            if(hands.Sequence==processed) return;
            processed=hands.Sequence;lastHand=Time.unscaledTime;
            if(!gesture.Feed(hands.Landmarks,hands.ScreenPoints,hands.LastResultTime,game.Settings)) {CancelGrab();return;}
            if(mustRelease)
            { if(gesture.Ratio>game.Settings.PinchRelease) mustRelease=false; else return; }
            Camera camera = placement.Session != null && placement.Session.Assembly != null
                ? placement.Session.Assembly.Camera
                : null;
            if (!camera)
            {
                CancelGrab();
                return;
            }
            if(dragging==null && gesture.Pinching)
            {
                Ray ray=camera.ScreenPointToRay(gesture.RawPinch);
                var hits=Physics.SphereCastAll(ray,game.Settings.GrabRadius,game.Settings.RayDistance);
                System.Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
                foreach(var hit in hits)
                {
                    var found=items.Find(item=>item.FlightAt<0 && hit.collider.transform.IsChildOf(item.Object.transform));
                    if(found==null || Time.unscaledTime-found.Born<1.2f) continue;
                    dragging=found; dragPlane=new Plane(camera.transform.forward,found.Object.transform.position);
                    if(dragPlane.Raycast(ray,out float d)) grabOffset=found.Object.transform.position-ray.GetPoint(d);
                    break;
                }
            }
            if(dragging==null) return;
            if(!gesture.Pinching)
            {
                var item=dragging;dragging=null;
                // Ownership commits once at release, so app interruptions cannot lose a collected item.
                game.CollectQuick(item.Draw); item.FlightAt=Time.unscaledTime;item.FlightStart=item.Object.transform.position;
                foreach(var collider in item.Object.GetComponentsInChildren<Collider>()) collider.enabled=false;
                Notify("Added to your inventory!");mustRelease=true;return;
            }
            Ray move=camera.ScreenPointToRay(gesture.Pinch);
            if(dragPlane.Raycast(move,out float distance)) dragging.Object.transform.position=move.GetPoint(distance)+grabOffset;
        }
        private void Animate()
        {
            Camera camera = placement.Session != null && placement.Session.Assembly != null
                ? placement.Session.Assembly.Camera
                : null;
            for(int i=items.Count-1;i>=0;i--)
            {
                var item=items[i]; if(item==dragging) continue;
                if(item.FlightAt>=0)
                {
                    float t=Mathf.Clamp01((Time.unscaledTime-item.FlightAt)/.45f);
                    Vector3 target = camera
                        ? camera.ViewportToWorldPoint(new Vector3(.07f,.08f,.32f))
                        : (spatialRoot ? spatialRoot.TransformPoint(new Vector3(-.35f, -.25f, .15f)) : item.FlightStart);
                    item.Object.transform.position=Vector3.Lerp(item.FlightStart,target,1-Mathf.Pow(1-t,3));
                    item.Object.transform.localScale=Vector3.one*game.Settings.CellSize*(1-t);
                    if(t>=1) {Destroy(item.Object);items.RemoveAt(i);} continue;
                }
                float growth=Mathf.Clamp01((Time.unscaledTime-item.Born)/1.2f);
                item.Object.transform.localScale=new Vector3(1,growth,1)*game.Settings.CellSize;
                item.Object.transform.Rotate(Vector3.up,30*Time.unscaledDeltaTime,Space.Self);
            }
        }
        private void CancelGrab()
        {
            if(dragging!=null && dragging.Object) dragging.Object.transform.localPosition=dragging.Ground;
            dragging=null;gesture.Reset();mustRelease=true;
        }
        private void ClearItems()
        {
            CancelGrab();foreach(var item in items) if(item.Object) {item.Object.SetActive(false);BuildingFeedbackGeometry.Dispose(item.Object);} items.Clear();
        }
        private void Notify(string message,float seconds=1.5f) {if(toast) toast.text=message;toastUntil=Time.unscaledTime+seconds;}
        private void EnsureUI()
        {
            if(ui) return;
            var root=new GameObject("Quick collection UI",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            root.transform.SetParent(transform,false);ui=root.GetComponent<Canvas>();ui.renderMode=RenderMode.ScreenSpaceOverlay;ui.sortingOrder=150;
            var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1080,1920);scaler.matchWidthOrHeight=.5f;
            var button=new GameObject("Capture previous second",typeof(RectTransform),typeof(Image),typeof(Button));button.transform.SetParent(root.transform,false);
            // Match the Figma capture control: a prominent, bottom-centred shutter
            // that occupies roughly one third of the phone width.
            // Keep the shutter centred but match the smaller, lower Figma control
            // so it does not overwhelm the capture view.
            var rect=button.GetComponent<RectTransform>();rect.anchorMin=rect.anchorMax=new Vector2(.5f,0);rect.pivot=new Vector2(.5f,0);rect.anchoredPosition=new Vector2(0,180);rect.sizeDelta=new Vector2(270,270);
            var texture=Resources.Load<Texture2D>("CityModes/capture");
            if(texture) { circle=Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),new Vector2(.5f,.5f));button.GetComponent<Image>().sprite=circle; }
            capture=button.GetComponent<Button>();capture.onClick.AddListener(Capture);
            var message=new GameObject("Collection notice",typeof(RectTransform),typeof(Text));message.transform.SetParent(root.transform,false);toast=message.GetComponent<Text>();
            toast.font=game.HintFont;toast.fontSize=32;toast.alignment=TextAnchor.MiddleCenter;toast.color=Color.white;toast.raycastTarget=false;
            var tr=toast.rectTransform;tr.anchorMin=new Vector2(.05f,.16f);tr.anchorMax=new Vector2(.95f,.35f);tr.offsetMin=tr.offsetMax=Vector2.zero;
        }
        private void OnApplicationPause(bool value) {paused=value;if(value) CancelGrab();}
        private void OnDisable() {if(active) SetActive(false);}
        private void OnDestroy() {if(circle) BuildingFeedbackGeometry.Dispose(circle);if(ui) BuildingFeedbackGeometry.Dispose(ui.gameObject);}
    }
}

// Runtime camera fallback guard validated.
