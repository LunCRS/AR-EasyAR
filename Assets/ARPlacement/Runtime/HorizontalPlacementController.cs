using easyar;
using UnityEngine;
using UnityEngine.UI;
using Image = UnityEngine.UI.Image;

namespace ARPlacement
{
    /// <summary>Session-local placement. A horizontal hit is not an SDK anchor.</summary>
    public sealed class HorizontalPlacementController : MonoBehaviour
    {
        [Header("Scene references")]
        public ARSession Session;
        public Transform ContentRoot;
        public Transform Square;
        public Renderer SquareRenderer;
        public Button PlaceButton;
        public Text ButtonLabel;
        public Text StatusTitle;
        public Text StatusDetail;
        public Text Diagnostics;
        public Image Reticle;

        [Header("Metres / seconds")]
        [Min(0.05f)] public float SquareSize = 0.30f;
        [Min(0.1f)] public float MinimumDistance = 0.10f;
        public float MaximumDistance = 4f;
        public float StableDuration = 0.10f;
        [Min(0.7f)] public float StablePlaneRetention = 0.70f;
        [Min(0.05f)] public float PlaneQueryInterval = 0.10f;
        public float MaximumHitAge = 0.15f;
        public float PreviewHideDelay = 0.15f;
        public float LayerChangeThreshold = 0.08f;
        public float PositionSmoothing = 18f;

        public bool IsPlaced { get; private set; }
        public bool CollectionMode { get; set; }
        public bool CommunityMode { get; set; }
        public int SpaceRevision { get; private set; }
        public const float CollectionMinimumDistance = .5f;
        public const float CollectionMaximumDistance = 1f;
        public Camera CollectionCamera => Session && Session.Assembly != null && Session.Assembly.Camera
            ? Session.Assembly.Camera : (arCamera ? arCamera : Camera.main);
        public bool TrackingReady => !suspended && source && Session && Session.Assembly != null &&
            Session.Assembly.Camera && Session.TrackingStatus.OnSome &&
            Session.TrackingStatus.Value != MotionTrackingStatus.NotTracking && DebugFrameAge >= 0 && DebugFrameAge < .5f;
        public bool TryCollectionGround(Vector2 viewport, out Vector3 localPoint)
        {
            localPoint = default;
            if (!TrackingReady || !ContentRoot) return false;
            var camera = CollectionCamera;
            float nearest = float.PositiveInfinity;
            foreach (var point in source.HitTestAgainstHorizontalPlane(viewport))
            {
                if (!IsFinite(point)) continue;
                Vector3 world = ContentRoot.TransformPoint(point);
                float distance = Vector3.Distance(camera.transform.position,world);
                if (!IsFinite(world) || world.y > camera.transform.position.y - .15f ||
                    distance < CollectionMinimumDistance || distance > CollectionMaximumDistance ||
                    Vector3.Dot(world - camera.transform.position, camera.transform.forward) <= 0) continue;
                if (distance >= nearest) continue;
                nearest = distance; localPoint = point;
            }
            return !float.IsPositiveInfinity(nearest);
        }

        public bool TryCommunityGround(Vector2 viewport, out Vector3 localPoint)
        {
            localPoint = default;
            if (!TrackingReady || !ContentRoot || !CollectionCamera) return false;
            float nearest = float.PositiveInfinity;
            foreach (var point in source.HitTestAgainstHorizontalPlane(viewport))
            {
                if (!IsFinite(point)) continue;
                Vector3 world = ContentRoot.TransformPoint(point);
                float distance = Vector3.Distance(CollectionCamera.transform.position, world);
                if (!IsFinite(world) || distance < MinimumDistance || distance > MaximumDistance ||
                    Vector3.Dot(world - CollectionCamera.transform.position, CollectionCamera.transform.forward) <= 0) continue;
                if (distance < nearest) { nearest = distance; localPoint = point; }
            }
            return !float.IsPositiveInfinity(nearest);
        }

