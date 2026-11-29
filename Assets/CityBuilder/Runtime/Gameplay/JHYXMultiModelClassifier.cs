using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using IndependentFeatures.Recognition;
using UnityEngine;
using UnityEngine.Networking;

namespace CityBuilder
{
    [Serializable]
    public struct JHYXDetectionHit
    {
        public string modelId;
        public string label;
        public string buildingPool;
        public float confidence;
        public int tileCount;
    }

    [DefaultExecutionOrder(-40)]
    public sealed class JHYXMultiModelClassifier : MonoBehaviour
    {
        [Serializable]
        private sealed class ManifestRoot { public ManifestEntry[] models; }

        [Serializable]
        private sealed class ManifestEntry
        {
            public string id;
            public string tflite;
            public string labelsFile;
            public string[] labels;
        }

        private sealed class ModelSlot
        {
            public string id;
            public ElementClassifierModel model;
        }

        private sealed class LabelResult
        {
            public string label;
            public string modelId;
            public float confidence;
            public int tileCount;
        }

        [SerializeField] private string manifestPath = "Classifier/JHYX/models_manifest.json";
        [SerializeField, Min(0.1f)] private float intervalSeconds = 0.75f;
        [SerializeField, Range(1, 3)] private int gridSize = 1;
        [SerializeField, Range(0.05f, 0.95f)] private float hitThreshold = 0.35f;
        [SerializeField, Range(0.05f, 0.95f)] private float waterHitThreshold = 0.5f;
        [SerializeField, Range(1, 5)] private int maxHits = 3;

        private readonly List<ModelSlot> models = new List<ModelSlot>();
        private CityRecognitionController controller;
        private Coroutine loading;
        private Coroutine inference;
        private bool ready;
        private bool busy;
        private float nextClassifyTime;
        private long streamGeneration = -1;
        private float lastFrameAt = -100f;
        private bool paused;
        private readonly CompanionHistory history = new CompanionHistory();
        private string pendingTop;
        private int pendingTopCount;
        [SerializeField, Range(1, 5)] private int stabilityFrames = 2;

        public string Status { get; private set; } = "正在加载检测模型";
        public string TopLabel { get; private set; } = "-";
        public string TopLabelDisplay => DisplayObjectName(TopLabel);
        public string TopBuildingPool { get; private set; } = "-";
        public float TopConfidence { get; private set; }
        public JHYXDetectionHit[] LastHits { get; private set; } = Array.Empty<JHYXDetectionHit>();
        // UI recognition includes named objects that do not award a building pool (for example bins).
        public JHYXDetectionHit[] RecognizedObjects { get; private set; } = Array.Empty<JHYXDetectionHit>();
        public bool HasCurrentObjects => ready && !paused && Latest != null && RecognizedObjects.Length > 0 &&
            Time.realtimeSinceStartupAsDouble - Latest.CapturedAt <= Mathf.Max(2f, intervalSeconds * 3f) &&
            Time.unscaledTime - lastFrameAt <= 1f;
        public string[] LastBuildingPools { get; private set; } = Array.Empty<string>();
        public string HitsSummary { get; private set; } = "-";
        public int ModelCount => models.Count;
        public bool IsReady => ready;
        public Color[] LastPaletteColors { get; private set; } = Array.Empty<Color>();
        public ClassifierSample Latest { get; private set; }
        public CompanionProfile Profile { get; private set; }
        public event Action ResultUpdated;

        private void OnEnable()
        {
            ResolveController();
            if (controller) controller.ExtensionFrameReady += OnFrame;
            if (controller && controller.InputSource) controller.InputSource.Unavailable += ResetInput;
            loading = StartCoroutine(LoadModels());
        }

        private void OnDisable()
        {
            if (controller) controller.ExtensionFrameReady -= OnFrame;
            if (controller && controller.InputSource) controller.InputSource.Unavailable -= ResetInput;
            if (loading != null) StopCoroutine(loading);
            if (inference != null) StopCoroutine(inference);
            loading = null;
            inference = null;
            ready = false;
            busy = false;
            DisposeModels();
            ResetInput();
        }

