using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // fine.root.occupied.v1 coordinator envelope. It captures the complete detached
    // validator coordinator at a confirmed boundary, restores it strictly, and
    // proves restoration equal to the causal replay it came from. It never
    // restores a live foreground capability: owner, time and lease stay absent.
    internal sealed partial class FineDetachedForeground
    {
        private const string RootInvalid = "fine.root.occupied_invalid";
        private static readonly System.Text.Encoding RootEncoding = new System.Text.UTF8Encoding(false, true);
        internal const string OccupiedEnvelopeVersion = "fine.root.occupied.envelope.v1";

        private sealed class RootHeader
        {
            internal int OpeningSequence;
            internal string OpportunityPredecessor;
            internal MonsterContinuityState Continuity;
        }

        private static int RootCount(BinaryReader reader, int maximum)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > maximum) throw new InvalidDataException(RootInvalid);
            return count;
        }

        private static FineOuterTime ReadFineTime(BinaryReader reader) =>
            RunCheckpointCodec.Flag(reader) ? new FineOuterTime(reader.ReadInt64(), reader.ReadInt32()) : default;

        private static void WriteNullable(BinaryWriter writer, long? value)
        {
            writer.Write(value.HasValue);
            if (value.HasValue) writer.Write(value.Value);
        }

        private static long? ReadNullable(BinaryReader reader) =>
            RunCheckpointCodec.Flag(reader) ? reader.ReadInt64() : (long?)null;

        internal long RootFundingRevision => confirmed.FundingRevision;

        // The runtime record of an envelope, read before restoration so the
        // caller can validate room placements against the restored geometry.
        internal static SaveData ReadOccupiedRuntime(byte[] envelope)
        {
            using var reader = new BinaryReader(new MemoryStream(envelope ?? throw new InvalidDataException(RootInvalid), false),
                RootEncoding, false);
            if (reader.ReadString() != OccupiedEnvelopeVersion || reader.ReadString() != Executable ||
                reader.ReadString() != ManifestSha256) throw new InvalidDataException(RootInvalid);
            reader.ReadInt32(); reader.ReadString(); RunCheckpointCodec.Flag(reader); RunCheckpointCodec.Text(reader);
            reader.ReadInt32(); reader.ReadInt64(); ReadFineTime(reader);
            return ReadRuntime(RunCheckpointCodec.Blob(reader));
        }

        // The complete runtime record. Only the four coordinator-owned aliases of
        // the validated spatial view and the canonical side authorities exist; the
        // other non-serialized members are never held by a coordinator runtime.
        private static byte[] RecordRuntime(SaveData runtime)
        {
            var spatial = runtime.validatedCanonicalSpatialState;
            if (spatial == null || runtime.livingDungeon != null || runtime.monsterContinuity != null ||
                runtime.trapApparatus != null || runtime.timeProvenance != null ||
                !ReferenceEquals(runtime.canonicalSpatialAuthority, spatial.Authority) ||
                !ReferenceEquals(runtime.spatialFloors, spatial.Floors))
                throw new InvalidOperationException(RootInvalid);
            string main = JsonUtility.ToJson(runtime), place = JsonUtility.ToJson(spatial);
            bool pending = runtime.researchPending == null, progress = runtime.researchProgress == null;
            bool blueprint = runtime.researchBlueprint == null, summary = runtime.lastOfflineSummary == null;
            string corridor = runtime.corridorContent == null ? null : JsonUtility.ToJson(runtime.corridorContent);
            string branch = runtime.sharedBranchKnowledge == null ? null : JsonUtility.ToJson(runtime.sharedBranchKnowledge);
            string floor = runtime.sharedFloorKnowledge == null ? null : JsonUtility.ToJson(runtime.sharedFloorKnowledge);
            // The text alone is not exact: carry the bits of every serialized floating-point value and the
            // nulls the text cannot express, read from the live runtime along the shape a decode of this text
            // reproduces.
            var decoded = DecodeRuntime(main, pending, progress, blueprint, summary, place, corridor, branch, floor);
            var exact = FineExactRuntime.Collect(ExactRoots(decoded).Zip(ExactRoots(runtime), (d, l) => (d, l)));
            return RunCheckpointCodec.Bytes(writer =>
            {
                RunCheckpointCodec.Text(writer, main);
                writer.Write(pending); writer.Write(progress);
                writer.Write(blueprint); writer.Write(summary);
                RunCheckpointCodec.Text(writer, place);
                RunCheckpointCodec.Text(writer, corridor);
                RunCheckpointCodec.Text(writer, branch);
                RunCheckpointCodec.Text(writer, floor);
                FineExactRuntime.Write(writer, exact);
            });
        }

        // The serialized graphs of a runtime record, in record order.
        private static object[] ExactRoots(SaveData runtime) => new object[] {
            runtime, runtime.validatedCanonicalSpatialState, runtime.corridorContent,
            runtime.sharedBranchKnowledge, runtime.sharedFloorKnowledge };

        private static SaveData ReadRuntime(byte[] bytes)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes, false), RootEncoding, false);
            string main = RunCheckpointCodec.Text(reader);
            bool pending = RunCheckpointCodec.Flag(reader), progress = RunCheckpointCodec.Flag(reader);
            bool blueprint = RunCheckpointCodec.Flag(reader), summary = RunCheckpointCodec.Flag(reader);
            string spatial = RunCheckpointCodec.Text(reader), corridor = RunCheckpointCodec.Text(reader);
            string branch = RunCheckpointCodec.Text(reader), floor = RunCheckpointCodec.Text(reader);
            var exact = FineExactRuntime.Read(reader, bytes.Length);
            RunCheckpointCodec.End(reader);
            var runtime = DecodeRuntime(main, pending, progress, blueprint, summary, spatial, corridor, branch, floor);
            FineExactRuntime.Apply(ExactRoots(runtime), exact);
            // Strict: the record must be the exact encoding of what it restores, bits and nulls included.
            if (!bytes.AsSpan().SequenceEqual(RecordRuntime(runtime))) throw new InvalidDataException(RootInvalid);
            return runtime;
        }

        private static SaveData DecodeRuntime(string main, bool pending, bool progress, bool blueprint, bool summary,
            string spatial, string corridor, string branch, string floor)
        {
            if (main == null || spatial == null) throw new InvalidDataException(RootInvalid);
            var runtime = JsonUtility.FromJson<SaveData>(main);
            if (runtime == null) throw new InvalidDataException(RootInvalid);
            if (pending) runtime.researchPending = null;
            if (progress) runtime.researchProgress = null;
            if (blueprint) runtime.researchBlueprint = null;
            if (summary) runtime.lastOfflineSummary = null;
            var state = JsonUtility.FromJson<DetachedCanonicalSpatialSaveState>(spatial) ?? throw new InvalidDataException(RootInvalid);
            runtime.validatedCanonicalSpatialState = state;
            runtime.canonicalSpatialAuthority = state.Authority;
            runtime.spatialFloors = state.Floors;
            if (corridor != null)
                runtime.corridorContent = PhaseFiveSaveContracts.Canonicalize(
                    JsonUtility.FromJson<CorridorContentAuthority>(corridor) ?? throw new InvalidDataException(RootInvalid));
            if (branch != null) runtime.sharedBranchKnowledge = JsonUtility.FromJson<SharedBranchKnowledgeAuthority>(branch);
            if (floor != null) runtime.sharedFloorKnowledge = JsonUtility.FromJson<SharedFloorKnowledgeAuthority>(floor);
            return runtime;
        }

        // The runtime record of a live runtime, refused unless its restoration equals the live runtime
        // field by field (floating point by bits), whatever the codec writes.
        private static byte[] RecordExactRuntime(SaveData runtime)
        {
            byte[] record = RecordRuntime(runtime);
            string difference = FineExactRuntime.Difference(runtime, ReadRuntime(record));
            if (difference == null) return record;
            // The reason stays the stable code; the differing field path is developer diagnostic data only.
            var refusal = new InvalidOperationException(RootInvalid);
            refusal.Data[FineExactRuntime.DifferenceKey] = difference;
            throw refusal;
        }

        private ContractJsonNode ParseRootNode(byte[] bytes)
        {
            var issues = new SpatialIssueCollector(serializationLimits.MaximumDiagnostics);
            if (bytes == null || !ContractJson.TryParse(bytes, serializationLimits, issues, out var node))
                throw new InvalidDataException(RootInvalid);
            return node;
        }

        private static MonsterContinuityState ReadContinuity(byte[] bytes, SpatialSerializedInputLimits limits,
            Func<MonsterContinuityState, byte[]> encode)
        {
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            if (bytes == null || !ContractJson.TryParse(bytes, limits, issues, out var node) || node.Kind != ContractJsonKind.Object ||
                node.Fields.Count == 0 || !ContractJson.Int(node.Fields[0].Value, out int format) ||
                !MonsterContinuity.TryRead(node, limits.MaximumCollectionRecords, out var value, hasInvestment: format != 1) ||
                !bytes.AsSpan().SequenceEqual(encode(value)))
                throw new InvalidDataException(RootInvalid);
            return value;
        }

        // ---- Capture -------------------------------------------------------------

        // Capture the complete detached coordinator at a confirmed boundary.
        // Every irreducible fact is written exactly; derived state is omitted.
        internal byte[] CaptureOccupiedRoot()
        {
            RequireIdle();
            if (owner != null || reversePartyEnumeration || !confirmed.Clock.IsConfirmedBoundary)
                throw new InvalidOperationException(RootInvalid);
            var s = confirmed;
            if (s.VacancyEpisodes.Length != visits.Length || s.ConditionRevisions.Length != visits.Length ||
                s.Maintained.Length != visits.Length) throw new InvalidOperationException(RootInvalid);
            return RunCheckpointCodec.Bytes(writer =>
            {
                writer.Write(OccupiedEnvelopeVersion);
                writer.Write(Executable);
                writer.Write(ManifestSha256);
                writer.Write(sequence);
                writer.Write(opportunityPredecessor);
                writer.Write(nativeScheduleSeeded);
                RunCheckpointCodec.Text(writer, scheduleProfile);
                writer.Write(visits.Length);
                writer.Write(s.Clock.AcceptedThrough.Milliseconds);
                WriteFineTime(writer, s.Clock.ProcessedThrough);
                RunCheckpointCodec.Blob(writer, RecordExactRuntime(s.Runtime));
                RunCheckpointCodec.Blob(writer, ApparatusBytes(s.Apparatus));
                RunCheckpointCodec.Blob(writer, ContinuityBytes(s.Continuity));
                writer.Write(s.TickOrdinal); writer.Write(s.FundingRevision); writer.Write(s.OpportunityOrdinal);
                writer.Write(s.TerminalCount);
                WriteNullable(writer, s.NextOpportunity); WriteNullable(writer, s.LastOpportunity);
                WriteFineTime(writer, s.PendingMaintenance);
                writer.Write(s.MaintenanceGeneration);
                writer.Write(s.RestorationSpent);
                for (int i = 0; i < visits.Length; i++)
                {
                    writer.Write(s.VacancyEpisodes[i]); writer.Write(s.ConditionRevisions[i]);
                    writer.Write(s.Maintained[i].Episode); writer.Write(s.Maintained[i].Funding); writer.Write(s.Maintained[i].Condition);
                }
                writer.Write(s.Expeditions.Count);
                foreach (var pair in s.Expeditions)
                {
                    if (pair.Key != pair.Value.Sequence) throw new InvalidOperationException(RootInvalid);
                    WriteRootExpedition(writer, pair.Value);
                }
            });
        }

        private static void WriteCell(BinaryWriter writer, FineCell cell) { writer.Write(cell.X); writer.Write(cell.Y); }
        private static FineCell ReadCell(BinaryReader reader) => new FineCell(reader.ReadInt32(), reader.ReadInt32());

        private static void WriteCells(BinaryWriter writer, IEnumerable<FineCell> cells)
        {
            var ordered = cells.OrderBy(cell => cell).ToArray();
            writer.Write(ordered.Length);
            foreach (var cell in ordered) WriteCell(writer, cell);
        }

        private static FineCell[] ReadCells(BinaryReader reader, int maximum)
        {
            var cells = new FineCell[RootCount(reader, maximum)];
            for (int i = 0; i < cells.Length; i++)
            {
                cells[i] = ReadCell(reader);
                if (i > 0 && cells[i - 1].CompareTo(cells[i]) >= 0) throw new InvalidDataException(RootInvalid);
            }
            return cells;
        }

        private static void WriteMask(BinaryWriter writer, FineMask mask) => WriteCells(writer, mask.Offsets);
        private static FineMask ReadMask(BinaryReader reader, int maximum) => new FineMask(ReadCells(reader, maximum));

        // The exact authored body, including turn profiles.
        private static void WriteBody(BinaryWriter writer, FineMotion.ActorDefinition body)
        {
            if (body.Mask == null) throw new InvalidOperationException(RootInvalid);
            writer.Write(body.Id); WriteCell(writer, body.Anchor); WriteMask(writer, body.Mask);
            writer.Write(body.DryFeetPerSecond); writer.Write(body.Health); writer.Write(body.TrapExpertise);
            writer.Write(body.RolePriority); RunCheckpointCodec.Text(writer, body.Visit); writer.Write(body.Adventurer);
            RunCheckpointCodec.Text(writer, body.Station); writer.Write(body.Orientation);
            writer.Write(body.Turns.Count);
            foreach (var turn in body.Turns)
            {
                writer.Write(turn.From); writer.Write(turn.To);
                WriteMask(writer, turn.Before); WriteMask(writer, turn.After);
                WriteMask(writer, turn.Clearance); WriteMask(writer, turn.Exposure);
            }
        }

        private static FineMotion.ActorDefinition ReadBody(BinaryReader reader, int maximum)
        {
            string id = reader.ReadString();
            var anchor = ReadCell(reader);
            var mask = ReadMask(reader, maximum);
            int speed = reader.ReadInt32(), health = reader.ReadInt32();
            double expertise = reader.ReadDouble();
            int priority = reader.ReadInt32();
            string visit = RunCheckpointCodec.Text(reader);
            bool adventurer = RunCheckpointCodec.Flag(reader);
            string station = RunCheckpointCodec.Text(reader);
            int orientation = reader.ReadInt32();
            var turns = new FineMotion.FineTurn[RootCount(reader, maximum)];
            for (int i = 0; i < turns.Length; i++)
                turns[i] = new FineMotion.FineTurn(reader.ReadInt32(), reader.ReadInt32(), ReadMask(reader, maximum),
                    ReadMask(reader, maximum), ReadMask(reader, maximum), ReadMask(reader, maximum));
            if (string.IsNullOrEmpty(id)) throw new InvalidDataException(RootInvalid);
            return new FineMotion.ActorDefinition(id, anchor, mask, speed, health, expertise, priority, visit,
                adventurer, station, orientation, turns);
        }

        private static void WriteTrigger(BinaryWriter writer, FineTrapTrigger trigger)
        {
            writer.Write(trigger.AssignmentId); writer.Write(trigger.PlacementBinding); writer.Write(trigger.Sequence);
            WriteCells(writer, trigger.Cells);
            writer.Write(trigger.MinimumDamage); writer.Write(trigger.MaximumDamage);
            writer.Write(trigger.Severity); writer.Write(trigger.HeatPressure);
        }

        private static FineTrapTrigger ReadTrigger(BinaryReader reader, int maximum)
        {
            string assignment = reader.ReadString(), binding = reader.ReadString();
            int order = reader.ReadInt32();
            var cells = ReadCells(reader, maximum);
            int minimum = reader.ReadInt32(), maximumDamage = reader.ReadInt32();
            double severity = reader.ReadDouble();
            int heat = reader.ReadInt32();
            return new FineTrapTrigger(assignment, binding, order, cells, minimum, maximumDamage, severity, heat);
        }

        private static void WriteTransition(BinaryWriter writer, FloorTransitionEvidence floor)
        {
            RunCheckpointCodec.Text(writer, floor.RunId); RunCheckpointCodec.Text(writer, floor.CurrentFloorInstanceId);
            RunCheckpointCodec.Text(writer, floor.NextFloorInstanceId); RunCheckpointCodec.Text(writer, floor.Reason);
            writer.Write(floor.Descend); writer.Write(floor.ExpectedSurvivability); writer.Write(floor.PartyMinimum);
            writer.Write(floor.Appeal);
            writer.Write(floor.Roll.HasValue); writer.Write(floor.Roll ?? 0);
            writer.Write(floor.Likelihood.HasValue); writer.Write(floor.Likelihood ?? 0);
            writer.Write(floor.MemberHealth != null);
            if (floor.MemberHealth != null) { writer.Write(floor.MemberHealth.Length); foreach (int value in floor.MemberHealth) writer.Write(value); }
            writer.Write(floor.FormationOrdinals != null);
            if (floor.FormationOrdinals != null) { writer.Write(floor.FormationOrdinals.Length); foreach (int value in floor.FormationOrdinals) writer.Write(value); }
            writer.Write(floor.RewardKnown); writer.Write(floor.DangerKnown); writer.Write(floor.Uncertainty);
        }

        private static FloorTransitionEvidence ReadTransition(BinaryReader reader, int maximum)
        {
            var floor = new FloorTransitionEvidence {
                RunId = RunCheckpointCodec.Text(reader), CurrentFloorInstanceId = RunCheckpointCodec.Text(reader),
                NextFloorInstanceId = RunCheckpointCodec.Text(reader), Reason = RunCheckpointCodec.Text(reader),
                Descend = RunCheckpointCodec.Flag(reader), ExpectedSurvivability = reader.ReadDouble(),
                PartyMinimum = reader.ReadDouble(), Appeal = reader.ReadDouble()
            };
            bool hasRoll = RunCheckpointCodec.Flag(reader); double roll = reader.ReadDouble();
            bool hasLikelihood = RunCheckpointCodec.Flag(reader); double likelihood = reader.ReadDouble();
            floor.Roll = hasRoll ? roll : (double?)null;
            floor.Likelihood = hasLikelihood ? likelihood : (double?)null;
            int[] Ints()
            {
                if (!RunCheckpointCodec.Flag(reader)) return null;
                var values = new int[RootCount(reader, maximum)];
                for (int i = 0; i < values.Length; i++) values[i] = reader.ReadInt32();
                return values;
            }
            floor.MemberHealth = Ints();
            floor.FormationOrdinals = Ints();
            floor.RewardKnown = RunCheckpointCodec.Flag(reader);
            floor.DangerKnown = RunCheckpointCodec.Flag(reader);
            floor.Uncertainty = reader.ReadDouble();
            return floor;
        }

        private void WriteRootExpedition(BinaryWriter writer, Expedition party)
        {
            bool live = party.Snapshot != null;
            if (live != (party.AdmissionRuntime != null) || live != (party.AdmissionContinuity != null) ||
                party.DepthObjective == null || party.Combat != null && party.Motion == null ||
                party.Withdrawal != null && party.Motion == null)
                throw new InvalidOperationException(RootInvalid);
            writer.Write(party.Sequence); writer.Write(party.FloorOrdinal); writer.Write(party.Identity);
            WriteFineTime(writer, party.AdmittedAt); WriteFineTime(writer, party.RetiredAt);
            WriteFineTime(writer, party.TransferDue); WriteFineTime(writer, party.LandedAt);
            WriteFineTime(writer, party.MaintenanceAt); WriteFineTime(writer, party.DecisionDue);
            writer.Write(party.RetreatRequired); writer.Write(party.CombatStalled);
            writer.Write(party.WaitingForVacancy); writer.Write(party.LandingBlocked);
            writer.Write(party.NavigationWork); writer.Write(party.CommunicationEvents); writer.Write(party.ActionCount);
            WriteNullable(writer, party.FirstRangedSpacing);
            RunCheckpointCodec.Text(writer, party.LandedCondition); RunCheckpointCodec.Text(writer, party.ActionEvidence);
            writer.Write(party.RetreatProgress.HasValue); writer.Write((int)(party.RetreatProgress ?? 0));
            writer.Write(party.AdventurerSpill); writer.Write(party.MonsterSpill);

            // Admission capture. The snapshot, roster and depth objective regenerate from it.
            writer.Write(live);
            writer.Write(party.Roster != null);
            if (live)
            {
                RunCheckpointCodec.Blob(writer, party.AdmissionRuntime);
                RunCheckpointCodec.Blob(writer, party.AdmissionContinuity);
            }

            // Motion: the exact committed projection, authored bodies, and every
            // trigger a reached obligation or settled outcome refers to.
            writer.Write(party.Motion != null);
            if (party.Motion != null)
            {
                RunCheckpointCodec.Blob(writer, party.Motion.CanonicalProjection());
                writer.Write(party.Motion.HasContacts);
                var bodies = party.Motion.InspectDefinitions().OrderBy(body => body.Id, StringComparer.Ordinal).ToArray();
                writer.Write(bodies.Length);
                foreach (var body in bodies) WriteBody(writer, body);
                var outcomeTriggers = party.Motion.TrapOutcomes.Select(outcome => outcome.Contact.Trigger)
                    .GroupBy(trigger => trigger.PlacementBinding, StringComparer.Ordinal)
                    .Select(group => group.First()).OrderBy(trigger => trigger.PlacementBinding, StringComparer.Ordinal).ToArray();
                writer.Write(outcomeTriggers.Length);
                foreach (var trigger in outcomeTriggers) WriteTrigger(writer, trigger);
            }
            writer.Write(party.Combat != null);
            if (party.Combat != null)
            {
                RunCheckpointCodec.Blob(writer, party.Combat.CaptureConfirmedRoot());
                var bindings = party.Combat.RootBindings;
                writer.Write(bindings.Length);
                foreach (var item in bindings)
                {
                    writer.Write(item.Binding.Id); writer.Write(item.Binding.Profile); writer.Write(item.Binding.Level);
                    writer.Write(item.Binding.Order); writer.Write(item.Defender);
                }
            }
            writer.Write(party.Withdrawal != null);
            if (party.Withdrawal != null) RunCheckpointCodec.Blob(writer, party.Withdrawal.CaptureConfirmedRoot());

            writer.Write(party.FinalBodies != null);
            if (party.FinalBodies != null)
            {
                writer.Write(party.FinalBodies.Length);
                foreach (var body in party.FinalBodies) WriteBody(writer, body);
            }
            WriteCells(writer, party.Known); WriteCells(writer, party.KnownCorpses);
            WriteOpenings(writer, party.KnownOpenings); WriteDefenders(writer, party.KnownDefenders);
            writer.Write(party.Observations.Count);
            foreach (var pair in party.Observations.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                writer.Write(pair.Key); WriteCells(writer, pair.Value.Cells); WriteCells(writer, pair.Value.Corpses);
                WriteOpenings(writer, pair.Value.Openings); WriteDefenders(writer, pair.Value.Defenders);
            }
            var explored = party.Explored.OrderBy(item => item.Actor, StringComparer.Ordinal).ThenBy(item => item.Anchor).ToArray();
            writer.Write(explored.Length);
            foreach (var item in explored) { writer.Write(item.Actor); WriteCell(writer, item.Anchor); }
            writer.Write(party.ExplorationTargets.Count);
            foreach (var pair in party.ExplorationTargets.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            { writer.Write(pair.Key); WriteCell(writer, pair.Value); }
            writer.Write(party.Collections.Count);
            foreach (var item in party.Collections) { writer.Write(item.Due); writer.Write(item.Collector); writer.Write(item.Node.Identity); }
            var attempted = party.Attempted.OrderBy(item => item, StringComparer.Ordinal).ToArray();
            writer.Write(attempted.Length);
            foreach (string item in attempted) writer.Write(item);
            writer.Write(party.Rewards.Count);
            foreach (var reward in party.Rewards) RunCheckpointCodec.Text(writer, JsonUtility.ToJson(reward));
            writer.Write(party.Collected.Count);
            foreach (var pair in party.Collected.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            { writer.Write(pair.Key); writer.Write(pair.Value); }
            var reached = party.ReachedAssignments.OrderBy(item => item, StringComparer.Ordinal).ToArray();
            writer.Write(reached.Length);
            foreach (string item in reached) writer.Write(item);
            writer.Write(party.Rooms.Count);
            foreach (var pair in party.Rooms.OrderBy(pair => pair.Key.Floor).ThenBy(pair => pair.Key.Room))
            {
                writer.Write(pair.Key.Floor); writer.Write(pair.Key.Room); writer.Write(pair.Value.Entered);
                WriteNullable(writer, pair.Value.Exited); writer.Write(pair.Value.Clear);
            }
            writer.Write(party.BranchVisits.Count);
            foreach (var pair in party.BranchVisits.OrderBy(pair => pair.Key.Floor)
                .ThenBy(pair => pair.Key.Branch, StringComparer.Ordinal).ThenBy(pair => pair.Key.Actor, StringComparer.Ordinal))
            {
                writer.Write(pair.Key.Floor); RunCheckpointCodec.Text(writer, pair.Key.Branch); writer.Write(pair.Key.Actor);
                writer.Write(pair.Value.Depth); writer.Write(pair.Value.Returned);
            }
            writer.Write(party.Transitions.Count);
            foreach (var floor in party.Transitions) WriteTransition(writer, floor);
            writer.Write(party.PendingTransition != null);
            if (party.PendingTransition != null) WriteTransition(writer, party.PendingTransition);
            writer.Write(party.CompletedRun != null);
            party.CompletedRun?.WriteRoot(writer);
        }

        private static void WriteOpenings(BinaryWriter writer, IEnumerable<(FineCell A, FineCell B)> values)
        {
            var ordered = values.OrderBy(item => item.A).ThenBy(item => item.B).ToArray();
            writer.Write(ordered.Length);
            foreach (var item in ordered) { WriteCell(writer, item.A); WriteCell(writer, item.B); }
        }

        private static void WriteDefenders(BinaryWriter writer, Dictionary<string, DefenderObservation> values)
        {
            writer.Write(values.Count);
            foreach (var pair in values.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                writer.Write(pair.Key); WriteBody(writer, pair.Value.Body); WriteFineTime(writer, pair.Value.At);
                RunCheckpointCodec.Text(writer, pair.Value.Profile); writer.Write((int)pair.Value.Report);
            }
        }

        // ---- Restoration ---------------------------------------------------------

        // Restore the detached validator coordinator from a root envelope. The
        // start point is the independently validated genesis; every collection,
        // counter and pending effect comes from the envelope, and visits are
        // recompiled and then proven equal by the caller's equivalence check.
        internal static FineDetachedForeground RestoreOccupiedRoot(DetachedCompleteSaveValidationResult genesis,
            DetachedCurrentTargetValidationContext context, byte[] envelope, FineForegroundReference.RootBoundary boundary,
            IEnumerable<Address> placement)
        {
            if (genesis?.FinePublication?.Sequence != 1 || genesis.State.Floors.Length != 0 || boundary == null ||
                envelope == null || envelope.Length > context.Limits.Serialized.MaximumInputBytes ||
                !CanonicalMvpRouteProjection.TryPublishValidated(genesis, context.Production, out _, out _))
                throw new InvalidDataException(RootInvalid);
            var limits = context.Limits.Serialized;
            byte[] manifest = context.GetFineManifest();
            using var reader = new BinaryReader(new MemoryStream(envelope, false), RootEncoding, false);
            if (reader.ReadString() != OccupiedEnvelopeVersion || reader.ReadString() != Executable ||
                reader.ReadString() != ManifestSha256 || SpatialContractSha256.Compute(manifest) != ManifestSha256)
                throw new InvalidDataException(RootInvalid);
            var header = new RootHeader { OpeningSequence = reader.ReadInt32(), OpportunityPredecessor = reader.ReadString() };
            bool seeded = RunCheckpointCodec.Flag(reader);
            string profile = RunCheckpointCodec.Text(reader);
            int floors = reader.ReadInt32();
            long accepted = reader.ReadInt64();
            var processed = ReadFineTime(reader);
            if (header.OpeningSequence < 1 || !SpatialContractSha256.IsCanonical(header.OpportunityPredecessor) ||
                floors < 0 || floors > 2 || accepted != boundary.Accepted || !processed.Equals(boundary.Processed))
                throw new InvalidDataException(RootInvalid);
            byte[] runtimeBytes = RunCheckpointCodec.Blob(reader), apparatusBytes = RunCheckpointCodec.Blob(reader);
            byte[] continuityBytes = RunCheckpointCodec.Blob(reader);
            header.Continuity = ReadContinuity(continuityBytes, limits, value =>
            {
                var writer = new ContractJsonWriter(limits);
                MonsterContinuity.Write(writer, value);
                return writer.Finish();
            });

            // Build the coordinator from genesis exactly as a prepared native
            // coordinator is built, at the restored runtime and condition.
            var rows = JsonUtility.FromJson<Manifest>(System.Text.Encoding.UTF8.GetString(manifest)).Rows;
            var runtime = ReadRuntime(runtimeBytes);
            // A coordinator not yet prepared for admission holds no compiled layout;
            // its preparation later follows the causal path unchanged.
            var result = new FineDetachedForeground(null, null, null, null, genesis, context, runtime, rows, manifest,
                floors == 0 ? Array.Empty<Address>() : placement, admitImmediately: false, automaticMovement: true,
                nativeStart: floors == 0 ? (long?)null : processed.Milliseconds, restored: header);
            if (result.visits.Length != floors) throw new InvalidDataException(RootInvalid);
            var apparatusNode = result.ParseRootNode(apparatusBytes);
            if (!TrapApparatusState.TryRead(apparatusNode, limits.MaximumCollectionRecords, out var apparatus) ||
                !apparatusBytes.AsSpan().SequenceEqual(result.ApparatusBytes(apparatus)))
                throw new InvalidDataException(RootInvalid);

            var state = new State {
                Clock = FineForegroundClock.RestoreConfirmed(accepted, processed), Apparatus = apparatus,
                // A second exact decode, not a codec copy: the restored runtime must equal the captured one bit for bit.
                Runtime = ReadRuntime(runtimeBytes), Continuity = header.Continuity.Copy(),
                TickOrdinal = reader.ReadInt64(), FundingRevision = reader.ReadInt64(), OpportunityOrdinal = reader.ReadInt64(),
                TerminalCount = reader.ReadInt32(), NextOpportunity = ReadNullable(reader), LastOpportunity = ReadNullable(reader),
                PendingMaintenance = ReadFineTime(reader), MaintenanceGeneration = reader.ReadInt32(),
                RestorationSpent = reader.ReadDouble(),
                VacancyEpisodes = new long[floors], ConditionRevisions = new long[floors],
                Maintained = new (long, long, long)[floors]
            };
            for (int i = 0; i < floors; i++)
            {
                state.VacancyEpisodes[i] = reader.ReadInt64(); state.ConditionRevisions[i] = reader.ReadInt64();
                state.Maintained[i] = (reader.ReadInt64(), reader.ReadInt64(), reader.ReadInt64());
            }
            if (state.TickOrdinal < 0 || state.FundingRevision < 0 || state.OpportunityOrdinal < 0 || state.TerminalCount < 0 ||
                state.MaintenanceGeneration < 0 || double.IsNaN(state.RestorationSpent) || double.IsInfinity(state.RestorationSpent))
                throw new InvalidDataException(RootInvalid);
            int expeditions = RootCount(reader, limits.MaximumCollectionRecords);
            for (int i = 0; i < expeditions; i++)
            {
                var party = result.ReadRootExpedition(reader, limits);
                if (state.Expeditions.Count != 0 && party.Sequence <= state.Expeditions.Keys.Last())
                    throw new InvalidDataException(RootInvalid);
                state.Expeditions.Add(party.Sequence, party);
            }
            RunCheckpointCodec.End(reader);
            result.confirmed = state;
            result.nativeScheduleSeeded = seeded;
            result.scheduleProfile = profile;
            result.transcript = new List<Input>();
            // Strict: re-capture of the restoration is the envelope, byte for byte.
            if (!envelope.AsSpan().SequenceEqual(result.CaptureOccupiedRoot())) throw new InvalidDataException(RootInvalid);
            return result;
        }

        private Expedition ReadRootExpedition(BinaryReader reader, SpatialSerializedInputLimits limits)
        {
            int maximum = limits.MaximumCollectionRecords;
            var party = new Expedition { Sequence = reader.ReadInt32(), FloorOrdinal = reader.ReadInt32(), Identity = reader.ReadString() };
            if (party.Sequence < 1 || party.FloorOrdinal < 0 || party.FloorOrdinal >= visits.Length ||
                !SpatialContractSha256.IsCanonical(party.Identity))
                throw new InvalidDataException(RootInvalid);
            party.AdmittedAt = ReadFineTime(reader); party.RetiredAt = ReadFineTime(reader);
            party.TransferDue = ReadFineTime(reader); party.LandedAt = ReadFineTime(reader);
            party.MaintenanceAt = ReadFineTime(reader); party.DecisionDue = ReadFineTime(reader);
            party.RetreatRequired = RunCheckpointCodec.Flag(reader); party.CombatStalled = RunCheckpointCodec.Flag(reader);
            party.WaitingForVacancy = RunCheckpointCodec.Flag(reader); party.LandingBlocked = RunCheckpointCodec.Flag(reader);
            party.NavigationWork = reader.ReadInt64(); party.CommunicationEvents = reader.ReadInt64(); party.ActionCount = reader.ReadInt64();
            party.FirstRangedSpacing = ReadNullable(reader);
            party.LandedCondition = RunCheckpointCodec.Text(reader);
            party.ActionEvidence = RunCheckpointCodec.Text(reader) ?? throw new InvalidDataException(RootInvalid);
            bool hasProgress = RunCheckpointCodec.Flag(reader);
            int progress = reader.ReadInt32();
            if (hasProgress && !Enum.IsDefined(typeof(FineReturnProgress), progress) || !hasProgress && progress != 0)
                throw new InvalidDataException(RootInvalid);
            party.RetreatProgress = hasProgress ? (FineReturnProgress)progress : (FineReturnProgress?)null;
            party.AdventurerSpill = reader.ReadDecimal(); party.MonsterSpill = reader.ReadDecimal();

            string runId = RunSimulationService.RunId(party.Sequence);
            var config = inputs.Configuration;
            party.DepthObjective = TransientDepthObjective.Select(config.PhaseSix, runId);
            bool live = RunCheckpointCodec.Flag(reader), hasRoster = RunCheckpointCodec.Flag(reader);
            if (hasRoster) party.Roster = ActualAdmittedRoster.FromSelection(RunPartyGenerator.Create(config.PhaseFiveB, runId), null, null);
            if (live)
            {
                party.AdmissionRuntime = RunCheckpointCodec.Blob(reader);
                party.AdmissionContinuity = RunCheckpointCodec.Blob(reader);
                var basis = ReadRuntime(party.AdmissionRuntime);
                var condition = ReadContinuity(party.AdmissionContinuity, limits, ContinuityBytes);
                party.Snapshot = Capture(basis, condition);
            }

            var visit = visits[party.FloorOrdinal];
            if (RunCheckpointCodec.Flag(reader))
            {
                if (party.Snapshot == null) throw new InvalidDataException(RootInvalid);
                byte[] projection = RunCheckpointCodec.Blob(reader);
                bool contacts = RunCheckpointCodec.Flag(reader);
                var bodies = new Dictionary<string, FineMotion.ActorDefinition>(StringComparer.Ordinal);
                int count = RootCount(reader, maximum);
                for (int i = 0; i < count; i++)
                {
                    var body = ReadBody(reader, maximum);
                    if (!bodies.TryAdd(body.Id, body) || i > 0 && string.CompareOrdinal(bodies.Keys.ElementAt(i - 1), body.Id) >= 0)
                        throw new InvalidDataException(RootInvalid);
                }
                var captured = new Dictionary<string, FineTrapTrigger>(StringComparer.Ordinal);
                count = RootCount(reader, maximum);
                for (int i = 0; i < count; i++)
                {
                    var trigger = ReadTrigger(reader, maximum);
                    if (!captured.TryAdd(trigger.PlacementBinding, trigger)) throw new InvalidDataException(RootInvalid);
                }
                // Current obligations regenerate from the admission capture against
                // the occupied (therefore unedited) visit; outcomes keep their own.
                var current = contacts ? NewContacts(visit, party.Snapshot).Triggers : null;
                foreach (var trigger in current ?? Array.Empty<FineTrapTrigger>())
                    captured.TryAdd(trigger.PlacementBinding, trigger);
                party.Motion = FineMotion.RestoreRoot(projection, limits, visit.Geometry, bodies, timing[0], timing[1], timing[4],
                    current, captured, trapInterval, inputs.Configuration.PhaseFiveB.TrapMitigationCoefficient);
            }
            if (RunCheckpointCodec.Flag(reader))
            {
                if (party.Motion == null) throw new InvalidDataException(RootInvalid);
                byte[] combat = RunCheckpointCodec.Blob(reader);
                int count = RootCount(reader, maximum);
                var bindings = new FineActualCombat.Binding[count];
                var roster = new Dictionary<string, FineMotion.ActorDefinition>(StringComparer.Ordinal);
                var bodies = party.Motion.InspectDefinitions().ToDictionary(body => body.Id, StringComparer.Ordinal);
                for (int i = 0; i < count; i++)
                {
                    string id = reader.ReadString(), profile = reader.ReadString();
                    int level = reader.ReadInt32();
                    long order = reader.ReadInt64();
                    bool defender = RunCheckpointCodec.Flag(reader);
                    bindings[i] = new FineActualCombat.Binding(id, profile, level, ActorHeight(profile), order, AttackProfile(profile));
                    // Only the participant side is consumed for a body no longer present.
                    if (!roster.TryAdd(id, bodies.TryGetValue(id, out var body) ? body : SideOnly(id, !defender)))
                        throw new InvalidDataException(RootInvalid);
                }
                string room = ReadCombatRoom(combat);
                party.Combat = FineActualCombat.RestoreRoot(combat, limits, visit.Geometry, party.Motion, null,
                    inputs.Progression.Combat, party.Snapshot.CombatRules, room, bindings, checked(timing[2] * 1000), timing[5],
                    visit.Solid, roster);
                if (!party.Combat.RootBindings.Select(item => (item.Binding.Id, item.Defender))
                    .SequenceEqual(bindings.OrderBy(item => item.Id, StringComparer.Ordinal).Select(item => (item.Id, !roster[item.Id].Adventurer))))
                    throw new InvalidDataException(RootInvalid);
            }
            if (RunCheckpointCodec.Flag(reader))
            {
                if (party.Motion == null || party.Roster == null) throw new InvalidDataException(RootInvalid);
                party.Withdrawal = FineWithdrawal.RestoreRoot(RunCheckpointCodec.Blob(reader), limits, visit.Geometry, party.Motion,
                    FineRetreatPolicy.Resolve(FineRetreatPolicy.ProtectedId, 1), SideProfiles(party, visit));
            }
            if (RunCheckpointCodec.Flag(reader))
            {
                var bodies = new FineMotion.ActorDefinition[RootCount(reader, maximum)];
                for (int i = 0; i < bodies.Length; i++) bodies[i] = ReadBody(reader, maximum);
                party.FinalBodies = bodies;
            }
            party.Known = new HashSet<FineCell>(ReadCells(reader, maximum));
            party.KnownCorpses = new HashSet<FineCell>(ReadCells(reader, maximum));
            party.KnownOpenings = ReadOpenings(reader, maximum);
            party.KnownDefenders = ReadDefenders(reader, maximum);
            int observations = RootCount(reader, maximum);
            for (int i = 0; i < observations; i++)
            {
                string actor = reader.ReadString();
                var observation = new IndividualObservation();
                observation.Cells.UnionWith(ReadCells(reader, maximum));
                observation.Corpses.UnionWith(ReadCells(reader, maximum));
                observation.Openings.UnionWith(ReadOpenings(reader, maximum));
                foreach (var pair in ReadDefenders(reader, maximum)) observation.Defenders.Add(pair.Key, pair.Value);
                if (!party.Observations.TryAdd(actor, observation)) throw new InvalidDataException(RootInvalid);
            }
            int explored = RootCount(reader, maximum);
            for (int i = 0; i < explored; i++)
                if (!party.Explored.Add((reader.ReadString(), ReadCell(reader)))) throw new InvalidDataException(RootInvalid);
            int targets = RootCount(reader, maximum);
            for (int i = 0; i < targets; i++)
                if (!party.ExplorationTargets.TryAdd(reader.ReadString(), ReadCell(reader))) throw new InvalidDataException(RootInvalid);
            int collections = RootCount(reader, maximum);
            for (int i = 0; i < collections; i++)
            {
                long due = reader.ReadInt64();
                string collector = reader.ReadString(), identity = reader.ReadString();
                var nodes = visits.SelectMany(item => item.Loot).Where(node => node.Identity == identity).ToArray();
                if (nodes.Length != 1) throw new InvalidDataException(RootInvalid);
                party.Collections.Add((due, collector, nodes[0]));
            }
            int attempted = RootCount(reader, maximum);
            for (int i = 0; i < attempted; i++)
                if (!party.Attempted.Add(reader.ReadString())) throw new InvalidDataException(RootInvalid);
            int rewards = RootCount(reader, maximum);
            for (int i = 0; i < rewards; i++)
            {
                string json = RunCheckpointCodec.Text(reader) ?? throw new InvalidDataException(RootInvalid);
                var reward = JsonUtility.FromJson<RunLootSummary>(json);
                if (reward == null || JsonUtility.ToJson(reward) != json) throw new InvalidDataException(RootInvalid);
                party.Rewards.Add(reward);
            }
            int collected = RootCount(reader, maximum);
            for (int i = 0; i < collected; i++)
                if (!party.Collected.TryAdd(reader.ReadString(), reader.ReadInt32())) throw new InvalidDataException(RootInvalid);
            int reached = RootCount(reader, maximum);
            for (int i = 0; i < reached; i++)
                if (!party.ReachedAssignments.Add(reader.ReadString())) throw new InvalidDataException(RootInvalid);
            int rooms = RootCount(reader, maximum);
            for (int i = 0; i < rooms; i++)
            {
                var key = (reader.ReadInt32(), reader.ReadInt32());
                int entered = reader.ReadInt32();
                long? exited = ReadNullable(reader);
                bool clear = RunCheckpointCodec.Flag(reader);
                if (exited.HasValue && (exited < int.MinValue || exited > int.MaxValue) ||
                    !party.Rooms.TryAdd(key, (entered, (int?)exited, clear)))
                    throw new InvalidDataException(RootInvalid);
            }
            int branches = RootCount(reader, maximum);
            for (int i = 0; i < branches; i++)
            {
                var key = (reader.ReadInt32(), RunCheckpointCodec.Text(reader), reader.ReadString());
                if (!party.BranchVisits.TryAdd(key, (reader.ReadInt32(), RunCheckpointCodec.Flag(reader))))
                    throw new InvalidDataException(RootInvalid);
            }
            int transitions = RootCount(reader, maximum);
            for (int i = 0; i < transitions; i++) party.Transitions.Add(ReadTransition(reader, maximum));
            if (RunCheckpointCodec.Flag(reader)) party.PendingTransition = ReadTransition(reader, maximum);
            if (RunCheckpointCodec.Flag(reader)) party.CompletedRun = TerminalReceipt.ReadRoot(reader, maximum);
            return party;
        }

        private static string ReadCombatRoom(byte[] projection)
        {
            using var reader = new BinaryReader(new MemoryStream(projection, false), RootEncoding, false);
            return reader.ReadString();
        }

        private static FineMotion.ActorDefinition SideOnly(string id, bool adventurer) =>
            new FineMotion.ActorDefinition(id, default, new FineMask(new[] { new FineCell(0, 0) }), 1, adventurer: adventurer);

        // Withdrawal readers consume only the participant side of each body.
        private IReadOnlyDictionary<string, FineMotion.ActorDefinition> SideProfiles(Expedition party, Visit visit)
        {
            string run = RunSimulationService.RunId(party.Sequence);
            var profiles = new Dictionary<string, FineMotion.ActorDefinition>(StringComparer.Ordinal);
            foreach (var member in party.Roster.Members) profiles[member.Id] = SideOnly(member.Id, true);
            foreach (var defender in visit.Defenders) profiles[run + "/" + defender.Assignment] = SideOnly(run + "/" + defender.Assignment, false);
            foreach (var body in party.Motion.InspectDefinitions()) profiles[body.Id] = body;
            return profiles;
        }

        private static HashSet<(FineCell A, FineCell B)> ReadOpenings(BinaryReader reader, int maximum)
        {
            var result = new HashSet<(FineCell A, FineCell B)>();
            int count = RootCount(reader, maximum);
            for (int i = 0; i < count; i++)
                if (!result.Add((ReadCell(reader), ReadCell(reader)))) throw new InvalidDataException(RootInvalid);
            return result;
        }

        private static Dictionary<string, DefenderObservation> ReadDefenders(BinaryReader reader, int maximum)
        {
            var result = new Dictionary<string, DefenderObservation>(StringComparer.Ordinal);
            int count = RootCount(reader, maximum);
            for (int i = 0; i < count; i++)
            {
                string key = reader.ReadString();
                var body = ReadBody(reader, maximum);
                var at = ReadFineTime(reader);
                string profile = RunCheckpointCodec.Text(reader);
                int report = reader.ReadInt32();
                if (!Enum.IsDefined(typeof(DefenderReport), report) ||
                    !result.TryAdd(key, new DefenderObservation(body, at, profile, (DefenderReport)report)))
                    throw new InvalidDataException(RootInvalid);
            }
            return result;
        }

        // ---- Equivalence ---------------------------------------------------------

        // Complete equivalence of two detached coordinators at a confirmed boundary:
        // the confirmed state, compiled visits, regenerated admission captures and
        // current obligations, and every coordinator field that shapes the future.
        // The opening transcript is provenance, not state, and is not compared.
        internal bool SameOccupiedState(FineDetachedForeground other)
        {
            if (other == null || current != null || other.current != null || sequence != other.sequence ||
                opportunityPredecessor != other.opportunityPredecessor || nativeScheduleSeeded != other.nativeScheduleSeeded ||
                scheduleProfile != other.scheduleProfile || admitImmediately != other.admitImmediately ||
                automaticMovement != other.automaticMovement || reversePartyEnumeration != other.reversePartyEnumeration ||
                !confirmed.Clock.IsConfirmedBoundary || !other.confirmed.Clock.IsConfirmedBoundary ||
                !Matches(confirmed, other.confirmed) || NativeExecutionIdentity(confirmed) != other.NativeExecutionIdentity(other.confirmed) ||
                !VisitIdentity().AsSpan().SequenceEqual(other.VisitIdentity()) ||
                !RecordRuntime(confirmed.Runtime).AsSpan().SequenceEqual(RecordRuntime(other.confirmed.Runtime)) ||
                FineExactRuntime.Difference(confirmed.Runtime, other.confirmed.Runtime) != null)
                return false;
            foreach (var pair in confirmed.Expeditions)
                if (!DerivedIdentity(pair.Value).AsSpan().SequenceEqual(other.DerivedIdentity(other.confirmed.Expeditions[pair.Key])))
                    return false;
            return true;
        }

        // Consumed fields of each compiled visit. Compile-time route knowledge and
        // trap severity are not consumed: severity regenerates from each admission.
        private byte[] VisitIdentity() => RunCheckpointCodec.Bytes(writer =>
        {
            writer.Write(visits.Length);
            foreach (var visit in visits)
            {
                writer.Write(visit.Floor); writer.Write(visit.Completion);
                visit.Geometry.WriteIdentity(writer);
                WriteCells(writer, visit.Entrance);
                writer.Write(visit.Route.RequiredRooms.Length);
                foreach (var required in visit.Route.RequiredRooms)
                {
                    var room = required.Room;
                    writer.Write(room.FloorIndex); writer.Write(room.RoomIndex); writer.Write(room.RoomInstanceId);
                    RunCheckpointCodec.Text(writer, room.RoomOptionId); writer.Write(room.IncludeRoomPlacement);
                    var assignments = room.OrderedAssignments();
                    writer.Write(assignments.Length);
                    foreach (var assignment in assignments)
                    { writer.Write(assignment.AssignmentId); writer.Write(assignment.CategoryId); writer.Write(assignment.OptionId); }
                }
                writer.Write(visit.Route.Forks.Length);
                foreach (var fork in visit.Route.Forks) { RunCheckpointCodec.Text(writer, fork.OptionalBranchId); RunCheckpointCodec.Text(writer, fork.RoomInstanceId); }
                writer.Write(visit.Deployments.Length);
                foreach (var deployment in visit.Deployments)
                {
                    writer.Write(deployment.Owner.Identity); writer.Write(deployment.Owner.OptionId);
                    var trigger = deployment.Trigger;
                    writer.Write(trigger.AssignmentId); writer.Write(trigger.PlacementBinding); writer.Write(trigger.Sequence);
                    WriteCells(writer, trigger.Cells);
                    writer.Write(trigger.MinimumDamage); writer.Write(trigger.MaximumDamage); writer.Write(trigger.HeatPressure);
                }
                writer.Write(visit.Loot.Length);
                foreach (var node in visit.Loot)
                {
                    writer.Write(node.Assignment); writer.Write(node.Option); writer.Write(node.Container ?? string.Empty);
                    writer.Write(node.Identity); WriteCells(writer, node.Cells);
                }
                writer.Write(visit.Defenders.Length);
                foreach (var defender in visit.Defenders)
                {
                    writer.Write(defender.Assignment); writer.Write(defender.Option); writer.Write(defender.Station);
                    WriteCell(writer, defender.Anchor); WriteMask(writer, defender.Mask);
                    writer.Write(defender.Speed); writer.Write(defender.Orientation); writer.Write(defender.Order);
                }
                writer.Write(visit.Solid.Count);
                foreach (var pair in visit.Solid.OrderBy(pair => pair.Key)) { WriteCell(writer, pair.Key); writer.Write(pair.Value); }
            }
            writer.Write(deployments.Length);
        });

        // State regenerated from an expedition's admission capture, and the exact
        // authored bodies, triggers and combat bindings it executes against.
        private byte[] DerivedIdentity(Expedition party) => RunCheckpointCodec.Bytes(writer =>
        {
            writer.Write(party.Roster != null);
            if (party.Roster != null)
                foreach (var member in party.Roster.Members)
                { writer.Write(member.Id); writer.Write(member.ClassId); writer.Write(member.Level); }
            writer.Write(party.Snapshot != null);
            if (party.Snapshot != null)
            {
                party.Snapshot.WriteCheckpoint(writer);
                writer.Write(party.Snapshot.HasTrapInputs);
                if (party.Snapshot.HasTrapInputs) party.Snapshot.WriteTraps(writer);
                RunCheckpointCodec.Text(writer, party.Snapshot.ActiveManaRuleReference);
                RunCheckpointCodec.Text(writer, JsonUtility.ToJson(party.Snapshot.CombatRules));
                var starts = party.Snapshot.MonsterStarts;
                writer.Write(starts != null);
                if (starts != null) RunCheckpointCodec.Blob(writer, ContinuityBytes(starts));
                foreach (string option in party.Snapshot.MonsterStartOptions ?? Array.Empty<string>()) writer.Write(option);
                writer.Write(party.Snapshot.MonsterStartLevel);
                writer.Write(party.Snapshot.MonsterReadinessNumerator); writer.Write(party.Snapshot.MonsterReadinessDenominator);
            }
            writer.Write(party.Motion != null);
            if (party.Motion != null)
            {
                foreach (var body in party.Motion.InspectDefinitions().OrderBy(body => body.Id, StringComparer.Ordinal))
                    WriteBody(writer, body);
                var triggers = party.Motion.ContactTriggers;
                writer.Write(triggers != null);
                foreach (var trigger in triggers ?? Array.Empty<FineTrapTrigger>()) WriteTrigger(writer, trigger);
                foreach (var outcome in party.Motion.TrapOutcomes) WriteTrigger(writer, outcome.Contact.Trigger);
            }
            writer.Write(party.Combat != null);
            if (party.Combat != null)
                foreach (var item in party.Combat.RootBindings)
                {
                    var binding = item.Binding;
                    writer.Write(binding.Id); writer.Write(binding.Profile); writer.Write(binding.Level); writer.Write(binding.Height);
                    writer.Write(binding.Order); writer.Write((int)binding.Attack.Delivery); writer.Write(binding.Attack.ReachQuarterFeet);
                    writer.Write(binding.Attack.SourceHeightQuarterFeet); writer.Write(binding.Attack.TargetHeightQuarterFeet);
                    writer.Write(item.Defender);
                }
            writer.Write(party.FinalBodies != null);
            foreach (var body in party.FinalBodies ?? Array.Empty<FineMotion.ActorDefinition>()) WriteBody(writer, body);
            writer.Write(party.CompletedRun != null);
            party.CompletedRun?.WriteRoot(writer);
            foreach (var floor in party.Transitions) WriteTransition(writer, floor);
            if (party.PendingTransition != null) WriteTransition(writer, party.PendingTransition);
        });
    }
}
