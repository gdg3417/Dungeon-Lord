using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public sealed class DetachedRecognizedSaveStateSnapshotResult
    {
        internal DetachedRecognizedSaveStateSnapshotResult(
            DetachedRecognizedSaveStateSnapshot snapshot, string reason)
        { Snapshot = snapshot; Reason = reason; }
        public DetachedRecognizedSaveStateSnapshot Snapshot { get; }
        public string Reason { get; }
        public bool IsSuccess => Snapshot != null;
    }

    public sealed class DetachedRecognizedSaveStateSnapshot
    {
        internal static readonly string[] ResearchProgressMembers =
            { "SlotId", "ProjectId", "ProgressUnits", "CompletionPending", "RuleSourceIdUsed", "StartClosedThrough",
                "UsesOfflineTiming", "OfflineEligible100ns" };
        internal const string BlueprintMember = "researchBlueprint";
        private readonly Dictionary<string, byte[]> values;
        internal bool HasPaidResearch { get; }
        internal bool HasBlueprintResearch { get; }

        private DetachedRecognizedSaveStateSnapshot(Dictionary<string, byte[]> source, SaveData save)
        {
            values = source;
            HasPaidResearch = ResearchTimingRules.IsPaidReference(save.researchProgress?.RuleSourceIdUsed);
            HasBlueprintResearch = save.researchBlueprint != null;
        }

        public static DetachedRecognizedSaveStateSnapshotResult Capture(SaveData source,
            SaveSpatialMigrationLimitsProfile limits) => limits == null
                ? Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason)
                : Capture(source, limits.Canonical);

        private static DetachedRecognizedSaveStateSnapshotResult Capture(SaveData source,
            CanonicalSpatialSerializationLimits limits)
        {
            if (source == null || !limits.IsValid)
                return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
            try
            {
                byte[] json = Encoding.UTF8.GetBytes(JsonUtility.ToJson(source));
                var issues = new SpatialIssueCollector(limits.Serialized.MaximumDiagnostics);
                if (!ContractJson.TryParse(json, limits.Serialized, issues,
                    out ContractJsonNode root) || root.Kind != ContractJsonKind.Object)
                    return Failure(IsWorkloadFailure(issues)
                        ? DetachedWholeSaveCandidateSerializer.WorkloadExceededReason
                        : DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
                if (limits.Serialized.ExactNumbers) SaveJson.TakeNumbers(root, source);
                var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, ContractJsonNode> field in root.Fields)
                {
                    if (!DetachedCanonicalSaveSession.IsLiveRecognizedMember(field.Key)) continue;
                    var writer = new ContractJsonWriter(limits.Serialized);
                    if (field.Key == "researchProgress" && source.researchProgress != null)
                        WriteResearchProgress(writer, field.Value, source.researchProgress);
                    else if (field.Key == BlueprintMember && source.researchBlueprint != null)
                    {
                        writer.Node(); writer.Token("{\"Pending\":");
                        DetachedCompleteSaveContract.WriteCanonicalNode(writer,
                            field.Value.Fields.Single(member => member.Key == "Pending").Value);
                        writer.Token(",\"Progress\":");
                        WriteResearchProgress(writer, field.Value.Fields.Single(member => member.Key == "Progress").Value,
                            source.researchBlueprint.Progress);
                        writer.Token("}");
                    }
                    else DetachedCompleteSaveContract.WriteCanonicalNode(writer, field.Value);
                    result.Add(field.Key, writer.Finish());
                }
                PreserveNullableState(result, "researchPending", source.researchPending);
                PreserveNullableState(result, "researchProgress", source.researchProgress);
                PreserveNullableState(result, BlueprintMember, source.researchBlueprint);
                PreserveNullableState(result, "lastOfflineSummary", source.lastOfflineSummary);
                return new DetachedRecognizedSaveStateSnapshotResult(new DetachedRecognizedSaveStateSnapshot(result, source), null);
            }
            catch (ContractJsonBudgetException)
            { return Failure(DetachedWholeSaveCandidateSerializer.WorkloadExceededReason); }
            catch
            { return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason); }
        }

        private static void WriteResearchProgress(ContractJsonWriter writer, ContractJsonNode node, ResearchProgressState progress)
        {
            bool paid = ResearchTimingRules.IsPaidReference(progress.RuleSourceIdUsed);
            if (paid && (!double.IsFinite(progress.ProgressUnits) || progress.ProgressUnits < 0 ||
                progress.ProgressUnits > ResearchTimingRule.MaximumExactUnits ||
                Math.Truncate(progress.ProgressUnits) != progress.ProgressUnits) ||
                progress.UsesOfflineTiming && (!paid || progress.OfflineEligible100ns < 0) ||
                !progress.UsesOfflineTiming && progress.OfflineEligible100ns != 0)
                throw new ArgumentException(ResearchTimingRules.StateInvalid);

            writer.Node(); writer.Token("{");
            int memberCount = progress.UsesOfflineTiming ? ResearchProgressMembers.Length : paid ? 6 : 5;
            for (int index = 0; index < memberCount; index++) {
                string name = ResearchProgressMembers[index];
                if (index != 0) writer.Token(",");
                writer.String(name); writer.Token(":");
                if (paid && name == "ProgressUnits") {
                    writer.Node(); writer.Token(((long)progress.ProgressUnits).ToString(System.Globalization.CultureInfo.InvariantCulture));
                } else if (name == "StartClosedThrough" || name == "OfflineEligible100ns") {
                    long exact = name == "StartClosedThrough" ? progress.StartClosedThrough : progress.OfflineEligible100ns;
                    writer.Node(); writer.Token(exact.ToString(System.Globalization.CultureInfo.InvariantCulture));
                } else DetachedCompleteSaveContract.WriteCanonicalNode(writer, node.Fields.Single(field => field.Key == name).Value);
            }
            writer.Token("}");
        }

        internal bool TryGet(string name, out byte[] value)
        {
            if (!values.TryGetValue(name, out byte[] stored)) { value = null; return false; }
            value = (byte[])stored.Clone(); return true;
        }

        internal static DetachedRecognizedSaveStateSnapshotResult CaptureWithMana(SaveData source,
            double mana, SaveSpatialMigrationLimitsProfile limits) => limits == null
                ? Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason)
                : CaptureWithMana(source, mana, limits.Canonical);

        internal static DetachedRecognizedSaveStateSnapshotResult CaptureWithMana(SaveData source,
            double mana, CanonicalSpatialSerializationLimits limits)
        {
            var captured = Capture(source, limits);
            if (!captured.IsSuccess || !DungeonBuilder.M0.Economy.StructuralEconomySnapshot.Nonnegative(mana))
                return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
            try
            {
                var values = captured.Snapshot.values;
                var issues = new SpatialIssueCollector(limits.Serialized.MaximumDiagnostics);
                if (!values.TryGetValue("structureRuntime", out byte[] bytes) ||
                    !ContractJson.TryParse(bytes, limits.Serialized, issues, out ContractJsonNode runtime) ||
                    runtime.Kind != ContractJsonKind.Object) return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
                var writer = new ContractJsonWriter(limits.Serialized);
                writer.Node(); writer.Token("{"); bool first = true, found = false;
                foreach (var field in runtime.Fields)
                {
                    if (!first) writer.Token(","); first = false;
                    writer.String(field.Key); writer.Token(":");
                    if (field.Key == "ManaReserve")
                    { writer.Number(mana); found = true; }
                    else DetachedCompleteSaveContract.WriteCanonicalNode(writer, field.Value);
                }
                writer.Token("}");
                if (!found) return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
                values["structureRuntime"] = writer.Finish(); return captured;
            }
            catch { return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason); }
        }

        internal static DetachedRecognizedSaveStateSnapshotResult CaptureWithManaAndTimestamp(
            SaveData source, double mana, long lastSavedUtcUnix,
            SaveSpatialMigrationLimitsProfile limits)
        {
            var captured = CaptureWithMana(source, mana, limits);
            if (!captured.IsSuccess || lastSavedUtcUnix <= 0)
                return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
            try
            {
                captured.Snapshot.values["lastSavedUtcUnix"] = Encoding.UTF8.GetBytes(
                    lastSavedUtcUnix.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return captured;
            }
            catch { return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason); }
        }

        private static DetachedRecognizedSaveStateSnapshotResult Failure(string reason) =>
            new DetachedRecognizedSaveStateSnapshotResult(null, reason);

        private static void PreserveNullableState(Dictionary<string, byte[]> result,
            string memberName, object runtimeValue)
        {
            if (runtimeValue == null) result[memberName] = Encoding.UTF8.GetBytes("null");
        }

        private static bool IsWorkloadFailure(SpatialIssueCollector issues)
        {
            if (issues.IsExhausted) return true;
            SpatialContractIssue[] values = issues.ToArray();
            for (int index = 0; index < values.Length; index++)
                if (values[index] == SpatialContractIssue.InputByteLimitExceeded ||
                    values[index] == SpatialContractIssue.WorkloadExceeded) return true;
            return false;
        }
    }

    public sealed class DetachedCanonicalSaveSessionUpdate
    {
        private readonly byte[] bytes;
        internal DetachedCanonicalSaveSessionUpdate(byte[] value, DetachedCanonicalSpatialSaveState state)
        { bytes = (byte[])value.Clone(); State = state; }
        public byte[] GetBytes() => (byte[])bytes.Clone();
        internal DetachedCanonicalSpatialSaveState State { get; }
    }

    public sealed class DetachedCanonicalSaveSessionResult
    {
        internal DetachedCanonicalSaveSessionResult(DetachedCanonicalSaveSession session,
            DetachedCanonicalSaveSessionUpdate update, string reason, DetachedCompleteSaveValidationResult foregroundValidation = null,
            DetachedCanonicalSaveSession.ForegroundPredecessor foregroundPredecessor = null)
        { Session = session; Update = update; Reason = reason; ForegroundValidation = foregroundValidation;
          ForegroundPredecessor = foregroundPredecessor; }
        public DetachedCanonicalSaveSession Session { get; }
        public DetachedCanonicalSaveSessionUpdate Update { get; }
        public string Reason { get; }
        public bool IsSuccess => Session != null || Update != null;
        // Only a freshly validated foreground stage/readback carries this result.
        // It is consumed synchronously inside the same detached transaction.
        internal DetachedCompleteSaveValidationResult ForegroundValidation { get; }
        internal DetachedCanonicalSaveSession.ForegroundPredecessor ForegroundPredecessor { get; }
    }

    /// <summary>
    /// Lossless owner for one contextually validated schema-7 complete save. It retains
    /// complete bytes and builds detached replacements; it never publishes runtime state or writes files.
    /// </summary>
    public sealed class DetachedCanonicalSaveSession
    {
        private readonly byte[] currentBytes;
        private readonly DetachedCurrentTargetValidationContext context;
        private readonly SaveSpatialMigrationLimitsProfile limits;

        private DetachedCanonicalSaveSession(byte[] bytes, DetachedCurrentTargetValidationContext validation,
            SaveSpatialMigrationLimitsProfile profile)
        { currentBytes = (byte[])bytes.Clone(); context = validation; limits = profile; }

        public byte[] GetCurrentBytes() => (byte[])currentBytes.Clone();
        internal DetachedCanonicalWriteAuthority.NativeCutLease NativeFineContinuation { get; set; }

        // Issued around fresh complete validation, before its mutable graphs reach
        // the coordinator. This evidence is never stored on a canonical session.
        internal sealed class ForegroundPredecessor
        {
            private readonly DetachedCanonicalSaveSession session;
            private readonly byte[] bytes;
            private readonly LivingDungeonProfile[] profiles;
            private readonly LivingDungeonParty[] parties;
            private ForegroundPredecessor(DetachedCanonicalSaveSession source, DetachedCompleteSaveValidationResult validated)
            {
                session = source; bytes = source.GetCurrentBytes();
                profiles = source.context.LivingDungeonProfiles?.ToArray();
                parties = validated.LivingDungeon.Parties.Select(Copy).ToArray();
            }
            internal static ForegroundPredecessor Validate(DetachedCanonicalSaveSession source,
                DetachedCurrentTargetValidationContext validation, out DetachedCompleteSaveValidationResult validated)
            {
                validated = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(source.currentBytes, validation);
                return ReferenceEquals(source.context, validation) && validated.CurrentTargetValidated
                    ? new ForegroundPredecessor(source, validated) : null;
            }
            private static LivingDungeonParty Copy(LivingDungeonParty p) => new LivingDungeonParty {
                Sequence = p.Sequence, AdmittedAt = p.AdmittedAt, NextOrdinal = p.NextOrdinal,
                StartIdentity = p.StartIdentity, CheckpointIdentity = p.CheckpointIdentity,
                Checkpoint = (byte[])p.Checkpoint.Clone()
            };
            internal bool Matches(DetachedCanonicalSaveSession source) =>
                ReferenceEquals(session, source) && bytes.AsSpan().SequenceEqual(source.currentBytes) &&
                profiles != null && source.context.LivingDungeonProfiles != null &&
                profiles.SequenceEqual(source.context.LivingDungeonProfiles) &&
                source.context.RecoveryInputs?.ConsumedValuesStillBound(source.context.RoomContentOccupancy) == true;
            internal LivingDungeonParty CopyParty(int sequence)
            {
                var p = parties.SingleOrDefault(party => party.Sequence == sequence);
                return p == null ? null : Copy(p);
            }
        }

        internal DetachedCompleteSaveValidationResult ValidateForegroundPredecessor(
            DetachedCurrentTargetValidationContext validation, out ForegroundPredecessor predecessor)
        {
            predecessor = ForegroundPredecessor.Validate(this, validation, out var validated);
            return validated;
        }

        public static DetachedCanonicalSaveSessionResult Open(byte[] bytes,
            DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits)
            => OpenCore(bytes, context, limits, false);

        internal static DetachedCanonicalSaveSessionResult OpenForegroundReadback(byte[] bytes,
            DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits)
            => OpenCore(bytes, context, limits, true);

        internal static DetachedCanonicalSaveSessionResult OpenVerifiedFineReadback(byte[] bytes,
            DetachedCompleteSaveValidationResult validated, DetachedCurrentTargetValidationContext context,
            SaveSpatialMigrationLimitsProfile limits)
        {
            if (context?.IsFineNative != true || limits == null || validated?.FinePublication == null ||
                !validated.CurrentTargetValidated || validated.FinePublication.Reference.RecoveryContext != context.FineRecoveryDigest ||
                !SameLimits(context.Limits, limits.Canonical) || bytes == null ||
                !validated.GetBytes().AsSpan().SequenceEqual(bytes))
                return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
            return new DetachedCanonicalSaveSessionResult(
                new DetachedCanonicalSaveSession(bytes, context, limits), null, null, validated);
        }

        private static DetachedCanonicalSaveSessionResult OpenCore(byte[] bytes,
            DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits, bool foreground)
        {
            using var diagnostic = ForegroundQualificationMetrics.Trace(ForegroundQualificationMetrics.Boundary.SessionOpen);
            if (bytes == null || context == null || limits == null ||
                !limits.Raw.IsValid || !limits.Canonical.IsValid || !limits.Whole.IsValid ||
                !SameLimits(context.Limits, limits.Canonical))
                return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
            DetachedCompleteSaveValidationResult validated =
                DetachedCompleteSaveContract.ParseValidateAndRoundTrip(bytes, context);
            return validated.IsValid && validated.CurrentTargetValidated
                ? new DetachedCanonicalSaveSessionResult(
                    new DetachedCanonicalSaveSession(validated.GetBytes(), context, limits), null, null, foreground ? validated : null)
                : Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
        }

        public DetachedCanonicalSaveSessionResult PrepareSpatialOnlyReplacement(
            DetachedCanonicalSpatialSaveState replacement, StructuralInvestmentRecord[] investment = null) =>
            PrepareReplacement(null, replacement, investment, null, null, null);

        public DetachedCanonicalSaveSessionResult PrepareLiveReplacement(
            DetachedRecognizedSaveStateSnapshotResult recognizedState,
            DetachedCanonicalSpatialSaveState replacement, StructuralInvestmentRecord[] investment = null,
            CorridorContentAuthority corridorContent = null,
            SharedBranchKnowledgeAuthority branchKnowledge = null,
            SharedFloorKnowledgeAuthority floorKnowledge = null,
            MonsterContinuityState monsterContinuity = null, IReadOnlyDictionary<string, double> trapPayments = null)
        {
            if (recognizedState == null || !recognizedState.IsSuccess)
                return Failure(recognizedState?.Reason ??
                    DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
            return PrepareReplacement(recognizedState.Snapshot, replacement, investment,
                corridorContent, branchKnowledge, floorKnowledge, monsterContinuity: monsterContinuity,
                trapPayments: trapPayments);
        }

        internal DetachedCanonicalSaveSessionResult PrepareVacantRestorationReplacement(
            DetachedRecognizedSaveStateSnapshotResult recognized, DetachedCompleteSaveValidationResult owned,
            MonsterContinuityState monsters, TrapApparatusState traps)
        {
            if (recognized?.IsSuccess != true || owned?.CurrentTargetValidated != true ||
                owned.MonsterContinuity?.HasRevivalRestoration != true || !owned.LivingDungeon.IsClosed ||
                owned.TimeProvenance?.Episode != null || !currentBytes.SequenceEqual(owned.GetBytes()))
                return Failure(MonsterRecoveryRules.Invalid);
            return PrepareReplacement(recognized.Snapshot, owned.State, null, null, null, null,
                monsterContinuity: monsters, trapRestoration: traps, vacantRestoration: true);
        }

        internal DetachedCanonicalSaveSessionResult PrepareResearchReplacement(
            DetachedRecognizedSaveStateSnapshotResult recognizedState, DetachedCanonicalSpatialSaveState replacement) =>
            recognizedState?.IsSuccess == true
                ? PrepareReplacement(recognizedState.Snapshot, replacement, null, null, null, null, researchTransition: true)
                : Failure(recognizedState?.Reason ?? DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);

        private DetachedCanonicalSaveSessionResult PrepareReplacement(
            DetachedRecognizedSaveStateSnapshot recognizedState,
            DetachedCanonicalSpatialSaveState replacement, StructuralInvestmentRecord[] investment,
            CorridorContentAuthority corridorContent,
            SharedBranchKnowledgeAuthority branchKnowledge,
            SharedFloorKnowledgeAuthority floorKnowledge,
            LivingDungeonState livingDungeon = null, bool manualRun = false,
            MonsterContinuityState monsterContinuity = null, DurableSettlementHistory settlement = null, bool foregroundStage = false,
            LivingDungeonForegroundLineage.ReleasePermit releases = null, CanonicalTimeTransition time = null,
            ForegroundPredecessor foregroundPredecessor = null, bool researchTransition = false,
            IReadOnlyDictionary<string, double> trapPayments = null, TrapActivationBoundary trapActivation = null,
            TrapApparatusState trapRestoration = null, bool vacantRestoration = false)
        {
            SpatialContractResult<CanonicalSpatialSaveSerializer.SerializedMembers> spatial =
                CanonicalSpatialSaveSerializer.SerializeMembers(replacement, limits.Canonical);
            if (!spatial.IsValid)
                return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
            try
            {
                var issues = new SpatialIssueCollector(limits.Canonical.Serialized.MaximumDiagnostics);
                if (!ContractJson.TryParse(currentBytes, limits.Canonical.Serialized, issues,
                    out ContractJsonNode root))
                    return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
                ContractJsonNode primary = root.Fields[2].Value;
                if (!ContractJson.Int(root.Fields[1].Value, out int schema) ||
                    !TimeProvenance.TryRead(primary, schema, out var priorTime) ||
                    time != null && !time.Matches(currentBytes, priorTime)) return Failure(RecoveryEpisode.Invalid);
                if (CanonicalSaveSchemaVersions.HasResearchTiming(schema) && recognizedState != null && !researchTransition)
                {
                    bool previouslyPaid = TryFind(primary, "researchProgress", out var progress) &&
                        progress.Kind == ContractJsonKind.Object && TryFind(progress, "RuleSourceIdUsed", out var rule) &&
                        ResearchTimingRules.IsPaidReference(rule.Text);
                    bool previouslyBlueprint = TryFind(primary, DetachedRecognizedSaveStateSnapshot.BlueprintMember, out var blueprint)
                        && blueprint.Kind == ContractJsonKind.Object;
                    if (previouslyPaid != recognizedState.HasPaidResearch ||
                        CanonicalSaveSchemaVersions.HasIndependentResearchSlots(schema) &&
                        previouslyBlueprint != recognizedState.HasBlueprintResearch)
                        return Failure(ResearchTimingRules.StateInvalid);
                }
                var nextTime = time?.Successor ?? priorTime;
                bool hasTraps = CanonicalSaveSchemaVersions.HasTrapApparatus(schema);
                int canonicalMemberCount = hasTraps ? 11 : 10;
                int canonicalStart = primary.Fields.Count - canonicalMemberCount;
                if (trapActivation != null && (!hasTraps || !foregroundStage || trapRestoration != null ||
                    !trapActivation.Matches(currentBytes, livingDungeon))) return Failure(TrapActivationBoundary.Invalid);
                if (trapRestoration != null && (!hasTraps || !foregroundStage && time?.Settles != true &&
                    !(manualRun && CanonicalSaveSchemaVersions.HasMonsterInvestment(schema)) && !vacantRestoration))
                    return Failure(TrapRestorationRules.Invalid);
                if (settlement != null && !settlement.Matches(currentBytes, livingDungeon, limits.Canonical.Serialized))
                    return Failure("living.settlement.history_invalid");
                var retainedOwner = primary.Fields[canonicalStart + 7].Value;
                bool activated = retainedOwner.Fields[2].Value.Kind != ContractJsonKind.Null;
                bool unfinished = activated && retainedOwner.Fields[2].Value.Fields[2].Value.Text !=
                    retainedOwner.Fields[2].Value.Fields[3].Value.Text;
                bool pendingRecovery = priorTime.Episode != null;
                if (time?.ForegroundThrough.HasValue == true &&
                    livingDungeon?.Scheduler?.AcceptedThrough != time.ForegroundThrough.Value)
                    return Failure(RecoveryEpisode.Invalid);
                if (pendingRecovery && livingDungeon != null) {
                    long accepted = -1;
                    if (activated && !ContractJson.Long(retainedOwner.Fields[2].Value.Fields[2].Value, out accepted))
                        return Failure(RecoveryEpisode.Invalid);
                    if ((livingDungeon.Scheduler?.AcceptedThrough ?? -1) != accepted)
                        return Failure(LivingDungeonScheduling.Boundary);
                }
                if ((unfinished || pendingRecovery && time?.Settles != true) && livingDungeon == null)
                {
                    int start = canonicalStart;
                    if (!SerializeNode(primary.Fields[start].Value).AsSpan().SequenceEqual(spatial.Value.Authority) ||
                        !SerializeNode(primary.Fields[start + 1].Value).AsSpan().SequenceEqual(spatial.Value.Floors) ||
                        !SerializeNode(primary.Fields[start + 2].Value).AsSpan().SequenceEqual(spatial.Value.LifecycleAndOwnership) ||
                        investment != null || corridorContent != null || branchKnowledge != null || floorKnowledge != null || monsterContinuity != null)
                        return Failure(LivingDungeonScheduling.Boundary);
                }
                var writer = new ContractJsonWriter(limits.Canonical.Serialized);
                writer.Node(); writer.Token("{");
                WriteField(writer, root.Fields[0].Key, root.Fields[0].Value, true);
                WriteField(writer, root.Fields[1].Key, root.Fields[1].Value, false);
                writer.Token(","); writer.String("primary"); writer.Token(":");
                writer.Node(); writer.Token("{");

                int copiedBytes = 0, unknownBytes = 0, unknownCount = 0;
                bool first = true;
                IReadOnlyList<string> recognizedNames = RecognizedMembers(CanonicalSaveSchemaVersions.HasIndependentResearchSlots(schema));
                for (int nameIndex = 0; nameIndex < recognizedNames.Count; nameIndex++)
                {
                    string name = recognizedNames[nameIndex];
                    if (name == PhaseFiveSaveContracts.CorridorOwnerName ||
                        name == PhaseFiveSaveContracts.KnowledgeOwnerName ||
                        name == PhaseSixFloorKnowledge.OwnerName) continue;
                    byte[] valueBytes;
                    if (IsFrozenLegacySpatialMember(name) || recognizedState == null)
                    {
                        if (!TryFind(primary, name, out ContractJsonNode retained)) continue;
                        valueBytes = SerializeNode(retained);
                    }
                    else if (!recognizedState.TryGet(name, out valueBytes)) continue;
                    if (CanonicalSaveSchemaVersions.HasResearchTiming(schema) &&
                        recognizedState != null && (name == "researchPending" || name == "researchProgress") &&
                        TryFind(primary, name, out var priorResearch) && priorResearch.Kind == ContractJsonKind.Object)
                    {
                        valueBytes = MergeResearchExtensions(name, priorResearch, valueBytes, time?.Settles == true);
                        if (valueBytes == null) return Failure(ResearchTimingRules.StateInvalid);
                    }
                    if (name == DetachedRecognizedSaveStateSnapshot.BlueprintMember &&
                        recognizedState != null && TryFind(primary, name, out var priorBlueprint) &&
                        priorBlueprint.Kind == ContractJsonKind.Object)
                    {
                        valueBytes = MergeBlueprintResearch(priorBlueprint, valueBytes, time?.Settles == true);
                        if (valueBytes == null) return Failure(ResearchTimingRules.StateInvalid);
                    }
                    if (CanonicalSaveSchemaVersions.HasPreciseTime(schema) && name == "lastSavedUtcUnix")
                    {
                        var timestampIssues = new SpatialIssueCollector(limits.Canonical.Serialized.MaximumDiagnostics);
                        if (!ContractJson.TryParse(valueBytes, limits.Canonical.Serialized, timestampIssues, out var timestamp) ||
                            !TimeProvenance.TrySeconds(timestamp, out long supplied) ||
                            supplied != priorTime.AccountedBoundary.Seconds && supplied != nextTime.AccountedBoundary.Seconds)
                            return Failure(RecoveryEpisode.Invalid);
                        valueBytes = Encoding.UTF8.GetBytes(nextTime.AccountedBoundary.Seconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    }
                    if (settlement != null && name != "runHistory")
                    {
                        if (TryFind(primary, name, out var settlementPrior))
                            valueBytes = settlement.MergeRecognized(name, settlementPrior, valueBytes, limits.Canonical.Serialized);
                        else if (name != "completedObjectives" || !settlement.HasObjective(valueBytes)) continue;
                    }
                    if (recognizedState != null && (activated || livingDungeon?.IsDormant == false) && name == "runHistory" && TryFind(primary, name, out var priorHistory))
                    {
                        var historyIssues = new SpatialIssueCollector(limits.Canonical.Serialized.MaximumDiagnostics);
                        if (!ContractJson.TryParse(valueBytes, limits.Canonical.Serialized, historyIssues, out var nextHistory))
                            return Failure(LivingDungeonScheduling.Invalid);
                        if (!LivingDungeonScheduling.HistorySequence(priorHistory, out int oldValue) ||
                            !LivingDungeonScheduling.HistorySequence(nextHistory, out int nextValue) ||
                            nextValue < oldValue) return Failure(LivingDungeonScheduling.Invalid);
                        if (manualRun && (oldValue == int.MaxValue || nextValue != checked(oldValue + 1)))
                            return Failure(LivingDungeonScheduling.Invalid);
                        if (settlement != null)
                        {
                            if (manualRun || nextValue != oldValue || !settlement.MatchesHistory(valueBytes))
                                return Failure("living.settlement.history_invalid");
                        }
                        else if (!manualRun)
                        {
                            var expected = JsonUtility.FromJson<RunHistoryState>(Encoding.UTF8.GetString(SerializeNode(priorHistory)));
                            expected.NextRunSequence = nextValue;
                            if ((livingDungeon == null && nextValue != oldValue) ||
                                JsonUtility.ToJson(expected) != Encoding.UTF8.GetString(valueBytes)) return Failure(LivingDungeonScheduling.Invalid);
                        }
                        // Scheduling changes only the allocator. Preserve the other historical fields, nulls and extensions.
                        valueBytes = settlement != null ? settlement.Merge(priorHistory, nextHistory, limits.Canonical.Serialized)
                            : MergeHistory(priorHistory, nextHistory, manualRun);
                    }
                    if ((unfinished || pendingRecovery && time?.Settles != true) && livingDungeon == null && !LifecycleMember(name) &&
                        (!TryFind(primary, name, out var priorValue) || !SerializeNode(priorValue).AsSpan().SequenceEqual(valueBytes)))
                        return Failure(LivingDungeonScheduling.Boundary);
                    copiedBytes = Add(copiedBytes, valueBytes.Length,
                        limits.Whole.MaximumCopiedValueBytes);
                    WriteRawField(writer, name, valueBytes, first); first = false;
                }
                for (int index = 0; index < canonicalStart; index++)
                {
                    KeyValuePair<string, ContractJsonNode> field = primary.Fields[index];
                    if (Contains(recognizedNames, field.Key)) continue;
                    byte[] valueBytes = SerializeNode(field.Value);
                    unknownCount = Add(unknownCount, 1, limits.Whole.MaximumUnknownMembers);
                    unknownBytes = Add(unknownBytes, valueBytes.Length,
                        limits.Whole.MaximumUnknownMemberBytes);
                    WriteField(writer, field.Key, field.Value, first); first = false;
                }
                WriteRawField(writer, "canonicalSpatialAuthority", spatial.Value.Authority, first);
                WriteRawField(writer, "spatialFloors", spatial.Value.Floors, false);
                WriteRawField(writer, "structuralLifecycleAndOwnership",
                    spatial.Value.LifecycleAndOwnership, false);
                writer.Token(",\"structuralInvestment\":");
                if (investment != null) StructuralInvestment.Write(writer, investment);
                else DetachedCompleteSaveContract.WriteCanonicalNode(writer, primary.Fields[canonicalStart + 3].Value);
                writer.Token(","); writer.String(PhaseFiveSaveContracts.CorridorOwnerName); writer.Token(":");
                if (corridorContent != null) PhaseFiveSaveContracts.Write(writer, corridorContent);
                else DetachedCompleteSaveContract.WriteCanonicalNode(writer, primary.Fields[canonicalStart + 4].Value);
                writer.Token(","); writer.String(PhaseFiveSaveContracts.KnowledgeOwnerName); writer.Token(":");
                if (branchKnowledge != null) PhaseFiveSaveContracts.Write(writer, branchKnowledge);
                else DetachedCompleteSaveContract.WriteCanonicalNode(writer, primary.Fields[canonicalStart + 5].Value);
                writer.Token(","); writer.String(PhaseSixFloorKnowledge.OwnerName); writer.Token(":");
                if (floorKnowledge != null) PhaseSixFloorKnowledge.Write(writer, floorKnowledge);
                else DetachedCompleteSaveContract.WriteCanonicalNode(writer, primary.Fields[canonicalStart + 6].Value);
                writer.Token(","); writer.String(LivingDungeonContracts.OwnerName); writer.Token(":");
                if (livingDungeon != null) LivingDungeonContracts.Write(writer, livingDungeon);
                else DetachedCompleteSaveContract.WriteCanonicalNode(writer, primary.Fields[canonicalStart + 7].Value);
                writer.Token(","); writer.String(MonsterContinuity.Owner); writer.Token(":");
                // Explicit continuity avoids the general writer's reconciliation.
                // Only proof of these exact predecessor bytes replaces the repeated
                // validation; other callers keep fresh complete validation.
                bool reusePredecessor = foregroundStage && monsterContinuity != null &&
                    foregroundPredecessor?.Matches(this) == true;
                DetachedCompleteSaveValidationResult prior = null;
                if (!reusePredecessor) {
                    using (ForegroundQualificationMetrics.Trace(ForegroundQualificationMetrics.Boundary.PriorValidation))
                        prior = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(currentBytes, context);
                    if (!prior.IsValid) return Failure(MonsterRecoveryRules.Invalid);
                }
                var continuity = monsterContinuity ?? MonsterContinuity.Reconcile(prior.MonsterContinuity, prior.State, replacement, context.MonsterRecovery);
                MonsterContinuity.Write(writer, continuity);
                if (hasTraps)
                {
                    writer.Token(","); writer.String(TrapApparatusState.Owner); writer.Token(":");
                    var trapNode = primary.Fields[canonicalStart + 9].Value;
                    if (trapActivation != null)
                        trapActivation.After.Write(writer);
                    else if (trapRestoration != null)
                        trapRestoration.Write(writer);
                    else if (foregroundStage && trapPayments == null)
                        DetachedCompleteSaveContract.WriteCanonicalNode(writer, trapNode);
                    else
                    {
                        if (prior.TrapApparatus == null) return Failure(TrapApparatusState.Invalid);
                        var traps = prior.TrapApparatus.Reconcile(replacement, corridorContent ?? prior.CorridorContent, trapPayments);
                        traps.Write(writer);
                    }
                }
                // Every writer shares this seam. In legacy mode changing the seconds
                // advances the same boundary with an exact zero fraction; no resolver activates.
                if (schema == CanonicalSaveSchemaVersions.FrozenSchemaSixteen && recognizedState != null && recognizedState.TryGet("lastSavedUtcUnix", out var savedBytes))
                {
                    var timeIssues = new SpatialIssueCollector(limits.Canonical.Serialized.MaximumDiagnostics);
                    if (!ContractJson.TryParse(savedBytes, limits.Canonical.Serialized, timeIssues, out var savedNode) ||
                        !TimeProvenance.TrySeconds(savedNode, out long savedSeconds) || savedSeconds < priorTime.AccountedBoundary.Seconds)
                        return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
                }
                writer.Token(","); writer.String(TimeProvenance.Owner); writer.Token(":"); nextTime.Write(writer);
                writer.Token("}");

                for (int index = 3; index < root.Fields.Count; index++)
                {
                    KeyValuePair<string, ContractJsonNode> field = root.Fields[index];
                    byte[] valueBytes = SerializeNode(field.Value);
                    unknownCount = Add(unknownCount, 1, limits.Whole.MaximumUnknownMembers);
                    unknownBytes = Add(unknownBytes, valueBytes.Length,
                        limits.Whole.MaximumUnknownMemberBytes);
                    WriteField(writer, field.Key, field.Value, false);
                }
                writer.Token("}");
                byte[] candidate = writer.Finish();
                if (candidate.Length > limits.Whole.MaximumCandidateBytes)
                    return Failure(DetachedWholeSaveCandidateSerializer.WorkloadExceededReason);
                if (!RawSavePayloadClassifier.TryValidateWorkload(candidate, limits.Raw, out string rawReason))
                    return Failure(rawReason);
                DetachedCompleteSaveValidationResult validated;
                // Successful round-trip validation guarantees candidate bytes are
                // unchanged. This private session cannot escape a failed validation.
                var next = foregroundStage ? new DetachedCanonicalSaveSession(candidate, context, limits) : null;
                ForegroundPredecessor nextPredecessor = null;
                using (ForegroundQualificationMetrics.Trace(ForegroundQualificationMetrics.Boundary.CandidateValidation)) {
                    if (reusePredecessor) nextPredecessor = ForegroundPredecessor.Validate(next, context, out validated);
                    else validated = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(candidate, context);
                }
                if (validated.IsValid && livingDungeon?.Scheduler?.ProfileId == LivingDungeonForegroundConfig.TwoFloorProfileId) {
                    using var releaseDiagnostic = ForegroundQualificationMetrics.Trace(ForegroundQualificationMetrics.Boundary.ReleaseCheck);
                    // Fresh validation or the exact local proof supplies immutable
                    // predecessor party records. Keep the supported release readers
                    // and transaction-local authorization even when validation repeats less.
                    var profile = LivingDungeonContracts.Profile(livingDungeon, context.LivingDungeonProfiles);
                    foreach (var party in livingDungeon.Parties) {
                        var nextExecution = LivingDungeonContracts.Restore(party, profile, progression: context.MonsterRecovery.Progression);
                        try {
                            if (nextExecution.TransferGate?.ReleaseOrdinal >= 0) {
                                var old = reusePredecessor ? foregroundPredecessor.CopyParty(party.Sequence) :
                                    prior.LivingDungeon.Parties.SingleOrDefault(p => p.Sequence == party.Sequence);
                                bool alreadyReleased = false;
                                if (old != null) {
                                    var oldExecution = LivingDungeonContracts.Restore(old, profile, progression: context.MonsterRecovery.Progression);
                                    try {
                                        alreadyReleased = oldExecution.TransferGate?.ReleaseOrdinal >= 0;
                                        if (alreadyReleased && !RunSimulation.TransferCheckpointCodec.ControlBytes(oldExecution.TransferGate)
                                            .SequenceEqual(RunSimulation.TransferCheckpointCodec.ControlBytes(nextExecution.TransferGate)))
                                            return Failure("living.transfer.vacancy_unproven");
                                    }
                                    finally { oldExecution.Abandon(); }
                                }
                                if (!alreadyReleased && releases?.Allows(currentBytes, party) != true)
                                    return Failure("living.transfer.vacancy_unproven");
                            }
                        } finally { nextExecution.Abandon(); }
                    }
                }
                if (!validated.IsValid || !validated.CurrentTargetValidated)
                    return Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);
                return new DetachedCanonicalSaveSessionResult(next,
                    new DetachedCanonicalSaveSessionUpdate(validated.GetBytes(), validated.State), null, foregroundStage ? validated : null,
                    nextPredecessor);
            }
            catch (WorkloadException)
            { return Failure(DetachedWholeSaveCandidateSerializer.WorkloadExceededReason); }
            catch (ContractJsonBudgetException)
            { return Failure(DetachedWholeSaveCandidateSerializer.WorkloadExceededReason); }
            catch
            { return Failure(DetachedWholeSaveCandidateSerializer.UnknownMemberUnpreservableReason); }
        }

        private byte[] MergeBlueprintResearch(ContractJsonNode prior, byte[] nextBytes, bool settlesAbsence)
        {
            var issues = new SpatialIssueCollector(limits.Canonical.Serialized.MaximumDiagnostics);
            if (!ContractJson.TryParse(nextBytes, limits.Canonical.Serialized, issues, out var next)) return null;
            if (next.Kind == ContractJsonKind.Null) return nextBytes;
            if (!TryFind(prior, "Pending", out var priorPending) || !TryFind(prior, "Progress", out var priorProgress) ||
                !TryFind(next, "Pending", out var nextPending) || !TryFind(next, "Progress", out var nextProgress))
                return null;
            byte[] pending = MergeResearchExtensions("researchPending", priorPending, SerializeNode(nextPending), settlesAbsence);
            byte[] progress = MergeResearchExtensions("researchProgress", priorProgress, SerializeNode(nextProgress), settlesAbsence);
            if (pending == null || progress == null) return null;

            var writer = new ContractJsonWriter(limits.Canonical.Serialized);
            writer.Node(); writer.Token("{");
            WriteRawField(writer, "Pending", pending, true);
            WriteRawField(writer, "Progress", progress, false); writer.Token("}");
            return writer.Finish();
        }

        private byte[] MergeResearchExtensions(string name, ContractJsonNode prior, byte[] nextBytes, bool settlesAbsence)
        {
            var issues = new SpatialIssueCollector(limits.Canonical.Serialized.MaximumDiagnostics);
            if (!ContractJson.TryParse(nextBytes, limits.Canonical.Serialized, issues, out var next) ||
                next.Kind != ContractJsonKind.Object) return nextBytes;
            bool SameMember(string key) => TryFind(prior, key, out var previous) &&
                TryFind(next, key, out var replacement) && previous.Kind == replacement.Kind &&
                previous.Text == replacement.Text;
            bool sameProject = SameMember("ProjectId") && SameMember("SlotId");
            if (name == "researchProgress" && TryFind(prior, "RuleSourceIdUsed", out var source) &&
                ResearchTimingRules.IsPaidReference(source.Text) &&
                (!sameProject || !SameMember("RuleSourceIdUsed") || !SameMember("StartClosedThrough") ||
                    TryFind(prior, "UsesOfflineTiming", out _) &&
                    (!SameMember("UsesOfflineTiming") || !settlesAbsence && !SameMember("OfflineEligible100ns"))))
                return null;
            if (!sameProject) return nextBytes;

            var known = name == "researchProgress" ? DetachedRecognizedSaveStateSnapshot.ResearchProgressMembers
                : new[] { "SlotId", "ProjectId" };
            if (prior.Fields.All(field => known.Contains(field.Key, StringComparer.Ordinal))) return nextBytes;

            var writer = new ContractJsonWriter(limits.Canonical.Serialized);
            writer.Node(); writer.Token("{");
            bool first = true;
            foreach (var field in prior.Fields) {
                var value = field.Value;
                if (known.Contains(field.Key, StringComparer.Ordinal) && !TryFind(next, field.Key, out value)) continue;
                WriteField(writer, field.Key, value, first);
                first = false;
            }
            foreach (var field in next.Fields) {
                if (TryFind(prior, field.Key, out _)) continue;
                WriteField(writer, field.Key, field.Value, first);
                first = false;
            }
            writer.Token("}");
            return writer.Finish();
        }

        private byte[] SerializeNode(ContractJsonNode node)
        {
            var writer = new ContractJsonWriter(limits.Canonical.Serialized);
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, node);
            return writer.Finish();
        }

        private byte[] MergeHistory(ContractJsonNode prior, ContractJsonNode next, bool manualRun)
        {
            bool Changed(string key) => key == "NextRunSequence" || (manualRun && (key == "LatestOutcome" || key == "RecentOutcomes"));
            var writer = new ContractJsonWriter(limits.Canonical.Serialized); writer.Node(); writer.Token("{"); bool first = true;
            foreach (var field in prior.Fields)
            {
                var value = Changed(field.Key) && TryFind(next, field.Key, out var replacement) ? replacement : field.Value;
                WriteField(writer, field.Key, value, first); first = false;
            }
            foreach (var field in next.Fields)
                if (Changed(field.Key) && !TryFind(prior, field.Key, out _))
                { WriteField(writer, field.Key, field.Value, first); first = false; }
            writer.Token("}"); return writer.Finish();
        }

        internal DetachedCanonicalSaveSessionResult PrepareLivingDungeonReplacement(
            DetachedRecognizedSaveStateSnapshotResult recognized, DetachedCanonicalSpatialSaveState spatial,
            LivingDungeonState livingDungeon) => recognized?.IsSuccess == true
                ? PrepareReplacement(recognized.Snapshot, spatial, null, null, null, null, livingDungeon)
                : Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);

        internal DetachedCanonicalSaveSessionResult PrepareManualRunReplacement(
            DetachedRecognizedSaveStateSnapshotResult recognized, DetachedCanonicalSpatialSaveState spatial,
            StructuralInvestmentRecord[] investment, CorridorContentAuthority corridor,
            SharedBranchKnowledgeAuthority branch, SharedFloorKnowledgeAuthority floor,
            MonsterContinuityState monsters = null, TrapApparatusState traps = null) => recognized?.IsSuccess == true
                ? PrepareReplacement(recognized.Snapshot, spatial, investment, corridor, branch, floor, null, true, monsters,
                    trapRestoration: traps)
                : Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);

