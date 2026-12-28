using System;
using System.IO;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using DungeonBuilder.M0.Economy;

namespace DungeonBuilder.M0
{
    public partial class SaveService
    {
        private readonly SimpleLogger _logger;
        private readonly SaveConfig _saveConfig;
        private readonly MigrationRunner _migrationRunner = new MigrationRunner();
        private SaveSpatialMigrationLimitsProfile _limits;
        private ProductionSpatialContentSnapshot _production;
        private RoomContentPositionMigrationProfilesSnapshot _positionMigrationProfiles;
        private RoomContentSpatialOccupancySnapshot _roomContentOccupancy;
        private StructuralContentRemovalPolicySnapshot _removalPolicy;
        private StructuralEconomySnapshot _economy;
        private ContentAcquisitionEconomySnapshot _acquisition;
        private BasicBranchingResearchSnapshot _branchingResearch;
        private FloorConstructionProfileSnapshot _floorConstructionProfiles;
        private FloorConstructionResearchSnapshot _floorConstructionResearch;
        internal int FloorPreviewConfigurationVersion { get; private set; }
        internal bool HasFloorConstructionPermission(SaveData current) =>
            CompletedResearchStateResolver.HasCompletedProject(current?.completedResearch, _floorConstructionResearch?.ResearchId);
        private FormulaModifier[] _economyModifiers = Array.Empty<FormulaModifier>();
        private Func<double> _monotonicSeconds = () => (double)System.Diagnostics.Stopwatch.GetTimestamp() / System.Diagnostics.Stopwatch.Frequency;
        private ITimeSource _timeSource = new SystemTimeSource();
        private RenovationUndo _undo;
        private sealed class RenovationUndo
        {
            internal DetachedCanonicalSpatialSaveState Previous;
            internal StructuralInvestmentRecord[] Investment;
            internal string Fingerprint;
            internal double Paid, Started;
        }
        public void ConfigureStructuralEconomy(StructuralEconomySnapshot economy, Func<double> monotonicSeconds = null,
            IReadOnlyList<FormulaModifier> modifiers = null)
        {
            _economy = economy; _economyModifiers = modifiers?.ToArray() ?? Array.Empty<FormulaModifier>();
            if (monotonicSeconds != null) _monotonicSeconds = monotonicSeconds; _undo = null;
        }
        public void InvalidateRenovationUndo() => _undo = null;
        public void ConfigureContentAcquisitionEconomy(ContentAcquisitionEconomySnapshot acquisition) => _acquisition = acquisition;
        public void ConfigureBasicBranchingResearch(BasicBranchingResearchSnapshot research) =>
            _branchingResearch = research;
        public void ConfigureFloorConstruction(FloorConstructionProfileSnapshot profiles,
            FloorConstructionResearchSnapshot research)
        { _floorConstructionProfiles = profiles; _floorConstructionResearch = research; FloorPreviewConfigurationVersion++; }
        public string PresentContentAcquisition(string categoryId, string optionId, SaveData current, Func<string, string> text,
            StructuralEconomyPreview preview = null) =>
            ContentAcquisitionEconomyPresenter.Present(_acquisition, categoryId, optionId,
                current?.structureRuntime?.ManaReserve ?? double.NaN, text, preview);
        internal DetachedCanonicalWriteResult SetQaMana(SaveData current, bool fillToCapacity)
        {
            if (!PrepareForegroundAction(ref current)) return ForegroundBlocked();
            if (!_canonicalConfigured || _canonicalSession == null || _canonicalFileSystem == null)
                return new DetachedCanonicalWriteResult(false,
                    DetachedCanonicalSpatialMutation.ValidationFailedReason, false, false,
                    null, null, null, null);
            var result = CreateWriteAuthority().SaveQaMana(SavePath, _canonicalFileSystem,
                _canonicalSession, current, fillToCapacity);
            if (result.IsSuccess)
            {
                _undo = null;
                _canonicalSession = result.Session;
                CanonicalRuntimePublished?.Invoke(result.RuntimeProjection);
            }
            return result;
        }

        public OfflinePassiveManaResult CommitOfflinePassiveMana(SaveData current,
            OfflinePassiveManaResult calculated)
        {
            if (calculated == null || !calculated.PersistenceRequired ||
                !calculated.CalculationAccepted || current == null)
                return calculated;
            if (!_canonicalConfigured || _canonicalSession == null || _canonicalFileSystem == null)
                return calculated.WithPersistence(
                    OfflinePassiveManaReason.StaleSession, false);

            DetachedCanonicalWriteResult write = CreateWriteAuthority().SaveOfflinePassiveMana(
                SavePath, _canonicalFileSystem, _canonicalSession, current,
                calculated.WalletAfter, calculated.SourceSavedUtcUnix,
                calculated.ObservedCurrentUtcUnix);
            if (!write.IsSuccess)
            {
                OfflinePassiveManaReason reason = string.Equals(write.Reason,
                    DetachedCanonicalWriteAuthority.OfflineStaleSessionReason,
                    StringComparison.Ordinal)
                    ? OfflinePassiveManaReason.StaleSession
                    : OfflinePassiveManaReason.PersistenceFailure;
                _logger.Error("Offline passive mana save failed: " + write.Reason);
                return calculated.WithPersistence(reason, false);
            }

            _undo = null;
            _canonicalSession = write.Session;
            CanonicalRuntimePublished?.Invoke(write.RuntimeProjection);
            _logger.Info("Offline passive mana grant persisted.");
            return calculated.WithPersistence(calculated.Reason, true, write.RecoveryManaSpent);
        }
        public double RenovationUndoRemainingSeconds
        {
            get
            {
                if (_undo == null || _economy == null) return 0;
                double elapsed = _monotonicSeconds() - _undo.Started;
                return StructuralEconomySnapshot.Nonnegative(elapsed) ? Math.Max(0, _economy.UndoSeconds - elapsed) : 0;
            }
        }
        public StructuralEconomyPreview PreviewStructuralEconomy(StructuralEditPreview spatial, SaveData current)
        {
            var owned = _canonicalSession == null ? null : DetachedCompleteSaveContract.ParseValidateAndRoundTrip(
                _canonicalSession.GetCurrentBytes(), _validationContext);
            return ProtectReservePreview(StructuralEconomyService.Preview(spatial, owned?.State, owned?.Investment,
                current?.structureRuntime?.ManaReserve ?? double.NaN, _economy, _economyModifiers), owned?.State,
                spatial?.DetachedCandidate, owned?.MonsterContinuity);
        }
        public DetachedCanonicalWriteResult UndoStructuralRenovation(SaveData current)
        {
            if (!PrepareForegroundAction(ref current)) return ForegroundBlocked();
            if (RenovationUndoRemainingSeconds <= 0)
            { _undo = null; return new DetachedCanonicalWriteResult(false, StructuralEconomyService.UndoUnavailableReason,
                false, false, null, null, null, null); }
            var result = CreateWriteAuthority().UndoRenovation(SavePath, _canonicalFileSystem, _canonicalSession,
                current, _undo.Previous, _undo.Investment, _undo.Fingerprint, _undo.Paid);
            if (result.IsSuccess)
            { _undo = null; _canonicalSession = result.Session; CanonicalRuntimePublished?.Invoke(result.RuntimeProjection); }
            return result;
        }
        private SpatialLayoutCompatibilitySnapshot _compatibility;
        private byte[] _legacyConfiguration;
        private RunSimulationConfig _legacyGameplayConfiguration;
        private DetachedCurrentTargetValidationContext _validationContext;
        private DetachedCanonicalSaveSession _canonicalSession;
        private ISpatialMigrationFileSystem _canonicalFileSystem;
        private SpatialMigrationActivationPreflight _canonicalPreflight;
        private bool _canonicalConfigured;
        private bool _narrowHallRepairAvailable;
        private string _narrowHallTrustedOriginalSha256;
        private int[] _narrowHallRepairTargets = Array.Empty<int>();
        private int _narrowHallRepairTargetPosition;
        private Func<string, SpatialMigrationActivationPreflight> _preflightEvaluator =
            SpatialMigrationFileSystemSelector.Evaluate;

        public event Action<SaveData> CanonicalRuntimePublished;

        public string SavePath { get; private set; }
        public DetachedCanonicalSaveSession CanonicalSession => _canonicalSession;
        internal MonsterRecoveryRules MonsterRules => _validationContext?.MonsterRecovery;
        public DungeonDraftContext DungeonDraftContext => _canonicalConfigured && _limits != null
            ? new DungeonDraftContext(_production, _legacyGameplayConfiguration, _roomContentOccupancy, _limits, _compatibility, _removalPolicy) {
                MonsterRuleIdentity = recoveryInputs?.Progression == null ? null : recoveryInputs.Identity.Digest, Native = NativePlay
            }
            : null;
        public bool TryRoomConstructionBaseCost(string definitionId, out double cost)
        { cost = 0; return _economy != null && _economy.TryRoom(definitionId, out cost); }
        public bool TryContentAcquisitionCost(string categoryId, string optionId, out double cost)
        { cost = double.NaN; return _acquisition != null && _acquisition.TryPrice(categoryId, optionId, out cost); }

        public void RefreshDraftPreviewBalance(StructuralEconomyPreview preview, double balance)
            => StructuralEconomyService.RefreshBalance(preview, balance, _economy);

