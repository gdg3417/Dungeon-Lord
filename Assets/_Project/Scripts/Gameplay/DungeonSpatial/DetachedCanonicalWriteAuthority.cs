using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using DungeonBuilder.M0.Economy;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public sealed class DetachedCanonicalWriteResult
    {
        private readonly byte[] persistedBytes;
        internal DetachedCanonicalWriteResult(bool success, string reason, bool noOp, bool roomEffect,
            byte[] bytes, DetachedCanonicalSaveSession session,
            DetachedCompleteSaveValidationResult validation, SaveData runtime, double recoveryManaSpent = 0)
        {
            IsSuccess = success; Reason = reason; IsNoOp = noOp;
            ApplyExplicitRoomEffect = roomEffect;
            persistedBytes = bytes == null ? null : (byte[])bytes.Clone();
            Session = session; Validation = validation; RuntimeProjection = runtime;
            RecoveryManaSpent = recoveryManaSpent;
        }
        public bool IsSuccess { get; }
        public string Reason { get; }
        public bool IsNoOp { get; }
        public bool ApplyExplicitRoomEffect { get; }
        public DetachedCanonicalSaveSession Session { get; }
        public DetachedCompleteSaveValidationResult Validation { get; }
        public SaveData RuntimeProjection { get; }
        public double RecoveryManaSpent { get; }
        public double MandatoryHealingManaSpent => RecoveryManaSpent - OptionalHealingManaSpent;
        public double OptionalHealingManaSpent { get; internal set; }
        internal double TrapRestorationManaSpent { get; set; }
        internal RecoveryGrantReceipt RecoveryReceipt { get; set; }
        public string ForegroundAdmissionReason { get; internal set; }
        public byte[] GetPersistedBytes() => persistedBytes == null ? null : (byte[])persistedBytes.Clone();
    }

    /// <summary>
    /// Complete-save writer. It prepares detached state, atomically persists exact session
    /// bytes, verifies durable readback, and only then creates a new runtime projection.
    /// </summary>
    public sealed partial class DetachedCanonicalWriteAuthority
    {
        public const string AtomicSaveFailedReason = "gd66.write.atomic_save_failed";
        public const string RecoveryRequiredReason = "gd66.transaction.recovery_failed";
        public const string OfflineStaleSessionReason = "mana.passive_offline.stale_session";
        private readonly ProductionSpatialContentSnapshot production;
        private readonly SpatialLayoutCompatibilitySnapshot compatibility;
        private readonly RunSimulationConfig configuration;
        private readonly LootConfig runLoot;
        private readonly DetachedCurrentTargetValidationContext context;
        private readonly SaveSpatialMigrationLimitsProfile limits;
        private readonly StructuralContentRemovalPolicySnapshot removalPolicy;
        private readonly StructuralEconomySnapshot economy;
        private readonly ContentAcquisitionEconomySnapshot acquisition;
        private readonly BasicBranchingResearchSnapshot branchingResearch;
        private readonly FloorConstructionProfileSnapshot floorConstructionProfiles;
        private readonly FloorConstructionResearchSnapshot floorConstructionResearch;
        private readonly FormulaModifier[] economyModifiers;
        private readonly bool recoveryBindingsValid = true;
        internal Action<DetachedCanonicalSaveSession, DetachedCanonicalSaveSession, TimeProvenance> CandidatePrepared;
        internal Action<DetachedCanonicalWriteResult> PublicationObserved;

        public DetachedCanonicalWriteAuthority(ProductionSpatialContentSnapshot production,
            SpatialLayoutCompatibilitySnapshot compatibility, RunSimulationConfig configuration,
            DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits,
            StructuralContentRemovalPolicySnapshot removalPolicy = null, StructuralEconomySnapshot economy = null,
            IReadOnlyList<FormulaModifier> economyModifiers = null, ContentAcquisitionEconomySnapshot acquisition = null,
            BasicBranchingResearchSnapshot branchingResearch = null,
            FloorConstructionProfileSnapshot floorConstructionProfiles = null,
            FloorConstructionResearchSnapshot floorConstructionResearch = null, LootConfig runLoot = null)
        {
            this.production = production; this.compatibility = compatibility; this.runLoot = runLoot;
            this.configuration = configuration; this.context = context; this.limits = limits;
            this.removalPolicy = removalPolicy;
            this.economy = economy;
            this.acquisition = acquisition;
            this.branchingResearch = branchingResearch;
            this.floorConstructionProfiles = floorConstructionProfiles;
            this.floorConstructionResearch = floorConstructionResearch;
            this.economyModifiers = economyModifiers?.ToArray() ?? Array.Empty<FormulaModifier>();
            if (CanonicalSaveSchemaVersions.HasPreciseTime(CanonicalSaveSchemaVersions.CurrentWritableTarget)) {
                var bound = context?.RecoveryInputs;
                recoveryBindingsValid = bound != null && ReferenceEquals(production, context.Production) &&
                    compatibility != null && compatibility.CanonicalBytes.AsSpan().SequenceEqual(context.Compatibility.CanonicalBytes) &&
                    ReferenceEquals(configuration, bound.Configuration) &&
                    (runLoot == null || ReferenceEquals(runLoot, bound.Loot)) && (economy == null || ReferenceEquals(economy, bound.Economy));
                if (bound != null) { this.runLoot = bound.Loot; this.economy = bound.Economy; }
            }
        }

        public DetachedCanonicalWriteResult ConstructFloor(string activePath,
            ISpatialMigrationFileSystem fileSystem, DetachedCanonicalSaveSession session,
            SaveData currentRuntime, FloorConstructionPreview preview)
        {
            if (fileSystem == null || session == null || currentRuntime?.structureRuntime == null ||
                preview?.Profile == null || string.IsNullOrWhiteSpace(preview.BaselineFingerprint) ||
                floorConstructionProfiles == null || floorConstructionResearch == null)
                return Failure(FloorConstructionService.InvalidContextReason);
            DetachedCompleteSaveValidationResult owned = ValidateSession(session);
            if (owned?.IsValid != true || !owned.CurrentTargetValidated ||
                !StructuralEditService.TryFingerprint(owned.State, limits.Canonical, out string fingerprint) ||
                !string.Equals(fingerprint, preview.BaselineFingerprint, StringComparison.Ordinal))
                return Failure(FloorConstructionService.StalePreviewReason);
            try
            {
                if (!session.GetCurrentBytes().SequenceEqual(fileSystem.ReadAllBytes(activePath)))
                    return Failure(FloorConstructionService.StalePreviewReason);
            }
            catch (Exception) { return Failure(AtomicSaveFailedReason); }

            FloorConstructionPreview refreshed = FloorConstructionService.Preview(owned.State,
                currentRuntime, currentRuntime.completedResearch, floorConstructionProfiles,
                floorConstructionResearch, production, configuration, limits.Canonical);
            if (!refreshed.IsCommittable || !refreshed.Profile.Matches(preview.Profile) ||
                refreshed.FloorInstanceId != preview.FloorInstanceId)
                return Failure(refreshed.Reason ?? FloorConstructionService.StalePreviewReason);

            string payment = FloorConstructionService.PreparePayment(refreshed, currentRuntime.structureRuntime.ManaReserve,
                owned.Investment, out double resultingMana, out var investment);
            if (payment != null) return Failure(payment);
            DetachedRecognizedSaveStateSnapshotResult snapshot =
                DetachedRecognizedSaveStateSnapshot.CaptureWithMana(currentRuntime, resultingMana, limits);
            if (!snapshot.IsSuccess) return Failure(snapshot.Reason);
            DetachedCanonicalSaveSessionResult prepared = session.PrepareLiveReplacement(snapshot,
                refreshed.Candidate, investment, owned.CorridorContent, owned.BranchKnowledge);
            return PrepareAndPersist(activePath, fileSystem, session, prepared, false, ordinarySpend: refreshed.Profile.ConstructionMana > 0);
        }

        public DetachedCanonicalWriteResult Execute(string activePath,
            ISpatialMigrationFileSystem fileSystem, DetachedCanonicalSaveSession session,
            DetachedCanonicalSpatialSaveState currentState, SaveData currentRuntime,
            DetachedCanonicalMutationRequest request)
        {
            if (currentState == null) return Failure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
            DetachedCompleteSaveValidationResult owned = ValidateSession(session);
            if (owned == null || !owned.IsValid || !CanonicalEqual(currentState, owned.State))
                return Failure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
            return Execute(activePath, fileSystem, session, currentRuntime, request);
        }

        public DetachedCanonicalWriteResult Execute(string activePath,
            ISpatialMigrationFileSystem fileSystem, DetachedCanonicalSaveSession session,
            SaveData currentRuntime, DetachedCanonicalMutationRequest request)
        {
            if (fileSystem == null || session == null || currentRuntime == null ||
                context == null || limits == null || production == null || compatibility == null ||
                configuration == null) return Failure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
            DetachedCompleteSaveValidationResult owned = ValidateSession(session);
            if (owned == null || !owned.IsValid || !owned.CurrentTargetValidated)
                return Failure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
            if (request?.Kind == DetachedCanonicalMutationKind.RedeployReturnedContent ||
                request?.Kind == DetachedCanonicalMutationKind.CorridorContentRedeployment ||
                request?.Kind == DetachedCanonicalMutationKind.UnassignContent ||
                request?.Kind == DetachedCanonicalMutationKind.OptionalBranchRemoval ||
                ContentAcquisitionEconomySnapshot.IsAcquisition(request))
            {
                // Ownership moves and purchases require a current session even when an old
                // request would reproduce candidate bytes accepted by the general retry path.
                try
                {
                    if (!session.GetCurrentBytes().SequenceEqual(fileSystem.ReadAllBytes(activePath)))
                        return Failure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
                }
                catch (Exception)
                { return Failure(AtomicSaveFailedReason); }
            }
            DetachedCanonicalMutationResult mutation = DetachedCanonicalSpatialMutation.Prepare(owned.State,
                request, production, compatibility, configuration, limits.Canonical, removalPolicy,
                owned.CorridorContent, owned.BranchKnowledge, currentRuntime.completedResearch,
                branchingResearch, context.RoomContentOccupancy,
                context.RecoveryInputs?.TrapPermission(owned.CompletedResearch));
            if (mutation.IsNoOp) return new DetachedCanonicalWriteResult(false, mutation.Reason, true,
                false, null, null, null, null);
            if (!mutation.IsSuccess) return Failure(mutation.Reason);
            StructuralInvestmentRecord[] investment = owned.Investment;
            bool ordinarySpend = false;
            Dictionary<string, double> trapPayments = null;
            MonsterContinuityState monsters = null;
            DetachedRecognizedSaveStateSnapshotResult snapshot;
            if (StructuralEconomyService.IsStructural(request))
            {
                var priced = StructuralEconomyService.Prepare(owned.State, mutation.State, owned.Investment,
                    currentRuntime.structureRuntime?.ManaReserve ?? double.NaN, economy,
                    StructuralEconomyService.Operation(request), StructuralEconomyService.Target(request), economyModifiers);
                if (!priced.IsAffordable) return Failure(priced.Reason);
                investment = priced.Investment;
                ordinarySpend = priced.Cost > 0;
                snapshot = DetachedRecognizedSaveStateSnapshot.CaptureWithMana(currentRuntime, priced.ResultingMana, limits);
            }
            else if (request.Kind == DetachedCanonicalMutationKind.RedeployReturnedContent ||
                request.Kind == DetachedCanonicalMutationKind.CorridorContentRedeployment ||
                request.Kind == DetachedCanonicalMutationKind.UnassignContent)
            {
                // Moving owned content changes neither the wallet nor the structural ledger.
                snapshot = DetachedRecognizedSaveStateSnapshot.Capture(currentRuntime, limits);
            }
            else
            {
                // Implicit compatibility geometry gains zero structural basis; content spending
                // never becomes structural investment. Migration reconstruction uses other paths.
                var prior = investment.ToDictionary(r => r.StructureId, StringComparer.Ordinal);
                if (prior.Keys.Except(StructuralInvestment.Ids(mutation.State), StringComparer.Ordinal).Any())
                    return Failure(StructuralEconomyService.InvalidReason);
                investment = StructuralInvestment.Zero(mutation.State).Select(r =>
                    prior.TryGetValue(r.StructureId, out var retained) ? retained.Copy() : r).ToArray();
                if (ContentAcquisitionEconomySnapshot.IsAcquisition(request))
                {
                    if (acquisition == null || !acquisition.TryPrice(request.CategoryId, request.OptionId, out double price))
                        return Failure(ContentAcquisitionEconomySnapshot.InvalidReason);
                    double mana = currentRuntime.structureRuntime?.ManaReserve ?? double.NaN;
                    if (!StructuralEconomySnapshot.Nonnegative(mana))
                        return Failure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
                    if (mana < price) return Failure(ContentAcquisitionEconomySnapshot.InsufficientReason);
                    ordinarySpend = price > 0;
                    snapshot = DetachedRecognizedSaveStateSnapshot.CaptureWithMana(currentRuntime, mana - price, limits);
                    if (request.CategoryId == CanonicalSpatialSaveContracts.TrapCategoryId)
                    {
                        var installed = owned.TrapApparatus.NewDeployments(mutation.State,
                            mutation.CorridorContent ?? owned.CorridorContent).ToArray();
                        if (installed.Length != 1 || installed[0].OptionId != request.OptionId)
                            return Failure(TrapApparatusState.Invalid);
                        trapPayments = new Dictionary<string, double>(StringComparer.Ordinal) { [installed[0].AssignmentId] = price };
                    }
                    else if (request.CategoryId == CanonicalSpatialSaveContracts.MonsterCategoryId && owned.MonsterContinuity.HasInvestment)
                    {
                        string reason = MonsterDraftEconomy.Apply(owned, mutation.State, Array.Empty<MonsterDraftIntent>(),
                            context.MonsterRecovery, acquisition, _ => false, out monsters, out _, out _);
                        if (reason != null) return Failure(reason);
                    }
                }
                else snapshot = DetachedRecognizedSaveStateSnapshot.Capture(currentRuntime, limits);
            }
            if (!snapshot.IsSuccess) return Failure(snapshot.Reason);
            DetachedCanonicalSaveSessionResult prepared =
                session.PrepareLiveReplacement(snapshot, mutation.State, investment,
                    mutation.CorridorContent, mutation.BranchKnowledge, monsterContinuity: monsters, trapPayments: trapPayments);
            return PrepareAndPersist(activePath, fileSystem, session, prepared, mutation.ApplyExplicitRoomEffect, ordinarySpend);
        }

        internal DetachedCanonicalWriteResult UndoRenovation(string activePath,
            ISpatialMigrationFileSystem fileSystem, DetachedCanonicalSaveSession session, SaveData currentRuntime,
            DetachedCanonicalSpatialSaveState previous, StructuralInvestmentRecord[] investment,
            string expectedFingerprint, double paid)
        {
            var owned = ValidateSession(session);
            if (owned?.IsValid != true || !StructuralEditService.TryFingerprint(owned.State, limits.Canonical,
                out string actual) || actual != expectedFingerprint || currentRuntime?.structureRuntime == null)
                return Failure(StructuralEconomyService.UndoUnavailableReason);
            var snapshot = DetachedRecognizedSaveStateSnapshot.CaptureWithMana(currentRuntime,
                currentRuntime.structureRuntime.ManaReserve + paid, limits);
            if (!snapshot.IsSuccess) return Failure(snapshot.Reason);
            return PrepareAndPersist(activePath, fileSystem, session,
                session.PrepareLiveReplacement(snapshot, previous, investment), false);
        }

        public DetachedCanonicalWriteResult SaveRecognizedState(string activePath,
            ISpatialMigrationFileSystem fileSystem, DetachedCanonicalSaveSession session,
            SaveData currentRuntime) => SaveRecognizedStateCore(activePath, fileSystem, session, currentRuntime, false);

        internal DetachedCanonicalWriteResult SaveResearchState(string activePath,
            ISpatialMigrationFileSystem fileSystem, DetachedCanonicalSaveSession session, SaveData currentRuntime) =>
            SaveRecognizedStateCore(activePath, fileSystem, session, currentRuntime, true);

        private DetachedCanonicalWriteResult SaveRecognizedStateCore(string activePath,
            ISpatialMigrationFileSystem fileSystem, DetachedCanonicalSaveSession session,
            SaveData currentRuntime, bool researchTransition)
        {
            if (fileSystem == null || session == null || currentRuntime == null || context == null ||
                limits == null || production == null || compatibility == null || configuration == null)
                return Failure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
            DetachedCompleteSaveValidationResult owned = ValidateSession(session);
            if (owned == null || !owned.IsValid || !owned.CurrentTargetValidated || currentRuntime == null)
                return Failure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
            DetachedRecognizedSaveStateSnapshotResult snapshot =
                DetachedRecognizedSaveStateSnapshot.Capture(currentRuntime, limits);
            if (!snapshot.IsSuccess) return Failure(snapshot.Reason);
            var prepared = researchTransition
                ? session.PrepareResearchReplacement(snapshot, owned.State)
                : session.PrepareLiveReplacement(snapshot, owned.State);
            return PrepareAndPersist(activePath, fileSystem, session, prepared, false);
        }

        public DetachedCanonicalWriteResult CommitPhaseFiveBRun(string activePath,
            ISpatialMigrationFileSystem fileSystem, DetachedCanonicalSaveSession session,
            SaveData currentRuntime, DungeonBuilder.M0.Gameplay.RunSimulation.RunSimulationService simulation,
            string postureId, long savedUtcUnix)
        {
            const string invalid = "branch.run.invalid_state";
            if (fileSystem == null || currentRuntime?.structureRuntime == null || currentRuntime.runHistory == null ||
                simulation == null || context == null || limits == null || production == null) return Failure(invalid);
            DetachedCompleteSaveValidationResult owned;
            try
            {
                owned = ValidateSession(session);
                if (owned?.CurrentTargetValidated != true || !owned.IsValid ||
                    CanonicalMvpRouteProjection.InspectWithProductionContent(currentRuntime, production).AuthorityState !=
                        CanonicalMvpRuntimeAuthorityState.ValidatedCanonical ||
                    !CanonicalEqual(currentRuntime.validatedCanonicalSpatialState, owned.State)) return Failure(invalid);
            }
            catch { return Failure(invalid); }
            if (owned.LivingDungeon?.IsDormant == false &&
                (!owned.LivingDungeon.IsClosed || !LivingDungeonScheduling.AllocatorValid(currentRuntime.runHistory, owned.LivingDungeon, true)))
                return Failure(LivingDungeonScheduling.Invalid);
            if (context.RecoveryInputs?.TrapRestoration != null && context.RecoveryInputs.Progression == null)
            {
                var active = owned.State.Floors.Where(floor => floor.ActivationState == FloorActivationState.Active)
                    .Select(floor => floor.FloorInstanceId).ToHashSet(StringComparer.Ordinal);
                if (TrapApparatusState.Deployed(owned.State, owned.CorridorContent).Any(trap => active.Contains(trap.FloorId)))
                    return Failure("living.foreground.admission_unavailable");
            }
            try
            {
                if (!session.GetCurrentBytes().SequenceEqual(fileSystem.ReadAllBytes(activePath)))
                    return Failure("branch.run.stale_session");
            }
            catch { return Failure(AtomicSaveFailedReason); }
            SaveData candidate;
            TrapApparatusState manualTraps = null;
            double recoverySpent = 0, optionalSpent = 0, restorationSpent = 0;
            try
            {
                candidate = UnityEngine.JsonUtility.FromJson<SaveData>(UnityEngine.JsonUtility.ToJson(currentRuntime));
                if (currentRuntime.researchPending == null) candidate.researchPending = null;
                if (currentRuntime.researchProgress == null) candidate.researchProgress = null;
                if (currentRuntime.researchBlueprint == null) candidate.researchBlueprint = null;
                if (currentRuntime.lastOfflineSummary == null) candidate.lastOfflineSummary = null;
                DungeonBuilder.M0.Gameplay.RunSimulation.RunTransientEvidence.Retain(currentRuntime, candidate);
                candidate.validatedCanonicalSpatialState = owned.State;
                candidate.canonicalSpatialAuthority = owned.State.Authority; candidate.spatialFloors = owned.State.Floors;
                candidate.corridorContent = owned.CorridorContent; candidate.sharedBranchKnowledge = owned.BranchKnowledge;
                candidate.sharedFloorKnowledge = owned.FloorKnowledge;
                candidate.livingDungeon = owned.LivingDungeon;
                candidate.monsterContinuity = owned.MonsterContinuity.Copy();
                candidate.lastSavedUtcUnix = savedUtcUnix;
                if (context.RecoveryInputs?.ActiveMana != null)
                {
                    if (!CanonicalMvpRouteProjection.TryPublishValidated(owned, production, out var predecessor, out _) ||
                        candidate.structureRuntime.ManaReserve != predecessor.structureRuntime.ManaReserve ||
                        candidate.structureRuntime.Heat != predecessor.structureRuntime.Heat)
                        return Failure(ActiveManaRules.Invalid);
                }
                if (context.RecoveryInputs?.Progression != null)
                    manualTraps = CalculateManualActualRun(candidate, owned, simulation, postureId,
                        out recoverySpent, out optionalSpent, out restorationSpent);
                else
                    simulation.CalculatePhaseFiveBRun(candidate, owned, production, postureId, limits.Canonical, context.RecoveryInputs);
                var completed = candidate.runHistory.LatestOutcome;
                if (DungeonBuilder.M0.Gameplay.RunSimulation.CombatC0Diagnostics.IsCombatC2(completed))
                {
                    var records = candidate.monsterContinuity.Records.ToDictionary(r => r.AssignmentId, StringComparer.Ordinal);
                    foreach (var monster in completed.CombatMonsters)
                    {
                        var record = records[monster.AssignmentId];
                        if (record.Health != monster.InitialHealth || record.RevivalRequired != monster.InitialRevivalRequired)
                            return Failure(MonsterRecoveryRules.Invalid);
                        record.Health = monster.Health; record.RevivalRequired = monster.RevivalRequired;
                    }
                }
                if (!StructuralEditService.TryFingerprint(owned.State, limits.Canonical, out var presentationFingerprint))
                    return Failure(invalid);
                RecordLayoutFingerprint(candidate, presentationFingerprint);
                if (!DungeonBuilder.M0.Gameplay.RunSimulation.RunTransientEvidence.TryCorridorFingerprint(
                    candidate.runHistory.LatestOutcome, owned.CorridorContent, limits.Canonical, out var corridorFingerprint))
                    return Failure(invalid);
                RecordCorridorFingerprint(candidate, corridorFingerprint);
            }
            catch (Exception error)
            {
                string reason = error.Message;
                return Failure(reason == "living.foreground.admission_unavailable" ||
                    reason == DungeonBuilder.M0.Gameplay.RunSimulation.BranchRunWorkload.WorkloadExceeded ||
                    reason == DungeonBuilder.M0.Gameplay.RunSimulation.BranchDecisionResolver.InvalidConfiguration ||
                    reason == DungeonBuilder.M0.Gameplay.RunSimulation.PhaseFiveBRouteProjection.InvalidRoute ? reason : invalid);
            }
            var snapshot = DetachedRecognizedSaveStateSnapshot.Capture(candidate, limits);
            if (!snapshot.IsSuccess) return Failure(snapshot.Reason);
            var result = PrepareAndPersist(activePath, fileSystem, session,
                session.PrepareManualRunReplacement(snapshot, owned.State, owned.Investment,
                    owned.CorridorContent, candidate.sharedBranchKnowledge,
                    candidate.sharedFloorKnowledge, candidate.monsterContinuity, manualTraps), false,
                recover: manualTraps == null, preparedRecoveryManaSpent: recoverySpent,
                preparedOptionalHealingManaSpent: optionalSpent, preparedTrapRestorationManaSpent: restorationSpent,
                restorationAlreadyApplied: manualTraps != null);
            if (result.IsSuccess)
            {
                result.TrapRestorationManaSpent = restorationSpent;
                DungeonBuilder.M0.Gameplay.RunSimulation.RunTransientEvidence.Retain(candidate, result.RuntimeProjection);
            }
            return result;
        }

        private TrapApparatusState CalculateManualActualRun(SaveData candidate, DetachedCompleteSaveValidationResult owned,
            RunSimulationService simulation, string postureId, out double recoverySpent, out double optionalSpent,
            out double restorationSpent)
        {
            var inputs = context.RecoveryInputs;
            var rules = inputs.Progression.Combat;
            int sequence = Math.Max(1, candidate.runHistory.NextRunSequence);
            var snapshot = ActiveFloorRunSnapshot.Create(owned, production, configuration, limits.Canonical, runLoot, null,
                candidate, postureId, inputs.TrapPermission(owned.CompletedResearch), owned.MonsterContinuity);
            var occupied = OccupiedFloors(owned);
            if (occupied.Contains(snapshot.Floors[0].FloorInstanceId))
                throw new InvalidOperationException("living.foreground.admission_unavailable");
            snapshot.BindActiveMana(rules.Identity);
            var policy = inputs.TwoFloor;
            var profile = policy.CreateProfile(limits.Canonical.ForSchema(13).Serialized);
            var execution = simulation.AdmitActualCombat(sequence, snapshot, policy.Timing, rules, profile,
                policy.MaximumBoundaryEvents, out _);
            var traps = owned.TrapApparatus;
            try
            {
                execution.PresentationSteps = new List<RunStep>();
                while (!execution.IsTerminal)
                {
                    long due = execution.NextDueTime() ?? throw new InvalidOperationException("branch.run.invalid_state");
                    if (execution.AnnouncedAction == RunStepKind.FloorTransfer && occupied.Contains(execution.TransferDestination))
                        throw new InvalidOperationException("living.foreground.admission_unavailable");
                    if (execution.AnnouncedTrap != null)
                    {
                        execution.AdvanceCanonicalTrapBoundary(due, captured => traps.Authorize(captured, owned.State, owned.CorridorContent));
                        var decision = execution.TrapDecisions.Last();
                        if (decision.Authorized) traps = traps.SetReady(decision.AssignmentId, false);
                    }
                    else execution.AdvanceThrough(due, 1, execution.NextOrdinal);
                }
                var outcome = execution.TakeOutcome();
                var reconciled = LivingDungeonForegroundReconciliation.Apply(execution, outcome, owned.MonsterContinuity,
                    owned.State, context.MonsterRecovery);
                inputs.ActiveMana.Stage(candidate, outcome, configuration, inputs.Passive, inputs.Economy, execution);
                LivingDungeonOutcomeConsequences.Apply(candidate, owned, execution, outcome, configuration, production, limits.Canonical);
                candidate.runHistory.NextRunSequence = checked(sequence + 1);
                candidate.monsterContinuity = reconciled;

                var restoration = MonsterContinuity.RestoreVacant(reconciled, owned.State, context.MonsterRecovery,
                    candidate.structureRuntime.ManaReserve, occupied, inputs.TrapRestoration, traps, owned.CorridorContent);
                recoverySpent = restoration.MonsterHealing;
                optionalSpent = restoration.OptionalHealing;
                restorationSpent = restoration.TrapRestoration;
                candidate.structureRuntime.ManaReserve = restoration.Wallet;
                return restoration.Traps;
            }
            finally { execution.Abandon(); }
        }

        internal DetachedCanonicalWriteResult SaveQaMana(string activePath,
            ISpatialMigrationFileSystem fileSystem, DetachedCanonicalSaveSession session,
            SaveData currentRuntime, bool fillToCapacity)
        {
            if (economy == null) return Failure(StructuralEconomyService.InvalidReason);
            if (fileSystem == null || context == null || limits == null || production == null ||
                compatibility == null || configuration == null || currentRuntime?.structureRuntime == null)
                return Failure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
            var owned = ValidateSession(session);
            if (owned?.IsValid != true || !owned.CurrentTargetValidated ||
                !StructuralEconomySnapshot.Nonnegative(currentRuntime.structureRuntime.ManaReserve))
                return Failure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
            double mana = fillToCapacity
                ? Math.Max(currentRuntime.structureRuntime.ManaReserve, economy.ManaCapacity) : 0;
            var snapshot = DetachedRecognizedSaveStateSnapshot.CaptureWithMana(currentRuntime, mana, limits);
            if (!snapshot.IsSuccess) return Failure(snapshot.Reason);
            return PrepareAndPersist(activePath, fileSystem, session,
                session.PrepareLiveReplacement(snapshot, owned.State, owned.Investment), false);
        }

        internal DetachedCanonicalWriteResult SaveOfflinePassiveMana(string activePath,
            ISpatialMigrationFileSystem fileSystem, DetachedCanonicalSaveSession session,
            SaveData currentRuntime, double resultingMana, long sourceSavedUtcUnix,
            long observedCurrentUtcUnix)
        {
            if (economy == null || fileSystem == null || session == null || context == null ||
                limits == null || production == null || compatibility == null ||
                configuration == null || currentRuntime?.structureRuntime == null ||
                currentRuntime.lastSavedUtcUnix != sourceSavedUtcUnix ||
                observedCurrentUtcUnix < sourceSavedUtcUnix ||
                !StructuralEconomySnapshot.Nonnegative(resultingMana) ||
                resultingMana > economy.ManaCapacity)
                return Failure(DetachedCanonicalSpatialMutation.ValidationFailedReason);

            DetachedCompleteSaveValidationResult owned = ValidateSession(session);
            if (owned?.IsValid != true || !owned.CurrentTargetValidated)
                return Failure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
            if (owned.TimeProvenance?.Mode == TimeProvenance.PreciseMode)
                return Failure(RecoveryEpisode.Invalid);
            try
            {
                if (!session.GetCurrentBytes().SequenceEqual(fileSystem.ReadAllBytes(activePath)))
                    return Failure(OfflineStaleSessionReason);
            }
            catch (Exception)
            {
                return Failure(AtomicSaveFailedReason);
            }

            DetachedRecognizedSaveStateSnapshotResult snapshot =
                DetachedRecognizedSaveStateSnapshot.CaptureWithManaAndTimestamp(
                    currentRuntime, resultingMana, observedCurrentUtcUnix, limits);
            if (!snapshot.IsSuccess) return Failure(snapshot.Reason);
            return PrepareAndPersist(activePath, fileSystem, session,
                session.PrepareLiveReplacement(snapshot, owned.State, owned.Investment), false, recover: true);
        }

        // Native retention (2026-12-16), carried follow-up 3: reaching the transcript or per-cut work
        // capacity is a stable, localized refusal that changes nothing, not a generic invalid result.
        internal const string RetentionCapacityReason = "ui.living.retention_capacity";

        private static string NativeReason(Exception error, string fallback) =>
            error is InvalidOperationException && error.Message == "fine.foreground.work_exhausted" ||
            error is System.IO.InvalidDataException && error.Message == FineForegroundReference.CapacityReason
                ? RetentionCapacityReason : fallback;

        private static NativeCanonicalSaveResult NativeRefusal(Exception error, string fallback) =>
            new NativeCanonicalSaveResult(NativeReason(error, fallback), null, null, null);

        internal static NativeCanonicalSaveResult AcceptFineBootstrapObservation(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits,
            ForegroundObservation observation)
        {
            var lease = session?.NativeFineContinuation;
            if (context?.IsFineNative != true || observation?.IsIssuedBy(context.FineObservationOwner) != true ||
                observation.Context != ForegroundObservationContext.EligibleForeground ||
                lease?.MatchesWriter(path, files, session, context, limits) != true || !lease.IsCurrent ||
                !observation.MatchesFine(session, lease.Binding.Reference))
                return new NativeCanonicalSaveResult(RecoveryEpisode.Invalid, null, null, null);
            try { return lease.AcceptObservation(observation); }
            catch (Exception error) { return NativeRefusal(error, RecoveryEpisode.Invalid); }
        }

        internal static NativeCanonicalSaveResult AdmitFineNativeManual(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits)
        {
            var clock = context?.FineObservationOwner;
            if (context?.IsFineNative != true || clock?.ForegroundPresentationActive != true ||
                clock.FineClockFor(session) == null)
                return new NativeCanonicalSaveResult(RecoveryEpisode.Invalid, null, null, null);
            var lease = session?.NativeFineContinuation;
            if (lease?.MatchesWriter(path, files, session, context, limits) != true || !lease.IsCurrent)
                return new NativeCanonicalSaveResult(RecoveryEpisode.Invalid, null, null, null);
            try { return lease.AdmitManual(); }
            catch (Exception error) when (error is System.IO.InvalidDataException || error is InvalidOperationException ||
                error is ArgumentException || error is OverflowException)
            { return NativeRefusal(error, RecoveryEpisode.Invalid); }
        }

        internal static NativeCanonicalSaveResult ConstructFineFloorShell(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits,
            GateEvaluationInput permission)
        {
            if (permission.ActionType != RestrictedActionType.Purchase)
                return new NativeCanonicalSaveResult("gate.error.offline_required", null, null, null);
            var gate = new RestrictedActionGateService().Evaluate(permission);
            if (!gate.Allowed) return new NativeCanonicalSaveResult(gate.MessageKey, null, null, null);
            var lease = session?.NativeFineContinuation;
            if (lease?.MatchesWriter(path, files, session, context, limits) != true || !lease.IsCurrent)
                return new NativeCanonicalSaveResult(TransactionalDungeonDraft.StaleReason, null, null, null);
            try { return lease.ConstructFloorShell(); }
            catch (System.IO.InvalidDataException error) { return NativeRefusal(error, error.Message); }
            catch (InvalidOperationException error) { return NativeRefusal(error, error.Message); }
            catch (OverflowException) { return new NativeCanonicalSaveResult(FloorConstructionService.InvalidContextReason, null, null, null); }
        }

        internal static NativeCanonicalSaveResult ActivateFineFloorTwo(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits)
        {
            var lease = session?.NativeFineContinuation;
            if (lease?.MatchesWriter(path, files, session, context, limits) != true || !lease.IsCurrent)
                return new NativeCanonicalSaveResult(TransactionalDungeonDraft.StaleReason, null, null, null);
            try { return lease.ActivateFloorTwo(); }
            catch (System.IO.InvalidDataException error) { return NativeRefusal(error, error.Message); }
            catch (InvalidOperationException error) { return NativeRefusal(error, error.Message); }
        }

        internal sealed class NativeCutLease
        {
            private readonly string path;
            private readonly ISpatialMigrationFileSystem files;
            private readonly DetachedCanonicalSaveSession session;
            private readonly DetachedCurrentTargetValidationContext context;
            private readonly SaveSpatialMigrationLimitsProfile limits;
            private readonly FineNativeBootstrap.ColdValidation proof;
            private readonly byte[] bytes;
            internal FineSavePublicationBinding Binding { get; }
            internal string Receipt { get; }
            // The store session lock this session was opened under (root format revision 3, 3.4). Every
            // publication through the lease requires it still held.
            internal FineStoreSession Store { get; }

            internal NativeCutLease(string path, ISpatialMigrationFileSystem files, DetachedCanonicalSaveSession session,
                DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits, byte[] bytes,
                FineSavePublicationBinding binding, FineAcceptedInputReceipt receipt, FineNativeBootstrap.ColdValidation proof,
                FineStoreSession store)
            {
                if (proof?.MatchesCutSource(bytes, context, binding) != true ||
                    receipt?.Matches(bytes, binding, limits.Canonical.Serialized) != true || store?.Holds(path) != true)
                    throw new InvalidOperationException(FineAcceptedInputReceipt.Invalid);
                Store = store;
                this.path = path;
                this.files = files;
                this.session = session;
                this.context = context;
                this.limits = limits;
                this.bytes = (byte[])bytes.Clone();
                this.proof = proof;
                Binding = binding;
                Receipt = SpatialContractSha256.Compute(receipt.Encode());
            }

            internal bool IsCurrent => context.RecoveryInputs.ConsumedValuesStillBound(context.RoomContentOccupancy) &&
                ReferenceEquals(session.NativeFineContinuation, this) && session.GetCurrentBytes().AsSpan().SequenceEqual(bytes) &&
                ExactCompleteSaveAtomicPersistence.HasExactFinePredecessor(path, files, bytes, Receipt,
                    limits.Canonical.Serialized.MaximumCollectionRecords);

            internal bool CanReplay(int run) => proof.CanReplay(run);

            // The run was completed before the latest occupied root: its report is kept, its playback is not.
            internal bool ReplayRetired(int run) => proof.ReplayRetired(run);

            internal FineNativeBootstrap.ColdValidation.CompletedReplay OpenReplay(DetachedCanonicalSaveSession actualSession, int run) =>
                ReferenceEquals(actualSession, session) && IsCurrent ? proof.OpenCompletedReplay(run) : null;

            internal bool MatchesWriter(string actualPath, ISpatialMigrationFileSystem actualFiles,
                DetachedCanonicalSaveSession actualSession, DetachedCurrentTargetValidationContext actualContext,
                SaveSpatialMigrationLimitsProfile actualLimits) =>
                actualPath == path && ReferenceEquals(actualFiles, files) && ReferenceEquals(actualSession, session) &&
                ReferenceEquals(actualContext, context) && ReferenceEquals(actualLimits, limits);

            internal NativeFineRoomDraft OpenRoomDraft() => IsCurrent
                ? new NativeFineRoomDraft(path, files, session, context, limits) : null;

            internal FineNativeRoomContent.Effect PreviewRoomContent(FineRoomContentIntent intent) =>
                IsCurrent ? proof.PreviewRoomContent(intent) : throw new System.IO.InvalidDataException(TransactionalDungeonDraft.StaleReason);

            internal NativeCanonicalSaveResult TransitionEmptyRoot()
            {
                if (OpenFineStarterDraft(path, files, session, context, limits).HasRetainedEvidence ||
                    OpenFineRoomContentDraft(path, files, session, context, limits).HasRetainedEvidence ||
                    OpenFineFloorLayoutDraft(path, files, session, context, limits).HasRetainedEvidence)
                    return new NativeCanonicalSaveResult(TransactionalDungeonDraft.PendingReason, null, null, null);
                var next = proof.CreateEmptyTransition();
                return PublishFineBootstrap(path, files, bytes, next, context, limits, this);
            }

            // Publish a verified occupied root by compare-and-swap on this exact head.
            // A transition proven against an earlier head is stale and is refused.
            internal NativeCanonicalSaveResult TransitionOccupiedRoot(FineNativeBootstrap.OccupiedRootTransition transition)
            {
                if (transition?.Proves(bytes) != true || !IsCurrent)
                    return new NativeCanonicalSaveResult(TransactionalDungeonDraft.StaleReason, null, null, null);
                if (OpenFineStarterDraft(path, files, session, context, limits).HasRetainedEvidence ||
                    OpenFineRoomContentDraft(path, files, session, context, limits).HasRetainedEvidence ||
                    OpenFineFloorLayoutDraft(path, files, session, context, limits).HasRetainedEvidence)
                    return new NativeCanonicalSaveResult(TransactionalDungeonDraft.PendingReason, null, null, null);
                return PublishFineBootstrap(path, files, bytes, transition.Candidate, context, limits, this, transition.Evidence,
                    transition.Records, transition.RecordRoots);
            }

            internal NativeCanonicalSaveResult AcceptObservation(ForegroundObservation observation)
            {
                var continuation = proof.AcceptObservation(observation, Binding.AccountedWall, out var next);
                return next == null ? new NativeCanonicalSaveResult(RecoveryEpisode.Invalid, null, null, null) :
                    PublishFineBootstrap(path, files, bytes, next, context, limits, this, continuation);
            }

            internal NativeCanonicalSaveResult AdmitManual()
            {
                var continuation = proof.AdmitManual(out var next);
                return next == null ? new NativeCanonicalSaveResult(RecoveryEpisode.Invalid, null, null, null) :
                    PublishFineBootstrap(path, files, bytes, next, context, limits, this, continuation);
            }

            internal NativeCanonicalSaveResult ConstructFloorShell()
            {
                var continuation = proof.ConstructFloorShell(out var next);
                return PublishFineBootstrap(path, files, bytes, next, context, limits, this, continuation);
            }

            internal NativeCanonicalSaveResult ActivateFloorTwo()
            {
                var continuation = proof.ActivateFloorTwo(out var next);
                return PublishFineBootstrap(path, files, bytes, next, context, limits, this, continuation);
            }

            internal NativeCanonicalSaveResult CommitContentOrLayout(byte[] acknowledged, bool layout)
            {
                if (!IsCurrent) return new NativeCanonicalSaveResult(TransactionalDungeonDraft.StaleReason, null, null, null);
                byte[] next;
                var continuation = layout ? proof.PublishFloorLayout(acknowledged, out next) : proof.CommitRoomDraft(acknowledged, out next);
                return next == null ? new NativeCanonicalSaveResult(TransactionalDungeonDraft.PendingReason, null, null, null) :
                    PublishFineBootstrap(path, files, bytes, next, context, limits, this, continuation);
            }

            // The running dungeon of this exact head (timed saves, 2026-12-22). From its first save on, this lease is
            // no longer current, so the running dungeon is the only writer of the open save.
            internal FineLiveDungeon BeginLive(TimedSaveSettings settings, SimulationClock clock)
            {
                if (!IsCurrent || !(files is IFineStoreFileSystem store)) return null;
                var receipt = ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(path, files);
                if (receipt == null || SpatialContractSha256.Compute(receipt.Encode()) != Receipt) return null;
                var validated = DetachedCompleteSaveContract.ParseValidateNativeReadback(bytes, context, proof);
                return validated.IsValid ? new FineLiveDungeon(path, store, Store, context, limits, settings, clock,
                    proof.Run(), receipt, Binding, validated) : null;
            }

            internal PendingNativeFineCut Prepare(string actualPath, ISpatialMigrationFileSystem actualFiles,
                DetachedCanonicalSaveSession actualSession, DetachedCurrentTargetValidationContext actualContext,
                SaveSpatialMigrationLimitsProfile actualLimits)
            {
                if (!MatchesWriter(actualPath, actualFiles, actualSession, actualContext, actualLimits) || !IsCurrent)
                    return null;
                var work = proof.PrepareCut();
                return work == null ? null : new PendingNativeFineCut(this, work);
            }

            internal NativeCanonicalSaveResult Publish(FineNativeBootstrap.ColdValidation.RetainedCut cut)
            {
                if (cut.Evidence == null || !cut.BelongsTo(proof) || !IsCurrent)
                    return new NativeCanonicalSaveResult(RecoveryRequiredReason, null, null, null);
                return PublishFineBootstrap(path, files, bytes, cut.Candidate, context, limits, this, cut.Evidence);
            }
        }

        internal sealed class PendingNativeFineCut
        {
            private readonly NativeCutLease lease;
            private readonly FineNativeBootstrap.ColdValidation.RetainedCut work;
            private bool consumed;

            internal PendingNativeFineCut(NativeCutLease lease, FineNativeBootstrap.ColdValidation.RetainedCut work)
            {
                this.lease = lease;
                this.work = work;
            }

            internal bool Continue(int grant) => !consumed && work.Continue(grant);

            internal NativeCanonicalSaveResult Publish()
            {
                if (consumed) return new NativeCanonicalSaveResult(RecoveryRequiredReason, null, null, null);
                if (work.Evidence == null) return new NativeCanonicalSaveResult(RecoveryEpisode.Invalid, null, null, null);
                consumed = true;
                return lease.Publish(work);
            }
        }

        // The session owns immutable projections of its last published cut. Reading
        // them is presentation only and does not require an H1 disk check per frame.
        internal static FineDetachedForeground.FloorObservation InspectFineForeground(
            DetachedCanonicalSaveSession session, string floor)
        {
            var execution = session?.NativeFineContinuation?.Binding.Execution;
            return floor != null && execution != null && execution.OccupiedFloors.TryGetValue(floor, out var view)
                ? view : null;
        }

        internal static FineNativeBootstrap.ColdValidation.CompletedReplay OpenFineCompletedReplay(
            DetachedCanonicalSaveSession session, int run) => session?.NativeFineContinuation?.OpenReplay(session, run);

        internal static NativeCanonicalSaveResult TransitionEmptyFineRoot(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits)
        {
            var lease = session?.NativeFineContinuation;
            if (lease?.MatchesWriter(path, files, session, context, limits) != true || !lease.IsCurrent)
                return new NativeCanonicalSaveResult(TransactionalDungeonDraft.StaleReason, null, null, null);
            try { return lease.TransitionEmptyRoot(); }
            catch (Exception error) when (error is System.IO.IOException || error is System.IO.InvalidDataException || error is ArgumentException ||
                error is InvalidOperationException || error is OverflowException)
            { return NativeRefusal(error, RecoveryEpisode.Invalid); }
        }

        // The completed run's presentation fingerprints, written through the latest outcome. After AppendOutcome
        // that is the last history entry itself, and the occupied root's conditional alias keeps it one object.
        internal static void RecordLayoutFingerprint(SaveData candidate, string fingerprint) =>
            candidate.runHistory.LatestOutcome.PresentationLayoutFingerprint = fingerprint;

        internal static void RecordCorridorFingerprint(SaveData candidate, string fingerprint) =>
            candidate.runHistory.LatestOutcome.PresentationCorridorFingerprint = fingerprint;

        // Inactive in production: the native successor has no production caller.
        internal static NativeCanonicalSaveResult TransitionOccupiedFineRoot(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits,
            FineNativeBootstrap.OccupiedRootTransition transition)
        {
            var lease = session?.NativeFineContinuation;
            if (lease?.MatchesWriter(path, files, session, context, limits) != true || !lease.IsCurrent)
                return new NativeCanonicalSaveResult(TransactionalDungeonDraft.StaleReason, null, null, null);
            try { return lease.TransitionOccupiedRoot(transition); }
            catch (Exception error) when (error is System.IO.IOException || error is System.IO.InvalidDataException || error is ArgumentException ||
                error is InvalidOperationException || error is OverflowException)
            { return NativeRefusal(error, RecoveryEpisode.Invalid); }
        }

        // Native retention (2026-12-16). Read-only: whether the committed head is due a verified occupied
        // root under the version-bound retention policy. It changes nothing and never gates admission or
        // elapsed time; a due root is still published only after independent verification.
        internal static bool FineRetentionDue(DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context,
            SaveSpatialMigrationLimitsProfile limits)
        {
            var reference = session?.NativeFineContinuation?.Binding?.Reference;
            if (reference == null || context?.IsFineNative != true) return false;
            var serialized = limits.Canonical.Serialized;
            return FineRetentionPolicy.Read(context.GetFineManifest(), serialized)
                .IsDue(reference.Inputs.Count, reference.Encode(serialized).Length);
        }

        internal static PendingNativeFineCut PrepareFineNativeCut(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits) =>
            session?.NativeFineContinuation?.Prepare(path, files, session, context, limits);

        internal static NativeCanonicalSaveResult ProcessFineNativeCut(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits)
        {
            if (session?.NativeFineContinuation != null)
            {
                try
                {
                    var cut = PrepareFineNativeCut(path, files, session, context, limits);
                    if (cut == null) return new NativeCanonicalSaveResult(RecoveryRequiredReason, null, null, null);
                    while (!cut.Continue(64)) { }
                    return cut.Publish();
                }
                catch (Exception error) { return NativeRefusal(error, RecoveryEpisode.Invalid); }
            }
            if (context?.IsFineNative != true || session == null)
                return new NativeCanonicalSaveResult(RecoveryEpisode.Invalid, null, null, null);
            var validated = session.ValidateForegroundPredecessor(context, out var owned);
            if (owned == null || validated.FinePublication == null)
                return new NativeCanonicalSaveResult(RecoveryEpisode.Invalid, null, null, null);
            try
            {
                var prior = session.GetCurrentBytes();
                var next = FineNativeBootstrap.Advance(prior, validated.FinePublication, context);
                return next == null ? new NativeCanonicalSaveResult(RecoveryEpisode.Invalid, null, null, null) :
                    PublishFineBootstrap(path, files, prior, next, context, limits);
            }
            catch (Exception error) { return NativeRefusal(error, RecoveryEpisode.Invalid); }
        }

        internal static FileDungeonDraftStore OpenFineStarterDraft(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits) =>
            new FileDungeonDraftStore(path + ".fine-starter-draft", files, limits,
                FineNativeBootstrap.LayoutIdentity(session.GetCurrentBytes(), context), context.FineRecoveryDigest);

        internal static NativeCanonicalSaveResult CommitFineStarterDraft(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits,
            byte[] expectedJournal) => CommitFineDraft(path, files, session, context, limits, expectedJournal,
                DungeonDraftCommandKind.FineStarter, null);

        internal static NativeFineRoomDraft OpenFineRoomEditor(DetachedCanonicalSaveSession session) =>
            session?.NativeFineContinuation?.OpenRoomDraft();

        // The editor stages one canonical content batch. Its acknowledgment is
        // durable draft evidence and never advances or publishes the live save.
        internal sealed class NativeFineRoomDraft
        {
            private readonly string path;
            private readonly ISpatialMigrationFileSystem files;
            private readonly DetachedCanonicalSaveSession session;
            private readonly DetachedCurrentTargetValidationContext context;
            private readonly SaveSpatialMigrationLimitsProfile limits;
            private readonly FileDungeonDraftStore store;

            internal NativeFineRoomDraft(string path, ISpatialMigrationFileSystem files, DetachedCanonicalSaveSession session,
                DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits)
            {
                this.path = path; this.files = files; this.session = session; this.context = context; this.limits = limits;
                store = OpenFineRoomContentDraft(path, files, session, context, limits);
            }

            internal string Reason { get; private set; }
            internal string PriceIdentity => context.FineContentPricing?.Identity;
            internal string RemovalIdentity => FineNativeRoomContent.RemovalIdentity(context.FineRemovalPolicy);
            internal bool IsUsable => session.NativeFineContinuation?.IsCurrent == true && !store.OutcomeUnknown;
            internal bool BelongsTo(DetachedCanonicalSaveSession candidate) => ReferenceEquals(candidate, session);
            internal FineNativeRoomContent.Placement Placement(string assignment) =>
                session.NativeFineContinuation?.Binding.RoomPlacements.SingleOrDefault(item => item.AssignmentId == assignment);

            internal FineNativeRoomContent.Effect Preview(FineRoomContentIntent intent)
            {
                Reason = null;
                if (!IsUsable) { Reason = BlockReason(); return null; }
                try { return PreviewFineRoomContent(session, intent); }
                catch (System.IO.InvalidDataException error) { Reason = error.Message; return null; }
                catch (InvalidOperationException error) { Reason = error.Message; return null; }
            }

            internal FineRoomContentIntent Recover()
            {
                var journal = Read(out _);
                return journal?.Commands.SingleOrDefault()?.FineRoomContent?.Copy();
            }

            internal bool Acknowledge(FineRoomContentIntent intent)
            {
                if (Preview(intent) == null) return false;
                var journal = Read(out var previous);
                if (Reason != null) return false;
                if (journal?.Commands.Length > 0) { Reason = TransactionalDungeonDraft.PendingReason; return false; }
                if (journal == null)
                {
                    journal = new DungeonDraftJournal {
                        FormatVersion = FineSuccessorRegistry.DraftJournal, DraftId = Guid.NewGuid().ToString("N"),
                        BaselineFingerprint = FineNativeBootstrap.LayoutIdentity(session.GetCurrentBytes(), context),
                        RuleIdentity = context.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>()
                    };
                    previous = DungeonDraftFormat.Encode(journal);
                    if (!store.Write(null, previous)) { Reason = TransactionalDungeonDraft.PendingReason; return false; }
                }
                journal.PrefixSequence = 1;
                journal.Commands = new[] { intent.Copy().Command(1) };
                bool acknowledged = store.Write(previous, DungeonDraftFormat.Encode(journal));
                if (!acknowledged) Reason = TransactionalDungeonDraft.PendingReason;
                return acknowledged;
            }

            internal bool Discard()
            {
                Read(out var previous);
                if (Reason != null) return false;
                bool deleted = previous == null || store.Delete(previous);
                if (!deleted) Reason = TransactionalDungeonDraft.DeleteFailedReason;
                return deleted;
            }

            internal NativeCanonicalSaveResult Commit(GateEvaluationInput? permission)
            {
                var journal = Read(out var acknowledged);
                if (journal?.Commands.Length != 1)
                    return new NativeCanonicalSaveResult(Reason ?? TransactionalDungeonDraft.PendingReason, null, null, null);
                var result = CommitFineRoomContentDraft(path, files, session, context, limits, acknowledged, permission);
                Reason = result.Reason;
                return result;
            }

            private DungeonDraftJournal Read(out byte[] bytes)
            {
                bytes = null;
                Reason = null;
                if (!IsUsable) { Reason = BlockReason(); return null; }
                try
                {
                    bytes = store.Read();
                    if (bytes == null) return null;
                    var journal = DungeonDraftFormat.Parse(bytes);
                    if (journal.Commands.Length == 0 || journal.Commands.SingleOrDefault()?.Kind == DungeonDraftCommandKind.FineRoomContent)
                        return journal;
                }
                catch (System.IO.IOException) { }
                catch (ArgumentException) { }
                Reason = TransactionalDungeonDraft.RecoveryFailedReason;
                return null;
            }

            private string BlockReason() => store.OutcomeUnknown
                ? TransactionalDungeonDraft.PendingReason : TransactionalDungeonDraft.StaleReason;
        }

        internal static FineNativeRoomContent.Effect PreviewFineRoomContent(DetachedCanonicalSaveSession session,
            FineRoomContentIntent intent)
        {
            if (session?.NativeFineContinuation == null || intent?.HasExactPayload != true)
                throw new System.IO.InvalidDataException(TransactionalDungeonDraft.InvalidReason);
            return session.NativeFineContinuation.PreviewRoomContent(intent);
        }

        internal static FileDungeonDraftStore OpenFineRoomContentDraft(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits) =>
            new FileDungeonDraftStore(path + ".fine-room-content-draft", files, limits,
                FineNativeBootstrap.LayoutIdentity(session.GetCurrentBytes(), context), context.FineRecoveryDigest);

        internal static NativeCanonicalSaveResult CommitFineRoomContentDraft(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits,
            byte[] expectedJournal, GateEvaluationInput? purchaseInput) => CommitFineDraft(path, files, session, context, limits,
                expectedJournal, DungeonDraftCommandKind.FineRoomContent, purchaseInput);

        internal static FileDungeonDraftStore OpenFineFloorLayoutDraft(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits) =>
            new FileDungeonDraftStore(path + ".fine-floor-layout-draft", files, limits,
                FineNativeBootstrap.LayoutIdentity(session.GetCurrentBytes(), context), context.FineRecoveryDigest);

        internal static NativeCanonicalSaveResult CommitFineFloorLayoutDraft(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits,
            byte[] expectedJournal, GateEvaluationInput permission) => CommitFineDraft(path, files, session, context, limits,
                expectedJournal, DungeonDraftCommandKind.FineFloorLayout, permission);

        private static NativeCanonicalSaveResult CommitFineDraft(string path, ISpatialMigrationFileSystem files,
            DetachedCanonicalSaveSession session, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits,
            byte[] expectedJournal, DungeonDraftCommandKind kind, GateEvaluationInput? purchaseInput)
        {
            if (context?.IsFineNative != true || session == null || expectedJournal == null)
                return new NativeCanonicalSaveResult(TransactionalDungeonDraft.InvalidReason, null, null, null);
            try
            {
                bool starter = kind == DungeonDraftCommandKind.FineStarter;
                var lease = session.NativeFineContinuation;
                DetachedCompleteSaveValidationResult validatedStarter = null;
                if (starter)
                {
                    validatedStarter = session.ValidateForegroundPredecessor(context, out var predecessor);
                    if (predecessor == null || validatedStarter.FinePublication == null || validatedStarter.State.Floors.Length != 0)
                        return new NativeCanonicalSaveResult(TransactionalDungeonDraft.StaleReason, null, null, null);
                }
                else if (lease?.MatchesWriter(path, files, session, context, limits) != true || !lease.IsCurrent)
                    return new NativeCanonicalSaveResult(TransactionalDungeonDraft.StaleReason, null, null, null);
                bool layout = kind == DungeonDraftCommandKind.FineFloorLayout;
                var draft = starter ? OpenFineStarterDraft(path, files, session, context, limits) :
                    layout ? OpenFineFloorLayoutDraft(path, files, session, context, limits) :
                    OpenFineRoomContentDraft(path, files, session, context, limits);
                var acknowledged = draft.Read();
                if (acknowledged == null || !acknowledged.AsSpan().SequenceEqual(expectedJournal))
                    return new NativeCanonicalSaveResult(TransactionalDungeonDraft.PendingReason, null, null, null);
                var command = DungeonDraftFormat.Parse(acknowledged).Commands.SingleOrDefault();
                if (command?.Kind != kind || !command.HasExactPayload)
                    return new NativeCanonicalSaveResult(TransactionalDungeonDraft.InvalidReason, null, null, null);
                if (layout || command.FineRoomContent?.Purchases.Length > 0)
                {
                    if (!purchaseInput.HasValue || purchaseInput.Value.ActionType != RestrictedActionType.Purchase)
                        return new NativeCanonicalSaveResult("gate.error.offline_required", null, null, null);
                    var permission = new RestrictedActionGateService().Evaluate(purchaseInput.Value);
                    if (!permission.Allowed) return new NativeCanonicalSaveResult(permission.MessageKey, null, null, null);
                }
                NativeCanonicalSaveResult outcome;
                if (starter)
                {
                    var prior = session.GetCurrentBytes();
                    var next = FineNativeBootstrap.CommitStarterDraft(prior, validatedStarter.FinePublication, acknowledged, context);
                    if (next == null) return new NativeCanonicalSaveResult(TransactionalDungeonDraft.InvalidReason, null, null, null);
                    outcome = PublishFineBootstrap(path, files, prior, next, context, limits, store: lease?.Store);
                }
                else outcome = lease.CommitContentOrLayout(acknowledged, layout);
                if (outcome.IsSuccess) draft.Delete(acknowledged);
                return outcome;
            }
            catch (System.IO.InvalidDataException error)
            {
                return NativeRefusal(error, error.Message);
            }
            catch (Exception error) { return NativeRefusal(error, TransactionalDungeonDraft.InvalidReason); }
        }

        internal static NativeCanonicalSaveResult PublishFineBootstrapCreation(string path, ISpatialMigrationFileSystem files,
            byte[] candidate, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits,
            FineStoreSession store) =>
            PublishFineBootstrap(path, files, null, candidate, context, limits, store: store);

        private static NativeCanonicalSaveResult PublishFineBootstrap(string path, ISpatialMigrationFileSystem files,
            byte[] original, byte[] candidate, DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits,
            NativeCutLease prior = null, FineNativeBootstrap.ColdValidation successorProof = null,
            CandidateRecordResolver records = null, IReadOnlyList<FineRecordReference> recordRoots = null,
            FineStoreSession store = null)
        {
            if (context?.IsFineNative != true)
                return new NativeCanonicalSaveResult(RecoveryEpisode.ContextMismatch, null, null, null);
            // Root format revision 3, 3.4: nothing writes a native save without its store session lock.
            store ??= prior?.Store;
            if (store?.Holds(path) != true) return new NativeCanonicalSaveResult(FineStoreReason.InUse, null, null, null);
            try { context.BindFineStore(path, files); }
            catch (ArgumentException) { return new NativeCanonicalSaveResult(RecoveryEpisode.ContextMismatch, null, null, null); }
            // Creation refuses over an interrupted deletion and over a store that holds files (revision 2, 7.6),
            // preserving every file.
            if (original == null)
            {
                if (files.Exists(FineStorePaths.Tombstone(path)))
                    return new NativeCanonicalSaveResult(FineStoreReason.DeletionPending, null, null, null);
                if (FineStoreEvidence.Present(path, files))
                    return new NativeCanonicalSaveResult(FineStoreReason.UnresolvedEvidence, null, null, null);
            }
            DetachedCompleteSaveValidationResult predecessor = null, successor = null;
            string reason = records == null
                ? ExactCompleteSaveAtomicPersistence.PersistFine(path, files, original, candidate, limits.Canonical.Serialized, Validate, prior?.Receipt)
                : PublishRootRecords();
            return reason == null ? OpenVerifiedFinePublication(path, files, context, limits, candidate, successor, successorProof, store) :
                new NativeCanonicalSaveResult(reason, null, null, null);

            FineSavePublicationBinding Validate(byte[] bytes)
            {
                if (!context.RecoveryInputs.ConsumedValuesStillBound(context.RoomContentOccupancy)) return null;
                // H1 checks the same exact bytes at several durable boundaries.
                // Retain at most the two validations owned by this publication.
                if (bytes.AsSpan().SequenceEqual(candidate))
                {
                    if (successor == null)
                    {
                        successorProof ??= new FineNativeBootstrap.ColdValidation(candidate, context);
                        while (!successorProof.Continue(64)) { }
                        successor = DetachedCompleteSaveContract.ParseValidateNativeReadback(candidate, context, successorProof);
                    }
                    // The cached validation binds the document bytes; the records it references are proved on
                    // disk again at every readback (root format revision 3, section 4).
                    return FineNativeBootstrap.DiskClosure(bytes, context) ? successor.FinePublication : null;
                }
                if (original != null && bytes.AsSpan().SequenceEqual(original))
                    return !FineNativeBootstrap.DiskClosure(bytes, context) ? null :
                        prior?.Binding ?? (predecessor ??= DetachedCompleteSaveContract.ParseValidateAndRoundTrip(original, context)).FinePublication;
                return DetachedCompleteSaveContract.ParseValidateAndRoundTrip(bytes, context).FinePublication;
            }

            // An occupied root publishes its records first, then the document through H1, inside the store's
            // publication sequence (revision 3, 3.1 steps 2 to 11). Step 1 was the transition's verification.
            string PublishRootRecords()
            {
                if (prior == null || original == null || recordRoots == null || context.FineRootLimits == null)
                    return RecoveryRequiredReason;
                var host = new NativeRootStoreHost(path, files, context, limits, original, prior.Receipt,
                    () => ExactCompleteSaveAtomicPersistence.PersistFine(path, files, original, candidate,
                        limits.Canonical.Serialized, Validate, prior.Receipt));
                try
                {
                    var published = new FineStorePublication(path, files, context.FineRootLimits.Store)
                        .Publish(checked(prior.Binding.Sequence + 1), recordRoots, records, host);
                    return published.Outcome == FineStorePublicationOutcome.Published ? null :
                        published.Outcome == FineStorePublicationOutcome.StaleHead ? TransactionalDungeonDraft.StaleReason :
                            RecoveryRequiredReason;
                }
                catch (FineStoreException error) { return host.CommitReason ?? error.Reason; }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                    error is System.IO.InvalidDataException || error is FineCodecException)
                { return host.CommitReason ?? RecoveryRequiredReason; }
            }
        }

        // The H1 side of a root's store publication. The native cut lease is the single writer of its save,
        // so the coordination boundary is that lease's publication call; nothing else writes the save meanwhile.
        private sealed class NativeRootStoreHost : IFineStorePublicationHost
        {
            private readonly string path;
            private readonly ISpatialMigrationFileSystem files;
            private readonly DetachedCurrentTargetValidationContext context;
            private readonly SaveSpatialMigrationLimitsProfile limits;
            private readonly byte[] head;
            private readonly string headReceipt;
            private readonly Func<string> commit;
            internal string CommitReason { get; private set; }

            internal NativeRootStoreHost(string path, ISpatialMigrationFileSystem files, DetachedCurrentTargetValidationContext context,
                SaveSpatialMigrationLimitsProfile limits, byte[] head, string headReceipt, Func<string> commit)
            {
                this.path = path; this.files = files; this.context = context; this.limits = limits;
                this.head = head; this.headReceipt = headReceipt; this.commit = commit;
            }

            public IDisposable EnterCoordinationBoundary() => new Boundary();

            public bool CandidatePredecessorIsCommittedHead() =>
                ExactCompleteSaveAtomicPersistence.IsCommittedFineHead(path, files, head, headReceipt);

            public bool RecoveryObligationExists() =>
                ExactCompleteSaveAtomicPersistence.HasFineRecoveryObligation(path, files,
                    limits.Canonical.Serialized.MaximumCollectionRecords);

            public IReadOnlyList<FineRecordReference> ActiveRoots() =>
                files.Exists(path) ? FineNativeBootstrap.RootReferences(files.ReadAllBytes(path), context) : Array.Empty<FineRecordReference>();

            // Step 9: H1 stages, replaces and reads back; the readback validation ends with the disk closure
            // check through the context's disk store, which is the store this publication wrote.
            public void CommitAndReadBack(DiskRecordResolver disk)
            {
                if (disk == null || context.FineStoreRecords?.SavePath != disk.SavePath) throw new IOException(RecoveryRequiredReason);
                CommitReason = commit();
                if (CommitReason != null) throw new IOException(CommitReason);
            }

            private sealed class Boundary : IDisposable { public void Dispose() { } }
        }

        private static NativeCanonicalSaveResult OpenVerifiedFinePublication(string path, ISpatialMigrationFileSystem files,
            DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits, byte[] candidate,
            DetachedCompleteSaveValidationResult validated, FineNativeBootstrap.ColdValidation proof, FineStoreSession store)
        {
            if (validated?.FinePublication != null && proof != null && store?.Holds(path) == true &&
                context.RecoveryInputs.ConsumedValuesStillBound(context.RoomContentOccupancy))
            {
                var durable = ExactCompleteSaveAtomicPersistence.RecoverFine(path, files, limits.Canonical.Serialized,
                    bytes => bytes.AsSpan().SequenceEqual(candidate) && FineNativeBootstrap.DiskClosure(bytes, context)
                        ? validated.FinePublication : null, out var active, out var receipt);
                if (durable == ExactCompleteSaveAtomicPersistence.FineOpenState.Confirmed)
                {
                    var reopened = DetachedCanonicalSaveSession.OpenVerifiedFineReadback(active, validated, context, limits);
                    if (reopened.IsSuccess &&
                        CanonicalMvpRouteProjection.TryPublishValidated(validated, context.Production, out var runtime, out _))
                    {
                        var session = reopened.Session;
                        session.NativeFineContinuation = new NativeCutLease(path, files, session, context, limits, active,
                            validated.FinePublication, receipt, proof, store);
                        return new NativeCanonicalSaveResult(null, session, validated, runtime);
                    }
                }
            }
            return new NativeCanonicalSaveResult(RecoveryRequiredReason, null, null, null);
        }

        internal static NativeCanonicalSaveResult OpenFineBootstrap(string path, ISpatialMigrationFileSystem files,
            DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits, FineStoreSession store)
        {
            var opener = new FineColdOpen(path, files, context, limits, store);
            while (!opener.Continue(64)) { }
            return opener.Result;
        }

        // Folder-set deletion (root format revision 3, section 5). Inactive in PR 1: it has no production caller;
        // PR 2 wires it to the in-game delete and new-game paths. Owner decision 3: the whole folder set validates
        // first (the document and its receipts through H1, every referenced record through the disk closure
        // check), so an invalid or unopenable save is never deleted here and keeps every byte. The caller holds
        // the store session lock; the deletion releases it before removing the store directory. Returns null on
        // success, otherwise a stable reason with nothing deleted, or with the tombstone kept for resumption.
        internal static string DeleteFineFolderSet(string path, ISpatialMigrationFileSystem files,
            DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits, FineStoreSession store)
        {
            if (!(files is IFineStoreFileSystem fine)) return FineStoreReason.DurabilityUnavailable;
            if (store?.Holds(path) != true) return FineStoreReason.InUse;
            if (context?.IsFineNative != true || context.FineRootLimits == null || limits == null) return RecoveryEpisode.ContextMismatch;
            try
            {
                if (files.Exists(FineStorePaths.Tombstone(path))) return FineStoreReason.DeletionPending;
                int evidence = limits.Canonical.Serialized.MaximumCollectionRecords;
                // Registry line 15: no deletion while an H1 recovery obligation exists.
                if (ExactCompleteSaveAtomicPersistence.HasFineRecoveryObligation(path, files, evidence)) return RecoveryRequiredReason;
                var opened = OpenFineBootstrap(path, files, context, limits, store);
                if (!opened.IsSuccess) return opened.Reason ?? RecoveryRequiredReason;
                if (ExactCompleteSaveAtomicPersistence.HasFineRecoveryObligation(path, files, evidence) ||
                    !opened.Session.GetCurrentBytes().AsSpan().SequenceEqual(files.ReadAllBytes(path)))
                    return RecoveryRequiredReason;
                ExactCompleteSaveAtomicPersistence.DeleteFineFolderSet(path, fine, store, context.FineRootLimits.Store.StoreFiles,
                    evidence, false);
                return null;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { return RecoveryRequiredReason; }
        }

        // Finishes a deletion that a crash interrupted. The tombstone records a deletion that was valid when it was
        // confirmed, so no new validity check runs (revision 3, 5.1 rule 4).
        internal static string ResumeFineFolderSetDeletion(string path, ISpatialMigrationFileSystem files,
            FineStoreLimits storeLimits, SaveSpatialMigrationLimitsProfile limits, FineStoreSession store)
        {
            if (!(files is IFineStoreFileSystem fine)) return FineStoreReason.DurabilityUnavailable;
            if (store?.Holds(path) != true) return FineStoreReason.InUse;
            if (storeLimits == null || limits == null) return RecoveryEpisode.ContextMismatch;
            try
            {
                if (!files.Exists(FineStorePaths.Tombstone(path))) return RecoveryRequiredReason;
                ExactCompleteSaveAtomicPersistence.DeleteFineFolderSet(path, fine, store, storeLimits.StoreFiles,
                    limits.Canonical.Serialized.MaximumCollectionRecords, true);
                return null;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { return RecoveryRequiredReason; }
        }

        internal sealed class FineColdOpen
        {
            private readonly string path;
            private readonly ISpatialMigrationFileSystem files;
            private readonly DetachedCurrentTargetValidationContext context;
            private readonly SaveSpatialMigrationLimitsProfile limits;
            private readonly byte[] candidate;
            private readonly FineNativeBootstrap.ColdValidation reconstruction;
            private readonly FineStoreSession store;
            internal NativeCanonicalSaveResult Result { get; private set; }

            internal FineColdOpen(string path, ISpatialMigrationFileSystem files,
                DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits, FineStoreSession store)
            {
                this.path = path;
                this.files = files;
                this.context = context;
                this.limits = limits;
                this.store = store;
                if (context?.IsFineNative != true)
                {
                    Fail(RecoveryEpisode.ContextMismatch);
                    return;
                }
                // Root format revision 3, 3.4: a session opens a native save only under its store session lock.
                if (store?.Holds(path) != true)
                {
                    Fail(FineStoreReason.InUse);
                    return;
                }
                try
                {
                    if (string.IsNullOrEmpty(path) || System.IO.Path.GetFullPath(path) != path ||
                        !files.IsPathContainedWithoutRedirection(System.IO.Path.GetDirectoryName(path), path))
                    {
                        Fail(RecoveryRequiredReason);
                        return;
                    }
                    if (files.Exists(path) && IsObsolete(files.ReadAllBytes(path)))
                    {
                        Fail(RecoveryEpisode.ObsoleteDevelopmentSave);
                        return;
                    }
                    // An interrupted deletion is resumable only by the explicit delete or reset workflow, and a
                    // store holding files without its document is unresolved evidence (revision 2, 7.6).
                    if (files.Exists(FineStorePaths.Tombstone(path)))
                    {
                        Fail(FineStoreReason.DeletionPending);
                        return;
                    }
                    if (!files.Exists(path) && FineStoreEvidence.Present(path, files))
                    {
                        Fail(FineStoreReason.UnresolvedEvidence);
                        return;
                    }

                    context.BindFineStore(path, files);
                    // Acquire only the exact receipt-selected bytes. Returning
                    // no validation proof makes the H1 probe read-only.
                    byte[] selected = null;
                    ExactCompleteSaveAtomicPersistence.RecoverFine(path, files, limits.Canonical.Serialized,
                        bytes => { selected = bytes; return null; }, out _);
                    candidate = selected;
                    if (candidate == null) Fail(RecoveryRequiredReason);
                    else reconstruction = new FineNativeBootstrap.ColdValidation(candidate, context);
                }
                catch { Fail(RecoveryRequiredReason); }
            }

            internal bool Continue(int work)
            {
                if (work <= 0) throw new ArgumentOutOfRangeException(nameof(work));
                if (Result != null) return true;
                try
                {
                    if (!reconstruction.Continue(work)) return false;
                    var validated = DetachedCompleteSaveContract.ParseValidateNativeReadback(candidate, context, reconstruction);
                    Result = OpenVerifiedFinePublication(path, files, context, limits, candidate, validated, reconstruction, store);
                    return true;
                }
                catch { }
                Fail(RecoveryRequiredReason);
                return true;
            }

            private void Fail(string reason) => Result = new NativeCanonicalSaveResult(reason, null, null, null);

            private bool IsObsolete(byte[] bytes)
            {
                var issues = new SpatialIssueCollector(limits.Canonical.Serialized.MaximumDiagnostics);
                return ContractJson.TryParse(bytes, limits.Canonical.Serialized, issues, out var root) &&
                    root.Kind == ContractJsonKind.Object && root.Fields.Count >= 3 &&
                    root.Fields[0].Key == "schema" && root.Fields[0].Value.Text == "save_root" &&
                    root.Fields[1].Key == "schemaVersion" && root.Fields[2].Key == "primary" &&
                    root.Fields[2].Value.Kind == ContractJsonKind.Object &&
                    ContractJson.Int(root.Fields[1].Value, out int schema) && schema >= 1 &&
                    schema < CanonicalSaveSchemaVersions.FineGeometryIntroduction;
            }
        }

        private DetachedCanonicalWriteResult PrepareAndPersist(string activePath,
            ISpatialMigrationFileSystem fileSystem, DetachedCanonicalSaveSession session,
            DetachedCanonicalSaveSessionResult prepared, bool roomEffect, bool ordinarySpend = false, bool recover = false,
            Action<DetachedCanonicalSaveSession, TimeProvenance> candidatePrepared = null, double preparedRecoveryManaSpent = 0,
            Action<byte[], TimeProvenance, double, double> reportingPrepared = null,
            double preparedOptionalHealingManaSpent = 0, double preparedTrapRestorationManaSpent = 0,
            bool restorationAlreadyApplied = false)
        {
            if (!recoveryBindingsValid) return Failure(RecoveryEpisode.ContextMismatch);
            if (prepared == null || !prepared.IsSuccess || prepared.Update == null)
                return Failure(prepared?.Reason ?? DetachedCanonicalSpatialMutation.ValidationFailedReason);
            byte[] candidate = prepared.Update.GetBytes();
            double recoveryManaSpent = preparedRecoveryManaSpent;
            double optionalHealingManaSpent = preparedOptionalHealingManaSpent;
            double trapRestorationManaSpent = preparedTrapRestorationManaSpent;
            bool foregroundStage = prepared.ForegroundValidation?.CurrentTargetValidated == true && prepared.Session != null &&
                prepared.ForegroundValidation.GetBytes().SequenceEqual(candidate) && prepared.Session.GetCurrentBytes().SequenceEqual(candidate);
            DetachedCompleteSaveValidationResult validated =
                foregroundStage ? prepared.ForegroundValidation : DetachedCompleteSaveContract.ParseValidateAndRoundTrip(candidate, context);
            DetachedCompleteSaveValidationResult predecessor;
            using (ForegroundQualificationMetrics.Trace(ForegroundQualificationMetrics.Boundary.FinalPredecessor,
                ForegroundQualificationMetrics.Origin.FinalWrite))
                predecessor = ValidateSession(session);
            if (foregroundStage && predecessor?.CurrentTargetValidated != true)
                return Failure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
            if (validated.IsValid && predecessor?.IsValid == true)
            {
                try
                {
                    if (!CanonicalMvpRouteProjection.TryPublishValidated(validated, production, out var proposed, out _) ||
                        !CanonicalMvpRouteProjection.TryPublishValidated(predecessor, production, out var prior, out _)) return Failure(MonsterRecoveryRules.Invalid);
                    long required = MonsterContinuity.RequiredReserve(validated.State, context.MonsterRecovery, validated.MonsterContinuity);
                    long priorRequired = MonsterContinuity.RequiredReserve(predecessor.State, context.MonsterRecovery, predecessor.MonsterContinuity);
                    if ((ordinarySpend || required > priorRequired) && proposed.structureRuntime.ManaReserve < required)
                        return Failure(MonsterRecoveryRules.Insufficient);
                    // No recovery at a partially processed B2 horizon. B2 checkpoints retain
                    // their original B1 inputs and acquire no C2 injury attribution.
                    bool revised = validated.MonsterContinuity.HasRevivalRestoration;
                    if (validated.LivingDungeon.IsClosed && (recover || required > priorRequired ||
                        proposed.structureRuntime.ManaReserve > prior.structureRuntime.ManaReserve) &&
                        (!revised || !foregroundStage && !restorationAlreadyApplied && validated.TimeProvenance?.Episode == null))
                    {
                        double balance = proposed.structureRuntime.ManaReserve;
                        var healed = validated.MonsterContinuity.Copy();
                        var restoration = MonsterContinuity.RestoreVacant(healed, validated.State, context.MonsterRecovery,
                            balance, OccupiedFloors(validated), revised ? context.RecoveryInputs.TrapRestoration : null,
                            revised ? validated.TrapApparatus : null, validated.CorridorContent);
                        if (balance != restoration.Wallet)
                        {
                            recoveryManaSpent += restoration.MonsterHealing;
                            optionalHealingManaSpent += restoration.OptionalHealing;
                            trapRestorationManaSpent += restoration.TrapRestoration;
                            var intermediate = DetachedCanonicalSaveSession.Open(candidate, context, limits);
                            var capture = DetachedRecognizedSaveStateSnapshot.CaptureWithMana(proposed, restoration.Wallet, limits);
                            var recovered = revised
                                ? intermediate.Session.PrepareVacantRestorationReplacement(capture, validated, healed, restoration.Traps)
                                : intermediate.Session.PrepareLiveReplacement(capture, validated.State, monsterContinuity: healed);
                            if (!recovered.IsSuccess) return Failure(recovered.Reason);
                            candidate = recovered.Update.GetBytes();
                            validated = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(candidate, context);
                        }
                    }
                }
                catch { return Failure(MonsterRecoveryRules.Invalid); }
            }
            DetachedCanonicalSaveSessionResult reopened = validated.IsValid
                ? (foregroundStage && ExactCompleteSaveAtomicPersistence.Same(prepared.Session.GetCurrentBytes(), candidate)
                    ? prepared : DetachedCanonicalSaveSession.Open(candidate, context, limits)) : null;
            if (!validated.IsValid || !validated.CurrentTargetValidated || reopened == null ||
                !reopened.IsSuccess)
                return Failure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
            if (!CanonicalMvpRouteProjection.TryPublishValidated(validated,
                    production, out SaveData runtime, out string publishReason))
                return Failure(publishReason ?? DetachedCanonicalSpatialMutation.ValidationFailedReason);
            if (validated.State.Floors.Count(f => f.ActivationState == FloorActivationState.Active) > 1)
            {
                using var diagnostic = ForegroundQualificationMetrics.Trace(ForegroundQualificationMetrics.Boundary.Feasibility,
                    ForegroundQualificationMetrics.Origin.FinalWrite);
                try { CaptureActiveFloorFeasibility(validated); }
                catch { return Failure("floor.lifecycle.invalid_state"); }
            }
            // Retain the exact final candidate (including healing) before any IO.
            // The observer receives an immutable session, never writable bytes.
            reportingPrepared?.Invoke((byte[])candidate.Clone(), validated.TimeProvenance, recoveryManaSpent, runtime.structureRuntime.ManaReserve);
            candidatePrepared?.Invoke(reopened.Session, validated.TimeProvenance);
            CandidatePrepared?.Invoke(session, reopened.Session, validated.TimeProvenance);
            string persistenceReason = ExactCompleteSaveAtomicPersistence.Persist(activePath, fileSystem, session.GetCurrentBytes(), candidate,
                limits.Canonical.Serialized.MaximumCollectionRecords, durable =>
                {
                    using var diagnostic = ForegroundQualificationMetrics.Trace(ForegroundQualificationMetrics.Boundary.SemanticReadback,
                        ForegroundQualificationMetrics.Origin.Readback);
                    // Always validate fresh durable bytes. For the foreground path,
                    // one round trip also supplies its session instead of repeating
                    // the entire parse/checkpoint reconstruction inside Open.
                    var readSession = foregroundStage ? DetachedCanonicalSaveSession.OpenForegroundReadback(durable, context, limits) :
                        DetachedCanonicalSaveSession.Open(durable, context, limits);
                    var readValidation = foregroundStage ? readSession.ForegroundValidation :
                        DetachedCompleteSaveContract.ParseValidateAndRoundTrip(durable, context);
                    if (readValidation?.IsValid != true || !readValidation.CurrentTargetValidated || !readSession.IsSuccess ||
                        !CanonicalMvpRouteProjection.TryPublishValidated(readValidation, production, out SaveData readRuntime, out _)) return false;
                    validated = readValidation; reopened = readSession; runtime = readRuntime;
                    return true;
                });
            var result = persistenceReason == null
                ? new DetachedCanonicalWriteResult(true, null, false, roomEffect, candidate,
                    reopened.Session, validated, runtime, recoveryManaSpent)
                : Failure(persistenceReason);
            if (result.IsSuccess)
            {
                result.OptionalHealingManaSpent = optionalHealingManaSpent;
                result.TrapRestorationManaSpent = trapRestorationManaSpent;
            }
            PublicationObserved?.Invoke(result);
            return result;
        }

        private DetachedCompleteSaveValidationResult ValidateSession(DetachedCanonicalSaveSession session) =>
            session == null || !recoveryBindingsValid ? null : DetachedCompleteSaveContract.ParseValidateAndRoundTrip(
                session.GetCurrentBytes(), context);

        private System.Collections.Generic.ISet<string> OccupiedFloors(DetachedCompleteSaveValidationResult owned)
        {
            var occupied = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            if (owned.LivingDungeon.IsDormant) return occupied;
            var profile = LivingDungeonContracts.Profile(owned.LivingDungeon, context.LivingDungeonProfiles);
            foreach (var party in owned.LivingDungeon.Parties)
            {
                var execution = LivingDungeonContracts.Restore(party, profile, progression: context.MonsterRecovery.Progression);
                if (execution.IsTerminal && !LivingDungeonForegroundConfig.IsProduction(profile.Id)) { execution.Abandon(); continue; }
                if (execution.TransferContract) { occupied.Add(execution.OccupiedFloor); execution.Abandon(); continue; }
                var last = execution.Inspect().LastStep;
                // Qualification-only route checkpoints can lack canonical floor identity.
                // Vacancy cannot be proven for these inputs, so recovery is ineligible.
                if (execution.Snapshot == null) { execution.Abandon(); return owned.State.Floors.Select(f => f.FloorInstanceId).ToHashSet(StringComparer.Ordinal); }
                int index = last?.FloorIndex ?? execution.Snapshot.Floors[0].FloorIndex;
                foreach (var floor in execution.Snapshot.Floors.Where(f => f.FloorIndex == index)) occupied.Add(floor.FloorInstanceId);
                execution.Abandon();
            }
            return occupied;
        }

        private bool CanonicalEqual(DetachedCanonicalSpatialSaveState left,
            DetachedCanonicalSpatialSaveState right)
        {
            SpatialContractResult<byte[]> a = CanonicalSpatialSaveSerializer.Serialize(left, limits.Canonical);
            SpatialContractResult<byte[]> b = CanonicalSpatialSaveSerializer.Serialize(right, limits.Canonical);
            return a.IsValid && b.IsValid &&
                ExactCompleteSaveAtomicPersistence.Same(a.Value, b.Value);
        }

        private static DetachedCanonicalWriteResult Failure(string reason) =>
            new DetachedCanonicalWriteResult(false, reason, false, false, null, null, null, null);
    }
}
