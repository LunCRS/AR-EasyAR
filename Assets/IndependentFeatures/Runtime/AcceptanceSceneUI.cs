using System.Collections;
using IndependentFeatures.Recognition;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace IndependentFeatures
{
    public sealed class AcceptanceSceneUI : MonoBehaviour
    {
        public ElementClassifierService Classifier;
        public StandaloneCameraInput CameraInput;
        public Text StatusText, ResultText, DiagnosticsText;
        public Text[] ScoreTexts;
        public RawImage ModelInput;
        public Image[] ScoreBars;
        private bool leaving;
        private void Update()
        {
            StatusText.text = Classifier.Status;
            ResultText.text = Classifier.HasResult ? $"{Classifier.TopLabel}  {Classifier.Confidence:P1}" : "等待有效分类结果";
            var labels = Classifier.Labels; var scores = Classifier.Scores;
            string[] defaults = { "stone", "water", "leaf" };
            for (int i = 0; i < ScoreTexts.Length; i++)
            {
                string label = labels != null && i < labels.Length ? labels[i] : defaults[i];
                ScoreTexts[i].text = Classifier.HasResult && scores != null && i < scores.Length ? $"{label}    {scores[i]:P1}" : label + "    --";
            }
            for (int i = 0; i < ScoreBars.Length; i++)
            {
                float score = Classifier.HasResult && scores != null && i < scores.Length ? Mathf.Clamp01(scores[i]) : 0;
                // Sprite-less uGUI Images do not apply Filled geometry. Resize the solid bar instead.
                ScoreBars[i].rectTransform.anchorMax = new Vector2(score, 1);
            }
            if (Classifier.ModelInputPreview && ModelInput.texture != Classifier.ModelInputPreview)
            { ModelInput.texture = Classifier.ModelInputPreview; ModelInput.uvRect = new Rect(0, 1, 1, -1); }
            if (!Classifier.ModelInputPreview) ModelInput.texture = null;
            DiagnosticsText.text = CameraInput.Status + "\n" + Classifier.InputStatus +
                $"\n已推理 {Classifier.ProcessedCount} 次 · 耗时 {Classifier.InferenceMilliseconds:0.0} ms · 最小间隔 {Classifier.IntervalSeconds:0.0}s";
        }
        public void RetryModel() => Classifier.Retry();
        public void RetryCamera() => CameraInput.Restart();
        public void ChangeCamera() => CameraInput.CycleCamera();
        public void OpenCity()
        {
            if (!leaving) StartCoroutine(LeaveForCity());
        }
        private IEnumerator LeaveForCity()
        {
            leaving = true;
            CameraInput.StopInput(); CameraInput.enabled = false; Classifier.enabled = false;
            // Stop the standalone device before activating EasyAR's motion-tracker camera.
            yield return null; yield return null;
            SceneManager.LoadSceneAsync("EasyAR_CityBuilder", LoadSceneMode.Single);
        }
    }
}
