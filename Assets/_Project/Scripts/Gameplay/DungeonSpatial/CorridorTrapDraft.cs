using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public enum CorridorTrapOperation
    {
        Add = 1, Move = 2, Replace = 3, Retire = 4, Redeploy = 5,
        MoveToRoom = 6, AddToRoom = 7, ReplaceInRoom = 8, RedeployToRoom = 9
    }

    [Serializable]
    public sealed class DungeonDraftCorridorTrap
    {
        public CorridorTrapOperation Operation;
        public string FloorInstanceId;
        // Format 9 uses this destination slot for the room ID on room operations.
        public string EdgeId;
        public string AssignmentId;
        public int AcquisitionIntent;
        public string OptionId;
        public TileCoordinate Tile;
        public string OriginalCorridor;
        internal bool IsMove => Operation == CorridorTrapOperation.Move || Operation == CorridorTrapOperation.MoveToRoom;
        private bool IsAdd => Operation == CorridorTrapOperation.Add || Operation == CorridorTrapOperation.AddToRoom;
        private bool IsRedeploy => Operation == CorridorTrapOperation.Redeploy || Operation == CorridorTrapOperation.RedeployToRoom;
        private bool Buys => IsAdd || Operation == CorridorTrapOperation.Replace || Operation == CorridorTrapOperation.ReplaceInRoom;
        internal bool IsRoomPlacement => Operation == CorridorTrapOperation.AddToRoom || Operation == CorridorTrapOperation.ReplaceInRoom ||
            Operation == CorridorTrapOperation.RedeployToRoom;

        internal bool HasExactPayload => Enum.IsDefined(typeof(CorridorTrapOperation), Operation) &&
            SpatialContractSha256.IsCanonical(OriginalCorridor) &&
            !string.IsNullOrWhiteSpace(FloorInstanceId) &&
            (Operation == CorridorTrapOperation.Retire ? string.IsNullOrEmpty(EdgeId) && Tile.Equals(default) :
                !string.IsNullOrWhiteSpace(EdgeId)) &&
            (IsAdd ? string.IsNullOrEmpty(AssignmentId) && AcquisitionIntent == 0 :
                !string.IsNullOrWhiteSpace(AssignmentId) && AcquisitionIntent == 0 ||
                !IsRedeploy && string.IsNullOrEmpty(AssignmentId) && AcquisitionIntent > 0) &&
            (Buys
                ? MvpDungeonPlacements.MvpDungeonPlacementIds.TryGetCategoryForOption(OptionId, out string category) &&
                    category == CanonicalSpatialSaveContracts.TrapCategoryId
                : string.IsNullOrEmpty(OptionId));

        internal DungeonDraftCorridorTrap Copy() => (DungeonDraftCorridorTrap)MemberwiseClone();
    }

    internal static class CorridorTrapDraft
    {
        internal static string Fingerprint(CorridorContentAuthority corridor, CanonicalSpatialSerializationLimits limits)
        {
            var writer = new ContractJsonWriter(limits.Serialized);
            PhaseFiveSaveContracts.Write(writer, corridor);
            return SpatialContractSha256.Compute(writer.Finish());
        }

        internal static string ApplyAll(DetachedCompleteSaveValidationResult owned, DetachedCanonicalSpatialSaveState layout,
            CorridorContentAuthority corridor, IEnumerable<DungeonDraftCorridorTrap> commands,
            ProductionSpatialContentSnapshot production, CorridorTrapPermission? permission,
            CanonicalSpatialSerializationLimits limits, out string[] retired, out CorridorContentAssignment latest,
            Dictionary<string, int> draftAcquisitions = null, DungeonDraftContext roomContext = null)
        {
            retired = Array.Empty<string>(); latest = null;
            var appliedRetirement = new List<string>();
            string original = null;
            var acquisitions = new Dictionary<int, string>();
            int number = 0;
            foreach (var intent in commands)
            {
                number++;
                if (!permission.HasValue || intent?.HasExactPayload != true) return TransactionalDungeonDraft.InvalidReason;
                original ??= Fingerprint(owned.CorridorContent, limits);
                if (intent.OriginalCorridor != original) return TransactionalDungeonDraft.StaleReason;
                var floor = layout.Floors.SingleOrDefault(f => f.FloorInstanceId == intent.FloorInstanceId);
                if (floor?.ActivationState != FloorActivationState.Active) return CorridorContentMutationService.InvalidTargetReason;
                string sourceId = intent.AssignmentId;
                if (intent.AcquisitionIntent > 0 && !acquisitions.TryGetValue(intent.AcquisitionIntent, out sourceId))
                    return TransactionalDungeonDraft.InvalidReason;
                var source = corridor.Assignments.SingleOrDefault(a => a.AssignmentId == sourceId);
                if (intent.IsMove)
                {
                    string moveFailure = Move(layout, corridor, floor, source, sourceId, intent, production, permission.Value, roomContext);
                    if (moveFailure != null) return moveFailure;
                    latest = intent.Operation == CorridorTrapOperation.Move ? corridor.Assignments.Last() : null;
                    continue;
                }
                if (intent.IsRoomPlacement || intent.Operation == CorridorTrapOperation.Retire && source == null)
                {
                    if (roomContext == null) return TransactionalDungeonDraft.InvalidReason;
                    var operation = intent.Operation switch
                    {
                        CorridorTrapOperation.AddToRoom => DungeonDraftContentOperation.Acquire,
                        CorridorTrapOperation.ReplaceInRoom => DungeonDraftContentOperation.ReplaceTrap,
                        CorridorTrapOperation.RedeployToRoom => DungeonDraftContentOperation.Redeploy,
                        _ => DungeonDraftContentOperation.RetireTrap
                    };
                    bool purchases = operation == DungeonDraftContentOperation.Acquire || operation == DungeonDraftContentOperation.ReplaceTrap;
                    if (operation == DungeonDraftContentOperation.Redeploy && !layout.LifecycleAndOwnership.ReturnedContents
                        .Any(row => row.AssignmentId == sourceId && row.CategoryId == CanonicalSpatialSaveContracts.TrapCategoryId))
                        return DetachedCanonicalSpatialMutation.ReturnedItemMissingReason;
                    var preview = roomContext.PreviewContent(layout, roomContext.ContentIntent(operation, intent.FloorInstanceId, intent.EdgeId,
                        sourceId, purchases ? CanonicalSpatialSaveContracts.TrapCategoryId : null, intent.OptionId, intent.Tile));
                    if (!preview.IsValid) return preview.Reason;
                    layout.Floors = preview.Candidate.Floors;
                    layout.LifecycleAndOwnership = preview.Candidate.LifecycleAndOwnership;
                    latest = null;
                    if (operation == DungeonDraftContentOperation.RetireTrap || operation == DungeonDraftContentOperation.ReplaceTrap)
                        appliedRetirement.Add(sourceId);
                    if (purchases)
                    {
                        acquisitions.Add(number, preview.Assignment.AssignmentId);
                        draftAcquisitions?.Add(preview.Assignment.AssignmentId, number);
                    }
                    continue;
                }
                switch (intent.Operation)
                {
                    case CorridorTrapOperation.Retire:
                    case CorridorTrapOperation.Replace:
                        if (source?.CategoryId != CanonicalSpatialSaveContracts.TrapCategoryId)
                            return DetachedCanonicalSpatialMutation.ActiveAssignmentMissingReason;
                        if (source.FloorInstanceId != intent.FloorInstanceId)
                            return CorridorContentMutationService.InvalidTargetReason;
                        corridor.Assignments = corridor.Assignments.Where(a => a.AssignmentId != source.AssignmentId).ToArray();
                        appliedRetirement.Add(source.AssignmentId);
                        break;
                }

                const string trap = CanonicalSpatialSaveContracts.TrapCategoryId;
                string reason = null;
                switch (intent.Operation)
                {
                    case CorridorTrapOperation.Add:
                    case CorridorTrapOperation.Replace:
                        reason = CorridorContentMutationService.Acquire(layout, corridor, trap, intent.OptionId,
                            intent.FloorInstanceId, intent.EdgeId, intent.Tile, production, permission);
                        break;
                    case CorridorTrapOperation.Redeploy:
                        var stored = layout.LifecycleAndOwnership.ReturnedContents.SingleOrDefault(a => a.AssignmentId == intent.AssignmentId);
                        if (stored?.CategoryId != trap) return DetachedCanonicalSpatialMutation.ReturnedItemMissingReason;
                        reason = CorridorContentMutationService.Redeploy(layout, corridor, intent.AssignmentId,
                            intent.FloorInstanceId, intent.EdgeId, intent.Tile, production, permission);
                        break;
                }
                if (reason != null) return reason;
                latest = intent.Operation == CorridorTrapOperation.Retire ? null : corridor.Assignments.Last();
                if (intent.Operation == CorridorTrapOperation.Add || intent.Operation == CorridorTrapOperation.Replace)
                {
                    acquisitions.Add(number, latest.AssignmentId);
                    draftAcquisitions?.Add(latest.AssignmentId, number);
                }
            }
            retired = appliedRetirement.ToArray();
            return null;
        }

        private static string Move(DetachedCanonicalSpatialSaveState layout, CorridorContentAuthority corridor, SavedSpatialFloor floor,
            CorridorContentAssignment source, string sourceId, DungeonDraftCorridorTrap intent,
            ProductionSpatialContentSnapshot production, CorridorTrapPermission permission, DungeonDraftContext roomContext)
        {
            const string trap = CanonicalSpatialSaveContracts.TrapCategoryId;
            RoomContentAssignment roomTrap = null;
            SavedSpatialFloor roomFloor = null;
            if (source == null)
            {
                roomFloor = layout.Floors.SingleOrDefault(f => f.RoomContents.Assignments.Any(row => row.AssignmentId == sourceId));
                roomTrap = roomFloor?.RoomContents.Assignments.Single(row => row.AssignmentId == sourceId);
            }
            if ((source?.CategoryId ?? roomTrap?.CategoryId) != trap)
                return DetachedCanonicalSpatialMutation.ActiveAssignmentMissingReason;
            bool toRoom = intent.Operation == CorridorTrapOperation.MoveToRoom;
            if (toRoom && roomFloor?.FloorInstanceId == floor.FloorInstanceId &&
                    roomTrap.RoomInstanceId == intent.EdgeId && roomTrap.RoomLocalPosition.Equals(intent.Tile) ||
                !toRoom && source?.FloorInstanceId == floor.FloorInstanceId &&
                    source.EdgeId == intent.EdgeId && source.Tile.Equals(intent.Tile))
                return DetachedCanonicalSpatialMutation.NoOpReason;

            // Only this detached projection is edited. The original ownership record
            // follows the same assignment ID through reconciliation at publication.
            if (source != null) corridor.Assignments = corridor.Assignments.Where(row => row.AssignmentId != sourceId).ToArray();
            else roomFloor.RoomContents.Assignments = roomFloor.RoomContents.Assignments.Where(row => row.AssignmentId != sourceId).ToArray();
            string option = source?.OptionId ?? roomTrap.OptionId;
            long sequence = source?.Sequence ?? roomTrap.Sequence;
            if (!toRoom)
            {
                var moved = new CorridorContentAssignment { AssignmentId = sourceId, CategoryId = trap, OptionId = option,
                    Sequence = sequence, FloorInstanceId = floor.FloorInstanceId };
                string reason = CorridorContentMutationService.PlaceExisting(layout, corridor, moved,
                    floor.FloorInstanceId, intent.EdgeId, intent.Tile, production, permission);
                if (reason == null)
                    floor.RoomContents.NextSequence = Math.Max(floor.RoomContents.NextSequence, checked(sequence + 1));
                return reason;
            }

            if (roomContext == null) return TransactionalDungeonDraft.InvalidReason;
            var owned = new ReturnedStructuralContent { AssignmentId = sourceId, CategoryId = trap, OptionId = option, Sequence = sequence };
            string failure = DetachedCanonicalSpatialMutation.PlaceOwnedRoomContent(layout, owned, intent.EdgeId,
                production, roomContext.Configuration, floor.FloorInstanceId, intent.Tile);
            if (failure != null) return failure;
            var validation = DetachedCanonicalProductionSemanticValidation.Validate(layout, production, roomContext.Configuration,
                roomContext.Limits.Canonical.Spatial, roomContext.Occupancy, true);
            if (validation.Issues.Any(issue => issue == DetachedCanonicalProductionSemanticIssue.AssignmentPosition ||
                issue == DetachedCanonicalProductionSemanticIssue.AssignmentOccupancy ||
                issue == DetachedCanonicalProductionSemanticIssue.AssignmentOverlap))
                return DetachedCanonicalSpatialMutation.PositionInvalidReason;
            return validation.IsValid ? null : TransactionalDungeonDraft.InvalidReason;
        }
    }

    public sealed partial class TransactionalDungeonDraft
    {
        internal bool HasCorridorTrapIntent => commands.Any(command => command.Kind == DungeonDraftCommandKind.CorridorTrap);
        internal bool HasTrapMovement => commands.Any(command => command.CorridorTrap?.IsMove == true);

        internal IEnumerable<DungeonDraftCorridorTrap> CorridorTrapIntents() => commands
            .Where(command => command.Kind == DungeonDraftCommandKind.CorridorTrap).Select(command => command.CorridorTrap.Copy());

        internal bool ChangeCorridorTrap(DungeonDraftCorridorTrap intent)
        {
            if (IsClosed || Durability == DraftDurability.Unknown || intent?.HasExactPayload != true) return false;
            if (commands.Count >= context.Limits.Raw.MaximumArrayElements) { Reason = LimitReason; return false; }
            commands.Add(new DungeonDraftCommand { Sequence = commands.Count + 1L, Kind = DungeonDraftCommandKind.CorridorTrap,
                CorridorTrap = intent.Copy() });
            formatVersion = Math.Max(formatVersion, CorridorTrapFormatVersion);
            ruleIdentity = context.RuleIdentity(formatVersion);
            if (Durability != DraftDurability.Failed) Durability = DraftDurability.Pending;
            Reason = Durability == DraftDurability.Failed ? FailedReason : PendingReason;
            return true;
        }
    }
}
