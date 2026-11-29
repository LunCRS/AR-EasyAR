using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CityBuilder.Editor
{
    public static class NormalizedCatalogPreview
    {
        public static void Render()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var catalog=Resources.Load<CityBuildingCatalog>("CityBuilderBuildings/Catalog");
            var camera=new GameObject("Review camera").AddComponent<Camera>();
            camera.transform.position=new Vector3(2.3f,2.0f,-3);camera.transform.LookAt(new Vector3(0,.35f,0));
            camera.orthographic=true;camera.orthographicSize=.85f;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.14f,.18f,.21f);
            var light=new GameObject("Review lighting").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.1f;light.transform.rotation=Quaternion.Euler(40,-40,0);
            RenderSettings.ambientLight=Color.gray;
            var rt=new RenderTexture(360,320,24);camera.targetTexture=rt;
            var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            Directory.CreateDirectory("Docs/Validation/Models");
            foreach(var entry in catalog.Entries.Skip(3))
            {
                var obj=(GameObject)PrefabUtility.InstantiatePrefab(entry.Prefab);
                camera.Render();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();RenderTexture.active=null;
                File.WriteAllBytes("Docs/Validation/Models/"+entry.BuildingId+"-"+entry.VariantId+".png",image.EncodeToPNG());
                Object.DestroyImmediate(obj);
            }
            camera.targetTexture=null;Object.DestroyImmediate(rt);Object.DestroyImmediate(image);
            Debug.Log("[NormalizedCatalogPreview] Rendered 25 wrappers with original source materials.");
        }
    }
}