        /// <summary>
        /// Returns a camera-relative position when EasyAR has not produced a horizontal
        /// hit yet. The result is still expressed in ContentRoot session coordinates,
        /// so it remains locked to the same EasyAR map as normal placement.
        /// </summary>
        public Vector3 CollectionDepthFallback(int index)
        {
            Camera camera = CollectionCamera;
            if (!camera) return ConstrainCollectionPoint(new Vector3((index & 1) == 0 ? -.24f : .24f, -.25f, .85f));

            // Use rays in the lower view so estimated objects remain visible even
            // when the phone points down. Distance is radial metres, not just Z:
            // the previous 1.15m vertical drop could exceed the depth limit by itself.
            float x = (index & 1) == 0 ? .28f : .72f;
            float y = (index & 2) == 0 ? .34f : .51f;
            float distance = (index & 1) == 0 ? .75f : .90f;
            Vector3 direction = camera.ViewportPointToRay(new Vector3(x, y, 0)).direction.normalized;
            Vector3 world = camera.transform.position + direction * distance;
            return ConstrainCollectionPoint(ContentRoot ? ContentRoot.InverseTransformPoint(world) : world);
        }

        public bool IsCollectionPointNearby(Vector3 localPoint)
        {
            if (!IsFinite(localPoint)) return false;
            Vector3 world = ContentRoot ? ContentRoot.TransformPoint(localPoint) : localPoint;
            Camera camera = CollectionCamera;
            Vector3 offset = world - (camera ? camera.transform.position : (ContentRoot ? ContentRoot.position : Vector3.zero));
            return IsFinite(offset) && offset.magnitude >= CollectionMinimumDistance - .0001f &&
                offset.magnitude <= CollectionMaximumDistance + .0001f &&
                (!camera || Vector3.Dot(offset, camera.transform.forward) > 0);
        }

        public Vector3 ConstrainCollectionPoint(Vector3 localPoint)
        {
            Camera camera = CollectionCamera;
            Vector3 origin = camera ? camera.transform.position : (ContentRoot ? ContentRoot.position : Vector3.zero);
            Vector3 forward = camera ? camera.transform.forward : (ContentRoot ? ContentRoot.forward : Vector3.forward);
            Vector3 world = ContentRoot ? ContentRoot.TransformPoint(localPoint) : localPoint;
            Vector3 offset = world - origin;
            if (!IsFinite(offset) || offset.sqrMagnitude < .0001f || Vector3.Dot(offset, forward) <= 0)
                offset = forward * .95f;
            world = origin + offset.normalized * Mathf.Clamp(offset.magnitude,
                CollectionMinimumDistance + .01f, CollectionMaximumDistance - .05f);
            return ContentRoot ? ContentRoot.InverseTransformPoint(world) : world;
        }

        public float CollectionPointDistance(Vector3 a, Vector3 b)
        {
            return ContentRoot ? Vector3.Distance(ContentRoot.TransformPoint(a), ContentRoot.TransformPoint(b)) : Vector3.Distance(a, b);
        }
        public event System.Action<double> PlacementLocked;
        public event System.Action PlacementUnlocked;
        public bool CanPlace { get; private set; }
        public PlacementDebugState DebugState { get; } = new PlacementDebugState();
        public float DebugFrameAge => lastFrameTime < 0 ? -1 : Time.unscaledTime - lastFrameTime;
        public float DebugStableSeconds => preview.StableSeconds;
        public float DebugRetentionRemaining => IsPlaced ? 0 : Mathf.Max(0, preview.ValidUntil - Time.unscaledTime);
        public string DebugDeviceQuality => EasyARController.IsReady ? MotionTrackerFrameSource.DeviceQualityLevel.ToString() : "--";

