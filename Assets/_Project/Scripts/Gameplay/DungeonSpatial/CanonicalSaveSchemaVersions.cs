namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public static class CanonicalSaveSchemaVersions
    {
        public const int FrozenLegacyCanonicalMigrationTarget = 7;
        public const int PhaseFiveIntroduction = 10;
        public const int FloorActivationIntroduction = 11;
        public const int FloorKnowledgeIntroduction = 12;
        public const int RoomContentPositionIntroduction = 13;
        public const int LivingDungeonIntroduction = 14;
        public const int MonsterContinuityIntroduction = 15;
        public const int FrozenSchemaFifteen = MonsterContinuityIntroduction;
        public const int TimeProvenanceIntroduction = 16;
        public const int FrozenSchemaSixteen = TimeProvenanceIntroduction;
        public const int AtomicRecoveryIntroduction = 17;
        public const int ResearchTimingIntroduction = 18;
        public const int AuthoredRouteIntroduction = 19;
        public const int IndependentResearchSlotsIntroduction = 20;
        public const int ActiveExpeditionEconomyIntroduction = 21;
        public const int TrapApparatusIntroduction = 22;
        public const int MonsterInvestmentIntroduction = 23;
        public const int FineGeometryIntroduction = 24;
        public const int CurrentWritableTarget = MonsterInvestmentIntroduction;

        internal static bool HasMonsterInvestment(int schema) => schema == MonsterInvestmentIntroduction || schema == FineGeometryIntroduction;
        internal static bool HasMonsterProfiles(int schema) => schema == FineGeometryIntroduction;
        internal static bool HasTrapApparatus(int schema) => schema == TrapApparatusIntroduction || HasMonsterInvestment(schema);

        internal static bool HasAuthoredRoutes(int schema) =>
            schema == AuthoredRouteIntroduction || HasIndependentResearchSlots(schema);

        internal static bool HasResearchTiming(int schema) => schema == ResearchTimingIntroduction || HasAuthoredRoutes(schema);

        internal static bool HasIndependentResearchSlots(int schema) =>
            schema == IndependentResearchSlotsIntroduction || schema == ActiveExpeditionEconomyIntroduction || HasTrapApparatus(schema);

        internal static bool HasPreciseTime(int schema) =>
            schema == AtomicRecoveryIntroduction || HasResearchTiming(schema);

        internal static int SpatialRegistration(int schema) => schema switch
        {
            ResearchTimingIntroduction => AtomicRecoveryIntroduction,
            IndependentResearchSlotsIntroduction => AuthoredRouteIntroduction,
            ActiveExpeditionEconomyIntroduction => AuthoredRouteIntroduction,
            TrapApparatusIntroduction => AuthoredRouteIntroduction,
            MonsterInvestmentIntroduction => AuthoredRouteIntroduction,
            FineGeometryIntroduction => FineSuccessorRegistry.SpatialRegistration,
            _ => schema
        };
    }
    // Approved allocations. The production opener remains on the historical
    // writer until the complete native path is integrated and qualified.
    internal static class FineSuccessorRegistry
    {
        internal const int SpatialRegistration = 24;
        internal const int DraftJournal = 11;
        internal const int DraftRecord = 10;
        internal const int EnvelopeVersion = 1;
        internal const string RecoveryContextDomain = "DL-H1F4-context-v8\n";
        internal const string Admission = "fine.admission";
        internal const string ForegroundReference = "fine.foreground.reference";
        internal const string Replay = "fine.replay";
        internal const string Scheduler = "fine.scheduler.exact.v1";
        internal const string Executable = "fine.foreground.starter.v6";
        internal const string ApprovedManifestSha256 = "caed83a6940f68ae5ce1d76a075406fb941efa65b821488354a1872dc227d9a3";
#if UNITY_EDITOR
        /// <summary>Lets a test play with monsters of other sizes. The game itself only accepts the approved sizes.</summary>
        internal static string TestManifestSha256;
        internal static string ManifestSha256 => TestManifestSha256 ?? ApprovedManifestSha256;
#else
        internal const string ManifestSha256 = ApprovedManifestSha256;
#endif
    }
}
