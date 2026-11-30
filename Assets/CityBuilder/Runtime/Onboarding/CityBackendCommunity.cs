using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Scripting;

namespace CityBuilder
{
    public sealed partial class CityBackendClient
    {
        [Serializable, Preserve] private sealed class PlaceQuery { public string p_place_id; }
        [Serializable, Preserve] private sealed class OperationQuery { public string p_operation_id; }
        [Serializable, Preserve] private sealed class ModeData { public string collaboration_mode; }
        [Serializable, Preserve] private sealed class MutationBody
        {
            public string p_place_id, p_operation_id, p_action, p_building_id;
            public long p_expected_revision;
            public CommunityBuildingData p_data;
            public string p_caption;
        }
        [Serializable, Preserve] private sealed class ModeMutationBody
        {
            public string p_place_id, p_operation_id, p_action, p_building_id;
            public long p_expected_revision;
            public ModeData p_data;
            public string p_caption = "";
        }
        public CommunityPlaceState CommunityState { get; private set; }
        public CommunityReceipt CommunityResult { get; private set; }
        public long LastHttpStatus => status;

        public IEnumerator ReadCommunityPlace(string placeId)
        {
            yield return CommunityRequest("/rest/v1/rpc/read_community_place", JsonUtility.ToJson(new PlaceQuery { p_place_id = placeId }));
            CommunityState = null;
            if (Error != null) yield break;
            try { CommunityState = JsonUtility.FromJson<CommunityPlaceState>(response); }
            catch (Exception) { Error = "Invalid community response. Existing progress is unchanged."; }
        }

        public IEnumerator ReadCommunityOperation(string operationId)
        {
            yield return CommunityRequest("/rest/v1/rpc/read_community_operation", JsonUtility.ToJson(new OperationQuery { p_operation_id = operationId }));
            CommunityResult = null;
            if (Error != null || (response ?? "").Trim() == "null") yield break;
            ParseCommunityReceipt();
        }

        public IEnumerator MutateCommunity(CommunityMutation mutation)
        {
            string json = JsonUtility.ToJson(new MutationBody {
                p_place_id = mutation.place_id, p_operation_id = mutation.operation_id, p_action = mutation.action,
                p_building_id = mutation.building_id, p_expected_revision = mutation.expected_revision,
                p_data = mutation.data, p_caption = mutation.caption ?? ""
            });
            if (mutation.action == "mode")
            {
                json = JsonUtility.ToJson(new ModeMutationBody {
                    p_place_id = mutation.place_id, p_operation_id = mutation.operation_id, p_action = mutation.action,
                    p_building_id = mutation.building_id, p_expected_revision = mutation.expected_revision,
                    p_data = new ModeData { collaboration_mode = mutation.collaboration_mode }
                });
            }
            yield return CommunityRequest("/rest/v1/rpc/mutate_community_building", json);
            CommunityResult = null;
            if (Error == null) ParseCommunityReceipt();
        }

        private void ParseCommunityReceipt()
        {
            try
            {
                CommunityResult = JsonUtility.FromJson<CommunityReceipt>(response);
                if (CommunityResult == null || !Guid.TryParse(CommunityResult.operation_id, out _) || CommunityResult.revision < 1)
                    throw new ArgumentException();
            }
            catch (Exception) { CommunityResult = null; Error = "Save result was not confirmed. Check the pending operation before trying again."; }
        }

        private IEnumerator CommunityRequest(string path, string json)
        {
            while (UserOperationActive || CityCloudSaveService.Instance.IsSyncing) yield return null;
            UserOperationActive = true;
            try { yield return AuthRequest("POST", path, json); }
            finally { UserOperationActive = false; }
        }
    }
}
