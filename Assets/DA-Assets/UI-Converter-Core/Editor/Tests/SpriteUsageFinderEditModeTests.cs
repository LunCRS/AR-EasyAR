using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace DA_Assets.UCC.Editor.Tests
{
    public sealed class SpriteUsageFinderEditModeTests
    {
        private const string TempRoot = "Assets/__DA_SpriteUsageFinderTests";

        [SetUp]
        public void SetUp()
        {
            if (!AssetDatabase.IsValidFolder(TempRoot))
                AssetDatabase.CreateFolder("Assets", "__DA_SpriteUsageFinderTests");
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(TempRoot);
        }

        [Test]
        public void ScanUsedSpritesAllAssets_MapsSharedPrefabReference()
        {
            string spritePath = CreateSprite("prefab-usage.png");
            Sprite sprite = AssetDatabase.LoadAllAssetsAtPath(spritePath)
                .OfType<Sprite>()
                .Single();
            string prefabPath = $"{TempRoot}/Image.prefab";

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

            SpriteUsageFinder.SpriteUsageScanResult result =
                SpriteUsageFinder.ScanUsedSprites_AllAssets(
                    new[] { AssetDatabase.AssetPathToGUID(spritePath) },
                    includeScenes: false,
                    includePrefabs: true,
                    includeMaterials: false,
                    includeAnimation: false,
                    includeAtlases: false,
                    includeTiles: false,
                    includeScriptableObjects: false,
                    includeAddressables: false);

            SpriteUsageFinder.UsedSprite usedSprite = result.Sprites.Single();

            Assert.That(result.IsComplete, Is.True);
            Assert.That(
                usedSprite.Usages.Any(usage =>
                    usage.Kind == SpriteUsageFinder.UsageKind.Prefab &&
                    usage.AssetPath == prefabPath),
                Is.True);
        }

        private static string CreateSprite(string fileName)
        {
            string assetPath = $"{TempRoot}/{fileName}";
            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            texture.SetPixels(new[]
            {
                Color.red,
                Color.green,
                Color.blue,
                Color.white
            });
            texture.Apply();
            File.WriteAllBytes(Path.GetFullPath(assetPath), texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            Assert.That(importer, Is.Not.Null);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.SaveAndReimport();

            return assetPath;
        }
    }
}
