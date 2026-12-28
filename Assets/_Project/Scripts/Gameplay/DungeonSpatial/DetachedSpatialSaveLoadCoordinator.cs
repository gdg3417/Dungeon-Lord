using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public enum DetachedSpatialSaveLoadDisposition
    {
        None = 0,
        CurrentTarget = 1,
        AlreadyCommitted = 2,
        Migrated = 3
    }

    public sealed class DetachedSpatialSaveLoadResult
    {
        private readonly byte[] validatedBytes;

        internal DetachedSpatialSaveLoadResult(bool success, string reason,
            DetachedSpatialSaveLoadDisposition disposition,
            byte[] bytes, DetachedCompleteSaveValidationResult validation,
            DetachedCanonicalSaveSession session, SaveData runtimeProjection)
        {
            IsSuccess = success; Reason = reason;
            Disposition = disposition; validatedBytes = bytes == null ? null : (byte[])bytes.Clone();
            Validation = validation; Session = session; RuntimeProjection = runtimeProjection;
        }

        public bool IsSuccess { get; }
        public string Reason { get; }
        public DetachedSpatialSaveLoadDisposition Disposition { get; }
        public DetachedCompleteSaveValidationResult Validation { get; }
        public DetachedCanonicalSaveSession Session { get; }
        public SaveData RuntimeProjection { get; }
        public byte[] GetValidatedBytes() => validatedBytes == null ? null : (byte[])validatedBytes.Clone();
    }

    /// <summary>
    /// Opens a save of the version before the native dungeon. The game never does this any more: only tests of
    /// rules that both systems share still build their dungeon this way, some of them from versions 19 to 22.
    /// Older versions are refused unchanged.
    /// </summary>
    public sealed class DetachedSpatialSaveLoadCoordinator
    {
        private readonly SaveSpatialMigrationLimitsProfile limits;
        private readonly SpatialLayoutCompatibilitySnapshot compatibility;
        private readonly ProductionSpatialContentSnapshot production;
        private readonly byte[] legacyConfiguration;
        private readonly RawLegacyBlankFloorContract blankFloor;
        private readonly RoomContentSpatialOccupancySnapshot roomContentOccupancy;
        private readonly IReadOnlyList<LivingDungeonProfile> livingDungeonProfiles;
        private readonly MonsterRecoveryRules monsterRecovery;
        private RecoveryRuntimeInputs recoveryInputs;
        private IHistoricalRecoveryEvidence historicalRecoveryEvidence;
        private TimeService recoveryTime;

        internal void ConfigureRecovery(RecoveryRuntimeInputs inputs, TimeService observationOwner,
            IHistoricalRecoveryEvidence evidence = null)
        {
            if (recoveryInputs != null || inputs == null || observationOwner == null)
                throw new ArgumentException(RecoveryEpisode.Invalid);
            observationOwner.BindRecoveryContext(inputs.Identity.Digest);
            recoveryInputs = inputs; recoveryTime = observationOwner; historicalRecoveryEvidence = evidence;
        }

        public DetachedSpatialSaveLoadCoordinator(SaveSpatialMigrationLimitsProfile limits,
            SpatialLayoutCompatibilitySnapshot compatibility,
            ProductionSpatialContentSnapshot production, byte[] legacyConfiguration,
            RawLegacyBlankFloorContract blankFloor,
            RoomContentSpatialOccupancySnapshot roomContentOccupancy = null,
            IReadOnlyList<LivingDungeonProfile> livingDungeonProfiles = null,
            MonsterRecoveryRules monsterRecovery = null)
        {
            this.limits = limits; this.compatibility = compatibility; this.production = production;
            this.legacyConfiguration = legacyConfiguration == null ? null : (byte[])legacyConfiguration.Clone();
            this.blankFloor = blankFloor;
            this.roomContentOccupancy = roomContentOccupancy;
            this.monsterRecovery = monsterRecovery ?? MonsterRecoveryRules.EditorFallback();
            this.livingDungeonProfiles = livingDungeonProfiles == null ? null : new List<LivingDungeonProfile>(livingDungeonProfiles).AsReadOnly();
        }

        private DetachedSpatialSaveLoadResult UpgradeResearchSlots(string path, ISpatialMigrationFileSystem fs,
            byte[] original, DetachedCurrentTargetValidationContext context, int sourceSchema)
        {
            try
            {
                bool fromNineteen = sourceSchema == CanonicalSaveSchemaVersions.AuthoredRouteIntroduction;
                bool writeInvestment = CanonicalSaveSchemaVersions.HasMonsterInvestment(context.WritableSchema);
                var checkedSource = sourceSchema switch
                {
                    CanonicalSaveSchemaVersions.AuthoredRouteIntroduction =>
                        DetachedCompleteSaveContract.ParseValidateFrozenSchemaNineteenAndRoundTrip(original, context),
                    CanonicalSaveSchemaVersions.IndependentResearchSlotsIntroduction =>
                        DetachedCompleteSaveContract.ParseValidateResearchCheckpoint(original, context),
                    CanonicalSaveSchemaVersions.ActiveExpeditionEconomyIntroduction =>
                        DetachedCompleteSaveContract.ParseValidateActiveManaCheckpoint(original, context),
                    CanonicalSaveSchemaVersions.TrapApparatusIntroduction =>
                        DetachedCompleteSaveContract.ParseValidateTrapApparatusCheckpoint(original, context),
                    _ => null
                };
                if (checkedSource?.IsValid != true) return Failure(RecoveryEpisode.ObsoleteDevelopmentSave);
                var time = checkedSource.TimeProvenance;
                bool rebind = !context.RecoveryContext.Matches(time);
                if ((rebind || writeInvestment) && (time.Episode != null || !checkedSource.LivingDungeon.IsClosed))
                    return Failure(RecoveryEpisode.ObsoleteDevelopmentSave);
                if (context.RecoveryInputs.TrapRestoration != null && checkedSource.LivingDungeon.Parties.Count != 0)
                    return Failure(RecoveryEpisode.ObsoleteDevelopmentSave);
                if (writeInvestment && new FileDungeonDraftStore(path + ".editor-draft", fs, limits).Read() != null)
                    return Failure(TransactionalDungeonDraft.IncompatibleReason);
                var budget = limits.Canonical.Serialized;
                var issues = new SpatialIssueCollector(budget.MaximumDiagnostics);
                if (!ContractJson.TryParse(original, budget, issues, out var root) ||
                    fromNineteen && root.Fields[2].Value.Fields.Any(field => string.Equals(field.Key,
                        DetachedRecognizedSaveStateSnapshot.BlueprintMember, StringComparison.OrdinalIgnoreCase)))
                    return Failure(RecoveryEpisode.ObsoleteDevelopmentSave);

                // Preserve the exact admitted bytes and Research. Only a fully closed
                // predecessor can adopt the new recovery input binding.
                var writer = new ContractJsonWriter(budget);
                writer.Node(); writer.Token("{");
                for (int index = 0; index < root.Fields.Count; index++)
                {
                    if (index != 0) writer.Token(",");
                    var field = root.Fields[index];
                    writer.String(field.Key); writer.Token(":");
                    if (index == 1)
                        writer.Token(context.WritableSchema.ToString(
                            System.Globalization.CultureInfo.InvariantCulture));
                    else if (index == 2)
                    {
                        writer.Node(); writer.Token("{");
                        bool first = true;
                        foreach (var member in field.Value.Fields)
                        {
                            if (!first) writer.Token(","); first = false;
                            if (member.Key == TimeProvenance.Owner && checkedSource.TrapApparatus == null)
                            {
                                writer.String(TrapApparatusState.Owner); writer.Token(":");
                                TrapApparatusState.Initialize(checkedSource.State, checkedSource.CorridorContent).Write(writer);
                                writer.Token(",");
                            }
                            writer.String(member.Key); writer.Token(":");
                            if (member.Key == TimeProvenance.Owner && rebind)
                                new TimeProvenance(time.AccountedBoundary, context.RecoveryContext.Digest, null).Write(writer);
                            else if (member.Key == MonsterContinuity.Owner && writeInvestment)
                                MonsterContinuity.Write(writer, checkedSource.MonsterContinuity.AdoptHistoricalCondition(context.MonsterRecovery.HasRevivalRestoration));
                            else
                                DetachedCompleteSaveContract.WriteCanonicalNode(writer, member.Value);
                        }
                        writer.Token("}");
                    }
                    else
                        DetachedCompleteSaveContract.WriteCanonicalNode(writer, field.Value);
                }
                writer.Token("}");
                byte[] candidate = writer.Finish();
                var proof = PublishValidated(candidate, context, DetachedSpatialSaveLoadDisposition.Migrated);
                if (!proof.IsSuccess) return Failure(RecoveryEpisode.ObsoleteDevelopmentSave);
                string reason = ExactCompleteSaveAtomicPersistence.Persist(path, fs, original, candidate,
                    budget.MaximumCollectionRecords, bytes =>
                        PublishValidated(bytes, context, DetachedSpatialSaveLoadDisposition.Migrated).IsSuccess);
                return reason == null ? proof : Failure(reason);
            }
            catch { return Failure(DetachedCanonicalWriteAuthority.RecoveryRequiredReason); }
        }

        public DetachedSpatialSaveLoadResult Load(string activePath)
        {
            string dependencyReason = ValidateDependencies();
            if (dependencyReason != null) return Failure(dependencyReason);
            SpatialMigrationActivationPreflight preflight =
                SpatialMigrationFileSystemSelector.Evaluate(activePath);
            return LoadAfterDependencies(preflight?.QualifiedActiveSavePath ?? activePath, preflight);
        }

        public DetachedSpatialSaveLoadResult Load(string activePath,
            SpatialMigrationActivationPreflight preflight)
        {
            string dependencyReason = ValidateDependencies();
            return dependencyReason == null ? LoadAfterDependencies(activePath, preflight) : Failure(dependencyReason);
        }

        private DetachedSpatialSaveLoadResult LoadAfterDependencies(string activePath,
            SpatialMigrationActivationPreflight preflight)
        {
            if (preflight == null || !preflight.IsSupported || preflight.FileSystem == null)
                return Failure(preflight?.Reason ?? SpatialMigrationCapabilityReason.NativeProbeFailed);
            if (string.IsNullOrEmpty(preflight.QualifiedActiveSavePath) ||
                !string.Equals(activePath, preflight.QualifiedActiveSavePath, StringComparison.Ordinal))
                return Failure(DetachedSpatialMigrationTransaction.PathInvalidReason);
            activePath = preflight.QualifiedActiveSavePath;

            DetachedCurrentTargetValidationContext currentContext;
            try
            {
                if (LegacyGameplayConfigurationContract.Parse(legacyConfiguration) == null) return Failure("gd66.transaction.pinned_input_missing");
                currentContext = new DetachedCurrentTargetValidationContext(compatibility, production,
                    legacyConfiguration, limits.Canonical, roomContentOccupancy, livingDungeonProfiles: livingDungeonProfiles, monsterRecovery: monsterRecovery);
                if (recoveryInputs != null) currentContext.BindRecoveryInputs(recoveryInputs, historicalRecoveryEvidence);
            }
            catch { return Failure("gd66.profile.invalid"); }

            int writableSchema = currentContext.WritableSchema;
            byte[] trusted;
            int upgradeResearchSlots = 0;
            try {
                if (!preflight.FileSystem.Exists(activePath))
                    return Failure(DetachedCanonicalWriteAuthority.RecoveryRequiredReason);
                trusted = preflight.FileSystem.ReadAllBytes(activePath);
                var versionCheck = RawSavePayloadClassifier.Classify(trusted,
                    limits.Raw, new RawSaveEnvelopeVersionContract(1, writableSchema), blankFloor);
                if (!versionCheck.IsSuccess) return Failure(versionCheck.FailureReason);
                if (versionCheck.SchemaVersion == CanonicalSaveSchemaVersions.AuthoredRouteIntroduction ||
                    versionCheck.SchemaVersion == CanonicalSaveSchemaVersions.IndependentResearchSlotsIntroduction ||
                    versionCheck.SchemaVersion == CanonicalSaveSchemaVersions.ActiveExpeditionEconomyIntroduction ||
                    versionCheck.SchemaVersion == CanonicalSaveSchemaVersions.TrapApparatusIntroduction &&
                    CanonicalSaveSchemaVersions.HasMonsterInvestment(writableSchema))
                    upgradeResearchSlots = versionCheck.SchemaVersion.Value;
                if (versionCheck.SchemaVersion != writableSchema && upgradeResearchSlots == 0)
                    return Failure(RecoveryEpisode.ObsoleteDevelopmentSave);
                if (SpatialMigrationRecoveryEvidenceProbe.HasRecoveryRelevantEvidence(activePath, preflight.FileSystem,
                    limits.Canonical.Serialized.MaximumCollectionRecords))
                    return Failure(DetachedCanonicalWriteAuthority.RecoveryRequiredReason);
            } catch {
                return Failure(DetachedCanonicalWriteAuthority.RecoveryRequiredReason);
            }

            // Same-process entry acknowledgement can be lost without losing the
            // retained cut/classifications. Resolve its exact candidate before
            // attempting another activation; a crash instead has no local cut.
            var pending = recoveryTime?.PendingRecoveryPublication;
            if (pending != null && pending.CandidateSha256 != null &&
                SpatialContractSha256.Compute(trusted) == pending.CandidateSha256) {
                var proofValidation = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(trusted, currentContext);
                if (!proofValidation.CurrentTargetValidated) return Failure(RecoveryEpisode.Invalid);
                try { preflight.FileSystem.FlushDirectory(System.IO.Path.GetDirectoryName(activePath)); }
                catch { return Failure(DetachedCanonicalWriteAuthority.RecoveryRequiredReason); }
                string resolved = ExactCompleteSaveAtomicPersistence.Persist(activePath, preflight.FileSystem, trusted, trusted,
                    limits.Canonical.Serialized.MaximumCollectionRecords, payload =>
                        DetachedCompleteSaveContract.ParseValidateAndRoundTrip(payload, currentContext).CurrentTargetValidated);
                if (resolved != null) return Failure(resolved);
                var proven = PublishValidated(trusted, currentContext, DetachedSpatialSaveLoadDisposition.AlreadyCommitted);
                if (!proven.IsSuccess) return proven;
                try { recoveryTime.RecoveryPublicationSucceeded(pending, new DetachedCanonicalWriteResult(true, null, false, false,
                    trusted, proven.Session, proven.Validation, proven.RuntimeProjection)); }
                catch { return Failure(RecoveryEpisode.Invalid); }
                return proven;
            }
            if (pending != null && pending.CandidateSha256 != null &&
                SpatialContractSha256.Compute(trusted) != pending.PredecessorSha256)
                return Failure(DetachedCanonicalWriteAuthority.RecoveryRequiredReason);

            return upgradeResearchSlots != 0
                ? UpgradeResearchSlots(activePath, preflight.FileSystem, trusted, currentContext, upgradeResearchSlots)
                : PublishValidated(trusted, currentContext, DetachedSpatialSaveLoadDisposition.CurrentTarget);
        }

        private DetachedSpatialSaveLoadResult PublishValidated(byte[] bytes,
            DetachedCurrentTargetValidationContext currentContext,
            DetachedSpatialSaveLoadDisposition disposition)
        {
            DetachedCompleteSaveValidationResult validation =
                DetachedCompleteSaveContract.ParseValidateAndRoundTrip(bytes, currentContext);
            if (!validation.IsValid || !validation.CurrentTargetValidated)
                return Failure(validation.Reason ?? DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
            DetachedCanonicalSaveSessionResult opened =
                DetachedCanonicalSaveSession.Open(validation.GetBytes(), currentContext, limits);
            if (!opened.IsSuccess)
                return Failure(opened.Reason ??
                    DungeonBuilder.M0.Gameplay.MvpDungeonPlacements.CanonicalMvpRouteProjection.
                        ContradictoryAuthorityReason);
            if (!DungeonBuilder.M0.Gameplay.MvpDungeonPlacements.CanonicalMvpRouteProjection.
                TryPublishValidated(validation, production, out SaveData runtime,
                    out string publishReason))
                return Failure(publishReason ??
                    DungeonBuilder.M0.Gameplay.MvpDungeonPlacements.CanonicalMvpRouteProjection.
                        ContradictoryAuthorityReason);
            return new DetachedSpatialSaveLoadResult(true, null, disposition, validation.GetBytes(), validation, opened.Session, runtime);
        }

        private string ValidateDependencies()
        {
            if (limits == null || !limits.Raw.IsValid || !limits.Canonical.IsValid ||
                !limits.Whole.IsValid || blankFloor == null ||
                !blankFloor.IsValid) return "gd66.profile.invalid";
            if (compatibility == null || production == null || legacyConfiguration == null ||
                roomContentOccupancy == null) return "gd66.transaction.pinned_input_missing";
            try
            {
                return LegacyGameplayConfigurationContract.Parse(legacyConfiguration) == null
                    ? "gd66.transaction.pinned_input_missing" : null;
            }
            catch { return "gd66.profile.invalid"; }
        }

        private static DetachedSpatialSaveLoadResult Failure(string reason) =>
            new DetachedSpatialSaveLoadResult(false, reason, DetachedSpatialSaveLoadDisposition.None, null, null, null, null);
    }
}