        public StructuralEconomyPreview PreviewDungeonDraft(SaveData current, TransactionalDungeonDraft draft,
            DetachedCanonicalSpatialSaveState proposed = null)
        {
            if (draft == null || proposed == null && !draft.HasStructuralIntent && !draft.HasContentIntent && !draft.HasChanges ||
                !draft.IsStructurallyValid && !draft.CanPriceReconstruction || _canonicalSession == null && !NativePlay ||
                !draft.MatchesRuleContext(DungeonDraftContext) ||
                draft.BaselineFingerprint != DungeonDraftContext?.Fingerprint(current?.validatedCanonicalSpatialState)) return null;
            if (proposed != null && !DungeonDraftContext.Validate(proposed)) return null;
            var owned = BuildingOwner();
            if (owned?.IsValid != true) return null;
            if (!draft.VerifyInsertionRetirements(owned)) return null;
            return QuoteDungeonDraft(current, draft, owned, proposed ?? draft.ReadModel);
        }

        private StructuralEconomyPreview QuoteDungeonDraft(SaveData current, TransactionalDungeonDraft draft,
            DetachedCompleteSaveValidationResult owned, DetachedCanonicalSpatialSaveState candidate,
            StructuralRouteRenovation prospective = null, MonsterDraftIntent prospectiveMonster = null)
        {
            var corridor = owned.CorridorContent;
            string[] corridorRetirements = Array.Empty<string>();
            if (draft.HasCorridorTrapIntent)
            {
                candidate = DungeonDraftContext.Copy(candidate);
                corridor = PhaseFiveSaveContracts.Canonicalize(owned.CorridorContent);
                string reason = ApplyDraftCorridorTraps(owned, candidate, corridor,
                    draft.CorridorTrapIntents(), out corridorRetirements, out _);
                if (reason != null) return new StructuralEconomyPreview { Reason = reason };
                if (draft.HasRouteRenovation || prospective != null)
                {
                    var projection = ProjectCorridor(owned, candidate, draft.CorridorDispositions(prospective), corridor);
                    if (projection.Reason != null) return new StructuralEconomyPreview { Reason = projection.Reason };
                    candidate.LifecycleAndOwnership.ReturnedContents = projection.Returned;
                    corridor = projection.Corridor;
                }
            }
            var result = StructuralEconomyService.PreviewFinalContentDraft(owned.State, candidate, owned.Investment,
                draft.FinalEconomicMovementTargets(candidate, prospective), current?.structureRuntime?.ManaReserve ?? double.NaN,
                _economy, _acquisition, _economyModifiers,
                draft.HasRouteRenovation || prospective != null ? draft.EconomicRetirements(prospective) : null,
                draft.TrapRetirements().Concat(corridorRetirements).ToArray(), owned.TrapApparatus,
                owned.CorridorContent, corridor);
            var monsters = draft.MonsterIntents();
            if (prospectiveMonster != null) monsters = monsters.Append(prospectiveMonster);
            MonsterDraftEconomy.AdjustQuote(result, owned, candidate, monsters, _validationContext, _acquisition,
                _economy, current?.structureRuntime?.ManaReserve ?? double.NaN, out var condition);
            result.Monsters = condition;
            return result;
        }

        internal StructuralEconomyPreview PreviewMonsterDraft(SaveData current, TransactionalDungeonDraft draft,
            MonsterDraftIntent intent)
        {
            var owner = ValidateRouteDraftBaseline(current, draft);
            if (owner == null || intent == null || recoveryInputs?.Progression == null)
                return new StructuralEconomyPreview { Reason = TransactionalDungeonDraft.StaleReason };
            var spatial = draft.PreviewMonster(intent);
            if (!spatial.IsValid) return new StructuralEconomyPreview { Reason = spatial.Reason };
            if (intent.Acquires) intent.AcquiredId = spatial.Assignment.AssignmentId;
            if (!intent.HasExactPayload) return new StructuralEconomyPreview { Reason = MonsterProgressionRules.Invalid };
            return QuoteDungeonDraft(current, draft, owner, spatial.Candidate, prospectiveMonster: intent);
        }

        internal bool AcceptMonsterDraft(SaveData current, TransactionalDungeonDraft draft,
            MonsterDraftIntent intent, out string reason)
        {
            var quote = PreviewMonsterDraft(current, draft, intent);
            reason = quote.Reason;
            return quote.IsAffordable && draft.ChangeMonster(intent);
        }

        // A confirmed immediate purchase uses the same command and canonical writer
        // without creating or consuming a recoverable construction draft.
        private sealed class ImmediateMonsterDraftStore : IDungeonDraftStore
        {
            private byte[] bytes;
            public bool OutcomeUnknown => false;
            public byte[] Read() => bytes;
            public bool Write(byte[] expected, byte[] next)
            {
                if (!Matches(expected)) return false;
                bytes = next;
                return true;
            }
            public bool Delete(byte[] expected) => Write(expected, null);
            private bool Matches(byte[] expected) => bytes == null ? expected == null :
                expected != null && bytes.SequenceEqual(expected);
        }

        private TransactionalDungeonDraft CreateImmediateMonsterDraft(SaveData current) =>
            TransactionalDungeonDraft.Create(current?.validatedCanonicalSpatialState, DungeonDraftContext,
                new ImmediateMonsterDraftStore());

        internal StructuralEconomyPreview PreviewImmediateMonsterAdvancement(SaveData current, MonsterDraftIntent intent)
        {
            // Successful foreground adoption presents its new canonical snapshot
            // synchronously, before the writer clears its in-flight flag.
            if (RequiresCanonicalRecovery) return new StructuralEconomyPreview
                { Reason = DetachedCanonicalWriteAuthority.RecoveryRequiredReason };
            if (current?.structureRuntime?.PlacementLocked == true) return new StructuralEconomyPreview
                { Reason = "ui.banner.place_blocked_heat_crisis" };
            return PreviewMonsterDraft(current, CreateImmediateMonsterDraft(current), intent);
        }

        internal DetachedCanonicalWriteResult AdvanceMonsterImmediately(SaveData current, MonsterDraftIntent intent,
            double quotedCost, long quotedReserve, Func<GateEvaluationInput> purchaseInput)
        {
            if (intent?.Operation != MonsterDraftOperation.Advance || purchaseInput == null)
                return Reject(TransactionalDungeonDraft.InvalidReason);
            if (!PrepareForegroundAction(ref current)) return ForegroundBlocked();
            try
            {
                var construction = CreateDungeonDraftStore();
                if (construction == null) return Reject(TransactionalDungeonDraft.InvalidReason);
                if (construction.Read() != null) return Reject("ui.dungeon.monster.finish_edit");
            }
            catch (System.IO.IOException) { return Reject(TransactionalDungeonDraft.RecoveryFailedReason); }

            var immediate = CreateImmediateMonsterDraft(current);
            var quote = PreviewMonsterDraft(current, immediate, intent);
            if (!quote.IsAffordable) return Reject(quote.Reason);
            if (quote.MonsterProgressionCost != quotedCost || quote.RequiredReserveAfter != quotedReserve)
                return Reject("ui.dungeon.monster.quote_changed");
            if (!immediate.ChangeMonster(intent) || !immediate.FlushNext())
                return Reject(immediate.Reason ?? TransactionalDungeonDraft.InvalidReason);
            return PublishDungeonDraft(current, immediate, purchaseInput());

            DetachedCanonicalWriteResult Reject(string reason) =>
                new DetachedCanonicalWriteResult(false, reason, false, false, null, null, null, null);
        }

        private string ApplyDraftCorridorTraps(DetachedCompleteSaveValidationResult owner,
            DetachedCanonicalSpatialSaveState candidate, CorridorContentAuthority corridor,
            IEnumerable<DungeonDraftCorridorTrap> intents, out string[] retired, out CorridorContentAssignment latest,
            Dictionary<string, int> acquisitions = null) =>
            CorridorTrapDraft.ApplyAll(owner, candidate, corridor, intents, _production,
                _validationContext?.RecoveryInputs?.TrapPermission(owner.CompletedResearch), _limits.Canonical, out retired, out latest,
                acquisitions, DungeonDraftContext);

        internal CorridorContentAssignment[] PreviewCorridorTrapDraft(SaveData current, TransactionalDungeonDraft draft,
            DungeonDraftCorridorTrap prospective, out CorridorContentAssignment selected, out string reason) =>
            PreviewCorridorTrapDraft(current, draft, prospective, out selected, out reason, out _);

