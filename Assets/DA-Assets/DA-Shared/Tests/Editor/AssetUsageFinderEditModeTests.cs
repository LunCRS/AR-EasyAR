using System;
using System.IO;
using System.Linq;
using System.Reflection;
using DA_Assets;
using DA_Assets.Tools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DA_Assets.Shared.Tests.Editor
{
    public sealed class AssetUsageFinderEditModeTests
    {
        private const string TempRoot = "Assets/__DA_AssetUsageFinderTests";

        [SetUp]
        public void SetUp()
        {
            if (!AssetDatabase.IsValidFolder(TempRoot))
            {
                AssetDatabase.CreateFolder("Assets", "__DA_AssetUsageFinderTests");
            }
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(TempRoot);
        }

        [Test]
        public void ScanProject_FindsSpriteReferencedOnlyByClosedScene()
        {
            string spritePath = CreateSprite("closed-scene.png");
            Sprite sprite = AssetDatabase.LoadAllAssetsAtPath(spritePath)
                .OfType<Sprite>()
                .Single();
            string prefabPath = $"{TempRoot}/SceneSource.prefab";
            string scenePath = $"{TempRoot}/ClosedScene.unity";

            GameObject imageObject = new GameObject(
                "Image",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));

            try
            {
                imageObject.GetComponent<Image>().sprite = sprite;
                PrefabUtility.SaveAsPrefabAsset(imageObject, prefabPath);
            }
            finally
            {
                Object.DestroyImmediate(imageObject);
            }

            File.Copy(
                Path.GetFullPath(prefabPath),
                Path.GetFullPath(scenePath),
                true);
            AssetDatabase.ImportAsset(scenePath, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.DeleteAsset(prefabPath);

            Assert.That(
                AssetDatabase.GetMainAssetTypeAtPath(scenePath),
                Is.EqualTo(typeof(SceneAsset)));
            Assert.That(
                AssetDatabase.GetDependencies(scenePath, true),
                Does.Contain(spritePath));

            AssetUsageScanResult result = AssetUsageFinder.ScanProject(
                new[] { spritePath },
                includeAddressables: false);

            Assert.That(result.IsComplete, Is.True, FormatIssues(result));
            Assert.That(result.UsedPaths, Does.Contain(spritePath));
        }

        [Test]
        public void ScanProject_DoesNotTreatCandidateAsItsOwnUsage()
        {
            string spritePath = CreateSprite("unused.png");

            AssetUsageScanResult result = AssetUsageFinder.ScanProject(
                new[] { spritePath },
                includeAddressables: false);

            Assert.That(result.IsComplete, Is.True, FormatIssues(result));
            Assert.That(result.UsedPaths, Does.Not.Contain(spritePath));
        }

        [Test]
        public void ScanProject_MarksResourcesSpriteAsPotentialDynamicUsage()
        {
            string resourcesPath = $"{TempRoot}/Resources";
            AssetDatabase.CreateFolder(TempRoot, "Resources");
            string spritePath = CreateSprite("dynamic.png", resourcesPath);

            AssetUsageScanResult result = AssetUsageFinder.ScanProject(
                new[] { spritePath },
                includeAddressables: false);

            Assert.That(result.IsComplete, Is.True, FormatIssues(result));
            Assert.That(
                result.DynamicRisks.Any(risk =>
                    risk.CandidatePath == spritePath &&
                    risk.Kind == AssetDynamicUsageRiskKind.Resources),
                Is.True);
        }

        [Test]
        public void ScanProject_MarksAssetBundleSpriteAsPotentialDynamicUsage()
        {
            string spritePath = CreateSprite("bundled.png");
            AssetImporter importer = AssetImporter.GetAtPath(spritePath);
            importer.assetBundleName = "ui";
            importer.SaveAndReimport();

            try
            {
                AssetUsageScanResult result = AssetUsageFinder.ScanProject(
                    new[] { spritePath },
                    includeAddressables: false);

                Assert.That(result.IsComplete, Is.True, FormatIssues(result));
                Assert.That(
                    result.DynamicRisks.Any(risk =>
                        risk.CandidatePath == spritePath &&
                        risk.Kind == AssetDynamicUsageRiskKind.AssetBundle),
                    Is.True);
            }
            finally
            {
                importer.assetBundleName = string.Empty;
                importer.SaveAndReimport();
            }
        }

        [Test]
        public void ScanProject_FindsAddressableSpriteWithoutSerializedReference()
        {
            Type defaultObjectType = FindType(
                "UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject");
            if (defaultObjectType == null)
                Assert.Ignore("Addressables package is not installed.");

            object settings = defaultObjectType
                .GetMethod(
                    "GetSettings",
                    BindingFlags.Public | BindingFlags.Static)
                ?.Invoke(null, new object[] { true });
            Assert.That(settings, Is.Not.Null);

            string spritePath = CreateSprite("addressable.png");
            string spriteGuid = AssetDatabase.AssetPathToGUID(spritePath);
            object defaultGroup = settings.GetType()
                .GetProperty("DefaultGroup")
                ?.GetValue(settings);
            Assert.That(defaultGroup, Is.Not.Null);

            MethodInfo createOrMoveEntry = settings.GetType()
                .GetMethods()
                .Single(method =>
                    method.Name == "CreateOrMoveEntry" &&
                    method.GetParameters().Length == 4);
            MethodInfo removeAssetEntry = settings.GetType()
                .GetMethods()
                .Single(method =>
                    method.Name == "RemoveAssetEntry" &&
                    method.GetParameters().Length == 2);

            createOrMoveEntry.Invoke(
                settings,
                new[] { spriteGuid, defaultGroup, false, true });
            AssetDatabase.SaveAssets();

            try
            {
                AssetUsageScanResult result = AssetUsageFinder.ScanProject(
                    new[] { spritePath },
                    includeAddressables: true);

                Assert.That(result.IsComplete, Is.True, FormatIssues(result));
                Assert.That(result.UsedPaths, Does.Contain(spritePath));
                Assert.That(
                    result.References.Any(reference =>
                        reference.CandidatePath == spritePath &&
                        reference.Kind == AssetUsageKind.AddressableEntry),
                    Is.True);
            }
            finally
            {
                removeAssetEntry.Invoke(settings, new object[] { spriteGuid, true });
                AssetDatabase.SaveAssets();
            }
        }

        [Test]
        public void Preview_SelectsUnusedButNotDynamicRiskByDefault()
        {
            string unusedPath = CreateSprite("unused-preview.png");
            string resourcesPath = $"{TempRoot}/Resources";
            AssetDatabase.CreateFolder(TempRoot, "Resources");
            string dynamicPath = CreateSprite("dynamic-preview.png", resourcesPath);

            string[] candidatePaths = { unusedPath, dynamicPath };
            AssetUsageScanResult result = AssetUsageFinder.ScanProject(
                candidatePaths,
                includeAddressables: false);

            SpriteRemovalPreview preview = SpriteRemovalPreviewBuilder.Build(
                candidatePaths,
                result);

            Assert.That(
                preview.Candidates.Single(candidate => candidate.Path == unusedPath).Selected,
                Is.True);
            Assert.That(
                preview.Candidates.Single(candidate => candidate.Path == dynamicPath).Selected,
                Is.False);
        }

        private static string CreateSprite(string fileName)
        {
            return CreateSprite(fileName, TempRoot);
        }

        private static string CreateSprite(string fileName, string folderPath)
        {
            string assetPath = $"{folderPath}/{fileName}";
            string fullPath = Path.GetFullPath(assetPath);

            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            texture.SetPixels(new[]
            {
                Color.red,
                Color.green,
                Color.blue,
                Color.white
            });
            texture.Apply();
            File.WriteAllBytes(fullPath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            Assert.That(importer, Is.Not.Null);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.SaveAndReimport();

            return assetPath;
        }

        private static Type FindType(string fullName)
        {
            return AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType(fullName, false))
                .FirstOrDefault(type => type != null);
        }

        private static string FormatIssues(AssetUsageScanResult result)
        {
            return string.Join(
                "\n",
                result.Issues.Select(issue => $"{issue.Source}: {issue.AssetPath} {issue.Message}"));
        }
    }
}
