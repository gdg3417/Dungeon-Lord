#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Timed saves for the native dungeon (design 2026-12-22, section 7). Real native saves on the Windows file system.
    public partial class H1F4RecoveryIntegrationTests
    {
        const BindingFlags TimedAny = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

        static TimedSaveSettings TimedSettings(int interval = 5, int step = 33, int lag = 2000, int retry = 1, int unsaved = 30,
            int attempts = 3, int stall = 10, int quit = 60, int access = 10, int slow = 1500)
        {
            string json = "{\"Schema\":\"timed_save\",\"SchemaVersion\":1,\"SaveIntervals\":[{\"MinimumActiveFloors\":1,\"Seconds\":" + interval +
                "}],\"StepMilliseconds\":" + step + ",\"PanelRefreshMilliseconds\":250,\"MaximumLagMilliseconds\":" + lag + ",\"SaveRetrySeconds\":" + retry +
                ",\"MaximumUnsavedSeconds\":" + unsaved + ",\"ActionSaveAttempts\":" + attempts + ",\"ActionRetryMilliseconds\":20,\"ThreadStallSeconds\":" +
                stall + ",\"PauseWaitSeconds\":30,\"QuitWaitSeconds\":" + quit + ",\"ThreadEndWaitMilliseconds\":1000,\"AwayMessageSeconds\":60,\"AccessAttempts\":" + access + ",\"AccessRetryMilliseconds\":50}\n";
            json = json.Substring(0, json.LastIndexOf('}')) + ",\"SlowSaveMilliseconds\":" + slow + "}\n";
            var loaded = TimedSaveSettingsLoader.Load(System.Text.Encoding.UTF8.GetBytes(json));
            Assert.That(loaded.IsSuccess, Is.True, loaded.Reason);
            return loaded.Settings;
        }

        // Dungeon seconds pass `Speed` times as fast as real ones, plus whatever a test adds.
        sealed class LiveClock : IPreciseTimeSource
        {
            readonly Stopwatch watch = Stopwatch.StartNew();
            readonly double speed;
            double added;
            internal long WallSeconds = 1000;
            // Errors that no rule expects, as a broken time source would give the dungeon thread.
            internal volatile bool WallFails, TimeFails;
            static void Fail(bool now) { if (now && Thread.CurrentThread.Name == "Native dungeon") throw new TimeoutException("Test: the time cannot be read."); }
            internal LiveClock(double speed) { this.speed = speed; }
            // Called when the saver asks for the time, so that a test can hold it at exactly that step.
            internal volatile Action AtSaver;
            internal double Seconds { get { Fail(TimeFails); if (Thread.CurrentThread.Name == "Native dungeon saver") AtSaver?.Invoke(); lock (watch) return watch.Elapsed.TotalSeconds * speed + added; } }
            internal void Jump(double seconds) { lock (watch) added += seconds; }
            public UnixTimePoint UtcNow() { Fail(WallFails); return new UnixTimePoint(Interlocked.Read(ref WallSeconds), 0); }
            public long UtcNowUnixSeconds() => Interlocked.Read(ref WallSeconds);
            internal SimulationClock Clock() => new SimulationClock(1, 300, this, () => Seconds);
        }

        static FineNativeBootstrap.ColdValidation Proof(NativeCanonicalSaveResult opened)
        {
            object lease = opened.Session.NativeFineContinuation;
            return (FineNativeBootstrap.ColdValidation)lease.GetType().GetField("proof", TimedAny).GetValue(lease);
        }

        static DetachedCompleteSaveValidationResult Validated(OccupiedRootBench bench, NativeCanonicalSaveResult opened) =>
            DetachedCompleteSaveContract.ParseValidateNativeReadback(opened.Session.GetCurrentBytes(), bench.Context, Proof(opened));

        static ExactCompleteSaveAtomicPersistence.TimedSaveWriter Writer(OccupiedRootBench bench, NativeCanonicalSaveResult opened) =>
            NativeWriter(bench.Path, bench.Files, opened, bench.Context);

        static FineNativeBootstrap.SavedDungeon BuildTimed(OccupiedRootBench bench, FineNativeBootstrap.RunningDungeon dungeon,
            FineAcceptedInputReceipt head, long wallSeconds = 0)
        {
            var wall = new UnixTimePoint(Math.Max(wallSeconds, head.Wall.Seconds + 1), 0);
            return dungeon.BuildSave(head, wall, bench.Profile, () => { });
        }

        // The save as a new game session would open it.
        static NativeCanonicalSaveResult Reopen(OccupiedRootBench bench)
        {
            var opened = OpenHeld(bench.Path, bench.Files, bench.Context, bench.Profile);
            Assert.That(opened.IsSuccess, Is.True, opened.Reason);
            return opened;
        }

        static void AssertSameDungeon(FineNativeBootstrap.RunningDungeon expected, FineNativeBootstrap.RunningDungeon actual, string what)
        {
            Assert.That(actual.PlayedThrough, Is.EqualTo(expected.PlayedThrough), what);
            // The comparison a save uses, and the wider one with the text and byte forms of the runtime.
            Assert.That(expected.Core.SameSavedState(actual.Core), Is.True, what + ": " +
                (FineExactRuntime.Difference(OccupiedRootBench.RuntimeOf(expected.Core), OccupiedRootBench.RuntimeOf(actual.Core)) ?? "outside the runtime"));
            Assert.That(expected.Core.SameOccupiedState(actual.Core), Is.True, what);
        }

        // ---- Actions ----

        static FineRoomPurchase Purchase(string room, string category, string option, int x, int y) => new FineRoomPurchase {
            CategoryId = category, OptionId = option, Location = new FineDraftLocation { RoomInstanceId = room, Segment = -1, X = x, Y = y } };

        static FineRoomPurchase[] StarterItems(string room) => new[] {
            Purchase(room, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId, 0, 0),
            Purchase(room, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId, 2, 0),
            Purchase(room, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId, 6, 6) };

        static byte[] Journal(OccupiedRootBench bench, string layout, params DungeonDraftCommand[] commands) =>
            DungeonDraftFormat.Encode(new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal, DraftId = Guid.NewGuid().ToString("N"),
                BaselineFingerprint = layout, RuleIdentity = bench.Context.FineRecoveryDigest, PrefixSequence = commands.Length, Commands = commands });

        static FineRoomContentIntent BuyItems(OccupiedRootBench bench, string floor, params FineRoomPurchase[] items) =>
            new FineRoomContentIntent { FloorInstanceId = floor, PriceIdentity = bench.Acquisition.Identity, Purchases = items };

        static string FirstRoom(OccupiedRootBench bench) =>
            bench.Live.Validation.State.Floors.Single(f => f.FloorInstanceId == bench.First).Layout.Rooms.Single().RoomInstanceId;

        // One step of a play script: an action and the earliest second it may happen. It happens at the first second from
        // then on that the rules allow.
        sealed class ScriptStep
        {
            internal int Second;
            internal FineNativeBootstrap.PlayerActionKind Kind;
            internal Func<string, byte[]> Journal = _ => null; // From the current layout digest.
        }

        static FineFloorLayoutIntent SecondFloorLayout(OccupiedRootBench bench)
        {
            string floor = bench.Second, room = floor + ".room.player.0000";
            StructuralRouteRenovation Move(string id, int x, int y) => new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.MoveStructure,
                FloorInstanceId = floor, TargetId = floor + "." + id, Anchor = new TileCoordinate(x, y) };
            StructuralRouteRenovation Link(string source, string destination, string from, string to, params TileCoordinate[] passage) =>
                new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Connect, FloorInstanceId = floor, SourceNodeId = source,
                    DestinationNodeId = destination, Connections = new[] { new AuthoredRouteGeometry { SourcePointId = from, DestinationPointId = to, Passage = passage } } };
            return new FineFloorLayoutIntent {
                Room = new IndependentRoomPlacementRequest { FloorInstanceId = floor, RoomDefinitionId = "spatial.room.basic",
                    Anchor = new TileCoordinate(4, 6), Orientation = CardinalOrientation.Zero },
                ExpectedRoomId = room,
                Route = new[] { Move("fixed.entrance", 4, 3), Move("fixed.completion", 5, 10),
                    Link(floor + ".node.entrance", room + ".node", "route", "south", new TileCoordinate(5, 5)),
                    Link(room + ".node", floor + ".node.completion", "north", "route") } };
        }

        // Building from one bare room: furnish it, buy and lay out the second floor, open it, furnish it, and let one party in.
        static List<ScriptStep> BuildingScript(OccupiedRootBench bench)
        {
            byte[] Room(string layout, string floor, params FineRoomPurchase[] items) => Journal(bench, layout, BuyItems(bench, floor, items).Command(1));
            string first = FirstRoom(bench), second = bench.Second + ".room.player.0000";
            return new List<ScriptStep> {
                new ScriptStep { Second = 1, Kind = FineNativeBootstrap.PlayerActionKind.RoomContent, Journal = l => Room(l, bench.First, StarterItems(first)) },
                new ScriptStep { Second = 4, Kind = FineNativeBootstrap.PlayerActionKind.ManualAdmission },
                new ScriptStep { Second = 9, Kind = FineNativeBootstrap.PlayerActionKind.FloorShell },
                new ScriptStep { Second = 13, Kind = FineNativeBootstrap.PlayerActionKind.FloorLayout, Journal = l => Journal(bench, l, SecondFloorLayout(bench).Command(1)) },
                new ScriptStep { Second = 17, Kind = FineNativeBootstrap.PlayerActionKind.FloorActivation },
                new ScriptStep { Second = 21, Kind = FineNativeBootstrap.PlayerActionKind.RoomContent, Journal = l => Room(l, bench.Second,
                    Purchase(second, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId, 0, 0)) },
                new ScriptStep { Second = 27, Kind = FineNativeBootstrap.PlayerActionKind.RoomContent, Journal = l => Room(l, bench.First,
                    Purchase(first, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId, 18, 18)) }
            };
        }

        // Plays `seconds` in steps, applying the script. With an interval, every interval ends in a real save that is
        // reopened from disk, and play goes on from the reopened dungeon.
        static FineNativeBootstrap.RunningDungeon Play(OccupiedRootBench bench, NativeCanonicalSaveResult opened, int seconds, int interval,
            List<ScriptStep> script, List<int> times, out int saves, out int runs)
        {
            var dungeon = Proof(opened).Run();
            var writer = interval > 0 ? Writer(bench, opened) : null;
            var head = ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, bench.Files);
            var current = opened; int next = 0; bool fixedTimes = times.Count > 0; saves = 0;
            DetachedCompleteSaveValidationResult Now() => BuildTimed(bench, dungeon, head).Validated;
            dungeon.StartVisitors(() => Validated(bench, current));
            long start = dungeon.PlayedThrough;
            for (int second = 0; second < seconds; second++)
            {
                if (next < script.Count && (fixedTimes ? times[next] == second : script[next].Second <= second))
                {
                    var trial = dungeon.Copy();
                    try
                    {
                        trial.Apply(script[next].Kind, script[next].Journal(dungeon.Layout()), Now);
                        dungeon = trial;
                        dungeon.StartVisitors(Now);
                        if (!fixedTimes) times.Add(second);
                        next++;
                    }
                    catch (Exception error) when (!fixedTimes && (error is InvalidDataException || error is InvalidOperationException))
                    { Assert.That(second, Is.LessThan(seconds - 1), script[next].Kind + " was never allowed: " + error.Message); }
                }
                for (int frame = 1; frame <= 30; frame++) dungeon.Advance(start + second * 1000L + (long)Math.Round(frame * 1000 / 30.0), Now);
                if (interval == 0 || (second + 1) % interval != 0) continue;
                var saved = BuildTimed(bench, dungeon, head, 1000 + second);
                Assert.That(writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Done), writer.Diagnostic);
                current = Reopen(bench);
                CollectionAssert.AreEqual(saved.Document, current.Session.GetCurrentBytes());
                var reopened = Proof(current).Run();
                AssertSameDungeon(dungeon, reopened, $"reopened after {second + 1} s");
                dungeon = reopened; head = saved.Receipt; saves++;
            }
            Assert.That(next, Is.EqualTo(script.Count), "Every action of the script happened.");
            runs = dungeon.Core.NativeTerminalCount;
            return dungeon;
        }

        // Every event executed twice and compared, as the game did before timed saves. Now a test only.
        static void PlayTwice(FineDetachedForeground core, long through)
        {
            core.ReplayNativeHorizon(through);
            while (!core.ProcessedThrough.Equals(core.AcceptedThrough))
            {
                object token = core.Begin();
                while (!core.Advance(token, 64)) { }
                core.Promote(token);
            }
        }

        [TestCase("building", 60), TestCase("typical", 60), TestCase("full", 90), Timeout(840000)]
        public void H1FineTimedSavesEveryTwoFiveOrTenSecondsGiveTheSameDungeon(string shape, int seconds)
        {
            var bench = OccupiedRootBench.Build(adverse: shape == "full", single: shape == "building");
            if (shape == "full") new StorageFill(bench).ToTheCap(floor => new StorageFill(bench).Sites(floor));
            var script = shape == "building" ? BuildingScript(bench) : new List<ScriptStep> {
                new ScriptStep { Second = 2, Kind = FineNativeBootstrap.PlayerActionKind.ManualAdmission } };
            string directory = System.IO.Path.GetDirectoryName(bench.Path);
            var before = DirectoryState(directory);
            var times = new List<int>();
            var expected = Play(bench, Reopen(bench), seconds, 0, script, times, out _, out int runs);
            Assert.That(runs, Is.GreaterThan(0), "The play contains a finished run.");
            foreach (int interval in new[] { 2, 5, 10 })
            {
                RestoreDirectory(directory, before);
                var actual = Play(bench, Reopen(bench), seconds, interval, script, times, out int saves, out int again);
                AssertSameDungeon(expected, actual, $"{shape} saved every {interval} s");
                TestContext.WriteLine($"SAME {shape} interval={interval} saves={saves} runs={again} actionsAt={string.Join(",", times)}");
            }
            if (shape == "building") return;
            RestoreDirectory(directory, before);
            var twice = Play(bench, Reopen(bench), 3, 0, script, new List<int> { 2 }, out _, out _);
            var once = twice.Copy();
            for (int second = 1; second <= 10; second++)
            {
                PlayTwice(twice.Core, twice.PlayedThrough + 1000);
                once.Advance(once.PlayedThrough + 1000, () => throw new InvalidOperationException());
            }
            AssertSameDungeon(twice, once, shape + " with every event run twice");
        }

        // ---- Writing ----

        // A typical dungeon whose next save contains a run, and its rewards, that the save on disk does not.
        static (OccupiedRootBench Bench, NativeCanonicalSaveResult Opened, FineNativeBootstrap.RunningDungeon Next) BeforeARunIsSaved()
        {
            var bench = OccupiedRootBench.Build();
            bench.Admit(); bench.Observe(1);
            var opened = Reopen(bench);
            var writer = Writer(bench, opened);
            var dungeon = Proof(opened).Run();
            // One save first, so that the store holds records and the next save reuses some of them.
            Assert.That(writer.Write(BuildTimed(bench, dungeon, writer.Head)), Is.EqualTo(TimedSaveOutcome.Done), writer.Diagnostic);
            opened = Reopen(bench);
            dungeon = Proof(opened).Run();
            int runs = dungeon.Core.NativeTerminalCount;
            var head = ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, bench.Files);
            for (int second = 0; dungeon.Core.NativeTerminalCount == runs; second++)
            {
                Assert.That(second, Is.LessThan(300));
                dungeon.Advance(dungeon.PlayedThrough + 1000, () => BuildTimed(bench, dungeon, head).Validated);
            }
            return (bench, opened, dungeon);
        }

        static void AssertOldOrNew(OccupiedRootBench bench, byte[] old, FineNativeBootstrap.SavedDungeon saved, string stage, ref int olds, ref int news)
        {
            var opened = Reopen(bench);
            byte[] bytes = opened.Session.GetCurrentBytes();
            bool isNew = bytes.AsSpan().SequenceEqual(saved.Document);
            Assert.That(isNew || bytes.AsSpan().SequenceEqual(old), Is.True, stage + ": exactly the old or the new save.");
            Assert.That(File.Exists(bench.Path + ".fine-input.pending") || File.Exists(bench.Path + ".fine-input.prepare"), Is.False, stage);
            Assert.That(Directory.GetFiles(System.IO.Path.GetDirectoryName(bench.Path), "*.canonical-write-*"), Is.Empty, stage);
            if (isNew) news++; else olds++;
            // Whichever it is, play continues and the next save works.
            var writer = Writer(bench, opened);
            var dungeon = Proof(opened).Run();
            Assert.That(writer.Write(BuildTimed(bench, dungeon, writer.Head)), Is.EqualTo(TimedSaveOutcome.Done), stage + ": " + writer.Diagnostic);
        }

        [Test, Timeout(840000)]
        public void H1FineTimedSaveCrashAtEveryStepOpensExactlyTheOldOrTheNewSave([Values("a visit", "rooms built")] string what)
        {
            var (bench, opened, dungeon) = BeforeARunIsSaved();
            if (what == "rooms built") dungeon = BuildOnBothFloors(bench, dungeon);
            string directory = System.IO.Path.GetDirectoryName(bench.Path);
            byte[] old = opened.Session.GetCurrentBytes();
            var before = DirectoryState(directory);
            var writer = Writer(bench, opened);
            var saved = BuildTimed(bench, dungeon, writer.Head);
            Assert.That(saved.Validated.FinePublication.Execution.TerminalCount, Is.GreaterThan(opened.Validation.FinePublication.Execution.TerminalCount));

            var stages = new List<(string Name, Dictionary<string, byte[]> Files)> { ("before", before) };
            void Record(string prefix) => bench.Files.AfterMutation = (operation, path) =>
                stages.Add((prefix + operation + " " + System.IO.Path.GetFileName(path), DirectoryState(directory)));
            Record("");
            try { Assert.That(writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Done), writer.Diagnostic); }
            finally { bench.Files.AfterMutation = null; }
            string[] names = stages.Select(s => s.Name).ToArray();
            int Index(string text) => Array.FindIndex(names, n => n.Contains(text));
            Assert.That(Index("fine-input.pending"), Is.GreaterThan(0).And.LessThan(Index(".candidate")), "The receipt is written before the staged document.");

            // The same save fails at its replacement; the crash then comes during the clean-up of that failure.
            RestoreDirectory(directory, before);
            writer = Writer(bench, opened);
            Record("failed, ");
            bench.Files.Timed = (operation, path, starting) =>
            { if (starting && operation == "atomic replacement" && path == bench.Path) throw new IOException("Test: the document cannot be replaced."); };
            try { Assert.That(writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Failed)); }
            finally { bench.Files.AfterMutation = null; bench.Files.Timed = null; }

            int olds = 0, news = 0;
            foreach (var stage in stages)
            {
                RestoreDirectory(directory, stage.Files);
                AssertOldOrNew(bench, old, saved, stage.Name, ref olds, ref news);
            }
            Assert.That(olds, Is.GreaterThan(3)); Assert.That(news, Is.GreaterThan(0));
            TestContext.WriteLine($"CRASH stages={stages.Count} old={olds} new={news}: {string.Join(" | ", names)}");
        }

        [Test, Timeout(840000)]
        public void H1FineTimedSaveErrorAtEveryStepReportsWhatIsOnDiskAndTheNextSaveWorks()
        {
            var (bench, opened, dungeon) = BeforeARunIsSaved();
            string directory = System.IO.Path.GetDirectoryName(bench.Path);
            byte[] old = opened.Session.GetCurrentBytes();
            var before = DirectoryState(directory);
            var saved = BuildTimed(bench, dungeon, ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, bench.Files));
            int olds = 0, news = 0, done = 0, failed = 0;
            foreach (bool after in new[] { false, true })
                for (int at = 0; ; at++)
                {
                    Assert.That(at, Is.LessThan(200));
                    RestoreDirectory(directory, before);
                    var writer = Writer(bench, opened);
                    int operation = 0; bool hit = false; string where = null;
                    void Fail(string kind, string path)
                    { if (operation++ != at) return; hit = true; where = kind + " " + System.IO.Path.GetFileName(path); throw new IOException("Test error"); }
                    if (after) bench.Files.AfterMutation = Fail;
                    else bench.Files.Timed = (kind, path, starting) => { if (starting) Fail(kind, path); };
                    TimedSaveOutcome outcome;
                    try { outcome = writer.Write(saved); }
                    finally { bench.Files.AfterMutation = null; bench.Files.Timed = null; }
                    if (!hit) { Assert.That(outcome, Is.EqualTo(TimedSaveOutcome.Done), writer.Diagnostic); break; }
                    bool landed = File.ReadAllBytes(bench.Path).AsSpan().SequenceEqual(saved.Document);
                    string stage = $"error {(after ? "after" : "before")} {where}";
                    Assert.That(outcome, Is.EqualTo(landed ? TimedSaveOutcome.Done : TimedSaveOutcome.Failed), stage + ": the result is what is on disk.");
                    if (landed) done++; else failed++;
                    // The same session goes on saving.
                    if (!landed) Assert.That(writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Done), stage + ", tried again: " + writer.Diagnostic);
                    Assert.That(writer.Write(BuildTimed(bench, dungeon, writer.Head)), Is.EqualTo(TimedSaveOutcome.Done), stage + ", next: " + writer.Diagnostic);
                    Reopen(bench);
                }
            Assert.That(done, Is.GreaterThan(0)); Assert.That(failed, Is.GreaterThan(5));

            // Nothing on the drive can be read after the replacement: neither result is claimed until it can be again.
            foreach (bool replaced in new[] { true, false })
            {
                RestoreDirectory(directory, before);
                var writer = Writer(bench, opened);
                bool dead = false;
                bench.Files.Timed = (kind, path, starting) =>
                {
                    if (dead && starting) throw new IOException("Test: the drive is gone.");
                    if (kind != "atomic replacement" || path != bench.Path || starting == replaced) return;
                    dead = true;
                    throw new IOException("Test: the drive is gone.");
                };
                Assert.That(writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Unknown));
                Assert.That(writer.Settle(), Is.EqualTo(TimedSaveOutcome.Unknown));
                bench.Files.Timed = null;
                Assert.That(writer.Settle(), Is.EqualTo(replaced ? TimedSaveOutcome.Done : TimedSaveOutcome.Failed));
                AssertOldOrNew(bench, old, saved, "drive lost", ref olds, ref news);
            }
            Assert.That((olds, news), Is.EqualTo((1, 1)));
            TestContext.WriteLine($"ERRORS done={done} failed={failed}");
        }

        [Test, Timeout(600000)]
        public void H1FineTimedSaveReplacesADamagedRecordFromMemory()
        {
            var (bench, opened, dungeon) = BeforeARunIsSaved();
            var saved = BuildTimed(bench, dungeon, ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, bench.Files));
            string store = bench.Path + FineStorePaths.DirectorySuffix;
            var before = FineNativeBootstrap.RecordNames(File.ReadAllBytes(bench.Path), bench.Context);
            var shared = saved.Records.Where(record => File.Exists(System.IO.Path.Combine(store, record.Reference.Name))).ToArray();
            Assert.That(shared, Is.Not.Empty, "The new save uses records of the save on disk.");
            var writer = Writer(bench, opened); // The save was sound when it was opened. It is damaged while the game runs.
            foreach (var record in shared)
            {
                byte[] damaged = (byte[])record.Bytes.Clone();
                damaged[damaged.Length / 2] ^= 0x5a;
                File.WriteAllBytes(System.IO.Path.Combine(store, record.Reference.Name), damaged);
            }
            Assert.That(OpenHeld(bench.Path, bench.Files, bench.Context, bench.Profile).IsSuccess, Is.False, "The damaged save does not open.");
            Assert.That(writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Done), writer.Diagnostic);
            foreach (var record in shared) CollectionAssert.AreEqual(record.Bytes, File.ReadAllBytes(System.IO.Path.Combine(store, record.Reference.Name)));
            CollectionAssert.AreEquivalent(saved.Records.Select(record => record.Reference.Name).Union(before).Append(FineStorePaths.LockName),
                Directory.GetFiles(store).Select(System.IO.Path.GetFileName), "Only the records of this save and the one before, and the session lock, are left.");
            CollectionAssert.AreEqual(saved.Document, Reopen(bench).Session.GetCurrentBytes());
        }

        // A record that cannot be read any more is replaced from memory. One that another program holds is left alone: this
        // save fails, the old one stays, and the same save works when the file is free again.
        [Test, Timeout(600000)]
        public void H1FineTimedSaveReplacesAnUnreadableRecordAndWaitsForALockedOne()
        {
            var (bench, opened, dungeon) = BeforeARunIsSaved();
            string store = bench.Path + FineStorePaths.DirectorySuffix;
            var saved = BuildTimed(bench, dungeon, ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, bench.Files));
            string shared = System.IO.Path.Combine(store, saved.Records.First(record => File.Exists(System.IO.Path.Combine(store, record.Reference.Name))).Reference.Name);
            byte[] old = File.ReadAllBytes(bench.Path), record = File.ReadAllBytes(shared);
            var writer = Writer(bench, opened);
            using (new FileStream(shared, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.That(writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Failed), "Another program holds the record.");
            CollectionAssert.AreEqual(old, File.ReadAllBytes(bench.Path));
            CollectionAssert.AreEqual(record, File.ReadAllBytes(shared));
            bool replaced = false;
            bench.Files.Timed = (kind, path, starting) =>
            {
                if (path != shared) return;
                if (kind == "atomic replacement" && !starting) replaced = true;
                if (kind == "read" && starting && !replaced) throw new IOException("Test: a bad sector");
            };
            Assert.That(writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Done), writer.Diagnostic);
            Assert.That(replaced, Is.True);
            bench.Files.Timed = null;
            CollectionAssert.AreEqual(saved.Document, Reopen(bench).Session.GetCurrentBytes());
        }

        // Since step 8 what a party has seen is stored as areas, so its size depends on the floor and not on how much was seen.
        // The most that can be seen fits, and a place that the floor does not have is refused before it replaces a good save.
        [Test, Timeout(840000)]
        public void H1FineTheMostPlacesFitAndAnImpossibleOneNeverReplacesAGoodSave()
        {
            var bench = OccupiedRootBench.Build();
            bench.Admit(); bench.Observe(1);
            object Inside(FineNativeBootstrap.RunningDungeon of) => LiveParties(of.Core).First();
            HashSet<(string Actor, FineCell Anchor)> Places(FineNativeBootstrap.RunningDungeon of) =>
                PartyField<HashSet<(string Actor, FineCell Anchor)>>(Inside(of), "Explored");

            var opened = Reopen(bench);
            var writer = Writer(bench, opened);
            var dungeon = Proof(opened).Run();
            object visit = ((Array)typeof(FineDetachedForeground).GetField("openFloors", TimedAny).GetValue(dungeon.Core)).GetValue(0);
            var floor = PartyField<FineFloorGeometry>(visit, "Geometry");
            var all = Enumerable.Range(floor.Lowest.X, floor.Highest.X - floor.Lowest.X + 1).SelectMany(x =>
                Enumerable.Range(floor.Lowest.Y, floor.Highest.Y - floor.Lowest.Y + 1).Select(y => new FineCell(x, y))).Where(floor.Contains).ToArray();
            var members = PartyField<Gameplay.RunSimulation.ActualAdmittedRoster>(Inside(dungeon), "Roster").Members;
            foreach (var member in members) Places(dungeon).UnionWith(all.Select(cell => (member.Id, cell)));
            var saved = BuildTimed(bench, dungeon, writer.Head);
            int expedition = saved.Records.Where(r => r.Reference.Kind == FineRecordKind.Expedition).Max(r => r.Bytes.Length);
            TestContext.WriteLine($"PLACES {Places(dungeon).Count} of {members.Count()} members, record={expedition}");
            Assert.That(expedition * 2, Is.LessThan(FineRecordKind.MaximumBytes(FineRecordKind.Expedition, FineRootTestLimits.Production.Store)));
            Assert.That(writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Done), writer.Diagnostic);
            Assert.That(LargestExpedition(bench), Is.EqualTo(expedition), "What the long-play tests watch");
            opened = Reopen(bench);
            AssertSameDungeon(dungeon, Proof(opened).Run(), "the most places a save can hold");

            // One place that does not exist, through the running dungeon while it is paused.
            var live = GoLive(bench, opened, TimedSettings(interval: 60, unsaved: 120), new LiveClock(1));
            Assert.That(live.Pause(), Is.True, live.Diagnostic);
            string directory = System.IO.Path.GetDirectoryName(bench.Path);
            var good = DirectoryState(directory);
            Places((FineNativeBootstrap.RunningDungeon)typeof(FineLiveDungeon).GetField("running", TimedAny).GetValue(live))
                .Add((members.First().Id, new FineCell(floor.Highest.X + 1, floor.Highest.Y)));
            Assert.That(live.Pause(), Is.False, "The save is refused.");
            Assert.That(live.Diagnostic, Does.Contain(nameof(InvalidDataException)));
            AssertSameState(good, DirectoryState(directory));
            live.Dispose();
            CollectionAssert.AreEqual(good[System.IO.Path.GetFileName(bench.Path)], Reopen(bench).Session.GetCurrentBytes());
        }

        // ---- The running dungeon ----

        static FineLiveDungeon GoLive(OccupiedRootBench bench, NativeCanonicalSaveResult opened, TimedSaveSettings settings, LiveClock clock)
        {
            var live = opened.Session.NativeFineContinuation.BeginLive(settings, clock.Clock());
            Assert.That(live, Is.Not.Null);
            liveDungeons.Add(live);
            return live;
        }

        // A failed test must not leave its threads running into the next one.
        static readonly List<FineLiveDungeon> liveDungeons = new List<FineLiveDungeon>();

        [TearDown]
        public void StopLiveDungeons()
        {
            foreach (var live in liveDungeons) live.Dispose();
            liveDungeons.Clear();
        }

        static void Until(FineLiveDungeon live, Func<bool> condition, string what, double seconds = 60)
        {
            var watch = Stopwatch.StartNew();
            while (!condition())
            {
                live.Watch();
                Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(seconds), $"{what}: status={live.Status} stop={live.Stopped} {live.Diagnostic}");
                Thread.Sleep(2);
            }
        }

        static FineLiveDungeon.PlayerAction Do(FineLiveDungeon live, FineNativeBootstrap.PlayerActionKind kind, byte[] journal = null)
        {
            var action = live.Request(kind, journal, null, Paid);
            Until(live, () => action.State != FineLiveDungeon.ActionState.Waiting, kind.ToString());
            if (action.State == FineLiveDungeon.ActionState.Done) Until(live, () => action.Shown, "a picture with the action");
            return action;
        }

        // The real threaded path, with saves and player actions, against the same play on one thread (M8).
        [Test, Timeout(840000)]
        public void H1FineThreadedPlayWithSavesAndActionsEqualsTheSamePlayOnOneThread()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var script = BuildingScript(bench);
            string directory = System.IO.Path.GetDirectoryName(bench.Path);
            var before = DirectoryState(directory);
            var clock = new LiveClock(3);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 1), clock);
            var done = new List<(ScriptStep Step, FineLiveDungeon.PlayerAction Action, byte[] Journal)>();
            long start = live.Latest.At.Milliseconds;
            foreach (var step in script)
            {
                Until(live, () => live.Latest.At.Milliseconds >= start + step.Second * 1000L || live.Latest.OccupiedFloors.Count == 0, "time");
                for (int tries = 0; ; tries++)
                {
                    Assert.That(tries, Is.LessThan(2000), step.Kind + " was never allowed");
                    byte[] journal = step.Journal(live.Latest.Layout);
                    var action = Do(live, step.Kind, journal);
                    if (action.State == FineLiveDungeon.ActionState.Done) { done.Add((step, action, journal)); break; }
                    Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Refused), live.Diagnostic);
                    Thread.Sleep(30);
                }
            }
            int runs = live.Latest.FinishedRuns;
            Until(live, () => live.Latest.FinishedRuns > runs + 1, "two more finished runs", 200);
            int automatic = live.AutomaticSaves;
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(automatic, Is.GreaterThan(5));
            var threaded = Proof(Reopen(bench)).Run();

            RestoreDirectory(directory, before);
            var opened = Reopen(bench);
            var single = Proof(opened).Run();
            var head = ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, bench.Files);
            single.StartVisitors(() => Validated(bench, opened));
            foreach (var (step, action, journal) in done)
            {
                single.Advance(action.AppliedAt, () => BuildTimed(bench, single, head).Validated);
                single.Apply(step.Kind, journal, () => BuildTimed(bench, single, head).Validated);
                single.StartVisitors(() => BuildTimed(bench, single, head).Validated);
            }
            single.Advance(threaded.PlayedThrough, () => BuildTimed(bench, single, head).Validated);
            AssertSameDungeon(single, threaded, "threaded play");
            TestContext.WriteLine($"THREADED playedMs={threaded.PlayedThrough - start} automaticSaves={automatic} cancelled={live.CancelledSaves} runs={threaded.Core.NativeTerminalCount} " +
                "actionMs=" + string.Join(",", done.Select(d => ((d.Action.AnsweredAt - d.Action.RequestedAt) * 1000 / 3).ToString("F0"))));
        }

        // S1 and S2: an action stops an automatic save that has written nothing, and waiting actions share one save.
        [Test, Timeout(600000)]
        public void H1FinePlayerActionsGoFirstAndShareOneSave()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 1), new LiveClock(1));
            object Job() => typeof(FineLiveDungeon).GetField("job", TimedAny).GetValue(live);
            bool Building() { object job = Job(); return job != null && (bool)job.GetType().GetField("Automatic", TimedAny).GetValue(job) &&
                !(bool)job.GetType().GetField("Writing", TimedAny).GetValue(job) && !(bool)job.GetType().GetField("Finished", TimedAny).GetValue(job); }
            string layout = live.Latest.Layout;
            Until(live, Building, "an automatic save being built");
            string room = FirstRoom(bench);
            var first = live.Request(FineNativeBootstrap.PlayerActionKind.RoomContent, Journal(bench, layout, BuyItems(bench, bench.First, StarterItems(room)).Command(1)), null, Paid);
            Assert.That(first.MessageKey, Is.EqualTo("ui.living.save_pending").Or.Null);
            Until(live, () => first.State != FineLiveDungeon.ActionState.Waiting, "the action");
            Assert.That(first.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), first.Reason);
            Assert.That(live.CancelledSaves, Is.EqualTo(1), "The automatic save was stopped before it wrote anything.");

            // Three actions asked for together, while the dungeon thread cannot take them one by one.
            object gate = typeof(FineLiveDungeon).GetField("gate", TimedAny).GetValue(live);
            FineLiveDungeon.PlayerAction shell, admit, refused;
            lock (gate)
            {
                refused = live.Request(FineNativeBootstrap.PlayerActionKind.FloorActivation);
                shell = live.Request(FineNativeBootstrap.PlayerActionKind.FloorShell, null, null, Paid);
                admit = live.Request(FineNativeBootstrap.PlayerActionKind.ManualAdmission);
            }
            Until(live, () => admit.State != FineLiveDungeon.ActionState.Waiting, "three actions");
            Assert.That(refused.State, Is.EqualTo(FineLiveDungeon.ActionState.Refused), "One action the rules refuse is refused alone.");
            Assert.That(shell.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), shell.Reason);
            Assert.That(admit.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), admit.Reason);
            Assert.That(admit.AppliedAfter, Is.EqualTo(shell.AppliedAfter), "Both are in the same save.");
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            var opened = Reopen(bench);
            Assert.That(opened.Validation.State.Floors.Length, Is.EqualTo(2));
            Assert.That(OccupiedRootBench.ConfirmedExpeditions(Proof(opened).Run().Core).Count, Is.EqualTo(1));
        }

        // M2 and S3: what the player is told is what is on disk.
        [Test, Timeout(600000)]
        public void H1FinePlayerActionIsDoneNotDoneOrUnknownAsTheDiskSays()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120), new LiveClock(1));
            string room = FirstRoom(bench);
            byte[] Buy(FineRoomPurchase item) => Journal(bench, live.Latest.Layout, BuyItems(bench, bench.First, item).Command(1));
            var items = StarterItems(room);
            int failures = 0, allowed = 2;
            void Locked(string kind, string path, bool starting)
            { if (starting && kind == "atomic replacement" && path == bench.Path && failures < allowed) { failures++; throw new IOException("Test: locked"); } }

            // Two quick failures are retried without telling the player.
            bench.Files.Timed = Locked;
            var action = Do(live, FineNativeBootstrap.PlayerActionKind.RoomContent, Buy(items[0]));
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), live.Diagnostic);
            Assert.That(failures, Is.EqualTo(2));

            // A lasting failure: the action did not happen, on disk or in the dungeon.
            allowed = int.MaxValue; string layout = live.Latest.Layout; byte[] disk = File.ReadAllBytes(bench.Path);
            action = Do(live, FineNativeBootstrap.PlayerActionKind.RoomContent, Buy(items[1]));
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.NotSaved));
            Assert.That(action.MessageKey, Is.EqualTo("ui.living.save_not_done"));
            CollectionAssert.AreEqual(disk, File.ReadAllBytes(bench.Path));
            Assert.That(live.Status, Is.EqualTo(FineLiveDungeon.State.Running), "Play goes on.");
            Assert.That(live.Latest.Layout, Is.EqualTo(layout));
            bench.Files.Timed = null;

            foreach (bool replaced in new[] { true, false })
            {
                bool dead = false;
                bench.Files.Timed = (kind, path, starting) =>
                {
                    if (dead && starting) throw new IOException("Test: the drive is gone.");
                    if (kind == "atomic replacement" && path == bench.Path && starting != replaced) { dead = true; throw new IOException("Test: the drive is gone."); }
                };
                layout = live.Latest.Layout;
                action = Do(live, FineNativeBootstrap.PlayerActionKind.RoomContent, Buy(replaced ? items[1] : items[2]));
                Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Unknown), action.Reason);
                Assert.That(live.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.SaveUnknown));
                Assert.That(live.StopMessageKey, Is.EqualTo("ui.living.save_unknown"));
                Assert.That(live.Request(FineNativeBootstrap.PlayerActionKind.FloorShell, null, null, Paid).State, Is.EqualTo(FineLiveDungeon.ActionState.Refused));
                live.Retry(); Thread.Sleep(500);
                Assert.That(live.Status, Is.EqualTo(FineLiveDungeon.State.Stopped), "Still unknown.");
                bench.Files.Timed = null;
                live.Retry();
                Until(live, () => live.Status == FineLiveDungeon.State.Running, "retry");
                Assert.That(action.State, Is.EqualTo(replaced ? FineLiveDungeon.ActionState.Done : FineLiveDungeon.ActionState.NotSaved));
                Assert.That(live.Latest.Layout != layout, Is.EqualTo(replaced), "The dungeon shows what was saved.");
            }
            string final = live.Latest.Layout;
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(FineNativeBootstrap.LayoutIdentity(Reopen(bench).Session.GetCurrentBytes(), bench.Context), Is.EqualTo(final));
        }

        // M5: play never continues without being saved, whatever fails.
        [Test, Timeout(600000)]
        public void H1FinePlayStopsWithAMessageWhenSavingFailsAnEventFailsOrAThreadHangs()
        {
            var bench = OccupiedRootBench.Build();
            bench.Admit(); bench.Observe(1);
            var clock = new LiveClock(4);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 1, unsaved: 10, stall: 4), clock);
            Until(live, () => live.AutomaticSaves > 0, "a first save");

            bench.Files.Timed = (kind, path, starting) => { if (starting && kind == "durable write") throw new IOException("Test: disk full"); };
            Until(live, () => live.Status == FineLiveDungeon.State.Stopped, "the limit on unsaved play");
            Assert.That(live.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.SavesFail));
            Assert.That(live.StopMessageKey, Is.EqualTo("ui.living.save_stopped"));
            Thread.Sleep(200);
            var stoppedAt = live.Latest.At;
            Thread.Sleep(500);
            Assert.That(live.Latest.At, Is.EqualTo(stoppedAt), "No play while stopped.");
            bench.Files.Timed = null;
            live.Retry();
            Until(live, () => live.Status == FineLiveDungeon.State.Running, "retry after saving works again");

            // An event that always fails. The last good state is saved, and a retry stops again instead of looping.
            var core = ((FineNativeBootstrap.RunningDungeon)typeof(FineLiveDungeon).GetField("running", TimedAny).GetValue(live)).Core;
            var maximum = typeof(FineDetachedForeground).GetField("maximumEvents", TimedAny);
            object usual = maximum.GetValue(core);
            maximum.SetValue(core, 0);
            Until(live, () => live.Status == FineLiveDungeon.State.Stopped, "the failing event");
            Assert.That(live.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.EventFailed));
            Assert.That(live.StopMessageKey, Is.EqualTo("ui.living.play_stopped"));
            live.Retry();
            Until(live, () => live.Status == FineLiveDungeon.State.Running || live.Latest.At.CompareTo(stoppedAt) > 0, "retry");
            Until(live, () => live.Status == FineLiveDungeon.State.Stopped, "the same event again");
            maximum.SetValue(core, usual);
            live.Retry();
            Until(live, () => live.Status == FineLiveDungeon.State.Running, "retry after the cause is gone");

            // A save that never returns.
            using (var release = new ManualResetEventSlim())
            {
                bench.Files.Timed = (kind, path, starting) => { if (starting && kind == "durable write") release.Wait(); };
                Until(live, () => live.SavesSlowly, "the message that the game is still saving");
                // Play goes on until the limit on unsaved play. A slow drive is not taken for a failed thread.
                Until(live, () => live.Status == FineLiveDungeon.State.Stopped, "the save that never returns");
                Assert.That(live.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.SavesFail));
                Assert.That(live.StopMessageKey, Is.EqualTo("ui.living.save_stopped"));
                bench.Files.Timed = null;
                release.Set();
            }
            live.Retry();
            Until(live, () => live.Status == FineLiveDungeon.State.Running, "retry after the thread answers");
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Reopen(bench);
        }

        // Windows held every write for 8.8 seconds while it made a restore point (measured on 2026-12-25). A save that waits much
        // longer than the limit for a hung thread still ends well: play and the player's change are kept, and the player is told.
        [Test, Timeout(600000)]
        public void H1FineADriveThatAnswersLateLosesNothing([Values(false, true)] bool closing)
        {
            var bench = OccupiedRootBench.Build(single: true);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120, stall: 2, quit: 60, slow: 200), new LiveClock(4));
            using var release = new ManualResetEventSlim();
            using var held = new ManualResetEventSlim();
            bench.Files.Timed = (kind, path, starting) => { if (starting && kind == "durable write") { held.Set(); release.Wait(); } };
            string layout = live.Latest.Layout;
            var action = live.Request(FineNativeBootstrap.PlayerActionKind.RoomContent,
                Journal(bench, layout, BuyItems(bench, bench.First, StarterItems(FirstRoom(bench))[0]).Command(1)), null, Paid);
            Until(live, () => held.IsSet, "the write");
            Until(live, () => live.SavesSlowly, "the message that the game is still saving");
            if (closing) live.BeginClose();
            var watch = Stopwatch.StartNew();
            // Five times the limit for a thread that does not answer.
            Until(live, () => watch.Elapsed.TotalSeconds > 2.5, "the slow drive");
            Assert.That(live.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.None), live.Diagnostic);
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Waiting));
            if (closing) Assert.That(live.CloseFinished, Is.False, "The window waits for the save.");
            bench.Files.Timed = null;
            release.Set();
            Until(live, () => action.State != FineLiveDungeon.ActionState.Waiting, "the answer");
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), live.Diagnostic);
            Assert.That(live.SlowSave.Milliseconds, Is.GreaterThan(200), "The slow save is recorded.");
            if (closing)
            {
                Until(live, () => live.CloseFinished, "the last save");
                live.Resume(); // A window that comes to the front again starts no play now.
                var last = live.Latest.At;
                Thread.Sleep(200);
                Assert.That(live.Latest.At, Is.EqualTo(last));
            }
            else Until(live, () => !live.SavesSlowly, "a screen without the message");
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(live.SavesSlowly, Is.False);
            Assert.That(Reopen(bench).Validation.FinePublication.RoomPlacements.Count, Is.EqualTo(1));
        }

        // Longer than the limit for a hung thread, on the clock of the dungeon.
        static void Wait(FineLiveDungeon live, double seconds)
        {
            var watch = Stopwatch.StartNew();
            Until(live, () => watch.Elapsed.TotalSeconds > seconds, "the slow drive");
        }

        // The save has ended after a long wait, and the saver has not begun its next step yet (review 3, K2 a). Whatever moment the
        // game looks at, the long wait is not taken for a failed thread.
        [Test, Timeout(600000)]
        public void H1FineASlowSaveThatHasJustEndedIsNoFailedThread()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var clock = new LiveClock(4);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120, stall: 2, slow: 200), clock);
            using var release = new ManualResetEventSlim();
            using var held = new ManualResetEventSlim();
            using var ended = new ManualResetEventSlim();
            using var seen = new ManualResetEventSlim();
            bench.Files.Timed = (kind, path, starting) => { if (starting && kind == "durable write") { held.Set(); release.Wait(); } };
            var action = live.Request(FineNativeBootstrap.PlayerActionKind.RoomContent,
                Journal(bench, live.Latest.Layout, BuyItems(bench, bench.First, StarterItems(FirstRoom(bench))[0]).Command(1)), null, Paid);
            Until(live, () => held.IsSet, "the write");
            Wait(live, 1.5);
            clock.AtSaver = () => { ended.Set(); seen.Wait(5000); };
            bench.Files.Timed = null;
            release.Set();
            Until(live, () => ended.IsSet, "the end of the save");
            for (int look = 0; look < 5; look++) { live.Watch(); Thread.Sleep(10); }
            var stopped = live.Stopped;
            clock.AtSaver = null;
            seen.Set();
            Assert.That(stopped, Is.EqualTo(FineLiveDungeon.StopReason.None), live.Diagnostic);
            Until(live, () => action.State != FineLiveDungeon.ActionState.Waiting, "the answer");
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), live.Diagnostic);
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(Reopen(bench).Validation.FinePublication.RoomPlacements.Count, Is.EqualTo(1));
        }

        // The draft of a saved action is deleted on the thread of the dungeon, and that waits for the drive too (review 3, K2 b).
        [Test, Timeout(600000)]
        public void H1FineADraftThatIsDeletedSlowlyIsNoFailedThread()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var opened = Reopen(bench);
            var store = DetachedCanonicalWriteAuthority.OpenFineRoomContentDraft(bench.Path, bench.Files, opened.Session, bench.Context, bench.Profile);
            var live = GoLive(bench, opened, TimedSettings(interval: 60, unsaved: 120, stall: 2, slow: 200), new LiveClock(4));
            byte[] empty = Journal(bench, live.Latest.Layout);
            var draft = DungeonDraftFormat.Parse(empty);
            draft.PrefixSequence = 1; draft.Commands = new[] { BuyItems(bench, bench.First, StarterItems(FirstRoom(bench))[0]).Command(1) };
            byte[] journal = DungeonDraftFormat.Encode(draft);
            Assert.That(store.Write(null, empty) && store.Write(empty, journal), Is.True);
            using var release = new ManualResetEventSlim();
            using var held = new ManualResetEventSlim();
            bench.Files.Timed = (kind, path, starting) => {
                if (starting && kind == "evidence retirement" && path.Contains(".draft-")) { held.Set(); release.Wait(); } };
            var action = live.Request(FineNativeBootstrap.PlayerActionKind.RoomContent, journal, store, Paid);
            Until(live, () => held.IsSet, "the draft");
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), "It is saved already.");
            Wait(live, 1.5);
            Assert.That(live.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.None), live.Diagnostic);
            Assert.That(live.SavesSlowly, Is.True, "The player is told that the game is still saving.");
            bench.Files.Timed = null;
            release.Set();
            Until(live, () => action.Shown && !live.SavesSlowly, "a picture with the action");
            Assert.That(store.HasRetainedEvidence, Is.False, "The draft is gone.");
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(Reopen(bench).Validation.FinePublication.RoomPlacements.Count, Is.EqualTo(1));
        }

        // Finding out what is on disk after an unknown save waits for the drive as well (review 3, K2 c). The reason that play has
        // stopped stays the true one, the player is told that it takes long, and the action gets its true result.
        [Test, Timeout(600000)]
        public void H1FineAnUnknownSaveThatIsSettledSlowlyIsNoFailedThread([Values] bool closing)
        {
            var bench = OccupiedRootBench.Build(single: true);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120, stall: 2, slow: 200), new LiveClock(4));
            bool dead = false;
            bench.Files.Timed = (kind, path, starting) => {
                if (dead && starting) throw new IOException("Test: the drive is gone.");
                if (kind != "atomic replacement" || path != bench.Path || starting) return;
                dead = true;
                throw new IOException("Test: the drive is gone.");
            };
            var action = live.Request(FineNativeBootstrap.PlayerActionKind.RoomContent,
                Journal(bench, live.Latest.Layout, BuyItems(bench, bench.First, StarterItems(FirstRoom(bench))[0]).Command(1)), null, Paid);
            Until(live, () => live.Status == FineLiveDungeon.State.Stopped, "the unknown save");
            Assert.That(live.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.SaveUnknown), live.Diagnostic);
            using var release = new ManualResetEventSlim();
            using var held = new ManualResetEventSlim();
            bench.Files.Timed = (kind, path, starting) => {
                if (starting && Thread.CurrentThread.Name == "Native dungeon saver") { held.Set(); release.Wait(); } };
            if (closing) live.BeginClose(); else live.Retry();
            Until(live, () => held.IsSet, "the saver to look at the disk");
            Until(live, () => live.SavesSlowly, "the message that the game is still saving");
            Wait(live, 1.5);
            Assert.That(live.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.SaveUnknown), live.Diagnostic);
            Assert.That(typeof(FineLiveDungeon).GetField("writing", TimedAny).GetValue(live), Is.EqualTo(1), "The saver says that it waits for the drive.");
            bench.Files.Timed = null;
            release.Set();
            if (closing) Until(live, () => live.CloseFinished, "the last save");
            else { Until(live, () => live.Status == FineLiveDungeon.State.Running, "retry"); Wait(live, 1.5); }
            Assert.That(live.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.None), live.Diagnostic);
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Done));
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(Reopen(bench).Validation.FinePublication.RoomPlacements.Count, Is.EqualTo(1));
        }

        // The window waits for the last save with a message, for the configured time. After that nothing waits once more with a
        // window that does not answer (review 3, K3), whether the drive says nothing or refuses.
        [Test, Timeout(600000)]
        public void H1FineClosingWaitsOnlyOnce([Values("no answer", "refusal")] string drive)
        {
            var bench = OccupiedRootBench.Build(single: true);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120, quit: 5), new LiveClock(1));
            using var release = new ManualResetEventSlim();
            bench.Files.Timed = (kind, path, starting) => {
                if (!starting || kind != "durable write") return;
                if (drive == "refusal") throw new IOException("Test: disk full");
                release.Wait();
            };
            var watch = Stopwatch.StartNew();
            live.BeginClose();
            Until(live, () => live.CloseFinished, "the end of the waiting");
            if (drive == "no answer") Assert.That(watch.Elapsed.TotalSeconds, Is.GreaterThan(4.5));
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(7));
            // The game ends now. Only the two threads get a moment to end.
            watch.Restart();
            Assert.That(live.Close(), Is.False, "It says that the last moments are not saved.");
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(3.5));
            bench.Files.Timed = null;
            release.Set();
        }

        // Once the game is closing, a pause neither waits, nor starts a save, nor takes the closing back (review 3, N3).
        [Test, Timeout(600000)]
        public void H1FineAPauseWhileClosingChangesNothing([Values("no answer", "refusal", "saved")] string drive)
        {
            var bench = OccupiedRootBench.Build(single: true);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120, quit: 4), new LiveClock(1));
            Until(live, () => live.Latest.At.Milliseconds > 1500, "some play");
            using var release = new ManualResetEventSlim();
            int writes = 0;
            bench.Files.Timed = (kind, path, starting) => {
                if (!starting || kind != "durable write") return;
                Interlocked.Increment(ref writes);
                if (drive == "refusal") throw new IOException("Test: disk full");
                if (drive == "no answer") release.Wait();
            };
            void ChangeWindow()
            {
                var watch = Stopwatch.StartNew();
                bool saved = live.ClosedSaved;
                Assert.That(live.Pause(), Is.EqualTo(saved)); live.Resume(); live.Pause();
                Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(.5), "Nothing waits.");
            }
            live.BeginClose();
            if (drive == "no answer") ChangeWindow();
            Until(live, () => live.CloseFinished, "the end of the waiting");
            int before = Volatile.Read(ref writes);
            ChangeWindow();
            Wait(live, 1);
            Assert.That(Volatile.Read(ref writes), Is.EqualTo(before), "No new save.");
            Assert.That(live.CloseFinished, Is.True); Assert.That(live.ClosedSaved, Is.EqualTo(drive == "saved"));
            bench.Files.Timed = null;
            release.Set();
            if (drive == "refusal") live.CloseAgain();
            Until(live, () => live.ClosedSaved, "the last save");
            Assert.That(live.Close(), Is.True, live.Diagnostic);
        }

        // The player tries the last save once more: after a refusal, and while the drive still says nothing.
        [Test, Timeout(600000)]
        public void H1FineTheLastSaveCanBeTriedAgain([Values("no answer", "late answer", "refusal")] string drive)
        {
            var bench = OccupiedRootBench.Build(single: true);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120, quit: 3), new LiveClock(1));
            Until(live, () => live.Latest.At.Milliseconds > 1500, "some play");
            using var release = new ManualResetEventSlim();
            bench.Files.Timed = (kind, path, starting) => {
                if (!starting || kind != "durable write") return;
                if (drive == "refusal") throw new IOException("Test: disk full");
                release.Wait();
            };
            live.BeginClose();
            Until(live, () => live.CloseFinished, "the end of the waiting");
            Assert.That(live.ClosedSaved, Is.False);
            Assert.That(live.CanCloseAgain, Is.True);
            Assert.That(live.UnsavedSeconds, Is.GreaterThan(1));
            if (drive != "late answer") live.CloseAgain();
            if (drive == "refusal") Until(live, () => live.CloseFinished, "the second refusal");
            else if (drive == "no answer") Assert.That(live.CloseFinished, Is.False, "It waits once more.");
            Assert.That(live.ClosedSaved, Is.False);
            bench.Files.Timed = null;
            release.Set();
            if (drive == "refusal") live.CloseAgain();
            Until(live, () => live.ClosedSaved, "the last save");
            Assert.That(live.CloseFinished, Is.True);
            Assert.That(live.UnsavedSeconds, Is.Zero);
            var reached = live.Latest.At.Milliseconds;
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(Proof(Reopen(bench)).Run().PlayedThrough, Is.GreaterThanOrEqualTo(reached), "Nothing that the player saw is lost.");
        }

        // From the moment the dungeon runs it is the only writer: the lease of the same open save is refused, also with a
        // draft that was complete before, and the dungeon cannot be started twice.
        [Test, Timeout(600000)]
        public void H1FineStartingTheDungeonEndsEveryOtherWriterAtOnce()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var opened = Reopen(bench);
            var lease = opened.Session.NativeFineContinuation;
            var change = BuyItems(bench, bench.First, StarterItems(FirstRoom(bench)));
            byte[] draft = Journal(bench, FineNativeBootstrap.LayoutIdentity(opened.Session.GetCurrentBytes(), bench.Context), change.Command(1));
            Assert.That(lease.PreviewRoomContent(change), Is.Not.Null);
            byte[] disk = File.ReadAllBytes(bench.Path);
            var live = GoLive(bench, opened, TimedSettings(interval: 60, unsaved: 120), new LiveClock(1));
            Assert.That(live.AutomaticSaves, Is.Zero, "No save of the running dungeon has replaced the opened one yet.");
            Assert.That(DetachedCanonicalWriteAuthority.CommitFineAction(bench.Path, bench.Files, opened.Session, bench.Context, bench.Profile,
                FineNativeBootstrap.PlayerActionKind.RoomContent, draft, Paid).Reason, Is.EqualTo(TransactionalDungeonDraft.StaleReason));
            Assert.That(DetachedCanonicalWriteAuthority.CommitFineAction(bench.Path, bench.Files, opened.Session, bench.Context, bench.Profile,
                FineNativeBootstrap.PlayerActionKind.ManualAdmission).Reason, Is.EqualTo(TransactionalDungeonDraft.StaleReason));
            Assert.Throws<InvalidDataException>(() => lease.PreviewRoomContent(change));
            Assert.That(lease.BeginLive(TimedSettings(), new LiveClock(1).Clock()), Is.Null, "A second running dungeon");
            CollectionAssert.AreEqual(disk, File.ReadAllBytes(bench.Path));

            long at = live.Latest.At.Milliseconds;
            Until(live, () => live.Latest.At.Milliseconds > at || live.Latest.OccupiedFloors.Count == 0, "play goes on");
            var action = Do(live, FineNativeBootstrap.PlayerActionKind.RoomContent,
                Journal(bench, live.Latest.Layout, BuyItems(bench, bench.First, StarterItems(FirstRoom(bench))).Command(1)));
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), action.Reason);
            Assert.That(live.Status, Is.EqualTo(FineLiveDungeon.State.Running));
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(Reopen(bench).Validation.FinePublication.RoomPlacements.Count, Is.EqualTo(3));
        }

        // The disk stalls, so that play stops for the hung thread, and the save then ends unknown. Retry settles what is on
        // disk first, and the action gets its true result.
        [Test, Timeout(600000)]
        public void H1FineAHangThatEndsInAnUnknownSaveIsSettledByRetry()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120, stall: 4), new LiveClock(4));
            var items = StarterItems(FirstRoom(bench));
            foreach (bool landed in new[] { true, false })
            {
                string layout = live.Latest.Layout;
                using var release = new ManualResetEventSlim();
                bool dead = false;
                bench.Files.Timed = (kind, path, starting) =>
                {
                    if (dead && starting) throw new IOException("Test: the drive is gone.");
                    if (dead || kind != "atomic replacement" || path != bench.Path || starting == landed) return;
                    release.Wait();
                    dead = true;
                    throw new IOException("Test: the drive is gone.");
                };
                var action = live.Request(FineNativeBootstrap.PlayerActionKind.RoomContent,
                    Journal(bench, layout, BuyItems(bench, bench.First, items[landed ? 0 : 1]).Command(1)), null, Paid);
                Until(live, () => live.Status == FineLiveDungeon.State.Stopped, "the hung thread");
                Assert.That(live.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.ThreadFailed));
                Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Waiting));
                release.Set();
                Until(live, () => action.State != FineLiveDungeon.ActionState.Waiting, "an answer");
                Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Unknown));
                Assert.That(live.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.ThreadFailed), "The first reason stays.");
                bench.Files.Timed = null;
                live.Retry();
                Until(live, () => live.Status == FineLiveDungeon.State.Running, "retry");
                Assert.That(action.State, Is.EqualTo(landed ? FineLiveDungeon.ActionState.Done : FineLiveDungeon.ActionState.NotSaved));
                Until(live, () => action.Shown == landed && live.Latest.Layout != layout == landed, "the dungeon shows what was saved");
            }
            Assert.That(Do(live, FineNativeBootstrap.PlayerActionKind.ManualAdmission).State, Is.EqualTo(FineLiveDungeon.ActionState.Done).Or.EqualTo(FineLiveDungeon.ActionState.Refused));
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(Reopen(bench).Validation.FinePublication.RoomPlacements.Count, Is.EqualTo(1));
        }

        // An error that no rule expects stops play with a message. Everyone who waits gets a true answer, and the dungeon
        // thread stays alive, so Retry works. An action whose save is on disk is done, whatever fails after it.
        [Test, Timeout(600000)]
        public void H1FineAnUnexpectedErrorAnswersEveryoneAndRetryWorks()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var clock = new LiveClock(1);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120), clock);
            var items = StarterItems(FirstRoom(bench));
            byte[] Buy(FineRoomPurchase item) => Journal(bench, live.Latest.Layout, BuyItems(bench, bench.First, item).Command(1));
            object gate = typeof(FineLiveDungeon).GetField("gate", TimedAny).GetValue(live);
            void AssertStopped()
            {
                Until(live, () => live.Status == FineLiveDungeon.State.Stopped, "the error");
                Assert.That(live.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.EventFailed), live.Diagnostic);
                Assert.That(live.StopMessageKey, Is.EqualTo("ui.living.play_stopped"));
                Assert.That(live.Diagnostic, Does.Contain("Exception"));
            }
            void Again() { live.Retry(); Until(live, () => live.Status == FineLiveDungeon.State.Running, "retry"); }

            // Before the save: nothing was written.
            byte[] disk = File.ReadAllBytes(bench.Path);
            clock.WallFails = true;
            var action = Do(live, FineNativeBootstrap.PlayerActionKind.RoomContent, Buy(items[0]));
            AssertStopped();
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.NotSaved));
            CollectionAssert.AreEqual(disk, File.ReadAllBytes(bench.Path));
            var preview = live.Preview(BuyItems(bench, bench.First, items[0]));
            Until(live, () => preview.Done, "a preview while stopped");
            Assert.That(preview.Effect, Is.Not.Null, preview.Reason);
            clock.WallFails = false;
            Again();

            // In a preview, with another preview and an action waiting behind it.
            var broken = new FineLiveDungeon.PreviewRequest(new DungeonDraftCommand[] { null });
            FineLiveDungeon.PreviewRequest second;
            lock (gate)
            {
                ((List<FineLiveDungeon.PreviewRequest>)typeof(FineLiveDungeon).GetField("previews", TimedAny).GetValue(live)).Add(broken);
                second = live.Preview(BuyItems(bench, bench.First, items[0]));
                action = live.Request(FineNativeBootstrap.PlayerActionKind.RoomContent, Buy(items[0]), null, Paid);
            }
            Until(live, () => broken.Done && second.Done && action.State != FineLiveDungeon.ActionState.Waiting, "three answers");
            AssertStopped();
            Assert.That((broken.Reason, second.Reason), Is.EqualTo((FineLiveReason.Stopped, FineLiveReason.Stopped)));
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.NotSaved));
            Again();

            // After the save: the action is done, and the picture follows when play works again.
            string layout = live.Latest.Layout;
            bench.Files.Timed = (kind, path, starting) =>
            { if (!starting && kind == "atomic replacement" && path == bench.Path + ".fine-input.receipt") clock.TimeFails = true; };
            action = live.Request(FineNativeBootstrap.PlayerActionKind.RoomContent, Buy(items[0]), null, Paid);
            Until(live, () => action.State != FineLiveDungeon.ActionState.Waiting, "the action");
            AssertStopped();
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), "Its save is on disk.");
            Assert.That(File.ReadAllBytes(bench.Path), Is.Not.EqualTo(disk));
            bench.Files.Timed = null;
            clock.TimeFails = false;
            Again();
            Until(live, () => action.Shown, "a picture with the action");
            Assert.That(live.Latest.Layout, Is.Not.EqualTo(layout));

            action = Do(live, FineNativeBootstrap.PlayerActionKind.RoomContent, Buy(items[1]));
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), action.Reason);
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(Reopen(bench).Validation.FinePublication.RoomPlacements.Count, Is.EqualTo(2));
        }

        // A click that the rules refuse does not cost the player a save: the automatic save that made way starts again.
        [Test, Timeout(600000)]
        public void H1FineARefusedActionDoesNotDelayTheAutomaticSave()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var clock = new LiveClock(1);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 50, unsaved: 120), clock);
            object gate = typeof(FineLiveDungeon).GetField("gate", TimedAny).GetValue(live);
            object Job() => typeof(FineLiveDungeon).GetField("job", TimedAny).GetValue(live);
            bool Flag(object job, string name) => (bool)job.GetType().GetField(name, TimedAny).GetValue(job);
            for (int tries = 0; live.CancelledSaves == 0; tries++)
            {
                Assert.That(tries, Is.LessThan(20), "No automatic save was caught while it was being built.");
                clock.Jump(50);
                FineLiveDungeon.PlayerAction refused = null;
                Until(live, () =>
                {
                    lock (gate)
                    {
                        object job = Job();
                        if (job != null && Flag(job, "Automatic") && !Flag(job, "Writing")) refused = live.Request(FineNativeBootstrap.PlayerActionKind.FloorActivation);
                    }
                    return refused != null;
                }, "an automatic save being built");
                Until(live, () => refused.State != FineLiveDungeon.ActionState.Waiting, "the refusal");
                Assert.That(refused.State, Is.EqualTo(FineLiveDungeon.ActionState.Refused));
            }
            int saves = live.AutomaticSaves;
            Until(live, () => live.AutomaticSaves > saves, "the automatic save that made way", 15);
            Assert.That(live.Close(), Is.True, live.Diagnostic);
        }

        // A second click and a preview wait while the disk hangs, and Retry is pressed before it answers. Everyone gets an answer.
        [Test, Timeout(600000)]
        public void H1FineRetryAfterAHangAnswersEveryoneWhoWaited()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120, stall: 4), new LiveClock(4));
            var items = StarterItems(FirstRoom(bench));
            string layout = live.Latest.Layout;
            FineLiveDungeon.PlayerAction Buy(int item) => live.Request(FineNativeBootstrap.PlayerActionKind.RoomContent,
                Journal(bench, layout, BuyItems(bench, bench.First, items[item]).Command(1)), null, Paid);
            using (var release = new ManualResetEventSlim())
            using (var hangs = new ManualResetEventSlim())
            {
                bench.Files.Timed = (kind, path, starting) => { if (starting && kind == "durable write" && !release.IsSet) { hangs.Set(); release.Wait(); } };
                var first = Buy(0);
                Assert.That(hangs.Wait(30000), Is.True, "The disk hangs.");
                var second = Buy(1);
                var preview = live.Preview(BuyItems(bench, bench.First, items[2]));
                Until(live, () => live.Status == FineLiveDungeon.State.Stopped, "the hung thread");
                Assert.That((first.State, second.State, preview.Done), Is.EqualTo((FineLiveDungeon.ActionState.Waiting, FineLiveDungeon.ActionState.Waiting, false)));
                live.Retry();
                release.Set();
                Until(live, () => live.Status == FineLiveDungeon.State.Running, "retry");
                Until(live, () => second.State != FineLiveDungeon.ActionState.Waiting && preview.Done, "an answer for everyone", 10);
                Assert.That(first.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), "Its save ended well.");
                Assert.That((second.State, second.Reason), Is.EqualTo((FineLiveDungeon.ActionState.Refused, FineLiveReason.Stopped)));
                Assert.That((preview.Effect, preview.Reason), Is.EqualTo(((FineNativeRoomContent.Effect)null, FineLiveReason.Stopped)));
            }
            bench.Files.Timed = null;
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(Reopen(bench).Validation.FinePublication.RoomPlacements.Count, Is.EqualTo(1));
        }

        // Another program swaps the save file and puts the old one back. An action asked for in between was never saved, so
        // Retry says so, although the last good save is on disk again.
        [Test, Timeout(600000)]
        public void H1FineASwappedAndRestoredSaveNeverMakesAnUnsavedActionDone()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120), new LiveClock(1));
            var items = StarterItems(FirstRoom(bench));
            byte[] Buy(int item) => Journal(bench, live.Latest.Layout, BuyItems(bench, bench.First, items[item]).Command(1));
            Assert.That(Do(live, FineNativeBootstrap.PlayerActionKind.RoomContent, Buy(0)).State, Is.EqualTo(FineLiveDungeon.ActionState.Done), live.Diagnostic);
            string layout = live.Latest.Layout;
            byte[] good = File.ReadAllBytes(bench.Path);

            File.WriteAllBytes(bench.Path, new byte[] { 1, 2, 3 });
            var action = Do(live, FineNativeBootstrap.PlayerActionKind.RoomContent, Buy(1));
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Unknown));
            Assert.That(live.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.SaveUnknown));
            File.WriteAllBytes(bench.Path, good);
            bench.Files.Timed = (kind, path, starting) => { if (starting && kind == "durable write") throw new IOException("Test: disk full"); };
            live.Retry();
            Until(live, () => action.State != FineLiveDungeon.ActionState.Unknown, "the true result");
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.NotSaved));
            CollectionAssert.AreEqual(good, File.ReadAllBytes(bench.Path));
            bench.Files.Timed = null;
            live.Retry();
            Until(live, () => live.Status == FineLiveDungeon.State.Running, "retry when saving works again");
            Assert.That(live.Latest.Layout, Is.EqualTo(layout));
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(Reopen(bench).Validation.FinePublication.RoomPlacements.Count, Is.EqualTo(1));
        }

        static void AssertPlayerText(string reason) => Assert.That(System.Text.RegularExpressions.Regex.IsMatch(
            File.ReadAllText("Assets/_Project/Data/Bootstrap/string_table_en.json"), "\"key\"\\s*:\\s*\"" + System.Text.RegularExpressions.Regex.Escape(reason) +
                "\"\\s*,\\s*\"text\"\\s*:\\s*\"[^\"]+\""), Is.True, reason);

        // While the dungeon runs, its save cannot be opened again, made again or deleted, and a second opening from before the
        // start cannot write either. The player gets a reason with text. When the dungeon has closed, all of it works again.
        [Test, Timeout(600000)]
        public void H1FineARunningDungeonsSaveCannotBeOpenedCreatedOrDeleted()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var opened = Reopen(bench);
            var other = Reopen(bench).Session.NativeFineContinuation;
            Assert.That(other.IsCurrent, Is.True);
            var live = GoLive(bench, opened, TimedSettings(interval: 60, unsaved: 120), new LiveClock(1));
            string directory = System.IO.Path.GetDirectoryName(bench.Path);
            var before = DirectoryState(directory);
            var store = Held(bench.Path, bench.Files);
            Assert.That(store.IsHeld, Is.True);
            Assert.That(OpenHeld(bench.Path, bench.Files, bench.Context, bench.Profile).Reason, Is.EqualTo(FineStoreReason.DungeonRunning));
            Assert.That(DetachedCanonicalWriteAuthority.PublishFineBootstrapCreation(bench.Path, bench.Files, before[System.IO.Path.GetFileName(bench.Path)],
                bench.Context, bench.Profile, store).Reason, Is.EqualTo(FineStoreReason.DungeonRunning));
            Assert.That(DetachedCanonicalWriteAuthority.DeleteFineFolderSet(bench.Path, bench.Files, bench.Context, bench.Profile, store),
                Is.EqualTo(FineStoreReason.DungeonRunning));
            Assert.That(DetachedCanonicalWriteAuthority.ResumeFineFolderSetDeletion(bench.Path, bench.Files, FineRootTestLimits.Production.Store, bench.Profile, store),
                Is.EqualTo(FineStoreReason.DungeonRunning));
            Assert.That(other.IsCurrent, Is.False);
            Assert.That(other.BeginLive(TimedSettings(), new LiveClock(1).Clock()), Is.Null, "A second running dungeon");
            AssertSameState(before, DirectoryState(directory));
            AssertPlayerText(FineStoreReason.DungeonRunning);

            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(store.DungeonRunning, Is.False);
            opened = Reopen(bench);
            live = GoLive(bench, opened, TimedSettings(interval: 60, unsaved: 120), new LiveClock(1));
            Assert.That(live.Close(), Is.True, live.Diagnostic);
        }

        // The disk hangs, the player closes the dungeon, and the saver is still waiting. The save stays locked until that
        // thread has ended: opening it answers at once with a reason, also for a new session, and works afterwards.
        [Test, Timeout(600000)]
        public void H1FineASaveStaysClosedUntilAHungSaverHasEnded()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120, quit: 2), new LiveClock(1));
            using var release = new ManualResetEventSlim();
            bench.Files.Timed = (kind, path, starting) => { if (starting && kind == "durable write") release.Wait(); };
            var watch = Stopwatch.StartNew();
            Assert.That(live.Close(), Is.False, "The last save hangs.");
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(10), "Closing gives up waiting.");
            Assert.That(live.Status, Is.EqualTo(FineLiveDungeon.State.Closed));

            void Refused(string reason, Func<string> open)
            {
                var asked = Stopwatch.StartNew();
                Assert.That(open(), Is.EqualTo(reason));
                Assert.That(asked.Elapsed.TotalSeconds, Is.LessThan(1), "The answer comes at once.");
                AssertPlayerText(reason);
            }
            var store = Held(bench.Path, bench.Files);
            Refused(FineStoreReason.DungeonRunning, () => OpenHeld(bench.Path, bench.Files, bench.Context, bench.Profile).Reason);
            Release(bench.Path); // The session ends too, as when the player leaves the save.
            Assert.That((store.IsHeld, store.DungeonRunning), Is.EqualTo((false, true)));
            string Acquire()
            {
                try { using (FineStoreSession.Acquire(bench.Path, bench.Files)) return null; }
                catch (FineStoreException error) { return error.Reason; }
            }
            Refused(FineStoreReason.InUse, Acquire);

            release.Set();
            for (var wait = Stopwatch.StartNew(); store.DungeonRunning; Thread.Sleep(5)) Assert.That(wait.Elapsed.TotalSeconds, Is.LessThan(30));
            bench.Files.Timed = null;
            Assert.That(Acquire(), Is.Null, "The lock is free when the last thread has ended.");
            Reopen(bench);
        }

        // The record folder is full when a save is opened. Until its first own save works, cleaning it never deletes a record
        // that the opened save needs, whether the dungeon runs or a single action is saved.
        [Test, Timeout(600000)]
        public void H1FineCleaningAFullFolderKeepsEveryRecordOfASaveJustOpened()
        {
            var bench = OccupiedRootBench.Build(single: true);
            string folder = bench.Path + FineStorePaths.DirectorySuffix;
            int limit = FineRootTestLimits.Production.Store.StoreFiles;
            var opened = Reopen(bench);
            byte[] document = File.ReadAllBytes(bench.Path);
            var needed = FineNativeBootstrap.RecordNames(document, bench.Context).ToDictionary(name => name, name => File.ReadAllBytes(System.IO.Path.Combine(folder, name)));
            Assert.That(needed.Count, Is.GreaterThan(5));
            void Fill() { for (int i = 0; i < limit + 20; i++) File.WriteAllBytes(System.IO.Path.Combine(folder, i.ToString("x64")), new byte[] { 1 }); }
            int refusals = 0;
            void AssertKept(string when)
            {
                Assert.That(refusals, Is.GreaterThan(0), when + ": the records were written, the receipt was not.");
                Assert.That(Directory.GetFiles(folder).Length, Is.LessThan(limit), when + ": the folder was cleaned.");
                foreach (var pair in needed) CollectionAssert.AreEqual(pair.Value, File.ReadAllBytes(System.IO.Path.Combine(folder, pair.Key)), when);
                CollectionAssert.AreEqual(document, File.ReadAllBytes(bench.Path), when);
                refusals = 0;
            }
            bench.Files.Timed = (kind, path, starting) =>
            { if (starting && kind == "durable write" && path.EndsWith(".fine-input.prepare", StringComparison.Ordinal)) { refusals++; throw new IOException("Test: no receipt"); } };

            Fill();
            Assert.That(CommitDraft(bench.Path, bench.Files, opened, bench.Context, bench.Profile, FineNativeBootstrap.PlayerActionKind.RoomContent,
                BuyItems(bench, bench.First, StarterItems(FirstRoom(bench))).Command(1), Paid).IsSuccess, Is.False);
            AssertKept("one action");
            Fill();
            var live = GoLive(bench, opened, TimedSettings(interval: 1, unsaved: 120), new LiveClock(2));
            Until(live, () => Volatile.Read(ref refusals) > 1, "two failed saves");
            live.Dispose();
            AssertKept("the running dungeon");
            bench.Files.Timed = null;
            CollectionAssert.AreEqual(document, Reopen(bench).Session.GetCurrentBytes());
        }

        // M6: a clock that moves back blocks nothing and earns nothing; time beyond the lag limit is gone. Pause and quit
        // save at once.
        [Test, Timeout(600000)]
        public void H1FineClockChangesAndDroppedTimeNeitherBlockNorEarnAndPauseAndQuitSave()
        {
            var bench = OccupiedRootBench.Build();
            bench.Admit(); bench.Observe(1);
            var clock = new LiveClock(1) { WallSeconds = 5000 };
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 1, lag: 1000), clock);
            FineAcceptedInputReceipt Receipt() => ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, bench.Files);
            Until(live, () => live.AutomaticSaves > 0, "a first save");
            Assert.That(live.Pause(), Is.True, live.Diagnostic);
            Assert.That(live.Status, Is.EqualTo(FineLiveDungeon.State.Paused));
            Assert.That(Receipt().Wall.Seconds, Is.EqualTo(5000));
            Assert.That(Receipt().Processed, Is.EqualTo(live.Latest.At).Or.GreaterThan(live.Latest.At));
            long paused = Receipt().Accepted;

            // The clock moves back an hour while paused, and a minute of internal time passes.
            Interlocked.Exchange(ref clock.WallSeconds, 1400);
            clock.Jump(60);
            Thread.Sleep(100);
            live.Resume();
            var action = Do(live, FineNativeBootstrap.PlayerActionKind.ManualAdmission);
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Done).Or.EqualTo(FineLiveDungeon.ActionState.Refused), live.Diagnostic);
            int saves = live.AutomaticSaves;
            Until(live, () => live.AutomaticSaves > saves + 1, "saves under the earlier clock");
            Assert.That(Receipt().Wall.Seconds, Is.EqualTo(5000), "The saved wall time never moves back.");
            Assert.That(Receipt().Accepted - paused, Is.LessThan(30000), "Time spent paused is not played.");

            // A minute passes at once, as when the game cannot keep up. At most the lag limit of it is played.
            long at = live.Latest.At.Milliseconds; double seconds = clock.Seconds;
            Interlocked.Exchange(ref clock.WallSeconds, 5100);
            clock.Jump(60);
            Until(live, () => live.Latest.At.Milliseconds > at + 1500, "play");
            Assert.That(live.Latest.At.Milliseconds - at, Is.LessThan((clock.Seconds - seconds - 60) * 1000 + 1200), "The rest is dropped.");
            saves = live.AutomaticSaves;
            Until(live, () => live.AutomaticSaves > saves + 1, "saves after the gap");
            Assert.That(Receipt().Wall.Seconds, Is.EqualTo(5100), "The save holds the real wall time, so the dropped time is not absence later.");
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(live.Status, Is.EqualTo(FineLiveDungeon.State.Closed));
            Assert.That(Proof(Reopen(bench)).Run().PlayedThrough, Is.GreaterThanOrEqualTo(live.Latest.At.Milliseconds));
        }

        // M4: a draft stays usable across timed saves, a crash and a change of settings.
        [Test, Timeout(600000)]
        public void H1FineAnOpenDraftSurvivesTimedSavesACrashAndASettingsChange()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var opened = Reopen(bench);
            string digest = bench.Context.FineRecoveryDigest;
            var live = GoLive(bench, opened, TimedSettings(interval: 1), new LiveClock(2));
            var store = DetachedCanonicalWriteAuthority.OpenFineRoomContentDraft(bench.Path, bench.Files, opened.Session, bench.Context, bench.Profile);
            var intent = BuyItems(bench, bench.First, StarterItems(FirstRoom(bench)));
            byte[] empty = Journal(bench, live.Latest.Layout);
            Assert.That(store.Write(null, empty), Is.True);
            var journal = DungeonDraftFormat.Parse(empty);
            journal.PrefixSequence = 1; journal.Commands = new[] { intent.Command(1) };
            byte[] acknowledged = DungeonDraftFormat.Encode(journal);
            Assert.That(store.Write(empty, acknowledged), Is.True);
            var preview = live.Preview(intent);
            Until(live, () => preview.Done, "a preview");
            Assert.That(preview.Effect, Is.Not.Null, preview.Reason);
            int saves = live.AutomaticSaves;
            Until(live, () => live.AutomaticSaves > saves + 3, "several saves");
            live.Dispose(); // The game ends without its last save.

            var after = Reopen(bench);
            Assert.That(bench.Context.FineRecoveryDigest, Is.EqualTo(digest));
            var again = DetachedCanonicalWriteAuthority.OpenFineRoomContentDraft(bench.Path, bench.Files, after.Session, bench.Context, bench.Profile);
            CollectionAssert.AreEqual(acknowledged, again.Read(), "The draft is still readable.");
            live = GoLive(bench, after, TimedSettings(interval: 7, step: 50, lag: 500), new LiveClock(1));
            var action = live.Request(FineNativeBootstrap.PlayerActionKind.RoomContent, acknowledged, again, Paid);
            Until(live, () => action.State != FineLiveDungeon.ActionState.Waiting && (action.Shown || action.State != FineLiveDungeon.ActionState.Done), "the draft");
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), action.Reason);
            Assert.That(again.HasRetainedEvidence, Is.False, "An applied draft is removed.");
            action = Do(live, FineNativeBootstrap.PlayerActionKind.RoomContent, acknowledged);
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Refused), "The same draft cannot be applied twice.");
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(Reopen(bench).Validation.FinePublication.RoomPlacements.Count, Is.EqualTo(3));
        }
    }
}
#endif
