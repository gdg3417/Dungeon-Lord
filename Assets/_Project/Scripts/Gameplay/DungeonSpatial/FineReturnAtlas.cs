using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>Finite physical evidence from completed motion. Route facts are separate from the inverse cache.</summary>
    internal sealed class FineReturnAtlas
    {
        private readonly struct Door
        {
            internal readonly TileCoordinate A;
            internal readonly TileCoordinate B;
            internal Door(TileCoordinate a, TileCoordinate b)
            {
                bool ordered = a.X < b.X || (a.X == b.X && a.Y <= b.Y);
                A = ordered ? a : b;
                B = ordered ? b : a;
            }
        }

        private sealed class Route
        {
            internal readonly HashSet<string> Required = new HashSet<string>(StringComparer.Ordinal);
            internal readonly HashSet<Door> RequiredDoors = new HashSet<Door>();
            internal readonly HashSet<string> Optional = new HashSet<string>(StringComparer.Ordinal);
            internal readonly HashSet<Door> OptionalDoors = new HashSet<Door>();
            internal readonly HashSet<string> Completed = new HashSet<string>(StringComparer.Ordinal);
            internal string ActiveBranch;
        }

        private readonly FineFloorGeometry floor;
        private readonly Dictionary<string, Route> routes = new Dictionary<string, Route>(StringComparer.Ordinal);
        internal long Revision { get; private set; }
        internal int RequiredFacts => routes.Values.Sum(route => route.Required.Count + route.RequiredDoors.Count);
        internal int CompletedExcursions => routes.Values.Sum(route => route.Completed.Count);

        internal FineReturnAtlas(FineFloorGeometry floor, IEnumerable<FineMotion.ActorDefinition> actors)
        {
            this.floor = floor;
            foreach (var actor in actors.Where(actor => actor.Adventurer))
            {
                routes.Add(actor.Id, new Route());
                var cells = new HashSet<FineCell>(actor.Mask.At(actor.Anchor));
                Observe(actor.Id, cells, cells);
            }
        }

        internal void Record(FineMotion.Arrival arrival)
        {
            if (!arrival.Adventurer) return;
            var turn = arrival.Turn;
            var body = turn == null ? arrival.BeforeMask : turn.After;
            // A reservation/clearance-only cell supplies no new route permission.
            var endpoint = new HashSet<FineCell>(body.At(arrival.After));
            var traversed = turn == null
                ? FineTranslation.ExposedCells(arrival.BeforeMask, arrival.Before,
                    arrival.After.X - arrival.Before.X, arrival.After.Y - arrival.Before.Y)
                : new HashSet<FineCell>(turn.Exposure.At(arrival.Before));
            Observe(arrival.Id, traversed, endpoint);
        }

        private void Observe(string id, ISet<FineCell> exposure, IEnumerable<FineCell> endpoint)
        {
            var route = routes[id];
            var branch = endpoint.Select(floor.OptionalAt).FirstOrDefault(item => item.Branch != null).Branch;
            bool changed = branch != route.ActiveBranch;
            if (changed)
            {
                if (route.ActiveBranch != null) route.Completed.Add(route.ActiveBranch);
                route.ActiveBranch = branch;
                route.Optional.Clear();
                route.OptionalDoors.Clear();
            }

            foreach (var cell in exposure)
            {
                var optional = floor.OptionalAt(cell).Branch;
                if (optional == null)
                    changed |= route.Required.Add(floor.Region(cell));
                else if (optional == branch)
                    changed |= route.Optional.Add(floor.Region(cell));
            }

            foreach (var seam in Seams(exposure))
            {
                if (!floor.OnReturnInterface(seam.Face.A, seam.Face.B)) continue;
                if (seam.Branch == null)
                    changed |= route.RequiredDoors.Add(seam.Face);
                else if (seam.Branch == branch)
                    changed |= route.OptionalDoors.Add(seam.Face);
            }
            if (changed) Revision = checked(Revision + 1);
        }

        internal bool KnowsEntrance(string id) =>
            floor.EntranceRegion != null && routes[id].Required.Contains(floor.EntranceRegion);

        internal bool KnowsRegion(string region) =>
            routes.Values.Any(route => route.Required.Contains(region) || route.Optional.Contains(region));

        internal bool Allows(string id, FineCell anchor, FineMask mask, FineMotion.Request request, ISet<FineCell> swept)
        {
            var route = routes[id];
            var after = request.Turn == null ? mask : request.Turn.After;
            var destination = anchor.Offset(request.Dx, request.Dy);
            int previousDepth = Depth(mask.At(anchor));
            // Turn clearance may extend beyond actual exposure. It cannot grant or exercise route rights.
            var exposure = request.Turn == null ? swept : new HashSet<FineCell>(request.Turn.Exposure.At(anchor));
            if (Depth(after.At(destination)) > previousDepth ||
                exposure.Any(cell => !floor.OnReturnRoute(cell) || floor.OptionalAt(cell).Depth > previousDepth || !Knows(cell)))
                return false;
            foreach (var seam in Seams(exposure))
            {
                if (seam.Branch == null ? !route.RequiredDoors.Contains(seam.Face) :
                    seam.Branch != route.ActiveBranch || !route.OptionalDoors.Contains(seam.Face)) return false;
            }
            return true;

            bool Knows(FineCell cell)
            {
                string region = floor.Region(cell);
                var optional = floor.OptionalAt(cell).Branch;
                return optional == null ? route.Required.Contains(region) :
                    optional == route.ActiveBranch && route.Optional.Contains(region);
            }
        }

        private int Depth(IEnumerable<FineCell> cells) => cells.Max(cell => floor.OptionalAt(cell).Depth);

        private IEnumerable<(Door Face, string Branch)> Seams(ISet<FineCell> cells)
        {
            foreach (var cell in cells)
            {
                var right = cell.Offset(1, 0);
                var up = cell.Offset(0, 1);
                if (Crosses(cell, right)) yield return Describe(cell, right);
                if (Crosses(cell, up)) yield return Describe(cell, up);
            }

            bool Crosses(FineCell a, FineCell b) =>
                cells.Contains(b) && floor.Region(a) != floor.Region(b) && floor.OpenFace(a, b);
            (Door, string) Describe(FineCell a, FineCell b) =>
                (new Door(FineProjection.StructuralTile(a), FineProjection.StructuralTile(b)),
                    floor.OptionalAt(a).Branch ?? floor.OptionalAt(b).Branch);
        }
    }
}
