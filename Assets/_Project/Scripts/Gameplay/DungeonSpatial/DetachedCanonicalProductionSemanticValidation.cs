using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal enum DetachedCanonicalProductionSemanticIssue
    {
        InvalidContext, FloorConfiguration, FloorLayout, RoomDefinition, CorridorDefinition,
        FixedStructure, AssignmentOption, AssignmentCategory, RoomCapacity, BranchGeometry,
        AssignmentPosition, AssignmentOccupancy, AssignmentOverlap
    }

    internal sealed class DetachedCanonicalProductionSemanticValidationResult
    {
        internal DetachedCanonicalProductionSemanticValidationResult(IEnumerable<DetachedCanonicalProductionSemanticIssue> issues)
        { Issues = issues.Distinct().OrderBy(value => (int)value).ToArray(); }
        internal DetachedCanonicalProductionSemanticIssue[] Issues { get; }
        internal bool IsValid => Issues.Length == 0;
    }

    internal static class DetachedCanonicalProductionSemanticValidation
    {
        internal static DetachedCanonicalProductionSemanticValidationResult Validate(
            DetachedCanonicalSpatialSaveState state, ProductionSpatialContentSnapshot production,
            RunSimulationConfig configuration, CanonicalSpatialSaveWorkloadLimits limits,
            RoomContentSpatialOccupancySnapshot occupancy = null, bool requirePositions = false,
            string[] disconnectedRoomIds = null, IReadOnlyCollection<string> rebuildingFloors = null,
            bool nativeRoomPlacement = false)
        {
            var issues = new List<DetachedCanonicalProductionSemanticIssue>();
            if (state == null || production == null || configuration == null || !limits.IsValid ||
                requirePositions && occupancy == null)
                return Result(DetachedCanonicalProductionSemanticIssue.InvalidContext);
            SpatialContentCatalog catalog = production.Catalog;
            var configured = new HashSet<string>((configuration.MvpPlacementEffects ??
                Array.Empty<MvpPlacementEffectConfig>()).Where(value => value != null)
                .Select(value => value.OptionId), StringComparer.Ordinal);
            foreach (SavedSpatialFloor floor in state.Floors ?? Array.Empty<SavedSpatialFloor>())
            {
                if (floor == null) { issues.Add(DetachedCanonicalProductionSemanticIssue.FloorConfiguration); continue; }
                FloorSpatialConfiguration[] floorMatches = (catalog.Floors ?? Array.Empty<FloorSpatialConfiguration>())
                    .Where(value => value != null && value.FloorDefinitionId == floor.FloorDefinitionId &&
                        value.FloorIndex == floor.FloorIndex).ToArray();
                if (floorMatches.Length != 1) { issues.Add(DetachedCanonicalProductionSemanticIssue.FloorConfiguration); continue; }
                FloorSpatialConfiguration floorDefinition = floorMatches[0];
                var allowedRooms = new HashSet<string>(floorDefinition.AllowedRoomDefinitionIds ?? Array.Empty<string>(), StringComparer.Ordinal);
                var allowedCorridors = new HashSet<string>(floorDefinition.AllowedCorridorDefinitionIds ?? Array.Empty<string>(), StringComparer.Ordinal);
                var rooms = (catalog.Rooms ?? Array.Empty<RoomSpatialDefinition>()).Where(value => value != null).ToArray();
                var corridors = (catalog.Corridors ?? Array.Empty<CorridorSpatialDefinition>()).Where(value => value != null).ToArray();
                FloorLayoutValidationResult layoutValidation = FloorLayoutValidator.Validate(
                    floor.Layout, floorDefinition, rooms, corridors,
                    new SpatialValidationWorkloadLimits(limits.MaximumMaterializedTiles),
                    floor.FixedStructures, catalog.FixedStructures,
                    CanonicalEditFloorTarget.Mode(floor));
                var roomByInstance = new Dictionary<string, RoomSpatialDefinition>(StringComparer.Ordinal);
                foreach (RoomSpatialInstance room in floor.Layout?.Rooms ?? Array.Empty<RoomSpatialInstance>())
                {
                    RoomSpatialDefinition[] matches = rooms.Where(value => value.RoomDefinitionId == room?.RoomDefinitionId).ToArray();
                    if (room == null || matches.Length != 1 || !allowedRooms.Contains(room.RoomDefinitionId) ||
                        !(matches[0].AllowedOrientations ?? Array.Empty<CardinalOrientation>()).Contains(room.Orientation))
                    { issues.Add(DetachedCanonicalProductionSemanticIssue.RoomDefinition); continue; }
                    roomByInstance[room.RoomInstanceId] = matches[0];
                }
                foreach (FloorRouteEdge edge in floor.Layout?.Edges ?? Array.Empty<FloorRouteEdge>())
                {
                    if (edge != null && edge.ConnectionKind == FloorRouteConnectionKind.PhysicalCorridor &&
                        !allowedCorridors.Contains(edge.CorridorDefinitionId))
                        issues.Add(DetachedCanonicalProductionSemanticIssue.CorridorDefinition);
                    if (edge != null && edge.Classification == RouteClassification.Optional &&
                        !OptionalBranchGeometry.IsPersistedBranchGeometryValid(floor, edge, catalog))
                        issues.Add(DetachedCanonicalProductionSemanticIssue.BranchGeometry);
                }
                if (!AuthoredOpeningsValid(floor, catalog))
                    issues.Add(DetachedCanonicalProductionSemanticIssue.FloorLayout);
                ValidateFixed(floor, floorDefinition, catalog, limits, issues);
                bool rebuilding = rebuildingFloors?.Contains(floor.FloorInstanceId) == true;
                var layoutIssues = layoutValidation.Issues.Where(issue =>
                    !StructuralRouteInsertionService.AllowedIncomplete(issue, floor, disconnectedRoomIds) &&
                    !(rebuilding && StructuralRouteRenovationService.AllowsDuringRebuild(issue.Reason))).ToArray();
                if (layoutIssues.Length != 0 && !ContainsOnlyIndividuallyClassifiedFixedIssues(
                        layoutIssues, floor.FixedStructures))
                    issues.Add(DetachedCanonicalProductionSemanticIssue.FloorLayout);
                ValidateAssignments(floor, roomByInstance, configured, limits, occupancy,
                    requirePositions, issues, nativeRoomPlacement);
            }
            return new DetachedCanonicalProductionSemanticValidationResult(issues);
        }

        private static bool AuthoredOpeningsValid(SavedSpatialFloor floor, SpatialContentCatalog catalog)
        {
            var edges = floor.Layout?.Edges;
            if (edges == null || !edges.Any(edge => edge?.AuthoredGeometry != null)) return true;
            var occupied = new HashSet<(string NodeId, TileCoordinate Local)>();
            foreach (var edge in edges.Where(edge => edge?.AuthoredGeometry != null))
            {
                if (!edge.AuthoredGeometry.TryResolve(floor, edge, catalog, out var source, out var destination, out _) ||
                    !occupied.Add((edge.SourceNodeId, source.Local)) ||
                    (destination.Id != null && !occupied.Add((edge.DestinationNodeId, destination.Local))))
                    return false;
            }

            // Legacy edges can coexist with authored edges in a current floor. They keep their
            // resolved openings and cannot share one with an authored link.
            foreach (var edge in edges.Where(edge => edge != null && edge.AuthoredGeometry == null))
            {
                if (edge.Classification == RouteClassification.Optional)
                {
                    if (!OptionalBranchGeometry.TryResolveSourceTile(floor, edge, catalog, out var sourceTile))
                        return false;
                    if (AuthoredRouteGeometry.Openings(floor, edge.SourceNodeId, catalog, inferred: true).Any(p =>
                        p.OpensToward(sourceTile) && occupied.Contains((edge.SourceNodeId, p.Local)))) return false;
                }
                else if (!StructuralRenovationService.TryResolveSavedConnection(floor, edge, catalog, out var from, out var to) ||
                    occupied.Contains((edge.SourceNodeId, from)) || occupied.Contains((edge.DestinationNodeId, to)))
                    return false;
            }
            return true;
        }

        private static bool ContainsOnlyIndividuallyClassifiedFixedIssues(
            FloorLayoutValidationIssue[] issues, IEnumerable<SavedFixedSpatialStructure> fixedStructures)
        {
            var instanceIds = new HashSet<string>((fixedStructures ??
                Enumerable.Empty<SavedFixedSpatialStructure>()).Where(value => value != null)
                .Select(value => value.FixedStructureInstanceId), StringComparer.Ordinal);
            return issues.All(issue => issue != null &&
                (issue.Reason == FloorLayoutValidationReason.StructureTileOutsideFloorBounds &&
                    issue.SubjectId != null && issue.SubjectId.StartsWith("fixed:", StringComparison.Ordinal) ||
                 issue.Reason == FloorLayoutValidationReason.InvalidRoomFootprint &&
                    instanceIds.Contains(issue.SubjectId)));
        }

        private static void ValidateFixed(SavedSpatialFloor floor, FloorSpatialConfiguration floorDefinition,
            SpatialContentCatalog catalog, CanonicalSpatialSaveWorkloadLimits limits,
            ICollection<DetachedCanonicalProductionSemanticIssue> issues)
        {
            SavedFixedSpatialStructure[] values = floor.FixedStructures ?? Array.Empty<SavedFixedSpatialStructure>();
            bool boundsValid = floorDefinition.Bounds != null && floorDefinition.Bounds.IsValid;
            foreach (SavedFixedSpatialStructure value in values)
            {
                FixedSpatialStructureDefinition[] matches = (catalog.FixedStructures ??
                    Array.Empty<FixedSpatialStructureDefinition>()).Where(item => item != null &&
                    item.StructureDefinitionId == value?.FixedStructureDefinitionId).ToArray();
                if (value == null || matches.Length != 1 || matches[0].Kind != value.Kind ||
                    value.FloorInstanceId != floor.FloorInstanceId ||
                    !(matches[0].AllowedOrientations ?? Array.Empty<CardinalOrientation>()).Contains(value.Orientation))
                { issues.Add(DetachedCanonicalProductionSemanticIssue.FixedStructure); continue; }
                if (!boundsValid || !TileFootprintResolver.TryResolveRectangle(matches[0].GrossFootprint,
                        value.Anchor, value.Orientation,
                        new SpatialValidationWorkloadLimits(limits.MaximumMaterializedTiles),
                        out ResolvedTileFootprint footprint) || footprint?.OccupiedTiles == null ||
                    footprint.OccupiedTiles.Any(tile => !floorDefinition.Bounds.Contains(tile)))
                    issues.Add(DetachedCanonicalProductionSemanticIssue.FixedStructure);
            }
            SavedFixedSpatialStructure[] entrances = values.Where(value => value != null &&
                value.Kind == FixedSpatialStructureKind.Entrance).ToArray();
            SavedFixedSpatialStructure[] completions = values.Where(value => value != null &&
                value.Kind == FixedSpatialStructureKind.CompletionTerminal).ToArray();
            if (values.Length != 2 || entrances.Length != 1 || completions.Length != 1 ||
                entrances[0].FixedStructureDefinitionId != floorDefinition.EntranceStructureDefinitionId ||
                completions[0].FixedStructureDefinitionId != floorDefinition.CompletionStructureDefinitionId)
                issues.Add(DetachedCanonicalProductionSemanticIssue.FixedStructure);
        }

        private static void ValidateAssignments(SavedSpatialFloor floor,
            IReadOnlyDictionary<string, RoomSpatialDefinition> rooms, HashSet<string> configured,
            CanonicalSpatialSaveWorkloadLimits limits,
            RoomContentSpatialOccupancySnapshot occupancy, bool requirePositions,
            ICollection<DetachedCanonicalProductionSemanticIssue> issues, bool nativeRoomPlacement)
        {
            RoomContentAssignment[] assignments = floor.RoomContents?.Assignments ?? Array.Empty<RoomContentAssignment>();
            var occupied = new Dictionary<TileCoordinate, List<RoomContentSpatialOccupancyRecord>>();
            var usableByRoom = new Dictionary<string, HashSet<TileCoordinate>>(StringComparer.Ordinal);
            long materialized = 0L;
            foreach (RoomContentAssignment value in assignments)
            {
                if (value == null || !MvpDungeonPlacementIds.TryGetCategoryForOption(value.OptionId, out string category))
                { issues.Add(DetachedCanonicalProductionSemanticIssue.AssignmentOption); continue; }
                if (category != value.CategoryId) issues.Add(DetachedCanonicalProductionSemanticIssue.AssignmentCategory);
                if (!configured.Contains(value.OptionId)) issues.Add(DetachedCanonicalProductionSemanticIssue.AssignmentOption);
                if (nativeRoomPlacement)
                {
                    if (!rooms.ContainsKey(value.RoomInstanceId)) issues.Add(DetachedCanonicalProductionSemanticIssue.AssignmentPosition);
                    continue;
                }
                if (!requirePositions) continue;
                if (!rooms.TryGetValue(value.RoomInstanceId, out RoomSpatialDefinition room) ||
                    !RoomContentSpatialOccupancyAuthority.TryResolve(occupancy, value.CategoryId,
                        value.OptionId, out RoomContentSpatialOccupancyRecord rule))
                { issues.Add(DetachedCanonicalProductionSemanticIssue.AssignmentOccupancy); continue; }
                RoomSpatialInstance roomInstance = (floor.Layout?.Rooms ?? Array.Empty<RoomSpatialInstance>())
                    .SingleOrDefault(item => item != null && item.RoomInstanceId == value.RoomInstanceId);
                if (roomInstance == null)
                { issues.Add(DetachedCanonicalProductionSemanticIssue.AssignmentPosition); continue; }
                if (!usableByRoom.TryGetValue(value.RoomInstanceId, out HashSet<TileCoordinate> usable))
                {
                    usable = new HashSet<TileCoordinate>(room.ResolveUsableTiles(roomInstance.Anchor,
                        roomInstance.Orientation, new SpatialValidationWorkloadLimits(
                            limits.MaximumMaterializedTiles)));
                    materialized += usable.Count;
                    usableByRoom.Add(value.RoomInstanceId, usable);
                }
                bool valid = usable.Count != 0;
                foreach (TileCoordinate offset in rule.OccupiedTileOffsets)
                {
                    long localX = (long)value.RoomLocalPosition.X + offset.X;
                    long localY = (long)value.RoomLocalPosition.Y + offset.Y;
                    if (localX < int.MinValue || localX > int.MaxValue ||
                        localY < int.MinValue || localY > int.MaxValue || ++materialized >
                        occupancy.MaximumValidationMaterializedTiles ||
                        !RoomLocalCoordinateTransform.TryToFloor(
                            new TileCoordinate((int)localX, (int)localY), room.GrossFootprint,
                            roomInstance.Anchor, roomInstance.Orientation, out TileCoordinate tile) ||
                        !usable.Contains(tile))
                    { valid = false; continue; }
                    if (!occupied.TryGetValue(tile, out List<RoomContentSpatialOccupancyRecord> existing))
                    { existing = new List<RoomContentSpatialOccupancyRecord>(); occupied.Add(tile, existing); }
                    if (existing.Any(other => !RoomContentSpatialOccupancyAuthority.CategoriesMayShare(
                            other, rule)))
                        issues.Add(DetachedCanonicalProductionSemanticIssue.AssignmentOverlap);
                    existing.Add(rule);
                }
                if (!valid) issues.Add(DetachedCanonicalProductionSemanticIssue.AssignmentPosition);
            }
            if (nativeRoomPlacement) return; // Native commands validate exact fine footprints and weighted capacity.
            foreach (KeyValuePair<string, RoomSpatialDefinition> room in rooms)
            {
                if (assignments.Count(value => value?.RoomInstanceId == room.Key && value.CategoryId ==
                        MvpDungeonPlacementIds.MonsterCategoryId) > room.Value.MonsterCapacity ||
                    assignments.Count(value => value?.RoomInstanceId == room.Key && value.CategoryId ==
                        MvpDungeonPlacementIds.TrapCategoryId) > room.Value.TrapCapacity ||
                    assignments.Count(value => value?.RoomInstanceId == room.Key && value.CategoryId ==
                        MvpDungeonPlacementIds.LootNodeCategoryId) > room.Value.LootCapacity)
                    issues.Add(DetachedCanonicalProductionSemanticIssue.RoomCapacity);
            }
        }

        private static DetachedCanonicalProductionSemanticValidationResult Result(
            DetachedCanonicalProductionSemanticIssue issue) =>
            new DetachedCanonicalProductionSemanticValidationResult(new[] { issue });
    }
}
