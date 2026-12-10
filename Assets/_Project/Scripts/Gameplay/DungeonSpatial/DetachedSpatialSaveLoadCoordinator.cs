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
        Migrated = 3,
        RecoveredThenMigrated = 4
    }

    public sealed class DetachedSpatialSaveLoadResult
    {
        private readonly byte[] validatedBytes;

        internal DetachedSpatialSaveLoadResult(bool success, string reason,
            SpatialTrustedPayload trustedPayload, DetachedSpatialSaveLoadDisposition disposition,
            byte[] bytes, DetachedCompleteSaveValidationResult validation,
            DetachedCanonicalSaveSession session, SaveData runtimeProjection,
            DetachedSpatialMigrationOutcome recovery, DetachedSpatialMigrationOutcome transaction,
            IEnumerable<string> diagnostics)
        {
            IsSuccess = success; Reason = reason; TrustedPayload = trustedPayload;
            Disposition = disposition; validatedBytes = bytes == null ? null : (byte[])bytes.Clone();
            Validation = validation; Session = session; RuntimeProjection = runtimeProjection;
            Recovery = recovery; Transaction = transaction;
            Diagnostics = diagnostics == null ? Array.Empty<string>() :
                new List<string>(diagnostics).ToArray();
        }

        public bool IsSuccess { get; }
        public string Reason { get; }
        public SpatialTrustedPayload TrustedPayload { get; }
        public DetachedSpatialSaveLoadDisposition Disposition { get; }
        public DetachedCompleteSaveValidationResult Validation { get; }
        public DetachedCanonicalSaveSession Session { get; }
        public SaveData RuntimeProjection { get; }
        public DetachedSpatialMigrationOutcome Recovery { get; }
        public DetachedSpatialMigrationOutcome Transaction { get; }
        public string[] Diagnostics { get; }
        public byte[] GetValidatedBytes() => validatedBytes == null ? null : (byte[])validatedBytes.Clone();
    }

    /// <summary>
    /// Raw-before-legacy orchestration boundary used by the live schema-7 save service.
    /// </summary>
    public sealed class DetachedSpatialSaveLoadCoordinator
    {
        private readonly SaveSpatialMigrationLimitsProfile limits;
        private readonly SpatialLayoutCompatibilitySnapshot compatibility;
        private readonly ProductionSpatialContentSnapshot production;
        private readonly byte[] legacyConfiguration;
        private readonly Dictionary<string, byte[]> validationInputs;
        private readonly RawSaveEnvelopeVersionContract rawVersions;
        private readonly RawLegacyBlankFloorContract blankFloor;
        private readonly RoomContentPositionMigrationProfilesSnapshot positionMigrationProfiles;
        private readonly RoomContentSpatialOccupancySnapshot roomContentOccupancy;
        private readonly IReadOnlyList<LivingDungeonProfile> livingDungeonProfiles;
        private readonly MonsterRecoveryRules monsterRecovery;
        private RecoveryRuntimeInputs recoveryInputs;
        private IHistoricalRecoveryEvidence historicalRecoveryEvidence;
        private TimeService recoveryTime;
        private static bool UsesAtomicRecovery => CanonicalSaveSchemaVersions.HasPreciseTime(CanonicalSaveSchemaVersions.CurrentWritableTarget);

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
            IReadOnlyDictionary<string, byte[]> validationInputs,
            RawSaveEnvelopeVersionContract rawVersions, RawLegacyBlankFloorContract blankFloor,
            RoomContentPositionMigrationProfilesSnapshot positionMigrationProfiles = null,
            RoomContentSpatialOccupancySnapshot roomContentOccupancy = null,
            IReadOnlyList<LivingDungeonProfile> livingDungeonProfiles = null,
            MonsterRecoveryRules monsterRecovery = null)
        {
            this.limits = limits; this.compatibility = compatibility; this.production = production;
            this.legacyConfiguration = legacyConfiguration == null ? null : (byte[])legacyConfiguration.Clone();
            this.validationInputs = validationInputs == null ? null : new Dictionary<string, byte[]>(StringComparer.Ordinal);
            if (validationInputs != null)
                foreach (KeyValuePair<string, byte[]> pair in validationInputs)
                    this.validationInputs.Add(pair.Key, pair.Value == null ? null : (byte[])pair.Value.Clone());
            this.rawVersions = rawVersions; this.blankFloor = blankFloor;
            this.positionMigrationProfiles = positionMigrationProfiles;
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
                var proof = PublishValidated(candidate, context, DetachedSpatialSaveLoadDisposition.Migrated, null, null);
                if (!proof.IsSuccess) return Failure(RecoveryEpisode.ObsoleteDevelopmentSave);
                string reason = ExactCompleteSaveAtomicPersistence.Persist(path, fs, original, candidate,
                    budget.MaximumCollectionRecords, bytes =>
                        PublishValidated(bytes, context, DetachedSpatialSaveLoadDisposition.Migrated, null, null).IsSuccess);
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

        internal DetachedSpatialSaveLoadResult Load(string activePath,
            Func<string, SpatialMigrationActivationPreflight> preflightEvaluator)
        {
            string dependencyReason = ValidateDependencies();
            if (dependencyReason != null) return Failure(dependencyReason);
            if (preflightEvaluator == null) return Failure(SpatialMigrationCapabilityReason.NativeProbeFailed);
            SpatialMigrationActivationPreflight preflight = preflightEvaluator(activePath);
            return LoadAfterDependencies(preflight?.QualifiedActiveSavePath ?? activePath, preflight);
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

            DetachedSpatialMigrationRecoveryContext recoveryContext;
            DetachedCurrentTargetValidationContext currentContext;
            RunSimulationConfig legacy;
            try
            {
                legacy = LegacyGameplayConfigurationContract.Parse(legacyConfiguration);
                if (legacy == null) return Failure("gd66.transaction.pinned_input_missing");
                recoveryContext = new DetachedSpatialMigrationRecoveryContext(compatibility, production,
                    validationInputs, legacyConfiguration, limits.Canonical, limits.Raw, rawVersions,
                    blankFloor, limits.Whole, roomContentOccupancy, livingDungeonProfiles, monsterRecovery);
                currentContext = new DetachedCurrentTargetValidationContext(compatibility, production,
                    legacyConfiguration, limits.Canonical, roomContentOccupancy, livingDungeonProfiles: livingDungeonProfiles, monsterRecovery: monsterRecovery);
                if (recoveryInputs != null) {
                    currentContext.BindRecoveryInputs(recoveryInputs, historicalRecoveryEvidence);
                    recoveryContext.BindRecoveryInputs(recoveryInputs);
                }
            }
            catch { return Failure("gd66.profile.invalid"); }

            int writableSchema = currentContext.WritableSchema;
            bool currentOnly = CanonicalSaveSchemaVersions.HasResearchTiming(writableSchema);
            byte[] trusted = null;
            int upgradeResearchSlots = 0;
            DetachedSpatialMigrationOutcome recovered = null;
            if (currentOnly) {
                // The development support boundary runs before any historical recovery
                // writer can replace a file or consume migration evidence.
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
            }

            var migration = new DetachedSpatialMigrationTransaction(preflight.FileSystem, recoveryContext);
            if (!currentOnly) {
                recovered = migration.Recover(activePath);
                if (!recovered.IsSuccess)
                    return Failure(recovered.Reason, recovered.TrustedPayload, recovered, null,
                        recovered.Diagnostics);
                try { trusted = preflight.FileSystem.ReadAllBytes(activePath); }
                catch { return Failure(DetachedSpatialMigrationTransaction.NoTrustedPayloadReason,
                    recovered.TrustedPayload, recovered); }
            }

            // Same-process entry acknowledgement can be lost without losing the
            // retained cut/classifications. Resolve its exact candidate before
            // attempting another activation; a crash instead has no local cut.
            var pending = recoveryTime?.PendingRecoveryPublication;
            if (pending != null && pending.CandidateSha256 != null &&
                SpatialContractSha256.Compute(trusted) == pending.CandidateSha256) {
                var proofValidation = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(trusted, currentContext);
                if (!proofValidation.CurrentTargetValidated) return Failure(RecoveryEpisode.Invalid, recovery: recovered);
                try { preflight.FileSystem.FlushDirectory(System.IO.Path.GetDirectoryName(activePath)); }
                catch { return Failure(DetachedCanonicalWriteAuthority.RecoveryRequiredReason, recovery: recovered); }
                string resolved = ExactCompleteSaveAtomicPersistence.Persist(activePath, preflight.FileSystem, trusted, trusted,
                    limits.Canonical.Serialized.MaximumCollectionRecords, payload =>
                        DetachedCompleteSaveContract.ParseValidateAndRoundTrip(payload, currentContext).CurrentTargetValidated);
                if (resolved != null) return Failure(resolved, recovery: recovered);
                var proven = PublishValidated(trusted, currentContext, DetachedSpatialSaveLoadDisposition.AlreadyCommitted, recovered, null);
                if (!proven.IsSuccess) return proven;
                try { recoveryTime.RecoveryPublicationSucceeded(pending, new DetachedCanonicalWriteResult(true, null, false, false,
                    trusted, proven.Session, proven.Validation, proven.RuntimeProjection)); }
                catch { return Failure(RecoveryEpisode.Invalid, recovery: recovered); }
                return proven;
            }
            if (pending != null && pending.CandidateSha256 != null &&
                SpatialContractSha256.Compute(trusted) != pending.PredecessorSha256)
                return Failure(DetachedCanonicalWriteAuthority.RecoveryRequiredReason, recovery: recovered);

            if (upgradeResearchSlots != 0)
                return UpgradeResearchSlots(activePath, preflight.FileSystem, trusted, currentContext, upgradeResearchSlots);
            if (currentOnly)
                return PublishValidated(trusted, currentContext, DetachedSpatialSaveLoadDisposition.CurrentTarget, null, null);

            if (UsesAtomicRecovery) {
                var frozen16 = DetachedCompleteSaveContract.ParseValidateFrozenSchemaSixteenAndRoundTrip(trusted, currentContext);
                if (frozen16.IsValid)
                    return UpgradeSchemaSeven(activePath, preflight.FileSystem, trusted, frozen16,
                        currentContext, DetachedSpatialSaveLoadDisposition.Migrated, recovered, null);
            }

            var schemaFifteen = DetachedCompleteSaveContract.ParseValidateFrozenSchemaFifteenAndRoundTrip(trusted, currentContext);
            if (schemaFifteen.IsValid)
                return UpgradeSchemaSeven(activePath, preflight.FileSystem, trusted, schemaFifteen,
                    currentContext, DetachedSpatialSaveLoadDisposition.Migrated, recovered, null);
            var schemaFourteen = DetachedCompleteSaveContract.ParseValidateFrozenSchemaFourteenAndRoundTrip(trusted, limits.Canonical, livingDungeonProfiles);
            if (schemaFourteen.IsValid)
                return UpgradeSchemaSeven(activePath, preflight.FileSystem, trusted, schemaFourteen,
                    currentContext, DetachedSpatialSaveLoadDisposition.Migrated, recovered, null);
            var schemaThirteen = DetachedCompleteSaveContract.ParseValidateFrozenSchemaThirteenAndRoundTrip(
                trusted, limits.Canonical);
            if (schemaThirteen.IsValid)
                return UpgradeSchemaSeven(activePath, preflight.FileSystem, trusted, schemaThirteen,
                    currentContext, DetachedSpatialSaveLoadDisposition.Migrated, recovered, null);
            var schemaTwelve = DetachedCompleteSaveContract.ParseValidateFrozenSchemaTwelveAndRoundTrip(
                trusted, limits.Canonical);
            if (schemaTwelve.IsValid)
                return UpgradeSchemaSeven(activePath, preflight.FileSystem, trusted, schemaTwelve,
                    currentContext, DetachedSpatialSaveLoadDisposition.Migrated, recovered, null);

            var schemaEleven = DetachedCompleteSaveContract.ParseValidateFrozenSchemaElevenAndRoundTrip(
                trusted, limits.Canonical);
            if (schemaEleven.IsValid)
                return UpgradeSchemaSeven(activePath, preflight.FileSystem, trusted, schemaEleven,
                    currentContext, DetachedSpatialSaveLoadDisposition.Migrated, recovered, null);
            var schemaTen = DetachedCompleteSaveContract.ParseValidateFrozenSchemaTenAndRoundTrip(
                trusted, limits.Canonical);
            if (schemaTen.IsValid)
                return UpgradeSchemaSeven(activePath, preflight.FileSystem, trusted, schemaTen,
                    currentContext, DetachedSpatialSaveLoadDisposition.Migrated, recovered, null);
            var schemaNine = DetachedCompleteSaveContract.ParseValidateFrozenSchemaNineAndRoundTrip(
                trusted, limits.Canonical);
            if (schemaNine.IsValid)
                return UpgradeSchemaSeven(activePath, preflight.FileSystem, trusted, schemaNine,
                    currentContext, DetachedSpatialSaveLoadDisposition.Migrated, recovered, null);
            var schemaEight = DetachedCompleteSaveContract.ParseValidateFrozenSchemaEightAndRoundTrip(trusted, limits.Canonical);
            if (schemaEight.IsValid)
                return UpgradeSchemaSeven(activePath, preflight.FileSystem, trusted, schemaEight,
                    currentContext, DetachedSpatialSaveLoadDisposition.Migrated, recovered, null);
            if (recovered.TrustedPayload == SpatialTrustedPayload.Candidate)
            {
                DetachedSpatialSaveLoadDisposition disposition = recovered.Reason ==
                    DetachedSpatialMigrationTransaction.AlreadyCommittedReason
                    ? DetachedSpatialSaveLoadDisposition.AlreadyCommitted
                    : DetachedSpatialSaveLoadDisposition.CurrentTarget;
                DetachedCompleteSaveValidationResult current =
                    DetachedCompleteSaveContract.ParseValidateAndRoundTrip(trusted, currentContext);
                if (current.IsValid && current.CurrentTargetValidated)
                    return PublishValidated(trusted, currentContext, disposition, recovered, null);
                DetachedCompleteSaveValidationResult frozenCandidate =
                    DetachedCompleteSaveContract.ParseValidateFrozenSchemaSevenAndRoundTrip(trusted,
                        limits.Canonical);
                return frozenCandidate.IsValid
                    ? UpgradeSchemaSeven(activePath, preflight.FileSystem, trusted, frozenCandidate,
                        currentContext, DetachedSpatialSaveLoadDisposition.Migrated, recovered, null)
                    : Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason,
                        recovered.TrustedPayload, recovered);
            }
            if (recovered.TrustedPayload != SpatialTrustedPayload.Original &&
                recovered.TrustedPayload != SpatialTrustedPayload.Backup)
                return Failure(DetachedSpatialMigrationTransaction.NoTrustedPayloadReason,
                    recovered.TrustedPayload, recovered);

            // Schema 7 is the proven canonical predecessor, not a legacy Unity payload. Upgrade it
            // before the schemas 1-6 classifier so it is never reinterpreted by legacy projection.
            DetachedCompleteSaveValidationResult frozenSchemaSeven =
                DetachedCompleteSaveContract.ParseValidateFrozenSchemaSevenAndRoundTrip(trusted, limits.Canonical);
            if (frozenSchemaSeven.IsValid)
            {
                return UpgradeSchemaSeven(activePath, preflight.FileSystem, trusted, frozenSchemaSeven,
                    currentContext, DetachedSpatialSaveLoadDisposition.Migrated, recovered, null);
            }

            RawSavePayloadClassification classification = RawSavePayloadClassifier.Classify(
                trusted, limits.Raw, rawVersions, blankFloor);
            if (!classification.IsSuccess)
                return Failure(classification.FailureReason, recovered.TrustedPayload, recovered);
            int schema = classification.Envelope == RawSaveEnvelopeKind.UnwrappedSaveData
                ? 1 : classification.SchemaVersion.GetValueOrDefault();
            if (schema == CanonicalSaveSchemaVersions.CurrentWritableTarget)
                return PublishValidated(trusted, currentContext,
                    DetachedSpatialSaveLoadDisposition.CurrentTarget, recovered, null);

            // A recognized historical 15 is never a schemas 1-6 legacy projection.
            // A later writable target must supply its reviewed migration before this can load.
            if (schema == CanonicalSaveSchemaVersions.FrozenSchemaFifteen)
                return Failure(SchemaSevenToEightUpgrade.InvalidReason, recovered.TrustedPayload, recovered);

            // Reject the new owner collision before the frozen legacy transaction can commit schema 7.
            // Frozen readers/preparation still recognize this as an extension; the current target cannot.
            if (classification.UnknownPrimaryMembers.Any(member => string.Equals(member.Name,
                LivingDungeonContracts.OwnerName, StringComparison.OrdinalIgnoreCase) || string.Equals(member.Name,
                MonsterContinuity.Owner, StringComparison.OrdinalIgnoreCase) || string.Equals(member.Name,
                TimeProvenance.Owner, StringComparison.OrdinalIgnoreCase)) || classification.UnknownRootMembers.Any(member =>
                string.Equals(member.Name, TimeProvenance.Owner, StringComparison.OrdinalIgnoreCase)))
                return Failure(SchemaSevenToEightUpgrade.InvalidReason, recovered.TrustedPayload, recovered);

            DescriptorSeedResult descriptorResult = CreateDescriptorSeed(trusted, classification, schema);
            if (!descriptorResult.IsSuccess)
                return Failure(descriptorResult.Reason, recovered.TrustedPayload, recovered);
            SpatialMigrationInputDescriptor descriptor = descriptorResult.Descriptor;
            var inputs = new DetachedSpatialMigrationPreparationInputs(trusted, classification, descriptor,
                compatibility, production, legacy, validationInputs, limits.Canonical, limits.Whole);
            DetachedSpatialMigrationPreparationResult prepared = DetachedSpatialMigrationPreparer.Prepare(inputs);
            if (!prepared.IsSuccess)
                return Failure(prepared.Reason, recovered.TrustedPayload, recovered, null,
                    prepared.Diagnostics);

            DetachedSpatialMigrationOutcome executed = migration.Execute(activePath, prepared.Attempt);
            if (!executed.IsSuccess)
                return Failure(executed.Reason, executed.TrustedPayload, recovered, executed,
                    executed.Diagnostics);
            byte[] committed;
            try { committed = preflight.FileSystem.ReadAllBytes(activePath); }
            catch { return Failure(DetachedSpatialMigrationTransaction.NoTrustedPayloadReason,
                executed.TrustedPayload, recovered, executed); }
            DetachedSpatialSaveLoadDisposition migratedDisposition = recovered.Reason ==
                DetachedSpatialMigrationTransaction.NoJournalLegacyDiagnostic
                ? DetachedSpatialSaveLoadDisposition.Migrated
                : DetachedSpatialSaveLoadDisposition.RecoveredThenMigrated;
            DetachedCompleteSaveValidationResult migratedSeven =
                DetachedCompleteSaveContract.ParseValidateFrozenSchemaSevenAndRoundTrip(committed,
                    limits.Canonical);
            return migratedSeven.IsValid
                ? UpgradeSchemaSeven(activePath, preflight.FileSystem, committed, migratedSeven,
                    currentContext, migratedDisposition, recovered, executed)
                : Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason,
                    executed.TrustedPayload, recovered, executed);
        }

        private DetachedSpatialSaveLoadResult UpgradeSchemaSeven(string activePath,
            ISpatialMigrationFileSystem fileSystem, byte[] source,
            DetachedCompleteSaveValidationResult frozenValidation,
            DetachedCurrentTargetValidationContext currentContext,
            DetachedSpatialSaveLoadDisposition disposition, DetachedSpatialMigrationOutcome recovery,
            DetachedSpatialMigrationOutcome transaction)
        {
            int frozenSchema = DetachedCompleteSaveContract.ParseValidateFrozenSchemaSixteenAndRoundTrip(source, currentContext).IsValid ? 16 :
                DetachedCompleteSaveContract.ParseValidateFrozenSchemaFifteenAndRoundTrip(source, currentContext).IsValid ? 15 :
                DetachedCompleteSaveContract.ParseValidateFrozenSchemaFourteenAndRoundTrip(source, limits.Canonical, livingDungeonProfiles).IsValid ? 14 : DetachedCompleteSaveContract.ParseValidateFrozenSchemaThirteenAndRoundTrip(
                source, limits.Canonical).IsValid ? 13 : DetachedCompleteSaveContract.ParseValidateFrozenSchemaTwelveAndRoundTrip(
                source, limits.Canonical).IsValid ? 12 :
                CanonicalSaveSchemaVersions.FrozenLegacyCanonicalMigrationTarget;
            CompatibilitySelectionResult<CanonicalLayoutContractSelection> frozenContract =
                compatibility.SelectContract(frozenSchema);
            if (!frozenValidation.IsValid || !frozenContract.Success ||
                frozenValidation.LayoutContractVersion != frozenContract.Value.CanonicalLayoutContractVersion ||
                !DetachedCanonicalProductionSemanticValidation.Validate(frozenValidation.State, production,
                    currentContext.Configuration, limits.Canonical.Spatial,
                    frozenSchema >= 13 ? currentContext.RoomContentOccupancy : null, frozenSchema >= 13).IsValid ||
                !TryUpgradeToSixteen(source, limits.Canonical, currentContext, out byte[] candidate))
                return Failure(SchemaSevenToEightUpgrade.InvalidReason,
                    transaction?.TrustedPayload ?? recovery?.TrustedPayload ?? SpatialTrustedPayload.None,
                    recovery, transaction);
            TimeService.RecoveryPublicationObservation observation = null;
            if (UsesAtomicRecovery) {
                if (recoveryInputs == null || recoveryTime == null) return Failure(RecoveryEpisode.ContextMismatch,
                    transaction?.TrustedPayload ?? recovery?.TrustedPayload ?? SpatialTrustedPayload.None, recovery, transaction);
                string sourceReason = SchemaSixteenRecoveryActivation.ValidateSource(source, candidate, currentContext, out var frozen);
                if (sourceReason != null) return Failure(sourceReason, recovery: recovery, transaction: transaction);
                try {
                    var unresolved = recoveryTime.PendingRecoveryPublication;
                    if (unresolved != null) {
                        if (SpatialContractSha256.Compute(source) != unresolved.PredecessorSha256)
                            return Failure(DetachedCanonicalWriteAuthority.RecoveryRequiredReason, recovery: recovery, transaction: transaction);
                        fileSystem.FlushDirectory(System.IO.Path.GetDirectoryName(activePath));
                        string rollbackProof = ExactCompleteSaveAtomicPersistence.Persist(activePath, fileSystem, source, source,
                            limits.Canonical.Serialized.MaximumCollectionRecords, payload => payload.AsSpan().SequenceEqual(source));
                        if (rollbackProof != null) return Failure(rollbackProof, recovery: recovery, transaction: transaction);
                        recoveryTime.RecoveryPublicationFailed(unresolved);
                    }
                    var entry = recoveryTime.RecoveryClockActive ? recoveryTime.RetainedRecoveryEntry : recoveryTime.BeginRecoveryClock(frozen.TimeProvenance);
                    if (entry == null) return Failure(RecoveryEpisode.Invalid, recovery: recovery, transaction: transaction);
                    observation = recoveryTime.CaptureRecoveryPublication(source, frozen.TimeProvenance);
                    string activation = SchemaSixteenRecoveryActivation.Prepare(source, candidate, currentContext,
                        entry, observation.Through, observation.Eligible100ns, out var activated);
                    if (activation != null) {
                        recoveryTime.RecoveryPublicationFailed(observation);
                        return Failure(activation, recovery: recovery, transaction: transaction);
                    }
                    candidate = activated;
                } catch { return Failure(RecoveryEpisode.Invalid, recovery: recovery, transaction: transaction); }
            }
            DetachedCompleteSaveValidationResult candidateValidation =
                DetachedCompleteSaveContract.ParseValidateAndRoundTrip(candidate, currentContext);
            DetachedCanonicalSaveSessionResult candidateSession = candidateValidation.IsValid &&
                candidateValidation.CurrentTargetValidated
                ? DetachedCanonicalSaveSession.Open(candidate, currentContext, limits) : null;
            if (candidateSession == null || !candidateSession.IsSuccess)
            {
                if (observation != null) recoveryTime.RecoveryPublicationFailed(observation);
                return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason,
                    transaction?.TrustedPayload ?? recovery?.TrustedPayload ?? SpatialTrustedPayload.None,
                    recovery, transaction);
            }
            observation?.Bind(candidate, candidateValidation.TimeProvenance);
            Func<byte[], bool> validateReadback = null;
            if (observation != null) validateReadback = payload =>
                DetachedCompleteSaveContract.ParseValidateAndRoundTrip(payload, currentContext).CurrentTargetValidated;
            string persistence = ExactCompleteSaveAtomicPersistence.Persist(activePath, fileSystem,
                source, candidate, limits.Canonical.Serialized.MaximumCollectionRecords,
                validateReadback);
            if (persistence != null && observation != null) {
                if (persistence == DetachedCanonicalWriteAuthority.AtomicSaveFailedReason)
                    recoveryTime.RecoveryPublicationFailed(observation);
                else recoveryTime.RecoveryPublicationUncertain(observation);
            }
            if (persistence != null) return Failure(persistence,
                transaction?.TrustedPayload ?? recovery?.TrustedPayload ?? SpatialTrustedPayload.None,
                recovery, transaction);
            byte[] durable;
            try { durable = fileSystem.ReadAllBytes(activePath); }
            catch {
                if (observation != null) recoveryTime.RecoveryPublicationUncertain(observation);
                return Failure(DetachedSpatialMigrationTransaction.NoTrustedPayloadReason,
                transaction?.TrustedPayload ?? recovery?.TrustedPayload ?? SpatialTrustedPayload.None,
                recovery, transaction); }
            if (!ExactCompleteSaveAtomicPersistence.Same(durable, candidate))
            {
                if (observation != null) recoveryTime.RecoveryPublicationUncertain(observation);
                return Failure(DetachedCanonicalWriteAuthority.RecoveryRequiredReason,
                    transaction?.TrustedPayload ?? recovery?.TrustedPayload ?? SpatialTrustedPayload.None,
                    recovery, transaction);
            }
            var published = PublishValidated(durable, currentContext, disposition, recovery, transaction);
            if (observation != null) {
                if (!published.IsSuccess) recoveryTime.RecoveryPublicationUncertain(observation);
                else {
                    try { recoveryTime.RecoveryPublicationSucceeded(observation, new DetachedCanonicalWriteResult(true, null, false, false,
                        durable, published.Session, published.Validation, published.RuntimeProjection)); }
                    catch { return Failure(RecoveryEpisode.Invalid, recovery: recovery, transaction: transaction); }
                }
            }
            return published;
        }

        private bool TryUpgradeToSixteen(byte[] source, CanonicalSpatialSerializationLimits limits,
            DetachedCurrentTargetValidationContext currentContext, out byte[] candidate)
        {
            candidate = null;
            if (DetachedCompleteSaveContract.ParseValidateFrozenSchemaSixteenAndRoundTrip(source, currentContext).IsValid)
            { candidate = (byte[])source.Clone(); return true; }
            if (DetachedCompleteSaveContract.ParseValidateFrozenSchemaFifteenAndRoundTrip(source, currentContext).IsValid)
                return SchemaFifteenToSixteenUpgrade.TryPrepare(source, currentContext, out candidate);
            return TryUpgradeToFifteen(source, limits, out var fifteen) &&
                SchemaFifteenToSixteenUpgrade.TryPrepare(fifteen, currentContext, out candidate);
        }

        private bool TryUpgradeToFifteen(byte[] source, CanonicalSpatialSerializationLimits limits,
            out byte[] candidate)
        {
            candidate = null;
            if (DetachedCompleteSaveContract.ParseValidateFrozenSchemaFourteenAndRoundTrip(source, limits, livingDungeonProfiles).IsValid)
                return SchemaFourteenToFifteenUpgrade.TryPrepare(source, limits, monsterRecovery, out candidate, livingDungeonProfiles);
            if (DetachedCompleteSaveContract.ParseValidateFrozenSchemaThirteenAndRoundTrip(source, limits).IsValid)
                return SchemaThirteenToFourteenUpgrade.TryPrepare(source, limits, out byte[] fourteen) &&
                    SchemaFourteenToFifteenUpgrade.TryPrepare(fourteen, limits, monsterRecovery, out candidate, livingDungeonProfiles);
            return TryUpgradeToThirteen(source, limits, out byte[] thirteen) &&
                SchemaThirteenToFourteenUpgrade.TryPrepare(thirteen, limits, out byte[] upgradedFourteen) &&
                SchemaFourteenToFifteenUpgrade.TryPrepare(upgradedFourteen, limits, monsterRecovery, out candidate, livingDungeonProfiles);
        }

        private bool TryUpgradeToThirteen(byte[] source, CanonicalSpatialSerializationLimits limits,
            out byte[] candidate)
        {
            candidate = null;
            if (DetachedCompleteSaveContract.ParseValidateFrozenSchemaTwelveAndRoundTrip(source, limits).IsValid)
                return SchemaTwelveToThirteenUpgrade.TryPrepare(source, limits,
                    positionMigrationProfiles, out candidate);
            if (DetachedCompleteSaveContract.ParseValidateFrozenSchemaElevenAndRoundTrip(source, limits).IsValid)
                return SchemaElevenToTwelveUpgrade.TryPrepare(source, limits, out byte[] twelveFromEleven) &&
                    SchemaTwelveToThirteenUpgrade.TryPrepare(twelveFromEleven, limits,
                        positionMigrationProfiles, out candidate);
            if (DetachedCompleteSaveContract.ParseValidateFrozenSchemaTenAndRoundTrip(source, limits).IsValid)
                return SchemaTenToElevenUpgrade.TryPrepare(source, limits, out byte[] eleven) &&
                    SchemaElevenToTwelveUpgrade.TryPrepare(eleven, limits, out byte[] twelveFromTen) &&
                    SchemaTwelveToThirteenUpgrade.TryPrepare(twelveFromTen, limits,
                        positionMigrationProfiles, out candidate);
            if (DetachedCompleteSaveContract.ParseValidateFrozenSchemaNineAndRoundTrip(source, limits).IsValid)
                return SchemaNineToTenUpgrade.TryPrepare(source, limits, out byte[] ten) &&
                    SchemaTenToElevenUpgrade.TryPrepare(ten, limits, out byte[] upgradedEleven) &&
                    SchemaElevenToTwelveUpgrade.TryPrepare(upgradedEleven, limits, out byte[] twelveFromNine) &&
                    SchemaTwelveToThirteenUpgrade.TryPrepare(twelveFromNine, limits,
                        positionMigrationProfiles, out candidate);
            if (DetachedCompleteSaveContract.ParseValidateFrozenSchemaEightAndRoundTrip(source, limits).IsValid)
                return SchemaEightToNineUpgrade.TryPrepare(source, limits, out byte[] nine) &&
                    SchemaNineToTenUpgrade.TryPrepare(nine, limits, out byte[] upgradedTen) &&
                    SchemaTenToElevenUpgrade.TryPrepare(upgradedTen, limits, out byte[] laterEleven) &&
                    SchemaElevenToTwelveUpgrade.TryPrepare(laterEleven, limits, out byte[] twelveFromEight) &&
                    SchemaTwelveToThirteenUpgrade.TryPrepare(twelveFromEight, limits,
                        positionMigrationProfiles, out candidate);
            return SchemaSevenToEightUpgrade.TryPrepare(source, limits, out byte[] eight) &&
                SchemaEightToNineUpgrade.TryPrepare(eight, limits, out byte[] upgradedNine) &&
                SchemaNineToTenUpgrade.TryPrepare(upgradedNine, limits, out byte[] finalTen) &&
                SchemaTenToElevenUpgrade.TryPrepare(finalTen, limits, out byte[] finalEleven) &&
                SchemaElevenToTwelveUpgrade.TryPrepare(finalEleven, limits, out byte[] twelveFromSeven) &&
                SchemaTwelveToThirteenUpgrade.TryPrepare(twelveFromSeven, limits,
                    positionMigrationProfiles, out candidate);
        }

        private DetachedSpatialSaveLoadResult PublishValidated(byte[] bytes,
            DetachedCurrentTargetValidationContext currentContext,
            DetachedSpatialSaveLoadDisposition disposition,
            DetachedSpatialMigrationOutcome recovery, DetachedSpatialMigrationOutcome transaction)
        {
            DetachedCompleteSaveValidationResult validation =
                DetachedCompleteSaveContract.ParseValidateAndRoundTrip(bytes, currentContext);
            if (!validation.IsValid || !validation.CurrentTargetValidated)
                return Failure(validation.Reason ?? DetachedWholeSaveCandidateSerializer.CandidateInvalidReason,
                    transaction?.TrustedPayload ?? recovery?.TrustedPayload ?? SpatialTrustedPayload.None,
                    recovery, transaction);
            DetachedCanonicalSaveSessionResult opened =
                DetachedCanonicalSaveSession.Open(validation.GetBytes(), currentContext, limits);
            if (!opened.IsSuccess)
                return Failure(opened.Reason ??
                    DungeonBuilder.M0.Gameplay.MvpDungeonPlacements.CanonicalMvpRouteProjection.
                        ContradictoryAuthorityReason,
                    transaction?.TrustedPayload ?? recovery?.TrustedPayload ?? SpatialTrustedPayload.None,
                    recovery, transaction);
            if (!DungeonBuilder.M0.Gameplay.MvpDungeonPlacements.CanonicalMvpRouteProjection.
                TryPublishValidated(validation, production, out SaveData runtime,
                    out string publishReason))
                return Failure(publishReason ??
                    DungeonBuilder.M0.Gameplay.MvpDungeonPlacements.CanonicalMvpRouteProjection.
                        ContradictoryAuthorityReason,
                    transaction?.TrustedPayload ?? recovery?.TrustedPayload ?? SpatialTrustedPayload.None,
                    recovery, transaction);
            return new DetachedSpatialSaveLoadResult(true, transaction?.Reason ?? recovery?.Reason,
                transaction?.TrustedPayload ?? recovery?.TrustedPayload ?? SpatialTrustedPayload.Candidate,
                disposition, validation.GetBytes(), validation, opened.Session, runtime, recovery, transaction,
                transaction?.Diagnostics ?? recovery?.Diagnostics);
        }

        private DescriptorSeedResult CreateDescriptorSeed(byte[] original,
            RawSavePayloadClassification classification, int schema)
        {
            CompatibilitySelectionResult<CanonicalLayoutContractSelection> contract =
                compatibility.SelectContract(DetachedWholeSaveCandidateSerializer.TargetSchemaVersion);
            if (!contract.Success) return DescriptorSeedResult.Failure(contract.Code);
            CompatibilitySelectionResult<SpatialMigrationCompatibilityProfile> profile =
                compatibility.SelectMigration(schema, DetachedWholeSaveCandidateSerializer.TargetSchemaVersion,
                    contract.Value.CanonicalLayoutContractVersion);
            if (!profile.Success) return DescriptorSeedResult.Failure(profile.Code);
            try
            {
                SpatialMigrationCompatibilityProfile selected = profile.Value;
                return DescriptorSeedResult.Success(new SpatialMigrationInputDescriptor(
                    SpatialContractSha256.Compute(original), schema,
                    classification.Envelope == RawSaveEnvelopeKind.UnwrappedSaveData
                        ? SpatialRawEnvelopeClassification.UnwrappedSaveData
                        : SpatialRawEnvelopeClassification.WrappedSaveRoot,
                    DetachedWholeSaveCandidateSerializer.TargetSchemaVersion,
                    SpatialMigrationContractIdentity.AuthorityMarkerContractVersion,
                    SpatialMigrationContractIdentity.MigrationContractVersion, selected.ProfileId,
                    selected.ProfileVersion, selected.CanonicalHash, selected.GeometryId,
                    selected.GeometryVersion, selected.GeometryCanonicalHash,
                    SpatialContractSha256.Compute(ProductionSpatialGeneratedSetParser.SerializeCanonical(
                        production.Manifest)),
                    SpatialContractSha256.Compute(ProductionSpatialGeneratedSetParser.SerializeCanonical(
                        production.Catalog)), ValidationHashes(), SpatialContractSha256.Compute(legacyConfiguration),
                    SpatialMigrationContractIdentity.CanonicalSerializerId,
                    SpatialMigrationContractIdentity.CanonicalSerializerVersion));
            }
            catch { return DescriptorSeedResult.Failure("gd66.transaction.pinned_input_hash_mismatch"); }
        }

        private SpatialValidationInputHash[] ValidationHashes()
        {
            if (validationInputs == null) return Array.Empty<SpatialValidationInputHash>();
            var names = new List<string>(validationInputs.Keys); names.Sort(StringComparer.Ordinal);
            var values = new SpatialValidationInputHash[names.Count];
            for (int index = 0; index < names.Count; index++) values[index] =
                new SpatialValidationInputHash(names[index], SpatialContractSha256.Compute(validationInputs[names[index]]));
            return values;
        }

        private string ValidateDependencies()
        {
            if (limits == null || !limits.Raw.IsValid || !limits.Canonical.IsValid ||
                !limits.Whole.IsValid || !rawVersions.IsValid || blankFloor == null ||
                !blankFloor.IsValid) return "gd66.profile.invalid";
            if (compatibility == null || production == null || legacyConfiguration == null ||
                validationInputs == null || positionMigrationProfiles == null ||
                roomContentOccupancy == null) return "gd66.transaction.pinned_input_missing";
            try
            {
                return LegacyGameplayConfigurationContract.Parse(legacyConfiguration) == null
                    ? "gd66.transaction.pinned_input_missing" : null;
            }
            catch { return "gd66.profile.invalid"; }
        }

        private sealed class DescriptorSeedResult
        {
            private DescriptorSeedResult(SpatialMigrationInputDescriptor descriptor, string reason)
            { Descriptor = descriptor; Reason = reason; }
            internal SpatialMigrationInputDescriptor Descriptor { get; }
            internal string Reason { get; }
            internal bool IsSuccess => Descriptor != null;
            internal static DescriptorSeedResult Success(SpatialMigrationInputDescriptor descriptor) =>
                new DescriptorSeedResult(descriptor, null);
            internal static DescriptorSeedResult Failure(string reason) =>
                new DescriptorSeedResult(null, reason);
        }

        private static DetachedSpatialSaveLoadResult Failure(string reason,
            SpatialTrustedPayload trusted = SpatialTrustedPayload.None,
            DetachedSpatialMigrationOutcome recovery = null,
            DetachedSpatialMigrationOutcome transaction = null,
            IEnumerable<string> diagnostics = null) =>
            new DetachedSpatialSaveLoadResult(false, reason, trusted,
                DetachedSpatialSaveLoadDisposition.None, null, null, null, null,
                recovery, transaction, diagnostics);
    }
}
