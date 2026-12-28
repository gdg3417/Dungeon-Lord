#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The compact form of explored areas (step 8, owner decision D2): exactly one form for each set, a size that depends on
    // the floor only, and a refusal of everything else.
    public sealed class FineCellSetTests
    {
        // An entrance of 2 by 2 tiles and a corridor of 3 tiles to the east of its lower row, away from the corner of the floor.
        static FineFloorGeometry Floor()
        {
            var tiles = from x in Enumerable.Range(3, 5) from y in Enumerable.Range(2, 2) where x < 5 || y == 2
                        select new KeyValuePair<TileCoordinate, string>(new TileCoordinate(x, y), x < 5 ? "entrance" : "route");
            return new FineFloorGeometry(tiles, new[] { (new TileCoordinate(4, 2), new TileCoordinate(5, 2)) }, Array.Empty<FineCell>(), "entrance");
        }

        static IEnumerable<FineCell> All(FineFloorGeometry floor) => from y in Enumerable.Range(floor.Lowest.Y, floor.Highest.Y - floor.Lowest.Y + 1)
            from x in Enumerable.Range(floor.Lowest.X, floor.Highest.X - floor.Lowest.X + 1) where floor.Contains(new FineCell(x, y)) select new FineCell(x, y);

        static byte[] Bytes(Action<BinaryWriter> write)
        {
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream)) write(writer);
            return stream.ToArray();
        }

        static byte[] Raw(int width, int height, int left, int bottom, params byte[] bits) => Bytes(w => {
            w.Write((ushort)width); w.Write((ushort)height); w.Write((short)left); w.Write((short)bottom); w.Write(bits); });

        static HashSet<FineCell> Read(byte[] bytes)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes));
            var cells = FineCellSet.Read(reader, Floor());
            Assert.That(reader.BaseStream.Position, Is.EqualTo(bytes.Length));
            return cells;
        }

        [Test]
        public void EverySetComesBackAndHasOneFormAndABoundedSize()
        {
            var floor = Floor();
            Assert.That((floor.Lowest, floor.Highest), Is.EqualTo((new FineCell(15, 10), new FineCell(39, 19))));
            var all = All(floor).ToArray();
            Assert.That(all.Length, Is.EqualTo(7 * 25));
            var random = new System.Random(8);
            for (int round = 0; round < 400; round++)
            {
                var chosen = all.Where(_ => random.Next(400) < round).ToArray();
                byte[] bytes = Bytes(w => FineCellSet.Write(w, chosen));
                CollectionAssert.AreEquivalent(chosen, Read(bytes));
                CollectionAssert.AreEqual(bytes, Bytes(w => FineCellSet.Write(w, chosen.OrderBy(_ => random.Next()).ToArray())), "The order of the cells does not matter.");
                Assert.That(bytes.Length, chosen.Length == 0 ? Is.EqualTo(FineCellSet.EmptyBytes) : (NUnit.Framework.Constraints.IResolveConstraint)Is.AtMost(FineCellSet.Bytes(25, 10)));
            }
            Assert.That(Bytes(w => FineCellSet.Write(w, all)).Length, Is.EqualTo(FineCellSet.Bytes(25, 10)));
            // The documented layout: width, height, left, bottom, then the bits.
            CollectionAssert.AreEqual(new byte[] { 3, 0, 2, 0, 16, 0, 11, 0, 0b100001 }, Bytes(w => FineCellSet.Write(w, new[] { new FineCell(16, 11), new FineCell(18, 12) })));
        }

        [Test]
        public void EveryOtherFormIsRefused()
        {
            CollectionAssert.AreEqual(new[] { new FineCell(15, 10) }, Read(Raw(1, 1, 15, 10, 1)));
            foreach (var (what, bytes) in new[] {
                ("no height", Raw(1, 0, 15, 10)),
                ("no cell", Raw(1, 1, 15, 10, 0)),
                ("an unused bit", Raw(1, 1, 15, 10, 3)),
                ("an empty column on the left", Raw(2, 1, 15, 10, 2)),
                ("an empty column on the right", Raw(2, 1, 15, 10, 1)),
                ("an empty row at the bottom", Raw(1, 2, 15, 10, 2)),
                ("an empty row at the top", Raw(1, 2, 15, 10, 1)),
                ("left of the floor", Raw(1, 1, 14, 10, 1)),
                ("below the floor", Raw(1, 1, 15, 9, 1)),
                ("right of the floor", Raw(1, 1, 40, 10, 1)),
                ("above the floor", Raw(1, 1, 15, 20, 1)),
                ("inside the rectangle but not on the floor", Raw(1, 1, 30, 16, 1)),
                ("far too large, refused before memory is taken", Raw(65535, 65535, 15, 10)) })
                Assert.Throws<InvalidDataException>(() => Read(bytes), what);
            Assert.Throws<InvalidDataException>(() => Read(Raw(3, 3, 15, 10, 255)), "cut off");
        }

        [Test]
        public void OpeningsAreNamedByTheirFirstCellAndNeedAnOpenSide()
        {
            var floor = Floor();
            var openings = Enumerable.Range(10, 5).Select(y => (new FineCell(24, y), new FineCell(25, y))).ToArray();
            byte[] bytes = Bytes(w => FineCellSet.WriteOpenings(w, openings));
            using (var reader = new BinaryReader(new MemoryStream(bytes))) CollectionAssert.AreEquivalent(openings, FineCellSet.ReadOpenings(reader, floor));
            // To the wall north of the corridor, and written in the wrong direction or between cells that do not touch.
            byte[] wall = Bytes(w => { FineCellSet.Write(w, Array.Empty<FineCell>()); FineCellSet.Write(w, new[] { new FineCell(30, 14) }); });
            Assert.Throws<InvalidDataException>(() => { using var reader = new BinaryReader(new MemoryStream(wall)); FineCellSet.ReadOpenings(reader, floor); });
            foreach (var wrong in new[] { (new FineCell(25, 10), new FineCell(24, 10)), (new FineCell(24, 10), new FineCell(26, 10)) })
                Assert.Throws<InvalidOperationException>(() => Bytes(w => FineCellSet.WriteOpenings(w, new[] { wrong })));
        }
    }
}
#endif
