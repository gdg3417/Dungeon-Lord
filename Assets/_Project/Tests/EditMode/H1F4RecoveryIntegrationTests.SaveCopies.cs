#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The older copies of a native save (activation PR 2, step 6): the save before the newest one and the backup of the last
    // start. They are checked completely before they are offered, and only the player's choice uses one.
    public partial class H1F4RecoveryIntegrationTests
    {
        static FineSaveCopy Copy(OccupiedRootBench bench, FineSaveCopy.Source kind) =>
            ExactCompleteSaveAtomicPersistence.ReadFineCopy(bench.Path, bench.Files, kind);

        static bool Opens(OccupiedRootBench bench, FineSaveCopy copy) =>
            DetachedCanonicalWriteAuthority.OpensFineCopy(bench.NewContext(records: copy.RecordDirectory), bench.Profile, copy);

        // A save that was played and saved, closed, and has both copies.
        static OccupiedRootBench Protected(out byte[] backup, bool visitors = true)
        {
            var bench = OccupiedRootBench.Build(single: !visitors);
            if (visitors) { bench.Admit(); bench.Observe(1); }
            Release(bench.Path);
            backup = File.ReadAllBytes(bench.Path);
            var play = OpenPreview(PreviewSetup(bench, new LiveClock(4), TimedSettings(interval: 1)));
            Assert.That(play.BackupDiagnostic, Is.Null); Assert.That(play.StartTrouble, Is.Null);
            // The dungeon saves by itself every second, and once more when it closes. The test reads no file while it does.
            long from = play.Live.Latest.At.Milliseconds;
            Until(play.Live, () => play.Live.Latest.At.Milliseconds >= from + 6000, "some play");
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
            CollectionAssert.AreNotEqual(backup, File.ReadAllBytes(bench.Path));
            return bench;
        }

        static void AssertNoTrouble(OccupiedRootBench bench, byte[] expected)
        {
            CollectionAssert.AreEqual(expected, File.ReadAllBytes(bench.Path), "The copy is the save now.");
            var play = OpenPreview(PreviewSetup(bench, new LiveClock(1)));
            Assert.That(play.StartTrouble, Is.Null);
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
        }

        static NativePlay.Trouble Trouble(NativePlay.Setup setup)
        {
            var play = NativePlay.Open(setup, out NativePlay.Trouble trouble);
            if (play != null) liveDungeons.Add(play.Live);
            Assert.That(play, Is.Null, "The save must not open.");
            return trouble;
        }

        [Test, Timeout(600000)]
        public void H1FineTheSaveBeforeAndTheBackupOfTheStartAreCompleteAndOpen()
        {
            var bench = Protected(out byte[] started);
            var previous = Copy(bench, FineSaveCopy.Source.Previous);
            var backup = Copy(bench, FineSaveCopy.Source.OpenedBackup);
            Assert.That(ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, bench.Files).PreviousReceipt,
                Is.EqualTo(SpatialContractSha256.Compute(previous.Receipt.Encode())), "Exactly the save before.");
            CollectionAssert.AreEqual(started, backup.Document);
            Assert.That(Opens(bench, previous), Is.True); Assert.That(Opens(bench, backup), Is.True);
            string folder = FineStorePaths.OpenedBackup(bench.Path);
            CollectionAssert.AreEquivalent(backup.Records.Concat(new[] { FineStorePaths.BackupDocument, FineStorePaths.BackupReceipt }),
                Directory.GetFiles(folder).Select(Path.GetFileName), "The backup is complete and holds nothing else.");

            // The copies do not hide a missing save: no new dungeon starts silently.
            byte[] disk = File.ReadAllBytes(bench.Path);
            var state = DirectoryState(Path.GetDirectoryName(bench.Path));
            foreach (string gone in new[] { bench.Path, bench.Path + ".fine-input.receipt" }) File.Delete(gone);
            foreach (string record in Directory.GetFiles(FineStorePaths.StoreDirectory(bench.Path)))
                if (!IsSessionLock(record)) File.Delete(record);
            var trouble = Trouble(PreviewSetup(bench, new LiveClock(1)));
            Assert.That(trouble.Reason, Is.EqualTo(FineStoreReason.UnresolvedEvidence));
            Assert.That(trouble.Copy.Kind, Is.EqualTo(FineSaveCopy.Source.OpenedBackup));
            RestoreDirectory(Path.GetDirectoryName(bench.Path), state);
            CollectionAssert.AreEqual(disk, File.ReadAllBytes(bench.Path));
        }

        // Every kind of damage: nothing changes until the player chooses, the newest good copy is offered, and what did not
        // open is kept.
        [Test, Timeout(900000)]
        public void H1FineADamagedSaveOffersTheNewestGoodCopyAndOnlyTheChoiceUsesIt()
        {
            var bench = Protected(out byte[] started);
            string path = bench.Path, directory = Path.GetDirectoryName(path), receipt = path + ".fine-input.receipt";
            string store = FineStorePaths.StoreDirectory(path);
            var whole = DirectoryState(directory);
            byte[] before = File.ReadAllBytes(FineStorePaths.Previous(path));
            void Flip(string file) { byte[] bytes = File.ReadAllBytes(file); bytes[bytes.Length / 2] ^= 1; File.WriteAllBytes(file, bytes); }
            var newest = FineNativeBootstrap.RecordNames(File.ReadAllBytes(path), bench.NewContext());
            var previous = Copy(bench, FineSaveCopy.Source.Previous); Assert.That(Opens(bench, previous), Is.True);
            string only = newest.Except(previous.Records).OrderBy(name => name, StringComparer.Ordinal).First();
            string shared = newest.Intersect(previous.Records).OrderBy(name => name, StringComparer.Ordinal).First();
            var cases = new (string What, Action Damage, FineSaveCopy.Source? Offered)[] {
                ("the document is damaged", () => Flip(path), FineSaveCopy.Source.Previous),
                ("the document is empty", () => File.WriteAllBytes(path, Array.Empty<byte>()), FineSaveCopy.Source.Previous),
                ("the document is gone", () => File.Delete(path), FineSaveCopy.Source.Previous),
                ("the receipt is gone", () => File.Delete(receipt), FineSaveCopy.Source.Previous),
                ("a new record is damaged", () => Flip(Path.Combine(store, only)), FineSaveCopy.Source.Previous),
                ("a new record is gone", () => File.Delete(Path.Combine(store, only)), FineSaveCopy.Source.Previous),
                ("a shared record is damaged", () => Flip(Path.Combine(store, shared)), FineSaveCopy.Source.OpenedBackup),
                ("a shared record is gone", () => File.Delete(Path.Combine(store, shared)), FineSaveCopy.Source.OpenedBackup),
                ("the save before is damaged too", () => { Flip(path); Flip(FineStorePaths.Previous(path)); }, FineSaveCopy.Source.OpenedBackup),
                ("everything is damaged", () => { Flip(path); Flip(FineStorePaths.Previous(path));
                    Flip(Path.Combine(FineStorePaths.OpenedBackup(path), FineStorePaths.BackupDocument)); }, null) };
            foreach (var (what, damage, offered) in cases)
            {
                RestoreDirectory(directory, whole);
                damage();
                var damaged = DirectoryState(directory);
                var setup = PreviewSetup(bench, new LiveClock(1));
                var trouble = Trouble(setup);
                Assert.That(trouble.Copy?.Kind, Is.EqualTo(offered), what);
                Assert.That(trouble.CanStartOver, Is.False, what + ": a save that does not open is never deleted.");
                Assert.That(NativePlay.StartOver(setup, out _), Is.Not.Null, what);
                AssertSameState(damaged, DirectoryState(directory));
                if (offered == null) continue;

                Assert.That(NativePlay.UseCopy(setup, trouble.Copy, out string diagnostic), Is.Null, what + ": " + diagnostic);
                string refused = Directory.GetDirectories(directory, "save.json.refused-*").Single(folder => Directory.GetFiles(folder).Length != 0);
                foreach (var file in damaged.Where(pair => !pair.Key.Contains(".opened-backup/")))
                    CollectionAssert.AreEqual(file.Value, File.ReadAllBytes(Path.Combine(refused, Path.GetFileName(file.Key))),
                        what + ": " + file.Key + " is kept.");
                AssertNoTrouble(bench, offered == FineSaveCopy.Source.Previous ? before : started);
            }
        }

        // The game ends at every single step of a restore. The copy is there again every time, or the restore is finished.
        [Test, Timeout(900000)]
        public void H1FineARestoreThatIsInterruptedAnywhereCanBeRepeated()
        {
            var bench = Protected(out byte[] started);
            string path = bench.Path, directory = Path.GetDirectoryName(path);
            byte[] bytes = File.ReadAllBytes(path); bytes[bytes.Length / 2] ^= 1; File.WriteAllBytes(path, bytes);
            var damagedPrevious = DirectoryState(directory);
            foreach (var kind in new[] { FineSaveCopy.Source.Previous, FineSaveCopy.Source.OpenedBackup })
            {
                if (kind == FineSaveCopy.Source.OpenedBackup)
                {
                    RestoreDirectory(directory, damagedPrevious);
                    var good = Copy(bench, kind); Assert.That(Opens(bench, good), Is.True);
                    string shared = Path.Combine(FineStorePaths.StoreDirectory(path), good.Records.First());
                    if (File.Exists(shared)) File.Delete(shared);
                    File.Delete(FineStorePaths.Previous(path));
                }
                var damaged = DirectoryState(directory);
                byte[] expected = Copy(bench, kind).Document;
                int crash = 0, again = 0;
                for (; ; crash++)
                {
                    Assert.That(crash, Is.LessThan(400));
                    RestoreDirectory(directory, damaged);
                    var copy = Copy(bench, kind); Assert.That(Opens(bench, copy), Is.True);
                    var crashing = new CrashingStoreFileSystem(bench.Files, crash);
                    try
                    {
                        ExactCompleteSaveAtomicPersistence.RestoreFineCopy(path, crashing, Held(path, crashing), copy,
                            bench.Profile.Canonical.Serialized.MaximumCollectionRecords);
                    }
                    catch (IOException) { Assert.That(crashing.Crashed, Is.True); }
                    Release(path);
                    if (!crashing.Crashed) break;
                    if (OpenHeld(path, bench.Files, bench.NewContext(), bench.Profile).IsSuccess) 
                    {
                        Release(path);
                        CollectionAssert.AreEqual(expected, File.ReadAllBytes(path));
                        continue;
                    }
                    Release(path);
                    again++;
                    var offered = Copy(bench, kind);
                    Assert.That(offered != null && Opens(bench, offered), Is.True, $"{kind} crash {crash}: the copy is still good.");
                    CollectionAssert.AreEqual(expected, offered.Document);
                    ExactCompleteSaveAtomicPersistence.RestoreFineCopy(path, bench.Files, Held(path, bench.Files), offered,
                        bench.Profile.Canonical.Serialized.MaximumCollectionRecords);
                    Release(path);
                    Assert.That(OpenHeld(path, bench.Files, bench.NewContext(), bench.Profile).IsSuccess, Is.True, $"{kind} crash {crash}");
                    Release(path);
                }
                Assert.That(again, Is.GreaterThan(10));
                AssertNoTrouble(bench, expected);
                TestContext.WriteLine($"RESTORE {kind} crashPoints={crash} repeated={again}");
            }
        }

        // The game ends at every single step of a backup. One complete backup exists every time, the old one or the new one.
        [Test, Timeout(900000)]
        public void H1FineABackupThatIsInterruptedAnywhereLeavesACompleteOne()
        {
            var bench = Protected(out byte[] started);
            string path = bench.Path, directory = Path.GetDirectoryName(path);
            byte[] document = File.ReadAllBytes(path);
            var receipt = ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(path, bench.Files);
            var records = FineNativeBootstrap.RecordNames(document, bench.NewContext());
            var before = DirectoryState(directory);
            void BackUp(IFineStoreFileSystem files)
            {
                // As in the game: a file that Windows refuses for a moment, for example because a scanner reads it, is tried again.
                using var patience = bench.Files.Patient();
                try { ExactCompleteSaveAtomicPersistence.KeepOpenedBackup(path, files, Held(path, files), document, receipt, records, 512); }
                finally { Release(path); }
            }
            int crash = 0, olds = 0, news = 0;
            for (; ; crash++)
            {
                Assert.That(crash, Is.LessThan(200));
                RestoreDirectory(directory, before);
                var crashing = new CrashingStoreFileSystem(bench.Files, crash);
                try { BackUp(crashing); } catch (IOException) { Assert.That(crashing.Crashed, Is.True); }
                if (!crashing.Crashed) break;
                var copy = Copy(bench, FineSaveCopy.Source.OpenedBackup);
                Assert.That(copy != null && Opens(bench, copy), Is.True, "crash " + crash);
                if (copy.Document.AsSpan().SequenceEqual(document)) news++;
                else { CollectionAssert.AreEqual(started, copy.Document); olds++; }
                // A second crash at any step of the next attempt: still one complete backup.
                var interrupted = DirectoryState(directory);
                for (int second = 0; second < 6; second++)
                {
                    RestoreDirectory(directory, interrupted);
                    var again = new CrashingStoreFileSystem(bench.Files, second);
                    try { BackUp(again); } catch (IOException) { }
                    copy = Copy(bench, FineSaveCopy.Source.OpenedBackup);
                    Assert.That(copy != null && Opens(bench, copy), Is.True, $"crash {crash}, then {second}");
                    if (!again.Crashed) break;
                }
                BackUp(bench.Files);
                CollectionAssert.AreEqual(document, Copy(bench, FineSaveCopy.Source.OpenedBackup).Document);
            }
            Assert.That(olds, Is.GreaterThan(3)); Assert.That(news, Is.GreaterThan(0));
            CollectionAssert.AreEquivalent(records.Concat(new[] { FineStorePaths.BackupDocument, FineStorePaths.BackupReceipt }),
                Directory.GetFiles(FineStorePaths.OpenedBackup(path)).Select(Path.GetFileName));

            // A damaged file in the backup is replaced, and a file of someone else stops the backup without touching anything.
            string damaged = Path.Combine(FineStorePaths.OpenedBackup(path), records.First());
            File.WriteAllBytes(damaged, new byte[] { 1 });
            BackUp(bench.Files);
            Assert.That(Opens(bench, Copy(bench, FineSaveCopy.Source.OpenedBackup)), Is.True);
            File.WriteAllBytes(Path.Combine(FineStorePaths.OpenedBackup(path), "notes.txt"), new byte[] { 1 });
            var foreign = DirectoryState(directory);
            Assert.Throws<IOException>(() => BackUp(bench.Files));
            AssertSameState(foreign, DirectoryState(directory));
            var play = OpenPreview(PreviewSetup(bench, new LiveClock(1)));
            Assert.That(play.BackupDiagnostic, Is.Not.Null, "The dungeon plays without a new backup.");
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
            TestContext.WriteLine($"BACKUP crashPoints={crash} old={olds} new={news}");
        }

        // Windows really holds a file of the backup while the game opens a save: a moment is waited out. When it does not end, the
        // game goes on without a new backup, the old one still opens, and the save is not touched.
        [Test, Timeout(900000)]
        public void H1FineARefusedBackupNeverHarmsTheSaveOrStopsTheDungeon()
        {
            var bench = Protected(out byte[] started);
            string path = bench.Path, directory = Path.GetDirectoryName(path), backup = FineStorePaths.OpenedBackup(path);
            var before = DirectoryState(directory);
            byte[] document = File.ReadAllBytes(path);
            var used = FineNativeBootstrap.RecordNames(document, bench.NewContext());
            string old = Directory.GetFiles(backup).First(file => FineStorePaths.IsDigestName(Path.GetFileName(file)) && !used.Contains(Path.GetFileName(file)));
            int retried = 0;
            foreach (string file in new[] { Path.Combine(backup, FineStorePaths.BackupDocument), Path.Combine(backup, FineStorePaths.BackupReceipt), old })
                foreach (bool forever in new[] { false, true })
                {
                    string what = Path.GetFileName(file) + (forever ? " held to the end" : " held for a moment");
                    RestoreDirectory(directory, before);
                    var setup = PreviewSetup(bench, new LiveClock(2), TimedSettings(interval: 1, access: forever ? 4 : 50));
                    var play = HeldFor(file, FileShare.Read, forever ? -1 : 2500, () => OpenPreview(setup));
                    if (forever) Assert.That(play.BackupDiagnostic, Is.Not.Null, what);
                    else { Assert.That(play.BackupDiagnostic, Is.Null, what); retried++; }
                    Assert.That(play.StartTrouble, Is.Null, what);
                    var copy = Copy(bench, FineSaveCopy.Source.OpenedBackup);
                    Assert.That(copy != null && Opens(bench, copy), Is.True, what + ": a complete backup is there.");
                    Assert.That(copy.Document.AsSpan().SequenceEqual(document) || copy.Document.AsSpan().SequenceEqual(started), Is.True, what);
                    long from = play.Live.Latest.At.Milliseconds;
                    Until(play.Live, () => play.Live.Latest.At.Milliseconds >= from + 2000, what + ": the dungeon plays");
                    Assert.That(play.Close(), Is.True, what + ": " + play.Live.Diagnostic);
                    CollectionAssert.AreNotEqual(document, File.ReadAllBytes(path), what + ": it saved.");
                    // The next start makes the backup that was refused.
                    byte[] saved = File.ReadAllBytes(path);
                    play = OpenPreview(PreviewSetup(bench, new LiveClock(1)));
                    Assert.That(play.BackupDiagnostic, Is.Null, what);
                    CollectionAssert.AreEqual(saved, Copy(bench, FineSaveCopy.Source.OpenedBackup).Document, what);
                    Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
                }
            TestContext.WriteLine($"BACKUP held for a moment {retried} times");
        }

        [Test, Timeout(900000)]
        public void H1FineANewDungeonReplacesOnlyAValidSaveOrTheRestOfADeletionOrCreation()
        {
            var bench = Protected(out _, visitors: false);
            string path = bench.Path, directory = Path.GetDirectoryName(path);
            var setup = PreviewSetup(bench, new LiveClock(1));
            var whole = DirectoryState(directory);

            // Never while the dungeon runs or another window has the save.
            var playing = OpenPreview(setup);
            Assert.That(NativePlay.StartOver(setup, out _), Is.EqualTo(FineStoreReason.InUse).Or.EqualTo(FineStoreReason.DungeonRunning));
            Assert.That(playing.Close(), Is.True);
            Assert.That(File.Exists(path), Is.True);

            void NewDungeon(string what)
            {
                Assert.That(NativePlay.StartOver(setup, out string diagnostic), Is.Null, what + ": " + diagnostic);
                Assert.That(DirectoryState(directory), Is.Empty, what + ": nothing of the old dungeon is left.");
                var play = OpenPreview(setup);
                Assert.That(play.IsNew, Is.True, what);
                Assert.That(play.Live.Latest.Runtime.validatedCanonicalSpatialState.Floors, Is.Empty, what);
                Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
            }

            // A valid save, with a draft that belongs to it.
            RestoreDirectory(directory, whole);
            playing = OpenPreview(setup);
            Collect(playing, playing.OpenRoomEditor(), BuyItems(bench, bench.First, StarterItems(FirstRoom(bench))[0]));
            playing.Dispose();
            Assert.That(Directory.GetFiles(directory, "*fine-room-content-draft*"), Is.Not.Empty);
            NewDungeon("a valid save");

            // The game ended during the deletion.
            RestoreDirectory(directory, whole);
            var crashing = new CrashingStoreFileSystem(bench.Files, 5);
            Assert.That(DetachedCanonicalWriteAuthority.DeleteFineFolderSet(path, crashing, bench.NewContext(), bench.Profile, Held(path, crashing)), Is.Not.Null);
            Release(path);
            var trouble = Trouble(setup);
            Assert.That((trouble.Reason, trouble.DeletionPending, trouble.CanStartOver, trouble.Copy == null),
                Is.EqualTo((FineStoreReason.DeletionPending, true, true, true)));
            NewDungeon("an interrupted deletion");

            // The game ended while the new save was created, at every step.
            Assert.That(NativePlay.StartOver(setup, out _), Is.Null);
            int unfinished = 0;
            for (int crash = 0; ; crash++)
            {
                Assert.That(crash, Is.LessThan(50));
                RestoreDirectory(directory, new Dictionary<string, byte[]>());
                crashing = new CrashingStoreFileSystem(bench.Files, crash);
                CreateHeld(path, crashing, new SaveData(), bench.Fixture.Production, bench.Profile, bench.Acquisition, bench.Inputs,
                    new UnixTimePoint(100, 0), bench.Manifest, bench.Floors);
                Release(path);
                if (!crashing.Crashed) break;
                var play = NativePlay.Open(setup, out trouble);
                if (play != null) { liveDungeons.Add(play.Live); Assert.That(play.Close(), Is.True); continue; }
                Assert.That((trouble.CanStartOver, trouble.DeletionPending), Is.EqualTo((true, false)), $"crash {crash}: {trouble.Reason}");
                unfinished++;
                NewDungeon("an unfinished creation, crash " + crash);
            }
            Assert.That(unfinished, Is.GreaterThan(0));
        }

        // A save that an older version of the game wrote: refused with its own reason, no copy, no new dungeon, every byte kept.
        [Test, Timeout(600000)]
        public void H1FineASaveOfAnOlderVersionIsKeptAndNothingTakesItsPlace()
        {
            var bench = Protected(out _);
            string directory = Path.GetDirectoryName(bench.Path);
            File.WriteAllBytes(bench.Path, System.Text.Encoding.UTF8.GetBytes("{\"schema\":\"save_root\",\"schemaVersion\":23,\"primary\":{}}"));
            var state = DirectoryState(directory);
            var setup = PreviewSetup(bench, new LiveClock(1));
            var trouble = Trouble(setup);
            Assert.That(trouble.Reason, Is.EqualTo(RecoveryEpisode.ObsoleteDevelopmentSave));
            Assert.That(trouble.Copy, Is.Null); Assert.That(trouble.CanStartOver, Is.False);
            Assert.That(NativePlay.StartOver(setup, out _), Is.Not.Null);
            AssertSameState(state, DirectoryState(directory));
        }
    }
}
#endif
