using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.Editor
{
    public static class CitySnapshotChecks
    {
        [MenuItem("Tools/City Builder/Community/Run Snapshot Checks")]
        public static void Run()
        {
            int assertions = 0;
            Action<bool, string> check = (ok, description) => { assertions++; if (!ok) throw new InvalidOperationException(description); };
            var model = new CityModel(5);
            model.InitializePopulation(6, 12345);
            model.AddCity(0, Color.white, Vector3Int.zero, true);
            var placed = model.AddCity(1, new Color(.21f, .42f, .63f), Vector3Int.right);
            placed.StableDefinition = "sample/tower-v2";
            placed.HasGenerationSeed = true; placed.GenerationSeed = 9347; placed.GeneratorVersion = 1;
            for (int i = 0; i < 7; i++) model.CollectToInventory(2, "sample/house-v1", Color.cyan, 100 + i);
            var stored = model.Records.Values.First(r => r.Location == BuildingLocation.Inventory);
            check(model.TryBeginDrag(stored.Id), "Begin a reserved backpack drag.");
            var original = model.ExportSaveData();
            original.HasCitySeed = true; original.CitySeed = -17423; original.CellSize = .048905864f;
            original.CollectionSequence = 19; original.BuildingAreaScale = 1.7f;
            original.Residents[0].Kind = "Resident_Wink";
            original.SetExtension("npc-current-state", "{\"walking\":true}");
            var snapshot = CitySnapshotCodec.Snapshot(original);
            CitySnapshotCodec.Validate(snapshot);
            check(snapshot.Extensions.Count == 0 && original.Extensions.Count == 1, "Cloud copy omits NPC state without mutating local extensions.");
            var roundTrip = JsonUtility.FromJson<CitySaveData>(JsonUtility.ToJson(snapshot));
            CitySnapshotCodec.Validate(roundTrip);
            var restored = new CityModel(5); restored.RestoreFromSave(roundTrip, 6, roundTrip.CitySeed);
            check(restored.Records[stored.Id].Location == BuildingLocation.Inventory && restored.DraggingId == 0, "Interrupted drag returns to its reserved backpack slot.");
            check(restored.Slots.SequenceEqual(model.Slots), "Backpack slots round-trip in order.");
            check(restored.OverflowCount == 2, "FIFO overflow is retained.");
            check(restored.Records[placed.Id].Grid == Vector3Int.right && restored.Records[placed.Id].Color == placed.Color, "Building location and RGBA survive JSON transport.");
            check(restored.Records[placed.Id].StableDefinition == "sample/tower-v2" && restored.Records[placed.Id].GenerationSeed == 9347 && restored.Records[placed.Id].HasGenerationSeed, "Shape variant ID and generation seed retained.");
            check(restored.Population.Records[0].Kind == "Resident_Wink" && restored.Population.Records[0].Name == original.Residents[0].Name, "NPC identity and kind retained.");
            check(roundTrip.CitySeed == -17423 && roundTrip.CollectionSequence == 19 && roundTrip.CellSize == original.CellSize, "City seed, sequence and coordinate cell size retained.");
            var shuffled = CitySnapshotCodec.Snapshot(snapshot); shuffled.Buildings.Reverse(); shuffled.Residents.Reverse();
            check(CitySnapshotCodec.Fingerprint(snapshot) == CitySnapshotCodec.Fingerprint(shuffled), "JSON array ordering cannot create a false sync conflict.");
            shuffled.Buildings.First(b => !b.IsBase).Color = Color.magenta;
            check(CitySnapshotCodec.Fingerprint(snapshot) != CitySnapshotCodec.Fingerprint(shuffled), "Recoloring is a real snapshot change.");
            var invalid = CitySnapshotCodec.Snapshot(snapshot); invalid.InventorySlots[0] = 999999;
            bool rejected = false; try { CitySnapshotCodec.Validate(invalid); } catch (Exception) { rejected = true; }
            check(rejected, "Invalid backpack ownership is rejected before cloud installation.");
            invalid = CitySnapshotCodec.Snapshot(snapshot); invalid.Version = 999;
            rejected = false; try { CitySnapshotCodec.Validate(invalid); } catch (Exception) { rejected = true; }
            check(rejected, "Future snapshot versions cannot overwrite current progress.");
            int seed = CitySnapshotCodec.Seed(roundTrip.CitySeed, roundTrip.CollectionSequence);
            check(seed == CitySnapshotCodec.Seed(-17423, 19) && seed != CitySnapshotCodec.Seed(-17423, 20), "Saved seed and sequence resume deterministic batch seeds.");
            CheckReceipts(snapshot, check);
            Debug.Log("[CitySnapshotChecks] PASS: " + assertions + " assertions (snapshot round-trip, shape/color/grid, seed, NPC kinds, backpack/FIFO, invalid data and durable upload receipts).");
        }

        private static void CheckReceipts(CitySaveData snapshot, Action<bool, string> check)
        {
            var root = Path.GetFullPath(Path.Combine("Logs", "SnapshotChecks-" + Guid.NewGuid().ToString("N")));
            var logRoot = Path.GetFullPath("Logs") + Path.DirectorySeparatorChar;
            if (!root.StartsWith(logRoot, StringComparison.OrdinalIgnoreCase) || Directory.Exists(root)) throw new InvalidOperationException("Unsafe test path.");
            var host = new GameObject("Snapshot receipt test");
            var cloud = host.AddComponent<CityCloudSaveService>();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var stateField = typeof(CityCloudSaveService).GetField("state", flags);
            var state = Activator.CreateInstance(stateField.FieldType, true);
            string writeId = Guid.NewGuid().ToString();
            stateField.FieldType.GetField("pendingSnapshot").SetValue(state, snapshot);
            stateField.FieldType.GetField("pendingWriteId").SetValue(state, writeId);
            stateField.SetValue(cloud, state);
            string path = Path.Combine(root, "cloud_sync.json");
            typeof(CityCloudSaveService).GetField("statePath", flags).SetValue(cloud, path);
            var receipt = new BackendCitySave { city_id = Guid.NewGuid().ToString(), revision = 8, last_write_id = writeId, snapshot = snapshot };
            typeof(CityCloudSaveService).GetField("remote", flags).SetValue(cloud, receipt);
            try
            {
                bool confirmed = (bool)typeof(CityCloudSaveService).GetMethod("ConfirmPending", flags).Invoke(cloud, null);
                check(confirmed && File.Exists(path), "A lost upload response can be acknowledged from the server write ID.");
                string metadata = File.ReadAllText(path);
                check(metadata.Contains("\"revision\": 8") && stateField.FieldType.GetField("pendingSnapshot").GetValue(state) == null, "Acknowledgement is durable and clears the pending write.");
                check((string)stateField.FieldType.GetField("baseHash").GetValue(state) == CitySnapshotCodec.Fingerprint(snapshot), "Acknowledged base matches the uploaded content.");
                stateField.FieldType.GetField("pendingWriteId").SetValue(state, writeId);
                stateField.FieldType.GetField("pendingSnapshot").SetValue(state, snapshot);
                receipt.snapshot = CitySnapshotCodec.Snapshot(snapshot); receipt.snapshot.BuildingAreaScale += 1;
                check(!(bool)typeof(CityCloudSaveService).GetMethod("ConfirmPending", flags).Invoke(cloud, null), "Matching write ID with different content is rejected.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                // Exact freshly generated path verified under this project's Logs directory above.
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
