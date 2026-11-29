using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    // All coordinates are in cells in WorldRoot's XZ plane. No physics or world-space AR assumptions.
    public sealed class CityResidentNavigation
    {
        // Includes the capsule's 1.18x entrance overshoot and a small safety margin.
        public const float BodyRadius = .20f;
        public const float ObstacleHalfExtent = .5f + BodyRadius + .02f;
        public const float RoamHalfExtent = 1.95f - BodyRadius;
        public const float MinimumTrip = 1.5f;
        public const float MaximumTrip = 3.5f;
        private struct Box { public Vector2 Center; public float Half; }
        private readonly List<Vector2> buildings = new List<Vector2>();
        private readonly List<Box> obstacles = new List<Box>();
        private readonly List<Vector2Int> freeCells = new List<Vector2Int>();
        private readonly List<Vector2> intervals = new List<Vector2>();
        public int Revision { get; private set; }

        public void Rebuild(CityModel model, float cellSize)
        {
            buildings.Clear(); obstacles.Clear(); freeCells.Clear();
            var occupied = new HashSet<Vector2Int>();
            var candidates = new HashSet<Vector2Int>();
            foreach (var record in model.Records.Values)
            {
                if (record.Location == BuildingLocation.City && record.Grid.y == 0)
                {
                    var cell = new Vector2Int(record.Grid.x, record.Grid.z);
                    occupied.Add(cell); buildings.Add(cell);
                    obstacles.Add(new Box { Center = cell, Half = ObstacleHalfExtent });
                    for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++)
                        candidates.Add(cell + new Vector2Int(x, z));
                }
                else if (record.Location == BuildingLocation.Collectible)
                {
                    // Collectibles rotate: reserve their largest possible horizontal footprint too.
                    obstacles.Add(new Box { Center = new Vector2(record.CollectionPosition.x, record.CollectionPosition.z) / cellSize,
                        Half = .71f + BodyRadius + .02f });
                }
            }
            foreach (var cell in candidates) if (!occupied.Contains(cell)) freeCells.Add(cell);
            freeCells.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            Revision++;
        }

        public bool IsWalkable(Vector2 point)
        {
            bool near = false;
            foreach (var building in buildings)
                if (Contains(point, building, RoamHalfExtent)) { near = true; break; }
            if (!near) return false;
            foreach (var obstacle in obstacles)
                if (Contains(point, obstacle.Center, obstacle.Half)) return false;
            return true;
        }

        public bool CanTravel(Vector2 from, Vector2 to)
        {
            if (!IsWalkable(from) || !IsWalkable(to)) return false;
            foreach (var obstacle in obstacles)
                if (SegmentInterval(from, to, obstacle.Center, obstacle.Half, out _)) return false;
            // Cover the entire segment with the union of the city's one-cell neighbourhoods.
            // Checking endpoints alone could let residents cross an empty gap between city islands.
            intervals.Clear();
            foreach (var building in buildings)
                if (SegmentInterval(from, to, building, RoamHalfExtent, out var interval)) intervals.Add(interval);
            intervals.Sort((a, b) => a.x.CompareTo(b.x));
            float covered = 0;
            foreach (var interval in intervals)
            {
                if (interval.x > covered + .00001f) return false;
                covered = Mathf.Max(covered, interval.y);
                if (covered >= 1f) return true;
            }
            return false;
        }

        public bool TryChooseTarget(Vector2 from, System.Random random, out Vector2 target)
        {
            for (int attempt = 0; attempt < 96; attempt++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2;
                float distance = Mathf.Lerp(MinimumTrip, MaximumTrip, (float)random.NextDouble());
                target = from + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                if (CanTravel(from, target)) return true;
            }
            target = from; return false;
        }

        public bool TryFindFreePosition(System.Random random, Vector2? nearby, out Vector2 result)
        {
            result = default;
            if (freeCells.Count == 0) return false;
            int offset = random.Next(freeCells.Count);
            float nearest = float.PositiveInfinity;
            bool found = false;
            for (int i = 0; i < freeCells.Count; i++)
            {
                Vector2 center = freeCells[(i + offset) % freeCells.Count];
                for (int sample = 0; sample < 5; sample++)
                {
                    var point = center + (sample == 4 ? Vector2.zero : new Vector2(
                        (float)random.NextDouble() - .5f, (float)random.NextDouble() - .5f) * .5f);
                    if (!IsWalkable(point)) continue;
                    if (!nearby.HasValue) { result = point; return true; }
                    float distance = (point - nearby.Value).sqrMagnitude;
                    if (distance >= nearest) continue;
                    nearest = distance; result = point; found = true;
                }
            }
            return found;
        }

        // Ground cells around buildings double as simple points of interest for the
        // first resident state-machine pass. They remain ordinary walkable points,
        // so removing their supporting module invalidates them automatically.
        public bool TryChooseInterestPoint(Vector2 from, System.Random random, HashSet<Vector2Int> reserved,
            out Vector2 point, out Vector2Int interestCell)
        {
            for (int attempt = 0; attempt < 24; attempt++)
            {
                if (freeCells.Count == 0) break;
                Vector2Int cell = freeCells[random.Next(freeCells.Count)];
                if (reserved != null && reserved.Contains(cell)) continue;
                point = new Vector2(cell.x, cell.y);
                if (!IsWalkable(point) || (point - from).sqrMagnitude < MinimumTrip * MinimumTrip * .25f) continue;
                if (CanTravel(from, point)) { interestCell = cell; return true; }
            }
            point = from; interestCell = default;
            return false;
        }

        public bool IsInterestPointAvailable(Vector2Int cell) => freeCells.Contains(cell);

        private static bool Contains(Vector2 point, Vector2 center, float half) =>
            Mathf.Abs(point.x - center.x) <= half && Mathf.Abs(point.y - center.y) <= half;

        private static bool SegmentInterval(Vector2 from, Vector2 to, Vector2 center, float half, out Vector2 interval)
        {
            float enter = 0, leave = 1;
            Vector2 delta = to - from;
            bool hit = Clip(from.x, delta.x, center.x - half, center.x + half, ref enter, ref leave) &&
                Clip(from.y, delta.y, center.y - half, center.y + half, ref enter, ref leave);
            interval = new Vector2(enter, leave); return hit;
        }
        private static bool Clip(float origin, float delta, float min, float max, ref float enter, ref float leave)
        {
            if (Mathf.Abs(delta) < .000001f) return origin >= min && origin <= max;
            float a = (min - origin) / delta, b = (max - origin) / delta;
            enter = Mathf.Max(enter, Mathf.Min(a, b)); leave = Mathf.Min(leave, Mathf.Max(a, b));
            return enter <= leave;
        }
    }
}