        private static readonly Vector2 Centre = new Vector2(0.5f, 0.5f);
        private static readonly Vector2[] ScreenSamples = CreateScreenSamples();
        private static readonly Color PreviewColour = new Color(0.10f, 0.87f, 0.75f, 0.28f);
        private static readonly Color LockedColour = new Color(0.18f, 0.64f, 1f, 0.60f);
        private static readonly Color WaitingColour = new Color(1f, 0.74f, 0.28f, 1f);
        private static readonly int ColourId = Shader.PropertyToID("_Color");

        private MotionTrackerFrameSource source;
        private ARAssembly placementAssembly;
        private ARAssembly observedAssembly;
        private MaterialPropertyBlock properties;
        private readonly PlacementPreviewState preview = new PlacementPreviewState();
        private float lastFrameTime = -100f;
        private float nextDiagnostics;
        private float nextPlaneQuery;
        private float hitDistance;
        private bool suspended;
        private bool sessionChanged;
        private string deviceError;
        private Camera arCamera;

        private void Awake()
        {
            properties = new MaterialPropertyBlock();
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            SetVisible(false);
            if (Square) Square.localScale = Vector3.one * SquareSize;
            SetButton(false);
        }

        private void OnEnable()
        {
            if (Session)
            {
                Session.PostSessionUpdate += OnSessionUpdate;
                Session.InputFrameUpdate += OnInputFrame;
                Session.StateChanged += OnSessionStateChanged;
                BindSource(Session.GetComponentInChildren<MotionTrackerFrameSource>(true));
            }
            if (PlaceButton) PlaceButton.onClick.AddListener(TogglePlacement);
        }

        private void OnDisable()
        {
            DebugState.SetReason(PlacementDebugReason.Disabled);
            if (Session)
            {
                Session.PostSessionUpdate -= OnSessionUpdate;
                Session.InputFrameUpdate -= OnInputFrame;
                Session.StateChanged -= OnSessionStateChanged;
            }
            BindSource(null);
            if (PlaceButton) PlaceButton.onClick.RemoveListener(TogglePlacement);
            InvalidatePreview();
            SetVisible(false);
        }

        private void OnApplicationPause(bool paused)
        {
            DebugState.SetReason(paused ? PlacementDebugReason.Paused : PlacementDebugReason.NoRecentFrame);
            suspended = paused;
            lastFrameTime = -100f;
            InvalidatePreview();
            SetVisible(false);
        }

        private void OnInputFrame(InputFrame frame) => lastFrameTime = Time.unscaledTime;

        private void OnSessionStateChanged(ARSession.SessionState state)
        {
            if (state == ARSession.SessionState.None || state == ARSession.SessionState.Broken ||
                state == ARSession.SessionState.Paused)
            {
                DebugState.SetReason(state == ARSession.SessionState.Paused ? PlacementDebugReason.Paused :
                    state == ARSession.SessionState.Broken ? PlacementDebugReason.CameraUnavailable : PlacementDebugReason.WaitingForAssembly);
                InvalidatePreview();
                SetVisible(false);
            }
        }

        private void OnDeviceOpened(bool success, PermissionStatus permission, string message)
        {
            deviceError = success ? null : "相机无法启动，请检查相机权限和设备支持情况。";
            DebugState.DeviceOpenResult = $"success={success}, permission={permission}, {message}";
        }

        private void BindSource(MotionTrackerFrameSource next)
        {
            if (source == next) return;
            if (source)
            {
                source.DeviceOpened -= OnDeviceOpened;
                source.DeviceClosed -= OnDeviceClosed;
            }
            source = next;
            if (source)
            {
                source.DeviceOpened += OnDeviceOpened;
                source.DeviceClosed += OnDeviceClosed;
            }
        }

        private void OnDeviceClosed()
        {
            SpaceRevision++;
            DebugState.SetReason(PlacementDebugReason.NoRecentFrame);
            // Closing/reopening the native tracker creates a different map, even if
            // ARSession keeps the same assembly. Old coordinates are no longer valid.
            sessionChanged |= IsPlaced;
            if (IsPlaced) PlacementUnlocked?.Invoke();
            IsPlaced = false;
            placementAssembly = null;
            observedAssembly = null;
            lastFrameTime = -100f;
            InvalidatePreview();
            SetVisible(false);
        }

