using System;
using UnityEditor;
using UnityEngine;

namespace CityBuilder.Editor
{
    public static class CityBuildingModelsSetup
    {
        private const string Root = "Assets/CityBuilder/Buildings/Prefabs/";
        private const string ArchitecturePath = "Assets/MonumentRender/Generated/MonumentKit/Architecture.mat";
        private const string AccentPath = "Assets/MonumentRender/Generated/MonumentKit/Accent.mat";
        private const string FoundationPath = "Assets/MonumentRender/Generated/MonumentKit/Foundation.mat";
        private static Material architecture, accent, foundation;

        [MenuItem("Tools/City Builder/5. Rebuild Distinctive Buildings")]
        public static void Rebuild()
        {
            architecture = AssetDatabase.LoadAssetAtPath<Material>(ArchitecturePath);
            accent = AssetDatabase.LoadAssetAtPath<Material>(AccentPath);
            foundation = AssetDatabase.LoadAssetAtPath<Material>(FoundationPath);
            Require(architecture, "Monument architecture material is missing.");
            Require(accent, "Monument accent material is missing.");
            Require(foundation, "Monument foundation material is missing.");
            BuildClockHouse(Root + "BuildingPrototype_House_A.prefab");
            BuildMarketHall(Root + "BuildingPrototype_House_B.prefab");
            BuildTemple(Root + "BuildingPrototype_House_C.prefab");
            BuildFountain(Root + "CityFountain_Base.prefab");
            ValidateModels();
            CityBuilderChecks.Run();
            Debug.Log("[CityBuilder] Three distinctive Monument-shader houses and the locked stone fountain were rebuilt.");
        }

        private static void BuildClockHouse(string path)
        {
            var root = NewRoot("BuildingPrototype_House_A");
            Box(root, "Footing_Square plinth", new Vector3(0, .055f, 0), new Vector3(1f, .11f, 1f), foundation);
            Box(root, "Body_Clocktower masonry", new Vector3(0, .405f, 0), new Vector3(.75f, .59f, .72f), architecture);
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                Box(root, "Trim_Quoin", new Vector3(x * .32f, .43f, z * .307f), new Vector3(.075f, .63f, .08f), accent);
            Box(root, "Door_Arched entry", new Vector3(0, .28f, -.367f), new Vector3(.22f, .36f, .025f), accent);
            for (int y = 0; y < 2; y++)
            for (int x = -1; x <= 1; x += 2)
                Box(root, "Window_Pane", new Vector3(x * .22f, .34f + y * .27f, -.371f), new Vector3(.13f, .14f, .018f), accent);
            Cylinder(root, "Window_Clock", new Vector3(0, .67f, -.374f), .17f, .028f, accent, Quaternion.Euler(90, 0, 0));
            Box(root, "Roof_Left pitch", new Vector3(-.19f, .775f, 0), new Vector3(.47f, .105f, .84f), accent, Quaternion.Euler(0, 0, 27));
            Box(root, "Roof_Right pitch", new Vector3(.19f, .775f, 0), new Vector3(.47f, .105f, .84f), accent, Quaternion.Euler(0, 0, -27));
            Box(root, "Roof_Ridge", new Vector3(0, .91f, 0), new Vector3(.13f, .075f, .88f), accent);
            Box(root, "Chimney_Stack", new Vector3(.2f, .86f, .16f), new Vector3(.12f, .2f, .13f), architecture);
            Box(root, "Trim_Chimney cap", new Vector3(.2f, .98f, .16f), new Vector3(.18f, .04f, .18f), accent);
            Save(root, path);
        }

