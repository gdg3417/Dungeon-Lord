using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Economy;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>What a finished building draft makes of a dungeon, and what it costs. The current game and the native dungeon
    /// both take it from here. Nothing is changed or saved.</summary>
    internal sealed class DungeonDraftFinalState
    {
        internal DetachedCanonicalSpatialSaveState Spatial { get; private set; }
        internal CorridorContentAuthority Corridor { get; private set; }
        internal SharedBranchKnowledgeAuthority Knowledge { get; private set; }
        internal MonsterContinuityState Monsters { get; private set; }
        internal StructuralEconomyPreview Quote { get; private set; }

        // A quote that is too expensive is still an answer. Every other obstacle is the returned reason.
        internal static string Resolve(DetachedCompleteSaveValidationResult owned, TransactionalDungeonDraft draft,
            DetachedCurrentTargetValidationContext context, DungeonDraftContext draftContext, CompletedResearchState completed,
            BasicBranchingResearchSnapshot branchingResearch, double mana, StructuralEconomySnapshot economy,
            ContentAcquisitionEconomySnapshot acquisition, IReadOnlyList<FormulaModifier> modifiers,
            Func<SavedSpatialFloor, FloorRouteEdge, CorridorContentAssignment, bool> rebuilt, out DungeonDraftFinalState result)
        {
            result = null;
            economy = economy?.At(completed);
            var limits = draftContext.SpatialLimits;
            var final = draft.ReadModel;
            if (!DetachedCanonicalProductionSemanticValidation.Validate(final, draftContext.Production, draftContext.Configuration,
                    limits.Spatial, draftContext.Occupancy, true, nativeRoomPlacement: draftContext.Native).IsValid)
                return TransactionalDungeonDraft.InvalidReason;
            var corridor = owned.CorridorContent;
            var knowledge = owned.BranchKnowledge;
            var permission = context.RecoveryInputs?.TrapPermission(owned.CompletedResearch);
            string[] corridorRetirements = Array.Empty<string>();
            if (draft.HasCorridorTrapIntent)
            {
                corridor = PhaseFiveSaveContracts.Canonicalize(corridor);
                string trapError = CorridorTrapDraft.ApplyAll(owned, final, corridor, draft.CorridorTrapIntents(),
                    draftContext.Production, permission, limits, out corridorRetirements, out _, roomContext: draftContext);
                if (trapError != null) return trapError;
                corridor = PhaseFiveSaveContracts.Canonicalize(corridor);
            }
            if (draft.HasRouteRenovation)
            {
                string branchReason = CorridorRenovationConsequences.BranchEntitlement(owned.State, final, draftContext.Production,
                    completed, branchingResearch);
                if (branchReason != null) return branchReason;
                var projection = CorridorRenovationConsequences.Project(owned, final, draft.CorridorDispositions(),
                    draftContext.Production, draftContext.Configuration, draftContext.RemovalPolicy, limits.Spatial,
                    permission, corridor, rebuilt);
                if (projection.Reason != null) return projection.Reason;
                corridor = projection.Corridor;
                knowledge = projection.Knowledge;
                final.LifecycleAndOwnership.ReturnedContents = projection.Returned;
            }
            var priced = StructuralEconomyService.PreviewFinalContentDraft(owned.State, final, owned.Investment,
                draft.FinalEconomicMovementTargets(final), mana, economy, acquisition,
                modifiers, draft.HasRouteRenovation ? draft.ExplicitStructuralRetirements : null,
                draft.TrapRetirements().Concat(corridorRetirements).ToArray(), owned.TrapApparatus,
                owned.CorridorContent, corridor);
            MonsterDraftEconomy.AdjustQuote(priced, owned, final, draft.MonsterIntents(), context, acquisition, economy, mana, out var monsters);
            result = new DungeonDraftFinalState { Spatial = final, Corridor = corridor, Knowledge = knowledge, Monsters = monsters, Quote = priced };
            return null;
        }
    }

    public sealed partial class DetachedCanonicalWriteAuthority
    {
        public DetachedCanonicalWriteResult CommitDungeonDraft(string activePath,
            ISpatialMigrationFileSystem fileSystem, DetachedCanonicalSaveSession session,
            SaveData currentRuntime, TransactionalDungeonDraft draft, GateEvaluationInput? purchaseInput = null)
        {
            if (draft == null || currentRuntime?.structureRuntime == null || fileSystem == null)
                return Failure(TransactionalDungeonDraft.InvalidReason);
            var draftContext = new DungeonDraftContext(production, configuration, context.RoomContentOccupancy, limits, compatibility, removalPolicy) {
                MonsterRuleIdentity = context.RecoveryInputs?.Progression == null ? null : context.RecoveryContext.Digest
            };
            if (!draft.MatchesRuleContext(draftContext)) return Failure(TransactionalDungeonDraft.IncompatibleReason);
            var owned = ValidateSession(session);
            if (owned?.CurrentTargetValidated != true || !owned.IsValid ||
                !CanonicalEqual(currentRuntime.validatedCanonicalSpatialState, owned.State))
                return Failure(TransactionalDungeonDraft.StaleReason);
            // A changed session is never treated as an idempotent retry of an editor command.
            try
            {
                if (!session.GetCurrentBytes().SequenceEqual(fileSystem.ReadAllBytes(activePath)))
                    return Failure(TransactionalDungeonDraft.StaleReason);
            }
            catch { return Failure(AtomicSaveFailedReason); }
            if (!draft.PrepareCommit(owned.State, draftContext, out var recovered, out string reason)) return Failure(reason);
            if (!recovered.VerifyInsertionRetirements(owned)) return Failure(StructuralRouteInsertionService.RetirementUnavailable);
            reason = DungeonDraftFinalState.Resolve(owned, recovered, context, draftContext, currentRuntime.completedResearch, branchingResearch,
                currentRuntime.structureRuntime.ManaReserve, economy, acquisition, economyModifiers, null, out var result);
            if (reason != null) return Failure(reason);
            var priced = result.Quote;
            if (currentRuntime.structureRuntime.PlacementLocked) return Failure("ui.banner.place_blocked_heat_crisis");
            if (priced.ContentAcquisitions > 0 || priced.MonsterProgressionCost > 0)
            {
                if (!purchaseInput.HasValue || purchaseInput.Value.ActionType != RestrictedActionType.Purchase)
                    return Failure("gate.error.offline_required");
                var gate = new RestrictedActionGateService().Evaluate(purchaseInput.Value);
                if (!gate.Allowed) return Failure(gate.MessageKey);
            }
            if (!priced.IsAffordable) return Failure(priced.Reason);
            var snapshot = DetachedRecognizedSaveStateSnapshot.CaptureWithMana(currentRuntime, priced.ResultingMana, limits);
            if (!snapshot.IsSuccess) return Failure(snapshot.Reason);
            var prepared = session.PrepareLiveReplacement(snapshot, result.Spatial, priced.Investment,
                result.Corridor, result.Knowledge, monsterContinuity: result.Monsters, trapPayments: priced.TrapPayments);
            var saved = PrepareAndPersist(activePath, fileSystem, session, prepared, false, ordinarySpend: priced.Cost > 0);
            if (saved.IsSuccess) draft.Committed();
            return saved;
        }
    }
}
