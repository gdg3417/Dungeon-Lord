#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Root format revision 3, implementation step 2: the fine.codec.v1 frame and primitives, and the
    // fine.store.v1 limits file. The golden frames were computed by an independent Python implementation
    // of the format (struct and hashlib only), so the bytes are fixed outside this codebase.
    public sealed class FineCodecTests
    {
        const string GoldenHex =
            "444c465201001000000066696e652e746573742e676f6c64656e0100010000001300000066696e652e7265636f72642e68" +
            "6973746f72790100ca978112ca1bbdcafac231b39a23dc4da786eff8147c4e72b9807785afee48bbaa00000001feffffff08" +
            "07060504030201efbe0000008001000000000000000000008001000000000000000a00000000000000000000000000010064" +
            "0000000000000000000000000002000001000000000102000000c3a90104000000f09f98800300000005000000020000000700" +
            "0000090000001300000066696e652e7265636f72642e686973746f72790100ca978112ca1bbdcafac231b39a23dc4da786ef" +
            "f8147c4e72b9807785afee48bb";
        const string GoldenSha256 = "0f852771ccc1d6b90e876ba212b8d84b600fb50b234eb3a842afb08ce4436f6f";
        const string EmptyHex = "444c465201000f00000066696e652e746573742e656d70747907000000000000000000";
        static readonly int[] Defined = { 1, 3, 5 };

        static byte[] Bytes(string hex) => Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
        static string Hex(byte[] bytes) => string.Concat(bytes.Select(b => b.ToString("x2")));
        static FineRecordReference RefA => new FineRecordReference("fine.record.history", 1, FineCodec.Sha256(Encoding.ASCII.GetBytes("a")));

        static byte[] Golden()
        {
            var w = new FineCodecWriter();
            w.Bool(true); w.I32(-2); w.I64(0x0102030405060708); w.U16(0xBEEF);
            w.Single(-0.0f); w.Single(BitConverter.Int32BitsToSingle(1));
            w.Double(-0.0); w.Double(BitConverter.Int64BitsToDouble(1));
            w.Decimal(1.0m); w.Decimal(1.00m);
            w.String(null, 64); w.String("", 64); w.String("\u00e9", 64); w.String("\U0001F600", 64);
            w.Enum(3, Defined); w.Flags(5, 7); w.Count(2, 4); w.I32(7); w.I32(9);
            w.Reference(RefA);
            return w.Frame("fine.test.golden", 1);
        }

        static FineCodecReader Open(byte[] frame) =>
            new FineCodecReader(FineCodecFrame.Read(frame, "fine.test.golden", 1, 4096, 8));

        static void ReadGolden(FineCodecReader r)
        {
            Assert.That(r.Bool(), Is.True); Assert.That(r.I32(), Is.EqualTo(-2)); Assert.That(r.I64(), Is.EqualTo(0x0102030405060708));
            Assert.That(r.U16(), Is.EqualTo(0xBEEF));
            Assert.That(BitConverter.SingleToInt32Bits(r.Single()), Is.EqualTo(unchecked((int)0x80000000)));
            Assert.That(BitConverter.SingleToInt32Bits(r.Single()), Is.EqualTo(1));
            Assert.That(BitConverter.DoubleToInt64Bits(r.Double()), Is.EqualTo(unchecked((long)0x8000000000000000)));
            Assert.That(BitConverter.DoubleToInt64Bits(r.Double()), Is.EqualTo(1L));
            Assert.That(decimal.GetBits(r.Decimal()), Is.EqualTo(decimal.GetBits(1.0m)));
            Assert.That(decimal.GetBits(r.Decimal()), Is.EqualTo(decimal.GetBits(1.00m)));
            Assert.That(r.String(64), Is.Null); Assert.That(r.String(64), Is.EqualTo(""));
            Assert.That(r.String(64), Is.EqualTo("\u00e9")); Assert.That(r.String(64), Is.EqualTo("\U0001F600"));
            Assert.That(r.Enum(Defined), Is.EqualTo(3)); Assert.That(r.Flags(7), Is.EqualTo(5));
            Assert.That(r.Count(4, 4), Is.EqualTo(2)); Assert.That(r.I32(), Is.EqualTo(7)); Assert.That(r.I32(), Is.EqualTo(9));
            Assert.That(r.Reference(), Is.EqualTo(RefA));
            r.End();
        }

        static void Refused(Action action, string reason = FineCodec.InvalidReason)
        {
            var error = Assert.Throws<FineCodecException>(() => action());
            Assert.That(error.Reason, Is.EqualTo(reason));
        }

        [Test]
        public void GoldenFrameMatchesTheIndependentEncodingAndRoundTrips()
        {
            byte[] frame = Golden();
            Assert.That(Hex(frame), Is.EqualTo(GoldenHex));
            Assert.That(Hex(FineCodec.Sha256(frame)), Is.EqualTo(GoldenSha256));
            using (var r = Open(frame)) ReadGolden(r);
            Assert.That(Hex(new FineCodecWriter().Frame("fine.test.empty", 7)), Is.EqualTo(EmptyHex));
            var refs = FineCodecFrame.ReadReferences(frame, 4096, 8, out string kind, out ushort version);
            Assert.That(kind, Is.EqualTo("fine.test.golden")); Assert.That(version, Is.EqualTo(1));
            Assert.That(refs, Is.EqualTo(new[] { RefA }));
        }

        [Test]
        public void StringsUseTheCodecsOwnFourBytePrefixIncludingTheKind()
        {
            // BinaryWriter.Write(string) would write one 7-bit length byte (0x10) for the 16-byte kind.
            byte[] frame = Golden();
            Assert.That(BitConverter.ToInt32(frame, 6), Is.EqualTo(16));
            Assert.That(Encoding.ASCII.GetString(frame, 10, 16), Is.EqualTo("fine.test.golden"));
        }

        [Test]
        public void EveryTruncationAndAnyTrailingByteIsRefused()
        {
            byte[] frame = Golden();
            for (int length = 0; length < frame.Length; length++)
            {
                var cut = frame.Take(length).ToArray();
                Assert.Throws<FineCodecException>(() => { using (var r = Open(cut)) ReadGolden(r); }, "length " + length);
            }
            // A trailing byte after the payload, and a trailing byte inside the payload (length adjusted).
            Refused(() => Open(frame.Concat(new byte[] { 0 }).ToArray()));
            var w = new FineCodecWriter(); w.I32(1); w.U8(0);
            var extra = w.Frame("fine.test.golden", 1);
            Refused(() => { using (var r = new FineCodecReader(FineCodecFrame.Read(extra, "fine.test.golden", 1, 4096, 8))) { r.I32(); r.End(); } });
        }

        [Test]
        public void HeaderMismatchesAreRefused()
        {
            byte[] frame = Golden();
            byte[] magic = (byte[])frame.Clone(); magic[0] = (byte)'X';
            Refused(() => Open(magic));
            byte[] codec = (byte[])frame.Clone(); codec[4] = 2;
            Refused(() => Open(codec));
            Refused(() => FineCodecFrame.Read(frame, "fine.test.other", 1, 4096, 8));
            Refused(() => FineCodecFrame.Read(frame, "fine.test.golden", 2, 4096, 8));
            Refused(() => FineCodecFrame.Read(frame, "fine.test.golden", 1, frame.Length - 1, 8));
            Refused(() => FineCodecFrame.Read(frame, "fine.test.golden", 1, 4096, 0));
        }

        [Test]
        public void TheReferenceTableMustEqualThePayloadReferences()
        {
            var other = new FineRecordReference("fine.record.history", 1, FineCodec.Sha256(Encoding.ASCII.GetBytes("b")));
            var w = new FineCodecWriter(); w.Reference(RefA);
            byte[] payload = w.Payload();
            // Table names a different reference than the payload.
            Refused(() => Read(FineCodecFrame.Write("fine.test.golden", 1, new[] { other }, payload), r => r.Reference()));
            // Table has an extra reference the payload never meets.
            Refused(() => Read(FineCodecFrame.Write("fine.test.golden", 1, new[] { RefA, other }, payload), r => r.Reference()));
            // Table is empty while the payload holds one.
            Refused(() => Read(FineCodecFrame.Write("fine.test.golden", 1, new FineRecordReference[0], payload), r => r.Reference()));
            Assert.DoesNotThrow(() => Read(FineCodecFrame.Write("fine.test.golden", 1, new[] { RefA }, payload), r => r.Reference()));
        }

        static void Read(byte[] frame, Action<FineCodecReader> body)
        {
            using (var r = new FineCodecReader(FineCodecFrame.Read(frame, "fine.test.golden", 1, 4096, 8))) { body(r); r.End(); }
        }

        static byte[] Raw(Action<BinaryWriter> body)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                body(writer); writer.Flush();
                return FineCodecFrame.Write("fine.test.golden", 1, new FineRecordReference[0], stream.ToArray());
            }
        }

        [Test]
        public void PrimitiveDomainsAreStrict()
        {
            Refused(() => Read(Raw(b => b.Write((byte)2)), r => r.Bool()));
            Refused(() => Read(Raw(b => { b.Write((byte)1); b.Write(2); b.Write((byte)0xC3); b.Write((byte)0x28); }), r => r.String(64)),
                FineCodec.InvalidStringReason);
            Refused(() => Read(Raw(b => { b.Write((byte)1); b.Write(-1); }), r => r.String(64)));
            Refused(() => Read(Raw(b => { b.Write((byte)1); b.Write(65); }), r => r.String(64)));
            Refused(() => Read(Raw(b => b.Write(4)), r => r.Enum(Defined)));
            Refused(() => Read(Raw(b => b.Write(8)), r => r.Flags(7)));
            Assert.DoesNotThrow(() => Read(Raw(b => b.Write(6)), r => r.Flags(7)));
            Refused(() => Read(Raw(b => { b.Write(1); b.Write(0); b.Write(0); b.Write(29 << 16); }), r => r.Decimal()));
            Refused(() => Read(Raw(b => { b.Write(1); b.Write(0); b.Write(0); b.Write(1); }), r => r.Decimal()));
            Refused(() => Read(Raw(b => b.Write(5)), r => r.Count(4)));
            Refused(() => Read(Raw(b => b.Write(-1)), r => r.Count(4)));
            // A count within its bound but larger than the bytes left fails before any allocation.
            Refused(() => Read(Raw(b => { b.Write(3); b.Write(0); }), r => r.Count(100, 4)));
        }

        [Test]
        public void CaptureRefusesValuesTheCodecCannotCarryExactly()
        {
            Refused(() => new FineCodecWriter().String("a\uD800b", 64), FineCodec.InvalidStringReason);
            Refused(() => new FineCodecWriter().String("\uDC00", 64), FineCodec.InvalidStringReason);
            Refused(() => new FineCodecWriter().String(new string('x', 65), 64));
            Refused(() => new FineCodecWriter().Enum(2, Defined));
            Refused(() => new FineCodecWriter().Flags(9, 7));
            Refused(() => new FineCodecWriter().Count(5, 4));
            Refused(() => new FineCodecWriter().Reference(null));
            Refused(() => new FineCodecWriter().Frame(new string('k', FineCodec.MaximumKindBytes + 1), 1));
        }

        [Test]
        public void KeysMustBeOrdinalStrictlyAscending()
        {
            Assert.DoesNotThrow(() => FineCodecReader.RequireAscending(null, "a"));
            Assert.DoesNotThrow(() => FineCodecReader.RequireAscending("B", "a")); // ordinal: 'B' < 'a'
            Refused(() => FineCodecReader.RequireAscending("a", "a"), FineCodec.NoncanonicalReason);
            Refused(() => FineCodecReader.RequireAscending("b", "a"), FineCodec.NoncanonicalReason);
            Refused(() => FineCodecReader.RequireAscending("a", null), FineCodec.NoncanonicalReason);
        }

        [Test]
        public void ProductionStoreLimitsLoadWithTheApprovedValues()
        {
            var result = FineStoreLimitsLoader.Load(File.ReadAllBytes(FineStoreLimitsLoader.ProductionPath));
            Assert.That(result.IsSuccess, Is.True, result.Reason);
            var l = result.Limits;
            const int K = 1024;
            Assert.That(new[] { l.TemplateBytes, l.PrimaryBytes, l.PrimaryFloorBytes, l.PrimaryHistoryBytes, l.RuntimeBytes,
                l.RuntimeFloorBytes, l.HistoryBytes, l.FloorPageBytes, l.ExpeditionBytes, l.ApparatusBytes, l.ContinuityBytes, l.ManifestBytes },
                Is.EqualTo(new[] { 16 * K, 192 * K, 128 * K, 40 * K, 80 * K, 32 * K, 40 * K, 24 * K, 136 * K, 64 * K, 128 * K, 8 * K }));
            Assert.That(new[] { l.HistoryReferences, l.ExpeditionReferences, l.FloorPageReferences, l.FloorPageEntries, l.ListEntries },
                Is.EqualTo(new[] { 100, 32, 8, 64, 256 }));
            Assert.That(new[] { l.ClosureBytes, l.StoreFiles, l.QuarantineFiles }, Is.EqualTo(new[] { 4 * K * K, 512, 16 }));
        }

        [Test]
        public void StoreLimitsRefuseDeviations()
        {
            string json = File.ReadAllText(FineStoreLimitsLoader.ProductionPath);
            Assert.That(FineStoreLimitsLoader.Load((byte[])null).Reason, Is.EqualTo(FineStoreLimitsLoader.MissingReason));
            Assert.That(FineStoreLimitsLoader.Load(json.TrimEnd('\n')).Reason, Is.EqualTo(FineStoreLimitsLoader.InvalidReason));
            Assert.That(FineStoreLimitsLoader.Load(json + "\n").Reason, Is.EqualTo(FineStoreLimitsLoader.InvalidReason));
            Assert.That(FineStoreLimitsLoader.Load(json.Replace("\n", "\r\n")).Reason, Is.EqualTo(FineStoreLimitsLoader.InvalidReason));
            Assert.That(FineStoreLimitsLoader.Load(json.Replace("\"SchemaVersion\":1", "\"SchemaVersion\":2")).Reason,
                Is.EqualTo(FineStoreLimitsLoader.VersionMismatchReason));
            Assert.That(FineStoreLimitsLoader.Load(json.Replace("\"MaximumFloorPageEntries\":64", "\"MaximumFloorPageEntries\":32")).Reason,
                Is.EqualTo(FineStoreLimitsLoader.InvalidReason));
            Assert.That(FineStoreLimitsLoader.Load(json.Replace("\"MaximumTemplateBytes\":16384", "\"MaximumTemplateBytes\":0")).Reason,
                Is.EqualTo(FineStoreLimitsLoader.InvalidReason));
            Assert.That(FineStoreLimitsLoader.Load(json.Replace("\"MaximumClosureBytes\":4194304", "\"MaximumClosureBytes\":65536")).Reason,
                Is.EqualTo(FineStoreLimitsLoader.InvalidReason));
            Assert.That(FineStoreLimitsLoader.Load(json.Replace("\"MaximumQuarantineFiles\":16", "\"MaximumQuarantineFiles\":512")).Reason,
                Is.EqualTo(FineStoreLimitsLoader.InvalidReason));
            Assert.That(FineStoreLimitsLoader.Load(json.Replace("{\"Schema\":", "{\"Extra\":1,\"Schema\":")).Reason,
                Is.EqualTo(FineStoreLimitsLoader.InvalidReason));
        }
    }
}
#endif
