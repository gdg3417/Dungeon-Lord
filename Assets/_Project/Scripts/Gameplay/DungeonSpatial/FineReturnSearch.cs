using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>Resumable search from an immutable quiet cut. No proposed motion is executed here.</summary>
    internal sealed class FineReturnSearch
    {
        private sealed class Node
        {
            internal FineCell[] Poses;
            internal FineMask[] Masks;
            internal int[] Orientations;
            internal long DefenderDistance;
            internal long PartyDistance;
            internal long Order;
            internal string Key;
            internal Node Previous;
            internal FineMotion.Request Action;
        }

        private readonly FineFloorGeometry floor;
        private readonly FineMotion motion;
        private readonly FineReturnAtlas atlas;
        private readonly FineMotion.ActorDefinition[] movers;
        private readonly HashSet<FineCell> fixedCells;
        private readonly ISet<FineCell> inverseSweep;
        private readonly SortedSet<Node> queue = new SortedSet<Node>(Comparer<Node>.Create(Compare));
        private readonly Dictionary<string, Node> known = new Dictionary<string, Node>(StringComparer.Ordinal);
        private IEnumerator<Node> successors;
        private Node pending;
        private Node reconstruct;
        private readonly Stack<FineMotion.Request> ordered = new Stack<FineMotion.Request>();
        private long order;
        internal long Revision { get; }
        internal int Expansions { get; private set; }
        internal int RetainedStates => known.Count;
        internal int PeakFrontier { get; private set; }

        internal FineReturnSearch(FineFloorGeometry floor, FineMotion motion, FineReturnAtlas atlas,
            FineMotion.ActorDefinition[] roster, ISet<string> movingIds, ISet<FineCell> inverseSweep = null)
        {
            this.floor = floor;
            this.motion = motion;
            this.atlas = atlas;
            this.inverseSweep = inverseSweep;
            Revision = motion.Revision;
            movers = roster.Where(actor => movingIds.Contains(actor.Id)).ToArray();
            fixedCells = new HashSet<FineCell>(roster.Where(actor => !movingIds.Contains(actor.Id))
                .SelectMany(actor => actor.Mask.At(actor.Anchor)));
            Add(new Node {
                Poses = movers.Select(actor => actor.Anchor).ToArray(),
                Masks = movers.Select(actor => actor.Mask).ToArray(),
                Orientations = movers.Select(actor => actor.Orientation).ToArray()
            });
        }

        internal FineReturnProgress Slice(int work, int stateCapacity, out FineMotion.Request[] plan)
        {
            plan = Array.Empty<FineMotion.Request>();
            if (known.Count > stateCapacity) return FineReturnProgress.StorageExhausted;
            while (true)
            {
                if (reconstruct != null)
                {
                    while (reconstruct.Previous != null && work > 0)
                    {
                        work--;
                        ordered.Push(reconstruct.Action);
                        reconstruct = reconstruct.Previous;
                    }
                    if (reconstruct.Previous != null) return FineReturnProgress.Computing;
                    plan = ordered.ToArray();
                    return FineReturnProgress.PlanFound;
                }
                if (successors != null)
                {
                    // Keep the exact blocked candidate and iterator when storage fills.
                    // Budget changes never change tie order or advance elapsed time.
                    if (work == 0) return FineReturnProgress.Computing;
                    if (pending == null && successors.MoveNext()) pending = successors.Current;
                    if (pending != null)
                    {
                        pending.Key = pending.Key ?? Key(pending);
                        if (!known.TryGetValue(pending.Key, out var existing) && known.Count >= stateCapacity)
                            return FineReturnProgress.StorageExhausted;
                        work--;
                        if (existing == null || CompareCost(pending, existing) < 0)
                        {
                            if (existing != null) queue.Remove(existing);
                            Add(pending);
                        }
                        pending = null;
                        continue;
                    }
                    successors.Dispose();
                    successors = null;
                }

                if (queue.Count == 0) return FineReturnProgress.Blocked;
                if (work == 0) return FineReturnProgress.Computing;
                work--;
                var node = queue.Min;
                queue.Remove(node);
                Expansions++;
                if (Goal(node))
                {
                    reconstruct = node;
                    continue;
                }
                successors = Successors(node).GetEnumerator();
            }
        }

        private bool Goal(Node node)
        {
            for (int i = 0; i < movers.Length; i++)
            {
                var body = node.Masks[i].At(node.Poses[i]);
                if (inverseSweep != null)
                {
                    if (body.Any(inverseSweep.Contains)) return false;
                }
                else if (movers[i].Adventurer && body.Any(cell => floor.Region(cell) != floor.EntranceRegion))
                    return false;
            }
            return true;
        }

        private IEnumerable<Node> Successors(Node node)
        {
            var occupied = new HashSet<FineCell>(fixedCells);
            for (int i = 0; i < movers.Length; i++) occupied.UnionWith(node.Masks[i].At(node.Poses[i]));
            for (int index = 0; index < movers.Length; index++)
            {
                var actor = movers[index];
                var anchor = node.Poses[index];
                var current = node.Masks[index];
                occupied.ExceptWith(current.At(anchor));
                foreach (var action in Actions(actor, node.Orientations[index]))
                {
                    if (!FineMotion.TrySweep(floor, anchor, current, node.Orientations[index], action, out var sweep) ||
                        sweep.Overlaps(occupied)) continue;
                    if (actor.Adventurer ? !atlas.Allows(actor.Id, anchor, current, action, sweep) :
                        sweep.Any(cell => floor.Region(cell) != actor.Station)) continue;

                    var poses = (FineCell[])node.Poses.Clone();
                    poses[index] = anchor.Offset(action.Dx, action.Dy);
                    var masks = node.Masks;
                    var orientations = node.Orientations;
                    if (action.Turn != null)
                    {
                        masks = (FineMask[])masks.Clone();
                        orientations = (int[])orientations.Clone();
                        masks[index] = action.Turn.After;
                        orientations[index] = action.Turn.To;
                    }
                    int distance = motion.Distance(action.Dx, action.Dy);
                    yield return new Node {
                        Poses = poses, Masks = masks, Orientations = orientations,
                        DefenderDistance = checked(node.DefenderDistance + (actor.Adventurer ? 0 : distance)),
                        PartyDistance = checked(node.PartyDistance + (actor.Adventurer ? distance : 0)),
                        Previous = node, Action = action
                    };
                }
                occupied.UnionWith(current.At(anchor));
            }
        }

        private void Add(Node node)
        {
            node.Key = node.Key ?? Key(node);
            node.Order = checked(order++);
            known[node.Key] = node;
            queue.Add(node);
            PeakFrontier = Math.Max(PeakFrontier, queue.Count);
        }

        private static IEnumerable<FineMotion.Request> Actions(FineMotion.ActorDefinition actor, int orientation)
        {
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                if (dx != 0 || dy != 0) yield return new FineMotion.Request(actor.Id, dx, dy);
            foreach (var turn in actor.Turns.Where(turn => turn.From == orientation).OrderBy(turn => turn.To))
                yield return new FineMotion.Request(actor.Id, turn);
        }

        private static int Compare(Node a, Node b)
        {
            int byCost = CompareCost(a, b);
            return byCost == 0 ? a.Order.CompareTo(b.Order) : byCost;
        }

        private static int CompareCost(Node a, Node b) => a.DefenderDistance == b.DefenderDistance
            ? a.PartyDistance.CompareTo(b.PartyDistance) : a.DefenderDistance.CompareTo(b.DefenderDistance);

        private static string Key(Node node) => string.Join("|", node.Poses.Select((pose, index) =>
            pose.X.ToString(CultureInfo.InvariantCulture) + "," + pose.Y.ToString(CultureInfo.InvariantCulture) +
            "," + node.Orientations[index].ToString(CultureInfo.InvariantCulture)));
    }
}
