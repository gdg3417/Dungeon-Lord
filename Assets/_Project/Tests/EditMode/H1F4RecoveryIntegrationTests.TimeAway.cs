#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Time away, closing and refused files in the native dungeon (activation PR 2, step 5).
    public partial class H1F4RecoveryIntegrationTests
    {
        static double WalletOf(NativePlay play) => play.Live.Latest.Runtime.structureRuntime.ManaReserve;

        // What the rules of the current game give for the same absence.
        static OfflinePassiveManaResult CurrentGameAward(OccupiedRootBench bench, SaveData dungeon, long seconds)
        {
            var online = (CanonicalPassiveManaService)typeof(FineDetachedForeground).GetField("passive", TimedAny).GetValue(bench.Dungeon.Core);
            var award = new CanonicalOfflinePassiveManaService(bench.Inputs.Passive, online).ResolveRecoveryDuration(dungeon,
                bench.Inputs.Configuration, seconds * UnixTimePoint.UnitsPerSecond, false);
            Assert.That(award.CalculationAccepted, Is.True, award.Reason.ToString());
            return award;
        }

        // The test dungeon starts with full storage. This one has room for more mana.
        static void Spend(OccupiedRootBench bench, double left = 100)
        {
            object state = typeof(FineDetachedForeground).GetField("confirmed", TimedAny).GetValue(bench.Dungeon.Core);
            ((SaveData)state.GetType().GetField("Runtime", TimedAny).GetValue(state)).structureRuntime.ManaReserve = left;
            bench.Save();
            Assert.That(OccupiedRootBench.RuntimeOf(Proof(bench.Live).Run().Core).structureRuntime.ManaReserve, Is.EqualTo(left));
            Release(bench.Path);
        }

        static void ItemsBought(OccupiedRootBench bench, NativePlay play)
        {
            var editor = play.OpenRoomEditor();
            string room = play.Live.Latest.Runtime.validatedCanonicalSpatialState.Floors.Single().Layout.Rooms.Single().RoomInstanceId;
            foreach (var item in StarterItems(room)) Collect(play, editor, BuyItems(bench, bench.First, item));
            var saving = editor.Save(Paid);
            Until(play.Live, () => play.Live.Settled(saving), "the items");
            Assert.That(saving.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), saving.Reason);
        }

        // The same absence is credited once: after a crash, after a normal close, and with a clock that moves.
        [Test, Timeout(600000)]
        public void H1FineTimeAwayIsCreditedExactlyOnce()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench);
            NativePlay At(long wall) => OpenPreview(PreviewSetup(bench, new LiveClock(0) { WallSeconds = wall }));
            var play = At(5000);
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);

            play = At(5000);
            double before = WalletOf(play);
            Assert.That(play.Live.Latest.Away, Is.Null, "Nobody was away.");
            var award = CurrentGameAward(bench, play.Live.Latest.Runtime, 3600);
            Assert.That(award.ActualAwardedMana, Is.GreaterThan(0));
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);

            // Two crashes before the next save: the absence is still open each time, and is credited once.
            for (int crash = 0; crash < 2; crash++)
            {
                play = At(8600);
                Assert.That(WalletOf(play), Is.EqualTo(award.WalletAfter));
                var away = play.Live.Latest.Away;
                Assert.That(away.Seconds, Is.EqualTo(3600)); Assert.That(away.ClockMovedBack, Is.False);
                Assert.That(away.Changes.ManaEarned, Is.EqualTo(award.ActualAwardedMana));
                Assert.That(away.Changes.ManaAfter, Is.EqualTo(award.WalletAfter));
                Assert.That(away.Changes.CapacityReached, Is.False);
                Assert.That(play.Live.Latest.At.Milliseconds, Is.EqualTo(bench.Dungeon.PlayedThrough), "The dungeon's own time stood still.");
                play.Dispose();
            }

            // Once it is saved, neither a crash nor a clock that goes back and forth gives it again.
            play = At(8600);
            Assert.That(play.Live.Pause(), Is.True, play.Live.Diagnostic);
            play.Dispose();
            foreach (long wall in new long[] { 8600, 8500, 8600 })
            {
                play = At(wall);
                Assert.That(WalletOf(play), Is.EqualTo(award.WalletAfter), "at " + wall);
                Assert.That(play.Live.Latest.Away, Is.Null, "A small step back is no problem worth a message.");
                Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
            }
            play = At(5000);
            Assert.That(play.Live.Latest.Away.ClockMovedBack, Is.True);
            Assert.That(play.Live.Latest.Away.CountsFrom.Seconds, Is.EqualTo(8600), "Time counts again from the latest time that was credited.");
            Assert.That(play.Live.Latest.Away.Changes.ManaEarned, Is.Zero);
            Assert.That(WalletOf(play), Is.EqualTo(award.WalletAfter));
            var told = play.Live.Latest.Away;
            Assert.That(play.Live.Pause(), Is.True, play.Live.Diagnostic);
            play.Live.Resume();
            Until(play.Live, () => play.Live.Status == FineLiveDungeon.State.Running, "play");
            Assert.That(play.Live.Latest.Away, Is.SameAs(told), "The wrong clock is reported once.");
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
            Assert.That(ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, bench.Files).Wall.Seconds, Is.EqualTo(8600));

            // A very long absence fills the storage and stops there.
            play = At(8600 + 400L * 24 * 3600);
            Assert.That(play.Live.Latest.Away.Changes.CapacityReached, Is.True);
            Assert.That(WalletOf(play), Is.EqualTo(play.Live.Latest.Away.Changes.ManaCapacity));
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
            Assert.That(OccupiedRootBench.RuntimeOf(Proof(Reopen(bench)).Run().Core).structureRuntime.ManaReserve, Is.EqualTo(award.Capacity));
        }

        // The game ends at every single step of the save that holds the credited absence.
        [Test, Timeout(840000)]
        public void H1FineACrashAtAnyStepOfTheNextSaveCreditsTheAbsenceOnce()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench);
            var first = Reopen(bench);
            double before = OccupiedRootBench.RuntimeOf(Proof(first).Run().Core).structureRuntime.ManaReserve;
            Release(bench.Path);
            string directory = Path.GetDirectoryName(bench.Path);
            var disk = DirectoryState(directory);
            double expected = 0;
            int step = 0, untouched = 0, saved = 0;
            for (bool finished = false; !finished; step++)
            {
                RestoreDirectory(directory, disk);
                int operations = 0;
                bench.Files.Timed = null;
                var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120, attempts: 1), new LiveClock(0) { WallSeconds = 9000 });
                double credited = live.Latest.Runtime.structureRuntime.ManaReserve;
                Assert.That(credited, Is.GreaterThan(before));
                if (step == 0) expected = credited;
                Assert.That(credited, Is.EqualTo(expected));
                bench.Files.Timed = (kind, path, starting) =>
                {
                    if (kind != "read" && operations++ >= step) throw new IOException("Test: the game ended here.");
                };
                live.Pause();
                finished = operations <= step;
                live.Dispose();
                bench.Files.Timed = null;
                Release(bench.Path);

                live = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120), new LiveClock(0) { WallSeconds = 9000 });
                Assert.That(live.Latest.Runtime.structureRuntime.ManaReserve, Is.EqualTo(expected), "step " + step);
                if (live.Latest.Away == null) saved++; else untouched++;
                live.Dispose();
                Release(bench.Path);
            }
            Assert.That(step, Is.GreaterThan(6), "Every write, move and flush of a save was a place to end.");
            Assert.That((untouched > 0, saved > 0), Is.EqualTo((true, true)), "Ends before and after the save counts.");
        }

        // Every window change pauses, saves and settles. Many of them give what one absence of the same length gives.
        [Test, Timeout(600000)]
        public void H1FineManyQuickPausesCreditTheSameAsOneAbsence()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench);
            var opened = Reopen(bench);
            var clock = new LiveClock(0) { WallSeconds = 5000 };
            var live = GoLive(bench, opened, TimedSettings(interval: 60, unsaved: 120), clock);
            double start = live.Latest.Runtime.structureRuntime.ManaReserve;
            var shown = live.Latest.Away;
            double Credit(int absences) { double sum = 0; for (int i = 0; i < absences; i++) sum += CurrentGameAward(bench, live.Latest.Runtime, 7).ActualAwardedMana; return sum; }

            // Every pause waited for: exactly the sum.
            for (int i = 0; i < 20; i++)
            {
                Assert.That(live.Pause(), Is.True, live.Diagnostic);
                Interlocked.Add(ref clock.WallSeconds, 7);
                live.Resume();
                Until(live, () => live.Status == FineLiveDungeon.State.Running, "play");
            }
            Assert.That(Credit(20), Is.GreaterThan(0));
            Assert.That(live.Latest.Runtime.structureRuntime.ManaReserve, Is.EqualTo(start + Credit(20)).Within(1e-9));
            start = live.Latest.Runtime.structureRuntime.ManaReserve;

            // Mixed with pauses that end before they are noticed. Those may count as play.
            const int Changes = 60;
            int waited = 0;
            var beats = typeof(FineLiveDungeon).GetField("dungeonBeats", TimedAny); // One more for every look at what is wanted.
            for (int i = 0; i < Changes; i++)
            {
                bool wait = i % 3 != 0;
                if (wait) Assert.That(live.Pause(), Is.True, live.Diagnostic);
                else typeof(FineLiveDungeon).GetMethod("Flush", TimedAny).Invoke(live, new object[] { 0, false }); // Back before the save is done.
                // The save of the pause before can end this one too, before the dungeon has seen it. In play the player is gone much longer than that takes.
                if (wait)
                {
                    waited++;
                    int seen = (int)beats.GetValue(live);
                    Until(live, () => live.Status == FineLiveDungeon.State.Paused && (int)beats.GetValue(live) >= seen + 2, "the pause");
                }
                Interlocked.Add(ref clock.WallSeconds, 7);
                live.Resume();
                if (i % 2 == 0) Until(live, () => live.Status == FineLiveDungeon.State.Running, "play");
            }
            // A pause that comes before the return was noticed continues the same absence, so wait for the return.
            Until(live, () => live.Status == FineLiveDungeon.State.Running, "play");
            Assert.That(live.Pause(), Is.True, live.Diagnostic);
            Assert.That(live.Latest.Runtime.structureRuntime.ManaReserve, Is.GreaterThanOrEqualTo(start + Credit(waited) - 1e-9)
                .And.LessThanOrEqualTo(start + Credit(Changes) + 1e-9));
            Assert.That(live.Latest.Away, Is.SameAs(shown), "Short absences show no message and replace none.");

            // A long one after a pause, and nothing for time in which the dungeon played.
            double wallet = live.Latest.Runtime.structureRuntime.ManaReserve;
            Interlocked.Add(ref clock.WallSeconds, 7200);
            live.Resume();
            Until(live, () => !ReferenceEquals(live.Latest.Away, shown), "the report");
            Assert.That(live.Latest.Away.Seconds, Is.EqualTo(7200));
            Assert.That(live.Latest.Away.Changes.ManaEarned, Is.EqualTo(live.Latest.Runtime.structureRuntime.ManaReserve - wallet).Within(1e-9));
            wallet = live.Latest.Runtime.structureRuntime.ManaReserve;
            Interlocked.Add(ref clock.WallSeconds, 7200);
            Thread.Sleep(100);
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Assert.That(OccupiedRootBench.RuntimeOf(Proof(Reopen(bench)).Run().Core).structureRuntime.ManaReserve, Is.EqualTo(wallet));
            Assert.That(ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, bench.Files).Wall.Seconds, Is.EqualTo(clock.WallSeconds));
        }

        // Mana earned while away heals monsters and repairs traps on empty floors, once, and paid research goes on.
        [Test, Timeout(600000)]
        public void H1FineAnAbsenceHealsRepairsAndContinuesResearch()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Release(bench.Path);
            var play = OpenPreview(PreviewSetup(bench, new LiveClock(0) { WallSeconds = 5000 }));
            ItemsBought(bench, play);
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);

            // A hurt monster, a used trap and an empty purse, as after a visit that cost everything.
            var dungeon = Proof(Reopen(bench)).Run();
            object state = typeof(FineDetachedForeground).GetField("confirmed", TimedAny).GetValue(dungeon.Core);
            object Value(string name) => state.GetType().GetField(name, TimedAny).GetValue(state);
            var monster = ((MonsterContinuityState)Value("Continuity")).Records.Single();
            int full = monster.Health;
            string option = OccupiedRootBench.RuntimeOf(dungeon.Core).validatedCanonicalSpatialState.Floors.Single().RoomContents.Assignments
                .Single(item => item.CategoryId == CanonicalSpatialSaveContracts.MonsterCategoryId).OptionId;
            // Healing stops where the monster can fight again, as in the current game.
            int ready = bench.Inputs.Monsters.Readiness(option, monster);
            monster.Health = 1;
            var traps = (TrapApparatusState)Value("Apparatus");
            string trap = OccupiedRootBench.RuntimeOf(dungeon.Core).validatedCanonicalSpatialState.Floors.Single().RoomContents.Assignments
                .Single(item => item.CategoryId == CanonicalSpatialSaveContracts.TrapCategoryId).AssignmentId;
            var used = (IEnumerable<TrapApparatusState.Record>)((System.Collections.IDictionary)typeof(TrapApparatusState).GetField("records", TimedAny).GetValue(traps)).Values;
            var constructor = typeof(TrapApparatusState).GetConstructors(TimedAny).Single();
            state.GetType().GetField("Apparatus", TimedAny).SetValue(state, constructor.Invoke(new object[] {
                used.Select(item => item.Id == trap ? new TrapApparatusState.Record(item.Id, false, item.Paid) : item).ToArray() }));
            ((long[])Value("ConditionRevisions"))[0]++;
            var runtime = ((SaveData)Value("Runtime"));
            runtime.structureRuntime.ManaReserve = 0;

            var hour = CurrentGameAward(bench, runtime, 3600);
            var changes = dungeon.Core.SettleAbsence(3600 * UnixTimePoint.UnitsPerSecond);
            state = typeof(FineDetachedForeground).GetField("confirmed", TimedAny).GetValue(dungeon.Core);
            Assert.That(changes.ManaEarned, Is.EqualTo(hour.ActualAwardedMana));
            Assert.That(changes.HealingSpent, Is.GreaterThan(0));
            Assert.That(changes.ManaAfter + changes.HealingSpent + changes.RepairSpent, Is.EqualTo(changes.ManaEarned).Within(1e-9));
            int healed = ((MonsterContinuityState)Value("Continuity")).Records.Single().Health;
            Assert.That(healed, Is.GreaterThan(1).And.LessThanOrEqualTo(full));

            // Enough for everything. Then a further absence spends nothing more.
            dungeon.Core.SettleAbsence(100L * 24 * 3600 * UnixTimePoint.UnitsPerSecond);
            state = typeof(FineDetachedForeground).GetField("confirmed", TimedAny).GetValue(dungeon.Core);
            Assert.That(((MonsterContinuityState)Value("Continuity")).Records.Single().Health, Is.EqualTo(ready).And.LessThanOrEqualTo(full));
            Assert.That(((IEnumerable<TrapApparatusState.Record>)((System.Collections.IDictionary)typeof(TrapApparatusState).GetField("records", TimedAny)
                .GetValue(Value("Apparatus"))).Values).All(item => item.Ready), Is.True, "The trap works again.");
            var rest = dungeon.Core.SettleAbsence(3600 * UnixTimePoint.UnitsPerSecond);
            Assert.That((rest.HealingSpent, rest.RepairSpent), Is.EqualTo((0d, 0d)));
            Assert.That(dungeon.PlayedThrough, Is.EqualTo(Proof(Reopen(bench)).Run().PlayedThrough));
        }

        // The research rule itself: the native dungeon calls the one of the current game.
        [Test]
        public void H1FineResearchDuringAnAbsenceFollowsTheCurrentRule()
        {
            var h = PreparePaidStart(offlineResearch: true);
            using var scope = new RootScope(h);
            scope.Pulse(107);
            Assert.That(scope.Root.StartConfiguredPaidResearch().Succeeded, Is.True);
            scope.Pulse(110);
            var progress = h.Current.researchProgress;
            Assert.That(progress.ProgressUnits, Is.EqualTo(3000));
            long tick = (long)h.Inputs.Bootstrap.tickSeconds * h.Inputs.OneFloor.UnitsPerSecond;
            string Settle(long seconds) => DetachedCanonicalWriteAuthority.SettleResearchAbsence(progress, h.Inputs,
                h.Current.livingDungeon.Scheduler.ClosedThrough, tick, seconds * UnixTimePoint.UnitsPerSecond);
            Assert.That(Settle(0), Is.Null); Assert.That(progress.ProgressUnits, Is.EqualTo(3000));
            Assert.That(Settle(114), Is.Null);
            Assert.That((progress.ProgressUnits, progress.CompletionPending), Is.EqualTo((117000d, false)));
            Assert.That(Settle(10000), Is.Null);
            Assert.That((progress.ProgressUnits, progress.CompletionPending), Is.EqualTo((120000d, true)));
            long eligible = progress.OfflineEligible100ns;
            Assert.That(Settle(10000), Is.Null, "Finished research takes no more time.");
            Assert.That(progress.OfflineEligible100ns, Is.EqualTo(eligible));
            Assert.That(DetachedCanonicalWriteAuthority.SettleResearchAbsence(null, h.Inputs, 0, tick, 1), Is.Null);
        }

        // Closing after play had stopped: the last good state still reaches the disk when that is possible again.
        [Test, Timeout(600000)]
        public void H1FineClosingAfterAStopFinishesTheSaveOrSaysThatItCouldNot()
        {
            var bench = OccupiedRootBench.Build();
            bench.Admit(); bench.Observe(1);
            var clock = new LiveClock(4);
            FineLiveDungeon Stopped(int quit)
            {
                var dungeon = GoLive(bench, Reopen(bench), TimedSettings(interval: 1, unsaved: 10, quit: quit), clock);
                bench.Files.Timed = (kind, path, starting) => { if (starting && kind == "durable write") throw new IOException("Test: disk full"); };
                Until(dungeon, () => dungeon.Status == FineLiveDungeon.State.Stopped, "the limit on unsaved play");
                Assert.That(dungeon.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.SavesFail));
                return dungeon;
            }
            long Saved() => Proof(Reopen(bench)).Run().PlayedThrough;
            long disk = Saved();
            Release(bench.Path);

            // Still impossible: the game ends all the same, soon, and says so. The old save stays.
            var live = Stopped(4);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Assert.That(live.Close(), Is.False);
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(12));
            Assert.That(live.Status, Is.EqualTo(FineLiveDungeon.State.Closed));
            bench.Files.Timed = null;
            Release(bench.Path);
            Assert.That(Saved(), Is.EqualTo(disk));
            Release(bench.Path);

            live = Stopped(60);
            var reached = live.Latest.At.Milliseconds;
            Assert.That(reached, Is.GreaterThan(disk));
            bench.Files.Timed = null;
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Release(bench.Path);
            Assert.That(Saved(), Is.GreaterThanOrEqualTo(reached), "Nothing that the player saw is lost.");
        }

        // The same after a save whose result is unknown, and after an event that failed.
        [Test, Timeout(600000)]
        public void H1FineClosingAfterAnUnknownSaveOrAFailedEventKeepsWhatIsOnDisk()
        {
            var bench = OccupiedRootBench.Build();
            bench.Admit(); bench.Observe(1);
            foreach (bool possible in new[] { true, false })
            {
                var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 1, unsaved: 60, quit: 6), new LiveClock(4));
                bool dead = false;
                bench.Files.Timed = (kind, path, starting) =>
                {
                    if (dead && starting) throw new IOException("Test: the drive is gone.");
                    if (kind == "atomic replacement" && path == bench.Path && !starting) { dead = true; throw new IOException("Test: the drive is gone."); }
                };
                Until(live, () => live.Status == FineLiveDungeon.State.Stopped, "the unknown save");
                Assert.That(live.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.SaveUnknown));
                if (possible) bench.Files.Timed = null;
                Assert.That(live.Close(), Is.EqualTo(possible), live.Diagnostic);
                bench.Files.Timed = null;
                Release(bench.Path);
                long disk = Proof(Reopen(bench)).Run().PlayedThrough;
                Assert.That(disk, Is.GreaterThanOrEqualTo(possible ? live.Latest.At.Milliseconds : 1), "The save opens.");
                Release(bench.Path);
            }

            var failing = GoLive(bench, Reopen(bench), TimedSettings(interval: 60, unsaved: 120), new LiveClock(4));
            var core = ((FineNativeBootstrap.RunningDungeon)typeof(FineLiveDungeon).GetField("running", TimedAny).GetValue(failing)).Core;
            typeof(FineDetachedForeground).GetField("maximumEvents", TimedAny).SetValue(core, 0);
            Until(failing, () => failing.Status == FineLiveDungeon.State.Stopped, "the failing event");
            Assert.That(failing.Stopped, Is.EqualTo(FineLiveDungeon.StopReason.EventFailed));
            var reached = ((FineNativeBootstrap.RunningDungeon)typeof(FineLiveDungeon).GetField("running", TimedAny).GetValue(failing)).PlayedThrough;
            Assert.That(reached, Is.GreaterThanOrEqualTo(failing.Latest.At.Milliseconds));
            Assert.That(failing.Close(), Is.True, failing.Diagnostic);
            Release(bench.Path);
            Assert.That(Proof(Reopen(bench)).Run().PlayedThrough, Is.EqualTo(reached), "The last good moment.");
        }

        // A clock one year ahead for one save, and corrected afterwards. Nothing breaks and nothing is earned twice.
        [Test, Timeout(600000)]
        public void H1FineAClockThatWasFarAheadBlocksNothing()
        {
            const long Year = 365L * 24 * 3600;
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench);
            NativePlay Start(long wall) => OpenPreview(PreviewSetup(bench, new LiveClock(0) { WallSeconds = wall }));
            var play = Start(5000 + Year);
            Assert.That(play.Live.Latest.Away.Seconds, Is.GreaterThan(Year - 10));
            double wallet = WalletOf(play);
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
            for (int start = 0; start < 2; start++)
            {
                play = Start(5000 + 3600);
                Assert.That((play.Live.Latest.Away.ClockMovedBack, play.Live.Latest.Away.Seconds), Is.EqualTo((true, 0L)));
                Assert.That(play.Live.Latest.Away.CountsFrom.Seconds, Is.InRange(5000 + Year, 5010 + Year));
                Assert.That(WalletOf(play), Is.EqualTo(wallet));
                Assert.That(play.Live.Status, Is.EqualTo(FineLiveDungeon.State.Running), "The player can play.");
                Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
            }
            play = Start(5000 + Year + 100);
            Assert.That((play.Live.Latest.Away.ClockMovedBack, play.Live.Latest.Away.Seconds), Is.EqualTo((false, 100L)), "Only what is new counts.");
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
        }

        // Stopped, and the player leaves the window: the dungeon thread rests instead of using a processor core.
        [Test, Timeout(600000)]
        public void H1FineAStoppedDungeonRestsWhenTheWindowIsLeft()
        {
            var bench = OccupiedRootBench.Build();
            var clock = new LiveClock(4);
            var live = GoLive(bench, Reopen(bench), TimedSettings(interval: 1, unsaved: 10), clock);
            bench.Files.Timed = (kind, path, starting) => { if (starting && kind == "durable write") throw new IOException("Test: disk full"); };
            Until(live, () => live.Status == FineLiveDungeon.State.Stopped, "the limit on unsaved play");
            Assert.That(live.Pause(), Is.False);
            int Beats() => (int)typeof(FineLiveDungeon).GetField("dungeonBeats", TimedAny).GetValue(live);
            Thread.Sleep(200);
            int before = Beats();
            Thread.Sleep(1000);
            Assert.That(Beats() - before, Is.InRange(5, 200), "About one look every 20 milliseconds.");
            bench.Files.Timed = null;
            live.Resume();
            live.Retry();
            Until(live, () => live.Status == FineLiveDungeon.State.Running, "retry");
            Assert.That(live.Pause(), Is.True, live.Diagnostic);
            Assert.That(live.Close(), Is.True, live.Diagnostic);
        }

        // The last save owes a part of a moment, and the event in it fails again when the save is opened.
        [Test, Timeout(600000)]
        public void H1FineASaveWhoseNextEventFailsOpensStopped()
        {
            var bench = OccupiedRootBench.Build();
            bench.Admit(); bench.Observe(1);
            var maximum = typeof(FineDetachedForeground).GetField("maximumEvents", TimedAny);
            object usual = maximum.GetValue(bench.Dungeon.Core);
            maximum.SetValue(bench.Dungeon.Core, 0);
            Assert.That(() => bench.Dungeon.Advance(bench.Dungeon.PlayedThrough + 2000, bench.Validated), Throws.Exception);
            maximum.SetValue(bench.Dungeon.Core, usual);
            // The time up to the event that failed is played. The millisecond of the event is still owed.
            long whole = bench.Dungeon.Core.ProcessedThrough.Milliseconds;
            while (bench.Dungeon.Copy().Advance(whole + 1, bench.Validated) == 0) bench.Dungeon.Advance(++whole, bench.Validated);
            var confirmed = typeof(FineDetachedForeground).GetField("confirmed", TimedAny);
            object at = confirmed.GetValue(bench.Dungeon.Core);
            confirmed.SetValue(bench.Dungeon.Core, at.GetType().GetMethod("WithClock", TimedAny).Invoke(at, new object[] {
                FineForegroundClock.RestoreConfirmed(whole + 1, new FineOuterTime(whole, 1)) }));
            Assert.That(bench.Dungeon.Core.ProcessedThrough, Is.Not.EqualTo(bench.Dungeon.Core.AcceptedThrough), "A part is open.");
            bench.Save();
            byte[] disk = File.ReadAllBytes(bench.Path);
            object proof = Proof(bench.Live);
            object restored = proof.GetType().GetField("restored", TimedAny).GetValue(proof);
            var core = restored.GetType().GetProperty("Coordinator", TimedAny).GetValue(restored);
            maximum.SetValue(core, 0);
            var live = GoLive(bench, bench.Live, TimedSettings(interval: 60, unsaved: 120), new LiveClock(1));
            Assert.That((live.Status, live.Stopped), Is.EqualTo((FineLiveDungeon.State.Stopped, FineLiveDungeon.StopReason.EventFailed)));
            Assert.That(live.StopMessageKey, Is.EqualTo("ui.living.play_stopped"));
            Assert.That(live.Latest.Runtime, Is.Not.Null, "The player sees the dungeon.");
            Thread.Sleep(200);
            CollectionAssert.AreEqual(disk, File.ReadAllBytes(bench.Path), "Nothing is written while it is stopped.");
            maximum.SetValue(((FineNativeBootstrap.RunningDungeon)typeof(FineLiveDungeon).GetField("running", TimedAny).GetValue(live)).Core, usual);
            live.Retry();
            Until(live, () => live.Status == FineLiveDungeon.State.Running, "retry after the cause is gone");
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Reopen(bench);
        }

        // ---- Windows refuses a file ----

        // The retry lasts until everything is read, and a refusal of the last read keeps its cause.
        [Test, Timeout(600000)]
        public void H1FineTheRetryOfTheOpenerLastsUntilPlayStarts()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var opened = Reopen(bench);
            int told = 0;
            var live = opened.Session.NativeFineContinuation.BeginLive(TimedSettings(interval: 60, unsaved: 120), new LiveClock(1).Clock(),
                (dungeon, document, receipt, records) => told++);
            liveDungeons.Add(live);
            Assert.That(told, Is.EqualTo(1));
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            Release(bench.Path);
            var files = new WindowsSpatialMigrationFileSystem();
            var patience = files.BePatient(2, 1);
            string receipt = bench.Path + ".fine-input.receipt";
            Assert.That(HeldFor(receipt, FileShare.None, -1, () => ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, files)), Is.Null);
            patience.Dispose();
            Assert.That(patience.Refusal, Does.Contain(Path.GetFileName(receipt)).And.Contains("Windows error 32"));
            Assert.That(ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, files), Is.Not.Null);
        }

        static T HeldFor<T>(string path, FileShare share, int milliseconds, Func<T> action)
        {
            // A scanner of the PC may have the new file open for a moment.
            FileStream holder = null;
            for (int attempt = 1; holder == null; attempt++)
                try { holder = new FileStream(path, FileMode.Open, FileAccess.Read, share); }
                catch (IOException) when (attempt < 200) { Thread.Sleep(20); }
            var release = milliseconds < 0 ? null : Task.Run(() => { Thread.Sleep(milliseconds); holder.Dispose(); });
            try { return action(); }
            finally { release?.Wait(); holder.Dispose(); }
        }

        // Real files that another handle really holds.
        [Test, Timeout(120000)]
        public void H1FineAFileThatWindowsHoldsIsTriedAgainOnlyWhenAsked()
        {
            if (UnityEngine.Application.platform != UnityEngine.RuntimePlatform.WindowsEditor) Assert.Ignore("gd66.test.windows_only");
            string directory = Path.Combine(UnityEngine.Application.persistentDataPath, "held-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string active = Path.GetFullPath(Path.Combine(directory, "active.json")), staging = active + ".new", moved = active + ".moved";
            var files = (WindowsSpatialMigrationFileSystem)SpatialMigrationFileSystemSelector.Evaluate(active).FileSystem;
            byte[] old = { 1 }, next = { 2 };
            void Reset()
            {
                foreach (var (path, bytes) in new[] { (active, old), (staging, next) }) File.WriteAllBytes(path, bytes);
                if (File.Exists(moved)) File.Delete(moved);
            }
            var operations = new (string Name, string Held, FileShare Share, Action Run, Func<bool> Done)[] {
                ("replace", active, FileShare.Read, () => files.ReplaceSameDirectoryAtomic(staging, active), () => File.ReadAllBytes(active)[0] == 2),
                ("move", staging, FileShare.Read, () => files.MoveSameDirectoryAtomic(staging, moved), () => File.Exists(moved) && !File.Exists(staging)),
                ("delete", active, FileShare.Read, () => files.DeleteFile(active), () => !File.Exists(active)),
                ("read", active, FileShare.None, () => files.ReadAllBytes(active), () => true) };
            foreach (var operation in operations)
            {
                bool Refused() { try { operation.Run(); return false; } catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                    error is System.ComponentModel.Win32Exception) { return true; } }
                // The normal game: the first refusal counts, as before.
                Reset();
                Assert.That(HeldFor(operation.Held, operation.Share, -1, Refused), Is.True, operation.Name);
                CollectionAssert.AreEqual(old, File.ReadAllBytes(active)); CollectionAssert.AreEqual(next, File.ReadAllBytes(staging));
                // A short hold passes while the opener asks for patience.
                using (var patience = files.BePatient(50, 20))
                {
                    Assert.That(HeldFor(operation.Held, operation.Share, 150, Refused), Is.False, operation.Name);
                    Assert.That(operation.Done(), Is.True, operation.Name);
                    Assert.That(patience.Retried, Is.GreaterThan(0), operation.Name); Assert.That(patience.Refusal, Is.Null);
                    Assert.Throws<InvalidOperationException>(() => files.BePatient(1, 1), "One at a time.");
                }
                // A hold that does not end is refused, says what and when, and has changed nothing.
                Reset();
                using (var patience = files.BePatient(3, 10))
                {
                    Assert.That(HeldFor(operation.Held, operation.Share, -1, Refused), Is.True, operation.Name);
                    Assert.That(patience.Retried, Is.EqualTo(2));
                    Assert.That(patience.Refusal, Does.StartWith(operation.Name + " ").And.Contains("UTC").And.Contains("Windows error"));
                }
                CollectionAssert.AreEqual(old, File.ReadAllBytes(active)); CollectionAssert.AreEqual(next, File.ReadAllBytes(staging));
            }
            // Another kind of failure is never tried again.
            using (var patience = files.BePatient(50, 20))
            {
                Assert.Catch(() => files.MoveSameDirectoryAtomic(staging, active));
                Assert.Catch(() => files.ReadAllBytes(moved));
                Assert.That((patience.Retried, patience.Refusal), Is.EqualTo((0, (string)null)));
            }
        }

        // Opening a save whose files are held: a moment is waited out, a longer hold has its own message, and nothing changes.
        [Test, Timeout(840000)]
        public void H1FineAHeldSaveOpensAfterAMomentOrSaysThatWindowsRefused()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Release(bench.Path);
            string directory = Path.GetDirectoryName(bench.Path);
            var disk = DirectoryState(directory);
            // The older copy and its own records are not needed to open the save.
            var records = FineNativeBootstrap.RecordNames(File.ReadAllBytes(bench.Path), bench.NewContext());
            bool Needed(string name) => FineStorePaths.IsDigestName(Path.GetFileName(name)) ? records.Contains(Path.GetFileName(name)) :
                !Path.GetFileName(name).Contains(".previous");
            string[] held = disk.Keys.Where(Needed).Select(name => Path.Combine(directory, name)).ToArray();
            Assert.That(held.Length, Is.GreaterThan(3));
            NativePlay.Setup Setup() => PreviewSetup(bench, new LiveClock(0) { WallSeconds = 5000 });
            int refused = 0;
            foreach (string file in held)
            {
                string reason = null, diagnostic = null;
                var play = HeldFor(file, FileShare.None, -1, () => NativePlay.Open(Setup(), out reason, out diagnostic));
                if (play != null) liveDungeons.Add(play.Live);
                Assert.That(play, Is.Null, file + " is needed to open the save.");
                Assert.That(reason, Is.EqualTo(FineStoreReason.AccessDenied), file + " " + diagnostic);
                Assert.That(diagnostic, Does.Contain(Path.GetFileName(file)).And.Contains("Windows error 32"));
                refused++;
                using (FineStoreSession.Acquire(bench.Path, bench.Files)) { }
                var now = DirectoryState(directory);
                CollectionAssert.AreEquivalent(disk.Keys, now.Keys);
                foreach (var pair in disk) CollectionAssert.AreEqual(pair.Value, now[pair.Key], pair.Key);
            }
            Assert.That(refused, Is.EqualTo(held.Length));
            string[] copies = disk.Keys.Where(name => !Needed(name)).Select(name => Path.Combine(directory, name)).ToArray();
            Assert.That(copies.Length, Is.GreaterThan(1));
            foreach (string file in copies.Append(bench.Path).Append(held.First(name => name != bench.Path)))
            {
                // A held copy never keeps the player out, however long it is held.
                var play = HeldFor(file, FileShare.None, copies.Contains(file) ? -1 : 250, () => OpenPreview(Setup()));
                Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
                Release(bench.Path);
                RestoreDirectory(directory, disk);
            }
        }

        // Every code that the native game can refuse with has a text for the player, or gets the general one.
        [Test]
        public void H1FineEveryRefusalReasonOfTheSaveHasATextForThePlayer()
        {
            var texts = new HashSet<string>(System.Text.RegularExpressions.Regex.Matches(
                File.ReadAllText("Assets/_Project/Data/Bootstrap/string_table_en.json"), "\"key\"\\s*:\\s*\"([^\"]+)\"")
                .Cast<System.Text.RegularExpressions.Match>().Select(match => match.Groups[1].Value), StringComparer.Ordinal);
            foreach (string own in new[] { FineStoreReason.AccessDenied, FineStoreReason.InUse, FineStoreReason.DungeonRunning, FineStoreReason.Capacity,
                NativePlay.NotAllowedReason, NativePlay.NotOpenedMessageKey, FineLiveReason.Stopped, "ui.dungeon.fine.refused" })
                Assert.That(texts, Does.Contain(own));
            foreach (string reason in new[] { "gd66.preflight.platform_unsupported", "gd66.preflight.path_invalid", "gd66.preflight.path_redirected",
                "gd66.preflight.volume_unsupported", "gd66.preflight.native_probe_failed" })
                Assert.That(texts, Does.Contain(Gd66MigrationReasonRegistry.PlayerLocalizationPrefix + reason));
        }
    }
}
#endif
