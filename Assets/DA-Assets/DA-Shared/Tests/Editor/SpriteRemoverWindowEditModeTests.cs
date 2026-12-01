using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DA_Assets.DAI;
using DA_Assets.Tools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace DA_Assets.Shared.Tests.Editor
{
    public sealed class SpriteRemoverWindowEditModeTests
    {
        private const string TempRoot = "Assets/__DA_SpriteRemoverWindowTests";
        private const string UitkAssetPath =
            "Assets/DA-Assets/DA-Shared/Editor/Resources/DAInspectorUITK.asset";

        private SpriteRemoverWindow _window;

        [SetUp]
        public void SetUp()
        {
            if (!AssetDatabase.IsValidFolder(TempRoot))
                AssetDatabase.CreateFolder("Assets", "__DA_SpriteRemoverWindowTests");
        }

        [TearDown]
        public void TearDown()
        {
            if (_window != null)
                Object.DestroyImmediate(_window);

            AssetDatabase.DeleteAsset(TempRoot);
        }

        [Test]
        public void CreateGUI_BuildsDaInspectorShellWithHiddenHelpPanel()
        {
            _window = CreateWindowWithUi();
            _window.CreateGUI();

            VisualElement root =
                _window.rootVisualElement.Q<VisualElement>("sprite-remover-root");
            VisualElement helpPanel =
                _window.rootVisualElement.Q<VisualElement>("sprite-remover-help-panel");
            Button helpButton =
                _window.rootVisualElement.Q<Button>("sprite-remover-help-button");
            Button scanButton =
                _window.rootVisualElement.Q<Button>("sprite-remover-scan-button");
            Button moveButton =
                _window.rootVisualElement.Q<Button>("sprite-remover-move-button");
            VisualElement stats =
                _window.rootVisualElement.Q<VisualElement>("sprite-remover-stats");

            Assert.That(root, Is.Not.Null);
            Assert.That(helpPanel, Is.Not.Null);
            Assert.That(helpPanel.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(helpButton, Is.TypeOf<RoundButton>());
            Assert.That(scanButton, Is.TypeOf<CustomButton>());
            Assert.That(moveButton, Is.TypeOf<CustomButton>());
            Assert.That(stats, Is.Not.Null);
        }

        [Test]
        public void HelpButton_TogglesInstructionPanel()
        {
            _window = CreateWindowWithUi();
            _window.CreateGUI();

            VisualElement helpPanel =
                _window.rootVisualElement.Q<VisualElement>("sprite-remover-help-panel");
            AnimatedButton helpButton =
                _window.rootVisualElement.Q<AnimatedButton>("sprite-remover-help-button");

            Assert.That(helpPanel.style.display.value, Is.EqualTo(DisplayStyle.None));

            helpButton.onClick.Invoke();
            Assert.That(helpPanel.style.display.value, Is.EqualTo(DisplayStyle.Flex));

            helpButton.onClick.Invoke();
            Assert.That(helpPanel.style.display.value, Is.EqualTo(DisplayStyle.None));
        }

        [Test]
        public void CreateGUI_WithoutUitk_ShowsNamedError()
        {
            _window = ScriptableObject.CreateInstance<SpriteRemoverWindow>();
            SerializedObject serializedWindow = new SerializedObject(_window);
            SerializedProperty uitkProperty = serializedWindow.FindProperty("_uitk");
            uitkProperty.objectReferenceValue = null;
            serializedWindow.ApplyModifiedPropertiesWithoutUndo();

            _window.CreateGUI();

            Label error =
                _window.rootVisualElement.Q<Label>("sprite-remover-missing-uitk");
            Assert.That(error, Is.Not.Null);
            Assert.That(error.text, Does.Contain("DAInspectorUITK"));
        }

        [Test]
        public void ScriptDefaultReference_AssignsDaInspectorUitk()
        {
            MonoImporter importer = AssetImporter.GetAtPath(
                "Assets/DA-Assets/DA-Shared/Editor/Scripts/Tools/SpriteRemoverWindow.cs")
                as MonoImporter;
            DAInspectorUITK expected =
                AssetDatabase.LoadAssetAtPath<DAInspectorUITK>(UitkAssetPath);

            Assert.That(importer, Is.Not.Null);
            Assert.That(importer.GetDefaultReference("_uitk"), Is.SameAs(expected));
        }

        [Test]
        public void ApplyScanResult_UpdatesStatsCardWithRequiredValues()
        {
            _window = CreateWindowWithUi();
            _window.CreateGUI();

            typeof(SpriteRemoverWindow)
                .GetMethod(
                    "ApplyScanResult",
                    BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(
                    _window,
                    new object[]
                    {
                        new[] { "Assets/unused.png" },
                        new AssetUsageScanResult()
                    });

            VisualElement stats =
                _window.rootVisualElement.Q<VisualElement>("sprite-remover-stats");

            Assert.That(
                stats.Q<Label>().text,
                Is.EqualTo(
                    "Total: 1. Used: 0. Unused: 1. Dynamic risk: 0."));
        }

        [Test]
        public void CandidateRow_BindsCompactCardPreviewAndSelection()
        {
            string spritePath = CreateSprite("candidate.png");
            SpriteRemovalCandidate candidate = new SpriteRemovalCandidate
            {
                Path = spritePath,
                Selected = true,
                Kind = SpriteRemovalCandidateKind.Unused,
                DynamicRisks = Array.Empty<AssetDynamicUsageRisk>()
            };

            _window = CreateWindowWithUi();
            _window.Show();
            _window.CreateGUI();
            GetVisibleCandidates(_window).Add(candidate);

            ListView list =
                _window.rootVisualElement.Q<ListView>("sprite-remover-candidate-list");
            VisualElement row = list.makeItem();
            list.bindItem(row, 0);
            _window.rootVisualElement.Add(row);

            VisualElement card =
                row.Q<VisualElement>("sprite-remover-candidate-card");
            Image preview = row.Q<Image>("sprite-remover-preview");
            Label fileName = row.Q<Label>("sprite-remover-file-name");
            Label path = row.Q<Label>("sprite-remover-path");
            Label badge = row.Q<Label>("sprite-remover-kind");
            Toggle selection = row.Q<Toggle>("sprite-remover-selection");

            Assert.That(row.name, Is.EqualTo("sprite-remover-candidate-item"));
            Assert.That(card, Is.Not.Null);
            Assert.That(list.virtualizationMethod, Is.EqualTo(
                CollectionVirtualizationMethod.FixedHeight));
            Assert.That(list.showAlternatingRowBackgrounds, Is.EqualTo(
                AlternatingRowBackground.None));
            Assert.That(preview, Is.Not.Null);
            Assert.That(preview.image, Is.SameAs(
                AssetDatabase.LoadAssetAtPath<Texture2D>(spritePath)));
            Assert.That(fileName.text, Is.EqualTo("candidate.png"));
            Assert.That(path.text, Is.EqualTo(spritePath));
            Assert.That(badge.text, Is.EqualTo("Unused"));
            Assert.That(selection.value, Is.True);

            selection.value = false;

            Assert.That(candidate.Selected, Is.False);
        }

        [Test]
        public void CandidateRow_UsesTransparentWrapperForItemSpacing()
        {
            _window = CreateWindowWithUi();
            _window.CreateGUI();

            ListView list =
                _window.rootVisualElement.Q<ListView>("sprite-remover-candidate-list");
            VisualElement item = list.makeItem();
            VisualElement card =
                item.Q<VisualElement>("sprite-remover-candidate-card");

            Assert.That(
                item.name,
                Is.EqualTo("sprite-remover-candidate-item"));
            Assert.That(
                item.style.paddingBottom.value.value,
                Is.EqualTo(DAI_UitkConstants.SpacingS));
            Assert.That(
                list.fixedItemHeight,
                Is.EqualTo(
                    DAI_UitkConstants.IconSizeLarge +
                    DAI_UitkConstants.SpacingM * 2 +
                    DAI_UitkConstants.SpacingS));
            Assert.That(card, Is.Not.Null);
        }

        [Test]
        public void CandidateRow_HoverChangesOnlyCardBackground()
        {
            DAInspectorUITK uitk =
                AssetDatabase.LoadAssetAtPath<DAInspectorUITK>(UitkAssetPath);
            _window = CreateWindowWithUi();
            _window.Show();
            _window.CreateGUI();

            ListView list =
                _window.rootVisualElement.Q<ListView>("sprite-remover-candidate-list");
            VisualElement item = list.makeItem();
            VisualElement card =
                item.Q<VisualElement>("sprite-remover-candidate-card");
            _window.rootVisualElement.Add(item);

            Assert.That(item.hierarchy.childCount, Is.EqualTo(1));
            Assert.That(
                item.style.backgroundColor.keyword,
                Is.EqualTo(StyleKeyword.Undefined));
            Assert.That(
                item.style.backgroundColor.value,
                Is.EqualTo(uitk.ColorScheme.CLEAR));

            MouseEnterEvent enterEvent = MouseEnterEvent.GetPooled();
            enterEvent.target = card;
            card.SendEvent(enterEvent);
            enterEvent.Dispose();

            Assert.That(
                card.style.backgroundColor.value,
                Is.EqualTo(uitk.ColorScheme.BUTTON));
            Assert.That(
                item.style.backgroundColor.value,
                Is.EqualTo(uitk.ColorScheme.CLEAR));

            MouseLeaveEvent leaveEvent = MouseLeaveEvent.GetPooled();
            leaveEvent.target = card;
            card.SendEvent(leaveEvent);
            leaveEvent.Dispose();

            Assert.That(
                card.style.backgroundColor.value,
                Is.EqualTo(uitk.ColorScheme.GROUP));
        }

        [Test]
        public void CandidateRow_BindsDynamicRiskBadgeAndTooltip()
        {
            string spritePath = CreateSprite("dynamic.png");
            SpriteRemovalCandidate candidate = new SpriteRemovalCandidate
            {
                Path = spritePath,
                Selected = false,
                Kind = SpriteRemovalCandidateKind.PotentialDynamicUsage,
                DynamicRisks = new[]
                {
                    new AssetDynamicUsageRisk
                    {
                        CandidatePath = spritePath,
                        Kind = AssetDynamicUsageRiskKind.Resources,
                        Detail = "Resources"
                    }
                }
            };

            _window = CreateWindowWithUi();
            _window.CreateGUI();
            GetVisibleCandidates(_window).Add(candidate);

            ListView list =
                _window.rootVisualElement.Q<ListView>("sprite-remover-candidate-list");
            VisualElement row = list.makeItem();
            list.bindItem(row, 0);
            VisualElement card =
                row.Q<VisualElement>("sprite-remover-candidate-card");

            Assert.That(
                row.Q<Label>("sprite-remover-kind").text,
                Is.EqualTo("Dynamic risk"));
            Assert.That(card.tooltip, Does.Contain(spritePath));
            Assert.That(card.tooltip, Does.Contain("Resources"));
            Assert.That(
                row.Q<Toggle>("sprite-remover-selection").value,
                Is.False);
        }

        private static SpriteRemoverWindow CreateWindowWithUi()
        {
            SpriteRemoverWindow window =
                ScriptableObject.CreateInstance<SpriteRemoverWindow>();
            SerializedObject serializedWindow = new SerializedObject(window);
            SerializedProperty uitkProperty = serializedWindow.FindProperty("_uitk");

            Assert.That(uitkProperty, Is.Not.Null);

            uitkProperty.objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<DAInspectorUITK>(UitkAssetPath);
            serializedWindow.ApplyModifiedPropertiesWithoutUndo();

            return window;
        }

        private static List<SpriteRemovalCandidate> GetVisibleCandidates(
            SpriteRemoverWindow window)
        {
            return (List<SpriteRemovalCandidate>)typeof(SpriteRemoverWindow)
                .GetField(
                    "_visibleCandidates",
                    BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(window);
        }

        private static string CreateSprite(string fileName)
        {
            string assetPath = $"{TempRoot}/{fileName}";
            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            texture.SetPixels(new[]
            {
                Color.red,
                Color.green,
                Color.blue,
                Color.white
            });
            texture.Apply();
            File.WriteAllBytes(Path.GetFullPath(assetPath), texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(
                assetPath,
                ImportAssetOptions.ForceSynchronousImport);
            TextureImporter importer =
                AssetImporter.GetAtPath(assetPath) as TextureImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.SaveAndReimport();

            return assetPath;
        }
    }
}
