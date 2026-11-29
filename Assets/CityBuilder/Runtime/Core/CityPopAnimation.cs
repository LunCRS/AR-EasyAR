using UnityEngine;

namespace CityBuilder
{
    public static class CityPopAnimation
    {
        public const float Duration = .43f;
        public static float Evaluate(float progress)
        {
            float t = Mathf.Clamp01(progress);
            return Mathf.SmoothStep(0, 1, t < .72f ? t / .72f : 1) *
                (t < .72f ? 1.18f : Mathf.Lerp(1.18f, 1, Mathf.SmoothStep(0, 1, (t - .72f) / .28f)));
        }
    }
}
