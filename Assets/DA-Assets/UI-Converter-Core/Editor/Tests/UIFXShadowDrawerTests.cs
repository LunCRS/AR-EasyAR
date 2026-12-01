#if UNITY_EDITOR && UIFX_EXISTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DA_Assets.UCC.Drawers.CanvasDrawers;
using DA_Assets.UCC.Model;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace DA_Assets.UCC.Tests.Editor
{
    public sealed class UIFXShadowDrawerTests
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

        [TestCase(0f, -10f, 0f)]
        [TestCase(10f, 0f, 90f)]
        [TestCase(0f, 10f, 180f)]
        [TestCase(-10f, 0f, 270f)]
        public void ToUIFXAngle_MapsFigmaOffsetToClockwiseAngle(float x, float y, float expected)
        {
            MethodInfo method = typeof(ShadowDrawer).GetMethod(
                "ToUIFXAngle",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

            Assert.That(method, Is.Not.Null);

            float actual = (float)method.Invoke(null, new object[] { new Vector2(x, y) });

            Assert.That(actual, Is.EqualTo(expected).Within(0.001f));
        }

        [Test]
        public void Draw_CreatesAndUpdatesDropAndInnerShadowFilters()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.ShadowSettings, "ShadowComponent", "UIFX");
            Node node = CreateNode();

            DrawEffects(converter, node);
            DrawEffects(converter, node);

            Component[] filters = GetComponents(node.Data.GameObject, "ChocDino.UIFX.DropShadowFilter");
            Assert.That(filters, Has.Length.EqualTo(2));

            AssertProperty(filters[0], "Mode", "Default");
            AssertProperty(filters[0], "Angle", 90f);
            AssertProperty(filters[0], "Distance", 10f);
            AssertProperty(filters[0], "Blur", 6f);
            AssertProperty(filters[0], "Spread", 2f);
            AssertProperty(filters[0], "SourceAlpha", 1f);
            AssertProperty(filters[0], "Color", new Color(0f, 0f, 0f, 0.5f));

            AssertProperty(filters[1], "Mode", "Inset");
            AssertProperty(filters[1], "Angle", 180f);
            AssertProperty(filters[1], "Distance", 4f);
            AssertProperty(filters[1], "Blur", 3f);
            AssertProperty(filters[1], "Spread", 1f);
            AssertProperty(filters[1], "SourceAlpha", 1f);
            AssertProperty(filters[1], "Color", new Color(1f, 0f, 0f, 0.75f));
        }

        [Test]
        public void Draw_ReimportRemovesStaleShadowFilter()
        {
            TestConverter converter = CreateConverter();
            SetEnumSetting(converter.Settings.ShadowSettings, "ShadowComponent", "UIFX");
            Node node = CreateNode();

            DrawEffects(converter, node);
            node.Effects.RemoveAt(1);
            DrawEffects(converter, node);

            Component[] filters = GetComponents(node.Data.GameObject, "ChocDino.UIFX.DropShadowFilter");
            Assert.That(filters, Has.Length.EqualTo(1));
            AssertProperty(filters[0], "Mode", "Default");
        }

        private TestConverter CreateConverter()
        {
            GameObject gameObject = new GameObject(nameof(UIFXShadowDrawerTests));
            createdObjects.Add(gameObject);
            TestConverter converter = gameObject.AddComponent<TestConverter>();
            converter.InitServices();
            converter.Settings.MainSettings.UIFramework = UIFramework.UGUI;
            converter.Settings.ImageSpritesSettings.ImageComponent = ImageComponent.UnityImage;
            return converter;
        }

        private Node CreateNode()
        {
            GameObject target = new GameObject("UIFX Shadow Target", typeof(RectTransform), typeof(Image));
            createdObjects.Add(target);

            return new Node
            {
                Id = "1:1",
                Name = "Shadow",
                Type = NodeType.RECTANGLE,
                Size = new Vector2(100f, 50f),
                Effects = new List<Effect>
                {
                    new Effect
                    {
                        Type = EffectType.DROP_SHADOW,
                        Visible = true,
                        Offset = new Vector2(10f, 0f),
                        Radius = 6f,
                        Spread = 2f,
                        Color = new Color(0f, 0f, 0f, 0.5f)
                    },
                    new Effect
                    {
                        Type = EffectType.INNER_SHADOW,
                        Visible = true,
                        Offset = new Vector2(0f, 4f),
                        Radius = 3f,
                        Spread = 1f,
                        Color = new Color(1f, 0f, 0f, 0.75f)
                    }
                },
                Data = new SyncData
                {
                    Id = "1:1",
                    GameObject = target,
                    Tags = new List<FcuTag> { FcuTag.Image },
                    FcuImageType = FcuImageType.Drawable,
                    Graphic = new FGraphic()
                }
            };
        }

        private static void DrawEffects(TestConverter converter, Node node)
        {
            FieldInfo field = converter.CanvasDrawer.GetType().GetField("UIFXEffectsDrawer");
            Assert.That(field, Is.Not.Null);
            object drawer = field.GetValue(converter.CanvasDrawer);
            Assert.That(drawer, Is.Not.Null);
            MethodInfo method = drawer.GetType().GetMethod("Draw");
            Assert.That(method, Is.Not.Null);
            method.Invoke(drawer, new object[] { node });
        }

        private static void SetEnumSetting(object settings, string propertyName, string value)
        {
            PropertyInfo property = settings.GetType().GetProperty(propertyName);
            Assert.That(property, Is.Not.Null);
            property.SetValue(settings, Enum.Parse(property.PropertyType, value));
        }

        private static Component[] GetComponents(GameObject target, string typeName)
        {
            return target.GetComponents<Component>()
                .Where(x => x != null && x.GetType().FullName == typeName)
                .ToArray();
        }

        private static void AssertProperty(Component component, string propertyName, object expected)
        {
            PropertyInfo property = component.GetType().GetProperty(propertyName);
            Assert.That(property, Is.Not.Null);
            object actual = property.GetValue(component);

            if (expected is Color expectedColor)
            {
                Color actualColor = (Color)actual;
                Assert.That(actualColor.r, Is.EqualTo(expectedColor.r).Within(0.001f));
                Assert.That(actualColor.g, Is.EqualTo(expectedColor.g).Within(0.001f));
                Assert.That(actualColor.b, Is.EqualTo(expectedColor.b).Within(0.001f));
                Assert.That(actualColor.a, Is.EqualTo(expectedColor.a).Within(0.001f));
                return;
            }

            if (expected is float expectedFloat)
            {
                Assert.That((float)actual, Is.EqualTo(expectedFloat).Within(0.001f));
                return;
            }

            Assert.That(actual.ToString(), Is.EqualTo(expected.ToString()));
        }
    }
}
#endif
