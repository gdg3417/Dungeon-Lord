using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Canonical binary codec fine.codec.v1 (root format revisions 2 and 3, section 4). Engine-independent:
    // BinaryWriter and BinaryReader primitives only (little-endian two's complement, IEEE-754 bit patterns,
    // strict UTF-8); no JsonUtility, no runtime reflection, no culture-sensitive formatting, no Unity API.
    //
    // Record frame: magic "DLFR", codec version u16, kind string, kind version u16, reference table
    // (i32 count, then references in payload order), payload length i32, payload. A reference is a kind
    // string, a kind version u16 and 32 raw SHA-256 bytes, written identically in the table and at its
    // field position; the reader refuses any difference. Strings always use the codec's own i32 byte-length
    // prefix (rule 4.2.7), never BinaryWriter.Write(string).
    internal static class FineCodec
    {
        internal const ushort CodecVersion = 1;
        internal const int DigestBytes = 32;
        internal static readonly byte[] Magic = { (byte)'D', (byte)'L', (byte)'F', (byte)'R' };

        // Stable reason codes (developer diagnostics surface as the root's fine.root.occupied_invalid).
        internal const string InvalidReason = "fine.codec.invalid";
        internal const string SharedReferenceReason = "fine.codec.shared_reference";
        internal const string NoncanonicalReason = "fine.codec.noncanonical";
        internal const string TypeMismatchReason = "fine.codec.type_mismatch";
        internal const string InvalidStringReason = "fine.codec.invalid_string";

        // Kind strings are format identifiers; their length is bounded so a frame header is bounded.
        internal const int MaximumKindBytes = 64;

        internal static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        internal static byte[] Sha256(byte[] bytes) => RunCheckpointCodec.Hash(bytes);

        internal static bool DigestEquals(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != DigestBytes || right.Length != DigestBytes) return false;
            int difference = 0;
            for (int i = 0; i < DigestBytes; i++) difference |= left[i] ^ right[i];
            return difference == 0;
        }

        internal static string Hex(byte[] digest)
        {
            var text = new StringBuilder(digest.Length * 2);
            foreach (byte value in digest) text.Append(value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            return text.ToString();
        }

        // Decimal flags: bits 0-15 and 24-30 clear, scale (bits 16-23) at most 28; bit 31 is the sign.
        internal static bool ValidDecimalFlags(int flags) =>
            (flags & 0x7F00FFFF) == 0 && ((flags >> 16) & 0xFF) <= 28;
    }

    // An IOException, so every existing fail-closed handler around root reading (which catches IOException)
    // refuses a codec failure the same way.
    internal sealed class FineCodecException : IOException
    {
        internal FineCodecException(string reason) : base(reason) { Reason = reason; }
        internal string Reason { get; }
    }

    internal sealed class FineRecordReference : IEquatable<FineRecordReference>
    {
        internal FineRecordReference(string kind, ushort kindVersion, byte[] digest)
        {
            if (string.IsNullOrEmpty(kind) || digest == null || digest.Length != FineCodec.DigestBytes)
                throw new FineCodecException(FineCodec.InvalidReason);
            Kind = kind; KindVersion = kindVersion; Digest = (byte[])digest.Clone();
        }

        internal string Kind { get; }
        internal ushort KindVersion { get; }
        internal byte[] Digest { get; }
        internal string Name => FineCodec.Hex(Digest);

        public bool Equals(FineRecordReference other) =>
            other != null && string.Equals(Kind, other.Kind, StringComparison.Ordinal) &&
            KindVersion == other.KindVersion && FineCodec.DigestEquals(Digest, other.Digest);
        public override bool Equals(object obj) => Equals(obj as FineRecordReference);
        public override int GetHashCode() => (Kind.GetHashCode() * 31 + KindVersion) * 31 + BitConverter.ToInt32(Digest, 0);
    }

    // Writes one payload; Frame() wraps it. Every write is explicit in type and width.
    internal sealed class FineCodecWriter
    {
        private readonly MemoryStream stream = new MemoryStream();
        private readonly BinaryWriter writer;
        private readonly List<FineRecordReference> references = new List<FineRecordReference>();

        internal FineCodecWriter() { writer = new BinaryWriter(stream, FineCodec.StrictUtf8, true); }

        internal IReadOnlyList<FineRecordReference> References => references;

        internal void Bool(bool value) => writer.Write((byte)(value ? 1 : 0));
        internal void U8(byte value) => writer.Write(value);
        internal void I8(sbyte value) => writer.Write(value);
        internal void I16(short value) => writer.Write(value);
        internal void U16(ushort value) => writer.Write(value);
        internal void I32(int value) => writer.Write(value);
        internal void U32(uint value) => writer.Write(value);
        internal void I64(long value) => writer.Write(value);
        internal void U64(ulong value) => writer.Write(value);
        internal void Char(char value) => writer.Write((ushort)value);
        // Raw IEEE-754 bits: -0.0, subnormals, infinities and every NaN payload are kept exactly. A domain
        // that forbids NaN or infinity refuses it in its own validation, not here.
        internal void Single(float value) => writer.Write(BitConverter.SingleToInt32Bits(value));
        internal void Double(double value) => writer.Write(BitConverter.DoubleToInt64Bits(value));

        internal void Decimal(decimal value)
        {
            int[] bits = decimal.GetBits(value);
            if (!FineCodec.ValidDecimalFlags(bits[3])) throw new FineCodecException(FineCodec.InvalidReason);
            for (int i = 0; i < 4; i++) writer.Write(bits[i]);
        }

        internal void Presence(bool present) => Bool(present);

        // Presence byte, then i32 byte length and strict UTF-8. A lone surrogate cannot be encoded as strict
        // UTF-8, so capture refuses it with a stable reason (rule 4.2.5) instead of writing a lossy string.
        internal void String(string value, int maximumBytes)
        {
            Presence(value != null);
            if (value == null) return;
            byte[] bytes;
            try { bytes = FineCodec.StrictUtf8.GetBytes(value); }
            catch (EncoderFallbackException) { throw new FineCodecException(FineCodec.InvalidStringReason); }
            if (bytes.Length > maximumBytes) throw new FineCodecException(FineCodec.InvalidReason);
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }

        // An opaque byte run (i32 length, then the bytes), bounded by its record's own byte limit. Used for
        // canonical JSON segments and for the nested canonical projections a root keeps as they are.
        internal void Bytes(byte[] value, int maximumBytes)
        {
            if (value == null || value.Length > maximumBytes) throw new FineCodecException(FineCodec.InvalidReason);
            writer.Write(value.Length);
            writer.Write(value);
        }

        // A collection count, bounded per field (rule 4.2.6).
        internal void Count(int count, int maximum)
        {
            if (count < 0 || count > maximum) throw new FineCodecException(FineCodec.InvalidReason);
            writer.Write(count);
        }

        // Plain enums: the value must be a defined member (table emitted by the generator, no reflection).
        internal void Enum(int value, int[] definedSorted)
        {
            if (Array.BinarySearch(definedSorted, value) < 0) throw new FineCodecException(FineCodec.InvalidReason);
            writer.Write(value);
        }

        // [Flags] enums: validated by mask (rule 4.2.4), so combined values are accepted.
        internal void Flags(int value, int definedMask)
        {
            if ((value & ~definedMask) != 0) throw new FineCodecException(FineCodec.InvalidReason);
            writer.Write(value);
        }

        internal void Reference(FineRecordReference reference)
        {
            if (reference == null) throw new FineCodecException(FineCodec.InvalidReason);
            WriteReference(writer, reference);
            references.Add(reference);
        }

        internal byte[] Payload()
        {
            writer.Flush();
            return stream.ToArray();
        }

        internal byte[] Frame(string kind, ushort kindVersion) => FineCodecFrame.Write(kind, kindVersion, references, Payload());

        internal static void WriteReference(BinaryWriter target, FineRecordReference reference)
        {
            WriteKind(target, reference.Kind);
            target.Write(reference.KindVersion);
            target.Write(reference.Digest);
        }

        internal static void WriteKind(BinaryWriter target, string kind)
        {
            byte[] bytes;
            try { bytes = FineCodec.StrictUtf8.GetBytes(kind ?? throw new FineCodecException(FineCodec.InvalidReason)); }
            catch (EncoderFallbackException) { throw new FineCodecException(FineCodec.InvalidStringReason); }
            if (bytes.Length == 0 || bytes.Length > FineCodec.MaximumKindBytes) throw new FineCodecException(FineCodec.InvalidReason);
            target.Write(bytes.Length);
            target.Write(bytes);
        }
    }

    internal sealed class FineCodecFrame
    {
        private FineCodecFrame(string kind, ushort kindVersion, FineRecordReference[] references, byte[] payload)
        { Kind = kind; KindVersion = kindVersion; References = references; Payload = payload; }

        internal string Kind { get; }
        internal ushort KindVersion { get; }
        internal FineRecordReference[] References { get; }
        internal byte[] Payload { get; }

        internal static byte[] Write(string kind, ushort kindVersion, IReadOnlyList<FineRecordReference> references, byte[] payload)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, FineCodec.StrictUtf8, true))
            {
                writer.Write(FineCodec.Magic);
                writer.Write(FineCodec.CodecVersion);
                FineCodecWriter.WriteKind(writer, kind);
                writer.Write(kindVersion);
                writer.Write(references.Count);
                foreach (var reference in references) FineCodecWriter.WriteReference(writer, reference);
                writer.Write(payload.Length);
                writer.Write(payload);
                writer.Flush();
                return stream.ToArray();
            }
        }

        // Strict header read: unknown magic, codec version, kind or kind version, a bad length or any trailing
        // byte refuses. The caller names the kind and version it expects; nothing is dispatched by guessing.
        internal static FineCodecFrame Read(byte[] bytes, string expectedKind, ushort expectedVersion, int maximumBytes,
            int maximumReferences)
        {
            if (bytes == null || bytes.Length > maximumBytes) throw new FineCodecException(FineCodec.InvalidReason);
            try
            {
                using (var stream = new MemoryStream(bytes, false))
                using (var reader = new BinaryReader(stream, FineCodec.StrictUtf8, true))
                {
                    byte[] magic = reader.ReadBytes(4);
                    if (magic.Length != 4 || magic[0] != FineCodec.Magic[0] || magic[1] != FineCodec.Magic[1] ||
                        magic[2] != FineCodec.Magic[2] || magic[3] != FineCodec.Magic[3]) throw new FineCodecException(FineCodec.InvalidReason);
                    if (reader.ReadUInt16() != FineCodec.CodecVersion) throw new FineCodecException(FineCodec.InvalidReason);
                    string kind = FineCodecReader.ReadKind(reader);
                    ushort version = reader.ReadUInt16();
                    if (!string.Equals(kind, expectedKind, StringComparison.Ordinal) || version != expectedVersion)
                        throw new FineCodecException(FineCodec.InvalidReason);
                    int count = reader.ReadInt32();
                    if (count < 0 || count > maximumReferences) throw new FineCodecException(FineCodec.InvalidReason);
                    var references = new FineRecordReference[count];
                    for (int i = 0; i < count; i++) references[i] = FineCodecReader.ReadReference(reader);
                    int length = reader.ReadInt32();
                    if (length < 0 || length != stream.Length - stream.Position) throw new FineCodecException(FineCodec.InvalidReason);
                    byte[] payload = reader.ReadBytes(length);
                    if (payload.Length != length) throw new FineCodecException(FineCodec.InvalidReason);
                    return new FineCodecFrame(kind, version, references, payload);
                }
            }
            catch (EndOfStreamException) { throw new FineCodecException(FineCodec.InvalidReason); }
        }

        // Reads only the header and the reference table (for GC, the closure and the offline verifier);
        // never used for validation outcomes.
        internal static FineRecordReference[] ReadReferences(byte[] bytes, int maximumBytes, int maximumReferences, out string kind,
            out ushort kindVersion)
        {
            if (bytes == null || bytes.Length > maximumBytes) throw new FineCodecException(FineCodec.InvalidReason);
            try
            {
                using (var stream = new MemoryStream(bytes, false))
                using (var reader = new BinaryReader(stream, FineCodec.StrictUtf8, true))
                {
                    byte[] magic = reader.ReadBytes(4);
                    if (magic.Length != 4 || magic[0] != FineCodec.Magic[0] || magic[1] != FineCodec.Magic[1] ||
                        magic[2] != FineCodec.Magic[2] || magic[3] != FineCodec.Magic[3]) throw new FineCodecException(FineCodec.InvalidReason);
                    if (reader.ReadUInt16() != FineCodec.CodecVersion) throw new FineCodecException(FineCodec.InvalidReason);
                    kind = FineCodecReader.ReadKind(reader);
                    kindVersion = reader.ReadUInt16();
                    int count = reader.ReadInt32();
                    if (count < 0 || count > maximumReferences) throw new FineCodecException(FineCodec.InvalidReason);
                    var references = new FineRecordReference[count];
                    for (int i = 0; i < count; i++) references[i] = FineCodecReader.ReadReference(reader);
                    return references;
                }
            }
            catch (EndOfStreamException) { throw new FineCodecException(FineCodec.InvalidReason); }
        }
    }

    // Reads one payload strictly. End() requires every byte consumed and every table reference met in order.
    internal sealed class FineCodecReader : IDisposable
    {
        private readonly MemoryStream stream;
        private readonly BinaryReader reader;
        private readonly FineRecordReference[] table;
        private int nextReference;

        internal FineCodecReader(FineCodecFrame frame)
        {
            stream = new MemoryStream(frame.Payload, false);
            reader = new BinaryReader(stream, FineCodec.StrictUtf8, true);
            table = frame.References;
        }

        // A bare in-process payload: no frame and no references.
        internal FineCodecReader(byte[] payload)
        {
            stream = new MemoryStream(payload ?? throw new FineCodecException(FineCodec.InvalidReason), false);
            reader = new BinaryReader(stream, FineCodec.StrictUtf8, true);
            table = Array.Empty<FineRecordReference>();
        }

        private long Remaining => stream.Length - stream.Position;

        private T Guard<T>(Func<T> read)
        {
            try { return read(); }
            catch (EndOfStreamException) { throw new FineCodecException(FineCodec.InvalidReason); }
        }

        internal bool Bool()
        {
            byte value = Guard(reader.ReadByte);
            if (value > 1) throw new FineCodecException(FineCodec.InvalidReason);
            return value == 1;
        }

        internal byte U8() => Guard(reader.ReadByte);
        internal sbyte I8() => Guard(reader.ReadSByte);
        internal short I16() => Guard(reader.ReadInt16);
        internal ushort U16() => Guard(reader.ReadUInt16);
        internal int I32() => Guard(reader.ReadInt32);
        internal uint U32() => Guard(reader.ReadUInt32);
        internal long I64() => Guard(reader.ReadInt64);
        internal ulong U64() => Guard(reader.ReadUInt64);
        internal char Char() => (char)Guard(reader.ReadUInt16);
        internal float Single() => BitConverter.Int32BitsToSingle(Guard(reader.ReadInt32));
        internal double Double() => BitConverter.Int64BitsToDouble(Guard(reader.ReadInt64));

        internal decimal Decimal()
        {
            var bits = new int[4];
            for (int i = 0; i < 4; i++) bits[i] = I32();
            if (!FineCodec.ValidDecimalFlags(bits[3])) throw new FineCodecException(FineCodec.InvalidReason);
            return new decimal(bits);
        }

        internal bool Presence() => Bool();

        internal string String(int maximumBytes)
        {
            if (!Presence()) return null;
            int length = I32();
            if (length < 0 || length > maximumBytes || length > Remaining) throw new FineCodecException(FineCodec.InvalidReason);
            byte[] bytes = Guard(() => reader.ReadBytes(length));
            if (bytes.Length != length) throw new FineCodecException(FineCodec.InvalidReason);
            try { return FineCodec.StrictUtf8.GetString(bytes); }
            catch (DecoderFallbackException) { throw new FineCodecException(FineCodec.InvalidStringReason); }
        }

        internal byte[] Bytes(int maximumBytes)
        {
            int length = I32();
            if (length < 0 || length > maximumBytes || length > Remaining) throw new FineCodecException(FineCodec.InvalidReason);
            byte[] bytes = Guard(() => reader.ReadBytes(length));
            if (bytes.Length != length) throw new FineCodecException(FineCodec.InvalidReason);
            return bytes;
        }

        // The count is checked against its bound and against the bytes left (each element takes at least
        // minimumElementBytes), so a hostile count cannot allocate before failing.
        internal int Count(int maximum, int minimumElementBytes = 1)
        {
            int count = I32();
            if (count < 0 || count > maximum || (long)count * Math.Max(1, minimumElementBytes) > Remaining)
                throw new FineCodecException(FineCodec.InvalidReason);
            return count;
        }

        internal int Enum(int[] definedSorted)
        {
            int value = I32();
            if (Array.BinarySearch(definedSorted, value) < 0) throw new FineCodecException(FineCodec.InvalidReason);
            return value;
        }

        internal int Flags(int definedMask)
        {
            int value = I32();
            if ((value & ~definedMask) != 0) throw new FineCodecException(FineCodec.InvalidReason);
            return value;
        }

        // Ordinal strictly ascending keys: also refuses duplicates.
        internal static void RequireAscending(string previous, string next)
        {
            if (next == null || previous != null && string.CompareOrdinal(previous, next) >= 0)
                throw new FineCodecException(FineCodec.NoncanonicalReason);
        }

        internal FineRecordReference Reference()
        {
            var reference = Guard(() => ReadReference(reader));
            if (nextReference >= table.Length || !reference.Equals(table[nextReference]))
                throw new FineCodecException(FineCodec.InvalidReason);
            nextReference++;
            return reference;
        }

        internal void End()
        {
            if (Remaining != 0 || nextReference != table.Length) throw new FineCodecException(FineCodec.InvalidReason);
        }

        public void Dispose() { reader.Dispose(); stream.Dispose(); }

        internal static string ReadKind(BinaryReader source)
        {
            int length = source.ReadInt32();
            if (length <= 0 || length > FineCodec.MaximumKindBytes) throw new FineCodecException(FineCodec.InvalidReason);
            byte[] bytes = source.ReadBytes(length);
            if (bytes.Length != length) throw new FineCodecException(FineCodec.InvalidReason);
            try { return FineCodec.StrictUtf8.GetString(bytes); }
            catch (DecoderFallbackException) { throw new FineCodecException(FineCodec.InvalidStringReason); }
        }

        internal static FineRecordReference ReadReference(BinaryReader source)
        {
            string kind = ReadKind(source);
            ushort version = source.ReadUInt16();
            byte[] digest = source.ReadBytes(FineCodec.DigestBytes);
            if (digest.Length != FineCodec.DigestBytes) throw new FineCodecException(FineCodec.InvalidReason);
            return new FineRecordReference(kind, version, digest);
        }
    }
}
