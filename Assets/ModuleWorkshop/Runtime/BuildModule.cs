using System.Collections.Generic;
using UnityEngine;

// Adapted from the original non-AR BuildModule; shared art materials remain untouched.
[DisallowMultipleComponent]
public sealed class BuildModule : MonoBehaviour
{
    public List<BuildConnector> connectors = new List<BuildConnector>();
    public Color BaseColor = Color.white;
    public bool IsDragging { get; set; }
    private Renderer[] renderers;
    private MaterialPropertyBlock block;
    private void Awake() { RefreshConnectors(); RefreshColor(false); }
    public void RefreshConnectors()
    {
        connectors.Clear(); GetComponentsInChildren(true, connectors);
        foreach (var connector in connectors) connector.BindOwner(this);
    }
    public void SetHighlighted(bool on) => RefreshColor(on);
    public void RefreshColor(bool highlighted)
    {
        if (renderers == null) renderers = GetComponentsInChildren<Renderer>(true);
        if (block == null) block = new MaterialPropertyBlock();
        foreach (var renderer in renderers)
        {
            renderer.GetPropertyBlock(block);
            block.SetColor("_Color", highlighted ? Color.Lerp(BaseColor, Color.yellow, .55f) : BaseColor);
            renderer.SetPropertyBlock(block);
        }
    }
    public Bounds GetWorldBounds()
    {
        var all = GetComponentsInChildren<Renderer>();
        if (all.Length == 0) return new Bounds(transform.position, Vector3.one * BuildGrid.CellSize);
        var bounds = all[0].bounds;
        for (int i = 1; i < all.Length; i++) bounds.Encapsulate(all[i].bounds);
        return bounds;
    }
}
