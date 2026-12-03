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
            check(catalog && catalog.Entries.Length==116 && catalog.Entries.All(e=>e!=null && e.Prefab),"All 116 original/V7 catalog entries resolve to prefabs.");
            check(catalog.Entries.Select(e=>e.StableId).Distinct().Count()==catalog.Entries.Length,"Stable shape IDs remain unique.");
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
                CheckModeNavigationAndTutorials(host, bridge, check);
                FigmaMergeChecks.CheckPages(host, bridge, backend, check);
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

        private static void CheckModeNavigationAndTutorials(GameObject host, EasyARCityBridge bridge, Action<bool, string> check)
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            string[] keys = { "CityBuilder.BuildTutorialSeen", "CityBuilder.LootTutorialSeen" };
            var existed = keys.Select(PlayerPrefs.HasKey).ToArray();
            var values = keys.Select(key => PlayerPrefs.GetInt(key)).ToArray();
            string oldUser = CitySaveStorage.UserId, oldCity = CitySaveStorage.CityId;
            try
            {
                // Use an empty in-memory city and restore the user's preferences even on failure.
                CitySaveStorage.UseScope(Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
                foreach (string key in keys) PlayerPrefs.DeleteKey(key);
                bridge.Placement = host.AddComponent<ARPlacement.HorizontalPlacementController>();
                bridge.Placement.ContentRoot = host.transform;
                var collection = host.AddComponent<QuickCollectionController>();
                typeof(EasyARCityBridge).GetField("<QuickCollection>k__BackingField", flags).SetValue(bridge, collection);
                collection.Bind(bridge);
                var mode = host.AddComponent<CityModeUI>();
                mode.Bind(bridge);
                Action<string, object[]> invoke = (name, args) => typeof(CityModeUI).GetMethod(name, flags).Invoke(mode, args);
                invoke("Start", null);
                var tutorial = (GameObject)typeof(CityModeUI).GetField("tutorial", flags).GetValue(mode);
                var selection = (GameObject)typeof(CityModeUI).GetField("modeSelection", flags).GetValue(mode);
                var pages = host.GetComponent<CityPagesUI>();
                check(selection.activeSelf && !tutorial.activeSelf && bridge.Game.UIOverlayOpen,
                    "Startup displays mode selection without a hidden tutorial.");
                check(keys.All(key => !PlayerPrefs.HasKey(key)),
                    "Opening mode selection must not consume either first-entry tutorial.");

                invoke("ChooseMode", new object[] { false });
                check(!selection.activeSelf && tutorial.activeSelf && bridge.Game.UIOverlayOpen,
                    "First actual build entry displays its tutorial.");
                check(PlayerPrefs.GetInt(keys[0]) == 1 && !PlayerPrefs.HasKey(keys[1]),
                    "Build entry marks only the tutorial that is actually shown.");
                check(((UnityEngine.UI.RawImage)typeof(CityModeUI).GetField("card", flags).GetValue(mode)).texture,
                    "Build tutorial artwork resolves.");
                invoke("CloseTutorial", null);
                check(!tutorial.activeSelf && !bridge.Game.UIOverlayOpen,
                    "Closing the build tutorial restores gameplay input.");
                invoke("ChooseMode", new object[] { true });
                check(collection.Active && tutorial.activeSelf &&
                      (bool)typeof(CityModeUI).GetField("tutorialCollection", flags).GetValue(mode),
                    "First loot entry switches collection on and shows the loot tutorial.");
                check(PlayerPrefs.GetInt(keys[1]) == 1,
                    "Loot tutorial has its own first-entry preference.");
                for (int i = 0; i < 3; i++) invoke("NextPage", null);
                check(!tutorial.activeSelf && !bridge.Game.UIOverlayOpen,
                    "Completing the loot cards closes the tutorial and restores input.");
                invoke("ChooseMode", new object[] { false });
                check(!collection.Active && !tutorial.activeSelf,
                    "Returning to build mode keeps the completed first-entry tutorial hidden.");
                invoke("ChooseMode", new object[] { true });
                check(collection.Active && !tutorial.activeSelf,
                    "Returning to loot mode keeps its first-entry tutorial hidden.");
                invoke("ChooseMode", new object[] { false });

                var build = (Button)typeof(CityModeUI).GetField("buildButton", flags).GetValue(mode);
                var loot = (Button)typeof(CityModeUI).GetField("collectionButton", flags).GetValue(mode);
                check(build.transform.parent.name == "Mode navigation" && loot.transform.parent == build.transform.parent &&
                      ((RectTransform)build.transform.parent).anchorMax == new Vector2(1, 1),
                    "Both remote mode controls retain their new top anchors.");
                check(!host.GetComponentsInChildren<RawImage>(true).Any(image => image.name == "Mode title"),
                    "Remote layout keeps the oversized wordmark hidden.");
                var home = host.GetComponentsInChildren<Button>(true).Single(button => button.name == "Home");
                home.onClick.Invoke();
                check(pages.IsOpen && (string)typeof(CityPagesUI).GetField("pageKind", flags).GetValue(pages) == "community",
                    "Home opens the community page as specified by the remote change.");
                var page = (RectTransform)typeof(CityPagesUI).GetField("page", flags).GetValue(pages);
                page.GetComponentsInChildren<Button>(true).Single(button => button.name == "profile_icon").onClick.Invoke();
                check((string)typeof(CityPagesUI).GetField("pageKind", flags).GetValue(pages) == "profile",
                    "Relocated profile button opens the online profile page.");
                typeof(CityPagesUI).GetMethod("Close", flags).Invoke(pages, null);
                home.onClick.Invoke();
                page = (RectTransform)typeof(CityPagesUI).GetField("page", flags).GetValue(pages);
                page.GetComponentsInChildren<Button>(true).Single(button => button.name == "achievement").onClick.Invoke();
                check((string)typeof(CityPagesUI).GetField("pageKind", flags).GetValue(pages) == "progress",
                    "Relocated achievements button opens collection progress.");
                typeof(CityPagesUI).GetMethod("Close", flags).Invoke(pages, null);
                check(!bridge.Game.UIOverlayOpen, "Leaving the relocated pages restores gameplay input.");

                PlayerPrefs.DeleteKey(keys[0]);
                CitySaveStorage.Load().TutorialCompleted = true;
                invoke("ChooseMode", new object[] { false });
                check(!tutorial.activeSelf, "Existing per-city completed tutorials remain respected.");
            }
            finally
            {
                for (int i = 0; i < keys.Length; i++)
                    if (existed[i]) PlayerPrefs.SetInt(keys[i], values[i]); else PlayerPrefs.DeleteKey(keys[i]);
                PlayerPrefs.Save();
                CitySaveStorage.UseScope(oldUser, oldCity);
            }
        }
    }
}
