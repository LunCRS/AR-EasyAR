using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.Editor
{
    public static class BuildingCatalogGenerator
    {
        [Serializable] private sealed class Seed { public Entry[] entries; }
        [Serializable] private sealed class Entry
        {
            public string buildingId,variantId,displayName,poolId,sourceGuid,output;
            public string[] poolIds;
            public bool flat, autoFit;
            public string[] recognitionLabels;
            public string[] groundIds;
        }
        [MenuItem("Tools/City Builder/Buildings/Regenerate Normalized Catalog (Preserve Art)")]
        public static void Generate()
        {
            Generate(false);
        }

        // Mapping updates append wrappers without rewriting already shipped prefab assets.
        public static void GenerateMissing()
        {
            Generate(true);
        }

        private static CityBuildingEntry CatalogEntry(Entry item, GameObject prefab)
        {
            return new CityBuildingEntry {BuildingId=item.buildingId,VariantId=item.variantId,DisplayName=item.displayName,
                PoolId=item.poolId,PoolIds=item.poolIds ?? Array.Empty<string>(),RecognitionLabels=item.recognitionLabels ?? Array.Empty<string>(),SourceGuid=item.sourceGuid,Prefab=prefab};
        }

        private static void Generate(bool preserveExisting)
        {
            var seed=JsonUtility.FromJson<Seed>(File.ReadAllText("Assets/CityBuilder/Editor/BuildingNormalizationSeed.json"));
            const string catalogPath="Assets/CityBuilder/Resources/CityBuilderBuildings/Catalog.asset";
            Directory.CreateDirectory(Path.GetDirectoryName(catalogPath));
            var catalog=AssetDatabase.LoadAssetAtPath<CityBuildingCatalog>(catalogPath);
            if(!catalog) {catalog=ScriptableObject.CreateInstance<CityBuildingCatalog>();AssetDatabase.CreateAsset(catalog,catalogPath);}
            var entries=new List<CityBuildingEntry>();
            var settings=AssetDatabase.LoadAssetAtPath<CityBuilderSettings>(CityBuilderSetup.SettingsPath);
            // Reserve the historical integer slots so v1 saves retain their actual models.
            for(int i=0;i<3;i++) entries.Add(new CityBuildingEntry {BuildingId="legacy."+i,VariantId="v1",DisplayName="Legacy "+i,Prefab=settings.BuildingPrefabs[i]});
            var report=new List<string>();
            foreach(var item in seed.entries)
            {
                var existing = preserveExisting ? AssetDatabase.LoadAssetAtPath<GameObject>(item.output) : null;
                if (existing)
                {
                    entries.Add(CatalogEntry(item, existing));
                    report.Add(item.buildingId+"/"+item.variantId+" preserved existing wrapper");
                    continue;
                }
                var source=AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(item.sourceGuid));
                if(!source) throw new InvalidOperationException("Missing source GUID: "+item.sourceGuid);
                var wrapper=new GameObject(item.buildingId+"-"+item.variantId);
                try
                {
                    var geometry=(GameObject)PrefabUtility.InstantiatePrefab(source);
                    geometry.transform.SetParent(wrapper.transform,false);
                    var renderers=geometry.GetComponentsInChildren<Renderer>(true);
                    if(renderers.Length==0) throw new InvalidOperationException("Empty source: "+source.name);
                    var bounds=renderers[0].bounds;
                    foreach(var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                    float scale=item.flat || item.autoFit ? 1/Mathf.Max(bounds.size.x,bounds.size.y,bounds.size.z) : 1/3f;
                    if(bounds.size.x*scale>1.025f || bounds.size.y*scale>1.025f || bounds.size.z*scale>1.025f)
                        throw new InvalidOperationException("Declared unit-cell overflow: "+source.name+" "+bounds.size);
                    var bottom=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
                    geometry.transform.localPosition=(geometry.transform.localPosition-bottom)*scale;
                    geometry.transform.localScale*=scale;
                    var metadata=wrapper.AddComponent<NormalizedBuilding>();
                    metadata.BuildingId=item.buildingId;metadata.VariantId=item.variantId;metadata.SourceGuid=item.sourceGuid;
                    var ground=new List<Renderer>();
                    foreach(var renderer in renderers)
                    {
                        var original=PrefabUtility.GetCorrespondingObjectFromSource(renderer.gameObject);
                        if(original && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id) && item.groundIds.Contains(id.ToString())) ground.Add(renderer);
                    }
                    if (item.autoFit)
                    {
                        ground.AddRange(renderers.Where(renderer => renderer.name.StartsWith("Foundation") ||
                            renderer.name == "Paving" || renderer.name == "Courtyard flagstone"));
                        if (ground.Count == 0) ground.Add(renderers.OrderBy(renderer => renderer.bounds.center.y).First());
                    }
                    if(!item.autoFit && ground.Count!=item.groundIds.Length) throw new InvalidOperationException("Ground identity changed: "+source.name);
                    metadata.Ground=ground.ToArray();
                    var collider=wrapper.AddComponent<BoxCollider>();collider.center=new Vector3(0,.5f,0);collider.size=Vector3.one;
                    Directory.CreateDirectory(Path.GetDirectoryName(item.output));
                    var prefab=PrefabUtility.SaveAsPrefabAsset(wrapper,item.output);
                    entries.Add(CatalogEntry(item, prefab));
                    report.Add(item.buildingId+"/"+item.variantId+" size="+bounds.size+" scale="+scale+" ground="+ground.Count);
                }
                finally {UnityEngine.Object.DestroyImmediate(wrapper);}
            }
            catalog.Entries=entries.ToArray();EditorUtility.SetDirty(catalog);
            settings.BuildingCatalog=catalog;EditorUtility.SetDirty(settings);AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Docs/Validation");File.WriteAllLines("Docs/Validation/NormalizedBuildings.txt",report);
            Debug.Log("[BuildingCatalogGenerator] Generated "+(entries.Count-3)+" variants; source assets untouched.");
        }
    }
}
