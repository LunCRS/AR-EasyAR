using System;
using System.Collections;
using System.IO;
using System.Reflection;
using ARPlacement;
using IndependentFeatures.Recognition;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder.Editor
{
    public static class RecognitionPlaySmoke
    {
        private const string Key="CityBuilder.RecognitionSmoke";
        [InitializeOnLoadMethod] private static void Initialize() => EditorApplication.playModeStateChanged+=Changed;
        public static void Start()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            SessionState.SetBool(Key,true); EditorApplication.isPlaying=true;
        }
        private static void Changed(PlayModeStateChange state)
        {
            if(!SessionState.GetBool(Key,false) || state!=PlayModeStateChange.EnteredPlayMode) return;
            new GameObject("Integration play smoke").AddComponent<RecognitionSmokeRunner>();
        }
        internal static void Finish(bool success,string detail)
        {
            SessionState.SetBool(Key,false);
            Directory.CreateDirectory("Docs/Validation");File.WriteAllText("Docs/Validation/Update20261130-PlaySmoke.txt",(success?"PASS: ":"FAIL: ")+detail);
            Debug.Log("[RecognitionPlaySmoke] "+(success?"PASS: ":"FAIL: ")+detail);
            EditorApplication.Exit(success?0:1);
        }
    }
    public sealed class RecognitionSmokeRunner : MonoBehaviour
    {
        private CityGameController game;
        private void Assert(bool value,string name) {if(!value) throw new InvalidOperationException(name);}
        private IEnumerator Start()
        {
            var routine=Run();
            while(true)
            {
                object current=null;bool next=false;Exception failure=null;
                try {next=routine.MoveNext();if(next) current=routine.Current;}catch(Exception ex){failure=ex;}
                if(failure!=null)
                {
                    if(game) typeof(CityGameController).GetProperty("Model").SetValue(game,null);
                    RecognitionPlaySmoke.Finish(false,failure.ToString());yield break;
                }
                if(!next) break;
                yield return current;
            }
            RecognitionPlaySmoke.Finish(true,"actual 40-class coroutine inference, owned frame copy, cancellation/recovery, quick UI entry/exit, common inventory commit; no camera/ground/device.");
        }
        private IEnumerator Run()
        {
            var service=new GameObject("Actual companion service").AddComponent<ElementClassifierService>();
            service.ConfigureProfile(CompanionProfile.Load()); service.Retry();
            float deadline=Time.realtimeSinceStartup+20;
            while(!service.ModelReady && Time.realtimeSinceStartup<deadline) yield return null;
            Assert(service.ModelReady,"model loads in PlayMode: "+service.Status);
            byte[] borrowed={60,140,80,255};
            var frame=new ClassifierFrame {Rgba=borrowed,Width=1,Height=1,StreamGeneration=1,Id=1,Timestamp=Time.realtimeSinceStartupAsDouble};
            Assert(service.TryClassify(frame),"start grid job");borrowed[0]=0;borrowed[1]=0;
            deadline=Time.realtimeSinceStartup+10;
            while(service.Latest==null && Time.realtimeSinceStartup<deadline) yield return null;
            Assert(service.Latest!=null && service.Latest.Scores.Count==40,"publishes 40 owned scores");
            Assert(Mathf.Abs(service.ModelInputPreview.GetPixel(0,0).r-60/255f)<.01f,"grid job copied borrowed camera frame");
            Assert(service.Latest.Palette.Count>0 && service.Latest.CompletedAt>=service.Latest.CapturedAt,"palette and timestamps");
            service.ResetResults();frame.Id=2;frame.Timestamp=Time.realtimeSinceStartupAsDouble;
            Assert(service.TryClassify(frame),"second grid job");service.ReportInputUnavailable("test interruption");
            for(int i=0;i<12;i++) yield return null;
            Assert(service.Latest==null,"cancelled grid never publishes stale scores");
            frame.Id=3;frame.Timestamp=Time.realtimeSinceStartupAsDouble;Assert(service.TryClassify(frame),"job recovers after reset");
            deadline=Time.realtimeSinceStartup+10;while(service.Latest==null && Time.realtimeSinceStartup<deadline) yield return null;
            Assert(service.Latest!=null,"recovered result");service.enabled=false;

            var host=new GameObject("Quick mode lifecycle");host.SetActive(false);
            game=host.AddComponent<CityGameController>();game.enabled=false;
            game.Settings=Instantiate(AssetDatabase.LoadAssetAtPath<CityBuilderSettings>(CityBuilderSetup.SettingsPath));
            game.Settings.BuildingCatalog=Resources.Load<CityBuildingCatalog>("CityBuilderBuildings/Catalog");
            game.HintFont=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            game.WorldRoot=new GameObject("World").transform;game.WorldRoot.SetParent(host.transform);
            // No persistent-data write during smoke: install a plain in-memory model without Game.Initialize subscriptions.
            var model=new CityModel(5);model.AddCity(0,Color.white,Vector3Int.zero,true);
            typeof(CityGameController).GetProperty("Model").SetValue(game,model);
            var placement=host.AddComponent<HorizontalPlacementController>();placement.ContentRoot=host.transform;
            var owner=host.AddComponent<EasyARCityBridge>();owner.Game=game;owner.Placement=placement;
            host.SetActive(true);yield return null;
            var quick=owner.QuickCollection;Assert(quick,"quick mode auto-installed by bridge");
            quick.SetActive(true);
            Assert(quick.Active && game.QuickCollectionActive && placement.CollectionMode,"mode gates city/placement");
            var canvas=host.transform.Find("Quick collection UI");
            Assert(canvas && canvas.GetComponentsInChildren<Button>(true).Length==1,"exactly one quick button");
            Assert(canvas.GetComponentInChildren<Button>().GetComponent<Image>().sprite!=null,"circular button sprite");
            game.CollectQuick(new BuildingDraw {Definition=3,StableId=game.Settings.BuildingCatalog.Entries[3].StableId,Color=Color.white});
            Assert(model.Slots[0]!=0 && model.Records[model.Slots[0]].StableDefinition!=null,"quick commit uses shared authoritative inventory");
            quick.SetActive(false);
            Assert(!quick.Active && !game.QuickCollectionActive && !placement.CollectionMode && model.Slots[0]!=0,"exit preserves backpack and restores normal mode");
            typeof(CityGameController).GetProperty("Model").SetValue(game,null);
        }
    }
}