        internal CorridorContentAssignment[] PreviewCorridorTrapDraft(SaveData current, TransactionalDungeonDraft draft,
            DungeonDraftCorridorTrap prospective, out CorridorContentAssignment selected, out string reason,
            out DetachedCanonicalSpatialSaveState projectedLayout)
        {
            projectedLayout = null;
            selected = null;
            reason = TransactionalDungeonDraft.StaleReason;
            var owner = ValidateRouteDraftBaseline(current, draft);
            if (owner == null) return Array.Empty<CorridorContentAssignment>();
            var corridor = PhaseFiveSaveContracts.Canonicalize(owner.CorridorContent);
            if (prospective != null)
                prospective.OriginalCorridor ??= CorridorTrapDraft.Fingerprint(owner.CorridorContent, _limits.Canonical);
            var commands = draft.CorridorTrapIntents();
            if (prospective?.AssignmentId != null && prospective.Operation != CorridorTrapOperation.Redeploy)
            {
                var acquisitions = new Dictionary<string, int>(StringComparer.Ordinal);
                var projected = PhaseFiveSaveContracts.Canonicalize(owner.CorridorContent);
                string error = ApplyDraftCorridorTraps(owner, draft.ReadModel, projected, commands, out _, out _, acquisitions);
                if (error == null && acquisitions.TryGetValue(prospective.AssignmentId, out int sequence))
                {
                    prospective.AssignmentId = null;
                    prospective.AcquisitionIntent = sequence;
                }
            }
            if (prospective != null) commands = commands.Append(prospective);
            var layout = draft.ReadModel;
            reason = ApplyDraftCorridorTraps(owner, layout, corridor, commands, out _, out selected);
            if (reason == null && draft.HasRouteRenovation)
            {
                var projected = ProjectCorridor(owner, layout, draft.CorridorDispositions(), corridor);
                reason = projected.Failure;
                corridor = projected.Corridor;
                if (reason == null) layout.LifecycleAndOwnership.ReturnedContents = projected.Returned;
            }
            if (reason == null) projectedLayout = layout;
            return reason == null ? PhaseFiveSaveContracts.Canonicalize(corridor).Assignments :
                Array.Empty<CorridorContentAssignment>();
        }

        internal bool AcceptCorridorTrapDraft(SaveData current, TransactionalDungeonDraft draft,
            DungeonDraftCorridorTrap intent, out string reason)
        {
            PreviewCorridorTrapDraft(current, draft, intent, out _, out reason);
            if (reason != null) return false;
            if (draft.ChangeCorridorTrap(intent)) return true;
            reason = draft.Reason;
            return false;
        }

        internal int CorridorTrapCapacity(SaveData current, FloorRouteEdge edge) =>
            edge?.ConnectionKind != FloorRouteConnectionKind.PhysicalCorridor ? 0 :
            _validationContext?.RecoveryInputs?.TrapPermission(current?.completedResearch)?.Capacity(edge.CorridorTiles.Distinct().Count()) ?? 0;
        internal string[] EligibleRouteInsertions(SaveData current, TransactionalDungeonDraft draft, string floorId)
        {
            var owner = ValidateRouteDraftBaseline(current, draft);
            var floor = owner?.State.Floors.SingleOrDefault(f => f.FloorInstanceId == floorId);
            return floor?.Layout.Edges.Where(e => StructuralRouteInsertionService.RetirementEligible(owner, floorId, e.EdgeId))
                .Select(e => e.EdgeId).OrderBy(id => id, StringComparer.Ordinal).ToArray() ?? Array.Empty<string>();
        }

        internal StructuralRouteInsertionPreview PreviewRouteInsertion(SaveData current, TransactionalDungeonDraft draft,
            StructuralRouteInsertionRequest request, out StructuralEconomyPreview quote)
        {
            quote = null;
            var owner = ValidateRouteDraftBaseline(current, draft);
            if (!StructuralRouteInsertionService.RetirementEligible(owner, request?.FloorInstanceId, request?.ReplacedEdgeId))
                return StructuralRouteInsertionService.Fail(StructuralRouteInsertionService.RetirementUnavailable);
            var preview = draft.PreviewRouteGeometry(request);
            if (preview.IsValid) quote = QuoteDungeonDraft(current, draft, owner, preview.Candidate);
            return preview;
        }

        internal StructuralRouteInsertionRequest SuggestRouteInsertion(SaveData current, TransactionalDungeonDraft draft,
            string floorId, string edgeId, string roomId)
        {
            var owner = ValidateRouteDraftBaseline(current, draft);
            if (!StructuralRouteInsertionService.RetirementEligible(owner, floorId, edgeId)) return null;
            return draft.SuggestRouteInsertion(floorId, edgeId, roomId, candidate =>
            {
                var quote = QuoteDungeonDraft(current, draft, owner, candidate);
                return quote.Reason == null || quote.Reason == StructuralEconomyService.InsufficientReason ||
                    quote.Reason == MonsterRecoveryRules.Insufficient ? quote.Cost : null;
            });
        }

        internal bool AcceptRouteInsertion(SaveData current, TransactionalDungeonDraft draft, StructuralRouteInsertionRequest request) =>
            draft?.AcceptRouteInsertion(request, ValidateRouteDraftBaseline(current, draft)) == true;

        internal StructuralRouteRenovationPreview PreviewRenovation(SaveData current, TransactionalDungeonDraft draft,
            StructuralRouteRenovation intent, out StructuralEconomyPreview quote)
        {
            quote = null;
            var owner = ValidateRouteDraftBaseline(current, draft);
            if (owner == null) return new StructuralRouteRenovationPreview { Reason = TransactionalDungeonDraft.StaleReason };
            var preview = draft.PreviewRenovation(intent);
            if (!preview.IsValid) return preview;
            if (intent.Kind == StructuralRouteRenovationKind.ConnectBranch)
                preview.Reason = CorridorRenovationConsequences.BranchEntitlement(owner.State, preview.Candidate, _production,
                    current.completedResearch, _branchingResearch);
            if (preview.IsValid && intent.IsCorridorDisposition)
                preview.Reason = ValidateCorridorDisposition(owner, draft, preview.Candidate, intent);
            if (preview.IsValid) quote = QuoteDungeonDraft(current, draft, owner, preview.Candidate, prospective: intent);
            return preview;
        }

        internal AuthoredRouteGeometry SuggestRenovation(SaveData current, TransactionalDungeonDraft draft,
            StructuralRouteRenovation intent)
        {
            var owner = ValidateRouteDraftBaseline(current, draft);
            if (owner == null) return null;
            return draft.SuggestRenovation(intent, preview =>
            {
                var quote = QuoteDungeonDraft(current, draft, owner, preview.Candidate, prospective: intent);
                return quote.Reason == null || quote.Reason == StructuralEconomyService.InsufficientReason ||
                    quote.Reason == MonsterRecoveryRules.Insufficient ? quote.Cost - quote.CreditedRefund : (double?)null;
            });
        }

        internal CorridorContentAssignment[] DisplacedCorridorContents(SaveData current, TransactionalDungeonDraft draft,
            out string blocker)
        {
            blocker = null;
            if (draft?.HasRouteRenovation != true) return Array.Empty<CorridorContentAssignment>();
            var owner = ValidateRouteDraftBaseline(current, draft);
            if (owner == null)
            {
                blocker = TransactionalDungeonDraft.StaleReason;
                return Array.Empty<CorridorContentAssignment>();
            }
            var dispositions = draft.CorridorDispositions();
            var layout = draft.ReadModel;
            var corridor = PhaseFiveSaveContracts.Canonicalize(owner.CorridorContent);
            blocker = ApplyDraftCorridorTraps(owner, layout, corridor, draft.CorridorTrapIntents(), out _, out _);
            if (blocker != null) return Array.Empty<CorridorContentAssignment>();
            var result = ProjectCorridor(owner, layout, dispositions, corridor);
            blocker = result.Reason;
            return owner.CorridorContent.Assignments.Where(item => result.Unresolved.ContainsKey(item.AssignmentId) ||
                dispositions.Any(intent => intent.TargetId == item.AssignmentId))
                .OrderByDescending(item => result.Unresolved.ContainsKey(item.AssignmentId))
                .ThenBy(item => item.AssignmentId, StringComparer.Ordinal).ToArray();
        }

        private CorridorRenovationConsequences.Projection ProjectCorridor(DetachedCompleteSaveValidationResult owner,
            DetachedCanonicalSpatialSaveState candidate, StructuralRouteRenovation[] dispositions, CorridorContentAuthority corridor = null) =>
            CorridorRenovationConsequences.Project(owner, candidate, dispositions, _production,
                _legacyGameplayConfiguration, _removalPolicy, _limits.Canonical.Spatial,
                _validationContext?.RecoveryInputs?.TrapPermission(owner.CompletedResearch), corridor,
                NativePlay ? NativeBuilding().Rebuilt : null);

        private DetachedCompleteSaveValidationResult BuildingOwner() => NativePlay ? NativeBuilding?.Invoke()?.Owner :
            DetachedCompleteSaveContract.ParseValidateAndRoundTrip(_canonicalSession.GetCurrentBytes(), _validationContext);