        private void Update()
        {
            // PostSessionUpdate can stop arriving when the camera is paused or broken.
            if (!Session || !EasyARController.IsReady)
            {
                DebugState.SetReason(PlacementDebugReason.WaitingForSdk);
                InvalidatePreview();
                SetVisible(false);
                SetStatus("等待 AR 初始化", Application.isEditor
                    ? "空间跟踪请在 Android 真机测试；编辑器无法代替手机传感器。"
                    : "若长时间未启动，请检查 License 与 Android 包名是否匹配。");
            }
            else if (Session.State == ARSession.SessionState.Broken)
            {
                DebugState.SetReason(PlacementDebugReason.CameraUnavailable);
                InvalidatePreview();
                SetVisible(false);
                SetStatus("空间跟踪未能启动", deviceError ?? "请检查相机权限、设备支持及 EasyAR 授权。返回应用后可重试。");
            }
            else if (suspended || Session.State == ARSession.SessionState.Paused ||
                     Time.unscaledTime - lastFrameTime > 0.5f)
            {
                DebugState.SetReason(suspended || Session.State == ARSession.SessionState.Paused ? PlacementDebugReason.Paused : PlacementDebugReason.NoRecentFrame);
                InvalidatePreview();
                SetVisible(false);
                SetStatus(IsPlaced ? "等待恢复定位" : "正在启动相机", IsPlaced
                    ? "已保留放置位置，请回到刚才扫描的区域，缓慢移动手机。"
                    : "允许相机访问后，缓慢平移手机，扫描有纹理的地面或桌面。");
            }
            else if (!IsPlaced && Session.Assembly != null && Session.Assembly == observedAssembly &&
                     Session.TrackingStatus.OnSome && Session.TrackingStatus.Value != MotionTrackingStatus.NotTracking)
            {
                // Expiry must update between SDK queries, including on slow devices.
                RefreshUnplacedPreview(Time.unscaledTime);
            }

            if (Time.unscaledTime >= nextDiagnostics)
            {
                nextDiagnostics = Time.unscaledTime + 0.25f;
                var quality = EasyARController.IsReady ? MotionTrackerFrameSource.DeviceQualityLevel.ToString() : "--";
                var tracking = Session && Session.TrackingStatus.OnSome ? Session.TrackingStatus.Value.ToString() : "--";
                if (Diagnostics) Diagnostics.text = $"EasyAR 自有 SLAM  ·  设备 {quality}\n跟踪 {tracking}  ·  {(IsPlaced ? "已固定" : CanPlace ? $"距离 {hitDistance:0.00} m" : "扫描中")}  ·  边长 {SquareSize:0.00} m";
            }
        }

