// Run as a Unity MCP snippet after Tools/import_additional_ui.py.
UnityEditor.AssetDatabase.Refresh(UnityEditor.ImportAssetOptions.ForceSynchronousImport);
var paths = System.IO.File.ReadAllLines("Builds/Validation/UIImport-5c8b1e49/asset-paths.txt");
var results = new System.Collections.Generic.List<string>();
foreach (var path in paths)
{
    var importer = UnityEditor.AssetImporter.GetAtPath(path) as UnityEditor.TextureImporter;
    if (importer == null) throw new System.Exception("Texture importer missing: " + path);
    importer.textureType = UnityEditor.TextureImporterType.Sprite;
    importer.spriteImportMode = UnityEditor.SpriteImportMode.Single;
    importer.spritePixelsPerUnit = 100;
    importer.alphaIsTransparency = true;
    importer.mipmapEnabled = false;
    importer.npotScale = UnityEditor.TextureImporterNPOTScale.None;
    importer.wrapMode = UnityEngine.TextureWrapMode.Clamp;
    importer.filterMode = UnityEngine.FilterMode.Bilinear;
    importer.GetSourceTextureWidthAndHeight(out int width, out int height);
    importer.maxTextureSize = UnityEngine.Mathf.Max(2048, UnityEngine.Mathf.NextPowerOfTwo(UnityEngine.Mathf.Max(width, height)));
    importer.SaveAndReimport();
    var sprite = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>(path);
    if (sprite == null || sprite.rect.width != width || sprite.rect.height != height)
        throw new System.Exception("Sprite size validation failed: " + path);
    results.Add(path + " | " + width + "x" + height + " | Sprite OK");
}
UnityEditor.AssetDatabase.SaveAssets();
System.IO.File.WriteAllLines("Builds/Validation/UIImport-5c8b1e49/unity-validation.txt", results);
string.Join("\n", results)