        private string ValidateCorridorDisposition(DetachedCompleteSaveValidationResult owner, TransactionalDungeonDraft draft,
            DetachedCanonicalSpatialSaveState candidate, StructuralRouteRenovation intent)
        {
            var decisions = draft.CorridorDispositions();
            var previous = decisions.SingleOrDefault(item => item.TargetId == intent.TargetId && item.FloorInstanceId == intent.FloorInstanceId);
            candidate = DungeonDraftContext.Copy(candidate);
            var corridor = PhaseFiveSaveContracts.Canonicalize(owner.CorridorContent);
            string trapFailure = ApplyDraftCorridorTraps(owner, candidate, corridor, draft.CorridorTrapIntents(), out _, out _);
            if (trapFailure != null) return trapFailure;
            var before = ProjectCorridor(owner, candidate, decisions, corridor);
            bool cancel = intent.Kind == StructuralRouteRenovationKind.CancelCorridorDisposition;
            if (!owner.CorridorContent.Assignments.Any(item => item.AssignmentId == intent.TargetId &&
                item.FloorInstanceId == intent.FloorInstanceId) ||
                (previous == null && (cancel || !before.Unresolved.ContainsKey(intent.TargetId))) ||
                (previous?.Kind == intent.Kind &&
                    (intent.Kind != StructuralRouteRenovationKind.ReassignCorridorContent ||
                        previous.DestinationNodeId == intent.DestinationNodeId && previous.Anchor.Equals(intent.Anchor))))
                return CorridorRenovationConsequences.InvalidDispositionReason;

            var after = ProjectCorridor(owner, candidate, draft.CorridorDispositions(intent), corridor);
            if (after.Failure != null) return after.Failure;
            if (!cancel && after.Unresolved.TryGetValue(intent.TargetId, out var reason)) return reason;
            return after.Unresolved.Keys.Any(id => id != intent.TargetId && !before.Unresolved.ContainsKey(id))
                ? CorridorContentMutationService.OccupiedReason : null;
        }

        internal bool CanReturnDisplacedCorridorContent(CorridorContentAssignment item) =>
            item != null && StructuralContentRemovalPolicyAuthority.TryResolve(_removalPolicy, item.CategoryId,
                item.OptionId, out var policy, out _) && policy == StructuralContentRemovalPolicy.ReturnToPlayerCustody;

        internal bool AcceptRenovation(SaveData current, TransactionalDungeonDraft draft,
            StructuralRouteRenovation intent, out string reason)
        {
            var preview = PreviewRenovation(current, draft, intent, out _);
            reason = preview.Reason;
            if (!preview.IsValid) return false;
            if (draft.AcceptRenovation(intent)) return true;
            reason = draft.Reason;
            return false;
        }

        private DetachedCompleteSaveValidationResult ValidateRouteDraftBaseline(SaveData current, TransactionalDungeonDraft draft)
        {
            if (draft == null || draft.IsClosed || _canonicalSession == null && !NativePlay) return null;
            var context = DungeonDraftContext;
            if (context == null || !draft.MatchesRuleContext(context) ||
                draft.BaselineFingerprint != context.Fingerprint(current?.validatedCanonicalSpatialState)) return null;
            var owner = BuildingOwner();
            return owner?.IsValid == true && owner.CurrentTargetValidated &&
                draft.BaselineFingerprint == context.Fingerprint(owner.State) ? owner : null;
        }

        public IDungeonDraftStore CreateDungeonDraftStore() => _canonicalConfigured && _canonicalFileSystem != null
            ? new FileDungeonDraftStore(SavePath + ".editor-draft", _canonicalFileSystem, _limits) : null;
        public DetachedCanonicalWriteResult CommitDungeonDraft(SaveData current, TransactionalDungeonDraft draft, GateEvaluationInput? purchaseInput = null)
        {
            if (!PrepareForegroundAction(ref current)) return ForegroundBlocked();
            return PublishDungeonDraft(current, draft, purchaseInput);
        }

        private DetachedCanonicalWriteResult PublishDungeonDraft(SaveData current, TransactionalDungeonDraft draft, GateEvaluationInput? purchaseInput)
        {
            if (!_canonicalConfigured || _canonicalSession == null || _canonicalFileSystem == null)
                return new DetachedCanonicalWriteResult(false, TransactionalDungeonDraft.InvalidReason,
                    false, false, null, null, null, null);
            var result = CreateWriteAuthority().CommitDungeonDraft(SavePath, _canonicalFileSystem,
                _canonicalSession, current, draft, purchaseInput);
            if (result.IsSuccess)
            { _undo = null; _canonicalSession = result.Session; CanonicalRuntimePublished?.Invoke(result.RuntimeProjection); }
            return result;
        }
#if UNITY_EDITOR
        internal SaveSpatialMigrationLimitsProfile CanonicalLimitsForTests => _limits;
        internal StructuralEconomySnapshot StructuralEconomyForTests => _economy;
        internal void SetTimeSourceForTests(ITimeSource timeSource) =>
            _timeSource = timeSource ?? throw new ArgumentNullException(nameof(timeSource));
#endif
        public bool NarrowHallRepairAvailable => _narrowHallRepairAvailable;
        public IReadOnlyList<int> NarrowHallRepairTargets => _narrowHallRepairTargets;
        public int NarrowHallRepairTargetRoomIndex => _narrowHallRepairTargets.Length == 0 ? 0 :
            _narrowHallRepairTargets[Math.Min(_narrowHallRepairTargetPosition,
                _narrowHallRepairTargets.Length - 1)];

        public void SelectNarrowHallRepairTarget(int roomIndex)
        {
            int position = Array.IndexOf(_narrowHallRepairTargets, roomIndex);
            if (_narrowHallRepairAvailable && position >= 0) _narrowHallRepairTargetPosition = position;
        }

        internal void SetPreflightEvaluatorForTests(
            Func<string, SpatialMigrationActivationPreflight> evaluator)
        { _preflightEvaluator = evaluator ?? SpatialMigrationFileSystemSelector.Evaluate; }

        public void ConfigureCanonical(SaveSpatialMigrationLimitsProfile limits,
            ProductionSpatialContentSnapshot production, SpatialLayoutCompatibilitySnapshot compatibility,
            RunSimulationConfig legacyGameplayConfiguration, byte[] legacyConfiguration,
            RoomContentPositionMigrationProfilesSnapshot positionMigrationProfiles = null,
            RoomContentSpatialOccupancySnapshot roomContentOccupancy = null)
        {
            FloorPreviewConfigurationVersion++;
            _canonicalConfigured = true;
            _limits = limits; _production = production; _compatibility = compatibility;
            _legacyGameplayConfiguration = legacyGameplayConfiguration;
            _legacyConfiguration = legacyConfiguration == null ? null : (byte[])legacyConfiguration.Clone();
            _positionMigrationProfiles = positionMigrationProfiles;
            _roomContentOccupancy = roomContentOccupancy;
            LivingDungeonProfile foregroundProfile = null;
            try {
                var policy = LivingDungeonForegroundConfig.LoadTwoFloor();
                if (limits != null) foregroundProfile = policy.CreateProfile(limits.Canonical.ForSchema(13).Serialized);
                ForegroundConfiguration = foregroundProfile == null ? null : policy;
            }
            catch { ForegroundConfiguration = null; }
            _validationContext = limits == null || production == null || compatibility == null ||
                legacyConfiguration == null || positionMigrationProfiles == null ||
                roomContentOccupancy == null ? null : new DetachedCurrentTargetValidationContext(
                    compatibility, production, legacyConfiguration, limits.Canonical,
                    roomContentOccupancy, livingDungeonProfiles: foregroundProfile == null ? null : new[] { foregroundProfile,
                        LivingDungeonForegroundConfig.Load().CreateProfile(limits.Canonical.ForSchema(13).Serialized) },
                    monsterRecovery: MonsterRecoveryRules.Capture(legacyGameplayConfiguration));
        }

        public void ConfigureStructuralRemovalPolicy(StructuralContentRemovalPolicySnapshot policy) =>
            _removalPolicy = policy;

        public SaveService(SimpleLogger logger, SaveConfig saveConfig)
            : this(logger, saveConfig, Application.persistentDataPath)
        {
        }

        public SaveService(SimpleLogger logger, SaveConfig saveConfig, string persistentDataDirectory)
        {
            _logger = logger;
            _saveConfig = saveConfig;

            string fileName = (saveConfig != null && !string.IsNullOrEmpty(saveConfig.fileName))
                ? saveConfig.fileName
                : "save_primary.json";

            string baseDirectory = !string.IsNullOrEmpty(persistentDataDirectory)
                ? persistentDataDirectory
                : Application.persistentDataPath;

            SavePath = Path.Combine(baseDirectory, fileName);
        }

