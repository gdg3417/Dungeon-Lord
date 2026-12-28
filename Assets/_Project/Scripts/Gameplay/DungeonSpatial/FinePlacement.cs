using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal enum FineCategory { Monster, Trap, Loot }
    internal enum FineAccess { Reachable, Unreachable, WorkExhausted }

    internal static class FinePlacement
    {
        internal static string ValidateRoom(IEnumerable<(FineCategory Category, int Weight, FineCell[] Mask)> fixtures,
            IReadOnlyDictionary<FineCategory, int> budgets, ISet<FineCell> eligibleCells)
        {
            var remaining = new Dictionary<FineCategory, int>();
            foreach (FineCategory category in Enum.GetValues(typeof(FineCategory)))
            {
                if (!budgets.TryGetValue(category, out int budget) || budget <= 0)
                    return "fine.placement.invalid_budget";
                remaining.Add(category, budget);
            }

            var occupied = new HashSet<FineCell>();
            foreach (var fixture in fixtures)
            {
                if (!remaining.TryGetValue(fixture.Category, out int available) || fixture.Weight <= 0 ||
                    fixture.Mask == null || fixture.Mask.Length == 0 ||
                    fixture.Mask.Distinct().Count() != fixture.Mask.Length)
                    return "fine.placement.invalid_fixture";
                if (fixture.Weight > available) return "fine.placement.category_budget";
                remaining[fixture.Category] -= fixture.Weight;
                foreach (var cell in fixture.Mask)
                {
                    if (!eligibleCells.Contains(cell)) return "fine.placement.outside_mask";
                    if (!occupied.Add(cell)) return "fine.placement.overlap";
                }
            }
            return null;
        }

        internal static bool HasCardinalAccess(FineFloorGeometry floor, IEnumerable<FineCell> collector,
            ISet<FineCell> fixture)
        {
            var body = new HashSet<FineCell>(collector);
            if (!floor.FitsCells(body) || body.Overlaps(fixture)) return false;
            foreach (var cell in body)
            {
                if (Accessible(cell.Offset(-1, 0)) || Accessible(cell.Offset(1, 0)) ||
                    Accessible(cell.Offset(0, -1)) || Accessible(cell.Offset(0, 1))) return true;

                bool Accessible(FineCell target) => fixture.Contains(target) && floor.OpenFace(cell, target);
            }
            return false;
        }

        /// <summary>The regions in which the body can never stand completely when it starts at the entry and walks past what is occupied.</summary>
        internal static HashSet<string> FindUnenterable(FineFloorGeometry floor, FineMask body, FineCell entry, ISet<FineCell> occupied,
            IEnumerable<string> regions, int maximumExpansions)
        {
            if (maximumExpansions <= 0) throw new ArgumentOutOfRangeException(nameof(maximumExpansions));
            var missing = new HashSet<string>(regions, StringComparer.Ordinal);
            if (!floor.Fits(body, entry) || body.At(entry).Any(occupied.Contains)) return missing;
            var seen = new HashSet<FineCell> { entry };
            var frontier = new Queue<FineCell>();
            frontier.Enqueue(entry);
            while (frontier.Count > 0 && missing.Count > 0)
            {
                if (maximumExpansions-- == 0) break;
                var anchor = frontier.Dequeue();
                string region = floor.Region(anchor.Offset(body.Offsets[0].X, body.Offsets[0].Y));
                if (missing.Contains(region) && body.At(anchor).All(cell => floor.Region(cell) == region)) missing.Remove(region);
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    var next = anchor.Offset(dx, dy);
                    if (seen.Contains(next) || !floor.CanStep(body, anchor, dx, dy) || body.At(next).Any(occupied.Contains)) continue;
                    seen.Add(next);
                    frontier.Enqueue(next);
                }
            }
            return missing;
        }

        // The supplied mask is already oriented. The entry pose and every intervening
        // whole-body placement are checked. The budget is computation, not a route limit.
        internal static FineAccess FindAccess(FineFloorGeometry floor, FineMask collector,
            FineCell entry, ISet<FineCell> fixture, ISet<FineCell> occupied, int maximumExpansions,
            ISet<FineCell> scope = null)
        {
            if (maximumExpansions <= 0) throw new ArgumentOutOfRangeException(nameof(maximumExpansions));
            if (!floor.Fits(collector, entry) || collector.At(entry).Any(Blocked)) return FineAccess.Unreachable;
            var seen = new HashSet<FineCell> { entry };
            var frontier = new Queue<FineCell>();
            frontier.Enqueue(entry);
            while (frontier.Count > 0)
            {
                if (maximumExpansions-- == 0) return FineAccess.WorkExhausted;
                var anchor = frontier.Dequeue();
                if (HasCardinalAccess(floor, collector.At(anchor), fixture)) return FineAccess.Reachable;
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    var next = anchor.Offset(dx, dy);
                    if (Math.Abs(dx) + Math.Abs(dy) != 1 || seen.Contains(next) ||
                        !floor.CanStep(collector, anchor, dx, dy) ||
                        FineTranslation.ExposedCells(collector, anchor, dx, dy).Any(Blocked)) continue;
                    seen.Add(next);
                    frontier.Enqueue(next);
                }
            }
            return FineAccess.Unreachable;

            bool Blocked(FineCell cell) =>
                fixture.Contains(cell) || occupied.Contains(cell) || (scope != null && !scope.Contains(cell));
        }
    }
}
