using System;
using System.Collections.Generic;

namespace IndependentFeatures.Recognition
{
    public enum BuildingPool { Unrecognized = -1, Rock, Tidecity, Forest, Road, Mechanical }

    public sealed class CityRecognitionResult
    {
        public double LockedAt { get; }
        public int SampleCount { get; }
        public BuildingPool Pool { get; }
        public string Reason { get; }
        public IReadOnlyList<double> ClassSums { get; }
        public IReadOnlyList<double> PoolSums { get; }
        public CityRecognitionResult(double lockedAt, int count, BuildingPool pool, string reason, double[] sums, double[] pools)
        {
            LockedAt = lockedAt; SampleCount = count; Pool = pool; Reason = reason;
            ClassSums = Array.AsReadOnly((double[])sums.Clone()); PoolSums = Array.AsReadOnly((double[])pools.Clone());
        }
        public string DisplayName => Pool == BuildingPool.Rock ? "Rock（岩层遗城）" :
            Pool == BuildingPool.Tidecity ? "Tidecity（潮汐之城）" : Pool == BuildingPool.Forest ? "Forest（林间聚落）" :
            Pool == BuildingPool.Road ? "Road（路面）" : Pool == BuildingPool.Mechanical ? "Mechanical（机械类）" : "采样不足/未识别";
    }

    // All times are local monotonic Unity seconds, including completion and successful lock.
    public sealed class CityRecognitionWindow
    {
        public static readonly IReadOnlyList<string> ExpectedLabels = Array.AsReadOnly(new[] {
            "stone", "water", "leaf", "black cat", "grass", "road", "stone wall", "fire shua", "tree gan", "mail xiang" });
        private readonly List<ClassifierSample> samples = new List<ClassifierSample>();
        private double warmupStart = double.NaN;
        private long generation = -1, lastFrame = -1;
        public static bool LabelsMatch(IReadOnlyList<string> labels)
        {
            if (labels == null || labels.Count != ExpectedLabels.Count) return false;
            for (int i = 0; i < labels.Count; i++) if (labels[i] != ExpectedLabels[i]) return false;
            return true;
        }
        public void Clear() { samples.Clear(); warmupStart = double.NaN; generation = -1; lastFrame = -1; }
        private static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
        public bool Add(ClassifierSample sample)
        {
            if (sample == null || sample.Scores.Count != 10 || !Finite(sample.CapturedAt) || !Finite(sample.CompletedAt) ||
                sample.CapturedAt > sample.CompletedAt) return false;
            for (int i = 0; i < 10; i++) if (!Finite(sample.Scores[i])) return false;
            if (sample.StreamGeneration < generation) return false;
            if (generation != sample.StreamGeneration) { Clear(); generation = sample.StreamGeneration; }
            if (sample.FrameId <= lastFrame || (samples.Count > 0 && sample.CapturedAt < samples[samples.Count - 1].CapturedAt)) return false;
            lastFrame = sample.FrameId;
            if (double.IsNaN(warmupStart)) warmupStart = sample.CapturedAt;
            samples.Add(sample); Prune(sample.CompletedAt); return true;
        }
        public void Prune(double now) => samples.RemoveAll(s => s.CapturedAt < now - 1.0);
        public CityRecognitionResult Freeze(double t0, bool modelReady, double minimumPoolMean = 0)
        {
            var sums = new double[10]; int count = 0;
            foreach (var sample in samples)
            {
                if (sample.CapturedAt < t0 - 1.0 || sample.CapturedAt > t0 || sample.CompletedAt > t0) continue;
                count++; for (int i = 0; i < 10; i++) sums[i] += sample.Scores[i];
            }
            var pools = new[] { sums[0] + sums[6], sums[1], sums[2] + sums[4] + sums[8], sums[5], sums[7] };
            string reason = !modelReady ? "模型未就绪" : double.IsNaN(warmupStart) || t0 - warmupStart < 1.0 ?
                "尚未完成 1 秒预热" : count == 0 ? "锁定前 1 秒无有效样本" : null;
            int best = 0; for (int i = 1; i < pools.Length; i++) if (pools[i] > pools[best]) best = i;
            if (reason == null && pools[best] / count < minimumPoolMean) reason = "池均分低于阈值";
            return new CityRecognitionResult(t0, count, reason == null ? (BuildingPool)best : BuildingPool.Unrecognized, reason, sums, pools);
        }
    }
}
