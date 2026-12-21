#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Soak cost lever L7 (2026-12-17). The two cap cases need the same expensive precondition: the committed
    // two-floor bench state with the accepted-input transcript filled to the real production record limit. The
    // fill (about 5,390 steps) is built once per process by whichever case needs it first. The other case restores
    // the durable directory bytes and the wall clock, and opens that state cold, which is itself the recovery path
    // both cases qualify. Nothing about either case's assertions changes.
    public partial class H1F4RecoveryIntegrationTests
    {
        sealed class CapFillState
        {
            internal OccupiedRootBench Bench;
            internal Dictionary<string, byte[]> Directory;
            internal long WallSeconds;
            internal int WallFraction;
            internal int Steps;
            internal string RefusalReason;
            internal byte[] LastSave, LastReceipt;
            // The live-built result at the cap, kept so a cold reopen is compared with the state that was built, not with another cold open.
            internal NativeCanonicalSaveResult Live;
            internal double FillSeconds;
            internal bool Restored;
        }

        static CapFillState sharedCapFill;

        // Returns the bench at the full transcript, with the refusal that ended the fill recorded in the state.
        static CapFillState BenchAtTheCap()
        {
            if (sharedCapFill == null) { sharedCapFill = FillToTheCap(); return sharedCapFill; }
            var state = sharedCapFill;
            var bench = state.Bench;
            RestoreDirectory(System.IO.Path.GetDirectoryName(bench.Path), state.Directory);
            bench.Wall.Seconds = state.WallSeconds;
            bench.Wall.Fraction = state.WallFraction;
            bench.Time = new TimeService(new SimpleLogger(false), bench.Inputs.Bootstrap.tickSeconds,
                bench.Inputs.Bootstrap.timeRules.detectClockSkewSeconds, bench.Wall,
                () => bench.Wall.Seconds - 100d + bench.Wall.Fraction / 10000000d);
            bench.Context = bench.NewContext(bench.Time);
            bench.Roots = 0;
            // Cold open with the bench's own context: the continuation lease is bound to the context that opened it.
            var open = new DetachedCanonicalWriteAuthority.FineColdOpen(bench.Path, bench.Files, bench.Context, bench.Profile, Held(bench.Path, bench.Files));
            int grants = 1;
            while (!open.Continue(11)) Assert.That(++grants, Is.LessThan(2000000));
            Assert.That(open.Result.IsSuccess, Is.True, open.Result.Reason);
            bench.Live = open.Result;
            bench.Time.AdoptFineForeground(bench.Live);
            CollectionAssert.AreEqual(state.LastSave, bench.Live.Session.GetCurrentBytes(),
                "The restored directory opens cold at exactly the state the fill committed.");
            state.Restored = true;
            return state;
        }

        static CapFillState FillToTheCap()
        {
            var bench = OccupiedRootBench.Build();
            int cap = bench.Limits.MaximumCollectionRecords;
            Assert.That(cap, Is.EqualTo(5392), "Qualify the actual production record limit.");
            string receiptPath = bench.Path + ".fine-input.receipt";
            NativeCanonicalSaveResult refusal = null;
            byte[] lastSave = bench.Live.Session.GetCurrentBytes(), lastReceipt = File.ReadAllBytes(receiptPath);
            int steps = 0;
            var watch = Stopwatch.StartNew();
            while (refusal == null)
            {
                Assert.That(++steps, Is.LessThan(40000), "The cap must be reached.");
                bench.Wall.Seconds += 1;
                var accepted = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(bench.Path, bench.Files, bench.Live.Session,
                    bench.Context, bench.Profile, bench.Time.CaptureForegroundObservation(bench.Live.Session));
                if (!accepted.IsSuccess) { refusal = accepted; break; }
                bench.Live = accepted; bench.Time.AdoptFineForeground(bench.Live);
                while (bench.Reference.ClosedThrough < bench.Reference.AcceptedThrough)
                {
                    // Remember the state before each cut, so a refused cut can be compared with it exactly.
                    lastSave = bench.Live.Session.GetCurrentBytes(); lastReceipt = File.ReadAllBytes(receiptPath);
                    var next = DetachedCanonicalWriteAuthority.ProcessFineNativeCut(bench.Path, bench.Files, bench.Live.Session, bench.Context, bench.Profile);
                    if (!next.IsSuccess) { refusal = next; break; }
                    bench.Live = next; bench.Time.AdoptFineForeground(bench.Live);
                }
                if (refusal == null && bench.Reference.Inputs.Count >= cap - 64)
                { lastSave = bench.Live.Session.GetCurrentBytes(); lastReceipt = File.ReadAllBytes(receiptPath); }
                if (steps % 250 == 0) TestContext.WriteLine($"PROGRESS steps={steps} records={bench.Reference.Inputs.Count} elapsedS={watch.Elapsed.TotalSeconds:F0}");
            }
            TestContext.WriteLine($"CAP steps={steps} records={bench.Reference.Inputs.Count} cap={cap} reason={refusal.Reason} elapsedS={watch.Elapsed.TotalSeconds:F0}");
            return new CapFillState
            {
                Bench = bench, Directory = DirectoryState(System.IO.Path.GetDirectoryName(bench.Path)),
                WallSeconds = bench.Wall.Seconds, WallFraction = bench.Wall.Fraction, Steps = steps,
                RefusalReason = refusal.Reason, LastSave = lastSave, LastReceipt = lastReceipt, Live = bench.Live,
                FillSeconds = watch.Elapsed.TotalSeconds
            };
        }
    }
}
#endif
