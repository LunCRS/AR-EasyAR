using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MonumentRender.Editor
{
    internal static class MonumentDemoBuilder
    {
        internal static void Create(MonumentPalette palette, string folder)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                var root = new GameObject("Monument Render — Demo");
                Material[] m = palette.materials;
                // Original blockout: stacked plinth, open colonnade, stairs and small pavilion.
                Box(root, "Floating plinth", new Vector3(0,-0.55f,0), new Vector3(8,1.1f,7),m[2]);
                Box(root, "Water slab (opaque)", new Vector3(-1.6f,0.06f,-1.15f), new Vector3(3.6f,0.12f,3.8f),m[3]);
                Box(root, "Terrace", new Vector3(1.4f,0.22f,0.5f), new Vector3(3.1f,0.44f,4.8f),m[0]);
                Box(root, "Tower", new Vector3(1.5f,1.9f,1.6f), new Vector3(2.3f,3,2.3f),m[0]);
                Box(root, "Tower cornice", new Vector3(1.5f,3.5f,1.6f), new Vector3(2.65f,0.25f,2.65f),m[1]);
                for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    Box(root,"Pavilion column",new Vector3(1.5f+x*0.85f,4.35f,1.6f+z*0.85f),new Vector3(0.25f,1.5f,0.25f),m[0]);
                Box(root,"Pavilion roof",new Vector3(1.5f,5.2f,1.6f),new Vector3(2.8f,0.3f,2.8f),m[1]);
                Box(root,"Roof crown",new Vector3(1.5f,5.47f,1.6f),new Vector3(2.2f,0.24f,2.2f),m[0]);
                for (int i = 0; i < 12; i++)
                {
                    float top = 0.44f+(i+1)*0.25f;
                    Box(root,"Stair "+(i+1),new Vector3(1.5f,top*0.5f,-2.6f+i*0.28f),new Vector3(1.35f,top,0.28f),m[0]);
                }
                Box(root,"Bridge",new Vector3(-1.2f,2.4f,1.6f),new Vector3(3.1f,0.3f,1.15f),m[0]);
                Box(root,"Bridge pier",new Vector3(-2.4f,1.15f,1.6f),new Vector3(0.45f,2.3f,0.9f),m[1]);
                Box(root,"Small shrine",new Vector3(-2.5f,2.95f,1.6f),new Vector3(0.75f,0.8f,0.75f),m[4]);
                Box(root,"Monolith",new Vector3(-2.55f,0.8f,-1.3f),new Vector3(0.55f,1.5f,0.55f),m[4]);

                var lightObject = new GameObject("Soft directional light");
                lightObject.transform.SetParent(root.transform);
                lightObject.transform.rotation = Quaternion.Euler(45,-35,0);
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.shadows = LightShadows.Soft;
                light.shadowStrength = 0.7f;
                light.shadowBias = 0.03f;
                light.shadowNormalBias = 0.1f;
                light.intensity = 0.8f;
                RenderSettings.sun = light;
                RenderSettings.skybox = null;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = Color.white;
                RenderSettings.fog = false;

                var cameraObject = new GameObject("Monument Camera");
                cameraObject.transform.SetParent(root.transform);
                cameraObject.tag = "MainCamera";
                var camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 6.8f;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 100;
                camera.renderingPath = RenderingPath.Forward;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = palette.background;
                camera.allowHDR = false;
                camera.allowMSAA = true;
                camera.transform.rotation = Quaternion.Euler(35.264f,45,0);
                camera.transform.position = new Vector3(0,2,0)-camera.transform.forward*22;
                var composite = cameraObject.AddComponent<MonumentComposite>();
                composite.palette = palette;
                composite.compositeShader = palette.compositeShader;

                string path = AssetDatabase.GenerateUniqueAssetPath(folder+"/MonumentDemo.unity");
                if (!EditorSceneManager.SaveScene(scene,path)) throw new InvalidOperationException("示例场景保存失败。");
                Selection.activeGameObject = cameraObject;
                EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<SceneAsset>(path));
                Debug.Log("示例已生成："+path+"。请单独打开该场景进行视觉测试；Additive 下其他场景的相机和灯光仍可能参与渲染。");
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
        }

        private static void Box(GameObject root,string name,Vector3 position,Vector3 scale,Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root.transform);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        }
    }
}
