using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Every place of one body on one floor, by number, with the steps that walls and rocks allow. It says the same as
    // `FineFloorGeometry.CanStep`, but a search over a whole room costs microseconds. It is made once for a floor and never
    // changes. Bodies are not in it.
    internal sealed class FineWalkGrid
    {
        // The order decides between ways of the same length. Adventurers use it too.
        internal static readonly FineCell[] Directions = { new FineCell(0, 1), new FineCell(1, 0), new FineCell(-1, 0), new FineCell(0, -1) };

        private readonly FineCell lowest;
        private readonly int width, height;
        private readonly FineCell[] offsets;
        private readonly byte[] steps;
        private readonly string[] regions;

        internal FineWalkGrid(FineFloorGeometry floor, FineMask mask)
        {
            offsets = mask.Offsets.ToArray();
            int left = offsets.Min(cell => cell.X), bottom = offsets.Min(cell => cell.Y);
            // A body reaches from its anchor to its cells, so the anchors have the same rectangle, moved by the lowest cell.
            lowest = floor.Lowest.Offset(-left, -bottom);
            width = floor.Highest.X - floor.Lowest.X + 1; height = floor.Highest.Y - floor.Lowest.Y + 1;
            var own = new HashSet<FineCell>(offsets);
            var stands = new bool[width * height];
            regions = new string[stands.Length];
            for (int index = 0; index < stands.Length; index++)
            {
                var anchor = At(index);
                stands[index] = offsets.All(cell => floor.Walkable(Add(anchor, cell))) && offsets.All(cell =>
                    (!own.Contains(cell.Offset(1, 0)) || floor.OpenFace(Add(anchor, cell), Add(anchor, cell).Offset(1, 0))) &&
                    (!own.Contains(cell.Offset(0, 1)) || floor.OpenFace(Add(anchor, cell), Add(anchor, cell).Offset(0, 1))));
                if (!stands[index]) continue;
                string region = floor.Region(Add(anchor, offsets[0]));
                if (offsets.All(cell => floor.Region(Add(anchor, cell)) == region)) regions[index] = region;
            }
            steps = new byte[stands.Length];
            for (int index = 0; index < stands.Length; index++)
            {
                if (!stands[index]) continue;
                var anchor = At(index);
                for (int d = 0; d < Directions.Length; d++)
                {
                    var next = anchor.Offset(Directions[d].X, Directions[d].Y);
                    if (TryIndex(next, out int to) && stands[to] &&
                        offsets.All(cell => floor.OpenFace(Add(anchor, cell), Add(next, cell)))) steps[index] |= (byte)(1 << d);
                }
            }
        }

        private static FineCell Add(FineCell anchor, FineCell offset) => new FineCell(anchor.X + offset.X, anchor.Y + offset.Y);

        internal int Count => steps.Length;
        internal FineCell At(int index) => new FineCell(lowest.X + index % width, lowest.Y + index / width);

        internal bool TryIndex(FineCell anchor, out int index)
        {
            long x = (long)anchor.X - lowest.X, y = (long)anchor.Y - lowest.Y;
            bool inside = x >= 0 && y >= 0 && x < width && y < height;
            index = inside ? (int)(y * width + x) : -1;
            return inside;
        }

        internal int Index(FineCell anchor) => TryIndex(anchor, out int index) ? index : throw new ArgumentOutOfRangeException(nameof(anchor));

        // The region in which the whole body stands, or null in a door and where it does not fit.
        internal string Region(int index) => regions[index];
        internal bool CanStep(int index, int direction) => (steps[index] & 1 << direction) != 0;
        internal bool CanStep(FineCell anchor, FineCell direction) =>
            TryIndex(anchor, out int index) && CanStep(index, direction.X > 0 ? 1 : direction.X < 0 ? 2 : direction.Y > 0 ? 0 : 3);

        // The places on which this body would touch one of the cells.
        internal void Block(bool[] blocked, IEnumerable<FineCell> cells)
        {
            foreach (var cell in cells)
            foreach (var offset in offsets)
                if (TryIndex(new FineCell(cell.X - offset.X, cell.Y - offset.Y), out int index)) blocked[index] = true;
        }

        internal readonly struct Way
        {
            internal readonly int Place, First, Length;
            internal Way(int place, int first, int length) { Place = place; First = first; Length = length; }
        }

        // The shortest way inside one region to a place that `goal` accepts, or null. The start does not count. Each place is
        // looked at once at most. `seen` gets the places in the order in which they were found.
        internal Way? Find(FineCell from, string region, bool[] blocked, Func<int, bool> goal, List<Way> seen = null)
        {
            int start = Index(from);
            var known = new bool[steps.Length];
            var queue = new Queue<Way>();
            known[start] = true;
            queue.Enqueue(new Way(start, -1, 0));
            while (queue.Count != 0)
            {
                var here = queue.Dequeue();
                if (here.Length != 0)
                {
                    if (goal(here.Place)) return here;
                    seen?.Add(here);
                }
                for (int d = 0; d < Directions.Length; d++)
                {
                    if (!CanStep(here.Place, d)) continue;
                    int next = here.Place + Directions[d].X + Directions[d].Y * width;
                    if (known[next] || blocked != null && blocked[next] || regions[next] != region) continue;
                    known[next] = true;
                    queue.Enqueue(new Way(next, here.Length == 0 ? d : here.First, here.Length + 1));
                }
            }
            return null;
        }
    }
}
