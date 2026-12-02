#if UNITY_EDITOR && UIFX_EXISTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using DA_Assets.UCC.Extensions;
using DA_Assets.UCC.Model;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace DA_Assets.UCC.Tests.Editor
{
    public sealed class UIFXEffectsDrawerTests
    {
        private readonly List<GameObject> createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject item in createdObjects)
            {
                UnityEngine.Object.DestroyImmediate(item);
            }

            createdObjects.Clear();
        }

        [Test]
        public void Draw_CreatesGradientOutlineAndLayerBlurWithoutDuplicates()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.EffectSettings, "BlurComponent", "UIFX");
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            Node node = CreateDrawableNode();

            DrawEffects(converter, node);
            DrawEffects(converter, node);

            Component gradient = GetSingle(node.Data.GameObject, "ChocDino.UIFX.FillGradientFilter");
            Component outline = GetSingle(node.Data.GameObject, "ChocDino.UIFX.OutlineFilter");
            Component blur = GetSingle(node.Data.GameObject, "ChocDino.UIFX.BlurFilter");

            AssertProperty(gradient, "Shape", "Linear");
            AssertProperty(gradient, "LinearAngle", 90f);
            AssertProperty(gradient, "BlendMode", "Replace");
            Gradient unityGradient = (Gradient)GetProperty(gradient, "Gradient");
            Assert.That(unityGradient.colorKeys[0].color, Is.EqualTo(Color.red));
            Assert.That(unityGradient.colorKeys[^1].color, Is.EqualTo(Color.blue));

            AssertProperty(outline, "Direction", "Both");
            AssertProperty(outline, "Size", 2f);
            AssertProperty(outline, "FillMode", "Color");
            AssertProperty(outline, "Color", Color.green);
            AssertProperty(blur, "Algorithm", "Gaussian");
            AssertProperty(blur, "Downsample", "Auto");
            AssertProperty(blur, "Blur", 8f);
            AssertProperty(blur, "Strength", 1f);
        }

        [Test]
        public void Draw_RawImageCreatesVisualFilters()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            converter.Settings.ImageSpritesSettings.ImageComponent = ImageComponent.RawImage;
            Node node = CreateDrawableNode(
                includeBackgroundBlur: false,
                graphicType: typeof(RawImage));

            DrawEffects(converter, node);

            GetSingle(node.Data.GameObject, "ChocDino.UIFX.FillGradientFilter");
            GetSingle(node.Data.GameObject, "ChocDino.UIFX.OutlineFilter");
        }

#if VECTOR_GRAPHICS_EXISTS
        [Test]
        public void Draw_SvgImageCreatesVisualFilters()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            converter.Settings.ImageSpritesSettings.ImageComponent = ImageComponent.SvgImage;
            Type svgImageType = Type.GetType("Unity.VectorGraphics.SVGImage, Unity.VectorGraphics");
            Assert.That(svgImageType, Is.Not.Null);
            Node node = CreateDrawableNode(
                includeBackgroundBlur: false,
                graphicType: svgImageType);

            DrawEffects(converter, node);

            GetSingle(node.Data.GameObject, "ChocDino.UIFX.FillGradientFilter");
            GetSingle(node.Data.GameObject, "ChocDino.UIFX.OutlineFilter");
        }
