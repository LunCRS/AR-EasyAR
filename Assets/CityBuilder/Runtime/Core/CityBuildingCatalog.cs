using System;
using UnityEngine;

namespace CityBuilder
{
    [Serializable]
    public sealed class CityBuildingEntry
    {
        public string BuildingId, VariantId, DisplayName, PoolId, SourceGuid;
        public string[] PoolIds = Array.Empty<string>();
        public string[] RecognitionLabels = Array.Empty<string>();
        public GameObject Prefab;
        public string StableId => BuildingId + "/" + VariantId;
        public bool BelongsToPool(string pool)
        {
            if (string.IsNullOrEmpty(pool)) return false;
            if (PoolIds != null)
                for (int i = 0; i < PoolIds.Length; i++)
                    if (PoolIds[i] == pool) return true;
            return PoolId == pool;
        }
    }

    [CreateAssetMenu(menuName = "City Builder/Building Catalog")]
    public sealed class CityBuildingCatalog : ScriptableObject
    {
        public CityBuildingEntry[] Entries = Array.Empty<CityBuildingEntry>();
        public int Find(string stableId) => Array.FindIndex(Entries, e => e.StableId == stableId);
    }
}
