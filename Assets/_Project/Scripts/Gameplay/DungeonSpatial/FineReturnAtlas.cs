using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>Finite party knowledge of observed regions and authenticated openings.</summary>
    internal sealed class FineReturnAtlas
    {
        private readonly FineFloorGeometry floor;
        private readonly HashSet<string> regions = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<(TileCoordinate, TileCoordinate)> openings =
            new HashSet<(TileCoordinate, TileCoordinate)>();

        internal int Facts => regions.Count + openings.Count / 2;
        internal bool KnowsEntrance => floor.EntranceRegion != null && regions.Contains(floor.EntranceRegion);

        internal FineReturnAtlas(FineFloorGeometry floor, IEnumerable<FineMotion.ActorDefinition> roster)
        {
            this.floor = floor;
            foreach (var actor in roster.Where(actor => actor.Adventurer))
                Observe(new HashSet<FineCell>(actor.Mask.At(actor.Anchor)));
        }

        private FineReturnAtlas(FineReturnAtlas source)
        {
            floor = source.floor;
            regions.UnionWith(source.regions);
            openings.UnionWith(source.openings);
        }

        internal FineReturnAtlas ForkCanonical() => new FineReturnAtlas(this);

        internal bool SameAs(FineReturnAtlas other) =>
            regions.SetEquals(other.regions) && openings.SetEquals(other.openings);

        internal void WriteCanonicalProjection(System.IO.BinaryWriter writer)
        {
            writer.Write(regions.Count);
            foreach (string region in regions.OrderBy(x => x, StringComparer.Ordinal)) writer.Write(region);
            writer.Write(openings.Count);
            foreach (var edge in openings.OrderBy(x => x.Item1.X).ThenBy(x => x.Item1.Y)
                .ThenBy(x => x.Item2.X).ThenBy(x => x.Item2.Y))
            {
                writer.Write(edge.Item1.X); writer.Write(edge.Item1.Y);
                writer.Write(edge.Item2.X); writer.Write(edge.Item2.Y);
            }
        }

        internal static FineReturnAtlas ReadRoot(BinaryReader reader, FineFloorGeometry floor, int maximumRecords)
        {
            const string invalid = "fine.retreat.invalid_root";
            var result = new FineReturnAtlas(floor, Array.Empty<FineMotion.ActorDefinition>());
            int regions = Count();
            for (int index = 0; index < regions; index++)
            {
                string id = reader.ReadString();
                if (!floor.HasRegion(id) || !result.regions.Add(id)) throw new InvalidDataException(invalid);
            }
            int openings = Count();
            for (int index = 0; index < openings; index++)
            {
                var from = new TileCoordinate(reader.ReadInt32(), reader.ReadInt32());
                var to = new TileCoordinate(reader.ReadInt32(), reader.ReadInt32());
                if (!floor.TryRegionInterface(from, to, out string source, out string target) ||
                    !result.regions.Contains(source) || !result.regions.Contains(target) || !result.openings.Add((from, to)))
                    throw new InvalidDataException(invalid);
            }
            if (result.openings.Any(edge => !result.openings.Contains((edge.Item2, edge.Item1))))
                throw new InvalidDataException(invalid);
            return result;

            int Count()
            {
                int count = reader.ReadInt32();
                return count >= 0 && count <= maximumRecords ? count : throw new InvalidDataException(invalid);
            }
        }

        // The caller supplies legitimate observations. Floor geometry authenticates
        // the exact connection but never supplies undiscovered connections.
        internal void ObserveConnection(FineCell from, FineCell to)
        {
            if (floor.Region(from) == floor.Region(to) || !floor.OpenFace(from, to))
                throw new ArgumentException("fine.retreat.invalid_known_connection");
            regions.Add(floor.Region(from));
            regions.Add(floor.Region(to));
            AddOpening(from, to);
        }

        internal void Record(FineMotion.Arrival arrival)
        {
            if (!arrival.Adventurer) return;
            Observe(arrival.Turn == null
                ? FineTranslation.ExposedCells(arrival.BeforeMask, arrival.Before,
                    arrival.After.X - arrival.Before.X, arrival.After.Y - arrival.Before.Y)
                : new HashSet<FineCell>(arrival.Turn.Exposure.At(arrival.Before)));
        }

        internal bool Allows(FineCell anchor, FineMask mask, FineMotion.Request request, ISet<FineCell> swept)
        {
            var previous = mask.At(anchor).Select(floor.OptionalAt).Where(item => item.Branch != null)
                .OrderByDescending(item => item.Depth).FirstOrDefault();
            // Conservative turn clearance is validated by FineMotion. Only actual
            // body exposure may exercise knowledge or optional egress permissions.
            var exposure = request.Turn == null ? swept : new HashSet<FineCell>(request.Turn.Exposure.At(anchor));
            foreach (var cell in exposure)
            {
                var branch = floor.OptionalAt(cell);
                if (!regions.Contains(floor.Region(cell)) || branch.Depth > previous.Depth ||
                    (branch.Branch != null && branch.Branch != previous.Branch))
                    return false;
                if (!KnownNeighbor(cell, cell.Offset(1, 0), exposure) ||
                    !KnownNeighbor(cell, cell.Offset(0, 1), exposure))
                    return false;
            }
            return true;
        }

        private void Observe(ISet<FineCell> body)
        {
            foreach (var cell in body)
            {
                regions.Add(floor.Region(cell));
                var right = cell.Offset(1, 0);
                var up = cell.Offset(0, 1);
                if (Crosses(cell, right, body)) AddOpening(cell, right);
                if (Crosses(cell, up, body)) AddOpening(cell, up);
            }
        }

        private void AddOpening(FineCell a, FineCell b)
        {
            var from = FineProjection.StructuralTile(a);
            var to = FineProjection.StructuralTile(b);
            openings.Add((from, to));
            openings.Add((to, from));
        }

        private bool KnownNeighbor(FineCell a, FineCell b, ISet<FineCell> exposure) =>
            !Crosses(a, b, exposure) ||
            openings.Contains((FineProjection.StructuralTile(a), FineProjection.StructuralTile(b)));

        private bool Crosses(FineCell a, FineCell b, ISet<FineCell> cells) =>
            cells.Contains(b) && floor.Region(a) != floor.Region(b) && floor.OpenFace(a, b);
    }
}