#if UNITY_EDITOR
        internal DetachedCanonicalSaveSessionResult PrepareDurableSettlementReplacement(
            DetachedRecognizedSaveStateSnapshotResult recognized, DetachedCompleteSaveValidationResult owned,
            LivingDungeonState livingDungeon, SharedBranchKnowledgeAuthority branch,
            SharedFloorKnowledgeAuthority floor, DurableSettlementHistory settlement) =>
            recognized?.IsSuccess == true && settlement != null
                ? PrepareReplacement(recognized.Snapshot, owned.State, null, null, branch, floor,
                    livingDungeon, settlement: settlement)
                : Failure("living.settlement.history_invalid");
#endif

        internal DetachedCanonicalSaveSessionResult PrepareForegroundReplacement(
            DetachedRecognizedSaveStateSnapshotResult recognized, DetachedCompleteSaveValidationResult owned,
            LivingDungeonState livingDungeon, MonsterContinuityState monsters,
            SharedBranchKnowledgeAuthority branch = null, SharedFloorKnowledgeAuthority floor = null,
            DurableSettlementHistory settlement = null, LivingDungeonForegroundLineage.ReleasePermit releases = null,
            CanonicalTimeTransition time = null, ForegroundPredecessor predecessor = null,
            TrapActivationBoundary trapActivation = null, TrapApparatusState trapRestoration = null) => recognized?.IsSuccess == true
                ? PrepareReplacement(recognized.Snapshot, owned.State, null, null, branch, floor,
                    livingDungeon, monsterContinuity: monsters, settlement: settlement, foregroundStage: true, releases: releases, time: time,
                    foregroundPredecessor: predecessor, trapActivation: trapActivation, trapRestoration: trapRestoration)
                : Failure(DetachedWholeSaveCandidateSerializer.CandidateInvalidReason);

        internal DetachedCanonicalSaveSessionResult PrepareRecoveryReplacement(
            DetachedRecognizedSaveStateSnapshotResult recognized, DetachedCompleteSaveValidationResult owned,
            CanonicalTimeTransition time, MonsterContinuityState settledMonsters = null,
            TrapApparatusState restoredTraps = null) =>
            recognized?.IsSuccess == true && time != null && (settledMonsters == null || time.Settles)
                // A classification/entry publication changes only the checked
                // provenance owner and its W seconds. Copy the exact predecessor
                // gameplay fields, including the accepted closed prefix, rather
                // than normalizing them through a runtime projection.
                ? PrepareReplacement(time.Settles ? recognized.Snapshot : null, owned.State, null, null, null, null,
                    monsterContinuity: settledMonsters, time: time, trapRestoration: restoredTraps)
                : Failure(RecoveryEpisode.Invalid);

        private static void WriteField(ContractJsonWriter writer, string key,
            ContractJsonNode value, bool first)
        {
            if (!first) writer.Token(",");
            writer.String(key); writer.Token(":");
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, value);
        }

        private void WriteRawField(ContractJsonWriter writer, string key, byte[] value, bool first)
        {
            if (!first) writer.Token(",");
            var issues = new SpatialIssueCollector(limits.Canonical.Serialized.MaximumDiagnostics);
            if (!ContractJson.TryParse(value, limits.Canonical.Serialized, issues, out ContractJsonNode node))
                throw new InvalidOperationException();
            writer.String(key); writer.Token(":");
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, node);
        }

        private static int Add(int current, int addition, int maximum)
        {
            if (addition > maximum - current) throw new WorkloadException();
            return current + addition;
        }

        private static bool Contains(IReadOnlyList<string> values, string value)
        { for (int index = 0; index < values.Count; index++) if (values[index] == value) return true; return false; }

        internal static IReadOnlyList<string> RecognizedMembers(bool hasIndependentResearch) => hasIndependentResearch
            ? RawSavePayloadClassifier.RecognizedSaveDataMemberNames.Append(DetachedRecognizedSaveStateSnapshot.BlueprintMember).ToArray()
            : RawSavePayloadClassifier.RecognizedSaveDataMemberNames;

        internal static bool IsLiveRecognizedMember(string name) =>
            (name == DetachedRecognizedSaveStateSnapshot.BlueprintMember ||
                Contains(RawSavePayloadClassifier.RecognizedSaveDataMemberNames, name)) &&
            !IsFrozenLegacySpatialMember(name) &&
            name != PhaseFiveSaveContracts.CorridorOwnerName &&
            name != PhaseFiveSaveContracts.KnowledgeOwnerName &&
            name != PhaseSixFloorKnowledge.OwnerName;

        private static bool IsFrozenLegacySpatialMember(string name) =>
            name == "mvpDungeonPlacements" || name == "mvpDungeonFloorLayout" ||
            name == "mvpRoomSlotAssignments";

        private static bool LifecycleMember(string name) => name == "lastSavedUtcUnix" ||
            name == "lastPausedUtcUnix" || name == "lastResumedUtcUnix" || name == "lastKnownAppState";

        private static bool TryFind(ContractJsonNode parent, string name, out ContractJsonNode value)
        {
            for (int index = 0; index < parent.Fields.Count; index++)
                if (parent.Fields[index].Key == name) { value = parent.Fields[index].Value; return true; }
            value = null; return false;
        }

        private static bool SameLimits(CanonicalSpatialSerializationLimits left,
            CanonicalSpatialSerializationLimits right) =>
            left.Serialized.MaximumInputBytes == right.Serialized.MaximumInputBytes &&
            left.Serialized.MaximumParsedNodes == right.Serialized.MaximumParsedNodes &&
            left.Serialized.MaximumCollectionRecords == right.Serialized.MaximumCollectionRecords &&
            left.Serialized.MaximumStringCharacters == right.Serialized.MaximumStringCharacters &&
            left.Serialized.MaximumDiagnostics == right.Serialized.MaximumDiagnostics &&
            left.Spatial.MaximumRecords == right.Spatial.MaximumRecords &&
            left.Spatial.MaximumMaterializedTiles == right.Spatial.MaximumMaterializedTiles;

        private static DetachedCanonicalSaveSessionResult Failure(string reason) =>
            new DetachedCanonicalSaveSessionResult(null, null, reason);
        private sealed class WorkloadException : Exception { }
    }
}