        public SaveData LoadOrCreate(string contentVersion, out string banner)
        {
            if (NativePlay) { banner = ForegroundBlocked().Reason; return null; }
            _undo = null;
            LastLoadCreatedNative = false;
            banner = string.Empty;

            // Unconfigured instances are retained only for schema<=6 test/repair compatibility.
            if (!_canonicalConfigured) return LoadOrCreateLegacy(contentVersion, out banner);
            if (_validationContext == null || _limits == null)
            { banner = Gd66MigrationReasonRegistry.PlayerLocalizationKey("gd66.profile.invalid"); return null; }
            SpatialMigrationActivationPreflight preflight = _canonicalPreflight ??
                _preflightEvaluator(SavePath);
            if (!AdoptQualifiedPreflight(preflight))
            { banner = Gd66MigrationReasonRegistry.PlayerLocalizationKey(preflight?.Reason ??
                DetachedSpatialMigrationTransaction.PathInvalidReason); return null; }
            bool activeExists = _canonicalFileSystem.Exists(SavePath);
            bool evidenceExists;
            try { evidenceExists = HasOwnedRecoveryEvidence(); }
            catch
            { banner = Gd66MigrationReasonRegistry.PlayerLocalizationKey(
                DetachedCanonicalWriteAuthority.RecoveryRequiredReason); return null; }
            if (!activeExists && !evidenceExists)
            {
                SaveData initial = CreateNew(contentVersion);
                NativeCanonicalSaveResult created;
                if (recoveryInputs != null && UsesAtomicRecovery) {
                    if (recoveryPublicationUncertain) { banner = RecoveryEpisode.PlayerLocalizationKey(RecoveryEpisode.Invalid); return null; }
                    pendingRecoveryObservation = recoveryTime.BeginNativePublication();
                    created = NativeCanonicalSaveCreator.CreatePrecise(SavePath, _canonicalFileSystem, initial,
                        _production, _limits, _acquisition, recoveryInputs, pendingRecoveryObservation.Through,
                        (session, time) => RetainPublication(null, session, time));
                    if (created.IsSuccess) {
                        var proof = new DetachedCanonicalWriteResult(true, null, false, false, created.Session.GetCurrentBytes(),
                            created.Session, created.Validation, created.RuntimeProjection);
                        recoveryTime.RecoveryPublicationSucceeded(pendingRecoveryObservation, proof);
                        pendingRecoveryObservation = null; pendingCandidate = null;
                    } else {
                        recoveryTime.RecoveryPublicationUncertain(pendingRecoveryObservation);
                        recoveryPublicationUncertain = true; foregroundRecoveryRequired = true;
                    }
                } else created = NativeCanonicalSaveCreator.Create(SavePath,
                    _canonicalFileSystem, initial, _compatibility, _production, _legacyConfiguration,
                    _limits, _acquisition, _roomContentOccupancy, _validationContext.MonsterRecovery);
                if (!created.IsSuccess)
                { banner = created.Reason == ContentAcquisitionEconomySnapshot.InvalidReason ? created.Reason :
                    Gd66MigrationReasonRegistry.PlayerLocalizationKey(created.Reason); return null; }
                // The creator emits a dormant owner. Bind its session to this
                // application's explicitly supported executable profiles before
                // any foreground activation can prepare a replacement.
                var supported = DetachedCanonicalSaveSession.Open(created.Session.GetCurrentBytes(), _validationContext, _limits);
                if (!supported.IsSuccess) { banner = Gd66MigrationReasonRegistry.PlayerLocalizationKey(supported.Reason); return null; }
                _canonicalSession = supported.Session;
                LastLoadCreatedNative = true;
                return created.RuntimeProjection;
            }
            var coordinator = new DetachedSpatialSaveLoadCoordinator(_limits, _compatibility, _production,
                _legacyConfiguration, new Dictionary<string, byte[]>(),
                new RawSaveEnvelopeVersionContract(1, 6), CreateBlankFloorContract(),
                _positionMigrationProfiles, _roomContentOccupancy,
                livingDungeonProfiles: _validationContext.LivingDungeonProfiles, monsterRecovery: _validationContext.MonsterRecovery);
            if (recoveryInputs != null) coordinator.ConfigureRecovery(recoveryInputs, recoveryTime, historicalRecoveryEvidence);
            bool resolvingNativePublication = pendingCandidate != null && pendingPredecessor == null && pendingRecoveryObservation?.Closure == true;
            DetachedSpatialSaveLoadResult loaded = coordinator.Load(SavePath, preflight);
            if (!loaded.IsSuccess)
            {
                _narrowHallRepairAvailable = loaded.TrustedPayload == SpatialTrustedPayload.Original &&
                    loaded.Reason == DetachedSpatialMigrationPreparer.NarrowHallReason;
                _narrowHallTrustedOriginalSha256 = null;
                if (_narrowHallRepairAvailable)
                {
                    try
                    {
                        byte[] trusted = _canonicalFileSystem.ReadAllBytes(SavePath);
                        _narrowHallTrustedOriginalSha256 = SpatialContractSha256.Compute(trusted);
                        RawSavePayloadClassification trustedClassification = RawSavePayloadClassifier.Classify(
                            trusted, _limits.Raw, new RawSaveEnvelopeVersionContract(1, 6),
                            CreateBlankFloorContract());
                        _narrowHallRepairTargets = LegacyNarrowHallRepair.FindRepairTargets(
                            trustedClassification).ToArray();
                        _narrowHallRepairTargetPosition = 0;
                        if (_narrowHallRepairTargets.Length == 0) ClearNarrowHallRepairAuthorization();
                    }
                    catch { ClearNarrowHallRepairAuthorization(); }
                }
                _logger.Error("GD66 load failed: " + loaded.Reason);
                banner = RecoveryEpisode.PlayerLocalizationKey(loaded.Reason);
                return null;
            }
            _canonicalSession = loaded.Session;
            if (resolvingNativePublication && recoveryTime.PendingRecoveryPublication == null) {
                LastLoadCreatedNative = true;
                AdoptRecoveryPublication(new DetachedCanonicalWriteResult(true, null, false, false, loaded.GetValidatedBytes(),
                    loaded.Session, loaded.Validation, loaded.RuntimeProjection));
            }
            _narrowHallRepairAvailable = false;
            _narrowHallTrustedOriginalSha256 = null;
            return loaded.RuntimeProjection;
        }

        public SaveData RepairNarrowHallToBasicAndRetry(string contentVersion, out string banner)
        {
            if (NativePlay) { banner = ForegroundBlocked().Reason; return null; }
            banner = string.Empty;
            if (!_narrowHallRepairAvailable || _canonicalFileSystem == null ||
                !_canonicalFileSystem.Exists(SavePath))
            { banner = Gd66MigrationReasonRegistry.PlayerLocalizationKey(
                DetachedSpatialMigrationPreparer.NarrowHallReason); return null; }
            byte[] original;
            try { original = _canonicalFileSystem.ReadAllBytes(SavePath); }
            catch { banner = Gd66MigrationReasonRegistry.PlayerLocalizationKey(
                DetachedCanonicalWriteAuthority.RecoveryRequiredReason); return null; }
            if (!SpatialContractSha256.IsCanonical(_narrowHallTrustedOriginalSha256) ||
                SpatialContractSha256.Compute(original) != _narrowHallTrustedOriginalSha256)
            {
                ClearNarrowHallRepairAuthorization();
                return LoadOrCreate(contentVersion, out banner);
            }
            RawLegacyBlankFloorContract blank = CreateBlankFloorContract();
            var versions = new RawSaveEnvelopeVersionContract(1,
                SaveMigration.LegacyCompatibilitySchemaVersion);
            RawSavePayloadClassification classification = RawSavePayloadClassifier.Classify(
                original, _limits.Raw, versions, blank);
            LegacyNarrowHallRepairResult repaired = LegacyNarrowHallRepair.Prepare(original,
                classification, _limits.Raw, versions, blank, NarrowHallRepairTargetRoomIndex);
            if (!repaired.IsSuccess)
            { banner = Gd66MigrationReasonRegistry.PlayerLocalizationKey(repaired.Reason); return null; }
            byte[] candidate = repaired.GetBytes();
            string persistenceReason = ExactCompleteSaveAtomicPersistence.Persist(SavePath,
                _canonicalFileSystem, original, candidate,
                _limits.Canonical.Serialized.MaximumCollectionRecords);
            if (persistenceReason != null)
            { banner = Gd66MigrationReasonRegistry.PlayerLocalizationKey(persistenceReason); return null; }
            ClearNarrowHallRepairAuthorization();
            return LoadOrCreate(contentVersion, out banner);
        }

        private void ClearNarrowHallRepairAuthorization()
        {
            _narrowHallRepairAvailable = false;
            _narrowHallTrustedOriginalSha256 = null;
            _narrowHallRepairTargets = Array.Empty<int>();
            _narrowHallRepairTargetPosition = 0;
        }

        private SaveData LoadOrCreateLegacy(string contentVersion, out string banner)
        {
            banner = string.Empty;
            if (!File.Exists(SavePath)) return CreateNew(contentVersion);
            try
            {
                string json = File.ReadAllText(SavePath);
                SaveRoot root = TryParseSaveRoot(json);
                if (root == null)
                { banner = "Save file invalid. Created a new save."; ArchiveCorruptSave(); return CreateNew(contentVersion); }
                _migrationRunner.Run(root, SaveMigration.LegacyCompatibilitySchemaVersion, out _);
                root = SaveMigration.MigrateToLatest(root);
                return root.primary;
            }
            catch
            { banner = "Save load failed. Created a new save."; ArchiveCorruptSave(); return CreateNew(contentVersion); }
        }

        internal ResearchTimingRules ResearchTiming => recoveryInputs?.ResearchTiming;
        internal ResearchProjectCatalog ResearchProjects => recoveryInputs?.ResearchProjects;

        internal bool CanStagePaidResearch => BeforeForegroundAction != null && ForegroundCurrent != null &&
            recoveryTime?.ForegroundPresentationActive == true &&
            !recoveryTime.HasDeferredRecovery && !RequiresCanonicalRecovery;

        internal long ResearchProtectedReserve(SaveData candidate) =>
            MonsterContinuity.RequiredReserve(candidate.validatedCanonicalSpatialState, _validationContext.MonsterRecovery,
                candidate.monsterContinuity);

