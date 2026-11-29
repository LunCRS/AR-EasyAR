using UnityEngine;

namespace ARPlacement
{
    // The candidate can change while the last confirmed pose remains available to lock.
    public sealed class PlacementPreviewState
    {
        public bool HasCandidate { get; private set; }
        public bool CandidateStable { get; private set; }
        public Vector3 PreviousHit { get; private set; }
        public Vector3 CandidatePosition { get; private set; }
        public Quaternion CandidateRotation { get; private set; } = Quaternion.identity;
        public float LastHitAt { get; private set; } = -100f;
        public float StableSince { get; private set; } = -1f;
        public float StableSeconds => StableSince < 0 ? 0 : Mathf.Max(0, LastHitAt - StableSince);
        public float ValidUntil { get; private set; } = -100f;
        public Vector3 StablePosition { get; private set; }
        public Quaternion StableRotation { get; private set; } = Quaternion.identity;
        public float PositionJump { get; private set; }
        public float HeightJump { get; private set; }

        public bool CanLock(float now) => now <= ValidUntil;

        public string ObserveHit(Vector3 point, Quaternion rotation, float now, float stableDuration,
            float maximumHitAge, float heightThreshold, float smoothing, float retention)
        {
            PositionJump = HasCandidate ? Vector3.Distance(point, PreviousHit) : 0;
            HeightJump = HasCandidate ? Mathf.Abs(point.y - PreviousHit.y) : 0;
            string reset = !HasCandidate ? "首个命中 / 预览重新建立" :
                now - LastHitAt > maximumHitAge ? "命中间隔超过 MaximumHitAge" :
                HeightJump > heightThreshold ? "高度跳变超过 LayerChangeThreshold" :
                PositionJump > .15f ? "位置跳变超过 0.15 米" : null;
            if (reset != null)
            {
                StableSince = now;
                CandidatePosition = point;
            }
            else
            {
                if (StableSince < 0) StableSince = now;
                CandidatePosition = Vector3.Lerp(CandidatePosition, point,
                    1f - Mathf.Exp(-smoothing * Mathf.Max(0, now - LastHitAt)));
            }
            PreviousHit = point;
            CandidateRotation = rotation;
            LastHitAt = now;
            HasCandidate = true;
            CandidateStable = StableSeconds + .000001f >= stableDuration;
            if (CandidateStable)
            {
                StablePosition = CandidatePosition;
                StableRotation = CandidateRotation;
                ValidUntil = now + Mathf.Max(.7f, retention);
            }
            return reset;
        }

        public bool Miss()
        {
            bool wasStabilizing = StableSince >= 0;
            StableSince = -1f;
            CandidateStable = false;
            return wasStabilizing;
        }

        public bool TryGetPose(float now, float hideDelay, out Vector3 position, out Quaternion rotation)
        {
            bool retained = CanLock(now);
            position = retained ? StablePosition : CandidatePosition;
            rotation = retained ? StableRotation : CandidateRotation;
            return retained || HasCandidate && now - LastHitAt <= hideDelay;
        }

        public void Clear()
        {
            HasCandidate = CandidateStable = false;
            StableSince = -1f;
            LastHitAt = ValidUntil = -100f;
            CandidateRotation = StableRotation = Quaternion.identity;
        }
    }
}
