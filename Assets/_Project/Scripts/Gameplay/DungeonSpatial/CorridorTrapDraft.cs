using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public enum CorridorTrapOperation { Add = 1, Move = 2, Replace = 3, Retire = 4, Redeploy = 5 }

    [Serializable]
    public sealed class DungeonDraftCorridorTrap
    {
        public CorridorTrapOperation Operation;
        public string FloorInstanceId;
        public string EdgeId;
        public string AssignmentId;
        public int AcquisitionIntent;
        public string OptionId;
        public TileCoordinate Tile;
        public string OriginalCorridor;

        internal bool HasExactPayload => Enum.IsDefined(typeof(CorridorTrapOperation), Operation) &&
            SpatialContractSha256.IsCanonical(OriginalCorridor) &&
            !string.IsNullOrWhiteSpace(FloorInstanceId) &&
            (Operation == CorridorTrapOperation.Retire ? string.IsNullOrEmpty(EdgeId) && Tile.Equals(default) :
                !string.IsNullOrWhiteSpace(EdgeId)) &&
            (Operation == CorridorTrapOperation.Add ? string.IsNullOrEmpty(AssignmentId) && AcquisitionIntent == 0 :
                !string.IsNullOrWhiteSpace(AssignmentId) && AcquisitionIntent == 0 ||
                Operation != CorridorTrapOperation.Redeploy && string.IsNullOrEmpty(AssignmentId) && AcquisitionIntent > 0) &&
            (Operation == CorridorTrapOperation.Add || Operation == CorridorTrapOperation.Replace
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
            Dictionary<string, int> draftAcquisitions = null)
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
                switch (intent.Operation)
                {
                    case CorridorTrapOperation.Retire:
                    case CorridorTrapOperation.Replace:
                    case CorridorTrapOperation.Move:
                        if (source?.CategoryId != CanonicalSpatialSaveContracts.TrapCategoryId)
                            return DetachedCanonicalSpatialMutation.ActiveAssignmentMissingReason;
                        if (intent.Operation != CorridorTrapOperation.Move && source.FloorInstanceId != intent.FloorInstanceId)
                            return CorridorContentMutationService.InvalidTargetReason;
                        if (intent.Operation == CorridorTrapOperation.Move && source.FloorInstanceId == intent.FloorInstanceId &&
                            source.EdgeId == intent.EdgeId && source.Tile.Equals(intent.Tile)) return DetachedCanonicalSpatialMutation.NoOpReason;
                        corridor.Assignments = corridor.Assignments.Where(a => a.AssignmentId != source.AssignmentId).ToArray();
                        if (intent.Operation != CorridorTrapOperation.Move) appliedRetirement.Add(source.AssignmentId);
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
                    case CorridorTrapOperation.Move:
                        source.FloorInstanceId = floor.FloorInstanceId;
                        reason = CorridorContentMutationService.PlaceExisting(layout, corridor, source,
                            intent.FloorInstanceId, intent.EdgeId, intent.Tile, production, permission);
                        floor.RoomContents.NextSequence = Math.Max(floor.RoomContents.NextSequence, checked(source.Sequence + 1));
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
    }

    public sealed partial class TransactionalDungeonDraft
    {
        internal bool HasCorridorTrapIntent => commands.Any(command => command.Kind == DungeonDraftCommandKind.CorridorTrap);

        internal IEnumerable<DungeonDraftCorridorTrap> CorridorTrapIntents() => commands
            .Where(command => command.Kind == DungeonDraftCommandKind.CorridorTrap).Select(command => command.CorridorTrap.Copy());

        internal bool ChangeCorridorTrap(DungeonDraftCorridorTrap intent)
        {
            if (IsClosed || Durability == DraftDurability.Unknown || intent?.HasExactPayload != true) return false;
            if (commands.Count >= context.Limits.Raw.MaximumArrayElements) { Reason = LimitReason; return false; }
            commands.Add(new DungeonDraftCommand { Sequence = commands.Count + 1L, Kind = DungeonDraftCommandKind.CorridorTrap,
                CorridorTrap = intent.Copy() });
            formatVersion = CorridorTrapFormatVersion;
            ruleIdentity = context.RuleIdentity(formatVersion);
            if (Durability != DraftDurability.Failed) Durability = DraftDurability.Pending;
            Reason = Durability == DraftDurability.Failed ? FailedReason : PendingReason;
            return true;
        }
    }
}
