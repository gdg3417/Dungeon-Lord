using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;

namespace DungeonBuilder.M0.Gameplay.RunSimulation
{
    // An immutable description of where a particular owned assignment was admitted.
    // Room geometry and corridor tiles are in canonical space.
    internal sealed class CapturedTrap
    {
        internal readonly string AssignmentId, OptionId, FloorId, ContainerId;
        internal readonly bool InRoom;
        internal readonly TileCoordinate Tile, RoomAnchor;
        internal readonly CardinalOrientation RoomOrientation;
        internal readonly string Identity;

        internal CapturedTrap(string assignment, string option, string floor, string container,
            TileCoordinate tile, bool room = false, TileCoordinate anchor = default, CardinalOrientation orientation = default)
        {
            if (string.IsNullOrEmpty(assignment) || string.IsNullOrEmpty(option) || string.IsNullOrEmpty(floor) ||
                string.IsNullOrEmpty(container) || room && !Enum.IsDefined(typeof(CardinalOrientation), orientation))
                throw new ArgumentException("run.trap.invalid_capture");
            AssignmentId = assignment; OptionId = option; FloorId = floor; ContainerId = container;
            Tile = tile; InRoom = room; RoomAnchor = anchor; RoomOrientation = orientation;
            Identity = RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(Write));
        }

        internal void Write(BinaryWriter w)
        {
            RunCheckpointCodec.Text(w, AssignmentId);
            RunCheckpointCodec.Text(w, OptionId);
            RunCheckpointCodec.Text(w, FloorId);
            RunCheckpointCodec.Text(w, ContainerId);
            w.Write(Tile.X); w.Write(Tile.Y); w.Write(InRoom);
            if (InRoom) {
                w.Write(RoomAnchor.X); w.Write(RoomAnchor.Y); w.Write((int)RoomOrientation);
            }
        }

