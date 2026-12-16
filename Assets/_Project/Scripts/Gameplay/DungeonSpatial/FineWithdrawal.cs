using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal enum FineReturnProgress
    {
        Started, EventsPending, ArrivedAtEntrance, Wiped, IncompleteEvidence,
        Blocked, CoordinationPending, Computing, StorageExhausted, PlanFound
    }

    internal sealed class FineRetreatPolicy
    {
        internal const string ProtectedId = "retreat.protected";
        internal string Id => ProtectedId;
        internal int Version => 1;

        private FineRetreatPolicy() { }

        internal static FineRetreatPolicy Resolve(string id, int version)
        {
            if (id != ProtectedId || version != 1)
                throw new ArgumentException("fine.retreat.unsupported_policy");
            return new FineRetreatPolicy();
        }
    }

    /// <summary>Known-route retreat with timed individual movement and local cooperation.</summary>
    internal sealed class FineWithdrawal
    {
        private sealed class Job
        {
            internal FineMotion.ActorDefinition Actor;
            internal Func<FineCell, FineMask, bool> Goal;
            internal Func<FineCell, FineMask, FineMotion.Request, ISet<FineCell>, bool> Allows;
            internal bool Assistance;
        }

        private readonly FineFloorGeometry floor;
        private FineMotion motion;
        private FineReturnAtlas atlas;
        private Dictionary<string, FineReturnAtlas> personal = new Dictionary<string, FineReturnAtlas>(StringComparer.Ordinal);
        private Dictionary<string, HashSet<FineCell>> personalCorpses =
            new Dictionary<string, HashSet<FineCell>>(StringComparer.Ordinal);
        private HashSet<FineCell> observedCorpses = new HashSet<FineCell>();
        private Dictionary<string, FineCell[]> reachedDefenders =
            new Dictionary<string, FineCell[]>(StringComparer.Ordinal);
        private Dictionary<string, Queue<FineReturnSearch.Step>> paths =
            new Dictionary<string, Queue<FineReturnSearch.Step>>(StringComparer.Ordinal);
        private Queue<FineReturnSearch.Step> assistance;
        private bool returning;
        private HashSet<string> outwardTransitions = new HashSet<string>(StringComparer.Ordinal);
        private long planningRevision = -1;
        private FineMotion.ActorDefinition[] roster;
        private IEnumerator<Job> jobs;
        private Job current;
        private FineReturnSearch search;
        private bool coordinating;
        private FineReturnProgress? stalled;

        internal FineRetreatPolicy Policy { get; }
        internal int RouteFacts => atlas.Facts;
        internal int NavigationExpansions { get; private set; }
        internal int CooperationExpansions { get; private set; }
        internal int PeakSearchStates { get; private set; }
        internal int PeakSearchFrontier { get; private set; }
        internal int PeakPlannedSteps { get; private set; }

        internal FineWithdrawal(FineFloorGeometry floor, FineMotion motion, FineRetreatPolicy policy, bool attachToCommittedMotion = false)
        {
            Policy = policy ?? throw new ArgumentNullException(nameof(policy));
            this.floor = floor;
            this.motion = motion;
            if (!attachToCommittedMotion && motion.PendingMovements != 0) throw new ArgumentException("fine.withdrawal.admission_not_quiet");
            atlas = new FineReturnAtlas(floor, motion.InspectCommitted());
        }

        internal FineWithdrawal ForkCanonical(FineMotion replacement)
        {
            if (search != null) throw new InvalidOperationException("fine.retreat.unclosed_search");
            var copy = (FineWithdrawal)MemberwiseClone();
            copy.motion = replacement;
            copy.atlas = atlas.ForkCanonical();
            copy.personal = personal.ToDictionary(pair => pair.Key, pair => pair.Value.ForkCanonical(), StringComparer.Ordinal);
            copy.personalCorpses = personalCorpses.ToDictionary(pair => pair.Key, pair => new HashSet<FineCell>(pair.Value), StringComparer.Ordinal);
            copy.observedCorpses = new HashSet<FineCell>(observedCorpses);
            copy.reachedDefenders = reachedDefenders.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            copy.paths = paths.ToDictionary(pair => pair.Key, pair => new Queue<FineReturnSearch.Step>(pair.Value), StringComparer.Ordinal);
            copy.assistance = assistance == null ? null : new Queue<FineReturnSearch.Step>(assistance);
            copy.outwardTransitions = new HashSet<string>(outwardTransitions, StringComparer.Ordinal);
            copy.jobs = null;
            copy.current = null;
            copy.planningRevision = -1;
            return copy;
        }

        internal bool SameAs(FineWithdrawal other) => other != null && atlas.SameAs(other.atlas) &&
            returning == other.returning && outwardTransitions.SetEquals(other.outwardTransitions) &&
            observedCorpses.SetEquals(other.observedCorpses) &&
            personal.Count == other.personal.Count &&
            personal.All(pair => other.personal.TryGetValue(pair.Key, out var proof) && pair.Value.SameAs(proof)) &&
            personalCorpses.Count == other.personalCorpses.Count &&
            personalCorpses.All(pair => other.personalCorpses.TryGetValue(pair.Key, out var terrain) && pair.Value.SetEquals(terrain)) &&
            reachedDefenders.Keys.OrderBy(id => id, StringComparer.Ordinal)
                .SequenceEqual(other.reachedDefenders.Keys.OrderBy(id => id, StringComparer.Ordinal)) &&
            reachedDefenders.All(pair => pair.Value.SequenceEqual(other.reachedDefenders[pair.Key])) &&
            paths.Keys.OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(other.paths.Keys.OrderBy(id => id, StringComparer.Ordinal)) &&
            paths.All(pair => pair.Value.SequenceEqual(other.paths[pair.Key])) &&
            (assistance == null ? other.assistance == null : other.assistance != null && assistance.SequenceEqual(other.assistance));

        internal void WriteCanonicalProjection(System.IO.BinaryWriter writer)
        {
            if (search != null) throw new InvalidOperationException("fine.retreat.unclosed_search");
            writer.Write(Policy.Id); writer.Write(Policy.Version);
            writer.Write(returning);
            atlas.WriteCanonicalProjection(writer);
            writer.Write(outwardTransitions.Count);
            foreach (string transition in outwardTransitions.OrderBy(x => x, StringComparer.Ordinal)) writer.Write(transition);
            Cells(observedCorpses);
            writer.Write(personal.Count);
            foreach (var item in personal.OrderBy(x => x.Key, StringComparer.Ordinal))
            { writer.Write(item.Key); item.Value.WriteCanonicalProjection(writer); }
            writer.Write(personalCorpses.Count);
            foreach (var item in personalCorpses.OrderBy(x => x.Key, StringComparer.Ordinal))
            { writer.Write(item.Key); Cells(item.Value); }
            writer.Write(reachedDefenders.Count);
            foreach (var item in reachedDefenders.OrderBy(x => x.Key, StringComparer.Ordinal))
            { writer.Write(item.Key); Cells(item.Value); }
            writer.Write(paths.Count);
            foreach (var item in paths.OrderBy(x => x.Key, StringComparer.Ordinal))
            { writer.Write(item.Key); Steps(item.Value); }
            writer.Write(assistance != null);
            if (assistance != null) Steps(assistance);

            void Cell(FineCell cell) { writer.Write(cell.X); writer.Write(cell.Y); }
            void Cells(IEnumerable<FineCell> values)
            {
                var cells = values.OrderBy(c => c).ToArray();
                writer.Write(cells.Length);
                foreach (var cell in cells) Cell(cell);
            }
            void Steps(Queue<FineReturnSearch.Step> values)
            {
                writer.Write(values.Count);
                foreach (var step in values)
                {
                    Cell(step.From); writer.Write(step.Orientation); writer.Write(step.Request.Id);
                    writer.Write(step.Request.Dx); writer.Write(step.Request.Dy); writer.Write(step.Request.Turn?.To ?? -1);
                }
            }
        }

        internal byte[] CaptureConfirmedRoot()
        {
            if (jobs != null || search != null || current != null) throw new InvalidOperationException("fine.retreat.unclosed_search");
            return RunSimulation.RunCheckpointCodec.Bytes(writer =>
            {
                writer.Write(NavigationExpansions);
                writer.Write(CooperationExpansions);
                writer.Write(PeakSearchStates);
                writer.Write(PeakSearchFrontier);
                writer.Write(PeakPlannedSteps);
                WriteCanonicalProjection(writer);
            });
        }

        internal static FineWithdrawal RestoreRoot(byte[] bytes, SpatialSerializedInputLimits limits, FineFloorGeometry floor,
            FineMotion motion, FineRetreatPolicy expectedPolicy, IReadOnlyDictionary<string, FineMotion.ActorDefinition> profiles)
        {
            const string invalid = "fine.retreat.invalid_root";
            if (!limits.IsValid || bytes == null || bytes.Length > limits.MaximumInputBytes || floor == null ||
                motion == null || expectedPolicy == null || profiles == null) throw new InvalidDataException(invalid);
            using var reader = new BinaryReader(new MemoryStream(bytes, writable: false), new UTF8Encoding(false, true));
            var result = new FineWithdrawal(floor, motion, expectedPolicy, attachToCommittedMotion: true)
            {
                NavigationExpansions = NonNegative(), CooperationExpansions = NonNegative(),
                PeakSearchStates = NonNegative(), PeakSearchFrontier = NonNegative(), PeakPlannedSteps = NonNegative()
            };
            if (reader.ReadString() != expectedPolicy.Id || reader.ReadInt32() != expectedPolicy.Version)
                throw new InvalidDataException(invalid);
            result.returning = reader.ReadBoolean();
            result.atlas = FineReturnAtlas.ReadRoot(reader, floor, limits.MaximumCollectionRecords);

            int count = Count();
            for (int index = 0; index < count; index++)
            {
                string id = ReadActor(adventurer: true);
                if (!result.outwardTransitions.Add(id)) throw new InvalidDataException(invalid);
            }
            result.observedCorpses = new HashSet<FineCell>(Cells());
            count = Count();
            for (int index = 0; index < count; index++)
                result.personal.Add(ReadActor(adventurer: true), FineReturnAtlas.ReadRoot(reader, floor, limits.MaximumCollectionRecords));
            count = Count();
            for (int index = 0; index < count; index++)
                result.personalCorpses.Add(ReadActor(adventurer: true), new HashSet<FineCell>(Cells()));
            count = Count();
            for (int index = 0; index < count; index++)
                result.reachedDefenders.Add(ReadActor(adventurer: false), Cells());
            count = Count();
            for (int index = 0; index < count; index++)
            {
                string actor = ReadActor(adventurer: true);
                result.paths.Add(actor, Steps(actor));
            }
            if (reader.ReadBoolean()) result.assistance = Steps(null);
            if (!result.personal.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(result.personalCorpses.Keys) ||
                reader.BaseStream.Position != reader.BaseStream.Length || !bytes.AsSpan().SequenceEqual(result.CaptureConfirmedRoot()))
                throw new InvalidDataException(invalid);
            return result;

            int NonNegative()
            {
                int value = reader.ReadInt32();
                return value >= 0 ? value : throw new InvalidDataException(invalid);
            }

            int Count()
            {
                int count = NonNegative();
                return count <= limits.MaximumCollectionRecords ? count : throw new InvalidDataException(invalid);
            }

            string ReadActor(bool adventurer)
            {
                string id = reader.ReadString();
                if (!profiles.TryGetValue(id, out var body) || body.Adventurer != adventurer)
                    throw new InvalidDataException(invalid);
                return id;
            }

            FineCell Cell() => new FineCell(reader.ReadInt32(), reader.ReadInt32());

            FineCell[] Cells()
            {
                var values = new FineCell[Count()];
                for (int i = 0; i < values.Length; i++)
                {
                    values[i] = Cell();
                    if (!floor.Walkable(values[i]) || i > 0 && values[i - 1].CompareTo(values[i]) >= 0)
                        throw new InvalidDataException(invalid);
                }
                return values;
            }

            Queue<FineReturnSearch.Step> Steps(string owner)
            {
                int size = Count();
                var values = new Queue<FineReturnSearch.Step>(size);
                for (int i = 0; i < size; i++)
                {
                    var from = Cell();
                    int orientation = reader.ReadInt32();
                    string id = reader.ReadString();
                    int dx = reader.ReadInt32(), dy = reader.ReadInt32(), to = reader.ReadInt32();
                    if (owner != null && id != owner || !profiles.TryGetValue(id, out var profile))
                        throw new InvalidDataException(invalid);
                    var authored = profile.Turns.SingleOrDefault(turn => turn.From == orientation && turn.To == to);
                    if (to == -1 ? authored != null : authored == null || dx != 0 || dy != 0)
                        throw new InvalidDataException(invalid);
                    var mask = orientation == profile.Orientation ? profile.Mask :
                        profile.Turns.FirstOrDefault(turn => turn.To == orientation)?.After;
                    var request = authored == null ? new FineMotion.Request(id, dx, dy) : new FineMotion.Request(id, authored);
                    if (mask == null || !FineMotion.TrySweep(floor, profile, from, mask, orientation, request, out _))
                        throw new InvalidDataException(invalid);
                    values.Enqueue(new FineReturnSearch.Step(from, orientation, request));
                }
                return values;
            }
        }

        // A local search is not a terminal receipt. The foreground may retain an
        // unresolved retreat when its admitted local work allowance is exhausted.
        internal void CloseLocalSearch()
        {
            jobs?.Dispose();
            jobs = null;
            current = null;
            search = null;
        }

        internal void ObserveKnownConnection(FineCell from, FineCell to)
        {
            RequireOrdinary();
            atlas.ObserveConnection(from, to);
        }

        internal void ObserveKnownCorpse(FineCell cell)
        {
            RequireOrdinary();
            if (!motion.HasCorpse(cell)) throw new ArgumentException("fine.retreat.invalid_known_corpse");
            observedCorpses.Add(cell);
        }

        internal void ObservePrivate(string actor, IEnumerable<(FineCell A, FineCell B)> openings, IEnumerable<FineCell> corpses)
        {
            RequireOrdinary();
            var proof = atlas.ForkCanonical();
            foreach (var opening in openings.OrderBy(pair => pair.A).ThenBy(pair => pair.B))
                proof.ObserveConnection(opening.A, opening.B);
            personal.Add(actor, proof);
            var terrain = new HashSet<FineCell>(observedCorpses);
            terrain.UnionWith(corpses);
            personalCorpses.Add(actor, terrain);
        }

        private FineReturnAtlas ProofFor(string actor) => personal.TryGetValue(actor, out var proof) ? proof : atlas;

        internal FineReturnProgress StartOrdinary(params FineMotion.Request[] requests)
        {
            RequireOrdinary();
            return motion.Start(requests).Length > 0 ? FineReturnProgress.Started : FineReturnProgress.Blocked;
        }

        internal void Begin()
        {
            if (returning) return;
            returning = true;
            foreach (var actor in motion.InspectCommitted())
                if (actor.Adventurer && motion.InFlight(actor.Id)) outwardTransitions.Add(actor.Id);
            motion.HoldDefenders();
        }

        internal FineMotion.Arrival[] Advance()
        {
            var arrivals = motion.CompleteNext();
            RecordArrivals(arrivals);
            return arrivals;
        }

        internal void RecordArrivals(IReadOnlyList<FineMotion.Arrival> arrivals)
        {
            foreach (var arrival in arrivals)
            {
                if (!returning || outwardTransitions.Remove(arrival.Id)) ProofFor(arrival.Id).Record(arrival);
                else
                {
                    if (!Consume(assistance, arrival) && paths.TryGetValue(arrival.Id, out var path))
                        Consume(path, arrival);
                    if (!arrival.Adventurer && reachedDefenders.ContainsKey(arrival.Id))
                        reachedDefenders[arrival.Id] = (arrival.Turn?.After ?? arrival.BeforeMask).At(arrival.After).ToArray();
                }
            }
        }

        internal FineReturnProgress Continue(int work, int? stateCapacity = null)
        {
            if (!returning || work <= 0 || stateCapacity <= 0)
                throw new InvalidOperationException("fine.withdrawal.invalid_continuation");
            int maximum = floor.MaximumPoseStates;
            int available = stateCapacity.HasValue ? Math.Min(stateCapacity.Value, maximum) : maximum;
            // The motion authority retains each in-flight sweep. Only the actor
            // whose own transition or held interaction is pending must wait.
            if (planningRevision != motion.Revision) RefreshCut();
            var survivors = roster.Where(actor => actor.Adventurer).ToArray();
            if (survivors.Length == 0)
                return motion.NextDeadline.HasValue ? FineReturnProgress.EventsPending : FineReturnProgress.Wiped;
            if (survivors.All(actor => InEntrance(actor.Anchor, actor.Mask)))
                return motion.NextDeadline.HasValue ? FineReturnProgress.EventsPending : FineReturnProgress.ArrivedAtEntrance;
            if (stalled.HasValue)
                return motion.NextDeadline.HasValue ? FineReturnProgress.EventsPending : stalled.Value;

            if (assistance?.Count > 0)
            {
                var step = assistance.Peek();
                var actor = roster.FirstOrDefault(member => member.Id == step.Request.Id);
                if (!motion.InFlight(step.Request.Id))
                {
                    if (Matches(actor, step) && !motion.Held(actor.Id))
                    {
                        if (Start(step.Request)) return FineReturnProgress.Started;
                        if (actor.Adventurer && motion.LastProposal(actor.Id) == FineProposalDisposition.Occupied &&
                            FineMotion.TrySweep(floor, actor, actor.Anchor, actor.Mask, actor.Orientation, step.Request, out var sweep))
                            RememberBlockers(Blocking(actor.Id, sweep));
                    }
                    if (actor.Id == null || !motion.Held(actor.Id)) assistance = null;
                }
            }

            while (true)
            {
                if (jobs != null && (search != null || jobs.MoveNext()))
                {
                    if (search == null)
                    {
                        current = jobs.Current;
                        var terrain = personalCorpses.TryGetValue(current.Actor.Id, out var privateTerrain) ? privateTerrain : observedCorpses;
                        search = new FineReturnSearch(floor, motion, current.Actor, current.Goal, current.Allows, terrain);
                    }
                    int before = search.Expansions;
                    var result = search.Slice(ref work, available, out var plan);
                    int expansions = search.Expansions - before;
                    if (coordinating) CooperationExpansions = checked(CooperationExpansions + expansions);
                    else NavigationExpansions = checked(NavigationExpansions + expansions);
                    PeakSearchStates = Math.Max(PeakSearchStates, search.RetainedStates);
                    PeakSearchFrontier = Math.Max(PeakSearchFrontier, search.PeakFrontier);
                    if (result == FineReturnProgress.Computing || result == FineReturnProgress.StorageExhausted) return result;
                    search = null;
                    if (plan.Length != 0)
                    {
                        if (current.Assistance)
                        {
                            assistance = new Queue<FineReturnSearch.Step>(plan);
                            MeasurePlans();
                            if (Start(plan[0].Request)) return FineReturnProgress.Started;
                            assistance = null;
                        }
                        else
                        {
                            paths[current.Actor.Id] = new Queue<FineReturnSearch.Step>(plan);
                            MeasurePlans();
                        }
                    }
                    continue;
                }

                jobs?.Dispose();
                jobs = null;
                var requests = survivors.Where(ReadyForPath).Select(actor => paths[actor.Id].Peek().Request).ToArray();
                if (requests.Length != 0 && motion.Start(requests).Length != 0) return FineReturnProgress.Started;
                // An existing sweep can clear at the next real deadline. Avoid
                // opening a cooperation search on a cut where no intent started.
                if (motion.PendingMovements > 0) return FineReturnProgress.EventsPending;
                if (!coordinating && requests.Length != 0 && (assistance == null || assistance.Count == 0))
                {
                    coordinating = true;
                    jobs = Coordinate(survivors.OrderBy(actor => paths.TryGetValue(actor.Id, out var path) ? path.Count : int.MaxValue)
                        .ThenBy(actor => actor.RolePriority).ThenBy(actor => actor.Id, StringComparer.Ordinal)).GetEnumerator();
                    continue;
                }

                // A failed local coordination attempt does not establish physical
                // impossibility. Preserve this cut until legitimate state changes.
                stalled = requests.Length != 0 ? FineReturnProgress.CoordinationPending :
                    atlas.KnowsEntrance ? FineReturnProgress.Blocked : FineReturnProgress.IncompleteEvidence;
                return motion.NextDeadline.HasValue ? FineReturnProgress.EventsPending : stalled.Value;
            }
        }

        private void RefreshCut()
        {
            planningRevision = motion.Revision;
            roster = motion.InspectCommitted();
            foreach (string id in paths.Keys.Except(roster.Select(actor => actor.Id)).ToArray()) paths.Remove(id);
            jobs?.Dispose();
            jobs = roster.Where(actor => actor.Adventurer && !InEntrance(actor.Anchor, actor.Mask) &&
                    CanPlan(actor) && !ReadyForPath(actor))
                .Where(actor => ProofFor(actor.Id).KnowsEntrance || actor.Mask.At(actor.Anchor).Any(cell => floor.OptionalAt(cell).Depth > 0))
                .Select(actor => new Job
                {
                    Actor = actor,
                    Goal = ProofFor(actor.Id).KnowsEntrance ? InEntrance : (anchor, mask) =>
                        mask.At(anchor).All(cell => floor.OptionalAt(cell).Depth == 0),
                    Allows = ProofFor(actor.Id).Allows
                }).GetEnumerator();
            search = null;
            coordinating = false;
            stalled = null;
        }

        private IEnumerable<Job> Coordinate(IEnumerable<FineMotion.ActorDefinition> survivors)
        {
            foreach (var claimant in survivors.Where(ReadyForPath))
            {
                var path = paths[claimant.Id];
                var intended = path.Peek().Request;
                if (!FineMotion.TrySweep(floor, claimant, claimant.Anchor, claimant.Mask, claimant.Orientation,
                    intended, out var next)) continue;
                var blockers = Blocking(claimant.Id, next);
                RememberBlockers(blockers);
                if (blockers.Length != 0 && ProofFor(claimant.Id).KnowsEntrance)
                {
                    // Only reached blockers and fellow party members influence
                    // the alternative. Unseen defenders do not enter party routing.
                    var observed = new HashSet<FineCell>(reachedDefenders.Values.SelectMany(body => body));
                    observed.UnionWith(roster.Where(actor => actor.Adventurer && actor.Id != claimant.Id)
                        .SelectMany(actor => actor.Mask.At(actor.Anchor)));
                    yield return new Job
                    {
                        Actor = claimant,
                        Assistance = true,
                        Goal = InEntrance,
                        Allows = (anchor, mask, request, swept) =>
                            !swept.Overlaps(observed) && ProofFor(claimant.Id).Allows(anchor, mask, request, swept)
                    };
                }
                foreach (var blocker in blockers)
                {
                    if (!CanPlan(blocker)) continue;
                    var region = blocker.Station ?? floor.Region(blocker.Anchor);
                    var lane = IntendedLane(claimant, path, region);
                    if (lane.Count == 0) continue;
                    var occupied = OtherBodies(blocker.Id);
                    yield return new Job
                    {
                        Actor = blocker,
                        Assistance = true,
                        Goal = (anchor, mask) => mask.At(anchor).All(cell => floor.Region(cell) == region && !lane.Contains(cell)),
                        Allows = (anchor, mask, request, swept) => !swept.Overlaps(occupied) &&
                            (!blocker.Adventurer || ProofFor(blocker.Id).Allows(anchor, mask, request, swept))
                    };
                }
            }
        }

        private FineMotion.ActorDefinition[] Blocking(string id, ISet<FineCell> sweep) =>
            roster.Where(actor => actor.Id != id && actor.Mask.At(actor.Anchor).Any(sweep.Contains)).ToArray();

        private void RememberBlockers(IEnumerable<FineMotion.ActorDefinition> blockers)
        {
            foreach (var blocker in blockers)
                if (!blocker.Adventurer) reachedDefenders[blocker.Id] = blocker.Mask.At(blocker.Anchor).ToArray();
        }

        private HashSet<FineCell> IntendedLane(FineMotion.ActorDefinition claimant, IEnumerable<FineReturnSearch.Step> path,
            string region)
        {
            var lane = new HashSet<FineCell>();
            var mask = claimant.Mask;
            foreach (var step in path)
            {
                if (!FineMotion.TrySweep(floor, claimant, step.From, mask, step.Orientation, step.Request, out var sweep))
                    break;
                var local = sweep.Where(cell => floor.Region(cell) == region).ToArray();
                if (local.Length == 0) break;
                lane.UnionWith(local);
                mask = step.Request.Turn?.After ?? mask;
            }
            return lane;
        }

        private HashSet<FineCell> OtherBodies(string id) =>
            new HashSet<FineCell>(roster.Where(actor => actor.Id != id).SelectMany(actor => actor.Mask.At(actor.Anchor)));

        private bool InEntrance(FineCell anchor, FineMask mask) =>
            floor.EntranceRegion != null && mask.At(anchor).All(cell => floor.Region(cell) == floor.EntranceRegion);

        private bool ReadyForPath(FineMotion.ActorDefinition actor) =>
            !InEntrance(actor.Anchor, actor.Mask) && CanPlan(actor) &&
            paths.TryGetValue(actor.Id, out var path) && path.Count != 0 && Matches(actor, path.Peek());

        private bool CanPlan(FineMotion.ActorDefinition actor) =>
            !motion.Held(actor.Id) && !motion.InFlight(actor.Id);

        private static bool Matches(FineMotion.ActorDefinition actor, FineReturnSearch.Step step) =>
            actor.Id != null && actor.Anchor.Equals(step.From) && actor.Orientation == step.Orientation;

        private static bool Consume(Queue<FineReturnSearch.Step> path, FineMotion.Arrival arrival)
        {
            if (path == null || path.Count == 0) return false;
            var step = path.Peek();
            if (step.Request.Id != arrival.Id || !step.From.Equals(arrival.Before) ||
                !step.From.Offset(step.Request.Dx, step.Request.Dy).Equals(arrival.After) ||
                !ReferenceEquals(step.Request.Turn, arrival.Turn)) return false;
            path.Dequeue();
            return true;
        }

        private void MeasurePlans() =>
            PeakPlannedSteps = Math.Max(PeakPlannedSteps, paths.Values.Sum(path => path.Count) + (assistance?.Count ?? 0));

        private bool Start(FineMotion.Request request) => motion.Start(new[] { request }).Length == 1;

        private void RequireOrdinary()
        {
            if (returning) throw new InvalidOperationException("fine.withdrawal.already_protected");
        }
    }
}
