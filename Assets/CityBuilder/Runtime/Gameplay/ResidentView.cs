using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder
{
    public enum ResidentBehaviorState { Wait, Walk, Visit, Social, Yield, Recover }

    public sealed class ResidentView : MonoBehaviour
    {
        public Transform Visual;
        public Renderer Body;
        public Renderer Face;
        public ResidentRecord Record { get; private set; }
        public Vector2 GroundPosition { get; private set; }
        public bool IsAppearing => entranceElapsed < CityPopAnimation.Duration;
        public ResidentBehaviorState BehaviorState { get; private set; } = ResidentBehaviorState.Wait;
        private float cellSize, entranceElapsed, stridePhase, recoveryElapsed;
        private Vector2 recoveryTarget;
        private bool recovering, recoveryHasTarget, recoveryRepositioned;
        private Text speech;
        private RectTransform speechPanel;
        private float speechUntil;
        private readonly Queue<string> speechQueue = new Queue<string>();
        private const float RecoveryFadeSeconds = .18f;

        public void Initialize(ResidentRecord record, CityBuilderSettings settings)
        {
            Record = record; cellSize = settings.CellSize;
            stridePhase = record.Id * 1.618f;
            var block = new MaterialPropertyBlock();
            block.SetColor("_Color", settings.GetSelectionColor(record.ColorIndex));
            block.SetFloat("_Phase", record.Id * 1.618f);
            Body.SetPropertyBlock(block);
            block.Clear();
            block.SetColor("_Color", new Color(.13f, .15f, .18f)); Face.SetPropertyBlock(block);
        }

        public void Appear(Vector2 point)
        {
            entranceElapsed = 0; Visual.localPosition = Vector3.zero;
            SetGroundPosition(point); transform.localScale = Vector3.zero;
            gameObject.SetActive(true);
        }

        public void SetGroundPosition(Vector2 point)
        {
            GroundPosition = point;
            transform.localPosition = new Vector3(point.x, 0, point.y) * cellSize;
        }

        public void Animate(float deltaTime, Vector2 direction, bool moving)
        {
            if (speech && Time.unscaledTime >= speechUntil)
            {
                if (speechQueue.Count > 0) SetSpeechText(speechQueue.Dequeue());
                else { Destroy(speechPanel.gameObject); speech = null; speechPanel = null; }
            }
            if (IsAppearing)
            {
                entranceElapsed = Mathf.Min(CityPopAnimation.Duration, entranceElapsed + deltaTime);
                transform.localScale = Vector3.one * (cellSize * CityPopAnimation.Evaluate(entranceElapsed / CityPopAnimation.Duration));
                return;
            }
            if (moving)
            {
                transform.localRotation = Quaternion.LookRotation(new Vector3(-direction.x, 0, -direction.y), Vector3.up);
                stridePhase += deltaTime * Mathf.PI * 7f;
                Visual.localPosition = Vector3.up * (Mathf.Abs(Mathf.Sin(stridePhase)) * .055f);
            }
            else Visual.localPosition = Vector3.zero;
        }

        public void ShowSpeech(string text, Color color)
        {
            text = text ?? string.Empty;
            if (speech && Time.unscaledTime < speechUntil) { speechQueue.Enqueue(text); return; }
            if (!speech)
            {
                var obj = new GameObject("Speech bubble", typeof(RectTransform), typeof(Canvas), typeof(Image));
                speechPanel = obj.GetComponent<RectTransform>(); speechPanel.SetParent(transform, false);
                speechPanel.localPosition = Vector3.up * 1.5f;
                speechPanel.localScale = Vector3.one * .008f;
                speechPanel.pivot = new Vector2(.5f, 0);
                obj.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                var background = obj.GetComponent<Image>(); background.color = new Color(0, 0, 0, .9f); background.raycastTarget = false;
                var label = new GameObject("Dialogue", typeof(RectTransform), typeof(Text));
                speech = label.GetComponent<Text>(); speech.rectTransform.SetParent(speechPanel, false);
                speech.rectTransform.anchorMin = Vector2.zero; speech.rectTransform.anchorMax = Vector2.one;
                speech.rectTransform.offsetMin = new Vector2(20, 14); speech.rectTransform.offsetMax = new Vector2(-20, -14);
                var game = GetComponentInParent<CityGameController>();
                if (!game) game = FindObjectOfType<CityGameController>();
                speech.font = game && game.HintFont ? game.HintFont : Resources.GetBuiltinResource<Font>("Arial.ttf");
                speech.fontSize = 36; speech.alignment = TextAnchor.MiddleCenter;
                speech.horizontalOverflow = HorizontalWrapMode.Wrap; speech.verticalOverflow = VerticalWrapMode.Overflow;
                speech.raycastTarget = false;
            }
            speech.color = color; SetSpeechText(text); FaceSpeechCamera();
        }

        private void SetSpeechText(string text)
        {
            speech.text = text;
            speechPanel.sizeDelta = new Vector2(640, 100);
            speechPanel.sizeDelta = new Vector2(640, Mathf.Max(100, speech.preferredHeight + 28));
            speechUntil = Time.unscaledTime + Mathf.Clamp(text.Length * .065f, 3.5f, 8f);
        }

        private void LateUpdate() => FaceSpeechCamera();
        private void FaceSpeechCamera()
        {
            if (!speechPanel || !Camera.main) return;
            // Canvas text is readable from its -Z side; apply after resident movement.
            Vector3 direction = speechPanel.position - Camera.main.transform.position;
            if (direction.sqrMagnitude > .000001f) speechPanel.rotation = Quaternion.LookRotation(direction, Camera.main.transform.up);
        }

        public void SetBehaviorState(ResidentBehaviorState state)
        {
            BehaviorState = state;
        }

        public void BeginRecovery(Vector2 safePosition, bool hasSafePosition)
        {
            recoveryTarget = safePosition;
            recoveryHasTarget = hasSafePosition;
            recoveryElapsed = 0;
            recoveryRepositioned = false;
            recovering = true;
            BehaviorState = ResidentBehaviorState.Recover;
        }

        // Shrink away, move to the safe point while hidden, then grow back in.
        // When no safe point remains, the shrink completes by deactivating the view.
        public bool AnimateRecovery(float deltaTime)
        {
            if (!recovering) return true;
            recoveryElapsed = Mathf.Min(RecoveryFadeSeconds, recoveryElapsed + deltaTime);
            float t = Mathf.Clamp01(recoveryElapsed / RecoveryFadeSeconds);
            float eased = t * t * (3f - 2f * t);
            if (!recoveryRepositioned)
            {
                transform.localScale = Vector3.one * (cellSize * (1f - eased));
                if (t < 1f) return false;
                if (!recoveryHasTarget)
                {
                    recovering = false;
                    gameObject.SetActive(false);
                    return true;
                }
                SetGroundPosition(recoveryTarget);
                transform.localScale = Vector3.zero;
                recoveryElapsed = 0;
                recoveryRepositioned = true;
                return false;
            }
            transform.localScale = Vector3.one * (cellSize * eased);
            if (t < 1f) return false;
            transform.localScale = Vector3.one * cellSize;
            recovering = false;
            return true;
        }
    }
}
