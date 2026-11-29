using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MonumentRender.Editor
{
    internal static partial class MonumentModuleBuilder
    {
        private static readonly string[] BaseLabels =
            { "砖墙", "井盖", "书架", "垃圾桶", "石子路", "黑猫", "小红花", "树", "消防栓" };
        private static readonly string[] Names =
            { "Brick", "Manhole", "Bookshelf", "BinAltar", "PebbleHouse", "BlackCat", "RedFlowerPark", "TreePark", "HydrantHouse" };

        internal static GameObject Create(string output, MonumentPalette colors, int seed, int kind, bool selectInstance = true)
        {
            Shader shader = Shader.Find("MonumentRender/Surface");
            if (shader == null) throw new InvalidOperationException("缺少建筑 Shader。");
            string name = PlotName(kind);
            string folderName = System.IO.Path.GetFileName(AssetDatabase.GenerateUniqueAssetPath(output + "/" + name + "_" + seed));
            string guid = AssetDatabase.CreateFolder(output, folderName);
            if (string.IsNullOrEmpty(guid)) throw new InvalidOperationException("无法创建模块输出目录。");
            string folder = AssetDatabase.GUIDToAssetPath(guid);
            var materials = new Material[5];
            for (int i=0;i<5;i++)
                materials[i] = MakeMaterial(shader,folder,name+"_Color"+i,colors.GetColor(i));
            var root = new GameObject(name);
            try
            {
                string sample = SampleTheme(kind);
                if (sample == null)
                {
                    Build(root.transform, kind, new System.Random(seed), materials);
                    RefineFoundation(root.transform, materials);
                    SeparateParallelFaces(root.transform);
                    ApplyArchitecturalBevels(root.transform);
                    FitPlotEnvelope(root.transform);
                }
                else
                {
                    for (int slot = 0; slot < materials.Length; slot++)
                    {
                        string path = MonumentRenderWindow.FindRoot() + "/Models/" + sample + "/" + slot + ".obj";
                        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                        if (!model) throw new InvalidOperationException("缺少示例模型 " + path);
                        var part = UnityEngine.Object.Instantiate(model, root.transform);
                        foreach (var renderer in part.GetComponentsInChildren<MeshRenderer>())
                            renderer.sharedMaterial = materials[slot];
                    }
                }
                AddCourtyardDetails(root.transform, materials, seed, kind, sample != null);
                BalanceColors(root, materials, colors, seed, kind);
                foreach (var material in materials) EditorUtility.SetDirty(material);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, folder + "/" + name + ".prefab");
                if (prefab == null) throw new InvalidOperationException("无法保存 " + name);
                AssetDatabase.SetLabels(prefab, new[] { Labels[kind], "MonumentModule" });
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.scene);
                if (selectInstance)
                {
                    Undo.RegisterCreatedObjectUndo(instance, "Create Monument Plot");
                    Selection.activeGameObject = instance;
                    AssetDatabase.SaveAssets();
                }
                EditorSceneManager.MarkSceneDirty(instance.scene);
                return instance;
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        internal static string PlotName(int kind) =>
            "Bld_" + (kind < Names.Length ? Names[kind] : Labels[kind]) + "_01";

        private static void ApplyArchitecturalBevels(Transform root)
        {
            string path = MonumentRenderWindow.FindRoot() + "/Models/BeveledBlock.obj";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!model) throw new InvalidOperationException("缺少倒角网格 " + path);
            var bevel = model.GetComponentInChildren<MeshFilter>().sharedMesh;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh.name != "Cube") continue;
                Vector3 scale = filter.transform.localScale;
                if (Mathf.Min(scale.x, Mathf.Min(scale.y, scale.z)) >= .035f)
                    filter.sharedMesh = bevel;
            }
        }

        private static void FitPlotEnvelope(Transform root)
        {
            // Keep the entire plot within ±1.485 m horizontally, including rotated pieces.
            Vector3 envelope = Vector3.zero;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                Bounds bounds = renderer.bounds;
                envelope.x = Mathf.Max(envelope.x, Mathf.Abs(bounds.min.x), Mathf.Abs(bounds.max.x));
                envelope.y = Mathf.Max(envelope.y, bounds.max.y);
                envelope.z = Mathf.Max(envelope.z, Mathf.Abs(bounds.min.z), Mathf.Abs(bounds.max.z));
            }
            float scale = Mathf.Min(1, 1.485f / Mathf.Max(envelope.x, envelope.z), 2.985f / envelope.y);
            root.localScale = Vector3.one * scale;
        }

        internal static string SampleTheme(int kind)
        {
            switch (Labels[kind])
            {
                case "石头": return "Stone";
                case "花2": return "Flower";
                case "树": return "Tree";
                case "草地": return "Grass";
                default: return null;
            }
        }

        internal static void BalanceColors(GameObject root, Material[] materials, MonumentPalette colors, int seed, int kind)
        {
            var volumes = new float[materials.Length];
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                int slot = Array.IndexOf(materials, filter.GetComponent<MeshRenderer>().sharedMaterial);
                if (slot < 0 || !filter.sharedMesh) continue;
                Vector3 size = Vector3.Scale(filter.sharedMesh.bounds.size, filter.transform.localScale);
                string mesh = filter.sharedMesh.name;
                float factor = mesh == "Sphere" ? Mathf.PI / 6 : mesh == "Cylinder" ? Mathf.PI / 4 : 1;
                float volume = Mathf.Abs(size.x * size.y * size.z) * factor;
                // The five closed mesh layers of each pilot are authored in metres.
                // Use their integrated volumes rather than their overlapping bounding boxes.
                if (SampleTheme(kind) != null && AssetDatabase.GetAssetPath(filter.sharedMesh).EndsWith("/" + SampleTheme(kind) + "/" + slot + ".obj", StringComparison.OrdinalIgnoreCase))
                {
                    switch (SampleTheme(kind))
                    {
                        case "Stone": volume = new[]{109.5133f,1.5988f,48.5371f,1.7596f,.1261f}[slot]; break;
                        case "Flower": volume = new[]{6.8546f,5.141f,28.22f,3.1052f,.2093f}[slot]; break;
                        case "Tree": volume = new[]{11.1582f,7.4893f,26.986f,14.5511f,.6037f}[slot]; break;
                        case "Grass": volume = new[]{95.2855f,.3721f,25.576f,.8324f,.1584f}[slot]; break;
                    }
                    volume /= 64f;
                }
                volumes[slot] += volume;
            }
            int dominant = 0;
            for (int i = 1; i < volumes.Length; i++)
                if (volumes[i] > volumes[dominant]) dominant = i;
            var random = new System.Random(unchecked(seed * 397 ^ kind * 7919));
            float batchHue = Jitter(random, 22f);
            for (int i = 0; i < materials.Length; i++)
            {
                int colorSlot = i == dominant ? 0 : i == 0 ? dominant : i;
                Color.RGBToHSV(colors.GetColor(colorSlot), out float h, out float s, out float v);
                float offset = batchHue + (i == dominant ? 0 : Jitter(random, 16f));
                h = Mathf.Repeat(h + offset / 360f, 1f);
                s = i == dominant ? .25f : Mathf.Clamp(s + Jitter(random,.025f), .18f,.32f);
                v = i == dominant ? .96f : Mathf.Clamp(v + Jitter(random,.025f), .87f,.99f);
                materials[i].color = Color.HSVToRGB(h,s,v);
                EditorUtility.SetDirty(materials[i]);
            }
        }

        private static Material MakeMaterial(Shader shader, string folder, string name, Color color)
        {
            var m = new Material(shader) { name = name };
            m.SetColor("_Color", color);
            m.SetFloat("_FaceGradientStrength", .08f);
            AssetDatabase.CreateAsset(m, folder + "/" + name + ".mat");
            return m;
        }

        // Plot cell: X/Z from -1.5 to 1.5, Y from 0 to 3.
        private static void Build(Transform root, int kind, System.Random rng, Material[] m)
        {
            Material body=m[0], trim=m[4], detail=m[2];
            Box(root,"Plot foundation",0,.12f,0,2.94f,.24f,2.94f,detail);
            Box(root,"Paving",0,.27f,0,2.94f,.06f,2.94f,trim);
            float shift = Jitter(rng,.12f);
            if (kind >= BaseLabels.Length)
            {
                BuildExtra(root, kind - BaseLabels.Length, rng, m);
                return;
            }
            switch (kind)
            {
                case 0:
                    Box(root,"Brick hall",-.48f,.94f,.47f,1.44f,1.28f,1.22f,body);
                    Box(root,"Hall cornice",-.48f,1.63f,.47f,1.55f,.10f,1.32f,trim);
                    Box(root,"Recessed entry",-.48f,.63f,-.151f,.35f,.66f,.04f,detail);
                    for(int r=0;r<4;r++)
                        for(int c=0;c<3;c++)
                            Box(root,"Raised brick",-.91f+c*.38f+(r%2)*.09f,.99f+r*.14f,-.155f,
                                .31f+Jitter(rng,.025f),.085f,.05f,rng.Next(4)==0 ? trim : body);
                    Box(root,"Door threshold",-.48f,.326f,-.23f,.46f,.045f,.14f,trim);
                    Box(root,"Door lintel",-.48f,.994f,-.19f,.42f,.053f,.076f,trim);
                    Pavilion(root,.79f,-.43f,.30f,.83f,.81f,body,trim);
                    break;
                case 1:
                    Part(root,"Circular podium",PrimitiveType.Cylinder,new Vector3(-.21f,.38f,.26f),
                        new Vector3(1.94f,.08f,1.94f),detail);
                    for(int i=0;i<6;i++)
                    {
                        float angle=i*Mathf.PI/3+shift;
                        Part(root,"Round pillar",PrimitiveType.Cylinder,
                            new Vector3(-.21f+Mathf.Cos(angle)*.69f,1.08f,.26f+Mathf.Sin(angle)*.69f),
                            new Vector3(.16f,.62f,.16f),body);
                    }
                    Part(root,"Manhole canopy",PrimitiveType.Cylinder,new Vector3(-.21f,1.81f,.26f),
                        new Vector3(1.93f+shift,.11f,1.93f),trim);
                    Part(root,"Canopy fascia",PrimitiveType.Cylinder,new Vector3(-.21f,1.735f,.26f),
                        new Vector3(1.84f+shift,.032f,1.84f),body);
                    for(int i=0;i<3;i++)
                        Box(root,"Canopy ribs",-.21f,1.93f,.02f+i*.24f,.83f+Jitter(rng,.10f),.03f,.05f,detail);
                    Box(root,"Utility bollard",1.08f,.53f,-.76f,.24f,.46f,.24f,body);
                    break;
                case 2: // Two shelf houses, with books set into their fronts and stacked beside them.
                    for(int i=0;i<2;i++)
                    {
                        float x=-.72f+i*1.4f, z=.48f-i*.27f, h=1.42f+i*.49f;
                        Box(root,"Shelf back",x,.30f+h/2,z+.22f,1.10f,h,.18f,body);
                        for(int side=-1;side<=1;side+=2)
                            Box(root,"Shelf jamb",x+side*.50f,.30f+h/2,z,.12f,h,.62f,detail);
                        for(int r=0;r<3;r++)
                        {
                            float y=.33f+r*h/3;
                            Box(root,"Shelf",x,y,z,1.10f,.09f,.64f,trim);
                            for(int j=0;j<4;j++)
                            {
                                float bh=.23f+Jitter(rng,.06f);
                                Box(root,"Book",x-.32f+j*.18f,y+.045f+bh/2,z-.13f,.14f,bh,.25f,m[(j+r)%5]);
                            }
                        }
                        Box(root,"Shelf roof",x,.35f+h,z,1.18f,.10f,.71f,i==0 ? trim : m[1]);
                    }
                    for(int j=0;j<4;j++)
                        Box(root,"Stacked book",-.43f+Jitter(rng,.09f),.35f+j*.10f,-.87f,.68f-j*.06f,.10f,.48f,m[j+1]);
                    break;
                case 3:
                    Box(root,"Altar steps",0,.42f,.10f,1.86f,.24f,1.63f,detail);
                    Box(root,"Bin-shaped altar",0,1.00f,.14f,1.23f,.92f,1.04f,body);
                    Box(root,"Lid overhang",0,1.53f,.14f,1.46f,.15f,1.23f,trim);
                    Box(root,"Handle",shift,1.68f,.14f,.54f,.16f,.19f,m[1]);
                    Box(root,"Offering recess",0,1.10f,-.392f,.68f,.27f,.05f,m[3]);
                    for(int i=-1;i<=1;i+=2)
                        Box(root,"Offering pedestal",i*1.12f,.52f,-.72f,.36f,.44f,.36f,m[1]);
                    break;
                case 4:
                    Box(root,"Pebble cottage core",0,.94f,.39f,1.49f,1.28f,1.07f,body);
                    Box(root,"Cottage roof slab",0,1.63f,.39f,1.64f,.12f,1.26f,trim);
                    for(int r=0;r<4;r++)
                        for(int j=0;j<5;j++)
                        {
                            if(j==2 && r<2) continue;
                            Part(root,"Stacked pebble",PrimitiveType.Sphere,new Vector3(-.62f+j*.30f+Jitter(rng,.045f),.49f+r*.28f,-.17f),
                                new Vector3(.34f,.28f+Jitter(rng,.05f),.24f),m[(r+j)%5]);
                        }
                    Box(root,"Door",0,.63f,-.185f,.29f,.66f,.04f,detail);
                    for(int j=0;j<4;j++)
                        Part(root,"Path pebble",PrimitiveType.Sphere,new Vector3(Jitter(rng,.09f),.32f,-.41f-j*.23f),
                            new Vector3(.45f,.10f,.23f),m[j+1]);
                    break;
                case 5:
                    // Keep the cat recognizably black, with a dark tint from the generated series.
                    var dark = new Color(body.color.r*.10f,body.color.g*.10f,body.color.b*.10f);
                    // The architectural material is unique to this prefab.
                    body.color=dark;
                    Box(root,"Cat body",-.42f,.83f,.38f,1.32f,1.06f,1.27f,body);
                    Box(root,"Cat head",-.42f,1.62f,-.11f,1.12f,.66f,.90f,body);
                    for(int side=-1;side<=1;side+=2)
                    {
                        var ear=Part(root,"Cat ear",PrimitiveType.Cube,new Vector3(-.42f+side*.40f,2.02f,-.10f),new Vector3(.31f,.43f,.42f),body);
                        ear.localRotation=Quaternion.Euler(0,0,-side*23);
                        Box(root,"Cat eye",-.42f+side*.26f,1.68f,-.57f,.14f,.11f,.04f,trim);
                    }
                    Box(root,"Cat doorway",-.42f,.63f,-.27f,.39f,.66f,.05f,m[1]);
                    Vector3 start=new Vector3(.65f,.30f,.54f);
                    for(int j=1;j<=8;j++)
                    {
                        float t=j/8f;
                        Vector3 end=new Vector3(.65f+Mathf.Sin(t*Mathf.PI)*(.52f+shift)-t*.24f,.30f+t*1.91f,.54f);
                        Rod(root,"Curved tail segment",start,end,.19f,body);
                        Part(root,"Tail joint",PrimitiveType.Sphere,end,Vector3.one*.19f,body);
                        start=end;
                    }
                    break;
                case 6:
                case 7:
                    for(int j=0;j<5;j++)
                        Box(root,"Garden path slab",Mathf.Sin(j*.65f)*.30f,.324f,-1.12f+j*.53f,.67f,.048f,.49f,trim);
                    for(int j=0;j<4;j++)
                    {
                        float x=(j%2==0 ? -.94f : 1.02f)+Jitter(rng,.08f), z=-.80f+j*.55f;
                        Box(root,"Garden bed",x,.39f,z,.74f,.18f,.66f,detail);
                        if(kind==7)
                        {
                            float h=.75f+Jitter(rng,.16f);
                            Part(root,"Tree trunk",PrimitiveType.Cylinder,new Vector3(x,.48f+h/2,z),new Vector3(.13f,h/2,.13f),m[1]);
                            Part(root,"Tree crown",PrimitiveType.Sphere,new Vector3(x,.55f+h,z),new Vector3(.73f,.91f,.66f),m[3]);
                        }
                        else
                        {
                            Part(root,"Shrub",PrimitiveType.Sphere,new Vector3(x,.58f,z),new Vector3(.67f,.34f,.59f),m[3]);
                            for(int k=0;k<4;k++)
                                Part(root,"Red flower",PrimitiveType.Sphere,new Vector3(x+Jitter(rng,.20f),.73f,z+Jitter(rng,.17f)),Vector3.one*.13f,m[1]);
                        }
                    }
                    if(kind==6) m[1].color=Color.Lerp(m[1].color,new Color(.88f,.18f,.24f),.8f);
                    Box(root,"Garden bench",0,.49f,1.04f,.65f,.15f,.27f,body);
                    break;
                case 8:
                    Part(root,"Hydrant base",PrimitiveType.Cylinder,new Vector3(0,.42f,.31f),new Vector3(1.59f,.12f,1.59f),detail);
                    Part(root,"Hydrant house",PrimitiveType.Cylinder,new Vector3(0,1.14f,.31f),new Vector3(1.18f,.67f,1.18f),body);
                    Part(root,"Hydrant bonnet",PrimitiveType.Sphere,new Vector3(0,1.82f,.31f),new Vector3(1.43f,.48f,1.43f),m[1]);
                    for(int side=-1;side<=1;side+=2)
                        Rod(root,"Hydrant side nozzle",new Vector3(side*.46f,1.17f+shift,.31f),new Vector3(side*.94f,1.17f+shift,.31f),.43f,trim);
                    Box(root,"Front entry",0,.82f,-.30f,.38f,.68f,.12f,m[3]);
                    Box(root,"Entry step",0,.37f,-.49f,.56f,.14f,.30f,trim);
                    Box(root,"Valve pedestal",1.10f,.52f,-.80f,.34f,.44f,.34f,m[1]);
                    break;
            }
        }

        private static void Rod(Transform root,string name,Vector3 start,Vector3 end,float diameter,Material material)
        {
            Vector3 axis=end-start;
            var rod=Part(root,name,PrimitiveType.Cylinder,(start+end)*.5f,new Vector3(diameter,axis.magnitude*.5f,diameter),material);
            rod.localRotation=Quaternion.FromToRotation(Vector3.up,axis);
        }
        private static void Pavilion(Transform root,float x,float z,float y,float width,float height,Material column,Material roof)
        {
            for(int i=0;i<4;i++)
            {
                float px=x+((i&1)==0 ? -.39f:.39f)*width;
                float pz=z+((i&2)==0 ? -.39f:.39f)*width;
                Box(root,"Column",px,y+height/2,pz,.12f,height,.12f,column);
                Box(root,"Column foot",px,y+.04f,pz,.16f,.08f,.16f,roof);
                Box(root,"Column capital",px,y+height-.05f,pz,.15f,.06f,.15f,roof);
            }
            Box(root,"Canopy",x,y+height+.075f,z,width,.15f,width,roof);
        }
        private static float Jitter(System.Random rng, float amount) => (float)(rng.NextDouble()*2-1)*amount;

        private static void RefineFoundation(Transform root, Material[] m)
        {
            // Recessed base course and a projecting belt, with open joints on each side.
            for (int i = 0; i < 7; i++)
            {
                float t = (i - 3) * .39f;
                foreach (int side in new[] { -1, 1 })
                {
                    Box(root, "Foundation facing", t,.13f,side*1.477f,.365f,.115f,.046f,m[0]);
                    Box(root, "Foundation facing", side*1.477f,.13f,t,.046f,.115f,.365f,m[0]);
                }
            }
            Box(root,"Foundation belt",0,.217f,0,2.97f,.038f,2.97f,m[4]);
        }

        private static void SeparateParallelFaces(Transform root)
        {
            const float gap = .012f;
            var boxes = new System.Collections.Generic.List<Transform>();
            foreach (Transform part in root)
            {
                var mesh = part.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || mesh.name != "Cube" || Quaternion.Angle(part.localRotation, Quaternion.identity) > .01f)
                    continue;
                Vector3 min = part.localPosition - part.localScale * .5f;
                Vector3 max = part.localPosition + part.localScale * .5f;
                foreach (var previous in boxes)
                {
                    Vector3 lo = previous.localPosition - previous.localScale * .5f;
                    Vector3 hi = previous.localPosition + previous.localScale * .5f;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        int u = (axis+1)%3, v = (axis+2)%3;
                        if (Mathf.Min(max[u],hi[u])-Mathf.Max(min[u],lo[u]) < .001f ||
                            Mathf.Min(max[v],hi[v])-Mathf.Max(min[v],lo[v]) < .001f)
                            continue;
                        // Separate same-facing surfaces only; opposing faces at a joint can stay flush.
                        if (Mathf.Abs(min[axis]-lo[axis]) < gap && lo[axis]+gap < max[axis]-.008f)
                            min[axis] = lo[axis]+gap;
                        if (Mathf.Abs(max[axis]-hi[axis]) < gap && hi[axis]-gap > min[axis]+.008f)
                            max[axis] = hi[axis]-gap;
                    }
                }
                part.localPosition = (min+max)*.5f;
                part.localScale = max-min;
                boxes.Add(part);
            }
        }

        private static void Box(Transform root,string name,float x,float y,float z,float w,float h,float d,Material material) =>
            Part(root,name,PrimitiveType.Cube,new Vector3(x,y,z),new Vector3(w,h,d),material);

        private static Transform Part(Transform root,string name,PrimitiveType primitive,Vector3 position,Vector3 scale,Material material)
        {
            var go = GameObject.CreatePrimitive(primitive);
            go.name = name;
            go.transform.SetParent(root,false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            return go.transform;
        }
    }
}
