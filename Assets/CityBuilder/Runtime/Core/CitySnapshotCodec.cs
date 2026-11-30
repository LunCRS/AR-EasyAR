using System;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace CityBuilder
{
    /// <summary>Portable city state. Walking, animation and local NPC dialogue state are excluded.</summary>
    public static class CitySnapshotCodec
    {
        public static CitySaveData Snapshot(CitySaveData source)
        {
            var copy = JsonUtility.FromJson<CitySaveData>(JsonUtility.ToJson(source));
            copy.Extensions = new System.Collections.Generic.List<CitySaveExtension>();
            copy.Buildings.Sort((a, b) => a.Id.CompareTo(b.Id));
            copy.Residents.Sort((a, b) => a.Id.CompareTo(b.Id));
            return copy;
        }

        public static string Fingerprint(CitySaveData source)
        {
            using (var hash = SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(JsonUtility.ToJson(Snapshot(source)))));
        }

        public static void Validate(CitySaveData data)
        {
            if (data == null || data.Version < 1 || data.Version > CitySaveData.CurrentVersion)
                throw new ArgumentException("This save requires a different app version.");
            if (data.Buildings == null || data.Residents == null || data.InventorySlots == null || data.Overflow == null)
                throw new ArgumentException("The save is missing a building, resident or inventory list.");
            if (data.Buildings.Count > 10000 || data.Residents.Count > 10000 || data.CollectionSequence < 0 ||
                !Finite(data.BuildingAreaScale) || data.BuildingAreaScale <= 0 || !Finite(data.CellSize) || data.CellSize < 0)
                throw new ArgumentException("The save contains invalid sizes or counts.");
            if (!data.HasCity)
            {
                if (data.Buildings.Count != 0 || data.Residents.Count != 0 || data.Overflow.Count != 0 || data.InventorySlots.Exists(id => id != 0))
                    throw new ArgumentException("An empty city must not contain owned objects.");
                return;
            }
            if (data.InventorySlots.Count != 5) throw new ArgumentException("This save has an incompatible backpack capacity.");
            int bases = 0, expressions = 1;
            foreach (var b in data.Buildings)
            {
                if (b == null || b.Id <= 0 || b.Id == int.MaxValue || !Finite(b.Color.r) || !Finite(b.Color.g) ||
                    !Finite(b.Color.b) || !Finite(b.Color.a) || b.GeneratorVersion > 1 ||
                    (b.Location != BuildingLocation.City && b.Location != BuildingLocation.Inventory && b.Location != BuildingLocation.Overflow))
                    throw new ArgumentException("The save contains an invalid or transient building.");
                if (b.IsBase) bases++;
            }
            if (bases != 1) throw new ArgumentException("The save must contain exactly one city base.");
            var ids = new System.Collections.Generic.HashSet<int>();
            foreach (var r in data.Residents)
            {
                if (r == null || r.Id <= 0 || !ids.Add(r.Id) || r.Expression < 0 || r.Expression > 1000)
                    throw new ArgumentException("The save contains an invalid NPC identity.");
                expressions = Math.Max(expressions, r.Expression + 1);
            }
            // Production ownership validation checks slots, FIFO ordering, occupied cells and support.
            new CityModel(5).RestoreFromSave(data, expressions, data.CitySeed);
        }

        public static int Seed(int citySeed, int sequence)
        {
            unchecked
            {
                uint value = (uint)citySeed ^ ((uint)sequence + 0x9e3779b9u);
                value ^= value >> 16; value *= 0x85ebca6bu; value ^= value >> 13;
                return (int)(value ^ (value >> 16));
            }
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
