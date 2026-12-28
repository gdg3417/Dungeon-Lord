using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>Compiles only validated authored route interfaces. Legacy inferred routes have no fine interpretation.</summary>
    internal sealed class FineFloorProjection
    {
        private sealed class Route
        {
            internal TileCoordinate[] Path;
            internal int Segments;
            internal bool IsCap;
            internal string Lineage;
        }

        internal readonly struct PassageAddress
        {
            internal readonly string EdgeId;
            internal readonly string Lineage;
            internal readonly int Segment;
            internal readonly FineCell Offset;
            internal PassageAddress(string edgeId, string lineage, int segment, FineCell offset)
            {
                EdgeId = edgeId;
                Lineage = lineage;
                Segment = segment;
                Offset = offset;
            }
        }

        private readonly Dictionary<string, Route> routes;
        internal FineFloorGeometry Geometry { get; }

        internal FineFloorProjection(SavedSpatialFloor floor, SpatialContentCatalog catalog,
            SpatialValidationWorkloadLimits structuralLimits, IEnumerable<FineCell> blocked)
        {
            var floorDefinition = catalog.Floors.Single(item => item.FloorDefinitionId == floor.FloorDefinitionId);
            if (!FloorLayoutValidator.Validate(floor.Layout, floorDefinition, catalog.Rooms, catalog.Corridors,
                    structuralLimits, floor.FixedStructures, catalog.FixedStructures).IsValid)
                throw new ArgumentException("fine.floor.invalid_structure");

            var regions = new Dictionary<TileCoordinate, string>();
            foreach (var room in floor.Layout.Rooms)
            {
                var definition = catalog.Rooms.Single(item => item.RoomDefinitionId == room.RoomDefinitionId);
                AddRectangle(regions, "room:" + room.RoomInstanceId, definition.GrossFootprint,
                    room.Anchor, room.Orientation, structuralLimits);
            }
            foreach (var fixedStructure in floor.FixedStructures)
            {
                var definition = catalog.FixedStructures.Single(item =>
                    item.StructureDefinitionId == fixedStructure.FixedStructureDefinitionId);
                AddRectangle(regions, "fixed:" + fixedStructure.FixedStructureInstanceId, definition.GrossFootprint,
                    fixedStructure.Anchor, fixedStructure.Orientation, structuralLimits);
            }

            routes = new Dictionary<string, Route>(StringComparer.Ordinal);
            var faces = new List<(TileCoordinate, TileCoordinate)>();
            var optional = new Dictionary<TileCoordinate, (string Branch, int Depth)>();
            if (!RequiredFloorTraversal.TryResolve(floor.Layout, out _))
                throw new ArgumentException("fine.floor.invalid_required_route");
            foreach (var edge in floor.Layout.Edges)
            {
                if (edge.AuthoredGeometry == null || !edge.AuthoredGeometry.TryResolve(floor, edge, catalog,
                        out var source, out var destination, out var path))
                    throw new ArgumentException("fine.floor.unauthenticated_route");
                var passage = edge.AuthoredGeometry.Passage;
                for (int i = 0; i < passage.Length; i++)
                {
                    // Each segment has its own region. Geometric proximity never opens a segment face.
                    regions.Add(passage[i], "edge:" + edge.EdgeId + ":" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    if (edge.Classification == RouteClassification.Optional)
                        optional.Add(passage[i], (edge.OptionalBranchId, i + 1));
                }
                bool cap = floor.Layout.Nodes.Single(node => node.NodeId == edge.DestinationNodeId).Kind == FloorRouteNodeKind.DeadEnd;
                string lineage = Lineage(floor.FloorInstanceId, edge, path, source, destination, cap);
                routes.Add(edge.EdgeId, new Route { Path = path, Segments = passage.Length, IsCap = cap, Lineage = lineage });
                for (int i = 1; i < path.Length; i++) faces.Add((path[i - 1], path[i]));
            }
            var entrance = floor.FixedStructures.SingleOrDefault(item => item.Kind == FixedSpatialStructureKind.Entrance);
            Geometry = new FineFloorGeometry(regions, faces, blocked,
                entrance == null ? null : "fixed:" + entrance.FixedStructureInstanceId, optional,
                floor.Layout.Rooms.Select(room => "room:" + room.RoomInstanceId));
        }

        internal FineCell ToPassageCell(string edgeId, int segment, FineCell segmentLocal)
            => Resolve(AtPassage(edgeId, segment, segmentLocal));

        internal PassageAddress AtPassage(string edgeId, int segment, FineCell offset)
        {
            if (!routes.TryGetValue(edgeId, out var route) || segment < 0 || segment >= route.Segments)
                throw new ArgumentException("fine.passage.invalid_address");
            FineProjection.PassageCell(route.Path[segment], route.Path[segment + 1], offset);
            return new PassageAddress(edgeId, route.Lineage, segment, offset);
        }

        internal bool TryPassageAddress(string edgeId, FineCell point, out PassageAddress address)
        {
            address = default;
            if (edgeId == null || !routes.TryGetValue(edgeId, out var route)) return false;
            TileCoordinate tile = FineProjection.StructuralTile(point);
            int index = Array.IndexOf(route.Path, tile, 1, route.Segments);
            if (index < 1 || !AuthoredRouteGeometry.TryFacing(route.Path[index - 1], tile, out var facing)) return false;
            int scale = FineProjection.Scale;
            var local = FineProjection.FromFloor(point, scale, scale, tile, facing);
            address = new PassageAddress(edgeId, route.Lineage, index - 1, local);
            return true;
        }

        internal bool IsTerminal(PassageAddress address)
        {
            var route = Authenticate(address);
            return route.IsCap && address.Segment == route.Segments - 1;
        }

        internal TileCoordinate SegmentTile(PassageAddress address) =>
            Authenticate(address).Path[address.Segment + 1];

        internal FineCell Resolve(PassageAddress address)
        {
            var route = Authenticate(address);
            return FineProjection.PassageCell(route.Path[address.Segment], route.Path[address.Segment + 1], address.Offset);
        }

        // Each fixture mask is already oriented in its incoming segment frame.
        // The existing claimed trap permission remains the independent edge quota.
        internal bool ValidateCorridorFixtures(string edgeId, CorridorTrapPermission trapPermission,
            IEnumerable<(PassageAddress Address, FineCategory Category, FineMask Mask)> fixtures)
        {
            if (!routes.TryGetValue(edgeId, out var route)) return false;
            int traps = 0, loot = 0;
            var occupied = new HashSet<FineCell>();
            foreach (var item in fixtures)
            {
                var address = item.Address;
                if (address.EdgeId != edgeId || address.Lineage != route.Lineage ||
                    address.Segment < 0 || address.Segment >= route.Segments || item.Mask == null) return false;
                if (item.Category == FineCategory.Trap)
                {
                    if (++traps > trapPermission.Capacity(route.Segments)) return false;
                }
                else if (item.Category == FineCategory.Loot)
                {
                    if (!IsTerminal(address) || ++loot > 1) return false;
                }
                else return false;

                foreach (var point in item.Mask.At(address.Offset))
                {
                    if (point.X < 0 || point.Y < 0 || point.X >= FineProjection.Scale || point.Y >= FineProjection.Scale)
                        return false;
                    var cell = FineProjection.PassageCell(route.Path[address.Segment], route.Path[address.Segment + 1], point);
                    if (!Geometry.Walkable(cell) || !occupied.Add(cell)) return false;
                }
            }
            return true;
        }

        private Route Authenticate(PassageAddress address)
        {
            if (address.EdgeId == null || !routes.TryGetValue(address.EdgeId, out var route) ||
                address.Lineage != route.Lineage || address.Segment < 0 || address.Segment >= route.Segments)
                throw new ArgumentException("fine.passage.stale_address");
            return route;
        }

        /// <summary>What a place in a hallway is bound to. Null when the hallway has no exact way of its own.</summary>
        internal static string LineageOf(SavedSpatialFloor floor, FloorRouteEdge edge, SpatialContentCatalog catalog) =>
            edge?.AuthoredGeometry == null || !edge.AuthoredGeometry.TryResolve(floor, edge, catalog, out var source, out var destination, out var path)
                ? null : Lineage(floor.FloorInstanceId, edge, path, source, destination,
                    floor.Layout.Nodes.Single(node => node.NodeId == edge.DestinationNodeId).Kind == FloorRouteNodeKind.DeadEnd);

        private static string Lineage(string floorId, FloorRouteEdge edge, TileCoordinate[] path,
            RouteOpening source, RouteOpening destination, bool cap)
        {
            // Binary string framing avoids delimiter aliases and uses invariant coordinates.
            using (var bytes = new System.IO.MemoryStream())
            {
                using (var writer = new System.IO.BinaryWriter(bytes, Encoding.UTF8, true))
                {
                    foreach (var value in new[] { floorId, edge.EdgeId, edge.SourceNodeId, edge.DestinationNodeId,
                                 edge.OptionalBranchId, edge.CorridorDefinitionId, source.Id, source.SocketTypeId,
                                 destination.Id, destination.SocketTypeId })
                    {
                        writer.Write(value != null);
                        if (value != null) writer.Write(value);
                    }
                    writer.Write((int)edge.Classification);
                    writer.Write((int)edge.ConnectionKind);
                    writer.Write((int)source.Facing);
                    writer.Write((int)destination.Facing);
                    writer.Write(cap);
                    writer.Write(path.Length);
                    foreach (var tile in path)
                    {
                        writer.Write(tile.X);
                        writer.Write(tile.Y);
                    }
                }
                return SpatialContractSha256.Compute(bytes.ToArray());
            }
        }

        private static void AddRectangle(Dictionary<TileCoordinate, string> regions, string id,
            RectangularFootprintDefinition footprint, TileCoordinate anchor, CardinalOrientation orientation,
            SpatialValidationWorkloadLimits limits)
        {
            if (!TileFootprintResolver.TryResolveRectangle(footprint, anchor, orientation, limits, out var resolved))
                throw new ArgumentException("fine.floor.invalid_structure");
            foreach (var cell in resolved.OccupiedTiles) regions.Add(cell, id);
        }
    }
}
