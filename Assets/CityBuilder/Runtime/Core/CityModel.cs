using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    public enum BuildingLocation { Collectible, City, Inventory, Overflow, Dragging }

    public sealed class BuildingRecord
    {
        public int Id { get; internal set; }
        public int Definition { get; internal set; }
        public string StableDefinition { get; set; }
        public bool HasGenerationSeed { get; set; }
        public int GenerationSeed { get; set; }
        public int GeneratorVersion { get; set; }
        public Color Color { get; internal set; }
        public bool IsBase { get; internal set; }
        public BuildingLocation Location { get; internal set; }
        public Vector3Int Grid { get; internal set; }
        public Vector3 CollectionPosition { get; internal set; }
        public int Slot { get; internal set; } = -1;
        internal BuildingLocation DragOrigin;
        internal Vector3Int OriginGrid;
        internal int OriginSlot;
        internal bool PopulationAwarded;
        public BuildingLocation DragSource => DragOrigin;
        public Vector3Int DragSourceGrid => OriginGrid;
        public int DragSourceSlot => OriginSlot;
    }

    // Authoritative ownership. Visuals and animations never create inventory entries.
    public sealed class CityModel
    {
        private readonly Dictionary<int, BuildingRecord> records = new Dictionary<int, BuildingRecord>();
        private readonly Dictionary<Vector3Int, int> occupied = new Dictionary<Vector3Int, int>();
        private readonly int[] slots;
        private readonly Queue<int> overflow = new Queue<int>();
        private int nextId = 1;
        public int DraggingId { get; private set; }
        public IReadOnlyDictionary<int, BuildingRecord> Records => records;
        public IReadOnlyDictionary<Vector3Int, int> Occupied => occupied;
        public IReadOnlyList<int> Slots => slots;
        public int OverflowCount => overflow.Count;
        public int Count => records.Count;
        public CityResidentPopulation Population { get; private set; }
        // Counts only successful player placements. Seeded city buildings and moves do not count.
        public int LifetimePlayerPlacements { get; private set; }
        public int PlacedBuildingCount
        {
            get
            {
                int count = 0;
                foreach (var record in records.Values)
                    if (!record.IsBase && (record.Location == BuildingLocation.City ||
                        (record.Location == BuildingLocation.Dragging && record.DragSource == BuildingLocation.City))) count++;
                return count;
            }
        }
        public void InitializePopulation(int expressions, int seed)
        {
            if (Population == null) Population = new CityResidentPopulation(0, expressions, seed);
        }
        public int FirstFreeSlot => Array.IndexOf(slots, 0);
        public event Action Changed;
        private void NotifyChanged()
        {
            Population?.ObserveBuildingCount(LifetimePlayerPlacements);
            Changed?.Invoke();
        }

        public CityModel(int capacity = 5) { slots = new int[Math.Max(1, capacity)]; }

        public CitySaveData ExportSaveData()
        {
            var data = new CitySaveData {
                HasCity = true,
                LifetimePlayerPlacements = LifetimePlayerPlacements,
                PopulationHighestBuildingCount = Population?.HighestBuildingCount ?? 0
            };
            foreach (var record in records.Values)
            {
                // A process can be interrupted during a drag. Persist the drag origin so the
                // next launch always starts from a valid ownership state.
                var location = record.Location;
                var grid = record.Grid;
                var slot = record.Slot;
                if (location == BuildingLocation.Dragging)
                {
                    location = record.DragOrigin;
                    grid = record.OriginGrid;
                    slot = record.OriginSlot;
                }
                if (location == BuildingLocation.Collectible) continue;
                data.Buildings.Add(new BuildingSaveData {
                    Id = record.Id,
                    Definition = record.Definition,
                    StableDefinition = record.StableDefinition,
                    Color = record.Color,
                    IsBase = record.IsBase,
                    Location = location,
                    Grid = grid,
                    CollectionPosition = record.CollectionPosition,
                    Slot = slot,
                    PopulationAwarded = record.PopulationAwarded,
                    HasGenerationSeed = record.HasGenerationSeed, GenerationSeed = record.GenerationSeed, GeneratorVersion = record.GeneratorVersion
                });
            }
            for (int i = 0; i < slots.Length; i++) data.InventorySlots.Add(slots[i]);
            foreach (var id in overflow) data.Overflow.Add(id);
            if (Population != null)
                foreach (var resident in Population.Records)
                    data.Residents.Add(new ResidentSaveData {
                        Id = resident.Id,
                        Expression = resident.Expression,
                        ColorIndex = resident.ColorIndex,
                        Name = resident.Name, Kind = resident.Kind
                    });
            return data;
        }

        public void RestoreFromSave(CitySaveData data, int residentExpressionCount, int residentSeed)
        {
            if (data == null || !data.HasCity) throw new ArgumentException("City save is empty.");
            if (data.Buildings == null || data.Buildings.Count == 0) throw new ArgumentException("City save has no buildings.");

            records.Clear(); occupied.Clear(); overflow.Clear();
            Array.Clear(slots, 0, slots.Length);
            DraggingId = 0; nextId = 1;

            int maximumId = 0;
            foreach (var saved in data.Buildings)
            {
                if (saved == null || saved.Id <= 0 || records.ContainsKey(saved.Id))
                    throw new ArgumentException("City save contains duplicate or invalid building IDs.");
                if (saved.Location == BuildingLocation.Dragging)
                    throw new ArgumentException("City save contains a transient drag state.");
                var record = new BuildingRecord {
                    Id = saved.Id,
                    Definition = saved.Definition,
                    StableDefinition = saved.StableDefinition,
                    Color = saved.Color,
                    IsBase = saved.IsBase,
                    Location = saved.Location,
                    Grid = saved.Grid,
                    CollectionPosition = saved.CollectionPosition,
                    Slot = saved.Slot,
                    PopulationAwarded = saved.PopulationAwarded,
                    HasGenerationSeed = saved.HasGenerationSeed, GenerationSeed = saved.GenerationSeed, GeneratorVersion = saved.GeneratorVersion
                };
                records.Add(record.Id, record);
                maximumId = Math.Max(maximumId, record.Id);
            }

            if (data.InventorySlots != null)
                for (int i = 0; i < Math.Min(slots.Length, data.InventorySlots.Count); i++)
                    slots[i] = data.InventorySlots[i];

            if (data.Overflow != null)
                foreach (var id in data.Overflow) overflow.Enqueue(id);

            foreach (var record in records.Values)
            {
                if (record.Location == BuildingLocation.City)
                {
                    if (record.Grid.y < 0 || occupied.ContainsKey(record.Grid))
                        throw new ArgumentException("City save contains invalid grid ownership.");
                    occupied.Add(record.Grid, record.Id);
                }
            }

            LifetimePlayerPlacements = Math.Max(0, data.LifetimePlayerPlacements);
            nextId = maximumId == int.MaxValue ? int.MaxValue : maximumId + 1;
            InitializePopulation(Math.Max(1, residentExpressionCount), residentSeed);
            Population.RestoreRecords(data.Residents, data.PopulationHighestBuildingCount);
            Validate();
        }

        public BuildingRecord AddCity(int definition, Color color, Vector3Int grid, bool locked = false)
        {
            if (grid.y < 0 || occupied.ContainsKey(grid) || !HasSupport(grid))
                throw new ArgumentException("Occupied grid or building has no lower support.");
            var item = Add(definition, color, BuildingLocation.City);
            item.Grid = grid; item.IsBase = locked; item.PopulationAwarded = true; occupied.Add(grid, item.Id);
            NotifyChanged(); return item;
        }

        public BuildingRecord AddCollectible(int definition, Color color, Vector3 position)
        {
            var item = Add(definition, color, BuildingLocation.Collectible);
            item.CollectionPosition = position; NotifyChanged(); return item;
        }

        public void ClearCollectibles()
        {
            if (DraggingId != 0) CancelDrag();
            var remove = new List<int>();
            foreach (var item in records.Values)
                if (item.Location == BuildingLocation.Collectible) remove.Add(item.Id);
            foreach (int id in remove) records.Remove(id);
            NotifyChanged();
        }

        public BuildingRecord CollectToInventory(int definition, string stableId, Color color, int? generationSeed = null)
        {
            var item = Add(definition, color, BuildingLocation.Collectible);
            item.StableDefinition = stableId;
            item.HasGenerationSeed = generationSeed.HasValue;
            item.GenerationSeed = generationSeed.GetValueOrDefault();
            item.GeneratorVersion = generationSeed.HasValue ? 1 : 0;
            Store(item);
            NotifyChanged();
            return item;
        }

        private BuildingRecord Add(int definition, Color color, BuildingLocation location)
        {
            var item = new BuildingRecord { Id = nextId++, Definition = definition, Color = color, Location = location };
            records.Add(item.Id, item); return item;
        }

        public bool CanBeginDrag(int id)
        {
            if (!records.TryGetValue(id, out var item) || item.IsBase || item.Location == BuildingLocation.Dragging ||
                item.Location == BuildingLocation.Overflow || (item.Location == BuildingLocation.City &&
                occupied.ContainsKey(item.Grid + Vector3Int.up))) return false;
            if (item.Location == BuildingLocation.City)
                foreach (var pair in occupied)
                    if (pair.Value != id && pair.Key.y > 0 && !HasSupportExcluding(pair.Key, id)) return false;
            return true;
        }

        public bool TryBeginDrag(int id)
        {
            if (DraggingId != 0 || !CanBeginDrag(id)) return false;
            var item = records[id];
            item.DragOrigin = item.Location; item.OriginGrid = item.Grid; item.OriginSlot = item.Slot;
            if (item.Location == BuildingLocation.City) occupied.Remove(item.Grid);
            // Inventory slot stays reserved until a successful commit.
            item.Location = BuildingLocation.Dragging; DraggingId = id;
            NotifyChanged(); return true;
        }

        public List<Vector3Int> Candidates()
        {
            var set = new HashSet<Vector3Int>();
            foreach (var grid in occupied.Keys)
            {
                AddCandidate(set, grid + Vector3Int.right); AddCandidate(set, grid + Vector3Int.left);
                AddCandidate(set, grid + Vector3Int.forward); AddCandidate(set, grid + Vector3Int.back);
                if (!records[occupied[grid]].IsBase) AddCandidate(set, grid + Vector3Int.up);
            }
            var result = new List<Vector3Int>(set);
            result.Sort((a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.x != b.x ? a.x.CompareTo(b.x) : a.z.CompareTo(b.z));
            return result;
        }

        private void AddCandidate(HashSet<Vector3Int> set, Vector3Int position)
        {
            if (position.y >= 0 && !occupied.ContainsKey(position) && HasSupport(position)) set.Add(position);
        }

        private bool HasSupport(Vector3Int position)
        {
            if (position.y == 0) return true;
            if (position.y <= 0) return false;
            return HasBelowSupport(position) || HasSideSupport(position, out _);
        }

        public bool HasBelowSupport(Vector3Int position)
        {
            return position.y > 0 && occupied.TryGetValue(position + Vector3Int.down, out int below) && !records[below].IsBase;
        }

        private bool HasSupportExcluding(Vector3Int position, int excludedId)
        {
            if (position.y == 0) return true;
            if (position.y <= 0) return false;
            if (occupied.TryGetValue(position + Vector3Int.down, out int below) && below != excludedId && !records[below].IsBase)
                return true;
            return HasSideSupportExcluding(position, excludedId);
        }

        public bool TryGetSideDirection(Vector3Int position, out Vector3Int direction)
        {
            return HasSideSupport(position, out direction);
        }

        private bool HasSideSupport(Vector3Int position, out Vector3Int direction)
        {
            return HasSideSupport(position, out direction, 0);
        }

        private bool HasSideSupportExcluding(Vector3Int position, int excludedId)
        {
            return HasSideSupport(position, out _, excludedId);
        }

        private bool HasSideSupport(Vector3Int position, out Vector3Int direction, int excludedId)
        {
            direction = Vector3Int.zero;
            if (position.y <= 0) return false;
            var sides = new[] { Vector3Int.right, Vector3Int.left, Vector3Int.forward, Vector3Int.back };
            for (int i = 0; i < sides.Length; i++)
            {
                var neighbour = position - sides[i];
                if (occupied.TryGetValue(neighbour, out int id) && id != excludedId && !records[id].IsBase)
                {
                    direction = sides[i];
                    return true;
                }
            }
            return false;
        }

        public bool Release(int id, Vector3Int? target, bool storeOnMiss = false)
        {
            if (DraggingId != id || !records.TryGetValue(id, out var item)) return false;
            if (target.HasValue && Candidates().Contains(target.Value))
            {
                if (item.DragOrigin == BuildingLocation.Inventory) slots[item.OriginSlot] = 0;
                item.Location = BuildingLocation.City; item.Grid = target.Value; item.Slot = -1;
                occupied.Add(item.Grid, id);
                if (item.DragSource != BuildingLocation.City && !item.PopulationAwarded)
                {
                    item.PopulationAwarded = true;
                    LifetimePlayerPlacements++;
                }
                Promote();
            }
            else if (storeOnMiss && item.DragOrigin != BuildingLocation.Inventory) Store(item);
            else Restore(item);
            DraggingId = 0; NotifyChanged(); return true;
        }

        public void CancelDrag()
        {
            if (DraggingId == 0) return;
            Restore(records[DraggingId]); DraggingId = 0; NotifyChanged();
        }

        private void Restore(BuildingRecord item)
        {
            item.Location = item.DragOrigin; item.Grid = item.OriginGrid; item.Slot = item.OriginSlot;
            if (item.Location == BuildingLocation.City) occupied[item.Grid] = item.Id;
            if (item.Location == BuildingLocation.Inventory) slots[item.Slot] = item.Id;
        }

        private void Store(BuildingRecord item)
        {
            item.Slot = Array.IndexOf(slots, 0);
            if (item.Slot >= 0) { slots[item.Slot] = item.Id; item.Location = BuildingLocation.Inventory; }
            else { item.Location = BuildingLocation.Overflow; overflow.Enqueue(item.Id); }
        }

        private void Promote()
        {
            int slot;
            while (overflow.Count > 0 && (slot = Array.IndexOf(slots, 0)) >= 0)
            {
                var item = records[overflow.Dequeue()];
                item.Location = BuildingLocation.Inventory; item.Slot = slot; slots[slot] = item.Id;
            }
        }

        // Only stored items can be discarded. Placed, reserved and base buildings are protected.
        public bool DiscardStored(int id)
        {
            if (DraggingId != 0 || !records.TryGetValue(id, out var item) || item.IsBase ||
                (item.Location != BuildingLocation.Inventory && item.Location != BuildingLocation.Overflow)) return false;
            if (item.Location == BuildingLocation.Inventory) slots[item.Slot] = 0;
            else
            {
                int count = overflow.Count;
                for (int i = 0; i < count; i++) { int queued = overflow.Dequeue(); if (queued != id) overflow.Enqueue(queued); }
            }
            records.Remove(id); Promote(); NotifyChanged(); return true;
        }

        public bool SetColor(int id, Color color)
        {
            if (!records.TryGetValue(id, out var item) || item.IsBase) return false;
            item.Color = color; NotifyChanged(); return true;
        }

        public void Validate()
        {
            var owners = new HashSet<int>();
            foreach (var pair in occupied)
            {
                var item = records[pair.Value];
                if (item.Location != BuildingLocation.City || item.Grid != pair.Key || !owners.Add(item.Id))
                    throw new InvalidOperationException("City ownership mismatch.");
            }
            for (var i = 0; i < slots.Length; i++)
            {
                if (slots[i] == 0) continue;
                var item = records[slots[i]];
                var reserved = item.Location == BuildingLocation.Dragging && item.DragOrigin == BuildingLocation.Inventory;
                if ((!reserved && item.Location != BuildingLocation.Inventory) || item.Slot != i || !owners.Add(item.Id))
                    throw new InvalidOperationException("Inventory ownership mismatch.");
            }
            foreach (var id in overflow)
                if (records[id].Location != BuildingLocation.Overflow || !owners.Add(id))
                    throw new InvalidOperationException("FIFO ownership mismatch.");
            foreach (var item in records.Values)
            {
                if (item.Location == BuildingLocation.Collectible ||
                    (item.Location == BuildingLocation.Dragging && item.DragOrigin != BuildingLocation.Inventory))
                    if (!owners.Add(item.Id)) throw new InvalidOperationException("Duplicate item ownership.");
                if (item.IsBase && (item.Location != BuildingLocation.City || item.Grid != Vector3Int.zero))
                    throw new InvalidOperationException("Locked base moved.");
                if (item.Location == BuildingLocation.City && item.Grid.y < 0)
                    throw new InvalidOperationException("A building was placed below ground.");
                if (item.Location == BuildingLocation.City && !HasSupport(item.Grid))
                    throw new InvalidOperationException("An elevated building lost its support.");
            }
            if (owners.Count != records.Count) throw new InvalidOperationException("Unowned building.");
            if (DraggingId != 0 && records[DraggingId].Location != BuildingLocation.Dragging)
                throw new InvalidOperationException("Invalid drag owner.");
        }
    }
}
