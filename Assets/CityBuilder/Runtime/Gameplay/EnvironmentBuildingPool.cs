using System;
using System.Collections.Generic;
using IndependentFeatures.Recognition;
using UnityEngine;

namespace CityBuilder
{
    public struct BuildingDraw
    {
        public int Definition;
        public string StableId, Pool;
        public Color Color;
    }

    // Logical buildings have equal weight; extra art variants never increase a building's odds.
    public sealed class EnvironmentBuildingPool
    {
        private readonly CityBuildingCatalog catalog;
        private readonly System.Random random;
        private readonly Dictionary<string,List<string>> bags = new Dictionary<string,List<string>>();
        public string Status { get; private set; }
        public EnvironmentBuildingPool(CityBuildingCatalog catalog, int seed)
        { this.catalog = catalog; random = new System.Random(seed); }
        public List<BuildingDraw> Draw(EnvironmentSnapshot snapshot, int count)
        {
            var draws = new List<BuildingDraw>();
            Status = snapshot == null ? "暂无环境识别" : snapshot.Status;
            if (!catalog || snapshot == null) return draws;
            var available = new List<KeyValuePair<string,float>>(); float total = 0;
            foreach (var pool in snapshot.Pools)
            {
                bool exists = Array.Exists(catalog.Entries, e => e.BelongsToPool(pool.Key) && e.Prefab);
                if (!exists) { Status += "\n" + CompanionProfile.PoolName(pool.Key) + "暂无建筑模型"; continue; }
                available.Add(pool); total += pool.Value;
            }
            if (available.Count == 0) return draws;
            // Stable iteration order makes seeded verification independent of Dictionary implementation.
            available.Sort((a,b) => string.CompareOrdinal(a.Key,b.Key));
            for (int draw=0;draw<count;draw++)
            {
                double ticket = random.NextDouble()*total;
                string selectedPool = available[available.Count-1].Key;
                foreach (var p in available) { ticket -= p.Value; if (ticket < 0) { selectedPool=p.Key; break; } }
                if (!bags.TryGetValue(selectedPool,out var bag) || bag.Count == 0)
                {
                    bag = new List<string>();
                    foreach (var entry in catalog.Entries)
                        if (entry.BelongsToPool(selectedPool) && entry.Prefab && !bag.Contains(entry.BuildingId)) bag.Add(entry.BuildingId);
                    for (int i=bag.Count-1;i>0;i--) { int j=random.Next(i+1); string b=bag[i];bag[i]=bag[j];bag[j]=b; }
                    bags[selectedPool]=bag;
                }
                string building=bag[bag.Count-1]; bag.RemoveAt(bag.Count-1);
                var variants = new List<int>();
                for(int i=0;i<catalog.Entries.Length;i++)
                    if(catalog.Entries[i].BelongsToPool(selectedPool) && catalog.Entries[i].BuildingId==building && catalog.Entries[i].Prefab) variants.Add(i);
                int index=variants[random.Next(variants.Count)];
                Color color=snapshot.Palette.Length==0 ? CityBuilderSettings.FallbackColorFromSeed(random.Next()) :
                    CityBuilderSettings.NormalizeBuildingColor(snapshot.Palette[random.Next(snapshot.Palette.Length)]);
                draws.Add(new BuildingDraw {Definition=index,StableId=catalog.Entries[index].StableId,Pool=selectedPool,Color=color});
            }
            return draws;
        }
    }
}
