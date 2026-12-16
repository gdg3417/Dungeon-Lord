#if UNITY_EDITOR
using System.Diagnostics;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public partial class H1F4RecoveryIntegrationTests
    {
        // Root growth diagnosis (native retention, 2026-12-16). Measurement only: it records where the
        // bytes of the save and of each occupied root go across repeated roots under continuous
        // overlapping expeditions, and asserts nothing about size beyond completing the workload.
        [Test, Explicit("Measurement. From round 6 the independent verification refuses because ManaReserve does not round-trip exactly; see P2b-Root-Growth-Diagnosis."), Category("RetentionMeasurement")]
        public void H1FineOccupiedRootGrowthDiagnosis()
        {
            var bench = OccupiedRootBench.Build();
            const int rounds = 8, perRound = 40;
            TestContext.WriteLine("BASE " + bench.Breakdown());
            for (int round = 1; round <= rounds; round++)
            {
                var watch = Stopwatch.StartNew();
                for (int step = 0; step < perRound; step++)
                {
                    bench.Admit();
                    bench.Observe(1);
                }
                TestContext.WriteLine($"ROUND {round} suffix {perRound} observations: {watch.Elapsed.TotalMilliseconds / perRound:F1} ms each; before root {bench.Breakdown()}");
                string explanation = bench.ExplainProof();
                TestContext.WriteLine($"PROOF {round} {explanation}");
                var report = bench.Transition();
                TestContext.WriteLine($"ROOT {round} validation={report.ValidationMs:F0} ms/{report.Grants} grants publish={report.PublishMs:F0} ms " +
                    $"bytes {report.BeforeBytes}->{report.AfterBytes} inputs {report.BeforeInputs}->{bench.Reference.Inputs.Count}; after {bench.Breakdown()}");
                TestContext.WriteLine($"ENVELOPE {round} {bench.EnvelopeBreakdown(bench.Restored())}");
            }
        }
    }
}
#endif
