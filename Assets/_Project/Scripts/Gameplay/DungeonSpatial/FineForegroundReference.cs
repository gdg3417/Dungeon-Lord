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

        // The root is a separate canonical record. The digest is an identity
        // binding for a validated root supplied by the complete-save authority.
        // No root or successor payload is embedded recursively in this value.
        internal string RootIdentity { get; }
        internal string RecoveryContext { get; }
        internal string ConfirmedIdentity { get; }
        internal long AcceptedThrough { get; }
        internal FineOuterTime ProcessedThrough { get; }
        internal long ClosedThrough { get; }
        internal RootBoundary SegmentRoot { get; }
        // The rules that wrote it. They are always the present ones, except for recognising a whole save of other rules.
        private readonly string scheduler, executable;
        internal bool IsOfRules(string scheduler, string executable) => this.scheduler == scheduler && this.executable == executable;

        private FineForegroundReference(string root, string context, string confirmed,
            long accepted, FineOuterTime processed, long closed, RootBoundary segmentRoot, string scheduler, string executable)
        {
            this.scheduler = scheduler;
            this.executable = executable;
            RootIdentity = root;
            RecoveryContext = context;
            ConfirmedIdentity = confirmed;
            AcceptedThrough = accepted;
            ProcessedThrough = processed;
            ClosedThrough = closed;
            SegmentRoot = segmentRoot;
        }

        // A reference without a boundary belongs to a new save. Any other is exactly the reference of its root: no time or
        // input may follow the root.
        internal static FineForegroundReference Create(string root, string context, string confirmed,
            long accepted, FineOuterTime processed, long closed, SpatialSerializedInputLimits limits, RootBoundary segmentRoot = null) =>
            Create(root, context, confirmed, accepted, processed, closed, limits, segmentRoot, FineSuccessorRegistry.Scheduler, FineSuccessorRegistry.Executable);

        private static FineForegroundReference Create(string root, string context, string confirmed, long accepted, FineOuterTime processed,
            long closed, SpatialSerializedInputLimits limits, RootBoundary segmentRoot, string scheduler, string executable)
        {
            if (!limits.IsValid || !Digest(root) || !Digest(context) || !Digest(confirmed) ||
                accepted < 0 || !processed.IsInitialized || closed != processed.Milliseconds ||
                processed.CompareTo(new FineOuterTime(accepted, 0)) > 0 ||
                segmentRoot != null && (accepted != segmentRoot.Accepted || !processed.Equals(segmentRoot.Processed)))
                throw new InvalidDataException(Invalid);
            return new FineForegroundReference(root, context, confirmed, accepted, processed, closed, segmentRoot, scheduler, executable);
        }

        private const string Invalid = "fine.foreground.reference_invalid";

        private static bool Digest(string value) => value?.Length == 64 &&
            value.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');

        internal byte[] Encode(SpatialSerializedInputLimits limits)
        {
            if (!limits.IsValid) throw new InvalidDataException(Invalid);
            var bytes = RunCheckpointCodec.Bytes(writer =>
            {
                writer.Write(FineSuccessorRegistry.ForegroundReference);
                writer.Write(SegmentRoot == null ? FineSuccessorRegistry.EnvelopeVersion : SegmentVersion);
                writer.Write(scheduler);
                writer.Write(executable);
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
                writer.Write(0); // The count of inputs recorded after the root. The format keeps the field; it is always zero.
            });
            if (bytes.Length > limits.MaximumInputBytes) throw new InvalidDataException(Invalid);
            return bytes;
        }

        /// <summary>`anyRules` also accepts the reference of a save that other rules wrote, only to recognise that save.</summary>
        internal static bool TryDecode(byte[] bytes, SpatialSerializedInputLimits limits, out FineForegroundReference reference, bool anyRules = false)
        {
            reference = null;
            if (!limits.IsValid || bytes == null || bytes.Length > limits.MaximumInputBytes) return false;
            try
            {
                using var reader = new BinaryReader(new MemoryStream(bytes, writable: false), new UTF8Encoding(false, true));
                if (reader.ReadString() != FineSuccessorRegistry.ForegroundReference) return false;
                int version = reader.ReadInt32();
                if (version != FineSuccessorRegistry.EnvelopeVersion && version != SegmentVersion) return false;
                string scheduler = reader.ReadString(), executable = reader.ReadString();
                if (!anyRules && (scheduler != FineSuccessorRegistry.Scheduler || executable != FineSuccessorRegistry.Executable)) return false;
                string root = reader.ReadString(), context = reader.ReadString(), confirmed = reader.ReadString();
                long a = reader.ReadInt64();
                var p = new FineOuterTime(reader.ReadInt64(), reader.ReadInt32());
                long c = reader.ReadInt64();
                var segmentRoot = version == SegmentVersion
                    ? new RootBoundary(reader.ReadInt64(), reader.ReadInt64(), new FineOuterTime(reader.ReadInt64(), reader.ReadInt32()),
                        new UnixTimePoint(reader.ReadInt64(), reader.ReadInt32()))
                    : null;
                if (reader.ReadInt32() != 0) return false;
                var parsed = Create(root, context, confirmed, a, p, c, limits, segmentRoot, scheduler, executable);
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