        internal PlayerResearchActionResult CommitPlayerResearchTransition(SaveData current,
            Func<SaveData, PlayerResearchActionResult> stage, bool paidStart = false)
        {
            if (!PrepareForegroundAction(ref current))
                return PlayerResearchActionHandler.PersistenceFailure(ForegroundBlocked().Reason);
            // Unconfigured services are schema <= 6 test/repair compatibility only.
            // Supported Bootstrap play loads/migrates through the canonical authority.
            if (!_canonicalConfigured || _canonicalSession == null || _canonicalFileSystem == null || stage == null)
                return PlayerResearchActionHandler.PersistenceFailure(DetachedCanonicalSpatialMutation.ValidationFailedReason);

            SaveData candidate;
            PlayerResearchActionResult action;
            try
            {
                var owned = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(_canonicalSession.GetCurrentBytes(), _validationContext);
                if (owned?.CurrentTargetValidated != true || !owned.IsValid)
                    return PlayerResearchActionHandler.PersistenceFailure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
                if (paidStart)
                {
                    var committedHistory = JsonUtility.FromJson<SaveRoot>(Encoding.UTF8.GetString(owned.GetBytes())).primary.runHistory;
                    if (!RunHistoryState.HasCompletedAdventurerRun(committedHistory) ||
                        JsonUtility.ToJson(committedHistory) != JsonUtility.ToJson(current.runHistory))
                        return new PlayerResearchActionResult { State = PlayerResearchState.Blocked,
                            FeedbackLocalizationKey = PlayerResearchActionHandler.BlockedPrerequisiteKey };
                }
                var snapshot = DetachedRecognizedSaveStateSnapshot.Capture(current, _limits);
                var prepared = _canonicalSession.PrepareLiveReplacement(snapshot, owned.State);
                if (!prepared.IsSuccess)
                    return PlayerResearchActionHandler.PersistenceFailure(prepared.Reason);
                var validated = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(prepared.Update.GetBytes(), _validationContext);
                if (!CanonicalMvpRouteProjection.TryPublishValidated(validated, _production, out candidate, out string reason))
                    return PlayerResearchActionHandler.PersistenceFailure(reason);
                action = stage(candidate);
                if (action == null)
                    return PlayerResearchActionHandler.PersistenceFailure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
                if (!action.Succeeded || !action.StateChanged) return action;
                if (candidate.timeProvenance?.Mode != TimeProvenance.PreciseMode)
                    candidate.lastSavedUtcUnix = CaptureMonotonicSaveBoundary(candidate.lastSavedUtcUnix);
            }
            catch (Exception)
            {
                return PlayerResearchActionHandler.PersistenceFailure(DetachedCanonicalSpatialMutation.ValidationFailedReason);
            }

            // Do not call Save(candidate): its foreground preparation can replace
            // the staged transition. This writer preserves the session's other owners
            // and extension members, then verifies exact bytes and semantic readback.
            var write = CreateWriteAuthority().SaveResearchState(SavePath, _canonicalFileSystem, _canonicalSession, candidate);
            if (!write.IsSuccess)
            {
                if (write.Reason == DetachedCanonicalWriteAuthority.RecoveryRequiredReason) foregroundRecoveryRequired = true;
                return PlayerResearchActionHandler.PersistenceFailure(write.Reason);
            }
            _undo = null;
            _canonicalSession = write.Session;
            CanonicalRuntimePublished?.Invoke(write.RuntimeProjection);
            return action;
        }

        public bool Save(SaveData data, SaveReason reason)
        {
            if (!PrepareForegroundAction(ref data)) return false;
            if (data == null)
            {
                _logger.Error("Save called with null data.");
                return false;
            }

            if (CanonicalMvpRouteProjection.HasCanonicalLookingState(data))
            {
                if (!_canonicalConfigured || _canonicalSession == null || _canonicalFileSystem == null)
                { _logger.Error("Canonical save authority is unavailable."); return false; }
                long previous = data.lastSavedUtcUnix;
                if (data.timeProvenance?.Mode != TimeProvenance.PreciseMode)
                    data.lastSavedUtcUnix = CaptureMonotonicSaveBoundary(previous);
                DetachedCanonicalWriteResult result = CreateWriteAuthority().SaveRecognizedState(
                    SavePath, _canonicalFileSystem, _canonicalSession, data);
                if (!result.IsSuccess)
                { data.lastSavedUtcUnix = previous; _logger.Error("GD66 save failed: " + result.Reason); return false; }
                _canonicalSession = result.Session;
                CanonicalRuntimePublished?.Invoke(result.RuntimeProjection);
                _logger.Info($"Saved canonical complete save. Reason: {reason}");
                return true;
            }

            data.lastSavedUtcUnix = CaptureMonotonicSaveBoundary(data.lastSavedUtcUnix);

            string json = JsonUtility.ToJson(data, true);
            SaveRoot root = new SaveRoot
            {
                schemaVersion = SaveMigration.LegacyCompatibilitySchemaVersion,
                primary = data
            };
            json = JsonUtility.ToJson(root, true);

            RefuseInNativePlay();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SavePath) ?? Application.persistentDataPath);

                bool atomic = _saveConfig != null && _saveConfig.useAtomicWrites;

                if (atomic)
                {
                    string tempPath = SavePath + ".tmp";
                    File.WriteAllText(tempPath, json);
                    ReplaceFile(tempPath, SavePath);
                }
                else
                {
                    File.WriteAllText(SavePath, json);
                }

