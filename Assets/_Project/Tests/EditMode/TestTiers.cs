#if UNITY_EDITOR
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Two-tier qualification (2026-12-17): see Docs/testing/qualification-supervisor.md, "Two-tier regression and
    // soak qualification". Soak cases are long qualification or measurement workloads. They run in the EditMode
    // runner only, once per PR, and are excluded from the regular suite and from PlayMode by category.
    // The tests compile into the predefined runtime assembly (the Tests 1 asmdef holds no sources), so every
    // reference to the Editor API is guarded by UNITY_EDITOR.
    public static class TestTiers
    {
        public const string Soak = "Soak";

        // Fixture exports are written under a supervisor stage directory. The tiered stages are named after
        // their tier and platform ("regular-edit", "impacted-play-2", "soak"); the earlier names stay valid.
        public static bool IsQualificationStage(string name) =>
            name == "full-edit" || name == "full-play" || name == "soak" ||
            (name != null && (name.StartsWith("regular-") || name.StartsWith("impacted-")));

        // Defense in depth behind the category filter: a Soak case that is started by a PlayMode runner, or
        // while the Editor is in Play Mode, fails at once with a stable reason instead of running for hours.
        public static void RequireEditModeRunner()
        {
            Assert.That(UnityEditor.EditorApplication.isPlaying || UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode, Is.False,
                "soak.edit_mode_only: Soak cases run in the EditMode runner only.");
        }
    }
}
#endif
