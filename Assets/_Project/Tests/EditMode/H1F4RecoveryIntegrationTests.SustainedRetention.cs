#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Native retention (2026-12-16): sustained qualification on the production limits profile. Nothing
    // here changes a root format, the validator, the lineage protocol or an H1 receipt; it drives them.
    public partial class H1F4RecoveryIntegrationTests
    {
        // Wraps the real file system and reports every mutating operation after it completes, so a test
        // can capture the durable state at each H1 stage of a publication.
        sealed class RecordingFileSystem : IFineStoreFileSystem
        {
            readonly ISpatialMigrationFileSystem inner;
            internal Action<string, string> AfterMutation;
            // Timing of every read and mutation (step 10 measurement): operation, path, and whether it is starting.
            internal Action<string, string, bool> Timed;
            T Read<T>(string path, Func<T> read) { Timed?.Invoke("read", path, true); T value = read(); Timed?.Invoke("read", path, false); return value; }
            void Mutate(string operation, string path, Action mutate)
            { Timed?.Invoke(operation, path, true); mutate(); Timed?.Invoke(operation, path, false); AfterMutation?.Invoke(operation, path); }
            internal RecordingFileSystem(ISpatialMigrationFileSystem value) { inner = value; }

            // The record store's directory operations, delegated to the real file system (test wrapper only).
            IFineStoreFileSystem Store => inner as IFineStoreFileSystem ?? throw new IOException("The wrapped file system has no record store support.");
            public bool DirectoryExists(string path) => Store.DirectoryExists(path);
            public void CreateDirectoryContained(string containingDirectory, string path) => Store.CreateDirectoryContained(containingDirectory, path);
            public void DeleteEmptyDirectoryContained(string containingDirectory, string path) => Store.DeleteEmptyDirectoryContained(containingDirectory, path);
            public IDisposable OpenExclusive(string path) => Store.OpenExclusive(path);
            public bool Exists(string path) => inner.Exists(path);
            public byte[] ReadAllBytes(string path) => Read(path, () => inner.ReadAllBytes(path));
            public void WriteAllBytesDurable(string path, byte[] bytes) => Mutate("durable write", path, () => inner.WriteAllBytesDurable(path, bytes));
            public void ReplaceSameDirectoryAtomic(string staging, string active) => Mutate("atomic replacement", active, () => inner.ReplaceSameDirectoryAtomic(staging, active));
            public void MoveSameDirectoryAtomic(string source, string destination) => Mutate("no-clobber move", destination, () => inner.MoveSameDirectoryAtomic(source, destination));
            public void DeleteFile(string path) => Mutate("evidence retirement", path, () => inner.DeleteFile(path));
            public void FlushDirectory(string path) => Mutate("directory flush", path, () => inner.FlushDirectory(path));
            public IReadOnlyList<string> EnumerateFiles(string directory, string pattern, int maximum) => inner.EnumerateFiles(directory, pattern, maximum);
            public bool IsPathContainedWithoutRedirection(string directory, string path) => inner.IsPathContainedWithoutRedirection(directory, path);
        }

        // The save folder's files, including the record store folder (<save>.fine-records/), keyed by relative path.
        // The store session lock is held exclusively by the open session and has no content; it is left out.
        static Dictionary<string, byte[]> DirectoryState(string directory) =>
            Directory.GetFiles(directory, "*", SearchOption.AllDirectories).Where(file => !IsSessionLock(file)).ToDictionary(
                file => file.Substring(directory.Length + 1).Replace('\\', '/'), file => File.ReadAllBytes(file));

        static bool IsSessionLock(string file) => System.IO.Path.GetFileName(file) == FineStorePaths.LockName;

        static void RestoreDirectory(string directory, Dictionary<string, byte[]> state)
        {
            foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
                if (!IsSessionLock(file)) File.Delete(file);
            foreach (var pair in state)
            {
                string path = System.IO.Path.Combine(directory, pair.Key.Replace('/', System.IO.Path.DirectorySeparatorChar));
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                File.WriteAllBytes(path, pair.Value);
            }
        }

        // Which expedition states exist right now, read from the committed coordinator. Test-only reflection.
        static HashSet<string> ExpeditionStates(FineDetachedForeground coordinator)
        {
            const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            bool Initialized(object owner, string field) => TimeInitialized(owner, field);
            object Field(object owner, string field) => owner.GetType().GetField(field, any).GetValue(owner);
            var states = new HashSet<string>();
            foreach (object party in OccupiedRootBench.ConfirmedExpeditions(coordinator).Values)
            {
                if (Initialized(party, "RetiredAt")) continue;
                states.Add("live");
                if (Field(party, "Combat") != null) states.Add("combat");
                if (Field(party, "Withdrawal") != null) states.Add("withdrawal");
                if (Field(party, "PendingTransition") != null) states.Add("pendingTransfer");
                if (Initialized(party, "TransferDue")) states.Add("transferDue");
                if (Initialized(party, "LandedAt")) states.Add("landed");
                if (Initialized(party, "MaintenanceAt")) states.Add("maintenance");
                if ((bool)Field(party, "WaitingForVacancy")) states.Add("waitingForVacancy");
                if ((bool)Field(party, "RetreatRequired")) states.Add("retreatRequired");
                if (((System.Collections.ICollection)Field(party, "Collections")).Count > 0) states.Add("collecting");
            }
            return states;
        }

        static bool TimeInitialized(object owner, string field)
        {
            const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            object time = owner.GetType().GetField(field, any).GetValue(owner);
            return (bool)time.GetType().GetField("IsInitialized", any).GetValue(time);
        }

        static HashSet<int> LiveSequences(FineDetachedForeground coordinator) =>
            OccupiedRootBench.ConfirmedExpeditions(coordinator).Values.Cast<object>()
                .Where(party => !TimeInitialized(party, "RetiredAt"))
                .Select(party => (int)party.GetType().GetField("Sequence", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance).GetValue(party))
                .ToHashSet();

        // Drives continuous play and takes each root when the version-bound policy says it is due. Validation is
        // sliced between steps while observations and commands keep being accepted; a head that moved is caught
        // up with Extend, never retargeted.
        sealed class RetentionDriver
        {
            internal readonly OccupiedRootBench Bench;
            FineNativeBootstrap.OccupiedRootTransition transition;
            int preparedAt, preparedStep, lastRootStep;
            double verificationMs;
            internal int Abandoned;
            internal readonly List<(int Records, int IntervalSteps, int VerificationSteps, double VerificationMs, int Lag, int SaveBytes, long StoreBytes)> RootCosts =
                new List<(int, int, int, double, int, int, long)>();
            internal int Steps, Extensions, AdmissionsDuringValidation, ObservationsDuringValidation, StepsValidating, MaximumLagRecords;
            internal long CumulativeRecords;
            internal readonly Dictionary<string, int> StepsWithState = new Dictionary<string, int>();
            internal readonly Dictionary<string, int> RootsWithState = new Dictionary<string, int>();
            internal int RootsWithLiveParties, ExpeditionsAcrossARoot, ColdReopens;
            HashSet<int> liveAtLastRoot = new HashSet<int>();
            internal readonly List<string> Roots = new List<string>();
            internal int GrantsPerStep = 4;
            internal int MaximumTranscript, MaximumSaveBytes;

            internal RetentionDriver(OccupiedRootBench bench) { Bench = bench; }

            internal bool Due => DetachedCanonicalWriteAuthority.FineRetentionDue(Bench.Live.Session, Bench.Context, Bench.Profile);

            internal void Step(bool admit)
            {
                // Publication coordination boundary: between inputs, a candidate is sliced, caught up to the
                // committed head and published. Inputs are never refused or delayed by it.
                if (transition != null) Advance();
                int admissions = Bench.Admissions;
                bool validating = transition != null;
                if (admit) Bench.Admit();
                Bench.Observe(1);
                Steps++;
                MaximumTranscript = Math.Max(MaximumTranscript, Bench.Reference.Inputs.Count);
                MaximumSaveBytes = Math.Max(MaximumSaveBytes, Bench.Live.Session.GetCurrentBytes().Length);
                if (validating)
                {
                    StepsValidating++;
                    AdmissionsDuringValidation += Bench.Admissions - admissions;
                    ObservationsDuringValidation++;
                }
                var coordinator = Bench.Coordinator();
                foreach (string state in ExpeditionStates(coordinator))
                    StepsWithState[state] = StepsWithState.TryGetValue(state, out int n) ? n + 1 : 1;
                if (transition == null && Due)
                {
                    transition = new FineNativeBootstrap.OccupiedRootTransition(Bench.Live.Session.GetCurrentBytes(), Bench.Context);
                    preparedAt = Bench.Reference.Inputs.Count;
                    preparedStep = Steps;
                    verificationMs = 0;
                }
            }

            void Advance()
            {
                var watch = Stopwatch.StartNew();
                try
                {
                    for (int grant = 0; grant <= GrantsPerStep; grant++)
                    {
                        if (transition.Verified)
                        {
                            byte[] head = Bench.Live.Session.GetCurrentBytes();
                            if (transition.Proves(head)) { verificationMs += watch.Elapsed.TotalMilliseconds; watch = null; Publish(); return; }
                            MaximumLagRecords = Math.Max(MaximumLagRecords, Bench.Reference.Inputs.Count - preparedAt);
                            if (!transition.Extend(head)) { transition = null; Abandoned++; return; }
                            Extensions++;
                        }
                        if (grant < GrantsPerStep) transition.Continue(16);
                    }
                }
                catch (InvalidOperationException error) when (error.Data.Contains(FineExactRuntime.DifferenceKey))
                {
                    Assert.Fail($"{error.Message} at step {Steps}, root {Bench.Roots + 1}, records {Bench.Reference.Inputs.Count}: " +
                        $"{error.Data[FineExactRuntime.DifferenceKey]}; states {string.Join("+", ExpeditionStates(Bench.Coordinator()).OrderBy(x => x, StringComparer.Ordinal))}");
                }
                finally { if (watch != null) verificationMs += watch.Elapsed.TotalMilliseconds; }
            }

            void Publish()
            {
                var coordinator = Bench.Coordinator();
                var states = ExpeditionStates(coordinator);
                var live = LiveSequences(coordinator);
                int records = Bench.Reference.Inputs.Count;
                MaximumLagRecords = Math.Max(MaximumLagRecords, records - preparedAt);
                var published = DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(Bench.Path, Bench.Files, Bench.Live.Session,
                    Bench.Context, Bench.Profile, transition);
                Assert.That(published.IsSuccess, Is.True, published.Reason);
                Bench.Live = published;
                Bench.Time.AdoptFineForeground(Bench.Live);
                Bench.Roots++;
                transition = null;
                CumulativeRecords += records;
                foreach (string state in states) RootsWithState[state] = RootsWithState.TryGetValue(state, out int n) ? n + 1 : 1;
                if (states.Contains("live")) RootsWithLiveParties++;
                // An expedition that was live at the previous root and is finished by this one ran across a root.
                var now = LiveSequences(Bench.Coordinator());
                ExpeditionsAcrossARoot += liveAtLastRoot.Count(sequence => !now.Contains(sequence));
                liveAtLastRoot = now;
                RootCosts.Add((records, Steps - lastRootStep, Steps - preparedStep, verificationMs, records - preparedAt,
                    published.Session.GetCurrentBytes().Length, Bench.Store().Bytes));
                lastRootStep = Steps;
                Roots.Add($"records={records} states={string.Join("+", states.OrderBy(s => s, StringComparer.Ordinal))} after={published.Session.GetCurrentBytes().Length}B");
                Assert.That(Bench.Reference.Inputs, Is.Empty, "No later input is transplanted into the root.");
                Assert.That(Due, Is.False, "A fresh root is not immediately due again.");
                // Recovery: a cold reopen of the rooted head restores exactly the live head.
                var reopened = Bench.ColdOpen(out _, out _);
                CollectionAssert.AreEqual(Bench.Live.Session.GetCurrentBytes(), reopened.Session.GetCurrentBytes());
                ColdReopens++;
            }
        }

        // Interruption at every durable H1 stage of a root transition. A crash is modelled by the durable
        // state after each mutating operation; the player's next open must recover exactly the committed
        // head (before) or the root (after), never anything in between, and a retried transition from the
        // committed head must reproduce the same root.
        [Test, Category("RetentionQualification"), Timeout(3600000)]
        public void H1FineRootTransitionRecoversExactlyFromAnInterruptionAtEveryStage()
        {
            var bench = OccupiedRootBench.Build();
            for (int step = 0; step < 30; step++) { bench.Admit(); bench.Observe(1); }
            Assert.That(ExpeditionStates(bench.Coordinator()), Does.Contain("live"), "The transition happens with parties present.");
            string directory = System.IO.Path.GetDirectoryName(bench.Path);
            byte[] head = bench.Live.Session.GetCurrentBytes();
            var transition = new FineNativeBootstrap.OccupiedRootTransition(head, bench.Context);
            while (!transition.Continue(16)) { }
            var stages = new List<(string Stage, Dictionary<string, byte[]> Files)> { ("before publication", DirectoryState(directory)) };
            bench.Files.AfterMutation = (operation, path) => stages.Add((operation + " " + System.IO.Path.GetFileName(path), DirectoryState(directory)));
            NativeCanonicalSaveResult published;
            try { published = DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(bench.Path, bench.Files, bench.Live.Session, bench.Context, bench.Profile, transition); }
            finally { bench.Files.AfterMutation = null; }
            Assert.That(published.IsSuccess, Is.True, published.Reason);
            byte[] root = published.Session.GetCurrentBytes();
            var final = DirectoryState(directory);
            string receipt = System.IO.Path.GetFileName(bench.Path) + ".fine-input.receipt";
            Assert.That(final.ContainsKey(receipt), Is.True);
            Assert.That(stages.Count, Is.GreaterThanOrEqualTo(5), "The transition has several durable stages.");
            TestContext.WriteLine("STAGES " + string.Join(" | ", stages.Select(s => s.Stage)));

            int recoveredBefore = 0, recoveredAfter = 0;
            foreach (var stage in stages)
            {
                RestoreDirectory(directory, stage.Files);
                var context = bench.NewContext(bench.Time);
                var open = new DetachedCanonicalWriteAuthority.FineColdOpen(bench.Path, bench.Files, context, bench.Profile, Held(bench.Path, bench.Files));
                int grants = 1;
                while (!open.Continue(11)) Assert.That(++grants, Is.LessThan(2000000));
                Assert.That(open.Result.IsSuccess, Is.True, stage.Stage + ": " + open.Result.Reason);
                byte[] recovered = open.Result.Session.GetCurrentBytes();
                bool isHead = recovered.AsSpan().SequenceEqual(head), isRoot = recovered.AsSpan().SequenceEqual(root);
                Assert.That(isHead || isRoot, Is.True, stage.Stage + ": recovery must land on the committed head or the root, exactly.");
                if (isHead)
                {
                    recoveredBefore++;
                    // The interrupted root is simply retried from the committed head. It reproduces the same bytes.
                    var retry = new FineNativeBootstrap.OccupiedRootTransition(recovered, context);
                    while (!retry.Continue(16)) { }
                    var again = DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(bench.Path, bench.Files, open.Result.Session, context, bench.Profile, retry);
                    Assert.That(again.IsSuccess, Is.True, stage.Stage + ": " + again.Reason);
                    CollectionAssert.AreEqual(root, again.Session.GetCurrentBytes(), stage.Stage + ": a retried root is the same root");
                }
                else recoveredAfter++;
                CollectionAssert.AreEqual(final[receipt], File.ReadAllBytes(System.IO.Path.Combine(directory, receipt)),
                    stage.Stage + ": the receipt names the committed head or the completed root, never a mixture");
            }
            Assert.That(recoveredBefore, Is.GreaterThan(0));
            Assert.That(recoveredAfter, Is.GreaterThan(0));
            TestContext.WriteLine($"RECOVERY stages={stages.Count} recoveredToCommittedHead={recoveredBefore} recoveredToRoot={recoveredAfter}");
            // The bench's own directory is left at the completed root; later steps are not part of this test.
            RestoreDirectory(directory, final);
        }

        // Stale validation and competing publications. Commands and observations proceed while a candidate is
        // validated; a candidate for an older head is refused, a head that moved is caught up and re-verified,
        // two candidates for the same head cannot both publish, and no recorded input is transplanted.
        [Test, Category("RetentionQualification"), Timeout(3600000)]
        public void H1FineStaleAndCompetingRootPublicationsAreRefusedAndCaughtUp()
        {
            var bench = OccupiedRootBench.Build();
            for (int step = 0; step < 25; step++) { bench.Admit(); bench.Observe(1); }
            string receiptPath = bench.Path + ".fine-input.receipt";
            byte[] head0 = bench.Live.Session.GetCurrentBytes();
            var first = new FineNativeBootstrap.OccupiedRootTransition(head0, bench.Context);
            var second = new FineNativeBootstrap.OccupiedRootTransition(head0, bench.Context);
            while (!first.Continue(16)) { }
            while (!second.Continue(16)) { }
            Assert.That(first.Proves(head0) && second.Proves(head0), Is.True);

            // Concurrent commands and observations while the candidates were being validated.
            int admissionsBefore = bench.Admissions;
            for (int step = 0; step < 4; step++) { bench.Admit(); bench.Observe(1); }
            byte[] head1 = bench.Live.Session.GetCurrentBytes();
            Assert.That(head1.AsSpan().SequenceEqual(head0), Is.False, "Play continued while validating.");

            var stale = DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(bench.Path, bench.Files, bench.Live.Session, bench.Context, bench.Profile, first);
            Assert.That(stale.IsSuccess, Is.False, "A candidate verified for an older head cannot publish.");
            CollectionAssert.AreEqual(head1, File.ReadAllBytes(bench.Path), "A refused publication changes nothing.");
            byte[] receiptBefore = File.ReadAllBytes(receiptPath);

            // Catch up incrementally: the same candidate object is extended, not retargeted.
            Assert.That(first.Extend(head1), Is.True);
            Assert.That(first.Verified, Is.False, "A moved head must be verified again.");
            Assert.That(first.Extensions, Is.EqualTo(1));
            // Meanwhile the other candidate, still bound to the old head, is also refused.
            Assert.That(DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(bench.Path, bench.Files, bench.Live.Session, bench.Context,
                bench.Profile, second).IsSuccess, Is.False);
            // More input arrives during the catch-up validation: the transition catches up again.
            bench.Admit(); bench.Observe(1);
            byte[] head2 = bench.Live.Session.GetCurrentBytes();
            while (!first.Continue(16)) { }
            Assert.That(first.Proves(head2), Is.False);
            Assert.That(first.Extend(head2), Is.True);
            while (!first.Continue(16)) { }
            Assert.That(first.Proves(head2), Is.True);
            var rooted = DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(bench.Path, bench.Files, bench.Live.Session, bench.Context, bench.Profile, first);
            Assert.That(rooted.IsSuccess, Is.True, rooted.Reason);
            bench.Live = rooted; bench.Time.AdoptFineForeground(bench.Live); bench.Roots++;
            var published = rooted.Validation.FinePublication;
            Assert.That(published.Reference.Inputs, Is.Empty, "No later input is transplanted into the root.");
            var receipt = FineAcceptedInputReceipt.Read(File.ReadAllBytes(receiptPath));
            Assert.That(receipt.RootTransition.PriorTranscript, Is.Not.Null);
            CollectionAssert.AreNotEqual(receiptBefore, File.ReadAllBytes(receiptPath));
            // Competing and consumed candidates are refused after the root, too.
            Assert.That(DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(bench.Path, bench.Files, bench.Live.Session, bench.Context,
                bench.Profile, second).IsSuccess, Is.False, "A competing candidate for the replaced head cannot publish.");
            Assert.That(DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(bench.Path, bench.Files, bench.Live.Session, bench.Context,
                bench.Profile, first).IsSuccess, Is.False, "A consumed candidate cannot publish twice.");

            // Admission and elapsed time never paused: play continues at once and parties are still present.
            int admissionsAfterRoot = bench.Admissions;
            for (int step = 0; step < 6; step++) { bench.Admit(); bench.Observe(1); }
            Assert.That(bench.Admissions, Is.GreaterThanOrEqualTo(admissionsAfterRoot));
            Assert.That(bench.Admissions, Is.GreaterThan(admissionsBefore));
            TestContext.WriteLine($"STALE refusals=3 extensions={first.Extensions} admissionsDuringAndAfter={bench.Admissions - admissionsBefore}");
        }

        // The threshold is part of the content the native recovery context binds: a different value is a
        // different manifest digest, so a save written under one threshold is not opened under another, and
        // asking whether a root is due never changes anything.
        [Test, Category("RetentionQualification"), Timeout(1800000)]
        public void H1FineRetentionThresholdIsBoundToTheRecoveryContextAndTheQueryIsReadOnly()
        {
            var bench = OccupiedRootBench.Build();
            byte[] before = bench.Live.Session.GetCurrentBytes();
            Assert.That(DetachedCanonicalWriteAuthority.FineRetentionDue(bench.Live.Session, bench.Context, bench.Profile), Is.False);
            Assert.That(DetachedCanonicalWriteAuthority.FineRetentionDue(null, bench.Context, bench.Profile), Is.False);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(bench.Path), "Asking changes nothing.");
            byte[] original = bench.Manifest;
            string text = System.Text.Encoding.UTF8.GetString(original);
            string changed = text.Replace("48,\n                12288", "49,\n                12288");
            Assert.That(changed, Is.Not.EqualTo(text));
            bench.Manifest = System.Text.Encoding.UTF8.GetBytes(changed);
            string refusal = null;
            try
            {
                var context = bench.NewContext(bench.Time);
                Assert.That(SpatialContractSha256.Compute(bench.Manifest), Is.Not.EqualTo(SpatialContractSha256.Compute(original)));
                var reopened = OpenHeld(bench.Path, bench.Files, context, bench.Profile);
                if (!reopened.IsSuccess) refusal = reopened.Reason;
            }
            catch (ArgumentException error) { refusal = error.Message; }
            catch (InvalidDataException error) { refusal = error.Message; }
            finally { bench.Manifest = original; }
            Assert.That(refusal, Is.Not.Null, "A save written under one threshold is not opened under another.");
            TestContext.WriteLine("THRESHOLD-BOUND refusal=" + refusal);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(bench.Path), "A refused open changes nothing.");
        }

        // Mixed input well beyond the production record bound: bursts of admission with overlapping parties,
        // then stretches without admission while parties finish and the dungeon idles, repeated. Roots keep the
        // transcript far below the bound for the whole run; no admission is ever refused or paused.
        [Test, Category("RetentionQualification"), Category(TestTiers.Soak), Timeout(21600000)]
        public void H1FineSustainedMixedInputsWellBeyondTheRecordBoundStayBounded()
        {
            TestTiers.RequireEditModeRunner();
            var bench = OccupiedRootBench.Build();
            var driver = new RetentionDriver(bench);
            int cap = bench.Limits.MaximumCollectionRecords;
            // Soak cost lever L3 (2026-12-17): the run needs inputs well beyond the bound (R3), at least three
            // roots completed after the cumulative transcript passed it, and every authoritative expedition
            // state reached at a root (R10, lever L4). The first target is cap + cap/20. The run continues past
            // it only while one of the other two conditions is outstanding, never beyond the original ceiling.
            long beyond = cap + cap / 20;
            long ceiling = cap + cap / 4;
            string[] requiredStates = { "collecting", "combat", "landed", "maintenance", "pendingTransfer", "transferDue", "waitingForVacancy" };
            int rootsAfterCap = 0, rootsSeen = 0;
            var watch = Stopwatch.StartNew();
            int phase = 0;
            while (driver.CumulativeRecords + bench.Reference.Inputs.Count < ceiling)
            {
                // 240 steps admitting on every step, then 160 steps admitting nothing.
                bool admit = phase % 400 < 240;
                driver.Step(admit);
                phase++;
                Assert.That(bench.Reference.Inputs.Count, Is.LessThan(cap / 4), "The transcript stays far below the bound.");
                if (bench.Roots != rootsSeen)
                {
                    rootsSeen = bench.Roots;
                    if (driver.CumulativeRecords > cap) rootsAfterCap++;
                }
                if (driver.CumulativeRecords + bench.Reference.Inputs.Count >= beyond && rootsAfterCap >= 3 &&
                    requiredStates.All(driver.RootsWithState.ContainsKey)) break;
                if (driver.Steps % 500 == 0)
                    TestContext.WriteLine($"PROGRESS steps={driver.Steps} roots={bench.Roots} cumulative={driver.CumulativeRecords + bench.Reference.Inputs.Count} elapsedS={watch.Elapsed.TotalSeconds:F0}");
            }
            TestContext.WriteLine($"MIXED steps={driver.Steps} roots={bench.Roots} cumulativeRecords={driver.CumulativeRecords + bench.Reference.Inputs.Count} " +
                $"maximumTranscript={driver.MaximumTranscript} maximumSaveBytes={driver.MaximumSaveBytes} extensions={driver.Extensions} " +
                $"admissions={bench.Admissions} terminals={bench.Execution?.TerminalCount} expeditionsAcrossARoot={driver.ExpeditionsAcrossARoot} " +
                $"admissionsDuringValidation={driver.AdmissionsDuringValidation} coldReopens={driver.ColdReopens} elapsedS={watch.Elapsed.TotalSeconds:F0}");
            TestContext.WriteLine("STEPSWITHSTATE " + string.Join(" ", driver.StepsWithState.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value)));
            TestContext.WriteLine("ROOTSWITHSTATE " + string.Join(" ", driver.RootsWithState.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value)));
            foreach (var cost in driver.RootCosts)
                TestContext.WriteLine($"ROOTCOST records={cost.Records} intervalSteps={cost.IntervalSteps} verificationSteps={cost.VerificationSteps} " +
                    $"verificationMs={cost.VerificationMs:F0} lagRecords={cost.Lag} saveBytes={cost.SaveBytes} storeBytes={cost.StoreBytes}");
            Assert.That(driver.CumulativeRecords + bench.Reference.Inputs.Count, Is.GreaterThan(cap), "Inputs well beyond the record bound.");
            Assert.That(driver.CumulativeRecords + bench.Reference.Inputs.Count, Is.GreaterThanOrEqualTo(beyond), "The run reached its first target beyond the bound.");
            Assert.That(rootsAfterCap, Is.GreaterThanOrEqualTo(3), "At least three roots completed after the cumulative transcript passed the bound.");
            foreach (string state in requiredStates)
                Assert.That(driver.RootsWithState.ContainsKey(state), Is.True, "Every authoritative expedition state is reached at a root: " + state);
            Assert.That(bench.Roots, Is.GreaterThanOrEqualTo(3));
            Assert.That(driver.Abandoned, Is.Zero);
            Assert.That(driver.MaximumSaveBytes, Is.LessThan(bench.Limits.MaximumInputBytes), "Every save stays within the production byte limit.");
            Assert.That(driver.ExpeditionsAcrossARoot, Is.GreaterThan(0));
            Assert.That(driver.AdmissionsDuringValidation, Is.GreaterThan(0));
        }

        // Continuous overlapping parties at the configured threshold: concurrent observations and commands while
        // each root validates, repeated roots, long-running unresolved expeditions carried across roots, and a
        // cold reopen after every root. Admission is attempted on every step and is never paused.
        [Test, Category("RetentionQualification"), Category(TestTiers.Soak), Timeout(7200000)]
        public void H1FineSustainedOverlappingPartiesTakeRepeatedRootsAtTheConfiguredThreshold()
        {
            TestTiers.RequireEditModeRunner();
            var bench = OccupiedRootBench.Build();
            var driver = new RetentionDriver(bench);
            const int wantedRoots = 6;
            while (bench.Roots < wantedRoots)
            {
                driver.Step(admit: true);
                Assert.That(driver.Steps, Is.LessThan(2500), "Roots must keep being taken; the transcript must not accumulate.");
                Assert.That(bench.Reference.Inputs.Count, Is.LessThan(bench.Limits.MaximumCollectionRecords / 4),
                    "The transcript never approaches the production bound.");
            }
            TestContext.WriteLine($"SUSTAINED steps={driver.Steps} roots={bench.Roots} cumulativeRecords={driver.CumulativeRecords} extensions={driver.Extensions} " +
                $"stepsValidating={driver.StepsValidating} observationsDuringValidation={driver.ObservationsDuringValidation} " +
                $"admissionsDuringValidation={driver.AdmissionsDuringValidation} maximumLagRecords={driver.MaximumLagRecords} admissions={bench.Admissions} " +
                $"terminals={bench.Execution?.TerminalCount} expeditionsAcrossARoot={driver.ExpeditionsAcrossARoot} coldReopens={driver.ColdReopens}");
            TestContext.WriteLine("STEPSWITHSTATE " + string.Join(" ", driver.StepsWithState.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value)));
            TestContext.WriteLine("ROOTSWITHSTATE " + string.Join(" ", driver.RootsWithState.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value)));
            foreach (string root in driver.Roots) TestContext.WriteLine("ROOT " + root);
            foreach (var cost in driver.RootCosts)
                TestContext.WriteLine($"ROOTCOST records={cost.Records} intervalSteps={cost.IntervalSteps} verificationSteps={cost.VerificationSteps} " +
                    $"verificationMs={cost.VerificationMs:F0} lagRecords={cost.Lag} saveBytes={cost.SaveBytes} storeBytes={cost.StoreBytes}");
            Assert.That(driver.Abandoned, Is.Zero, "A candidate that cannot be extended must not be silently abandoned.");
            Assert.That(driver.RootsWithLiveParties, Is.EqualTo(bench.Roots), "Every root was taken with parties present: no vacancy was required.");
            Assert.That(driver.AdmissionsDuringValidation, Is.GreaterThan(0), "New parties were admitted while a root was being validated.");
            Assert.That(driver.ObservationsDuringValidation, Is.GreaterThan(0), "Observations were accepted while a root was being validated.");
            Assert.That(driver.ExpeditionsAcrossARoot, Is.GreaterThan(0), "Unresolved expeditions were carried across a root and finished after it.");
            Assert.That(driver.StepsWithState.ContainsKey("combat"), Is.True);
        }
    }
}
#endif
