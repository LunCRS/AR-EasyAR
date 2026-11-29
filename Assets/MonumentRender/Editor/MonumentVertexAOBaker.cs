using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MonumentRender.Editor
{
    internal static class MonumentVertexAOBaker
    {
        internal static void Bake(string folder, bool children, float radius, int samples)
        {
            var filters = Selection.gameObjects.Where(go => !EditorUtility.IsPersistent(go))
                .SelectMany(go => children ? go.GetComponentsInChildren<MeshFilter>(false) : go.GetComponents<MeshFilter>())
                .Where(f => f.sharedMesh != null && f.GetComponent<MeshRenderer>() != null &&
                    f.gameObject.activeInHierarchy && f.GetComponent<MeshRenderer>().enabled)
                .Distinct().ToArray();
            if (filters.Length == 0) throw new InvalidOperationException("请选择带 MeshFilter 的场景模型；不支持 SkinnedMeshRenderer。");
            foreach (var filter in filters)
            {
                if (!filter.sharedMesh.isReadable)
                    throw new InvalidOperationException(filter.name + " 的 Mesh 不可读；请在模型导入设置开启 Read/Write。");
                if (filter.sharedMesh.normals.Length != filter.sharedMesh.vertexCount)
                    throw new InvalidOperationException(filter.name + " 的 Mesh 缺少法线。");
            }

            // Isolated physics world: never adds colliders to user objects or changes global physics flags.
            Scene physicsScene = SceneManager.CreateScene("Monument AO " + Guid.NewGuid().ToString("N"),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            var meshes = new List<Mesh>();
            var proxyMeshes = new List<Mesh>();
            var createdPaths = new List<string>();
            Mesh[] originals = filters.Select(f => f.sharedMesh).ToArray();
            bool committed = false;
            try
            {
                foreach (var filter in filters)
                {
                    // Bake the complete matrix into geometry, preserving parent scale/shear.
                    Mesh proxyMesh = UnityEngine.Object.Instantiate(filter.sharedMesh);
                    proxyMeshes.Add(proxyMesh);
                    Vector3[] vertices = proxyMesh.vertices;
                    Matrix4x4 transform = filter.transform.localToWorldMatrix;
                    for (int i = 0; i < vertices.Length; i++) vertices[i] = transform.MultiplyPoint3x4(vertices[i]);
                    proxyMesh.vertices = vertices;
                    if (transform.determinant < 0)
                    {
                        for (int sub = 0; sub < proxyMesh.subMeshCount; sub++)
                        {
                            int[] triangles = proxyMesh.GetTriangles(sub);
                            for (int i = 0; i < triangles.Length; i += 3)
                            { int swap = triangles[i]; triangles[i] = triangles[i + 1]; triangles[i + 1] = swap; }
                            proxyMesh.SetTriangles(triangles, sub);
                        }
                    }
                    proxyMesh.RecalculateBounds();
                    var proxy = new GameObject("AO collider");
                    SceneManager.MoveGameObjectToScene(proxy, physicsScene);
                    proxy.AddComponent<MeshCollider>().sharedMesh = proxyMesh;
                }
                PhysicsScene physics = physicsScene.GetPhysicsScene();
                physics.Simulate(0.001f); // Only this temporary world; no user scripts/rigidbodies exist in it.
                int total = filters.Sum(f => f.sharedMesh.vertexCount);
                int done = 0;
                float epsilon = Mathf.Max(radius * 0.001f, 0.0001f);
                foreach (var filter in filters)
                {
                    Mesh mesh = UnityEngine.Object.Instantiate(filter.sharedMesh);
                    mesh.name = filter.sharedMesh.name + "_MonumentAO";
                    meshes.Add(mesh);
                    Vector3[] vertices = mesh.vertices;
                    Vector3[] normals = mesh.normals;
                    Color[] colors = mesh.colors;
                    if (colors.Length != vertices.Length)
                        colors = Enumerable.Repeat(Color.white, vertices.Length).ToArray();
                    Matrix4x4 normalMatrix = filter.transform.localToWorldMatrix.inverse.transpose;
                    for (int v = 0; v < vertices.Length; v++)
                    {
                        if ((done++ & 63) == 0 && EditorUtility.DisplayCancelableProgressBar(
                            "Monument 顶点 AO", filter.name, (float)done / total))
                            throw new OperationCanceledException("AO 已取消，未修改场景 Mesh。");
                        Vector3 normal = normalMatrix.MultiplyVector(normals[v]).normalized;
                        Vector3 tangent = Vector3.Cross(Mathf.Abs(normal.y) < 0.99f ? Vector3.up : Vector3.right, normal).normalized;
                        Vector3 bitangent = Vector3.Cross(normal, tangent);
                        Vector3 origin = filter.transform.TransformPoint(vertices[v]) + normal * epsilon;
                        float occlusion = 0;
                        // Deterministic cosine-weighted hemisphere, no random editor state changes.
                        for (int s = 0; s < samples; s++)
                        {
                            float u = (s + 0.5f) / samples;
                            float phi = s * 2.39996323f;
                            Vector3 direction = tangent * (Mathf.Sqrt(u) * Mathf.Cos(phi)) +
                                bitangent * (Mathf.Sqrt(u) * Mathf.Sin(phi)) + normal * Mathf.Sqrt(1-u);
                            if (physics.Raycast(origin, direction, out RaycastHit hit, radius, ~0, QueryTriggerInteraction.Ignore))
                                occlusion += 1 - Mathf.Clamp01(hit.distance / radius);
                        }
                        Color color = colors[v];
                        color.a = 1 - occlusion / samples;
                        colors[v] = color;
                    }
                    mesh.colors = colors;
                }
                // Finish all expensive/cancellable work before touching assets or renderer references.
                for (int i = 0; i < meshes.Count; i++)
                {
                    string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/AO_Mesh_" + i + ".asset");
                    AssetDatabase.CreateAsset(meshes[i], path);
                    createdPaths.Add(path);
                }
                Undo.RecordObjects(filters, "Assign Monument AO Meshes");
                for (int i = 0; i < filters.Length; i++)
                {
                    filters[i].sharedMesh = meshes[i];
                    PrefabUtility.RecordPrefabInstancePropertyModifications(filters[i]);
                    EditorSceneManager.MarkSceneDirty(filters[i].gameObject.scene);
                }
                committed = true;
                AssetDatabase.SaveAssets();
                Debug.Log("AO Mesh 已生成。请在对应材质启用 Use Vertex Color Alpha AO。移动相互遮挡物体后需重新烘焙。");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                EditorSceneManager.CloseScene(physicsScene, true);
                foreach (Mesh mesh in proxyMeshes) UnityEngine.Object.DestroyImmediate(mesh);
                if (!committed)
                {
                    for (int i = 0; i < filters.Length; i++)
                        if (filters[i] != null) filters[i].sharedMesh = originals[i];
                    foreach (string path in createdPaths) AssetDatabase.DeleteAsset(path);
                    foreach (Mesh mesh in meshes)
                        if (mesh != null && !EditorUtility.IsPersistent(mesh)) UnityEngine.Object.DestroyImmediate(mesh);
                }
            }
        }
    }
}
