using System;
using System.Linq;
using IndependentFeatures.Recognition;
using UnityEngine;

namespace CityBuilder
{
    [Serializable]
    public struct JHYXDetectionHit
    {
        public string modelId, label, buildingPool;
        public float confidence;
        public int tileCount;
    }

    // Retain the serialized component GUID and API. The shared EasyAR service now
    // runs the single 40-class model; legacy manifests never start a second interpreter.
    [DefaultExecutionOrder(-40)]
    public sealed class JHYXMultiModelClassifier : MonoBehaviour
    {
        private CityRecognitionController controller;
        private ElementClassifierService source;
        private readonly CompanionHistory history = new CompanionHistory();
        public CompanionProfile Profile { get; private set; }
        public ClassifierSample Latest { get; private set; }
        public bool IsReady => source && source.ModelReady && source.ProfileId == Profile?.id;
        public int ModelCount => IsReady ? 1 : 0;
        public string Status => source ? source.Status : "等待 EasyAR 分类服务";
        public string TopLabel { get; private set; } = "-";
        public string TopLabelDisplay => DisplayObjectName(TopLabel);
        public string TopBuildingPool { get; private set; } = "-";
        public float TopConfidence { get; private set; }
        public JHYXDetectionHit[] LastHits { get; private set; } = Array.Empty<JHYXDetectionHit>();
        public JHYXDetectionHit[] RecognizedObjects { get; private set; } = Array.Empty<JHYXDetectionHit>();
        public string[] LastBuildingPools { get; private set; } = Array.Empty<string>();
        public Color[] LastPaletteColors { get; private set; } = Array.Empty<Color>();
        public string HitsSummary { get; private set; } = "-";
        public bool HasCurrentObjects => IsReady && Latest != null && RecognizedObjects.Length > 0 &&
            Time.realtimeSinceStartupAsDouble - Latest.CapturedAt <= 2.25 &&
            controller && controller.InputSource && controller.InputSource.Available;
        public event Action ResultUpdated;

        private void OnEnable()
        {
            controller = GetComponent<CityRecognitionController>();
            source = controller ? controller.Classifier : GetComponent<ElementClassifierService>();
            Profile = CompanionProfile.Load();
            if (!source) return;
            source.ResultReady += OnResult;
            source.StreamReset += ResetInput;
        }
        private void OnDisable()
        {
            if (source) { source.ResultReady -= OnResult; source.StreamReset -= ResetInput; }
            ResetInput();
        }
        private void Update()
        {
            if (Latest != null && (!IsReady || !controller || !controller.InputSource ||
                !controller.InputSource.Available || Time.realtimeSinceStartupAsDouble - Latest.CapturedAt > 2.25)) ResetInput();
        }
        private void OnResult(ClassifierSample sample)
        {
            if (sample.ProfileId != Profile.id || sample.Scores.Count != Profile.labels.Length) return;
            Latest = sample; history.Add(sample);
            RecognizedObjects = sample.TopIndices(sample.Scores.Count)
                .Where(i => sample.Scores[i] >= Profile.labels[i].threshold).Take(3)
                .Select(i => Hit(sample, i)).ToArray();
            LastHits = sample.TopIndices(sample.Scores.Count)
                .Where(i => !string.IsNullOrEmpty(Profile.labels[i].pool) && sample.Scores[i] >= Profile.labels[i].threshold)
                .Take(3).Select(i => Hit(sample, i)).ToArray();
            TopLabel = LastHits.Length > 0 ? LastHits[0].label : "-";
            TopConfidence = LastHits.Length > 0 ? LastHits[0].confidence : 0;
            TopBuildingPool = LastHits.Length > 0 ? LastHits[0].buildingPool : "-";
            LastBuildingPools = LastHits.Select(hit => hit.buildingPool).Distinct(StringComparer.Ordinal).ToArray();
            LastPaletteColors = sample.Palette.ToArray();
            HitsSummary = LastHits.Length > 0 ? string.Join(" · ", LastHits.Select(hit => hit.label)) : "-";
            ResultUpdated?.Invoke();
        }
        private JHYXDetectionHit Hit(ClassifierSample sample, int i) => new JHYXDetectionHit {
            modelId = Profile.id, label = Profile.labels[i].label,
            buildingPool = string.IsNullOrEmpty(Profile.labels[i].pool) ? "disabled" : Profile.labels[i].pool,
            confidence = sample.Scores[i], tileCount = sample.TileCounts[i]
        };
        public EnvironmentSnapshot CaptureEnvironment() => history.Freeze(Time.realtimeSinceStartupAsDouble, Profile,
            IsReady && controller && controller.InputSource && controller.InputSource.Available);
        private void ResetInput()
        {
            history.Clear(); Latest = null; TopLabel = "-"; TopBuildingPool = "-"; TopConfidence = 0;
            LastHits = Array.Empty<JHYXDetectionHit>(); RecognizedObjects = Array.Empty<JHYXDetectionHit>();
            LastBuildingPools = Array.Empty<string>(); LastPaletteColors = Array.Empty<Color>(); HitsSummary = "-";
            ResultUpdated?.Invoke();
        }
        private static CompanionProfile mapping;
        public static string GetBuildingPool(string label)
        {
            if (string.IsNullOrWhiteSpace(label)) return "disabled";
            if (mapping == null) mapping = CompanionProfile.Load();
            string pool = mapping.labels.FirstOrDefault(rule => rule.label == label.Trim())?.pool;
            return string.IsNullOrEmpty(pool) ? "disabled" : pool;
        }
        public static string DisplayObjectName(string label) => string.IsNullOrWhiteSpace(label) || label == "-" ? "" : label.Trim();
        public static string DisplayObjectType(string label)
        {
            switch (GetBuildingPool(label))
            {
                case "plants": case "flowers": case "trees": return "植物";
                case "chairs": case "wood": return "家具";
                case "gray-floor": case "stone-path": return "地面或路面";
                case "utility": case "outdoor-props": return "公共设施";
                case "stone": return "石头";
                case "water": return "水体";
                case "indoor-props": return "日常物品";
                case "vehicles": return "交通工具";
                case "sports": return "运动设施";
                case "storefront": return "店铺建筑";
                default: return "环境物体";
            }
        }
    }
}
