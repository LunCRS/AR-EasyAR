using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MonumentRender.Editor
{
    internal static class MonumentSlimeBuilder
    {
        [MenuItem("Tools/Monument Render/创建小型史莱姆")]
        private static void CreateFromMenu() => Create(Selection.activeObject as MonumentPalette);

        internal static void Create(MonumentPalette palette)
        {
            Shader shader = Shader.Find("MonumentRender/Slime");
            if (shader == null) throw new System.InvalidOperationException("找不到 MonumentRender/Slime Shader。");
            string root = MonumentRenderWindow.FindRoot();
            string folder = root + "/SlimeMaterials";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(root,"SlimeMaterials");
            var material = new Material(shader) { name = "Pastel Slime" };
            // Select a Palette asset before invoking the menu to reuse its accent and shadow colors.
            if (palette != null)
            {
                material.SetColor("_Color",palette.accent);
                material.SetColor("_Shade",palette.occlusionTint);
            }
            AssetDatabase.CreateAsset(material,AssetDatabase.GenerateUniqueAssetPath(folder+"/Slime.mat"));
            var slime = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            slime.name = "Small Slime";
            Undo.RegisterCreatedObjectUndo(slime,"Create Small Slime");
            slime.transform.position = new Vector3(0,0.35f,0);
            slime.transform.localScale = new Vector3(0.8f,0.7f,0.8f);
            slime.GetComponent<Renderer>().sharedMaterial = material;
            // Vertex animation is visual; the sphere collider remains static.
            Selection.activeGameObject = slime;
            EditorSceneManager.MarkSceneDirty(slime.scene);
            AssetDatabase.SaveAssets();
        }
    }
}
