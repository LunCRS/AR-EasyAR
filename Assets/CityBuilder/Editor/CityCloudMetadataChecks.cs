using System;
using System.Reflection;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.Editor
{
    public static class CityCloudMetadataChecks
    {
        public static void Reproduce()
        {
            var type = typeof(CityCloudSaveService).GetNestedType("SyncState", BindingFlags.NonPublic);
            var original = Activator.CreateInstance(type, true);
            type.GetField("revision").SetValue(original, 8L);
            type.GetField("baseHash").SetValue(original, "synthetic-base-hash");
            string json = JsonUtility.ToJson(original, true);
            var decoded = JsonUtility.FromJson(json, type);
            bool phantom = type.GetField("pendingSnapshot").GetValue(decoded) != null;
            Debug.Log("[CityCloudMetadataChecks] REPRO: no pending write, snapshot after round-trip exists=" + phantom +
                "; old validation rejects=" + (string.IsNullOrEmpty((string)type.GetField("pendingWriteId").GetValue(decoded)) !=
                (type.GetField("pendingSnapshot").GetValue(decoded) == null)));
        }

        [MenuItem("Tools/City Builder/Community/Run Cloud Metadata Checks")]
        public static void Run()
        {
            int count = 0;
            Action<bool,string> check = (ok,message) => { count++; if (!ok) throw new InvalidOperationException(message); };
            var flags = BindingFlags.NonPublic | BindingFlags.Static;
            var service = typeof(CityCloudSaveService);
            var type = service.GetNestedType("SyncState",BindingFlags.NonPublic);
            Func<string,object> read = json => service.GetMethod("DeserializeState",flags).Invoke(null,new object[]{json});
            Func<object,string> write = value => (string)service.GetMethod("SerializeState",flags).Invoke(null,new[]{value});
            Func<object,string,object> get = (value,name) => type.GetField(name).GetValue(value);
            var state = Activator.CreateInstance(type,true);
            type.GetField("revision").SetValue(state,8L);
            type.GetField("baseHash").SetValue(state,"synthetic-base-hash");
            string legacy = JsonUtility.ToJson(state,true);
            var oldRoundTrip = JsonUtility.FromJson(legacy,type);
            check(get(oldRoundTrip,"pendingSnapshot") != null,"Reproduces Unity's phantom inline snapshot.");
            var recovered = read(legacy);
            check(get(recovered,"pendingSnapshot") == null && (long)get(recovered,"revision") == 8,"Legacy phantom normalized; server revision retained.");
            check((string)get(recovered,"baseHash") == "synthetic-base-hash","Legacy base hash retained.");
            string modern = write(recovered);
            check(modern.Contains("\"metadataVersion\": 2") && !modern.Contains("\"pendingSnapshot\":"),"New metadata excludes optional inline snapshot class.");
            for (int i=0;i<3;i++) recovered = read(write(recovered));
            check(get(recovered,"pendingSnapshot") == null && (long)get(recovered,"revision") == 8,"Repeated save/reload remains acknowledged with no phantom pending write.");
            string writeId = Guid.NewGuid().ToString();
            var pending = new CitySaveData(); // Valid pending empty/reset snapshot.
            type.GetField("pendingWriteId").SetValue(state,writeId);
            type.GetField("pendingSnapshot").SetValue(state,pending);
            recovered = read(write(state));
            check((string)get(recovered,"pendingWriteId") == writeId && get(recovered,"pendingSnapshot") != null,"Real pending write survives the new format.");
            recovered = read(JsonUtility.ToJson(state,true));
            check((string)get(recovered,"pendingWriteId") == writeId,"Real legacy pending upload retains its operation identity.");
            Action<string,string> reject = (json,reason) => {
                bool rejected = false;
                try { read(json); } catch (TargetInvocationException e) { rejected = e.InnerException != null; }
                check(rejected,reason);
            };
            reject("", "Empty files are rejected without regeneration.");
            reject("{broken", "Malformed JSON is rejected.");
            reject("{}", "A missing revision cannot reset sync history.");
            reject("{\"metadataVersion\":99,\"revision\":8}","Future metadata versions are retained for compatible apps.");
            reject("{\"metadataVersion\":2,\"revision\":8,\"pendingWriteId\":\"" + writeId + "\"}","A missing real pending snapshot cannot be discarded.");
            type.GetField("pendingWriteId").SetValue(state,null);
            pending.HasCity = true;
            reject(JsonUtility.ToJson(state),"Populated legacy snapshot without ID is not silently normalized.");
            string directory = Path.GetFullPath(Path.Combine("Logs","MetadataChecks-" + Guid.NewGuid().ToString("N")));
            if (!directory.StartsWith(Path.GetFullPath("Logs") + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) || Directory.Exists(directory))
                throw new InvalidOperationException("Unsafe metadata test directory.");
            try
            {
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory,"cloud_sync.json");
                File.WriteAllText(path,legacy);
                service.GetMethod("ReadStateFile",flags).Invoke(null,new object[]{path});
                var backups = Directory.GetFiles(directory,"*.bak");
                check(backups.Length == 1 && File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(backups[0])),"Legacy metadata is backed up byte-for-byte before migration.");
                File.WriteAllText(path,"{broken");
                bool rejected = false;
                try { service.GetMethod("ReadStateFile",flags).Invoke(null,new object[]{path}); } catch (TargetInvocationException) { rejected = true; }
                check(rejected && File.ReadAllText(path) == "{broken","Unreadable files remain untouched.");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory,true); }
            Debug.Log("[CityCloudMetadataChecks] PASS: " + count + " assertions (Unity null reproduction, legacy migration/backup, acknowledged/pending restart, invalid data preservation).");
        }
    }
}