        internal static CapturedTrap Read(BinaryReader r)
        {
            string id = RunCheckpointCodec.Text(r), option = RunCheckpointCodec.Text(r);
            string floor = RunCheckpointCodec.Text(r), container = RunCheckpointCodec.Text(r);
            var tile = new TileCoordinate(r.ReadInt32(), r.ReadInt32());
            return RunCheckpointCodec.Flag(r)
                ? new CapturedTrap(id, option, floor, container, tile, true,
                    new TileCoordinate(r.ReadInt32(), r.ReadInt32()), (CardinalOrientation)r.ReadInt32())
                : new CapturedTrap(id, option, floor, container, tile);
        }
    }

    internal sealed class CapturedTraps
    {
        private const string Invalid = "run.trap.invalid_capture";
        private readonly CorridorTrapPermission permission;
        private readonly CapturedTrap[] candidates;
        private readonly Dictionary<string, CapturedTrap> byAssignment;
        private readonly Dictionary<(string, string), IReadOnlyDictionary<TileCoordinate, CapturedTrap>> connections;

        private CapturedTraps(CorridorTrapPermission permission, CapturedTrap[] candidates)
        {
            this.permission = permission;
            this.candidates = candidates;
            byAssignment = candidates.ToDictionary(c => c.AssignmentId, StringComparer.Ordinal);
            connections = candidates.Where(c => !c.InRoom).GroupBy(c => (c.FloorId, c.ContainerId))
                .ToDictionary(g => g.Key, g => (IReadOnlyDictionary<TileCoordinate, CapturedTrap>)
                    new System.Collections.ObjectModel.ReadOnlyDictionary<TileCoordinate, CapturedTrap>(g.ToDictionary(c => c.Tile)));
        }

        internal static CapturedTraps Capture(IReadOnlyList<RunnableFloorSnapshot> floors,
            CorridorContentAuthority corridor, CorridorTrapPermission permission)
        {
            var active = floors.Select(f => f.FloorInstanceId).ToHashSet(StringComparer.Ordinal);
            var candidates = FixedCandidates(floors).Concat(corridor.Assignments
                .Where(a => a.CategoryId == CanonicalSpatialSaveContracts.TrapCategoryId && active.Contains(a.FloorInstanceId))
                .Select(a => new CapturedTrap(a.AssignmentId, a.OptionId, a.FloorInstanceId, a.EdgeId, a.Tile))
                .Where(a => floors.Single(f => f.FloorInstanceId == a.FloorId).RequiredConnectionIncludes(a.ContainerId, a.Tile)))
                .OrderBy(c => c.AssignmentId, StringComparer.Ordinal).ToArray();
            return new CapturedTraps(permission, candidates);
        }

        private static IEnumerable<CapturedTrap> FixedCandidates(IReadOnlyList<RunnableFloorSnapshot> floors)
        {
            foreach (var floor in floors)
            {
                var spatial = floor.InspectSpatialInputs();
                var plan = floor.MaterializePlan();
                foreach (var pathRoom in plan.RequiredRooms)
                {
                    var room = spatial.Layout.Rooms.Single(r => r.RoomInstanceId == pathRoom.Room.RoomInstanceId);
                    foreach (var assignment in pathRoom.Room.OrderedAssignments().Where(
                        a => a.CategoryId == CanonicalSpatialSaveContracts.TrapCategoryId))
                        yield return new CapturedTrap(assignment.AssignmentId, assignment.OptionId,
                            floor.FloorInstanceId, room.RoomInstanceId, assignment.RoomLocalPosition,
                            true, room.Anchor, room.Orientation);
                }

                foreach (var fork in plan.Forks)
                    foreach (var assignment in fork.Assignments.Where(a => a.CategoryId == CanonicalSpatialSaveContracts.TrapCategoryId))
                        yield return new CapturedTrap(assignment.AssignmentId, assignment.OptionId, floor.FloorInstanceId,
                            fork.EdgeId, assignment.Tile);
            }
        }

        internal void Validate(IReadOnlyList<RunnableFloorSnapshot> floors)
        {
            if (!candidates.SequenceEqual(candidates.OrderBy(c => c.AssignmentId, StringComparer.Ordinal)))
                throw new ArgumentException(Invalid);
            var fixedCandidates = FixedCandidates(floors).ToDictionary(c => c.AssignmentId, StringComparer.Ordinal);
            if (fixedCandidates.Any(pair => Find(pair.Key)?.Identity != pair.Value.Identity))
                throw new ArgumentException(Invalid);
            var floorViews = floors.ToDictionary(f => f.FloorInstanceId, f => (Snapshot: f, Spatial: f.InspectSpatialInputs()),
                StringComparer.Ordinal);
            foreach (var candidate in candidates)
            {
                if (fixedCandidates.ContainsKey(candidate.AssignmentId)) continue;
                if (candidate.InRoom || !floorViews.TryGetValue(candidate.FloorId, out var floor) ||
                    !floor.Snapshot.RequiredConnectionIncludes(candidate.ContainerId, candidate.Tile))
                    throw new ArgumentException(Invalid);
            }

            foreach (var group in connections)
            {
                if (!floorViews.TryGetValue(group.Key.Item1, out var floor)) throw new ArgumentException(Invalid);
                var edge = floor.Spatial.Layout.Edges.SingleOrDefault(e => e.EdgeId == group.Key.Item2);
                var tiles = edge?.CorridorTiles;
                if (edge?.ConnectionKind != FloorRouteConnectionKind.PhysicalCorridor || tiles == null ||
                    group.Value.Keys.Any(tile => !tiles.Contains(tile)) ||
                    group.Value.Count > permission.Capacity(tiles.Distinct().Count()))
                    throw new ArgumentException(Invalid);
            }

        }

        internal CapturedTrap Find(string id) => byAssignment.TryGetValue(id, out var candidate) ? candidate : null;

        internal IReadOnlyDictionary<TileCoordinate, CapturedTrap> OnConnection(string floor, string edge) =>
            connections.TryGetValue((floor, edge), out var value) ? value : null;

        internal void Write(BinaryWriter w)
        {
            w.Write(permission.TilesPerPotentialSlot); w.Write(permission.MaximumSlots);
            w.Write(candidates.Length); foreach (var candidate in candidates) candidate.Write(w);
        }

        internal static CapturedTraps Read(BinaryReader r, long maximum)
        {
            var permission = new CorridorTrapPermission(r.ReadInt32(), r.ReadInt32());
            int count = r.ReadInt32();
            if (count < 0 || count > maximum || count > (r.BaseStream.Length - r.BaseStream.Position) / 9)
                throw new InvalidDataException(Invalid);
            var candidates = new CapturedTrap[count];
            for (int i = 0; i < count; i++) candidates[i] = CapturedTrap.Read(r);
            return new CapturedTraps(permission, candidates);
        }
    }

    internal enum TrapAuthorization
    {
        Activated = 1, Unready = 2, Absent = 3, Moved = 4, AlreadyActivated = 5
    }

    // What the screens tell about one trap of a visit.
    internal sealed class RunTrapResult
    {
        internal readonly string AssignmentId, OptionId, ReasonCode;
        internal readonly bool Activated, Casualty;
        internal readonly int HealthLost;

        internal RunTrapResult(string assignment, string option, TrapAuthorization result, int healthLost = 0, bool casualty = false)
        {
            AssignmentId = assignment; OptionId = option; Activated = result == TrapAuthorization.Activated;
            ReasonCode = TrapDecision.Reason(result); HealthLost = healthLost; Casualty = casualty;
        }
    }

    internal sealed class TrapDecision
    {
        internal readonly long Ordinal;
        internal readonly string AssignmentId, PlacementIdentity;
        internal readonly TrapAuthorization Result;
        internal bool Authorized => Result == TrapAuthorization.Activated;
        internal string ReasonCode => Reason(Result);
        internal static string Reason(TrapAuthorization result) => result switch
        {
            TrapAuthorization.Activated => "run.trap.activated",
            TrapAuthorization.Unready => "run.trap.unready",
            TrapAuthorization.Absent => "run.trap.absent",
            TrapAuthorization.Moved => "run.trap.moved",
            TrapAuthorization.AlreadyActivated => "run.trap.already_activated",
            _ => throw new InvalidDataException("run.trap.invalid_evidence")
        };

        internal TrapDecision(long ordinal, string assignment, string placement, TrapAuthorization result)
        {
            if (ordinal < 0 || string.IsNullOrEmpty(assignment) || !SpatialContractSha256.IsCanonical(placement) ||
                !Enum.IsDefined(typeof(TrapAuthorization), result))
                throw new InvalidDataException("run.trap.invalid_evidence");
            Ordinal = ordinal; AssignmentId = assignment; PlacementIdentity = placement; Result = result;
        }

        internal void Write(BinaryWriter w)
        {
            w.Write(Ordinal);
            RunCheckpointCodec.Text(w, AssignmentId);
            RunCheckpointCodec.Text(w, PlacementIdentity);
            w.Write((byte)Result);
            RunCheckpointCodec.Text(w, ReasonCode);
        }

        internal static TrapDecision Read(BinaryReader r)
        {
            var decision = new TrapDecision(r.ReadInt64(), RunCheckpointCodec.Text(r),
                RunCheckpointCodec.Text(r), (TrapAuthorization)r.ReadByte());
            if (RunCheckpointCodec.Text(r) != decision.ReasonCode)
                throw new InvalidDataException("run.trap.invalid_evidence");
            return decision;
        }

        internal static int MaximumEncodedBytes(CapturedTrap trap) =>
            ((TrapAuthorization[])Enum.GetValues(typeof(TrapAuthorization))).Max(result =>
                RunCheckpointCodec.Bytes(new TrapDecision(0, trap.AssignmentId, trap.Identity, result).Write).Length);
    }

    public sealed partial class RunExecution
    {
        private readonly List<TrapDecision> trapDecisions = new List<TrapDecision>();
        private readonly HashSet<string> activatedTraps = new HashSet<string>(StringComparer.Ordinal);
        private TrapDecision currentTrapDecision;
        private IReadOnlyList<TrapDecision> replayTrapDecisions;
        private int replayTrapIndex;
        internal IReadOnlyList<TrapDecision> TrapDecisions => trapDecisions;
        internal bool TrapEffectAuthorized => currentTrapDecision?.Authorized ?? true;

        internal RunStep BeforeTrap(string assignment) => Snapshot?.HasTrapAuthorization == true
            ? RunStep.BeforeTrap(Snapshot.TrapCandidate(assignment) ??
                throw new InvalidOperationException("run.trap.invalid_capture"))
            : RunStep.Before(RunStepKind.TrapTrigger);

        internal RunStep[] AdvanceCanonicalTrapBoundary(long deadline, Func<CapturedTrap, TrapAuthorization> authorize)
        {
            if (!TimingMatchesDeadline(deadline)) throw new ArgumentException("run.execution.invalid_deadline");
            return AdvanceCore(1, ordinal, true, deadline, authorize);
        }

        private bool TimingMatchesDeadline(long deadline) =>
            timing != null && deadline >= 0 && deadline >= logicalTime && deadline >= acceptedDeadline;

        internal void BeginTrapReplay(IReadOnlyList<TrapDecision> decisions)
        {
            if ((Snapshot?.HasTrapAuthorization == true) != (decisions != null))
                throw new InvalidDataException("run.trap.invalid_evidence");
            replayTrapDecisions = decisions;
        }

        internal void EndTrapReplay()
        {
            if (replayTrapDecisions != null && replayTrapIndex != replayTrapDecisions.Count)
                throw new InvalidDataException("run.trap.invalid_evidence");
            replayTrapDecisions = null;
        }

        private TrapDecision DecideTrap(CapturedTrap candidate, Func<CapturedTrap, TrapAuthorization> authorize)
        {
            bool duplicate = activatedTraps.Contains(candidate.AssignmentId);
            TrapDecision result;
            if (replayTrapDecisions != null)
            {
                if (replayTrapIndex >= replayTrapDecisions.Count)
                    throw new InvalidDataException("run.trap.invalid_evidence");
                result = replayTrapDecisions[replayTrapIndex++];
                if (result.Ordinal != ordinal || result.AssignmentId != candidate.AssignmentId ||
                    result.PlacementIdentity != candidate.Identity || duplicate != (result.Result == TrapAuthorization.AlreadyActivated))
                    throw new InvalidDataException("run.trap.invalid_evidence");
            }
            else
            {
                var decision = duplicate ? TrapAuthorization.AlreadyActivated :
                    (authorize ?? throw new InvalidOperationException("run.trap.authorization_required"))(candidate);
                if (!duplicate && decision == TrapAuthorization.AlreadyActivated)
                    throw new InvalidOperationException("run.trap.invalid_evidence");
                result = new TrapDecision(ordinal, candidate.AssignmentId, candidate.Identity, decision);
            }
            if (result.Authorized) activatedTraps.Add(candidate.AssignmentId);
            return currentTrapDecision = result;
        }
    }

    internal static class TrapCheckpointCodec
    {
        internal const int Format = 4;

        internal static byte[] Fold(byte[] prefix, TrapDecision decision) => RunCheckpointCodec.Hash(
            RunCheckpointCodec.Bytes(w => {
                w.Write(Format); RunCheckpointCodec.Blob(w, prefix); decision.Write(w);
            }));

        internal static RunCheckpoint Export(RunExecution execution, RunCheckpoint inner, RunCheckpointLimits limits)
        {
            var payload = RunCheckpointCodec.Bytes(w => {
                w.Write(Format);
                RunCheckpointCodec.Text(w, execution.Party.RunId);
                RunCheckpointCodec.Blob(w, inner.GetBytes());
                w.Write(execution.TrapDecisions.Count);
                foreach (var decision in execution.TrapDecisions) decision.Write(w);
            });
            if (payload.LongLength + 32 > limits.MaximumBytes)
                throw new InvalidOperationException("run.checkpoint.byte_limit");
            return new RunCheckpoint(RunCheckpointCodec.Bytes(w => {
                w.Write(payload); w.Write(RunCheckpointCodec.Hash(payload));
            }), inner.StartIdentity, inner.NextOrdinal);
        }

        internal static RunCheckpointRestoreResult Restore(byte[] bytes, string identity, string startIdentity,
            long ordinal, RunCheckpointLimits limits, bool presentation, CombatStartCapture.AdmissionPreparation preparation, bool allowActual = false)
        {
            RunExecution execution = null;
            try {
                if (RunCheckpointCodec.Identity(bytes) != identity || ordinal < 0 || ordinal > limits.MaximumReplayEvents)
                    throw new InvalidDataException();
                var payload = bytes.Take(bytes.Length - 32).ToArray();
                if (!RunCheckpointCodec.Hash(payload).SequenceEqual(bytes.Skip(payload.Length))) throw new InvalidDataException();
                using var r = new BinaryReader(new MemoryStream(payload), new UTF8Encoding(false, true));
                if (r.ReadInt32() != Format) throw new InvalidDataException();
                string run = RunCheckpointCodec.Text(r);
                var inner = RunCheckpointCodec.Blob(r);
                if (inner.Length < 32) throw new InvalidDataException();
                int innerFormat = BitConverter.ToInt32(inner, 0);
                if (innerFormat != CombatCheckpointCodec.Format && innerFormat != TransferCheckpointCodec.Format &&
                    !(allowActual && innerFormat == TransferCheckpointCodec.ActualFormat))
                    throw new InvalidDataException();
                int count = r.ReadInt32();
                if (count < 0 || count > ordinal || count > (payload.Length - r.BaseStream.Position) / 9)
                    throw new InvalidDataException();
                var decisions = new TrapDecision[count];
                for (int i = 0; i < count; i++) {
                    decisions[i] = TrapDecision.Read(r);
                    if (decisions[i].Ordinal >= ordinal || i != 0 && decisions[i].Ordinal <= decisions[i - 1].Ordinal)
                        throw new InvalidDataException();
                }
                RunCheckpointCodec.End(r);
                var restored = CombatCheckpointCodec.RestoreSupported(inner, RunCheckpointCodec.Identity(inner),
                    startIdentity, ordinal, limits, presentation, preparation, decisions, allowActual);
                if (!restored.IsValid) return restored;
                execution = restored.Execution;
                if (execution.Party.RunId != run || !execution.ExportCheckpoint(limits).GetBytes().SequenceEqual(bytes))
                    throw new InvalidDataException();
                return restored;
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is ArgumentException ||
                error is InvalidOperationException || error is OverflowException || error is FormatException) {
                execution?.Abandon();
                return new RunCheckpointRestoreResult(null, "run.trap.invalid_evidence");
            }
        }
    }
}
