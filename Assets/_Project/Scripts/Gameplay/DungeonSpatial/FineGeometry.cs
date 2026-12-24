using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal readonly struct FineCell : IEquatable<FineCell>, IComparable<FineCell>
    {
        internal readonly int X;
        internal readonly int Y;

        internal FineCell(int x, int y) { X = x; Y = y; }

        public int CompareTo(FineCell other) => X == other.X ? Y.CompareTo(other.Y) : X.CompareTo(other.X);
        public bool Equals(FineCell other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is FineCell other && Equals(other);
        public override int GetHashCode() => unchecked(X * 397 ^ Y);
        internal FineCell Offset(int x, int y) => new FineCell(checked(X + x), checked(Y + y));
    }

    internal static class FineProjection
    {
        internal const int Scale = 5;

        internal static FineCell Origin(TileCoordinate tile) =>
            new FineCell(checked(tile.X * Scale), checked(tile.Y * Scale));

        internal static TileCoordinate StructuralTile(FineCell fine) =>
            new TileCoordinate(FloorDivide(fine.X), FloorDivide(fine.Y));

        private static int FloorDivide(int value) =>
            value / Scale - (value % Scale < 0 ? 1 : 0);

        internal static FineCell ToFloor(FineCell local, int width, int height,
            TileCoordinate anchor, CardinalOrientation orientation)
        {
            var rotated = Rotate(local, width, height, orientation);
            return Origin(anchor).Offset(rotated.X, rotated.Y);
        }

        internal static FineCell FromFloor(FineCell floor, int width, int height,
            TileCoordinate anchor, CardinalOrientation orientation)
        {
            if ((int)orientation < 0 || (int)orientation > 3)
                throw new ArgumentOutOfRangeException(nameof(orientation));
            var origin = Origin(anchor);
            bool swapped = orientation == CardinalOrientation.Ninety || orientation == CardinalOrientation.TwoSeventy;
            return Rotate(new FineCell(checked(floor.X - origin.X), checked(floor.Y - origin.Y)),
                swapped ? height : width, swapped ? width : height,
                (CardinalOrientation)((4 - (int)orientation) % 4));
        }

        internal static FineCell Rotate(FineCell local, int width, int height, CardinalOrientation orientation)
        {
            if (local.X < 0 || local.X >= width || local.Y < 0 || local.Y >= height)
                throw new ArgumentOutOfRangeException(nameof(local));
            switch (orientation)
            {
                case CardinalOrientation.Zero: return local;
                case CardinalOrientation.Ninety: return new FineCell(local.Y, width - 1 - local.X);
                case CardinalOrientation.OneEighty: return new FineCell(width - 1 - local.X, height - 1 - local.Y);
                case CardinalOrientation.TwoSeventy: return new FineCell(height - 1 - local.Y, local.X);
                default: throw new ArgumentOutOfRangeException(nameof(orientation));
            }
        }

        // Transverse increases to the traveller's right and forward away from the incoming face.
        internal static FineCell PassageCell(TileCoordinate preceding, TileCoordinate current, FineCell offset)
        {
            if (!AuthoredRouteGeometry.TryFacing(preceding, current, out var facing))
                throw new ArgumentException("fine.passage.invalid_interface");
            return ToFloor(offset, Scale, Scale, current, facing);
        }
    }

    internal sealed class FineMask
    {
        private readonly FineCell[] offsets;
        internal IReadOnlyList<FineCell> Offsets { get; }

        internal FineMask(IEnumerable<FineCell> authoredOffsets)
        {
            offsets = authoredOffsets.OrderBy(cell => cell).ToArray();
            if (offsets.Length == 0 || offsets.Distinct().Count() != offsets.Length)
                throw new ArgumentException("fine.mask.invalid", nameof(authoredOffsets));
            Offsets = Array.AsReadOnly(offsets);
        }

        internal IEnumerable<FineCell> At(FineCell anchor) =>
            offsets.Select(offset => anchor.Offset(offset.X, offset.Y));

        internal FineMask RotatePlacement(int width, int height, CardinalOrientation orientation) =>
            new FineMask(offsets.Select(offset => FineProjection.Rotate(offset, width, height, orientation)));
    }

    /// <summary>Derived walkable cells and open cardinal interfaces for a single immutable floor layout.</summary>
    internal sealed class FineFloorGeometry
    {
        private readonly Dictionary<TileCoordinate, string> regions;
        private readonly HashSet<(TileCoordinate, TileCoordinate)> interfaces;
        private readonly HashSet<FineCell> blocked;
        private readonly Dictionary<TileCoordinate, (string Branch, int Depth)> optional;
        private readonly HashSet<string> stationRooms;
        internal string EntranceRegion { get; }
        // The smallest rectangle around the floor.
        internal FineCell Lowest { get; }
        internal FineCell Highest { get; }
        // For one fixed body and orientation, any one mask cell identifies its
        // anchor. There are at most eight authored physical orientations.
        internal int MaximumPoseStates => checked(regions.Count * FineProjection.Scale * FineProjection.Scale * 8);

        internal FineFloorGeometry(IEnumerable<KeyValuePair<TileCoordinate, string>> tiles,
            IEnumerable<(TileCoordinate From, TileCoordinate To)> openFaces, IEnumerable<FineCell> blockedCells,
            string entranceRegion = null, IReadOnlyDictionary<TileCoordinate, (string Branch, int Depth)> optionalTiles = null,
            IEnumerable<string> stationRooms = null)
        {
            regions = tiles.ToDictionary(pair => pair.Key, pair => pair.Value);
            if (regions.Values.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("fine.floor.invalid_region");
            if (regions.Count != 0)
            {
                Lowest = FineProjection.Origin(new TileCoordinate(regions.Keys.Min(tile => tile.X), regions.Keys.Min(tile => tile.Y)));
                Highest = FineProjection.Origin(new TileCoordinate(regions.Keys.Max(tile => tile.X), regions.Keys.Max(tile => tile.Y)))
                    .Offset(FineProjection.Scale - 1, FineProjection.Scale - 1);
            }
            if (entranceRegion != null && !regions.ContainsValue(entranceRegion))
                throw new ArgumentException("fine.floor.invalid_entrance");
            EntranceRegion = entranceRegion;
            this.stationRooms = new HashSet<string>(stationRooms ?? Array.Empty<string>(), StringComparer.Ordinal);
            if (this.stationRooms.Any(room => !regions.ContainsValue(room) || room == entranceRegion))
                throw new ArgumentException("fine.floor.invalid_station_room");
            optional = optionalTiles == null ? new Dictionary<TileCoordinate, (string, int)>() :
                optionalTiles.ToDictionary(pair => pair.Key, pair => pair.Value);
            if (optional.Any(pair => !regions.ContainsKey(pair.Key) || string.IsNullOrWhiteSpace(pair.Value.Branch) ||
                pair.Value.Depth <= 0 || regions[pair.Key] == entranceRegion || this.stationRooms.Contains(regions[pair.Key])))
                throw new ArgumentException("fine.floor.invalid_optional_region");
            interfaces = new HashSet<(TileCoordinate, TileCoordinate)>();
            foreach (var face in openFaces)
            {
                if (!regions.ContainsKey(face.From) || !regions.ContainsKey(face.To) ||
                    !AuthoredRouteGeometry.TryFacing(face.From, face.To, out _))
                    throw new ArgumentException("fine.floor.invalid_interface");
                interfaces.Add((face.From, face.To));
                interfaces.Add((face.To, face.From));
            }
            blocked = new HashSet<FineCell>(blockedCells);
            if (blocked.Any(cell => !Contains(cell)))
                throw new ArgumentException("fine.floor.invalid_blocked_cell");
        }

        // The walking grids of the bodies on this floor. The floor never changes, so they stay right.
        private readonly List<(FineMask Mask, FineWalkGrid Grid)> grids = new List<(FineMask Mask, FineWalkGrid Grid)>();

        internal FineWalkGrid GridFor(FineMask mask)
        {
            lock (grids)
            {
                foreach (var item in grids)
                    if (ReferenceEquals(item.Mask, mask) || item.Mask.Offsets.SequenceEqual(mask.Offsets)) return item.Grid;
                var grid = new FineWalkGrid(this, mask);
                grids.Add((mask, grid));
                return grid;
            }
        }

        internal FineFloorGeometry WithBlocked(IEnumerable<FineCell> cells) =>
            new FineFloorGeometry(regions, interfaces, blocked.Concat(cells), EntranceRegion, optional, stationRooms);

        // Canonical value identity, used to prove a regenerated geometry equals a retained one.
        internal void WriteIdentity(System.IO.BinaryWriter writer)
        {
            writer.Write(EntranceRegion ?? string.Empty);
            writer.Write(regions.Count);
            foreach (var pair in regions.OrderBy(pair => pair.Key))
            { writer.Write(pair.Key.X); writer.Write(pair.Key.Y); writer.Write(pair.Value); }
            writer.Write(interfaces.Count);
            foreach (var face in interfaces.OrderBy(face => face.Item1).ThenBy(face => face.Item2))
            { writer.Write(face.Item1.X); writer.Write(face.Item1.Y); writer.Write(face.Item2.X); writer.Write(face.Item2.Y); }
            writer.Write(blocked.Count);
            foreach (var cell in blocked.OrderBy(cell => cell)) { writer.Write(cell.X); writer.Write(cell.Y); }
            writer.Write(optional.Count);
            foreach (var pair in optional.OrderBy(pair => pair.Key))
            { writer.Write(pair.Key.X); writer.Write(pair.Key.Y); writer.Write(pair.Value.Branch); writer.Write(pair.Value.Depth); }
            writer.Write(stationRooms.Count);
            foreach (string room in stationRooms.OrderBy(room => room, StringComparer.Ordinal)) writer.Write(room);
        }

        internal bool Contains(FineCell cell) => regions.ContainsKey(FineProjection.StructuralTile(cell));
        internal bool Walkable(FineCell cell) => Contains(cell) && !blocked.Contains(cell);
        internal bool HasRegion(string id) => id != null && regions.ContainsValue(id);
        internal bool TryRegionInterface(TileCoordinate from, TileCoordinate to, out string source, out string target)
        {
            regions.TryGetValue(from, out source);
            regions.TryGetValue(to, out target);
            return source != null && target != null && source != target && interfaces.Contains((from, to));
        }
        internal string Region(FineCell cell) =>
            regions.TryGetValue(FineProjection.StructuralTile(cell), out string region) ? region : null;

        internal (string Branch, int Depth) OptionalAt(FineCell cell) =>
            optional.TryGetValue(FineProjection.StructuralTile(cell), out var branch) ? branch : default;

        internal bool ContainsStationBody(string station, IEnumerable<FineCell> cells) =>
            station != null && stationRooms.Contains(station) && cells.All(cell => Region(cell) == station);

        internal bool OpenFace(FineCell a, FineCell b)
        {
            if (Math.Abs((long)a.X - b.X) + Math.Abs((long)a.Y - b.Y) != 1) return false;
            var first = FineProjection.StructuralTile(a);
            var second = FineProjection.StructuralTile(b);
            return regions.TryGetValue(first, out string source) && regions.TryGetValue(second, out string target) &&
                (StringComparer.Ordinal.Equals(source, target) || interfaces.Contains((first, second)));
        }

        internal bool Fits(FineMask mask, FineCell anchor)
            => FitsCells(new HashSet<FineCell>(mask.At(anchor)));

        internal bool FitsCells(ISet<FineCell> cells)
        {
            if (cells.Count == 0) return false;
            foreach (var cell in cells)
            {
                if (!Walkable(cell)) return false;
                var right = cell.Offset(1, 0);
                var up = cell.Offset(0, 1);
                if ((cells.Contains(right) && !OpenFace(cell, right)) ||
                    (cells.Contains(up) && !OpenFace(cell, up))) return false;
            }
            return true;
        }

        internal bool CanStep(FineMask mask, FineCell anchor, int dx, int dy)
        {
            if (dx < -1 || dx > 1 || dy < -1 || dy > 1 || (dx == 0 && dy == 0) || !Fits(mask, anchor))
                return false;
            if (dx == 0 || dy == 0) return CardinalStep(mask, anchor, dx, dy);
            var horizontal = anchor.Offset(dx, 0);
            var vertical = anchor.Offset(0, dy);
            // Four grid placements cover the sweep of each unit square. Each
            // orthogonal path also proves that square's crossed faces are open.
            return CardinalStep(mask, anchor, dx, 0) && CardinalStep(mask, anchor, 0, dy) &&
                CardinalStep(mask, horizontal, 0, dy) && CardinalStep(mask, vertical, dx, 0);
        }

        private bool CardinalStep(FineMask mask, FineCell anchor, int dx, int dy) =>
            Fits(mask, anchor.Offset(dx, dy)) &&
            mask.At(anchor).All(cell => OpenFace(cell, cell.Offset(dx, dy)));
    }
}
