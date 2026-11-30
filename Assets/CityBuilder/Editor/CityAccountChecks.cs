using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.Editor
{
    public static class CityAccountChecks
    {
        [MenuItem("Tools/City Builder/Community/Run Account Checks")]
        public static void Run()
        {
            string oldUser = CitySaveStorage.UserId, oldCity = CitySaveStorage.CityId;
            string u1 = Guid.NewGuid().ToString(), u2 = Guid.NewGuid().ToString();
            string c1 = Guid.NewGuid().ToString(), c2 = Guid.NewGuid().ToString();
            string basePath = Path.GetFullPath(Path.Combine(Application.persistentDataPath, "CityBuilder", "Accounts"));
            string root1 = Path.Combine(basePath, Guid.Parse(u1).ToString("N"));
            string root2 = Path.Combine(basePath, Guid.Parse(u2).ToString("N"));
            if (!Path.GetFullPath(root1).StartsWith(basePath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFullPath(root2).StartsWith(basePath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Test paths must stay under the account storage directory.");
            if (Directory.Exists(root1) || Directory.Exists(root2)) throw new InvalidOperationException("Test directories already exist.");
            int assertions = 0;
            Action<bool, string> check = (ok, description) => { assertions++; if (!ok) throw new InvalidOperationException(description); };
            try
            {
                CitySaveStorage.UseScope(null, null);
                string legacyPath = CitySaveStorage.FilePath;
                byte[] legacy = File.Exists(legacyPath) ? File.ReadAllBytes(legacyPath) : null;
                CitySaveStorage.UseScope(u1, c1);
                check(CitySaveStorage.FilePath != legacyPath, "Account must not use the legacy save.");
                check(CitySaveStorage.Save(new CitySaveData { HasCity = true, LifetimePlayerPlacements = 11 }), "Save first city.");
                CitySaveStorage.UseScope(u1, c2);
                check(!CitySaveStorage.Load().HasCity, "Second city starts independently; cache must reset.");
                check(CitySaveStorage.Save(new CitySaveData { HasCity = true, LifetimePlayerPlacements = 22 }), "Save second city.");
                CitySaveStorage.UseScope(u2, c1);
                check(!CitySaveStorage.Load().HasCity, "Second account cannot inherit the first account's city.");
                check(CitySaveStorage.Save(new CitySaveData { HasCity = true, LifetimePlayerPlacements = 33 }), "Save second account.");
                CitySaveStorage.UseScope(u1, c1);
                check(CitySaveStorage.Load().LifetimePlayerPlacements == 11, "First city restored independently.");
                check(CitySaveStorage.ResetAll(), "Reset only the selected city.");
                CitySaveStorage.UseScope(u1, c2);
                check(CitySaveStorage.Load().LifetimePlayerPlacements == 22, "Reset cannot affect another city.");
                CitySaveStorage.UseScope(u2, c1);
                check(CitySaveStorage.Load().LifetimePlayerPlacements == 33, "Reset cannot affect another account.");
                string path = CitySaveStorage.FilePath;
                bool rejected = false;
                try { CitySaveStorage.UseScope("../bad", c1); } catch (ArgumentException) { rejected = true; }
                check(rejected && CitySaveStorage.FilePath == path, "Invalid IDs must not change storage scope.");
                check(legacy == null ? !File.Exists(legacyPath) : Convert.ToBase64String(legacy) == Convert.ToBase64String(File.ReadAllBytes(legacyPath)), "Legacy save remains untouched.");
                var cities = JsonUtility.FromJson<CityRows>("{\"items\":[{\"id\":\"" + c1 + "\",\"owner_id\":\"" + u1 + "\",\"name\":\"云上城市\",\"slug\":\"cloud-city\"}]}");
                check(cities.items.Length == 1 && cities.items[0].name == "云上城市", "City DTO supports Unicode names.");
#if UNITY_EDITOR_WIN
                var protect = typeof(CitySessionStore).GetMethod("Protect", BindingFlags.Static | BindingFlags.NonPublic);
                string encrypted = (string)protect.Invoke(null, new object[] { "synthetic-refresh-token", false });
                check(!string.IsNullOrEmpty(encrypted) && !encrypted.Contains("synthetic-refresh-token"), "Windows session encryption.");
                check((string)protect.Invoke(null, new object[] { encrypted, true }) == "synthetic-refresh-token", "Windows session decryption.");
#endif
                Debug.Log("[CityAccountChecks] PASS: " + assertions + " assertions (account/city isolation, cache reset, scoped reset, legacy preservation, DTO, secure session storage).");
            }
            finally
            {
                CitySaveStorage.UseScope(oldUser, oldCity);
                // Both exact paths contain fresh test UUIDs and were checked absent before testing.
                if (Directory.Exists(root1)) Directory.Delete(root1, true);
                if (Directory.Exists(root2)) Directory.Delete(root2, true);
            }
        }

        [Serializable] private sealed class CityRows { public BackendCity[] items; }
    }
}
