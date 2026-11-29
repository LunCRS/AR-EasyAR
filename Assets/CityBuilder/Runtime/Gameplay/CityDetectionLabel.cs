using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    // One non-interactive label for the committed capture, shared by loot and build mode.
    public sealed class CityDetectionLabel : MonoBehaviour
    {
        private CityRecognitionController recognition;
        private CityGameController game;
        private Image cloud;
        private Text caption;
        private GameObject panel;

        public void Bind(EasyARCityBridge bridge, RectTransform parent)
        {
            recognition = bridge.Recognition; game = bridge.Game;
            var rect = CityInterfaceArt.Rect("Final detection result", parent, new Vector2(.5f, 1),
                new Vector2(0, -380), new Vector2(760, 158));
            panel = rect.gameObject;
            var background = panel.AddComponent<Image>(); background.color = new Color(.10f, .10f, .18f, .88f);
            background.raycastTarget = false;
            cloud = CityInterfaceArt.Art("detection_empty", rect, new Vector2(0, .5f), new Vector2(92, 0), new Vector2(146, 98));
            var textArea = CityInterfaceArt.Rect("Detected categories", rect, new Vector2(.5f, .5f),
                new Vector2(85, 0), new Vector2(540, 140));
            caption = CityInterfaceArt.Text("Final result text", textArea, game ? game.HintFont : null, 32, Color.white);
            if (recognition) recognition.FinalResultChanged += Refresh;
            Refresh();
        }
        private void Refresh()
        {
            if (!caption) return;
            caption.text = recognition ? recognition.FinalResultText : "检测服务暂不可用";
            cloud.sprite = Resources.Load<Sprite>(CityInterfaceArt.Root +
                (recognition && recognition.FinalResultHasHits ? "detection_hit" : "detection_empty"));
        }
        private void Update() { if (panel) panel.SetActive(game && !game.UIOverlayOpen); }
        private void OnDestroy()
        {
            if (recognition) recognition.FinalResultChanged -= Refresh;
            if (panel) BuildingFeedbackGeometry.Dispose(panel);
        }
    }
}
