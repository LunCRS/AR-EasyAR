using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("DA_Assets.Shared.Editor.Tests")]

namespace DA_Assets.Tools
{
    internal enum SpriteRemovalCandidateKind
    {
        Unused,
        PotentialDynamicUsage
    }

    internal sealed class SpriteRemovalCandidate
    {
        public string Path;
        public bool Selected;
        public SpriteRemovalCandidateKind Kind;
        public IReadOnlyList<AssetDynamicUsageRisk> DynamicRisks;

        public string RiskSignature => string.Join(
            "|",
            DynamicRisks
                .OrderBy(risk => risk.Kind)
                .ThenBy(risk => risk.Detail, StringComparer.OrdinalIgnoreCase)
                .Select(risk => $"{risk.Kind}:{risk.Detail}"));
    }

    internal sealed class SpriteRemovalPreview
    {
        public IReadOnlyList<SpriteRemovalCandidate> Candidates;
        public int TotalCount;
        public int UsedCount;
        public int UnusedCount;
        public int DynamicRiskCount;
    }

    internal static class SpriteRemovalPreviewBuilder
    {
        public static SpriteRemovalPreview Build(
            IReadOnlyCollection<string> candidatePaths,
            AssetUsageScanResult scanResult)
        {
            Dictionary<string, IReadOnlyList<AssetDynamicUsageRisk>> risksByPath =
                scanResult.DynamicRisks
                    .GroupBy(risk => risk.CandidatePath, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        group => group.Key,
                        group => (IReadOnlyList<AssetDynamicUsageRisk>)group.ToArray(),
                        StringComparer.OrdinalIgnoreCase);

            List<SpriteRemovalCandidate> candidates = new List<SpriteRemovalCandidate>();
            int usedCount = 0;
            int unusedCount = 0;
            int dynamicRiskCount = 0;

            foreach (string path in candidatePaths.OrderBy(
                         path => path,
                         StringComparer.OrdinalIgnoreCase))
            {
                if (scanResult.UsedPaths.Contains(path))
                {
                    usedCount++;
                    continue;
                }

                risksByPath.TryGetValue(
                    path,
                    out IReadOnlyList<AssetDynamicUsageRisk> dynamicRisks);
                dynamicRisks ??= Array.Empty<AssetDynamicUsageRisk>();

                bool hasDynamicRisk = dynamicRisks.Count > 0;
                if (hasDynamicRisk)
                    dynamicRiskCount++;
                else
                    unusedCount++;

                candidates.Add(new SpriteRemovalCandidate
                {
                    Path = path,
                    Selected = !hasDynamicRisk,
                    Kind = hasDynamicRisk
                        ? SpriteRemovalCandidateKind.PotentialDynamicUsage
                        : SpriteRemovalCandidateKind.Unused,
                    DynamicRisks = dynamicRisks
                });
            }

            return new SpriteRemovalPreview
            {
                Candidates = candidates,
                TotalCount = candidatePaths.Count,
                UsedCount = usedCount,
                UnusedCount = unusedCount,
                DynamicRiskCount = dynamicRiskCount
            };
        }
    }
}
