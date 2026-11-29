using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace MonumentRender.Editor
{
    public sealed class MonumentRenderWindow : EditorWindow
    {
        private static readonly string[] Roles = { "Architecture", "Accent", "Foundation", "Water", "Ornament" };
        [SerializeField] private MonumentPalette palette;
        [SerializeField] private string outputFolder = "Assets/MonumentRender/Generated";
        [SerializeField] private int preset;
        [SerializeField] private int colorSlot;
        [SerializeField] private int materialSlot;
        [SerializeField] private bool includeChildren = true;
        [SerializeField] private Camera targetCamera;
        [SerializeField] private float aoRadius = 1.5f;
        [SerializeField] private int aoSamples = 32;
        [SerializeField] private float mainHue = 30;
        [SerializeField] private float mainSaturation = 0.25f;
        [SerializeField] private float mainValue = 0.96f;
        [SerializeField] private bool useMainColorForNewKit;
        private Vector2 scroll;
        private UnityEditor.Editor paletteEditor;
        private string status;
        [SerializeField] private int moduleSeed = 1;
        [SerializeField] private string moduleSearch = "";
        [SerializeField] private bool randomizeModuleSeed = true;

        [MenuItem("Tools/Monument Render/工作台")]
        public static void Open() { GetWindow<MonumentRenderWindow>("Monument Render"); }

        private void OnDisable()
        {
            if (paletteEditor != null) DestroyImmediate(paletteEditor);
        }

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("MONUMENT / 渲染工作台", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Built-in 2022.3 · 生成 → 调色 → 应用 → 示例。材质修改需要点击同步；相机叠色直接读取 Palette。", MessageType.Info);
            if (GraphicsSettings.currentRenderPipeline != null)
            {
                EditorGUILayout.HelpBox("当前启用了 SRP。本工具的 Shader 和相机效果仅支持 Built-in 管线。", MessageType.Error);
                EditorGUILayout.EndScrollView();
                return;
            }
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                outputFolder = EditorGUILayout.TextField("输出目录", outputFolder);
                preset = EditorGUILayout.Popup("内置配色", preset, new[] { "晨雾 / Mist", "落日 / Sunset", "月夜 / Moon" });
                DrawColorSeries();
                if (GUILayout.Button("1. 新建 Palette + Shader 副本 + 五类材质")) Run(CreateKit);
                palette = (MonumentPalette)EditorGUILayout.ObjectField("当前 Palette", palette, typeof(MonumentPalette), false);
                EditorGUILayout.LabelField("模型与角色", EditorStyles.boldLabel);
                randomizeModuleSeed = EditorGUILayout.Toggle("每批随机种子", randomizeModuleSeed);
                using (new EditorGUI.DisabledScope(randomizeModuleSeed))
                    moduleSeed = EditorGUILayout.IntField("批次种子", moduleSeed);
                moduleSearch = EditorGUILayout.TextField("筛选地块关键词", moduleSearch);
                string search = moduleSearch.Trim();
                for (int i = 0; i < MonumentModuleBuilder.Labels.Length; i++)
                {
                    int kind = i;
                    if (search.Length != 0 && MonumentModuleBuilder.Labels[kind].IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    if (GUILayout.Button("生成地块 · " + MonumentModuleBuilder.Labels[kind])) Run(() =>
                    {
                        if (randomizeModuleSeed) moduleSeed = Guid.NewGuid().GetHashCode();
                        var colors = CreateInstance<MonumentPalette>();
                        try
                        {
                            float baseHue = MonumentModuleBuilder.ThemeHue(kind);
                            float hue = Mathf.Repeat(baseHue + .4f * Mathf.DeltaAngle(baseHue, mainHue), 360f);
                            int band = Mathf.CeilToInt(hue);
                            int plotPreset = band <= 120 ? 0 : band <= 240 ? 2 : 1;
                            GenerateSeries(colors, Color.HSVToRGB(hue / 360f, .25f, .96f), plotPreset);
                            MonumentModuleBuilder.Create(ValidateFolder(), colors, moduleSeed, kind);
                        }
                        finally { DestroyImmediate(colors); }
                    });
                }
                if (GUILayout.Button("生成动态史莱姆材质与球体"))
                    Run(() => MonumentSlimeBuilder.Create(palette));
                EditorGUILayout.Space();
                using (new EditorGUI.DisabledScope(palette == null))
                {
                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("套用所选配色")) Run(() =>
                    {
                        Undo.RecordObject(palette, "Apply Monument Preset");
                        SetPreset(palette, preset);
                        EditorUtility.SetDirty(palette);
                        ApplyMaterials(palette);
                    });
                    if (GUILayout.Button("补建缺失材质")) Run(() => EnsureMaterials(palette));
                    EditorGUILayout.EndHorizontal();
                    if (palette != null && palette.surfaceShader != null &&
                        palette.surfaceShader.FindPropertyIndex("_Transparent") < 0)
                    {
                        EditorGUILayout.HelpBox("当前是旧 Shader 副本。升级会生成新副本，保留原 Shader 文件及同名材质属性，自定义 Shader 代码需手动合并。", MessageType.Warning);
                        if (GUILayout.Button("为当前五类材质生成并切换到新版 Shader")) Run(UpgradeSurface);
                    }

                    if (palette != null)
                    {
                        UnityEditor.Editor.CreateCachedEditor(palette, null, ref paletteEditor);
                        paletteEditor.serializedObject.Update();
                        SerializedProperty property = paletteEditor.serializedObject.GetIterator();
                        bool enterChildren = true;
                        while (property.NextVisible(enterChildren))
                        {
                            // PropertyField draws children itself; iterate only top-level fields.
                            enterChildren = false;
                            if (property.name == "m_Script" || property.name == "surfaceShader" ||
                                property.name == "compositeShader" || property.name == "materials" ||
                                property.name == "transparent" || property.name == "opacity")
                                continue;
                            EditorGUILayout.PropertyField(property, true);
                        }
                        paletteEditor.serializedObject.ApplyModifiedProperties();
                    }
                    if (GUILayout.Button("2. 同步调色到当前 Palette 的五类材质并保存")) Run(() =>
                    {
                        ApplyMaterials(palette);
                        AssetDatabase.SaveAssets();
                        SceneView.RepaintAll();
                    });

                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("选中模型赋材质", EditorStyles.boldLabel);
                    colorSlot = EditorGUILayout.Popup("配色色槽", colorSlot, Roles);
                    materialSlot = Mathf.Max(0, EditorGUILayout.IntField("目标材质槽（从 0 开始）", materialSlot));
                    includeChildren = EditorGUILayout.Toggle("包含子物体", includeChildren);
                    if (GUILayout.Button("3. 应用到选中 Renderer 的指定槽（可 Undo）")) Run(AssignSelected);

                    EditorGUILayout.Space();
                    targetCamera = (Camera)EditorGUILayout.ObjectField("目标相机", targetCamera, typeof(Camera), true);
                    using (new EditorGUI.DisabledScope(targetCamera == null))
                    {
                        if (GUILayout.Button("为目标相机添加 / 更新叠色效果（可 Undo）")) Run(ConfigureCamera);
                    }
                    EditorGUILayout.HelpBox("相机按钮会设为纯色背景和 Forward，保留投影与位置。示例使用独立正交相机。", MessageType.None);
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("可选：离线顶点 AO", EditorStyles.boldLabel);
                    aoRadius = Mathf.Max(0.01f, EditorGUILayout.FloatField("遮挡半径（世界单位）", aoRadius));
                    aoSamples = EditorGUILayout.IntSlider("每顶点射线数", aoSamples, 8, 128);
                    EditorGUILayout.HelpBox("以选中模型（及子物体）互相遮挡，生成新 Mesh，不改原 Mesh。需要 Read/Write 与足够顶点密度。完成后在材质启用 Use Vertex Color Alpha AO。", MessageType.None);
                    if (GUILayout.Button("烘焙选中静态网格的顶点 AO（可取消 / Undo）")) Run(() =>
                        MonumentVertexAOBaker.Bake(ValidateFolder(), includeChildren, aoRadius, aoSamples));
                    if (GUILayout.Button("4. 生成并保存独立示例场景（以 Additive 打开）")) Run(() =>
                    {
                        EnsureMaterials(palette);
                        MonumentDemoBuilder.Create(palette, ValidateFolder());
                    });
                }
                EditorGUILayout.Space();
                if (GUILayout.Button("打开 README"))
                {
                    string root = FindRoot();
                    var readme = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(root + "/README.md");
                    if (readme != null) AssetDatabase.OpenAsset(readme);
                }
                if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.Info);
            }
            EditorGUILayout.EndScrollView();
        }

        private void Run(Action action)
        {
            try { action(); status = "完成。生成资源已保存；场景内赋材质 / 相机修改支持 Undo。"; }
            catch (Exception exception)
            {
                status = exception.Message;
                Debug.LogException(exception);
            }
        }

        internal static string FindRoot()
        {
            string path = AssetDatabase.GetAssetPath(Shader.Find("MonumentRender/Surface"));
            if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("找不到原始 MonumentRender/Surface Shader，请确认完整导入了工具目录。");
            return Path.GetDirectoryName(Path.GetDirectoryName(path)).Replace('\\', '/');
        }

        private string ValidateFolder()
        {
            string folder = (outputFolder ?? "").Replace('\\', '/').Trim().TrimEnd('/');
            if (folder != "Assets" && !folder.StartsWith("Assets/", StringComparison.Ordinal))
                throw new InvalidOperationException("输出目录必须位于 Assets 内。");
            string[] segments = folder.Split('/');
            if (segments.Any(s => string.IsNullOrWhiteSpace(s) || s == "." || s == ".." ||
                s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
                throw new InvalidOperationException("输出路径包含无效字符或相对跳转。");
            string parent = "Assets";
            for (int i = 1; i < segments.Length; i++)
            {
                string next = parent + "/" + segments[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    string guid = AssetDatabase.CreateFolder(parent, segments[i]);
                    if (string.IsNullOrEmpty(guid)) throw new IOException("无法创建目录：" + next);
                }
                parent = next;
            }
            return folder;
        }

        private void CreateKit()
        {
            string root = FindRoot();
            string parent = ValidateFolder();
            string folder = AssetDatabase.GenerateUniqueAssetPath(parent + "/MonumentKit");
            string folderGuid = AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
            if (string.IsNullOrEmpty(folderGuid)) throw new IOException("无法创建材质包目录。");
            // A unique ShaderLab name avoids ambiguous Shader.Find results across generated kits.
            string shaderName = "MonumentRender/Generated/Surface_" + folderGuid;
            string shaderPath = folder + "/MonumentSurface.shader";
            string source = File.ReadAllText(root + "/Shaders/MonumentSurface.shader");
            if (!source.Contains("Shader \"MonumentRender/Surface\""))
                throw new InvalidOperationException("Shader 模板声明不匹配，未生成副本。");
            File.WriteAllText(shaderPath, source.Replace("Shader \"MonumentRender/Surface\"", "Shader \"" + shaderName + "\""));
            AssetDatabase.ImportAsset(shaderPath, ImportAssetOptions.ForceSynchronousImport);
            var generatedShader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
            if (generatedShader == null) throw new InvalidOperationException("Shader 资源导入失败，请查看 Console。");
            palette = CreateInstance<MonumentPalette>();
            SetPreset(palette, preset);
            if (useMainColorForNewKit) GenerateSeries(palette, MainColor, preset);
            palette.surfaceShader = generatedShader;
            palette.compositeShader = Shader.Find("Hidden/MonumentRender/Composite");
            AssetDatabase.CreateAsset(palette, folder + "/Palette.asset");
            EnsureMaterials(palette);
            Selection.activeObject = palette;
            EditorGUIUtility.PingObject(palette);
        }

        internal static void EnsureMaterials(MonumentPalette p)
        {
            string path = AssetDatabase.GetAssetPath(p);
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal))
                throw new InvalidOperationException("请先将 Palette 保存到 Assets 目录。");
            Undo.RecordObject(p, "Repair Monument Materials");
            if (p.surfaceShader == null) p.surfaceShader = Shader.Find("MonumentRender/Surface");
            if (p.compositeShader == null) p.compositeShader = Shader.Find("Hidden/MonumentRender/Composite");
            if (p.surfaceShader == null || p.compositeShader == null)
                throw new InvalidOperationException("缺少 Shader，请完整导入 MonumentRender 文件夹。");
            if (p.materials == null || p.materials.Length != Roles.Length)
                Array.Resize(ref p.materials, Roles.Length);
            string folder = Path.GetDirectoryName(path).Replace('\\', '/');
            for (int i = 0; i < Roles.Length; i++)
            {
                if (p.materials[i] != null) continue;
                var mat = new Material(p.surfaceShader) { name = Roles[i] };
                AssetDatabase.CreateAsset(mat, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + Roles[i] + ".mat"));
                p.materials[i] = mat;
            }
            EditorUtility.SetDirty(p);
            ApplyMaterials(p);
            AssetDatabase.SaveAssets();
        }

        internal static void ApplyMaterials(MonumentPalette p)
        {
            if (p.materials == null || p.materials.Length != Roles.Length || p.materials.Any(m => m == null))
                throw new InvalidOperationException("五类材质不完整，请点击“补建缺失材质”。");
            foreach (var m in p.materials)
                if (m.shader != p.surfaceShader)
                    throw new InvalidOperationException("材质 Shader 与 Palette 不匹配，请检查生成资源引用。");
            Undo.RecordObjects(p.materials, "Apply Monument Palette");
            for (int i = 0; i < Roles.Length; i++)
            {
                Material m = p.materials[i];
                if (m.HasProperty("_Transparent"))
                {
                    m.SetFloat("_Transparent", 0);
                    m.SetFloat("_Opacity", 1);
                    m.SetFloat("_SrcBlend", (float)BlendMode.One);
                    m.SetFloat("_DstBlend", (float)BlendMode.Zero);
                    m.SetFloat("_ZWrite", 1);
                    m.SetOverrideTag("RenderType", "Opaque");
                    m.renderQueue = (int)RenderQueue.Geometry;
                }
                m.SetColor("_Color", p.GetColor(i));
                m.SetColor("_TopTint", p.topTint);
                m.SetColor("_SideXTint", p.sideXTint);
                m.SetColor("_SideZTint", p.sideZTint);
                m.SetColor("_BottomTint", p.bottomTint);
                m.SetFloat("_FaceStrength", p.faceStrength);
                m.SetColor("_HeightTint", p.heightTint);
                m.SetFloat("_HeightBottom", p.heightBottom);
                m.SetFloat("_HeightTop", Mathf.Max(p.heightBottom + 0.001f, p.heightTop));
                m.SetFloat("_HeightStrength", p.heightStrength);
                if (m.HasProperty("_FaceGradientStrength"))
                {
                    m.SetColor("_FaceGradientTint", p.faceGradientTint);
                    m.SetFloat("_FaceGradientStrength", p.faceGradientStrength);
                    m.SetFloat("_FaceGradientAngle", p.faceGradientAngle);
                }
                m.SetColor("_OcclusionTint", p.occlusionTint);
                m.SetFloat("_AOStrength", p.occlusionStrength);
                m.SetFloat("_ShadowStrength", p.realtimeShadowStrength);
                EditorUtility.SetDirty(m);
            }
        }

        private void AssignSelected()
        {
            if (palette.materials == null || palette.materials.Length <= colorSlot || palette.materials[colorSlot] == null)
                throw new InvalidOperationException("请先生成材质。");
            var renderers = Selection.gameObjects.Where(go => !EditorUtility.IsPersistent(go))
                .SelectMany(go => includeChildren ? go.GetComponentsInChildren<Renderer>(true) : go.GetComponents<Renderer>())
                .Where(r => (r is MeshRenderer || r is SkinnedMeshRenderer) && r.sharedMaterials.Length > materialSlot)
                .Distinct().ToArray();
            if (renderers.Length == 0) throw new InvalidOperationException("请选择场景模型；目标材质槽必须存在。Prefab 资源不会直接修改。");
            Undo.RecordObjects(renderers, "Assign Monument Material");
            foreach (var renderer in renderers)
            {
                var materials = renderer.sharedMaterials;
                materials[materialSlot] = palette.materials[colorSlot];
                renderer.sharedMaterials = materials;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                EditorSceneManager.MarkSceneDirty(renderer.gameObject.scene);
            }
        }

        private void ConfigureCamera()
        {
            if (EditorUtility.IsPersistent(targetCamera)) throw new InvalidOperationException("请选择场景中的相机。");
            if (palette.compositeShader == null) throw new InvalidOperationException("请先补建资源以恢复叠色 Shader 引用。");
            Undo.RecordObject(targetCamera, "Configure Monument Camera");
            targetCamera.clearFlags = CameraClearFlags.SolidColor;
            targetCamera.backgroundColor = palette.background;
            targetCamera.renderingPath = RenderingPath.Forward;
            var effect = targetCamera.GetComponent<MonumentComposite>();
            if (effect == null) effect = Undo.AddComponent<MonumentComposite>(targetCamera.gameObject);
            Undo.RecordObject(effect, "Set Monument Composite");
            effect.palette = palette;
            effect.compositeShader = palette.compositeShader;
            PrefabUtility.RecordPrefabInstancePropertyModifications(effect);
            PrefabUtility.RecordPrefabInstancePropertyModifications(targetCamera);
            EditorSceneManager.MarkSceneDirty(targetCamera.gameObject.scene);
        }

        private Color MainColor => Color.HSVToRGB(mainHue / 360f, mainSaturation, mainValue);

        private void DrawColorSeries()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("主色 → 风格系列", EditorStyles.boldLabel);
            Rect bar = GUILayoutUtility.GetRect(1, 12, GUILayout.ExpandWidth(true));
            for (int i = 0; i < 72; i++)
                EditorGUI.DrawRect(new Rect(bar.x + bar.width * i / 72f, bar.y, bar.width / 72f + 1, bar.height),
                    Color.HSVToRGB(i / 72f, 0.75f, 0.95f));
            mainHue = EditorGUILayout.Slider("主色色相 H", mainHue, 0, 360);
            mainSaturation = EditorGUILayout.Slider("主色饱和度 S", mainSaturation, 0, 1);
            mainValue = EditorGUILayout.Slider("主色明度 V", mainValue, 0, 1);
            EditorGUI.BeginChangeCheck();
            Color chosen = EditorGUILayout.ColorField("主色 / HEX", MainColor);
            if (EditorGUI.EndChangeCheck())
            {
                Color.RGBToHSV(chosen, out float h, out mainSaturation, out mainValue);
                if (mainSaturation > 0.0001f) mainHue = h * 360;
            }
            // Preview never modifies the selected palette or its materials.
            var preview = CreateInstance<MonumentPalette>();
            try
            {
                GenerateSeries(preview, MainColor, preset);
                Rect swatches = GUILayoutUtility.GetRect(1, 38, GUILayout.ExpandWidth(true));
                for (int i = 0; i < Roles.Length; i++)
                {
                    Rect cell = new Rect(swatches.x + swatches.width * i / Roles.Length, swatches.y,
                        swatches.width / Roles.Length - 3, swatches.height);
                    EditorGUI.DrawRect(cell, preview.GetColor(i));
                    GUI.Label(cell, new GUIContent("", Roles[i] + " #" + ColorUtility.ToHtmlStringRGB(preview.GetColor(i))));
                }
            }
            finally { DestroyImmediate(preview); }
            EditorGUILayout.LabelField("建筑 / 强调 / 台基 / 水面 / 装饰", EditorStyles.miniLabel);
            useMainColorForNewKit = EditorGUILayout.Toggle("新建材质包使用此系列", useMainColorForNewKit);
            using (new EditorGUI.DisabledScope(palette == null))
            {
                if (GUILayout.Button("从当前建筑色取主色"))
                {
                    Color.RGBToHSV(palette.architecture, out float h, out mainSaturation, out mainValue);
                    mainHue = h * 360;
                }
                if (GUILayout.Button("生成系列并同步到当前 Palette（可 Undo）")) Run(() =>
                {
                    if (palette.materials == null || palette.materials.Length != Roles.Length ||
                        palette.materials.Any(m => m == null || m.shader != palette.surfaceShader))
                        throw new InvalidOperationException("请先补齐五类材质并确认 Shader 引用一致。");
                    Undo.IncrementCurrentGroup();
                    int group = Undo.GetCurrentGroup();
                    Undo.SetCurrentGroupName("Generate Monument Color Series");
                    Undo.RecordObject(palette, "Generate Monument Color Series");
                    GenerateSeries(palette, MainColor, preset);
                    EditorUtility.SetDirty(palette);
                    ApplyMaterials(palette);
                    Undo.CollapseUndoOperations(group);
                    AssetDatabase.SaveAssets();
                    SceneView.RepaintAll();
                });
            }
        }

        internal static void GenerateSeries(MonumentPalette target, Color main, int style)
        {
            var basis = CreateInstance<MonumentPalette>();
            try
            {
                SetPreset(basis, style);
                Color.RGBToHSV(basis.architecture, out float baseH, out float baseS, out float baseV);
                Color.RGBToHSV(main, out float h, out float s, out float v);
                Func<Color, Color> remap = color =>
                {
                    Color.RGBToHSV(color, out float ch, out float cs, out float cv);
                    return Color.HSVToRGB(Mathf.Repeat(ch + h - baseH, 1),
                        Mathf.Clamp01(cs * s / Mathf.Max(baseS, 0.001f)),
                        Mathf.Clamp01(cv * v / Mathf.Max(baseV, 0.001f)));
                };
                // Only palette colors change; spatial ranges, strengths, textures and references survive.
                target.architecture = main;
                target.accent = remap(basis.accent);
                target.foundation = remap(basis.foundation);
                target.water = remap(basis.water);
                target.ornament = remap(basis.ornament);
                target.background = remap(basis.background);
                target.overlayTop = remap(basis.overlayTop);
                target.overlayBottom = remap(basis.overlayBottom);
                // Tint multipliers keep preset brightness to avoid multiplying the main value twice.
                Func<Color, Color> tint = color =>
                {
                    Color.RGBToHSV(color, out float ch, out float cs, out float cv);
                    return Color.HSVToRGB(Mathf.Repeat(ch + h - baseH, 1),
                        Mathf.Clamp01(cs * s / Mathf.Max(baseS, 0.001f)), cv);
                };
                target.topTint = tint(basis.topTint);
                target.sideXTint = tint(basis.sideXTint);
                target.sideZTint = tint(basis.sideZTint);
                target.bottomTint = tint(basis.bottomTint);
                target.heightTint = tint(basis.heightTint);
                target.faceGradientTint = tint(basis.faceGradientTint);
                target.occlusionTint = tint(basis.occlusionTint);
                target.vignetteColor = remap(basis.vignetteColor);
            }
            finally { DestroyImmediate(basis); }
        }

        private void UpgradeSurface()
        {
            string palettePath = AssetDatabase.GetAssetPath(palette);
            if (!palettePath.StartsWith("Assets/", StringComparison.Ordinal))
                throw new InvalidOperationException("请先将 Palette 保存到 Assets 内。");
            if (palette.materials == null || palette.materials.Length != Roles.Length ||
                palette.materials.Any(m => m == null || m.shader != palette.surfaceShader))
                throw new InvalidOperationException("请先补齐材质，并确认五类材质使用当前 Palette 的 Shader。");
            string template = File.ReadAllText(FindRoot() + "/Shaders/MonumentSurface.shader");
            const string declaration = "Shader \"MonumentRender/Surface\"";
            if (!template.Contains(declaration)) throw new InvalidOperationException("Shader 模板声明不匹配。");
            string path = AssetDatabase.GenerateUniqueAssetPath(
                Path.GetDirectoryName(palettePath).Replace('\\', '/') + "/MonumentSurface_v1_2.shader");
            File.WriteAllText(path, template.Replace(declaration,
                "Shader \"MonumentRender/Generated/Surface_" + Guid.NewGuid().ToString("N") + "\""));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (shader == null) throw new InvalidOperationException("新版 Shader 导入失败，请检查 Console。");
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Upgrade Monument Shader");
            Undo.RecordObject(palette, "Upgrade Monument Shader");
            Undo.RecordObjects(palette.materials, "Upgrade Monument Shader");
            foreach (var material in palette.materials) material.shader = shader;
            palette.surfaceShader = shader;
            EditorUtility.SetDirty(palette);
            ApplyMaterials(palette);
            Undo.CollapseUndoOperations(group);
            AssetDatabase.SaveAssets();
        }

        private static Color Hex(string text)
        {
            ColorUtility.TryParseHtmlString("#" + text, out Color result);
            return result;
        }

        private static void SetPreset(MonumentPalette p, int index)
        {
            // Reset only visual fields; keep generated asset references and mesh-specific material data.
            p.faceStrength = 0.8f; p.heightBottom = 0; p.heightTop = 7;
            p.heightStrength = 0.18f; p.occlusionStrength = 0.7f;
            p.realtimeShadowStrength = 0.15f; p.saturation = 0.92f; p.exposure = 0;
            p.overlayStrength = 0.12f; p.vignetteStrength = 0.16f; p.vignetteSoftness = 0.65f;
            p.topTint = Color.white;
            p.faceGradientStrength = 0.08f;
            p.faceGradientAngle = 90;
            if (index == 1)
            {
                p.architecture = Hex("F4B78D"); p.accent = Hex("BB5271");
                p.foundation = Hex("847CA5"); p.water = Hex("6FADBB"); p.ornament = Hex("F4D18C");
                p.background = Hex("EFC0B3"); p.overlayTop = Hex("FFE0AA"); p.overlayBottom = Hex("946EAE");
                p.sideXTint = Hex("F0BCD0"); p.sideZTint = Hex("A599C6"); p.bottomTint = Hex("7E648C");
                p.heightTint = Hex("B49AC4"); p.occlusionTint = Hex("684D7E"); p.vignetteColor = Hex("624E7B");
            }
            else if (index == 2)
            {
                p.architecture = Hex("ACCCE0"); p.accent = Hex("D583A6");
                p.foundation = Hex("657EAE"); p.water = Hex("528FA9"); p.ornament = Hex("F6D99C");
                p.background = Hex("394866"); p.overlayTop = Hex("8EA6D5"); p.overlayBottom = Hex("444A7B");
                p.sideXTint = Hex("B1BEE2"); p.sideZTint = Hex("8591BD"); p.bottomTint = Hex("555981");
                p.heightTint = Hex("9299CA"); p.occlusionTint = Hex("44436E"); p.vignetteColor = Hex("272C4E");
            }
            else
            {
                p.architecture = Hex("F5D4B8"); p.accent = Hex("E66E75");
                p.foundation = Hex("75A6AD"); p.water = Hex("5CB3BD"); p.ornament = Hex("F7BA61");
                p.background = Hex("C2D9DB"); p.overlayTop = Hex("FFDBBD"); p.overlayBottom = Hex("78A3C7");
                p.sideXTint = Hex("E8D4E8"); p.sideZTint = Hex("A8B8D6"); p.bottomTint = Hex("7580A6");
                p.heightTint = Hex("A6B8D4"); p.occlusionTint = Hex("525C87"); p.vignetteColor = Hex("3B4769");
            }
            p.faceGradientTint = p.heightTint;
        }
    }
}
