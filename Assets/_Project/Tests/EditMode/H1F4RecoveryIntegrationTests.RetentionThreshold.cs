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
        [Test, Category("RetentionMeasurement"), Category(TestTiers.Soak), Timeout(10800000)]
        public void H1FineRetentionThresholdMeasurement()
        {
            TestTiers.RequireEditModeRunner();
            var bench = OccupiedRootBench.Build();
            var limits = bench.Limits;
            // Soak cost lever L5 (2026-12-17): the default marks stop at 200 inputs. The slope is established by four
            // marks (retained run 29), and the threshold decision it supports is recorded. The 400 and 800 marks stay
            // runnable on request: set DUNGEON_H1F4_RETENTION_MARKS=extended, for example when the per-input cost or
            // the root content changes.
            bool extended = string.Equals(Environment.GetEnvironmentVariable("DUNGEON_H1F4_RETENTION_MARKS"), "extended", StringComparison.Ordinal);
            int[] marks = extended ? new[] { 25, 50, 100, 200, 400, 800 } : new[] { 25, 50, 100, 200 };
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
                // Root format v2: a root is its document and the records it references.
                int document = transition.Candidate.Length;
                var store = new OccupiedRootBench.StoreCost(transition.Candidate, bench.Context, transition.Records);
                long candidate = document + store.Bytes;
                TestContext.WriteLine($"MARK records={records} steps={steps} stepMs={stepMs:F0} save={head.Length} reference={referenceBytes} " +
                    $"largestWrite={largest} coldOpenMs={coldMs:F0} coldGrants={cold} validationMs={validationMs:F0} validationGrants={grants} " +
                    $"candidateRoot={candidate} candidateDocument={document} {store} admissions={bench.Admissions} terminals={bench.Execution?.TerminalCount}");
                // Sizes are deterministic and are asserted; timings stay measurements. Calibrated from retained run 29
                // (six marks): the reference is 4,650 B plus 93 B per recorded input within 0.2%, and a candidate root
                // stays at or under the fitted two-floor upper bound of 605 KiB (v1 measured 559 to 595 KiB at the plateau;
                // the same bound now covers the v2 document plus all its records, and A2 measures the v2 values).
                double expectedReference = 4650 + 93.0 * records;
                Assert.That(referenceBytes, Is.InRange(expectedReference * 0.97, expectedReference * 1.03),
                    $"Reference bytes follow 4,650 B + 93 B per input at {records} inputs.");
                Assert.That(head.Length, Is.LessThan(limits.MaximumInputBytes), "The save stays under the production byte limit.");
                Assert.That(candidate, Is.LessThanOrEqualTo(605 * 1024), "A candidate root, records included, stays within the content-derived bound.");
                Assert.That(document, Is.LessThan(limits.MaximumInputBytes), "A candidate root document stays under the production byte limit.");
                mark++; previousSteps = steps; watch.Restart();
            }
        }
    }
}
#endif
