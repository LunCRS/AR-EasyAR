using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.Editor
{
    public static class CityResidentAssets
    {
        public const string Folder = "Assets/CityBuilder/Residents";
        public const string BodyMaterialPath = Folder + "/Materials/ResidentBodySlime.mat";
        public static readonly string[] Expressions = { "Smile", "Joy", "Wink", "Surprise", "Sleepy", "Grumpy" };
        private static readonly List<CombineInstance> pieces = new List<CombineInstance>();
        private static Mesh sphere, cube;

        [MenuItem("Tools/City Builder/Residents/Rebuild Resident Prefabs")]
        public static void Rebuild()
        {
            Directory.CreateDirectory(Folder + "/Meshes");
            Directory.CreateDirectory(Folder + "/Prefabs");
            AssetDatabase.Refresh();
            var settings = AssetDatabase.LoadAssetAtPath<CityBuilderSettings>("Assets/CityBuilder/CityBuilderSettings.asset");
            if (!settings || !settings.ArchitectureMaterial) throw new InvalidOperationException("Building architecture material missing.");
            var bodyMaterial = EnsureBodyMaterial();
            var sphereObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var cubeObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sphere = sphereObject.GetComponent<MeshFilter>().sharedMesh; cube = cubeObject.GetComponent<MeshFilter>().sharedMesh;
            UnityEngine.Object.DestroyImmediate(sphereObject); UnityEngine.Object.DestroyImmediate(cubeObject);
            settings.ResidentPrefabs = new GameObject[Expressions.Length];
            for (int i = 0; i < Expressions.Length; i++) settings.ResidentPrefabs[i] = Build(i, bodyMaterial, settings.ArchitectureMaterial);
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();
            Debug.Log("[CityResidents] Six capsule expression prefabs generated and bound to CityBuilderSettings.");
        }

        internal static Material EnsureBodyMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(BodyMaterialPath);
            if (material) return material;
            if (!AssetDatabase.IsValidFolder(Folder + "/Materials")) AssetDatabase.CreateFolder(Folder, "Materials");
            var shader = Shader.Find("MonumentRender/Slime");
            if (!shader) throw new InvalidOperationException("Imported MonumentRender/Slime shader missing.");
            material = new Material(shader) { name = "Resident Body Slime" };
            AssetDatabase.CreateAsset(material, BodyMaterialPath);
            return material;
        }

        private static GameObject Build(int expression, Material bodyMaterial, Material faceMaterial)
        {
            var root = new GameObject("Resident_" + Expressions[expression]);
            try
            {
                var visual = new GameObject("Hopping visual").transform; visual.SetParent(root.transform, false);
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule); body.name = "Body_Capsule";
                body.transform.SetParent(visual, false); body.transform.localPosition = Vector3.up * .26f;
                body.transform.localScale = new Vector3(.32f, .26f, .32f);
                UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());
                var bodyRenderer = body.GetComponent<MeshRenderer>(); bodyRenderer.sharedMaterial = bodyMaterial;
                pieces.Clear();
                switch (expression)
                {
                    case 0: Eyes(); Smile(.22f); break;
                    case 1:
                        Arch(-.064f, .33f); Arch(.064f, .33f); Smile(.22f);
                        Dot(-.108f, .274f, .028f, .012f); Dot(.108f, .274f, .028f, .012f); break;
                    case 2:
                        Dot(-.064f, .333f, .025f, .038f); Stroke(.043f, .324f, .066f, .34f); Stroke(.066f, .34f, .09f, .324f);
                        Smile(.22f); break;
                    case 3:
                        Eyes(); Ring(0, .218f, .023f, .03f); Stroke(-.09f, .391f, -.044f, .397f);
                        Stroke(.044f, .397f, .09f, .391f); break;
                    case 4:
                        Stroke(-.09f, .325f, -.04f, .316f); Stroke(.04f, .316f, .09f, .325f);
                        Stroke(-.021f, .22f, .021f, .22f); break;
                    default:
                        Eyes(); Stroke(-.093f, .39f, -.04f, .371f); Stroke(.04f, .371f, .093f, .39f);
                        Line(new Vector2(-.048f, .21f), new Vector2(-.024f, .23f), new Vector2(0, .237f), new Vector2(.024f, .23f), new Vector2(.048f, .21f)); break;
                }
                var mesh = new Mesh { name = "Face_" + Expressions[expression] };
                mesh.CombineMeshes(pieces.ToArray(), true, true); mesh.RecalculateBounds();
                string meshPath = Folder + "/Meshes/Face_" + Expressions[expression] + ".asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (existing) { EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); mesh = existing; }
                else AssetDatabase.CreateAsset(mesh, meshPath);
                var face = new GameObject("Face_" + Expressions[expression]); face.transform.SetParent(visual, false);
                face.AddComponent<MeshFilter>().sharedMesh = mesh;
                var faceRenderer = face.AddComponent<MeshRenderer>(); faceRenderer.sharedMaterial = faceMaterial;
                faceRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var view = root.AddComponent<ResidentView>(); view.Visual = visual; view.Body = bodyRenderer; view.Face = faceRenderer;
                return PrefabUtility.SaveAsPrefabAsset(root, Folder + "/Prefabs/Resident_" + Expressions[expression] + ".prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        private static Vector3 Surface(float x, float y) => new Vector3(x, y, -Mathf.Sqrt(Mathf.Max(.001f, .16f * .16f - x * x)) - .006f);
        private static void Dot(float x, float y, float width, float height) => pieces.Add(new CombineInstance { mesh = sphere,
            transform = Matrix4x4.TRS(Surface(x, y), Quaternion.identity, new Vector3(width, height, .018f)) });
        private static void Eyes() { Dot(-.064f, .333f, .025f, .038f); Dot(.064f, .333f, .025f, .038f); }
        private static void Arch(float x, float y) => Line(new Vector2(x - .022f, y - .009f), new Vector2(x, y + .009f), new Vector2(x + .022f, y - .009f));
        private static void Smile(float y) => Line(new Vector2(-.05f, y + .015f), new Vector2(-.029f, y - .006f), new Vector2(0, y - .015f),
            new Vector2(.029f, y - .006f), new Vector2(.05f, y + .015f));
        private static void Ring(float x, float y, float width, float height)
        {
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6f, b = (i + 1) * Mathf.PI / 6f;
                Stroke(x + Mathf.Cos(a) * width, y + Mathf.Sin(a) * height, x + Mathf.Cos(b) * width, y + Mathf.Sin(b) * height);
            }
        }
        private static void Line(params Vector2[] points)
        { for (int i = 1; i < points.Length; i++) Stroke(points[i - 1].x, points[i - 1].y, points[i].x, points[i].y); }
        private static void Stroke(float ax, float ay, float bx, float by)
        {
            Vector3 a = Surface(ax, ay), b = Surface(bx, by);
            pieces.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS((a + b) * .5f,
                Quaternion.FromToRotation(Vector3.up, b - a), new Vector3(.01f, (b - a).magnitude + .004f, .015f)) });
        }
    }
}
