using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal enum FineReturnProgress { Started, EventsPending, ArrivedAtOrigin, Blocked, Computing, WitnessLimit }

    /// <summary>Isolated protected return driver. FineMotion remains the writer of poses and deadlines.</summary>
    internal sealed class FineWithdrawal
    {
        private readonly FineFloorGeometry floor;
        private readonly FineMotion motion;
        private readonly int maximumWitnessSteps;
        private readonly List<FineMotion.Arrival> walked = new List<FineMotion.Arrival>();
        private readonly Dictionary<string, int> quietCuts = new Dictionary<string, int>(StringComparer.Ordinal);
        private bool returning;
        private bool drainingOutward;
        private bool inverseInFlight;
        private RepairSearch repair;

        internal int WitnessSteps => walked.Count;
        internal int RepairExpansions { get; private set; }

        internal FineWithdrawal(FineFloorGeometry floor, FineMotion motion, int maximumWitnessSteps)
        {
            if (maximumWitnessSteps <= 0) throw new ArgumentOutOfRangeException(nameof(maximumWitnessSteps));
            this.floor = floor;
            this.motion = motion;
            this.maximumWitnessSteps = maximumWitnessSteps;
            if (motion.PendingMovements != 0) throw new ArgumentException("fine.withdrawal.admission_not_quiet");
            RememberCut();
        }

        internal FineReturnProgress StartOrdinary(params FineMotion.Request[] requests)
        {
            if (returning) throw new InvalidOperationException("fine.withdrawal.already_protected");
            if (walked.Count + (long)motion.PendingMovements + requests.Length > maximumWitnessSteps)
                return FineReturnProgress.WitnessLimit;
            return motion.Start(requests).Length > 0 ? FineReturnProgress.Started : FineReturnProgress.Blocked;
        }

        internal FineMotion.Arrival[] Advance()
        {
            var arrivals = motion.CompleteNext();
            if (!returning || drainingOutward)
            {
                walked.AddRange(arrivals.Where(arrival => arrival.Adventurer));
                if (arrivals.Any(arrival => arrival.Adventurer) && motion.PendingMovements == 0)
                    RememberCut();
            }
            else if (inverseInFlight && arrivals.Any(arrival => arrival.Id == walked[walked.Count - 1].Id))
            {
                walked.RemoveAt(walked.Count - 1);
                inverseInFlight = false;
            }
            return arrivals;
        }

        private void RememberCut()
        {
            // The atlas/geometry is immutable and this is pose evidence only. Trap
            // authorization and casualty history remain in the motion authority.
            // Defender state is deliberately absent from ordinary proof compaction.
            var key = string.Concat(motion.InspectCommitted().Where(actor => actor.Adventurer).Select(actor =>
                actor.Id.Length.ToString(CultureInfo.InvariantCulture) + ":" + actor.Id + ":" +
                PoseKey(actor.Anchor) + ":" + actor.Orientation.ToString(CultureInfo.InvariantCulture) + ":" +
                string.Join("/", actor.Mask.Offsets.Select(PoseKey)) + ";"));
            if (quietCuts.TryGetValue(key, out int earlier))
            {
                walked.RemoveRange(earlier, walked.Count - earlier);
                foreach (var stale in quietCuts.Where(cut => cut.Value > earlier).Select(cut => cut.Key).ToArray())
                    quietCuts.Remove(stale);
            }
            else quietCuts.Add(key, walked.Count);
        }

        private static string PoseKey(FineCell cell) => cell.X.ToString(CultureInfo.InvariantCulture) +
            "," + cell.Y.ToString(CultureInfo.InvariantCulture);

        internal void Begin()
        {
            if (returning) return;
            returning = true;
            drainingOutward = true;
            motion.HoldDefenders();
        }

        internal FineReturnProgress Continue(int maximumRepairExpansions)
        {
            if (!returning || maximumRepairExpansions <= 0)
                throw new InvalidOperationException("fine.withdrawal.invalid_continuation");
            // Drain already committed movement and interaction obligations ahead of a quiet proof cut.
            if (motion.NextDeadline.HasValue) return FineReturnProgress.EventsPending;
            drainingOutward = false;
            inverseInFlight = false;
            walked.RemoveAll(step => motion.Health(step.Id) == 0);
            if (walked.Count == 0) return FineReturnProgress.ArrivedAtOrigin;

            var step = walked[walked.Count - 1];
            var partyRequest = step.Inverse();
            var roster = motion.InspectQuiet();
            var actor = roster.Single(item => item.Id == step.Id);
            if (!actor.Anchor.Equals(step.After) ||
                !FineMotion.TrySweep(floor, actor.Anchor, actor.Mask, actor.Orientation, partyRequest, out var wanted))
                return FineReturnProgress.Blocked;

            var blockers = roster.Where(item => item.Id != step.Id &&
                item.Mask.At(item.Anchor).Any(wanted.Contains)).ToArray();
            if (blockers.Length == 0)
            {
                repair = null;
                inverseInFlight = motion.Start(new[] { partyRequest }).Length == 1;
                return inverseInFlight ? FineReturnProgress.Started : FineReturnProgress.Blocked;
            }
            if (blockers.Any(item => item.Adventurer || item.Station == null)) return FineReturnProgress.Blocked;

            if (repair == null || repair.Revision != motion.Revision)
                repair = new RepairSearch(floor, motion, roster, blockers, wanted);
            int previous = repair.Expansions;
            var result = repair.FindFirst(maximumRepairExpansions, out var yield);
            RepairExpansions = checked(RepairExpansions + repair.Expansions - previous);
            if (result != FineReturnProgress.Started) return result;
            repair = null;
            return motion.Start(new[] { yield }).Length == 1 ? FineReturnProgress.Started : FineReturnProgress.Blocked;
        }

        private sealed class RepairSearch
        {
            private sealed class Node
            {
                internal FineCell[] Poses;
                internal FineMask[] Masks;
                internal int[] Orientations;
                internal long Distance;
                internal long Order;
                internal FineMotion.Request First;
            }

            private readonly FineFloorGeometry floor;
            private readonly FineMotion motion;
            private readonly FineMotion.ActorDefinition[] movers;
            private readonly HashSet<FineCell> fixedCells;
            private readonly ISet<FineCell> wanted;
            private readonly SortedSet<Node> queue = new SortedSet<Node>(Comparer<Node>.Create((a, b) =>
                a.Distance == b.Distance ? a.Order.CompareTo(b.Order) : a.Distance.CompareTo(b.Distance)));
            private readonly Dictionary<string, long> costs = new Dictionary<string, long>(StringComparer.Ordinal);
            private long ordinal;
            internal long Revision { get; }
            internal int Expansions { get; private set; }

            internal RepairSearch(FineFloorGeometry floor, FineMotion motion, FineMotion.ActorDefinition[] roster,
                FineMotion.ActorDefinition[] blockers, ISet<FineCell> wanted)
            {
                this.floor = floor;
                this.motion = motion;
                this.wanted = wanted;
                Revision = motion.Revision;
                var stations = new HashSet<string>(blockers.Select(actor => actor.Station), StringComparer.Ordinal);
                movers = roster.Where(actor => !actor.Adventurer && stations.Contains(actor.Station)).ToArray();
                var moverIds = new HashSet<string>(movers.Select(actor => actor.Id), StringComparer.Ordinal);
                fixedCells = new HashSet<FineCell>(roster.Where(actor => !moverIds.Contains(actor.Id))
                    .SelectMany(actor => actor.Mask.At(actor.Anchor)));
                Enqueue(new Node { Poses = movers.Select(actor => actor.Anchor).ToArray(),
                    Masks = movers.Select(actor => actor.Mask).ToArray(),
                    Orientations = movers.Select(actor => actor.Orientation).ToArray() });
            }

            internal FineReturnProgress FindFirst(int budget, out FineMotion.Request first)
            {
                first = default;
                while (queue.Count > 0 && budget-- > 0)
                {
                    var node = queue.Min;
                    queue.Remove(node);
                    Expansions++;
                    if (node.Distance != costs[Key(node)]) continue;
                    if (!node.Masks.Where((mask, index) => mask.At(node.Poses[index]).Any(wanted.Contains)).Any())
                    {
                        first = node.First;
                        return FineReturnProgress.Started;
                    }

                    for (int index = 0; index < movers.Length; index++)
                    {
                        var actor = movers[index];
                        var anchor = node.Poses[index];
                        var occupied = new HashSet<FineCell>(fixedCells);
                        for (int other = 0; other < movers.Length; other++)
                            if (other != index) occupied.UnionWith(node.Masks[other].At(node.Poses[other]));

                        foreach (var action in Actions(actor, node.Orientations[index]))
                        {
                            if (!FineMotion.TrySweep(floor, anchor, node.Masks[index], node.Orientations[index], action, out var sweep) ||
                                sweep.Overlaps(occupied) || sweep.Any(cell => floor.Region(cell) != actor.Station))
                                continue;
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
                            Enqueue(new Node { Poses = poses, Masks = masks, Orientations = orientations,
                                Distance = checked(node.Distance + motion.Distance(action.Dx, action.Dy)),
                                First = node.Distance == 0 ? action : node.First });
                        }
                    }
                }
                return queue.Count == 0 ? FineReturnProgress.Blocked : FineReturnProgress.Computing;
            }

            private void Enqueue(Node node)
            {
                string key = Key(node);
                if (costs.TryGetValue(key, out long prior) && prior <= node.Distance) return;
                costs[key] = node.Distance;
                node.Order = checked(ordinal++);
                queue.Add(node);
            }

            private static IEnumerable<FineMotion.Request> Actions(FineMotion.ActorDefinition actor, int orientation)
            {
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (dx != 0 || dy != 0) yield return new FineMotion.Request(actor.Id, dx, dy);
                foreach (var turn in actor.Turns.Where(turn => turn.From == orientation).OrderBy(turn => turn.To))
                    yield return new FineMotion.Request(actor.Id, turn);
            }

            private static string Key(Node node) => string.Join("|", node.Poses.Select((pose, index) =>
                PoseKey(pose) + "," + node.Orientations[index].ToString(CultureInfo.InvariantCulture)));
        }
    }
}
