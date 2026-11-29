using UnityEngine;

namespace CityBuilder
{
    public sealed class HandColorWheel : MonoBehaviour
    {
        public CityGameController Game;
        public CityBuilderSettings Settings;
        public bool IsOpen { get; private set; }
        public bool HasTarget => target != 0;
        private int target, hovered = -1;
        private Vector2 center, pointer;
        private float holdStarted, openedAt, selectionStarted, rearmAt;
        private Texture2D texture;
        // Old inner ring: .29..64 (width .35). Keep its centre and double the width.
        private const float InnerMin = .115f;
        private const float InnerMax = .815f;
        private float Radius => Mathf.Min(Screen.width, Screen.height) * .22f;
        public void Feed(Vector2 screen, bool pointing, int hitsId)
        {
            float now = Time.unscaledTime;
            pointer = new Vector2(screen.x, Screen.height - screen.y);
            if (IsOpen)
            {
                if (now - openedAt >= Settings.ColorTimeout || !Game.View(target)) { Cancel(); return; }
                if (!pointing) { hovered = -1; return; }
                var offset = pointer - center;
                float normalizedRadius = offset.magnitude / Radius;
                int sector = SectorAt(offset, normalizedRadius);
                if (sector != hovered)
                {
                    hovered = sector;
                    selectionStarted = now;
                }
                if (sector >= 0 && now - selectionStarted >= Settings.ColorConfirmDelay)
                { Game.ApplyColor(target, SelectionColor(sector)); Cancel(); }
                return;
            }
            if (!pointing || hitsId == 0) { ClearPending(); return; }
            if (now < rearmAt) return;
            if (target != hitsId) { target = hitsId; holdStarted = now; }
            center = pointer;
            if (now - holdStarted >= Settings.ColorOpenDelay)
            {
                IsOpen = true; openedAt = now; hovered = -1;
                float margin = Radius + 8;
                var safe = Screen.safeArea;
                center.x = Mathf.Clamp(center.x, safe.xMin + margin, safe.xMax - margin);
                center.y = Mathf.Clamp(center.y, Screen.height - safe.yMax + margin, Screen.height - safe.yMin - margin);
            }
        }
        public void MissingPointer() { hovered = -1; if (!IsOpen) ClearPending(); }
        public void Cancel()
        {
            if (IsOpen) rearmAt = Time.unscaledTime + Settings.ColorCooldown;
            IsOpen = false; ClearPending();
        }
        private void ClearPending() { target = 0; hovered = -1; }
        private void OnDisable() => Cancel();
        private void OnDestroy() { if (texture) Destroy(texture); }
        private void OnGUI()
        {
            if (target == 0 || !Game.Ready || Event.current.type != EventType.Repaint) return;
            Color saved = GUI.color;
            if (IsOpen)
            {
                if (!texture) CreateTexture();
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(center.x - Radius, center.y - Radius, Radius * 2, Radius * 2), texture);
                if (hovered >= 0)
                {
                    float angle = (hovered * 30 + 15 - 90) * Mathf.Deg2Rad;
                    float ringRadius = Radius * ((InnerMin + InnerMax) * .5f);
                    Vector2 point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * ringRadius;
                    DrawRing(point, Radius * .10f, 1, Color.black);
                    DrawRing(point, Radius * .10f, (Time.unscaledTime - selectionStarted) / Settings.ColorConfirmDelay, Color.white);
                }
            }
            else
            {
                float radius = Radius * .10f;
                DrawRing(pointer, radius, 1, new Color(0, 0, 0, .65f));
                DrawRing(pointer, radius, (Time.unscaledTime - holdStarted) / Mathf.Max(.001f, Settings.ColorOpenDelay), Color.white);
            }
            GUI.color = saved;
        }
        public static void DrawLine(Vector2 a, Vector2 b, Color color, float thickness)
        {
            var saved = GUI.matrix; var savedColor = GUI.color; Vector2 d = b - a;
            GUI.color = color; GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            GUI.DrawTexture(new Rect(a.x, a.y - thickness / 2, d.magnitude, thickness), Texture2D.whiteTexture);
            GUI.matrix = saved; GUI.color = savedColor;
        }
        public static void DrawRing(Vector2 center, float radius, float progress, Color color)
        {
            const int segments = 48;
            for (int i = 0; i < Mathf.CeilToInt(Mathf.Clamp01(progress) * segments); i++)
            {
                float a = i * Mathf.PI * 2 / segments, b = (i + 1) * Mathf.PI * 2 / segments;
                DrawLine(center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius,
                    center + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * radius, color, 3);
            }
        }
        private void CreateTexture()
        {
            const int size = 512;
            texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Gameplay color choices" };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 offset = new Vector2(x + .5f - size / 2, size / 2 - y - .5f);
                float distance = offset.magnitude / (size / 2);
                int sector = SectorAt(offset, distance);
                Color color = sector >= 0 ? SelectionColor(sector) : Color.clear;
                float edge = sector >= 0 ? Mathf.Min(
                    Mathf.SmoothStep(0, 1, (distance - InnerMin) * 80),
                    Mathf.SmoothStep(0, 1, (InnerMax - distance) * 80)) : 0;
                color.a *= edge;
                pixels[y * size + x] = color;
            }
            texture.SetPixels(pixels); texture.Apply();
        }

        private static int SectorAt(Vector2 offset, float normalizedRadius)
        {
            if (normalizedRadius < InnerMin || normalizedRadius > InnerMax) return -1;
            return Mathf.FloorToInt(Mathf.Repeat(Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg + 90, 360) / 30f);
        }

        private Color SelectionColor(int sector)
        {
            if (Settings) return Settings.GetSelectionColor(sector);
            return CityBuilderSettings.FallbackColorFromSeed(sector);
        }
    }
}