                _logger.Info($"Saved. Reason: {reason}");
                MaintainBackups();
                return true;
            }
            catch (Exception ex)
            {
                _logger.Error($"Save write failed. Exception: {ex.Message}");
                return false;
            }
        }

        public DetachedCanonicalWriteResult CommitPhaseFiveBRun(SaveData current,
            Gameplay.RunSimulation.RunSimulationService simulation, string postureId)
        {
            if (!PrepareForegroundAction(ref current)) return ForegroundBlocked();
            if (!_canonicalConfigured || _canonicalSession == null || _canonicalFileSystem == null || current == null)
                return new DetachedCanonicalWriteResult(false, "branch.run.invalid_state", false, false, null, null, null, null);
            var result = CreateWriteAuthority().CommitPhaseFiveBRun(SavePath, _canonicalFileSystem,
                _canonicalSession, current, simulation, postureId, current.timeProvenance?.Mode == TimeProvenance.PreciseMode
                    ? current.lastSavedUtcUnix : CaptureMonotonicSaveBoundary(current.lastSavedUtcUnix));
            if (result.IsSuccess)
            {
                _undo = null; _canonicalSession = result.Session;
                CanonicalRuntimePublished?.Invoke(result.RuntimeProjection);
            }
            return result;
        }

        public DetachedCanonicalWriteResult ExecuteCanonicalMutation(SaveData current,
            DetachedCanonicalMutationRequest request)
        {
            if (!PrepareForegroundAction(ref current)) return ForegroundBlocked();
            if (!_canonicalConfigured || _canonicalSession == null || _canonicalFileSystem == null)
                return new DetachedCanonicalWriteResult(false,
                    DetachedCanonicalSpatialMutation.ValidationFailedReason, false, false,
                    null, null, null, null);
            var previous = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(_canonicalSession.GetCurrentBytes(), _validationContext);
            double beforeMana = current?.structureRuntime?.ManaReserve ?? double.NaN;
            DetachedCanonicalWriteResult result = CreateWriteAuthority().Execute(SavePath,
                _canonicalFileSystem, _canonicalSession, current, request);
            if (result.IsSuccess)
            {
                _undo = null;
                if (_economy != null && (request.Kind == DetachedCanonicalMutationKind.StructuralMovement ||
                    request.Kind == DetachedCanonicalMutationKind.StructuralReplacement) &&
                    StructuralEditService.TryFingerprint(result.Validation.State, _limits.Canonical, out string fingerprint))
                    _undo = new RenovationUndo { Previous = previous.State, Investment = previous.Investment,
                        Fingerprint = fingerprint, Paid = beforeMana - result.RuntimeProjection.structureRuntime.ManaReserve -
                            result.RecoveryManaSpent - result.TrapRestorationManaSpent,
                        Started = _monotonicSeconds() };
                _canonicalSession = result.Session; CanonicalRuntimePublished?.Invoke(result.RuntimeProjection);
            }
            return result;
        }

        public FloorLifecyclePreview PreviewFloorLifecycle(SaveData current, FloorLifecycleAction action, string floorId) => NativePlay ? null :
            CreateWriteAuthority().PreviewFloorLifecycle(_canonicalSession, current, action, floorId);

        public DetachedCanonicalWriteResult CommitFloorLifecycle(SaveData current, FloorLifecycleAction action, string floorId,
            FloorLifecyclePreview expectedPreview = null)
        {
            if (!PrepareForegroundAction(ref current)) return ForegroundBlocked();
            var result = CreateWriteAuthority().CommitFloorLifecycle(SavePath, _canonicalFileSystem,
                _canonicalSession, current, action, floorId, expectedPreview);
            if (result.IsSuccess && !result.IsNoOp)
            {
                _undo = null; _canonicalSession = result.Session;
                CanonicalRuntimePublished?.Invoke(result.RuntimeProjection);
            }
            return result;
        }

        public FloorConstructionPreview PreviewFloorConstruction(SaveData current)
        {
            if (!TryGetStructuralBaseline(out DetachedCanonicalSpatialSaveState state))
                return new FloorConstructionPreview { Reason = FloorConstructionService.InvalidContextReason };
            var preview = FloorConstructionService.Preview(state, current, current?.completedResearch,
                _floorConstructionProfiles, _floorConstructionResearch, _production,
                _legacyGameplayConfiguration, _limits.Canonical);
            if (preview.IsValid && current.structureRuntime.ManaReserve - preview.Profile.ConstructionMana <
                MonsterContinuity.RequiredReserve(state, _validationContext.MonsterRecovery, current?.monsterContinuity))
            { preview.IsAffordable = false; preview.Reason = MonsterRecoveryRules.Insufficient; }
            return preview;
        }

        // Resource-only changes need full validation only when they change an existing
        // authoritative quote's eligibility. No clone, parsing or run snapshot here.
        internal bool FloorPreviewAffordabilityChanged(SaveData current, FloorConstructionPreview construction,
            FloorLifecyclePreview lifecycle)
        {
            double mana = current?.structureRuntime?.ManaReserve ?? double.NaN;
            if (construction?.Candidate != null)
            {
                long reserve = MonsterContinuity.RequiredReserve(current.validatedCanonicalSpatialState, _validationContext.MonsterRecovery,
                    current.monsterContinuity);
                bool affordable = StructuralEconomySnapshot.Nonnegative(mana) && mana >= construction.Profile.ConstructionMana &&
                    mana - construction.Profile.ConstructionMana >= reserve;
                string reason = !StructuralEconomySnapshot.Nonnegative(mana) || mana < construction.Profile.ConstructionMana
                    ? FloorConstructionService.InsufficientManaReason
                    : mana - construction.Profile.ConstructionMana < reserve ? MonsterRecoveryRules.Insufficient : null;
                if (affordable != construction.IsAffordable || reason != construction.Reason) return true;
            }
            if (lifecycle?.HasReserveQuote == true)
            {
                bool affordable = lifecycle.RequiredReserveAfter <= lifecycle.RequiredReserveBefore || mana >= lifecycle.RequiredReserveAfter;
                if (affordable != lifecycle.IsCommittable) return true;
            }
            return false;
        }

        public DetachedCanonicalWriteResult CommitFloorConstruction(SaveData current,
            FloorConstructionPreview preview)
        {
            if (!PrepareForegroundAction(ref current)) return ForegroundBlocked();
            if (!_canonicalConfigured || _canonicalSession == null || _canonicalFileSystem == null)
                return new DetachedCanonicalWriteResult(false,
                    FloorConstructionService.InvalidContextReason, false, false,
                    null, null, null, null);
            DetachedCanonicalWriteResult result = CreateWriteAuthority().ConstructFloor(SavePath,
                _canonicalFileSystem, _canonicalSession, current, preview);
            if (result.IsSuccess)
            {
                _undo = null;
                _canonicalSession = result.Session;
                CanonicalRuntimePublished?.Invoke(result.RuntimeProjection);
            }
            return result;
        }

        public StructuralEditPreview PreviewStructuralConstruction(
            StructuralConstructionRequest request)
        {
            if (!_canonicalConfigured || _canonicalSession == null || _validationContext == null ||
                _limits == null || _production == null || _compatibility == null ||
                _legacyGameplayConfiguration == null)
                return StructuralEditService.InvalidPreview(
                    StructuralEditService.InvalidContextReason, request);
            DetachedCompleteSaveValidationResult validated =
                DetachedCompleteSaveContract.ParseValidateAndRoundTrip(
                    _canonicalSession.GetCurrentBytes(), _validationContext);
            if (!validated.IsValid || !validated.CurrentTargetValidated || validated.State == null)
                return StructuralEditService.InvalidPreview(
                    StructuralEditService.InvalidContextReason, request);
            return StructuralEditService.Preview(validated.State, request, _production,
                _compatibility, _legacyGameplayConfiguration, _limits.Canonical);
        }

        public StructuralEditPreview PreviewStructuralMovement(StructuralMovementRequest request)
        {
            if (!TryGetStructuralBaseline(out DetachedCanonicalSpatialSaveState state))
                return StructuralRenovationService.InvalidMovement(StructuralEditService.InvalidContextReason, request);
            return StructuralRenovationService.PreviewMovement(state, request, _production,
                _compatibility, _legacyGameplayConfiguration, _limits.Canonical);
        }

        public StructuralEditPreview PreviewStructuralReplacement(StructuralReplacementRequest request)
        {
            if (!TryGetStructuralBaseline(out DetachedCanonicalSpatialSaveState state))
                return StructuralRenovationService.InvalidReplacement(StructuralEditService.InvalidContextReason, request);
            return StructuralRenovationService.PreviewReplacement(state, request, _production,
                _compatibility, _legacyGameplayConfiguration, _limits.Canonical);
        }

        public StructuralEditPreview PreviewStructuralDeletion(StructuralDeletionRequest request)
        {
            if (!TryGetStructuralBaseline(out DetachedCanonicalSpatialSaveState state))
                return StructuralDeletionService.Invalid(StructuralEditService.InvalidContextReason, request);
            if (_removalPolicy == null) return StructuralDeletionService.Invalid(
                StructuralDeletionService.PolicyUnavailableReason, request);
            return StructuralDeletionService.Preview(state, request, _removalPolicy, _production,
                _legacyGameplayConfiguration, _limits.Canonical);
        }

        public OptionalBranchEditPreview PreviewOptionalBranchConstruction(
            OptionalBranchConstructionRequest request, CompletedResearchState completedResearch,
            SaveData current)
        {
            if (!TryGetStructuralBaseline(out DetachedCanonicalSpatialSaveState state))
                return OptionalBranchStructuralEditService.InvalidConstruction(
                    OptionalBranchStructuralEditService.InvalidContextReason, request);
            OptionalBranchEditPreview preview = OptionalBranchStructuralEditService.PreviewConstruction(
                state, request,
                completedResearch, _branchingResearch, _production,
                _legacyGameplayConfiguration, _limits.Canonical);
            return AttachOptionalBranchEconomy(preview, current);
        }

        public OptionalBranchEditPreview PreviewOptionalBranchRemoval(OptionalBranchRemovalRequest request,
            SaveData current)
        {
            if (!TryGetStructuralBaseline(out DetachedCanonicalSpatialSaveState state))
                return OptionalBranchStructuralEditService.InvalidRemoval(
                    OptionalBranchStructuralEditService.InvalidContextReason, request);
            DetachedCompleteSaveValidationResult validated = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(
                _canonicalSession.GetCurrentBytes(), _validationContext);
            if (!validated.IsValid) return OptionalBranchStructuralEditService.InvalidRemoval(
                OptionalBranchStructuralEditService.InvalidContextReason, request);
            OptionalBranchEditPreview preview = OptionalBranchStructuralEditService.PreviewRemoval(
                state, validated.CorridorContent,
                request, _production, _legacyGameplayConfiguration, _limits.Canonical);
            return AttachOptionalBranchEconomy(preview, current, validated);
        }

        private OptionalBranchEditPreview AttachOptionalBranchEconomy(OptionalBranchEditPreview preview,
            SaveData current, DetachedCompleteSaveValidationResult owned = null)
        {
            owned = owned ?? (_canonicalSession == null || _validationContext == null ? null :
                DetachedCompleteSaveContract.ParseValidateAndRoundTrip(
                    _canonicalSession.GetCurrentBytes(), _validationContext));
            preview.Economy = StructuralEconomyService.Preview(preview, owned?.State,
                owned?.Investment, current?.structureRuntime?.ManaReserve ?? double.NaN,
                _economy, _economyModifiers);
            ProtectReservePreview(preview.Economy, owned?.State, preview.DetachedCandidate, owned?.MonsterContinuity);
            return preview;
        }

        private StructuralEconomyPreview ProtectReservePreview(StructuralEconomyPreview preview,
            DetachedCanonicalSpatialSaveState before, DetachedCanonicalSpatialSaveState after, MonsterContinuityState monsters)
        {
            if (preview == null || before == null || after == null) return preview;
            preview.RequiredReserveBefore = MonsterContinuity.RequiredReserve(before, _validationContext.MonsterRecovery, monsters);
            preview.RequiredReserveAfter = MonsterContinuity.RequiredReserve(after, _validationContext.MonsterRecovery, monsters);
            StructuralEconomyService.RefreshBalance(preview, preview.CurrentMana, _economy);
            return preview;
        }

        private bool TryGetStructuralBaseline(out DetachedCanonicalSpatialSaveState state)
        {
            state = null;
            if (!_canonicalConfigured || _canonicalSession == null || _validationContext == null ||
                _limits == null || _production == null || _compatibility == null ||
                _legacyGameplayConfiguration == null) return false;
            DetachedCompleteSaveValidationResult validated = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(
                _canonicalSession.GetCurrentBytes(), _validationContext);
            state = validated.State;
            return validated.IsValid && validated.CurrentTargetValidated && state != null;
        }

        private LootConfig _runLoot;
        public void ConfigureRunLoot(LootConfig value) { _runLoot = value; FloorPreviewConfigurationVersion++; }

        // The last lock, at every place where this service touches a file: whatever way leads there, it never writes, moves or
        // deletes anything while the native dungeon owns the save.
        private void RefuseInNativePlay()
        {
            if (NativePlay) throw new InvalidOperationException(RecoveryEpisode.Invalid);
        }

        private DetachedCanonicalWriteAuthority CreateWriteAuthority()
        {
            RefuseInNativePlay();
            var writer = new DetachedCanonicalWriteAuthority(_production, _compatibility,
                _legacyGameplayConfiguration,
                _validationContext, _limits, _removalPolicy, _economy, _economyModifiers, _acquisition,
                _branchingResearch, _floorConstructionProfiles, _floorConstructionResearch, _runLoot);
            if (recoveryInputs != null) {
                writer.CandidatePrepared = RetainPublication;
                writer.PublicationObserved = ObservePublication;
            }
            return writer;
        }

        private bool HasOwnedRecoveryEvidence()
        {
            return HasOwnedRecoveryEvidence(SavePath, _canonicalFileSystem,
                _limits.Canonical.Serialized.MaximumCollectionRecords);
        }

        internal static bool HasOwnedRecoveryEvidence(string savePath,
            ISpatialMigrationFileSystem fileSystem, int maximum)
        {
            bool migration = SpatialMigrationRecoveryEvidenceProbe.HasRecoveryRelevantEvidence(
                savePath, fileSystem, maximum);
            IReadOnlyList<string> ordinary = ExactCompleteSaveAtomicPersistence.DiscoverOwnedEvidence(
                savePath, fileSystem, maximum);
            return migration || ordinary.Count != 0;
        }

        public bool DeleteSave(out string banner)
        {
            banner = string.Empty;
            // The native save has its own deletion. This one must never touch a native folder set.
            if (NativePlay) { banner = "Failed to delete save."; return false; }

            try
            {
                if (_canonicalConfigured)
                {
                    if (_limits == null) throw new IOException("GD66 canonical limits unavailable.");
                    if (_canonicalFileSystem == null)
                    {
                        SpatialMigrationActivationPreflight preflight = _preflightEvaluator(SavePath);
                        if (!AdoptQualifiedPreflight(preflight))
                            throw new IOException("GD66 delete preflight failed: " +
                                (preflight?.Reason ?? DetachedSpatialMigrationTransaction.PathInvalidReason));
                    }
                    string directory = Path.GetDirectoryName(SavePath);
                    int maximum = _limits.Canonical.Serialized.MaximumCollectionRecords;
                    IReadOnlyList<SpatialMigrationDiscoveredEvidence> migration =
                        SpatialMigrationRecoveryEvidenceProbe.DiscoverEvidence(SavePath,
                            _canonicalFileSystem, maximum);
                    var owned = migration.Where(value => value.IsRecognized).Select(value => value.Path).Concat(
                        ExactCompleteSaveAtomicPersistence.DiscoverOwnedEvidence(SavePath,
                            _canonicalFileSystem, maximum)).OrderBy(path => path, StringComparer.Ordinal).ToArray();
                    // Keep canonical data/evidence intact if bounded owned-draft cleanup
                    // cannot prove deletion. The draft store owns discovery and containment.
                    if (!CreateDungeonDraftStore().Delete(null))
                        throw new IOException(TransactionalDungeonDraft.DeleteFailedReason);
                    foreach (string path in owned)
                    {
                        if (!_canonicalFileSystem.IsPathContainedWithoutRedirection(directory, path))
                            throw new IOException();
                        _canonicalFileSystem.DeleteFile(path);
                    }
                    if (_canonicalFileSystem.Exists(SavePath)) _canonicalFileSystem.DeleteFile(SavePath);
                    _canonicalFileSystem.FlushDirectory(directory);
                    if (_canonicalFileSystem.Exists(SavePath) ||
                        SpatialMigrationRecoveryEvidenceProbe.HasRecoveryRelevantEvidence(SavePath,
                            _canonicalFileSystem, maximum) ||
                        ExactCompleteSaveAtomicPersistence.DiscoverOwnedEvidence(SavePath,
                            _canonicalFileSystem, maximum).Count != 0)
                        throw new IOException("GD66 explicit delete verification failed.");
                    _canonicalSession = null;
                    ClearNarrowHallRepairAuthorization();
                    banner = "Save deleted.";
                    _logger.Warn("Save deleted by dev command.");
                    return true;
                }
                else if (File.Exists(SavePath))
                {
                    File.Delete(SavePath); banner = "Save deleted.";
                    _logger.Warn("Save deleted by dev command.");
                    return true;
                }
                else
                {
                    banner = "No save to delete.";
                    return true;
                }
            }
            catch (Exception ex)
            {
                banner = "Failed to delete save.";
                _logger.Error($"Delete save failed. Exception: {ex.Message}");
                return false;
            }
        }

        private SaveData CreateNew(string contentVersion)
        {
            long now = _timeSource.UtcNowUnixSeconds();

            SaveData data = new SaveData
            {
                saveVersion = 1,
                contentVersion = contentVersion ?? "0.0.0",
                createdUtcUnix = now,
                lastSavedUtcUnix = now,
                lastPausedUtcUnix = 0,
                lastResumedUtcUnix = 0,
                totalTicks = 0,
                lastKnownAppState = "Boot",
                integrityFlags = Array.Empty<string>()
            };

            return data;
        }

        private long CaptureMonotonicSaveBoundary(long durableBoundary)
        {
            long observed = _timeSource.UtcNowUnixSeconds();
            if (observed <= 0 || observed > UnixTimePoint.MaximumSeconds || observed < durableBoundary)
            {
                _logger.Warn("Observed save time did not advance; preserving durable save boundary.");
                return durableBoundary;
            }

            return observed;
        }

        private bool AdoptQualifiedPreflight(SpatialMigrationActivationPreflight preflight)
        {
            if (preflight == null || !preflight.IsSupported || preflight.FileSystem == null ||
                string.IsNullOrEmpty(preflight.QualifiedActiveSavePath)) return false;
            SavePath = preflight.QualifiedActiveSavePath;
            _canonicalFileSystem = preflight.FileSystem;
            _canonicalPreflight = preflight;
            return true;
        }

        private static RawLegacyBlankFloorContract CreateBlankFloorContract()
        {
            MvpDungeonFloorLayoutState state = MvpDungeonFloorLayoutState.CreateEmptyStarterFloor();
            return new RawLegacyBlankFloorContract(state.NextRevision, state.Nodes.Select(node =>
                new RawLegacyBlankFloorNodeContract(node.FloorIndex, node.NodeIndex, node.SlotId,
                    node.CategoryId, node.OptionId, node.Revision)), true, true,
                new[] { "Nodes", "NextRevision" }, new[] { "FloorIndex", "NodeIndex", "SlotId",
                    "CategoryId", "OptionId", "Revision" });
        }

        private SaveRoot TryParseSaveRoot(string json)
        {
            SaveRoot root = JsonUtility.FromJson<SaveRoot>(json);
            if (root != null && root.primary != null)
            {
                return root;
            }

            SaveData legacy = JsonUtility.FromJson<SaveData>(json);
            if (legacy == null)
            {
                return null;
            }

            return new SaveRoot
            {
                schemaVersion = SaveMigration.LegacyCompatibilitySchemaVersion,
                primary = legacy
            };
        }

        private void ArchiveCorruptSave()
        {
            RefuseInNativePlay();
            try
            {
                if (!File.Exists(SavePath))
                {
                    return;
                }

                string dir = Path.GetDirectoryName(SavePath) ?? Application.persistentDataPath;
                string name = Path.GetFileNameWithoutExtension(SavePath);
                string ext = Path.GetExtension(SavePath);

                string archived = Path.Combine(dir, $"{name}_corrupt_{DateTime.UtcNow:yyyyMMddHHmmss}{ext}");
                File.Copy(SavePath, archived, true);
                File.Delete(SavePath);

                _logger.Warn($"Archived corrupt save to: {archived}");
            }
            catch (Exception ex)
            {
                _logger.Error($"Failed to archive corrupt save. Exception: {ex.Message}");
            }
        }

        private void ReplaceFile(string tempPath, string finalPath)
        {
            RefuseInNativePlay();
            if (File.Exists(finalPath))
            {
                File.Delete(finalPath);
            }
            File.Move(tempPath, finalPath);
        }

        private void MaintainBackups()
        {
            RefuseInNativePlay();
            int keep = _saveConfig != null ? Mathf.Max(0, _saveConfig.keepBackups) : 0;
            if (keep <= 0)
            {
                return;
            }

            try
            {
                string dir = Path.GetDirectoryName(SavePath) ?? Application.persistentDataPath;
                string name = Path.GetFileNameWithoutExtension(SavePath);
                string ext = Path.GetExtension(SavePath);

                string backup = Path.Combine(dir, $"{name}_backup_{DateTime.UtcNow:yyyyMMddHHmmss}{ext}");
                File.Copy(SavePath, backup, true);

                string[] backups = Directory.GetFiles(dir, $"{name}_backup_*{ext}");
                Array.Sort(backups);

                int extra = backups.Length - keep;
                for (int i = 0; i < extra; i++)
                {
                    File.Delete(backups[i]);
                }
            }
            catch (Exception ex)
            {
                _logger.Error($"Backup maintenance failed. Exception: {ex.Message}");
            }
        }
    }
}
