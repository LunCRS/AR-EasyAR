using UnityEngine;

namespace CityBuilder
{
    public sealed class HandGestureState
    {
        public bool Pinching { get; private set; }
        public bool Pointing { get; private set; }
        public bool ThumbsUp { get; private set; }
        public float Ratio { get; private set; }
        public Vector2 RawPinch { get; private set; }
        public Vector2 Pinch { get; private set; }
        public Vector2 Index { get; private set; }
        private int startFrames, releaseFrames;
        private int thumbsUpFrames;
        private float lastTime;
        private bool hasPoint;

        public bool Feed(Vector3[] points, Vector2[] screen, float time, CityBuilderSettings settings)
        {
            Vector2 wrist = points[0], middle = points[9], thumb = points[4], index = points[8];
            float palm = Vector2.Distance(wrist, middle);
            if (palm < .0001f) { Reset(); return false; }
            Ratio = Vector2.Distance(thumb, index) / palm;
            int confirm = Mathf.Max(1, settings.ConfirmFrames);
            thumbsUpFrames = IsThumbsUp(points, screen) ? Mathf.Min(confirm, thumbsUpFrames + 1) : 0;
            ThumbsUp = thumbsUpFrames >= confirm;
            if (Pinching)
            {
                releaseFrames = Ratio > settings.PinchRelease ? releaseFrames + 1 : 0;
                if (releaseFrames >= confirm) { Pinching = false; startFrames = 0; }
            }
            else
            {
                startFrames = Ratio < settings.PinchStart ? startFrames + 1 : 0;
                if (startFrames >= confirm) { Pinching = true; releaseFrames = 0; }
            }
            RawPinch = (screen[4] + screen[8]) * .5f;
            float alpha = hasPoint ? 1f - Mathf.Exp(-(time - lastTime) / Mathf.Max(.001f, settings.LandmarkSmoothing)) : 1f;
            Pinch = Vector2.Lerp(Pinch, RawPinch, alpha);
            Index = screen[8]; hasPoint = true; lastTime = time;
            Pointing = !Pinching && Ratio > settings.PinchRelease &&
                Vector2.Distance(wrist, index) > Vector2.Distance(wrist, points[6]) + palm * .15f;
            for (int tip = 12; tip <= 20; tip += 4)
                Pointing &= Vector2.Distance(wrist, points[tip]) < Vector2.Distance(wrist, points[tip - 2]) + palm * .1f;
            return true;
        }

        // Finger geometry uses normalized landmarks; "up" uses the displayed image so
        // portrait/landscape rotation and preview mirroring do not invert the gesture.
        public static bool IsThumbsUp(Vector3[] points, Vector2[] screen)
        {
            if (points == null || screen == null || points.Length < 21 || screen.Length < 21) return false;
            float palm = Vector3.Distance(points[0], points[9]);
            float screenPalm = Vector2.Distance(screen[0], screen[9]);
            if (palm < .0001f || screenPalm < 1f) return false;
            for (int tip = 8; tip <= 20; tip += 4)
            {
                // Each finger must fold back towards the palm, including the index.
                if (Vector3.Distance(points[tip], points[0]) >= Vector3.Distance(points[tip - 2], points[0]) + palm * .05f ||
                    Vector3.Angle(points[tip - 3] - points[tip - 2], points[tip] - points[tip - 2]) > 135f)
                    return false;
            }
            if (Vector3.Angle(points[1] - points[2], points[3] - points[2]) < 145f ||
                Vector3.Angle(points[2] - points[3], points[4] - points[3]) < 150f ||
                Vector3.Distance(points[4], points[5]) < palm * .65f) return false;
            Vector2 direction = screen[4] - screen[2];
            if (direction.y < screenPalm * .55f || direction.y < Mathf.Abs(direction.x) * .8f) return false;
            for (int knuckle = 5; knuckle <= 17; knuckle += 4)
                if (screen[4].y < screen[knuckle].y + screenPalm * .12f) return false;
            return true;
        }

        public static bool IsFist(Vector3[] points)
        {
            return HasFingerData(points) &&
                IsFingerCurled(points, 8, 6) && IsFingerCurled(points, 12, 10) &&
                IsFingerCurled(points, 16, 14) && IsFingerCurled(points, 20, 18) && IsThumbCurled(points);
        }

        public static bool IsOpenPalm(Vector3[] points)
        {
            return HasFingerData(points) &&
                IsFingerExtended(points, 8, 6) && IsFingerExtended(points, 12, 10) &&
                IsFingerExtended(points, 16, 14) && IsFingerExtended(points, 20, 18) &&
                Vector3.Distance(points[4], points[9]) > Vector3.Distance(points[3], points[9]) + PalmSize(points) * .05f;
        }

        public static bool TryGetFistPalmNormal(Vector3[] points, out Vector3 normal)
        {
            normal = Vector3.zero;
            if (!IsFist(points)) return false;
            float palm = PalmSize(points);
            normal = Vector3.Cross(points[5] - points[0], points[17] - points[0]).normalized;
            // Folded fingertips lie on the palm side of the MCP plane. Use this to
            // resolve the normal's sign for either hand without assuming image mirroring.
            Vector3 curl = Vector3.zero;
            for (int tip = 8; tip <= 20; tip += 4) curl += points[tip] - points[tip - 3];
            float side = Vector3.Dot(normal, curl * .25f);
            if (normal.sqrMagnitude < .5f || Mathf.Abs(side) < palm * .04f) return false;
            if (side < 0) normal = -normal;
            return true;
        }

        private static bool HasFingerData(Vector3[] points) => points != null && points.Length >= 21 && PalmSize(points) > .0001f;

        private static float PalmSize(Vector3[] points) => Vector3.Distance(points[0], points[9]);

        private static bool IsFingerExtended(Vector3[] points, int tip, int pip)
        {
            float palm = PalmSize(points);
            return Vector3.Distance(points[tip], points[0]) > Vector3.Distance(points[pip], points[0]) + palm * .06f &&
                Vector3.Angle(points[tip - 3] - points[pip], points[tip] - points[pip]) > 145f;
        }

        private static bool IsFingerCurled(Vector3[] points, int tip, int pip)
        {
            float palm = PalmSize(points);
            return Vector3.Distance(points[tip], points[0]) < Vector3.Distance(points[pip], points[0]) + palm * .03f;
        }

        private static bool IsThumbCurled(Vector3[] points)
        {
            float palm = PalmSize(points);
            return Vector3.Distance(points[4], points[9]) < palm * .95f ||
                Vector3.Distance(points[4], points[0]) < Vector3.Distance(points[3], points[0]) + palm * .08f;
        }

        public void Reset()
        {
            Pinching = Pointing = ThumbsUp = hasPoint = false; startFrames = releaseFrames = thumbsUpFrames = 0;
            RawPinch = Pinch = Index = Vector2.zero; Ratio = 0;
        }
    }
}
