using System;
using UnityEngine;

namespace CityBuilder
{
    [Serializable] public sealed class CommunityPlace
    {
        public string id;
        public string code;
        public string name;
        public int coordinateVersion = 1;
        public string originInstructions;
        public string directionInstructions;
        public float directionDistance = .20f;
        public float gridSpacing = .10f;
        public float areaRadius = .50f;
        public string calibrationBuildingId = "monument.bin-altar/plot-01";
        public string QrPayload => "wildo://place/" + id + "?v=" + coordinateVersion;
    }

    [Serializable] public sealed class CommunityPlaceCatalog
    {
        public CommunityPlace[] places = Array.Empty<CommunityPlace>();

        public static CommunityPlaceCatalog Load()
        {
            var asset = Resources.Load<TextAsset>("CommunityPlaces");
            return asset ? JsonUtility.FromJson<CommunityPlaceCatalog>(asset.text) : new CommunityPlaceCatalog();
        }

        public bool TryResolve(string input, out CommunityPlace place, out string error)
        {
            place = null; error = null;
            input = (input ?? "").Trim();
            int version = 0;
            if (input.StartsWith("wildo:", StringComparison.OrdinalIgnoreCase))
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(input, @"^wildo://place/[0-9a-fA-F-]{36}\?v=[1-9][0-9]*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ||
                    !Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Scheme != "wildo" || uri.Host != "place" ||
                    !string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.UserInfo) || uri.Port != -1 ||
                    !System.Text.RegularExpressions.Regex.IsMatch(uri.Query, @"^\?v=[1-9][0-9]*$") ||
                    !int.TryParse(uri.Query.Substring(3), out version))
                { error = "This is not a supported WILDO place QR code."; return false; }
                input = uri.AbsolutePath.TrimStart('/');
                if (!Guid.TryParseExact(input, "D", out _)) { error = "The place ID is invalid."; return false; }
            }
            foreach (var entry in places ?? Array.Empty<CommunityPlace>())
                if (entry != null && (string.Equals(entry.id, input, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(entry.code, input, StringComparison.OrdinalIgnoreCase)))
                {
                    if (version != 0 && version != entry.coordinateVersion)
                    { error = "This marker uses a different coordinate version. Use the current marker."; return false; }
                    if (!Guid.TryParse(entry.id, out _) || entry.coordinateVersion < 1 || entry.gridSpacing < .02f ||
                        entry.areaRadius < entry.gridSpacing || entry.areaRadius > 3f || entry.directionDistance < .1f)
                    { error = "This place has an invalid coordinate configuration."; return false; }
                    place = entry; return true;
                }
            error = "Unknown place. Check the place code or update the app's place list.";
            return false;
        }
    }

    /// <summary>Session-local pose of the public metre-based coordinate frame. Never a shared AR world pose.</summary>
    public sealed class CommunityAlignment
    {
        public Vector3 Origin { get; private set; }
        public Quaternion Rotation { get; private set; } = Quaternion.identity;
        public bool HasOrigin { get; private set; }
        public bool HasDirection { get; private set; }
        public bool Confirmed { get; private set; }

        public void SetOrigin(Vector3 origin)
        {
            if (!Finite(origin)) throw new ArgumentException("Invalid origin.");
            Origin = origin; Rotation = Quaternion.identity;
            HasOrigin = true; HasDirection = Confirmed = false;
        }

        public bool SetDirection(Vector3 point)
        {
            if (!HasOrigin || !Finite(point)) return false;
            Vector3 direction = point - Origin; direction.y = 0;
            if (direction.magnitude < .10f || direction.magnitude > 3f) return false;
            Rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
            HasDirection = true; Confirmed = false; return true;
        }

        public void Adjust(Vector3 metres, float yawDegrees)
        {
            if (!HasDirection || !Finite(metres) || float.IsNaN(yawDegrees) || float.IsInfinity(yawDegrees)) return;
            Origin += Rotation * metres;
            Rotation = Rotation * Quaternion.Euler(0, yawDegrees, 0);
            Confirmed = false;
        }

        public bool Confirm() { Confirmed = HasOrigin && HasDirection; return Confirmed; }
        public void Invalidate() { HasOrigin = HasDirection = Confirmed = false; }
        public Vector3 ToSession(Vector3 communityPosition) => Origin + Rotation * communityPosition;
        public Vector3 ToCommunity(Vector3 sessionPosition) => Quaternion.Inverse(Rotation) * (sessionPosition - Origin);
        private static bool Finite(Vector3 v) => !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z) &&
            !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);
    }
}
