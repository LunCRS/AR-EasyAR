#if UNITY_EDITOR
using DA_Assets.Extensions;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DA_Assets
{
    public static class SpriteUsageFinder
    {
        public sealed class UsedSprite : IEquatable<UsedSprite>
        {
            public string Guid;

            public string Path;

            public string Name;

            public bool IsSpriteSubAsset;

            public Vector2Int Size;

            public bool IsAddressable;

            public List<UsageRef> Usages = new();

            public bool Selected { get; set; }


            public bool Equals(UsedSprite other)
            {
                if (other is null) return false;

                if (!string.IsNullOrEmpty(Guid) && !string.IsNullOrEmpty(other.Guid))
                    return string.Equals(Guid, other.Guid, StringComparison.OrdinalIgnoreCase);

                return string.Equals(Path, other.Path, StringComparison.OrdinalIgnoreCase);
            }

            public override bool Equals(object obj) => Equals(obj as UsedSprite);

            public override int GetHashCode()
            {
                if (!string.IsNullOrEmpty(Guid))
                    return StringComparer.OrdinalIgnoreCase.GetHashCode(Guid);

                return StringComparer.OrdinalIgnoreCase.GetHashCode(Path ?? string.Empty);
            }
        }

        public enum UsageKind
        {
            Scene,
            Prefab,
            Material,
            AnimatorController,
            AnimationClip,
            TimelinePlayable,
            SpriteAtlas,
            Tile,
            ScriptableObject,
            AddressableEntry,
            AddressableDep
        }

        public enum RefStrength
        {
            Direct,
            Indirect
        }

        public sealed class UsageRef
        {
            public UsageKind Kind;

            public string AssetGuid;

            public string AssetPath;

            public string AssetType;


            public string HierarchyPath;
            public string ComponentType;
            public string PropertyPath;
            public string ShaderProperty;
            public string AnimationBinding;
            public string TimelineTrack;
            public string AtlasSpriteName;
            public string Notes;

            public RefStrength Strength = RefStrength.Indirect;


            public string AddressableGroup;
            public string AddressKey;
            public string[] AddressLabels;
        }

        public sealed class SpriteUsageScanResult
        {
            public HashSet<UsedSprite> Sprites;
            public AssetUsageScanResult AssetUsage;
            public bool IsComplete => AssetUsage?.IsComplete ?? true;
        }




        public static HashSet<UsedSprite> GetUsedSprites_AllAssets(
            string[] allSpriteGuids,
            bool includeScenes = true,
            bool includePrefabs = true,
            bool includeMaterials = true,
            bool includeAnimation = true,
            bool includeAtlases = true,
            bool includeTiles = true,
            bool includeScriptableObjects = false,
            bool includeAddressables = true
        )
        {
            return ScanUsedSprites_AllAssets(
                allSpriteGuids,
                includeScenes,
                includePrefabs,
                includeMaterials,
                includeAnimation,
                includeAtlases,
                includeTiles,
                includeScriptableObjects,
                includeAddressables).Sprites;
        }

        public static SpriteUsageScanResult ScanUsedSprites_AllAssets(
            string[] allSpriteGuids,
            bool includeScenes = true,
            bool includePrefabs = true,
            bool includeMaterials = true,
            bool includeAnimation = true,
            bool includeAtlases = true,
            bool includeTiles = true,
            bool includeScriptableObjects = false,
            bool includeAddressables = true
        )
        {
            UsedSpriteDictionary spriteIndex = BuildSpriteIndex(allSpriteGuids);
            if (spriteIndex.Count == 0)
            {
                return new SpriteUsageScanResult
                {
                    Sprites = new HashSet<UsedSprite>(),
                    AssetUsage = new AssetUsageScanResult()
                };
            }

            HashSet<string> spritePaths = new HashSet<string>(
                spriteIndex.Values.Select(usedSprite => usedSprite.Path),
                StringComparer.OrdinalIgnoreCase);

            HashSet<string> roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (includeScenes) AddAssetsByFilter("t:Scene", roots);
            if (includePrefabs) AddAssetsByFilter("t:Prefab", roots);
            if (includeMaterials) AddAssetsByFilter("t:Material", roots);

            if (includeAnimation)
            {
                AddAssetsByFilter("t:AnimatorController", roots);
                AddAssetsByFilter("t:AnimationClip", roots);
                AddAssetsByFilter("t:PlayableAsset", roots);
            }

            if (includeAtlases) AddAssetsByFilter("t:SpriteAtlas", roots);
            if (includeTiles) AddAssetsByFilter("t:TileBase", roots);
            if (includeScriptableObjects) AddAssetsByFilter("t:ScriptableObject", roots);

            AssetUsageScanResult assetUsage = AssetUsageFinder.ScanReferrers(
                spritePaths,
                roots,
                includeAddressables);
            ApplyUsageReferences(assetUsage, spriteIndex);

            return new SpriteUsageScanResult
            {
                Sprites = new HashSet<UsedSprite>(
                    spriteIndex.Values,
                    spriteIndex.Comparer),
                AssetUsage = assetUsage
            };
        }




#if UNITY_EDITOR

        private static UsedSpriteDictionary BuildSpriteIndex(string[] allSpriteGuids)
        {
            var dict = new UsedSpriteDictionary();

            foreach (var guid in allSpriteGuids ?? Array.Empty<string>())
            {
                var path = AssetDatabase.GUIDToAssetPath(guid).ToUnityPath();
                if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                    continue;


                var mainType = AssetDatabase.GetMainAssetTypeAtPath(path);
                bool isSprite = mainType == typeof(Sprite);
                bool isTex2D = mainType == typeof(Texture2D);

                if (!isSprite && !isTex2D)
                    continue;

                var used = new UsedSprite
                {
                    Guid = guid,
                    Path = path,
                    Name = System.IO.Path.GetFileNameWithoutExtension(path),
                    IsSpriteSubAsset = isSprite,
                    Size = TryGetSize(path, isSprite),
                    IsAddressable = false
                };

                dict.AddOrGet(used);
            }

            return dict;
        }

        private static void AddAssetsByFilter(string filter, HashSet<string> roots)
        {
            foreach (var guid in AssetDatabase.FindAssets(filter))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid).ToUnityPath();
                if (!string.IsNullOrEmpty(p) && p.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                    roots.Add(p);
            }
        }

        private static void ApplyUsageReferences(
            AssetUsageScanResult assetUsage,
            UsedSpriteDictionary spriteIndex)
        {
            foreach (AssetUsageReference reference in assetUsage.References)
            {
                if (!spriteIndex.TryGetByPath(reference.CandidatePath, out UsedSprite usedSprite))
                    continue;

                bool isAddressable = reference.Kind != AssetUsageKind.SerializedDependency;
                Type referrerType = AssetDatabase.GetMainAssetTypeAtPath(reference.ReferrerPath);
                Type dependencyType = AssetDatabase.GetMainAssetTypeAtPath(reference.CandidatePath);

                usedSprite.IsAddressable |= isAddressable;
                usedSprite.Usages.Add(new UsageRef
                {
                    Kind = ToUsageKind(reference.Kind, referrerType),
                    AssetGuid = string.IsNullOrEmpty(reference.ReferrerGuid)
                        ? AssetDatabase.AssetPathToGUID(reference.ReferrerPath)
                        : reference.ReferrerGuid,
                    AssetPath = reference.ReferrerPath,
                    AssetType = reference.ReferrerType ??
                                referrerType?.FullName ??
                                "Unknown",
                    Strength = reference.Kind == AssetUsageKind.AddressableEntry
                        ? RefStrength.Direct
                        : RefStrength.Indirect,
                    AddressableGroup = reference.AddressableGroup,
                    AddressKey = reference.AddressKey,
                    AddressLabels = reference.AddressLabels,
                    Notes = GetUsageNotes(reference.Kind, dependencyType)
                });
            }
        }

        private static UsageKind ToUsageKind(
            AssetUsageKind kind,
            Type referrerType)
        {
            return kind switch
            {
                AssetUsageKind.AddressableEntry => UsageKind.AddressableEntry,
                AssetUsageKind.AddressableDependency => UsageKind.AddressableDep,
                _ => GuessUsageKindFromType(referrerType)
            };
        }

        private static string GetUsageNotes(
            AssetUsageKind kind,
            Type dependencyType)
        {
            return kind switch
            {
                AssetUsageKind.AddressableEntry =>
                    "Addressable entry points directly to the sprite/texture.",
                AssetUsageKind.AddressableDependency =>
                    "Sprite is a dependency of an Addressable entry.",
                _ when dependencyType == typeof(Sprite) =>
                    "Dependency includes Sprite asset.",
                _ => "Dependency includes Texture2D with Sprite sub-assets."
            };
        }

        private static Vector2Int TryGetSize(string path, bool isSprite)
        {
            try
            {
                if (isSprite)
                {
                    var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    if (s != null)
                        return new Vector2Int(Mathf.RoundToInt(s.rect.width), Mathf.RoundToInt(s.rect.height));
                }
                else
                {
                    var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if (t != null)
                        return new Vector2Int(t.width, t.height);
                }
            }
            catch {  }

            return new Vector2Int(0, 0);
        }

        private static UsageKind GuessUsageKindFromType(Type t)
        {
            if (t == typeof(SceneAsset)) return UsageKind.Scene;
            if (t == typeof(GameObject)) return UsageKind.Prefab;
            if (t == typeof(Material)) return UsageKind.Material;
            if (t != null && t.FullName == "UnityEditor.Animations.AnimatorController")
                return UsageKind.AnimatorController;
            if (t == typeof(AnimationClip)) return UsageKind.AnimationClip;


            if (t != null && typeof(UnityEngine.Playables.PlayableAsset).IsAssignableFrom(t))
                return UsageKind.TimelinePlayable;


            if (t != null && t.FullName == "UnityEngine.U2D.SpriteAtlas")
                return UsageKind.SpriteAtlas;


            if (t != null && IsSubclassOfFullName(t, "UnityEngine.Tilemaps.TileBase"))
                return UsageKind.Tile;


            if (t != null && typeof(ScriptableObject).IsAssignableFrom(t))
                return UsageKind.ScriptableObject;

            return UsageKind.ScriptableObject;
        }

        private static bool IsSubclassOfFullName(Type type, string baseFullName)
        {
            while (type != null && type != typeof(object))
            {
                if (string.Equals(type.FullName, baseFullName, StringComparison.Ordinal))
                    return true;

                type = type.BaseType;
            }
            return false;
        }





        private sealed class UsedSpriteDictionary
        {
            private readonly Dictionary<string, UsedSprite> byPath =
                new(StringComparer.OrdinalIgnoreCase);

            public IEqualityComparer<UsedSprite> Comparer => new UsedSpriteEqualityComparer();

            public int Count => byPath.Count;

            public IEnumerable<UsedSprite> Values => byPath.Values;

            public void AddOrGet(UsedSprite us)
            {
                if (!string.IsNullOrEmpty(us.Path))
                    byPath[us.Path] = us;
            }

            public bool TryGetByPath(string path, out UsedSprite us)
            {
                return byPath.TryGetValue(path, out us);
            }
        }

        private sealed class UsedSpriteEqualityComparer : IEqualityComparer<UsedSprite>
        {
            public bool Equals(UsedSprite x, UsedSprite y) => x?.Equals(y) ?? (y is null);
            public int GetHashCode(UsedSprite obj) => obj?.GetHashCode() ?? 0;
        }

#endif
    }
}
#endif