        private void ResolveController()
        {
            if (!controller) controller = GetComponent<CityRecognitionController>();
            if (!controller) controller = FindObjectOfType<CityRecognitionController>();
        }

        private IEnumerator LoadModels()
        {
            Status = "正在加载检测模型";
            byte[] manifestBytes = null;
            string error = null;
            yield return ReadStreamingFile(manifestPath, bytes => manifestBytes = bytes, value => error = value);
            if (manifestBytes == null)
            {
                Fail(error ?? "模型清单不存在");
                yield break;
            }

            ManifestRoot manifest;
            try { manifest = JsonUtility.FromJson<ManifestRoot>(Encoding.UTF8.GetString(manifestBytes)); }
            catch (Exception exception) { Fail("模型清单格式错误: " + exception.Message); yield break; }
            if (manifest == null || manifest.models == null || manifest.models.Length == 0)
            {
                Fail("模型清单中没有模型");
                yield break;
            }

            for (int i = 0; i < manifest.models.Length; i++)
            {
                ManifestEntry entry = manifest.models[i];
                if (entry == null || string.IsNullOrEmpty(entry.tflite)) continue;

                byte[] modelBytes = null;
                string modelError = null;
                yield return ReadStreamingFile(CombinePath(manifestPath, entry.tflite), bytes => modelBytes = bytes, value => modelError = value);
                if (modelBytes == null)
                {
                    Debug.LogWarning("[JHYX] Skipping model " + entry.id + ": " + modelError);
                    continue;
                }

                string labelsText = entry.labels != null ? string.Join("\n", entry.labels) : null;
                if (!string.IsNullOrEmpty(entry.labelsFile))
                {
                    byte[] labelsBytes = null;
                    string labelsError = null;
                    yield return ReadStreamingFile(CombinePath(manifestPath, entry.labelsFile), bytes => labelsBytes = bytes, value => labelsError = value);
                    if (labelsBytes != null) labelsText = Encoding.UTF8.GetString(labelsBytes);
                    else Debug.LogWarning("[JHYX] " + entry.id + " labels file unavailable: " + labelsError);
                }

                try
                {
                    var model = new ElementClassifierModel(modelBytes, labelsText, 2, ClassifierInputRange.ZeroTo255);
                    if (entry.labels != null && !model.Labels.SequenceEqual(entry.labels, StringComparer.Ordinal))
                    {
                        model.Dispose();
                        throw new InvalidDataException("Label order does not match the model manifest.");
                    }
                    models.Add(new ModelSlot { id = string.IsNullOrEmpty(entry.id) ? Path.GetFileNameWithoutExtension(entry.tflite) : entry.id, model = model });
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[JHYX] Skipping model " + entry.id + ": " + exception.Message);
                }

                Status = $"已加载检测模型 {models.Count}/{manifest.models.Length}";
                yield return null;
            }

            if (models.Count == 0)
            {
                Fail("所有检测模型均加载失败");
                yield break;
            }

            ready = true;
            var labels = models.SelectMany(slot => slot.model.Labels).Distinct(StringComparer.Ordinal).ToArray();
            Profile = new CompanionProfile { id = "jhyx-multi-v1", gridSize = gridSize, intervalSeconds = intervalSeconds,
                inputRange = 1, labels = labels.Select((label, index) => new CompanionLabel {
                    index = index, label = label, pool = GetBuildingPool(label) == "disabled" ? "" : GetBuildingPool(label),
                    threshold = ThresholdFor(label) }).ToArray() };
            Status = $"检测就绪 · {models.Count} 个模型";
            loading = null;
            ResultUpdated?.Invoke();
        }

