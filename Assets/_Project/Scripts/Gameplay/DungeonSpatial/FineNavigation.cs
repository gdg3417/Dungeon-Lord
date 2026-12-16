using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal static class FineNavigation
    {
        private sealed class Candidate
        {
            internal FineCell Anchor;
            internal long Cost;
            internal FineMotion.Request First;
        }

        // Only caller-authorized geometry, occupancy and terrain enter scoring.
        // The actual motion authority independently checks the reserved sweep.
        internal static FineAccess FindNext(FineFloorGeometry floor, FineMotion.ActorDefinition actor,
            FineCell target, ISet<FineCell> observedBodies, ISet<FineCell> observedCorpses, ISet<FineCell> allowed,
            int cardinal, int diagonal, int corpsePercent, int maximumExpansions,
            out FineMotion.Request first, out int expansions)
        {
            if (maximumExpansions <= 0 || cardinal <= 0 || diagonal <= cardinal || corpsePercent < 100)
                throw new ArgumentException("fine.navigation.invalid_limits");

            first = default;
            expansions = 0;
            if (!floor.Fits(actor.Mask, actor.Anchor) ||
                !FineMotion.AllowsScope(floor, actor, actor.Mask.At(actor.Anchor)) || actor.Mask.At(actor.Anchor).Any(Blocked))
                return FineAccess.Unreachable;
            var frontier = new SortedSet<Candidate>(Comparer<Candidate>.Create((a, b) =>
                a.Cost == b.Cost ? a.Anchor.CompareTo(b.Anchor) : a.Cost.CompareTo(b.Cost)));
            frontier.Add(new Candidate { Anchor = actor.Anchor });
            var known = new Dictionary<FineCell, long> { { actor.Anchor, 0 } };
            while (frontier.Count > 0)
            {
                if (expansions == maximumExpansions) return FineAccess.WorkExhausted;
                expansions++;
                var current = frontier.Min;
                frontier.Remove(current);
                if (known[current.Anchor] != current.Cost) continue;
                if (current.Anchor.Equals(target))
                {
                    first = current.First;
                    return FineAccess.Reachable;
                }
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    var action = new FineMotion.Request(actor.Id, dx, dy);
                    if (!FineMotion.TrySweep(floor, actor, current.Anchor, actor.Mask, actor.Orientation, action, out var swept))
                        continue;
                    if (swept.Any(Blocked)) continue;
                    var next = current.Anchor.Offset(dx, dy);
                    int distance = dx != 0 && dy != 0 ? diagonal : cardinal;
                    long cost = checked(current.Cost + (long)distance * (swept.Overlaps(observedCorpses) ? corpsePercent : 100));
                    if (known.TryGetValue(next, out long best) && best <= cost) continue;
                    known[next] = cost;
                    frontier.Add(new Candidate { Anchor = next, Cost = cost, First = current.Cost == 0
                        ? action : current.First });
                }
            }
            return FineAccess.Unreachable;

            bool Blocked(FineCell cell) => observedBodies.Contains(cell) || (allowed != null && !allowed.Contains(cell));
        }
    }
}
