using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal enum FineDeliveryKind { Melee, Projectile, Manifested }

    internal readonly struct FineAttackProfile
    {
        internal readonly FineDeliveryKind Delivery;
        internal readonly int ReachQuarterFeet;
        internal readonly int SourceHeightQuarterFeet;
        internal readonly int TargetHeightQuarterFeet;

        internal FineAttackProfile(FineDeliveryKind delivery, int reach, int sourceHeight, int targetHeight)
        {
            if (!Enum.IsDefined(typeof(FineDeliveryKind), delivery) || reach <= 0 ||
                sourceHeight <= 0 || targetHeight <= 0)
                throw new ArgumentException("fine.attack.invalid_profile");
            Delivery = delivery;
            ReachQuarterFeet = reach;
            SourceHeightQuarterFeet = sourceHeight;
            TargetHeightQuarterFeet = targetHeight;
        }
    }

    internal static class FineDelivery
    {
        // Source/target are already filtered by the action owner and legitimate observations.
        // Blocker heights exclude the selected attacker and selected target.
        internal static bool TrySelectPair(FineFloorGeometry floor, FineAttackProfile attack,
            IEnumerable<FineCell> sources, IEnumerable<FineCell> targets,
            IReadOnlyDictionary<FineCell, int> bodyHeights, out (FineCell Source, FineCell Target) pair,
            IReadOnlyDictionary<FineCell, int> physicalObstacles = null, Func<FineCell, bool> known = null)
        {
            pair = default;
            if (attack.ReachQuarterFeet <= 0) return false;
            long range = attack.ReachQuarterFeet;
            bool InReach(FineCell source, FineCell target)
            {
                long x = Math.Abs((long)target.X - source.X) * 4;
                long y = Math.Abs((long)target.Y - source.Y) * 4;
                return x <= range && y <= range && x * x + y * y <= range * range;
            }
            // Most questions of a search are about somebody far away. Those need no order.
            var from = sources as FineCell[] ?? sources.ToArray();
            var to = targets as FineCell[] ?? targets.ToArray();
            bool any = false;
            for (int s = 0; s < from.Length && !any; s++)
                for (int t = 0; t < to.Length && !any; t++) any = InReach(from[s], to[t]);
            if (!any) return false;
            var orderedTargets = Ordered(to);
            foreach (var source in Ordered(from))
            foreach (var target in orderedTargets)
            {
                if (!InReach(source, target)) continue;
                if (!floor.Contains(source) || !floor.Contains(target) || source.Equals(target)) continue;
                if (!Clear(floor, attack, source, target, bodyHeights, physicalObstacles, known)) continue;
                pair = (source, target);
                return true;
            }
            return false;
        }

        // The cells of a body are nearly always in order already.
        private static FineCell[] Ordered(FineCell[] cells)
        {
            for (int i = 1; i < cells.Length; i++)
                if (cells[i - 1].CompareTo(cells[i]) > 0) return cells.OrderBy(cell => cell).ToArray();
            return cells;
        }

        private static bool Clear(FineFloorGeometry floor, FineAttackProfile attack, FineCell from, FineCell to,
            IReadOnlyDictionary<FineCell, int> bodies, IReadOnlyDictionary<FineCell, int> physicalObstacles, Func<FineCell, bool> known)
        {
            long dx = (long)to.X - from.X;
            long dy = (long)to.Y - from.Y;
            int sx = Math.Sign(dx);
            int sy = Math.Sign(dy);
            long xDenominator = 2 * Math.Abs(dx);
            long yDenominator = 2 * Math.Abs(dy);
            long xNumerator = 1;
            long yNumerator = 1;
            long entry = 0;
            long entryDenominator = 1;
            var cell = from;

            while (!cell.Equals(to))
            {
                long order = sx == 0 ? 1 : sy == 0 ? -1 :
                    xNumerator * yDenominator - yNumerator * xDenominator;
                long exit = order <= 0 ? xNumerator : yNumerator;
                long exitDenominator = order <= 0 ? xDenominator : yDenominator;
                if (Blocked(cell, entry, entryDenominator, exit, exitDenominator)) return false;

                if (order == 0)
                {
                    var acrossX = cell.Offset(sx, 0);
                    var acrossY = cell.Offset(0, sy);
                    var diagonal = cell.Offset(sx, sy);
                    if (!floor.OpenFace(cell, acrossX) || !floor.OpenFace(cell, acrossY) ||
                        !floor.OpenFace(acrossX, diagonal) || !floor.OpenFace(acrossY, diagonal) ||
                        Blocked(acrossX, exit, exitDenominator, exit, exitDenominator) ||
                        Blocked(acrossY, exit, exitDenominator, exit, exitDenominator)) return false;
                    cell = diagonal;
                }
                else
                {
                    var next = order < 0 ? cell.Offset(sx, 0) : cell.Offset(0, sy);
                    if (!floor.OpenFace(cell, next)) return false;
                    cell = next;
                }

                if (order <= 0) xNumerator += 2;
                if (order >= 0) yNumerator += 2;
                entry = exit;
                entryDenominator = exitDenominator;
            }
            return true;

            bool Blocked(FineCell candidate, long begin, long beginDenominator, long end, long endDenominator)
            {
                if (candidate.Equals(from) || candidate.Equals(to)) return false;
                if (known?.Invoke(candidate) == false || !floor.Contains(candidate)) return true;
                int height = 0;
                physicalObstacles?.TryGetValue(candidate, out height);
                if (attack.Delivery != FineDeliveryKind.Manifested && bodies.TryGetValue(candidate, out int bodyHeight))
                    height = Math.Max(height, bodyHeight);
                if (height <= 0) return false;
                if (attack.Delivery == FineDeliveryKind.Melee) return true;
                long delta = (long)attack.TargetHeightQuarterFeet - attack.SourceHeightQuarterFeet;
                long t = delta >= 0 ? begin : end;
                long denominator = delta >= 0 ? beginDenominator : endDenominator;
                return checked(((long)attack.SourceHeightQuarterFeet - height) * denominator + delta * t) <= 0;
            }
        }
    }
}
