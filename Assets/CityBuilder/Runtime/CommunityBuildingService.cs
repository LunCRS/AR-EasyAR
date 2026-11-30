using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace CityBuilder
{
    /// <summary>Server-owned shared records and one durable, idempotent pending mutation per user/place.</summary>
    public sealed class CommunityBuildingService : MonoBehaviour
    {
        public CommunityPlaceState State { get; private set; }
        public CommunityMutation Pending { get; private set; }
        public bool Busy { get; private set; }
        public string Error { get; private set; }
        public string Status { get; private set; } = "Community not loaded.";
        private CommunityPlace place;
        private string userId, journalPath;
        private bool journalReady;
        private CityBackendClient Backend => CityBackendClient.Instance;

        public IEnumerator Load(CommunityPlace target)
        {
            if (Busy) yield break;
            Error = null;
            if (!Backend.HasSession) { Error = Status = "Sign in before loading a shared place."; yield break; }
            bool changed = place == null || place.id != target.id || userId != Backend.Session.user.id;
            if (changed || !journalReady)
            {
                place = target; userId = Backend.Session.user.id; State = null; Pending = null;
                journalPath = JournalPath(userId, target.id);
                journalReady = false;
                try { Pending = ReadJournal(journalPath, userId, target.id); journalReady = true; }
                catch (Exception) { Error = Status = "Pending-operation file is unreadable. Retain it for recovery before submitting more work."; yield break; }
            }
            Busy = true;
            try
            {
                Status = "Refreshing community...";
                yield return Backend.ReadCommunityPlace(target.id);
                if (Backend.Error != null) { Error = Status = Backend.Error; yield break; }
                CommunityPlaceState result = Backend.CommunityState;
                try { CommunityBuildingRules.ValidateState(result, target); }
                catch (Exception e) { Error = Status = e.Message; yield break; }
                State = result;
                Status = "Loaded " + State.buildings.Length + " shared buildings.";
                if (Pending != null) Status += " A previous operation needs CHECK / RETRY.";
            }
            finally { Busy = false; }
        }

        public IEnumerator Submit(CommunityMutation mutation)
        {
            if (Busy || Pending != null) { Error = "Check the existing pending operation first."; yield break; }
            Error = null;
            if (!journalReady || State == null || place == null || !Backend.HasSession || Backend.Session.user.id != userId || mutation.place_id != place.id)
            { Error = Status = "Reload the community before submitting."; yield break; }
            mutation.user_id = userId;
            mutation.operation_id = Guid.NewGuid().ToString();
            if (string.IsNullOrEmpty(mutation.building_id)) mutation.building_id = Guid.NewGuid().ToString();
            try { WriteJournal(journalPath, mutation); Pending = mutation; }
            catch (Exception) { Error = Status = "Cannot save a retry record on this device. Nothing was submitted."; yield break; }
            yield return RetryPending();
        }

        public IEnumerator RetryPending()
        {
            if (Busy || Pending == null) yield break;
            Error = null;
            if (!Backend.HasSession || Backend.Session.user.id != Pending.user_id)
            { Error = Status = "Sign in with the account that created this pending operation."; yield break; }
            Busy = true;
            try
            {
                Status = "Checking previous save result...";
                yield return Backend.ReadCommunityOperation(Pending.operation_id);
                if (Backend.Error != null) { Error = Status = "Operation not confirmed; retry record retained: " + Backend.Error; yield break; }
                if (Backend.CommunityResult == null)
                {
                    Status = "Submitting community change...";
                    yield return Backend.MutateCommunity(Pending);
                }
                if (Backend.Error != null)
                {
                    string reason = FriendlyError(Backend.Error);
                    if (Backend.ErrorCode == "P0001" || Backend.ErrorCode == "42501" || Backend.ErrorCode == "22023" ||
                        Backend.ErrorCode == "22P02" || Backend.ErrorCode == "23505")
                    {
                        if (!ClearJournal()) yield break;
                        Error = Status = reason + " No change was applied. Refresh before trying a new placement.";
                    }
                    else Error = Status = "Result not confirmed; CHECK / RETRY before making another change. " + reason;
                    yield break;
                }
                var receipt = Backend.CommunityResult;
                if (!ReceiptMatches(receipt, Pending))
                { Error = Status = "Unexpected save receipt. The pending operation is retained for checking."; yield break; }
                if (!ClearJournal()) yield break;
                Status = "Community change confirmed.";
            }
            finally { Busy = false; }
        }

        private bool ClearJournal()
        {
            try { if (File.Exists(journalPath)) File.Delete(journalPath); Pending = null; return true; }
            catch (Exception) { Error = Status = "Result received, but the retry record could not be cleared. Check it again before another change."; return false; }
        }

        public static bool ReceiptMatches(CommunityReceipt receipt, CommunityMutation pending) => receipt != null && pending != null &&
            receipt.operation_id == pending.operation_id && receipt.action == pending.action && receipt.building_id == pending.building_id && receipt.revision > 0;

        public static string JournalPath(string user, string place)
        {
            if (!Guid.TryParse(user, out var u) || !Guid.TryParse(place, out var p)) throw new ArgumentException("Invalid community journal IDs.");
            return Path.Combine(Application.persistentDataPath, "CityBuilder", "Community", u.ToString("N"), p.ToString("N"), "pending_operation.json");
        }

        public static void WriteJournal(string path, CommunityMutation operation)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(operation, true));
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }

        public static CommunityMutation ReadJournal(string path, string user, string place)
        {
            if (!File.Exists(path)) return null;
            var value = JsonUtility.FromJson<CommunityMutation>(File.ReadAllText(path));
            if (value == null || value.user_id != user || value.place_id != place || !Guid.TryParse(value.operation_id, out _) ||
                !Guid.TryParse(value.building_id, out _) || Array.IndexOf(new[] { "claim", "mode", "create", "update", "delete" }, value.action) < 0 || value.expected_revision < 0)
                throw new ArgumentException("Invalid pending operation.");
            return value;
        }

        private static string FriendlyError(string error)
        {
            if (error.Contains("COMMUNITY_CELL_OCCUPIED")) return "Another building already occupies that grid cell.";
            if (error.Contains("COMMUNITY_REVISION_CONFLICT")) return "The building or place settings changed on another device.";
            if (error.Contains("COMMUNITY_CLOSED")) return "The owner has closed contributions.";
            if (error.Contains("PLACE_ALREADY_MANAGED")) return "Another player already manages this place.";
            if (error.Contains("CANNOT_EDIT_OTHER_AUTHOR")) return "You can only edit your own buildings.";
            if (error.Contains("CANNOT_DELETE_OTHER_AUTHOR")) return "You cannot delete another player's building.";
            if (error.Contains("COMMUNITY_BUILDING_MISSING")) return "This building has already been removed.";
            return error;
        }
    }
}
