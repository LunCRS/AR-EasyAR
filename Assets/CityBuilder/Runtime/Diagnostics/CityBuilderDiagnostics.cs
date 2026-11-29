using UnityEngine;

namespace CityBuilder
{
    public sealed class CityBuilderDiagnostics : MonoBehaviour
    {
        public EasyARHandFrameSource InputSource;
        public HandTrackingService Hands;
        public HandInteractionController Interaction;
        public CityGameController Game;
        public CityBuilderSettings Settings;
        public Font UIFont;
        public CityRecognitionController Recognition;
        public bool ShowDebugOverlay = true;
        public bool ShowSkeleton { get; set; }
        public CityDebugPage DebugPage { get; private set; }
        private GUIStyle label;
        private static readonly int[] Bones = { 0,1, 1,2, 2,3, 3,4, 0,5, 5,6, 6,7, 7,8,
            5,9, 9,10, 10,11, 11,12, 9,13, 13,14, 14,15, 15,16, 13,17, 0,17, 17,18, 18,19, 19,20 };
        private void Start()
        {
            // Keep the landmark skeleton available for hand-guided tutorials;
            // the text diagnostics overlay is controlled independently.
            ShowSkeleton = Settings && Settings.ShowHandDebug;
            if (!ShowDebugOverlay) return;
            var bridge = GetComponent<EasyARCityBridge>();
            var session = gameObject.AddComponent<CityDebugSession>();
            session.Bind(this, bridge ? bridge.Placement : null);
            DebugPage = gameObject.AddComponent<CityDebugPage>();
            DebugPage.Initialize(this, session);
        }
        private static Vector2 GuiPoint(Vector2 p) => new Vector2(p.x, Screen.height - p.y);
        private void OnGUI()
        {
            if (DebugPage && DebugPage.IsOpen) return;
            float scale = Screen.width / 1080f;
            if (scale <= 0) return;
            Color saved = GUI.color;
            if (ShowSkeleton && Hands && Hands.Valid && Event.current.type == EventType.Repaint)
            {
                for (int i = 0; i < Bones.Length; i += 2)
                    HandColorWheel.DrawLine(GuiPoint(Hands.ScreenPoints[Bones[i]]), GuiPoint(Hands.ScreenPoints[Bones[i + 1]]), Color.cyan, Mathf.Max(2, scale * 2));
                GUI.color = Color.yellow;
                foreach (var point in Hands.ScreenPoints)
                    GUI.DrawTexture(new Rect(point.x - 4 * scale, Screen.height - point.y - 4 * scale, 8 * scale, 8 * scale), Texture2D.whiteTexture);
            }
            GUI.color = saved;
            if (Game && Game.QuickCollectionActive) return;
            if (!ShowDebugOverlay) return;
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);
            if (label == null) label = new GUIStyle(GUI.skin.label) { font = UIFont, fontSize = 25, wordWrap = true };
            Rect safe = Screen.safeArea;
            float top = (Screen.height - safe.yMax) / scale + 12;
            float x = safe.xMin / scale + 24, width = safe.width / scale - 48;
            float recognitionY = Game.Ready ? top + 72 : top + 330;
            if (Recognition)
            {
                GUI.Box(new Rect(x, recognitionY, width, 188), GUIContent.none);
                GUI.Label(new Rect(x + 12, recognitionY + 6, width - 24, 182), Recognition.HudText, label);
            }
            if (ShowSkeleton)
            {
                float y = recognitionY + (Recognition ? 198 : 0);
                string info = InputSource.Status + "\n" + Hands.Status + $" | inference {Hands.InferenceMilliseconds:0.0} ms\n" +
                    Interaction.Status + $" | pinch {Interaction.Gesture.Ratio:0.00}\n" + (Game.Diagnostic ?? "City initializing") + "\n" + Game.GenerationStatus;
                GUI.Box(new Rect(x, y, width, 230), GUIContent.none);
                GUI.Label(new Rect(x + 12, y + 6, width - 24, 222), info, label);
            }
            GUI.matrix = matrix; GUI.color = saved;
        }
    }
}
