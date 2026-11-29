using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CityBuilder
{
    /// <summary>
    /// Versioned, intentionally flat data transfer objects used by the city save file.
    /// New gameplay systems can add fields or use Extensions without changing the file path.
    /// </summary>
    [Serializable]
    public sealed class CitySaveData
    {
        public const int CurrentVersion = 2;
        public int Version = CurrentVersion;
        public bool HasCity;
        public bool TutorialCompleted;
        public int LifetimePlayerPlacements;
        public int PopulationHighestBuildingCount;
        public float BuildingAreaScale = 1f;
        public List<BuildingSaveData> Buildings = new List<BuildingSaveData>();
        public List<int> InventorySlots = new List<int>();
        public List<int> Overflow = new List<int>();
        public List<ResidentSaveData> Residents = new List<ResidentSaveData>();

        // Extension records preserve future system data when an older build rewrites the file.
        public List<CitySaveExtension> Extensions = new List<CitySaveExtension>();

        public CitySaveData() { }

        public CitySaveExtension FindExtension(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            for (int i = 0; i < Extensions.Count; i++)
                if (Extensions[i] != null && Extensions[i].Key == key) return Extensions[i];
            return null;
        }

        public void SetExtension(string key, string json)
        {
            if (string.IsNullOrEmpty(key)) return;
            var extension = FindExtension(key);
            if (extension == null)
            {
                Extensions.Add(new CitySaveExtension { Key = key, Json = json ?? string.Empty });
                return;
            }
            extension.Json = json ?? string.Empty;
        }
    }

    [Serializable]
    public sealed class CitySaveExtension
    {
        public string Key;
        public string Json;
    }

    [Serializable]
    public sealed class BuildingSaveData
    {
        public int Id;
        public int Definition;
        public string StableDefinition;
        public Color Color;
        public bool IsBase;
        public BuildingLocation Location;
        public Vector3Int Grid;
        public Vector3 CollectionPosition;
        public int Slot = -1;
        public bool PopulationAwarded;
    }

    [Serializable]
    public sealed class ResidentSaveData
    {
        public int Id;
        public int Expression;
        public int ColorIndex;
        public string Name;
    }

    /// <summary>
    /// Owns the on-device JSON file. It is deliberately independent from a MonoBehaviour so
    /// both runtime systems and editor reset tools can use the same format.
    /// </summary>
    public static class CitySaveStorage
    {
        public const string FileName = "city_save.json";
        private static CitySaveData cached;
        private static bool loaded;

        public static string FilePath => Path.Combine(Application.persistentDataPath, "CityBuilder", FileName);

        public static CitySaveData Load()
        {
            if (loaded) return cached;
            loaded = true;
            cached = new CitySaveData();
            if (!File.Exists(FilePath)) return cached;

            try
            {
                var json = File.ReadAllText(FilePath);
                var data = JsonUtility.FromJson<CitySaveData>(json);
                if (data == null || data.Version <= 0 || data.Version > CitySaveData.CurrentVersion)
                {
                    Debug.LogWarning("[CityBuilder] Ignoring an unsupported city save version.");
                    return cached;
                }
                Normalize(data);
                cached = data;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[CityBuilder] Failed to read city save; starting with a fresh city. " + exception.Message);
            }
            return cached;
        }

        public static bool Save(CitySaveData data)
        {
            if (data == null) return false;
            Normalize(data);
            data.Version = CitySaveData.CurrentVersion;
            var path = FilePath;
            var directory = Path.GetDirectoryName(path);
            var temporary = path + ".tmp";
            try
            {
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(temporary, JsonUtility.ToJson(data, true));
                if (File.Exists(path))
                {
                    try { File.Replace(temporary, path, null); }
                    catch
                    {
                        File.Delete(path);
                        File.Move(temporary, path);
                    }
                }
                else File.Move(temporary, path);
                cached = data; loaded = true;
                return true;
            }
            catch (Exception exception)
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                Debug.LogWarning("[CityBuilder] Failed to write city save. " + exception.Message);
                return false;
            }
        }

        public static void ClearTutorialCompletion()
        {
            var data = Load();
            data.TutorialCompleted = false;
            Save(data);
        }

        // Use the same checked replacement as a normal save. A failed reset keeps
        // the loaded data intact so the confirmation UI can report the failure.
        public static bool ResetAll() => Save(new CitySaveData());

        public static void ResetCacheForEditor()
        {
            cached = null;
            loaded = false;
        }

        private static void Normalize(CitySaveData data)
        {
            if (data.Buildings == null) data.Buildings = new List<BuildingSaveData>();
            if (data.InventorySlots == null) data.InventorySlots = new List<int>();
            if (data.Overflow == null) data.Overflow = new List<int>();
            if (data.Residents == null) data.Residents = new List<ResidentSaveData>();
            if (data.Extensions == null) data.Extensions = new List<CitySaveExtension>();
            if (float.IsNaN(data.BuildingAreaScale) || float.IsInfinity(data.BuildingAreaScale) || data.BuildingAreaScale <= 0)
                data.BuildingAreaScale = 1f;
        }
    }
}