#endif

        [Test]
        public async Task SetImageTypes_SupportedUIFXVisualsRemainDrawable()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.EffectSettings, "BlurComponent", "UIFX");
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            Node node = CreateDrawableNode(includeBackgroundBlur: false);

            await converter.ImageTypeSetter.SetImageTypes(new List<Node> { node }, CancellationToken.None);

            Assert.That(node.Data.FcuImageType, Is.EqualTo(FcuImageType.Drawable));
        }

        [Test]
        public async Task SetImageTypes_BackgroundBlurRemainsDownloadable()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.EffectSettings, "BlurComponent", "UIFX");
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            Node node = CreateDrawableNode();

            await converter.ImageTypeSetter.SetImageTypes(new List<Node> { node }, CancellationToken.None);

            Assert.That(node.Data.FcuImageType, Is.EqualTo(FcuImageType.Downloadable));
        }

        [Test]
        public async Task SetImageTypes_GradientWithMoreThanEightStopsRemainsDownloadable()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            Paint gradient = CreateGradient();
            gradient.GradientStops = Enumerable.Range(0, 9)
                .Select(index => new GradientStop
                {
                    Position = index / 8f,
                    Color = Color.Lerp(Color.red, Color.blue, index / 8f)
                })
                .ToList();
            Node node = CreateDrawableNode(includeBackgroundBlur: false, fillGradient: gradient);
            node.Effects = new List<Effect>();

            await converter.ImageTypeSetter.SetImageTypes(new List<Node> { node }, CancellationToken.None);

            Assert.That(node.Data.FcuImageType, Is.EqualTo(FcuImageType.Downloadable));
        }

        [TestCase(PaintType.GRADIENT_RADIAL)]
        [TestCase(PaintType.GRADIENT_ANGULAR)]
        [TestCase(PaintType.GRADIENT_DIAMOND)]
        public async Task SetImageTypes_UnsupportedGradientRemainsDownloadable(PaintType type)
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            Paint gradient = CreateGradient();
            gradient.Type = type;
            Node node = CreateDrawableNode(includeBackgroundBlur: false, fillGradient: gradient);
            node.Effects = new List<Effect>();

            await converter.ImageTypeSetter.SetImageTypes(new List<Node> { node }, CancellationToken.None);

            Assert.That(node.Data.FcuImageType, Is.EqualTo(FcuImageType.Downloadable));
        }

        [Test]
        public async Task SetImageTypes_IndividualStrokeWeightsRemainDownloadable()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            Node node = CreateDrawableNode(includeBackgroundBlur: false);
            node.Effects = new List<Effect>();
            node.IndividualStrokeWeights = new IndividualStrokeWeights
            {
                Top = 1f,
                Right = 2f,
                Bottom = 3f,
                Left = 4f
            };

            await converter.ImageTypeSetter.SetImageTypes(new List<Node> { node }, CancellationToken.None);

            Assert.That(node.Data.FcuImageType, Is.EqualTo(FcuImageType.Downloadable));
        }

#if VECTOR_GRAPHICS_EXISTS
        [Test]
        public void CanDrawVisualEffectsWithUIFX_AllowsSvgImage()
        {
            TestConverter converter = CreateConverter();
            object effectSettings = converter.Settings.GetType().GetField("EffectSettings")?.GetValue(converter.Settings);
            Assert.That(effectSettings, Is.Not.Null);
            SetEnumSetting(effectSettings, "VisualEffectComponent", "UIFX");
            converter.Settings.ImageSpritesSettings.ImageComponent = ImageComponent.SvgImage;
            Node node = CreateDrawableNode(includeBackgroundBlur: false);
            node.Effects = new List<Effect>();

            bool result = converter.GraphicHelpers.CanDrawVisualEffectsWithUIFX(node, node.Data.Graphic);

            Assert.That(result, Is.True);
        }
#endif

        [Test]
        public async Task SetTags_UIFXTagsShadowAndLayerBlurButNotBackgroundBlur()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.ShadowSettings, "ShadowComponent", "UIFX");
            SetEnumSetting(converter.Settings.EffectSettings, "BlurComponent", "UIFX");
            Node layerNode = CreateRawNode("Layer", EffectType.LAYER_BLUR);
            layerNode.Effects.Add(CreateEffect(EffectType.DROP_SHADOW, 4f));
            Node backgroundNode = CreateRawNode("Background", EffectType.BACKGROUND_BLUR);
            Node page = CreatePage(layerNode, backgroundNode);

            await converter.TagSetter.SetTags(page, CancellationToken.None);

            Assert.That(page.Children[0].ContainsTag(FcuTag.Shadow), Is.True);
            Assert.That(page.Children[0].ContainsTag(FcuTag.Blur), Is.True);
            Assert.That(page.Children[1].ContainsTag(FcuTag.Blur), Is.False);
        }

        [Test]
        public async Task SetTags_UIFXLayerBlurWithVisibleChildrenRemainsBaked()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.EffectSettings, "BlurComponent", "UIFX");
            Node node = CreateRawNode("Parent", EffectType.LAYER_BLUR);
            node.Children.Add(CreateRawNode("Child", EffectType.DROP_SHADOW));
            Node page = CreatePage(node);

            await converter.TagSetter.SetTags(page, CancellationToken.None);

            Assert.That(page.Children[0].ContainsTag(FcuTag.Blur), Is.False);
        }

        [Test]
        public async Task SetTags_InvisibleUIFXEffectsDoNotAddEffectTags()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.ShadowSettings, "ShadowComponent", "UIFX");
            SetEnumSetting(converter.Settings.EffectSettings, "BlurComponent", "UIFX");
            Node node = CreateRawNode("Invisible", EffectType.LAYER_BLUR);
            Effect blur = node.Effects[0];
            blur.Visible = false;
            node.Effects[0] = blur;
            Effect shadow = CreateEffect(EffectType.DROP_SHADOW, 4f);
            shadow.Visible = false;
            node.Effects.Add(shadow);
            Node page = CreatePage(node);

            await converter.TagSetter.SetTags(page, CancellationToken.None);

            Assert.That(page.Children[0].ContainsTag(FcuTag.Shadow), Is.False);
            Assert.That(page.Children[0].ContainsTag(FcuTag.Blur), Is.False);
        }

        [Test]
        public void LayerBlurReason_HasDescription()
        {
            Assert.That(
                ReasonKey.PerTag_HasLayerBlur.GetDescription(),
                Does.Contain("layer blur").IgnoreCase);
        }

