using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Scripting;

namespace CityBuilder
{
    [Serializable, Preserve] public sealed class CommunityBuildingData
    {
        public int schema_version = 1;
        public int coordinate_version;
        public string prefab_key;
        public Vector3 position;
        public Color color = Color.white;
        public float scale = .07f;
        public bool has_generation_seed;
        public int generation_seed;
        public int generator_version;
        public CommunityBuildingData Copy() => JsonUtility.FromJson<CommunityBuildingData>(JsonUtility.ToJson(this));
    }
    [Serializable, Preserve] public sealed class CommunityServerPlace
    {
        public string id, code, name, owner_id, collaboration_mode;
        public int coordinate_version;
        public float grid_spacing, area_radius, building_scale;
        public long revision;
        public bool claimable;
    }
    [Serializable, Preserve] public sealed class CommunityBuilding
    {
        public string id, place_id, author_id, author_name, caption;
        public int coordinate_version, cell_x, cell_z;
        public long revision;
        public CommunityBuildingData building_data;
    }
    [Serializable, Preserve] public sealed class CommunityPlaceState
    {
        public CommunityServerPlace place;
        public CommunityBuilding[] buildings;
    }
    [Serializable, Preserve] public sealed class CommunityMutation
    {
        public string user_id;
        public string operation_id;
        public string place_id;
        public string action;
        public string building_id;
        public long expected_revision;
        public CommunityBuildingData data;
        public string caption;
        public string collaboration_mode;
    }
    [Serializable, Preserve] public sealed class CommunityReceipt
    {
        public string operation_id, action, building_id;
        public long revision;
    }

    public static class CommunityBuildingRules
    {
        public static bool IsOwner(CommunityServerPlace place, string user) => !string.IsNullOrEmpty(user) && place != null && place.owner_id == user;
        public static bool CanAdd(CommunityServerPlace place, string user) => !string.IsNullOrEmpty(user) && place != null &&
            !string.IsNullOrEmpty(place.owner_id) && (IsOwner(place, user) || place.collaboration_mode == "open");
        public static bool CanEdit(CommunityServerPlace place, CommunityBuilding row, string user) => CanAdd(place, user) && row != null && row.author_id == user;
        public static bool CanDelete(CommunityServerPlace place, CommunityBuilding row, string user) => !string.IsNullOrEmpty(user) && row != null &&
            (row.author_id == user || IsOwner(place, user));

        public static Vector3 Snap(Vector3 point, float spacing) => new Vector3(Mathf.Round(point.x / spacing) * spacing, 0, Mathf.Round(point.z / spacing) * spacing);
        public static bool InBounds(Vector3 point, CommunityServerPlace place) => place != null &&
            Finite(point.x) && Finite(point.y) && Finite(point.z) && Mathf.Abs(point.y) < .00001f &&
            Mathf.Abs(point.x) <= place.area_radius + .00001f && Mathf.Abs(point.z) <= place.area_radius + .00001f;
        public static bool Occupied(IEnumerable<CommunityBuilding> rows, Vector3 point, float spacing, string excludingId = null)
        {
            foreach (var row in rows)
                if (row != null && row.id != excludingId && row.cell_x == Mathf.RoundToInt(point.x / spacing) && row.cell_z == Mathf.RoundToInt(point.z / spacing)) return true;
            return false;
        }

        public static void ValidateState(CommunityPlaceState state, CommunityPlace local)
        {
            var p = state?.place;
            if (p == null || p.id != local.id || p.coordinate_version != local.coordinateVersion || p.revision < 1 ||
                !Finite(p.grid_spacing) || Mathf.Abs(p.grid_spacing - local.gridSpacing) > .00001f ||
                !Finite(p.area_radius) || Mathf.Abs(p.area_radius - local.areaRadius) > .00001f ||
                !Finite(p.building_scale) || p.building_scale < .01f || p.building_scale > Mathf.Min(.2f, p.grid_spacing * .9f) ||
                (p.collaboration_mode != "open" && p.collaboration_mode != "private") || state.buildings == null || state.buildings.Length > 500)
                throw new ArgumentException("Place configuration differs from this marker/app. Update the app or ask the backend owner to check the place.");
            var ids = new HashSet<string>(); var cells = new HashSet<string>();
            foreach (var row in state.buildings)
            {
                if (row == null || !Guid.TryParse(row.id, out _) || !ids.Add(row.id) || row.place_id != p.id ||
                    !Guid.TryParse(row.author_id, out _) || row.coordinate_version != p.coordinate_version || row.revision < 1 ||
                    row.building_data == null || !cells.Add(row.cell_x + "/" + row.cell_z)) throw new ArgumentException("Invalid community building list.");
                ValidateData(row.building_data, p);
                if (row.cell_x != Mathf.RoundToInt(row.building_data.position.x / p.grid_spacing) ||
                    row.cell_z != Mathf.RoundToInt(row.building_data.position.z / p.grid_spacing)) throw new ArgumentException("Building grid does not match its public position.");
            }
        }

        public static void ValidateData(CommunityBuildingData data, CommunityServerPlace p)
        {
            if (data == null || data.schema_version != 1 || data.coordinate_version != p.coordinate_version ||
                string.IsNullOrEmpty(data.prefab_key) || data.prefab_key.Length > 160 || data.generator_version < 0 || data.generator_version > 1 ||
                !InBounds(data.position, p) || !Finite(data.scale) || Mathf.Abs(data.scale - p.building_scale) > .00001f ||
                Vector3.Distance(Snap(data.position, p.grid_spacing), data.position) > .00001f ||
                !Channel(data.color.r) || !Channel(data.color.g) || !Channel(data.color.b) || !Channel(data.color.a))
                throw new ArgumentException("Invalid community building data.");
        }
        private static bool Channel(float value) => Finite(value) && value >= 0 && value <= 1;
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
