using UnityEngine;

namespace ARPlacement
{
    public enum PlacementDebugReason
    {
        Starting, WaitingForSdk, WaitingForAssembly, CameraUnavailable, Paused, NoRecentFrame,
        MissingReferences, UnsupportedSource, NotTracking, Limited, NoPlaneHits, AllHitsRejected,
        Stabilizing, Ready, Locked, Disabled, Retaining
    }

    // Observes existing tests; never changes hit selection or stability rules.
    public sealed class PlacementDebugState
    {
        public PlacementDebugReason Reason { get; private set; }
        public int Queries { get; private set; }
        public int SuccessfulQueries { get; private set; }
        public int RawHits { get; private set; }
        public int AcceptedHits { get; private set; }
        public int Invalid, Behind, TooNear, TooFar, OffScreen;
        public int TotalInvalid, TotalBehind, TotalNear, TotalFar, TotalOffScreen;
        public int Rays { get; private set; }
        public float QueryMilliseconds { get; set; }
        public Vector2 SelectedViewport { get; set; }
        public int StableResets { get; private set; }
        public string LastReset { get; private set; } = "尚未重置";
        public string LastAttempt { get; private set; } = "尚未点击放置";
        public float LastQueryAt { get; private set; } = -1;
        public float LastAcceptedAt { get; private set; } = -1;
        public float NearestRawDistance { get; private set; } = float.PositiveInfinity;
        public float SelectedDistance { get; private set; }
        public Vector3 SelectedPoint { get; private set; }
        public float PositionJump { get; private set; }
        public float HeightJump { get; private set; }
        public string DeviceOpenResult { get; set; } = "尚未收到设备打开回调";
        public float SuccessRate => Queries == 0 ? 0 : SuccessfulQueries / (float)Queries;

        public void SetReason(PlacementDebugReason reason) => Reason = reason;
        public void BeginQuery(float now)
        {
            Queries++; LastQueryAt = now; RawHits = AcceptedHits = Rays = 0;
            Invalid = Behind = TooNear = TooFar = OffScreen = 0;
            NearestRawDistance = float.PositiveInfinity;
        }
        public void ObserveRay() => Rays++;
        public void ObserveRaw(float distance)
        {
            RawHits++;
            if (!float.IsNaN(distance) && !float.IsInfinity(distance)) NearestRawDistance = Mathf.Min(NearestRawDistance, distance);
        }
        public void Accept() => AcceptedHits++;
        public void EndQuery(bool success, Vector3 point, float distance, float now)
        {
            TotalInvalid += Invalid; TotalBehind += Behind; TotalNear += TooNear;
            TotalFar += TooFar; TotalOffScreen += OffScreen;
            if (success)
            {
                SuccessfulQueries++; SelectedPoint = point; SelectedDistance = distance; LastAcceptedAt = now;
            }
            else Reason = RawHits == 0 ? PlacementDebugReason.NoPlaneHits : PlacementDebugReason.AllHitsRejected;
        }
        public void ObserveJump(float position, float height) { PositionJump = position; HeightJump = height; }
        public void RecordReset(string reason) { StableResets++; LastReset = reason; }
        public void RecordAttempt(string detail) => LastAttempt = detail;
        public void ResetCounters()
        {
            Queries = SuccessfulQueries = StableResets = 0;
            TotalInvalid = TotalBehind = TotalNear = TotalFar = TotalOffScreen = 0;
            LastReset = "统计已清零";
        }
        public string ReasonText
        {
            get
            {
                switch (Reason)
                {
                    case PlacementDebugReason.WaitingForSdk: return "EasyAR 尚未初始化";
                    case PlacementDebugReason.WaitingForAssembly: return "等待会话与相机装配";
                    case PlacementDebugReason.CameraUnavailable: return "相机/会话启动失败";
                    case PlacementDebugReason.Paused: return "应用或会话已暂停";
                    case PlacementDebugReason.NoRecentFrame: return "超过 0.5 秒没有新相机帧";
                    case PlacementDebugReason.MissingReferences: return "场景相机、原点或内容引用缺失";
                    case PlacementDebugReason.UnsupportedSource: return "当前输入源不支持 EasyAR 水平面测试";
                    case PlacementDebugReason.NotTracking: return "空间跟踪尚未建立或已经丢失";
                    case PlacementDebugReason.Limited: return "跟踪受限，等待恢复或已确认平面的短暂保留";
                    case PlacementDebugReason.NoPlaneHits: return "SDK 未返回屏幕采样范围内的水平面命中";
                    case PlacementDebugReason.AllHitsRejected: return "SDK 返回了点，但全部被应用过滤";
                    case PlacementDebugReason.Stabilizing: return "已有有效命中，正在累计稳定时间";
                    case PlacementDebugReason.Ready: return "条件满足，可以固定当前位置";
                    case PlacementDebugReason.Retaining: return "保留已稳定的平面，短暂失去命中仍可固定";
                    case PlacementDebugReason.Locked: return "位置已固定，不再持续查询平面";
                    case PlacementDebugReason.Disabled: return "放置控制器已停用";
                    default: return "等待首次更新";
                }
            }
        }
    }
}
