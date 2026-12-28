#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Playing, acting on and saving a native dungeon from a test: the same steps as the running dungeon, on the calling
    // thread. And a dungeon that has no room yet.
    public partial class H1F4RecoveryIntegrationTests
    {
        static readonly GateEvaluationInput Paid = new GateEvaluationInput(RestrictedActionType.Purchase, true, false);

        // One player action through its durable draft, as the player confirms it. A refused draft is removed again.
        static NativeCanonicalSaveResult CommitDraft(string path, ISpatialMigrationFileSystem files, NativeCanonicalSaveResult opened,
            DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits,
            FineNativeBootstrap.PlayerActionKind kind, DungeonDraftCommand command, GateEvaluationInput? permission)
        {
            if (command == null)
                return DetachedCanonicalWriteAuthority.CommitFineAction(path, files, opened.Session, context, limits, kind, null, permission);
            var (store, journal) = AcknowledgeDraft(path, files, opened, context, limits, kind, command);
            var result = DetachedCanonicalWriteAuthority.CommitFineAction(path, files, opened.Session, context, limits, kind, journal, permission);
            if (!result.IsSuccess) Assert.That(store.Delete(journal), Is.True);
            else Assert.That(store.HasRetainedEvidence, Is.False, "A saved action keeps no draft.");
            return result;
        }

        static (FileDungeonDraftStore Store, byte[] Journal) AcknowledgeDraft(string path, ISpatialMigrationFileSystem files, NativeCanonicalSaveResult opened,
            DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits,
            FineNativeBootstrap.PlayerActionKind kind, DungeonDraftCommand command)
        {
            var store = kind == FineNativeBootstrap.PlayerActionKind.Starter
                ? DetachedCanonicalWriteAuthority.OpenFineStarterDraft(path, files, opened.Session, context, limits)
                : kind == FineNativeBootstrap.PlayerActionKind.FloorLayout
                    ? DetachedCanonicalWriteAuthority.OpenFineFloorLayoutDraft(path, files, opened.Session, context, limits)
                    : DetachedCanonicalWriteAuthority.OpenFineRoomContentDraft(path, files, opened.Session, context, limits);
            var journal = new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal, DraftId = Guid.NewGuid().ToString("N"),
                BaselineFingerprint = FineNativeBootstrap.LayoutIdentity(opened.Session.GetCurrentBytes(), context),
                RuleIdentity = context.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>() };
            byte[] empty = DungeonDraftFormat.Encode(journal);
            Assert.That(store.Write(null, empty), Is.True);
            journal.PrefixSequence = 1;
            journal.Commands = new[] { command };
            byte[] acknowledged = DungeonDraftFormat.Encode(journal);
            Assert.That(store.Write(empty, acknowledged), Is.True);
            return (store, acknowledged);
        }

        static ExactCompleteSaveAtomicPersistence.TimedSaveWriter NativeWriter(string path, ISpatialMigrationFileSystem files,
            NativeCanonicalSaveResult opened, DetachedCurrentTargetValidationContext context) =>
            new ExactCompleteSaveAtomicPersistence.TimedSaveWriter(path, (IFineStoreFileSystem)files, Held(path, files),
                context.FineRootLimits.Store, context.Limits.Serialized,
                ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(path, files), opened.Validation.FinePublication,
                FineNativeBootstrap.RecordNames(opened.Session.GetCurrentBytes(), context));

        static FineNativeBootstrap.RunningDungeon Play(string path, ISpatialMigrationFileSystem files, NativeCanonicalSaveResult opened,
            SaveSpatialMigrationLimitsProfile limits, long milliseconds)
        {
            var head = ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(path, files);
            var dungeon = Proof(opened).Run();
            DetachedCompleteSaveValidationResult Now() => dungeon.BuildSave(head, head.Wall, limits, () => { }).Validated;
            dungeon.StartVisitors(Now);
            dungeon.Advance(dungeon.PlayedThrough + milliseconds, Now);
            return dungeon;
        }

        // Saves this dungeon over the opened save, and opens the result like a new game session.
        static NativeCanonicalSaveResult SaveAndReopen(string path, ISpatialMigrationFileSystem files, NativeCanonicalSaveResult opened,
            DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits, FineNativeBootstrap.RunningDungeon dungeon,
            UnixTimePoint wall = null)
        {
            var writer = NativeWriter(path, files, opened, context);
            var saved = dungeon.BuildSave(writer.Head, wall ?? writer.Head.Wall, limits, () => { });
            Assert.That(writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Done), writer.Diagnostic);
            var reopened = OpenHeld(path, files, context, limits);
            Assert.That(reopened.IsSuccess, Is.True, reopened.Reason);
            CollectionAssert.AreEqual(saved.Document, reopened.Session.GetCurrentBytes());
            AssertSameDungeon(dungeon, Proof(reopened).Run(), "saved and reopened");
            return reopened;
        }

        static NativeCanonicalSaveResult PlayAndSave(string path, ISpatialMigrationFileSystem files, NativeCanonicalSaveResult opened,
            DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits, long milliseconds, UnixTimePoint wall = null) =>
            SaveAndReopen(path, files, opened, context, limits, Play(path, files, opened, limits, milliseconds), wall);

        // ---- A dungeon without a room ----

        // A new save refuses unresolved evidence, and a save opens only with exactly its own receipt. Every refusal keeps
        // every byte.
        [Test]
        public void H1FineNativeNewSaveRefusesUnresolvedEvidenceAndADocumentWithAnotherReceipt()
        {
            var save = WindowsNativeSave.Prepare();
            string unresolved = System.IO.Path.Combine(save.Directory, "save.gd66-interrupted.journal.json");
            byte[] journal = Encoding.UTF8.GetBytes("interrupted migration journal");
            File.WriteAllBytes(unresolved, journal);
            Assert.That(save.Create(Held(save.Path, save.Files)).IsSuccess, Is.False);
            Assert.That(File.Exists(save.Path) || File.Exists(save.Receipt), Is.False);
            CollectionAssert.AreEqual(journal, File.ReadAllBytes(unresolved));
            File.Delete(unresolved);

            var created = save.Create(Held(save.Path, save.Files));
            Assert.That(created.IsSuccess, Is.True, created.Reason);
            byte[] genesis = created.Session.GetCurrentBytes(), genesisReceipt = File.ReadAllBytes(save.Receipt);
            Assert.That(JsonUtility.FromJson<SaveRoot>(Encoding.UTF8.GetString(genesis)).schemaVersion, Is.EqualTo(24));
            var context = save.NewContext();
            var opened = OpenHeld(save.Path, save.Files, context, save.Fixture.Profile);
            Assert.That(opened.IsSuccess, Is.True, opened.Reason);
            CollectionAssert.AreEqual(genesis, opened.Session.GetCurrentBytes());

            // Two saves could follow the same document. Only the one that was written has the receipt.
            var before = DirectoryState(save.Directory);
            byte[] other = PlayAndSave(save.Path, save.Files, opened, context, save.Fixture.Profile, 2).Session.GetCurrentBytes();
            RestoreDirectory(save.Directory, before);
            var played = PlayAndSave(save.Path, save.Files, opened, context, save.Fixture.Profile, 1);
            byte[] exact = played.Session.GetCurrentBytes(), receipt = File.ReadAllBytes(save.Receipt);
            Assert.That(DetachedCompleteSaveContract.ParseValidateAndRoundTrip(other, context).CurrentTargetValidated, Is.True);
            void Refuse(byte[] document, byte[] evidence)
            {
                File.WriteAllBytes(save.Path, document);
                if (evidence == null) File.Delete(save.Receipt); else File.WriteAllBytes(save.Receipt, evidence);
                var state = DirectoryState(save.Directory);
                Assert.That(OpenHeld(save.Path, save.Files, context, save.Fixture.Profile).IsSuccess, Is.False);
                AssertSameState(state, DirectoryState(save.Directory));
            }
            Refuse(other, receipt);
            Refuse(exact, genesisReceipt);
            Refuse(exact, null);
            string text = Encoding.UTF8.GetString(exact), later = text.Replace("\"PublicationSequence\":2", "\"PublicationSequence\":3");
            Assert.That(later, Is.Not.EqualTo(text));
            Refuse(Encoding.UTF8.GetBytes(later), receipt);
            File.WriteAllBytes(save.Path, exact); File.WriteAllBytes(save.Receipt, receipt);
            Assert.That(OpenHeld(save.Path, save.Files, context, save.Fixture.Profile).IsSuccess, Is.True);

            // A development save of an older schema is named as such and kept.
            string older = System.IO.Path.GetFullPath(System.IO.Path.Combine(save.Directory, "older.json"));
            byte[] old = save.Fixture.FileSystem.ReadAllBytes(save.Fixture.ActivePath);
            File.WriteAllBytes(older, old);
            Assert.That(OpenHeld(older, save.Files, save.NewContext(), save.Fixture.Profile).Reason, Is.EqualTo(RecoveryEpisode.ObsoleteDevelopmentSave));
            CollectionAssert.AreEqual(old, File.ReadAllBytes(older));
        }

        // Time passes in a dungeon without a room: every completed tick is credited once, a part of a tick never, however
        // often the game saves. Then the first room is built.
        [Test, Timeout(600000)]
        public void H1FineNativeDungeonWithoutARoomSavesCreditsEveryTickOnceAndBuildsItsFirstRoom()
        {
            var save = WindowsNativeSave.Prepare();
            var files = new RecordingFileSystem(save.Files);
            var limits = save.Fixture.Profile;
            Assert.That(save.Create(Held(save.Path, save.Files)).IsSuccess, Is.True);
            var context = save.NewContext();
            var opened = OpenHeld(save.Path, files, context, limits);
            Assert.That(opened.IsSuccess, Is.True, opened.Reason);
            long ticks = opened.RuntimeProjection.totalTicks;
            double mana = opened.RuntimeProjection.structureRuntime.ManaReserve;
            int tick = checked(save.Inputs.Bootstrap.tickSeconds * 1000);

            // The first save, interrupted after every change to the disk.
            byte[] genesis = opened.Session.GetCurrentBytes();
            var stages = new List<(string Name, Dictionary<string, byte[]> Files)>();
            files.AfterMutation = (operation, path) => stages.Add((operation + " " + System.IO.Path.GetFileName(path), DirectoryState(save.Directory)));
            NativeCanonicalSaveResult played;
            try { played = PlayAndSave(save.Path, files, opened, context, limits, 1, new UnixTimePoint(101, 0)); }
            finally { files.AfterMutation = null; }
            byte[] first = played.Session.GetCurrentBytes();
            var after = DirectoryState(save.Directory);
            int olds = 0, news = 0;
            foreach (var stage in stages)
            {
                RestoreDirectory(save.Directory, stage.Files);
                var recovered = OpenHeld(save.Path, files, context, limits);
                Assert.That(recovered.IsSuccess, Is.True, stage.Name + ": " + recovered.Reason);
                bool isNew = recovered.Session.GetCurrentBytes().AsSpan().SequenceEqual(first);
                Assert.That(isNew || recovered.Session.GetCurrentBytes().AsSpan().SequenceEqual(genesis), Is.True, stage.Name);
                if (isNew) news++; else olds++;
            }
            Assert.That(olds, Is.GreaterThan(2)); Assert.That(news, Is.GreaterThan(0));
            RestoreDirectory(save.Directory, after);

            var reference = played.Validation.FinePublication.Reference;
            Assert.That((reference.AcceptedThrough, reference.ClosedThrough), Is.EqualTo((1L, 1L)));
            Assert.That(played.Validation.FinePublication.AccountedWall, Is.EqualTo(new UnixTimePoint(101, 0)));
            Assert.That(played.Validation.FinePublication.Execution, Is.Null, "A dungeon without a room attracts nobody.");
            Assert.That(played.RuntimeProjection.totalTicks, Is.EqualTo(ticks));
            Assert.That(played.RuntimeProjection.structureRuntime.ManaReserve, Is.EqualTo(mana));

            // The session that opened the earlier save cannot write any more: its predecessor is gone.
            Assert.That(CommitDraft(save.Path, files, opened, context, limits, FineNativeBootstrap.PlayerActionKind.ManualAdmission, null, null).Reason,
                Is.EqualTo(TransactionalDungeonDraft.StaleReason));
            var stale = NativeWriter(save.Path, files, played, context);
            var superseded = Play(save.Path, files, played, limits, 5).BuildSave(stale.Head, stale.Head.Wall, limits, () => { });

            played = PlayAndSave(save.Path, files, played, context, limits, tick + 1);
            Assert.That(played.RuntimeProjection.totalTicks, Is.EqualTo(ticks + 1));
            double credited = played.RuntimeProjection.structureRuntime.ManaReserve;
            Assert.That(credited, Is.GreaterThan(mana));
            var state = DirectoryState(save.Directory);
            Assert.That(stale.Write(superseded), Is.EqualTo(TimedSaveOutcome.Unknown), "A competing save consumed the exact predecessor.");
            Assert.That(NativeWriter(save.Path, files, played, context).Write(superseded), Is.EqualTo(TimedSaveOutcome.Failed), "Nor can another writer use it.");
            AssertSameState(state, DirectoryState(save.Directory));

            // Many short saves and two long ones, against the same time without a save between.
            var unsaved = Play(save.Path, files, played, limits, 12 + 20L * tick);
            for (int i = 0; i < 12; i++)
            {
                played = PlayAndSave(save.Path, files, played, context, limits, 1);
                Assert.That(played.RuntimeProjection.totalTicks, Is.EqualTo(ticks + 1));
                Assert.That(played.RuntimeProjection.structureRuntime.ManaReserve, Is.EqualTo(credited));
            }
            played = PlayAndSave(save.Path, files, played, context, limits, 7L * tick);
            played = PlayAndSave(save.Path, files, played, context, limits, 13L * tick);
            Assert.That(played.RuntimeProjection.totalTicks, Is.EqualTo(ticks + 21));
            AssertSameDungeon(unsaved, Proof(played).Run(), "saved or not");

            var built = CommitDraft(save.Path, files, played, context, limits, FineNativeBootstrap.PlayerActionKind.Starter,
                StarterCommand("compat.floor.00"), null);
            Assert.That(built.IsSuccess, Is.True, built.Reason);
            Assert.That(built.RuntimeProjection.totalTicks, Is.EqualTo(ticks + 21));
            Assert.That(built.RuntimeProjection.structureRuntime.ManaReserve, Is.EqualTo(played.RuntimeProjection.structureRuntime.ManaReserve), "The first room is free.");
            var reopened = OpenHeld(save.Path, files, save.NewContext(), limits);
            Assert.That(reopened.IsSuccess, Is.True, reopened.Reason);
            CollectionAssert.AreEqual(built.Session.GetCurrentBytes(), reopened.Session.GetCurrentBytes());
            Assert.That(reopened.Validation.State.Floors.Single().Layout.Rooms.Single().RoomInstanceId, Is.EqualTo("compat.floor.00.legacy-room.00"));
        }

        // The running dungeon starts from a new save and saves itself before and after its first room is built.
        [Test, Timeout(600000)]
        public void H1FineTheRunningDungeonStartsFromANewSaveAndBuildsItsFirstRoom()
        {
            var save = WindowsNativeSave.Prepare();
            Assert.That(save.Create(Held(save.Path, save.Files)).IsSuccess, Is.True);
            var context = save.NewContext();
            var opened = OpenHeld(save.Path, save.Files, context, save.Fixture.Profile);
            var live = opened.Session.NativeFineContinuation.BeginLive(TimedSettings(interval: 1), new LiveClock(4).Clock());
            Assert.That(live, Is.Not.Null);
            liveDungeons.Add(live);
            Until(live, () => live.AutomaticSaves > 1, "saves without a room");
            byte[] journal = DungeonDraftFormat.Encode(new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal,
                DraftId = Guid.NewGuid().ToString("N"), BaselineFingerprint = live.Latest.Layout, RuleIdentity = context.FineRecoveryDigest,
                PrefixSequence = 1, Commands = new[] { StarterCommand("compat.floor.00") } });
            var action = Do(live, FineNativeBootstrap.PlayerActionKind.Starter, journal);
            Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), action.Reason);
            Assert.That(live.Latest.Runtime.spatialFloors.Length, Is.EqualTo(1));
            int saves = live.AutomaticSaves;
            Until(live, () => live.AutomaticSaves > saves, "a save with the room");
            Assert.That(live.Close(), Is.True, live.Diagnostic);
            var reopened = OpenHeld(save.Path, save.Files, save.NewContext(), save.Fixture.Profile);
            Assert.That(reopened.IsSuccess, Is.True, reopened.Reason);
            Assert.That(reopened.Validation.State.Floors.Length, Is.EqualTo(1));
        }

        // Buying needs the purchase permission whichever way the action is saved: with the dungeon running or not.
        [Test, Timeout(600000)]
        public void H1FineBuyingWithoutPermissionIsRefusedWithTheDungeonRunningOrNot()
        {
            var bench = OccupiedRootBench.Build(single: true);
            var items = BuyItems(bench, bench.First, StarterItems(FirstRoom(bench))).Command(1);
            const FineNativeBootstrap.PlayerActionKind room = FineNativeBootstrap.PlayerActionKind.RoomContent, shell = FineNativeBootstrap.PlayerActionKind.FloorShell;
            var refusals = new (GateEvaluationInput? Permission, string Reason)[] {
                (null, "gate.error.offline_required"),
                (new GateEvaluationInput(RestrictedActionType.Purchase, false, false), "gate.error.offline_required"),
                (new GateEvaluationInput(RestrictedActionType.Purchase, true, true), "gate.error.verification_pending"),
                (new GateEvaluationInput(RestrictedActionType.ResearchStart, true, false), "gate.error.offline_required") };
            byte[] disk = File.ReadAllBytes(bench.Path);
            foreach (var (permission, reason) in refusals)
            {
                Assert.That(CommitDraft(bench.Path, bench.Files, bench.Live, bench.Context, bench.Profile, room, items, permission).Reason, Is.EqualTo(reason));
                Assert.That(CommitDraft(bench.Path, bench.Files, bench.Live, bench.Context, bench.Profile, shell, null, permission).Reason, Is.EqualTo(reason));
            }
            CollectionAssert.AreEqual(disk, File.ReadAllBytes(bench.Path));
            var live = GoLive(bench, bench.Live, TimedSettings(interval: 60, unsaved: 120), new LiveClock(1));
            byte[] journal = Journal(bench, live.Latest.Layout, items);
            foreach (var (permission, reason) in refusals)
                foreach (var action in new[] { live.Request(room, journal, null, permission), live.Request(shell, null, null, permission) })
                {
                    Assert.That(action.State, Is.EqualTo(FineLiveDungeon.ActionState.Refused));
                    Assert.That(action.Reason, Is.EqualTo(reason));
                }
            Assert.That(live.Request(room, new byte[] { 1, 2, 3 }, null, Paid).Reason, Is.EqualTo(TransactionalDungeonDraft.InvalidReason));
            CollectionAssert.AreEqual(disk, File.ReadAllBytes(bench.Path));
            Assert.That(Do(live, shell).State, Is.EqualTo(FineLiveDungeon.ActionState.Done));
        }

        // The room editor hands its saved result to the time service, which takes only a later save of the same dungeon and
        // never one that is ahead of its clock.
        [Test]
        public void H1FineTheTimeServiceAdoptsOnlyLaterSavesOfItsOwnDungeon()
        {
            NativeCanonicalSaveResult Open(WindowsNativeSave of, DetachedCurrentTargetValidationContext context)
            {
                Assert.That(of.Create(Held(of.Path, of.Files)).IsSuccess, Is.True);
                return OpenHeld(of.Path, of.Files, context, of.Fixture.Profile);
            }
            WindowsNativeSave save = WindowsNativeSave.Prepare(), other = WindowsNativeSave.Prepare();
            var context = save.NewContext();
            var opened = Open(save, context);
            var time = new TimeService(new SimpleLogger(false), save.Inputs.Bootstrap.tickSeconds, 300, save.Wall, () => save.Wall.Seconds - 100d);
            Assert.That(time.FineClockFor(opened.Session), Is.Null);
            time.AdoptFineForeground(opened);
            Assert.That(time.HasForegroundClock, Is.True);
            Assert.That(time.ForegroundThrough, Is.Zero);
            Assert.That(time.FineClockFor(opened.Session), Is.SameAs(opened.Validation.FinePublication.Reference));

            Assert.Throws<InvalidOperationException>(() => time.AdoptFineForeground(null));
            Assert.Throws<InvalidOperationException>(() => time.AdoptFineForeground(new NativeCanonicalSaveResult("refused", null, null, null)));
            Assert.Throws<InvalidOperationException>(() => time.AdoptFineForeground(Open(other, other.NewContext())), "Another dungeon");
            var before = DirectoryState(save.Directory);
            var ahead = PlayAndSave(save.Path, save.Files, opened, context, save.Fixture.Profile, 5);
            Assert.Throws<InvalidOperationException>(() => time.AdoptFineForeground(ahead), "More time than the clock has seen");
            Assert.That(time.FineClockFor(opened.Session), Is.Not.Null, "A refusal changes nothing.");
            RestoreDirectory(save.Directory, before);

            opened = OpenHeld(save.Path, save.Files, context, save.Fixture.Profile);
            var built = CommitDraft(save.Path, save.Files, opened, context, save.Fixture.Profile, FineNativeBootstrap.PlayerActionKind.Starter,
                StarterCommand("compat.floor.00"), null);
            Assert.That(built.IsSuccess, Is.True, built.Reason);
            time.AdoptFineForeground(built);
            Assert.That(time.FineClockFor(built.Session), Is.SameAs(built.Validation.FinePublication.Reference));
            Assert.That(time.FineClockFor(opened.Session), Is.Null);
            Assert.Throws<InvalidOperationException>(() => time.AdoptFineForeground(opened), "An earlier save");
        }

        // A native dungeon is saved as its state, so letting visitors in by hand leaves nothing behind that could fill up.
        [Test, Timeout(600000)]
        public void H1FineManualAdmissionsLeaveNoRecordThatCouldFillUp()
        {
            var bench = OccupiedRootBench.Build();
            bench.Saves = false;
            for (int second = 0; bench.Admissions < 4; second++)
            {
                Assert.That(second, Is.LessThan(600));
                bench.Admit(); bench.Observe(1);
            }
            var inputs = (System.Collections.ICollection)typeof(FineDetachedForeground).GetField("transcript", TimedAny).GetValue(bench.Dungeon.Core);
            Assert.That(inputs.Count, Is.Zero);
        }

        static DungeonDraftCommand StarterCommand(string floor)
        {
            StructuralRouteRenovation Move(string id, int x, int y) => new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.MoveStructure,
                FloorInstanceId = floor, TargetId = floor + "." + id, Anchor = new TileCoordinate(x, y) };
            StructuralRouteRenovation Link(string source, string destination, string from, string to, params TileCoordinate[] passage) =>
                new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Connect, FloorInstanceId = floor,
                    SourceNodeId = floor + ".node." + source, DestinationNodeId = floor + ".node." + destination,
                    Connections = new[] { new AuthoredRouteGeometry { SourcePointId = from, DestinationPointId = to, Passage = passage } } };
            return FineStarterDraftJournal.Command(new FineStarterIntent { Route = new[] {
                new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Reset, FloorInstanceId = floor },
                Move("fixed.entrance", 4, 3), Move("legacy-room.00", 4, 6), Move("fixed.completion", 5, 10),
                Link("entrance", "legacy-room.00", "route", "south", new TileCoordinate(5, 5)), Link("legacy-room.00", "completion", "north", "route") } }, 1);
        }
    }
}
#endif
