namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public static class SpatialMigrationSidecarPaths
    {
        public const int WindowsMaximumAbsolutePathCharacters = 240;

        // Files an old save upgrade may have left next to a save.
        internal static string EvidenceSearchPatternFromStem(string stem) => stem + ".gd66-*";
    }
}
