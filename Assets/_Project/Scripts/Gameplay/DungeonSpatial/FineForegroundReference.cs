using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // This is a wire value. A successful decode grants no authority to
    // admit an expedition, accept time, restore state, or publish a save.
    internal sealed class FineForegroundReference
    {
        internal const int SegmentVersion = 2;

        internal sealed class RootBoundary
        {
            internal long Sequence { get; }
            internal long Accepted { get; }
            internal FineOuterTime Processed { get; }
            internal UnixTimePoint Wall { get; }

            internal RootBoundary(long sequence, long accepted, FineOuterTime processed, UnixTimePoint wall)
            {
                if (sequence <= 1 || accepted < 0 || !processed.IsInitialized ||
                    processed.CompareTo(new FineOuterTime(accepted, 0)) > 0 || wall == null || wall.Seconds <= 0)
                    throw new InvalidDataException(Invalid);
                Sequence = sequence;
                Accepted = accepted;
                Processed = processed;
                Wall = wall;
            }
        }

        internal enum InputKind : byte { Observe, ManualAdmission, StarterDraft, RoomContentDraft, ObserveWithSchedule, FloorShell, FloorLayoutDraft, FloorActivation }

        internal readonly struct RecordedInput
        {
            internal InputKind Kind { get; }
            internal bool IsObservation => Kind == InputKind.Observe || Kind == InputKind.ObserveWithSchedule;
            internal FineOuterTime At { get; }
            internal string Predecessor { get; }
            internal long AcceptedThrough { get; }
            internal UnixTimePoint WallEndpoint { get; }
            internal int Sequence { get; }
            internal string Draft { get; }

            private RecordedInput(InputKind kind, FineOuterTime at, string predecessor,
                long acceptedThrough, UnixTimePoint wallEndpoint, int sequence, string draft = null)
            {
                Kind = kind;
                At = at;
                Predecessor = predecessor;
                AcceptedThrough = acceptedThrough;
                WallEndpoint = wallEndpoint;
                Sequence = sequence;
                Draft = draft;
            }

            internal static RecordedInput Observe(FineOuterTime at, string predecessor, long accepted, UnixTimePoint wall,
                bool seedsSchedule = false) => new RecordedInput(seedsSchedule ? InputKind.ObserveWithSchedule : InputKind.Observe,
                    at, predecessor, accepted, wall, 0);

            internal static RecordedInput Admit(FineOuterTime at, string predecessor, int sequence) =>
                new RecordedInput(InputKind.ManualAdmission, at, predecessor, 0, null, sequence);

            internal static RecordedInput BuildFloorShell(FineOuterTime at, string predecessor) =>
                new RecordedInput(InputKind.FloorShell, at, predecessor, 0, null, 0);

            internal static RecordedInput BuildFloorLayout(FineOuterTime at, string predecessor, string draft) =>
                new RecordedInput(InputKind.FloorLayoutDraft, at, predecessor, 0, null, 0, draft);

            internal static RecordedInput ActivateFloor(FineOuterTime at, string predecessor) =>
                new RecordedInput(InputKind.FloorActivation, at, predecessor, 0, null, 0);

            internal static RecordedInput BuildStarter(FineOuterTime at, string predecessor, string draft) =>
                new RecordedInput(InputKind.StarterDraft, at, predecessor, 0, null, 0, draft);

            internal static RecordedInput EditRoom(FineOuterTime at, string predecessor, string draft) =>
                new RecordedInput(InputKind.RoomContentDraft, at, predecessor, 0, null, 0, draft);
        }

        // The root is a separate canonical record. The digest is an identity
        // binding for a validated root supplied by the complete-save authority.
        // No root or successor payload is embedded recursively in this value.
        internal string RootIdentity { get; }
        internal string RecoveryContext { get; }
        internal string ConfirmedIdentity { get; }
        internal long AcceptedThrough { get; }
        internal FineOuterTime ProcessedThrough { get; }
        internal long ClosedThrough { get; }
        internal IReadOnlyList<RecordedInput> Inputs { get; }
        internal RootBoundary SegmentRoot { get; }

        private FineForegroundReference(string root, string context, string confirmed,
            long accepted, FineOuterTime processed, long closed, RecordedInput[] inputs, RootBoundary segmentRoot)
        {
            RootIdentity = root;
            RecoveryContext = context;
            ConfirmedIdentity = confirmed;
            AcceptedThrough = accepted;
            ProcessedThrough = processed;
            ClosedThrough = closed;
            Inputs = Array.AsReadOnly(inputs);
            SegmentRoot = segmentRoot;
        }

        internal static FineForegroundReference Create(string root, string context, string confirmed,
            long accepted, FineOuterTime processed, long closed, IEnumerable<RecordedInput> inputs,
            SpatialSerializedInputLimits limits, RootBoundary segmentRoot = null)
        {
            if (!limits.IsValid || !Digest(root) || !Digest(context) || !Digest(confirmed) ||
                accepted < 0 || inputs == null || !processed.IsInitialized || closed != processed.Milliseconds ||
                processed.CompareTo(new FineOuterTime(accepted, 0)) > 0 ||
                segmentRoot != null && processed.CompareTo(segmentRoot.Processed) < 0)
                throw new InvalidDataException(Invalid);
            var ordered = inputs.Take(limits.MaximumCollectionRecords == int.MaxValue
                ? int.MaxValue : limits.MaximumCollectionRecords + 1).ToArray();
            if (ordered.Length > limits.MaximumCollectionRecords) throw new InvalidDataException(CapacityReason);
            long? nextInputAt = segmentRoot?.Accepted;
            UnixTimePoint wall = segmentRoot?.Wall;
            bool seededSchedule = false;
            foreach (var input in ordered)
            {
                if (!input.At.IsInitialized || input.At.SubMillisecond != 0 ||
                    nextInputAt.HasValue && nextInputAt.Value != input.At.Milliseconds || input.At.CompareTo(processed) > 0 ||
                    !Digest(input.Predecessor)) throw new InvalidDataException(Invalid);
                switch (input.Kind)
                {
                    case InputKind.Observe:
                    case InputKind.ObserveWithSchedule:
                        if (input.Kind == InputKind.ObserveWithSchedule)
                        {
                            if (seededSchedule) throw new InvalidDataException(Invalid);
                            seededSchedule = true;
                        }
                        if (input.AcceptedThrough <= input.At.Milliseconds || input.AcceptedThrough > accepted ||
                            input.WallEndpoint == null || input.WallEndpoint.Seconds <= 0 ||
                            wall != null && input.WallEndpoint.CompareTo(wall) < 0)
                            throw new InvalidDataException(Invalid);
                        wall = input.WallEndpoint;
                        nextInputAt = input.AcceptedThrough;
                        break;
                    case InputKind.ManualAdmission:
                        if (input.Sequence <= 0) throw new InvalidDataException(Invalid);
                        nextInputAt = input.At.Milliseconds;
                        break;
                    case InputKind.FloorShell:
                    case InputKind.FloorActivation:
                        nextInputAt = input.At.Milliseconds;
                        break;
                    case InputKind.StarterDraft:
                    case InputKind.RoomContentDraft:
                    case InputKind.FloorLayoutDraft:
                        if (string.IsNullOrEmpty(input.Draft) || input.Draft.Length > limits.MaximumInputBytes)
                            throw new InvalidDataException(Invalid);
                        nextInputAt = input.At.Milliseconds;
                        break;
                    default: throw new InvalidDataException(Invalid);
                }
            }
            if (nextInputAt.HasValue && nextInputAt.Value != accepted) throw new InvalidDataException(Invalid);
            return new FineForegroundReference(root, context, confirmed, accepted, processed, closed, ordered, segmentRoot);
        }

        private const string Invalid = "fine.foreground.reference_invalid";
        // The recorded suffix reached its capacity; a stable reason that the lease maps to a localized refusal.
        internal const string CapacityReason = "fine.foreground.reference_capacity";

        private static bool Digest(string value) => value?.Length == 64 &&
            value.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');

        internal byte[] Encode(SpatialSerializedInputLimits limits)
        {
            if (!limits.IsValid || Inputs.Count > limits.MaximumCollectionRecords) throw new InvalidDataException(Invalid);
            var bytes = RunCheckpointCodec.Bytes(writer =>
            {
                writer.Write(FineSuccessorRegistry.ForegroundReference);
                writer.Write(SegmentRoot == null ? FineSuccessorRegistry.EnvelopeVersion : SegmentVersion);
                writer.Write(FineSuccessorRegistry.Scheduler);
                writer.Write(FineSuccessorRegistry.Executable);
                writer.Write(RootIdentity);
                writer.Write(RecoveryContext);
                writer.Write(ConfirmedIdentity);
                writer.Write(AcceptedThrough);
                writer.Write(ProcessedThrough.Milliseconds);
                writer.Write(ProcessedThrough.SubMillisecond);
                writer.Write(ClosedThrough);
                if (SegmentRoot != null)
                {
                    writer.Write(SegmentRoot.Sequence);
                    writer.Write(SegmentRoot.Accepted);
                    writer.Write(SegmentRoot.Processed.Milliseconds);
                    writer.Write(SegmentRoot.Processed.SubMillisecond);
                    writer.Write(SegmentRoot.Wall.Seconds);
                    writer.Write(SegmentRoot.Wall.Fraction100ns);
                }
                writer.Write(Inputs.Count);
                foreach (var input in Inputs)
                {
                    writer.Write((byte)input.Kind);
                    writer.Write(input.At.Milliseconds);
                    writer.Write(input.Predecessor);
                    if (input.IsObservation)
                    {
                        writer.Write(input.AcceptedThrough);
                        writer.Write(input.WallEndpoint.Seconds);
                        writer.Write(input.WallEndpoint.Fraction100ns);
                    }
                    else if (input.Kind == InputKind.StarterDraft || input.Kind == InputKind.RoomContentDraft ||
                        input.Kind == InputKind.FloorLayoutDraft) writer.Write(input.Draft);
                    else if (input.Kind == InputKind.ManualAdmission) writer.Write(input.Sequence);
                }
            });
            if (bytes.Length > limits.MaximumInputBytes) throw new InvalidDataException(Invalid);
            return bytes;
        }

        internal static bool TryDecode(byte[] bytes, SpatialSerializedInputLimits limits, out FineForegroundReference reference)
        {
            reference = null;
            if (!limits.IsValid || bytes == null || bytes.Length > limits.MaximumInputBytes) return false;
            try
            {
                using var reader = new BinaryReader(new MemoryStream(bytes, writable: false), new UTF8Encoding(false, true));
                if (reader.ReadString() != FineSuccessorRegistry.ForegroundReference) return false;
                int version = reader.ReadInt32();
                if ((version != FineSuccessorRegistry.EnvelopeVersion && version != SegmentVersion) ||
                    reader.ReadString() != FineSuccessorRegistry.Scheduler ||
                    reader.ReadString() != FineSuccessorRegistry.Executable) return false;
                string root = reader.ReadString(), context = reader.ReadString(), confirmed = reader.ReadString();
                long a = reader.ReadInt64();
                var p = new FineOuterTime(reader.ReadInt64(), reader.ReadInt32());
                long c = reader.ReadInt64();
                var segmentRoot = version == SegmentVersion
                    ? new RootBoundary(reader.ReadInt64(), reader.ReadInt64(), new FineOuterTime(reader.ReadInt64(), reader.ReadInt32()),
                        new UnixTimePoint(reader.ReadInt64(), reader.ReadInt32()))
                    : null;
                int count = reader.ReadInt32();
                const int minimumInputBytes = 78; // Kind, timestamp, framed digest and sequence.
                if (count < 0 || count > limits.MaximumCollectionRecords ||
                    count > (reader.BaseStream.Length - reader.BaseStream.Position) / minimumInputBytes) return false;
                var inputs = new RecordedInput[count];
                for (int index = 0; index < inputs.Length; index++)
                {
                    var kind = (InputKind)reader.ReadByte();
                    var at = new FineOuterTime(reader.ReadInt64(), 0);
                    string predecessor = reader.ReadString();
                    switch (kind)
                    {
                        case InputKind.Observe:
                        case InputKind.ObserveWithSchedule:
                            long horizon = reader.ReadInt64();
                            inputs[index] = RecordedInput.Observe(at, predecessor, horizon,
                                new UnixTimePoint(reader.ReadInt64(), reader.ReadInt32()), kind == InputKind.ObserveWithSchedule);
                            break;
                        case InputKind.ManualAdmission:
                            inputs[index] = RecordedInput.Admit(at, predecessor, reader.ReadInt32());
                            break;
                        case InputKind.FloorShell:
                            inputs[index] = RecordedInput.BuildFloorShell(at, predecessor);
                            break;
                        case InputKind.FloorLayoutDraft:
                            inputs[index] = RecordedInput.BuildFloorLayout(at, predecessor, reader.ReadString());
                            break;
                        case InputKind.FloorActivation:
                            inputs[index] = RecordedInput.ActivateFloor(at, predecessor);
                            break;
                        case InputKind.StarterDraft:
                            inputs[index] = RecordedInput.BuildStarter(at, predecessor, reader.ReadString());
                            break;
                        case InputKind.RoomContentDraft:
                            inputs[index] = RecordedInput.EditRoom(at, predecessor, reader.ReadString());
                            break;
                        default: return false;
                    }
                }
                var parsed = Create(root, context, confirmed, a, p, c, inputs, limits, segmentRoot);
                if (reader.BaseStream.Position != reader.BaseStream.Length || !bytes.AsSpan().SequenceEqual(parsed.Encode(limits)))
                    return false;
                reference = parsed;
                return true;
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is ArgumentException || error is OverflowException ||
                error is FormatException) { return false; }
        }
    }
}
