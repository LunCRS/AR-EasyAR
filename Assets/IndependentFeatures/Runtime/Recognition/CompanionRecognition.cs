using System;
using System.Collections.Generic;
using UnityEngine;

namespace IndependentFeatures.Recognition
{
    [Serializable] public sealed class CompanionLabel
    {
        public int index;
        public string label, pool;
        public float threshold;
    }
    [Serializable] public sealed class CompanionProfile
    {
        public string id;
        public string modelFile;
        public string labelsFile;
        public int inputRange;
        public int gridSize;
        public float intervalSeconds;
        public CompanionLabel[] labels;
        public ClassifierInputRange InputRange => inputRange == 1 ? ClassifierInputRange.ZeroTo255 : ClassifierInputRange.ZeroToOne;
        public const string CurrentResource = "CityBuilderRecognition/jhyx40";
        public static CompanionProfile Load(string resourceName = CurrentResource)
        {
            var asset = Resources.Load<TextAsset>(resourceName);
            if (asset == null) throw new InvalidOperationException("Missing recognition profile: " + resourceName);
            var profile = JsonUtility.FromJson<CompanionProfile>(asset.text);
            if (profile == null || profile.labels == null || profile.labels.Length == 0)
                throw new InvalidOperationException("Invalid recognition profile: " + resourceName);
            return profile;
        }
        public static string PoolName(string id)
        {
            switch (id)
            {
                case "plants": return "绿植池";
                case "chairs": return "椅子池";
                case "wood": return "桌池";
                case "trees": return "树木池";
                case "track": return "跑道池";
                case "flowers": return "花池";
                case "gray-floor": return "灰地地毯池";
                case "utility": return "栏杆管道消防池";
                case "stone": return "石头池";
                case "stone-path": return "石头路池";
                case "water": return "水池";
                case "indoor-props": return "室内道具池";
                case "brick": return "砖池";
                case "vehicles": return "交通工具池";
                case "sports": return "运动设施池";
                case "outdoor-props": return "室外设施池";
                case "storefront": return "室外建筑池";
                case "stairs": return "台阶池";
                default: return id;
            }
        }
        public bool Matches(string[] actual)
        {
            if (actual == null || actual.Length != labels.Length) return false;
            for (int i = 0; i < actual.Length; i++) if (actual[i] != labels[i].label || labels[i].index != i) return false;
            return true;
        }
    }

    public sealed class EnvironmentSnapshot
    {
        public double At;
        public int Samples;
        public string Status;
        public Color[] Palette = Array.Empty<Color>();
        public readonly Dictionary<string, float> Pools = new Dictionary<string, float>();
        public readonly List<int> Hits = new List<int>();
        public float[] Scores;
        public readonly Dictionary<string,float> Labels = new Dictionary<string,float>();
        public string ProfileId;
    }

    // The window owns only immutable model results, never borrowed EasyAR camera buffers.
    public sealed class CompanionHistory
    {
        private readonly List<ClassifierSample> samples = new List<ClassifierSample>();
        public void Clear() => samples.Clear();
        public void Add(ClassifierSample sample)
        {
            if (sample == null || sample.Scores.Count == 0) return;
            foreach (float value in sample.Scores) if (float.IsNaN(value) || float.IsInfinity(value) || value < 0) return;
            if (samples.Count > 0 && (samples[samples.Count - 1].StreamGeneration != sample.StreamGeneration || samples[samples.Count - 1].ProfileId != sample.ProfileId)) Clear();
            if (samples.Count > 0 && (samples[samples.Count-1].FrameId >= sample.FrameId || samples[samples.Count-1].CapturedAt > sample.CapturedAt)) return;
            samples.Add(sample);
            samples.RemoveAll(s => s.CapturedAt < sample.CapturedAt - 2);
        }
        public EnvironmentSnapshot Freeze(double at, CompanionProfile profile, bool available)
        {
            int count = profile != null && profile.labels != null ? profile.labels.Length : 0;
            var result = new EnvironmentSnapshot { At = at, ProfileId = profile?.id, Scores = new float[count], Status = "过去一秒暂无有效识别，请稍后重试" };
            if (!available) return result;
            ClassifierSample last = null;
            foreach (var sample in samples)
            {
                if (sample.Scores.Count != count || sample.ProfileId != profile?.id) continue;
                if (sample.CapturedAt < at - 1 || sample.CapturedAt > at || sample.CompletedAt > at) continue;
                result.Samples++; last = sample;
                int n = Math.Min(result.Scores.Length, sample.Scores.Count);
                for (int i = 0; i < n; i++) result.Scores[i] += sample.Scores[i];
            }
            if (last == null) return result;
            result.Palette = new Color[last.Palette.Count];
            for (int i = 0; i < result.Palette.Length; i++) result.Palette[i] = last.Palette[i];
            var order = new List<int>();
            for (int i = 0; i < result.Scores.Length; i++) { result.Scores[i] /= result.Samples; order.Add(i); }
            order.Sort((a,b) => { int c = result.Scores[b].CompareTo(result.Scores[a]); return c != 0 ? c : a.CompareTo(b); });
            foreach (int i in order)
            {
                var rule = profile.labels[i];
                if (string.IsNullOrEmpty(rule.pool) || result.Scores[i] < rule.threshold) continue;
                result.Hits.Add(i);
                result.Labels[rule.label] = result.Scores[i];
                if (!result.Pools.TryGetValue(rule.pool, out float score) || score < result.Scores[i])
                    result.Pools[rule.pool] = result.Scores[i];
                if (result.Hits.Count == 3) break;
            }
            result.Status = result.Hits.Count == 0 ? "未识别到符合阈值的环境" : "";
            foreach (int i in result.Hits) result.Status += profile.labels[i].label + $" {result.Scores[i]:P0}  ";
            return result;
        }
    }

