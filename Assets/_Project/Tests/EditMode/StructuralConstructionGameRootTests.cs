#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class StructuralConstructionGameRootTests
    {
        internal static GameRoot PurchaseRoot(GameObject go, DetachedCanonicalWriteAuthorityTests.Fixture fixture)
        {
            var service = PhaseFiveBBranchIntegrationTests.CanonicalSaveService(fixture);
            var content = new ContentService();
            const string directory = "Assets/_Project/Data/Bootstrap/";
            var assets = new[] { "content_bootstrap", "build_config", "schema_versions", "content_manifest",
                "dev_commands", "string_table_en", "heat_runtime" }
                .Select(name => RequiredAsset(directory + name + ".json")).ToArray();
            content.LoadAll(assets[0], assets[1], assets[2], assets[3], assets[4], assets[5], assets[6],
                new SimpleLogger(false), out _);
            SetProperty(content, "ProductionSpatialContent", fixture.Production);
            var root = go.AddComponent<GameRoot>();
            SetProperty(root, "Content", content);
            SetProperty(root, "Save", fixture.Runtime);
            root.AttachSaveServiceForTests(service);
            return root;
        }

        private static void SetProperty(object target, string name, object value) =>
            target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic).SetValue(target, value);

        private static TextAsset RequiredAsset(string path)
        {
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            Assert.That(asset, Is.Not.Null, "Required test fixture asset is missing: " + path);
            return asset;
        }
    }
}
#endif
