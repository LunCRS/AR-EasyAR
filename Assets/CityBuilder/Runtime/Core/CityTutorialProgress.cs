using UnityEngine;

namespace CityBuilder
{
    /// <summary>Only confirmed pages advance. Hiding a page never consumes it.</summary>
    public sealed class CityTutorialProgress
    {
        public const int PageCount = 4;
        public const float ReadSeconds = 3f;
        public const float HoldSeconds = .3f;
        public int Page { get; private set; }
        public bool Complete => Page >= PageCount;
        public bool Presented { get; private set; }
        public float ShownAt { get; private set; }
        private bool needsRelease;
        private float holdingSince = -1;
        private float lastSample = -1;

        public CityTutorialProgress(int confirmedPages) => Page = Mathf.Clamp(confirmedPages, 0, PageCount);

        public void Present(float now)
        {
            if (Complete) return;
            Presented = true; ShownAt = now;
            // A held yes must not automatically confirm the following page.
            needsRelease = true; holdingSince = lastSample = -1;
        }

        public void Suspend()
        {
            Presented = false; LoseHand();
        }

        public void LoseHand() { holdingSince = lastSample = -1; }

        public float Remaining(float now) => Mathf.Max(0, ReadSeconds - (now - ShownAt));

        // Call only for fresh valid hand samples. A gap cannot count as a sustained yes.
        public bool Feed(bool thumbsUp, float now)
        {
            if (!Presented || Complete) return false;
            if (lastSample < 0 || now - lastSample > .25f) holdingSince = -1;
            lastSample = now;
            if (!thumbsUp) { needsRelease = false; holdingSince = -1; return false; }
            if (needsRelease || Remaining(now) > 0) { holdingSince = -1; return false; }
            if (holdingSince < 0) holdingSince = now;
            if (now - holdingSince < HoldSeconds) return false;
            Page++; Suspend(); return true;
        }
    }
}
