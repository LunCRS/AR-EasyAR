using System;
using System.Collections.Generic;
using System.Text;
using ARPlacement;
using IndependentFeatures.Recognition;
using UnityEngine;

namespace CityBuilder
{
    [DefaultExecutionOrder(-80)]
    public sealed class CityRecognitionController : MonoBehaviour
    {
        public EasyARHandFrameSource InputSource;
        public ElementClassifierService Classifier;
        public HorizontalPlacementController Placement;
        public CityRecognitionResultSign ResultSign;
        [Min(0)] public float MinimumPoolMean;
        public CityRecognitionResult Frozen { get; private set; }
        public EnvironmentSnapshot Environment { get; private set; }
        public CompanionProfile Profile { get; private set; }
        public string FinalResultText { get; private set; } = "拍摄后显示检测结果";
        public bool FinalResultHasHits { get; private set; }
        public event Action FinalResultChanged;
        private readonly CompanionHistory companionHistory = new CompanionHistory();
        public string HudText { get; private set; } = "实时 Top 3：等待模型与图像";
        public event Action<ClassifierFrame> ExtensionFrameReady;
        private readonly CityRecognitionWindow history = new CityRecognitionWindow();
        private ClassifierSample latest;
        private TextureClassifierSample latestTexture;
        private long sourceGeneration = -1;
        private void Awake()
        {
            Profile = CompanionProfile.Load();
            if (Classifier)
            {
                Classifier.ConfigureProfile(Profile);
            }
        }
        public EnvironmentSnapshot CaptureEnvironment()
        {
            var extension = GetComponent<JHYXMultiModelClassifier>();
            if (extension && extension.IsReady)
            {
                Environment = extension.CaptureEnvironment();
                PublishFinalResult(extension.Profile);
                return Environment;
            }
            if (Profile == null) Profile = CompanionProfile.Load();
            Environment = companionHistory.Freeze(Time.realtimeSinceStartupAsDouble, Profile,
                Classifier && Classifier.ModelReady && InputSource && InputSource.Available);
            PublishFinalResult(Profile);
            return Environment;
        }
        // The label uses the same frozen sample as building generation, never the live Top 3.
        public static string FormatFinalResult(EnvironmentSnapshot snapshot, CompanionProfile profile)
        {
            var names = new List<string>();
            if (snapshot != null && snapshot.Samples > 0 && profile != null && profile.labels != null)
                foreach (int index in snapshot.Hits)
                {
                    if (index < 0 || index >= profile.labels.Length || profile.labels[index] == null) continue;
                    string name = profile.labels[index].label;
                    if (!string.IsNullOrWhiteSpace(name) && !names.Contains(name.Trim())) names.Add(name.Trim());
                }
            return names.Count > 0 ? string.Join("、", names) : "暂未识别，请重新拍摄";
        }
        private void PublishFinalResult(CompanionProfile profile)
        {
            FinalResultText = FormatFinalResult(Environment, profile);
            FinalResultHasHits = Environment != null && Environment.Samples > 0 &&
                FinalResultText != "暂未识别，请重新拍摄";
            FinalResultChanged?.Invoke();
        }
        private void OnEnable()
        {
            if (InputSource) { InputSource.FrameReady += OnFrame; InputSource.Unavailable += OnUnavailable; }
            if (Classifier)
            {
                Classifier.ResultReady += OnResult;
                Classifier.TextureResultReady += OnTextureResult;
                Classifier.StreamReset += ClearLive;
            }
            if (Placement) { Placement.PlacementLocked += FreezeAt; Placement.PlacementUnlocked += Unlock; }
            ClearLive();
            if (Placement && !Placement.IsPlaced) Unlock();
        }
        private void Update()
        {
            // Independent of MediaPipe, hands, plane lock, reveal and Game.Ready.
            var extension = GetComponent<JHYXMultiModelClassifier>();
            if (InputSource) InputSource.ClassifierConsumerReady = (Classifier && Classifier.CanConsumeFrame) || (extension && extension.IsReady);
            history.Prune(Time.realtimeSinceStartupAsDouble);
            if (latest == null && Classifier) UpdateTextureOnlyHud();
        }
        public static ClassifierFrame Adapt(HandInputFrame frame) => new ClassifierFrame {
            Rgba = frame.Rgba, Width = frame.Width, Height = frame.Height, Id = frame.FrameId,
            StreamGeneration = frame.StreamGeneration, Timestamp = frame.CapturedAt,
            // FramePixels.Convert already rotated it; display mirroring is not inference mirroring.
            RowsBottomToTop = false, VerticallyMirrored = false, ClockwiseRotation = 0,
            Diagnostics = $"EasyAR upright RGBA/top-left/unmirrored; raw CW {frame.ClockwiseRotation}, display mirror {frame.DisplayMirrored}"
        };
        private void OnFrame(HandInputFrame frame)
        {
            var classifierFrame = Adapt(frame);
            ExtensionFrameReady?.Invoke(classifierFrame);
            if (!Classifier || !Classifier.isActiveAndEnabled) return;
            if (sourceGeneration != frame.StreamGeneration)
            {
                Classifier.ReportInputUnavailable("New EasyAR stream / warming up");
                sourceGeneration = frame.StreamGeneration;
            }
            // Synchronous: no borrowed packet or RGBA array survives this callback.
            Classifier.TryClassify(classifierFrame);
        }
        private void OnResult(ClassifierSample sample)
        {
            if (Profile != null && sample.ProfileId == Profile.id && sample.Scores.Count == Profile.labels.Length)
                companionHistory.Add(sample);
            else if (!history.Add(sample)) return;
            latest = sample;
            var text = new StringBuilder("实时 Top 3（最新帧）");
            foreach (int index in sample.TopIndices())
                text.Append($"\n{(Classifier && Classifier.Labels != null ? Classifier.Labels[index] : CityRecognitionWindow.ExpectedLabels[index])}  {sample.Scores[index]:0.000} / 命中 {sample.TileCounts[index]} 格");
            text.Append($"\n配色 {sample.Palette.Count} 色");
            if (latestTexture != null && latestTexture.HasResult)
            {
                int textureIndex = 0;
                for (int i = 1; i < latestTexture.Scores.Count; i++)
                    if (latestTexture.Scores[i] > latestTexture.Scores[textureIndex]) textureIndex = i;
                text.Append($"\n纹理 {latestTexture.Labels[textureIndex]}  {latestTexture.Scores[textureIndex]:0.000}");
            }
            else if (Classifier) text.Append($"\n纹理 {Classifier.TextureStatus}");
            text.Append($"\n帧 {sample.FrameId} / 流 {sample.StreamGeneration} / {sample.InferenceMilliseconds:0.0} ms");
            HudText = text.ToString();
        }
        private void OnTextureResult(TextureClassifierSample sample)
        {
            latestTexture = sample;
            if (latest == null) UpdateTextureOnlyHud();
        }
        private void UpdateTextureOnlyHud()
        {
            var text = new StringBuilder("实时 Top 3：等待主模型结果");
            if (Classifier) text.Append("\n").Append(Classifier.Status).Append("\n").Append(Classifier.InputStatus);
            if (latestTexture == null || !latestTexture.HasResult)
            {
                if (Classifier) text.Append("\n纹理 ").Append(Classifier.TextureStatus);
            }
            else
            {
                int index = 0;
                for (int i = 1; i < latestTexture.Scores.Count; i++)
                    if (latestTexture.Scores[i] > latestTexture.Scores[index]) index = i;
                text.Append($"\n纹理 {latestTexture.Labels[index]}  {latestTexture.Scores[index]:0.000}");
                text.Append($"\n帧 {latestTexture.FrameId} / 流 {latestTexture.StreamGeneration}");
            }
            HudText = text.ToString();
        }
        private void ClearLive()
        {
            history.Clear(); companionHistory.Clear(); latest = null; latestTexture = null;
            HudText = "实时 Top 3：重新预热中";
        }
        private void OnUnavailable()
        {
            if (Classifier) Classifier.ReportInputUnavailable(InputSource ? InputSource.Status : "Input unavailable");
            else ClearLive();
            sourceGeneration = -1;
            Environment = null;
            FinalResultText = "相机暂不可用，请恢复后重新拍摄";
            FinalResultHasHits = false;
            FinalResultChanged?.Invoke();
        }
        private void FreezeAt(double t0)
        {
            if (Classifier && Profile != null && Classifier.ProfileId == Profile.id) return; // Environment is sampled when the existing reveal creates its collection.
            if (Frozen != null) return;
            Frozen = history.Freeze(t0, Classifier && Classifier.ModelReady && InputSource && InputSource.Available, MinimumPoolMean);
            Debug.Log($"[CityRecognition] Lock t0={t0:F6}, N={Frozen.SampleCount}, pool={Frozen.Pool}, reason={Frozen.Reason}");
        }
        public void PresentFrozenResult()
        {
            if (!ResultSign) return;
            if (Environment != null)
            {
                var names = new List<string>();
                var extension = GetComponent<JHYXMultiModelClassifier>();
                var displayProfile = extension && extension.IsReady ? extension.Profile : Profile;
                if (displayProfile != null && displayProfile.labels != null)
                    foreach (int index in Environment.Hits)
                    {
                        if (index < 0 || index >= displayProfile.labels.Length) continue;
                        string name = displayProfile.labels[index].label;
                        if (!string.IsNullOrEmpty(name) && !names.Contains(name)) names.Add(name);
                    }
                ResultSign.ShowText(names.Count > 0 ? string.Join("、", names) : "暂未识别");
            }
            else if (Frozen != null) ResultSign.Show(Frozen);
        }
        private void Unlock() { Frozen = null; if (ResultSign) ResultSign.Hide(); }
        private void OnApplicationPause(bool paused) { if (paused) OnUnavailable(); }
        private void OnDisable()
        {
            if (InputSource) { InputSource.FrameReady -= OnFrame; InputSource.Unavailable -= OnUnavailable; InputSource.ClassifierConsumerReady = false; }
            if (Classifier)
            {
                Classifier.ResultReady -= OnResult;
                Classifier.TextureResultReady -= OnTextureResult;
                Classifier.StreamReset -= ClearLive;
            }
            if (Placement) { Placement.PlacementLocked -= FreezeAt; Placement.PlacementUnlocked -= Unlock; }
            ClearLive();
        }
    }
}
