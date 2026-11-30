using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace CityBuilder
{
    /// <summary>Local-first snapshots with durable retries and optimistic revision checks.</summary>
    public sealed class CityCloudSaveService : MonoBehaviour
    {
        private static CityCloudSaveService instance;
        public static CityCloudSaveService Instance
        {
            get
            {
                if (!instance)
                {
                    instance = new GameObject("City cloud saves").AddComponent<CityCloudSaveService>();
                    DontDestroyOnLoad(instance.gameObject);
                    CitySaveStorage.Saved += instance.LocalSaved;
                }
                return instance;
            }
        }

        [Serializable] private sealed class SyncState
        {
            public long revision;
            public string baseHash;
            public string pendingWriteId;
            public CitySaveData pendingSnapshot;
        }
        // JsonUtility materializes null inline classes. Persist the optional snapshot as JSON text
        // so an acknowledged upload cannot turn into a phantom pending snapshot on reload.
        [Serializable] private sealed class SyncStateFile
        {
            public int metadataVersion;
            public long revision;
            public string baseHash;
            public string pendingWriteId;
            public string pendingSnapshotJson;
        }
        private SyncState state;
        private string cityId, userId, savePath, statePath;
        private bool active, running, dirty;
        private float nextAttempt;
        public bool Conflict { get; private set; }
        public bool CanEnter { get; private set; }
        public string Error { get; private set; }
        public string Status { get; private set; } = "No city selected.";
        public bool IsSyncing => running;
        private BackendCitySave remote;
        private CityBackendClient Backend => CityBackendClient.Instance;

        public IEnumerator PrepareCity(BackendCity city)
        {
            while (running || Backend.UserOperationActive) yield return null;
            active = false; CanEnter = false; Conflict = false; Error = null; remote = null;
            Backend.SelectCity(city);
            cityId = city.id; userId = Backend.Session.user.id;
            savePath = CitySaveStorage.FilePath;
            statePath = Path.Combine(Path.GetDirectoryName(savePath), "cloud_sync.json");
            state = new SyncState();
            if (File.Exists(statePath))
            {
                try
                {
                    state = ReadStateFile(statePath);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning("[CityCloudSave] Metadata load stopped (" + exception.GetType().Name + "): " + exception.Message);
                    Error = "Local cloud-sync metadata could not be loaded. Existing files are retained; no city progress was overwritten.";
                    Status = Error; yield break;
                }
            }
            var local = CitySaveStorage.Load();
            if (CitySaveStorage.LastLoadError != null) { Error = CitySaveStorage.LastLoadError; Status = Error; yield break; }
            if (!Validate(local)) yield break;
            running = true;
            Status = "Checking cloud save...";
            yield return Backend.ReadCitySave(cityId);
            running = false;
            if (Backend.Error != null)
            {
                Error = Backend.Error;
                // Existing on-device progress can continue; a new device must not invent a city over an unknown cloud save.
                CanEnter = local.HasCity;
                active = CanEnter; dirty = CanEnter;
                Status = "Local save available; cloud unavailable: " + Error;
                nextAttempt = Time.unscaledTime + 20;
                yield break;
            }
            remote = Backend.CloudSave;
            if (remote != null && !Validate(remote.snapshot)) yield break;
            if (remote != null && remote.city_id != cityId) { Error = "The cloud returned a different city."; Status = Error; yield break; }
            if (!ConfirmPending()) yield break;
            string localHash = CitySnapshotCodec.Fingerprint(local);
            string remoteHash = remote == null ? null : CitySnapshotCodec.Fingerprint(remote.snapshot);
            if (remote == null)
            {
                if (state.revision != 0) { MarkConflict(); yield break; }
                dirty = local.HasCity || state.pendingSnapshot != null;
            }
            else if (remoteHash == localHash)
            {
                if (!Acknowledge(remote)) yield break;
                dirty = false;
            }
            else if (localHash == state.baseHash || (!local.HasCity && string.IsNullOrEmpty(state.baseHash)) ||
                (!File.Exists(savePath) && state.pendingSnapshot == null))
            {
                if (remote.revision < state.revision) { MarkConflict(); yield break; }
                if (!InstallRemote()) yield break;
                dirty = false;
            }
            else if (remote.revision == state.revision && !string.IsNullOrEmpty(state.baseHash)) dirty = true;
            else { MarkConflict(); yield break; }
            active = true; CanEnter = true; nextAttempt = Time.unscaledTime + 2;
            Status = dirty ? "Local changes waiting for cloud sync." : "Cloud save ready.";
        }

        public void Deactivate()
        {
            // Normal home/account navigation awaits Suspend first. This also stops idle retries on the welcome screen.
            if (!running) active = false;
        }

        public IEnumerator ResolveConflict(bool useCloud)
        {
            if (!Conflict || running) yield break;
            Error = null;
            // Refresh revision before resolving; never force-write against an old conflict dialog.
            running = true;
            yield return Backend.ReadCitySave(cityId);
            running = false;
            if (Backend.Error != null) { Error = Backend.Error; yield break; }
            remote = Backend.CloudSave;
            if (remote != null && !Validate(remote.snapshot)) yield break;
            if (useCloud)
            {
                if (remote == null) { Error = "The cloud save no longer exists. Keep the local save or retry later."; yield break; }
                if (!InstallRemote()) yield break;
                dirty = false;
            }
            else
            {
                // Preserve the server copy locally before an explicitly chosen replacement.
                if (remote != null && !Backup("cloud_conflict_backup.json", JsonUtility.ToJson(remote, true))) yield break;
                state.revision = remote?.revision ?? 0;
                state.baseHash = remote == null ? null : CitySnapshotCodec.Fingerprint(remote.snapshot);
                state.pendingWriteId = null; state.pendingSnapshot = null;
                if (!Persist()) yield break;
                dirty = true;
            }
            Conflict = false; CanEnter = true; active = true; nextAttempt = Time.unscaledTime;
            Status = useCloud ? "Cloud save loaded; previous local copy retained." : "Local save chosen; cloud replacement queued.";
        }

        private bool ConfirmPending()
        {
            if (remote == null || string.IsNullOrEmpty(state.pendingWriteId) || remote.last_write_id != state.pendingWriteId) return true;
            if (CitySnapshotCodec.Fingerprint(remote.snapshot) != CitySnapshotCodec.Fingerprint(state.pendingSnapshot))
            { Error = "The server returned a mismatched write receipt."; Status = Error; return false; }
            return Acknowledge(remote);
        }

        private bool InstallRemote()
        {
            if (File.Exists(savePath) && !Backup("city_before_cloud_restore.json", File.ReadAllText(savePath))) return false;
            if (!CitySaveStorage.Save(remote.snapshot)) { Error = "Could not cache the cloud save on this device."; Status = Error; return false; }
            return Acknowledge(remote);
        }

        private bool Acknowledge(BackendCitySave receipt)
        {
            state.revision = receipt.revision;
            state.baseHash = CitySnapshotCodec.Fingerprint(receipt.snapshot);
            state.pendingSnapshot = null; state.pendingWriteId = null;
            return Persist();
        }

        private bool Backup(string name, string json)
        {
            try { AtomicWrite(Path.Combine(Path.GetDirectoryName(savePath), name), json); return true; }
            catch (Exception) { Error = "Could not retain a recovery copy; cloud replacement stopped."; Status = Error; return false; }
        }

        private bool Persist()
        {
            try { AtomicWrite(statePath, SerializeState(state)); return true; }
            catch (Exception) { Error = "Could not save cloud-sync metadata; local city remains on-device."; Status = Error; return false; }
        }

        private static SyncState ReadStateFile(string path)
        {
            string json = File.ReadAllText(path);
            var state = DeserializeState(json);
            var header = JsonUtility.FromJson<SyncStateFile>(json);
            if (header.metadataVersion == 0)
            {
                // Preserve the exact legacy bytes before any later acknowledgement rewrites metadata.
                File.Copy(path, path + ".legacy-" + Guid.NewGuid().ToString("N") + ".bak");
            }
            return state;
        }

        private static SyncState DeserializeState(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || !json.TrimStart().StartsWith("{", StringComparison.Ordinal))
                throw new ArgumentException("The metadata file is empty or is not a JSON object.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(json, "\"revision\"\\s*:"))
                throw new ArgumentException("The metadata revision is missing.");
            var file = JsonUtility.FromJson<SyncStateFile>(json);
            if (file == null) throw new ArgumentException("Missing sync metadata.");
            SyncState result;
            if (file.metadataVersion == 2)
            {
                bool hasWrite = !string.IsNullOrEmpty(file.pendingWriteId);
                bool hasSnapshot = !string.IsNullOrEmpty(file.pendingSnapshotJson);
                if (hasWrite != hasSnapshot) throw new ArgumentException("Pending write ID and snapshot do not match.");
                result = new SyncState { revision = file.revision, baseHash = file.baseHash, pendingWriteId = file.pendingWriteId,
                    pendingSnapshot = hasSnapshot ? JsonUtility.FromJson<CitySaveData>(file.pendingSnapshotJson) : null };
            }
            else if (file.metadataVersion == 0)
            {
                result = JsonUtility.FromJson<SyncState>(json);
                if (result != null && string.IsNullOrEmpty(result.pendingWriteId) && result.pendingSnapshot != null)
                {
                    var phantom = result.pendingSnapshot;
                    if (phantom.HasCity || (phantom.Buildings != null && phantom.Buildings.Count > 0) ||
                        (phantom.Residents != null && phantom.Residents.Count > 0) ||
                        (phantom.InventorySlots != null && phantom.InventorySlots.Exists(id => id != 0)) ||
                        (phantom.Overflow != null && phantom.Overflow.Count > 0) ||
                        (phantom.Extensions != null && phantom.Extensions.Count > 0))
                        throw new ArgumentException("Legacy metadata contains snapshot data without a pending write ID.");
                    // Only normalize the empty inline class manufactured by Unity; retain revision/hash.
                    result.pendingSnapshot = null;
                }
            }
            else throw new ArgumentException("Unsupported sync metadata version; use a compatible app.");
            ValidateState(result);
            return result;
        }

        private static string SerializeState(SyncState value)
        {
            ValidateState(value);
            return JsonUtility.ToJson(new SyncStateFile { metadataVersion = 2, revision = value.revision,
                baseHash = value.baseHash, pendingWriteId = value.pendingWriteId,
                pendingSnapshotJson = value.pendingSnapshot == null ? null : JsonUtility.ToJson(value.pendingSnapshot) }, true);
        }

        private static void ValidateState(SyncState value)
        {
            if (value == null || value.revision < 0 ||
                (string.IsNullOrEmpty(value.pendingWriteId) != (value.pendingSnapshot == null)))
                throw new ArgumentException("Invalid sync metadata or incomplete pending write.");
            if (!string.IsNullOrEmpty(value.pendingWriteId) && !Guid.TryParse(value.pendingWriteId, out _))
                throw new ArgumentException("Invalid pending write ID.");
            if (value.pendingSnapshot != null) CitySnapshotCodec.Validate(value.pendingSnapshot);
        }

        private static void AtomicWrite(string path, string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllText(temp, content);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        private bool Validate(CitySaveData snapshot)
        {
            try
            {
                CitySnapshotCodec.Validate(snapshot);
                var catalog = Resources.Load<CityBuildingCatalog>("CityBuilderBuildings/Catalog");
                if (snapshot.HasCity && catalog)
                    foreach (var building in snapshot.Buildings)
                        if (!building.IsBase && !string.IsNullOrEmpty(building.StableDefinition))
                        {
                            int index = catalog.Find(building.StableDefinition);
                            if (index < 0 || !catalog.Entries[index].Prefab)
                                throw new ArgumentException("Missing installed building: " + building.StableDefinition);
                        }
                return true;
            }
            catch (Exception exception) { Error = "Save retained without overwriting: " + exception.Message; Status = Error; return false; }
        }

        private void MarkConflict()
        {
            Conflict = true; active = false; CanEnter = false;
            Status = Error = "This device and the cloud have different progress. Choose which copy to continue with.";
        }

        private void LocalSaved(string path)
        {
            if (!active || path != savePath) return;
            dirty = true;
            // Fixed debounce window, not extended by repeated autosaves or an interrupted upload.
            if (nextAttempt < Time.unscaledTime) nextAttempt = Time.unscaledTime + 2;
        }

        private bool MatchesAccount => active && Backend.HasSession && Backend.Session.user.id == userId && CitySaveStorage.FilePath == savePath;

        private void Update()
        {
            if (MatchesAccount && dirty && !running && !Conflict && !Backend.UserOperationActive && Time.unscaledTime >= nextAttempt)
                StartCoroutine(SyncOnce());
        }

        public IEnumerator Flush()
        {
            while (running) yield return null;
            if (MatchesAccount && dirty && !Conflict && !Backend.UserOperationActive) yield return SyncOnce();
        }

        public IEnumerator Suspend()
        {
            yield return Flush();
            active = false;
        }

        private IEnumerator SyncOnce()
        {
            if (!MatchesAccount || running) yield break;
            running = true; Error = null; Status = "Syncing city...";
            yield return Backend.ReadCitySave(cityId);
            if (!MatchesAccount) { running = false; active = false; yield break; }
            if (Backend.Error != null) { Fail(Backend.Error); yield break; }
            remote = Backend.CloudSave;
            if (remote != null && !Validate(remote.snapshot)) { Fail(Error); yield break; }
            if (!ConfirmPending()) { Fail(Error); yield break; }
            var local = CitySaveStorage.Load();
            if (!Validate(local)) { Fail(Error); yield break; }
            string localHash = CitySnapshotCodec.Fingerprint(local);
            if (remote != null && CitySnapshotCodec.Fingerprint(remote.snapshot) == localHash)
            {
                if (!Acknowledge(remote)) { Fail(Error); yield break; }
                dirty = false; Finish(); yield break;
            }
            if ((remote?.revision ?? 0) != state.revision)
            {
                // Never install a remote update into an already running game behind its model.
                MarkConflict(); running = false; yield break;
            }
            if (state.pendingSnapshot == null)
            {
                state.pendingSnapshot = CitySnapshotCodec.Snapshot(local);
                state.pendingWriteId = Guid.NewGuid().ToString();
                if (!Persist()) { Fail(Error); yield break; }
            }
            yield return Backend.WriteCitySave(cityId, state.revision, state.pendingSnapshot, state.pendingWriteId);
            if (!MatchesAccount) { running = false; active = false; yield break; }
            if (Backend.Error != null)
            {
                if (Backend.Error.Contains("CLOUD_SAVE_CONFLICT")) { MarkConflict(); running = false; yield break; }
                Fail(Backend.Error); yield break;
            }
            var receipt = Backend.CloudSave;
            if (receipt == null || receipt.city_id != cityId || receipt.last_write_id != state.pendingWriteId ||
                CitySnapshotCodec.Fingerprint(receipt.snapshot) != CitySnapshotCodec.Fingerprint(state.pendingSnapshot))
            { Fail("Cloud save acknowledgement did not match the uploaded snapshot."); yield break; }
            if (!Acknowledge(receipt)) { Fail(Error); yield break; }
            dirty = CitySnapshotCodec.Fingerprint(CitySaveStorage.Load()) != state.baseHash;
            Finish();
        }

        private void Finish() { running = false; nextAttempt = Time.unscaledTime + 3; Status = dirty ? "New changes queued for sync." : "City saved to cloud."; }
        private void Fail(string reason) { Error = reason; Status = "Saved on this device; cloud sync pending: " + reason; running = false; nextAttempt = Time.unscaledTime + 20; }
        private void OnApplicationPause(bool paused) { if (paused) nextAttempt = 0; }
        private void OnDestroy()
        {
            CitySaveStorage.Saved -= LocalSaved;
            if (instance == this) instance = null;
        }
    }
}
