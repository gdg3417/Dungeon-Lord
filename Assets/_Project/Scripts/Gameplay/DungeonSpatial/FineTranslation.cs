using System;
using System.Collections.Generic;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal static class FineTranslation
    {
        // For a unit translation of a union of integral unit squares, no grid
        // face is crossed at an interior parameter. Each enumerated square has
        // positive intersection throughout the open step, including diagonal
        // side cells. Edge- or corner-only touches add no squares.
        internal static HashSet<FineCell> ExposedCells(FineMask mask, FineCell start, int dx, int dy)
        {
            if (dx < -1 || dx > 1 || dy < -1 || dy > 1 || (dx == 0 && dy == 0))
                throw new ArgumentException("fine.motion.invalid_translation");
            var cells = new HashSet<FineCell>();
            foreach (var cell in mask.At(start))
            {
                cells.Add(cell);
                cells.Add(cell.Offset(dx, dy));
                if (dx != 0 && dy != 0)
                {
                    cells.Add(cell.Offset(dx, 0));
                    cells.Add(cell.Offset(0, dy));
                }
            }
            return cells;
        }
    }
}
