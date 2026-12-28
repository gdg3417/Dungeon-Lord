using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.RunSimulation
{
    // Private serialized values are an in-memory defensive-copy mechanism, never save owners.
    public sealed class RunnableFloorSnapshot
    {
        private readonly string plan;
        private readonly string spatial;
        private readonly string connections;
        private readonly bool exactNumbers;
        internal long ConnectionWorkBound { get; }
        // Taken from authoritative connection resolution when the floor is first captured.
        // Only the successor start writes this binding.
        internal TileCoordinate EntranceSocket { get; }
        public string FloorInstanceId { get; }
        public int FloorIndex { get; }
        public string KnowledgeFingerprint { get; }
        internal RunnableFloorSnapshot(SavedSpatialFloor floor, PhaseFiveBRoutePlan value, string fingerprint,
            RunConnectionSnapshot movement, bool exactNumbers = false)
        {
            this.exactNumbers = exactNumbers;
            FloorInstanceId = floor.FloorInstanceId; FloorIndex = floor.FloorIndex;
            KnowledgeFingerprint = fingerprint;
            plan = ActiveFloorRunSnapshot.Text(value, exactNumbers);
            spatial = floor.Layout.Edges.All(edge => edge.AuthoredGeometry == null)
                ? ActiveFloorRunSnapshot.Text(new LegacyFloorCapture(floor), exactNumbers)
                : ActiveFloorRunSnapshot.Text(floor, exactNumbers);
            connections = ActiveFloorRunSnapshot.Text(movement, exactNumbers);
            EntranceSocket = movement.Required[0].Path[0];
            ConnectionWorkBound = movement.Required.Sum(p => (long)p.Path.Length) +
                movement.BranchApproach.Sum(p => 2L * p.Path.Length);
        }
        // Checkpoint format 2 embeds the original JsonUtility floor byte sequence.
        // Keep that wire for inferred routes. Authored floors carry the complete
        // current capture, and restored checkpoints retain the bytes they read.
        [Serializable]
        private sealed class LegacyFloorCapture
        {
            public string FloorInstanceId;
            public string FloorDefinitionId;
            public int FloorIndex;
            public FloorActivationState ActivationState;
            public LegacyLayoutCapture Layout;
            public SavedFixedSpatialStructure[] FixedStructures;
            public FloorRoomContentState RoomContents;

            internal LegacyFloorCapture(SavedSpatialFloor floor)
            {
                FloorInstanceId = floor.FloorInstanceId;
                FloorDefinitionId = floor.FloorDefinitionId;
                FloorIndex = floor.FloorIndex;
                ActivationState = floor.ActivationState;
                Layout = new LegacyLayoutCapture
                {
                    FloorId = floor.Layout.FloorId,
                    Rooms = floor.Layout.Rooms,
                    Nodes = floor.Layout.Nodes,
                    Edges = floor.Layout.Edges.Select(edge => new LegacyEdgeCapture(edge)).ToArray()
                };
                FixedStructures = floor.FixedStructures;
                RoomContents = floor.RoomContents;
            }
        }

        [Serializable]
        private sealed class LegacyLayoutCapture
        {
            public string FloorId;
            public RoomSpatialInstance[] Rooms;
            public FloorRouteNode[] Nodes;
            public LegacyEdgeCapture[] Edges;
        }

        [Serializable]
        private sealed class LegacyEdgeCapture
        {
            public string EdgeId;
            public string CorridorDefinitionId;
            public string FloorId;
            public string SourceNodeId;
            public string DestinationNodeId;
            public ResolvedTileFootprint Footprint;
            public RouteClassification Classification;
            public string OptionalBranchId;
            public FloorRouteConnectionKind ConnectionKind;
            public FloorRouteEdge.FootprintPresence footprintPresence;

            internal LegacyEdgeCapture(FloorRouteEdge edge)
            {
                EdgeId = edge.EdgeId;
                CorridorDefinitionId = edge.CorridorDefinitionId;
                FloorId = edge.FloorId;
                SourceNodeId = edge.SourceNodeId;
                DestinationNodeId = edge.DestinationNodeId;
                Footprint = edge.Footprint;
                Classification = edge.Classification;
                OptionalBranchId = edge.OptionalBranchId;
                ConnectionKind = edge.ConnectionKind;
                footprintPresence = Footprint == null ? FloorRouteEdge.FootprintPresence.Absent : FloorRouteEdge.FootprintPresence.Present;
            }
        }

        public PhaseFiveBRoutePlan MaterializePlan() => ActiveFloorRunSnapshot.Read<PhaseFiveBRoutePlan>(plan, exactNumbers);
        public SavedSpatialFloor InspectSpatialInputs() => ActiveFloorRunSnapshot.Read<SavedSpatialFloor>(spatial, exactNumbers);
        internal void WriteCheckpoint(BinaryWriter w)
        {
            RunCheckpointCodec.Text(w, FloorInstanceId); w.Write(FloorIndex); RunCheckpointCodec.Text(w, KnowledgeFingerprint);
            RunCheckpointCodec.Text(w, plan); RunCheckpointCodec.Text(w, spatial); RunCheckpointCodec.Text(w, connections);
            w.Write(ConnectionWorkBound);
        }
        private RunnableFloorSnapshot(BinaryReader r)
        {
            FloorInstanceId = RunCheckpointCodec.Text(r); FloorIndex = r.ReadInt32(); KnowledgeFingerprint = RunCheckpointCodec.Text(r);
            plan = RunCheckpointCodec.Text(r); spatial = RunCheckpointCodec.Text(r); connections = RunCheckpointCodec.Text(r);
            ConnectionWorkBound = r.ReadInt64();
        }
        internal static RunnableFloorSnapshot ReadCheckpoint(BinaryReader r) => new RunnableFloorSnapshot(r);
        internal void ValidateCombatCapture(long maximumWork)
        {
            var floor = InspectSpatialInputs(); var route = MaterializePlan();
            var paths = ActiveFloorRunSnapshot.Read<RunConnectionSnapshot>(connections, exactNumbers);
            if (floor.FloorInstanceId != FloorInstanceId || floor.FloorIndex != FloorIndex ||
                floor.ActivationState != FloorActivationState.Active || route.RequiredRooms == null || route.Forks == null ||
                paths?.Required == null || paths.BranchApproach == null || paths.Required.Length != route.RequiredRooms.Length + 1 ||
                paths.BranchApproach.Length != route.Forks.Length || ConnectionWorkBound < 0)
                throw new InvalidDataException("run.checkpoint.invalid_inputs");
            long work = 0;
            foreach (var path in paths.Required.Concat(paths.BranchApproach)) {
                if (path == null || string.IsNullOrEmpty(path.Id) || path.Path == null || path.Path.Length == 0 || path.Path.Length > maximumWork)
                    throw new InvalidDataException("run.checkpoint.invalid_inputs");
                for (int i = 1; i < path.Path.Length; i++)
                    if (Math.Abs((long)path.Path[i].X - path.Path[i - 1].X) + Math.Abs((long)path.Path[i].Y - path.Path[i - 1].Y) != 1)
                        throw new InvalidDataException("run.checkpoint.invalid_inputs");
                work = checked(work + path.Path.Length);
            }
            long expected = checked(paths.Required.Sum(p => (long)p.Path.Length) + 2 * paths.BranchApproach.Sum(p => (long)p.Path.Length));
            if (work > maximumWork || ConnectionWorkBound != expected ||
                paths.Required.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != paths.Required.Length ||
                !paths.BranchApproach.Select(p => p.Id).OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(
                    route.Forks.Select(f => f.OptionalBranchId).OrderBy(id => id, StringComparer.Ordinal)))
                throw new InvalidDataException("run.checkpoint.invalid_inputs");
            foreach (var required in route.RequiredRooms) {
                var room = required.Room;
                if (room == null || room.FloorIndex != FloorIndex || room.Spatial?.FloorInstanceId != FloorInstanceId ||
                    room.Spatial.RoomInstanceId != room.RoomInstanceId ||
                    !floor.Layout.Rooms.Any(r => r.RoomInstanceId == room.RoomInstanceId && r.RoomDefinitionId == room.Spatial.RoomDefinitionId))
                    throw new InvalidDataException("run.checkpoint.invalid_inputs");
            }
        }
        internal IEnumerable<RunStep> TraverseConnection(int index, RunExecution execution = null,
            Func<CapturedTrap, string, int, RunStep> resolveTrap = null, int roomIndex = 0)
        {
            var connection = ActiveFloorRunSnapshot.Read<RunConnectionSnapshot>(connections, exactNumbers).Required[index];
            var traps = execution?.Snapshot.TrapsOnConnection(FloorInstanceId, connection.Id);
            for (int i = 1; i < connection.Path.Length; i++)
            {
                foreach (var boundary in RunStep.Pure(new RunStep(RunStepKind.Movement, FloorIndex, connection.RoomId,
                    connection.Id, connection.Path[i], 1, space: RunPositionSpace.Floor))) yield return boundary;
                if (traps == null || !traps.TryGetValue(connection.Path[i], out var trap)) continue;
                yield return RunStep.BeforeTrap(trap);
                yield return resolveTrap(trap, connection.RoomId, roomIndex);
                if (execution.Party.IsWiped) yield break;
            }
        }
        internal void ValidateWithdrawalJoins(CombatC0RoomBounds[] bounds, TileCoordinate entranceSocket)
        {
            var floor = InspectSpatialInputs();
            var captured = ActiveFloorRunSnapshot.Read<RunConnectionSnapshot>(connections, exactNumbers);
            var rooms = MaterializePlan().RequiredRooms.Select(r => r.Room).ToArray();
            if (!RequiredFloorTraversal.TryResolve(floor.Layout, out var nodes) || nodes.Length != rooms.Length + 2 ||
                nodes[0].Kind != FloorRouteNodeKind.Entrance ||
                !captured.Required[0].Path[0].Equals(entranceSocket))
                throw new InvalidDataException("run.withdrawal.invalid_path");
            for (int i = 0; i < captured.Required.Length; i++)
            {
                var link = captured.Required[i];
                var edge = floor.Layout.Edges.SingleOrDefault(e => e.EdgeId == link.Id &&
                    e.SourceNodeId == nodes[i].NodeId && e.DestinationNodeId == nodes[i + 1].NodeId &&
                    e.Classification == RouteClassification.Required);
                if (edge == null || link.RoomId != nodes[i + 1].RoomInstanceId ||
                    !AuthoredRouteGeometry.IsContinuous(link.Path))
                    throw new InvalidDataException("run.withdrawal.invalid_path");
                var interior = link.Path.Skip(1).Take(link.Path.Length - 2);
                if (edge.AuthoredGeometry != null)
                {
                    if (!interior.SequenceEqual(edge.AuthoredGeometry.Passage))
                        throw new InvalidDataException("run.withdrawal.invalid_path");
                }
                else if (interior.Except(edge.Footprint?.OccupiedTiles ?? Array.Empty<TileCoordinate>()).Any())
                    throw new InvalidDataException("run.withdrawal.invalid_path");
            }
            for (int i = 0; i < rooms.Length; i++)
            {
                var room = rooms[i];
                var placed = floor.Layout.Rooms.Single(r => r.RoomInstanceId == room.RoomInstanceId);
                var box = bounds.Single(b => b.FloorId == FloorInstanceId && b.RoomId == room.RoomInstanceId);
                var shape = new RectangularFootprintDefinition(box.Width, box.Height);
                TileCoordinate World(TileCoordinate local)
                {
                    var tile = StructuralEditService.TransformConnectionPointOffset(local, placed.Orientation, shape);
                    return new TileCoordinate(checked(placed.Anchor.X + tile.X), checked(placed.Anchor.Y + tile.Y));
                }
                if (nodes[i + 1].RoomInstanceId != room.RoomInstanceId ||
                    !World(room.Spatial.Ingress).Equals(captured.Required[i].Path.Last()) ||
                    !World(room.Spatial.Egress).Equals(captured.Required[i + 1].Path[0]))
                    throw new InvalidDataException("run.withdrawal.invalid_path");
            }
        }

        internal IEnumerable<RunStep> RetraceRequired(MvpOrderedRouteRoom[] rooms, int roomIndex,
            TileCoordinate[] initiatingPath, int cursor, Action<long> charge)
        {
            var paths = ActiveFloorRunSnapshot.Read<RunConnectionSnapshot>(connections, exactNumbers).Required;
            for (int i = roomIndex; i >= 0; i--)
            {
                var room = rooms[i];
                var path = i == roomIndex ? initiatingPath : IntraroomTraversal.Plan(room, false, charge).Path;
                int last = i == roomIndex ? cursor : path.Length - 1;
                for (int tile = last - 1; tile >= 0; tile--)
                    foreach (var step in RunStep.Pure(new RunStep(RunStepKind.Movement, FloorIndex,
                        room.RoomInstanceId, position: path[tile], distance: 1, space: RunPositionSpace.RoomLocal)))
                        yield return step;
                var link = paths[i];
                for (int tile = link.Path.Length - 2; tile >= 0; tile--)
                    foreach (var step in RunStep.Pure(new RunStep(RunStepKind.Movement, FloorIndex, link.RoomId,
                        link.Id, link.Path[tile], 1, space: RunPositionSpace.Floor))) yield return step;
            }
            foreach (var step in RunStep.Pure(new RunStep(RunStepKind.WithdrawalArrived, FloorIndex, null,
                paths[0].Id, paths[0].Path[0], space: RunPositionSpace.Floor))) yield return step;
        }

        internal IEnumerable<RunStep> TraverseBranchApproach(string branch, bool returning)
        {
            var path = ActiveFloorRunSnapshot.Read<RunConnectionSnapshot>(connections, exactNumbers).BranchApproach.Single(p => p.Id == branch);
            var cells = returning ? path.Path.Reverse().ToArray() : path.Path;
            for (int i = 1; i < cells.Length; i++)
                foreach (var boundary in RunStep.Pure(new RunStep(RunStepKind.Movement, FloorIndex, path.RoomId, branch, cells[i], 1, space: RunPositionSpace.RoomLocal))) yield return boundary;
        }
        internal TileCoordinate BranchSocket(string branch) =>
            ActiveFloorRunSnapshot.Read<RunConnectionSnapshot>(connections, exactNumbers).BranchApproach.Single(p => p.Id == branch).Path.Last();

        internal bool RequiredConnectionIncludes(string edge, TileCoordinate tile) =>
            ActiveFloorRunSnapshot.Read<RunConnectionSnapshot>(connections, exactNumbers).Required.Any(p =>
                p.Id == edge && Array.IndexOf(p.Path, tile, 1) >= 0);

        internal IEnumerable<CapturedTrap> RequiredTrapVisits(ActiveFloorRunSnapshot snapshot)
        {
            var links = ActiveFloorRunSnapshot.Read<RunConnectionSnapshot>(connections, exactNumbers).Required;
            foreach (var connection in links)
            {
                var traps = snapshot.TrapsOnConnection(FloorInstanceId, connection.Id);
                if (traps == null) continue;
                foreach (var tile in connection.Path.Skip(1))
                    if (traps.TryGetValue(tile, out var trap)) yield return trap;
            }
        }
    }

    public sealed class ActiveFloorRunSnapshot
    {
        private readonly string configuration;
        private readonly string loot;
        private readonly string knowledge;
        private readonly string floorKnowledge;
        private readonly string initialRuntime;
        internal CombatC0QualificationConfig CombatRules { get; private set; }
        internal string ActiveManaRuleReference { get; private set; }
        private CapturedTraps trapInputs;
        internal bool HasTrapAuthorization => trapInputs != null;
        internal IEnumerable<CapturedTrap> RequiredTrapVisits => HasTrapAuthorization
            ? Floors.SelectMany(floor => floor.RequiredTrapVisits(this)) : Enumerable.Empty<CapturedTrap>();

        internal void BindTraps(CorridorContentAuthority corridor, CorridorTrapPermission permission) =>
            BindTraps(CapturedTraps.Capture(Floors, corridor, permission));

        internal void BindTraps(CapturedTraps inputs)
        {
            if (trapInputs != null || inputs == null) throw new ArgumentException("run.trap.invalid_capture");
            inputs.Validate(Floors);
            trapInputs = inputs;
        }

        internal void WriteTraps(BinaryWriter w) => trapInputs.Write(w);
        internal bool HasTrapInputs => trapInputs != null;
        internal CapturedTrap TrapCandidate(string assignmentId) => trapInputs?.Find(assignmentId);
        internal IReadOnlyDictionary<TileCoordinate, CapturedTrap> TrapsOnConnection(string floor, string edge) =>
            trapInputs?.OnConnection(floor, edge);

        internal void BindActiveMana(string reference)
        {
            if (ActiveManaRuleReference != null || !SpatialContractSha256.IsCanonical(reference))
                throw new ArgumentException("run.active_mana.invalid");
            ActiveManaRuleReference = reference;
        }
        internal CombatC0RoomBounds[] CombatBounds { get; private set; }
        private MonsterContinuityState monsterStarts;
        private string[] monsterOptions;
        private Dictionary<string, string> monsterOwnership;
        internal MonsterContinuityState MonsterStarts => monsterStarts?.Copy();
        internal string[] MonsterStartOptions => monsterOptions == null ? null : (string[])monsterOptions.Clone();
        internal int MonsterStartLevel { get; private set; }
        internal int MonsterReadinessNumerator { get; private set; }
        internal int MonsterReadinessDenominator { get; private set; }
        public long TickStarted { get; }
        public string PostureId { get; }
        public DungeonBuilder.M0.Gameplay.Structures.StructureRuntimeState InitialRuntime =>
            ActiveFloorRunSnapshot.Read<DungeonBuilder.M0.Gameplay.Structures.StructureRuntimeState>(initialRuntime, exactNumbers);
        public SharedBranchKnowledgeAuthority BranchKnowledge => ActiveFloorRunSnapshot.Read<SharedBranchKnowledgeAuthority>(knowledge, exactNumbers);
        public SharedFloorKnowledgeAuthority FloorKnowledge => ActiveFloorRunSnapshot.Read<SharedFloorKnowledgeAuthority>(floorKnowledge, exactNumbers);
        public LootConfig LootConfiguration => loot == null ? null : ActiveFloorRunSnapshot.Read<LootConfig>(loot, exactNumbers);
        public string LootTableId { get; }
        public IReadOnlyList<RunnableFloorSnapshot> Floors { get; }
        public RunSimulationConfig Configuration => ActiveFloorRunSnapshot.Read<RunSimulationConfig>(configuration, exactNumbers);
        internal long ConnectionWorkBound => Floors.Sum(f => f.ConnectionWorkBound);
        internal void WriteCheckpoint(BinaryWriter w)
        {
            foreach (var text in new[] { configuration, loot, knowledge, floorKnowledge, initialRuntime, PostureId, LootTableId })
                RunCheckpointCodec.Text(w, text);
            w.Write(TickStarted); w.Write(Floors.Count); foreach (var floor in Floors) floor.WriteCheckpoint(w);
        }
        private ActiveFloorRunSnapshot(BinaryReader r)
        {
            configuration = RunCheckpointCodec.Text(r); loot = RunCheckpointCodec.Text(r); knowledge = RunCheckpointCodec.Text(r);
            floorKnowledge = RunCheckpointCodec.Text(r); initialRuntime = RunCheckpointCodec.Text(r);
            PostureId = RunCheckpointCodec.Text(r); LootTableId = RunCheckpointCodec.Text(r); TickStarted = r.ReadInt64();
            int count = r.ReadInt32();
            if (count <= 0 || count > r.BaseStream.Length - r.BaseStream.Position) throw new InvalidDataException("run.checkpoint.encoding");
            var floors = new RunnableFloorSnapshot[count];
            for (int i = 0; i < count; i++) floors[i] = RunnableFloorSnapshot.ReadCheckpoint(r);
            Floors = Array.AsReadOnly(floors);
        }
        internal static ActiveFloorRunSnapshot ReadCheckpoint(BinaryReader r) => new ActiveFloorRunSnapshot(r);
        // Admission preparation owns its template privately. Share only immutable
        // leaves; no writable snapshot array/monster record crosses executions.
        internal ActiveFloorRunSnapshot CopyForExecution() => new ActiveFloorRunSnapshot(this);
        // The topology already owns assignment/option identity. Bind actual
        // condition from that same ownership set before successor admission.
        internal ActiveFloorRunSnapshot WithActualMonsterStarts(MonsterContinuityState starts)
        {
            if (starts?.Records == null || monsterOwnership == null ||
                starts.Records.Length != monsterOwnership.Count || starts.Records.Any(record => record == null) ||
                !starts.Records.Select(record => record.AssignmentId).SequenceEqual(
                    monsterOwnership.Keys.OrderBy(id => id, StringComparer.Ordinal), StringComparer.Ordinal))
                throw new InvalidDataException("run.checkpoint.invalid_inputs");
            return new ActiveFloorRunSnapshot(this) {
                monsterStarts = starts.Copy(),
                monsterOptions = starts.Records.Select(record => monsterOwnership[record.AssignmentId]).ToArray(),
                MonsterStartLevel = 0
            };
        }
        private ActiveFloorRunSnapshot(ActiveFloorRunSnapshot source)
        {
            exactNumbers = source.exactNumbers;
            configuration = source.configuration; loot = source.loot; knowledge = source.knowledge;
            floorKnowledge = source.floorKnowledge; initialRuntime = source.initialRuntime;
            TickStarted = source.TickStarted; PostureId = source.PostureId; LootTableId = source.LootTableId;
            Floors = source.Floors; CombatRules = source.CombatRules;
            ActiveManaRuleReference = source.ActiveManaRuleReference;
            trapInputs = source.trapInputs;
            CombatBounds = (CombatC0RoomBounds[])source.CombatBounds.Clone();
            monsterStarts = source.monsterStarts?.Copy();
            monsterOptions = source.monsterOptions == null ? null : (string[])source.monsterOptions.Clone();
            monsterOwnership = source.monsterOwnership;
            MonsterStartLevel = source.MonsterStartLevel;
            MonsterReadinessNumerator = source.MonsterReadinessNumerator;
            MonsterReadinessDenominator = source.MonsterReadinessDenominator;
        }
        // Used only by the separate format-2 reader on newly owned snapshot bytes.
        internal void RestoreCombatInputs(CombatC0QualificationConfig rules, CombatC0RoomBounds[] bounds, MonsterContinuityState starts,
            int level, int numerator, int denominator, string[] options)
        {
            CombatRules = rules; CombatBounds = (CombatC0RoomBounds[])bounds.Clone(); monsterStarts = starts?.Copy();
            MonsterStartLevel = level; MonsterReadinessNumerator = numerator; MonsterReadinessDenominator = denominator;
            monsterOptions = options == null ? null : (string[])options.Clone();
        }
        // A native visit's facts are part of a saved identity, so their numbers have the form of a native save. The current
        // game's checkpoints keep Unity's text.
        private readonly bool exactNumbers;
        internal static string Text(object value, bool exactNumbers) =>
            exactNumbers ? SaveJson.Write(value) : JsonUtility.ToJson(value);
        internal static T Read<T>(string text, bool exactNumbers) =>
            exactNumbers ? SaveJson.Read<T>(text) : JsonUtility.FromJson<T>(text);
        private ActiveFloorRunSnapshot(RunnableFloorSnapshot[] floors, RunSimulationConfig config, LootConfig lootConfig, string lootTableId, SharedBranchKnowledgeAuthority branchKnowledge, SharedFloorKnowledgeAuthority sharedFloorKnowledge, SaveData executionInputs, string postureId, bool exactNumbers)
        { this.exactNumbers = exactNumbers; Floors = Array.AsReadOnly(floors); configuration = ActiveFloorRunSnapshot.Text(config, exactNumbers);
          knowledge = ActiveFloorRunSnapshot.Text(branchKnowledge, exactNumbers);
          floorKnowledge = ActiveFloorRunSnapshot.Text(sharedFloorKnowledge, exactNumbers);
          initialRuntime = ActiveFloorRunSnapshot.Text(executionInputs.structureRuntime, exactNumbers); TickStarted = executionInputs.totalTicks; PostureId = postureId;
          loot = lootConfig == null ? null : ActiveFloorRunSnapshot.Text(lootConfig, exactNumbers); LootTableId = lootTableId ?? config.LootTableId; }

        public static ActiveFloorRunSnapshot Create(DetachedCompleteSaveValidationResult owned,
            ProductionSpatialContentSnapshot production, RunSimulationConfig config, CanonicalSpatialSerializationLimits limits, LootConfig lootConfig = null, string lootTableId = null, SaveData executionInputs = null, string postureId = RunPostureResolver.BalancedId) =>
            Create(owned, production, config, limits, lootConfig, lootTableId, executionInputs, postureId, null);

        internal static ActiveFloorRunSnapshot Create(DetachedCompleteSaveValidationResult owned,
            ProductionSpatialContentSnapshot production, RunSimulationConfig config, CanonicalSpatialSerializationLimits limits,
            LootConfig lootConfig, string lootTableId, SaveData executionInputs, string postureId,
            CorridorTrapPermission? trapPermission, MonsterContinuityState actualMonsterStarts = null,
            SettlementKnowledge? predecessorKnowledge = null, bool nativeRuntimeSpatial = false,
            MonsterRecoveryRules monsterRules = null)
        {
            if (owned?.IsValid != true || !owned.CurrentTargetValidated || production == null ||
                !PhaseSixRunConfigValidation.IsValid(config?.PhaseSix) || !PhaseFiveBConfigValidation.IsValid(config.PhaseFiveB))
                throw new ArgumentException(PhaseSixRunConfigValidation.Invalid);
            executionInputs = executionInputs ?? Read<SaveRoot>(System.Text.Encoding.UTF8.GetString(owned.GetBytes()), limits.Serialized.ExactNumbers).primary;
            if (executionInputs?.structureRuntime == null) throw new ArgumentException(PhaseFiveBRouteProjection.InvalidRoute);
            if (lootConfig == null || (!LootRollResolver.Resolve(lootConfig, lootTableId ?? config.LootTableId, 0).success ||
                !lootConfig.tables.Any(t => t.id == (lootTableId ?? config.LootTableId))))
                throw new ArgumentException(PhaseSixRunConfigValidation.Invalid);
            bool nativeFine = owned.FinePublication != null;
            if (nativeRuntimeSpatial && !nativeFine) throw new ArgumentException(PhaseFiveBRouteProjection.InvalidRoute);
            var state = nativeRuntimeSpatial ? executionInputs.validatedCanonicalSpatialState : owned.State;
            var corridors = nativeRuntimeSpatial ? executionInputs.corridorContent : owned.CorridorContent;
            var facade = new SaveData { validatedCanonicalSpatialState = state,
                canonicalSpatialAuthority = state.Authority, spatialFloors = state.Floors };
            if (!CanonicalActiveFloorResolver.TryResolve(facade, limits.Spatial, out int count) || count == 0 ||
                count > config.PhaseSix.MaximumActiveFloors || count - 1 > config.PhaseSix.MaximumTransitions ||
                !DetachedCanonicalProductionSemanticValidation.Validate(state, production, config, limits.Spatial,
                    nativeRoomPlacement: nativeFine).IsValid)
                throw new ArgumentException(PhaseFiveBRouteProjection.InvalidRoute);
            string[] independentRules = { config.PhaseSix.ObjectiveRuleSourceId, config.PhaseSix.TransitionRuleSourceId,
                config.PhaseFiveB.BranchDecision.RuleSourceId, config.PhaseFiveB.PartyRuleSourceId,
                config.PhaseFiveB.BehaviorRuleSourceId, config.PhaseFiveB.IntelligenceRuleSourceId };
            if (independentRules.Distinct(StringComparer.Ordinal).Count() != independentRules.Length)
                throw new ArgumentException(PhaseSixRunConfigValidation.Invalid);
            int branchAssignments = config.PhaseFiveB.BranchDecision.MaximumAssignmentsPerBranch;
            if (trapPermission.HasValue)
                branchAssignments = Math.Max(branchAssignments, checked(trapPermission.Value.MaximumSlots +
                    production.Catalog.Corridors.Max(corridor => corridor.LootCapacity)));
            var floors = new List<RunnableFloorSnapshot>();
            foreach (var floor in state.Floors.Where(f => f.ActivationState == FloorActivationState.Active)
                .OrderBy(f => f.FloorIndex).ThenBy(f => f.FloorInstanceId, StringComparer.Ordinal))
            {
                if (floor.FloorIndex != floors.Count) throw new ArgumentException(PhaseFiveBRouteProjection.InvalidRoute);
                var plan = PhaseFiveBRouteProjection.ResolveFloor(state, corridors, floor, production, config,
                    predecessorKnowledge?.Branch ?? owned.BranchKnowledge);
                foreach (var room in plan.RequiredRooms)
                {
                    room.Room.Spatial = IntraroomSnapshot.Capture(floor, room.NodeId, production.Catalog,
                        owned.RoomContentOccupancy, limits.Spatial);
                    if (!nativeFine) IntraroomTraversal.Plan(room.Room);
                }
                if (floor.FloorIndex > 0 && plan.RequiredRooms.Length == 0)
                    throw new ArgumentException(PhaseFiveBRouteProjection.InvalidRoute);
                foreach (var assignment in plan.RequiredRooms.SelectMany(r => r.Room.OrderedAssignments())
                    .Concat(plan.Forks.SelectMany(f => f.Assignments).Select(a => new RunRoomAssignment {
                        AssignmentId = a.AssignmentId, CategoryId = a.CategoryId, OptionId = a.OptionId, Sequence = a.Sequence })))
                    if (assignment.CategoryId != MvpDungeonPlacementIds.LootNodeCategoryId &&
                        !config.PhaseFiveB.DamageProfiles.Any(p => p.OptionId == assignment.OptionId && p.CategoryId == assignment.CategoryId))
                        throw new ArgumentException(PhaseSixRunConfigValidation.Invalid);
                if (plan.Forks.Length > config.PhaseFiveB.BranchDecision.MaximumDecisionsPerFloor ||
                    plan.Forks.Any(f => f.Assignments.Length > branchAssignments))
                    throw new ArgumentException(BranchRunWorkload.WorkloadExceeded);
                if (!FloorKnowledgeApplicability.TryCompute(state, corridors, limits,
                    floor.FloorInstanceId, out string fingerprint))
                    throw new ArgumentException(PhaseFiveBRouteProjection.InvalidRoute);
                floors.Add(new RunnableFloorSnapshot(floor, plan, fingerprint,
                    RunConnectionSnapshot.Capture(floor, plan, production.Catalog, limits.Spatial.MaximumMaterializedTiles), limits.Serialized.ExactNumbers));
            }
            if (floors.Sum(f => f.MaterializePlan().Forks.Length) > config.PhaseFiveB.BranchDecision.MaximumDecisionsPerRun)
                throw new ArgumentException(BranchRunWorkload.WorkloadExceeded);
            var capturedConfiguration = config;
            if (branchAssignments != config.PhaseFiveB.BranchDecision.MaximumAssignmentsPerBranch)
            {
                capturedConfiguration = Read<RunSimulationConfig>(Text(config, limits.Serialized.ExactNumbers), limits.Serialized.ExactNumbers);
                capturedConfiguration.PhaseFiveB.BranchDecision.MaximumAssignmentsPerBranch = branchAssignments;
            }
            var snapshot = new ActiveFloorRunSnapshot(floors.ToArray(), capturedConfiguration, lootConfig, lootTableId,
                predecessorKnowledge?.Branch ?? owned.BranchKnowledge, predecessorKnowledge?.Floor ?? owned.FloorKnowledge,
                executionInputs, postureId, limits.Serialized.ExactNumbers);
            if (trapPermission.HasValue) snapshot.BindTraps(corridors, trapPermission.Value);
            snapshot.CombatRules = config.CombatC0?.Capture();
            if (actualMonsterStarts == null) snapshot.monsterStarts = owned.MonsterContinuity?.Copy();
            if (snapshot.CombatRules != null)
            {
                // Rules a caller already captured need no asset load, which only the main thread may do.
                var recovery = monsterRules ?? MonsterRecoveryRules.Capture(config);
                snapshot.MonsterStartLevel = recovery.InitialLevel;
                snapshot.MonsterReadinessNumerator = recovery.ReadinessNumerator;
                snapshot.MonsterReadinessDenominator = recovery.ReadinessDenominator;
                snapshot.monsterOwnership = MonsterContinuity.Owned(state)
                    .ToDictionary(m => m.Id, m => m.Option, StringComparer.Ordinal);
                snapshot.monsterOptions = snapshot.monsterStarts?.Records.Select(m => snapshot.monsterOwnership[m.AssignmentId]).ToArray();
                var catalog = production.Catalog;
                snapshot.CombatBounds = floors.SelectMany(f => f.MaterializePlan().RequiredRooms.Select(r => {
                    var spatial = r.Room.Spatial;
                    var shape = catalog.Rooms.Single(d => d.RoomDefinitionId == spatial.RoomDefinitionId).GrossFootprint;
                    return new CombatC0RoomBounds(spatial.FloorInstanceId, spatial.RoomInstanceId, shape.Width, shape.Height);
                })).ToArray();
            }
            return actualMonsterStarts == null ? snapshot : snapshot.WithActualMonsterStarts(actualMonsterStarts);
        }
    }
}
