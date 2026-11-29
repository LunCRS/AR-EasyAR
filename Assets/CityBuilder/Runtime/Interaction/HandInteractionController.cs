using UnityEngine;

namespace CityBuilder
{
    public sealed class HandInteractionController : MonoBehaviour
    {
        public HandTrackingService Hands;
        public CityGameController Game;
        public CityBuilderSettings Settings;
        public HandColorWheel ColorWheel;
        public Camera InteractionCamera { get; set; }
        public HandGestureState Gesture { get; } = new HandGestureState();
        public int HoverId { get; private set; }
        public string Status { get; private set; } = "Waiting for placement";
        public bool DebugInputBlocked { get; set; }
        public bool AwaitingOpenHand => mustOpenHand;
        public int DebugConfirmFrames => confirmFrames;
        public string DebugPickMode { get; private set; } = "尚未检测";
        public float DebugPickDistance { get; private set; } = -1;
        private long processed = -1;
        private int confirmTarget, confirmFrames;
        private float lastSeen = -100f;
        private bool mustOpenHand = true, lastPinching;
        private BuildingView highlighted;

        private void LateUpdate()
        {
            ProcessInput();
            UpdateHighlight();
        }

        private void ProcessInput()
        {
            if (DebugInputBlocked) { Status = "调试面板保护中：建筑交互暂停"; return; }
            if (!Game.InteractionEnabled || !InteractionCamera || Game.Model == null)
            { CancelAll(); Status = Game.Ready ? "城市正在逐层展开" : "Waiting for spatial placement / tracking"; return; }
            if (!Hands.Valid)
            {
                ColorWheel.MissingPointer(); HoverId = 0; confirmTarget = confirmFrames = 0;
                if (Time.unscaledTime - lastSeen > Settings.LostHandGrace)
                { CancelAll(); Status = "No hand: interaction cancelled"; }
                return;
            }
            bool fresh = Hands.Sequence != processed;
            if (fresh)
            {
                processed = Hands.Sequence;
                if (!Gesture.Feed(Hands.Landmarks, Hands.ScreenPoints, Hands.LastResultTime, Settings))
                { CancelAll(); Status = "Invalid palm scale"; return; }
                lastSeen = Time.unscaledTime;
            }
            if (mustOpenHand)
            {
                if (Gesture.Ratio <= Settings.PinchRelease) { Status = "Open hand to arm interaction"; return; }
                mustOpenHand = false;
            }
            bool dragging = Game.Model.DraggingId != 0;
            if (ColorWheel.IsOpen)
            {
                if (Gesture.Pinching) { ColorWheel.Cancel(); mustOpenHand = true; }
                else ColorWheel.Feed(Gesture.Index, Gesture.Pointing, 0);
                confirmTarget = confirmFrames = 0; HoverId = 0; lastPinching = false;
                Status = "Color selection"; return;
            }
            if (!dragging && Gesture.Pointing)
            {
                var target = FindTarget(Gesture.Index);
                HoverId = target ? target.Id : 0;
                ColorWheel.Feed(Gesture.Index, true, HoverId);
                confirmTarget = confirmFrames = 0; lastPinching = false;
                Status = $"指向建筑 {Settings.ColorOpenDelay:0.##} 秒唤出色环"; return;
            }
            ColorWheel.Feed(Gesture.Index, false, 0);
            Vector2 point = dragging ? Gesture.Pinch : Gesture.RawPinch;
            Ray ray = InteractionCamera.ScreenPointToRay(point);
            if (!dragging)
            {
                var target = FindTarget(point); HoverId = target ? target.Id : 0;
                if (fresh)
                {
                    if (Gesture.Ratio < Settings.PinchStart && HoverId != 0)
                    {
                        if (confirmTarget == HoverId) confirmFrames++; else { confirmTarget = HoverId; confirmFrames = 1; }
                    }
                    else { confirmTarget = confirmFrames = 0; }
                    // Retain test2: a held pinch can acquire an object after moving onto it.
                    if (Gesture.Pinching && confirmFrames >= Mathf.Max(1, Settings.ConfirmFrames) && Game.BeginDrag(target, ray, InteractionCamera))
                    { dragging = true; confirmTarget = confirmFrames = 0; }
                }
            }
            if (dragging)
            {
                if (lastPinching && !Gesture.Pinching) Game.ReleaseDrag(point);
                else if (Gesture.Pinching) Game.Drag(ray, point);
            }
            lastPinching = Gesture.Pinching;
            Status = Game.Model.DraggingId != 0 ? "Dragging: release to commit" : "Pinch a building to collect / move";
        }
        private void UpdateHighlight()
        {
            bool grabbing = Game && Game.Model != null && Game.Model.DraggingId != 0;
            var next = Game && Game.InteractionEnabled && InteractionCamera ?
                Game.View(grabbing ? Game.Model.DraggingId : (Hands.Valid ? HoverId : 0)) : null;
            if (highlighted != next)
            {
                if (highlighted) highlighted.SetHighlight(null);
                highlighted = next;
            }
            if (highlighted) highlighted.SetHighlight(grabbing ? new Color(1f, .92f, 0) : new Color(0, .65f, 1f));
        }
        private BuildingView FindTarget(Vector2 point)
        {
            DebugPickMode = "无可交互建筑"; DebugPickDistance = -1;
            if (!InteractionCamera.pixelRect.Contains(point)) { DebugPickMode = "目标点超出相机画面"; return null; }
            Physics.SyncTransforms();
            Ray ray = InteractionCamera.ScreenPointToRay(point);
            BuildingView selected = null; float nearest = float.PositiveInfinity;
            foreach (var hit in Physics.RaycastAll(ray, Settings.RayDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                var view = hit.collider.GetComponentInParent<BuildingView>();
                if (!view || !view.CanInteract || hit.distance >= nearest) continue;
                selected = view; nearest = hit.distance;
            }
            if (selected) { DebugPickMode = "射线直接命中"; DebugPickDistance = nearest; return selected; }
            float perpendicular = float.PositiveInfinity, depth = float.PositiveInfinity;
            foreach (var hit in Physics.SphereCastAll(ray, Settings.GrabRadius, Settings.RayDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                var view = hit.collider.GetComponentInParent<BuildingView>();
                if (!view || !view.CanInteract) continue;
                Vector3 offset = hit.collider.bounds.center - ray.origin;
                float along = Vector3.Dot(offset, ray.direction);
                if (along < 0) continue;
                float distance = Vector3.Cross(offset, ray.direction).magnitude;
                if (distance > perpendicular + .0001f || (Mathf.Abs(distance - perpendicular) < .0001f && along >= depth)) continue;
                perpendicular = distance; depth = along; selected = view;
            }
            if (selected) { DebugPickMode = "球形容差命中"; DebugPickDistance = depth; }
            return selected;
        }
        public void CancelAll()
        {
            if (highlighted) highlighted.SetHighlight(null);
            highlighted = null;
            if (Game) Game.CancelDrag();
            if (ColorWheel) ColorWheel.Cancel();
            Gesture.Reset(); HoverId = confirmTarget = confirmFrames = 0;
            mustOpenHand = true; lastPinching = false; processed = -1;
        }
        private void OnApplicationPause(bool value) { if (value) CancelAll(); }
        private void OnDisable() => CancelAll();
    }
}
