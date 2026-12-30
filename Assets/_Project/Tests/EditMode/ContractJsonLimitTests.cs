#if UNITY_EDITOR
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Review 5 of PR 292, D1d: the text reader of every save refuses broken characters, and stops exactly at its limits.
    public class ContractJsonLimitTests
    {
        const int Plenty = 1 << 24;

        static SpatialSerializedInputLimits Limits(int bytes = Plenty, int nodes = Plenty, int records = Plenty, int characters = Plenty) =>
            new SpatialSerializedInputLimits(bytes, nodes, records, characters, 64);

        static SpatialContractIssue? Read(byte[] bytes, SpatialSerializedInputLimits limits)
        {
            var issues = new SpatialIssueCollector(64);
            bool read = ContractJson.TryParse(bytes, limits, issues, out var node);
            var found = issues.ToArray();
            Assert.That(read, Is.EqualTo(found.Length == 0));
            Assert.That(node != null, Is.EqualTo(read));
            return read ? (SpatialContractIssue?)null : found.Single();
        }

        static SpatialContractIssue? Read(string text, SpatialSerializedInputLimits? limits = null) =>
            Read(Encoding.UTF8.GetBytes(text), limits ?? Limits());

        [Test]
        public void EveryLimitIsExact()
        {
            // 6 values, 3 of them in lists, and 5 characters in names and texts: the last sign counts as two.
            const string text = "{\"a\":[\"\u00e9\ud83d\ude00\",1,{\"b\":null}]}";
            int bytes = Encoding.UTF8.GetByteCount(text);
            Assert.That(Read(text, Limits(bytes, 6, 3, 5)), Is.Null);
            Assert.That(Read(text, Limits(bytes: bytes - 1)), Is.EqualTo(SpatialContractIssue.InputByteLimitExceeded));
            Assert.That(Read(text, Limits(nodes: 5)), Is.EqualTo(SpatialContractIssue.WorkloadExceeded));
            Assert.That(Read(text, Limits(records: 2)), Is.EqualTo(SpatialContractIssue.WorkloadExceeded));
            Assert.That(Read(text, Limits(characters: 4)), Is.EqualTo(SpatialContractIssue.WorkloadExceeded));
        }

        // The number of values also limits the depth. A very deep text is refused and never ends the game.
        [TestCase("[", "]")]
        [TestCase("{\"a\":", "}")]
        public void NestingEndsAtTheLimitOfValues(string open, string close)
        {
            string Deep(int depth) => string.Concat(Enumerable.Repeat(open, depth - 1)) + "[]" + string.Concat(Enumerable.Repeat(close, depth - 1));
            Assert.That(Read(Deep(1000), Limits(nodes: 1000)), Is.Null);
            Assert.That(Read(Deep(1001), Limits(nodes: 1000)), Is.EqualTo(SpatialContractIssue.WorkloadExceeded));
            Assert.That(Read(Deep(200000), Limits(nodes: 1000)), Is.EqualTo(SpatialContractIssue.WorkloadExceeded));
            Assert.That(Read(Deep(200000)), Is.Null, "Depth alone never overflows anything.");
        }

        [TestCase(new byte[] { 0xff })]
        [TestCase(new byte[] { 0xc3, 0x28 })]
        [TestCase(new byte[] { 0xc0, 0x80 })]
        [TestCase(new byte[] { 0xe2, 0x82 })]
        [TestCase(new byte[] { 0xed, 0xa0, 0x80 })]
        public void BrokenBytesAreRefused(byte[] broken)
        {
            byte[] quote = { (byte)'"' };
            Assert.That(Read(quote.Concat(broken).Concat(quote).ToArray(), Limits()), Is.EqualTo(SpatialContractIssue.InvalidUtf8));
        }

        [Test]
        public void BrokenCharactersAreRefused()
        {
            Assert.That(Read("\"\\ud83d\\ude00\""), Is.Null);
            foreach (string broken in new[] { "\\ud83d", "\\ude00", "\\ud83dx", "\\ud83d\\u0041", "\\u12g4", "\\u12", "\\x41", "\n", "\u0001" })
                Assert.That(Read("\"" + broken + "\""), Is.EqualTo(SpatialContractIssue.MalformedJson), broken);
            Assert.That(Read(new byte[] { 0xef, 0xbb, 0xbf, (byte)'1' }, Limits()), Is.EqualTo(SpatialContractIssue.BomPresent));
        }
    }
}
#endif
