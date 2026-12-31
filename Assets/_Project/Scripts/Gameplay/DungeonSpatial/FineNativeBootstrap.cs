using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // The native save document: its creation, the complete root that every later save is, and the dungeon restored
    // from one. A save holds the finished state. Nothing replays recorded play (timed saves, 2026-12-22).
    internal static partial class FineNativeBootstrap
    {
        /// <summary>A refusal for too little mana carries the price, so that the player can be told it.</summary>
        internal const string CostKey = "mana";
        internal const string LockedReason = "ui.banner.place_blocked_heat_crisis";
        // A change of contents no longer fits what was built after it. The player takes back one of the two.
        internal const string ChangeWithoutPlaceReason = "fine.draft.change_without_place";

        internal const string Owner = "fineForeground";
        private const string Invalid = "save.fine_bootstrap_invalid";
        internal const string EmptyRootKind = "fine.root.empty.v2";
        internal const string OccupiedRootKind = "fine.root.occupied.v4";
        internal const string RootUnsupported = "fine.root.unsupported";

        internal static byte[] Initial(byte[] common, DetachedCurrentTargetValidationContext context)
        {
            var limits = context.Limits.Serialized;
            var primary = ReadRoot(common, limits, false).Fields[2].Value;
            string root = Identity(primary, limits);
            string id = Guid.NewGuid().ToString("N");
            var reference = FineForegroundReference.Create(root, context.FineRecoveryDigest, root,
                0, new FineOuterTime(0, 0), 0, limits);
            return Encode(primary, primary, id, 1, reference, limits);
        }

        internal static bool TryValidate(byte[] bytes, DetachedCurrentTargetValidationContext context,
            DetachedCompleteSaveValidationResult common, out FineSavePublicationBinding binding)
        {
            binding = null;
            try { return new ColdValidation(bytes, context).TryBind(bytes, context, common, out binding); }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is ArgumentException ||
                error is OverflowException || error is FormatException || error is InvalidOperationException)
            { return false; }
        }

        // A native document restored from its exact bytes. Construction refuses anything that is not a new save or a
        // complete root whose restored dungeon writes the same primary again.
        internal sealed partial class ColdValidation
        {
            private readonly byte[] candidate;
            private readonly DetachedCurrentTargetValidationContext context;
            private readonly ContractJsonNode origin;
            private readonly FineForegroundReference reference;
            private readonly FineReferenceRootTransition transition;
            private readonly string id;
            private readonly long sequence;
            // Null for a new save, whose dungeon is its own primary.
            private readonly NativeState restored;

            // Bytes read from disk: an occupied root resolves every record from the context's disk store.
            internal ColdValidation(byte[] bytes, DetachedCurrentTargetValidationContext context)
                : this(bytes, context, (IFineRecordSource)context?.FineStoreRecords) { }

            // A save before it is written, resolved only from its own in-memory records. It never
            // satisfies the disk closure check (revision 3, section 4).
            internal ColdValidation(byte[] bytes, DetachedCurrentTargetValidationContext context, CandidateRecordResolver candidateRecords)
                : this(bytes, context, (IFineRecordSource)(candidateRecords ?? throw new InvalidDataException(Invalid))) { }

            private ColdValidation(byte[] bytes, DetachedCurrentTargetValidationContext context, IFineRecordSource records)
            {
                if (context?.IsFineNative != true || bytes == null) throw new InvalidDataException(Invalid);
                this.context = context;
                candidate = (byte[])bytes.Clone();
                var limits = context.Limits.Serialized;
                ReadEnvelope(candidate, limits, false, out origin, out id, out sequence, out reference);
                if (reference.RecoveryContext != context.FineRecoveryDigest) throw new InvalidDataException(Invalid);

                var rootPrimary = origin;
                long funding = 0;
                OccupiedRootRecord occupied = null;
                if (reference.SegmentRoot != null)
                {
                    transition = ReadSegmentRoot(origin, out rootPrimary, out funding, out occupied, context, records);
                    var rootInput = occupied?.Manifest.Input;
                    if (reference.SegmentRoot.Sequence != sequence || occupied != null && (rootInput.Closed != reference.ClosedThrough ||
                        SpatialContractSha256.Compute(rootInput.Primary) != reference.ConfirmedIdentity))
                        throw new InvalidDataException(Invalid);
                }
                if (rootPrimary.Kind != ContractJsonKind.Object || rootPrimary.Fields.Any(field =>
                    string.Equals(field.Key, FineDetachedForeground.NativeExecution.Member, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(field.Key, FineNativeRoomContent.Owner, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException(Invalid);

                if (sequence == 1)
                {
                    if (reference.AcceptedThrough != 0 || !reference.ProcessedThrough.Equals(new FineOuterTime(0, 0)) ||
                        reference.ConfirmedIdentity != reference.RootIdentity) throw new InvalidDataException(Invalid);
                    return;
                }
                restored = new NativeState(rootPrimary, context, id, reference.SegmentRoot, funding, occupied);
                // The envelope above binds the document's primary; the restored dungeon must write exactly that one.
                if (Identity(restored.Primary(), limits) != reference.ConfirmedIdentity) throw new InvalidDataException(Invalid);
            }

            internal bool Matches(byte[] bytes, DetachedCurrentTargetValidationContext caller, FineSavePublicationBinding binding) =>
                ReferenceEquals(context, caller) && ReferenceEquals(reference, binding?.Reference) &&
                id == binding.SaveId && sequence == binding.Sequence && candidate.AsSpan().SequenceEqual(bytes);

            internal bool TryBind(byte[] bytes, DetachedCurrentTargetValidationContext caller,
                DetachedCompleteSaveValidationResult common, out FineSavePublicationBinding binding)
            {
                binding = null;
                if (!ReferenceEquals(context, caller) || !candidate.AsSpan().SequenceEqual(bytes) ||
                    !common.IsValid || common.State.Floors.Length != (restored?.Coordinator.NativeFloorCount ?? 0) ||
                    common.State.Authority.CreationKind != CanonicalSpatialCreationKind.NativeCanonical ||
                    // Schema 24 carries active execution in its own root.
                    // The historical scheduler member remains a dormant compatibility shell.
                    !common.LivingDungeon.IsDormant || common.TimeProvenance?.Episode != null ||
                    common.TimeProvenance?.RecoveryContextSha256 != context.FineRecoveryDigest) return false;
                binding = new FineSavePublicationBinding(id, sequence, reference,
                    reference.SegmentRoot?.Wall ?? common.TimeProvenance.AccountedBoundary, restored?.Content?.Placements,
                    restored?.Coordinator.CaptureNativeExecution(), restored?.Content?.Footprints, transition);
                return true;
            }
        }

        /// <summary>The running dungeon as the owner of a building draft, in the form in which the current game reads one from its
        /// save. The building rules ask it what is there and what was paid for it.</summary>
        internal static DetachedCompleteSaveValidationResult OwnerOf(SaveData runtime, StructuralInvestmentRecord[] investment,
            DetachedCurrentTargetValidationContext context) =>
            new DetachedCompleteSaveValidationResult(Array.Empty<byte>(), null, state: runtime.validatedCanonicalSpatialState, currentTargetValidated: true,
                corridorContent: runtime.corridorContent, branchKnowledge: runtime.sharedBranchKnowledge, floorKnowledge: runtime.sharedFloorKnowledge) {
                Investment = investment, RoomContentOccupancy = context.RoomContentOccupancy, MonsterContinuity = runtime.monsterContinuity,
                TrapApparatus = runtime.trapApparatus, CompletedResearch = runtime.completedResearch
            };

        /// <summary>Whether a hallway item has lost its exact place: the hallway was led another way, even over the same tiles.</summary>
        internal static Func<SavedSpatialFloor, FloorRouteEdge, CorridorContentAssignment, bool> Rebuilt(
            IReadOnlyList<FineNativeRoomContent.Placement> placements, DetachedCurrentTargetValidationContext context) => (floor, edge, item) =>
            placements.SingleOrDefault(value => value.AssignmentId == item.AssignmentId)?.EdgeLineage !=
                FineFloorProjection.LineageOf(floor, edge, context.Production.Catalog);

        private sealed class StarterEffect
        {
            internal readonly CanonicalSpatialSaveSerializer.SerializedMembers Spatial;
            internal readonly StructuralInvestmentRecord[] Investment;

            internal StarterEffect(CanonicalSpatialSaveSerializer.SerializedMembers spatial, StructuralInvestmentRecord[] investment)
            { Spatial = spatial; Investment = investment; }
        }

        // The confirmed room placements and their validated fine footprints.
        private sealed class PlacedContent
        {
            internal readonly FineNativeRoomContent.Placement[] Placements;
            internal readonly IReadOnlyDictionary<string, IReadOnlyList<FineCell>> Footprints;

            internal PlacedContent(FineNativeRoomContent.Placement[] placements,
                IReadOnlyDictionary<string, IReadOnlyList<FineCell>> footprints)
            { Placements = placements; Footprints = footprints; }
        }

        private sealed class OccupiedRootRecord
        {
            internal ContractJsonNode Template, Primary;
            internal long Funding;
            internal int ReplayableFrom;
            internal FineDetachedForeground.RootManifest Manifest;
        }

        // One dungeon and what its canonical primary is written from. One owner uses an instance; a copy shares nothing
        // that either side changes.
        private sealed class NativeState
        {
            private readonly DetachedCurrentTargetValidationContext context;
            private readonly SpatialSerializedInputLimits limits;
            private readonly DetachedCompleteSaveValidationResult genesis;

            internal FineDetachedForeground Coordinator { get; private set; }
            internal StarterEffect Starter { get; private set; }
            internal PlacedContent Content { get; private set; }
            // The floorless primary that the dungeon is restored over.
            internal ContractJsonNode Template { get; }

            // A new save's dungeon, or the one a root holds at its boundary.
            internal NativeState(ContractJsonNode template, DetachedCurrentTargetValidationContext context, string id,
                FineForegroundReference.RootBoundary boundary = null, long funding = 0, OccupiedRootRecord occupied = null)
            {
                Template = template;
                this.context = context;
                limits = context.Limits.Serialized;
                string identity = Identity(template, limits);
                var initial = FineForegroundReference.Create(identity, context.FineRecoveryDigest, identity, 0, new FineOuterTime(0, 0), 0, limits);
                genesis = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(Encode(template, template, id, 1, initial, limits), context);
                Coordinator = FineDetachedForeground.OpenNativeEmpty(genesis, context, context.GetFineManifest());
                if (occupied != null) RestoreOccupied(occupied, boundary);
                else if (boundary != null) Coordinator.RestoreEmptyRoot(boundary, funding);
            }

            internal NativeState Copy()
            {
                var copy = (NativeState)MemberwiseClone();
                copy.Coordinator = Coordinator.ForkNativeContinuation();
                return copy;
            }

            // Restore an occupied root: the floorless template stays the genesis, and the starter, placements and
            // coordinator come from the root.
            private void RestoreOccupied(OccupiedRootRecord root, FineForegroundReference.RootBoundary boundary)
            {
                ContractJsonNode Member(string name) => root.Primary.Fields.Where(field => field.Key == name)
                    .Select(field => field.Value).SingleOrDefault();
                byte[] Canonical(ContractJsonNode node)
                {
                    if (node == null) throw new InvalidDataException(Invalid);
                    var writer = new ContractJsonWriter(limits);
                    DetachedCompleteSaveContract.WriteCanonicalNode(writer, node);
                    return writer.Finish();
                }
                var runtime = root.Manifest.Runtime;
                var spatial = runtime.validatedCanonicalSpatialState;
                var investmentNode = Member("structuralInvestment");
                if (investmentNode == null ||
                    !StructuralInvestment.TryRead(investmentNode, spatial, limits.MaximumCollectionRecords, out var investment))
                    throw new InvalidDataException(Invalid);
                Starter = new StarterEffect(new CanonicalSpatialSaveSerializer.SerializedMembers(
                    Canonical(Member("canonicalSpatialAuthority")), Canonical(Member("spatialFloors")),
                    Canonical(Member("structuralLifecycleAndOwnership"))), investment);
                var placed = Member(FineNativeRoomContent.Owner);
                if (placed != null)
                {
                    var placements = FineNativeRoomContent.RestoreRoot(Canonical(placed), limits, spatial, runtime.corridorContent,
                        context.RecoveryInputs.TrapPermission(runtime.completedResearch), context, out var footprints);
                    Content = new PlacedContent(placements, footprints);
                }
                var active = spatial.Floors.Where(item => item.ActivationState == FloorActivationState.Active)
                    .Select(item => item.FloorInstanceId).ToHashSet(StringComparer.Ordinal);
                var addresses = Content?.Placements.Where(item => !item.InCustody && active.Contains(item.FloorInstanceId))
                    .Select(item => item.ToForegroundAddress()).ToArray() ?? Array.Empty<FineDetachedForeground.Address>();
                Coordinator = FineDetachedForeground.RestoreOccupiedRoot(genesis, context, root.Manifest, boundary, addresses);
                if (Coordinator.RootFundingRevision != root.Funding || Coordinator.NextSequence != root.ReplayableFrom)
                    throw new InvalidDataException(Invalid);
            }

            internal ContractJsonNode Primary() => ConfirmedPrimary(Template, Coordinator, context.Limits, Starter, Content);

            internal void EnsureNativeLayout(DetachedCompleteSaveValidationResult verified, string visitorOrigin)
            {
                if (!Coordinator.HasNativeLayout)
                    Coordinator = FineDetachedForeground.PrepareNativeAdmission(verified, context, visitorOrigin);
            }

            private DungeonDraftCommand ReadCommand(byte[] bytes, DungeonDraftCommandKind kind)
            {
                var commands = ReadCommands(bytes, kind);
                return commands.Length == 1 ? commands[0] : throw new InvalidDataException(Invalid);
            }

            private DungeonDraftCommand[] ReadCommands(byte[] bytes, params DungeonDraftCommandKind[] kinds)
            {
                if (bytes.Length > limits.MaximumInputBytes ||
                    !Coordinator.ProcessedThrough.Equals(Coordinator.AcceptedThrough))
                    throw new InvalidDataException(Invalid);
                var journal = DungeonDraftFormat.Parse(bytes);
                if (journal.Commands == null || journal.Commands.Length == 0 || !bytes.AsSpan().SequenceEqual(DungeonDraftFormat.Encode(journal)) ||
                    journal.FormatVersion != FineSuccessorRegistry.DraftJournal || journal.PrefixSequence != journal.Commands.Length ||
                    journal.BaselineFingerprint != LayoutIdentity(Primary(), limits) || journal.RuleIdentity != context.FineRecoveryDigest ||
                    journal.Commands.Where((command, index) => command == null || !kinds.Contains(command.Kind) ||
                        command.Sequence != index + 1L || !command.HasExactPayload).Any())
                    throw new InvalidDataException(Invalid);
                return journal.Commands;
            }

            internal void EditRoom(byte[] bytes)
            {
                Edit(ReadCommands(bytes, DungeonDraftCommandKind.FineRoomContent, DungeonDraftCommandKind.FineBuilding), out string obstacle);
                if (obstacle != null) throw new InvalidDataException(obstacle);
            }

            // One draft: everything that was built first and at one price, as in the current game, and then the changes of
            // contents one after another. The obstacle is what still keeps a draft that could be calculated from being saved.
            internal FineNativeRoomContent.Effect[] Edit(IReadOnlyCollection<DungeonDraftCommand> draft, out string obstacle)
            {
                obstacle = null;
                var building = draft.Where(command => command.Kind == DungeonDraftCommandKind.FineBuilding).ToArray();
                var changes = draft.Where(command => command.Kind == DungeonDraftCommandKind.FineRoomContent).Select(command => command.FineRoomContent);
                if (building.Length == 0) return EditRoom(changes);
                var before = Coordinator.CaptureNativeRuntime();
                var cells = Content?.Footprints;
                var effects = new List<FineNativeRoomContent.Effect> { Build(building, out string[] floors) };
                try { effects.AddRange(EditRoom(changes)); }
                catch (InvalidDataException error) when (error.Message == TransactionalDungeonDraft.StaleReason || error.Message == Invalid)
                { throw new InvalidDataException(ChangeWithoutPlaceReason); }
                obstacle = FineNativeRoomContent.Obstacle(before.validatedCanonicalSpatialState, cells, before.corridorContent, effects[effects.Count - 1],
                    floors, before.completedResearch, context);
                return effects.ToArray();
            }

            private FineNativeRoomContent.Effect Build(IEnumerable<DungeonDraftCommand> steps, out string[] floors)
            {
                if (Starter == null || context.FineFloorRules == null) throw new InvalidDataException(Invalid);
                var runtime = Coordinator.CaptureNativeRuntime();
                if (runtime.structureRuntime.PlacementLocked) throw new InvalidDataException(LockedReason);
                runtime.monsterContinuity = Coordinator.NativeContinuity;
                runtime.trapApparatus = Coordinator.NativeApparatus;
                var before = runtime.validatedCanonicalSpatialState;
                var rules = new DungeonDraftContext(context) { Native = true };
                var draft = TransactionalDungeonDraft.Replay(steps.Select(step => step.FineBuilding.Step()), before, rules);
                if (!draft.IsStructurallyValid) throw new InvalidDataException(draft.StructuralReason);
                var owner = OwnerOf(runtime, Starter.Investment, context);
                if (!draft.VerifyInsertionRetirements(owner)) throw new InvalidDataException(StructuralRouteInsertionService.RetirementUnavailable);
                var prior = Content?.Placements ?? Array.Empty<FineNativeRoomContent.Placement>();
                var pricing = context.FineContentPricing;
                string reason = DungeonDraftFinalState.Resolve(owner, draft, context, rules, runtime.completedResearch, context.FineFloorRules.Branching,
                    runtime.structureRuntime.ManaReserve, context.RecoveryInputs.Economy, pricing, null, Rebuilt(prior, context), out var final);
                if (reason != null) throw new InvalidDataException(reason);
                floors = before.Floors.Select(floor => floor.FloorInstanceId).Where(draft.FloorChanged).ToArray();
                foreach (string floor in floors) Coordinator.RequireNativeEdit(floor);
                var built = FineNativeRoomContent.Build(final, Coordinator.NativeApparatus, prior, runtime.completedResearch, context);
                var serialized = CanonicalSpatialSaveSerializer.SerializeMembers(built.Spatial, context.Limits);
                if (!serialized.IsValid) throw new InvalidDataException(Invalid);
                Coordinator.ApplyNativeRoomContent(floors, built);
                Starter = new StarterEffect(serialized.Value, built.Investment);
                Content = new PlacedContent(built.Placements, built.Footprints);
                return built;
            }

            // The changes of one draft, each on top of the one before.
            internal FineNativeRoomContent.Effect[] EditRoom(IEnumerable<FineRoomContentIntent> changes)
            {
                var owned = Coordinator.NativeContinuity.Records.Select(record => record.AssignmentId).ToHashSet(StringComparer.Ordinal);
                return changes.Select(change => EditRoom(change, Coordinator.NativeContinuity.Records.Select(record => record.AssignmentId)
                    .Where(id => !owned.Contains(id)).ToHashSet(StringComparer.Ordinal))).ToArray();
            }

            private FineNativeRoomContent.Effect EditRoom(FineRoomContentIntent intent, ISet<string> drafted)
            {
                if (Starter == null || intent?.HasExactPayload != true) throw new InvalidDataException(Invalid);
                var floors = new[] { intent.FloorInstanceId }.Concat((intent as FineRoomRosterIntent)?.Transfers
                    .Select(item => item.SourceFloorInstanceId) ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal).ToArray();
                foreach (string floor in floors) Coordinator.RequireNativeEdit(floor);
                var runtime = Coordinator.CaptureNativeRuntime();
                var edited = FineNativeRoomContent.Apply(runtime.validatedCanonicalSpatialState, Starter.Investment,
                    runtime.corridorContent, Coordinator.BranchKnowledge, Coordinator.NativeApparatus,
                    Coordinator.NativeContinuity, Content?.Placements ?? Array.Empty<FineNativeRoomContent.Placement>(),
                    runtime, intent, context, drafted, Coordinator.MayStillMeet);
                FineNativeRoomContent.RequireOpenWay(runtime.validatedCanonicalSpatialState, Content?.Footprints, runtime.corridorContent,
                    edited, intent.FloorInstanceId, context);
                var serialized = CanonicalSpatialSaveSerializer.SerializeMembers(edited.Spatial, context.Limits);
                if (!serialized.IsValid) throw new InvalidDataException(Invalid);
                Coordinator.ApplyNativeRoomContent(floors, edited);
                Starter = new StarterEffect(serialized.Value, edited.Investment);
                Content = new PlacedContent(edited.Placements, edited.Footprints);
                return edited;
            }

            internal void ConstructFloorShell()
            {
                var floors = context.FineFloorRules;
                if (Starter == null || floors == null) throw new InvalidDataException(FloorConstructionService.InvalidContextReason);
                var runtime = Coordinator.CaptureNativeRuntime();
                if (runtime.structureRuntime.PlacementLocked) throw new InvalidDataException(Invalid);
                var preview = FloorConstructionService.Preview(runtime.validatedCanonicalSpatialState, runtime,
                    runtime.completedResearch, floors.Profiles, floors.Research, context.Production,
                    context.RecoveryInputs.Configuration, context.Limits);
                string reason = FloorConstructionService.PreparePayment(preview, runtime.structureRuntime.ManaReserve,
                    Starter.Investment, out double mana, out var investment);
                if (reason != null) throw new InvalidDataException(reason);
                if (mana < MonsterContinuity.RequiredReserve(preview.Candidate, context.MonsterRecovery, Coordinator.NativeContinuity))
                    throw new InvalidDataException(MonsterRecoveryRules.Insufficient);
                var serialized = CanonicalSpatialSaveSerializer.SerializeMembers(preview.Candidate, context.Limits);
                if (!serialized.IsValid) throw new InvalidDataException(Invalid);
                Coordinator.ApplyNativeFloorShell(preview.Candidate, mana);
                Starter = new StarterEffect(serialized.Value, investment);
            }

            internal void BuildFloorLayout(byte[] bytes)
            {
                if (Starter == null || context.FineFloorRules == null) throw new InvalidDataException(Invalid);
                var intent = ReadCommand(bytes, DungeonDraftCommandKind.FineFloorLayout).FineFloorLayout;
                var runtime = Coordinator.CaptureNativeRuntime();
                var baseline = runtime.validatedCanonicalSpatialState;
                var shell = baseline.Floors.SingleOrDefault(item => item.FloorIndex == 1 && item.FloorInstanceId == intent.Room.FloorInstanceId);
                if (shell == null || shell.ActivationState != FloorActivationState.Inactive ||
                    shell.Layout.Rooms.Length != 0 || runtime.structureRuntime.PlacementLocked)
                    throw new InvalidDataException(Invalid);
                Coordinator.RequireNativeEdit(shell.FloorInstanceId);

                var draft = new DungeonDraftContext(context);
                var room = StructuralEditService.PreviewIndependentPlacement(baseline, intent.Room, draft);
                if (!room.IsValid) throw new InvalidDataException(room.ReasonCodes.FirstOrDefault() ?? Invalid);
                if (room.TargetRoomInstanceId != intent.ExpectedRoomId)
                    throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                var candidate = room.DetachedCandidate;
                foreach (var action in intent.Route)
                {
                    var edit = StructuralRouteRenovationService.Preview(draft, baseline, candidate,
                        action, Array.Empty<string>(), Array.Empty<string>(), nativeLayout: true);
                    if (!edit.IsValid) throw new InvalidDataException(edit.Reason);
                    if (!string.IsNullOrEmpty(action.ExpectedConnectionId) && action.ExpectedConnectionId != edit.ConnectionId)
                        throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                    candidate = edit.Candidate;
                }
                _ = new FineFloorProjection(candidate.Floors.Single(item => item.FloorIndex == 1), context.Production.Catalog,
                    new SpatialValidationWorkloadLimits(context.Limits.Spatial.MaximumMaterializedTiles), Array.Empty<FineCell>());
                var economy = context.RecoveryInputs.Economy.At(runtime.completedResearch);
                var price = StructuralEconomyService.PreviewFinalContentDraft(baseline, candidate, Starter.Investment,
                    Array.Empty<string>(), runtime.structureRuntime.ManaReserve, economy, null,
                    explicitRetirements: Array.Empty<string>());
                price.RequiredReserveBefore = MonsterContinuity.RequiredReserve(baseline, context.MonsterRecovery, Coordinator.NativeContinuity);
                price.RequiredReserveAfter = MonsterContinuity.RequiredReserve(candidate, context.MonsterRecovery, Coordinator.NativeContinuity);
                StructuralEconomyService.RefreshBalance(price, runtime.structureRuntime.ManaReserve, economy);
                if (!price.IsAffordable) throw new InvalidDataException(price.Reason) { Data = { [CostKey] = price.Cost } };
                var serialized = CanonicalSpatialSaveSerializer.SerializeMembers(candidate, context.Limits);
                if (!serialized.IsValid) throw new InvalidDataException(Invalid);
                Coordinator.ApplyNativeFloorLayout(shell.FloorInstanceId, candidate, price.ResultingMana);
                Starter = new StarterEffect(serialized.Value, price.Investment);
            }

            internal void ActivateFloorTwo()
            {
                var floors = context.FineFloorRules;
                if (Starter == null || floors == null) throw new InvalidDataException(Invalid);
                var runtime = Coordinator.CaptureNativeRuntime();
                var source = runtime.validatedCanonicalSpatialState;
                var eligible = FloorActivationEligibilityAuthority.Resolve(source, runtime.completedResearch, floors.Profiles,
                    floors.Research, context.Production, context.RecoveryInputs.Configuration, context.Limits, nativeRoomPlacement: true);
                if (!eligible.IsEligible) throw new InvalidDataException(eligible.PrimaryBlocker);
                Coordinator.RequireNativeEdit(eligible.TargetFloorInstanceId);
                if (!CanonicalSpatialSaveContracts.TryCanonicalize(source, context.Limits.Spatial, out var candidate))
                    throw new InvalidDataException(Invalid);
                DetachedCanonicalWriteAuthority.ApplyDetachedActivation(candidate, eligible.TargetFloorInstanceId, true);
                var serialized = CanonicalSpatialSaveSerializer.SerializeMembers(candidate, context.Limits);
                if (!serialized.IsValid) throw new InvalidDataException(Invalid);

                if (runtime.structureRuntime.ManaReserve < MonsterContinuity.RequiredReserve(candidate, context.MonsterRecovery, Coordinator.NativeContinuity))
                    throw new InvalidDataException(MonsterRecoveryRules.Insufficient);
                var shell = candidate.Floors.Single(item => item.FloorInstanceId == eligible.TargetFloorInstanceId);
                _ = new FineFloorProjection(shell, context.Production.Catalog,
                    new SpatialValidationWorkloadLimits(context.Limits.Spatial.MaximumMaterializedTiles), Array.Empty<FineCell>());
                var addresses = Content?.Placements.Where(item => !item.InCustody)
                    .Select(item => item.ToForegroundAddress()).ToArray() ?? Array.Empty<FineDetachedForeground.Address>();
                Coordinator.ApplyNativeFloorActivation(shell.FloorInstanceId, candidate, addresses);
                Starter = new StarterEffect(serialized.Value, Starter.Investment);
            }

            internal void CloseFloorTwo()
            {
                if (Starter == null || context.FineFloorRules == null) throw new InvalidDataException(Invalid);
                var source = Coordinator.CaptureNativeRuntime().validatedCanonicalSpatialState;
                var target = source.Floors.SingleOrDefault(item => item.FloorIndex == 1);
                if (target?.ActivationState != FloorActivationState.Active || !CanonicalSpatialSaveContracts.TryCanonicalize(source, context.Limits.Spatial, out var candidate))
                    throw new InvalidDataException(Invalid);
                DetachedCanonicalWriteAuthority.ApplyDetachedActivation(candidate, target.FloorInstanceId, false);
                var serialized = CanonicalSpatialSaveSerializer.SerializeMembers(candidate, context.Limits);
                if (!serialized.IsValid) throw new InvalidDataException(Invalid);
                var open = candidate.Floors.Where(item => item.ActivationState == FloorActivationState.Active).Select(item => item.FloorInstanceId).ToArray();
                Coordinator.ApplyNativeFloorClosing(target.FloorInstanceId, candidate, Content?.Placements.Where(item => !item.InCustody && open.Contains(item.FloorInstanceId))
                    .Select(item => item.ToForegroundAddress()).ToArray() ?? Array.Empty<FineDetachedForeground.Address>());
                Starter = new StarterEffect(serialized.Value, Starter.Investment);
            }

            internal void BuildStarter(byte[] bytes)
            {
                if (Starter != null) throw new InvalidDataException(Invalid);
                var command = ReadCommand(bytes, DungeonDraftCommandKind.FineStarter);
                var draft = new DungeonDraftContext(context);
                var runtime = Coordinator.CaptureNativeRuntime();
                if (runtime.structureRuntime.PlacementLocked) throw new InvalidDataException(Invalid);
                var seed = DetachedCanonicalSpatialMutation.Prepare(genesis.State,
                    DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                        MvpDungeonPlacementIds.BasicRoomOptionId, null, null, null),
                    draft.Production, draft.Compatibility, draft.Configuration, draft.SpatialLimits, null,
                    genesis.CorridorContent, genesis.BranchKnowledge, runtime.completedResearch, null, draft.Occupancy);
                if (!seed.IsSuccess) throw new InvalidDataException(seed.Reason);
                var baseline = seed.State;
                var floor = baseline.Floors.Single();
                var candidate = baseline;
                foreach (var action in command.FineStarter.Route)
                {
                    if (action.FloorInstanceId != floor.FloorInstanceId) throw new InvalidDataException(Invalid);
                    var edit = StructuralRouteRenovationService.Preview(draft, baseline, candidate, action,
                        Array.Empty<string>(), Array.Empty<string>());
                    if (!edit.IsValid) throw new InvalidDataException(edit.Reason);
                    if (!string.IsNullOrEmpty(action.ExpectedConnectionId) && action.ExpectedConnectionId != edit.ConnectionId)
                        throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                    candidate = edit.Candidate;
                }
                if (!draft.Validate(candidate)) throw new InvalidDataException(Invalid);
                var final = candidate.Floors.Single();
                // Authored sockets and passages must compile under the same geometry authority used for play.
                _ = new FineFloorProjection(final, draft.Production.Catalog,
                    new SpatialValidationWorkloadLimits(draft.SpatialLimits.Spatial.MaximumMaterializedTiles),
                    Array.Empty<FineCell>());
                var serialized = CanonicalSpatialSaveSerializer.SerializeMembers(candidate, draft.SpatialLimits);
                if (!serialized.IsValid) throw new InvalidDataException(Invalid);
                // The first room and its layout are free, as in every new dungeon, and count as no investment.
                Coordinator.ApplyNativeStarter(candidate, runtime.structureRuntime.ManaReserve);
                Starter = new StarterEffect(serialized.Value, StructuralInvestment.Zero(candidate));
            }
        }

        private static ContractJsonNode ConfirmedPrimary(ContractJsonNode origin, FineDetachedForeground replay,
            CanonicalSpatialSerializationLimits limits, StarterEffect starter, PlacedContent content)
        {
            var runtime = replay.CaptureNativeRuntime();
            var execution = replay.CaptureNativeExecution();
            var budget = limits.Serialized;
            if (!RecoveryEpisode.TryInteger(origin.Fields.Single(field => field.Key == "totalTicks").Value, out long initial))
                throw new InvalidDataException(Invalid);
            var captured = DetachedRecognizedSaveStateSnapshot.CaptureWithMana(runtime, runtime.structureRuntime.ManaReserve, limits);
            if (!captured.IsSuccess) throw new InvalidDataException(captured.Reason);
            // Time away changes mana and research without a tick.
            bool Unchanged(string name)
            {
                var member = origin.Fields.Where(field => field.Key == name).Select(field => field.Value).SingleOrDefault();
                return member == null || member.Kind == ContractJsonKind.Null || captured.Snapshot.TryGet(name, out var updated) &&
                    Canonical(member, budget).AsSpan().SequenceEqual(Canonical(Parse(updated, budget), budget));
            }
            if (runtime.totalTicks == initial && starter == null && Unchanged("structureRuntime") && Unchanged("researchProgress") &&
                Unchanged(DetachedRecognizedSaveStateSnapshot.BlueprintMember)) return origin;
            var writer = new ContractJsonWriter(budget);
            writer.Node(); writer.Token("{");
            bool first = true;
            foreach (var field in origin.Fields)
            {
                if (!first) writer.Token(",");
                first = false;
                if (content != null && field.Key == "canonicalSpatialAuthority")
                {
                    writer.String(FineNativeRoomContent.Owner); writer.Token(":");
                    FineNativeRoomContent.Write(writer, content.Placements);
                    writer.Token(",");
                }
                if (execution != null && field.Key == "canonicalSpatialAuthority")
                {
                    writer.String(FineDetachedForeground.NativeExecution.Member); writer.Token(":");
                    writer.String(execution.Identity); writer.Token(",");
                }
                writer.String(field.Key); writer.Token(":");
                if (content != null && field.Key == PhaseFiveSaveContracts.CorridorOwnerName)
                {
                    PhaseFiveSaveContracts.Write(writer, runtime.corridorContent);
                    continue;
                }
                if (content != null && field.Key == TrapApparatusState.Owner)
                {
                    replay.NativeApparatus.Write(writer);
                    continue;
                }
                if (content != null && field.Key == MonsterContinuity.Owner)
                {
                    MonsterContinuity.Write(writer, replay.NativeContinuity);
                    continue;
                }
                if (execution != null && field.Key == PhaseFiveSaveContracts.KnowledgeOwnerName)
                {
                    PhaseFiveSaveContracts.Write(writer, replay.BranchKnowledge);
                    continue;
                }
                if (execution != null && field.Key == PhaseSixFloorKnowledge.OwnerName)
                {
                    PhaseSixFloorKnowledge.Write(writer, replay.FloorKnowledge);
                    continue;
                }
                if (starter != null)
                {
                    byte[] geometry = field.Key == "canonicalSpatialAuthority" ? starter.Spatial.Authority :
                        field.Key == "spatialFloors" ? starter.Spatial.Floors :
                        field.Key == "structuralLifecycleAndOwnership" ? starter.Spatial.LifecycleAndOwnership : null;
                    if (geometry != null)
                    {
                        DetachedCompleteSaveContract.WriteCanonicalNode(writer, Parse(geometry, budget));
                        continue;
                    }
                    if (field.Key == "structuralInvestment")
                    {
                        StructuralInvestment.Write(writer, starter.Investment);
                        continue;
                    }
                }
                bool restoreRecognized = execution != null && field.Key != "lastSavedUtcUnix" &&
                    DetachedCanonicalSaveSession.IsLiveRecognizedMember(field.Key);
                if (restoreRecognized || field.Key == "totalTicks" || field.Key == "structureRuntime" ||
                    (field.Key == "researchProgress" || field.Key == DetachedRecognizedSaveStateSnapshot.BlueprintMember) &&
                    field.Value.Kind != ContractJsonKind.Null)
                {
                    if (!captured.Snapshot.TryGet(field.Key, out var updated)) throw new InvalidDataException(Invalid);
                    DetachedCompleteSaveContract.WriteCanonicalNode(writer, Parse(updated, budget));
                }
                else DetachedCompleteSaveContract.WriteCanonicalNode(writer, field.Value);
            }
            writer.Token("}");
            return Parse(writer.Finish(), budget);
        }

        // The outside of a document, whose parts all name each other: the primary, the root, and the reference to both.
        private static void ReadEnvelope(byte[] document, SpatialSerializedInputLimits limits, bool anyRules, out ContractJsonNode origin,
            out string id, out long sequence, out FineForegroundReference reference)
        {
            var root = ReadRoot(document, limits, true);
            var primary = root.Fields[2].Value;
            var owner = root.Fields[3].Value;
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            if (!ContractJson.ValidateShape(owner, OwnerFields, issues) ||
                !ContractJson.Int(owner.Fields[0].Value, out int registration) || registration != FineSuccessorRegistry.SpatialRegistration ||
                !ContractJson.String(owner.Fields[1].Value, out id) ||
                !long.TryParse(owner.Fields[2].Value.Text, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out sequence) || sequence < 1 ||
                !ContractJson.String(owner.Fields[4].Value, out string encoded) || !NoStoreReferences(owner)) throw new InvalidDataException(Invalid);
            origin = owner.Fields[3].Value;
            if (!FineForegroundReference.TryDecode(Convert.FromBase64String(encoded), limits, out reference, anyRules) ||
                reference.RootIdentity != Identity(origin, limits) || reference.ConfirmedIdentity != Identity(primary, limits) ||
                !document.AsSpan().SequenceEqual(Encode(primary, origin, id, sequence, reference, limits)))
                throw new InvalidDataException(Invalid);
            // The first document of a save is its creation. Every later one is a complete root.
            if ((sequence == 1) != (reference.SegmentRoot == null)) throw new InvalidDataException(Invalid);
        }

        /// <summary>Whether this is a whole save that other rules wrote: another version of the game, or other game data. The
        /// document, its receipt and every record are complete and name each other exactly, and only the rules are not the
        /// present ones. The records of an older format are not looked at. Those rules checked the save before they wrote it. Anything damaged is not this case. Read-only.</summary>
        internal static bool IsWholeUnderOtherRules(byte[] document, FineAcceptedInputReceipt receipt, DetachedCurrentTargetValidationContext context)
        {
            try
            {
                var limits = context.Limits.Serialized;
                ReadEnvelope(document, limits, true, out var origin, out string id, out long sequence, out var reference);
                if (reference.RecoveryContext == context.FineRecoveryDigest) return false;
                bool older = false;
                // A new save has no root yet. Only its receipt holds the time of its creation in this form.
                var binding = new FineSavePublicationBinding(id, sequence, reference, reference.SegmentRoot?.Wall ?? receipt.Wall,
                    rootTransition: reference.SegmentRoot == null ? null : PriorOf(origin, context, out older));
                if (!receipt.Matches(document, binding, limits)) return false;
                // The records of an older format are neither read nor judged. The save is only put aside, with all of them.
                if (!older) FineRecordClosure.Compute(RootReferences(document, context), context.FineStoreRecords, context.FineRootLimits.Store);
                return true;
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is ArgumentException ||
                error is FormatException || error is OverflowException || error is InvalidOperationException ||
                error is UnauthorizedAccessException || error is IndexOutOfRangeException || error is NullReferenceException)
            { return false; }
        }

        // The save before, as a root of any rules names it. An older format names it at the same place.
        private static FineReferenceRootTransition PriorOf(ContractJsonNode root, DetachedCurrentTargetValidationContext context, out bool older)
        {
            older = false;
            if (root.Kind == ContractJsonKind.Object && root.Fields.Count > 0 && ContractJson.String(root.Fields[0].Value, out string kind) &&
                kind == EmptyRootKind) return ReadEmptyRoot(root, out _, out _, context.Limits.Serialized);
            var store = context.FineRootLimits.Store;
            byte[] manifest = ReadManifestBytes(root, context);
            int references = FineRecordKind.MaximumReferences(FineRecordKind.Manifest, store);
            FineCodecFrame.ReadReferences(manifest, store.ManifestBytes, references, out _, out ushort version);
            if (version == 0 || version > FineRecordKind.Version) throw new InvalidDataException(Invalid);
            older = version < FineRecordKind.Version;
            using var reader = new FineCodecReader(FineCodecFrame.Read(manifest, FineRecordKind.Manifest, version, store.ManifestBytes, references));
            int text = context.FineRootLimits.Codec.StringBytes;
            reader.String(text); reader.String(text); // The rules that wrote it.
            return new FineReferenceRootTransition(reader.String(text), reader.String(text));
        }

        // The root of a complete save. Unsupported root kinds fail closed.
        private static FineReferenceRootTransition ReadSegmentRoot(ContractJsonNode root, out ContractJsonNode primary,
            out long funding, out OccupiedRootRecord occupied, DetachedCurrentTargetValidationContext context, IFineRecordSource records)
        {
            occupied = null;
            var limits = context.Limits.Serialized;
            if (root.Kind != ContractJsonKind.Object || root.Fields.Count == 0 || root.Fields[0].Key != "Kind" ||
                !ContractJson.String(root.Fields[0].Value, out string kind)) throw new InvalidDataException(Invalid);
            if (kind == EmptyRootKind) return ReadEmptyRoot(root, out primary, out funding, limits);
            // Unknown root kinds and versions, fine.root.occupied.v1 and v2 included, are refused (no migration).
            if (kind != OccupiedRootKind) throw new InvalidDataException(RootUnsupported);
            var manifestBytes = ReadManifestBytes(root, context);
            if (records == null) throw new InvalidDataException(Invalid);
            var manifest = FineDetachedForeground.ReadRootManifest(manifestBytes, records, context.FineRootLimits, limits);
            occupied = new OccupiedRootRecord {
                Template = ParseCanonical(manifest.Input.Template, limits), Primary = ParseCanonical(manifest.Input.Primary, limits),
                Funding = manifest.Funding, ReplayableFrom = manifest.Input.ReplayableFrom, Manifest = manifest
            };
            funding = manifest.Funding;
            primary = occupied.Template;
            return new FineReferenceRootTransition(manifest.Input.PriorRoot, manifest.Input.PriorTranscript);
        }

        // The exact manifest bytes of a fine.root.occupied.v4 root primary: {"Kind":...,"Manifest":"<base64>"}.
        private static byte[] ReadManifestBytes(ContractJsonNode root, DetachedCurrentTargetValidationContext context)
        {
            var limits = context.Limits.Serialized;
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            if (context.FineRootLimits == null || !ContractJson.ValidateShape(root, new[] { "Kind", "Manifest" }, issues) ||
                !ContractJson.String(root.Fields[0].Value, out string kind) || kind != OccupiedRootKind ||
                !ContractJson.String(root.Fields[1].Value, out string encoded) ||
                encoded.Length > (context.FineRootLimits.Store.ManifestBytes + 2) / 3 * 4)
                throw new InvalidDataException(Invalid);
            byte[] bytes = Convert.FromBase64String(encoded);
            if (Convert.ToBase64String(bytes) != encoded || bytes.Length > context.FineRootLimits.Store.ManifestBytes)
                throw new InvalidDataException(Invalid);
            return bytes;
        }

        // The store roots of a committed or candidate document: the references of its occupied root manifest,
        // or none when its root primary is not an occupied root. Header only: no record is resolved here.
        internal static IReadOnlyList<FineRecordReference> RootReferences(byte[] document, DetachedCurrentTargetValidationContext context)
        {
            if (document == null) return Array.Empty<FineRecordReference>();
            var limits = context.Limits.Serialized;
            var owner = ReadRoot(document, limits, true).Fields[3].Value;
            var stored = StoreReferences(owner, context);
            var root = owner.Fields[3].Value;
            if (root.Kind != ContractJsonKind.Object || root.Fields.Count == 0 || root.Fields[0].Key != "Kind" ||
                !ContractJson.String(root.Fields[0].Value, out string kind) || kind != OccupiedRootKind)
                return stored;
            var store = context.FineRootLimits?.Store ?? throw new InvalidDataException(Invalid);
            return FineCodecFrame.ReadReferences(ReadManifestBytes(root, context), store.ManifestBytes,
                FineRecordKind.MaximumReferences(FineRecordKind.Manifest, store), out _, out _).Concat(stored).ToArray();
        }

        // The file names of every record a save on disk uses. Cleaning the store must keep them.
        internal static HashSet<string> RecordNames(byte[] document, DetachedCurrentTargetValidationContext context)
        {
            var roots = RootReferences(document, context);
            return roots.Count == 0 ? new HashSet<string>(StringComparer.Ordinal) :
                FineRecordClosure.Compute(roots, context.FineStoreRecords, context.FineRootLimits.Store).Names();
        }

        // The members of the fine owner, in document order.
        private static readonly string[] OwnerFields =
            { "SpatialRegistration", "SaveId", "PublicationSequence", "RootPrimary", "Reference", "StoreReferences" };

        // The references a document makes outside its root manifest: the base64 of concatenated references
        // (root format revision 2, 5.4). Cleanup and the closure treat them as roots.
        private static FineRecordReference[] StoreReferences(ContractJsonNode owner, DetachedCurrentTargetValidationContext context)
        {
            if (!ContractJson.ValidateShape(owner, OwnerFields, new SpatialIssueCollector(context.Limits.Serialized.MaximumDiagnostics)) ||
                !ContractJson.String(owner.Fields[5].Value, out string encoded) || encoded == null) throw new InvalidDataException(Invalid);
            if (encoded.Length == 0) return Array.Empty<FineRecordReference>();
            var store = context.FineRootLimits?.Store ?? throw new InvalidDataException(Invalid);
            byte[] bytes = Convert.FromBase64String(encoded);
            if (Convert.ToBase64String(bytes) != encoded) throw new InvalidDataException(Invalid);
            var references = new List<FineRecordReference>();
            using var reader = new BinaryReader(new MemoryStream(bytes, false), FineCodec.StrictUtf8, false);
            while (reader.BaseStream.Position < bytes.Length)
            {
                if (references.Count == store.StoreFiles) throw new InvalidDataException(Invalid);
                references.Add(FineCodecReader.ReadReference(reader));
            }
            return references.ToArray();
        }

        // No document of this format references a record outside its manifest yet, so readers require the member
        // to be present and empty.
        private static bool NoStoreReferences(ContractJsonNode owner) =>
            ContractJson.String(owner.Fields[5].Value, out string encoded) && encoded?.Length == 0;

        // The disk closure check (revision 3, section 4): every record the document's occupied root
        // references is resolved from the disk store, hashed, checked for kind and version and decoded
        // strictly. A document without an occupied root has nothing to resolve.
        internal static bool DiskClosure(byte[] document, DetachedCurrentTargetValidationContext context)
        {
            try
            {
                var limits = context.Limits.Serialized;
                var owner = ReadRoot(document, limits, true).Fields[3].Value;
                if (StoreReferences(owner, context).Length != 0) return false;
                var root = owner.Fields[3].Value;
                if (root.Kind != ContractJsonKind.Object || root.Fields.Count == 0 || root.Fields[0].Key != "Kind" ||
                    !ContractJson.String(root.Fields[0].Value, out string kind) || kind != OccupiedRootKind) return true;
                if (context.FineStoreRecords == null) return false;
                FineDetachedForeground.ReadRootManifest(ReadManifestBytes(root, context), context.FineStoreRecords,
                    context.FineRootLimits, limits);
                FineRecordClosure.Compute(RootReferences(document, context), context.FineStoreRecords, context.FineRootLimits.Store);
                return true;
            }
            // Fail closed: the check runs at every readback, on any document a publication reads back.
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is ArgumentException ||
                error is FormatException || error is OverflowException || error is InvalidOperationException ||
                error is IndexOutOfRangeException || error is NullReferenceException)
            { return false; }
        }

        // The complete document of one save, captured from this exact state: an occupied root, or an empty one while the
        // dungeon has no starter room. Its records are returned in memory. Capture is read-only.
        private static byte[] EncodeSave(NativeState state, DetachedCurrentTargetValidationContext context, string id,
            long sequence, string priorRoot, string priorTranscript, UnixTimePoint wall, out CandidateRecordResolver records)
        {
            var rootLimits = context.FineRootLimits ?? throw new InvalidOperationException(RootUnsupported);
            var limits = context.Limits.Serialized;
            var coordinator = state.Coordinator;
            var primary = state.Primary();
            records = new CandidateRecordResolver(rootLimits.Store);
            ContractJsonNode root;
            if (state.Starter == null)
                root = WriteEmptyRoot(primary, new FineReferenceRootTransition(priorRoot, priorTranscript),
                    coordinator.CaptureEmptyRootFunding(), limits);
            else
            {
                var input = new FineDetachedForeground.RootManifestInput {
                    Template = Canonical(state.Template, limits), Primary = Canonical(primary, limits),
                    PriorRoot = priorRoot, PriorTranscript = priorTranscript,
                    ReplayableFrom = coordinator.NextSequence, Closed = coordinator.ClosedThrough.Value
                };
                root = WriteOccupiedRoot(coordinator.CaptureOccupiedRoot(input, records), limits);
            }
            long accepted = coordinator.AcceptedThrough.Milliseconds;
            var reference = FineForegroundReference.Create(Identity(root, limits), context.FineRecoveryDigest, Identity(primary, limits),
                accepted, coordinator.ProcessedThrough, coordinator.ClosedThrough.Value, limits,
                new FineForegroundReference.RootBoundary(sequence, accepted, coordinator.ProcessedThrough, wall));
            return Encode(primary, root, id, sequence, reference, limits);
        }

        private static ContractJsonNode WriteOccupiedRoot(byte[] manifest, SpatialSerializedInputLimits limits)
        {
            var writer = new ContractJsonWriter(limits);
            writer.Node(); writer.Token("{\"Kind\":"); writer.String(OccupiedRootKind);
            writer.Token(",\"Manifest\":"); writer.String(Convert.ToBase64String(manifest));
            writer.Token("}");
            return Parse(writer.Finish(), limits);
        }

        private static byte[] Canonical(ContractJsonNode node, SpatialSerializedInputLimits limits)
        {
            var writer = new ContractJsonWriter(limits);
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, node ?? throw new InvalidDataException(Invalid));
            return writer.Finish();
        }

        // A canonical JSON object carried as bytes: it must parse and re-encode to exactly those bytes.
        private static ContractJsonNode ParseCanonical(byte[] bytes, SpatialSerializedInputLimits limits)
        {
            var node = Parse(bytes, limits);
            if (node.Kind != ContractJsonKind.Object || !Canonical(node, limits).AsSpan().SequenceEqual(bytes))
                throw new InvalidDataException(Invalid);
            return node;
        }

        private static FineReferenceRootTransition ReadEmptyRoot(ContractJsonNode root, out ContractJsonNode primary,
            out long funding, SpatialSerializedInputLimits limits)
        {
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            if (!ContractJson.ValidateShape(root, new[] { "Kind", "Primary", "PriorRoot", "PriorTranscript", "Funding" }, issues) ||
                !ContractJson.String(root.Fields[0].Value, out string kind) || kind != EmptyRootKind ||
                !ContractJson.String(root.Fields[2].Value, out string priorRoot) ||
                !ContractJson.String(root.Fields[3].Value, out string priorTranscript) ||
                !RecoveryEpisode.TryInteger(root.Fields[4].Value, out funding))
                throw new InvalidDataException(Invalid);
            primary = root.Fields[1].Value;
            return new FineReferenceRootTransition(priorRoot, priorTranscript);
        }

        private static ContractJsonNode WriteEmptyRoot(ContractJsonNode primary, FineReferenceRootTransition previous,
            long funding, SpatialSerializedInputLimits limits)
        {
            var writer = new ContractJsonWriter(limits);
            writer.Node(); writer.Token("{\"Kind\":"); writer.String(EmptyRootKind); writer.Token(",\"Primary\":");
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, primary);
            writer.Token(",\"PriorRoot\":"); writer.String(previous.PriorRoot);
            writer.Token(",\"PriorTranscript\":"); writer.String(previous.PriorTranscript);
            writer.Token(",\"Funding\":"); writer.Token(funding.ToString(System.Globalization.CultureInfo.InvariantCulture));
            writer.Token("}");
            return Parse(writer.Finish(), limits);
        }

        private static ContractJsonNode Parse(byte[] bytes, SpatialSerializedInputLimits limits)
        {
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            if (!ContractJson.TryParse(bytes, limits, issues, out var node)) throw new InvalidDataException(Invalid);
            return node;
        }

        private static ContractJsonNode ReadRoot(byte[] bytes, SpatialSerializedInputLimits limits, bool withFine)
        {
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            string[] fields = withFine ? new[] { "schema", "schemaVersion", "primary", Owner } :
                new[] { "schema", "schemaVersion", "primary" };
            if (!ContractJson.TryParse(bytes, limits, issues, out var root) ||
                !ContractJson.ValidateShape(root, fields, issues) || root.Fields[0].Value.Text != "save_root" ||
                !ContractJson.Int(root.Fields[1].Value, out int schema) || schema != CanonicalSaveSchemaVersions.FineGeometryIntroduction ||
                root.Fields[2].Value.Kind != ContractJsonKind.Object) throw new InvalidDataException(Invalid);
            return root;
        }

        private static string Identity(ContractJsonNode node, SpatialSerializedInputLimits limits)
        {
            var writer = new ContractJsonWriter(limits);
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, node);
            return SpatialContractSha256.Compute(writer.Finish());
        }

        private static byte[] Encode(ContractJsonNode primary, ContractJsonNode origin, string id,
            long sequence, FineForegroundReference reference, SpatialSerializedInputLimits limits)
        {
            var writer = new ContractJsonWriter(limits);
            writer.Node(); writer.Token("{\"schema\":\"save_root\",\"schemaVersion\":");
            writer.Token(CanonicalSaveSchemaVersions.FineGeometryIntroduction.ToString(System.Globalization.CultureInfo.InvariantCulture));
            writer.Token(",\"primary\":");
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, primary);
            writer.Token(","); writer.String(Owner);
            writer.Node(); writer.Token(":{\"SpatialRegistration\":");
            writer.Token(FineSuccessorRegistry.SpatialRegistration.ToString(System.Globalization.CultureInfo.InvariantCulture));
            writer.Token(",\"SaveId\":"); writer.String(id); writer.Token(",\"PublicationSequence\":");
            writer.Token(sequence.ToString(System.Globalization.CultureInfo.InvariantCulture));
            writer.Token(",\"RootPrimary\":"); DetachedCompleteSaveContract.WriteCanonicalNode(writer, origin);
            writer.Token(",\"Reference\":"); writer.String(Convert.ToBase64String(reference.Encode(limits)));
            writer.Token(",\"StoreReferences\":"); writer.String(string.Empty);
            writer.Token("}}");
            return writer.Finish();
        }
    }
}