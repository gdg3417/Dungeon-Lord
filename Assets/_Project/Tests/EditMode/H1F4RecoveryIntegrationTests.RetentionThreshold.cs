#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public partial class H1F4RecoveryIntegrationTests
    {
        // Native retention (2026-12-16). Measurement for the version-bound retention threshold: with no
        // root ever taken, continuous overlapping expeditions on the production limits profile are driven
        // to a series of transcript lengths. At each, record count, serialized bytes, cold-open cost and
        // the cost, candidate size and grants of verifying (not publishing) a root at that length.
        // Nothing here chooses the threshold; the evidence document derives it from these rows.
        [Test, Explicit("Diagnostic measurement bench (about 25 minutes); its results are recorded evidence, not a regression gate."), Category("RetentionMeasurement"), Timeout(10800000)]
        public void H1FineRetentionThresholdMeasurement()
        {
            var bench = OccupiedRootBench.Build();
            var limits = bench.Limits;
            int[] marks = { 25, 50, 100, 200, 400, 800 };
            int mark = 0, steps = 0, previousSteps = 0;
            long largest = 0;
            var watch = Stopwatch.StartNew();
            TestContext.WriteLine($"LIMITS records={limits.MaximumCollectionRecords} bytes={limits.MaximumInputBytes}");
            while (mark < marks.Length)
            {
                bench.Admit();
                bench.Observe(1);
                steps++;
                largest = Math.Max(largest, bench.Live.Session.GetCurrentBytes().Length);
                int records = bench.Reference.Inputs.Count;
                if (records < marks[mark]) continue;
                double stepMs = watch.Elapsed.TotalMilliseconds / (steps - previousSteps);
                byte[] head = bench.Live.Session.GetCurrentBytes();
                int referenceBytes = bench.Reference.Encode(limits).Length;
                int cold = 0; double coldMs;
                bench.ColdOpen(out coldMs, out cold);
                var transition = new FineNativeBootstrap.OccupiedRootTransition(head, bench.Context);
                int grants = 0;
                var validation = Stopwatch.StartNew();
                while (!transition.Continue(16)) { grants++; Assert.That(grants, Is.LessThan(2000000)); }
                double validationMs = validation.Elapsed.TotalMilliseconds;
                int candidate = transition.Candidate.Length;
                TestContext.WriteLine($"MARK records={records} steps={steps} stepMs={stepMs:F0} save={head.Length} reference={referenceBytes} " +
                    $"largestWrite={largest} coldOpenMs={coldMs:F0} coldGrants={cold} validationMs={validationMs:F0} validationGrants={grants} " +
                    $"candidateRootSave={candidate} admissions={bench.Admissions} terminals={bench.Execution?.TerminalCount}");
                mark++; previousSteps = steps; watch.Restart();
            }
        }
    }
}
#endif
