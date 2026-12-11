using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>Certifies one candidate pack and its ordered approach without changing occupancy.</summary>
    internal static class FineRegrouping
    {
        internal static FineAccess Certify(FineFloorGeometry floor, FineMotion.ActorDefinition[] roster,
            IReadOnlyDictionary<string, FineCell> targets, string destination, int expansionBudget,
            out FineMotion.Request[] steps, out int expansions, ISet<FineCell> scope = null)
        {
            if (expansionBudget <= 0) throw new ArgumentOutOfRangeException(nameof(expansionBudget));
            steps = Array.Empty<FineMotion.Request>();
            expansions = 0;
            var candidates = roster.OrderBy(actor => actor.Id, StringComparer.Ordinal).ToArray();
            if (targets.Count != candidates.Length || candidates.Any(actor => !targets.ContainsKey(actor.Id)))
                return FineAccess.Unreachable;
            var packing = new HashSet<FineCell>();
            foreach (var actor in candidates)
                if (!floor.Fits(actor.Mask, targets[actor.Id]) || actor.Mask.At(targets[actor.Id]).Any(cell =>
                        floor.Region(cell) != destination || !InScope(cell) || !packing.Add(cell)))
                    return FineAccess.Unreachable;

            var poses = candidates.ToDictionary(actor => actor.Id, actor => actor.Anchor, StringComparer.Ordinal);
            var occupied = new HashSet<FineCell>();
            foreach (var actor in candidates)
                if (!floor.Fits(actor.Mask, actor.Anchor) ||
                    actor.Mask.At(actor.Anchor).Any(cell => !InScope(cell) || !occupied.Add(cell)))
                    return FineAccess.Unreachable;
            var plan = new List<FineMotion.Request>();
            foreach (var actor in candidates)
            {
                var start = poses[actor.Id];
                var target = targets[actor.Id];
                occupied.ExceptWith(actor.Mask.At(start));
                var queue = new Queue<FineCell>();
                var previous = new Dictionary<FineCell, FineCell> { { start, start } };
                queue.Enqueue(start);
                while (queue.Count > 0 && !previous.ContainsKey(target))
                {
                    if (expansions == expansionBudget) return FineAccess.WorkExhausted;
                    expansions++;
                    var anchor = queue.Dequeue();
                    for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (Math.Abs(dx) + Math.Abs(dy) != 1) continue;
                        var next = anchor.Offset(dx, dy);
                        if (previous.ContainsKey(next) || !floor.CanStep(actor.Mask, anchor, dx, dy) ||
                            FineTranslation.ExposedCells(actor.Mask, anchor, dx, dy)
                                .Any(cell => !InScope(cell) || occupied.Contains(cell))) continue;
                        previous.Add(next, anchor);
                        queue.Enqueue(next);
                    }
                }
                if (!previous.ContainsKey(target)) return FineAccess.Unreachable;
                var reverse = new List<FineMotion.Request>();
                for (var current = target; !current.Equals(start); current = previous[current])
                {
                    var origin = previous[current];
                    reverse.Add(new FineMotion.Request(actor.Id, current.X - origin.X, current.Y - origin.Y));
                }

                reverse.Reverse();
                plan.AddRange(reverse);
                occupied.UnionWith(actor.Mask.At(target));
            }

            steps = plan.ToArray();
            return FineAccess.Reachable;

            bool InScope(FineCell cell) => scope == null || scope.Contains(cell);
        }
    }
}