#if LETAI_TRUESHADOW
        [Test]
        public async Task SetImageTypes_UIFXVisualEffectsCombineWithTrueShadow()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.ShadowSettings, "ShadowComponent", "TrueShadow");
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            Node node = CreateDrawableNode(includeBackgroundBlur: false);
            node.Effects = new List<Effect> { CreateEffect(EffectType.DROP_SHADOW, 4f) };
            node.Data.Tags = new List<FcuTag> { FcuTag.Image };
            Node page = CreatePage(node);

            await converter.TagSetter.SetTags(page, CancellationToken.None);
            await converter.ImageTypeSetter.SetImageTypes(page.Children, CancellationToken.None);

            Assert.That(page.Children[0].ContainsTag(FcuTag.Shadow), Is.True);
            Assert.That(page.Children[0].Data.FcuImageType, Is.EqualTo(FcuImageType.Drawable));
        }
#endif

        [Test]
        public void Draw_AppliesPaintAndEffectOpacity()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.ShadowSettings, "ShadowComponent", "UIFX");
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            Paint gradient = CreateGradient(0.5f, 0.8f);
            Node node = CreateDrawableNode(includeBackgroundBlur: false, fillGradient: gradient);
            node.Effects = new List<Effect>
            {
                new Effect
                {
                    Type = EffectType.DROP_SHADOW,
                    Visible = true,
                    Color = new Color(0f, 0f, 0f, 0.5f),
                    Opacity = 0.5f
                }
            };

            DrawEffects(converter, node);

            Component gradientFilter = GetSingle(node.Data.GameObject, "ChocDino.UIFX.FillGradientFilter");
            Gradient unityGradient = (Gradient)GetProperty(gradientFilter, "Gradient");
            Assert.That(unityGradient.alphaKeys[0].alpha, Is.EqualTo(0.4f).Within(0.001f));

            Component shadowFilter = GetSingle(node.Data.GameObject, "ChocDino.UIFX.DropShadowFilter");
            AssertProperty(shadowFilter, "Color", new Color(0f, 0f, 0f, 0.25f));
        }

        [Test]
        public void Draw_SwitchingToDefaultRemovesManagedFilters()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.ShadowSettings, "ShadowComponent", "UIFX");
            SetEnumSetting(converter.Settings.EffectSettings, "BlurComponent", "UIFX");
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            Node node = CreateDrawableNode(includeBackgroundBlur: false);
            node.Effects.Add(CreateEffect(EffectType.DROP_SHADOW, 4f));

            DrawEffects(converter, node);
            SetEnumSetting(converter.Settings.ShadowSettings, "ShadowComponent", "Baked");
            SetEnumSetting(converter.Settings.EffectSettings, "BlurComponent", "Baked");
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "Default");
            DrawEffects(converter, node);

            Assert.That(GetComponents(node.Data.GameObject, "ChocDino.UIFX.FillGradientFilter"), Is.Empty);
            Assert.That(GetComponents(node.Data.GameObject, "ChocDino.UIFX.OutlineFilter"), Is.Empty);
            Assert.That(GetComponents(node.Data.GameObject, "ChocDino.UIFX.BlurFilter"), Is.Empty);
            Assert.That(GetComponents(node.Data.GameObject, "ChocDino.UIFX.DropShadowFilter"), Is.Empty);
        }

        [Test]
        public void Draw_ReimportResetsManagedOutlineState()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            Node node = CreateDrawableNode(includeBackgroundBlur: false);
            Component outline = node.Data.GameObject.AddComponent(
                Type.GetType("ChocDino.UIFX.OutlineFilter, ChocDino.UIFX"));
            SetProperty(outline, "Color", Color.clear);
            SetProperty(outline, "DistanceShape", "Diamond");
            SetProperty(outline, "Strength", 0f);
            Paint stroke = CreateGradient();
            FGraphic graphic = node.Data.Graphic;
            graphic.Stroke = new FStroke
            {
                Align = StrokeAlign.CENTER,
                Weight = 4f,
                HasGradient = true,
                GradientPaint = stroke
            };
            node.Data.Graphic = graphic;

            DrawEffects(converter, node);

            AssertProperty(outline, "FillMode", "Gradient");
            AssertProperty(outline, "Color", Color.white);
            AssertProperty(outline, "DistanceShape", "Circle");
            AssertProperty(outline, "Strength", 1f);
        }

        [Test]
        public void SetStyle_UnityTextGradientUsesWhiteUIFXSource()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            converter.Settings.TextFontsSettings.TextComponent = TextComponent.UnityEngine_UI_Text;
            GameObject target = new GameObject("UIFX Unity Text Target", typeof(RectTransform), typeof(Text));
            createdObjects.Add(target);
            Text text = target.GetComponent<Text>();
            Node node = CreateTextNode(target, CreateGradient());

            InvokeUnityTextSetStyle(converter, text, node);

            Assert.That(text.color, Is.EqualTo(Color.white));
        }

        [Test]
        public void Draw_UnityTextCreatesVisualFilters()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            converter.Settings.TextFontsSettings.TextComponent = TextComponent.UnityEngine_UI_Text;
            GameObject target = new GameObject(
                "UIFX Unity Text Filter Target",
                typeof(RectTransform),
                typeof(Text));
            createdObjects.Add(target);
            Node node = CreateTextNode(target, CreateGradient());
            node.Data.FcuImageType = FcuImageType.Drawable;

            DrawEffects(converter, node);

            GetSingle(target, "ChocDino.UIFX.FillGradientFilter");
        }

