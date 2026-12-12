using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>Resumable least estimated travel-time search for one physical body.</summary>
    internal sealed class FineReturnSearch
    {
        internal readonly struct Step
        {
            internal readonly FineCell From;
            internal readonly int Orientation;
            internal readonly FineMotion.Request Request;

            internal Step(FineCell from, int orientation, FineMotion.Request request)
            {
                From = from;
                Orientation = orientation;
                Request = request;
            }
        }

        private sealed class Node
        {
            internal FineCell Anchor;
            internal int Orientation;
            internal FineMask Mask;
            internal long Cost;
            internal Node Previous;
            internal FineMotion.Request Action;
        }

        private readonly FineFloorGeometry floor;
        private readonly FineMotion motion;
        private readonly FineMotion.ActorDefinition actor;
        private readonly ISet<FineCell> observedCorpses;
        private readonly Func<FineCell, FineMask, bool> goal;
        private readonly Func<FineCell, FineMask, FineMotion.Request, ISet<FineCell>, bool> allowed;
        private readonly SortedSet<Node> queue = new SortedSet<Node>(Comparer<Node>.Create(Compare));
        private readonly Dictionary<(FineCell, int), Node> known = new Dictionary<(FineCell, int), Node>();
        private readonly Stack<Step> ordered = new Stack<Step>();
        private IEnumerator<Node> successors;
        private Node pending;
        private Node reconstruct;

        internal int Expansions { get; private set; }
        internal int RetainedStates => known.Count;
        internal int PeakFrontier { get; private set; }

        internal FineReturnSearch(FineFloorGeometry floor, FineMotion motion, FineMotion.ActorDefinition actor,
            Func<FineCell, FineMask, bool> goal,
            Func<FineCell, FineMask, FineMotion.Request, ISet<FineCell>, bool> allowed, ISet<FineCell> observedCorpses)
        {
            this.floor = floor;
            this.motion = motion;
            this.actor = actor;
            this.goal = goal;
            this.allowed = allowed;
            this.observedCorpses = observedCorpses;
            Add(new Node { Anchor = actor.Anchor, Orientation = actor.Orientation, Mask = actor.Mask });
        }

        internal FineReturnProgress Slice(ref int work, int stateCapacity, out Step[] plan)
        {
            plan = Array.Empty<Step>();
            if (known.Count > stateCapacity) return FineReturnProgress.StorageExhausted;
            while (true)
            {
                if (reconstruct != null)
                {
                    while (reconstruct.Previous != null && work > 0)
                    {
                        work--;
                        ordered.Push(new Step(reconstruct.Previous.Anchor, reconstruct.Previous.Orientation, reconstruct.Action));
                        reconstruct = reconstruct.Previous;
                    }
                    if (reconstruct.Previous != null) return FineReturnProgress.Computing;
                    plan = ordered.ToArray();
                    return FineReturnProgress.PlanFound;
                }
                if (work == 0) return FineReturnProgress.Computing;
                if (successors != null)
                {
                    if (pending == null && successors.MoveNext()) pending = successors.Current;
                    if (pending != null)
                    {
                        var key = (pending.Anchor, pending.Orientation);
                        if (!known.TryGetValue(key, out var old) && known.Count >= stateCapacity)
                            return FineReturnProgress.StorageExhausted;
                        work--;
                        if (old == null || pending.Cost < old.Cost)
                        {
                            if (old != null) queue.Remove(old);
                            Add(pending);
                        }
                        pending = null;
                        continue;
                    }
                    successors.Dispose();
                    successors = null;
                }
                if (queue.Count == 0) return FineReturnProgress.Blocked;
                work--;
                var node = queue.Min;
                queue.Remove(node);
                Expansions = checked(Expansions + 1);
                if (goal(node.Anchor, node.Mask))
                {
                    reconstruct = node;
                    continue;
                }
                successors = Successors(node).GetEnumerator();
            }
        }

        private IEnumerable<Node> Successors(Node node)
        {
            foreach (var action in Actions(node.Orientation))
            {
                if (!FineMotion.TrySweep(floor, actor, node.Anchor, node.Mask, node.Orientation, action, out var sweep) ||
                    !allowed(node.Anchor, node.Mask, action, sweep)) continue;
                yield return new Node
                {
                    Anchor = node.Anchor.Offset(action.Dx, action.Dy),
                    Orientation = action.Turn?.To ?? node.Orientation,
                    Mask = action.Turn?.After ?? node.Mask,
                    Cost = checked(node.Cost + motion.TravelNumerator(action, sweep, observedCorpses)),
                    Previous = node,
                    Action = action
                };
            }
        }

        private IEnumerable<FineMotion.Request> Actions(int orientation)
        {
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                if (dx != 0 || dy != 0) yield return new FineMotion.Request(actor.Id, dx, dy);
            foreach (var turn in actor.Turns.Where(turn => turn.From == orientation).OrderBy(turn => turn.To))
                yield return new FineMotion.Request(actor.Id, turn);
        }

        private void Add(Node node)
        {
            known[(node.Anchor, node.Orientation)] = node;
            queue.Add(node);
            PeakFrontier = Math.Max(PeakFrontier, queue.Count);
        }

        private static int Compare(Node a, Node b)
        {
            int cost = a.Cost.CompareTo(b.Cost);
            if (cost != 0) return cost;
            int cell = a.Anchor.CompareTo(b.Anchor);
            return cell != 0 ? cell : a.Orientation.CompareTo(b.Orientation);
        }
    }
}
