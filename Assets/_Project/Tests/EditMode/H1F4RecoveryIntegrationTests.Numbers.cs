#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Decimal numbers in saves: the own form in native saves (owner decision 2026-12-25).
    public partial class H1F4RecoveryIntegrationTests
    {
        static IEnumerable<string> NumbersOf(ContractJsonNode node)
        {
            if (node.Kind == ContractJsonKind.Number) yield return node.Text;
            if (node.Items != null) foreach (var item in node.Items) foreach (string text in NumbersOf(item)) yield return text;
            if (node.Fields != null) foreach (var field in node.Fields) foreach (string text in NumbersOf(field.Value)) yield return text;
        }

        // Unity's number texts, for example 40.0 or 457.63424281433096, wherever a record keeps text.
        static readonly Regex DecimalText = new Regex("(?<=[:\\[,])-?[0-9]+(?:\\.[0-9]+)?(?:[eE][-+]?[0-9]+)?(?=[,\\]}])");

        // Everything that a native save puts on the disk after play: each decimal number in text has the own form. This fails
        // when a number reaches the save in any other way.
        [Test, Timeout(840000)]
        public void H1FineEveryDecimalNumberOfASaveHasTheOwnForm()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 57.63424281433095);
            int longNumbers = 0, numbers = 0;
            void Check(string text, string where)
            {
                foreach (Match match in DecimalText.Matches(text))
                {
                    numbers++;
                    if (match.Value.Length > 16 && match.Value.Contains('.')) longNumbers++;
                    if (!SaveNumber.IsCanonical(match.Value)) Assert.Fail(where + " " + match.Value + " in " +
                        text.Substring(Math.Max(0, match.Index - 60), Math.Min(120, text.Length - Math.Max(0, match.Index - 60))));
                }
            }
            for (int second = 0; second < 60; second++)
            {
                bench.Admit(); bench.Observe();
                if (second % 10 != 9) continue;
                byte[] document = bench.Live.Session.GetCurrentBytes();
                var issues = new SpatialIssueCollector(8);
                Assert.That(ContractJson.TryParse(document, bench.Context.Limits.Serialized, issues, out var root), Is.True);
                foreach (string number in NumbersOf(root)) Assert.That(SaveNumber.IsCanonical(number), Is.True, number);
                foreach (string file in Directory.GetFiles(System.IO.Path.GetDirectoryName(bench.Path), "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".session.lock", StringComparison.Ordinal)))
                    Check(Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(file)), System.IO.Path.GetFileName(file));
                Check(bench.PrimaryText(), "primary");
            }
            TestContext.WriteLine($"NUMBERS {numbers} LONG {longNumbers}");
            Assert.That(longNumbers, Is.GreaterThan(20), "Without long numbers this test proves nothing.");

            // The history and the mana store hold the exact numbers of the running dungeon.
            var runtime = OccupiedRootBench.RuntimeOf(bench.Coordinator());
            StringAssert.Contains("\"ManaReserve\":" + SaveNumber.Write(runtime.structureRuntime.ManaReserve), bench.PrimaryText());
            StringAssert.Contains("\"ManaAtStart\":" + SaveNumber.Write(runtime.runHistory.LatestOutcome.ManaAtStart), bench.PrimaryText());
        }

        // The same number in another form is refused, in the document and in what its owners read.
        [Test]
        public void H1FineANumberInAnotherFormIsRefused()
        {
            var exact = SpatialSerializedInputLimits.Unbounded(exactNumbers: true);
            var today = SpatialSerializedInputLimits.Unbounded(exactNumbers: false);
            ContractJsonNode Node(string text, SpatialSerializedInputLimits limits)
            {
                Assert.That(ContractJson.TryParse(ContractJson.Bytes(text), limits, new SpatialIssueCollector(8), out var node), Is.True);
                return node;
            }
            string print = new string('a', 64);
            string Knowledge(string number) => "{\"Records\":[{\"FloorInstanceId\":\"floor.1\",\"ApplicabilityFingerprint\":\"" + print +
                "\",\"RewardKnown\":true,\"PerceivedRewardScore\":" + number + ",\"DangerKnown\":true,\"PerceivedDangerScore\":0," +
                "\"ConfidenceKnown\":true,\"Confidence\":0.5,\"HasLastConfirmedRun\":false,\"LastConfirmedRunId\":null}]}";
            Assert.That(PhaseSixFloorKnowledge.TryRead(Node(Knowledge("457.63424281433095"), exact), out var read), Is.True);
            Assert.That(read.Records[0].PerceivedRewardScore, Is.EqualTo(457.63424281433095));
            foreach (string other in new[] { "457.63424281433096", "457.63424281433097", "457.634242814330950", "4.5763424281433095e2", "40.0", "1000000000000000" })
                Assert.That(PhaseSixFloorKnowledge.TryRead(Node(Knowledge(other), exact), out _), Is.False, other);
            Assert.That(PhaseSixFloorKnowledge.TryRead(Node(Knowledge(457.63424281433095.ToString("R", CultureInfo.InvariantCulture)), today), out _), Is.True);

            string text = "{\"a\":457.63424281433096,\"b\":[40.0,12,9223372036854775807]}";
            var writer = new ContractJsonWriter(exact);
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, Node(text, exact));
            Assert.That(Encoding.UTF8.GetString(writer.Finish()), Is.EqualTo("{\"a\":457.63424281433095,\"b\":[40,12,9223372036854775807]}"));
            writer = new ContractJsonWriter(today);
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, Node(text, today));
            Assert.That(Encoding.UTF8.GetString(writer.Finish()), Is.EqualTo(text), "The current game keeps the text of a number.");
        }
    }
}
#endif
