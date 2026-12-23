#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public partial class H1F4RecoveryIntegrationTests
    {
        private static readonly CardinalOrientation[] FootprintOrientations =
            { CardinalOrientation.Zero, CardinalOrientation.Ninety, CardinalOrientation.OneEighty, CardinalOrientation.TwoSeventy };

        // Carried defect (2026-12-16, PR #285 review): a fixture whose oriented footprint leaves its
        // room or passage segment is refused by a whole-footprint bounds check before any cell is
        // rotated or projected. Exact fits at every edge and corner pass in every orientation, and
        // agree cell by cell with the projection the check guards.
        [Test]
        public void FineFootprintBoundsCheckCoversEveryOrientationEdgeAndCorner()
        {
            foreach (var (frameWidth, frameHeight) in new[] { (20, 10), (10, 20), (5, 5) })
            foreach (var orientation in FootprintOrientations)
            foreach (var (width, height) in new[] { (3, 2), (2, 3), (2, 2), (1, 1) })
            {
                bool swapped = orientation == CardinalOrientation.Ninety || orientation == CardinalOrientation.TwoSeventy;
                int spanX = swapped ? height : width, spanY = swapped ? width : height;
                int right = frameWidth - spanX, top = frameHeight - spanY;
                string label = $"{width}x{height} at {orientation} in {frameWidth}x{frameHeight}";
                var exact = new[] {
                    (0, 0), (right, 0), (0, top), (right, top),
                    (right / 2, 0), (right / 2, top), (0, top / 2), (right, top / 2)
                };
                foreach (var (x, y) in exact)
                {
                    Assert.That(FineNativeRoomContent.FitsFrame(new FineCell(x, y), width, height, orientation, frameWidth, frameHeight),
                        Is.True, $"exact fit ({x}, {y}) {label}");
                    foreach (var cell in FootprintCells(width, height))
                    {
                        var turned = FineProjection.Rotate(cell, width, height, orientation);
                        var local = new FineCell(x + turned.X, y + turned.Y);
                        Assert.That(local.X >= 0 && local.Y >= 0 && local.X < frameWidth && local.Y < frameHeight, Is.True, label);
                        foreach (var roomOrientation in FootprintOrientations)
                            Assert.DoesNotThrow(() => FineProjection.ToFloor(local, frameWidth, frameHeight,
                                new TileCoordinate(3, 4), roomOrientation), label);
                    }
                }
                // One cell past the right edge, the top edge and their corner; an anchor on the far
                // corner; and negative anchors past the left edge, the bottom edge and their corner.
                var outside = new[] {
                    (right + 1, 0), (right + 1, top / 2), (0, top + 1), (right / 2, top + 1), (right + 1, top + 1),
                    (frameWidth, frameHeight), (-1, 0), (0, -1), (-1, -1)
                };
                foreach (var (x, y) in outside)
                {
                    Assert.That(FineNativeRoomContent.FitsFrame(new FineCell(x, y), width, height, orientation, frameWidth, frameHeight),
                        Is.False, $"outside ({x}, {y}) {label}");
                    // The projection this check guards would have thrown for at least one cell.
                    Assert.That(FootprintCells(width, height).Select(cell => FineProjection.Rotate(cell, width, height, orientation))
                        .Select(turned => new FineCell(x + turned.X, y + turned.Y))
                        .Any(local => local.X < 0 || local.Y < 0 || local.X >= frameWidth || local.Y >= frameHeight), Is.True, label);
                }
            }

            Assert.That(FineNativeRoomContent.FitsFrame(new FineCell(int.MaxValue, int.MaxValue), 3, 2,
                CardinalOrientation.Zero, 20, 10), Is.False, "Large anchors cannot overflow into a fit.");
            Assert.That(FineNativeRoomContent.FitsFrame(new FineCell(int.MaxValue - 1, 0), 3, 2,
                CardinalOrientation.Ninety, int.MaxValue, 10), Is.False);
            Assert.That(FineNativeRoomContent.FitsFrame(new FineCell(int.MaxValue - 2, 0), 3, 2,
                CardinalOrientation.Zero, int.MaxValue, 10), Is.False, "The span ends one cell past the frame edge.");
            Assert.That(FineNativeRoomContent.FitsFrame(new FineCell(int.MaxValue - 3, 0), 3, 2,
                CardinalOrientation.Zero, int.MaxValue, 10), Is.True, "The span ends exactly at the frame edge.");
            foreach (var (width, height, frameWidth, frameHeight) in new[] { (0, 2, 20, 10), (2, 0, 20, 10), (-1, 2, 20, 10),
                         (2, 2, 0, 10), (2, 2, 20, 0) })
                Assert.That(FineNativeRoomContent.FitsFrame(new FineCell(0, 0), width, height, CardinalOrientation.Zero,
                    frameWidth, frameHeight), Is.False, "Empty shapes and frames never fit.");
            Assert.That(FineNativeRoomContent.FitsFrame(new FineCell(0, 0), 1, 1, (CardinalOrientation)4, 20, 10), Is.False);
            Assert.That(FineNativeRoomContent.FitsFrame(new FineCell(0, 0), 1, 1, (CardinalOrientation)(-1), 20, 10), Is.False);
        }

        // The one refusal shared by preview, commit and restore is a stable reason with player text.
        [Test]
        public void FineFootprintOutsideBoundsReasonIsStableAndLocalized()
        {
            Assert.That(FineNativeRoomContent.OutsideBoundsReason, Is.EqualTo("fine.placement.outside_bounds"));
            string table = File.ReadAllText("Assets/_Project/Data/Bootstrap/string_table_en.json");
            Assert.That(Regex.Matches(table, "\"key\"\\s*:\\s*\"" + Regex.Escape(FineNativeRoomContent.OutsideBoundsReason) +
                "\"\\s*,\\s*\"text\"\\s*:\\s*\"[^\"]+\"").Count, Is.EqualTo(1));
        }

        private static System.Collections.Generic.IEnumerable<FineCell> FootprintCells(int width, int height) =>
            from y in Enumerable.Range(0, height) from x in Enumerable.Range(0, width) select new FineCell(x, y);
    }
}
#endif
