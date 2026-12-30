#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The native preview (activation PR 2, step 3): the one entry that opens and closes a native save for the game, and the
    // editor that collects several room changes while the dungeon keeps running.
    public partial class H1F4RecoveryIntegrationTests
    {
        static NativePlay.Setup PreviewSetup(OccupiedRootBench bench, LiveClock clock, TimedSaveSettings saves = null) => new NativePlay.Setup {
            Path = bench.Path, Inputs = bench.Inputs, Production = bench.Fixture.Production, Limits = bench.Profile, Acquisition = bench.Acquisition,
            RemovalPolicy = bench.Fixture.RemovalPolicy, Floors = bench.Floors, Manifest = bench.Manifest,
            StoreLimits = FineRootTestLimits.Production.Store, Saves = saves ?? TimedSettings(interval: 1), Clock = clock.Clock(),
            FirstRoom = FineFirstRoom.Load(File.ReadAllBytes(FineFirstRoom.ProductionPath)) };

        static NativePlay OpenPreview(NativePlay.Setup setup)
        {
            var play = NativePlay.Open(setup, out string reason, out string diagnostic);
            Assert.That(play, Is.Not.Null, reason + " " + diagnostic);
            liveDungeons.Add(play.Live);
            return play;
        }

        static void Answered(NativePlay play, FineRoomEditor editor) => Until(play.Live, () => { editor.Poll(); return !editor.Calculating; }, "a quote");

        static void Collect(NativePlay play, FineRoomEditor editor, FineRoomContentIntent change)
        {
            Answered(play, editor);
            Assert.That(editor.Preview(change), Is.True, editor.Reason);
            Answered(play, editor);
            Assert.That(editor.Candidate, Is.Not.Null, editor.Reason);
            Assert.That(editor.Accept(), Is.True, editor.Reason);
        }

        // A new dungeon: created, first room, several changes in one save, closed and opened again.
        [Test, Timeout(600000)]
        public void H1FinePreviewCreatesPlaysClosesAndReopensItsOwnSave()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Release(bench.Path);
            bench.Path = Path.Combine(Path.GetDirectoryName(bench.Path), "preview_save.json");
            var setup = PreviewSetup(bench, new LiveClock(2));
            var play = OpenPreview(setup);
            Assert.That(play.IsNew, Is.True);
            Assert.That(play.Live.Latest.Runtime.validatedCanonicalSpatialState.Floors, Is.Empty);
            var built = play.BuildFirstRoom();
            Until(play.Live, () => play.Live.Settled(built), "the first room");
            Assert.That(built.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), built.Reason);
            var floor = play.Live.Latest.Runtime.validatedCanonicalSpatialState.Floors.Single();
            Assert.That(floor.FloorInstanceId, Is.EqualTo(bench.First));
            string room = floor.Layout.Rooms.Single().RoomInstanceId;
            Assert.That(play.BuildFirstRoom() is var twice, Is.True);
            Until(play.Live, () => play.Live.Settled(twice), "a second first room");
            Assert.That(twice.State, Is.EqualTo(FineLiveDungeon.ActionState.Refused), "The first room is built once.");

            var editor = play.OpenRoomEditor();
            var items = StarterItems(room);
            foreach (var item in items) Collect(play, editor, BuyItems(bench, bench.First, item));
            Assert.That(editor.Changes.Count, Is.EqualTo(3));
            Assert.That(editor.Placements.Count, Is.EqualTo(3));
            Assert.That(editor.Quote.ContentAcquisitions, Is.EqualTo(3), "The quote covers the whole draft.");
            double before = play.Live.Latest.Runtime.structureRuntime.ManaReserve;
            var saving = editor.Save(Paid);
            Until(play.Live, () => play.Live.Settled(saving), "the save");
            Assert.That(saving.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), saving.Reason);
            Assert.That(play.Live.Latest.Placements.Count, Is.EqualTo(3));
            Assert.That(play.Live.Latest.Runtime.structureRuntime.ManaReserve, Is.LessThan(before));
            Assert.That(play.Live.Latest.Runtime.monsterContinuity.Records.Length, Is.EqualTo(1), "Screens can show the monster.");
            Assert.That(play.Live.Latest.Runtime.trapApparatus, Is.Not.Null, "Screens can show the trap.");
            Assert.That(play.OpenRoomEditor().Changes, Is.Empty, "The dungeon removed the applied draft.");

            Assert.That(NativePlay.Open(setup, out string busy, out _), Is.Null, "A second window cannot open the save.");
            Assert.That(busy, Is.EqualTo(FineStoreReason.InUse).Or.EqualTo(FineStoreReason.DungeonRunning));
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
            Assert.That(play.Close(), Is.True, "Closing twice is harmless.");
            Assert.That(play.Live.Status, Is.EqualTo(FineLiveDungeon.State.Closed));

            var again = OpenPreview(PreviewSetup(bench, new LiveClock(2)));
            Assert.That(again.IsNew, Is.False);
            Assert.That(again.Live.Latest.Placements.Count, Is.EqualTo(3));
            Assert.That(again.Live.Latest.Layout, Is.EqualTo(play.Live.Latest.Layout));
            again.Dispose(); // The way out after an error releases the save too.
            using (FineStoreSession.Acquire(bench.Path, bench.Files)) { }
        }

        // Every failed start ends its dungeon and releases the save, and changes nothing on disk.
        [Test, Timeout(600000)]
        public void H1FinePreviewFailedStartsReleaseTheSaveAndChangeNothing()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Release(bench.Path);
            byte[] disk = File.ReadAllBytes(bench.Path);
            void Refused(NativePlay.Setup setup, string expected, string what)
            {
                var play = NativePlay.Open(setup, out string reason, out _);
                if (play != null) liveDungeons.Add(play.Live);
                Assert.That(play, Is.Null, what);
                Assert.That(reason, Is.EqualTo(expected), what);
                using (FineStoreSession.Acquire(bench.Path, bench.Files)) { }
            }
            var clock = new LiveClock(1);
            var incomplete = PreviewSetup(bench, clock); incomplete.Saves = null;
            Refused(incomplete, RecoveryEpisode.ContextMismatch, "a missing setting");
            var normal = PreviewSetup(bench, clock); normal.Path = Path.Combine(Path.GetDirectoryName(bench.Path), NativePlay.NormalSaveFile);
            Refused(normal, NativePlay.NotAllowedReason, "the save name of the normal game");
            Assert.That(Directory.GetFileSystemEntries(Path.GetDirectoryName(bench.Path), NativePlay.NormalSaveFile + "*"), Is.Empty);

            // The dungeon itself cannot start: its clock fails while it is set up, after the save was opened.
            var broken = PreviewSetup(bench, clock);
            broken.Clock = new SimulationClock(1, 300, clock, () => throw new TimeoutException("Test: the time cannot be read."));
            Refused(broken, NativePlay.NotOpenedReason, "an error while the dungeon starts");
            CollectionAssert.AreEqual(disk, File.ReadAllBytes(bench.Path));

            // A damaged save is refused and kept.
            byte[] damaged = (byte[])disk.Clone(); damaged[damaged.Length / 2] ^= 1;
            File.WriteAllBytes(bench.Path, damaged);
            var refused = NativePlay.Open(PreviewSetup(bench, clock), out string why, out _);
            Assert.That(refused, Is.Null); Assert.That(why, Is.Not.Empty);
            using (FineStoreSession.Acquire(bench.Path, bench.Files)) { }
            CollectionAssert.AreEqual(damaged, File.ReadAllBytes(bench.Path), "The preview never repairs by overwriting.");
            File.WriteAllBytes(bench.Path, disk);
            var play = OpenPreview(PreviewSetup(bench, new LiveClock(1)));
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
        }

        // Several changes in one draft: exact on disk, taken back one by one, and there again after a crash.
        [Test, Timeout(600000)]
        public void H1FinePreviewDraftHoldsSeveralChangesThroughUndoAndACrash()
        {
            var bench = OccupiedRootBench.Build(single: true);
            string room = FirstRoom(bench);
            Release(bench.Path);
            var play = OpenPreview(PreviewSetup(bench, new LiveClock(2)));
            var editor = play.OpenRoomEditor();
            var items = StarterItems(room);
            foreach (var item in items) Collect(play, editor, BuyItems(bench, bench.First, item));
            string goblin = editor.Placements.Single(item => item.Local.Equals(new FineCell(0, 0))).AssignmentId;
            string trap = editor.Placements.Single(item => item.Local.Equals(new FineCell(2, 0))).AssignmentId;
            // A change can act on an item that the same draft buys.
            Collect(play, editor, new FineRoomCustodyIntent { FloorInstanceId = bench.First, PriceIdentity = editor.PriceIdentity,
                RemovalIdentity = editor.RemovalIdentity, Returns = new[] { trap } });
            Assert.That(editor.Placement(trap)?.InCustody ?? true, Is.True);
            Assert.That(editor.Placement(goblin).InCustody, Is.False);
            Assert.That(editor.Undo(), Is.True, editor.Reason);
            Answered(play, editor);
            Assert.That(editor.Changes.Count, Is.EqualTo(3));
            Assert.That(editor.Placement(trap).InCustody, Is.False, "The return is taken back.");

            // A change that is only tried out leaves the draft alone, and a refused one says why.
            Assert.That(editor.Preview(BuyItems(bench, bench.First, items[0])), Is.True);
            Answered(play, editor);
            Assert.That(editor.Candidate, Is.Null); Assert.That(editor.Reason, Is.Not.Empty);
            Assert.That(editor.Accept(), Is.False);
            editor.Forget();
            Assert.That(editor.Placements.Count, Is.EqualTo(3));

            play.Dispose(); // A crash: no last save, and the draft was never saved to the dungeon.
            play = OpenPreview(PreviewSetup(bench, new LiveClock(2)));
            Assert.That(play.Live.Latest.Placements, Is.Null.Or.Empty);
            editor = play.OpenRoomEditor();
            Answered(play, editor);
            Assert.That(editor.Unreadable, Is.False, editor.Reason);
            Assert.That(editor.Changes.Count, Is.EqualTo(3), "The draft is still there.");
            Assert.That(editor.Placements.Count, Is.EqualTo(3));
            var refused = editor.Save(new GateEvaluationInput(RestrictedActionType.Purchase, false, false));
            Assert.That(refused.State, Is.EqualTo(FineLiveDungeon.ActionState.Refused), "Buying needs the permission.");
            editor.ResumeAfterFailure();
            Answered(play, editor);
            Assert.That(editor.Changes.Count, Is.EqualTo(3), "A refused save keeps the draft.");
            Assert.That(editor.Discard(), Is.True, editor.Reason);
            Assert.That(editor.Changes, Is.Empty);
            Assert.That(play.OpenRoomEditor().Changes, Is.Empty);

            // Moves first and a purchase last: the purchase still needs the permission.
            Collect(play, editor, BuyItems(bench, bench.First, items[2]));
            var bought = editor.Save(Paid);
            Until(play.Live, () => play.Live.Settled(bought), "one purchase");
            Assert.That(bought.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), bought.Reason);
            string loot = play.Live.Latest.Placements.Single().AssignmentId;
            editor = play.OpenRoomEditor();
            FineDraftLocation At(int x, int y) => new FineDraftLocation { RoomInstanceId = room, Segment = -1, X = x, Y = y };
            Collect(play, editor, new FineRoomContentIntent { FloorInstanceId = bench.First, PriceIdentity = editor.PriceIdentity,
                Moves = new[] { new FineDraftReposition { FloorInstanceId = bench.First, AssignmentId = loot, Source = At(6, 6), Destination = At(5, 6) } } });
            Collect(play, editor, BuyItems(bench, bench.First, items[0]));
            Assert.That(editor.Save(default).State, Is.EqualTo(FineLiveDungeon.ActionState.Refused));
            editor.ResumeAfterFailure();
            Answered(play, editor);
            var both = editor.Save(Paid);
            Until(play.Live, () => play.Live.Settled(both), "a move and a purchase");
            Assert.That(both.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), both.Reason);
            Assert.That(play.Live.Latest.Placements.Single(item => item.AssignmentId == loot).Local, Is.EqualTo(new FineCell(5, 6)));
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
        }

        // The draft file: one change keeps its exact old bytes, several have one form, and kinds never mix.
        [Test]
        public void H1FineDraftsWithSeveralRoomChangesHaveOneExactForm()
        {
            var bench = OccupiedRootBench.Build(single: true);
            string room = FirstRoom(bench);
            var items = StarterItems(room);
            string layout = FineNativeBootstrap.LayoutIdentity(bench.Live.Session.GetCurrentBytes(), bench.Context);
            var buy = BuyItems(bench, bench.First, items[0]);
            var back = new FineRoomCustodyIntent { FloorInstanceId = bench.First, PriceIdentity = bench.Acquisition.Identity,
                RemovalIdentity = FineNativeRoomContent.RemovalIdentity(bench.Context.FineRemovalPolicy), Returns = new[] { "some.assignment" } };
            byte[] one = Journal(bench, layout, buy.Command(1)), two = Journal(bench, layout, buy.Command(1), back.Command(2));
            StringAssert.DoesNotContain("RoomChanges", System.Text.Encoding.UTF8.GetString(one));
            StringAssert.Contains("RoomChanges", System.Text.Encoding.UTF8.GetString(two));
            foreach (byte[] bytes in new[] { one, two })
                CollectionAssert.AreEqual(bytes, DungeonDraftFormat.Encode(DungeonDraftFormat.Parse(bytes)));
            var parsed = DungeonDraftFormat.Parse(two);
            Assert.That(parsed.Commands[0].FineRoomContent, Is.Not.InstanceOf<FineRoomCustodyIntent>());
            Assert.That(parsed.Commands[1].FineRoomContent, Is.InstanceOf<FineRoomCustodyIntent>());
            // The same single change written as a list of one is a second form of the same draft, and is refused.
            string list = System.Text.Encoding.UTF8.GetString(two);
            int end = list.IndexOf("},{", StringComparison.Ordinal);
            while (end >= 0 && JsonFails(list.Substring(0, end) + "}]}")) end = list.IndexOf("},{", end + 1, StringComparison.Ordinal);
            if (end >= 0) Assert.Catch(() => DungeonDraftFormat.Parse(System.Text.Encoding.UTF8.GetBytes(list.Substring(0, end) + "}]}")));

            var store = DetachedCanonicalWriteAuthority.OpenFineRoomContentDraft(bench.Path, bench.Files, bench.Live.Session, bench.Context, bench.Profile);
            byte[] empty = Journal(bench, layout);
            Assert.That(store.Write(null, empty), Is.True);
            var journal = DungeonDraftFormat.Parse(empty);
            byte[] Next(params DungeonDraftCommand[] commands)
            { journal.Commands = commands; journal.PrefixSequence = commands.Length; return DungeonDraftFormat.Encode(journal); }
            byte[] first = Next(buy.Command(1));
            Assert.That(store.Write(empty, first), Is.True);
            byte[] second = Next(buy.Command(1), back.Command(2));
            Assert.That(store.Write(first, second), Is.True);
            CollectionAssert.AreEqual(second, store.Read());
            var move = new DungeonDraftCommand { Sequence = 3, Kind = DungeonDraftCommandKind.FineReposition, FineReposition = new FineDraftReposition {
                FloorInstanceId = bench.First, AssignmentId = "some.assignment", Source = items[0].Location, Destination = items[1].Location } };
            bool mixed;
            try { mixed = store.Write(second, Next(buy.Command(1), back.Command(2), move)); } catch { mixed = false; }
            Assert.That(mixed, Is.False, "A room draft holds room changes only.");
        }

        static bool JsonFails(string json) { try { JsonUtility.FromJson<DungeonDraftJournal>(json); return false; } catch { return true; } }

        // The quote of a draft is the sum of its changes, from the first balance to the last.
        [Test]
        public void H1FineSeveralQuotesAreSummed()
        {
            Assert.That(StructuralEconomyService.Combine(null), Is.Null);
            StructuralEconomyPreview Quote(double from, double cost, double credit, string reason = null) => new StructuralEconomyPreview {
                CurrentMana = from, Cost = cost, BaseCost = cost, ContentAcquisitionCost = cost, ContentAcquisitions = cost > 0 ? 1 : 0,
                Refund = credit, CreditedRefund = credit, ResultingMana = from - cost + credit, RequiredReserveBefore = (long)from / 10,
                RequiredReserveAfter = (long)from / 5, UsesNetSettlement = credit > 0, Reason = reason };
            var only = Quote(100, 10, 0);
            Assert.That(StructuralEconomyService.Combine(new[] { only }), Is.SameAs(only));
            var sum = StructuralEconomyService.Combine(new[] { only, Quote(90, 0, 5), Quote(95, 20, 0, "test.reason") });
            Assert.That((sum.CurrentMana, sum.ResultingMana, sum.Cost, sum.CreditedRefund, sum.ContentAcquisitions),
                Is.EqualTo((100d, 75d, 30d, 5d, 2)));
            Assert.That((sum.RequiredReserveBefore, sum.RequiredReserveAfter, sum.UsesNetSettlement, sum.Reason), Is.EqualTo((10L, 19L, true, "test.reason")));
        }

        [Test]
        public void H1FineTheLengthOfTheSpeedCheckComesFromTheCommandLineOrTheSettings()
        {
            double Length(params string[] arguments) => NativePreviewSpeedCheck.Length(arguments, 90);
            Assert.That(Length("game.exe", NativePreviewSpeedCheck.Argument), Is.EqualTo(90));
            Assert.That(Length("game.exe", NativePreviewSpeedCheck.SecondsArgument, "2160"), Is.EqualTo(2160));
            foreach (string wrong in new[] { "", "0", "-5", "soon" }) Assert.That(Length("game.exe", NativePreviewSpeedCheck.SecondsArgument, wrong), Is.EqualTo(90), wrong);
            Assert.That(Length("game.exe", NativePreviewSpeedCheck.SecondsArgument), Is.EqualTo(90));
        }

        [Test]
        public void H1FinePreviewSettingsAreRefusedWhenIncomplete()
        {
            Assert.That(NativePreviewSettings.Load(null), Is.Null);
            foreach (string text in new[] { "", "{", "{}", "{\"Schema\":\"native_preview\",\"SchemaVersion\":1,\"ProductName\":\"X\",\"SaveFileName\":\"a/b.json\"}",
                "{\"Schema\":\"native_preview\",\"SchemaVersion\":2,\"ProductName\":\"X\",\"SaveFileName\":\"b.json\"}" })
                Assert.That(NativePreviewSettings.Load(new TextAsset(text)), Is.Null, text);
            string valid = File.ReadAllText(NativePreviewSettings.ProductionPath);
            Assert.That(NativePreviewSettings.Load(new TextAsset(valid)), Is.Not.Null);
            foreach (var (from, to) in new[] { ("\"SpeedCheck\"", "\"Other\""), ("\"preview_speed_check.json\"", "\"preview_save.json\""),
                ("\"CrashCheck\"", "\"Other\""), ("\"preview_crash_check.json\"", "\"preview_save.json\""),
                ("\"PictureCheck\"", "\"Other\""), ("\"preview_picture_check.json\"", "\"preview_save.json\""), ("\"FigureScales\": [ 1.0", "\"FigureScales\": [ 0.9"), ("1.2 ]", "2.1 ]"), ("\"KnownReports\": 50", "\"KnownReports\": 0"),
                ("\"Seconds\": 90", "\"Seconds\": 0"),
                ("\"placement.option.monster.goblin\"", "\"\"") })
            {
                StringAssert.Contains(from, valid);
                Assert.That(NativePreviewSettings.Load(new TextAsset(valid.Replace(from, to))), Is.Null, to);
            }
            Assert.That(FineFirstRoom.Load(null), Is.Null);
            Assert.That(FineFirstRoom.Load(System.Text.Encoding.UTF8.GetBytes("{\"Schema\":\"fine_first_room\",\"SchemaVersion\":1,\"Route\":[]}")), Is.Null);
            string first = File.ReadAllText(FineFirstRoom.ProductionPath);
            Assert.That(FineFirstRoom.Load(System.Text.Encoding.UTF8.GetBytes(first), out double starting), Is.Not.Null);
            Assert.That(starting, Is.EqualTo(300), "Approved starter design, workshop W1 P2.");
            foreach (var (from, to) in new[] { ("\"StartingMana\": 300", "\"StartingMana\": -1"), ("\"StartingMana\"", "\"Other\"") })
            {
                StringAssert.Contains(from, first);
                Assert.That(FineFirstRoom.Load(System.Text.Encoding.UTF8.GetBytes(first.Replace(from, to))), Is.Null, to);
            }
        }
    }
}
#endif
