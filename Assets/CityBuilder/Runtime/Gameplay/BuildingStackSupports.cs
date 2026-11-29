using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CityBuilder
{
    // Runtime decoration in the lower building's unit cell. It owns no model data,
    // input collider or saved state; occupancy reconstructs it on load and movement.
    public sealed class BuildingStackSupports : MonoBehaviour
    {
        private Mesh mesh;
        private Material material;
        private MeshRenderer surface;
        private MaterialPropertyBlock block;

        public void SetColor(Color color, UnityEngine.Object palette = null)
        {
            if (!surface) Build();
            MonumentColorPaletteAdapter.Apply(surface, 0, color, block, palette);
        }

        private void Build()
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            // Four slim, jointed poles. Their outside bounds are -0.5..0.5
            // horizontally and 0..1 vertically, reaching the next cell's floor.
            const float corner = .478f;
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 center = new Vector3(x * corner, 0, z * corner);
                AddCylinder(vertices, triangles, center, 0, 1, .016f);
                foreach (float height in new[] { .035f, .26f, .5f, .74f, .965f })
                    AddCylinder(vertices, triangles, center, height - .009f, height + .009f, .022f);
            }
            mesh = new Mesh { name = "Four unit-cell bamboo supports" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            surface = gameObject.AddComponent<MeshRenderer>();
            material = BuildingFeedbackGeometry.CreateMaterial("BuildingHueSurface", "Bamboo architecture main color");
            material.hideFlags = HideFlags.DontSave;
            surface.sharedMaterial = material;
            surface.shadowCastingMode = ShadowCastingMode.Off;
            surface.receiveShadows = false;
            block = new MaterialPropertyBlock();
        }

        private static void AddCylinder(List<Vector3> vertices, List<int> triangles,
            Vector3 center, float bottom, float top, float radius)
        {
            const int sides = 8;
            int start = vertices.Count;
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.PI * 2 / sides;
                Vector3 offset = new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
                vertices.Add(center + offset + Vector3.up * bottom);
                vertices.Add(center + offset + Vector3.up * top);
            }
            for (int i = 0; i < sides; i++)
            {
                int a = start + i * 2, b = start + (i + 1) % sides * 2;
                triangles.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                if (i > 0 && i < sides - 1)
                {
                    triangles.AddRange(new[] { start, a, b });
                    triangles.AddRange(new[] { start + 1, b + 1, a + 1 });
                }
            }
        }

        private void OnDestroy()
        {
            BuildingFeedbackGeometry.Dispose(mesh);
            BuildingFeedbackGeometry.Dispose(material);
        }
    }
}
