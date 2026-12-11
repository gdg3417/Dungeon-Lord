using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal enum FineReturnProgress
    {
        Started, EventsPending, ArrivedAtEntrance, Wiped, IncompleteEvidence,
        Blocked, Computing, StorageExhausted, PlanFound
    }

    /// <summary>Protected return driver. The inverse list is a cache. FineMotion owns authoritative poses and deadlines.</summary>
    internal sealed class FineWithdrawal
    {
        private readonly FineFloorGeometry floor;
        private readonly FineMotion motion;
        private readonly FineReturnAtlas atlas;
        private readonly int cacheCapacity;
        private readonly List<FineMotion.Arrival> walked = new List<FineMotion.Arrival>();
        private readonly Dictionary<string, int> quietCuts = new Dictionary<string, int>(StringComparer.Ordinal);
        private bool returning;
        private bool drainingOutward;
        private bool inverseInFlight;
        private FineReturnSearch repair;
        private FineMotion.Request[] plan = Array.Empty<FineMotion.Request>();
        private int cursor;
        private bool plannedStepInFlight;
        private FineMotion.ActorDefinition[] quietRoster;
        private long quietRevision = -1;

        internal int WitnessSteps => walked.Count;
        internal int RepairExpansions { get; private set; }
        internal int RequiredRouteFacts => atlas.RequiredFacts;
        internal int CompletedExcursions => atlas.CompletedExcursions;
        internal int SearchStates => repair?.RetainedStates ?? 0;
        internal int PeakSearchStates { get; private set; }
        internal int PeakSearchFrontier { get; private set; }
        internal int DiscardedCacheSteps { get; private set; }

        internal FineWithdrawal(FineFloorGeometry floor, FineMotion motion, int maximumCachedSteps)
        {
            if (maximumCachedSteps <= 0) throw new ArgumentOutOfRangeException(nameof(maximumCachedSteps));
            this.floor = floor;
            this.motion = motion;
            cacheCapacity = maximumCachedSteps;
            if (motion.PendingMovements != 0) throw new ArgumentException("fine.withdrawal.admission_not_quiet");
            atlas = new FineReturnAtlas(floor, motion.InspectCommitted());
            RememberCut();
        }

        internal FineReturnProgress StartOrdinary(params FineMotion.Request[] requests)
        {
            if (returning) throw new InvalidOperationException("fine.withdrawal.already_protected");
            return motion.Start(requests).Length > 0 ? FineReturnProgress.Started : FineReturnProgress.Blocked;
        }

        internal FineMotion.Arrival[] Advance()
        {
            var arrivals = motion.CompleteNext();
            if (!returning || drainingOutward)
            {
                foreach (var arrival in arrivals)
                {
                    if (!arrival.Adventurer) continue;
                    atlas.Record(arrival);
                    if (walked.Count == cacheCapacity)
                    {
                        walked.RemoveAt(0);
                        quietCuts.Clear();
                        DiscardedCacheSteps = checked(DiscardedCacheSteps + 1);
                    }
                    walked.Add(arrival);
                }
                if (motion.NextDeadline == null) RememberCut();
            }
            else
            {
                if (inverseInFlight && arrivals.Any(arrival => arrival.Id == walked[walked.Count - 1].Id))
                {
                    walked.RemoveAt(walked.Count - 1);
                    inverseInFlight = false;
                }
                if (plannedStepInFlight && arrivals.Any(arrival => arrival.Id == plan[cursor].Id))
                {
                    cursor++;
                    plannedStepInFlight = false;
                }
            }
            return arrivals;
        }

        private void RememberCut()
        {
            // Pose equivalence alone is insufficient. The atlas revision covers visited
            // seams and excursion boundaries. Trap receipts live in the motion authority.
            var key = atlas.Revision.ToString(CultureInfo.InvariantCulture) + "|" +
                string.Concat(motion.InspectCommitted().Where(actor => actor.Adventurer).Select(actor =>
                    actor.Id.Length.ToString(CultureInfo.InvariantCulture) + ":" + actor.Id + ":" +
                    PoseKey(actor.Anchor) + ":" + actor.Orientation.ToString(CultureInfo.InvariantCulture) + ":" +
                    string.Join("/", actor.Mask.Offsets.Select(PoseKey)) + ";"));
            if (quietCuts.TryGetValue(key, out int earlier))
            {
                walked.RemoveRange(earlier, walked.Count - earlier);
                foreach (var stale in quietCuts.Where(cut => cut.Value > earlier).Select(cut => cut.Key).ToArray())
                    quietCuts.Remove(stale);
            }
            else
            {
                // Bound auxiliary cuts separately from route evidence and the exact event stream.
                if (quietCuts.Count >= cacheCapacity) quietCuts.Clear();
                quietCuts.Add(key, walked.Count);
            }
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

        internal FineReturnProgress Continue(int work, int stateCapacity = 4096)
        {
            if (!returning || work <= 0 || stateCapacity <= 0)
                throw new InvalidOperationException("fine.withdrawal.invalid_continuation");
            // Reached contacts, including the last entrant's explicitly suppressed
            // receipt after death, remain due before a return/wipe boundary.
            if (motion.NextDeadline.HasValue) return FineReturnProgress.EventsPending;
            drainingOutward = false;
            inverseInFlight = false;
            plannedStepInFlight = false;

            if (quietRoster == null || quietRevision != motion.Revision)
            {
                quietRoster = motion.InspectQuiet();
                quietRevision = motion.Revision;
            }
            var roster = quietRoster;
            var survivors = roster.Where(actor => actor.Adventurer).ToArray();
            if (survivors.Length == 0) return FineReturnProgress.Wiped;
            if (floor.EntranceRegion != null && survivors.All(InEntrance)) return FineReturnProgress.ArrivedAtEntrance;

            walked.RemoveAll(step => motion.Health(step.Id) == 0);
            if (cursor < plan.Length && StartPlanned()) return FineReturnProgress.Started;
            plan = Array.Empty<FineMotion.Request>();
            cursor = 0;

            if (floor.EntranceRegion == null || !survivors.All(actor => atlas.KnowsEntrance(actor.Id)))
                return ContinuePartialWitness(work, stateCapacity, roster);

            if (repair == null || repair.Revision != motion.Revision)
            {
                // A zero-defender-movement inverse is fast only if its complete
                // suffix has been checked through authentic all-survivor entrance.
                if (TryCertifyCachedInverse(roster, out plan))
                {
                    walked.Clear();
                    return StartPlanned() ? FineReturnProgress.Started : FineReturnProgress.IncompleteEvidence;
                }
                var moving = new HashSet<string>(roster.Where(actor => actor.Adventurer ||
                    (actor.Station != null && atlas.KnowsRegion(actor.Station))).Select(actor => actor.Id), StringComparer.Ordinal);
                repair = new FineReturnSearch(floor, motion, atlas, roster, moving);
            }
            var result = Slice(work, stateCapacity, out var replacement);
            if (result != FineReturnProgress.PlanFound) return result;
            plan = replacement;
            walked.Clear();
            return StartPlanned() ? FineReturnProgress.Started : FineReturnProgress.IncompleteEvidence;
        }

        private bool InEntrance(FineMotion.ActorDefinition actor) =>
            floor.EntranceRegion != null && floor.Fits(actor.Mask, actor.Anchor) &&
            actor.Mask.At(actor.Anchor).All(cell => floor.Region(cell) == floor.EntranceRegion);

        private bool StartPlanned()
        {
            if (cursor >= plan.Length || motion.Health(plan[cursor].Id) == 0 ||
                motion.Start(new[] { plan[cursor] }).Length != 1) return false;
            plannedStepInFlight = true;
            return true;
        }

        private FineReturnProgress ContinuePartialWitness(int work, int stateCapacity, FineMotion.ActorDefinition[] roster)
        {
            // A retained local trace may still be exercised when admission never
            // witnessed an entrance. That cut can never prove extraction.
            if (walked.Count == 0) return FineReturnProgress.IncompleteEvidence;
            var step = walked[walked.Count - 1];
            var request = step.Inverse();
            var actor = roster.Single(item => item.Id == step.Id);
            if (!actor.Anchor.Equals(step.After) ||
                !FineMotion.TrySweep(floor, actor, actor.Anchor, actor.Mask, actor.Orientation, request, out var sweep) ||
                !atlas.Allows(actor.Id, actor.Anchor, actor.Mask, request, sweep))
            {
                walked.RemoveAt(walked.Count - 1);
                return FineReturnProgress.Computing;
            }

            var blockers = roster.Where(item => item.Id != step.Id &&
                item.Mask.At(item.Anchor).Any(sweep.Contains)).ToArray();
            if (blockers.Length == 0)
            {
                repair = null;
                inverseInFlight = motion.Start(new[] { request }).Length == 1;
                return inverseInFlight ? FineReturnProgress.Started : FineReturnProgress.Blocked;
            }
            if (blockers.Any(item => item.Adventurer || item.Station == null)) return FineReturnProgress.IncompleteEvidence;

            if (repair == null || repair.Revision != motion.Revision)
            {
                var stations = new HashSet<string>(blockers.Select(item => item.Station), StringComparer.Ordinal);
                var movers = new HashSet<string>(roster.Where(item => !item.Adventurer && stations.Contains(item.Station))
                    .Select(item => item.Id), StringComparer.Ordinal);
                repair = new FineReturnSearch(floor, motion, atlas, roster, movers, sweep);
            }
            var result = Slice(work, stateCapacity, out var yields);
            if (result != FineReturnProgress.PlanFound) return result;
            plan = yields;
            return StartPlanned() ? FineReturnProgress.Started : FineReturnProgress.IncompleteEvidence;
        }

        private FineReturnProgress Slice(int work, int stateCapacity, out FineMotion.Request[] replacement)
        {
            int previous = repair.Expansions;
            var result = repair.Slice(work, stateCapacity, out replacement);
            RepairExpansions = checked(RepairExpansions + repair.Expansions - previous);
            PeakSearchStates = Math.Max(PeakSearchStates, repair.RetainedStates);
            PeakSearchFrontier = Math.Max(PeakSearchFrontier, repair.PeakFrontier);
            if (result == FineReturnProgress.PlanFound) repair = null;
            return result;
        }

        private bool TryCertifyCachedInverse(FineMotion.ActorDefinition[] roster, out FineMotion.Request[] result)
        {
            result = Array.Empty<FineMotion.Request>();
            if (walked.Count == 0) return false;
            var poses = roster.ToDictionary(actor => actor.Id, StringComparer.Ordinal);
            var occupied = new HashSet<FineCell>(roster.SelectMany(actor => actor.Mask.At(actor.Anchor)));
            var candidate = new List<FineMotion.Request>();
            for (int i = walked.Count - 1; i >= 0; i--)
            {
                var step = walked[i];
                var actor = poses[step.Id];
                var request = step.Inverse();
                occupied.ExceptWith(actor.Mask.At(actor.Anchor));
                if (!actor.Anchor.Equals(step.After) ||
                    !FineMotion.TrySweep(floor, actor, actor.Anchor, actor.Mask, actor.Orientation, request, out var sweep) ||
                    sweep.Overlaps(occupied) || !atlas.Allows(actor.Id, actor.Anchor, actor.Mask, request, sweep)) return false;
                var mask = request.Turn == null ? actor.Mask : request.Turn.After;
                poses[actor.Id] = new FineMotion.ActorDefinition(actor.Id, step.Before, mask, actor.DryFeetPerSecond,
                    actor.Health, actor.TrapExpertise, actor.RolePriority, actor.Visit, actor.Adventurer, actor.Station,
                    request.Turn?.To ?? actor.Orientation, actor.Turns);
                occupied.UnionWith(mask.At(step.Before));
                candidate.Add(request);
                if (poses.Values.Where(item => item.Adventurer).All(InEntrance))
                {
                    result = candidate.ToArray();
                    return true;
                }
            }
            return false;
        }
    }
}
