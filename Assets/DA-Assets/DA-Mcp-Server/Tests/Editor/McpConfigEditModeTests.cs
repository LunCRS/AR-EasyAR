using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DA_Assets.Shared.MCP.Tests
{
    [TestFixture]
    public sealed class McpConfigEditModeTests
    {
        [Test]
        public void ServerRootPath_UsesConfiguredRelativePathFromAssetsFolder()
        {
            McpConfig config = McpConfig.Instance;
            string assetsPath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "Project", "Assets"));

            string serverRoot = config.GetServerRootPath(assetsPath);

            Assert.AreEqual("DA-Assets/DA-Mcp-Server/Server", config.ServerRootRelativePath);
            Assert.AreEqual(
                Path.Combine(assetsPath, "DA-Assets", "DA-Mcp-Server", "Server"),
                serverRoot);
        }

        [Test]
        public void McpServerConfigAssets_MainObjectNameMatchesFileName()
        {
            string[] guids = AssetDatabase.FindAssets("t:McpServerConfig");
            Assert.That(guids, Is.Not.Empty);

            foreach (string guid in guids)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                McpServerConfig asset = AssetDatabase.LoadAssetAtPath<McpServerConfig>(assetPath);
                string expectedName = Path.GetFileNameWithoutExtension(assetPath);

                Assert.That(asset, Is.Not.Null, $"Asset at path '{assetPath}' failed to load.");
                Assert.That(asset.name, Is.EqualTo(expectedName), $"Asset name in '{assetPath}' does not match file name.");
            }
        }
    }
}
