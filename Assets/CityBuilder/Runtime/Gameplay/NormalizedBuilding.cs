using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    // Generated wrapper metadata. Source prefabs, meshes and shared materials are never edited.
    public sealed class NormalizedBuilding : MonoBehaviour
    {
        public string BuildingId, VariantId, SourceGuid;
        public Renderer[] Ground = new Renderer[0];
        private Renderer[] surfaces;
        private float modelBaseHue = float.NaN;
        private bool primaryMaterialsInstalled;
        private readonly Dictionary<Material, Material> primaryMaterials = new Dictionary<Material, Material>();
        public bool IsGround(Renderer renderer) => System.Array.IndexOf(Ground, renderer) >= 0;
        public void Tint(Color tint, UnityEngine.Object palette = null)
        {
            // Cache before outlines/supports are added; feedback geometry must never
            // become part of a later palette update.
            if (surfaces == null) surfaces = GetComponentsInChildren<Renderer>(true);
            if (!primaryMaterialsInstalled)
            {
                // Read the source model color before replacing its primary surface shader.
                modelBaseHue = MonumentColorPaletteAdapter.GetModelBaseHue(BuildingId, surfaces, palette);
                InstallPrimaryMaterials();
                primaryMaterialsInstalled = true;
            }
            var block = new MaterialPropertyBlock();
            foreach (var renderer in surfaces)
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var material = materials[i];
                    if (!material) continue;
                    MonumentColorPaletteAdapter.Apply(renderer, i, tint, block, palette, BuildingId, modelBaseHue);
                }
            }
        }

        private void InstallPrimaryMaterials()
        {
            if (surfaces == null) surfaces = GetComponentsInChildren<Renderer>(true);
            foreach (var renderer in surfaces)
            {
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    var source = materials[i];
                    if (!source) continue;
                    string name = source.name.ToLowerInvariant();
                    if (!name.Contains("color0") && !name.Contains("architecture")) continue;
                    if (!primaryMaterials.TryGetValue(source, out var runtime))
                    {
                        // Preserve source textures, gradients, AO, opacity and shading.
                        // The game-owned shader changes only the final display hue.
                        var shader = Resources.Load<Shader>("CityBuilderFeedback/BuildingHueSurface");
                        if (!shader) throw new System.InvalidOperationException("Missing building hue surface shader.");
                        runtime = new Material(source) { name = source.name, shader = shader, hideFlags = HideFlags.DontSave };
                        primaryMaterials.Add(source, runtime);
                    }
                    materials[i] = runtime;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }

        private void OnDestroy()
        {
            foreach (var material in primaryMaterials.Values) BuildingFeedbackGeometry.Dispose(material);
            primaryMaterials.Clear();
        }
    }
}