#if UIFX_TMP_EXISTS && TextMeshPro
        [Test]
        public void Draw_TextMeshProConnectsFiltersToFilterStack()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.ShadowSettings, "ShadowComponent", "UIFX");
            SetEnumSetting(converter.Settings.EffectSettings, "BlurComponent", "UIFX");
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            converter.Settings.TextFontsSettings.TextComponent = TextComponent.TextMeshPro;
            Paint gradient = CreateGradient();
            Paint stroke = new Paint
            {
                Type = PaintType.SOLID,
                Visible = true,
                Opacity = 1f,
                Color = Color.green
            };
            Type textType = Type.GetType("TMPro.TextMeshProUGUI, Unity.TextMeshPro");
            Assert.That(textType, Is.Not.Null);
            GameObject target = new GameObject("UIFX TMP Target", typeof(RectTransform));
            createdObjects.Add(target);
            target.AddComponent(textType);
            Node node = new Node
            {
                Id = "2:tmp",
                Type = NodeType.TEXT,
                StrokeAlign = StrokeAlign.CENTER,
                StrokeWeight = 4f,
                Effects = new List<Effect>
                {
                    CreateEffect(EffectType.DROP_SHADOW, 4f),
                    CreateEffect(EffectType.LAYER_BLUR, 6f)
                },
                Data = new SyncData
                {
                    Id = "2:tmp",
                    GameObject = target,
                    Tags = new List<FcuTag> { FcuTag.Text },
                    FcuImageType = FcuImageType.Drawable,
                    Graphic = new FGraphic
                    {
                        HasFill = true,
                        HasStroke = true,
                        Fill = new FFill { HasGradient = true, GradientPaint = gradient },
                        Stroke = new FStroke
                        {
                            Align = StrokeAlign.CENTER,
                            Weight = 4f,
                            HasSolid = true,
                            SolidPaint = stroke
                        }
                    }
                }
            };

            DrawEffects(converter, node);

            Component stack = GetSingle(target, "ChocDino.UIFX.FilterStackTextMeshPro");
            System.Collections.IList filters = (System.Collections.IList)GetProperty(stack, "Filters");
            Assert.That(filters.Count, Is.EqualTo(4));
            Assert.That(filters[0].GetType().FullName, Is.EqualTo("ChocDino.UIFX.FillGradientFilter"));
            Assert.That(filters[1].GetType().FullName, Is.EqualTo("ChocDino.UIFX.OutlineFilter"));
            Assert.That(filters[2].GetType().FullName, Is.EqualTo("ChocDino.UIFX.DropShadowFilter"));
            Assert.That(filters[3].GetType().FullName, Is.EqualTo("ChocDino.UIFX.BlurFilter"));
        }

        [Test]
        public void SetColor_RadialTextGradientKeepsTextMeshProFallback()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.EffectSettings, "VisualEffectComponent", "UIFX");
            converter.Settings.TextFontsSettings.TextComponent = TextComponent.TextMeshPro;
            Paint gradient = CreateGradient();
            gradient.Type = PaintType.GRADIENT_RADIAL;
            Type textType = Type.GetType("TMPro.TextMeshProUGUI, Unity.TextMeshPro");
            Assert.That(textType, Is.Not.Null);
            GameObject target = new GameObject("UIFX TMP Radial Target", typeof(RectTransform));
            createdObjects.Add(target);
            Component text = target.AddComponent(textType);
            Node node = CreateTextNode(target, gradient);

            InvokeTextMeshSetColor(converter, text, node);
            DrawEffects(converter, node);

            Assert.That((Color)GetProperty(text, "color"), Is.EqualTo(Color.red));
            Assert.That(GetComponents(target, "ChocDino.UIFX.FillGradientFilter"), Is.Empty);
        }
