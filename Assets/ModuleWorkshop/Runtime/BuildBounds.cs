using UnityEngine;

/// <summary>
/// Play-area limits matching BuildGround (~1m x 1m plane centered at origin).
/// </summary>
public static class BuildBounds
{
    // Unity Plane default 10x10, scale 0.1 → 1m x 1m
    public const float HalfExtentXZ = 0.5f;
    public const float MinY = 0f;
    public const float MaxY = 0.2f;

    public static Vector3 ClampPosition(Vector3 position)
    {
        position.x = Mathf.Clamp(position.x, -HalfExtentXZ, HalfExtentXZ);
        position.z = Mathf.Clamp(position.z, -HalfExtentXZ, HalfExtentXZ);
        position.y = Mathf.Clamp(position.y, MinY, MaxY);
        return BuildGrid.Snap(position);
    }
}
