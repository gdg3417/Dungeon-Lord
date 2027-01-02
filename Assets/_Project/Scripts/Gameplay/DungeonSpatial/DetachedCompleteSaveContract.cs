using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public sealed class DetachedCurrentTargetValidationContext
    {
        private readonly byte[] legacyConfiguration;
        public DetachedCurrentTargetValidationContext(SpatialLayoutCompatibilitySnapshot compatibility,
            ProductionSpatialContentSnapshot production,
            byte[] legacyConfiguration,
            CanonicalSpatialSerializationLimits limits,
            RoomContentSpatialOccupancySnapshot roomContentOccupancy = null,
            bool allowEditorTestOccupancyFallback = true,
            IReadOnlyList<LivingDungeonProfile> livingDungeonProfiles = null,
            MonsterRecoveryRules monsterRecovery = null)
        { Compatibility = compatibility ?? throw new ArgumentNullException(nameof(compatibility));
          Production = production ?? throw new ArgumentNullException(nameof(production));
          RoomContentOccupancy = roomContentOccupancy;
#if UNITY_EDITOR
          if (RoomContentOccupancy == null && allowEditorTestOccupancyFallback)
          {
              RunSimulationConfig testConfiguration;
              try { testConfiguration = LegacyGameplayConfigurationContract.Parse(legacyConfiguration); }
              catch { testConfiguration = null; }
              RoomContentOccupancy =
                  RoomContentSpatialOccupancyAuthority.CreateEditorTestSnapshot(testConfiguration);
          }
#endif
          this.legacyConfiguration = legacyConfiguration == null ? null : (byte[])legacyConfiguration.Clone();
          if (!limits.IsValid) throw new ArgumentOutOfRangeException(nameof(limits)); Limits = limits;
          LivingDungeonProfiles = livingDungeonProfiles?.ToArray();
          baselineMonsterRecovery = monsterRecovery ?? MonsterRecoveryRules.EditorFallback(); }
        private readonly MonsterRecoveryRules baselineMonsterRecovery;
        internal MonsterRecoveryRules MonsterRecovery => RecoveryInputs?.Monsters ?? baselineMonsterRecovery;
        internal RecoveryContextIdentity RecoveryContext { get; private set; }
        internal RecoveryRuntimeInputs RecoveryInputs { get; private set; }
        private byte[] fineManifest;
        internal string FineRecoveryDigest { get; private set; }
        internal TimeService FineObservationOwner { get; private set; }
        internal Economy.ContentAcquisitionEconomySnapshot FineContentPricing { get; private set; }
        internal StructuralContentRemovalPolicySnapshot FineRemovalPolicy { get; private set; }
        internal FineFloorConstructionRules FineFloorRules { get; private set; }
        // The injected native root format limits (fine_store_limits.json and the codec bounds). An occupied
        // root is neither captured nor read without them; nothing falls back to defaults.
        internal FineRootLimits FineRootLimits { get; private set; }
        // The disk store of the one native save this context validates (revision 2, 7.5). Every validation of
        // bytes read from disk resolves occupied-root records through it; it is never an in-memory store.
        internal DiskRecordResolver FineStoreRecords { get; private set; }

        // Bound by the native authority from the save path and file system it owns. A context serves one save.
        internal void BindFineStore(string savePath, ISpatialMigrationFileSystem files, string directory = null)
        {
            if (!IsFineNative || FineRootLimits == null) return;
            if (FineStoreRecords != null)
            {
                if (FineStoreRecords.SavePath != savePath) throw new ArgumentException(RecoveryEpisode.ContextMismatch);
                return;
            }
            FineStoreRecords = DiskRecordResolver.For(savePath, files, FineRootLimits.Store, directory);
        }
        internal bool IsFineNative => FineRecoveryDigest != null;
        internal int WritableSchema => IsFineNative ? CanonicalSaveSchemaVersions.FineGeometryIntroduction :
            RecoveryInputs?.Progression == null ? CanonicalSaveSchemaVersions.TrapApparatusIntroduction :
                CanonicalSaveSchemaVersions.MonsterInvestmentIntroduction;

        internal void BindFineNative(byte[] manifest, TimeService observationOwner = null,
            Economy.ContentAcquisitionEconomySnapshot contentPricing = null,
            StructuralContentRemovalPolicySnapshot removalPolicy = null, FineFloorConstructionRules floors = null,
            FineRootLimits rootLimits = null)
        {
            if (IsFineNative || RecoveryContext == null || RecoveryInputs?.Monsters.HasRevivalRestoration != true)
                throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            FineFloorRules = floors;
            Limits = Limits.WithExactNumbers();
            FineRecoveryDigest = RecoveryContext.FineSuccessorDigest(manifest, floors);
            fineManifest = (byte[])manifest.Clone();
            FineObservationOwner = observationOwner;
            FineContentPricing = contentPricing;
            FineRemovalPolicy = removalPolicy;
            FineRootLimits = rootLimits;
        }

        internal byte[] GetFineManifest() => (byte[])fineManifest.Clone();
        internal void BindRecoveryInputs(RecoveryRuntimeInputs inputs, IHistoricalRecoveryEvidence evidence = null)
        {
            if (inputs == null || !inputs.ConsumedValuesStillBound(RoomContentOccupancy) ||
                !Compatibility.CanonicalBytes.AsSpan().SequenceEqual(inputs.Compatibility.CanonicalBytes) ||
                RoomContentOccupancy == null || UnityEngine.JsonUtility.ToJson(RoomContentOccupancy.Value) != UnityEngine.JsonUtility.ToJson(inputs.Occupancy.Value) ||
                LivingDungeonProfiles?.Any(p => !inputs.SupportsProfile(p)) == true)
                throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            BindRecoveryContext(inputs.Identity, evidence); RecoveryInputs = inputs;
        }
        internal IHistoricalRecoveryEvidence HistoricalRecoveryEvidence { get; private set; }
        internal void BindRecoveryContext(RecoveryContextIdentity inputs, IHistoricalRecoveryEvidence evidence = null)
        {
            if (RecoveryContext != null || inputs == null ||
                !BootstrapConfigValidationService.TryParseRunSimulationConfig(new System.Text.UTF8Encoding(false, true).GetString(inputs.GetInput(0)), out var full) ||
                !LegacyGameplayConfigurationContract.SerializeCanonical(full).AsSpan().SequenceEqual(legacyConfiguration) ||
                !MonsterRecovery.SameRules(MonsterRecoveryRules.CaptureBound(full, inputs.GetInput(3))) ||
                !ProductionSpatialGeneratedSetParser.SerializeCanonical(Production.Manifest).AsSpan().SequenceEqual(inputs.GetInput(4)) ||
                !ProductionSpatialGeneratedSetParser.SerializeCanonical(Production.Catalog).AsSpan().SequenceEqual(inputs.GetInput(5)))
                throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            RecoveryContext = inputs; HistoricalRecoveryEvidence = evidence;
        }
        internal IReadOnlyList<LivingDungeonProfile> LivingDungeonProfiles { get; }
        internal SpatialLayoutCompatibilitySnapshot Compatibility { get; }
        internal ProductionSpatialContentSnapshot Production { get; }
        internal RoomContentSpatialOccupancySnapshot RoomContentOccupancy { get; }
        public CanonicalSpatialSerializationLimits Limits { get; private set; }
        internal RunSimulationConfig Configuration
        { get { try { return LegacyGameplayConfigurationContract.Parse(legacyConfiguration); }
                catch { return null; } } }
    }

    public sealed class DetachedCompleteSaveValidationResult
    {
        internal DetachedCompleteSaveValidationResult(byte[] bytes, string reason,
            int? layoutContractVersion = null, DetachedCanonicalSpatialSaveState state = null,
            bool currentTargetValidated = false, bool researchPendingExplicitNull = false,
            bool researchProgressExplicitNull = false, bool lastOfflineSummaryExplicitNull = false,
            CorridorContentAuthority corridorContent = null,
            SharedBranchKnowledgeAuthority branchKnowledge = null,
            SharedFloorKnowledgeAuthority floorKnowledge = null)
        { Bytes = bytes == null ? null : (byte[])bytes.Clone(); Reason = reason;
          LayoutContractVersion = layoutContractVersion; State = state;
          CurrentTargetValidated = currentTargetValidated;
          ResearchPendingExplicitNull = researchPendingExplicitNull;
          ResearchProgressExplicitNull = researchProgressExplicitNull;
          LastOfflineSummaryExplicitNull = lastOfflineSummaryExplicitNull;
          CorridorContent = corridorContent; BranchKnowledge = branchKnowledge;
          FloorKnowledge = floorKnowledge; }
        internal FineSavePublicationBinding FinePublication { get; set; }
        public bool IsValid => Bytes != null;
        public byte[] GetBytes() => Bytes == null ? null : (byte[])Bytes.Clone();
        public string Reason { get; }
        private byte[] Bytes { get; }
        internal int? LayoutContractVersion { get; }
        internal DetachedCanonicalSpatialSaveState State { get; }
        internal bool CurrentTargetValidated { get; }
        internal bool ResearchPendingExplicitNull { get; }
        internal bool ResearchProgressExplicitNull { get; }
        internal bool LastOfflineSummaryExplicitNull { get; }
        internal CorridorContentAuthority CorridorContent { get; }
        internal SharedBranchKnowledgeAuthority BranchKnowledge { get; }
        internal SharedFloorKnowledgeAuthority FloorKnowledge { get; }
        internal StructuralInvestmentRecord[] Investment { get; set; }
        internal RoomContentSpatialOccupancySnapshot RoomContentOccupancy { get; set; }
        internal LivingDungeonState LivingDungeon { get; set; }
        internal MonsterContinuityState MonsterContinuity { get; set; }
        internal TrapApparatusState TrapApparatus { get; set; }
        internal CompletedResearchState CompletedResearch { get; set; }
        internal TimeProvenance TimeProvenance { get; set; }
        internal ContractJsonNode ResearchProgressWire { get; set; }
        internal ContractJsonNode BlueprintResearchWire { get; set; }
        internal bool BlueprintResearchActive => BlueprintResearchWire?.Kind == ContractJsonKind.Object;
    }

    public static class DetachedCompleteSaveContract
    {
        public static DetachedCompleteSaveValidationResult ParseValidateAndRoundTrip(byte[] bytes,
            DetachedCurrentTargetValidationContext context) =>
            context == null ? Failure() : ParseValidateContextAndRoundTrip(bytes, context, context.WritableSchema, true);

        internal static DetachedCompleteSaveValidationResult ParseValidateNativeReadback(byte[] bytes,
            DetachedCurrentTargetValidationContext context, FineNativeBootstrap.ColdValidation reconstruction) =>
            context?.IsFineNative != true || reconstruction == null ? Failure() :
                ParseValidateContextAndRoundTrip(bytes, context, context.WritableSchema, true, reconstruction);

        // A timed save before any of its records is on disk: the same validation as opening it, except the disk
        // closure check. The save's writer reads every record itself before it replaces the document.
        internal static DetachedCompleteSaveValidationResult ValidateNativeCandidate(byte[] bytes,
            DetachedCurrentTargetValidationContext context, FineNativeBootstrap.ColdValidation reconstruction) =>
            context?.IsFineNative != true || reconstruction == null ? Failure() :
                ParseValidateContextAndRoundTrip(bytes, context, context.WritableSchema, true, reconstruction, recordsOnDisk: false);

        // Frozen source validation is never a writable target/session capability.
        internal static DetachedCompleteSaveValidationResult ParseValidateFrozenSchemaSixteenAndRoundTrip(
            byte[] bytes, DetachedCurrentTargetValidationContext context) =>
            ParseValidateContextAndRoundTrip(bytes, context, CanonicalSaveSchemaVersions.FrozenSchemaSixteen, false);

        internal static DetachedCompleteSaveValidationResult ParseValidateFrozenSchemaNineteenAndRoundTrip(
            byte[] bytes, DetachedCurrentTargetValidationContext context) =>
            ParseValidateContextAndRoundTrip(bytes, context, CanonicalSaveSchemaVersions.AuthoredRouteIntroduction, false);

        internal static DetachedCompleteSaveValidationResult ParseValidateResearchCheckpoint(byte[] bytes,
            DetachedCurrentTargetValidationContext context) =>
            ParseValidateContextAndRoundTrip(bytes, context, CanonicalSaveSchemaVersions.IndependentResearchSlotsIntroduction, false);

        internal static DetachedCompleteSaveValidationResult ParseValidateActiveManaCheckpoint(byte[] bytes,
            DetachedCurrentTargetValidationContext context) =>
            ParseValidateContextAndRoundTrip(bytes, context, CanonicalSaveSchemaVersions.ActiveExpeditionEconomyIntroduction, false);

        internal static DetachedCompleteSaveValidationResult ParseValidateTrapApparatusCheckpoint(byte[] bytes,
            DetachedCurrentTargetValidationContext context) =>
            ParseValidateContextAndRoundTrip(bytes, context, CanonicalSaveSchemaVersions.TrapApparatusIntroduction, false);

        private static DetachedCompleteSaveValidationResult ParseValidateContextAndRoundTrip(byte[] bytes,
            DetachedCurrentTargetValidationContext context, int schemaVersion, bool currentTarget,
            FineNativeBootstrap.ColdValidation reconstruction = null, bool recordsOnDisk = true)
        {
            using var diagnostic = ForegroundQualificationMetrics.Trace(ForegroundQualificationMetrics.Boundary.CompleteValidation);
            if (context == null) return Failure();
            var limits = context.Limits.ForSchema(schemaVersion);
            DetachedCompleteSaveValidationResult result = ParseValidateAndRoundTripCore(bytes,
                limits, schemaVersion, true,
                null, null, context.LivingDungeonProfiles,
                CanonicalSaveSchemaVersions.HasMonsterInvestment(schemaVersion) ? context.MonsterRecovery?.Progression : null);
            if (!result.IsValid || !result.LayoutContractVersion.HasValue) return Failure();
            if (CanonicalSaveSchemaVersions.HasMonsterInvestment(schemaVersion))
            {
                bool expectsRestoration = context.MonsterRecovery?.HasRevivalRestoration == true;
                if (expectsRestoration && !result.MonsterContinuity.HasRevivalRestoration &&
                    result.TimeProvenance?.RecoveryContextSha256 == context.RecoveryContext?.PriorMonsterInvestmentDigest)
                    return new DetachedCompleteSaveValidationResult(null, RecoveryEpisode.ObsoleteDevelopmentSave);
                if (result.MonsterContinuity.HasRevivalRestoration != expectsRestoration) return Failure();
            }
            if (CanonicalSaveSchemaVersions.HasPreciseTime(schemaVersion) &&
                (context.RecoveryInputs == null || !context.RecoveryInputs.ConsumedValuesStillBound(context.RoomContentOccupancy) ||
                 (schemaVersion switch
                 {
                     CanonicalSaveSchemaVersions.FineGeometryIntroduction => context.IsFineNative &&
                         result.TimeProvenance?.RecoveryContextSha256 == context.FineRecoveryDigest,
                     CanonicalSaveSchemaVersions.MonsterInvestmentIntroduction => context.RecoveryInputs.Progression != null &&
                         context.RecoveryContext?.Matches(result.TimeProvenance) == true,
                     CanonicalSaveSchemaVersions.TrapApparatusIntroduction =>
                         context.RecoveryContext?.MatchesTrapApparatus(result.TimeProvenance) == true,
                     CanonicalSaveSchemaVersions.ActiveExpeditionEconomyIntroduction =>
                         context.RecoveryContext?.MatchesActiveMana(result.TimeProvenance) == true,
                     _ => context.RecoveryContext?.MatchesLegacy(result.TimeProvenance) == true
                 }) == false ||
                 result.TimeProvenance.Episode?.Phase == RecoveryEpisode.ResidualPending && !result.LivingDungeon.IsClosed)) return Failure();
            if (CanonicalSaveSchemaVersions.HasResearchTiming(schemaVersion)) {
                string researchReason = CurrentResearchReason(result, context.RecoveryInputs,
                    CanonicalSaveSchemaVersions.HasIndependentResearchSlots(schemaVersion),
                    schemaVersion == CanonicalSaveSchemaVersions.FineGeometryIntroduction, exactNumbers: limits.Serialized.ExactNumbers);
                if (researchReason != null) return new DetachedCompleteSaveValidationResult(null, researchReason);
            } else if (schemaVersion == CanonicalSaveSchemaVersions.AtomicRecoveryIntroduction &&
                !ResearchStateValid(result, context.RecoveryInputs)) return Failure();
            if (!MonsterContinuity.Valid(result.MonsterContinuity, result.State, context.MonsterRecovery, limits.Spatial.MaximumRecords)) return Failure();
            if (result.MonsterContinuity.HasInvestment && (context.RecoveryInputs?.Economy == null ||
                result.MonsterContinuity.Records.Any(record =>
                    !record.Investment.PaymentsWithin(context.RecoveryInputs.Economy.FinalManaCapacity)))) return Failure();
            bool fine = schemaVersion == CanonicalSaveSchemaVersions.FineGeometryIntroduction;
            if (fine && StructuralInvestment.NativeFloorPrefixRefusal(result.Investment, result.State) != null) return Failure();
            if (!DetachedCanonicalProductionSemanticValidation.Validate(result.State, context.Production,
                context.Configuration, limits.Spatial, context.RoomContentOccupancy, true, nativeRoomPlacement: fine).IsValid)
                return Failure();
            var trapPermission = CanonicalSaveSchemaVersions.HasTrapApparatus(schemaVersion)
                ? context.RecoveryInputs?.TrapPermission(result.CompletedResearch) : null;
            if (!PhaseFiveSaveContracts.Validate(result.CorridorContent, result.BranchKnowledge,
                    result.State, context.Production, context.Configuration, limits.Spatial, trapPermission))
                return Failure();
            if (!PhaseSixFloorKnowledge.Validate(result.FloorKnowledge, result.State,
                    DungeonBuilder.M0.Gameplay.RunSimulation.PhaseSixRunConfigValidation.MaximumSupportedActiveFloors)) return Failure();
            FineSavePublicationBinding publication = null;
            if (fine && !(reconstruction == null ? FineNativeBootstrap.TryValidate(bytes, context, result, out publication) :
                reconstruction.TryBind(bytes, context, result, out publication))) return Failure();
            // Schema 24 keeps its time in its own root, so its research is judged once that root is bound.
            if (fine)
            {
                string researchReason = CurrentResearchReason(result, context.RecoveryInputs, true, false,
                    publication.Reference.ProcessedThrough.Milliseconds, limits.Serialized.ExactNumbers);
                if (researchReason != null) return new DetachedCompleteSaveValidationResult(null, researchReason);
            }
            // TryBind compares the bytes with an already restored reconstruction; on its own it never proves the
            // records on disk. Every bound document ends with the disk closure check (revision 3, section 4).
            if (fine && reconstruction != null && recordsOnDisk && !FineNativeBootstrap.DiskClosure(bytes, context)) return Failure();

            // Registration 24 owns the fine envelope. Its inherited empty
            // structural shell uses the unchanged authored-route layout contract.
            CompatibilitySelectionResult<CanonicalLayoutContractSelection> selected =
                context.Compatibility.SelectContract(fine ? CanonicalSaveSchemaVersions.AuthoredRouteIntroduction :
                    CanonicalSaveSchemaVersions.SpatialRegistration(schemaVersion));
            return selected.Success && selected.Value.CanonicalLayoutContractVersion ==
                result.LayoutContractVersion.Value
                ? new DetachedCompleteSaveValidationResult(result.GetBytes(), null,
                    result.LayoutContractVersion, result.State,
                    currentTarget && schemaVersion == context.WritableSchema,
                    result.ResearchPendingExplicitNull, result.ResearchProgressExplicitNull,
                    result.LastOfflineSummaryExplicitNull, result.CorridorContent,
                    result.BranchKnowledge, result.FloorKnowledge) { Investment = result.Investment,
                        RoomContentOccupancy = context.RoomContentOccupancy, LivingDungeon = result.LivingDungeon, MonsterContinuity = result.MonsterContinuity,
                        TimeProvenance = result.TimeProvenance, BlueprintResearchWire = result.BlueprintResearchWire,
                        TrapApparatus = result.TrapApparatus, CompletedResearch = result.CompletedResearch, FinePublication = publication }
                : Failure();
        }

        private static string CurrentResearchReason(DetachedCompleteSaveValidationResult result, RecoveryRuntimeInputs inputs,
            bool hasIndependentResearch, bool timeFollows = false, long? closed = null, bool exactNumbers = false)
        {
            try {
                string text = System.Text.Encoding.UTF8.GetString(result.GetBytes());
                var save = (exactNumbers ? SaveJson.Read<SaveRoot>(text) : UnityEngine.JsonUtility.FromJson<SaveRoot>(text)).primary;
                result.CompletedResearch = save.completedResearch;
                if (result.ResearchPendingExplicitNull) save.researchPending = null;
                if (result.ResearchProgressExplicitNull) save.researchProgress = null;
                if (!result.BlueprintResearchActive) save.researchBlueprint = null;
                if (!hasIndependentResearch && save.researchProgress?.UsesOfflineTiming == true)
                    return ResearchTimingRules.StateInvalid;
                if (timeFollows) return null;
                closed ??= result.LivingDungeon?.Scheduler?.ClosedThrough;
                return inputs.ValidateCurrentResearch(save, result.ResearchProgressWire, closed) ??
                    inputs.ValidateBlueprintResearch(save, result.BlueprintResearchWire, closed);
            } catch { return ResearchTimingRules.StateInvalid; }
        }

        internal static bool ResearchStateValid(DetachedCompleteSaveValidationResult result, RecoveryRuntimeInputs inputs)
        {
            try {
                string text = System.Text.Encoding.UTF8.GetString(result.GetBytes());
                var save = (result.FinePublication != null ? SaveJson.Read<SaveRoot>(text) : UnityEngine.JsonUtility.FromJson<SaveRoot>(text)).primary;
                if (result.ResearchPendingExplicitNull) save.researchPending = null;
                if (result.ResearchProgressExplicitNull) save.researchProgress = null;
                return inputs.ResearchValid(save);
            } catch { return false; }
        }

        internal static DetachedCompleteSaveValidationResult ParseValidateFrozenSchemaThirteenAndRoundTrip(
            byte[] bytes, CanonicalSpatialSerializationLimits limits) =>
            ParseValidateAndRoundTripCore(bytes, limits, 13, true, null, null);

        private static DetachedCompleteSaveValidationResult ParseValidateAndRoundTripCore(byte[] bytes,
            CanonicalSpatialSerializationLimits limits, int schemaVersion, bool requireLifecycle,
            string expectedTransactionId, string expectedDescriptorFingerprint,
            IReadOnlyList<LivingDungeonProfile> livingDungeonProfiles = null,
            MonsterProgressionRules progression = null,
            int? projectedSpatialSchema = null)
        {
            limits = limits.ForSchema(schemaVersion);
            if (bytes == null || !limits.IsValid) return Failure();
            try
            {
                var issues = new SpatialIssueCollector(limits.Serialized.MaximumDiagnostics);
                if (!ContractJson.TryParse(bytes, limits.Serialized, issues, out ContractJsonNode root) ||
                    root.Kind != ContractJsonKind.Object || root.Fields.Count < 3 ||
                    !Field(root, 0, "schema", ContractJsonKind.String) || root.Fields[0].Value.Text != "save_root" ||
                    !Field(root, 1, "schemaVersion", ContractJsonKind.Number) ||
                    root.Fields[1].Value.Text != schemaVersion.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                    !Field(root, 2, "primary", ContractJsonKind.Object)) return Failure();
                if (HasCaseAmbiguousSibling(root) || CaseAmbiguous(root,
                    new[] { "schema", "schemaVersion", "primary" })) return Failure();
                ContractJsonNode primary = root.Fields[2].Value;
                bool requireInvestment = schemaVersion >= 9;
                bool requirePhaseFive = schemaVersion >= 10;
                bool requireFloorKnowledge = schemaVersion >= CanonicalSaveSchemaVersions.FloorKnowledgeIntroduction;
                bool requireLivingDungeon = schemaVersion >= CanonicalSaveSchemaVersions.LivingDungeonIntroduction;
                bool requireMonsters = schemaVersion >= CanonicalSaveSchemaVersions.MonsterContinuityIntroduction;
                bool requireTime = schemaVersion >= CanonicalSaveSchemaVersions.TimeProvenanceIntroduction;
                bool requireTraps = CanonicalSaveSchemaVersions.HasTrapApparatus(schemaVersion);
                int canonicalMembers = requireTraps ? 11 : requireTime ? 10 : requireMonsters ? 9 : requireLivingDungeon ? 8 : requireFloorKnowledge ? 7 : requirePhaseFive ? 6 : requireInvestment ? 4 : requireLifecycle ? 3 : 2;
                int canonicalStart = primary.Fields.Count - canonicalMembers;
                if (primary.Fields.Count < canonicalMembers ||
                    primary.Fields[canonicalStart].Key != "canonicalSpatialAuthority" ||
                    primary.Fields[canonicalStart + 1].Key != "spatialFloors" ||
                    (requireInvestment && primary.Fields[canonicalStart + 3].Key != "structuralInvestment") ||
                    (requirePhaseFive && (primary.Fields[canonicalStart + 4].Key != PhaseFiveSaveContracts.CorridorOwnerName ||
                        primary.Fields[canonicalStart + 5].Key != PhaseFiveSaveContracts.KnowledgeOwnerName)) ||
                    (requireFloorKnowledge && primary.Fields[canonicalStart + 6].Key != PhaseSixFloorKnowledge.OwnerName) ||
                    (requireLivingDungeon && primary.Fields[canonicalStart + 7].Key != LivingDungeonContracts.OwnerName) ||
                    (requireMonsters && primary.Fields[canonicalStart + 8].Key != MonsterContinuity.Owner) ||
                    (requireTraps && primary.Fields[canonicalStart + 9].Key != TrapApparatusState.Owner) ||
                    (requireTime && primary.Fields[canonicalStart + canonicalMembers - 1].Key != TimeProvenance.Owner) ||
                    (requireLifecycle && primary.Fields[canonicalStart + 2].Key !=
                        "structuralLifecycleAndOwnership") || CaseAmbiguous(primary,
                        requireFloorKnowledge ? new[] { "canonicalSpatialAuthority", "spatialFloors", "structuralLifecycleAndOwnership", "structuralInvestment", PhaseFiveSaveContracts.CorridorOwnerName, PhaseFiveSaveContracts.KnowledgeOwnerName, PhaseSixFloorKnowledge.OwnerName } :
                        requirePhaseFive ? new[] { "canonicalSpatialAuthority", "spatialFloors", "structuralLifecycleAndOwnership", "structuralInvestment", PhaseFiveSaveContracts.CorridorOwnerName, PhaseFiveSaveContracts.KnowledgeOwnerName } :
                        requireInvestment ? new[] { "canonicalSpatialAuthority", "spatialFloors", "structuralLifecycleAndOwnership", "structuralInvestment" } :
                        requireLifecycle ? new[] { "canonicalSpatialAuthority", "spatialFloors",
                            "structuralLifecycleAndOwnership" } :
                            new[] { "canonicalSpatialAuthority", "spatialFloors" })) return Failure();
                bool hasIndependentResearch = CanonicalSaveSchemaVersions.HasIndependentResearchSlots(schemaVersion);
                if (!PrimaryOrderIsCanonical(primary, canonicalMembers, hasIndependentResearch)) return Failure();
                if (requireLivingDungeon && primary.Fields.Take(canonicalStart).Any(f =>
                    string.Equals(f.Key, LivingDungeonContracts.OwnerName, StringComparison.OrdinalIgnoreCase))) return Failure();
                if (requireMonsters && primary.Fields.Take(canonicalStart).Any(f =>
                    string.Equals(f.Key, MonsterContinuity.Owner, StringComparison.OrdinalIgnoreCase))) return Failure();
                if (primary.Fields.Count(f => string.Equals(f.Key, TrapApparatusState.Owner, StringComparison.OrdinalIgnoreCase)) !=
                    (requireTraps ? 1 : 0)) return Failure();
                TimeProvenance timeProvenance = null;
                if (requireTime && (root.Fields.Any(f => string.Equals(f.Key, TimeProvenance.Owner, StringComparison.OrdinalIgnoreCase)) ||
                    primary.Fields.Take(primary.Fields.Count - 1).Any(f => string.Equals(f.Key, TimeProvenance.Owner, StringComparison.OrdinalIgnoreCase)) ||
                    !TimeProvenance.TryRead(primary, schemaVersion, out timeProvenance))) return Failure();

                var spatialWriter = new ContractJsonWriter(limits.Serialized);
                spatialWriter.Node(); spatialWriter.Token("{"); spatialWriter.String("Authority"); spatialWriter.Token(":");
                WriteNode(spatialWriter, primary.Fields[canonicalStart].Value);
                spatialWriter.Token(","); spatialWriter.String("Floors"); spatialWriter.Token(":");
                ContractJsonNode floorsNode = primary.Fields[canonicalStart + 1].Value;
                WriteNode(spatialWriter, floorsNode);
                spatialWriter.Token(","); spatialWriter.String("LifecycleAndOwnership"); spatialWriter.Token(":");
                if (requireLifecycle) WriteNode(spatialWriter, primary.Fields[canonicalStart + 2].Value);
                else spatialWriter.Token("null");
                spatialWriter.Token("}");
                int spatialSchema = projectedSpatialSchema ?? schemaVersion;
                SpatialContractResult<DetachedCanonicalSpatialSaveState> parsedSpatial =
                    !requireLifecycle ? CanonicalSpatialSaveSerializer.ParseFrozenSchemaSeven(
                        spatialWriter.Finish(), limits) : CanonicalSpatialSaveSerializer.ParseFrozenWithLifecycle(
                        spatialWriter.Finish(), limits, spatialSchema);
                CanonicalSpatialSaveValidationResult structuralValidation = !parsedSpatial.IsValid ? null :
                    !requireLifecycle ? CanonicalSpatialSaveContracts.ValidateFrozenSchemaSeven(
                        parsedSpatial.Value, limits.Spatial, true) :
                    CanonicalSpatialSaveContracts.ValidateForSchema(parsedSpatial.Value, limits.Spatial, spatialSchema, true);
                if (!parsedSpatial.IsValid || structuralValidation == null || !structuralValidation.IsValid ||
                    (expectedTransactionId != null && parsedSpatial.Value.Authority.MigrationTransactionId != expectedTransactionId) ||
                    (expectedDescriptorFingerprint != null &&
                        parsedSpatial.Value.Authority.MigrationDescriptorFingerprint != expectedDescriptorFingerprint)) return Failure();

                StructuralInvestmentRecord[] investment = null;
                if (requireInvestment && !StructuralInvestment.TryRead(primary.Fields[canonicalStart + 3].Value,
                    parsedSpatial.Value, limits.Spatial.MaximumRecords, out investment)) return Failure();
                if (requireInvestment)
                {
                    var originalLedger = new ContractJsonWriter(limits.Serialized);
                    WriteNode(originalLedger, primary.Fields[canonicalStart + 3].Value);
                    var canonicalLedger = new ContractJsonWriter(limits.Serialized);
                    StructuralInvestment.Write(canonicalLedger, investment);
                    if (!Same(originalLedger.Finish(), canonicalLedger.Finish())) return Failure();
                }
                CorridorContentAuthority corridorContent = null;
                SharedBranchKnowledgeAuthority branchKnowledge = null;
                if (requirePhaseFive &&
                    (!PhaseFiveSaveContracts.TryReadCorridor(primary.Fields[canonicalStart + 4].Value,
                         out corridorContent) ||
                     !PhaseFiveSaveContracts.TryReadKnowledge(primary.Fields[canonicalStart + 5].Value,
                         out branchKnowledge))) return Failure();
                SharedFloorKnowledgeAuthority floorKnowledge = null;
                if (requireFloorKnowledge && !PhaseSixFloorKnowledge.TryRead(
                    primary.Fields[canonicalStart + 6].Value, out floorKnowledge)) return Failure();
                if (requireFloorKnowledge && !PhaseSixFloorKnowledge.Validate(floorKnowledge,
                    parsedSpatial.Value,
                    DungeonBuilder.M0.Gameplay.RunSimulation.PhaseSixRunConfigValidation.MaximumSupportedActiveFloors))
                    return Failure();
                LivingDungeonState livingDungeon = null;
                if (requireLivingDungeon && !LivingDungeonContracts.TryRead(primary.Fields[canonicalStart + 7].Value,
                    livingDungeonProfiles, out livingDungeon, progression)) return Failure();
                MonsterContinuityState monsters = null;
                if (requireMonsters && !MonsterContinuity.TryRead(primary.Fields[canonicalStart + 8].Value,
                    limits.Spatial.MaximumRecords, out monsters, CanonicalSaveSchemaVersions.HasMonsterInvestment(schemaVersion),
                    CanonicalSaveSchemaVersions.HasMonsterProfiles(schemaVersion))) return Failure();
                if (requireMonsters && !MonsterContinuity.IdentitiesValid(monsters, parsedSpatial.Value)) return Failure();
                TrapApparatusState traps = null;
                if (requireTraps && (!TrapApparatusState.TryRead(primary.Fields[canonicalStart + 9].Value,
                    limits.Spatial.MaximumRecords, out traps) ||
                    !traps.Matches(parsedSpatial.Value, corridorContent, limits.Spatial.MaximumRecords))) return Failure();
                if (requireLivingDungeon && !livingDungeon.IsDormant)
                {
                    var historyNode = primary.Fields.SingleOrDefault(f => f.Key == "runHistory").Value;
                    if (!LivingDungeonScheduling.HistorySequence(historyNode, out int historySequence)) return Failure();
                    var historyWriter = new ContractJsonWriter(limits.Serialized); WriteNode(historyWriter, historyNode);
                    var history = UnityEngine.JsonUtility.FromJson<RunHistoryState>(System.Text.Encoding.UTF8.GetString(historyWriter.Finish()));
                    if (history.NextRunSequence != historySequence || !LivingDungeonScheduling.AllocatorValid(history, livingDungeon, false)) return Failure();
                    var profile = LivingDungeonContracts.Profile(livingDungeon, livingDungeonProfiles);
                    if (!profile.BaseBudget.IsValid || (long)profile.MaximumOwnerBytes + profile.MaximumBaseSaveBytes > limits.Serialized.MaximumInputBytes)
                        return Failure();
                    var ownerWriter = new ContractJsonWriter(limits.Serialized); LivingDungeonContracts.Write(ownerWriter, livingDungeon);
                    int ownerBytes = ownerWriter.Finish().Length + ContractJson.Bytes(",\"" + LivingDungeonContracts.OwnerName + "\":").Length;
                    int monsterBytes = 0;
                    if (requireMonsters)
                    {
                        var monsterWriter = new ContractJsonWriter(limits.Serialized); MonsterContinuity.Write(monsterWriter, monsters);
                        monsterBytes = monsterWriter.Finish().Length + ContractJson.Bytes(",\"" + MonsterContinuity.Owner + "\":").Length;
                    }
                    int timeBytes = requireTime ? TimeProvenance.LegacyMemberByteCount : 0;
                    if (schemaVersion >= CanonicalSaveSchemaVersions.AtomicRecoveryIntroduction) {
                        var timeWriter = new ContractJsonWriter(limits.Serialized); timeProvenance.Write(timeWriter);
                        timeBytes = timeWriter.Finish().Length + ContractJson.Bytes(",\"" + TimeProvenance.Owner + "\":").Length;
                    }
                    if (ownerBytes > profile.MaximumOwnerBytes || bytes.Length - ownerBytes - monsterBytes - timeBytes > profile.MaximumBaseSaveBytes) return Failure();
                    var baseWriter = new ContractJsonWriter(profile.BaseBudget); baseWriter.Node(); baseWriter.Token("{");
                    for (int i = 0; i < root.Fields.Count; i++)
                    {
                        if (i != 0) baseWriter.Token(","); var field = root.Fields[i]; baseWriter.String(field.Key); baseWriter.Token(":");
                        if (field.Key == "schemaVersion") baseWriter.Token("13");
                        else if (field.Key == "primary")
                        {
                            baseWriter.Node(); baseWriter.Token("{");
                            for (int j = 0; j < canonicalStart + 7; j++)
                            {
                                if (j != 0) baseWriter.Token(","); baseWriter.String(primary.Fields[j].Key); baseWriter.Token(":");
                                WriteNode(baseWriter, primary.Fields[j].Value);
                            }
                            baseWriter.Token("}");
                        }
                        else WriteNode(baseWriter, field.Value);
                    }
                    baseWriter.Token("}");
                    var baseLimits = new CanonicalSpatialSerializationLimits(profile.BaseBudget, limits.Spatial);
                    // The budget projection excludes foreground owners. It still validates
                    // the exact edge representation under the root that produced those bytes.
                    var baseBytes = baseWriter.Finish();
                    var baseValidation = CanonicalSaveSchemaVersions.HasAuthoredRoutes(schemaVersion)
                        ? ParseValidateAndRoundTripCore(baseBytes, baseLimits,
                            CanonicalSaveSchemaVersions.RoomContentPositionIntroduction, true, null, null,
                            projectedSpatialSchema: spatialSchema)
                        : ParseValidateFrozenSchemaThirteenAndRoundTrip(baseBytes, baseLimits);
                    if (!baseValidation.IsValid) return Failure();
                }
                var completeWriter = new ContractJsonWriter(limits.Serialized);
                WriteNode(completeWriter, root); byte[] again = completeWriter.Finish();
                if (!Same(bytes, again)) return Failure();
                return new DetachedCompleteSaveValidationResult(bytes, null,
                    parsedSpatial.Value.Authority.CanonicalLayoutContractVersion, parsedSpatial.Value,
                    false, ExplicitNull(primary, "researchPending"),
                    ExplicitNull(primary, "researchProgress"),
                    ExplicitNull(primary, "lastOfflineSummary"), corridorContent,
                        branchKnowledge, floorKnowledge) { Investment = investment, LivingDungeon = livingDungeon, MonsterContinuity = monsters,
                            TrapApparatus = traps, TimeProvenance = timeProvenance, ResearchProgressWire = CanonicalSaveSchemaVersions.HasResearchTiming(schemaVersion)
                                ? primary.Fields.SingleOrDefault(field => field.Key == "researchProgress").Value : null,
                            BlueprintResearchWire = hasIndependentResearch ? primary.Fields.SingleOrDefault(
                                field => field.Key == DetachedRecognizedSaveStateSnapshot.BlueprintMember).Value : null };
            }
            catch { return Failure(); }
        }

        private static bool Field(ContractJsonNode node, int index, string name, ContractJsonKind kind) =>
            node.Fields[index].Key == name && node.Fields[index].Value.Kind == kind;
        private static bool ExplicitNull(ContractJsonNode primary, string name)
        {
            foreach (KeyValuePair<string, ContractJsonNode> field in primary.Fields)
                if (field.Key == name) return field.Value.Kind == ContractJsonKind.Null;
            return false;
        }
        private static bool PrimaryOrderIsCanonical(ContractJsonNode primary, int canonicalMemberCount = 3,
            bool hasIndependentResearch = false)
        {
            IReadOnlyList<string> recognized = DetachedCanonicalSaveSession.RecognizedMembers(hasIndependentResearch);
            int previous = -1; bool unknownSeen = false;
            for (int index = 0; index < primary.Fields.Count - canonicalMemberCount; index++)
            {
                string name = primary.Fields[index].Key;
                int recognizedIndex = -1;
                for (int candidate = 0; candidate < recognized.Count; candidate++)
                    if (recognized[candidate] == name) { recognizedIndex = candidate; break; }
                if (recognizedIndex >= 0)
                {
                    if (unknownSeen || recognizedIndex <= previous) return false;
                    previous = recognizedIndex;
                }
                else
                {
                    foreach (string known in recognized)
                        if (string.Equals(known, name, StringComparison.OrdinalIgnoreCase)) return false;
                    unknownSeen = true;
                }
            }
            return true;
        }
        private static bool CaseAmbiguous(ContractJsonNode node, IEnumerable<string> reserved)
        {
            foreach (KeyValuePair<string, ContractJsonNode> field in node.Fields)
                foreach (string name in reserved)
                    if (field.Key != name && string.Equals(field.Key, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        private static bool HasCaseAmbiguousSibling(ContractJsonNode node)
        {
            if (node.Kind == ContractJsonKind.Object)
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, ContractJsonNode> field in node.Fields)
                {
                    if (!names.Add(field.Key) || HasCaseAmbiguousSibling(field.Value)) return true;
                }
            }
            else if (node.Kind == ContractJsonKind.Array)
                foreach (ContractJsonNode item in node.Items)
                    if (HasCaseAmbiguousSibling(item)) return true;
            return false;
        }
        private static void WriteNode(ContractJsonWriter writer, ContractJsonNode node)
        {
            writer.Node();
            if (node.Kind == ContractJsonKind.Null) { writer.Token("null"); return; }
            if (node.Kind == ContractJsonKind.String) { writer.String(node.Text); return; }
            if (node.Kind == ContractJsonKind.Number) { writer.NumberToken(node.Text); return; }
            if (node.Kind == ContractJsonKind.Boolean) { writer.Token(node.Text); return; }
            if (node.Kind == ContractJsonKind.Array)
            {
                writer.Token("["); for (int index = 0; index < node.Items.Count; index++)
                { if (index != 0) writer.Token(","); writer.Record(); WriteNode(writer, node.Items[index]); }
                writer.Token("]"); return;
            }
            writer.Token("{"); for (int index = 0; index < node.Fields.Count; index++)
            { if (index != 0) writer.Token(","); writer.String(node.Fields[index].Key); writer.Token(":"); WriteNode(writer, node.Fields[index].Value); }
            writer.Token("}");
        }

        internal static void WriteCanonicalNode(ContractJsonWriter writer, ContractJsonNode node) =>
            WriteNode(writer, node);
        private static bool Same(byte[] left, byte[] right) => left != null && right != null && left.SequenceEqual(right);
        private static DetachedCompleteSaveValidationResult Failure() =>
            new DetachedCompleteSaveValidationResult(null, "gd66.transaction.candidate_invalid");
    }
}
