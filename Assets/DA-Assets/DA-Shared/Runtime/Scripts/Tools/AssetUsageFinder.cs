#if UNITY_EDITOR
using DA_Assets.Extensions;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace DA_Assets
{
    public enum AssetUsageKind
    {
        SerializedDependency,
        AddressableEntry,
        AddressableDependency
    }

    public enum AssetDynamicUsageRiskKind
    {
        Resources,
        StreamingAssets,
        Gizmos,
        EditorDefaultResources,
        AssetBundle
    }

    public sealed class AssetUsageReference
    {
        public string CandidatePath;
        public string ReferrerPath;
        public string ReferrerGuid;
        public string ReferrerType;
        public AssetUsageKind Kind;
        public string AddressableGroup;
        public string AddressKey;
        public string[] AddressLabels;
    }

    public sealed class AssetUsageScanIssue
    {
        public string Source;
        public string AssetPath;
        public string Message;
    }

    public sealed class AssetDynamicUsageRisk
    {
        public string CandidatePath;
        public AssetDynamicUsageRiskKind Kind;
        public string Detail;
    }

    public sealed class AssetUsageScanResult
    {
        private readonly HashSet<string> _usedPaths =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private readonly List<AssetUsageReference> _references =
            new List<AssetUsageReference>();

        private readonly List<AssetUsageScanIssue> _issues =
            new List<AssetUsageScanIssue>();

        private readonly List<AssetDynamicUsageRisk> _dynamicRisks =
            new List<AssetDynamicUsageRisk>();

        private readonly HashSet<string> _referenceKeys =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _dynamicRiskKeys =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyCollection<string> UsedPaths => _usedPaths;
        public IReadOnlyList<AssetUsageReference> References => _references;
        public IReadOnlyList<AssetUsageScanIssue> Issues => _issues;
        public IReadOnlyList<AssetDynamicUsageRisk> DynamicRisks => _dynamicRisks;
        public bool IsComplete => _issues.Count == 0;

        internal void AddUsedPath(string path)
        {
            if (!string.IsNullOrEmpty(path))
            {
                _usedPaths.Add(path.ToUnityPath());
            }
        }

        internal void AddReference(AssetUsageReference usageReference)
        {
            if (usageReference == null)
                return;

            string key = string.Join(
                "|",
                usageReference.CandidatePath,
                usageReference.ReferrerPath,
                usageReference.Kind,
                usageReference.AddressableGroup,
                usageReference.AddressKey);

            if (!_referenceKeys.Add(key))
                return;

            _references.Add(usageReference);
            AddUsedPath(usageReference.CandidatePath);
        }

        internal void AddIssue(string source, string assetPath, Exception exception)
        {
            AddIssue(source, assetPath, exception?.Message ?? "Unknown error.");
        }

        internal void AddIssue(string source, string assetPath, string message)
        {
            _issues.Add(new AssetUsageScanIssue
            {
                Source = source,
                AssetPath = assetPath,
                Message = string.IsNullOrEmpty(message) ? "Unknown error." : message
            });
        }

        internal void AddDynamicRisk(
            string candidatePath,
            AssetDynamicUsageRiskKind kind,
            string detail)
        {
            string normalizedPath = candidatePath.ToUnityPath();
            string key = $"{normalizedPath}|{kind}";

            if (string.IsNullOrEmpty(normalizedPath) || !_dynamicRiskKeys.Add(key))
                return;

            _dynamicRisks.Add(new AssetDynamicUsageRisk
            {
                CandidatePath = normalizedPath,
                Kind = kind,
                Detail = detail
            });
        }
    }

    public static class AssetUsageFinder
    {
        private const int DependencyChunkSize = 512;

        public static AssetUsageScanResult ScanProject(
            IReadOnlyCollection<string> candidatePaths,
            bool includeAddressables = true)
        {
            HashSet<string> candidates = NormalizeCandidates(candidatePaths);
            AssetUsageScanResult result = new AssetUsageScanResult();

            if (candidates.Count == 0)
                return result;

            CollectDynamicUsageRisks(candidates, result);

            string[] referrerPaths = AssetDatabase.GetAllAssetPaths()
                .Select(path => path.ToUnityPath())
                .Where(path => path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                .Where(path => !AssetDatabase.IsValidFolder(path))
                .Where(path => !candidates.Contains(path))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            for (int offset = 0; offset < referrerPaths.Length; offset += DependencyChunkSize)
            {
                string[] chunk = referrerPaths
                    .Skip(offset)
                    .Take(DependencyChunkSize)
                    .ToArray();

                try
                {
                    string[] dependencies = AssetDatabase.GetDependencies(chunk, true);
                    foreach (string dependency in dependencies)
                    {
                        string normalizedPath = dependency.ToUnityPath();
                        if (candidates.Contains(normalizedPath))
                        {
                            result.AddUsedPath(normalizedPath);
                        }
                    }
                }
                catch (Exception exception)
                {
                    result.AddIssue(
                        nameof(AssetDatabase.GetDependencies),
                        chunk.FirstOrDefault(),
                        exception);
                }
            }

            if (includeAddressables)
            {
                AddressablesUsageScanner.Scan(candidates, result);
            }

            return result;
        }

        public static AssetUsageScanResult ScanReferrers(
            IReadOnlyCollection<string> candidatePaths,
            IReadOnlyCollection<string> referrerPaths,
            bool includeAddressables = true)
        {
            HashSet<string> candidates = NormalizeCandidates(candidatePaths);
            AssetUsageScanResult result = new AssetUsageScanResult();

            if (candidates.Count == 0)
                return result;

            CollectDynamicUsageRisks(candidates, result);

            foreach (string rawReferrerPath in referrerPaths ?? Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(rawReferrerPath))
                    continue;

                string referrerPath = rawReferrerPath.ToUnityPath();
                if (string.IsNullOrEmpty(referrerPath) || candidates.Contains(referrerPath))
                    continue;

                try
                {
                    string[] dependencies = AssetDatabase.GetDependencies(referrerPath, true);
                    foreach (string dependency in dependencies)
                    {
                        string normalizedPath = dependency.ToUnityPath();
                        if (!candidates.Contains(normalizedPath))
                            continue;

                        result.AddReference(new AssetUsageReference
                        {
                            CandidatePath = normalizedPath,
                            ReferrerPath = referrerPath,
                            ReferrerGuid = AssetDatabase.AssetPathToGUID(referrerPath),
                            ReferrerType = AssetDatabase.GetMainAssetTypeAtPath(referrerPath)?.FullName,
                            Kind = AssetUsageKind.SerializedDependency
                        });
                    }
                }
                catch (Exception exception)
                {
                    result.AddIssue(
                        nameof(AssetDatabase.GetDependencies),
                        referrerPath,
                        exception);
                }
            }

            if (includeAddressables)
            {
                AddressablesUsageScanner.Scan(candidates, result);
            }

            return result;
        }

        private static void CollectDynamicUsageRisks(
            HashSet<string> candidates,
            AssetUsageScanResult result)
        {
            foreach (string candidatePath in candidates)
            {
                AddFolderRisk(
                    candidatePath,
                    "Resources",
                    AssetDynamicUsageRiskKind.Resources,
                    result);
                AddFolderRisk(
                    candidatePath,
                    "StreamingAssets",
                    AssetDynamicUsageRiskKind.StreamingAssets,
                    result);
                AddFolderRisk(
                    candidatePath,
                    "Gizmos",
                    AssetDynamicUsageRiskKind.Gizmos,
                    result);
                AddFolderRisk(
                    candidatePath,
                    "Editor Default Resources",
                    AssetDynamicUsageRiskKind.EditorDefaultResources,
                    result);

                try
                {
                    AssetImporter importer = AssetImporter.GetAtPath(candidatePath);
                    if (!string.IsNullOrEmpty(importer?.assetBundleName))
                    {
                        result.AddDynamicRisk(
                            candidatePath,
                            AssetDynamicUsageRiskKind.AssetBundle,
                            importer.assetBundleName);
                    }
                }
                catch (Exception exception)
                {
                    result.AddIssue(
                        nameof(AssetImporter.assetBundleName),
                        candidatePath,
                        exception);
                }
            }
        }

        private static void AddFolderRisk(
            string candidatePath,
            string folderName,
            AssetDynamicUsageRiskKind kind,
            AssetUsageScanResult result)
        {
            string[] segments = candidatePath.Split('/');
            if (segments.Any(segment =>
                    string.Equals(segment, folderName, StringComparison.OrdinalIgnoreCase)))
            {
                result.AddDynamicRisk(candidatePath, kind, folderName);
            }
        }

        private static HashSet<string> NormalizeCandidates(
            IReadOnlyCollection<string> candidatePaths)
        {
            return new HashSet<string>(
                (candidatePaths ?? Array.Empty<string>())
                    .Where(path => !string.IsNullOrWhiteSpace(path))
                    .Select(path => path.ToUnityPath())
                    .Where(path => path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)),
                StringComparer.OrdinalIgnoreCase);
        }
    }
}
#endif
