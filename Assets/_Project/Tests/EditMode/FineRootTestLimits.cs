#if UNITY_EDITOR
using System.IO;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The production native root limits, loaded strictly from their production files for tests.
    internal static class FineRootTestLimits
    {
        private static FineRootLimits production;

        internal static FineRootLimits Production => production ??= Load();

        internal static FineCodecBounds Bounds => Production.Codec;

        private static FineRootLimits Load()
        {
            var store = FineStoreLimitsLoader.Load(File.ReadAllBytes(FineStoreLimitsLoader.ProductionPath));
            Assert.That(store.IsSuccess, Is.True, store.Reason);
            var save = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath));
            Assert.That(save.IsSuccess, Is.True, save.Reason);
            return new FineRootLimits(store.Limits, FineCodecBounds.From(store.Limits, save.Profile));
        }
    }
}
#endif
