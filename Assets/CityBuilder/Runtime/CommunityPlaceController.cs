using System;
using ARPlacement;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    /// <summary>Place selection, session-local alignment and the shared contribution interface.</summary>
    [DefaultExecutionOrder(100)]
    public sealed partial class CommunityPlaceController : MonoBehaviour
    {
        private EasyARCityBridge bridge;
        private CommunityPlaceCatalog catalog;
        private CommunityQrScanner scanner;
        private Canvas canvas;
        private RectTransform safe, panel;
        private Text heading, instructions, notice, tracking, crosshair;
        private InputField code;
        private Button captureOrigin, captureForward, confirm;
        private Transform referenceContent;
        private Material lineMaterial;
        private Canvas placementCanvas;
        private bool placementCanvasEnabled, previousOverlay, previousCollection;
        private bool previousModeEnabled;
        private CityModeUI modeUi;
        private int revision;
        private float trackingLostAt = -1;
        private Rect lastSafe;
        private Vector2Int lastScreen;
        public bool Active { get; private set; }
        public CommunityPlace Place { get; private set; }
        public CommunityAlignment Alignment { get; } = new CommunityAlignment();
        public Transform CommunityRoot { get; private set; }
        public bool Ready => Active && Place != null && Alignment.Confirmed && bridge.Placement.TrackingReady;
        public string PlaceId => Place?.id;
        public int CoordinateVersion => Place?.coordinateVersion ?? 0;

        public void Bind(EasyARCityBridge owner)
        {
            bridge = owner;
            catalog = CommunityPlaceCatalog.Load();
            scanner = gameObject.AddComponent<CommunityQrScanner>();
            scanner.Bind(FindObjectOfType<EasyARHandFrameSource>());
            scanner.Decoded += Select;
            buildings = gameObject.AddComponent<CommunityBuildingService>();
        }

        public void Open()
        {
            if (Active) return;
            Active = true; previousOverlay = bridge.Game.UIOverlayOpen;
            previousCollection = bridge.QuickCollection && bridge.QuickCollection.Active;
            if (previousCollection) bridge.QuickCollection.SetActive(false);
            bridge.Interaction?.CancelAll(); bridge.Game.CancelDrag(); bridge.Game.SaveNow();
            bridge.Game.UIOverlayOpen = true; bridge.Game.Ready = false;
            bridge.Game.WorldRoot.gameObject.SetActive(false);
            bridge.Placement.CommunityMode = true;
            placementCanvas = bridge.Placement.PlaceButton ? bridge.Placement.PlaceButton.GetComponentInParent<Canvas>() : null;
            if (placementCanvas) { placementCanvasEnabled = placementCanvas.enabled; placementCanvas.enabled = false; }
            modeUi = bridge.GetComponent<CityModeUI>();
            if (modeUi) { previousModeEnabled = modeUi.enabled; modeUi.SetCommunityHidden(true); modeUi.enabled = false; }
            EnsureCanvas(); canvas.gameObject.SetActive(true);
            ShowPicker();
        }

        public void Close()
        {
            if (publicBusy) return;
            if (!Active) return;
            ClearPublicVisuals();
            scanner.SetScanning(false); Active = false; Place = null; Alignment.Invalidate();
            if (CommunityRoot) CommunityRoot.gameObject.SetActive(false);
            if (canvas) canvas.gameObject.SetActive(false);
            bridge.Placement.CommunityMode = false;
            if (placementCanvas) placementCanvas.enabled = placementCanvasEnabled;
            if (modeUi) { modeUi.enabled = previousModeEnabled; modeUi.SetCommunityHidden(false); }
            bridge.Game.UIOverlayOpen = previousOverlay;
            if (previousCollection) bridge.QuickCollection.SetActive(true);
        }

        private void EnsureCanvas()
        {
            if (canvas) return;
            var root = new GameObject("Community alignment interface", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 31000;
            var scale = root.GetComponent<CanvasScaler>(); scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution = new Vector2(1080, 1920); scale.matchWidthOrHeight = .5f;
            safe = Rect("Safe area", root.transform, Vector2.zero, Vector2.one);
            RefreshSafeArea();
        }

        private void RefreshSafeArea()
        {
            lastSafe = Screen.safeArea; lastScreen = new Vector2Int(Screen.width, Screen.height);
            if (!safe || Screen.width < 1 || Screen.height < 1) return;
            safe.anchorMin = new Vector2(lastSafe.xMin / Screen.width, lastSafe.yMin / Screen.height);
            safe.anchorMax = new Vector2(lastSafe.xMax / Screen.width, lastSafe.yMax / Screen.height);
        }

        private void NewPanel()
        {
            if (panel) { panel.gameObject.SetActive(false); BuildingFeedbackGeometry.Dispose(panel.gameObject); }
            panel = Rect("Community panel", safe, Vector2.zero, Vector2.one);
            var top = Rect("Header background", panel, new Vector2(0, .78f), Vector2.one);
            top.gameObject.AddComponent<Image>().color = new Color(.035f, .08f, .12f, .90f);
            heading = Label("COMMUNITY PLACES", .04f, .88f, .96f, .97f, 38);
            instructions = Label("", .05f, .79f, .95f, .885f, 28);
            var bottom = Rect("Controls background", panel, Vector2.zero, new Vector2(1, .34f));
            bottom.gameObject.AddComponent<Image>().color = new Color(.035f, .08f, .12f, .94f);
            notice = Label("", .04f, .34f, .96f, .43f, 26);
            tracking = Label("", .05f, .44f, .95f, .48f, 23);
            crosshair = Label("+", .45f, .48f, .55f, .55f, 64);
        }

        private void ShowPicker()
        {
            if (publicBusy) return;
            ClearPublicVisuals(); publicMode = false;
            scanner.SetScanning(false); Alignment.Invalidate(); Place = null;
            if (CommunityRoot) CommunityRoot.gameObject.SetActive(false);
            NewPanel();
            instructions.text = "Scan the printed marker, choose the demo place, or enter its place code.";
            crosshair.text = "";
            Button("SCAN QR", .06f, .65f, .94f, .73f, () => {
                scanner.SetScanning(true); crosshair.text = "+";
                instructions.text = "Point the camera at the QR code. Scanning selects a place; alignment comes next.";
            });
            var inputRoot = Rect("Place code", panel, new Vector2(.06f, .55f), new Vector2(.72f, .62f));
            inputRoot.gameObject.AddComponent<Image>().color = Color.white;
            code = inputRoot.gameObject.AddComponent<InputField>(); code.characterLimit = 256;
            var text = LabelAt(inputRoot, "", 28, new Color(.05f, .08f, .12f));
            var placeholder = LabelAt(inputRoot, "Place code, e.g. DEMO-01", 26, Color.gray);
            code.textComponent = text; code.placeholder = placeholder;
            Button("GO", .75f, .55f, .94f, .62f, () => Select(code.text));
            int shown = 0;
            foreach (var place in catalog.places ?? Array.Empty<CommunityPlace>())
            {
                if (place == null || shown >= 3) continue;
                var entry = place;
                float y = .22f - shown++ * .085f;
                Button(entry.code + "  ·  " + entry.name, .06f, y, .94f, y + .07f, () => Select(entry.code));
            }
            Button("RETURN TO MY CITY", .15f, .015f, .85f, .075f, Close);
        }

        private void Select(string payload)
        {
            if (!Active) return;
            if (!catalog.TryResolve(payload, out var place, out var error)) { notice.text = error; return; }
            var scale = bridge.Placement.ContentRoot.lossyScale;
            if (Mathf.Abs(scale.x - 1) > .001f || Mathf.Abs(scale.y - 1) > .001f || Mathf.Abs(scale.z - 1) > .001f)
            { notice.text = "The AR session root must use metre scale (1,1,1) before community alignment."; return; }
            scanner.SetScanning(false); Place = place; Alignment.Invalidate();
            ClearPublicVisuals();
            revision = bridge.Placement.SpaceRevision;
            EnsureCommunityRoot();
            ShowAlignment();
        }

        private void EnsureCommunityRoot()
        {
            if (!CommunityRoot)
            {
                CommunityRoot = new GameObject("CommunityRoot (metres)").transform;
                CommunityRoot.SetParent(bridge.Placement.ContentRoot, false);
            }
            if (referenceContent) BuildingFeedbackGeometry.Dispose(referenceContent.gameObject);
            referenceContent = new GameObject("Alignment references (not player contributions)").transform;
            referenceContent.SetParent(CommunityRoot, false);
            lineMaterial = lineMaterial ? lineMaterial : BuildingFeedbackGeometry.CreateMaterial("StructureLines", "Community coordinate lines");
            float radius = Place.areaRadius, spacing = Place.gridSpacing;
            int count = Mathf.CeilToInt(radius / spacing);
            for (int i = -count; i <= count; i++)
            {
                float p = i * spacing;
                Line(new Vector3(p, .001f, -radius), new Vector3(p, .001f, radius), new Color(.6f, .8f, .9f, .55f), .001f);
                Line(new Vector3(-radius, .001f, p), new Vector3(radius, .001f, p), new Color(.6f, .8f, .9f, .55f), .001f);
            }
            Line(Vector3.zero, Vector3.right * .30f, Color.red, .003f);
            Line(Vector3.zero, Vector3.forward * .30f, Color.cyan, .003f);
            Line(Vector3.zero, Vector3.up * .15f, Color.green, .003f);
            Line(Vector3.forward * .30f, new Vector3(-.03f, 0, .25f), Color.cyan, .003f);
            Line(Vector3.forward * .30f, new Vector3(.03f, 0, .25f), Color.cyan, .003f);
            // One immutable reference building gives both devices a concrete common object to compare.
            var catalogAsset = Resources.Load<CityBuildingCatalog>("CityBuilderBuildings/Catalog");
            int referenceIndex = catalogAsset ? catalogAsset.Find(Place.calibrationBuildingId) : -1;
            if (referenceIndex >= 0 && catalogAsset.Entries[referenceIndex].Prefab)
            {
                var model = Instantiate(catalogAsset.Entries[referenceIndex].Prefab, referenceContent);
                model.name = "Calibration building (not a contribution)";
                model.transform.localPosition = new Vector3(.20f, 0, .20f);
                model.transform.localScale = Vector3.one * .07f;
                foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            }
            CommunityRoot.gameObject.SetActive(false);
        }

        private void ShowAlignment()
        {
            publicMode = false;
            NewPanel();
            heading.text = Place.name + " / " + Place.code;
            instructions.text = Place.originInstructions;
            captureOrigin = Button("1. SET ORIGIN", .04f, .245f, .49f, .32f, SetOrigin);
            captureForward = Button("2. SET FORWARD", .51f, .245f, .96f, .32f, SetForward);
            Button("LEFT 1cm", .04f, .17f, .33f, .23f, () => Adjust(new Vector3(-.01f, 0, 0), 0));
            Button("FORWARD 1cm", .35f, .17f, .65f, .23f, () => Adjust(new Vector3(0, 0, .01f), 0));
            Button("RIGHT 1cm", .67f, .17f, .96f, .23f, () => Adjust(new Vector3(.01f, 0, 0), 0));
            Button("YAW -2°", .04f, .10f, .33f, .16f, () => Adjust(Vector3.zero, -2));
            Button("BACK 1cm", .35f, .10f, .65f, .16f, () => Adjust(new Vector3(0, 0, -.01f), 0));
            Button("YAW +2°", .67f, .10f, .96f, .16f, () => Adjust(Vector3.zero, 2));
            Button("UP 1cm", .04f, .035f, .25f, .09f, () => Adjust(new Vector3(0, .01f, 0), 0));
            Button("DOWN 1cm", .27f, .035f, .49f, .09f, () => Adjust(new Vector3(0, -.01f, 0), 0));
            confirm = Button("CONFIRM ALIGNMENT", .51f, .035f, .96f, .09f, Confirm);
            Button("PLACES", .04f, .70f, .30f, .76f, ShowPicker);
            Button("MY CITY", .70f, .70f, .96f, .76f, Close);
            notice.text = "Grid: " + (Place.gridSpacing * 100).ToString("0.#") + " cm. Cyan: +Z forward. Red: +X right. Size is fixed in metres.";
        }

        private void SetOrigin()
        {
            if (!bridge.Placement.TryCommunityGround(CentreViewport(), out var origin))
            { notice.text = "No horizontal plane at the centre. Slowly scan the marker's table or floor, then try again."; return; }
            Alignment.SetOrigin(origin); revision = bridge.Placement.SpaceRevision;
            ApplyPose(); instructions.text = Place.directionInstructions;
            notice.text = "Origin set. Now aim at the FORWARD target on the sheet.";
        }

        private Vector2 CentreViewport()
        {
            var camera = bridge.Placement.CollectionCamera;
            if (!camera || !crosshair) return new Vector2(.5f, .5f);
            Vector3 screen = crosshair.rectTransform.TransformPoint(crosshair.rectTransform.rect.center);
            Vector3 viewport = camera.ScreenToViewportPoint(screen);
            return new Vector2(viewport.x, viewport.y);
        }

        private void SetForward()
        {
            var camera = bridge.Placement.CollectionCamera;
            if (!Alignment.HasOrigin || !bridge.Placement.TrackingReady || !camera) return;
            Transform space = bridge.Placement.ContentRoot;
            var plane = new Plane(space.up, space.TransformPoint(Alignment.Origin));
            var ray = camera.ViewportPointToRay(CentreViewport());
            if (!plane.Raycast(ray, out float distance) || distance > bridge.Placement.MaximumDistance)
            { notice.text = "Aim at a point at least 10 cm from the origin on the same surface."; return; }
            Vector3 forwardPoint = space.InverseTransformPoint(ray.GetPoint(distance));
            if (!Alignment.SetDirection(forwardPoint))
            { notice.text = "Aim at a point at least 10 cm from the origin on the same surface."; return; }
            ApplyPose(); instructions.text = "Check the grid against the sheet. Adjust the whole frame if needed, then confirm.";
            notice.text = "Target distance: " + (Vector3.Distance(Alignment.Origin, forwardPoint) * 100).ToString("0.#") +
                " cm (printed: " + (Place.directionDistance * 100).ToString("0.#") + " cm). Check the grid, then confirm.";
        }

        private void Adjust(Vector3 movement, float yaw)
        {
            if (!bridge.Placement.TrackingReady || !Alignment.HasDirection) return;
            Alignment.Adjust(movement, yaw); ApplyPose();
            notice.text = "Alignment adjusted. Confirm again to use the public frame.";
        }

        private void Confirm()
        {
            if (!bridge.Placement.TrackingReady || !Alignment.Confirm()) return;
            var calibration = referenceContent ? referenceContent.Find("Calibration building (not a contribution)") : null;
            if (calibration) calibration.gameObject.SetActive(false);
            publicMode = true; ShowPublicBrowse(); BeginPublicRefresh();
        }

        private void ApplyPose()
        {
            CommunityRoot.localPosition = Alignment.Origin; CommunityRoot.localRotation = Alignment.Rotation;
            CommunityRoot.localScale = Vector3.one;
            CommunityRoot.gameObject.SetActive(Alignment.HasOrigin && bridge.Placement.TrackingReady);
        }

        private void Update()
        {
            if (!Active) return;
            bridge.Game.UIOverlayOpen = true;
            if (lastSafe != Screen.safeArea || lastScreen != new Vector2Int(Screen.width, Screen.height)) RefreshSafeArea();
            if (placementCanvas) placementCanvas.enabled = false;
            bool tracked = bridge.Placement.TrackingReady;
            if (Place == null)
            { tracking.text = scanner.Scanning ? scanner.Status : "Choose a place; no location permissions are needed."; return; }
            if (Alignment.HasOrigin && (revision != bridge.Placement.SpaceRevision ||
                (!tracked && trackingLostAt >= 0 && Time.unscaledTime - trackingLostAt > .5f))) InvalidateAlignment();
            if (tracked) trackingLostAt = -1;
            else if (trackingLostAt < 0) trackingLostAt = Time.unscaledTime;
            if (CommunityRoot) CommunityRoot.gameObject.SetActive(Alignment.HasOrigin && tracked);
            if (publicMode)
            {
                tracking.text = tracked ? "Public frame confirmed · " + Place.code : "Tracking unavailable";
                UpdatePublicMode();
                return;
            }
            captureOrigin.interactable = tracked;
            captureForward.interactable = tracked && Alignment.HasOrigin;
            confirm.interactable = tracked && Alignment.HasDirection && !Alignment.Confirmed;
            tracking.text = tracked ? (Alignment.Confirmed ? "Community frame confirmed" : "Tracking ready — aim with the centre +") : "Tracking unavailable — scan the surface slowly";
        }

        private void InvalidateAlignment()
        {
            bool wasPublic = publicMode;
            Alignment.Invalidate();
            CancelPublicDraft();
            if (publicViewsRoot) publicViewsRoot.gameObject.SetActive(false);
            if (wasPublic && Place != null) ShowAlignment();
            if (CommunityRoot) CommunityRoot.gameObject.SetActive(false);
            if (instructions && Place != null) instructions.text = Place.originInstructions;
            if (notice) notice.text = "Tracking or AR space changed. Set the origin and forward again before continuing.";
        }
        private void OnApplicationPause(bool paused) { if (paused && Active) InvalidateAlignment(); }

        private void Line(Vector3 a, Vector3 b, Color color, float width)
        {
            var obj = new GameObject("Reference line"); obj.transform.SetParent(referenceContent, false);
            var line = obj.AddComponent<LineRenderer>(); line.useWorldSpace = false; line.positionCount = 2;
            line.SetPosition(0, a); line.SetPosition(1, b); line.startWidth = line.endWidth = width;
            line.sharedMaterial = lineMaterial; line.startColor = line.endColor = color;
            var block = new MaterialPropertyBlock(); block.SetColor("_Color", color); line.SetPropertyBlock(block);
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false); rect.anchorMin = min; rect.anchorMax = max; rect.offsetMin = rect.offsetMax = Vector2.zero; return rect;
        }
        private Text Label(string text, float x, float y, float right, float top, int size)
        { return LabelAt(Rect("Label", panel, new Vector2(x, y), new Vector2(right, top)), text, size, Color.white); }
        private static Text LabelAt(Transform parent, string value, int size, Color color)
        {
            var rect = Rect("Text", parent, new Vector2(.025f, .06f), new Vector2(.975f, .94f));
            var text = rect.gameObject.AddComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = value; text.fontSize = size; text.resizeTextForBestFit = true; text.resizeTextMinSize = 18; text.resizeTextMaxSize = size;
            text.alignment = TextAnchor.MiddleCenter; text.color = color; text.raycastTarget = false; text.supportRichText = false; return text;
        }
        private Button Button(string title, float x, float y, float right, float top, UnityEngine.Events.UnityAction action)
        {
            var rect = Rect(title, panel, new Vector2(x, y), new Vector2(right, top));
            var bg = rect.gameObject.AddComponent<Image>(); bg.color = new Color(.10f, .35f, .39f, .98f);
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = bg; button.onClick.AddListener(action);
            LabelAt(rect, title, 27, Color.white); return button;
        }
        private void OnDestroy()
        {
            if (scanner) scanner.Decoded -= Select;
            if (CommunityRoot) BuildingFeedbackGeometry.Dispose(CommunityRoot.gameObject);
            if (lineMaterial) BuildingFeedbackGeometry.Dispose(lineMaterial);
        }
    }
}
