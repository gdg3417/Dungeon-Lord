using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal enum FineCategory { Monster, Trap, Loot }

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
            foreach (var cell in collector)
            {
                if (!floor.Walkable(cell) || fixture.Contains(cell)) return false;
            }
            foreach (var cell in collector)
            {
                if (Accessible(cell.Offset(-1, 0)) || Accessible(cell.Offset(1, 0)) ||
                    Accessible(cell.Offset(0, -1)) || Accessible(cell.Offset(0, 1))) return true;

                bool Accessible(FineCell target) => fixture.Contains(target) && floor.OpenFace(cell, target);
            }
            return false;
        }
    }
}
