using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // fine.root.occupied.v4 coordinator manifest and records (root format revision 2, as amended by
    // revision 3). It captures the complete detached coordinator at a confirmed boundary, restores it
    // strictly from records resolved through the given source, and compares two of them. It never restores a live foreground capability: owner, time and
    // lease stay absent.
    internal sealed partial class FineDetachedForeground
    {
        private const string RootInvalid = "fine.root.occupied_invalid";
        private static readonly System.Text.Encoding RootEncoding = new System.Text.UTF8Encoding(false, true);
        private const string StoreLimitsMissing = "fine.store.limits.missing";
        // Native floor capacity of both activation PRs (owner decision 2026-12-18): floors 3 to 5 are
        // Milestone 4. A format limit lives in the store limits; this is the gameplay capacity.
        internal const int NativeFloorCapacity = 2;
        internal const string RootFloorCapacity = "fine.root.floor_capacity";

        private sealed class RootHeader
        {
            internal int OpeningSequence;
            internal string OpportunityPredecessor;
            internal MonsterContinuityState Continuity;
        }

        // The manifest fields the native bootstrap owns: the floorless template and the confirmed primary
        // (canonical bytes), the prior root and reference digests, the next run and the closed horizon.
        internal sealed class RootManifestInput
        {
            internal byte[] Template, Primary;
            internal string PriorRoot, PriorTranscript;
            internal int ReplayableFrom;
            internal long Closed;
        }

        // A fine.root.occupied.v4 manifest with every record it references resolved, decoded and proved.
        internal sealed class RootManifest
        {
            internal byte[] Bytes;
            internal RootManifestInput Input;
            internal long Funding;
            internal SaveData Runtime;
            internal int Floors;
            internal int OpeningSequence;
            internal string OpportunityPredecessor, Profile;
            internal bool Seeded;
            internal long Accepted;
            internal FineOuterTime Processed;
            internal long Tick, OpportunityOrdinal;
            internal int Terminal, MaintenanceGeneration;
            internal long? Next, Last;
            internal FineOuterTime PendingMaintenance;
            internal double RestorationSpent;
            internal Dictionary<string, FineRootRecords.Counters> Counters;
            internal byte[] Apparatus, Continuity;
            internal List<(byte[] Body, SaveData Basis)> Expeditions;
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

        private static void WriteTime(FineCodecWriter writer, FineOuterTime at)
        {
            writer.Presence(at.IsInitialized);
            if (!at.IsInitialized) return;
            writer.I64(at.Milliseconds); writer.I32(at.SubMillisecond);
        }

        private static FineOuterTime ReadTime(FineCodecReader reader) =>
            reader.Presence() ? new FineOuterTime(reader.I64(), reader.I32()) : default;

        private static void WriteOptional(FineCodecWriter writer, long? value)
        {
            writer.Presence(value.HasValue);
            if (value.HasValue) writer.I64(value.Value);
        }

        private static long? ReadOptional(FineCodecReader reader) => reader.Presence() ? reader.I64() : (long?)null;

        internal long RootFundingRevision => confirmed.FundingRevision;

        // The complete runtime in fine.codec.v1: exact bits, nulls and order. Only the coordinator-owned
        // aliases of the validated spatial view and the canonical side authorities exist; the other
        // non-serialized members are never held by a coordinator runtime.
        private static byte[] RecordRuntime(SaveData runtime)
        {
            var spatial = runtime.validatedCanonicalSpatialState;
            if (spatial == null || runtime.livingDungeon != null || runtime.monsterContinuity != null ||
                runtime.trapApparatus != null || runtime.timeProvenance != null ||
                !ReferenceEquals(runtime.canonicalSpatialAuthority, spatial.Authority) ||
                !ReferenceEquals(runtime.spatialFloors, spatial.Floors))
                throw new InvalidOperationException(RootInvalid);
            return FineRootRecords.Full(runtime, FineCodecBounds.InProcess);
        }

        // Strict: the record must be the exact encoding of what it restores.
        private static SaveData ReadRuntime(byte[] bytes)
        {
            var runtime = FineRootRecords.ReadFull(bytes, FineCodecBounds.InProcess);
            if (runtime.validatedCanonicalSpatialState == null) throw new InvalidDataException(RootInvalid);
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
                !MonsterContinuity.TryRead(node, limits.MaximumCollectionRecords, out var value, hasInvestment: format != 1, hasProfiles: format == 4) ||
                !bytes.AsSpan().SequenceEqual(encode(value)))
                throw new InvalidDataException(RootInvalid);
            return value;
        }

        // ---- Capture -------------------------------------------------------------

        private FineRootLimits RootLimits => validationContext.FineRootLimits ?? throw new InvalidOperationException(StoreLimitsMissing);

        // Capture the complete detached coordinator at a confirmed boundary as a fine.root.occupied.v4
        // manifest. Every record it references is added to the candidate resolver; the manifest bytes are
        // returned. Every irreducible fact is written exactly; derived state is omitted.
        internal byte[] CaptureOccupiedRoot(RootManifestInput input, CandidateRecordResolver records)
        {
            RequireIdle();
            if (owner != null || reversePartyEnumeration || !confirmed.Clock.IsConfirmedBoundary || input == null || records == null)
                throw new InvalidOperationException(RootInvalid);
            var limits = RootLimits;
            var s = confirmed;
            // A floor that was opened keeps its counters when it is closed, and open floors are always the first ones.
            var opened = OpenedFloors(s);
            if (opened.Length != s.VacancyEpisodes.Length || s.ConditionRevisions.Length != opened.Length || s.Maintained.Length != opened.Length ||
                !IsFirst(openFloors, opened) || s.Expeditions.Values.Any(party => party.FloorOrdinal >= opened.Length ||
                    party.Floors != null && !IsFirst(party.Floors, opened))) throw new InvalidOperationException(RootInvalid);
            // Every floor of the runtime counts, visited or not.
            if (opened.Length > NativeFloorCapacity || FineRuntimeCodec.Floors(s.Runtime).Length > NativeFloorCapacity)
                throw new InvalidOperationException(RootFloorCapacity);
            // The configured source caps, tighter than the format bounds (revision 3, 6.2): the run-history window,
            // and live parties plus one receipt per history entry plus the opening receipt.
            int window = inputs.Configuration.MaxRunHistoryEntries;
            if ((s.Runtime.runHistory?.RecentOutcomes?.Length ?? 0) > window || s.Expeditions.Count > inputs.TwoFloor.Capacity + window + 1)
                throw new FineStoreException(FineStoreReason.Capacity);
            var counters = new Dictionary<string, FineRootRecords.Counters>(StringComparer.Ordinal);
            for (int i = 0; i < opened.Length; i++)
                if (!counters.TryAdd(opened[i].FloorInstanceId, new FineRootRecords.Counters(s.VacancyEpisodes[i], s.ConditionRevisions[i], s.Maintained[i])))
                    throw new InvalidOperationException(RootInvalid);
            // The codec-independent exactness check of the live runtime (revision 2, 4.5).
            RecordExactRuntime(s.Runtime);
            var template = FineRootRecords.Opaque(records, FineRecordKind.Template, input.Template, limits.Store);
            var main = FineRootRecords.Main(records, input.Primary, s.Runtime, counters, limits, serializationLimits);
            var apparatus = FineRootRecords.Opaque(records, FineRecordKind.Apparatus, ApparatusBytes(s.Apparatus), limits.Store);
            var continuity = FineRootRecords.Opaque(records, FineRecordKind.Continuity, MonstersBytes(s), limits.Store);
            if (s.Expeditions.Count > limits.Store.ExpeditionReferences) throw new FineStoreException(FineStoreReason.Capacity);
            var expeditions = new List<FineRecordReference>();
            foreach (var pair in s.Expeditions)
            {
                if (pair.Key != pair.Value.Sequence) throw new InvalidOperationException(RootInvalid);
                var party = pair.Value;
                var writer = new FineCodecWriter();
                writer.Presence(party.Snapshot != null);
                // The admission basis is a runtime record; a fresh exact decode of the admission record.
                if (party.Snapshot != null)
                    writer.Reference(FineRootRecords.Basis(records, ReadRuntime(party.AdmissionRuntime), limits));
                FineRootRecords.Body(writer, RunCheckpointCodec.Bytes(body => WriteRootExpedition(body, party)), limits.Store.ExpeditionBytes);
                expeditions.Add(records.Add(FineRecordKind.Expedition, writer.Frame(FineRecordKind.Expedition, FineRecordKind.Version)));
            }

            var manifest = new FineCodecWriter();
            int text = limits.Codec.StringBytes;
            manifest.String(Executable, text);
            manifest.String(ManifestSha256, text);
            manifest.String(input.PriorRoot, text);
            manifest.String(input.PriorTranscript, text);
            manifest.I32(input.ReplayableFrom);
            manifest.I64(input.Closed);
            manifest.I32(sequence);
            manifest.String(opportunityPredecessor, text);
            manifest.Bool(nativeScheduleSeeded);
            manifest.String(scheduleProfile, text);
            manifest.I64(s.Clock.AcceptedThrough.Milliseconds);
            WriteTime(manifest, s.Clock.ProcessedThrough);
            manifest.I64(s.TickOrdinal); manifest.I64(s.FundingRevision); manifest.I64(s.OpportunityOrdinal);
            manifest.I32(s.TerminalCount);
            WriteOptional(manifest, s.NextOpportunity); WriteOptional(manifest, s.LastOpportunity);
            WriteTime(manifest, s.PendingMaintenance);
            manifest.I32(s.MaintenanceGeneration);
            manifest.Double(s.RestorationSpent);
            manifest.Reference(template);
            manifest.Reference(main.Primary);
            manifest.Reference(main.Runtime);
            manifest.Reference(apparatus);
            manifest.Reference(continuity);
            manifest.Count(expeditions.Count, limits.Store.ExpeditionReferences);
            foreach (var reference in expeditions) manifest.Reference(reference);
            byte[] bytes = manifest.Frame(FineRecordKind.Manifest, FineRecordKind.Version);
            if (bytes.Length > limits.Store.ManifestBytes) throw new FineStoreException(FineStoreReason.RecordLimit);
            return bytes;
        }

        // Read a manifest and resolve, decode and prove every record it references. The source is the
        // candidate resolver only for a candidate's independent verification; every on-disk validation
        // passes a disk resolver. Unknown kinds, versions or encodings refuse.
        internal static RootManifest ReadRootManifest(byte[] bytes, IFineRecordSource source, FineRootLimits limits,
            SpatialSerializedInputLimits serial)
        {
            if (limits == null) throw new InvalidDataException(StoreLimitsMissing);
            if (source == null || bytes == null) throw new InvalidDataException(RootInvalid);
            var store = limits.Store;
            var frame = FineCodecFrame.Read(bytes, FineRecordKind.Manifest, FineRecordKind.Version, store.ManifestBytes,
                FineRecordKind.MaximumReferences(FineRecordKind.Manifest, store));
            var result = new RootManifest { Bytes = (byte[])bytes.Clone(), Input = new RootManifestInput() };
            FineRecordReference template, primary, runtime, apparatus, continuity;
            var expeditions = new List<FineRecordReference>();
            using (var reader = new FineCodecReader(frame))
            {
                int text = limits.Codec.StringBytes;
                if (reader.String(text) != Executable || reader.String(text) != ManifestSha256) throw new InvalidDataException(RootInvalid);
                result.Input.PriorRoot = reader.String(text);
                result.Input.PriorTranscript = reader.String(text);
                result.Input.ReplayableFrom = reader.I32();
                result.Input.Closed = reader.I64();
                result.OpeningSequence = reader.I32();
                result.OpportunityPredecessor = reader.String(text);
                result.Seeded = reader.Bool();
                result.Profile = reader.String(text);
                result.Accepted = reader.I64();
                result.Processed = ReadTime(reader);
                result.Tick = reader.I64(); result.Funding = reader.I64(); result.OpportunityOrdinal = reader.I64();
                result.Terminal = reader.I32();
                result.Next = ReadOptional(reader); result.Last = ReadOptional(reader);
                result.PendingMaintenance = ReadTime(reader);
                result.MaintenanceGeneration = reader.I32();
                result.RestorationSpent = reader.Double();
                template = reader.Reference(); primary = reader.Reference(); runtime = reader.Reference();
                apparatus = reader.Reference(); continuity = reader.Reference();
                int count = reader.Count(store.ExpeditionReferences, 38);
                for (int i = 0; i < count; i++) expeditions.Add(reader.Reference());
                reader.End();
            }
            if (!SpatialContractSha256.IsCanonical(result.Input.PriorRoot) || !SpatialContractSha256.IsCanonical(result.Input.PriorTranscript) ||
                result.Input.ReplayableFrom < 1 || result.Input.Closed < 0 || result.OpeningSequence < 1 ||
                !SpatialContractSha256.IsCanonical(result.OpportunityPredecessor) || result.Accepted < 0 || result.Tick < 0 ||
                result.Funding < 0 || result.OpportunityOrdinal < 0 || result.Terminal < 0 || result.MaintenanceGeneration < 0 ||
                double.IsNaN(result.RestorationSpent) || double.IsInfinity(result.RestorationSpent))
                throw new InvalidDataException(RootInvalid);
            result.Input.Template = FineRootRecords.ReadOpaque(source, template, FineRecordKind.Template, store);
            var main = FineRootRecords.ReadMain(source, primary, runtime, limits);
            // The floor count is the page entries' (revision 2, section 6): every floor, visited or not.
            if (main.Floors > NativeFloorCapacity) throw new InvalidDataException(RootFloorCapacity);
            result.Input.Primary = main.Primary;
            result.Runtime = main.Runtime;
            result.Counters = main.Counters;
            result.Floors = main.Counters.Count;
            result.Apparatus = FineRootRecords.ReadOpaque(source, apparatus, FineRecordKind.Apparatus, store);
            result.Continuity = FineRootRecords.ReadOpaque(source, continuity, FineRecordKind.Continuity, store);
            result.Expeditions = expeditions.Select(reference =>
            {
                using var reader = FineRootRecords.Open(source, reference, FineRecordKind.Expedition);
                bool live = reader.Presence();
                var basis = live ? reader.Reference() : null;
                byte[] body = reader.Bytes(store.ExpeditionBytes);
                reader.End();
                return (body, live ? FineRootRecords.ReadBasis(source, basis, limits) : null);
            }).ToList();
            return result;
        }

        // The condition of the monsters, where those are that stand away from their post on an empty floor, and what is told of the dungeon.
        private byte[] MonstersBytes(State state) => RunCheckpointCodec.Bytes(writer =>
        {
            RunCheckpointCodec.Blob(writer, ContinuityBytes(state.Continuity));
            WriteAway(writer, state.Away);
            state.Reports.Write(writer);
        });

        private static void WriteAway(BinaryWriter writer, SortedDictionary<string, (FineCell Place, FineOuterTime At)> away)
        {
            writer.Write(away.Count);
            foreach (var item in away) { writer.Write(item.Key); WriteCell(writer, item.Value.Place); WriteFineTime(writer, item.Value.At); }
        }

        private static SortedDictionary<string, (FineCell Place, FineOuterTime At)> ReadAway(BinaryReader reader, int maximum,
            MonsterContinuityState monsters, FineOuterTime now)
        {
            var away = new SortedDictionary<string, (FineCell Place, FineOuterTime At)>(StringComparer.Ordinal);
            var living = new HashSet<string>(monsters.Records.Where(record => record.Health > 0 && !record.RevivalRequired)
                .Select(record => record.AssignmentId), StringComparer.Ordinal);
            int count = RootCount(reader, maximum);
            string last = null;
            for (int i = 0; i < count; i++)
            {
                string id = reader.ReadString();
                var place = ReadCell(reader);
                var at = ReadFineTime(reader);
                if (!living.Contains(id) || last != null && string.CompareOrdinal(last, id) >= 0 || place.X < 0 || place.Y < 0 ||
                    !at.IsInitialized || at.CompareTo(now) > 0) throw new InvalidDataException(RootInvalid);
                away.Add(last = id, (place, at));
            }
            return away;
        }

        private static void WriteAddresses(BinaryWriter writer, IReadOnlyCollection<Address> addresses)
        {
            writer.Write(addresses.Count);
            foreach (var address in addresses)
            {
                writer.Write(address.Assignment); WriteCell(writer, address.RoomLocal); writer.Write((byte)address.Orientation);
                writer.Write(address.Segment.HasValue);
                if (address.Segment.HasValue) writer.Write(address.Segment.Value);
            }
        }

        // One order only, and nothing twice: compiling sorts them, so a wrong order would not show there.
        private static Address[] ReadAddresses(BinaryReader reader, int maximum)
        {
            var addresses = new Address[RootCount(reader, maximum)];
            for (int i = 0; i < addresses.Length; i++)
            {
                string assignment = reader.ReadString();
                var local = ReadCell(reader);
                int orientation = reader.ReadByte();
                int? segment = RunCheckpointCodec.Flag(reader) ? reader.ReadInt32() : (int?)null;
                if (orientation > (int)CardinalOrientation.TwoSeventy || string.IsNullOrEmpty(assignment) ||
                    i > 0 && string.CompareOrdinal(addresses[i - 1].Assignment, assignment) >= 0) throw new InvalidDataException(RootInvalid);
                addresses[i] = new Address(assignment, local, (CardinalOrientation)orientation, segment);
            }
            return addresses;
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

        private static void WriteHeard(BinaryWriter writer, FloorTalk[] heard)
        {
            writer.Write(heard.Length);
            foreach (var talk in heard)
            { writer.Write(talk.Danger); writer.Write(talk.Reward); writer.Write(talk.DangerCertainty); writer.Write(talk.RewardCertainty); }
        }

        private FloorTalk[] ReadHeard(BinaryReader reader, int deeperFloors)
        {
            if (reader.ReadInt32() != deeperFloors) throw new InvalidDataException(RootInvalid);
            // A value and how sure it is always come together.
            bool Fits(int value, double certainty, int most) => value >= 0 && value <= most && certainty >= 0 && certainty <= 1 && value > 0 == certainty > 0;
            return Enumerable.Range(0, deeperFloors).Select(_ =>
            {
                int danger = reader.ReadInt32(), reward = reader.ReadInt32();
                double dangerCertainty = reader.ReadDouble(), rewardCertainty = reader.ReadDouble();
                if (!Fits(danger, dangerCertainty, inputs.Progression.MaximumLevel) || !Fits(reward, rewardCertainty, inputs.Progression.Visitors.Values.MaximumReward))
                    throw new InvalidDataException(RootInvalid);
                return new FloorTalk(danger, dangerCertainty, reward, rewardCertainty);
            }).ToArray();
        }

        private void WriteRootExpedition(BinaryWriter writer, Expedition party)
        {
            bool live = party.Snapshot != null;
            if (live != (party.AdmissionRuntime != null) || live != (party.AdmissionContinuity != null) ||
                live != (party.AdmissionPlacements != null) ||
                party.DepthObjective == null || party.Combat != null && party.Motion == null ||
                party.Withdrawal != null && party.Motion == null)
                throw new InvalidOperationException(RootInvalid);
            writer.Write(party.Sequence); writer.Write(party.FloorOrdinal); writer.Write(party.Identity);
            WriteFineTime(writer, party.AdmittedAt); WriteFineTime(writer, party.RetiredAt);
            WriteFineTime(writer, party.TransferDue); WriteFineTime(writer, party.LandedAt);
            WriteFineTime(writer, party.MaintenanceAt); WriteFineTime(writer, party.DecisionDue); WriteFineTime(writer, party.ActiveAt);
            writer.Write(party.RetreatRequired); writer.Write(party.CombatStalled);
            writer.Write(party.WaitingForVacancy); writer.Write(party.LandingBlocked);
            writer.Write(party.NavigationWork); writer.Write(party.CommunicationEvents); writer.Write(party.ActionCount);
            WriteNullable(writer, party.FirstRangedSpacing);
            RunCheckpointCodec.Text(writer, party.LandedCondition); RunCheckpointCodec.Text(writer, party.ActionEvidence);
            writer.Write(party.RetreatProgress.HasValue); writer.Write((int)(party.RetreatProgress ?? 0));
            writer.Write(party.AdventurerSpill); writer.Write(party.MonsterSpill);

            writer.Write((int)party.Goal); writer.Write(party.GoalFloor);
            // Admission capture. The snapshot regenerates from it.
            writer.Write(live);
            // Who the members are follows from the number of the visit. Their levels came from reports that have changed since.
            writer.Write(party.Roster != null);
            if (party.Roster != null)
                foreach (var member in party.Roster.Members) { writer.Write(member.Level); writer.Write(member.Elite); }
            // The admission runtime is the expedition record's basis reference.
            if (live)
            {
                RunCheckpointCodec.Blob(writer, party.AdmissionContinuity);
                WriteAddresses(writer, party.AdmissionPlacements);
                WriteHeard(writer, party.Heard);
            }

            // Motion: the exact committed projection and the authored bodies.
            writer.Write(party.Motion != null);
            if (party.Motion != null)
            {
                RunCheckpointCodec.Blob(writer, party.Motion.CanonicalProjection());
                writer.Write(party.Motion.HasContacts);
                var bodies = party.Motion.InspectDefinitions().OrderBy(body => body.Id, StringComparer.Ordinal).ToArray();
                writer.Write(bodies.Length);
                foreach (var body in bodies) WriteBody(writer, body);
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
                    writer.Write(item.Binding.Order); writer.Write(item.Defender); writer.Write(item.Binding.Elite != null);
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
            // The map: what the party knows, what a member alone knows, and where each member has stood.
            string run = RunSimulationService.RunId(party.Sequence) + "/";
            FineCellSet.Write(writer, party.Known); FineCellSet.Write(writer, party.KnownCorpses);
            FineCellSet.WriteOpenings(writer, party.KnownOpenings); WriteDefenders(writer, party.KnownDefenders, run);
            var observations = party.Private.ToArray();
            writer.Write(observations.Length);
            foreach (var pair in observations)
            {
                writer.Write(pair.Key); FineCellSet.Write(writer, pair.Value.Cells); FineCellSet.Write(writer, pair.Value.Corpses);
                FineCellSet.WriteOpenings(writer, pair.Value.Openings); WriteDefenders(writer, pair.Value.Defenders, run);
            }
            var explored = party.Explored.GroupBy(item => item.Actor, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal).ToArray();
            writer.Write(explored.Length);
            foreach (var group in explored) { writer.Write(group.Key); FineCellSet.Write(writer, group.Select(item => item.Anchor).ToArray()); }
            writer.Write(party.ExplorationTargets.Count);
            foreach (var pair in party.ExplorationTargets.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            { writer.Write(pair.Key); WriteCell(writer, pair.Value); }
            writer.Write(party.Collections.Count);
            foreach (var item in party.Collections) { writer.Write(item.Due); writer.Write(item.Collector); writer.Write(item.Node.Identity); }
            var attempted = party.Attempted.OrderBy(item => item, StringComparer.Ordinal).ToArray();
            writer.Write(attempted.Length);
            foreach (string item in attempted) writer.Write(item);
            RunCheckpointCodec.Blob(writer, FineRuntimeCodec.Rewards(party.Rewards, RootLimits.Codec));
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

        // Sightings of monsters. The shape, kind and room of a monster come from the floor, so only what was seen is stored.
        private static void WriteDefenders(BinaryWriter writer, Dictionary<string, DefenderObservation> values, string run)
        {
            writer.Write(values.Count);
            foreach (var pair in values.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (!pair.Key.StartsWith(run, StringComparison.Ordinal) || pair.Value.Body.Id != pair.Key) throw new InvalidOperationException(RootInvalid);
                writer.Write(pair.Key.Substring(run.Length)); WriteCell(writer, pair.Value.Body.Anchor); writer.Write(pair.Value.Body.Health);
                WriteFineTime(writer, pair.Value.At); writer.Write((byte)pair.Value.Report);
            }
        }

        // ---- Restoration ---------------------------------------------------------

        // Restore the detached validator coordinator from a resolved root manifest. The start point is the
        // independently validated genesis; every collection, counter and pending effect comes from the
        // manifest's records, and visits are recompiled and then proven equal by the caller's equivalence check.
        internal static FineDetachedForeground RestoreOccupiedRoot(DetachedCompleteSaveValidationResult genesis,
            DetachedCurrentTargetValidationContext context, RootManifest root, FineForegroundReference.RootBoundary boundary,
            IEnumerable<Address> placement)
        {
            if (genesis?.FinePublication?.Sequence != 1 || genesis.State.Floors.Length != 0 || boundary == null || root == null ||
                context.FineRootLimits == null || !CanonicalMvpRouteProjection.TryPublishValidated(genesis, context.Production, out _, out _))
                throw new InvalidDataException(RootInvalid);
            var limits = context.Limits.Serialized;
            var bounds = context.FineRootLimits.Codec;
            byte[] manifest = context.GetFineManifest();
            if (SpatialContractSha256.Compute(manifest) != ManifestSha256 || root.Accepted != boundary.Accepted ||
                !root.Processed.Equals(boundary.Processed) || root.Floors > NativeFloorCapacity)
                throw new InvalidDataException(RootInvalid);
            var header = new RootHeader { OpeningSequence = root.OpeningSequence, OpportunityPredecessor = root.OpportunityPredecessor };
            SortedDictionary<string, (FineCell Place, FineOuterTime At)> away;
            DungeonReports reports;
            using (var reader = new BinaryReader(new MemoryStream(root.Continuity, false), RootEncoding, false))
            {
                header.Continuity = ReadContinuity(RunCheckpointCodec.Blob(reader), limits, value =>
                {
                    var writer = new ContractJsonWriter(limits);
                    MonsterContinuity.Write(writer, value);
                    return writer.Finish();
                });
                // Nobody can have fought in a visit that has not begun.
                if (!header.Continuity.HasProfiles || header.Continuity.Records.Any(record =>
                        record.LatestVisit?.Visit >= Math.Max(1, root.Runtime.runHistory.NextRunSequence)))
                    throw new InvalidDataException(RootInvalid);
                away = ReadAway(reader, limits.MaximumCollectionRecords, header.Continuity, root.Processed);
                reports = DungeonReports.Read(reader, context.RecoveryInputs.Progression, root.Runtime.spatialFloors.Select(floor => floor.FloorInstanceId).ToArray(),
                    visit => visit > 0 && visit < root.Runtime.runHistory.NextRunSequence);
                RunCheckpointCodec.End(reader);
            }

            // Build the coordinator from genesis exactly as a prepared native
            // coordinator is built, at the restored runtime and condition.
            var rows = JsonUtility.FromJson<Manifest>(System.Text.Encoding.UTF8.GetString(manifest)).Rows;
            int floors = root.Floors;
            // A coordinator not yet prepared for admission holds no compiled layout;
            // its preparation later follows the causal path unchanged.
            var result = new FineDetachedForeground(null, null, null, null, genesis, context, root.Runtime, rows, manifest,
                floors == 0 ? Array.Empty<Address>() : placement, admitImmediately: false, automaticMovement: true,
                nativeStart: floors == 0 ? (long?)null : root.Processed.Milliseconds, restored: header);
            var apparatusNode = result.ParseRootNode(root.Apparatus);
            if (!TrapApparatusState.TryRead(apparatusNode, limits.MaximumCollectionRecords, out var apparatus) ||
                !root.Apparatus.AsSpan().SequenceEqual(result.ApparatusBytes(apparatus)))
                throw new InvalidDataException(RootInvalid);

            var state = new State {
                Clock = FineForegroundClock.RestoreConfirmed(root.Accepted, root.Processed), Apparatus = apparatus,
                // A second exact decode, not a shared object: the restored runtime must equal the captured one bit for bit.
                Runtime = FineRootRecords.ReadFull(FineRootRecords.Full(root.Runtime, bounds), bounds),
                Continuity = header.Continuity.Copy(), Away = away, Reports = reports,
                TickOrdinal = root.Tick, FundingRevision = root.Funding, OpportunityOrdinal = root.OpportunityOrdinal,
                TerminalCount = root.Terminal, NextOpportunity = root.Next, LastOpportunity = root.Last,
                PendingMaintenance = root.PendingMaintenance, MaintenanceGeneration = root.MaintenanceGeneration,
                RestorationSpent = root.RestorationSpent,
                VacancyEpisodes = new long[floors], ConditionRevisions = new long[floors],
                Maintained = new (long, long, long)[floors]
            };
            var opened = OpenedFloors(state);
            if (opened.Length != floors || !IsFirst(result.openFloors, opened)) throw new InvalidDataException(RootInvalid);
            for (int i = 0; i < floors; i++)
            {
                if (!root.Counters.TryGetValue(opened[i].FloorInstanceId, out var counters)) throw new InvalidDataException(RootInvalid);
                state.VacancyEpisodes[i] = counters.Vacancy; state.ConditionRevisions[i] = counters.Condition;
                state.Maintained[i] = counters.Maintained;
            }
            // Parties whose floors are the same share one compiled plan.
            var plans = new Dictionary<string, Visit[]>(StringComparer.Ordinal);
            if (floors != 0) plans.Add(result.PlanKey(state.Runtime, result.placements), result.openFloors);
            foreach (var (body, basis) in root.Expeditions)
            {
                using var reader = new BinaryReader(new MemoryStream(body, false), RootEncoding, false);
                var party = result.ReadRootExpedition(reader, limits, basis, plans, opened);
                RunCheckpointCodec.End(reader);
                if (state.Expeditions.Count != 0 && party.Sequence <= state.Expeditions.Keys.Last())
                    throw new InvalidDataException(RootInvalid);
                state.Expeditions.Add(party.Sequence, party);
            }
            foreach (var party in state.Expeditions.Values) result.FindIdleTraps(state, party);
            // As long as nobody knows of a lost party, it is over and every later one is still inside.
            if (reports.LostVisit != 0 && (LaterEnded(state, reports.LostVisit) ||
                    state.Expeditions.TryGetValue(reports.LostVisit, out var lost) && !lost.RetiredAt.IsInitialized))
                throw new InvalidDataException(RootInvalid);
            result.CheckAway(state);
            result.confirmed = state;
            result.nativeScheduleSeeded = root.Seeded;
            result.scheduleProfile = root.Profile;
            // Seeding sets the profile to the configured two-floor profile; before seeding it is the opening
            // document's scheduler profile, carried provenance that only the verification before publication checks.
            if (root.Seeded && root.Profile != result.inputs.TwoFloor.Id) throw new InvalidDataException(RootInvalid);
            result.transcript = new List<Input>();
            // Strict: re-capture of the restoration is the manifest, byte for byte (and so every record).
            if (!root.Bytes.AsSpan().SequenceEqual(result.CaptureOccupiedRoot(root.Input,
                new CandidateRecordResolver(context.FineRootLimits.Store)))) throw new InvalidDataException(RootInvalid);
            return result;
        }

        private static bool IsFirst(Visit[] plan, SavedSpatialFloor[] opened) =>
            plan.Length <= opened.Length && plan.Zip(opened, (visit, floor) => visit.Floor == floor.FloorInstanceId).All(same => same);

        // Everything that `CompileVisits` reads apart from the fixed content tables. Written with the codec and never with
        // JsonUtility: that sets the markers of a route edge as it writes, which would change the runtime that is compared.
        private string PlanKey(SaveData runtime, Address[] addresses)
        {
            var parts = new SaveData { validatedCanonicalSpatialState = runtime.validatedCanonicalSpatialState,
                canonicalSpatialAuthority = runtime.canonicalSpatialAuthority, spatialFloors = runtime.spatialFloors,
                corridorContent = runtime.corridorContent, completedResearch = runtime.completedResearch };
            return RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(writer =>
            {
                RunCheckpointCodec.Blob(writer, FineRootRecords.Full(parts, RootLimits.Codec));
                WriteAddresses(writer, addresses);
            }));
        }

        private Expedition ReadRootExpedition(BinaryReader reader, SpatialSerializedInputLimits limits, SaveData admission,
            Dictionary<string, Visit[]> plans, SavedSpatialFloor[] opened)
        {
            int maximum = limits.MaximumCollectionRecords;
            var party = new Expedition { Sequence = reader.ReadInt32(), FloorOrdinal = reader.ReadInt32(), Identity = reader.ReadString() };
            if (party.Sequence < 1 || party.FloorOrdinal < 0 || party.FloorOrdinal >= opened.Length ||
                !SpatialContractSha256.IsCanonical(party.Identity))
                throw new InvalidDataException(RootInvalid);
            party.AdmittedAt = ReadFineTime(reader); party.RetiredAt = ReadFineTime(reader);
            party.TransferDue = ReadFineTime(reader); party.LandedAt = ReadFineTime(reader);
            party.MaintenanceAt = ReadFineTime(reader); party.DecisionDue = ReadFineTime(reader); party.ActiveAt = ReadFineTime(reader);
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
            int goal = reader.ReadInt32();
            party.GoalFloor = reader.ReadInt32();
            party.Goal = (VisitorGoal)goal;
            if (!Enum.IsDefined(typeof(VisitorGoal), goal) || party.GoalFloor < 0 || party.GoalFloor >= NativeFloorCapacity ||
                party.Goal == VisitorGoal.FirstFloor && party.GoalFloor != 0 || party.Goal == VisitorGoal.TargetFloor && party.GoalFloor == 0)
                throw new InvalidDataException(RootInvalid);
            party.DepthObjective = ObjectiveOf(party.Goal, party.GoalFloor);
            bool live = RunCheckpointCodec.Flag(reader), hasRoster = RunCheckpointCodec.Flag(reader);
            if (hasRoster)
            {
                var comers = RunPartyGenerator.Create(config.PhaseFiveB, runId);
                var levels = new int[comers.Members.Count];
                var elite = new bool[levels.Length];
                for (int i = 0; i < levels.Length; i++) { levels[i] = reader.ReadInt32(); elite[i] = RunCheckpointCodec.Flag(reader); }
                if (!inputs.Progression.Visitors.MayBeTogether(levels) || elite.Count(value => value) > 1) throw new InvalidDataException(RootInvalid);
                party.Roster = ActualAdmittedRoster.FromSelection(comers, levels, elite);
            }
            if (live != (admission != null)) throw new InvalidDataException(RootInvalid);
            if (live)
            {
                party.AdmissionContinuity = RunCheckpointCodec.Blob(reader);
                party.AdmissionPlacements = ReadAddresses(reader, maximum);
                party.AdmissionRuntime = RecordExactRuntime(admission);
                var condition = ReadContinuity(party.AdmissionContinuity, limits, ContinuityBytes);
                // It keeps the monsters as it met them, and nothing of what the dungeon remembers.
                if (!condition.HasProfiles || condition.Achievements.Count != 0 || condition.Records.Any(record => record.LatestVisit != null))
                    throw new InvalidDataException(RootInvalid);
                var before = ReadRuntime(party.AdmissionRuntime);
                // For a party inside the rooms count as it found them, whatever the player has built since.
                if (!MonsterContinuity.Valid(condition, before.validatedCanonicalSpatialState, inputs.Monsters, limits.MaximumCollectionRecords))
                    throw new InvalidDataException(RootInvalid);
                party.Snapshot = Capture(before, condition);
                party.Admitted = condition;
                string key = PlanKey(before, party.AdmissionPlacements);
                if (!plans.TryGetValue(key, out party.Floors)) plans.Add(key, party.Floors = CompileVisits(party.Snapshot, before, party.AdmissionPlacements));
                party.Heard = ReadHeard(reader, party.Floors.Length - 1);
                if (party.FloorOrdinal >= party.Floors.Length || !IsFirst(party.Floors, opened) || party.GoalFloor >= party.Floors.Length ||
                    party.Goal == VisitorGoal.DeepestFloor && party.GoalFloor != party.Floors.Length - 1) throw new InvalidDataException(RootInvalid);
            }

            // A finished party has no plan and no map. Its sections are there and empty.
            var visit = party.Floors?[party.FloorOrdinal] ?? openFloors[0];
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
                // Current obligations regenerate from the admission capture against the floor as the party found it.
                party.Motion = FineMotion.RestoreRoot(projection, limits, visit.Geometry, bodies, timing[0], timing[1], timing[4],
                    contacts ? NewContacts(visit, party.Snapshot).Triggers : null, trapInterval,
                    inputs.Configuration.PhaseFiveB.TrapMitigationCoefficient);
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
                    bool defender = RunCheckpointCodec.Flag(reader), elite = RunCheckpointCodec.Flag(reader);
                    bindings[i] = new FineActualCombat.Binding(id, profile, level, ActorHeight(profile), order, AttackProfile(profile),
                        inputs.Progression.Tactics(profile), elite ? inputs.Progression.Visitors.Elite : null);
                    if (!defender && !(party.Roster?.Members.Any(member => member.Id == id && member.ClassId == profile && member.Level == level &&
                            member.Elite == elite) == true)) throw new InvalidDataException(RootInvalid);
                    if (defender && visit.Defenders.SingleOrDefault(item => runId + "/" + item.Assignment == id) is var monster &&
                        (monster == null || party.ProfileOf(monster) != profile)) throw new InvalidDataException(RootInvalid);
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
            var members = new HashSet<string>(party.Roster?.Members.Select(member => member.Id) ?? Array.Empty<string>(), StringComparer.Ordinal);
            string last = null;
            // Members come in the order of their names, and one with nothing to store is left out.
            string NextMember(int index)
            {
                string actor = reader.ReadString();
                if (!members.Contains(actor) || index > 0 && string.CompareOrdinal(last, actor) >= 0) throw new InvalidDataException(RootInvalid);
                return last = actor;
            }
            party.Known = FineCellSet.Read(reader, visit.Geometry);
            party.KnownCorpses = FineCellSet.Read(reader, visit.Geometry);
            party.KnownOpenings = FineCellSet.ReadOpenings(reader, visit.Geometry);
            party.KnownDefenders = ReadDefenders(reader, maximum, visit, party, runId);
            int observations = RootCount(reader, maximum);
            for (int i = 0; i < observations; i++)
            {
                var observation = party.ObserveAs(NextMember(i));
                observation.Cells.UnionWith(FineCellSet.Read(reader, visit.Geometry));
                observation.Corpses.UnionWith(FineCellSet.Read(reader, visit.Geometry));
                observation.Openings.UnionWith(FineCellSet.ReadOpenings(reader, visit.Geometry));
                foreach (var pair in ReadDefenders(reader, maximum, visit, party, runId))
                {
                    if (party.KnownDefenders.TryGetValue(pair.Key, out var shared) && !DefenderObservation.Supersedes(pair.Value, shared))
                        throw new InvalidDataException(RootInvalid);
                    observation.Defenders.Add(pair.Key, pair.Value);
                }
                if (observation.IsEmpty || observation.Cells.Overlaps(party.Known) || observation.Corpses.Overlaps(party.KnownCorpses) ||
                    observation.Openings.Overlaps(party.KnownOpenings)) throw new InvalidDataException(RootInvalid);
            }
            int explored = RootCount(reader, maximum);
            for (int i = 0; i < explored; i++)
            {
                string actor = NextMember(i);
                var places = FineCellSet.Read(reader, visit.Geometry);
                if (places.Count == 0) throw new InvalidDataException(RootInvalid);
                foreach (var place in places) party.Explored.Add((actor, place));
            }
            int targets = RootCount(reader, maximum);
            for (int i = 0; i < targets; i++)
                if (!party.ExplorationTargets.TryAdd(reader.ReadString(), ReadCell(reader))) throw new InvalidDataException(RootInvalid);
            if ((party.Withdrawal != null || !live) && party.HasMap) throw new InvalidDataException(RootInvalid);
            int collections = RootCount(reader, maximum);
            if (collections != 0 && !live) throw new InvalidDataException(RootInvalid);
            for (int i = 0; i < collections; i++)
            {
                long due = reader.ReadInt64();
                string collector = reader.ReadString(), identity = reader.ReadString();
                var nodes = party.Floors.SelectMany(item => item.Loot).Where(node => node.Identity == identity).ToArray();
                if (nodes.Length != 1) throw new InvalidDataException(RootInvalid);
                party.Collections.Add((due, collector, nodes[0]));
            }
            int attempted = RootCount(reader, maximum);
            for (int i = 0; i < attempted; i++)
                if (!party.Attempted.Add(reader.ReadString())) throw new InvalidDataException(RootInvalid);
            party.Rewards = FineRuntimeCodec.ReadRewards(RunCheckpointCodec.Blob(reader), RootLimits.Codec);
            if (party.Rewards.Count > maximum) throw new InvalidDataException(RootInvalid);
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

        private static Dictionary<string, DefenderObservation> ReadDefenders(BinaryReader reader, int maximum, Visit visit, Expedition party, string run)
        {
            var result = new Dictionary<string, DefenderObservation>(StringComparer.Ordinal);
            int count = RootCount(reader, maximum);
            string last = null;
            for (int i = 0; i < count; i++)
            {
                string assignment = reader.ReadString();
                var anchor = ReadCell(reader);
                int health = reader.ReadInt32();
                var at = ReadFineTime(reader);
                int report = reader.ReadByte();
                var defender = visit.Defenders.SingleOrDefault(item => item.Assignment == assignment);
                if (defender == null || i > 0 && string.CompareOrdinal(last, assignment) >= 0 || health <= 0 || !at.IsInitialized ||
                    !Enum.IsDefined(typeof(DefenderReport), report) ||
                    !visit.Geometry.ContainsStationBody(defender.Station, defender.Mask.At(anchor)))
                    throw new InvalidDataException(RootInvalid);
                var body = DefenderBody(visit, defender, run, anchor, health);
                result.Add(body.Id, new DefenderObservation(body, at, party.ProfileOf(defender), (DefenderReport)report));
                last = assignment;
            }
            return result;
        }

        // ---- Equivalence ---------------------------------------------------------

        // Complete equivalence of two detached coordinators at a confirmed boundary:
        // the confirmed state, compiled visits, regenerated admission captures and
        // current obligations, and every coordinator field that shapes the future.
        // What visits derive their identity from counts only once a layout is prepared, which sets it anew.
        // The wider form with the text of the runtime; saves use SameSavedState, and a test keeps both.
        internal bool SameOccupiedState(FineDetachedForeground other)
        {
            if (other == null || current != null || other.current != null || sequence != other.sequence ||
                openFloors.Length != 0 && opportunityPredecessor != other.opportunityPredecessor || nativeScheduleSeeded != other.nativeScheduleSeeded ||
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
            WritePlan(writer, openFloors);
            WriteAddresses(writer, placements);
        });

        private static void WritePlan(BinaryWriter writer, Visit[] plan)
        {
            writer.Write(plan?.Length ?? -1);
            foreach (var visit in plan ?? Array.Empty<Visit>()) writer.Write(FloorIdentity(visit));
        }

        private static bool SameFloor(Visit left, Visit right) => ReferenceEquals(left, right) || FloorIdentity(left) == FloorIdentity(right);

        // A compiled floor never changes, so this is calculated once for each.
        private static string FloorIdentity(Visit visit) => visit.Identity ??= RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(writer =>
        {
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
        }));

        // State regenerated from an expedition's admission capture, and the exact
        // authored bodies, triggers and combat bindings it executes against.
        private byte[] DerivedIdentity(Expedition party) => RunCheckpointCodec.Bytes(writer =>
        {
            writer.Write(party.Roster != null);
            if (party.Roster != null)
                foreach (var member in party.Roster.Members)
                { writer.Write(member.Id); writer.Write(member.ClassId); writer.Write(member.Level); writer.Write(member.Elite); }
            WritePlan(writer, party.Floors);
            writer.Write(party.Admitted != null);
            if (party.Admitted != null) RunCheckpointCodec.Blob(writer, ContinuityBytes(party.Admitted));
            writer.Write(party.Snapshot != null);
            if (party.Snapshot != null)
            {
                party.Snapshot.WriteCheckpoint(writer);
                writer.Write(party.Snapshot.HasTrapInputs);
                if (party.Snapshot.HasTrapInputs) party.Snapshot.WriteTraps(writer);
                RunCheckpointCodec.Text(writer, party.Snapshot.ActiveManaRuleReference);
                RunCheckpointCodec.Text(writer, SaveJson.Write(party.Snapshot.CombatRules));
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
                foreach (string trap in party.Motion.IgnoredTraps) writer.Write(trap);
            }
            writer.Write(party.Combat != null);
            if (party.Combat != null)
                foreach (var item in party.Combat.RootBindings)
                {
                    var binding = item.Binding;
                    writer.Write(binding.Id); writer.Write(binding.Profile); writer.Write(binding.Level); writer.Write(binding.Elite != null); writer.Write(binding.Height);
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
