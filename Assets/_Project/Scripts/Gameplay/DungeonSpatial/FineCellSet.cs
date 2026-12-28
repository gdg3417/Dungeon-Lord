using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>
    /// Cells of one floor in a save: the smallest rectangle around them (width, height, left, bottom) and one bit for each
    /// cell in it, row by row from the bottom, from left to right, lowest bit first. No cells are one zero width. A set has
    /// exactly one form, and its size depends on the floor and not on how many cells it holds.
    /// </summary>
    internal static class FineCellSet
    {
        internal const string Invalid = "fine.root.invalid_cell_set";
        // Both are two bytes for each number.
        internal const int HeaderBytes = 8, EmptyBytes = 2;

        internal static int Bytes(int width, int height) => HeaderBytes + (checked(width * height) + 7) / 8;

        internal static void Write(BinaryWriter writer, IReadOnlyCollection<FineCell> cells)
        {
            if (cells.Count == 0) { writer.Write((ushort)0); return; }
            int left = int.MaxValue, bottom = int.MaxValue, right = int.MinValue, top = int.MinValue;
            foreach (var cell in cells)
            {
                left = Math.Min(left, cell.X); right = Math.Max(right, cell.X);
                bottom = Math.Min(bottom, cell.Y); top = Math.Max(top, cell.Y);
            }
            int width = checked(right - left + 1), height = checked(top - bottom + 1);
            writer.Write(checked((ushort)width)); writer.Write(checked((ushort)height));
            writer.Write(checked((short)left)); writer.Write(checked((short)bottom));
            var bits = new byte[(checked(width * height) + 7) / 8];
            foreach (var cell in cells)
            {
                int index = (cell.Y - bottom) * width + cell.X - left;
                bits[index >> 3] |= (byte)(1 << (index & 7));
            }
            writer.Write(bits);
        }

        // Strict: only the one form that `Write` gives, and only cells of this floor. The size is checked against the floor
        // before memory is taken for it.
        internal static HashSet<FineCell> Read(BinaryReader reader, FineFloorGeometry floor)
        {
            int width = reader.ReadUInt16();
            if (width == 0) return new HashSet<FineCell>();
            int height = reader.ReadUInt16(), left = reader.ReadInt16(), bottom = reader.ReadInt16();
            if (height == 0 || left < floor.Lowest.X || bottom < floor.Lowest.Y ||
                left + width - 1 > floor.Highest.X || bottom + height - 1 > floor.Highest.Y) throw new InvalidDataException(Invalid);
            int count = checked(width * height);
            var bits = reader.ReadBytes((count + 7) / 8);
            if (bits.Length != (count + 7) / 8 || (count & 7) != 0 && bits[bits.Length - 1] >> (count & 7) != 0)
                throw new InvalidDataException(Invalid);
            var cells = new HashSet<FineCell>();
            bool first = false, last = false, lowest = false, highest = false;
            for (int index = 0; index < count; index++)
            {
                if ((bits[index >> 3] >> (index & 7) & 1) == 0) continue;
                int x = index % width, y = index / width;
                first |= x == 0; last |= x == width - 1; lowest |= y == 0; highest |= y == height - 1;
                var cell = new FineCell(left + x, bottom + y);
                if (!floor.Contains(cell)) throw new InvalidDataException(Invalid);
                cells.Add(cell);
            }
            if (!first || !last || !lowest || !highest) throw new InvalidDataException(Invalid);
            return cells;
        }

        // Openings between two neighbouring cells: those to the east, then those to the north, each named by its first cell.
        internal static void WriteOpenings(BinaryWriter writer, IReadOnlyCollection<(FineCell A, FineCell B)> openings)
        {
            var east = openings.Where(item => item.B.Equals(item.A.Offset(1, 0))).Select(item => item.A).ToArray();
            var north = openings.Where(item => item.B.Equals(item.A.Offset(0, 1))).Select(item => item.A).ToArray();
            if (east.Length + north.Length != openings.Count) throw new InvalidOperationException(Invalid);
            Write(writer, east); Write(writer, north);
        }

        internal static HashSet<(FineCell A, FineCell B)> ReadOpenings(BinaryReader reader, FineFloorGeometry floor)
        {
            var openings = new HashSet<(FineCell A, FineCell B)>();
            foreach (int x in new[] { 1, 0 })
                foreach (var cell in Read(reader, floor))
                {
                    var next = cell.Offset(x, 1 - x);
                    if (!floor.OpenFace(cell, next)) throw new InvalidDataException(Invalid);
                    openings.Add((cell, next));
                }
            return openings;
        }
    }
}
