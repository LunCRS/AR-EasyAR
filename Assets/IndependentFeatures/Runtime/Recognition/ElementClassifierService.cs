using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace IndependentFeatures.Recognition
{
    public enum ClassifierState { Starting, Ready, OK, LoadFailed, InferFailed, Paused, Stopped }
    public sealed class ElementClassifierService : MonoBehaviour
    {
        public string ModelFile = "Classifier/model_unquant.tflite";
        public string LabelsFile = "Classifier/labels.txt";
        public string ProfileResource = CompanionProfile.CurrentResource;
        [Header("Optional texture feedback")]
        public bool EnableTextureFeedback = true;
        public string TextureModelFile = "Classifier/wenli.tflite";
        public string TextureLabelsFile = "Classifier/wenli_labels.txt";
        [Min(.02f)] public float IntervalSeconds = .5f;
        public bool RequireCityModel;
        [Range(1,3)] public int GridSize = 1;
        public event Action<ClassifierSample> ResultReady;
        // Fired when the texture model is available but the city model is not.
        // Texture feedback stays out of the city recognition history and pool logic.
        public event Action<TextureClassifierSample> TextureResultReady;
        public event Action StreamReset;
        public ClassifierSample Latest { get; private set; }
        public bool ModelReady => model != null && !paused && isActiveAndEnabled && State != ClassifierState.LoadFailed;
        public bool TextureModelReady => textureModel != null && !paused && isActiveAndEnabled;
        public bool CanConsumeFrame => ModelReady || TextureModelReady;
        public ClassifierState State { get; private set; } = ClassifierState.Starting;
        public string Status { get; private set; } = "Starting";
        public string InputStatus { get; private set; } = "Waiting for image";
        public string TopLabel => HasResult && Latest != null ? Labels[Latest.TopIndices(1)[0]] : "--";
        public float Confidence => HasResult && Latest != null ? Latest.Scores[Latest.TopIndices(1)[0]] : 0;
        public bool HasResult { get; private set; }
        public string[] Labels => model?.Labels;
        public string[] TextureLabels => textureModel?.Labels;
        public TextureClassifierSample LatestTexture { get; private set; }
        public string TextureStatus { get; private set; } = "Texture feedback waiting";
        public float[] Scores => Profile != null && aggregateScores != null ? aggregateScores : model?.Scores;
        public CompanionProfile Profile { get; private set; }
        public string ProfileId => Profile != null ? Profile.id : null;
        public float InferenceMilliseconds { get; private set; }
        public long ProcessedFrame { get; private set; } = -1;
        public int ProcessedCount { get; private set; }
        public float LastProcessedTime { get; private set; } = -100;
        public Texture2D ModelInputPreview { get; private set; }
        public bool WantsFrame => CanConsumeFrame && !working && Time.realtimeSinceStartupAsDouble >= nextTime;
        private ElementClassifierModel model;
        private ElementClassifierModel textureModel;
        private Coroutine loading;
        private Coroutine textureLoading;
        private Color32[] preview;
        private double nextTime;
        private long processedGeneration = -1;
        private bool paused;
        private bool working;
        private Coroutine inference;
        private float[] aggregateScores;
        private float[] textureInput;
        public void ConfigureProfile(CompanionProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            Profile = profile;
            ProfileResource = profile.id == "jhyx40-v1" ? CompanionProfile.CurrentResource : ProfileResource;
            ModelFile = profile.modelFile;
            LabelsFile = profile.labelsFile;
            GridSize = Mathf.Clamp(profile.gridSize, 1, 3);
            IntervalSeconds = Mathf.Max(.02f, profile.intervalSeconds);
            RequireCityModel = false;
        }
        private void Awake()
        {
            if (GetComponent("CityRecognitionController"))
            {
                ConfigureProfile(CompanionProfile.Load());
            }
        }
        private void OnEnable() => Retry();
        public void Retry()
        {
            Shutdown();
            if (isActiveAndEnabled && !paused) loading = StartCoroutine(Load());
        }
        private IEnumerator Load()
        {
            yield return null;
            State = ClassifierState.Starting; Status = "Starting / reading model";
            byte[] weights = null, labelData = null, textureWeights = null, textureLabelData = null;
            string mainFailure = null;
            foreach (string relative in new[] { ModelFile, LabelsFile, TextureModelFile, TextureLabelsFile })
            {
                bool textureFile = relative == TextureModelFile || relative == TextureLabelsFile;
                string path = Path.Combine(Application.streamingAssetsPath, relative);
                if (!path.Contains("://")) path = new Uri(path).AbsoluteUri;
                using (var request = UnityWebRequest.Get(path))
                {
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        if (textureFile) TextureStatus = "Texture feedback unavailable: " + request.error;
                        else mainFailure = relative + ": " + request.error;
                        continue;
                    }
                    if (relative == ModelFile) weights = request.downloadHandler.data;
                    else if (relative == LabelsFile) labelData = request.downloadHandler.data;
                    else if (relative == TextureModelFile) textureWeights = request.downloadHandler.data;
                    else textureLabelData = request.downloadHandler.data;
                }
            }
            if (Profile == null && !string.IsNullOrEmpty(ProfileResource))
                Profile = CompanionProfile.Load(ProfileResource);
            model?.Dispose(); model = null;
            textureModel?.Dispose(); textureModel = null; textureInput = null;
            if (ModelInputPreview) Destroy(ModelInputPreview);
            ModelInputPreview = null; preview = null;
            if (mainFailure == null && weights != null && labelData != null)
            {
                try
                {
                    var inputRange = Profile != null ? Profile.InputRange : ClassifierInputRange.ZeroToOne;
                    model = new ElementClassifierModel(weights, Encoding.UTF8.GetString(labelData), 2, inputRange);
                    if (Profile != null && !Profile.Matches(model.Labels))
                        throw new InvalidOperationException("Recognition profile labels do not match the model output.");
                    if (RequireCityModel && (model.Width != 224 || model.Height != 224 || !CityRecognitionWindow.LabelsMatch(model.Labels)))
                        throw new InvalidOperationException("City model requires Float32 [1,224,224,3] -> [1,10] and exact ordered labels.");
                    preview = new Color32[model.Width * model.Height];
                    ModelInputPreview = new Texture2D(model.Width, model.Height, TextureFormat.RGBA32, false) { name = "Actual classifier RGB input" };
                }
                catch (Exception ex) { mainFailure = ex.Message; model?.Dispose(); model = null; }
            }
            else if (mainFailure == null) mainFailure = "Main model files unavailable.";
            if (EnableTextureFeedback && textureWeights != null && textureLabelData != null)
            {
                try
                {
                    textureModel = new ElementClassifierModel(textureWeights, Encoding.UTF8.GetString(textureLabelData), 2,
                        ClassifierInputRange.ZeroTo255);
                    textureInput = new float[textureModel.Width * textureModel.Height * 3];
                    TextureStatus = "Texture ready / " + textureModel.TensorDescription;
                }
                catch (Exception textureException)
                {
                    textureModel?.Dispose(); textureModel = null; textureInput = null;
                    TextureStatus = "Texture feedback unavailable: " + textureException.Message;
                }
            }
            else if (!EnableTextureFeedback) TextureStatus = "Texture feedback disabled";
            else if (string.IsNullOrEmpty(TextureStatus) || TextureStatus == "Texture feedback waiting") TextureStatus = "Texture feedback files unavailable";
            if (model != null || textureModel != null)
            {
                State = ClassifierState.Ready;
                Status = model != null ? "Ready / " + model.TensorDescription : "Ready / texture feedback only";
                if (mainFailure != null && model == null) Status = "Main model unavailable: " + mainFailure;
                nextTime = 0;
            }
            else SetFailure(ClassifierState.LoadFailed, mainFailure ?? "No classifier model is available.");
            loading = null;
        }
        public bool TryClassify(ClassifierFrame frame)
        {
            if (!WantsFrame || (frame.StreamGeneration == processedGeneration && frame.Id <= ProcessedFrame)) return false;
            nextTime = Time.realtimeSinceStartupAsDouble + Mathf.Max(.02f, IntervalSeconds);
            ProcessedFrame = frame.Id; processedGeneration = frame.StreamGeneration;
            if (!ModelReady)
            {
                try
                {
                    double start = Time.realtimeSinceStartupAsDouble;
                    float[] textureScores = RunTexture(frame);
                    if (textureScores == null) return false;
                    InferenceMilliseconds = (float)((Time.realtimeSinceStartupAsDouble - start) * 1000);
                    LastProcessedTime = Time.unscaledTime;
                    InputStatus = $"{frame.Width}x{frame.Height}, frame {frame.Id}";
                    PublishTexture(frame, textureScores);
                    return true;
                }
                catch (Exception ex) { TextureStatus = "Texture inference unavailable: " + ex.Message; return false; }
            }
            int grid = Mathf.Clamp(GridSize, 1, 3);
            if (Profile != null || grid > 1)
            {
                // EasyAR's buffer is borrowed. Copy exactly one bounded frame for the multi-frame grid job.
                if (frame.Rgba != null) frame.Rgba = (byte[])frame.Rgba.Clone();
                else if (frame.Pixels != null) frame.Pixels = (Color32[])frame.Pixels.Clone();
                working = true; inference = StartCoroutine(ClassifyGrid(frame)); return true;
            }
            try
            {
                double start = Time.realtimeSinceStartupAsDouble;
                float[] textureScores = RunTexture(frame);
                PublishTexture(frame, textureScores);
                ClassifierPreprocess.Fill(frame, model.Width, model.Height, model.Input, preview, 1, 0, 0,
                    model.InputRange);
                model.Invoke();
                InferenceMilliseconds = (float)((Time.realtimeSinceStartupAsDouble - start) * 1000);
                ModelInputPreview.SetPixels32(preview); ModelInputPreview.Apply(false);
                HasResult = true; ProcessedCount++; LastProcessedTime = Time.unscaledTime;
                State = ClassifierState.OK; Status = "OK / " + model.TensorDescription;
                InputStatus = $"{frame.Width}x{frame.Height}, CW {frame.ClockwiseRotation}, vertical flip {frame.VerticallyMirrored}, frame {frame.Id}";
                Latest = new ClassifierSample(frame.Id, frame.StreamGeneration, frame.Timestamp, Time.realtimeSinceStartupAsDouble,
                    model.Scores, InferenceMilliseconds, InputStatus + " / " + frame.Diagnostics, null, null, ProfileId,
                    textureScores, textureModel?.Labels);
                ResultReady?.Invoke(Latest);
                return true;
            }
            catch (Exception ex) { SetFailure(ClassifierState.InferFailed, ex.Message); return false; }
        }
        private IEnumerator ClassifyGrid(ClassifierFrame frame)
        {
            int grid = Mathf.Clamp(GridSize,1,3);
            var scores = new float[model.Scores.Length]; var counts = new int[model.Scores.Length];
            double elapsed = 0;
            Color[] palette = null;
            string failure = null;
            for (int tile = 0; tile < grid * grid; tile++)
            {
                try
                {
                    double start = Time.realtimeSinceStartupAsDouble;
                    ClassifierPreprocess.Fill(frame,model.Width,model.Height,model.Input,preview,grid,tile%grid,tile/grid,
                        model.InputRange);
                    model.Invoke();
                    for (int i=0;i<model.Scores.Length;i++)
                    {
                        scores[i] = Mathf.Max(scores[i],model.Scores[i]);
                        float threshold = Profile != null && i < Profile.labels.Length ? Profile.labels[i].threshold : .18f;
                        if (model.Scores[i] >= threshold) counts[i]++;
                    }
                    elapsed += Time.realtimeSinceStartupAsDouble - start;
                    if (tile == 0) palette = CompanionPalette.Extract(frame);
                }
                catch (Exception ex) { failure = ex.Message; }
                if (failure != null) break;
                yield return null; // One CPU inference per Unity frame leaves room for hand tracking/UI.
            }
            working = false; inference = null;
            if (failure != null) { SetFailure(ClassifierState.InferFailed,failure); yield break; }
            InferenceMilliseconds = (float)(elapsed * 1000);
            aggregateScores = scores;
            HasResult = true; ProcessedCount++; LastProcessedTime = Time.unscaledTime;
            State = ClassifierState.OK; Status = "OK / " + model.TensorDescription + " / " + grid + "x" + grid;
            InputStatus = $"EasyAR frame {frame.Id}, captured {frame.Timestamp:F3}";
            ModelInputPreview.SetPixels32(preview); ModelInputPreview.Apply(false);
            float[] textureScores = RunTexture(frame);
            PublishTexture(frame, textureScores);
            Latest = new ClassifierSample(frame.Id,frame.StreamGeneration,frame.Timestamp,Time.realtimeSinceStartupAsDouble,
                scores,InferenceMilliseconds,InputStatus,counts,palette,ProfileId,
                textureScores, textureModel?.Labels);
            ResultReady?.Invoke(Latest);
        }
        private float[] RunTexture(ClassifierFrame frame)
        {
            if (textureModel == null || textureInput == null) return null;
            try
            {
                ClassifierPreprocess.Fill(frame, textureModel.Width, textureModel.Height, textureInput, null, 1, 0, 0,
                    ClassifierInputRange.ZeroTo255);
                textureModel.Invoke();
                TextureStatus = "Texture OK / " + textureModel.TensorDescription;
                return (float[])textureModel.Scores.Clone();
            }
            catch (Exception exception)
            {
                TextureStatus = "Texture inference unavailable: " + exception.Message;
                return null;
            }
        }
        private void PublishTexture(ClassifierFrame frame, float[] scores)
        {
            if (scores == null || textureModel == null) return;
            LatestTexture = new TextureClassifierSample(frame.Id, frame.StreamGeneration, frame.Timestamp,
                Time.realtimeSinceStartupAsDouble, scores, textureModel.Labels);
            TextureResultReady?.Invoke(LatestTexture);
        }
        public void ReportInputUnavailable(string reason) { InputStatus = reason; ResetResults(); }
        public void ResetResults()
        {
            if (inference != null) StopCoroutine(inference);
            inference = null; working = false;
            aggregateScores = null;
            HasResult = false; Latest = null; LatestTexture = null; ProcessedFrame = -1; processedGeneration = -1; nextTime = 0;
            StreamReset?.Invoke();
        }
        private void Update()
        {
            if (HasResult && Time.unscaledTime - LastProcessedTime > Mathf.Max(.5f, IntervalSeconds) * 3 + 1)
                ReportInputUnavailable("No recent image / previous result expired");
        }
        private void SetFailure(ClassifierState state, string detail)
        {
            State = state; ResetResults(); Status = (state == ClassifierState.LoadFailed ? "Load failed: " : "Infer failed: ") + detail;
            Debug.LogError("[IndependentFeatures] " + Status);
        }
        private void OnApplicationPause(bool value)
        {
            paused = value;
            if (value) { Shutdown(); State = ClassifierState.Paused; Status = "Paused"; }
            else Retry();
        }
        private void Shutdown()
        {
            if (loading != null) { StopCoroutine(loading); loading = null; }
            if (textureLoading != null) { StopCoroutine(textureLoading); textureLoading = null; }
            model?.Dispose(); model = null; ResetResults();
            textureModel?.Dispose(); textureModel = null; textureInput = null;
            if (ModelInputPreview) Destroy(ModelInputPreview); ModelInputPreview = null; preview = null;
        }
        private void OnDisable() { Shutdown(); State = ClassifierState.Stopped; Status = "Stopped"; }
    }
}