        private static string CombinePath(string manifest, string file)
        {
            string directory = Path.GetDirectoryName(manifest)?.Replace('\\', '/') ?? "";
            return string.IsNullOrEmpty(directory) ? file : directory + "/" + file;
        }

        private IEnumerator ReadStreamingFile(string relativePath, Action<byte[]> onSuccess, Action<string> onFailure)
        {
            string path = Path.Combine(Application.streamingAssetsPath, relativePath);
            if (!path.Contains("://")) path = new Uri(path).AbsoluteUri;
            using (var request = UnityWebRequest.Get(path))
            {
                yield return request.SendWebRequest();
                if (request.result == UnityWebRequest.Result.Success && request.downloadHandler?.data?.Length > 0)
                    onSuccess?.Invoke(request.downloadHandler.data);
                else
                    onFailure?.Invoke(request.error ?? "empty file");
            }
        }

        private void OnFrame(ClassifierFrame frame)
        {
            if (paused) return;
            lastFrameAt = Time.unscaledTime;
            if (streamGeneration != frame.StreamGeneration) { ResetInput(); streamGeneration = frame.StreamGeneration; }
            if (!ready || busy || Time.unscaledTime < nextClassifyTime || frame.Rgba == null) return;
            frame.Rgba = (byte[])frame.Rgba.Clone();
            frame.Pixels = null;
            busy = true;
            nextClassifyTime = Time.unscaledTime + Mathf.Max(0.1f, intervalSeconds);
            inference = StartCoroutine(Classify(frame));
        }

        private IEnumerator Classify(ClassifierFrame frame)
        {
            int grid = Mathf.Clamp(gridSize, 1, 3);
            var results = new Dictionary<string, LabelResult>(StringComparer.Ordinal);

            for (int m = 0; m < models.Count; m++)
            {
                ModelSlot slot = models[m];
                for (int tile = 0; tile < grid * grid; tile++)
                {
                    try
                    {
                        ClassifierPreprocess.Fill(frame, slot.model.Width, slot.model.Height, slot.model.Input,
                            null, grid, tile % grid, tile / grid, slot.model.InputRange);
                        slot.model.Invoke();
                        NormalizeScores(slot.model.Scores);
                        for (int i = 0; i < slot.model.Labels.Length; i++)
                        {
                            string label = slot.model.Labels[i];
                            float score = slot.model.Scores[i];
                            if (!results.TryGetValue(label, out LabelResult value))
                            {
                                value = new LabelResult { label = label, modelId = slot.id };
                                results.Add(label, value);
                            }
                            if (score > value.confidence)
                            {
                                value.confidence = score;
                                value.modelId = slot.id;
                            }
                            if (score >= ThresholdFor(label)) value.tileCount++;
                        }
                    }
                    catch (Exception exception)
                    {
                        Debug.LogWarning("[JHYX] Inference failed for " + slot.id + ": " + exception.Message);
                    }
                    yield return null;
                }
            }

            RecognizedObjects = results.Values
                .Where(value => value.confidence >= ThresholdFor(value.label))
                .OrderByDescending(value => value.confidence)
                .Take(Mathf.Clamp(maxHits, 1, 5))
                .Select(value => new JHYXDetectionHit { modelId = value.modelId, label = value.label,
                    buildingPool = GetBuildingPool(value.label), confidence = value.confidence, tileCount = value.tileCount }).ToArray();

            var ranked = results.Values
                .Where(value => GetBuildingPool(value.label) != "disabled" && value.confidence >= ThresholdFor(value.label))
                .OrderByDescending(value => value.confidence)
                .ToArray();
            var kept = new List<LabelResult>();
            // Match the handoff: prefer different building pools before adding more labels from the same pool.
            foreach (var value in ranked)
                if (kept.Count < maxHits && !kept.Any(other => GetBuildingPool(other.label) == GetBuildingPool(value.label))) kept.Add(value);
            foreach (var value in ranked)
                if (kept.Count < maxHits && !kept.Contains(value)) kept.Add(value);
            LastHits = kept.Select(value => new JHYXDetectionHit
            {
                modelId = value.modelId,
                label = value.label,
                buildingPool = GetBuildingPool(value.label),
                confidence = value.confidence,
                tileCount = value.tileCount
            }).ToArray();
            LastBuildingPools = LastHits.Select(hit => hit.buildingPool)
                .Where(pool => !string.IsNullOrEmpty(pool) && pool != "disabled")
                .Distinct(StringComparer.Ordinal).ToArray();
            string rawTop = LastHits.Length > 0 ? LastHits[0].label : "-";
            if (pendingTop == rawTop) pendingTopCount++; else { pendingTop = rawTop; pendingTopCount = 1; }
            if (rawTop == "-" || TopLabel == "-" || TopLabel == rawTop || pendingTopCount >= stabilityFrames)
            {
                TopLabel = rawTop;
                TopConfidence = LastHits.Length > 0 ? LastHits[0].confidence : 0f;
                TopBuildingPool = LastHits.Length > 0 ? LastHits[0].buildingPool : "-";
            }
            HitsSummary = LastHits.Length == 0 ? "-" : string.Join(" · ", LastHits.Select(hit => hit.label));
            LastPaletteColors = CompanionPalette.Extract(frame);
            var scores = Profile.labels.Select(rule => results.TryGetValue(rule.label, out var result) ? result.confidence : 0f).ToArray();
            Latest = new ClassifierSample(frame.Id, frame.StreamGeneration, frame.Timestamp, Time.realtimeSinceStartupAsDouble,
                scores, diagnostics: "EasyAR multi-model RGB 0..255", palette: LastPaletteColors, profileId: Profile.id);
            history.Add(Latest);
            Status = $"检测完成 · {models.Count} 个模型 · 命中 {LastHits.Length} 项";
            busy = false;
            inference = null;
            ResultUpdated?.Invoke();
        }

