#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Native retention (2026-12-16): the real transcript-cap path on the production limits profile. The cap is
    // the structural backstop, not the sustained-operation answer: retention keeps the transcript far below it.
    public partial class H1F4RecoveryIntegrationTests
    {
        [Test, Category("RetentionQualification"), Category(TestTiers.Soak), Timeout(14400000)]
        public void H1FineTranscriptCapRefusesWithAPlayerFacingReasonChangesNothingAndStaysRecoverable()
        {
            TestTiers.RequireEditModeRunner();
            // The fill is shared with the inherited #285 cap case (lever L7); see H1F4RecoveryIntegrationTests.CapFill.cs.
            var state = BenchAtTheCap();
            var bench = state.Bench;
            int cap = bench.Limits.MaximumCollectionRecords;
            string receiptPath = bench.Path + ".fine-input.receipt";
            byte[] lastSave = state.LastSave, lastReceipt = state.LastReceipt;
            TestContext.WriteLine($"CAPSTATE restored={state.Restored} steps={state.Steps} records={bench.Reference.Inputs.Count} fillS={state.FillSeconds:F0}");
            Assert.That(state.RefusalReason, Is.EqualTo(DetachedCanonicalWriteAuthority.RetentionCapacityReason));
            Assert.That(state.RefusalReason, Is.EqualTo("ui.living.retention_capacity"));
            Assert.That(bench.Reference.Inputs.Count, Is.LessThanOrEqualTo(cap));
            Assert.That(bench.Reference.Inputs.Count, Is.GreaterThan(cap - 64), "The cap is genuinely what was reached.");
            // Nothing changed: the committed save and its receipt are exactly what they were before the refused step.
            CollectionAssert.AreEqual(lastSave, File.ReadAllBytes(bench.Path));
            CollectionAssert.AreEqual(lastReceipt, File.ReadAllBytes(receiptPath));
            CollectionAssert.AreEqual(lastSave, bench.Live.Session.GetCurrentBytes());

            // The cap is recoverable, not terminal: the retained segment still verifies and publishes as a root,
            // after which play is accepted again.
            var watchRoot = Stopwatch.StartNew();
            var transition = new FineNativeBootstrap.OccupiedRootTransition(lastSave, bench.Context);
            int grants = 0;
            while (!transition.Continue(16)) Assert.That(++grants, Is.LessThan(2000000));
            double validationS = watchRoot.Elapsed.TotalSeconds;
            var rooted = DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(bench.Path, bench.Files, bench.Live.Session, bench.Context, bench.Profile, transition);
            Assert.That(rooted.IsSuccess, Is.True, rooted.Reason);
            bench.Live = rooted; bench.Time.AdoptFineForeground(bench.Live); bench.Roots++;
            Assert.That(bench.Reference.Inputs, Is.Empty);
            bench.Observe(1);
            bench.Observe(1);
            Assert.That(bench.Reference.Inputs.Count, Is.GreaterThan(0).And.LessThan(cap / 100));
            TestContext.WriteLine($"RECOVERED grants={grants} validationS={validationS:F0} rootBytes={rooted.Session.GetCurrentBytes().Length} " +
                $"rootFileBytes={new FileInfo(bench.Path).Length} {bench.Store()} afterRecords={bench.Reference.Inputs.Count}");
        }
    }
}
#endif