        private void OnSessionUpdate()
        {
            if (suspended || !Session || Session.Assembly == null ||
                Time.unscaledTime - lastFrameTime > 0.5f)
            {
                DebugState.SetReason(suspended ? PlacementDebugReason.Paused :
                    !Session || Session.Assembly == null ? PlacementDebugReason.WaitingForAssembly : PlacementDebugReason.NoRecentFrame);
                InvalidatePreview();
                SetVisible(false);
                return;
            }

            var currentSource = Session.Assembly.FrameSource as MotionTrackerFrameSource;
            if (!currentSource)
            {
                DebugState.SetReason(PlacementDebugReason.UnsupportedSource);
                InvalidatePreview();
                SetVisible(false);
                SetStatus("当前跟踪源不支持此测试", "此场景需要 EasyAR 自有运动跟踪和平面检测。");
                return;
            }
            if (source != currentSource)
            {
                OnDeviceClosed();
                BindSource(currentSource);
            }

            arCamera = Session.Assembly.Camera;
            if (!arCamera || !Session.Origin || !ContentRoot || !Square)
            {
                DebugState.SetReason(PlacementDebugReason.MissingReferences);
                InvalidatePreview();
                SetVisible(false);
                return;
            }
            // A new assembly means a new coordinate frame. Never reuse an old pose silently.
            if (IsPlaced && placementAssembly != Session.Assembly)
            {
                DebugState.SetReason(PlacementDebugReason.WaitingForAssembly);
                IsPlaced = false;
                PlacementUnlocked?.Invoke();
                sessionChanged = true;
                InvalidatePreview();
            }
            if (observedAssembly != Session.Assembly || ContentRoot.parent != Session.Origin.transform)
            {
                SpaceRevision++;
                InvalidatePreview();
                observedAssembly = Session.Assembly;
            }
            if (ContentRoot.parent != Session.Origin.transform)
                ContentRoot.SetParent(Session.Origin.transform, false);

            var tracking = Session.TrackingStatus;
            if (tracking.OnNone || tracking.Value == MotionTrackingStatus.NotTracking)
            {
                DebugState.SetReason(PlacementDebugReason.NotTracking);
                InvalidatePreview();
                SetVisible(false);
                SetStatus(IsPlaced ? "正在恢复原位置" : "请缓慢移动手机", IsPlaced
                    ? "位置已保留。请回到已扫描区域，等待重新定位。"
                    : "向下观察有纹理的地面或桌面，并缓慢左右平移。");
                return;
            }
            if (IsPlaced)
            {
                DebugState.SetReason(PlacementDebugReason.Locked);
                CanPlace = false;
                SetVisible(true);
                SetButton(true);
                SetStatus(tracking.Value == MotionTrackingStatus.Limited ? "已固定 · 跟踪受限" : "已固定在空间中",
                    tracking.Value == MotionTrackingStatus.Limited ? "请缓慢移动，并观察已扫描的环境以改善定位。" : "可以绕行观察，或移开镜头后再返回。位置仅保留在本次运行中。");
                return;
            }
            if (tracking.Value != MotionTrackingStatus.Tracking)
            {
                DebugState.SetReason(PlacementDebugReason.Limited);
                preview.Miss();
                RefreshUnplacedPreview(Time.unscaledTime);
                return;
            }

            var now = Time.unscaledTime;
            if (now < nextPlaneQuery)
            {
                RefreshUnplacedPreview(now);
                return;
            }
            nextPlaneQuery = now + Mathf.Max(.05f, PlaneQueryInterval);
            if (!TryGetHit(out var point))
            {
                if (preview.Miss()) DebugState.RecordReset("命中中断：本次全屏查询无有效候选");
                RefreshUnplacedPreview(now);
                return;
            }

            var direction = ContentRoot.InverseTransformDirection(arCamera.transform.forward);
            direction.y = 0f;
            var rotation = direction.sqrMagnitude > .001f ? Quaternion.LookRotation(direction.normalized, Vector3.up) : preview.CandidateRotation;
            var reset = preview.ObserveHit(point, rotation, now, StableDuration, MaximumHitAge,
                LayerChangeThreshold, PositionSmoothing, StablePlaneRetention);
            if (reset != null) DebugState.RecordReset(reset);
            DebugState.ObserveJump(preview.PositionJump, preview.HeightJump);
            RefreshUnplacedPreview(now);
        }