        private float ThresholdFor(string label) => IsWaterLabel(label) ? waterHitThreshold : hitThreshold;

        public EnvironmentSnapshot CaptureEnvironment() => history.Freeze(Time.realtimeSinceStartupAsDouble, Profile,
            ready && !paused && controller && controller.InputSource && controller.InputSource.Available);

        private void Update()
        {
            if (Latest != null && (Time.unscaledTime - lastFrameAt > 1f ||
                Time.realtimeSinceStartupAsDouble - Latest.CapturedAt > Mathf.Max(2f, intervalSeconds * 3f))) ResetInput();
        }

        private void OnApplicationPause(bool value) { paused = value; if (value) ResetInput(); }

        private void ResetInput()
        {
            if (inference != null) StopCoroutine(inference);
            inference = null; busy = false; nextClassifyTime = 0f;
            history.Clear(); Latest = null; pendingTop = null; pendingTopCount = 0;
            TopLabel = "-"; TopConfidence = 0f; TopBuildingPool = "-";
            LastHits = Array.Empty<JHYXDetectionHit>(); LastBuildingPools = Array.Empty<string>();
            RecognizedObjects = Array.Empty<JHYXDetectionHit>();
            LastPaletteColors = Array.Empty<Color>(); HitsSummary = "-";
        }

        public static string DisplayObjectName(string label)
        {
            if (string.IsNullOrWhiteSpace(label) || label == "-") return "";
            string name = label.Trim().TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
            switch (name)
            {
                case "座椅": return "椅子";
                case "售卖机": return "自动售卖机";
                case "石礅": return "石墩";
                default: return name;
            }
        }

        public static string DisplayObjectType(string label)
        {
            switch (label)
            {
                case "垃圾桶": return "公共设施";
                case "黑天鹅": return "动物";
                case "物质塔": return "建筑物";
                case "天": return "天空";
            }
            switch (GetBuildingPool(label))
            {
                case "plants": case "flowers": case "trees": return "植物";
                case "chairs": case "wood": return "家具";
                case "gray-floor": case "stone-path": case "track": case "brick": return "地面或路面";
                case "utility": return "公共设施";
                case "stone": return "石头";
                case "water": return "水体";
                case "indoor-props": return "日常物品";
                default: return "环境物体";
            }
        }

