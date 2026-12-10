using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>Compiles only validated authored route interfaces. Legacy inferred routes have no fine interpretation.</summary>
    internal sealed class FineFloorProjection
    {
        private readonly Dictionary<string, TileCoordinate[]> routes;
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

            routes = new Dictionary<string, TileCoordinate[]>(StringComparer.Ordinal);
            var faces = new List<(TileCoordinate, TileCoordinate)>();
            foreach (var edge in floor.Layout.Edges)
            {
                if (edge.AuthoredGeometry == null || !edge.AuthoredGeometry.TryResolve(floor, edge, catalog,
                        out _, out _, out var path))
                    throw new ArgumentException("fine.floor.unauthenticated_route");
                var passage = edge.AuthoredGeometry.Passage;
                for (int i = 0; i < passage.Length; i++)
                {
                    // Each segment has its own region. Geometric proximity never opens a segment face.
                    regions.Add(passage[i], "edge:" + edge.EdgeId + ":" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                var addresses = new TileCoordinate[passage.Length + 1];
                Array.Copy(path, addresses, addresses.Length);
                routes.Add(edge.EdgeId, addresses);
                for (int i = 1; i < path.Length; i++) faces.Add((path[i - 1], path[i]));
            }
            Geometry = new FineFloorGeometry(regions, faces, blocked);
        }

        internal FineCell ToPassageCell(string edgeId, int segment, FineCell segmentLocal)
        {
            if (!routes.TryGetValue(edgeId, out var route) || segment < 0 || segment >= route.Length - 1)
                throw new ArgumentException("fine.passage.invalid_address");
            return FineProjection.PassageCell(route[segment], route[segment + 1], segmentLocal);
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
