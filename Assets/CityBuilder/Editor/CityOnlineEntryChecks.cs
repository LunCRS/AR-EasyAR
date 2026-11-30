using System;
using System.IO;
using System.Linq;
using System.Reflection;
using IndependentFeatures.Recognition;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace CityBuilder.Editor
{
    public static class CityOnlineEntryChecks
    {
        [MenuItem("Tools/City Builder/Community/Check All Online Entry Points")]
        public static void Run()
        {
            int checks=0;
            Action<bool,string> check=(ok,message)=>{ checks++;if(!ok)throw new InvalidOperationException(message); };
            var scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).ToArray();
            check(scenes.Length>=2 && scenes[0].path.EndsWith("City_Onboarding.unity") && scenes[1].path.EndsWith("EasyAR_CityBuilder.unity"),"Build starts with online onboarding, then AR gameplay.");
            var config=Resources.Load<TextAsset>("CityBackendConfig");
            var backendConfig=config?JsonUtility.FromJson<CityBackendConfig>(config.text):null;
            check(backendConfig!=null && backendConfig.url.StartsWith("https://") && backendConfig.publishableKey.StartsWith("sb_publishable_"),"Client backend configuration recovered.");
            foreach(string method in new[]{"SignUp","SignIn","LoadAccount","CreateCity","ReadCitySave","WriteCitySave","ReadCommunityPlace","MutateCommunity"})
                check(typeof(CityBackendClient).GetMethod(method)!=null,"Backend interface present: "+method);
            check(File.ReadAllText("Assets/CityBuilder/Runtime/Onboarding/CityCloudSaveService.cs").Contains("pendingSnapshotJson"),"Cloud metadata null-class compatibility fix retained.");
            var catalog=Resources.Load<CityBuildingCatalog>("CityBuilderBuildings/Catalog");
            check(catalog && catalog.Entries.Length==69 && catalog.Entries.All(e=>e!=null && e.Prefab),"All 69 original/V7 catalog entries resolve to prefabs.");
            check(catalog.Entries.Select(e=>e.StableId).Distinct().Count()==69,"Stable shape IDs remain unique.");
            var recognition=CompanionProfile.Load();
            check(recognition.id=="jhyx40-v1" && recognition.labels.Length==40,"40-class recognition retained alongside online integration.");
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var host=new GameObject("Online entry checks");host.SetActive(false);
            var backendHost=new GameObject("Synthetic account for entry checks");backendHost.SetActive(false);
            var backend=backendHost.AddComponent<CityBackendClient>();
            var singleton=typeof(CityBackendClient).GetField("instance",BindingFlags.NonPublic|BindingFlags.Static);
            object previous=singleton.GetValue(null);singleton.SetValue(null,backend);
            var cloudSingleton=typeof(CityCloudSaveService).GetField("instance",BindingFlags.NonPublic|BindingFlags.Static);
            object previousCloud=cloudSingleton.GetValue(null);
            cloudSingleton.SetValue(null,backendHost.AddComponent<CityCloudSaveService>());
            try
            {
                var game=host.AddComponent<CityGameController>();
                var bridge=host.AddComponent<EasyARCityBridge>();bridge.Game=game;
                var menu=host.AddComponent<CityOnlineMenu>();menu.Bind(bridge);menu.Open();
                check(menu.IsOpen && game.UIOverlayOpen,"Online menu opens without camera, plane placement or tutorial completion.");
                var canvas=host.GetComponentInChildren<Canvas>(true);
                check(canvas && canvas.sortingOrder==29000 && canvas.GetComponent<CanvasScaler>().referenceResolution==new Vector2(1080,2340),"Independent menu above mode UI, below onboarding/community, using the new aspect ratio.");
                foreach(var caption in new[]{"ONLINE  ·  ACCOUNT / CLOUD","PROFILE / EDIT NAMES","SIGN IN / MY CITIES / SWITCH ACCOUNT","SYNC CURRENT CITY NOW","COMMUNITY PLACES / CO-BUILD","SIGN OUT","BACK TO GAME"})
                    check(host.GetComponentsInChildren<Text>(true).Any(t=>t.text==caption),"Visible entry exists: "+caption);
                check(!((Button)typeof(CityOnlineMenu).GetField("sync",flags).GetValue(menu)).interactable &&
                      !((Button)typeof(CityOnlineMenu).GetField("community",flags).GetValue(menu)).interactable,"Signed-out scene previews cannot masquerade as online saves or contributions.");
                typeof(CityBackendClient).GetField("<Session>k__BackingField",flags).SetValue(backend,new BackendSession{access_token="synthetic",user=new BackendUser{id=Guid.NewGuid().ToString(),email="synthetic@example.invalid"}});
                typeof(CityBackendClient).GetField("<SelectedCity>k__BackingField",flags).SetValue(backend,new BackendCity{id=Guid.NewGuid().ToString(),name="Test city"});
                typeof(CityGameController).GetField("<Model>k__BackingField",flags).SetValue(game,new CityModel(5));
                // Inspect only; never trigger authentication, reads, writes or scene navigation.
                typeof(CityOnlineMenu).GetMethod("Refresh",flags).Invoke(menu,null);
                check(((Button)typeof(CityOnlineMenu).GetField("sync",flags).GetValue(menu)).interactable &&
                      ((Button)typeof(CityOnlineMenu).GetField("community",flags).GetValue(menu)).interactable,"Signed-in selected city exposes sync and community.");
                menu.Close();check(!menu.IsOpen && !game.UIOverlayOpen,"Closing restores gameplay overlay state.");
                game.UIOverlayOpen=true;menu.Open();menu.Close();
                check(game.UIOverlayOpen,"Opening over mode selection restores its previous overlay state.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);UnityEngine.Object.DestroyImmediate(backendHost);
                singleton.SetValue(null,previous);cloudSingleton.SetValue(null,previousCloud);
            }
            // Targeted production checks for the four recovered systems; no native inference or camera required.
            CityAccountChecks.Run();CitySnapshotChecks.Run();CityCloudMetadataChecks.Run();CommunityPlaceChecks.Run();CommunityBuildingChecks.Run();
            Debug.Log("[CityOnlineEntryChecks] PASS: "+checks+" entry/asset assertions plus account, snapshot, metadata, place and contribution checks. No backend requests or phone build.");
        }
    }
}
