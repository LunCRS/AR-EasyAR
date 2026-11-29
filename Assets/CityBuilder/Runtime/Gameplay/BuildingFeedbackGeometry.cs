using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CityBuilder
{
    // Geometry for gameplay feedback only. Artist-owned building meshes/materials stay intact.
    public static class BuildingFeedbackGeometry
    {
        private sealed class Edge
        {
            public int A, B, Count;
            public Vector3 Normal;
            public bool Crease;
        }

        public static Material CreateMaterial(string resource, string label)
        {
            // A Resources reference keeps these small feedback shaders in Android builds.
            var shader = Resources.Load<Shader>("CityBuilderFeedback/" + resource);
            if (!shader) throw new System.InvalidOperationException("Missing gameplay feedback shader: " + resource);
            return new Material(shader) { name = label };
        }

        public static bool IsGround(string label) => label.StartsWith("Footing") || label.StartsWith("GroundTile") ||
            label == "Plot foundation" || label == "Paving" || label == "Base";

        public static Mesh CreateWireMesh(GameObject prefab, bool ground, float width = .018f)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (IsGround(filter.name) != ground || !filter.sharedMesh || !filter.gameObject.activeSelf) continue;
                var source = filter.sharedMesh;
                if (!source.isReadable) throw new System.InvalidOperationException("Feedback mesh must be readable: " + filter.name);
                Matrix4x4 matrix = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var welded = new List<Vector3>();
                var lookup = new Dictionary<Vector3Int, int>();
                var sourceVertices = source.vertices;
                var remap = new int[sourceVertices.Length];
                for (int i = 0; i < remap.Length; i++)
                {
                    Vector3 p = matrix.MultiplyPoint3x4(sourceVertices[i]);
                    Vector3Int key = Quantize(p);
                    if (!lookup.TryGetValue(key, out int index))
                    { index = welded.Count; lookup.Add(key, index); welded.Add(p); }
                    remap[i] = index;
                }
                var edges = new Dictionary<ulong, Edge>();
                var sourceTriangles = source.triangles;
                for (int i = 0; i < sourceTriangles.Length; i += 3)
                {
                    int a = remap[sourceTriangles[i]], b = remap[sourceTriangles[i + 1]], c = remap[sourceTriangles[i + 2]];
                    Vector3 normal = Vector3.Cross(welded[b] - welded[a], welded[c] - welded[a]);
                    if (normal.sqrMagnitude < 1e-12f) continue;
                    normal.Normalize();
                    AddEdge(edges, a, b, normal); AddEdge(edges, b, c, normal); AddEdge(edges, c, a, normal);
                }
                foreach (var edge in edges.Values)
                {
                    // Suppress coplanar triangle diagonals, retain real structure and boundaries.
                    if (edge.Count > 1 && !edge.Crease) continue;
                    AddBeam(vertices, triangles, welded[edge.A], welded[edge.B], width);
                }
            }
            var mesh = new Mesh { name = prefab.name + (ground ? " ground frame" : " structural frame") };
            if (vertices.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddEdge(Dictionary<ulong, Edge> edges, int a, int b, Vector3 normal)
        {
            if (a == b) return;
            if (a > b) { int swap = a; a = b; b = swap; }
            ulong key = ((ulong)(uint)a << 32) | (uint)b;
            if (!edges.TryGetValue(key, out var edge))
            { edges.Add(key, new Edge { A = a, B = b, Count = 1, Normal = normal }); return; }
            edge.Count++;
            edge.Crease |= Mathf.Abs(Vector3.Dot(edge.Normal, normal)) < .999f;
        }

        private static void AddBeam(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, float width)
        {
            Vector3 direction = (b - a).normalized;
            Vector3 side = Vector3.Cross(direction, Mathf.Abs(direction.y) < .9f ? Vector3.up : Vector3.right).normalized * (width * .5f);
            Vector3 up = Vector3.Cross(direction, side).normalized * (width * .5f);
            int first = vertices.Count;
            vertices.Add(a - side - up); vertices.Add(a + side - up); vertices.Add(a + side + up); vertices.Add(a - side + up);
            vertices.Add(b - side - up); vertices.Add(b + side - up); vertices.Add(b + side + up); vertices.Add(b - side + up);
            int[] faces = { 0,1,5, 0,5,4, 1,2,6, 1,6,5, 2,3,7, 2,7,6, 3,0,4, 3,4,7, 0,3,2, 0,2,1, 4,5,6, 4,6,7 };
            foreach (int index in faces) triangles.Add(first + index);
        }

        public static Mesh CreateOutlineMesh(Mesh source)
        {
            var copy = Object.Instantiate(source);
            copy.name = source.name + " smooth feedback hull";
            var vertices = copy.vertices;
            var normals = copy.normals;
            if (normals.Length != vertices.Length) { copy.RecalculateNormals(); normals = copy.normals; }
            var smooth = new Dictionary<Vector3Int, Vector3>();
            for (int i = 0; i < vertices.Length; i++)
            {
                var key = Quantize(vertices[i]);
                smooth.TryGetValue(key, out var normal); smooth[key] = normal + normals[i];
            }
            for (int i = 0; i < vertices.Length; i++) normals[i] = smooth[Quantize(vertices[i])].normalized;
            copy.normals = normals;
            return copy;
        }

        private static Vector3Int Quantize(Vector3 p) => new Vector3Int(
            Mathf.RoundToInt(p.x * 100000), Mathf.RoundToInt(p.y * 100000), Mathf.RoundToInt(p.z * 100000));

        public static void Dispose(Object value)
        {
            if (!value) return;
            if (Application.isPlaying) Object.Destroy(value); else Object.DestroyImmediate(value);
        }
    }
}
