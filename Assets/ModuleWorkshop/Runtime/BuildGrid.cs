using UnityEngine;

/// <summary>
/// World grid: 0.01m cells for place / scale snapping.
/// </summary>
public static class BuildGrid
{
    public const float CellSize = 0.01f;

    public static float Snap(float value)
    {
        return Mathf.Round(value / CellSize) * CellSize;
    }

    public static Vector3 Snap(Vector3 position)
    {
        return new Vector3(Snap(position.x), Snap(position.y), Snap(position.z));
    }

    public static float SnapScale(float scale)
    {
        // Keep scale positive and on grid; minimum one cell worth of factor step.
        scale = Mathf.Max(CellSize, scale);
        return Snap(scale);
    }
}