        private static void BuildMarketHall(string path)
        {
            var root = NewRoot("BuildingPrototype_House_B");
            Box(root, "Footing_Raised stone walk", new Vector3(0, .055f, 0), new Vector3(1f, .11f, 1f), foundation);
            Box(root, "Body_Arcade", new Vector3(0, .365f, .015f), new Vector3(.82f, .43f, .74f), architecture);
            for (int z = -1; z <= 1; z += 2)
            for (int x = -1; x <= 1; x += 2)
            {
                Box(root, "Trim_Arcade post", new Vector3(x * .38f, .42f, z * .35f), new Vector3(.07f, .56f, .07f), accent);
                Box(root, "Trim_Post capital", new Vector3(x * .38f, .70f, z * .35f), new Vector3(.12f, .045f, .12f), accent);
            }
            Box(root, "Door_Central entry", new Vector3(0, .28f, -.363f), new Vector3(.2f, .32f, .022f), accent);
            for (int i = -1; i <= 1; i++)
            {
                Box(root, "Window_Storefront", new Vector3(i * .24f, .43f, -.367f), new Vector3(.14f, .19f, .02f), accent);
                Box(root, "Roof_Clerestory", new Vector3(i * .2f, .76f, 0), new Vector3(.1f, .12f, .42f), architecture);
                Box(root, "Roof_Skylight", new Vector3(i * .2f, .824f, 0), new Vector3(.14f, .028f, .44f), accent);
                Box(root, "Trim_Awning rib", new Vector3(i * .25f, .66f, -.43f), new Vector3(.018f, .18f, .13f), accent);
            }
            Box(root, "Roof_Flat cornice", new Vector3(0, .96f, 0), new Vector3(.84f, .08f, .84f), accent);
            Box(root, "Sign_Market", new Vector3(0, .59f, -.39f), new Vector3(.28f, .09f, .025f), foundation);
            Save(root, path);
        }

        private static void BuildTemple(string path)
        {
            var root = NewRoot("BuildingPrototype_House_C");
            Box(root, "Footing_Stepped terrace", new Vector3(0, .055f, 0), new Vector3(1f, .11f, 1f), foundation);
            Box(root, "Footing_Upper course", new Vector3(0, .13f, 0), new Vector3(.84f, .04f, .84f), accent);
            Box(root, "Body_Shrine", new Vector3(0, .395f, 0), new Vector3(.68f, .49f, .68f), architecture);
            for (int z = -1; z <= 1; z += 2)
            for (int x = -1; x <= 1; x += 2)
                Cylinder(root, "Trim_Doric column", new Vector3(x * .28f, .38f, z * .3f), .085f, .5f, accent);
            Box(root, "Door_Sanctuary", new Vector3(0, .3f, -.346f), new Vector3(.18f, .32f, .02f), accent);
            Sphere(root, "Roof_Dome", new Vector3(0, .755f, 0), new Vector3(.58f, .36f, .58f), accent);
            Cylinder(root, "Roof_Lantern drum", new Vector3(0, .89f, 0), .18f, .08f, architecture);
            Sphere(root, "Roof_Lantern cap", new Vector3(0, .95f, 0), new Vector3(.16f, .1f, .16f), accent);
            Cylinder(root, "Trim_Spire", new Vector3(0, .989f, 0), .045f, .025f, accent);
            Box(root, "Window_Left", new Vector3(-.19f, .39f, -.348f), new Vector3(.1f, .15f, .02f), accent);
            Box(root, "Window_Right", new Vector3(.19f, .39f, -.348f), new Vector3(.1f, .15f, .02f), accent);
            Save(root, path);
        }

        private static void BuildFountain(string path)
        {
            var root = NewRoot("CityFountain_Base");
            Box(root, "Footing_Granite plaza", new Vector3(0, .035f, 0), new Vector3(1f, .07f, 1f), foundation);
            Box(root, "Footing_Inner square", new Vector3(0, .083f, 0), new Vector3(.74f, .026f, .74f), architecture);
            Cylinder(root, "Stone_Lower basin", new Vector3(0, .17f, 0), .7f, .15f, foundation);
            Cylinder(root, "Stone_Inner pedestal", new Vector3(0, .28f, 0), .43f, .09f, architecture);
            Cylinder(root, "Stone_Bowl foot", new Vector3(0, .355f, 0), .19f, .14f, foundation);
            Cylinder(root, "Stone_Bowl stem", new Vector3(0, .62f, 0), .13f, .48f, architecture);
            AddRing(root, "Stone_Basin rim", .255f, .49f, .14f, 12, foundation);
            Cylinder(root, "Water_Lower basin", new Vector3(0, .55f, 0), .4f, .018f, accent);
            Cylinder(root, "Stone_Upper bowl", new Vector3(0, .79f, 0), .27f, .09f, foundation);
            AddRing(root, "Stone_Upper rim", .15f, .795f, .08f, 10, foundation);
            Cylinder(root, "Water_Upper basin", new Vector3(0, .845f, 0), .205f, .012f, accent);
            Sphere(root, "Water_Jet", new Vector3(0, .94f, 0), new Vector3(.075f, .12f, .075f), accent);
            Sphere(root, "Stone_Finial", new Vector3(0, .986f, 0), new Vector3(.065f, .026f, .065f), foundation);
            Save(root, path);
        }

