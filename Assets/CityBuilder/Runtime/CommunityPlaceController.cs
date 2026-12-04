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
        private RectTransform canvasRoot, safe, panel;
        private RectTransform guideHeaderBleed;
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
        private int guideStep;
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
            canvasRoot = root.GetComponent<RectTransform>();
            canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 31000;
            var scale = root.GetComponent<CanvasScaler>(); scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            // Match the supplied Community Places artboard so the visual and its
            // transparent interaction targets stay aligned on phone screens.
            scale.referenceResolution = new Vector2(2010, 4370); scale.matchWidthOrHeight = .5f;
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
            if (guideHeaderBleed) { BuildingFeedbackGeometry.Dispose(guideHeaderBleed.gameObject); guideHeaderBleed = null; }
            if (panel) { panel.gameObject.SetActive(false); BuildingFeedbackGeometry.Dispose(panel.gameObject); }
            // The supplied Figma layout includes its own header and bottom
            // treatment, so render it against the complete canvas.  Using the
            // safe area here leaves visible camera/black bands above and below
            // the composition on notched phones.
            panel = Rect("Community panel", canvasRoot, Vector2.zero, Vector2.one);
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
            if (BuildFigmaPicker()) return;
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
        }

        // The artwork contains the visual treatment for each picker control.
        // These invisible controls retain the existing scanner/place-selection
        // behavior without drawing the legacy dark interface over the design.
        private bool BuildFigmaPicker()
        {
            var backgroundTexture = Resources.Load<Texture2D>("背景界面/iPhone 17 - 253");
            var headerTexture = Resources.Load<Texture2D>("进入共建社区的第二部/iPhone 17 - 251");
            var placeCardTexture = Resources.Load<Texture2D>("进入共建社区的第二部/Group 619");
            var scanTexture = Resources.Load<Texture2D>("进入共建社区的第二部/Group 616");
            var codeTexture = Resources.Load<Texture2D>("进入共建社区的第二部/Group 617");
            var joinTexture = Resources.Load<Texture2D>("进入共建社区的第二部/Group 618");
            var communityTexture = Resources.Load<Texture2D>("进入共建社区的第二部/My Co-Built Community");
            var demoCardTexture = Resources.Load<Texture2D>("进入共建社区的第二部/Rectangle 2155");
            var demoTexture = Resources.Load<Texture2D>("进入共建社区的第二部/Demo 01");
            if (!backgroundTexture || !headerTexture || !placeCardTexture || !scanTexture || !codeTexture || !joinTexture || !communityTexture || !demoCardTexture || !demoTexture) return false;

            // Recompose the page from the freshly imported Figma PNG layers.
            // The anchor values are the original 2010 x 4370 artboard bounds.
            foreach (Transform child in panel) child.gameObject.SetActive(false);
            FigmaImage("Co-build blush background", backgroundTexture, 0f, 0f, 1f, 1f);
            FigmaArtworkSlice("Co-build header", headerTexture,
                new Vector2(0f, .8725f), Vector2.one,
                new UnityEngine.Rect(0f, .8725f, 1f, .1275f));
            FigmaImage("Build places card", placeCardTexture, .11045f, .31648f, .88955f, .83089f);
            FigmaImage("Scan place code artwork", scanTexture, .16468f, .42769f, .83731f, .48650f);
            FigmaImage("Place code artwork", codeTexture, .16219f, .34874f, .62189f, .40755f);
            FigmaImage("Join artwork", joinTexture, .65970f, .34874f, .83731f, .40755f);
            FigmaImage("Community heading artwork", communityTexture, .12935f, .26041f, .72388f, .27689f);
            FigmaImage("Demo card", demoCardTexture, .11045f, .07895f, .88955f, .23570f);
            FigmaImage("Demo 01 artwork", demoTexture, .19254f, .09817f, .38109f, .11442f);

            FigmaHitButton("Scan place code", .165f, .428f, .835f, .486f, () => {
                scanner.SetScanning(true);
                crosshair.text = "+";
                instructions.text = "Point the camera at the QR code. Scanning selects a place; alignment comes next.";
            });

            var inputRoot = Rect("Place code", panel, new Vector2(.162f, .349f), new Vector2(.622f, .408f));
            var inputGraphic = inputRoot.gameObject.AddComponent<Image>();
            inputGraphic.color = Color.clear;
            code = inputRoot.gameObject.AddComponent<InputField>();
            code.targetGraphic = inputGraphic;
            code.characterLimit = 256;
            var text = LabelAt(inputRoot, "", 54, new Color(.20f, .15f, .29f));
            text.alignment = TextAnchor.MiddleLeft;
            text.rectTransform.offsetMin = new Vector2(70f, 0f);
            code.textComponent = text;

            FigmaHitButton("Join place", .66f, .349f, .837f, .408f, () => Select(code.text));
            var demo = catalog != null && catalog.places != null
                ? Array.Find(catalog.places, place => place != null && place.code == "DEMO-01")
                : null;
            if (demo != null)
                FigmaHitButton("DEMO 01", .11f, .079f, .89f, .236f, () => Select(demo.code));

            // Keep Back last in the sibling order: it is now the guaranteed
            // top-most hit target, independent of the full-page artwork and
            // picker controls created above.
            FigmaHitButton("Back", .05f, .84f, .22f, .97f, ReturnToCommunityHome);
            return true;
        }

        private RawImage FigmaImage(string name, Texture2D texture, float left, float bottom, float right, float top)
        {
            var imageRoot = Rect(name, panel, new Vector2(left, bottom), new Vector2(right, top));
            var image = imageRoot.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.color = Color.white;
            image.raycastTarget = false;
            return image;
        }

        private void ReturnToCommunityHome()
        {
            Close();
            var pages = FindObjectOfType<CityPagesUI>();
            if (pages) pages.Open("community");
        }

        private void FigmaArtworkSlice(string name, Texture2D texture, Vector2 anchorMin, Vector2 anchorMax, UnityEngine.Rect uvRect)
        {
            var slice = Rect(name, panel, anchorMin, anchorMax);
            var image = slice.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.uvRect = uvRect;
            image.color = Color.white;
            image.raycastTarget = false;
        }

        private Button FigmaHitButton(string name, float left, float bottom, float right, float top, UnityEngine.Events.UnityAction action)
        {
            var hit = Rect(name, panel, new Vector2(left, bottom), new Vector2(right, top));
            var graphic = hit.gameObject.AddComponent<Image>();
            graphic.color = Color.clear;
            var button = hit.gameObject.AddComponent<Button>();
            button.targetGraphic = graphic;
            button.onClick.AddListener(action);
            return button;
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
            guideStep = Alignment.HasDirection ? 3 : Alignment.HasOrigin ? 2 : 1;
            if (BuildGuideLayout()) return;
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

        // The supplied PNGs are intentionally used as the visible controls so
        // the in-game pages exactly follow the exported phone layouts.  Buttons
        // beneath them remain normal Unity controls and keep the AR behaviour.
        private bool BuildGuideLayout()
        {
            string folder = guideStep == 1 ? "步骤一" : guideStep == 2 ? "步骤二" : guideStep == 3 ? "步骤三" : guideStep == 4 ? "步骤四" : "步骤五";
            string card = guideStep == 1 ? "Group 627" : guideStep == 2 ? "Group 626" : guideStep == 3 ? "Group 625" : guideStep == 4 ? "Group 628" : "Group 629";
            var header = Resources.Load<Texture2D>("进入社区共建的Demo了/Group 610");
            var cardTexture = Resources.Load<Texture2D>("进入社区共建的Demo了/" + folder + "/" + card);
            var primary = Resources.Load<Texture2D>("进入社区共建的Demo了/" + folder + "/Group 620");
            var reset = Resources.Load<Texture2D>("进入社区共建的Demo了/" + folder + "/Group 621");
            if (!header || !cardTexture || !primary || !reset) return false;

            foreach (Transform child in panel) child.gameObject.SetActive(false);
            // Screen.safeArea starts below an iPhone notch.  Extend the white
            // header into that inset so no black strip remains above DEMO 01.
            guideHeaderBleed = Rect("Guide header safe-area fill", canvas.transform,
                new Vector2(0, safe.anchorMax.y), Vector2.one);
            guideHeaderBleed.gameObject.AddComponent<Image>().color = Color.white;
            guideHeaderBleed.SetAsFirstSibling();
            FigmaImage("Demo header", header, 0f, .8725f, 1f, 1f);
            // Keep the exported artwork at its native aspect ratio.  The old
            // anchor heights stretched the marker card and both buttons.
            FigmaImage("Guide card", cardTexture, .045f, .700f, .955f, .845f);
            FigmaImage("Primary artwork", primary, .195f, .237f, .805f, .297f);
            FigmaImage("Reset artwork", reset, .291f, .167f, .709f, .222f);

            if (guideStep == 1)
            {
                captureOrigin = FigmaHitButton("Set origin", .195f, .237f, .805f, .297f, SetOrigin);
                FigmaHitButton("Reset alignment", .291f, .167f, .709f, .222f, ResetGuide);
            }
            else if (guideStep == 2)
            {
                captureForward = FigmaHitButton("Align direction", .195f, .237f, .805f, .297f, SetForward);
                FigmaHitButton("Reset alignment", .291f, .167f, .709f, .222f, ResetGuide);
            }
            else if (guideStep == 3)
            {
                confirm = FigmaHitButton("Confirm alignment", .195f, .237f, .805f, .297f, Confirm);
                FigmaHitButton("Reset alignment", .291f, .167f, .709f, .222f, ResetGuide);
            }
            else if (guideStep == 4)
            {
                FigmaHitButton("Add building", .195f, .237f, .805f, .297f, OpenCommunityBackpack);
                FigmaHitButton("Realign", .291f, .167f, .709f, .222f, Realign);
            }
            else
            {
                lockButton = FigmaHitButton("Lock position", .195f, .237f, .805f, .297f, ToggleDraftLock);
                publishButton = FigmaHitButton("Publish building", .291f, .167f, .709f, .222f, PublishDraft);
            }
            // The header artwork contains the arrow but no interaction.  Add
            // its hit target after every other control so it is always on top.
            FigmaHitButton("Back", .05f, .84f, .22f, .97f, ReturnToCommunityHome);
            return true;
        }

        private void ResetGuide()
        {
            Alignment.Invalidate();
            if (CommunityRoot) CommunityRoot.gameObject.SetActive(false);
            ShowAlignment();
        }

        private void ToggleDraftLock()
        {
            if (!Ready) return;
            if (draftPositionLocked) draftPositionLocked = false;
            else if (DraftPositionFree()) draftPositionLocked = true;
            UpdatePublicMode();
        }

        private void OpenCommunityBackpack()
        {
            var pages = FindObjectOfType<CityPagesUI>();
            if (!pages) { ShowBuildingSources(); return; }
            pages.OpenInventoryForCommunity(ChooseCommunityBuilding, () => ShowPublicBrowse());
        }

        private void ChooseCommunityBuilding(BuildingRecord item)
        {
            if (item == null || !CanWrite) { ShowPublicBrowse(); return; }
            string key = item.StableDefinition;
            if (string.IsNullOrEmpty(key) && bridge.Game.Settings.BuildingCatalog && item.Definition < bridge.Game.Settings.BuildingCatalog.Entries.Length)
                key = bridge.Game.Settings.BuildingCatalog.Entries[item.Definition].StableId;
            BeginDraft(new CommunityBuildingData {
                coordinate_version = Place.coordinateVersion, prefab_key = key, color = item.Color,
                scale = buildings.State.place.building_scale, has_generation_seed = item.HasGenerationSeed,
                generation_seed = item.GenerationSeed, generator_version = item.GeneratorVersion
            }, null);
        }

        private void SetOrigin()
        {
            if (!bridge.Placement.TryCommunityGround(CentreViewport(), out var origin))
            { notice.text = "No horizontal plane at the centre. Slowly scan the marker's table or floor, then try again."; return; }
            Alignment.SetOrigin(origin); revision = bridge.Placement.SpaceRevision;
            ApplyPose();
            // A successful action advances to the next supplied guide layout.
            ShowAlignment();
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
            ApplyPose();
            // The confirmation artwork replaces the direction artwork only
            // after a valid forward point has actually been captured.
            ShowAlignment();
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
            if (captureOrigin) captureOrigin.interactable = tracked;
            if (captureForward) captureForward.interactable = tracked && Alignment.HasOrigin;
            if (confirm) confirm.interactable = tracked && Alignment.HasDirection && !Alignment.Confirmed;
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
