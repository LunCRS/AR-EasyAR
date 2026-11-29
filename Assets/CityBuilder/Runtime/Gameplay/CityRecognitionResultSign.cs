using IndependentFeatures.Recognition;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    public sealed class CityRecognitionResultSign : MonoBehaviour
    {
        public CityGameController Game;
        public Vector3 OffsetInCells = new Vector3(-6.5f, 1.7f, -1.5f);
        public Vector2 SizeInCells = new Vector2(4.2f, 1.8f);
        public bool FaceCameraYaw = true;
        [SerializeField] private bool showEnvironmentSign;
        public Transform Root { get; private set; }
        private RectTransform face;
        private Text caption;
        private CityRecognitionResult displayed;
        private void EnsureCreated()
        {
            if (Root || !Game || !Game.WorldRoot) return;
            Root = new GameObject("Recognition result sign").transform;
            Root.SetParent(Game.WorldRoot, false);
            var panel = new GameObject("Result face", typeof(RectTransform), typeof(Canvas), typeof(Image));
            face = panel.GetComponent<RectTransform>(); face.SetParent(Root, false);
            panel.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var background = panel.GetComponent<Image>(); background.color = new Color(.035f, .075f, .10f, .94f); background.raycastTarget = false;
            var text = new GameObject("Frozen result", typeof(RectTransform), typeof(Text));
            caption = text.GetComponent<Text>(); caption.rectTransform.SetParent(face, false);
            caption.rectTransform.anchorMin = Vector2.zero; caption.rectTransform.anchorMax = Vector2.one;
            caption.rectTransform.offsetMin = new Vector2(20, 12); caption.rectTransform.offsetMax = new Vector2(-20, -12);
            caption.font = Game.HintFont; caption.fontSize = 44; caption.resizeTextForBestFit = true;
            caption.resizeTextMinSize = 24; caption.resizeTextMaxSize = 44; caption.alignment = TextAnchor.MiddleCenter;
            caption.color = new Color(.87f, .98f, 1); caption.raycastTarget = false;
            // No Collider, GraphicRaycaster or BuildingView: this is never an interaction target.
        }
        public void Show(CityRecognitionResult result)
        {
            if (!showEnvironmentSign) { Hide(); return; }
            EnsureCreated(); if (!Root) return;
            if (!ReferenceEquals(displayed, result))
            {
                displayed = result;
                caption.text = "当前环境：\n" + result.DisplayName;
            }
            Root.gameObject.SetActive(true); ApplyLayout();
        }
        public void Hide() { if (Root) Root.gameObject.SetActive(false); }
        public void ShowText(string text)
        {
            if (!showEnvironmentSign) { Hide(); return; }
            EnsureCreated(); if (!Root) return;
            caption.text = "当前环境：\n" + text; Root.gameObject.SetActive(true); ApplyLayout();
        }
        private void ApplyLayout()
        {
            float cell = Game.Settings.CellSize;
            Root.localPosition = OffsetInCells * cell; Root.localRotation = Quaternion.identity; Root.localScale = Vector3.one;
            face.sizeDelta = new Vector2(640, 640 * Mathf.Max(.1f, SizeInCells.y) / Mathf.Max(.1f, SizeInCells.x));
            face.localScale = Vector3.one * (cell * Mathf.Max(.1f, SizeInCells.x) / 640);
            if (FaceCameraYaw && Game.InteractionCamera)
            {
                Vector3 direction = face.position - Game.InteractionCamera.transform.position; direction.y = 0;
                if (direction.sqrMagnitude > .000001f) face.rotation = Quaternion.LookRotation(direction, Vector3.up);
            }
        }
        private void LateUpdate() { if (Root && Root.gameObject.activeInHierarchy) ApplyLayout(); }
        private void OnDestroy()
        {
            if (!Root) return;
            if (Application.isPlaying) Destroy(Root.gameObject); else DestroyImmediate(Root.gameObject);
        }
    }
}
