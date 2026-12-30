#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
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
        [Test, Timeout(600000)]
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
        [Test, Timeout(600000)]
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
        [Test, Timeout(600000)]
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
        [Test, Timeout(600000)]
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

        [Test, Timeout(600000)]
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

        // ---- A whole save of other rules -----------------------------------------------------------------

        /// <summary>Turns a closed save into one that another version of the game wrote: another name of the rules, which every
        /// part of the save names, and all fingerprints right.</summary>
        internal static void WriteAsAnotherVersion(string path, int records = FineRecordKind.Version)
        {
            const string executable = "fine.foreground.starter.v1234";
            string text = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path));
            (int From, int Length) Between(string before, string after, int from = 0)
            {
                int start = text.IndexOf(before, from, StringComparison.Ordinal); Assert.That(start, Is.GreaterThanOrEqualTo(0), before);
                start += before.Length;
                return (start, text.IndexOf(after, start, StringComparison.Ordinal) - start);
            }
            void Put((int From, int Length) at, string value) => text = text.Substring(0, at.From) + value + text.Substring(at.From + at.Length);
            string Sha(string value) => SpatialContractSha256.Compute(System.Text.Encoding.UTF8.GetBytes(value));
            byte[] Payload(Action<BinaryWriter> write) => RunCheckpointCodec.Bytes(write);

            string OldRoot() { var at = Between("\"RootPrimary\":", ",\"Reference\":"); return text.Substring(at.From, at.Length); }
            string oldRoot = Sha(OldRoot());
            var manifest = Between("\"Manifest\":\"", "\"");
            byte[] bytes = Convert.FromBase64String(text.Substring(manifest.From, manifest.Length));
            var frame = FineCodecFrame.Read(bytes, FineRecordKind.Manifest, FineRecordKind.Version, bytes.Length, 100000);
            byte[] present = Payload(writer => writer.Write(FineSuccessorRegistry.Executable));
            byte[] payload = null;
            // The strings of this format have a length before them. The first one is the name of the rules.
            for (int prefix = 0; prefix < 8 && payload == null; prefix++)
                if (frame.Payload.Skip(prefix).Take(present.Length - 1).SequenceEqual(present.Skip(1)))
                    payload = Rename(frame.Payload, prefix, present.Length - 1, executable);
            Assert.That(payload, Is.Not.Null, "The name of the rules comes first.");
            Put(manifest, Convert.ToBase64String(FineCodecFrame.Write(frame.Kind, (ushort)records, frame.References, payload)));
            string newRoot = Sha(OldRoot());

            byte[] Renamed(byte[] source, params (string Old, string New)[] digests)
            {
                byte[] scheduler = Payload(writer => writer.Write(FineSuccessorRegistry.Scheduler));
                int at = Enumerable.Range(0, source.Length).First(i => source.Skip(i).Take(scheduler.Length).SequenceEqual(scheduler)) + scheduler.Length;
                Assert.That(source.Skip(at).Take(present.Length).SequenceEqual(present), Is.True);
                source = source.Take(at).Concat(Payload(writer => writer.Write(executable))).Concat(source.Skip(at + present.Length)).ToArray();
                foreach (var (old, value) in digests)
                {
                    byte[] find = System.Text.Encoding.ASCII.GetBytes(old), put = System.Text.Encoding.ASCII.GetBytes(value);
                    int found = 0;
                    for (int i = 0; i + find.Length <= source.Length; i++)
                        if (source.AsSpan(i, find.Length).SequenceEqual(find)) { put.CopyTo(source, i); found++; }
                    Assert.That(found, Is.GreaterThan(0));
                }
                return source;
            }
            string receiptPath = path + ".fine-input.receipt";
            byte[] receipt = File.ReadAllBytes(receiptPath);
            var read = FineAcceptedInputReceipt.Read(receipt);
            string otherContext = Sha("the rules of another version");
            var at2 = Between("\"Reference\":\"", "\"");
            byte[] reference = Renamed(Convert.FromBase64String(text.Substring(at2.From, at2.Length)), (oldRoot, newRoot), (read.RecoveryContext, otherContext));
            Put(at2, Convert.ToBase64String(reference));
            File.WriteAllBytes(receiptPath, Renamed(receipt, (read.Candidate, Sha(text)), (oldRoot, newRoot),
                (read.Transcript, SpatialContractSha256.Compute(reference)), (read.RecoveryContext, otherContext)));
            File.WriteAllBytes(path, System.Text.Encoding.UTF8.GetBytes(text));
        }

        // Puts another name in the place of the one at `at`. Its length stands before it, in the smallest form both writers know.
        private static byte[] Rename(byte[] source, int at, int length, string name)
        {
            byte[] value = System.Text.Encoding.UTF8.GetBytes(name), result = source.Take(at).Concat(value).Concat(source.Skip(at + length)).ToArray();
            int size = Enumerable.Range(0, at).First(i => source[i] == length);
            result[size] = checked((byte)value.Length);
            return result;
        }

        // The rules of the bench with one other number in the game data. The save on disk stays as it is.
        static void ChangeRules(OccupiedRootBench bench, bool changed) =>
            bench.Inputs = WithActiveMana(bench.Fixture, traps: true, monsterology: true, revival: RevivalConfiguration(changed));

        static void RemoveKept(string directory)
        { foreach (string folder in Directory.GetDirectories(directory, "save.json.old-*")) Directory.Delete(folder, true); }

        static Dictionary<string, byte[]> WithoutKept(Dictionary<string, byte[]> state) =>
            state.Where(pair => !pair.Key.StartsWith("save.json.old-", StringComparison.Ordinal)).ToDictionary(pair => pair.Key, pair => pair.Value);

        // What is in such a folder, with the names that it had as a save.
        static Dictionary<string, byte[]> Kept(string folder) => DirectoryState(folder).ToDictionary(pair => pair.Key
            .Replace(FineStorePaths.OtherRulesRecords + "/", "save.json.fine-records/").Replace(FineStorePaths.OtherRulesBackup + "/", "save.json.opened-backup/"),
            pair => pair.Value);

        static bool IsKept(string directory, Dictionary<string, byte[]> save) =>
            Directory.GetDirectories(directory, "save.json.old-*").Select(Kept).Any(kept => kept.Count == save.Count &&
                save.All(pair => kept.TryGetValue(pair.Key, out byte[] bytes) && bytes.AsSpan().SequenceEqual(pair.Value)));

        // The game data or the version of the rules changed: the player is told, nothing changes before the choice, and the
        // new dungeon leaves every byte of the old one in a folder of its own.
        [Test, Timeout(600000)]
        public void H1FineAWholeSaveOfOtherRulesIsKeptAndANewDungeonStarts([Values("game data", "version")] string change)
        {
            var bench = Protected(out _);
            string path = bench.Path, directory = Path.GetDirectoryName(path);
            // A draft of the old dungeon goes along.
            File.WriteAllBytes(path + ".fine-room-content-draft", new byte[] { 1, 2, 3 });
            var setup = PreviewSetup(bench, new LiveClock(1));
            var played = DirectoryState(directory);
            if (change == "version") WriteAsAnotherVersion(path);
            else { ChangeRules(bench, true); setup = PreviewSetup(bench, new LiveClock(1)); }
            for (int time = 1; time <= 2; time++)
            {
                var old = WithoutKept(DirectoryState(directory));
                var trouble = Trouble(setup);
                Assert.That((trouble.Reason, trouble.CanStartOver, trouble.KeepsSave, trouble.DeletionPending, trouble.Copy == null),
                    Is.EqualTo((FineStoreReason.OtherRules, true, true, false, true)), trouble.Diagnostic);
                AssertSameState(old, WithoutKept(DirectoryState(directory)));
                Assert.That(Directory.GetDirectories(directory, "save.json.old-*").Length, Is.EqualTo(time - 1), "Nothing moves before the choice.");
                using (FineStoreSession.Acquire(path, bench.Files))
                    Assert.That(NativePlay.StartOver(setup, out _), Is.EqualTo(FineStoreReason.InUse), "Another window has it.");
                AssertSameState(old, WithoutKept(DirectoryState(directory)));

                Assert.That(NativePlay.StartOver(setup, out string diagnostic), Is.Null, diagnostic);
                AssertSameState(old, Kept(FineStorePaths.OtherRules(path, time)));
                Assert.That(WithoutKept(DirectoryState(directory)), Is.Empty, "The place is free.");
                var play = OpenPreview(setup);
                Assert.That(play.IsNew, Is.True); Assert.That(play.StartTrouble, Is.Null);
                Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
                play = OpenPreview(setup);
                Assert.That(play.IsNew, Is.False, "The new dungeon is a normal save.");
                Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
                AssertSameState(old, Kept(FineStorePaths.OtherRules(path, time)));
                // Once more: the first folder stays, and the next one gets its own number.
                if (time == 1) RestoreDirectory(directory, old.Concat(DirectoryState(directory)
                    .Where(pair => pair.Key.StartsWith("save.json.old-", StringComparison.Ordinal))).ToDictionary(pair => pair.Key, pair => pair.Value));
            }
            if (change == "version") return;
            // The version that knows the old rules still opens what was kept.
            RestoreDirectory(directory, Kept(FineStorePaths.OtherRules(path, 1)));
            AssertSameState(played, DirectoryState(directory));
            ChangeRules(bench, false);
            AssertNoTrouble(bench, played["save.json"]);
        }

        // The game ends at every single step of putting the old save away, also when that save was in the middle of its last
        // step. The old save is whole at its place or whole in its folder every time, and the player can go on.
        [Test, Timeout(600000)]
        public void H1FinePuttingAnotherVersionsSaveAwayCanEndAnywhere([Values("closed", "the document is new", "the document is old")] string moment)
        {
            var bench = Protected(out _);
            string path = bench.Path, directory = Path.GetDirectoryName(path), current = path + ".fine-input.receipt";
            byte[] document = File.ReadAllBytes(path), receipt = File.ReadAllBytes(current);
            var last = FineAcceptedInputReceipt.Read(receipt);
            if (moment != "closed")
            {
                File.WriteAllBytes(path + ".fine-input.pending", receipt);
                File.WriteAllBytes(current, File.ReadAllBytes(FineStorePaths.PreviousReceipt(path)));
                if (moment == "the document is old")
                {
                    File.WriteAllBytes(path, File.ReadAllBytes(FineStorePaths.Previous(path)));
                    File.WriteAllBytes(path + ".canonical-write-" + last.Predecessor.Substring(0, 16) + "-" + last.Candidate.Substring(0, 16) + ".candidate", document);
                }
            }
            byte[] expected = File.ReadAllBytes(path);
            var old = DirectoryState(directory);
            var known = PreviewSetup(bench, new LiveClock(1)); var knownContext = bench.NewContext();
            ChangeRules(bench, true);
            var setup = PreviewSetup(bench, new LiveClock(1));
            int evidence = bench.Profile.Canonical.Serialized.MaximumCollectionRecords, here = 0, kept = 0, crash = 0;
            for (; ; crash++)
            {
                Assert.That(crash, Is.LessThan(600));
                RemoveKept(directory); RestoreDirectory(directory, old);
                var crashing = new CrashingStoreFileSystem(bench.Files, crash);
                try
                {
                    ExactCompleteSaveAtomicPersistence.SetOtherRulesAside(path, crashing, Held(path, crashing), bench.NewContext(),
                        FineRootTestLimits.Production.Store.StoreFiles, evidence);
                }
                catch (IOException) { Assert.That(crashing.Crashed, Is.True, moment); }
                Release(path);
                string what = $"{moment}, crash {crash}";
                bool complete = IsKept(directory, old);
                if (!crashing.Crashed) { Assert.That(complete, Is.True, what); break; }
                var trouble = Trouble(setup);
                Assert.That(trouble.CanStartOver, Is.True, what + ": " + trouble.Reason);
                if (trouble.Reason == FineStoreReason.OtherRules)
                {
                    here++;
                    CollectionAssert.AreEqual(expected, File.ReadAllBytes(path), what);
                    // The version that wrote it opens it. A copy of the folder is used, so that this changes nothing here.
                    var now = DirectoryState(directory);
                    if (crash % 7 == 0 || complete)
                    {
                        var play = OpenPreview(known);
                        Assert.That(play.IsNew, Is.False, what); Assert.That(play.StartTrouble, Is.Null, what);
                        Assert.That(play.Close(), Is.True, what);
                        RestoreDirectory(directory, now);
                    }
                }
                else
                {
                    kept++;
                    Assert.That(trouble.Reason, Is.EqualTo(FineStoreReason.DeletionPending), what);
                    Assert.That(complete, Is.True, what + ": the whole save is in its folder.");
                }
                Assert.That(NativePlay.StartOver(setup, out string diagnostic), Is.Null, what + ": " + diagnostic);
                Assert.That(WithoutKept(DirectoryState(directory)), Is.Empty, what);
                Assert.That(IsKept(directory, old) || trouble.Reason == FineStoreReason.OtherRules && Directory.GetDirectories(directory, "save.json.old-*")
                    .Any(folder => File.Exists(Path.Combine(folder, "save.json")) && File.ReadAllBytes(Path.Combine(folder, "save.json")).AsSpan().SequenceEqual(expected)),
                    Is.True, what);
            }
            Assert.That(here, Is.GreaterThan(10)); Assert.That(kept, Is.GreaterThan(5));
            TestContext.WriteLine($"OTHER RULES {moment}: crashPoints={crash} here={here} kept={kept}");
        }

        // Damage is never taken for other rules, whatever the rules are: nothing is offered as whole, moved or deleted.
        [Test, Timeout(600000)]
        public void H1FineADamagedSaveOfOtherRulesIsNotAWholeOne([Values("game data", "version")] string change)
        {
            var bench = Protected(out _);
            string path = bench.Path, directory = Path.GetDirectoryName(path), receipt = path + ".fine-input.receipt";
            string store = FineStorePaths.StoreDirectory(path);
            string record = Path.Combine(store, FineNativeBootstrap.RecordNames(File.ReadAllBytes(path), bench.NewContext()).OrderBy(name => name, StringComparer.Ordinal).First());
            if (change == "version") WriteAsAnotherVersion(path); else ChangeRules(bench, true);
            var setup = PreviewSetup(bench, new LiveClock(1));
            var whole = DirectoryState(directory);
            void Flip(string file, int at) { byte[] bytes = File.ReadAllBytes(file); bytes[at] ^= 1; File.WriteAllBytes(file, bytes); }
            int size = whole["save.json"].Length, evidence = whole["save.json.fine-input.receipt"].Length;
            var cases = new List<(string What, Action Damage)> {
                ("the document is empty", () => File.WriteAllBytes(path, Array.Empty<byte>())),
                ("the document is gone", () => File.Delete(path)),
                ("the document has a second end", () => File.WriteAllBytes(path, whole["save.json"].Concat(new byte[] { 32 }).ToArray())),
                ("the document is the one before", () => File.WriteAllBytes(path, File.ReadAllBytes(FineStorePaths.Previous(path)))),
                ("the receipt is gone", () => File.Delete(receipt)),
                ("the receipt is the one before", () => File.WriteAllBytes(receipt, File.ReadAllBytes(FineStorePaths.PreviousReceipt(path)))),
                ("a record is damaged", () => Flip(record, new FileInfo(record).Length > 200 ? 200 : 0)),
                ("a record is gone", () => File.Delete(record)),
                ("a stranger's last step", () => File.WriteAllBytes(path + ".canonical-write-" + new string('a', 16) + "-" + new string('b', 16) + ".candidate", new byte[] { 1 })) };
            // Every byte of the receipt counts, except the two names of the save before: nothing here can prove those.
            var named = FineAcceptedInputReceipt.Read(whole["save.json.fine-input.receipt"], anyRules: true);
            string plain = System.Text.Encoding.GetEncoding(28591).GetString(whole["save.json.fine-input.receipt"]);
            bool OfTheOneBefore(int at) => new[] { named.Predecessor, named.PreviousReceipt }.Any(name =>
                plain.IndexOf(name, StringComparison.Ordinal) is var from && from >= 0 && at >= from && at < from + name.Length);
            for (int part = 0; part < 24; part++)
            {
                int inDocument = (int)((size - 1L) * part / 23), inReceipt = (evidence - 1) * part / 23;
                cases.Add(("the document is damaged at " + inDocument, () => Flip(path, inDocument)));
                if (!OfTheOneBefore(inReceipt)) cases.Add(("the receipt is damaged at " + inReceipt, () => Flip(receipt, inReceipt)));
            }
            Assert.That(Trouble(setup).KeepsSave, Is.True, "Whole before the damage.");
            foreach (var (what, damage) in cases)
            {
                RestoreDirectory(directory, whole);
                damage();
                var damaged = DirectoryState(directory);
                var trouble = Trouble(setup);
                Assert.That(trouble.Reason, Is.Not.EqualTo(FineStoreReason.OtherRules), what);
                Assert.That((trouble.KeepsSave, trouble.CanStartOver), Is.EqualTo((false, false)), what);
                Assert.That(NativePlay.StartOver(setup, out _), Is.Not.Null, what);
                AssertSameState(damaged, DirectoryState(directory));
                Assert.That(Directory.GetDirectories(directory, "save.json.old-*"), Is.Empty, what);
            }
            // A file of someone else in the folder of the records: whole, but nothing starts that could not be finished.
            RestoreDirectory(directory, whole);
            File.WriteAllBytes(Path.Combine(store, "notes.txt"), new byte[] { 1 });
            var foreign = DirectoryState(directory);
            Assert.That(NativePlay.StartOver(setup, out _), Is.Not.Null);
            AssertSameState(foreign, DirectoryState(directory));
            Assert.That(Directory.GetDirectories(directory, "save.json.old-*"), Is.Empty);
        }

        // The game ended while it created a save, and the next version has other rules: the player is never stuck.
        [Test, Timeout(600000)]
        public void H1FineAnUnfinishedCreationOfAnotherVersionNeverStopsThePlayer()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Release(bench.Path);
            string path = bench.Path, directory = Path.GetDirectoryName(path);
            var known = bench.Inputs;
            ChangeRules(bench, true);
            var setup = PreviewSetup(bench, new LiveClock(1));
            int set = 0, unfinished = 0, free = 0;
            for (int crash = 0; ; crash++)
            {
                Assert.That(crash, Is.LessThan(50));
                RemoveKept(directory); RestoreDirectory(directory, new Dictionary<string, byte[]>());
                var crashing = new CrashingStoreFileSystem(bench.Files, crash);
                CreateHeld(path, crashing, new SaveData(), bench.Fixture.Production, bench.Profile, bench.Acquisition, known,
                    new UnixTimePoint(100, 0), bench.Manifest, bench.Floors);
                Release(path);
                var state = DirectoryState(directory);
                var play = NativePlay.Open(setup, out NativePlay.Trouble trouble);
                if (play != null) { liveDungeons.Add(play.Live); Assert.That(play.IsNew, Is.True); Assert.That(play.Close(), Is.True); free++; }
                else
                {
                    Assert.That(trouble.CanStartOver, Is.True, $"crash {crash}: {trouble.Reason}");
                    if (trouble.KeepsSave) set++; else unfinished++;
                    Assert.That(NativePlay.StartOver(setup, out string diagnostic), Is.Null, $"crash {crash}: {diagnostic}");
                    Assert.That(IsKept(directory, state), Is.EqualTo(trouble.KeepsSave), "crash " + crash);
                    play = OpenPreview(setup);
                    Assert.That(play.IsNew, Is.True); Assert.That(play.Close(), Is.True);
                }
                if (!crashing.Crashed) break;
            }
            TestContext.WriteLine($"CREATION of other rules: kept={set} unfinished={unfinished} nothing there={free}");
            Assert.That(set, Is.GreaterThan(1)); Assert.That(unfinished, Is.GreaterThan(0));
        }
    }
}
#endif