        private static bool IsWaterLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return false;
            string value = label.Trim().ToLowerInvariant();
            return value.Contains("水") || value == "water" || value.Contains("red_bean");
        }

        private static void NormalizeScores(float[] scores)
        {
            float sum = 0f;
            float max = float.NegativeInfinity;
            bool probabilities = true;
            for (int i = 0; i < scores.Length; i++)
            {
                float value = scores[i];
                if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidOperationException("Non-finite model score.");
                sum += value;
                max = Mathf.Max(max, value);
                probabilities &= value >= 0f && value <= 1f;
            }
            if (probabilities && sum > 0.95f && sum < 1.05f) return;

            sum = 0f;
            for (int i = 0; i < scores.Length; i++)
            {
                scores[i] = Mathf.Exp(Mathf.Clamp(scores[i] - max, -80f, 0f));
                sum += scores[i];
            }
            if (sum <= 0f) return;
            for (int i = 0; i < scores.Length; i++) scores[i] /= sum;
        }

        private static string GetBuildingPool(string label)
        {
            if (string.IsNullOrEmpty(label)) return "disabled";
            string value = label.Trim();
            switch (value)
            {
                case "绿植": case "灌木丛": case "草地": case "细长草地": case "小灌木": return "plants";
                case "座椅": case "座椅1": case "座椅3": case "座椅4": case "小沙发1": case "小沙发2": return "chairs";
                case "桌": case "木桌2": case "平白桌": case "红木桌1": case "白圆桌1": return "wood";
                case "树": case "树2": case "木桩": case "小木桩": case "树底": case "树皮": return "trees";
                case "跑道": return "track";
                case "花": case "花1": case "花2": case "花3": return "flowers";
                case "地毯": case "地毯1": case "室内地面": case "室内地面指示": case "电梯地面": case "平滑地面1": return "gray-floor";
                case "栏杆": case "管道": case "消防栓": case "井盖": case "路障": case "路牌": case "救生圈": return "utility";
                case "石头": case "石礅": case "石礅1": return "stone";
                case "石块地面": case "石头地面": case "水泥路": case "方石头路面2": case "长石块地面": case "长石块地面2": case "方石块地面": return "stone-path";
                case "水面": return "water";
                case "书架1": case "台灯1": case "售卖机": case "键盘": case "路灯": case "小路灯": case "剪刀": case "旗子": return "indoor-props";
                case "砖": case "砖路": case "砖墙": return "brick";
                case "垃圾桶": case "黑天鹅": case "物质塔": case "天": return "disabled";
            }
            if (value.Contains("草地") || value.Contains("灌木") || value.Contains("绿植")) return "plants";
            if (value.Contains("椅") || value.Contains("沙发")) return "chairs";
            if (value.Contains("桌") || value.Contains("木纹") || value.Contains("红木")) return "wood";
            if (value.Contains("树") || value.Contains("树皮") || value.Contains("木桩")) return "trees";
            if (value.Contains("花")) return "flowers";
            if (value.Contains("地毯") || value.Contains("地面")) return "gray-floor";
            if (value.Contains("栏杆") || value.Contains("消防") || value.Contains("路障") || value.Contains("井盖")) return "utility";
            if (value.Contains("石")) return "stone-path";
            if (IsWaterLabel(value)) return "water";
            return "disabled";
        }

        private void Fail(string message)
        {
            ready = false;
            Status = "检测模型错误: " + message;
            Debug.LogError("[JHYX] " + Status);
            ResultUpdated?.Invoke();
        }

        private void DisposeModels()
        {
            foreach (ModelSlot slot in models) slot.model?.Dispose();
            models.Clear();
        }
    }
}
