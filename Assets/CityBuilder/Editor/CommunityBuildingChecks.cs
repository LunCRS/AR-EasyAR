using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using ARPlacement;

namespace CityBuilder.Editor
{
    public static class CommunityBuildingChecks
    {
        [MenuItem("Tools/City Builder/Community/Run Building Contribution Checks")]
        public static void Run()
        {
            int checks = 0;
            Action<bool, string> check = (ok, message) => { checks++; if (!ok) throw new InvalidOperationException(message); };
            string owner = Guid.NewGuid().ToString(), visitor = Guid.NewGuid().ToString();
            var local = CommunityPlaceCatalog.Load().places[0];
            var place = new CommunityServerPlace { id = local.id, code = local.code, owner_id = owner, name = local.name,
                coordinate_version = local.coordinateVersion, grid_spacing = local.gridSpacing, area_radius = local.areaRadius,
                building_scale = .07f, revision = 1, collaboration_mode = "private" };
            var data = new CommunityBuildingData { prefab_key = local.calibrationBuildingId, coordinate_version = 1,
                position = new Vector3(.1f,0,.2f), color = new Color(.2f,.6f,.8f,1), has_generation_seed = true, generation_seed = -1234, generator_version = 1 };
            var row = new CommunityBuilding { id = Guid.NewGuid().ToString(), place_id = place.id, author_id = visitor, author_name = "Visitor",
                coordinate_version = 1, cell_x = 1, cell_z = 2, revision = 1, building_data = data, caption = "A shared copy" };
            var state = new CommunityPlaceState { place = place, buildings = new[] { row } };
            CommunityBuildingRules.ValidateState(state, local);
            check(CommunityBuildingRules.CanAdd(place, owner) && !CommunityBuildingRules.CanAdd(place, visitor), "Closed-place contribution permissions.");
            check(!CommunityBuildingRules.CanEdit(place,row,visitor) && CommunityBuildingRules.CanDelete(place,row,visitor), "Closed visitors can remove, but cannot edit, their own work.");
            place.collaboration_mode = "open";
            check(CommunityBuildingRules.CanEdit(place,row,visitor) && !CommunityBuildingRules.CanEdit(place,row,owner), "Only the author may edit another person's contribution, even for the owner.");
            check(CommunityBuildingRules.CanDelete(place,row,owner) && !CommunityBuildingRules.CanDelete(place,row,Guid.NewGuid().ToString()), "Owner moderation and visitor isolation.");
            check(!CommunityBuildingRules.CanAdd(place,null), "Signed-out users cannot contribute.");
            check(CommunityBuildingRules.Snap(new Vector3(.12f,9,.18f),.1f) == data.position, "Ground placement snaps to public metre grid.");
            check(CommunityBuildingRules.Occupied(state.buildings,data.position,.1f) && !CommunityBuildingRules.Occupied(state.buildings,data.position,.1f,row.id), "Occupied cell rejected except when moving the same building.");
            check(!CommunityBuildingRules.InBounds(new Vector3(.6f,0,0),place), "Out-of-range placement rejected.");
            var clone = data.Copy(); clone.color = Color.red;
            check(data.color != clone.color && clone.generation_seed == -1234 && clone.prefab_key == data.prefab_key, "Draft copy preserves shape/seed without recoloring the private source.");
            var roundTrip = JsonUtility.FromJson<CommunityPlaceState>(JsonUtility.ToJson(state));
            CommunityBuildingRules.ValidateState(roundTrip, local);
            check(roundTrip.buildings[0].caption == row.caption && roundTrip.buildings[0].building_data.color == data.color, "Public DTO round-trip.");
            var malformed = data.Copy(); malformed.position.x = .11f;
            bool rejected = false; try { CommunityBuildingRules.ValidateData(malformed,place); } catch (ArgumentException) { rejected = true; }
            check(rejected, "Off-grid data rejected.");
            var receipt = new CommunityReceipt { operation_id = Guid.NewGuid().ToString(), action = "create", building_id = row.id, revision = 1 };
            var operation = new CommunityMutation { user_id = visitor, place_id = place.id, operation_id = receipt.operation_id,
                action = "create", building_id = row.id, data = data, caption = row.caption };
            check(CommunityBuildingService.ReceiptMatches(receipt,operation), "Matching save receipt.");
            receipt.building_id = Guid.NewGuid().ToString();
            check(!CommunityBuildingService.ReceiptMatches(receipt,operation), "A different building receipt cannot clear a pending mutation.");
            string directory = Path.GetFullPath(Path.Combine("Logs","CommunityJournal-" + Guid.NewGuid().ToString("N")));
            string root = Path.GetFullPath("Logs") + Path.DirectorySeparatorChar;
            if (!directory.StartsWith(root,StringComparison.OrdinalIgnoreCase) || Directory.Exists(directory)) throw new InvalidOperationException("Unsafe test directory.");
            try
            {
                string path = Path.Combine(directory,"pending_operation.json");
                CommunityBuildingService.WriteJournal(path,operation);
                var restored = CommunityBuildingService.ReadJournal(path,visitor,place.id);
                check(restored.operation_id == operation.operation_id && restored.data.generation_seed == data.generation_seed, "Durable retry journal retains request identity and seed.");
                rejected = false; try { CommunityBuildingService.ReadJournal(path,owner,place.id); } catch (ArgumentException) { rejected = true; }
                check(rejected, "Pending operations cannot be replayed by a different account.");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory,true); }
            // Use production serializer, not a test mirror: mode data must have exactly the backend key.
            var modeType = typeof(CityBackendClient).GetNestedType("ModeMutationBody",BindingFlags.NonPublic);
            var mode = Activator.CreateInstance(modeType,true);
            var modeDataType = typeof(CityBackendClient).GetNestedType("ModeData",BindingFlags.NonPublic);
            var modeData = Activator.CreateInstance(modeDataType,true);
            modeDataType.GetField("collaboration_mode").SetValue(modeData,"open");
            modeType.GetField("p_data").SetValue(mode,modeData);
            check(JsonUtility.ToJson(mode).Contains("\"p_data\":{\"collaboration_mode\":\"open\"}"), "Mode mutation serializes the correct p_data shape.");
            Footprints(place,check);
            Lifecycle(local,state,visitor,check);
            Debug.Log("[CommunityBuildingChecks] PASS: " + checks + " assertions (permissions, copy/seed/color, grid ownership, DTO, durable retries and RPC serialization).");
        }