        private static void AddRing(GameObject root, string name, float radius, float y, float thickness, int pieces, Material material)
        {
            for (int i = 0; i < pieces; i++)
            {
                float angle = i * 360f / pieces;
                var rotation = Quaternion.Euler(0, angle, 0);
                Vector3 position = new Vector3(Mathf.Sin(angle * Mathf.Deg2Rad) * radius, y, Mathf.Cos(angle * Mathf.Deg2Rad) * radius);
                Box(root, name, position, new Vector3(.105f, thickness, .09f), material, rotation);
            }
        }

        private static GameObject NewRoot(string name) => new GameObject(name);
        private static void Box(GameObject root, string name, Vector3 position, Vector3 size, Material material, Quaternion rotation = default)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube); part.name = name; part.transform.SetParent(root.transform, false);
            part.transform.localPosition = position; part.transform.localScale = size;
            if (rotation != default) part.transform.localRotation = rotation;
            UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>());
            part.GetComponent<Renderer>().sharedMaterial = material;
        }
        private static void Cylinder(GameObject root, string name, Vector3 position, float diameter, float height, Material material, Quaternion rotation = default)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cylinder); part.name = name; part.transform.SetParent(root.transform, false);
            part.transform.localPosition = position; part.transform.localScale = new Vector3(diameter, height * .5f, diameter);
            if (rotation != default) part.transform.localRotation = rotation;
            UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>()); part.GetComponent<Renderer>().sharedMaterial = material;
        }
        private static void Sphere(GameObject root, string name, Vector3 position, Vector3 size, Material material)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Sphere); part.name = name; part.transform.SetParent(root.transform, false);
            part.transform.localPosition = position; part.transform.localScale = size;
            UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>()); part.GetComponent<Renderer>().sharedMaterial = material;
        }

        private static void Save(GameObject root, string path)
        {
            var collider = root.AddComponent<BoxCollider>(); collider.center = new Vector3(0, .5f, 0); collider.size = Vector3.one;
            PrefabUtility.SaveAsPrefabAsset(root, path); UnityEngine.Object.DestroyImmediate(root);
        }

        private static void ValidateModels()
        {
            ValidatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "BuildingPrototype_House_A.prefab"), false);
            ValidatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "BuildingPrototype_House_B.prefab"), false);
            ValidatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "BuildingPrototype_House_C.prefab"), false);
            ValidatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "CityFountain_Base.prefab"), true);
        }
        private static void ValidatePrefab(GameObject prefab, bool baseFountain)
        {
            Require(prefab && prefab.GetComponent<BoxCollider>(), "Building root collider missing.");
            var renderers = prefab.GetComponentsInChildren<Renderer>(true);
            Require(renderers.Length >= 12, "Building model does not contain enough architectural features.");
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            Vector3 size = prefab.transform.InverseTransformVector(bounds.size);
            Vector3 center = prefab.transform.InverseTransformPoint(bounds.center);
            Require(Mathf.Abs(size.x - 1) < .04f && Mathf.Abs(size.z - 1) < .04f &&
                Mathf.Abs(center.y - .5f) < .03f && Mathf.Abs(size.y - 1) < .04f, prefab.name + " must fit 1x1x1.");
            foreach (var renderer in renderers)
            {
                var shader = renderer.sharedMaterial ? renderer.sharedMaterial.shader : null;
                bool monumentSurface = shader &&
                    (shader.name == "MonumentRender/Surface" || shader.name.StartsWith("MonumentRender/Generated/Surface_"));
                Require(monumentSurface, prefab.name + " uses a non-Monument Surface shader.");
            }
            if (baseFountain)
            {
                bool water = false;
                foreach (var renderer in renderers) if (renderer.name.StartsWith("Water")) water = true;
                Require(water && prefab.name.Contains("Fountain"), "Base fountain needs blue-water parts.");
            }
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException("[CityBuilder Models] " + message); }
    }
}
