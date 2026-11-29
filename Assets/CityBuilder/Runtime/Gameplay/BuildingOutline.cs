using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CityBuilder
{
    public sealed class BuildingOutline : MonoBehaviour
    {
        private readonly List<Renderer> sources = new List<Renderer>();
        private readonly List<MeshRenderer> hulls = new List<MeshRenderer>();
        private readonly Dictionary<Mesh, Mesh> meshes = new Dictionary<Mesh, Mesh>();
        private Material material;
        private bool showing;

        public void Initialize(Renderer[] renderers)
        {
            material = BuildingFeedbackGeometry.CreateMaterial("BuildingOutline", "Building interaction outline");
            foreach (var source in renderers)
            {
                var filter = source.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh) continue;
                if (!meshes.TryGetValue(filter.sharedMesh, out var mesh))
                {
                    mesh = BuildingFeedbackGeometry.CreateOutlineMesh(filter.sharedMesh);
                    meshes.Add(filter.sharedMesh, mesh);
                }
                var child = new GameObject("Interaction outline", typeof(MeshFilter), typeof(MeshRenderer));
                child.layer = source.gameObject.layer;
                child.transform.SetParent(source.transform, false);
                child.GetComponent<MeshFilter>().sharedMesh = mesh;
                var hull = child.GetComponent<MeshRenderer>();
                var materials = new Material[mesh.subMeshCount];
                for (int i = 0; i < materials.Length; i++) materials[i] = material;
                hull.sharedMaterials = materials;
                hull.shadowCastingMode = ShadowCastingMode.Off; hull.receiveShadows = false;
                hull.enabled = false;
                sources.Add(source); hulls.Add(hull);
            }
        }

        public void SetColor(Color? color)
        {
            showing = color.HasValue;
            if (showing) material.SetColor("_Color", color.Value);
            UpdateVisibility();
        }

        private void LateUpdate() => UpdateVisibility();
        private void UpdateVisibility()
        {
            for (int i = 0; i < hulls.Count; i++)
                if (hulls[i]) hulls[i].enabled = showing && sources[i] && sources[i].enabled && sources[i].gameObject.activeInHierarchy;
        }

        private void OnDisable()
        {
            showing = false;
            UpdateVisibility();
        }
        private void OnDestroy()
        {
            foreach (var hull in hulls) if (hull) BuildingFeedbackGeometry.Dispose(hull.gameObject);
            foreach (var mesh in meshes.Values) BuildingFeedbackGeometry.Dispose(mesh);
            BuildingFeedbackGeometry.Dispose(material);
        }
    }
}
