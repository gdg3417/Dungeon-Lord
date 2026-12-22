#if UNITY_EDITOR
using System;
using System.Diagnostics;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public partial class H1F4RecoveryIntegrationTests
    {
        // Native retention (2026-12-16). Eight rounds of continuous overlapping expeditions on the
        // production limits, with a root after each round. Every root must publish, and after every
        // root the rooted branch must hold exactly the coordinator of a no-root twin driven through the
        // same wall time (bit-identical continuation over hundreds of cuts). It also records where the
        // bytes go and what each publication writes, for the retention threshold.
        [Test, Category("RetentionMeasurement"), Category(TestTiers.Soak), Timeout(3600000)]
        public void H1FineOccupiedRootGrowthPublishesEveryRootAndContinuesExactly()
        {
            TestTiers.RequireEditModeRunner();
            var bench = OccupiedRootBench.Build();
            var twin = bench.Twin();
            const int rounds = 8, perRound = 40;
            TestContext.WriteLine("BASE " + bench.Breakdown());
            for (int round = 1; round <= rounds; round++)
            {
                var watch = Stopwatch.StartNew();
                long largest = 0, total = 0;
                for (int step = 0; step < perRound; step++)
                {
                    bool admitted = bench.Admit();
                    Assert.That(twin.Admit(), Is.EqualTo(admitted), "Admission decisions agree");
                    bench.Observe(1);
                    twin.Observe(1);
                    long written = bench.Live.Session.GetCurrentBytes().Length;
                    largest = Math.Max(largest, written);
                    total += written;
                }
                TestContext.WriteLine($"ROUND {round} {perRound} observations: {watch.Elapsed.TotalMilliseconds / perRound:F1} ms each (both branches); " +
                    $"rooted save written per publication max={largest} mean={total / perRound}; before root {bench.Breakdown()}");
                bench.AssertSameExecution(twin);
                OccupiedRootBench.TransitionReport report;
                try { report = bench.Transition(); }
                catch (Exception)
                {
                    TestContext.WriteLine($"PROOF {round} {bench.ExplainProof()}");
                    throw;
                }
                TestContext.WriteLine($"ROOT {round} validation={report.ValidationMs:F0} ms/{report.Grants} grants publish={report.PublishMs:F0} ms " +
                    $"bytes {report.BeforeBytes}->{report.AfterBytes} inputs {report.BeforeInputs}->{bench.Reference.Inputs.Count}; after {bench.Breakdown()}");
                TestContext.WriteLine($"STORE {round} written={report.NewRecords}/{report.NewRecordBytes}B {report.Store}");
                TestContext.WriteLine($"ENVELOPE {round} {bench.EnvelopeBreakdown(bench.Restored())}");
                TestContext.WriteLine($"TERMS {round} {bench.Terms()}");
                bench.AssertSameExecution(twin);
            }
            Assert.That(bench.Roots, Is.EqualTo(rounds));
            Assert.That(bench.ProvenanceExchanged, Is.GreaterThan(0), "Manual admissions after a root were compared");
            var reopened = bench.ColdOpen(out double coldMs, out int coldGrants);
            CollectionAssert.AreEqual(bench.Live.Session.GetCurrentBytes(), reopened.Session.GetCurrentBytes());
            TestContext.WriteLine($"COLD rooted head reopened in {coldMs:F0} ms/{coldGrants} grants; twin transcript {twin.Reference.Inputs.Count} inputs, " +
                $"twin save {twin.Live.Session.GetCurrentBytes().Length} bytes; " +
                $"most post-root admissions compared with exchanged provenance at once={bench.ProvenanceExchanged}");
        }
    }
}
#endif
