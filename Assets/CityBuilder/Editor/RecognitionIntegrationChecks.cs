using System;
using System.IO;
using System.Linq;
using IndependentFeatures.Recognition;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.Editor
{
    public static class RecognitionIntegrationChecks
    {
        private static int assertions;
        private static void Check(bool value,string name) {assertions++;if(!value) throw new InvalidOperationException("Integration: "+name);}
        public static void Batch()
        {
            BuildingCatalogGenerator.Generate();
            Run();
            CityBuilderChecks.Run();
            CityRecognitionChecks.Run();
            CityTutorialChecks.Run();
            CityRecognitionChecks.CompileAndroid();
            File.WriteAllText("Docs/Validation/IntegrationComplete.txt",DateTime.UtcNow.ToString("O")+"\nAll selected checks passed; no device/camera validation.");
        }
        public static void ValidateAndPlay() { Batch(); RecognitionPlaySmoke.Start(); }
        [MenuItem("Tools/City Builder/Recognition/Run Companion Integration Checks")]
        public static void Run()
        {
            assertions=0;
            // Run() is also invoked directly by the isolated Unity validation
            // project, so do not rely on Batch()/BuildingCatalogGenerator to
            // have created the report directory first.
            Directory.CreateDirectory("Docs/Validation");
            var profile=CompanionProfile.Load();
            var labels=ClassifierPreprocess.Labels(File.ReadAllText("Assets/StreamingAssets/Classifier/Profiles/companion37-v2/labels.txt"));
            Check(profile.Matches(labels) && labels.Length == 37,"exact 37 ordered labels");
            var sdk=AssetDatabase.LoadAssetAtPath<easyar.EasyARSettings>("Assets/XR/Settings/EasyAR Settings.asset");
            Check(sdk && sdk.ARCoreSDK==easyar.EasyARSettings.ARCoreType.External,"bundled ARCore excluded from build");
            var black=CompanionPalette.Extract(new ClassifierFrame {Rgba=new byte[]{0,0,0,255},Width=1,Height=1});
            Check(black.Length==1 && black[0]==Color.black,"source palette tile-mean fallback retained");
            Check(profile.inputRange == 1 && profile.gridSize == 1 && profile.labels.Where(l=>!string.IsNullOrEmpty(l.pool)).Select(l=>l.pool).Distinct().Count()==12,"37 profile input and pools");
            var history=new CompanionHistory();
            var score=new float[37];score[20]=.6f;score[18]=.3f;
            history.Add(new ClassifierSample(1,1,9,9.1,score));
            history.Add(new ClassifierSample(2,1,9.5,10.1,score));
            history.Add(new ClassifierSample(3,1,10.01,10.02,score));
            var snapshot=history.Freeze(10,profile,true);
            Check(snapshot.Samples==1 && snapshot.Pools.ContainsKey("plants") && !snapshot.Pools.ContainsKey("water"),"previous second includes boundary, excludes future capture/completion, water gate");
            Check(history.Freeze(12,profile,true).Samples==0,"stale history never awards");
            Check(history.Freeze(10,profile,false).Samples==0,"tracking/model unavailable never awards");
            var catalog=Resources.Load<CityBuildingCatalog>("CityBuilderBuildings/Catalog");
            Check(catalog && catalog.Entries.Length==28,"25 normalized variants plus 3 legacy slots");
            Check(catalog.Entries.Select(e=>e.StableId).Distinct().Count()==28,"stable identity unique");
            var eligible=catalog.Entries.Where(e=>e.PoolIds != null && e.PoolIds.Length > 0 || !string.IsNullOrEmpty(e.PoolId)).ToArray();
            Check(eligible.Length==25 && eligible.Select(e=>e.BuildingId).Distinct().Count()==18,"25 pool variants, 18 logical buildings");
            foreach (var mapping in new[] {
                new { Pool="chairs", Buildings=new[]{"monument.tree-park","monument.black-cat","monument.plastic-wall"} },
                new { Pool="wood", Buildings=new[]{"monument.tree-park","monument.black-cat","monument.plastic-wall"} },
                new { Pool="trees", Buildings=new[]{"monument.tree-park","monument.black-cat","monument.plastic-wall"} },
                new { Pool="track", Buildings=new[]{"monument.track","monument.bin-altar"} },
                new { Pool="stone", Buildings=new[]{"monument.stone-step","monument.bin-altar"} },
                new { Pool="gray-floor", Buildings=new[]{"monument.track"} },
                new { Pool="water", Buildings=new[]{"monument.planter"} } })
            {
                var mapped = catalog.Entries.Where(e => e.BelongsToPool(mapping.Pool)).Select(e => e.BuildingId).Distinct().ToArray();
                Check(mapped.OrderBy(x=>x).SequenceEqual(mapping.Buildings.OrderBy(x=>x)), mapping.Pool + " exact assigned buildings");
                snapshot.Pools.Clear(); snapshot.Pools[mapping.Pool]=1;
                var mappingDraws = new EnvironmentBuildingPool(catalog,42).Draw(snapshot,mapping.Buildings.Length);
                Check(mappingDraws.Select(d=>d.StableId.Split('/')[0]).Distinct().OrderBy(x=>x)
                    .SequenceEqual(mapping.Buildings.OrderBy(x=>x)), "one shuffle bag visits every assigned building: " + mapping.Pool);
            }
            foreach(var entry in catalog.Entries.Skip(3))
            {
                Check(entry.Prefab && entry.Prefab.GetComponent<NormalizedBuilding>() && entry.Prefab.GetComponent<BoxCollider>(),"normalized metadata and pick collider");
                Check(entry.Prefab.transform.localScale==Vector3.one,"root scale one");
                Check(entry.Prefab.GetComponent<NormalizedBuilding>().Ground.Length>0,"explicit ground metadata");
            }
            var pool=new EnvironmentBuildingPool(catalog,42);
            snapshot.Pools.Clear();snapshot.Pools["plants"]=.8f;
            var draws=pool.Draw(snapshot,2);
            Check(draws.Count==2 && draws[0].StableId.Split('/')[0]!=draws[1].StableId.Split('/')[0],"logical shuffle bag avoids repeat while candidates remain");
            foreach(string mapped in new[]{"gray-floor","water"})
            {
                snapshot.Pools.Clear();snapshot.Pools[mapped]=1;
                var mappedDraws = pool.Draw(snapshot,3);
                Check(mappedDraws.Count==3 && mappedDraws.All(d => d.StableId.StartsWith(
                    mapped == "gray-floor" ? "monument.track/" : "monument.planter/")),
                    "mapped pool draws only its assigned building: "+mapped);
            }
            snapshot.Pools.Clear();snapshot.Pools["gray-floor"]=1;
            Check(pool.Draw(snapshot,3).Count==3,"single logical candidate can repeat to fulfill batch");
            var model=new CityModel(5);model.AddCity(0,Color.white,Vector3Int.zero,true);
            for(int i=0;i<8;i++) model.CollectToInventory(3,catalog.Entries[3].StableId,Color.white);
            Check(model.Slots.Count(id=>id!=0)==5 && model.OverflowCount==3,"quick collection shares five slots and FIFO");
            var transient=model.AddCollectible(4,Color.white,Vector3.right);
            model.TryBeginDrag(transient.Id);
            Check(model.ExportSaveData().Buildings.Count==9,"uncollected drag origin excluded from save");
            model.ClearCollectibles();model.Validate();
            Check(model.Count==9 && model.DraggingId==0,"new batch discards uncollected only");
            var restored=new CityModel(5);restored.RestoreFromSave(model.ExportSaveData(),5,1);restored.Validate();
            Check(restored.Count==9 && restored.OverflowCount==3,"backpack and queue persist stable ids");
            // Actual native 37-output CPU interpreter, not a mocked score source.
            using(var interpreter=new ElementClassifierModel(File.ReadAllBytes("Assets/StreamingAssets/Classifier/Profiles/companion37-v2/model_unquant.tflite"),File.ReadAllText("Assets/StreamingAssets/Classifier/Profiles/companion37-v2/labels.txt"),2,ClassifierInputRange.ZeroTo255))
            {
                var rgba=new byte[16];for(int i=0;i<4;i++){rgba[i*4]=60;rgba[i*4+1]=140;rgba[i*4+2]=80;rgba[i*4+3]=255;}
                var frame=new ClassifierFrame {Rgba=rgba,Width=2,Height=2};
                double start=Time.realtimeSinceStartupAsDouble;
                ClassifierPreprocess.Fill(frame,interpreter.Width,interpreter.Height,interpreter.Input,null,1,0,0,interpreter.InputRange);interpreter.Invoke();
                Check(interpreter.Scores.Length==37 && interpreter.Input.All(v=>v >= 0 && v <= 255) && interpreter.Scores.All(v=>!float.IsNaN(v)),"one real CPU inference with 0..255 input");
                File.WriteAllText("Docs/Validation/CompanionCpuInference.txt",$"Windows Editor one full-frame inference: {(Time.realtimeSinceStartupAsDouble-start)*1000:F1} ms total. Not Android performance.\n");
            }
            Debug.Log("[RecognitionIntegrationChecks] PASS "+assertions+" assertions");
        }
    }
}
