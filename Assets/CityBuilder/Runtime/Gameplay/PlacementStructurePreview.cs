using UnityEngine;
using UnityEngine.Rendering;

namespace CityBuilder
{
    public sealed class PlacementStructurePreview : MonoBehaviour
    {
        private Mesh body, ground, footprint;
        private Material material;
        private Renderer groundRenderer, footprintRenderer;

        public void Initialize(GameObject prefab)
        {
            material = BuildingFeedbackGeometry.CreateMaterial("StructureLines", "Placement structural lines");
            body = BuildingFeedbackGeometry.CreateWireMesh(prefab, false);
            ground = BuildingFeedbackGeometry.CreateWireMesh(prefab, true);
            CreatePart("Building structural lines", body, new Color(.35f, .9f, 1f));
            groundRenderer = CreatePart("Ground structural lines", ground, new Color(.35f, .9f, 1f));
            footprint = new Mesh { name = "White placement footprint" };
            footprint.vertices = new[] { new Vector3(-.5f,.004f,-.5f), new Vector3(-.5f,.004f,.5f),
                new Vector3(.5f,.004f,.5f), new Vector3(.5f,.004f,-.5f) };
            footprint.triangles = new[] { 0,1,2, 0,2,3 }; footprint.RecalculateBounds();
            footprintRenderer = CreatePart("Blinking white placement footprint", footprint, Color.white);
        }

        private Renderer CreatePart(string label, Mesh mesh, Color color)
        {
            var child = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            child.transform.SetParent(transform, false);
            child.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = child.GetComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            var block = new MaterialPropertyBlock(); block.SetColor("_Color", color); renderer.SetPropertyBlock(block);
            return renderer;
        }

        public void SetRaised(bool raised) { if (groundRenderer) groundRenderer.enabled = !raised; }
        private void Update()
        {
            // Only the filled footprint blinks; structure stays visible throughout the gesture.
            if (footprintRenderer) footprintRenderer.enabled = Mathf.Repeat(Time.unscaledTime, .7f) < .42f;
        }
        private void OnDestroy()
        {
            BuildingFeedbackGeometry.Dispose(body); BuildingFeedbackGeometry.Dispose(ground);
            BuildingFeedbackGeometry.Dispose(footprint); BuildingFeedbackGeometry.Dispose(material);
        }
    }
}
