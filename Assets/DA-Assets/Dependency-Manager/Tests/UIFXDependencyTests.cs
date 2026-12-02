using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditorInternal;

namespace DA_Assets.DM.Tests
{
    public sealed class UIFXDependencyTests
    {
        [TestCase(
            "Assets/DA-Assets/Dependency-Manager/Dependencies/UIFX.asset",
            "UIFX_EXISTS",
            "f188a8df9b3d5674bb11582ba51b70df")]
        [TestCase(
            "Assets/DA-Assets/Dependency-Manager/Dependencies/UIFX-TMP.asset",
            "UIFX_TMP_EXISTS",
            "f5127da8675163e48a8564b01d8ec264")]
        public void Dependency_ResolvesAndReferencesUcc(string assetPath, string symbol, string dependencyGuid)
        {
            DependencyItem item = AssetDatabase.LoadAssetAtPath<DependencyItem>(assetPath);

            Assert.That(item, Is.Not.Null);
            Assert.That(item.ScriptingDefineSymbol, Is.EqualTo(symbol));
            Assert.That(item.Asmdef, Is.Not.Null);
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(item.Asmdef)), Is.EqualTo(dependencyGuid));
            Assert.That(item.ReferencingAsmdef, Is.Not.Null);

            DependencyManager.ProcessSingleItem(item);
            DefineSyncService.Apply(DependencyManager.GetDependencyItems());

            Assert.That(item.IsEnabled, Is.True);
            string targetPath = AssetDatabase.GetAssetPath(item.ReferencingAsmdef);
            AsmdefData targetData = AsmdefRepository.LoadData(targetPath);
            Assert.That(targetData.references.Contains("GUID:" + dependencyGuid), Is.True);
            Assert.That(DefineSyncService.GetDefines().Contains(symbol), Is.True);
        }

        [TestCase(
            "Assets/DA-Assets/Dependency-Manager/Dependencies/UIFX.asset",
            "f188a8df9b3d5674bb11582ba51b70df")]
        [TestCase(
            "Assets/DA-Assets/Dependency-Manager/Dependencies/UIFX-TMP.asset",
            "f5127da8675163e48a8564b01d8ec264")]
        public void Dependency_AddsAndRemovesReference(string assetPath, string dependencyGuid)
        {
            DependencyItem source = AssetDatabase.LoadAssetAtPath<DependencyItem>(assetPath);
            string suffix = dependencyGuid.Substring(0, 8);
            string targetPath = TestHelper.CreateTempAsmdef($"uifx_ref_target_{suffix}", $"Test.UIFX.Target.{suffix}");
            AssemblyDefinitionAsset target = AssetDatabase.LoadAssetAtPath<AssemblyDefinitionAsset>(targetPath);
            DependencyItem probe = TestHelper.CreateAsmdefItem($"uifx_ref_probe_{suffix}", source.Asmdef, $"TEST_UIFX_{suffix}");
            probe.ReferencingAsmdef = target;
            EditorUtility.SetDirty(probe);

            DependencyManager.ProcessSingleItem(probe);

            AsmdefData enabledData = AsmdefRepository.LoadData(targetPath);
            Assert.That(enabledData.references.Contains("GUID:" + dependencyGuid), Is.True);

            probe.DisabledManually = true;
            DependencyManager.ProcessSingleItem(probe);

            AsmdefData disabledData = AsmdefRepository.LoadData(targetPath);
            Assert.That(disabledData.references.Contains("GUID:" + dependencyGuid), Is.False);
        }

        [TearDown]
        public void TearDown()
        {
            TestHelper.CleanupTempAssets();
        }
    }
}
