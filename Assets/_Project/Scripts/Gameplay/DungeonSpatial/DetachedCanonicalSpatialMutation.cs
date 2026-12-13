using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public enum DetachedCanonicalMutationKind
    {
        PlaceOrReplace = 1,
        RemoveRoom = 2,
        StructuralConstruction = 3,
        StructuralMovement = 4,
        StructuralReplacement = 5,
        StructuralDeletion = 6,
        RedeployReturnedContent = 7,
        UnassignContent = 8,
        OptionalBranchConstruction = 9,
        OptionalBranchRemoval = 10,
        CorridorContentAcquisition = 11,
        CorridorContentRedeployment = 12
    }

    public sealed class DetachedCanonicalMutationRequest
    {
        public DetachedCanonicalMutationKind Kind { get; private set; }
        public string CategoryId { get; private set; }
        public string OptionId { get; private set; }
        public string RoomInstanceId { get; private set; }
        public string AssignmentId { get; private set; }
        internal StructuralConstructionRequest StructuralIntent { get; private set; }
        internal StructuralMovementRequest MovementIntent { get; private set; }
        internal StructuralReplacementRequest ReplacementIntent { get; private set; }
        internal StructuralDeletionRequest DeletionIntent { get; private set; }
        internal OptionalBranchConstructionRequest BranchConstructionIntent { get; private set; }
        internal OptionalBranchRemovalRequest BranchRemovalIntent { get; private set; }
        public string FloorInstanceId { get; private set; }
        internal string OptionalBranchId { get; private set; }
        internal TileCoordinate CorridorTile { get; private set; }
        internal string StructuralBaselineFingerprint { get; private set; }
        public TileCoordinate? RoomLocalPosition { get; private set; }

        public static DetachedCanonicalMutationRequest Place(string categoryId, string optionId,
            string roomInstanceId, string floorInstanceId,
            TileCoordinate? roomLocalPosition) => new DetachedCanonicalMutationRequest
            { Kind = DetachedCanonicalMutationKind.PlaceOrReplace, CategoryId = categoryId,
              OptionId = optionId, RoomInstanceId = roomInstanceId, FloorInstanceId = floorInstanceId,
              RoomLocalPosition = roomLocalPosition };

#if UNITY_EDITOR
        // Existing pre-Phase-7 tests use an explicit fake coordinate; player builds have no default.
        public static DetachedCanonicalMutationRequest Place(string categoryId, string optionId,
            string roomInstanceId = null, string floorInstanceId = null) => Place(categoryId,
                optionId, roomInstanceId, floorInstanceId,
                categoryId == MvpDungeonPlacementIds.RoomCategoryId
                    ? (TileCoordinate?)null : EditorTestPosition(optionId));
#endif

        public static DetachedCanonicalMutationRequest RemoveRoom(string roomInstanceId, string floorInstanceId = null) =>
            new DetachedCanonicalMutationRequest
            { Kind = DetachedCanonicalMutationKind.RemoveRoom, RoomInstanceId = roomInstanceId, FloorInstanceId = floorInstanceId };

        public static DetachedCanonicalMutationRequest Redeploy(string assignmentId, string roomInstanceId,
            string floorInstanceId, TileCoordinate? roomLocalPosition) =>
            new DetachedCanonicalMutationRequest
            { Kind = DetachedCanonicalMutationKind.RedeployReturnedContent,
              AssignmentId = assignmentId, RoomInstanceId = roomInstanceId, FloorInstanceId = floorInstanceId,
              RoomLocalPosition = roomLocalPosition };

#if UNITY_EDITOR
        public static DetachedCanonicalMutationRequest Redeploy(string assignmentId, string roomInstanceId,
            string floorInstanceId = null) => Redeploy(assignmentId, roomInstanceId, floorInstanceId,
                new TileCoordinate(0, 0));

        private static TileCoordinate EditorTestPosition(string optionId) =>
            optionId == MvpDungeonPlacementIds.SkeletonOptionId ? new TileCoordinate(1, 1) :
            optionId == MvpDungeonPlacementIds.GoblinOptionId ? new TileCoordinate(2, 1) :
            optionId == MvpDungeonPlacementIds.SpikeTrapOptionId ? new TileCoordinate(1, 2) :
            optionId == MvpDungeonPlacementIds.SnareTrapOptionId ? new TileCoordinate(2, 2) :
            optionId == MvpDungeonPlacementIds.BasicLootNodeOptionId ? new TileCoordinate(0, 0) :
            new TileCoordinate(3, 3);
#endif

        public static DetachedCanonicalMutationRequest Unassign(string assignmentId, string floorInstanceId = null) =>
            new DetachedCanonicalMutationRequest
            { Kind = DetachedCanonicalMutationKind.UnassignContent, AssignmentId = assignmentId, FloorInstanceId = floorInstanceId };

        public static DetachedCanonicalMutationRequest ConstructBranch(OptionalBranchEditPreview preview) =>
            new DetachedCanonicalMutationRequest
            {
                Kind = DetachedCanonicalMutationKind.OptionalBranchConstruction,
                BranchConstructionIntent = preview != null && preview.IsValid
                    ? preview.Intent as OptionalBranchConstructionRequest : null,
                StructuralBaselineFingerprint = preview != null && preview.IsValid
                    ? preview.BaselineFingerprint : null
            };

        public static DetachedCanonicalMutationRequest RemoveBranch(OptionalBranchEditPreview preview) =>
            new DetachedCanonicalMutationRequest
            {
                Kind = DetachedCanonicalMutationKind.OptionalBranchRemoval,
                BranchRemovalIntent = preview != null && preview.IsValid
                    ? preview.Intent as OptionalBranchRemovalRequest : null,
                StructuralBaselineFingerprint = preview != null && preview.IsValid
                    ? preview.BaselineFingerprint : null
            };

        public static DetachedCanonicalMutationRequest PlaceCorridor(string categoryId, string optionId,
            string floorInstanceId, string optionalBranchId, TileCoordinate tile) =>
            new DetachedCanonicalMutationRequest
            {
                Kind = DetachedCanonicalMutationKind.CorridorContentAcquisition,
                CategoryId = categoryId, OptionId = optionId, FloorInstanceId = floorInstanceId,
                OptionalBranchId = optionalBranchId, CorridorTile = tile
            };

        public static DetachedCanonicalMutationRequest RedeployCorridor(string assignmentId,
            string floorInstanceId, string optionalBranchId, TileCoordinate tile) =>
            new DetachedCanonicalMutationRequest
            {
                Kind = DetachedCanonicalMutationKind.CorridorContentRedeployment,
                AssignmentId = assignmentId, FloorInstanceId = floorInstanceId,
                OptionalBranchId = optionalBranchId, CorridorTile = tile
            };

        public static DetachedCanonicalMutationRequest Construct(StructuralEditPreview preview) =>
            new DetachedCanonicalMutationRequest
            {
                Kind = DetachedCanonicalMutationKind.StructuralConstruction,
                StructuralIntent = preview != null && preview.IsValid ?
                    preview.Intent as StructuralConstructionRequest : null,
                StructuralBaselineFingerprint = preview != null && preview.IsValid ? preview.BaselineFingerprint : null
            };

        public static DetachedCanonicalMutationRequest Move(StructuralEditPreview preview) =>
            new DetachedCanonicalMutationRequest
            {
                Kind = DetachedCanonicalMutationKind.StructuralMovement,
                MovementIntent = preview != null && preview.IsValid ? preview.Intent as StructuralMovementRequest : null,
                StructuralBaselineFingerprint = preview != null && preview.IsValid ? preview.BaselineFingerprint : null
            };

        public static DetachedCanonicalMutationRequest Replace(StructuralEditPreview preview) =>
            new DetachedCanonicalMutationRequest
            {
                Kind = DetachedCanonicalMutationKind.StructuralReplacement,
                ReplacementIntent = preview != null && preview.IsValid ? preview.Intent as StructuralReplacementRequest : null,
                StructuralBaselineFingerprint = preview != null && preview.IsValid ? preview.BaselineFingerprint : null
            };

        public static DetachedCanonicalMutationRequest Delete(StructuralEditPreview preview) =>
            new DetachedCanonicalMutationRequest { Kind = DetachedCanonicalMutationKind.StructuralDeletion,
                DeletionIntent = preview != null && preview.IsValid ? preview.Intent as StructuralDeletionRequest : null,
                StructuralBaselineFingerprint = preview != null && preview.IsValid ? preview.BaselineFingerprint : null };
    }

    public sealed class DetachedCanonicalMutationResult
    {
        internal DetachedCanonicalMutationResult(DetachedCanonicalSpatialSaveState state, string reason,
            bool roomEffect, CorridorContentAuthority corridorContent = null,
            SharedBranchKnowledgeAuthority branchKnowledge = null)
        { State = state; Reason = reason; ApplyExplicitRoomEffect = roomEffect;
          CorridorContent = corridorContent; BranchKnowledge = branchKnowledge; }
        public DetachedCanonicalSpatialSaveState State { get; }
        public string Reason { get; }
        public bool IsSuccess => State != null;
        public bool IsNoOp => Reason == DetachedCanonicalSpatialMutation.NoOpReason;
        public bool ApplyExplicitRoomEffect { get; }
        public CorridorContentAuthority CorridorContent { get; }
        public SharedBranchKnowledgeAuthority BranchKnowledge { get; }
    }

    public static class CanonicalRoomCapacityResolver
    {
        public const string InvalidProductionRoomReason = "gd66.write.first_write_validation_failed";

        public static bool TryResolve(ProductionSpatialContentSnapshot production,
            string roomDefinitionId, out MvpRoomSlotCapacity capacity, out string reason)
        {
            capacity = null; reason = InvalidProductionRoomReason;
            if (production == null || string.IsNullOrEmpty(roomDefinitionId)) return false;
            RoomSpatialDefinition[] matches = (production.Catalog.Rooms ?? Array.Empty<RoomSpatialDefinition>())
                .Where(value => value != null && string.Equals(value.RoomDefinitionId,
                    roomDefinitionId, StringComparison.Ordinal)).ToArray();
            if (matches.Length != 1 || matches[0].MonsterCapacity < 0 ||
                matches[0].TrapCapacity < 0 || matches[0].LootCapacity < 0) return false;
            RoomSpatialDefinition room = matches[0];
            capacity = new MvpRoomSlotCapacity
            {
                RoomOptionId = room.RoomDefinitionId,
                MonsterCapacity = room.MonsterCapacity,
                TrapCapacity = room.TrapCapacity,
                LootCapacity = room.LootCapacity
            };
            reason = null;
            return true;
        }
    }

    /// <summary>Pure, inactive mutation preparation over a detached validated canonical state.</summary>
    public static class DetachedCanonicalSpatialMutation
    {
        public const string UnsupportedRoomReason = "gd66.write.unsupported_room_selection";
        public const string RemovalHasContentsReason = "gd66.write.room_removal_has_contents";
        public const string StructuralRemovalDeferredReason = "structural.edit.removal_deferred_phase_3b2b";
        public const string CapacityReductionReason = "gd66.write.capacity_reduction_invalid";
        public const string NoOpReason = "gd66.diagnostic.canonical_write_noop";
        public const string ValidationFailedReason = "gd66.write.first_write_validation_failed";
        public const string ReturnedItemMissingReason = "content.redeployment.returned_item_missing";
        public const string TargetRoomMissingReason = "content.redeployment.target_room_missing";
        public const string ActiveAssignmentMissingReason = "content.unassignment.active_assignment_missing";
        public const string ReturnNotPermittedReason = "content.unassignment.return_not_permitted";
        public const string PositionRequiredReason = "content.position.required";
        public const string PositionInvalidReason = "content.position.invalid";

#if UNITY_EDITOR
        public static DetachedCanonicalMutationResult Prepare(DetachedCanonicalSpatialSaveState current,
            DetachedCanonicalMutationRequest request, ProductionSpatialContentSnapshot production,
            SpatialLayoutCompatibilitySnapshot compatibility, RunSimulationConfig configuration,
            CanonicalSpatialSerializationLimits limits,
            StructuralContentRemovalPolicySnapshot removalPolicy = null,
            CorridorContentAuthority corridorContent = null,
            SharedBranchKnowledgeAuthority branchKnowledge = null,
            CompletedResearchState completedResearch = null,
            BasicBranchingResearchSnapshot branchingResearch = null)
            => Prepare(current, request, production, compatibility, configuration, limits,
                removalPolicy, corridorContent, branchKnowledge, completedResearch,
                branchingResearch,
                RoomContentSpatialOccupancyAuthority.CreateEditorTestSnapshot(configuration));
#endif

        public static DetachedCanonicalMutationResult Prepare(DetachedCanonicalSpatialSaveState current,
            DetachedCanonicalMutationRequest request, ProductionSpatialContentSnapshot production,
            SpatialLayoutCompatibilitySnapshot compatibility, RunSimulationConfig configuration,
            CanonicalSpatialSerializationLimits limits,
            StructuralContentRemovalPolicySnapshot removalPolicy,
            CorridorContentAuthority corridorContent,
            SharedBranchKnowledgeAuthority branchKnowledge,
            CompletedResearchState completedResearch,
            BasicBranchingResearchSnapshot branchingResearch,
            RoomContentSpatialOccupancySnapshot occupancy) =>
            Prepare(current, request, production, compatibility, configuration, limits, removalPolicy,
                corridorContent, branchKnowledge, completedResearch, branchingResearch, occupancy, null);

        internal static DetachedCanonicalMutationResult Prepare(DetachedCanonicalSpatialSaveState current,
            DetachedCanonicalMutationRequest request, ProductionSpatialContentSnapshot production,
            SpatialLayoutCompatibilitySnapshot compatibility, RunSimulationConfig configuration,
            CanonicalSpatialSerializationLimits limits, StructuralContentRemovalPolicySnapshot removalPolicy,
            CorridorContentAuthority corridorContent, SharedBranchKnowledgeAuthority branchKnowledge,
            CompletedResearchState completedResearch, BasicBranchingResearchSnapshot branchingResearch,
            RoomContentSpatialOccupancySnapshot occupancy, CorridorTrapPermission? trapPermission, bool nativeRoomPlacement = false)
        {
            if (current?.Authority == null || current.Floors == null || request == null ||
                production == null || compatibility == null || configuration == null || !limits.IsValid ||
                occupancy == null)
                return Failure(ValidationFailedReason);
            if (!TryClone(current, limits, out DetachedCanonicalSpatialSaveState proposed))
                return Failure(ValidationFailedReason);
            CorridorContentAuthority proposedCorridor = PhaseFiveSaveContracts.Canonicalize(
                corridorContent ?? new CorridorContentAuthority());
            SharedBranchKnowledgeAuthority proposedKnowledge = PhaseFiveSaveContracts.Canonicalize(
                branchKnowledge ?? new SharedBranchKnowledgeAuthority());
            // Ownership transitions must not repair an invalid source by removing its bad record.
            if ((request.Kind == DetachedCanonicalMutationKind.RedeployReturnedContent ||
                 request.Kind == DetachedCanonicalMutationKind.UnassignContent ||
                 request.Kind == DetachedCanonicalMutationKind.CorridorContentAcquisition ||
                 request.Kind == DetachedCanonicalMutationKind.CorridorContentRedeployment ||
                 request.Kind == DetachedCanonicalMutationKind.OptionalBranchRemoval) &&
                (!CanonicalSpatialSaveContracts.Validate(current, limits.Spatial, true).IsValid ||
                 !DetachedCanonicalProductionSemanticValidation.Validate(current, production,
                     configuration, limits.Spatial, occupancy, true, nativeRoomPlacement: nativeRoomPlacement).IsValid ||
                 !PhaseFiveSaveContracts.Validate(proposedCorridor, proposedKnowledge, current,
                     production, configuration, limits.Spatial, trapPermission)))
                return Failure(ValidationFailedReason);
            bool roomEffect = false;
            string reason;
            if (request.Kind == DetachedCanonicalMutationKind.StructuralConstruction)
            {
                if (!StructuralEditService.TryFingerprint(current, limits, out string currentFingerprint) ||
                    request.StructuralIntent == null || !string.Equals(currentFingerprint,
                        request.StructuralBaselineFingerprint, StringComparison.Ordinal))
                    return Failure(StructuralEditService.StalePreviewReason);
                StructuralEditPreview refreshed = StructuralEditService.Preview(current,
                    request.StructuralIntent, production, compatibility, configuration, limits);
                if (!refreshed.IsValid) return Failure(refreshed.ReasonCodes.FirstOrDefault() ?? ValidationFailedReason);
                proposed = refreshed.DetachedCandidate;
                reason = null;
            }
            else if (request.Kind == DetachedCanonicalMutationKind.StructuralMovement ||
                request.Kind == DetachedCanonicalMutationKind.StructuralReplacement)
            {
                object intent = request.Kind == DetachedCanonicalMutationKind.StructuralMovement
                    ? (object)request.MovementIntent : request.ReplacementIntent;
                if (!StructuralEditService.TryFingerprint(current, limits, out string currentFingerprint) ||
                    intent == null || !string.Equals(currentFingerprint,
                        request.StructuralBaselineFingerprint, StringComparison.Ordinal))
                    return Failure(StructuralEditService.StalePreviewReason);
                StructuralEditPreview refreshed = request.Kind == DetachedCanonicalMutationKind.StructuralMovement
                    ? StructuralRenovationService.PreviewMovement(current, request.MovementIntent, production,
                        compatibility, configuration, limits)
                    : StructuralRenovationService.PreviewReplacement(current, request.ReplacementIntent, production,
                        compatibility, configuration, limits);
                if (!refreshed.IsValid) return Failure(refreshed.ReasonCodes.FirstOrDefault() ?? ValidationFailedReason);
                proposed = refreshed.DetachedCandidate;
                reason = null;
            }
            else if (request.Kind == DetachedCanonicalMutationKind.StructuralDeletion)
            {
                if (!StructuralEditService.TryFingerprint(current, limits, out string currentFingerprint) ||
                    request.DeletionIntent == null || !string.Equals(currentFingerprint,
                        request.StructuralBaselineFingerprint, StringComparison.Ordinal))
                    return Failure(StructuralEditService.StalePreviewReason);
                StructuralEditPreview refreshed = StructuralDeletionService.Preview(current, request.DeletionIntent,
                    removalPolicy, production, configuration, limits);
                if (!refreshed.IsValid) return Failure(refreshed.ReasonCodes.FirstOrDefault() ?? ValidationFailedReason);
                proposed = refreshed.DetachedCandidate; reason = null;
            }
            else if (request.Kind == DetachedCanonicalMutationKind.OptionalBranchConstruction)
            {
                if (!StructuralEditService.TryFingerprint(current, limits, out string currentFingerprint) ||
                    request.BranchConstructionIntent == null || !string.Equals(currentFingerprint,
                        request.StructuralBaselineFingerprint, StringComparison.Ordinal))
                    return Failure(OptionalBranchStructuralEditService.StalePreviewReason);
                OptionalBranchEditPreview refreshed = OptionalBranchStructuralEditService.PreviewConstruction(
                    current, request.BranchConstructionIntent, completedResearch, branchingResearch,
                    production, configuration, limits);
                if (!refreshed.IsValid)
                    return Failure(refreshed.ReasonCodes.FirstOrDefault() ?? ValidationFailedReason);
                proposed = refreshed.DetachedCandidate; reason = null;
            }
            else if (request.Kind == DetachedCanonicalMutationKind.OptionalBranchRemoval)
            {
                if (!StructuralEditService.TryFingerprint(current, limits, out string currentFingerprint) ||
                    request.BranchRemovalIntent == null || !string.Equals(currentFingerprint,
                        request.StructuralBaselineFingerprint, StringComparison.Ordinal))
                    return Failure(OptionalBranchStructuralEditService.StalePreviewReason);
                OptionalBranchEditPreview refreshed = OptionalBranchStructuralEditService.PreviewRemoval(
                    current, proposedCorridor, request.BranchRemovalIntent, production,
                    configuration, limits);
                if (!refreshed.IsValid)
                    return Failure(refreshed.ReasonCodes.FirstOrDefault() ?? ValidationFailedReason);
                proposed = refreshed.DetachedCandidate;
                proposedKnowledge.Records = proposedKnowledge.Records.Where(value => value != null &&
                    !(value.FloorInstanceId == request.BranchRemovalIntent.FloorInstanceId &&
                      value.OptionalBranchId == request.BranchRemovalIntent.OptionalBranchId)).ToArray();
                reason = null;
            }
            else if (request.Kind == DetachedCanonicalMutationKind.CorridorContentAcquisition)
                reason = CorridorContentMutationService.Acquire(proposed, proposedCorridor,
                    request.CategoryId, request.OptionId, request.FloorInstanceId,
                    request.OptionalBranchId, request.CorridorTile, production, trapPermission);
            else if (request.Kind == DetachedCanonicalMutationKind.CorridorContentRedeployment)
                reason = CorridorContentMutationService.Redeploy(proposed, proposedCorridor,
                    request.AssignmentId, request.FloorInstanceId, request.OptionalBranchId,
                    request.CorridorTile, production, trapPermission);
            else if (request.Kind == DetachedCanonicalMutationKind.RedeployReturnedContent)
                reason = RedeployContent(proposed, request.AssignmentId, request.RoomInstanceId,
                    production, configuration, request.FloorInstanceId, request.RoomLocalPosition, nativeRoomPlacement);
            else if (request.Kind == DetachedCanonicalMutationKind.UnassignContent)
            {
                if (string.IsNullOrWhiteSpace(request.AssignmentId) ||
                    !(proposed.Floors.Any(floor => floor.RoomContents.Assignments.Any(value => value.AssignmentId == request.AssignmentId)) ||
                      proposedCorridor.Assignments.Any(value => value.AssignmentId == request.AssignmentId)))
                    return Failure(ActiveAssignmentMissingReason);
                if (!CanonicalEditFloorTarget.TryResolve(proposed, request.FloorInstanceId, out SavedSpatialFloor target) ||
                    !(target.RoomContents.Assignments.Any(value => value.AssignmentId == request.AssignmentId) ||
                      proposedCorridor.Assignments.Any(value => value.AssignmentId == request.AssignmentId &&
                        value.FloorInstanceId == target.FloorInstanceId)))
                    return Failure(CanonicalEditFloorTarget.InvalidReason);
                bool isCorridor = proposedCorridor.Assignments.Any(value => value != null &&
                    value.AssignmentId == request.AssignmentId);
                reason = isCorridor
                    ? CorridorContentMutationService.Unassign(proposed, proposedCorridor,
                        request.AssignmentId, removalPolicy)
                    : UnassignContent(proposed, request.AssignmentId, removalPolicy);
            }
            else if (request.Kind == DetachedCanonicalMutationKind.RemoveRoom)
                reason = Remove(proposed, request.RoomInstanceId);
            else if (string.Equals(request.CategoryId, MvpDungeonPlacementIds.RoomCategoryId,
                StringComparison.Ordinal))
                reason = PlaceRoom(proposed, request.OptionId, request.RoomInstanceId,
                    production, compatibility, ref roomEffect, request.FloorInstanceId);
            else
                reason = PlaceContent(proposed, request.CategoryId, request.OptionId,
                    request.RoomInstanceId, production, compatibility, request.FloorInstanceId,
                    request.RoomLocalPosition, nativeRoomPlacement);
            if (reason != null) return reason == NoOpReason
                ? new DetachedCanonicalMutationResult(null, reason, false) : Failure(reason);
            proposedCorridor = PhaseFiveSaveContracts.Canonicalize(proposedCorridor);
            proposedKnowledge = PhaseFiveSaveContracts.Canonicalize(proposedKnowledge);
            DetachedCanonicalProductionSemanticValidationResult semantic =
                DetachedCanonicalProductionSemanticValidation.Validate(proposed, production,
                    configuration, limits.Spatial, occupancy, true, nativeRoomPlacement: nativeRoomPlacement);
            if (semantic.Issues.Any(issue =>
                    issue == DetachedCanonicalProductionSemanticIssue.AssignmentPosition ||
                    issue == DetachedCanonicalProductionSemanticIssue.AssignmentOccupancy ||
                    issue == DetachedCanonicalProductionSemanticIssue.AssignmentOverlap))
                return Failure(PositionInvalidReason);
            if (!CanonicalSpatialSaveContracts.TryCanonicalize(proposed, limits.Spatial,
                    out DetachedCanonicalSpatialSaveState canonical) ||
                !CanonicalSpatialSaveContracts.Validate(canonical, limits.Spatial, true).IsValid ||
                !DetachedCanonicalProductionSemanticValidation.Validate(canonical, production,
                    configuration, limits.Spatial, occupancy, true, nativeRoomPlacement: nativeRoomPlacement).IsValid ||
                !PhaseFiveSaveContracts.Validate(proposedCorridor, proposedKnowledge, canonical,
                    production, configuration, limits.Spatial, trapPermission)) return Failure(ValidationFailedReason);
            return new DetachedCanonicalMutationResult(canonical, null, roomEffect,
                proposedCorridor, proposedKnowledge);
        }

        private static string UnassignContent(DetachedCanonicalSpatialSaveState state, string assignmentId,
            StructuralContentRemovalPolicySnapshot removalPolicy)
        {
            if (string.IsNullOrWhiteSpace(assignmentId)) return ActiveAssignmentMissingReason;
            var matches = state.Floors.SelectMany(floor => floor.RoomContents.Assignments
                .Where(value => string.Equals(value.AssignmentId, assignmentId, StringComparison.Ordinal))
                .Select(value => new { Floor = floor, Assignment = value })).ToArray();
            if (matches.Length == 0) return ActiveAssignmentMissingReason;
            if (matches.Length != 1 || state.LifecycleAndOwnership.ReturnedContents.Any(value =>
                    string.Equals(value.AssignmentId, assignmentId, StringComparison.Ordinal)))
                return ValidationFailedReason;
            var match = matches[0];
            RoomContentAssignment assignment = match.Assignment;
            if (!StructuralContentRemovalPolicyAuthority.TryResolve(removalPolicy, assignment.CategoryId,
                    assignment.OptionId, out StructuralContentRemovalPolicy policy, out string reason))
                return reason;
            if (policy != StructuralContentRemovalPolicy.ReturnToPlayerCustody) return ReturnNotPermittedReason;
            match.Floor.RoomContents.Assignments = match.Floor.RoomContents.Assignments
                .Where(value => !string.Equals(value.AssignmentId, assignmentId, StringComparison.Ordinal)).ToArray();
            state.LifecycleAndOwnership.ReturnedContents = state.LifecycleAndOwnership.ReturnedContents.Concat(new[] {
                new ReturnedStructuralContent { AssignmentId = assignment.AssignmentId,
                    CategoryId = assignment.CategoryId, OptionId = assignment.OptionId, Sequence = assignment.Sequence,
                    RemovalDisposition = StructuralContentRemovalDisposition.ReturnToPlayerCustody } }).ToArray();
            return null;
        }

        private static string PlaceRoom(DetachedCanonicalSpatialSaveState state, string optionId,
            string requestedRoomId,
            ProductionSpatialContentSnapshot production, SpatialLayoutCompatibilitySnapshot compatibility,
            ref bool roomEffect, string floorInstanceId)
        {
            if (optionId == MvpDungeonPlacementIds.NarrowHallOptionId)
                return UnsupportedRoomReason;
            if (optionId != MvpDungeonPlacementIds.BasicRoomOptionId)
                return DetachedSpatialMigrationPreparer.InvalidOptionReason;
            if (state.Floors.Length == 0)
            {
                if (!string.IsNullOrEmpty(requestedRoomId)) return ValidationFailedReason;
                if (!TryCreateStarter(state, production, compatibility,
                    LegacyRoomOriginKind.CanonicalPlayerPlaced, out SavedSpatialFloor floor,
                    out string starterReason))
                    return starterReason;
                state.Floors = new[] { floor };
                state.LifecycleAndOwnership = NativeStructuralIdentity.CreateInitialLifecycle(state.Floors);
                roomEffect = true; return null;
            }
            if (!TryTargetRoom(state, floorInstanceId, requestedRoomId, out SavedSpatialFloor existingFloor,
                out RoomSpatialInstance room, out CanonicalRoomSemantics semantics))
                return ValidationFailedReason;
            string basicDefinition = ResolveBasicDefinition(state, production, compatibility,
                out string definitionReason);
            if (basicDefinition == null) return definitionReason;
            if (room.RoomDefinitionId != basicDefinition)
            {
                if (!CanonicalRoomCapacityResolver.TryResolve(production, basicDefinition,
                    out MvpRoomSlotCapacity replacementCapacity, out string capacityReason))
                    return capacityReason;
                RoomContentAssignment[] retained = existingFloor.RoomContents.Assignments ??
                    Array.Empty<RoomContentAssignment>();
                if (retained.Count(value => value?.RoomInstanceId == room.RoomInstanceId &&
                        value.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId) >
                        replacementCapacity.MonsterCapacity ||
                    retained.Count(value => value?.RoomInstanceId == room.RoomInstanceId &&
                        value.CategoryId == MvpDungeonPlacementIds.TrapCategoryId) >
                        replacementCapacity.TrapCapacity ||
                    retained.Count(value => value?.RoomInstanceId == room.RoomInstanceId &&
                        value.CategoryId == MvpDungeonPlacementIds.LootNodeCategoryId) >
                        replacementCapacity.LootCapacity) return CapacityReductionReason;
                room.RoomDefinitionId = basicDefinition;
            }
            if (semantics.LegacyRoomOriginKind == LegacyRoomOriginKind.CanonicalPlayerPlaced)
                return NoOpReason;
            if (semantics.LegacyRoomOriginKind != LegacyRoomOriginKind.ImplicitCompatibilityContainer)
                return NoOpReason;
            semantics.LegacyRoomOriginKind = LegacyRoomOriginKind.CanonicalPlayerPlaced;
            roomEffect = true;
            return null;
        }

        private static string PlaceContent(DetachedCanonicalSpatialSaveState state, string categoryId,
            string optionId, string requestedRoomId, ProductionSpatialContentSnapshot production,
            SpatialLayoutCompatibilitySnapshot compatibility, string floorInstanceId,
            TileCoordinate? roomLocalPosition, bool nativeRoomPlacement)
        {
            if (!roomLocalPosition.HasValue) return PositionRequiredReason;
            if (!MvpDungeonPlacementIds.TryGetCategoryForOption(optionId, out string actualCategory) ||
                actualCategory != categoryId || (categoryId != MvpDungeonPlacementIds.MonsterCategoryId &&
                categoryId != MvpDungeonPlacementIds.TrapCategoryId &&
                categoryId != MvpDungeonPlacementIds.LootNodeCategoryId))
                return DetachedSpatialMigrationPreparer.InvalidOptionReason;
            if (state.Floors.Length == 0)
            {
                if (!string.IsNullOrEmpty(requestedRoomId)) return ValidationFailedReason;
                if (!TryCreateStarter(state, production, compatibility,
                    LegacyRoomOriginKind.ImplicitCompatibilityContainer, out SavedSpatialFloor starter,
                    out string reason)) return reason;
                state.Floors = new[] { starter };
                state.LifecycleAndOwnership = NativeStructuralIdentity.CreateInitialLifecycle(state.Floors);
            }
            if (!TryTargetRoom(state, floorInstanceId, requestedRoomId, out SavedSpatialFloor floor,
                out RoomSpatialInstance room, out CanonicalRoomSemantics ignored))
                return ValidationFailedReason;
            RoomContentAssignment[] assignments = floor.RoomContents.Assignments ??
                Array.Empty<RoomContentAssignment>();
            RoomContentAssignment[] matching = assignments.Where(value => value != null &&
                value.RoomInstanceId == room.RoomInstanceId && value.CategoryId == categoryId).ToArray();
            if (!CanonicalRoomCapacityResolver.TryResolve(production, room.RoomDefinitionId,
                out MvpRoomSlotCapacity capacity, out string capacityReason)) return capacityReason;
            int maximum = categoryId == MvpDungeonPlacementIds.MonsterCategoryId ? capacity.MonsterCapacity :
                categoryId == MvpDungeonPlacementIds.TrapCategoryId ? capacity.TrapCapacity : capacity.LootCapacity;
            if (!nativeRoomPlacement && matching.Length >= maximum) return DetachedSpatialMigrationPreparer.CapacityReason;
            long sequence = floor.RoomContents.NextSequence;
            string shortCategory = categoryId == MvpDungeonPlacementIds.MonsterCategoryId ? "monster" :
                categoryId == MvpDungeonPlacementIds.TrapCategoryId ? "trap" : "loot";
            var added = new RoomContentAssignment
            {
                AssignmentId = room.RoomInstanceId + ".content." + shortCategory + "." +
                    sequence.ToString("D4", CultureInfo.InvariantCulture),
                RoomInstanceId = room.RoomInstanceId, CategoryId = categoryId,
                OptionId = optionId, Sequence = sequence,
                RoomLocalPosition = roomLocalPosition.Value
            };
            floor.RoomContents.Assignments = assignments.Concat(new[] { added }).ToArray();
            floor.RoomContents.NextSequence = sequence + 1;
            return null;
        }

        private static string Remove(DetachedCanonicalSpatialSaveState state, string requestedRoomId)
        {
            return StructuralRemovalDeferredReason;
        }

        private static string RedeployContent(DetachedCanonicalSpatialSaveState state, string assignmentId,
            string requestedRoomId, ProductionSpatialContentSnapshot production,
            RunSimulationConfig configuration, string floorInstanceId,
            TileCoordinate? roomLocalPosition, bool nativeRoomPlacement)
        {
            if (!roomLocalPosition.HasValue) return PositionRequiredReason;
            ReturnedStructuralContent[] returned = state.LifecycleAndOwnership.ReturnedContents;
            ReturnedStructuralContent[] matches = returned.Where(value =>
                string.Equals(value.AssignmentId, assignmentId, StringComparison.Ordinal)).ToArray();
            if (string.IsNullOrWhiteSpace(assignmentId) || matches.Length == 0)
                return ReturnedItemMissingReason;
            if (matches.Length != 1) return ValidationFailedReason;
            var owned = matches[0];
            string reason = PlaceOwnedRoomContent(state, owned, requestedRoomId, production, configuration,
                floorInstanceId, roomLocalPosition.Value, nativeRoomPlacement);
            if (reason == null)
                state.LifecycleAndOwnership.ReturnedContents = returned.Where(value => value.AssignmentId != assignmentId).ToArray();
            return reason;
        }

        internal static string PlaceOwnedRoomContent(DetachedCanonicalSpatialSaveState state, ReturnedStructuralContent owned,
            string requestedRoomId, ProductionSpatialContentSnapshot production, RunSimulationConfig configuration,
            string floorInstanceId, TileCoordinate roomLocalPosition, bool nativeRoomPlacement = false)
        {
            if (string.IsNullOrWhiteSpace(requestedRoomId) || !TryTargetRoom(state, floorInstanceId, requestedRoomId,
                    out SavedSpatialFloor floor, out RoomSpatialInstance room, out CanonicalRoomSemantics ignored))
                return TargetRoomMissingReason;
            if (!(configuration.MvpPlacementEffects ?? Array.Empty<MvpPlacementEffectConfig>()).Any(value =>
                    value != null && value.OptionId == owned.OptionId))
                return DetachedSpatialMigrationPreparer.InvalidOptionReason;
            RoomContentAssignment[] assignments = floor.RoomContents.Assignments;
            RoomContentAssignment[] matching = assignments.Where(value =>
                value.RoomInstanceId == room.RoomInstanceId && value.CategoryId == owned.CategoryId).ToArray();
            if (!CanonicalRoomCapacityResolver.TryResolve(production, room.RoomDefinitionId,
                    out MvpRoomSlotCapacity capacity, out string reason)) return reason;
            int maximum = owned.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId ? capacity.MonsterCapacity :
                owned.CategoryId == MvpDungeonPlacementIds.TrapCategoryId ? capacity.TrapCapacity : capacity.LootCapacity;
            if (!nativeRoomPlacement && matching.Length >= maximum) return DetachedSpatialMigrationPreparer.CapacityReason;
            long sequence = matching.Any(value => value.Sequence == owned.Sequence)
                ? floor.RoomContents.NextSequence : owned.Sequence;
            // No valid NextSequence can follow Int64.MaxValue. Fail before changing the candidate.
            if (sequence == long.MaxValue) return ValidationFailedReason;
            floor.RoomContents.NextSequence = Math.Max(floor.RoomContents.NextSequence, sequence + 1);
            floor.RoomContents.Assignments = assignments.Concat(new[] { new RoomContentAssignment
            {
                AssignmentId = owned.AssignmentId, RoomInstanceId = room.RoomInstanceId,
                CategoryId = owned.CategoryId, OptionId = owned.OptionId, Sequence = sequence,
                RoomLocalPosition = roomLocalPosition
            } }).ToArray();
            return null;
        }

        private static bool TryCreateStarter(DetachedCanonicalSpatialSaveState state,
            ProductionSpatialContentSnapshot production, SpatialLayoutCompatibilitySnapshot compatibility,
            LegacyRoomOriginKind origin, out SavedSpatialFloor saved, out string reason)
        {
            saved = null; reason = ValidationFailedReason;
            CompatibilitySelectionResult<CanonicalStarterLayoutProfile> selected =
                compatibility.SelectStarter(CanonicalSaveSchemaVersions.SpatialRegistration(CanonicalSaveSchemaVersions.CurrentWritableTarget),
                    state.Authority.CanonicalLayoutContractVersion);
            if (!selected.Success) { reason = selected.Code; return false; }
            CanonicalStarterLayoutProfile profile = selected.Value;
            if (profile.CanonicalLayoutContractVersion != state.Authority.CanonicalLayoutContractVersion)
            { reason = "gd66.starter_profile.marker_mismatch"; return false; }
            CompatibilityLayoutGeometryRecord geometry = (compatibility.Value.GeometryRecords ??
                Array.Empty<CompatibilityLayoutGeometryRecord>()).SingleOrDefault(value => value != null &&
                value.GeometryId == profile.GeometryId && value.GeometryVersion == profile.GeometryVersion &&
                value.CanonicalHash == profile.GeometryCanonicalHash);
            CompatibilityLayoutVariant variant = (geometry?.Layouts ?? Array.Empty<CompatibilityLayoutVariant>())
                .SingleOrDefault(value => value != null && value.Placements.Count(placement => placement != null &&
                    placement.Role == CompatibilityRouteRole.BasicRoom0) == 1 &&
                    value.Placements.All(placement => placement == null ||
                        placement.Role != CompatibilityRouteRole.BasicRoom1));
            SpatialContentCatalog catalog = production.Catalog;
            FloorSpatialConfiguration floorDefinition = (catalog.Floors ?? Array.Empty<FloorSpatialConfiguration>())
                .SingleOrDefault(value => value != null && value.FloorDefinitionId == geometry?.FloorDefinitionId &&
                    value.FloorIndex == geometry.FloorIndex);
            RoomSpatialDefinition roomDefinition = (catalog.Rooms ?? Array.Empty<RoomSpatialDefinition>())
                .SingleOrDefault(value => value != null && value.RoomDefinitionId == geometry?.BasicRoomDefinitionId);
            FixedSpatialStructureDefinition entrance = (catalog.FixedStructures ?? Array.Empty<FixedSpatialStructureDefinition>())
                .SingleOrDefault(value => value != null && value.StructureDefinitionId == geometry?.EntranceStructureDefinitionId);
            FixedSpatialStructureDefinition completion = (catalog.FixedStructures ?? Array.Empty<FixedSpatialStructureDefinition>())
                .SingleOrDefault(value => value != null && value.StructureDefinitionId == geometry?.CompletionStructureDefinitionId);
            if (geometry == null || variant == null || floorDefinition == null || roomDefinition == null ||
                entrance == null || completion == null) { reason = "gd66.starter_profile.invalid"; return false; }
            const string floorId = "compat.floor.00";
            CompatibilityLayoutPlacement roomPlacement = variant.Placements.Single(value =>
                value.Role == CompatibilityRouteRole.BasicRoom0);
            string roomId = floorId + ".legacy-room.00";
            var room = new RoomSpatialInstance { RoomInstanceId = roomId,
                RoomDefinitionId = roomDefinition.RoomDefinitionId, FloorId = floorId,
                Anchor = roomPlacement.Anchor, Orientation = roomPlacement.Orientation };
            var fixedValues = variant.Placements.Where(value => value.Role == CompatibilityRouteRole.Entrance ||
                value.Role == CompatibilityRouteRole.Completion).Select(value => Fixed(floorId, value,
                    value.Role == CompatibilityRouteRole.Entrance ? entrance : completion)).ToArray();
            var nodes = variant.Placements.Select(value => Node(floorId, value, roomId)).ToArray();
            var edges = variant.Connections.Select(value => Edge(floorId, value)).ToArray();
            saved = new SavedSpatialFloor
            {
                FloorInstanceId = floorId, FloorDefinitionId = floorDefinition.FloorDefinitionId,
                FloorIndex = geometry.FloorIndex,
                ActivationState = FloorActivationState.Active,
                Layout = new FloorSpatialLayout { FloorId = floorId, Rooms = new[] { room },
                    Nodes = nodes, Edges = edges }, FixedStructures = fixedValues,
                RoomContents = new FloorRoomContentState { Assignments = Array.Empty<RoomContentAssignment>(),
                    RoomSemantics = new[] { new CanonicalRoomSemantics { RoomInstanceId = roomId,
                        LegacyRoomOriginKind = origin } }, NextSequence = 0 }
            };
            reason = null; return true;
        }

        private static SavedFixedSpatialStructure Fixed(string floorId,
            CompatibilityLayoutPlacement placement, FixedSpatialStructureDefinition definition)
        {
            bool entrance = placement.Role == CompatibilityRouteRole.Entrance;
            return new SavedFixedSpatialStructure { FixedStructureInstanceId = floorId + ".fixed." +
                (entrance ? "entrance" : "completion"), FixedStructureDefinitionId = definition.StructureDefinitionId,
                FloorInstanceId = floorId, Anchor = placement.Anchor, Orientation = placement.Orientation,
                Kind = entrance ? FixedSpatialStructureKind.Entrance : FixedSpatialStructureKind.CompletionTerminal };
        }

        private static FloorRouteNode Node(string floorId, CompatibilityLayoutPlacement placement, string roomId)
        {
            string role = Role(placement.Role);
            return new FloorRouteNode { NodeId = floorId + ".node." + role, FloorId = floorId,
                Kind = placement.Role == CompatibilityRouteRole.Entrance ? FloorRouteNodeKind.Entrance :
                    placement.Role == CompatibilityRouteRole.Completion ? FloorRouteNodeKind.Completion :
                    FloorRouteNodeKind.Room,
                RoomInstanceId = placement.Role == CompatibilityRouteRole.BasicRoom0 ? roomId : null };
        }

        private static FloorRouteEdge Edge(string floorId, CompatibilityLayoutConnection connection) =>
            new FloorRouteEdge { EdgeId = floorId + ".edge.direct." + Role(connection.SourceRole) + "." +
                Role(connection.DestinationRole), CorridorDefinitionId = string.Empty, FloorId = floorId,
                SourceNodeId = floorId + ".node." + Role(connection.SourceRole),
                DestinationNodeId = floorId + ".node." + Role(connection.DestinationRole), Footprint = null,
                Classification = RouteClassification.Required, OptionalBranchId = string.Empty,
                ConnectionKind = FloorRouteConnectionKind.DirectDoorway };

        private static string Role(CompatibilityRouteRole role) => role == CompatibilityRouteRole.Entrance
            ? "entrance" : role == CompatibilityRouteRole.Completion ? "completion" :
            role == CompatibilityRouteRole.BasicRoom0 ? "legacy-room.00" : "legacy-room.01";

        private static bool TryTargetRoom(DetachedCanonicalSpatialSaveState state, string requestedFloorId, string requestedRoomId,
            out SavedSpatialFloor floor, out RoomSpatialInstance room, out CanonicalRoomSemantics semantics)
        {
            CanonicalEditFloorTarget.TryResolve(state, requestedFloorId, out floor);
            RoomSpatialInstance[] rooms = floor?.Layout?.Rooms ?? Array.Empty<RoomSpatialInstance>();
            room = string.IsNullOrEmpty(requestedRoomId)
                ? rooms.Length == 1 ? rooms[0] : null
                : rooms.SingleOrDefault(value => value != null &&
                    value.RoomInstanceId == requestedRoomId);
            string roomInstanceId = room?.RoomInstanceId;
            semantics = floor?.RoomContents?.RoomSemantics?.SingleOrDefault(value => value != null &&
                value.RoomInstanceId == roomInstanceId);
            return room != null && semantics != null;
        }

        private static string ResolveBasicDefinition(DetachedCanonicalSpatialSaveState state,
            ProductionSpatialContentSnapshot production, SpatialLayoutCompatibilitySnapshot compatibility,
            out string reason)
        {
            reason = ValidationFailedReason;
            CompatibilitySelectionResult<CanonicalStarterLayoutProfile> selected = compatibility.SelectStarter(
                CanonicalSaveSchemaVersions.SpatialRegistration(CanonicalSaveSchemaVersions.CurrentWritableTarget),
                state.Authority.CanonicalLayoutContractVersion);
            if (!selected.Success) { reason = selected.Code; return null; }
            CompatibilityLayoutGeometryRecord geometry = (compatibility.Value.GeometryRecords ??
                Array.Empty<CompatibilityLayoutGeometryRecord>()).SingleOrDefault(value => value != null &&
                value.GeometryId == selected.Value.GeometryId && value.GeometryVersion == selected.Value.GeometryVersion &&
                value.CanonicalHash == selected.Value.GeometryCanonicalHash);
            if (geometry == null || !CanonicalRoomCapacityResolver.TryResolve(production,
                geometry.BasicRoomDefinitionId, out MvpRoomSlotCapacity ignored, out reason)) return null;
            reason = null; return geometry.BasicRoomDefinitionId;
        }

        private static bool TryClone(DetachedCanonicalSpatialSaveState state,
            CanonicalSpatialSerializationLimits limits, out DetachedCanonicalSpatialSaveState clone)
        {
            clone = null;
            SpatialContractResult<byte[]> serialized = CanonicalSpatialSaveSerializer.Serialize(state, limits);
            if (!serialized.IsValid) return false;
            SpatialContractResult<DetachedCanonicalSpatialSaveState> parsed =
                CanonicalSpatialSaveSerializer.Parse(serialized.Value, limits);
            clone = parsed.Value; return parsed.IsValid;
        }

        private static DetachedCanonicalMutationResult Failure(string reason) =>
            new DetachedCanonicalMutationResult(null, reason, false);
    }
}