#endif

        private TestConverter CreateConverter()
        {
            GameObject gameObject = new GameObject(nameof(UIFXEffectsDrawerTests));
            createdObjects.Add(gameObject);
            TestConverter converter = gameObject.AddComponent<TestConverter>();
            converter.InitServices();
            converter.Settings.MainSettings.UIFramework = UIFramework.UGUI;
            converter.Settings.ImageSpritesSettings.ImageComponent = ImageComponent.UnityImage;
            converter.Settings.ImageSpritesSettings.ImageFormat = ImageFormat.PNG;
            return converter;
        }

        private Node CreateDrawableNode(
            bool includeBackgroundBlur = true,
            Paint? fillGradient = null,
            Type graphicType = null)
        {
            Paint gradient = fillGradient ?? CreateGradient();
            Paint stroke = new Paint
            {
                Type = PaintType.SOLID,
                Visible = true,
                Opacity = 1f,
                Color = Color.green
            };
            GameObject target = new GameObject(
                "UIFX Effects Target",
                typeof(RectTransform),
                graphicType ?? typeof(Image));
            createdObjects.Add(target);

            return new Node
            {
                Id = "2:1",
                Name = "Effects",
                Type = NodeType.RECTANGLE,
                Size = new Vector2(120f, 80f),
                StrokeAlign = StrokeAlign.CENTER,
                StrokeWeight = 4f,
                Fills = new List<Paint> { gradient },
                Strokes = new List<Paint> { stroke },
                Effects = includeBackgroundBlur
                    ? new List<Effect>
                    {
                        CreateEffect(EffectType.LAYER_BLUR, 8f),
                        CreateEffect(EffectType.BACKGROUND_BLUR, 20f)
                    }
                    : new List<Effect>
                    {
                        CreateEffect(EffectType.LAYER_BLUR, 8f)
                    },
                Data = new SyncData
                {
                    Id = "2:1",
                    GameObject = target,
                    Tags = new List<FcuTag> { FcuTag.Image, FcuTag.Blur },
                    FcuImageType = FcuImageType.Drawable,
                    Graphic = new FGraphic
                    {
                        HasFill = true,
                        HasStroke = true,
                        FillAlpha1 = true,
                        Fill = new FFill { HasGradient = true, GradientPaint = gradient },
                        Stroke = new FStroke
                        {
                            Align = StrokeAlign.CENTER,
                            Weight = 4f,
                            HasSolid = true,
                            SolidPaint = stroke
                        }
                    }
                }
            };
        }

        private static Node CreateRawNode(string name, EffectType effectType)
        {
            return new Node
            {
                Id = name,
                Name = name,
                Type = NodeType.RECTANGLE,
                Size = new Vector2(100f, 100f),
                Visible = true,
                Fills = new List<Paint>
                {
                    new Paint { Type = PaintType.SOLID, Visible = true, Opacity = 1f, Color = Color.white }
                },
                Strokes = new List<Paint>(),
                Effects = new List<Effect> { CreateEffect(effectType, 8f) },
                Children = new List<Node>()
            };
        }

        private static Node CreatePage(params Node[] children)
        {
            return new Node
            {
                Id = "0:1",
                Name = "Page",
                Type = NodeType.CANVAS,
                Visible = true,
                Children = children.ToList(),
                Data = new SyncData
                {
                    Id = "0:1",
                    Tags = new List<FcuTag> { FcuTag.Page },
                    Hierarchy = new List<FcuHierarchy>()
                }
            };
        }

        private static Paint CreateGradient(float opacity = 1f, float stopAlpha = 1f)
        {
            return new Paint
            {
                Type = PaintType.GRADIENT_LINEAR,
                Visible = true,
                Opacity = opacity,
                GradientHandlePositions = new List<Vector2>
                {
                    new Vector2(0f, 0.5f),
                    new Vector2(1f, 0.5f),
                    new Vector2(0f, 1f)
                },
                GradientStops = new List<GradientStop>
                {
                    new GradientStop { Position = 0f, Color = new Color(1f, 0f, 0f, stopAlpha) },
                    new GradientStop { Position = 1f, Color = Color.blue }
                }
            };
        }

        private static Node CreateTextNode(GameObject target, Paint gradient)
        {
            return new Node
            {
                Id = "2:text",
                Type = NodeType.TEXT,
                Characters = "Text",
                Data = new SyncData
                {
                    Id = "2:text",
                    GameObject = target,
                    Tags = new List<FcuTag> { FcuTag.Text },
                    Graphic = new FGraphic
                    {
                        HasFill = true,
                        Fill = new FFill { HasGradient = true, GradientPaint = gradient }
                    }
                }
            };
        }

        private static Effect CreateEffect(EffectType type, float radius)
        {
            return new Effect { Type = type, Visible = true, Radius = radius, Color = Color.black };
        }

        private static void DrawEffects(TestConverter converter, Node node)
        {
            FieldInfo field = converter.CanvasDrawer.GetType().GetField("UIFXEffectsDrawer");
            Assert.That(field, Is.Not.Null);
            object drawer = field.GetValue(converter.CanvasDrawer);
            MethodInfo method = drawer?.GetType().GetMethod("Draw");
            Assert.That(method, Is.Not.Null);
            method.Invoke(drawer, new object[] { node });
        }

        private static void SetEnumSetting(object settings, string propertyName, string value)
        {
            PropertyInfo property = settings.GetType().GetProperty(propertyName);
            Assert.That(property, Is.Not.Null);
            property.SetValue(settings, Enum.Parse(property.PropertyType, value));
        }

        private static Component GetSingle(GameObject target, string typeName)
        {
            Component[] components = GetComponents(target, typeName);
            Assert.That(components, Has.Length.EqualTo(1));
            return components[0];
        }

        private static Component[] GetComponents(GameObject target, string typeName)
        {
            return target.GetComponents<Component>()
                .Where(x => x != null && x.GetType().FullName == typeName)
                .ToArray();
        }

        private static object GetProperty(Component component, string propertyName)
        {
            PropertyInfo property = component.GetType().GetProperty(propertyName);
            Assert.That(property, Is.Not.Null);
            return property.GetValue(component);
        }

        private static void AssertProperty(Component component, string propertyName, object expected)
        {
            object actual = GetProperty(component, propertyName);
            if (expected is float expectedFloat)
                Assert.That((float)actual, Is.EqualTo(expectedFloat).Within(0.001f));
            else if (expected is string expectedString)
                Assert.That(actual.ToString(), Is.EqualTo(expectedString));
            else
                Assert.That(actual, Is.EqualTo(expected));
        }

        private static void SetProperty(Component component, string propertyName, object value)
        {
            PropertyInfo property = component.GetType().GetProperty(propertyName);
            Assert.That(property, Is.Not.Null);
            object converted = property.PropertyType.IsEnum
                ? Enum.Parse(property.PropertyType, value.ToString())
                : value;
            property.SetValue(component, converted);
        }

        private static void InvokeUnityTextSetStyle(TestConverter converter, Text text, Node node)
        {
            object drawer = converter.CanvasDrawer.TextDrawer.UnityTextDrawer;
            MethodInfo method = drawer.GetType().GetMethod(
                "SetStyle",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            method.Invoke(drawer, new object[] { text, node });
        }

        private static void InvokeTextMeshSetColor(TestConverter converter, Component text, Node node)
        {
            object drawer = converter.CanvasDrawer.TextDrawer.TextMeshDrawer;
            MethodInfo method = drawer.GetType().GetMethod(
                "SetColor",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            method.Invoke(drawer, new object[] { text, node });
        }
    }
}
#endif