        private void RefreshUnplacedPreview(float now)
        {
            if (!Square || !ContentRoot || !arCamera) return;
            CanPlace = preview.CanLock(now);
            bool visible = preview.TryGetPose(now, PreviewHideDelay, out var position, out var rotation);
            if (visible)
            {
                Square.localPosition = position;
                Square.localRotation = rotation;
                hitDistance = Vector3.Distance(arCamera.transform.position, ContentRoot.TransformPoint(position));
            }
            SetColour(PreviewColour);
            SetVisible(visible);
            SetButton(CanPlace);
            if (CanPlace)
            {
                bool retaining = !preview.CandidateStable || now - preview.LastHitAt > MaximumHitAge;
                DebugState.SetReason(retaining ? PlacementDebugReason.Retaining : PlacementDebugReason.Ready);
                SetStatus(retaining ? "保留已确认的平面" : "已找到水平面", retaining
                    ? $"仍可固定当前显示的位置（剩余 {Mathf.Max(0, preview.ValidUntil - now):0.0} 秒）。"
                    : "优先显示最靠近画面中心的位置，点击下方按钮固定。");
            }
            else if (Session.TrackingStatus.OnSome && Session.TrackingStatus.Value == MotionTrackingStatus.Limited)
            {
                DebugState.SetReason(PlacementDebugReason.Limited);
                SetStatus("跟踪受限", "请靠近有纹理的静止区域，改善光照并缓慢平移手机。");
            }
            else if (preview.HasCandidate && now - preview.LastHitAt <= PreviewHideDelay && preview.StableSince >= 0)
            {
                DebugState.SetReason(PlacementDebugReason.Stabilizing);
                SetStatus("正在确认平面", "保持缓慢移动，等待预览稳定。");
            }
            else
            {
                DebugState.SetReason(DebugState.RawHits == 0 ? PlacementDebugReason.NoPlaneHits : PlacementDebugReason.AllHitsRejected);
                SetStatus(sessionChanged ? "会话已重建，请重新放置" : "寻找水平面", "稍向下观察地面或桌面，并缓慢移动；平面无需位于画面中心。");
            }
        }

        private bool TryGetHit(out Vector3 bestPoint)
        {
            bestPoint = default;
            var bestScore = float.PositiveInfinity;
            var bestDistance = float.PositiveInfinity;
            var bestViewport = Vector2.zero;
            var started = Time.realtimeSinceStartupAsDouble;
            DebugState.BeginQuery(Time.unscaledTime);
            // EasyAR exposes ray hit tests, not a list of detected planes. Sample the
            // visible image, then rank the returned positions by actual screen distance.
            foreach (var sample in ScreenSamples)
            {
                DebugState.ObserveRay();
                foreach (var point in source.HitTestAgainstHorizontalPlane(sample))
                {
                    if (!IsFinite(point)) { DebugState.ObserveRaw(float.NaN); DebugState.Invalid++; continue; }
                    var world = ContentRoot.TransformPoint(point);
                    var distance = Vector3.Distance(world, arCamera.transform.position);
                    DebugState.ObserveRaw(distance);
                    var viewport = arCamera.WorldToViewportPoint(world);
                    if (!IsFinite(world) || !IsFinite(viewport)) { DebugState.Invalid++; continue; }
                    if (viewport.z <= 0f) { DebugState.Behind++; continue; }
                    if (distance < MinimumDistance) { DebugState.TooNear++; continue; }
                    if (distance > MaximumDistance) { DebugState.TooFar++; continue; }
                    if (viewport.x < 0 || viewport.x > 1 || viewport.y < 0 || viewport.y > 1)
                    { DebugState.OffScreen++; continue; }
                    DebugState.Accept();
                    var screenOffset = Vector2.Scale(new Vector2(viewport.x, viewport.y) - Centre,
                        new Vector2(arCamera.pixelWidth, arCamera.pixelHeight));
                    var score = screenOffset.sqrMagnitude;
                    if (score > bestScore || score == bestScore && distance >= bestDistance) continue;
                    bestScore = score;
                    bestPoint = point;
                    bestDistance = distance;
                    bestViewport = new Vector2(viewport.x, viewport.y);
                }
            }
            bool success = !float.IsPositiveInfinity(bestScore);
            DebugState.SelectedViewport = bestViewport;
            DebugState.QueryMilliseconds = (float)((Time.realtimeSinceStartupAsDouble - started) * 1000);
            DebugState.EndQuery(success, bestPoint, success ? bestDistance : 0, Time.unscaledTime);
            return success;
        }

