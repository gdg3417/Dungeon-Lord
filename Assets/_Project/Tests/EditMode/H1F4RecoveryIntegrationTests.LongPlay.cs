#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Long play on the production limits profile, saved every second, and the file and state helpers of the native tests.
    public partial class H1F4RecoveryIntegrationTests
    {
        // Wraps the real file system and reports every mutating operation after it completes, so a test
        // can capture the durable state at each step of a save.
        sealed class RecordingFileSystem : IFineStoreFileSystem
        {
            readonly ISpatialMigrationFileSystem inner;
            internal Action<string, string> AfterMutation;
            // Timing of every read and mutation (step 10 measurement): operation, path, and whether it is starting.
            internal Action<string, string, bool> Timed;
            T Read<T>(string path, Func<T> read) { Timed?.Invoke("read", path, true); T value = read(); Timed?.Invoke("read", path, false); return value; }
            void Mutate(string operation, string path, Action mutate)
            {
                Timed?.Invoke(operation, path, true);
                try { mutate(); }
                catch (Exception error) when (WindowsSpatialMigrationFileSystem.IsRefusal(error))
                {
                    // For the record of "Access is denied" failures in the requirement checklist.
                    TestContext.WriteLine($"REFUSED {operation} {path} {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC: {error.Message}");
                    throw;
                }
                Timed?.Invoke(operation, path, false); AfterMutation?.Invoke(operation, path);
            }
            internal RecordingFileSystem(ISpatialMigrationFileSystem value) { inner = value; }
            // The retries that the game asks for while it opens a save and makes its safety copy.
            internal IDisposable Patient() => ((WindowsSpatialMigrationFileSystem)inner).BePatient(20, 50);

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

        // Bursts of admission with overlapping parties, then stretches in which parties finish and the dungeon idles. Every
        // second ends in a real save, and play goes on from the reopened one, until every state an expedition can be in
        // was saved and reopened several times. The result equals the same play without one save, and no save grows with
        // the time played.
        [Test, Category("RetentionQualification"), Category(TestTiers.Soak), Timeout(14400000)]
        public void H1FineLongPlaySavedEverySecondCarriesEveryExpeditionStateAndStaysBounded()
        {
            TestTiers.RequireEditModeRunner();
            var bench = OccupiedRootBench.Build();
            var twin = bench.Twin();
            string[] required = { "collecting", "combat", "landed", "maintenance", "pendingTransfer", "transferDue", "waitingForVacancy" };
            var saved = new Dictionary<string, int>();
            const int minimum = 800, maximum = 6000, times = 3;
            int seconds = 0, across = 0;
            long largestDocument = 0, largestStore = 0, largestExpedition = 0;
            var live = new HashSet<int>();
            var watch = Stopwatch.StartNew();
            while (seconds < minimum || required.Any(state => !saved.TryGetValue(state, out int n) || n < times))
            {
                Assert.That(++seconds, Is.LessThan(maximum), "Not saved often enough: " + string.Join(" ", required.Where(s => !saved.TryGetValue(s, out int n) || n < times)));
                if (seconds % 400 < 240) Assert.That(twin.Admit(), Is.EqualTo(bench.Admit()), "Admission decisions agree");
                bench.Observe(1); twin.Observe(1);
                foreach (string state in ExpeditionStates(bench.Coordinator())) saved[state] = saved.TryGetValue(state, out int n) ? n + 1 : 1;
                var now = OccupiedRootBench.ConfirmedExpeditions(bench.Coordinator()).Values.Cast<object>().Where(party => !TimeInitialized(party, "RetiredAt"))
                    .Select(party => (int)party.GetType().GetField("Sequence", TimedAny).GetValue(party)).ToHashSet();
                across += live.Count(sequence => !now.Contains(sequence));
                live = now;
                largestDocument = Math.Max(largestDocument, bench.Live.Session.GetCurrentBytes().Length);
                long store = bench.Store().Bytes;
                largestStore = Math.Max(largestStore, store);
                largestExpedition = LargestExpedition(bench, largestExpedition);
                // The sizes over time, so that the output shows whether they level off.
                if (seconds % 40 == 0) TestContext.WriteLine($"SAVE seconds={seconds} document={bench.Live.Session.GetCurrentBytes().Length} records={store} " +
                    $"files={StoreFiles(bench)} finishedRuns={bench.Execution?.TerminalCount} live={now.Count}");
                if (seconds % 40 == 0) bench.AssertSameExecution(twin);
                if (seconds % 400 == 0) TestContext.WriteLine($"PROGRESS seconds={seconds} admissions={bench.Admissions} terminals={bench.Execution?.TerminalCount} elapsedS={watch.Elapsed.TotalSeconds:F0}");
            }
            bench.AssertSameExecution(twin);
            CollectionAssert.AreEqual(bench.Live.Session.GetCurrentBytes(), bench.ColdOpen(out double coldMs).Session.GetCurrentBytes());
            TestContext.WriteLine($"LONGPLAY seconds={seconds} admissions={bench.Admissions} terminals={bench.Execution?.TerminalCount} carriedAcrossASave={across} " +
                $"largestDocument={largestDocument} largestStore={largestStore} largestExpedition={largestExpedition} coldOpenMs={coldMs:F0} elapsedS={watch.Elapsed.TotalSeconds:F0}");
            TestContext.WriteLine("SAVEDWITHSTATE " + string.Join(" ", saved.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value)));
            Assert.That(across, Is.GreaterThan(0), "Expeditions were saved unfinished and finished later.");
            Assert.That(bench.Live.RuntimeProjection.runHistory.RecentOutcomes.Length, Is.LessThanOrEqualTo(bench.Inputs.Configuration.MaxRunHistoryEntries));
            Assert.That(largestDocument, Is.LessThan(bench.Limits.MaximumInputBytes));
            Assert.That(largestStore, Is.LessThan(FineRootTestLimits.Production.Store.ClosureBytes));
            AssertExpeditionsStaySmall(largestExpedition);
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct ProcessMemory
        {
            public uint Size, PageFaults;
            public UIntPtr PeakWorkingSet, WorkingSet, PeakPagedPool, PagedPool, PeakNonPagedPool, NonPagedPool, PageFile, PeakPageFile, Private;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        static extern bool K32GetProcessMemoryInfo(IntPtr process, out ProcessMemory memory, uint size);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();

        // The process's own memory without the managed heap: what the engine and the system hold for it. Asked from Windows,
        // because the runtime's Process class answers 0 here.
        static long MemoryOutsideManaged()
        {
            uint size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<ProcessMemory>();
            Assert.That(K32GetProcessMemoryInfo(GetCurrentProcess(), out var memory, size), Is.True, "The memory of this process can be read.");
            long outside = (long)memory.Private.ToUInt64() - UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong();
            Assert.That(outside, Is.GreaterThan(0));
            return outside;
        }

        [Test]
        public void TheMemoryOutsideManagedIsARealValue()
        {
            const int megabytes = 256;
            long before = MemoryOutsideManaged();
            IntPtr block = System.Runtime.InteropServices.Marshal.AllocHGlobal(megabytes << 20);
            long during;
            try { during = MemoryOutsideManaged(); }
            finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(block); }
            long after = MemoryOutsideManaged();
            TestContext.WriteLine($"MEMORY outsideManagedMB before={before >> 20} during={during >> 20} after={after >> 20}");
            Assert.That(during - before, Is.InRange((long)(megabytes * 0.75) << 20, (long)(megabytes * 1.25) << 20));
            Assert.That(during - after, Is.InRange((long)(megabytes * 0.75) << 20, (long)(megabytes * 1.25) << 20));
        }

        // The size of the largest expedition record in the store. It may be read while the dungeon saves: a file that is
        // being written or deleted is looked at the next time. Files that cannot be larger than `known` are not opened.
        static long LargestExpedition(OccupiedRootBench bench, long known = 0)
        {
            var limits = FineRootTestLimits.Production.Store;
            foreach (string path in Directory.GetFiles(bench.Path + FineStorePaths.DirectorySuffix).Where(p => FineStorePaths.IsDigestName(System.IO.Path.GetFileName(p))))
                try
                {
                    if (new FileInfo(path).Length <= known) continue;
                    byte[] bytes = File.ReadAllBytes(path);
                    FineCodecFrame.ReadReferences(bytes, limits.LargestRecordBytes, limits.HistoryReferences + limits.FloorPageEntries * 2, out string kind, out _);
                    if (kind == FineRecordKind.Expedition) known = Math.Max(known, bytes.Length);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            return known;
        }

        static void AssertExpeditionsStaySmall(long largest)
        {
            Assert.That(largest, Is.GreaterThan(0));
            Assert.That(largest * 2, Is.LessThan(FineRootTestLimits.Production.Store.ExpeditionBytes), "The largest expedition record stays under half its limit.");
        }

        static int StoreFiles(OccupiedRootBench bench) => Directory.GetFiles(bench.Path + FineStorePaths.DirectorySuffix).Length;

        // The running dungeon as the game would use it: its real threads, the production settings and real time, for fifteen
        // minutes. A bare room is built up to two furnished floors on the way, then parties come and go, the player acts and
        // pauses. Play keeps up and never stops, memory and files level off, and the save opens again.
        [Test, Category("RetentionQualification"), Category(TestTiers.Soak), Timeout(14400000)]
        public void H1FineTheRunningDungeonPlaysFifteenMinutesOnItsThreadsAndLevelsOff()
        {
            TestTiers.RequireEditModeRunner();
            const int minutes = 15, warmUp = 5;
            var bench = OccupiedRootBench.Build(single: true);
            var loaded = TimedSaveSettingsLoader.Load(File.ReadAllBytes(TimedSaveSettingsLoader.ProductionPath));
            Assert.That(loaded.IsSuccess, Is.True, loaded.Reason);
            var live = GoLive(bench, Reopen(bench), loaded.Settings, new LiveClock(1));
            string directory = System.IO.Path.GetDirectoryName(bench.Path);
            var script = BuildingScript(bench);
            long start = live.Latest.At.Milliseconds;
            int next = 0, done = 0, refused = 0, files = 0, lateFiles = 0, records = 0;
            long largest = 0, lateLargest = 0, largestExpedition = 0;
            double nextAction = 10, nextSample = 0, nextLook = 0, nextPreview = 45, worstAction = 0;
            bool paused = false;
            FineLiveDungeon.PlayerAction action = null;
            var memory = new List<long>();
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed.TotalMinutes < minutes)
            {
                double now = watch.Elapsed.TotalSeconds;
                live.Watch();
                Assert.That(live.Status, Is.EqualTo(FineLiveDungeon.State.Running), $"after {now:F0} s: {live.Stopped} {live.Diagnostic}");
                if (action != null && action.State != FineLiveDungeon.ActionState.Waiting)
                {
                    bool finished = action.State == FineLiveDungeon.ActionState.Done;
                    if (finished) { done++; worstAction = Math.Max(worstAction, action.AnsweredAt - action.RequestedAt); }
                    else { Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Refused), live.Diagnostic); refused++; }
                    if (next < script.Count && finished) next++;
                    // The next building step comes after half a minute, or is tried again when the rules refused it.
                    nextAction = now + (next < script.Count ? finished ? 25 : 1 : 20);
                    action = null;
                }
                if (action == null && now >= nextAction)
                    action = next < script.Count ? live.Request(script[next].Kind, script[next].Journal(live.Latest.Layout), null, Paid)
                        : live.Request(FineNativeBootstrap.PlayerActionKind.ManualAdmission);
                if (now >= nextPreview) { live.Preview(BuyItems(bench, bench.First, StarterItems(FirstRoom(bench)))); nextPreview = now + 45; }
                if (!paused && now > 600 && action == null)
                {
                    paused = true;
                    Assert.That(live.Pause(), Is.True, live.Diagnostic);
                    live.Resume();
                    Until(live, () => live.Status == FineLiveDungeon.State.Running, "resume");
                }
                int count = Directory.GetFiles(directory, "*", SearchOption.AllDirectories).Length;
                long size = new FileInfo(bench.Path).Length;
                files = Math.Max(files, count); largest = Math.Max(largest, size);
                if (now > minutes * 60 / 2) { lateFiles = Math.Max(lateFiles, count); lateLargest = Math.Max(lateLargest, size); }
                if (now >= nextLook) { nextLook = now + 1; largestExpedition = LargestExpedition(bench, largestExpedition); }
                if (now >= nextSample)
                {
                    nextSample = now + 60;
                    long used = GC.GetTotalMemory(true);
                    if (now >= warmUp * 60) memory.Add(used);
                    records = StoreFiles(bench);
                    TestContext.WriteLine($"SAVE minute={now / 60:F0} document={size} storeFiles={records} files={count} managedMB={used / 1048576.0:F1} " +
                        $"outsideManagedMB={MemoryOutsideManaged() / 1048576.0:F1} saves={live.AutomaticSaves} finishedRuns={live.Latest.FinishedRuns} built={next}");
                }
                Thread.Sleep(15);
            }
            double real = watch.Elapsed.TotalSeconds;
            int automatic = live.AutomaticSaves, runs = live.Latest.FinishedRuns;
            if (action != null) Until(live, () => action.State != FineLiveDungeon.ActionState.Waiting, "the last action");
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            var dungeon = Proof(Reopen(bench)).Run();
            double played = (dungeon.PlayedThrough - start) / 1000.0;
            long before = memory.Take(3).OrderBy(m => m).ElementAt(1), after = memory.Skip(memory.Count - 3).OrderBy(m => m).ElementAt(1);
            TestContext.WriteLine($"LONGPLAY threads realS={real:F0} playedS={played:F0} saves={automatic} cancelled={live.CancelledSaves} actions={done} refused={refused} " +
                $"worstActionMs={worstAction * 1000:F0} runs={runs} files={files}/{lateFiles} document={largest}/{lateLargest} largestExpedition={largestExpedition} managedMB={before / 1048576.0:F1}->{after / 1048576.0:F1}");
            Assert.That(next, Is.EqualTo(script.Count), "Everything was built.");
            Assert.That(done, Is.GreaterThan(script.Count));
            Assert.That(runs, Is.GreaterThan(bench.Inputs.Configuration.MaxRunHistoryEntries), "The run history is full and rolls over.");
            Assert.That(played, Is.GreaterThan(0.95 * real), "Play keeps up with real time.");
            Assert.That(automatic, Is.GreaterThan(0.8 * real / loaded.Settings.SaveIntervalSeconds(1)));
            Assert.That(lateFiles, Is.LessThanOrEqualTo(FineRootTestLimits.Production.Store.StoreFiles / 4), "Files do not pile up.");
            AssertExpeditionsStaySmall(largestExpedition);
            Assert.That(after - before, Is.LessThan(32L << 20), "Memory in use does not grow with the time played.");
        }
    }
}
#endif