    public static class CompanionPalette
    {
        public static Color[] Extract(ClassifierFrame frame)
        {
            var rgb = new float[72 * 72 * 3]; var pixels = new Color32[72 * 72];
            ClassifierPreprocess.Fill(frame, 72, 72, rgb, pixels);
            var counts = new int[144]; var sums = new Vector3[144];
            foreach (Color pixel in pixels)
            {
                Color.RGBToHSV(pixel, out float h, out float s, out float v);
                if (v < .08f) continue;
                int bin = Mathf.Min(15, (int)(h * 16)) * 9 + Mathf.Min(2, (int)(s * 3)) * 3 + Mathf.Min(2, (int)(v * 3));
                counts[bin]++; sums[bin] += new Vector3(pixel.r, pixel.g, pixel.b);
            }
            var ranked = new List<(Color color,int count)>();
            for (int i = 0; i < counts.Length; i++) if (counts[i] >= 3) ranked.Add((Mean(sums[i],counts[i]),counts[i]));
            if (ranked.Count == 0)
            {
                // Same fallback as the loose Assets classifier: mean color of each grid tile.
                var tileSums = new Vector3[9]; var tileCounts = new int[9];
                for (int y=0;y<72;y++) for (int x=0;x<72;x++)
                {
                    Color c=pixels[y*72+x]; int tile=(y/24)*3+x/24;
                    tileSums[tile]+=new Vector3(c.r,c.g,c.b);tileCounts[tile]++;
                }
                for (int i=0;i<9;i++) ranked.Add((Mean(tileSums[i],tileCounts[i]),1));
            }
            ranked.Sort((a,b) => b.count.CompareTo(a.count));
            var colors = new List<Color>();
            foreach (var bin in ranked)
            {
                var color = bin.color;
                if (colors.Exists(other => Distance(other, color) < .12f)) continue;
                colors.Add(color); if (colors.Count == 3) break;
            }
            Color dominant=colors.Count>0 ? colors[0] : Color.gray;
            var contrast=new List<Color>();
            foreach (var bin in ranked)
            {
                Color c=bin.color;
                if (colors.Exists(other => Distance(other,c) < .10f)) continue;
                contrast.Add(c);
            }
            contrast.Sort((a,b) => Distance(b,dominant).CompareTo(Distance(a,dominant)));
            for (int i=0;i<Mathf.Min(2,contrast.Count);i++) colors.Add(contrast[i]);
            if (colors.Count==0) colors.Add(Color.gray);
            return colors.ToArray();
        }
        private static Color Mean(Vector3 sum, int count) => new Color(sum.x/count, sum.y/count, sum.z/count);
        private static float Distance(Color a, Color b)
        {
            Color.RGBToHSV(a,out float ah,out float ass,out float av); Color.RGBToHSV(b,out float bh,out float bs,out float bv);
            float h = Mathf.Abs(ah-bh); h = Mathf.Min(h,1-h);
            return h * 2 + Mathf.Abs(ass-bs) * .2f + Mathf.Abs(av-bv) * .45f;
        }
    }
}
