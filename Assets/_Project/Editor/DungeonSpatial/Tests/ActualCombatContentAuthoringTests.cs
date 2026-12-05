#if UNITY_EDITOR
using NUnit.Framework;
using DungeonBuilder.M0.Editor.DungeonSpatial;

namespace DungeonBuilder.M0.Editor.DungeonSpatial.Tests
{
    public sealed class ActualCombatContentAuthoringTests
    {
        [Test]
        public void ImmutableWorkbookReproducesInstalledCombatResource()
        {
            Assert.That(ActualCombatContentAuthoring.ValidateInstalled(out string detail), Is.True, detail);
        }
    }
}
#endif
