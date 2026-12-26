using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>
    /// What one action of the player means as changes of a native draft: a tap, a drag or any other input leads here. No screen
    /// is involved, and nothing is changed. The running dungeon decides whether the result is allowed.
    /// </summary>
    internal static class FineDraftActions
    {
        /// <summary>The exact place under a point of the floor, in this room or in this hallway. Null when it is outside.</summary>
        internal static FineDraftLocation Locate(SavedSpatialFloor floor, SpatialContentCatalog catalog, SpatialValidationWorkloadLimits limits,
            string roomId, string edgeId, FineCell cell, int quarterTurns)
        {
            if (edgeId != null)
            {
                var projection = new FineFloorProjection(floor, catalog, limits, Array.Empty<FineCell>());
                return projection.TryPassageAddress(edgeId, cell, out var address) ? new FineDraftLocation { EdgeId = address.EdgeId,
                    EdgeLineage = address.Lineage, Segment = address.Segment, X = address.Offset.X, Y = address.Offset.Y, QuarterTurns = quarterTurns } : null;
            }
            var room = floor.Layout.Rooms.SingleOrDefault(item => item.RoomInstanceId == roomId);
            if (room == null) return null;
            var bounds = catalog.Rooms.Single(item => item.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint;
            var local = FineProjection.FromFloor(cell, bounds.Width * FineProjection.Scale, bounds.Height * FineProjection.Scale,
                room.Anchor, room.Orientation);
            return new FineDraftLocation { RoomInstanceId = roomId, Segment = -1, X = local.X, Y = local.Y, QuarterTurns = quarterTurns };
        }

        /// <summary>How wide and high something is in the frame of its room or hallway, which may be turned on the floor.</summary>
        internal static (int Width, int Height) SizeInFrame(SavedSpatialFloor floor, SpatialContentCatalog catalog, SpatialValidationWorkloadLimits limits,
            FineNativeRoomContent.Placement item, IReadOnlyList<FineCell> cells)
        {
            var low = new FineCell(cells.Min(cell => cell.X), cells.Min(cell => cell.Y));
            var high = new FineCell(cells.Max(cell => cell.X), cells.Max(cell => cell.Y));
            string room = string.IsNullOrEmpty(item.RoomInstanceId) ? null : item.RoomInstanceId;
            var from = Locate(floor, catalog, limits, room, room == null ? item.EdgeId : null, low, 0);
            var to = Locate(floor, catalog, limits, room, room == null ? item.EdgeId : null, high, 0);
            return from == null || to == null ? (high.X - low.X + 1, high.Y - low.Y + 1) : (Math.Abs(from.X - to.X) + 1, Math.Abs(from.Y - to.Y) + 1);
        }

        /// <summary>
        /// The place of something that is held over the floor with its lowest corner at a cell. It is moved inside the room, or
        /// inside the tile of the hallway, so that a finger does not have to be exact. Null when it does not fit there at all.
        /// </summary>
        internal static FineDraftLocation LocateBox(SavedSpatialFloor floor, SpatialContentCatalog catalog, SpatialValidationWorkloadLimits limits,
            string roomId, string edgeId, FineCell corner, TileCoordinate middle, (int Width, int Height) size, int quarterTurns,
            out IReadOnlyList<FineCell> cells)
        {
            cells = null;
            int left = middle.X * FineProjection.Scale, bottom = middle.Y * FineProjection.Scale, across = FineProjection.Scale, up = FineProjection.Scale;
            if (roomId != null)
            {
                var room = floor.Layout.Rooms.SingleOrDefault(item => item.RoomInstanceId == roomId);
                if (room == null) return null;
                var bounds = catalog.Rooms.Single(item => item.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint;
                bool turned = (int)room.Orientation % 2 == 1;
                left = room.Anchor.X * FineProjection.Scale; bottom = room.Anchor.Y * FineProjection.Scale;
                across = (turned ? bounds.Height : bounds.Width) * FineProjection.Scale; up = (turned ? bounds.Width : bounds.Height) * FineProjection.Scale;
            }
            FineDraftLocation At(int x, int y) => Locate(floor, catalog, limits, roomId, edgeId, new FineCell(x, y), quarterTurns);
            var origin = At(left, bottom);
            var beside = At(left + 1, bottom);
            if (origin == null || beside == null) return null;
            bool swapped = origin.X == beside.X;
            int width = swapped ? size.Height : size.Width, height = swapped ? size.Width : size.Height;
            if (width > across || height > up) return null;
            int lowX = Math.Min(Math.Max(corner.X, left), left + across - width), lowY = Math.Min(Math.Max(corner.Y, bottom), bottom + up - height);
            var place = At(lowX, lowY);
            var opposite = At(lowX + width - 1, lowY + height - 1);
            place.X = Math.Min(place.X, opposite.X); place.Y = Math.Min(place.Y, opposite.Y);
            cells = Enumerable.Range(0, width * height).Select(index => new FineCell(lowX + index % width, lowY + index / width)).ToArray();
            return place;
        }

        /// <summary>Moves something the player owns, in one change: in its room or hallway, to another one of the floor, to another
        /// floor, or out of storage. Null when it already stands there.</summary>
        internal static FineRoomContentIntent Move(FineNativeRoomContent.Placement item, string floorId, FineDraftLocation destination, string removalIdentity)
        {
            var arrival = new[] { new FineRoomRedeployment { AssignmentId = item.AssignmentId, Location = destination } };
            if (item.InCustody) return new FineRoomCustodyIntent { Redeployments = arrival };
            if (item.FloorInstanceId != floorId)
                return new FineRoomRosterIntent { RemovalIdentity = removalIdentity, Transfers = new[] { new FineRoomTransfer {
                    AssignmentId = item.AssignmentId, SourceFloorInstanceId = item.FloorInstanceId, Location = destination } } };
            if (item.Matches(destination)) return null;
            if (Same(item.RoomInstanceId, destination.RoomInstanceId) && Same(item.EdgeId, destination.EdgeId))
                return new FineRoomContentIntent { Moves = new[] { new FineDraftReposition { FloorInstanceId = floorId, AssignmentId = item.AssignmentId,
                    Source = new FineDraftLocation { RoomInstanceId = item.RoomInstanceId, EdgeId = item.EdgeId, EdgeLineage = item.EdgeLineage,
                        Segment = item.Segment ?? -1, X = item.Local.X, Y = item.Local.Y, QuarterTurns = (int)item.Orientation },
                    Destination = destination } } };
            return new FineRoomCustodyIntent { RemovalIdentity = removalIdentity, Returns = new[] { item.AssignmentId }, Redeployments = arrival };
        }

        /// <summary>The building step that takes something out of a changed hallway, so that it can stand elsewhere at once.</summary>
        internal static DungeonDraftCommand Release(string floorId, string assignmentId) => new DungeonDraftCommand {
            Sequence = 1, Kind = DungeonDraftCommandKind.RouteRenovation, RouteRenovations = new[] { new StructuralRouteRenovation {
                Kind = StructuralRouteRenovationKind.ReturnCorridorContent, FloorInstanceId = floorId, TargetId = assignmentId } } };

        private static bool Same(string left, string right) => (left ?? string.Empty) == (right ?? string.Empty);

        /// <summary>The changes that belong to the one before them, so that one step back takes the whole action back. The draft on
        /// disk holds only the changes, and this finds the actions in it again after the editor or the game was closed.</summary>
        internal static IEnumerable<int> Joined(IReadOnlyList<DungeonDraftCommand> changes)
        {
            for (int index = 0; index < changes.Count; index++)
            {
                var step = Renovation(changes[index]);
                if (step?.Kind == StructuralRouteRenovationKind.ReturnCorridorContent && index + 1 < changes.Count &&
                    changes[index + 1].FineRoomContent is FineRoomCustodyIntent back && back.Redeployments.Length == 1 &&
                    back.Returns.Length == 0 && back.Redeployments[0].AssignmentId == step.TargetId)
                { yield return ++index; continue; }
                int count = AutomaticRoom(changes, index);
                for (int next = 1; next < count; next++) yield return index + next;
                if (count > 0) index += count - 1;
            }
        }

        // The number of changes from here on that add one room automatically, or zero.
        private static int AutomaticRoom(IReadOnlyList<DungeonDraftCommand> changes, int start)
        {
            int at = start;
            var step = Renovation(changes[at]);
            if (step?.Kind == StructuralRouteRenovationKind.Retire || step?.Kind == StructuralRouteRenovationKind.Disconnect)
                step = ++at < changes.Count ? Renovation(changes[at]) : null;
            if (step?.Kind == StructuralRouteRenovationKind.MoveStructure) at++;
            if (at == start || at + 2 >= changes.Count || changes[at].FineBuilding?.Placements.Length != 1) return 0;
            var arrive = Renovation(changes[at + 1]);
            var leave = Renovation(changes[at + 2]);
            return arrive?.Kind == StructuralRouteRenovationKind.Connect && leave?.Kind == StructuralRouteRenovationKind.Connect &&
                arrive.DestinationNodeId == leave.SourceNodeId ? at + 3 - start : 0;
        }

        private static StructuralRouteRenovation Renovation(DungeonDraftCommand change) =>
            change.FineBuilding?.Renovations.Length == 1 ? change.FineBuilding.Renovations[0] : null;
    }
}
