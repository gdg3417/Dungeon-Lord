using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>What the player wants: one more room, and only if they chose it, its place and its direction.</summary>
    internal sealed class AutomaticRoomRequest
    {
        internal string FloorInstanceId, RoomDefinitionId;
        /// <summary>The hallway that the room goes into. Null for a room at the end, before the exit.</summary>
        internal string BetweenEdgeId;
        internal TileCoordinate? Anchor;
        internal CardinalOrientation? Orientation;
    }

    /// <summary>The room, its hallways and the exit as ordinary building steps, or the reason why there is no place.</summary>
    internal sealed class AutomaticRoomPlan
    {
        internal DungeonDraftCommand[] Steps = Array.Empty<DungeonDraftCommand>();
        internal DetachedCanonicalSpatialSaveState Candidate;
        /// <summary>The building draft with these steps, for its price. It is not stored.</summary>
        internal TransactionalDungeonDraft Draft;
        internal string RoomInstanceId, Reason;
        internal TileCoordinate Anchor;
        internal CardinalOrientation Orientation;
        internal bool IsValid => Reason == null;
    }

    /// <summary>
    /// Adds a room without the player drawing anything: at the end or between two others. It only chooses. The rules, prices
    /// and hallways are those of <see cref="StructuralRouteRenovationService"/>, so everything it builds can be changed
    /// afterwards like something the player built. No screen is involved.
    /// </summary>
    internal static class AutomaticRoomPlacement
    {
        internal const string NoPlaceReason = "ui.dungeon.automatic.no_place";
        internal const string UnfinishedReason = "ui.dungeon.automatic.unfinished";

        // Places are tried in order of their hallway length. These limit the work of one tap, not what a player may build.
        private const int MaximumAttempts = 48;
        private const int MaximumClosedWays = 6;

        private sealed class Spot
        {
            internal TileCoordinate Anchor, ExitAnchor;
            internal CardinalOrientation Orientation, ExitOrientation;
            internal int Adjoining, Tiles;
        }

        internal static AutomaticRoomPlan Plan(DungeonDraftContext context, DetachedCanonicalSpatialSaveState baseline,
            DetachedCanonicalSpatialSaveState presented, AutomaticRoomRequest request, string[] waiting, string[] rebuilding,
            Func<DetachedCanonicalSpatialSaveState, bool> open)
        {
            if (request == null || !CanonicalEditFloorTarget.TryResolve(presented, request.FloorInstanceId, out var floor))
                return Fail(StructuralEditService.InvalidContextReason);
            var catalog = context.Production.Catalog;
            var configured = catalog.Floors.Single(value => value.FloorDefinitionId == floor.FloorDefinitionId);
            var room = catalog.Rooms.SingleOrDefault(value => value.RoomDefinitionId == request.RoomDefinitionId);
            if (room == null || !configured.AllowedRoomDefinitionIds.Contains(room.RoomDefinitionId)) return Fail(StructuralEditService.RoomNotAllowedReason);
            var exitNode = floor.Layout.Nodes.Single(node => node.Kind == FloorRouteNodeKind.Completion);
            var required = floor.Layout.Edges.Where(edge => edge.Classification == RouteClassification.Required).ToArray();
            var replaced = request.BetweenEdgeId == null ? required.SingleOrDefault(edge => edge.DestinationNodeId == exitNode.NodeId)
                : required.SingleOrDefault(edge => edge.EdgeId == request.BetweenEdgeId);
            if (request.BetweenEdgeId != null && replaced == null) return Fail(StructuralEditService.ConnectionUnavailableReason);
            // A floor without rooms starts at its entrance. Rooms that wait for a hallway have no end to build on.
            if (replaced == null && floor.Layout.Rooms.Length > 0) return Fail(UnfinishedReason);
            string from = replaced?.SourceNodeId ?? floor.Layout.Nodes.Single(node => node.Kind == FloorRouteNodeKind.Entrance).NodeId;
            string to = replaced?.DestinationNodeId ?? exitNode.NodeId;
            bool atEnd = request.BetweenEdgeId == null;

            var first = new List<StructuralRouteRenovation>();
            if (replaced != null)
            {
                // What was paid for the hallway is reused first, and the share of the current game comes back for the rest.
                bool paid = baseline.Floors.SelectMany(value => value.Layout.Edges).Any(edge => edge.EdgeId == replaced.EdgeId &&
                    edge.ConnectionKind == FloorRouteConnectionKind.PhysicalCorridor);
                first.Add(new StructuralRouteRenovation { Kind = paid ? StructuralRouteRenovationKind.Retire : StructuralRouteRenovationKind.Disconnect,
                    FloorInstanceId = floor.FloorInstanceId, TargetId = replaced.EdgeId });
            }
            var cleared = Apply(presented, first, out string reason);
            if (cleared == null) return Fail(reason);

            var fallback = (AutomaticRoomPlan)null;
            int attempts = 0, closed = 0;
            string refused = null;
            foreach (var spot in Spots(cleared.Floors.Single(value => value.FloorInstanceId == floor.FloorInstanceId)))
            {
                if (++attempts > MaximumAttempts) break;
                var plan = Try(spot);
                if (!plan.IsValid)
                {
                    refused ??= plan.Reason;
                    // Every other place needs at least as many tiles.
                    if (plan.Reason == StructuralEditService.CapacityReason) return plan;
                    continue;
                }
                if (open == null || !Finished(plan.Candidate) || open(plan.Candidate)) return plan;
                fallback ??= plan;
                if (++closed >= MaximumClosedWays) break;
            }
            // A way that contents block is refused later with its own text, as for every renovation.
            if (fallback != null) return fallback;
            // No room for the exit behind it: the exit stays where it is, and the room goes in front of it.
            if (atEnd && replaced != null)
            {
                var before = Plan(context, baseline, presented, new AutomaticRoomRequest { FloorInstanceId = request.FloorInstanceId,
                    RoomDefinitionId = request.RoomDefinitionId, BetweenEdgeId = replaced.EdgeId, Anchor = request.Anchor, Orientation = request.Orientation },
                    waiting, rebuilding, open);
                if (before.IsValid || !request.Anchor.HasValue) return before;
            }
            if (request.Anchor.HasValue)
            {
                var place = StructuralEditService.PreviewIndependentPlacement(cleared, new IndependentRoomPlacementRequest {
                    FloorInstanceId = floor.FloorInstanceId, RoomDefinitionId = room.RoomDefinitionId, Anchor = request.Anchor.Value,
                    Orientation = request.Orientation ?? room.AllowedOrientations.First() }, context, true);
                return Fail(place.ReasonCodes.FirstOrDefault() ?? refused ?? StructuralEditService.ConnectionUnavailableReason);
            }
            return Fail(NoPlaceReason);

            AutomaticRoomPlan Try(Spot spot)
            {
                var steps = new List<object>(first);
                var state = cleared;
                if (atEnd)
                {
                    var exit = floor.FixedStructures.Single(value => value.Kind == FixedSpatialStructureKind.CompletionTerminal);
                    if (!exit.Anchor.Equals(spot.ExitAnchor) || exit.Orientation != spot.ExitOrientation)
                    {
                        var move = new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.MoveStructure, FloorInstanceId = floor.FloorInstanceId,
                            TargetId = exit.FixedStructureInstanceId, Anchor = spot.ExitAnchor, Orientation = spot.ExitOrientation };
                        state = Apply(state, new[] { move }, out string failure);
                        if (state == null) return Fail(failure);
                        steps.Add(move);
                    }
                }
                var place = new IndependentRoomPlacementRequest { FloorInstanceId = floor.FloorInstanceId, RoomDefinitionId = room.RoomDefinitionId,
                    Anchor = spot.Anchor, Orientation = spot.Orientation };
                var placed = StructuralEditService.PreviewIndependentPlacement(state, place, context, true);
                if (!placed.IsValid) return Fail(placed.ReasonCodes.First());
                steps.Add(place);
                state = placed.DetachedCandidate;
                string node = state.Floors.Single(value => value.FloorInstanceId == floor.FloorInstanceId).Layout.Nodes
                    .Single(value => value.RoomInstanceId == placed.TargetRoomInstanceId).NodeId;
                foreach (var (source, destination) in new[] { (from, node), (node, to) })
                {
                    var link = new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Connect, FloorInstanceId = floor.FloorInstanceId,
                        SourceNodeId = source, DestinationNodeId = destination };
                    string failure = null;
                    var now = state;
                    var geometry = StructuralRouteInsertionService.SuggestConnection(context,
                        now.Floors.Single(value => value.FloorInstanceId == floor.FloorInstanceId), source, destination, null, path =>
                        {
                            var attempt = Preview(now, new StructuralRouteRenovation { Kind = link.Kind, FloorInstanceId = link.FloorInstanceId,
                                SourceNodeId = source, DestinationNodeId = destination, Connections = new[] { path } });
                            if (!attempt.IsValid) failure ??= attempt.Reason;
                            return (attempt.IsValid, null);
                        });
                    if (geometry == null) return Fail(failure ?? StructuralEditService.ConnectionUnavailableReason);
                    link.Connections = new[] { geometry };
                    state = Apply(state, new[] { link }, out failure);
                    if (state == null) return Fail(failure);
                    steps.Add(link);
                }
                long sequence = 0;
                return new AutomaticRoomPlan { Candidate = state, RoomInstanceId = placed.TargetRoomInstanceId, Anchor = spot.Anchor,
                    Orientation = spot.Orientation, Steps = steps.Select(step => step is IndependentRoomPlacementRequest wanted
                        ? new DungeonDraftCommand { Sequence = ++sequence, Kind = DungeonDraftCommandKind.IndependentRoomPlacement, IndependentRoomPlacements = new[] {
                            new DungeonDraftIndependentRoomPlacement { Request = wanted, ExpectedRoomInstanceId = placed.TargetRoomInstanceId } } }
                        : new DungeonDraftCommand { Sequence = ++sequence, Kind = DungeonDraftCommandKind.RouteRenovation,
                            RouteRenovations = new[] { (StructuralRouteRenovation)step } }).ToArray() };
            }

            // The way can only be judged when every room of the floor has its hallways.
            bool Finished(DetachedCanonicalSpatialSaveState state)
            {
                var layout = state.Floors.Single(value => value.FloorInstanceId == floor.FloorInstanceId).Layout;
                return layout.Nodes.Where(node => node.Kind != FloorRouteNodeKind.DeadEnd).All(node =>
                    (node.Kind == FloorRouteNodeKind.Completion || layout.Edges.Any(edge => edge.Classification == RouteClassification.Required && edge.SourceNodeId == node.NodeId)) &&
                    (node.Kind == FloorRouteNodeKind.Entrance || layout.Edges.Any(edge => edge.Classification == RouteClassification.Required && edge.DestinationNodeId == node.NodeId)));
            }

            StructuralRouteRenovationPreview Preview(DetachedCanonicalSpatialSaveState state, StructuralRouteRenovation step)
            {
                var layouts = state.Floors.Select(value => value.Layout).ToArray();
                // Rooms that this draft placed and nothing connects yet.
                var lonely = layouts.SelectMany(layout => layout.Nodes.Where(node => node.Kind == FloorRouteNodeKind.Room &&
                        !layout.Edges.Any(edge => edge.SourceNodeId == node.NodeId || edge.DestinationNodeId == node.NodeId))
                    .Select(node => node.RoomInstanceId)).Where(id => waiting.Contains(id) ||
                        !presented.Floors.Any(value => value.Layout.Rooms.Any(old => old.RoomInstanceId == id))).ToArray();
                return StructuralRouteRenovationService.Preview(context, baseline, state, step, lonely, rebuilding, nativeLayout: true);
            }

            DetachedCanonicalSpatialSaveState Apply(DetachedCanonicalSpatialSaveState state, IEnumerable<StructuralRouteRenovation> steps, out string failure)
            {
                failure = null;
                foreach (var step in steps)
                {
                    var preview = Preview(state, step);
                    if (!preview.IsValid) { failure = preview.Reason; return null; }
                    step.ExpectedConnectionId = preview.ConnectionId;
                    state = preview.Candidate;
                }
                return state;
            }

            // Every place where the room fits, the shortest hallways first. A room that would touch its neighbour directly comes
            // after those with a hallway, because the player can only change, extend or guard what is there.
            IEnumerable<Spot> Spots(SavedSpatialFloor now)
            {
                var limits = new SpatialValidationWorkloadLimits(context.SpatialLimits.Spatial.MaximumMaterializedTiles);
                var corridor = catalog.Corridors.Single(value => value.CorridorDefinitionId == OptionalBranchStructuralEditService.CorridorDefinitionId);
                var exit = now.FixedStructures.Single(value => value.Kind == FixedSpatialStructureKind.CompletionTerminal);
                var exitDefinition = catalog.FixedStructures.Single(value => value.StructureDefinitionId == exit.FixedStructureDefinitionId);
                var exitPoint = exitDefinition.ConnectionPoints.Single();
                if (!StructuralRouteInsertionService.TryOccupiedTiles(now, catalog, limits, null, null, out var occupied)) yield break;
                if (atEnd && TileFootprintResolver.TryResolveRectangle(exitDefinition.GrossFootprint, exit.Anchor, exit.Orientation, limits, out var old))
                    occupied.ExceptWith(old.OccupiedTiles);
                var starts = AuthoredRouteGeometry.Openings(now, from, catalog);
                var ends = atEnd ? Array.Empty<RouteOpening>() : AuthoredRouteGeometry.Openings(now, to, catalog);
                var bounds = configured.Bounds;
                var found = new List<Spot>();
                foreach (var orientation in room.AllowedOrientations.Where(value => (request.Orientation ?? value) == value))
                for (int x = bounds.Minimum.X; x < bounds.Minimum.X + bounds.Width; x++)
                for (int y = bounds.Minimum.Y; y < bounds.Minimum.Y + bounds.Height; y++)
                {
                    var anchor = new TileCoordinate(x, y);
                    if (request.Anchor.HasValue && !request.Anchor.Value.Equals(anchor)) continue;
                    if (!room.TryResolveGrossTiles(anchor, orientation, limits, out var footprint)) yield break;
                    if (footprint.OccupiedTiles.Any(tile => !bounds.Contains(tile) || occupied.Contains(tile))) continue;
                    var blocked = new HashSet<TileCoordinate>(occupied);
                    blocked.UnionWith(footprint.OccupiedTiles);
                    var doors = room.ConnectionPoints.Select(point => new RouteOpening(point.ConnectionPointId, point.Offset,
                        StructuralEditService.World(point.Offset, anchor, orientation, room.GrossFootprint),
                        StructuralEditService.Rotate(point.Facing, orientation), point.SocketTypeId)).ToArray();
                    if (!atEnd)
                    {
                        int before = Length(starts, doors, blocked), after = Length(doors, ends, blocked);
                        if (before < 0 || after < 0) continue;
                        found.Add(new Spot { Anchor = anchor, Orientation = orientation, Tiles = before + after,
                            Adjoining = (before == 0 ? 1 : 0) + (after == 0 ? 1 : 0) });
                        continue;
                    }
                    foreach (var point in room.InferredConnectionPoints.OrderBy(value => value.ConnectionPointId, StringComparer.Ordinal))
                    {
                        if (!StructuralEditService.Compatible(point.SocketTypeId, exitPoint.SocketTypeId, catalog) ||
                            !StructuralEditService.TryTerminalBehind(point, anchor, orientation, room, exitDefinition, exitPoint, out var exitAnchor, out var turned) ||
                            !TileFootprintResolver.TryResolveRectangle(exitDefinition.GrossFootprint, exitAnchor, turned, limits, out var tiles) ||
                            tiles.OccupiedTiles.Any(tile => !bounds.Contains(tile) || blocked.Contains(tile))) continue;
                        var full = new HashSet<TileCoordinate>(blocked);
                        full.UnionWith(tiles.OccupiedTiles);
                        int before = Length(starts, doors, full);
                        if (before < 0) continue;
                        found.Add(new Spot { Anchor = anchor, Orientation = orientation, ExitAnchor = exitAnchor, ExitOrientation = turned,
                            Tiles = before, Adjoining = before == 0 ? 1 : 0 });
                    }
                }
                foreach (var spot in found.OrderBy(value => value.Adjoining).ThenBy(value => value.Tiles).ThenBy(value => value.Anchor.Y)
                    .ThenBy(value => value.Anchor.X).ThenBy(value => value.Orientation)) yield return spot;

                // The least tiles that a hallway between two of these doorways can have, or -1.
                int Length(RouteOpening[] sources, RouteOpening[] destinations, HashSet<TileCoordinate> taken)
                {
                    int best = -1;
                    foreach (var source in sources)
                    {
                        var start = StructuralEditService.Step(source.World, source.Facing);
                        bool startFree = bounds.Contains(start) && !taken.Contains(start);
                        foreach (var destination in destinations)
                        {
                            if (source.OpensToward(destination.World) && destination.OpensToward(source.World)) return 0;
                            if (!startFree) continue;
                            var end = StructuralEditService.Step(destination.World, destination.Facing);
                            if (!bounds.Contains(end) || taken.Contains(end)) continue;
                            int tiles = Math.Abs(start.X - end.X) + Math.Abs(start.Y - end.Y) + 1;
                            if (tiles >= corridor.MinimumLength && tiles <= corridor.MaximumLength && (best < 0 || tiles < best)) best = tiles;
                        }
                    }
                    return best;
                }
            }
        }

        private static AutomaticRoomPlan Fail(string reason) => new AutomaticRoomPlan { Reason = reason };
    }

    public sealed partial class TransactionalDungeonDraft
    {
        /// <summary>The steps that add a room to this draft automatically. The draft itself is not changed.</summary>
        internal AutomaticRoomPlan PlanRoom(AutomaticRoomRequest request, Func<DetachedCanonicalSpatialSaveState, bool> open = null)
        {
            if (IsClosed || !context.Native) return new AutomaticRoomPlan { Reason = StructuralEditService.InvalidContextReason };
            var plan = AutomaticRoomPlacement.Plan(context, baseline, presented, request, DisconnectedRoomIds, RebuildingFloors, open);
            if (!plan.IsValid) return plan;
            if (commands.Count + plan.Steps.Length > context.Limits.Raw.MaximumArrayElements)
                return new AutomaticRoomPlan { Reason = LimitReason };
            // The rules that read a draft from disk have the last word.
            try { plan.Draft = Replay(commands.Concat(plan.Steps), baseline, context); }
            catch (InvalidDataException error) { return new AutomaticRoomPlan { Reason = error.Message }; }
            return plan;
        }
    }
}
