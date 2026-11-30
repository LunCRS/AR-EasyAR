using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    // Identity belongs to the city model, never to a spawned view. Folding keeps this list.
    public sealed class ResidentRecord
    {
        public int Id { get; }
        public int Expression { get; }
        public int ColorIndex { get; }
        public string Name { get; }
        public string Kind { get; internal set; }
        internal ResidentRecord(int id, int expression, int color, string name)
        { Id = id; Expression = expression; ColorIndex = color; Name = string.IsNullOrEmpty(name) ? "Resident " + id : name; }
    }

    public sealed class CityResidentPopulation
    {
        public const int StartingPopulation = 5;
        public const int BuildingsPerResident = 3;
        private readonly List<ResidentRecord> records = new List<ResidentRecord>();
        private readonly List<int> expressionBag = new List<int>();
        private readonly System.Random random;
        private readonly int expressionCount;
        private readonly List<string> nameBag = new List<string>();
        private readonly string[] names;
        private int lastExpression = -1;
        public IReadOnlyList<ResidentRecord> Records => records;
        public int InitialBuildingCount { get; }
        public int HighestBuildingCount { get; private set; }
        public int Count => records.Count;

        public CityResidentPopulation(int initialBuildings, int expressions, int seed)
        {
            InitialBuildingCount = HighestBuildingCount = Math.Max(0, initialBuildings);
            expressionCount = Math.Max(1, expressions);
            names = NpcDialogueCorpus.NamePool;
            random = new System.Random(seed);
            ObserveBuildingCount(initialBuildings);
        }

        public void ObserveBuildingCount(int buildings)
        {
            HighestBuildingCount = Math.Max(HighestBuildingCount, buildings);
            int desired = StartingPopulation + (HighestBuildingCount - InitialBuildingCount) / BuildingsPerResident;
            while (records.Count < desired)
                records.Add(new ResidentRecord(records.Count + 1, NextExpression(),
                    random.Next(CityBuilderSettings.BuildingColorCount), NextName()));
        }

        internal void RestoreRecords(IList<ResidentSaveData> saved, int highestBuildingCount)
        {
            records.Clear(); expressionBag.Clear(); nameBag.Clear(); lastExpression = -1;
            HighestBuildingCount = Math.Max(InitialBuildingCount, highestBuildingCount);
            if (saved == null) return;
            for (int i = 0; i < saved.Count; i++)
            {
                var resident = saved[i];
                if (resident == null) continue;
                string name = string.IsNullOrEmpty(resident.Name) ? NextName() : resident.Name;
                records.Add(new ResidentRecord(resident.Id > 0 ? resident.Id : records.Count + 1,
                    Math.Max(0, resident.Expression),
                    Mathf.Clamp(resident.ColorIndex, 0, CityBuilderSettings.BuildingColorCount - 1), name) { Kind = resident.Kind });
            }
        }

        private string NextName()
        {
            if (nameBag.Count == 0)
            {
                nameBag.AddRange(names);
                for (int i = nameBag.Count - 1; i > 0; i--)
                { int j = random.Next(i + 1); var swap = nameBag[i]; nameBag[i] = nameBag[j]; nameBag[j] = swap; }
                var used = new HashSet<string>(records.ConvertAll(r => r.Name), StringComparer.OrdinalIgnoreCase);
                int firstFree = nameBag.FindIndex(n => !used.Contains(n));
                if (firstFree > 0) { var free = nameBag[firstFree]; nameBag.RemoveAt(firstFree); nameBag.Insert(0, free); }
            }
            string result = nameBag[0];
            nameBag.RemoveAt(0);
            return string.IsNullOrEmpty(result) ? "Resident " + (records.Count + 1) : result;
        }

        private int NextExpression()
        {
            if (expressionBag.Count == 0)
            {
                for (int i = 0; i < expressionCount; i++) expressionBag.Add(i);
                // Shuffle a fresh bag so expression assignment remains seeded but visibly varied.
                for (int i = expressionBag.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    int swap = expressionBag[i]; expressionBag[i] = expressionBag[j]; expressionBag[j] = swap;
                }
                // Avoid repeating the expression at a bag boundary when more than one option exists.
                if (expressionBag.Count > 1 && expressionBag[0] == lastExpression)
                {
                    int swap = expressionBag[0]; expressionBag[0] = expressionBag[1]; expressionBag[1] = swap;
                }
            }
            lastExpression = expressionBag[0];
            expressionBag.RemoveAt(0);
            return lastExpression;
        }
    }
}
