using System;
using System.Collections.Generic;

namespace IndependentFeatures.Recognition
{
    // A texture result is deliberately a separate channel from city classification.
    public sealed class TextureClassifierSample
    {
        public long FrameId { get; }
        public long StreamGeneration { get; }
        public double CapturedAt { get; }
        public double CompletedAt { get; }
        public IReadOnlyList<float> Scores { get; }
        public IReadOnlyList<string> Labels { get; }
        public bool HasResult => Scores.Count > 0 && Labels.Count == Scores.Count;

        public TextureClassifierSample(long frameId, long generation, double capturedAt, double completedAt,
            float[] scores, string[] labels)
        {
            FrameId = frameId; StreamGeneration = generation; CapturedAt = capturedAt; CompletedAt = completedAt;
            Scores = Array.AsReadOnly((float[])scores.Clone());
            Labels = Array.AsReadOnly((string[])labels.Clone());
        }
    }

    // Owns its scores. Never retains a camera packet, texture or native object.
    public sealed class ClassifierSample
    {
        public long FrameId { get; }
        public long StreamGeneration { get; }
        public double CapturedAt { get; }
        public double CompletedAt { get; }
        public IReadOnlyList<float> Scores { get; }
        public float InferenceMilliseconds { get; }
        public string Diagnostics { get; }
        public string ProfileId { get; }
        public IReadOnlyList<int> TileCounts { get; }
        public IReadOnlyList<UnityEngine.Color> Palette { get; }
        public IReadOnlyList<float> TextureScores { get; }
        public IReadOnlyList<string> TextureLabels { get; }
        public bool HasTextureResult => TextureScores.Count > 0 && TextureLabels.Count == TextureScores.Count;
        public ClassifierSample(long frameId, long generation, double capturedAt, double completedAt,
            float[] scores, float milliseconds = 0, string diagnostics = null, int[] tileCounts = null, UnityEngine.Color[] palette = null,
            string profileId = null, float[] textureScores = null, string[] textureLabels = null)
        {
            FrameId = frameId; StreamGeneration = generation; CapturedAt = capturedAt; CompletedAt = completedAt;
            Scores = Array.AsReadOnly((float[])scores.Clone());
            InferenceMilliseconds = milliseconds; Diagnostics = diagnostics; ProfileId = profileId;
            TileCounts = Array.AsReadOnly(tileCounts == null ? new int[scores.Length] : (int[])tileCounts.Clone());
            Palette = Array.AsReadOnly(palette == null ? new UnityEngine.Color[0] : (UnityEngine.Color[])palette.Clone());
            TextureScores = Array.AsReadOnly(textureScores == null ? new float[0] : (float[])textureScores.Clone());
            TextureLabels = Array.AsReadOnly(textureLabels == null ? new string[0] : (string[])textureLabels.Clone());
        }
        public int[] TopIndices(int count = 3)
        {
            var indices = new int[Scores.Count];
            for (int i = 0; i < indices.Length; i++) indices[i] = i;
            Array.Sort(indices, (a, b) => { int order = Scores[b].CompareTo(Scores[a]); return order != 0 ? order : a.CompareTo(b); });
            Array.Resize(ref indices, Math.Min(Math.Max(0, count), indices.Length));
            return indices;
        }
    }
}
