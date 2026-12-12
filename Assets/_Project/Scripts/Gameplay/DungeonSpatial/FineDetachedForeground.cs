using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Nonpublishable foreground execution. The first supported composition is
    // manual admission, validated room and corridor traps, and eligible foreground ticks.
    internal sealed class FineDetachedForeground
    {
        private const string Invalid = "fine.foreground.unproven";
        private const string Unsupported = "fine.foreground.unsupported_slice";
        private const string ManifestSha256 = "4681a8d24d7065f9aeb057d5db0523916c806d1956bf70dc3fd742fa4a023a8b";
        private const string Executable = "fine.foreground.room_traps.v1";

        internal readonly struct Address
        {
            internal readonly string Assignment;
            internal readonly FineCell RoomLocal;
            internal readonly CardinalOrientation Orientation;
            internal readonly int? Segment;

            internal Address(string assignment, FineCell local, CardinalOrientation orientation, int? segment = null)
            {
                Assignment = assignment;
                RoomLocal = local;
                Orientation = orientation;
                Segment = segment;
            }
        }

        [Serializable]
        private sealed class Row
        {
            public string Id = null, Kind = null;
            public int[] Values = null;
        }

        [Serializable]
        private sealed class Manifest
        {
            public Row[] Rows = null;
        }

        private sealed class Deployment
        {
            internal readonly CapturedTrap Owner;
            internal readonly FineTrapTrigger Trigger;

            internal Deployment(CapturedTrap owner, FineTrapTrigger trigger)
            {
                Owner = owner;
                Trigger = trigger;
            }
        }

        // Unity's run-history projection omits transient admitted roster and
        // active-mana evidence. Keep their immutable causal receipt on the cut.
        internal sealed class TerminalReceipt
        {
            internal readonly FineOuterTime At;
            internal readonly string RunId;
            internal readonly string Reason;
            internal readonly RunActiveManaReport Mana;
            internal readonly IReadOnlyList<(string Id, int Level, bool Elite, int MaxHealth, int Health)> Roster;

            internal TerminalReceipt(FineOuterTime at, RunOutcomeRecord outcome, RunActiveManaReport mana)
            {
                At = at;
                RunId = outcome.RunId;
                Reason = outcome.ReasonKey;
                Mana = mana;
                Roster = Array.AsReadOnly(outcome.Party.Members.Select(member =>
                    (CombatC0Kernel.MemberId(outcome.Party, member.MemberOrdinal), member.Level,
                        member.IsElite, member.MaxHealth, member.CurrentHealth)).ToArray());
            }

            internal bool SameAs(TerminalReceipt other) => other != null && At.Equals(other.At) &&
                RunId == other.RunId && Reason == other.Reason && Roster.SequenceEqual(other.Roster) &&
                Mana.DeathMana == other.Mana.DeathMana && Mana.AdventurerSpillMana == other.Mana.AdventurerSpillMana &&
                Mana.MonsterSpillMana == other.Mana.MonsterSpillMana && Mana.WalletBefore == other.Mana.WalletBefore &&
                Mana.WalletAfter == other.Mana.WalletAfter;
        }

        private sealed class State
        {
            internal FineForegroundClock Clock;
            internal FineMotion Motion;
            internal TrapApparatusState Apparatus;
            internal SaveData Runtime;
            internal long TickOrdinal;
            internal FineOuterTime RetiredAt, PendingMaintenance;
            internal MonsterContinuityState Continuity;
            internal double RestorationSpent;
            internal TerminalReceipt CompletedRun;

            internal State Fork() => new State {
                Clock = Clock.Fork(), Motion = Motion.ForkCanonical(), Apparatus = Apparatus,
                Runtime = CopyRuntime(Runtime), TickOrdinal = TickOrdinal,
                RetiredAt = RetiredAt, PendingMaintenance = PendingMaintenance, Continuity = Continuity.Copy(),
                RestorationSpent = RestorationSpent, CompletedRun = CompletedRun
            };
        }

        private sealed class Transaction
        {
            internal readonly object Token = new object();
            internal readonly State Prior, Working;
            internal int Applied;

            internal Transaction(State prior)
            {
                Prior = prior;
                Working = prior.Fork();
            }
        }

        private readonly struct Input
        {
            internal readonly ForegroundObservation Observation;
            internal readonly string Actor;
            internal readonly int Dx, Dy;

            internal Input(ForegroundObservation observation) : this() { Observation = observation; }
            internal Input(string actor, int dx, int dy) : this() { Actor = actor; Dx = dx; Dy = dy; }
        }

        private readonly DetachedCanonicalSaveSession root;
        private readonly SaveService owner;
        private readonly TimeService time;
        private readonly DetachedCanonicalSaveSession.ForegroundPredecessor lineage;
        private readonly DetachedCompleteSaveValidationResult owned;
        private readonly SaveData rootRuntime;
        private readonly DetachedCurrentTargetValidationContext validationContext;
        private readonly byte[] manifest;
        private readonly Address[] placements;
        private readonly List<Input> transcript = new List<Input>();
        private readonly Deployment[] deployments;
        private readonly FineOuterTime admittedAt;
        private readonly long nextOuterWork;
        private readonly int maximumEvents;
        private readonly long tickWidth;
        private readonly RecoveryRuntimeInputs inputs;
        private readonly CanonicalPassiveManaService passive;
        private readonly ActiveFloorRunSnapshot snapshot;
        private readonly ActualAdmittedRoster admittedRoster;
        private readonly string completionRegion;
        private readonly RunSimulationService engine;
        private readonly int sequence;
        private readonly SpatialSerializedInputLimits serializationLimits;
        private State confirmed;
        private Transaction current;

        internal FineFloorGeometry Geometry { get; }
        internal string AdmissionIdentity { get; }
        internal string CompletionRegion => completionRegion;
        internal FineOuterTime RetiredAt => confirmed.RetiredAt;
        internal bool Occupied => !confirmed.RetiredAt.IsInitialized;
        internal int TerminalCount => confirmed.Runtime.runHistory.RecentOutcomes.Count(o => o.RunId == RunSimulationService.RunId(sequence));
        internal int ClearedRooms => confirmed.Runtime.runHistory.LatestOutcome?.ClearedRoomCount ?? 0;
        internal double RestorationSpent => confirmed.RestorationSpent;
        internal TerminalReceipt CompletedRun => confirmed.CompletedRun;
        internal double Wallet => confirmed.Runtime.structureRuntime.ManaReserve;
        internal long TotalTicks => confirmed.Runtime.totalTicks;
        internal double? PaidResearchUnits => confirmed.Runtime.researchProgress?.ProgressUnits;
        internal FineOuterTime ProcessedThrough => confirmed.Clock.ProcessedThrough;
        internal FineOuterTime AcceptedThrough => confirmed.Clock.AcceptedThrough;
        internal long? ClosedThrough => confirmed.Clock.ClosedThrough;
        internal FineMotion.ActorDefinition[] Roster => confirmed.Motion.InspectCommitted();
        internal long? NextLocalDeadline => confirmed.Motion.NextDeadline;
        internal FineReachedTrap Reached => confirmed.Motion.NextTrapContact;
        internal FineTrapOutcome[] Effects => confirmed.Motion.TrapOutcomes.ToArray();
        internal bool Ready(string assignment) => confirmed.Apparatus.IsReady(assignment);
        internal double PaymentBasis(string assignment) => confirmed.Apparatus.RefundBasis(assignment);
        internal bool CorpseAt(FineCell cell) => confirmed.Motion.HasCorpse(cell);

        internal static FineDetachedForeground Open(SaveService owner, TimeService time,
            DetachedCurrentTargetValidationContext context, byte[] manifest, IEnumerable<Address> placement)
        {
            var root = owner.CanonicalSession;
            var owned = root.ValidateForegroundPredecessor(context, out var lineage);
            var inputs = context.RecoveryInputs;
            if (lineage?.Matches(root) != true || inputs?.Progression == null || inputs.TrapRestoration == null ||
                owned.TrapApparatus == null || !owned.LivingDungeon.IsClosed || owned.LivingDungeon.Parties.Count != 0 ||
                !CanonicalMvpRouteProjection.TryPublishValidated(owned, context.Production, out var runtime, out _))
                throw new InvalidOperationException(Invalid);
            if (manifest == null || SpatialContractSha256.Compute(manifest) != ManifestSha256)
                throw new ArgumentException("fine.foreground.unbound_content");
            var rows = JsonUtility.FromJson<Manifest>(Encoding.UTF8.GetString(manifest)).Rows;
            return new FineDetachedForeground(owner, time, root, lineage, owned, context, runtime, rows, manifest, placement);
        }

        private FineDetachedForeground(SaveService owner, TimeService time, DetachedCanonicalSaveSession root,
            DetachedCanonicalSaveSession.ForegroundPredecessor lineage, DetachedCompleteSaveValidationResult owned,
            DetachedCurrentTargetValidationContext context, SaveData runtime, Row[] rows, byte[] manifest, IEnumerable<Address> placement)
        {
            this.root = root;
            this.owner = owner;
            this.time = time;
            this.lineage = lineage;
            this.owned = owned;
            rootRuntime = runtime;
            validationContext = context;
            this.manifest = (byte[])manifest.Clone();
            placements = placement.OrderBy(a => a.Assignment, StringComparer.Ordinal).ToArray();
            serializationLimits = context.Limits.Serialized;
            inputs = context.RecoveryInputs;
            var rules = inputs.Progression.Combat;
            var config = inputs.Configuration;
            // A validated closed, empty root proves initial vacancy. Reuse the
            // canonical restoration order before pinning incoming occupation.
            var admissionRuntime = CopyRuntime(runtime);
            var continuity = owned.MonsterContinuity.Copy();
            double available = admissionRuntime.structureRuntime.ManaReserve;
            var maintenance = MonsterContinuity.RestoreVacant(continuity, owned.State, inputs.Monsters,
                available, new HashSet<string>(StringComparer.Ordinal), inputs.TrapRestoration, owned.TrapApparatus,
                owned.CorridorContent);
            admissionRuntime.structureRuntime.ManaReserve = maintenance.Wallet;
            snapshot = ActiveFloorRunSnapshot.Create(owned, context.Production, config, context.Limits,
                inputs.Loot, null, admissionRuntime, RunPostureResolver.BalancedId,
                inputs.TrapPermission(owned.CompletedResearch), continuity);
            snapshot.BindActiveMana(rules.Identity);
            sequence = Math.Max(1, runtime.runHistory.NextRunSequence);
            if (sequence == int.MaxValue) throw new InvalidOperationException(Unsupported);
            string runId = RunSimulationService.RunId(sequence);
            var roster = admittedRoster = ActualAdmittedRoster.FromSelection(RunPartyGenerator.Create(config.PhaseFiveB, runId), null, null);
            var admission = new ActualCombatAdmission(rules, roster, snapshot.Floors.Select(floor => floor.EntranceSocket));
            admission.Validate(snapshot);

            var floor = owned.State.Floors.Single(f => f.FloorInstanceId == snapshot.Floors[0].FloorInstanceId);
            if (snapshot.Floors.Count != 1 || floor.RoomContents.Assignments.Any(a => a.CategoryId != MvpDungeonPlacementIds.TrapCategoryId) ||
                owned.CorridorContent.Assignments.Any(a => a.FloorInstanceId == floor.FloorInstanceId &&
                    a.CategoryId != MvpDungeonPlacementIds.TrapCategoryId))
                throw new InvalidOperationException(Unsupported);
            var catalog = context.Production.Catalog;
            var projection = new FineFloorProjection(floor, catalog,
                new SpatialValidationWorkloadLimits(context.Limits.Spatial.MaximumMaterializedTiles), Array.Empty<FineCell>());
            Geometry = projection.Geometry;
            var terminal = floor.FixedStructures.Single(f => f.Kind == FixedSpatialStructureKind.CompletionTerminal);
            completionRegion = "fixed:" + terminal.FixedStructureInstanceId;
            var addresses = placements;
            var captured = TrapApparatusState.Deployed(owned.State, owned.CorridorContent)
                .Where(t => t.FloorId == floor.FloorInstanceId).OrderBy(t => t.AssignmentId, StringComparer.Ordinal).ToArray();
            if (captured.Length == 0 || !addresses.Select(a => a.Assignment).SequenceEqual(captured.Select(t => t.AssignmentId)))
                throw new ArgumentException("fine.foreground.incomplete_placement");
            engine = new RunSimulationService(config, inputs.Loot);
            var timing = rows.Single(r => r.Kind == "Timing").Values;
            var fixtures = new Dictionary<string, List<(FineCategory Category, int Weight, FineCell[] Mask)>>(StringComparer.Ordinal);
            var passages = new Dictionary<string, List<(FineFloorProjection.PassageAddress, FineCategory, FineMask)>>(StringComparer.Ordinal);
            var floorTag = snapshot.Floors[0].KnowledgeFingerprint;
            var byAssignment = placements.ToDictionary(a => a.Assignment, StringComparer.Ordinal);
            var order = floor.RoomContents.Assignments.Select(a => (a.AssignmentId, a.Sequence))
                .Concat(owned.CorridorContent.Assignments.Where(a => a.FloorInstanceId == floor.FloorInstanceId)
                    .Select(a => (a.AssignmentId, a.Sequence)))
                .ToDictionary(a => a.AssignmentId, a => a.Sequence, StringComparer.Ordinal);
            deployments = captured.OrderBy(t => order[t.AssignmentId]).ThenBy(t => t.AssignmentId, StringComparer.Ordinal)
                .Select((trap, index) => Compile(trap, byAssignment[trap.AssignmentId], index)).ToArray();

            foreach (var pair in fixtures)
            {
                var room = floor.Layout.Rooms.Single(r => r.RoomInstanceId == pair.Key);
                var budget = rows.Single(r => r.Id == room.RoomDefinitionId && r.Kind == "Room").Values;
                var budgetByCategory = new Dictionary<FineCategory, int> {
                    { FineCategory.Monster, budget[0] }, { FineCategory.Trap, budget[1] }, { FineCategory.Loot, budget[2] }
                };
                var eligible = new HashSet<FineCell>(pair.Value.SelectMany(f => f.Mask).Where(Geometry.Walkable));
                if (FinePlacement.ValidateRoom(pair.Value, budgetByCategory, eligible) != null)
                    throw new ArgumentException("fine.foreground.invalid_placement");
            }

            var permission = inputs.TrapPermission(owned.CompletedResearch);
            foreach (var pair in passages)
                if (!permission.HasValue || !projection.ValidateCorridorFixtures(pair.Key, permission.Value, pair.Value))
                    throw new ArgumentException("fine.foreground.invalid_passage_placement");

            long start = Math.Max(0, owned.LivingDungeon.Scheduler?.ClosedThrough ?? -1);
            admittedAt = new FineOuterTime(start, 0);
            tickWidth = checked((long)inputs.Bootstrap.tickSeconds * inputs.TwoFloor.UnitsPerSecond);
            if (tickWidth <= 0 || inputs.TwoFloor.UnitsPerSecond != 1000 ||
                runtime.researchProgress != null && !ResearchTimingRules.IsPaidReference(runtime.researchProgress.RuleSourceIdUsed))
                throw new InvalidOperationException(Unsupported);
            nextOuterWork = owned.LivingDungeon.Scheduler?.NextOpportunityTime ?? long.MaxValue;
            passive = new CanonicalPassiveManaService(inputs.Passive, inputs.Economy, new FormulaEngine(),
                context.Limits.Spatial, inputs.Bootstrap.tickSeconds);
            maximumEvents = inputs.TwoFloor.MaximumBoundaryEvents;
            if (checked(roster.Members.Count * deployments.Length) > maximumEvents)
                throw new InvalidOperationException("fine.foreground.work_exhausted");
            var party = roster.CreateParty(config.PhaseFiveB, runId, rules);
            var occupied = new HashSet<FineCell>();
            var entry = floor.FixedStructures.Single(s => s.Kind == FixedSpatialStructureKind.Entrance);
            var footprint = catalog.FixedStructures.Single(s => s.StructureDefinitionId == entry.FixedStructureDefinitionId).GrossFootprint;
            var entranceCells = Rectangle(footprint.Width * FineProjection.Scale, footprint.Height * FineProjection.Scale)
                .Select(cell => FineProjection.ToFloor(cell, footprint.Width * FineProjection.Scale,
                    footprint.Height * FineProjection.Scale, entry.Anchor, entry.Orientation)).OrderBy(cell => cell).ToArray();
            var actors = new List<FineMotion.ActorDefinition>();
            foreach (var member in party.Members)
            {
                var body = rows.Single(r => r.Id == member.ClassId && r.Kind == "Actor").Values;
                var mask = new FineMask(Rectangle(body[0], body[1]));
                var candidates = entranceCells.Where(cell => Geometry.Fits(mask, cell) && mask.At(cell)
                    .All(p => Geometry.Region(p) == Geometry.EntranceRegion && !occupied.Contains(p))).ToArray();
                if (candidates.Length == 0) throw new InvalidOperationException("fine.foreground.entrance_pack");
                var anchor = candidates[0];
                occupied.UnionWith(mask.At(anchor));
                actors.Add(new FineMotion.ActorDefinition(roster.Members[member.MemberOrdinal].Id, anchor, mask, body[2],
                    member.CurrentHealth, member.TrapExpertise, member.FormationPriority, runId + "/" + floor.FloorInstanceId));
            }
            var motion = new FineMotion(Geometry, actors, timing[0], timing[1], timing[4],
                new FineTrapContacts(deployments.Select(t => t.Trigger), checked(timing[6] * 1000L),
                    config.PhaseFiveB.TrapMitigationCoefficient, null));
            var clock = new FineForegroundClock();
            clock.Accept(start);
            if (!clock.TryClose(clock.SelectExpeditionMotion(admittedAt, sequence, motion, null), false))
                throw new InvalidOperationException(Invalid);
            confirmed = new State {
                Clock = clock, Motion = motion, Apparatus = maintenance.Traps,
                Runtime = admissionRuntime, TickOrdinal = start / tickWidth, Continuity = continuity,
                RestorationSpent = maintenance.TrapRestoration
            };
            AdmissionIdentity = RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(writer =>
            {
                writer.Write(Executable);
                writer.Write(SpatialContractSha256.Compute(owned.GetBytes()));
                writer.Write(ManifestSha256);
                writer.Write(FineRetreatPolicy.ProtectedId);
                writer.Write(1);
                writer.Write(start);
                writer.Write(admission.Capture(sequence, snapshot, inputs.TwoFloor.Timing));
                writer.Write(ApparatusBytes(maintenance.Traps));
                foreach (var deployment in deployments) writer.Write(deployment.Trigger.PlacementBinding);
            }));

            Deployment Compile(CapturedTrap trap, Address address, int index)
            {
                if (trap.InRoom == address.Segment.HasValue)
                    throw new ArgumentException("fine.foreground.invalid_address_kind");
                var shape = rows.Single(r => r.Kind == "Trap" && r.Id == trap.OptionId).Values;
                var triggerShape = rows.Single(r => r.Kind == "Trigger" && r.Id == trap.OptionId).Values;
                FineCell[] Offsets(int width, int height) => Rectangle(width, height)
                    .Select(cell => FineProjection.Rotate(cell, width, height, address.Orientation)).ToArray();
                var mask = Offsets(shape[1], shape[2]);
                var triggerMask = Offsets(triggerShape[0], triggerShape[1]);
                string routeIdentity = "";
                FineCell[] fixture, trigger;
                if (trap.InRoom)
                {
                    var room = floor.Layout.Rooms.Single(r => r.RoomInstanceId == trap.ContainerId);
                    var roomShape = catalog.Rooms.Single(r => r.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint;
                    FineCell Project(FineCell cell) => FineProjection.ToFloor(address.RoomLocal.Offset(cell.X, cell.Y),
                        checked(roomShape.Width * FineProjection.Scale), checked(roomShape.Height * FineProjection.Scale),
                        room.Anchor, room.Orientation);
                    fixture = mask.Select(Project).ToArray();
                    trigger = triggerMask.Select(Project).ToArray();
                    if (!Geometry.ContainsStationBody("room:" + room.RoomInstanceId, fixture) ||
                        !Geometry.ContainsStationBody("room:" + room.RoomInstanceId, trigger))
                        throw new ArgumentException("fine.foreground.invalid_placement");
                    if (!fixtures.TryGetValue(room.RoomInstanceId, out var roomFixtures))
                        fixtures.Add(room.RoomInstanceId, roomFixtures = new List<(FineCategory, int, FineCell[])>());
                    roomFixtures.Add((FineCategory.Trap, shape[0], fixture));
                }
                else
                {
                    int segment = address.Segment.Value;
                    var anchor = projection.AtPassage(trap.ContainerId, segment, address.RoomLocal);
                    if (!projection.SegmentTile(anchor).Equals(trap.Tile))
                        throw new ArgumentException("fine.foreground.incorrect_passage_segment");
                    routeIdentity = anchor.Lineage;
                    FineCell Project(FineCell cell) => projection.ToPassageCell(trap.ContainerId, segment,
                        address.RoomLocal.Offset(cell.X, cell.Y));
                    fixture = mask.Select(Project).ToArray();
                    trigger = triggerMask.Select(Project).ToArray();
                    if (!passages.TryGetValue(trap.ContainerId, out var passageFixtures))
                        passages.Add(trap.ContainerId, passageFixtures = new List<(FineFloorProjection.PassageAddress, FineCategory, FineMask)>());
                    passageFixtures.Add((anchor, FineCategory.Trap, new FineMask(mask)));
                }
                if (!Geometry.FitsCells(new HashSet<FineCell>(fixture)) || trigger.Except(fixture).Any())
                    throw new ArgumentException("fine.foreground.invalid_placement");
                string identity = RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(writer =>
                {
                    writer.Write(Executable);
                    writer.Write(ManifestSha256);
                    writer.Write(trap.Identity);
                    writer.Write(floorTag);
                    writer.Write(routeIdentity);
                    writer.Write(address.Segment ?? -1);
                    writer.Write(address.RoomLocal.X);
                    writer.Write(address.RoomLocal.Y);
                    writer.Write((int)address.Orientation);
                    foreach (var cell in trigger.OrderBy(cell => cell)) { writer.Write(cell.X); writer.Write(cell.Y); }
                }));
                var damage = config.PhaseFiveB.DamageProfiles.Single(d => d.CategoryId == MvpDungeonPlacementIds.TrapCategoryId &&
                    d.OptionId == trap.OptionId);
                var effects = MvpPlacementEffectsResolver.ResolvePlacements(new[] {
                    new MvpDungeonPlacementEntry(MvpDungeonPlacementIds.TrapCategoryId, trap.OptionId, 0) }, config);
                return new Deployment(trap, new FineTrapTrigger(trap.AssignmentId, identity, index, trigger,
                    damage.MinimumDamage, damage.MaximumDamage, engine.FineTrapSeverity(snapshot, trap.OptionId), effects.HeatPressure));
            }
        }

        private static IEnumerable<FineCell> Rectangle(int width, int height) =>
            from x in Enumerable.Range(0, width) from y in Enumerable.Range(0, height) select new FineCell(x, y);

        internal void Observe()
        {
            RequireIdle();
            ReserveTranscriptInput();
            AcceptObservation(time.CaptureForegroundObservation(root));
        }

        private void AcceptObservation(ForegroundObservation observation)
        {
            if (observation.Context != ForegroundObservationContext.EligibleForeground ||
                !observation.IsCurrentFor(time) || !observation.Matches(root, rootRuntime))
                throw new InvalidOperationException(Invalid);
            if (observation.CapturedThrough >= nextOuterWork) throw new InvalidOperationException(Unsupported);
            if (observation.CapturedThrough == confirmed.Clock.AcceptedThrough.Milliseconds) return;
            var next = confirmed.Fork();
            next.Clock.Accept(observation.CapturedThrough);
            transcript.Add(new Input(observation));
            confirmed = next;
        }

        internal void StartStep(string actor, int dx, int dy)
        {
            RequireIdle();
            ReserveTranscriptInput();
            if (confirmed.RetiredAt.IsInitialized) throw new InvalidOperationException("fine.foreground.retired");
            if (!confirmed.Clock.ProcessedThrough.Equals(confirmed.Clock.AcceptedThrough))
                throw new InvalidOperationException("fine.foreground.owed_prefix");
            var next = confirmed.Fork();
            next.Motion.ReachDecisionTime(next.Clock.ProcessedThrough.ElapsedSince(admittedAt));
            if (next.Motion.Start(new[] { new FineMotion.Request(actor, dx, dy) }).Length != 1)
                throw new InvalidOperationException("fine.foreground.motion_refused");
            transcript.Add(new Input(actor, dx, dy));
            confirmed = next;
        }

        // Replay only externally authenticated commands and observations. Effect
        // receipts are outputs and never accepted as replay inputs.
        internal bool VerifyReference(int grant, out int cuts, out int retainedInputs, out int projectionBytes)
        {
            if (grant <= 0) throw new ArgumentOutOfRangeException(nameof(grant));
            if (!RootCurrent()) throw new InvalidOperationException(Invalid);
            var replay = Open(owner, time, validationContext, manifest, placements);
            if (replay.AdmissionIdentity != AdmissionIdentity) throw new InvalidOperationException(Invalid);
            int consumed = 0;
            foreach (var input in transcript)
            {
                replay.DrainUntil(replay.confirmed.Clock.AcceptedThrough, grant, ref consumed);
                if (input.Observation != null) replay.AcceptObservation(input.Observation);
                else replay.StartStep(input.Actor, input.Dx, input.Dy);
            }
            replay.DrainUntil(confirmed.Clock.ProcessedThrough, grant, ref consumed);
            cuts = consumed;
            retainedInputs = transcript.Count;
            projectionBytes = confirmed.Motion.CanonicalProjection().Length +
                ApparatusBytes(confirmed.Apparatus).Length + Encoding.UTF8.GetByteCount(JsonUtility.ToJson(confirmed.Runtime));
            return Matches(confirmed, replay.confirmed);
        }

        private void DrainUntil(FineOuterTime end, int grant, ref int consumed)
        {
            while (confirmed.Clock.ProcessedThrough.CompareTo(end) < 0)
            {
                var token = Begin();
                while (!Advance(token, grant)) { }
                Promote(token);
                consumed = checked(consumed + 1);
            }
            if (!confirmed.Clock.ProcessedThrough.Equals(end))
                throw new InvalidOperationException(Invalid);
        }

        private void ReserveTranscriptInput()
        {
            if (transcript.Count >= serializationLimits.MaximumCollectionRecords)
                throw new InvalidOperationException("fine.foreground.work_exhausted");
        }

        private bool RootCurrent() => ReferenceEquals(owner.CanonicalSession, root) &&
            !owner.CanonicalPublicationPending && !owner.RequiresCanonicalRecovery && lineage.Matches(root);

        private void RequireIdle()
        {
            if (current != null || !RootCurrent()) throw new InvalidOperationException(Invalid);
        }

        internal object Begin()
        {
            RequireIdle();
            current = new Transaction(confirmed);
            return current.Token;
        }

        private Transaction Require(object token)
        {
            if (current == null || !ReferenceEquals(current.Token, token) ||
                !ReferenceEquals(current.Prior, confirmed) || !RootCurrent())
                throw new InvalidOperationException(Invalid);
            return current;
        }

        internal bool Advance(object token, int grant)
        {
            if (grant <= 0) throw new ArgumentOutOfRangeException(nameof(grant));
            var tx = Require(token);
            try
            {
                var clock = tx.Working.Clock;
                if (!clock.InProgress.IsInitialized && tx.Applied > 0) return true;
                var next = Frontier(tx.Working);
                if (!clock.InProgress.IsInitialized && next.HasValue) clock.Begin(next.Value);
                if (clock.TryClose(next, false)) return true;
                while (grant-- > 0)
                {
                    if (++tx.Applied > maximumEvents)
                        throw new InvalidOperationException("fine.foreground.work_exhausted");
                    Apply(tx.Working, next.Value);
                    next = Frontier(tx.Working);
                    if (clock.TryClose(next, false)) return true;
                }
                return false;
            }
            catch
            {
                current = null;
                throw;
            }
        }

        internal void Abandon(object token)
        {
            Require(token);
            current = null;
        }

        internal void Promote(object token)
        {
            var tx = Require(token);
            if (tx.Working.Clock.InProgress.IsInitialized ||
                !tx.Working.Clock.ProcessedThrough.IsInitialized ||
                tx.Working.Clock.ProcessedThrough.CompareTo(tx.Prior.Clock.ProcessedThrough) <= 0)
                throw new InvalidOperationException("fine.foreground.incomplete_boundary");
            // Only the typed reducers in Apply can construct Working. Re-execute the
            // exact cut to validate its complete permitted projection before adoption.
            var expected = tx.Prior.Fork();
            var next = Frontier(expected);
            if (next.HasValue) expected.Clock.Begin(next.Value);
            for (int index = 0; index < tx.Applied; index++)
            {
                Apply(expected, next.Value);
                next = Frontier(expected);
            }
            if (!expected.Clock.TryClose(next, false) || !Matches(expected, tx.Working))
            {
                current = null;
                throw new InvalidOperationException("fine.foreground.invalid_delta");
            }
            confirmed = expected;
            current = null;
        }

        private FineForegroundClock.Cut? Frontier(State state)
        {
            var clock = state.Clock;
            var next = clock.NextTick(state.TickOrdinal, tickWidth);
            if (!state.RetiredAt.IsInitialized)
            {
                next = clock.SelectExpeditionMotion(admittedAt, sequence, state.Motion, next);
                // The terminal is a causal sibling of the motion/contact that
                // actually establishes the last surviving body or reports wipe.
                if (clock.InProgress.IsInitialized && CanRetire(state.Motion))
                    next = clock.Select(new FineForegroundClock.Cut(clock.InProgress, FineForegroundPhase.Terminal, sequence), next);
            }
            if (state.PendingMaintenance.IsInitialized)
                next = clock.Select(new FineForegroundClock.Cut(state.PendingMaintenance, FineForegroundPhase.Maintenance, sequence), next);
            return next;
        }

        private bool CanRetire(FineMotion motion) =>
            !motion.NextDeadline.HasValue && motion.InspectCommitted().All(actor => actor.Adventurer &&
                actor.Mask.At(actor.Anchor).All(cell => Geometry.Region(cell) == completionRegion));

        private void Apply(State state, FineForegroundClock.Cut cut)
        {
            if (cut.Phase == FineForegroundPhase.Tick) CreditTick(state, cut);
            else if (cut.Phase == FineForegroundPhase.Terminal) Settle(state, cut);
            else if (cut.Phase == FineForegroundPhase.Maintenance) RestoreVacant(state, cut);
            else if (cut.Phase == FineForegroundPhase.Motion)
                state.Motion.CompleteTransitionsAt(cut.At.ElapsedSince(admittedAt));
            else if (cut.Phase == FineForegroundPhase.Trap)
            {
                var contact = state.Motion.NextTrapContact;
                var deployed = deployments.Single(d => ReferenceEquals(d.Trigger, contact?.Trigger));
                if (contact.Due != cut.At.ElapsedSince(admittedAt) || contact.Exposure.Count == 0 ||
                    contact.Exposure.Except(deployed.Trigger.Cells).Any())
                    throw new InvalidOperationException(Invalid);
                var decision = state.Apparatus.Authorize(deployed.Owner, owned.State, owned.CorridorContent);
                var outcome = state.Motion.ResolveTrapContact(contact, decision);
                if (outcome.Reason == FineTrapResolution.Activated)
                    state.Apparatus = state.Apparatus.SetReady(deployed.Owner.AssignmentId, false);
            }
            else throw new InvalidOperationException(Unsupported);
            state.Clock.RecordApplied(cut);
        }

        private bool Matches(State expected, State actual) =>
            expected.Clock.ProcessedThrough.Equals(actual.Clock.ProcessedThrough) &&
            expected.Clock.AcceptedThrough.Equals(actual.Clock.AcceptedThrough) &&
            expected.TickOrdinal == actual.TickOrdinal && expected.RetiredAt.Equals(actual.RetiredAt) &&
            expected.PendingMaintenance.Equals(actual.PendingMaintenance) &&
            expected.RestorationSpent == actual.RestorationSpent &&
            (expected.CompletedRun == null ? actual.CompletedRun == null : expected.CompletedRun.SameAs(actual.CompletedRun)) &&
            ContinuityBytes(expected.Continuity).SequenceEqual(ContinuityBytes(actual.Continuity)) &&
            JsonUtility.ToJson(expected.Runtime.sharedBranchKnowledge) == JsonUtility.ToJson(actual.Runtime.sharedBranchKnowledge) &&
            JsonUtility.ToJson(expected.Runtime.sharedFloorKnowledge) == JsonUtility.ToJson(actual.Runtime.sharedFloorKnowledge) &&
            JsonUtility.ToJson(expected.Runtime) == JsonUtility.ToJson(actual.Runtime) &&
            SameSpatialView(expected.Runtime, actual.Runtime) &&
            expected.Motion.CanonicalProjection().SequenceEqual(actual.Motion.CanonicalProjection()) &&
            ApparatusBytes(expected.Apparatus).SequenceEqual(ApparatusBytes(actual.Apparatus));

        private static bool SameSpatialView(SaveData expected, SaveData actual) =>
            actual.validatedCanonicalSpatialState != null &&
            ReferenceEquals(actual.canonicalSpatialAuthority, actual.validatedCanonicalSpatialState.Authority) &&
            ReferenceEquals(actual.spatialFloors, actual.validatedCanonicalSpatialState.Floors) &&
            JsonUtility.ToJson(expected.validatedCanonicalSpatialState) == JsonUtility.ToJson(actual.validatedCanonicalSpatialState);

        private void CreditTick(State state, FineForegroundClock.Cut cut)
        {
            var runtime = state.Runtime;
            var general = runtime.researchProgress;
            var blueprint = runtime.researchBlueprint?.Progress;
            string reason = DetachedCanonicalWriteAuthority.PaidTick(general, inputs, cut.At.Milliseconds, tickWidth, out var paidGeneral);
            if (reason != null) throw new InvalidOperationException(reason);
            reason = DetachedCanonicalWriteAuthority.PaidTick(blueprint, inputs, cut.At.Milliseconds, tickWidth, out var paidBlueprint);
            if (reason != null) throw new InvalidOperationException(reason);
            double before = runtime.structureRuntime.ManaReserve;
            long tick = checked(runtime.totalTicks + 1);
            var receipt = passive.ApplyTick(runtime, inputs.Configuration, tick);
            if (!receipt.Applied ||
                !DetachedCanonicalWriteAuthority.ApplyPaidTick(general, paidGeneral) ||
                !DetachedCanonicalWriteAuthority.ApplyPaidTick(blueprint, paidBlueprint))
                throw new InvalidOperationException("fine.foreground.tick_refused");
            runtime.totalTicks = tick;
            state.TickOrdinal = cut.Ordinal;
            if (state.RetiredAt.IsInitialized && runtime.structureRuntime.ManaReserve != before)
                state.PendingMaintenance = cut.At;
        }

        private void Settle(State state, FineForegroundClock.Cut cut)
        {
            if (state.RetiredAt.IsInitialized || !CanRetire(state.Motion) ||
                state.Runtime.runHistory.RecentOutcomes.Any(o => o.RunId == RunSimulationService.RunId(sequence)))
                throw new InvalidOperationException("fine.foreground.invalid_terminal");
            var rules = inputs.Progression.Combat;
            var party = admittedRoster.CreateParty(inputs.Configuration.PhaseFiveB, RunSimulationService.RunId(sequence), rules);
            foreach (var member in party.Members)
                member.ApplyDamage(checked(member.CurrentHealth - state.Motion.Health(admittedRoster.Members[member.MemberOrdinal].Id)));
            var activated = state.Motion.TrapOutcomes.Where(outcome => outcome.Reason == FineTrapResolution.Activated)
                .Select((outcome, index) => new MvpDungeonPlacementEntry(MvpDungeonPlacementIds.TrapCategoryId,
                    deployments.Single(d => ReferenceEquals(d.Trigger, outcome.Contact.Trigger)).Owner.OptionId, index));
            var outcome = engine.ComposeFineTrapTerminal(snapshot, party, sequence, activated);
            var credit = ActiveManaRules.ApplyAuthorizedCredit(state.Runtime, outcome, inputs.Configuration, inputs.Passive,
                inputs.Economy, (double)ActualCombatMana.Deaths(party, rules), 0, 0);
            LivingDungeonOutcomeConsequences.ApplyAuthorized(state.Runtime, owned, snapshot, outcome, inputs.Configuration,
                validationContext.Production, validationContext.Limits);
            state.Runtime.runHistory.NextRunSequence = checked(sequence + 1);
            state.CompletedRun = new TerminalReceipt(cut.At, outcome, credit);
            state.RetiredAt = cut.At;
            state.PendingMaintenance = cut.At;
            state.Motion.ReleaseFloorCorpses();
        }

        private void RestoreVacant(State state, FineForegroundClock.Cut cut)
        {
            if (!state.PendingMaintenance.Equals(cut.At) || !state.RetiredAt.IsInitialized)
                throw new InvalidOperationException("fine.foreground.vacancy_unproven");
            // This admitted execution has one floor and one party. A terminal
            // retirement at the selected cut is the sole possible release.
            var result = MonsterContinuity.RestoreVacant(state.Continuity, owned.State, inputs.Monsters,
                state.Runtime.structureRuntime.ManaReserve, new HashSet<string>(StringComparer.Ordinal),
                inputs.TrapRestoration, state.Apparatus, owned.CorridorContent);
            state.Runtime.structureRuntime.ManaReserve = result.Wallet;
            state.Apparatus = result.Traps;
            state.RestorationSpent += result.TrapRestoration;
            state.PendingMaintenance = default;
        }

        private static SaveData CopyRuntime(SaveData source)
        {
            var copy = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(source));
            // These three references form the canonical passive resolver's
            // validated floor view. Keep the complete alias set within the copy.
            var spatial = JsonUtility.FromJson<DetachedCanonicalSpatialSaveState>(
                JsonUtility.ToJson(source.validatedCanonicalSpatialState));
            copy.validatedCanonicalSpatialState = spatial;
            copy.canonicalSpatialAuthority = spatial.Authority;
            copy.spatialFloors = spatial.Floors;
            if (source.sharedBranchKnowledge != null)
                copy.sharedBranchKnowledge = JsonUtility.FromJson<SharedBranchKnowledgeAuthority>(JsonUtility.ToJson(source.sharedBranchKnowledge));
            if (source.sharedFloorKnowledge != null)
                copy.sharedFloorKnowledge = JsonUtility.FromJson<SharedFloorKnowledgeAuthority>(JsonUtility.ToJson(source.sharedFloorKnowledge));
            return copy;
        }

        private byte[] ContinuityBytes(MonsterContinuityState continuity)
        {
            var writer = new ContractJsonWriter(serializationLimits);
            MonsterContinuity.Write(writer, continuity);
            return writer.Finish();
        }

        private byte[] ApparatusBytes(TrapApparatusState apparatus)
        {
            var writer = new ContractJsonWriter(serializationLimits);
            apparatus.Write(writer);
            return writer.Finish();
        }
    }
}
