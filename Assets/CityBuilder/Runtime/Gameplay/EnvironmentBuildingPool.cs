using System;
using System.Collections.Generic;
using System.Linq;
using IndependentFeatures.Recognition;
using UnityEngine;

namespace CityBuilder
{
    public struct BuildingDraw
    {
        public int Definition;
        public string StableId, Pool;
        public Color Color;
        public int GenerationSeed;
        public bool HasGenerationSeed;
    }

    // Logical buildings have equal weight; extra art variants never increase a building's odds.
    public sealed class EnvironmentBuildingPool
    {
        private readonly CityBuildingCatalog catalog;
        private System.Random random;
        private readonly Dictionary<string,List<string>> bags = new Dictionary<string,List<string>>();
        public string Status { get; private set; }
        public EnvironmentBuildingPool(CityBuildingCatalog catalog, int seed)
        { this.catalog = catalog; random = new System.Random(seed); }
        public void BeginBatch(int seed) { random = new System.Random(seed); bags.Clear(); }
        public List<BuildingDraw> Draw(EnvironmentSnapshot snapshot, int count)
        {
            var draws = new List<BuildingDraw>();
            Status = snapshot == null ? "暂无环境识别" : snapshot.Status;
            if (!catalog || snapshot == null) return draws;
            var candidates = new Dictionary<string, List<int>>();
            var available = new List<KeyValuePair<string,float>>(); float total = 0;
            foreach (var pool in snapshot.Pools)
            {
                if (float.IsNaN(pool.Value) || float.IsInfinity(pool.Value) || pool.Value <= 0) continue;
                var eligible = new List<int>();
                for (int i = 0; i < catalog.Entries.Length; i++)
                {
                    var entry = catalog.Entries[i];
                    if (!entry.BelongsToPool(pool.Key) || !entry.Prefab) continue;
                    // Current snapshots must choose a prefab for an actual recognized fine label.
                    // Pool-only historical callers retain their original catalog behavior.
                    if (snapshot.Labels.Count > 0 && (entry.RecognitionLabels == null ||
                        !entry.RecognitionLabels.Any(label => snapshot.Labels.ContainsKey(label)))) continue;
                    eligible.Add(i);
                }
                bool exists = eligible.Count > 0;
                if (!exists) { Status += "\n" + CompanionProfile.PoolName(pool.Key) + "暂无建筑模型"; continue; }
                candidates[pool.Key] = eligible; available.Add(pool); total += pool.Value;
            }
            if (available.Count == 0) return draws;
            // Stable iteration order makes seeded verification independent of Dictionary implementation.
            available.Sort((a,b) => string.CompareOrdinal(a.Key,b.Key));
            for (int draw=0;draw<count;draw++)
            {
                int generationSeed = random.Next();
                var shapeRandom = new System.Random(generationSeed);
                double ticket = shapeRandom.NextDouble()*total;
                string selectedPool = available[available.Count-1].Key;
                foreach (var p in available) { ticket -= p.Value; if (ticket < 0) { selectedPool=p.Key; break; } }
                var eligibleIndices = candidates[selectedPool];
                string bagKey = selectedPool + ":" + string.Join(",", eligibleIndices);
                if (!bags.TryGetValue(bagKey,out var bag) || bag.Count == 0)
                {
                    bag = new List<string>();
                    foreach (int candidate in eligibleIndices)
                        if (!bag.Contains(catalog.Entries[candidate].BuildingId)) bag.Add(catalog.Entries[candidate].BuildingId);
                    for (int i=bag.Count-1;i>0;i--) { int j=random.Next(i+1); string b=bag[i];bag[i]=bag[j];bag[j]=b; }
                    bags[bagKey]=bag;
                }
                string building=bag[bag.Count-1]; bag.RemoveAt(bag.Count-1);
                var variants = new List<int>();
                foreach (int i in eligibleIndices)
                    if (catalog.Entries[i].BuildingId == building) variants.Add(i);
                int index=variants[shapeRandom.Next(variants.Count)];
                Color color=snapshot.Palette.Length==0 ? CityBuilderSettings.FallbackColorFromSeed(shapeRandom.Next()) :
                    CityBuilderSettings.NormalizeBuildingColor(snapshot.Palette[shapeRandom.Next(snapshot.Palette.Length)]);
                draws.Add(new BuildingDraw {Definition=index,StableId=catalog.Entries[index].StableId,Pool=selectedPool,Color=color,
                    HasGenerationSeed=true,GenerationSeed=generationSeed});
            }
            return draws;
        }
    }
}