        private static Vector2[] CreateScreenSamples()
        {
            var samples = new Vector2[25];
            samples[0] = Centre;
            int index = 1;
            for (int y = 0; y < 5; y++)
                for (int x = 0; x < 5; x++)
                {
                    if (x == 2 && y == 2) continue;
                    samples[index++] = new Vector2(.05f + x * .225f, .05f + y * .225f);
                }
            return samples;
        }

        public void TogglePlacement()
        {
            if (CommunityMode) return;
            if (IsPlaced)
            {
                DebugState.RecordAttempt("手动重新放置：解除当前锁定");
                DebugState.SetReason(PlacementDebugReason.Starting);
                IsPlaced = false;
                PlacementUnlocked?.Invoke();
                sessionChanged = false;
                placementAssembly = null;
                InvalidatePreview();
                SetVisible(false);
                return;
            }
            if (!preview.CanLock(Time.unscaledTime) || suspended || !Session || Session.Assembly != observedAssembly ||
                Session.State != ARSession.SessionState.Running || Session.TrackingStatus.OnNone ||
                Session.TrackingStatus.Value == MotionTrackingStatus.NotTracking ||
                Time.unscaledTime - lastFrameTime > 0.5f)
            {
                DebugState.RecordAttempt("放置未执行：" + (!preview.CanLock(Time.unscaledTime) ? "尚未稳定或已确认平面的保留期已过" : suspended ? "应用暂停" :
                    !Session ? "会话不存在" : Session.Assembly != observedAssembly ? "空间坐标已改变" :
                    Session.State != ARSession.SessionState.Running ? "会话未运行" :
                    Session.TrackingStatus.OnNone || Session.TrackingStatus.Value == MotionTrackingStatus.NotTracking ? "空间跟踪已丢失" :
                    "超过 0.5 秒没有相机帧"));
                return;
            }

            // Keep exactly the visible, smoothed pose. Do not hit-test again on click.
            IsPlaced = true;
            DebugState.RecordAttempt("固定成功：使用当前可见预览的位置");
            DebugState.SetReason(PlacementDebugReason.Locked);
            PlacementLocked?.Invoke(Time.realtimeSinceStartupAsDouble);
            CanPlace = false;
            placementAssembly = Session.Assembly;
            SetColour(LockedColour);
            SetButton(true);
            SetStatus("已固定在空间中", "可以绕行观察，或移开镜头后再返回。位置仅保留在本次运行中。");
        }

        private static bool IsFinite(Vector3 value) =>
            !float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z) &&
            !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z);

        private void InvalidatePreview()
        {
            if (preview.HasCandidate) DebugState.RecordReset("预览失效：" + DebugState.ReasonText);
            CanPlace = false;
            preview.Clear();
            nextPlaneQuery = 0;
            SetButton(IsPlaced);
        }

        private void SetVisible(bool visible)
        {
            if (CollectionMode || CommunityMode) visible = false;
            if (SquareRenderer) SquareRenderer.enabled = visible;
        }

        private void SetColour(Color colour)
        {
            if (!SquareRenderer) return;
            SquareRenderer.GetPropertyBlock(properties);
            properties.SetColor(ColourId, colour);
            SquareRenderer.SetPropertyBlock(properties);
        }

        private void SetButton(bool enabled)
        {
            if (PlaceButton) PlaceButton.interactable = enabled;
            if (ButtonLabel) ButtonLabel.text = IsPlaced ? "重新放置" : "固定当前位置";
            if (Reticle) Reticle.color = IsPlaced ? LockedColour : CanPlace ? new Color(0.1f, 0.95f, 0.75f) : WaitingColour;
        }

        private void SetStatus(string title, string detail)
        {
            if (StatusTitle && StatusTitle.text != title) StatusTitle.text = title;
            if (StatusDetail && StatusDetail.text != detail) StatusDetail.text = detail;
        }
    }
}