        private static void Footprints(CommunityServerPlace place, Action<bool,string> check)
        {
            var catalog = Resources.Load<CityBuildingCatalog>("CityBuilderBuildings/Catalog");
            check(catalog && catalog.Entries.Length > 0, "Public model catalog is installed.");
            foreach (var entry in catalog.Entries)
            {
                var view = UnityEngine.Object.Instantiate(entry.Prefab);
                try
                {
                    view.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    view.transform.localScale = Vector3.one * place.building_scale;
                    var renderers = view.GetComponentsInChildren<Renderer>(true);
                    check(renderers.Length > 0, entry.StableId + " has visible geometry.");
                    var bounds = renderers[0].bounds;
                    foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                    float halfCell = place.grid_spacing * .5f;
                    check(bounds.min.x >= -halfCell && bounds.max.x <= halfCell &&
                        bounds.min.z >= -halfCell && bounds.max.z <= halfCell,
                        entry.StableId + " must fit its public cell without overlapping neighbouring cells: " + bounds);
                }
                finally { UnityEngine.Object.DestroyImmediate(view); }
            }
        }

        private static void Lifecycle(CommunityPlace local, CommunityPlaceState state, string user, Action<bool,string> check)
        {
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var singleton = typeof(CityBackendClient).GetField("instance",BindingFlags.NonPublic | BindingFlags.Static);
            object previous = singleton.GetValue(null);
            var host = new GameObject("Community UI lifecycle check"); host.SetActive(false);
            var backend = host.AddComponent<CityBackendClient>();
            singleton.SetValue(null,backend);
            typeof(CityBackendClient).GetField("<Session>k__BackingField",flags).SetValue(backend,
                new BackendSession { access_token = "synthetic-no-network", user = new BackendUser { id = user } });
            var game = host.AddComponent<CityGameController>();
            game.WorldRoot = new GameObject("Private city root").transform; game.WorldRoot.SetParent(host.transform);
            var placement = host.AddComponent<HorizontalPlacementController>();
            placement.ContentRoot = new GameObject("Session space").transform; placement.ContentRoot.SetParent(host.transform);
            var bridge = host.AddComponent<EasyARCityBridge>(); bridge.Game = game; bridge.Placement = placement;
            var controller = host.AddComponent<CommunityPlaceController>();
            controller.Bind(bridge);
            try
            {
                controller.Open();
                check(controller.Active && placement.CommunityMode && game.UIOverlayOpen && !game.WorldRoot.gameObject.activeSelf,
                    "Entering community hides and locks private gameplay.");
                typeof(CommunityPlaceController).GetMethod("Select",flags).Invoke(controller,new object[]{local.code});
                check(controller.CommunityRoot && controller.CommunityRoot != game.WorldRoot && controller.CommunityRoot.parent == placement.ContentRoot,
                    "Shared root is independent from the private city root.");
                var service = host.GetComponent<CommunityBuildingService>();
                typeof(CommunityBuildingService).GetField("<State>k__BackingField",flags).SetValue(service,state);
                typeof(CommunityPlaceController).GetMethod("ShowPublicBrowse",flags).Invoke(controller,new object[]{"Test loaded"});
                bool foundList = false;
                foreach (var button in host.GetComponentsInChildren<Button>(true)) if (button.name == "BUILDING LIST") foundList = true;
                check(foundList,"Loaded place presents the shared building list entry.");
                typeof(CommunityPlaceController).GetMethod("ShowBuildingDetails",flags).Invoke(controller,new object[]{state.buildings[0]});
                bool foundEdit = false, foundDelete = false;
                foreach (var button in host.GetComponentsInChildren<Button>(true))
                { if (button.name == "EDIT / MOVE / RECOLOR") foundEdit = true; if (button.name == "DELETE...") foundDelete = true; }
                check(foundEdit && foundDelete,"Author details expose edit and confirmed-delete actions.");
                // Exercise the actual draft UI with a server snapshot that changes while the player edits.
                game.Settings = AssetDatabase.LoadAssetAtPath<CityBuilderSettings>(CityBuilderSetup.SettingsPath);
                var type = typeof(CommunityPlaceController);
                var draft = state.buildings[0].building_data.Copy();
                type.GetField("draft",flags).SetValue(controller,draft);
                type.GetField("draftValid",flags).SetValue(controller,true);
                type.GetField("draftPositionLocked",flags).SetValue(controller,true);
                type.GetField("nextPublicRefresh",flags).SetValue(controller,float.MaxValue);
                type.GetField("publicMode",flags).SetValue(controller,true);
                type.GetField("publicScreen",flags).SetValue(controller,"draft");
                var free = type.GetMethod("DraftPositionFree",flags);
                check(!(bool)free.Invoke(controller,null), "New draft cannot occupy an existing contribution's cell.");
                type.GetField("editing",flags).SetValue(controller,state.buildings[0]);
                check((bool)free.Invoke(controller,null), "Editing excludes only the original contribution.");
                draft.position = Vector3.zero;
                check((bool)free.Invoke(controller,null), "An empty cell is valid for moving a contribution.");
                var originalRows = state.buildings;
                state.buildings = new[] { originalRows[0], new CommunityBuilding {
                    id = Guid.NewGuid().ToString(), cell_x = 0, cell_z = 0 } };
                check(!(bool)free.Invoke(controller,null), "A refreshed snapshot invalidates a cell taken by another player.");
                var preview = new GameObject("Occupied draft preview"); preview.transform.SetParent(host.transform);
                type.GetField("draftView",flags).SetValue(controller,preview);
                type.GetMethod("UpdatePublicMode",flags).Invoke(controller,null);
                check(!preview.activeSelf, "An invalid draft does not render on top of an existing building.");
                var refresh = (System.Collections.IEnumerator)type.GetMethod("RunPublicRoutine",flags).Invoke(controller,
                    new object[] { Array.Empty<object>().GetEnumerator() });
                check(refresh.MoveNext() && !refresh.MoveNext() && ReferenceEquals(type.GetField("draft",flags).GetValue(controller),draft),
                    "Refreshing during editing preserves the draft and stays in the draft screen.");
                state.buildings = originalRows;
                type.GetMethod("RebuildPublicViews",flags).Invoke(controller,null);
                var views = (Transform)type.GetField("publicViewsRoot",flags).GetValue(controller);
                check(!views.Find(originalRows[0].id).gameObject.activeSelf, "Refreshing does not show a second copy of the contribution being edited.");
                type.GetMethod("CancelPublicDraft",flags).Invoke(controller,null);
                check(views.Find(originalRows[0].id).gameObject.activeSelf, "Cancelling editing restores the original contribution.");
                controller.Close();
                check(!controller.Active && !placement.CommunityMode && !game.UIOverlayOpen,"Returning restores the private interaction mode.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                singleton.SetValue(null,previous);
            }
        }
    }
}
