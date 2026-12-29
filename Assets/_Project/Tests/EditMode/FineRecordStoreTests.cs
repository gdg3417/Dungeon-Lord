#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The native record store fine.store.v1 (root format revision 2, sections 6 and 7; revision 3, sections 3 to 6) as the
    // timed-save writer uses it (timed-save design, 3.2). In memory, with synthetic documents and records.
    public sealed class FineRecordStoreTests
    {
        private const string SaveDirectory = @"C:\fine-store-fixture";
        private const string SavePath = SaveDirectory + @"\slot.sav";
        private static readonly string Store = SavePath + ".fine-records";

        private static FineStoreLimits Production
        {
            get
            {
                FineStoreLimitsLoadResult result = FineStoreLimitsLoader.Load(File.ReadAllBytes(FineStoreLimitsLoader.ProductionPath));
                Assert.That(result.IsSuccess, result.Reason);
                return result.Limits;
            }
        }

        private static FineStoreLimits Small(int storeFiles = 12, int closure = 8192, int record = 1024)
        {
            string json = "{\"Schema\":\"fine_store_limits\",\"SchemaVersion\":1," + string.Join(",", new[]
            {
                "MaximumTemplateBytes", "MaximumPrimaryBytes", "MaximumPrimaryFloorBytes", "MaximumPrimaryHistoryBytes",
                "MaximumRuntimeBytes", "MaximumRuntimeFloorBytes", "MaximumHistoryBytes", "MaximumFloorPageBytes",
                "MaximumExpeditionBytes", "MaximumApparatusBytes", "MaximumContinuityBytes", "MaximumManifestBytes"
            }.Select(name => "\"" + name + "\":" + record)) +
                ",\"MaximumHistoryReferences\":100,\"MaximumExpeditionReferences\":32,\"MaximumFloorPageReferences\":8," +
                "\"MaximumFloorPageEntries\":64,\"MaximumClosureBytes\":" + closure + ",\"MaximumStoreFiles\":" + storeFiles +
                ",\"MaximumListEntries\":256,\"MaximumDocumentNodes\":10256,\"MaximumDocumentRecords\":5392,\"MaximumDocumentBytes\":1376846}\n";
            FineStoreLimitsLoadResult result = FineStoreLimitsLoader.Load(json);
            Assert.That(result.IsSuccess, result.Reason);
            return result.Limits;
        }

        private static byte[] Frame(string kind, string payload, params FineRecordReference[] references) =>
            FineCodecFrame.Write(kind, FineRecordKind.Version, references, Encoding.UTF8.GetBytes(payload));

        // A two-floor root shape: template, primary and runtime sharing one floor page of two floors, one history entry.
        private sealed class Root
        {
            internal readonly CandidateRecordResolver Candidate;
            internal readonly List<FineRecordReference> Roots = new List<FineRecordReference>();
            internal readonly List<FineRecordReference> All = new List<FineRecordReference>();

            internal Root(FineStoreLimits limits, string floorOne, string floorTwo = "floor-2", string history = "history-1")
            {
                Candidate = new CandidateRecordResolver(limits);
                FineRecordReference template = Add(FineRecordKind.Template, "template");
                FineRecordReference p1 = Add(FineRecordKind.PrimaryFloor, "p:" + floorOne);
                FineRecordReference r1 = Add(FineRecordKind.RuntimeFloor, "r:" + floorOne);
                FineRecordReference p2 = Add(FineRecordKind.PrimaryFloor, "p:" + floorTwo);
                FineRecordReference r2 = Add(FineRecordKind.RuntimeFloor, "r:" + floorTwo);
                FineRecordReference page = Add(FineRecordKind.FloorPage, "page", p1, r1, p2, r2);
                FineRecordReference ph = Add(FineRecordKind.PrimaryHistory, "ph:" + history);
                FineRecordReference h = Add(FineRecordKind.History, "h:" + history);
                FineRecordReference primary = Add(FineRecordKind.Primary, "primary", page, ph);
                FineRecordReference runtime = Add(FineRecordKind.Runtime, "runtime", page, h);
                FineRecordReference apparatus = Add(FineRecordKind.Apparatus, "apparatus");
                FineRecordReference continuity = Add(FineRecordKind.Continuity, "continuity");
                Roots.AddRange(new[] { template, primary, runtime, apparatus, continuity });
            }

            private FineRecordReference Add(string kind, string payload, params FineRecordReference[] references)
            {
                FineRecordReference reference = Candidate.Add(kind, Frame(kind, payload, references));
                All.Add(reference);
                return reference;
            }
        }

        // One open save: its session, its writer and the synthetic saves that follow each other.
        private sealed class Slot : IDisposable
        {
            private static readonly SpatialSerializedInputLimits Serialized = new SpatialSerializedInputLimits(1 << 16, 4096, 1024, 4096, 8);
            internal readonly MemoryStoreFileSystem Files;
            private readonly FineStoreLimits limits;
            internal readonly FineStoreSession Session;
            internal ExactCompleteSaveAtomicPersistence.TimedSaveWriter Writer;
            private readonly FineSavePublicationBinding first;

            internal Slot(MemoryStoreFileSystem files, FineStoreLimits limits)
            {
                Files = files; this.limits = limits;
                Session = FineStoreSession.Acquire(SavePath, files);
                string root = new string('1', 64);
                first = new FineSavePublicationBinding(new string('c', 32), 1, FineForegroundReference.Create(root, new string('2', 64), root, 0,
                    new FineOuterTime(0, 0), 0, Serialized), new UnixTimePoint(100, 0));
                byte[] document = Encoding.UTF8.GetBytes("document 1");
                var receipt = FineAcceptedInputReceipt.Issue(first, document, null, Serialized);
                files.Put(SavePath, document); files.Put(SavePath + ".fine-input.receipt", receipt.Encode());
                Writer = NewWriter(receipt, first);
            }

            internal ExactCompleteSaveAtomicPersistence.TimedSaveWriter NewWriter(FineAcceptedInputReceipt receipt, FineSavePublicationBinding binding = null) =>
                new ExactCompleteSaveAtomicPersistence.TimedSaveWriter(SavePath, Files, Session, limits, Serialized, receipt, binding ?? first,
                    Array.Empty<string>());

            // The next save of this slot, holding the records of `root`.
            internal FineNativeBootstrap.SavedDungeon Next(Root root, string text)
            {
                var head = Writer.Head;
                long sequence = head.Sequence + 1, at = head.Accepted + 1;
                var boundary = new FineForegroundReference.RootBoundary(sequence, at, new FineOuterTime(at, 0), new UnixTimePoint(100, 0));
                var reference = FineForegroundReference.Create(FineCodec.Hex(FineCodec.Sha256(Encoding.UTF8.GetBytes(text))), head.RecoveryContext,
                    head.Confirmed, at, new FineOuterTime(at, 0), at, Serialized, boundary);
                var binding = new FineSavePublicationBinding(head.SaveId, sequence, reference, new UnixTimePoint(100, 0),
                    rootTransition: new FineReferenceRootTransition(head.ReferenceRoot, head.Transcript));
                byte[] document = Encoding.UTF8.GetBytes(text);
                return new FineNativeBootstrap.SavedDungeon(document, FineRecordClosure.Compute(root.Roots, root.Candidate, limits).Records,
                    FineAcceptedInputReceipt.Issue(binding, document, head, Serialized),
                    new DetachedCompleteSaveValidationResult(document, null) { FinePublication = binding }, null);
            }

            internal void Save(Root root, string text)
            {
                var saved = Next(root, text);
                Assert.That(Writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Done), Writer.Diagnostic);
                Assert.That(Files.ReadAllBytes(SavePath), Is.EqualTo(saved.Document));
            }

            public void Dispose() => Session.Dispose();
        }

        [Test]
        public void ASaveWritesEachRecordOnceUnderItsDigestAndRewritesOnlyChangedRecords()
        {
            var files = new MemoryStoreFileSystem();
            using var slot = new Slot(files, Production);
            var first = new Root(Production, "floor-1");
            int writes = files.DurableWrites;
            slot.Save(first, "document 2");
            Assert.That(files.DurableWrites - writes, Is.EqualTo(12 + 2 + 2), "Every record, the receipt and the document, and the copy of the save before");
            foreach (FineRecordReference reference in first.All)
                Assert.That(FineCodec.Hex(FineCodec.Sha256(files.ReadAllBytes(Path.Combine(Store, reference.Name)))), Is.EqualTo(reference.Name));
            Assert.That(files.NamesIn(Store).Where(FineStorePaths.IsTemporaryName), Is.Empty);

            // Same records again: none is rewritten.
            writes = files.DurableWrites;
            slot.Save(first, "document 3");
            Assert.That(files.DurableWrites - writes, Is.EqualTo(2 + 2));

            // One floor changes: its two floor records, the page, primary and runtime are new; the other floor,
            // template, history, apparatus and continuity are not rewritten. The save before keeps its records, and the
            // cleanup of the next save removes them.
            var second = new Root(Production, "floor-1-changed");
            writes = files.DurableWrites; int deletes = files.Deletes;
            slot.Save(second, "document 4");
            Assert.That(files.DurableWrites - writes, Is.EqualTo(5 + 2 + 2));
            Assert.That(files.Deletes - deletes, Is.EqualTo(2), "The older copy.");
            AssertComplete(files, first); AssertComplete(files, second);
            Assert.That(Encoding.UTF8.GetString(files.ReadAllBytes(FineStorePaths.Previous(SavePath))), Is.EqualTo("document 3"));
            Assert.That(FineAcceptedInputReceipt.Read(files.ReadAllBytes(FineStorePaths.PreviousReceipt(SavePath))).Candidate,
                Is.EqualTo(FineCodec.Hex(FineCodec.Sha256(Encoding.UTF8.GetBytes("document 3")))));
            deletes = files.Deletes;
            slot.Save(second, "document 5");
            Assert.That(files.Deletes - deletes, Is.EqualTo(2 + 5));
            Assert.That(files.NamesIn(Store).OrderBy(n => n, StringComparer.Ordinal),
                Is.EqualTo(second.All.Select(r => r.Name).Append(FineStorePaths.LockName).Distinct().OrderBy(n => n, StringComparer.Ordinal)));
        }

        [Test]
        public void DiskResolverRefusesMissingTruncatedWrongHashWrongKindAndOversizedRecords()
        {
            FineStoreLimits limits = Small();
            var files = new MemoryStoreFileSystem();
            files.Directories.Add(Store);
            byte[] bytes = Frame(FineRecordKind.History, "history");
            var reference = new FineRecordReference(FineRecordKind.History, FineRecordKind.Version, FineCodec.Sha256(bytes));
            string path = Path.Combine(Store, reference.Name);
            DiskRecordResolver disk = DiskRecordResolver.For(SavePath, files, limits);

            AssertRefused(() => disk.Read(reference), FineStoreReason.RecordInvalid, "missing");
            files.Put(path, bytes);
            Assert.That(disk.Read(reference).Bytes, Is.EqualTo(bytes));

            files.Put(path, bytes.Take(bytes.Length - 1).ToArray());
            AssertRefused(() => disk.Read(reference), FineStoreReason.RecordInvalid, "truncated");
            byte[] flipped = (byte[])bytes.Clone(); flipped[flipped.Length - 1] ^= 1;
            files.Put(path, flipped);
            AssertRefused(() => disk.Read(reference), FineStoreReason.RecordInvalid, "wrong hash");

            // Right hash, but the reference names another kind than the frame carries.
            files.Put(path, bytes);
            AssertRefused(() => disk.Read(new FineRecordReference(FineRecordKind.Runtime, FineRecordKind.Version, reference.Digest)),
                FineStoreReason.RecordInvalid, "wrong kind");
            foreach (int other in new[] { FineRecordKind.Version - 1, FineRecordKind.Version + 1 })
                AssertRefused(() => disk.Read(new FineRecordReference(FineRecordKind.History, (ushort)other, reference.Digest)),
                    FineStoreReason.RecordInvalid, "a version from before the last format change, and an unknown one");
            AssertRefused(() => disk.Read(new FineRecordReference("fine.record.unknown", FineRecordKind.Version, reference.Digest)),
                FineStoreReason.RecordInvalid, "unknown kind");

            byte[] large = Frame(FineRecordKind.History, new string('x', 2000));
            var largeReference = new FineRecordReference(FineRecordKind.History, FineRecordKind.Version, FineCodec.Sha256(large));
            files.Put(Path.Combine(Store, largeReference.Name), large);
            AssertRefused(() => disk.Read(largeReference), FineStoreReason.RecordInvalid, "over the kind's byte limit");

            // A redirected record is never read.
            files.Put(path, bytes);
            files.Redirected.Add(path);
            AssertRefused(() => disk.Read(reference), FineStoreReason.RecordInvalid, "reparse point");
        }

        [Test]
        public void ClosureIsDeterministicAndRefusesBeyondItsBoundsOrUnderTwoKinds()
        {
            FineStoreLimits limits = Production;
            var root = new Root(limits, "floor-1");
            FineRecordClosure closure = FineRecordClosure.Compute(root.Roots, root.Candidate, limits);
            Assert.That(closure.Records.Select(r => r.Reference.Name), Is.EqualTo(
                FineRecordClosure.Compute(root.Roots, root.Candidate, limits).Records.Select(r => r.Reference.Name)));
            Assert.That(closure.Records.Count, Is.EqualTo(12));
            Assert.That(closure.Bytes, Is.EqualTo(closure.Records.Sum(r => (long)r.Bytes.Length)));

            AssertRefused(() => FineRecordClosure.Compute(root.Roots, root.Candidate, Small(storeFiles: 11)),
                FineStoreReason.Capacity, "file bound");
            Assert.That(closure.Bytes, Is.GreaterThan(513));
            FineStoreLimits tight = Small(closure: (int)closure.Bytes - 1, record: 512);
            AssertRefused(() => FineRecordClosure.Compute(root.Roots, Recheck(root, tight), tight), FineStoreReason.Capacity,
                "aggregate bound");

            var candidate = new CandidateRecordResolver(limits);
            FineRecordReference history = candidate.Add(FineRecordKind.History, Frame(FineRecordKind.History, "same"));
            var aliased = new FineRecordReference(FineRecordKind.PrimaryHistory, 1, history.Digest);
            AssertRefused(() => FineRecordClosure.Compute(new[] { history, aliased }, candidate, limits),
                FineStoreReason.RecordInvalid, "one name under two kinds");
        }

        private static CandidateRecordResolver Recheck(Root root, FineStoreLimits limits)
        {
            var candidate = new CandidateRecordResolver(limits);
            foreach (FineRecordReference reference in root.All) candidate.Add(reference.Kind, root.Candidate.Read(reference).Bytes);
            return candidate;
        }

        [Test]
        public void CleanupDeletesOnlyExactTemporaryNamesAndUnusedDigestFiles()
        {
            var files = new MemoryStoreFileSystem();
            using var slot = new Slot(files, Production);
            string orphan = Path.Combine(Store, new string('a', 64));
            string redirectedOrphan = Path.Combine(Store, new string('b', 64));
            string[] kept =
            {
                Path.Combine(Store, new string('F', 64)), Path.Combine(Store, new string('c', 63)),
                Path.Combine(Store, new string('c', 64) + ".old"), Path.Combine(Store, FineStorePaths.LockName),
                Path.Combine(Store, ".tmp-01-2"), Path.Combine(Store, ".TMP-5-5"), Path.Combine(Store, ".tmp-1-"),
                Path.Combine(Store, ".tmp-1-2.bak"), Path.Combine(Store, "notes.txt"), redirectedOrphan
            };
            string[] removed = { orphan, Path.Combine(Store, ".tmp-1-2"), Path.Combine(Store, ".tmp-40-0") };
            foreach (string path in kept.Concat(removed)) files.Put(path, new byte[] { 1 });
            files.Redirected.Add(redirectedOrphan);
            files.Directories.Add(Path.Combine(Store, new string('d', 64)));
            slot.Save(new Root(Production, "floor-1"), "document 2");
            foreach (string path in kept) Assert.That(files.Exists(path), Is.True, path);
            foreach (string path in removed) Assert.That(files.Exists(path), Is.False, path);
            Assert.That(files.Directories, Does.Contain(Path.Combine(Store, new string('d', 64))));
        }

        // A store over its file limit, before or after this save's records are counted, refuses before anything is written.
        [TestCase(16, 16)]
        [TestCase(13, 2)]
        public void AStoreOverItsFileLimitWritesAndDeletesNothing(int limit, int present)
        {
            FineStoreLimits limits = Small(storeFiles: limit);
            var files = new MemoryStoreFileSystem();
            using var slot = new Slot(files, limits);
            for (int i = 0; i < present; i++) files.Put(Path.Combine(Store, "notes-" + i), new byte[] { 1 });
            var saved = slot.Next(new Root(limits, "floor-1"), "document 2");
            var before = files.NamesIn(Store).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            int writes = files.DurableWrites;
            Assert.That(slot.Writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Failed));
            Assert.That(files.NamesIn(Store).OrderBy(n => n, StringComparer.Ordinal), Is.EqualTo(before));
            Assert.That(files.Deletes, Is.Zero);
            Assert.That(files.DurableWrites, Is.EqualTo(writes + 2), "Only the copy of the save that stays.");
            Assert.That(files.ReadAllBytes(SavePath), Is.EqualTo(Encoding.UTF8.GetBytes("document 1")));
        }

        private static void AssertComplete(MemoryStoreFileSystem files, Root root)
        {
            foreach (FineRecordReference reference in root.All)
                Assert.That(FineCodec.Hex(FineCodec.Sha256(files.ReadAllBytes(Path.Combine(Store, reference.Name)))), Is.EqualTo(reference.Name));
        }

        // Every failed save leaves its new records behind. They make room when it is needed, and only they: the save on disk
        // keeps every record, so does the copy of the save before, and unknown files stay.
        [Test]
        public void FailedSavesNeverFillTheStore()
        {
            FineStoreLimits limits = Small(storeFiles: 30);
            var files = new MemoryStoreFileSystem();
            using var slot = new Slot(files, limits);
            var root = new Root(limits, "floor-1");
            slot.Save(root, "document 2");
            files.Put(Path.Combine(Store, "notes.txt"), new byte[] { 1 });
            for (int i = 0; i < 12; i++)
            {
                files.FailMoveAfter = 5; // The five new records are written; the receipt is not.
                Assert.That(slot.Writer.Write(slot.Next(new Root(limits, "floor-1-" + i), "document 3." + i)), Is.EqualTo(TimedSaveOutcome.Failed));
                Assert.That(slot.Writer.Diagnostic, Does.Contain("injected move failure"), "Save " + i + " had room.");
                Assert.That(files.NamesIn(Store).Count(), Is.LessThanOrEqualTo(30));
                AssertComplete(files, root);
                Assert.That(files.ReadAllBytes(SavePath), Is.EqualTo(Encoding.UTF8.GetBytes("document 2")));
            }
            files.FailMoveAfter = -1;
            var last = new Root(limits, "floor-1-last");
            slot.Save(last, "document 3");
            AssertComplete(files, last); AssertComplete(files, root);
            Assert.That(files.NamesIn(Store).Count(), Is.EqualTo(12 + 5 + 2), "The records of both saves, the lock and the unknown file.");
        }

        // A store that already holds more files than its limit, for example from an earlier version, is cleaned by the next save.
        [Test]
        public void AStoreOverItsFileLimitRecoversWhenTheExtraFilesAreUnusedRecords()
        {
            FineStoreLimits limits = Small(storeFiles: 30);
            var files = new MemoryStoreFileSystem();
            using var slot = new Slot(files, limits);
            var root = new Root(limits, "floor-1");
            slot.Save(root, "document 2");
            for (int i = 0; i < 40; i++) files.Put(Path.Combine(Store, i.ToString("x64")), new byte[] { 1 });
            files.Put(Path.Combine(Store, ".tmp-1-7"), new byte[] { 1 });
            files.Put(Path.Combine(Store, "notes.txt"), new byte[] { 1 });
            files.FailMoveAfter = 5;
            Assert.That(slot.Writer.Write(slot.Next(new Root(limits, "floor-1-next"), "document 3")), Is.EqualTo(TimedSaveOutcome.Failed));
            AssertComplete(files, root);
            files.FailMoveAfter = -1;
            var next = new Root(limits, "floor-1-next");
            slot.Save(next, "document 3");
            AssertComplete(files, next); AssertComplete(files, root);
            Assert.That(files.NamesIn(Store).Count(), Is.EqualTo(12 + 5 + 2));
            Assert.That(files.Exists(Path.Combine(Store, "notes.txt")), Is.True);
        }

        // A record that is there but cannot be read is replaced from memory, like one with wrong bytes.
        [Test]
        public void ARecordThatCannotBeReadIsReplacedFromMemory()
        {
            var files = new MemoryStoreFileSystem();
            using var slot = new Slot(files, Production);
            var root = new Root(Production, "floor-1");
            slot.Save(root, "document 2");
            foreach (FineRecordReference reference in root.All) files.Unreadable.Add(Path.Combine(Store, reference.Name));
            slot.Save(root, "document 3");
            AssertComplete(files, root);
        }

        [Test]
        public void AFailedSaveLeavesTemporaryFilesAndTheSameSaveSucceedsAgain()
        {
            var files = new MemoryStoreFileSystem { FailMoveAfter = 3 };
            using var slot = new Slot(files, Production);
            var saved = slot.Next(new Root(Production, "floor-1"), "document 2");
            Assert.That(slot.Writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Failed));
            Assert.That(files.NamesIn(Store).Where(FineStorePaths.IsTemporaryName), Is.Not.Empty);
            Assert.That(files.ReadAllBytes(SavePath), Is.EqualTo(Encoding.UTF8.GetBytes("document 1")));

            files.FailMoveAfter = -1;
            Assert.That(slot.Writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Done), slot.Writer.Diagnostic);
            Assert.That(files.NamesIn(Store).Where(FineStorePaths.IsTemporaryName), Is.Empty);
            Assert.That(files.NamesIn(Store).Count(), Is.EqualTo(12 + 1));
        }

        // Another writer moved the save on, or this session no longer holds the lock: nothing is touched.
        [Test]
        public void AStaleHeadOrAReleasedLockLeavesTheStoreUntouched()
        {
            var files = new MemoryStoreFileSystem();
            using var slot = new Slot(files, Production);
            files.Put(Path.Combine(Store, ".tmp-3-0"), new byte[] { 1 });
            files.Put(Path.Combine(Store, new string('a', 64)), new byte[] { 1 });
            var root = new Root(Production, "floor-1");
            var saved = slot.Next(root, "document 2");
            files.Put(SavePath, Encoding.UTF8.GetBytes("another document"));
            int before = files.Count, mutations = files.Deletes + files.DurableWrites + files.Moves;
            Assert.That(slot.Writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Unknown));
            files.Put(SavePath, Encoding.UTF8.GetBytes("document 1"));
            slot.Session.Dispose();
            Assert.That(slot.Writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Failed));
            Assert.That(slot.Writer.Diagnostic, Is.EqualTo(FineStoreReason.InUse));
            Assert.That(files.Count, Is.EqualTo(before));
            Assert.That(files.Deletes + files.DurableWrites + files.Moves, Is.EqualTo(mutations));
        }

        [Test]
        public void AFileSystemWithoutTheStoreDurabilityModelIsRefusedBeforeWriting()
        {
            var plain = new PlainFileSystem();
            AssertRefused(() => FineStoreSession.Acquire(SavePath, plain), FineStoreReason.DurabilityUnavailable, "no store interface");
            Assert.That(plain.Calls, Is.Zero);

            var files = new MemoryStoreFileSystem();
            using var slot = new Slot(files, Production);
            files.FlushFails = true;
            Assert.Throws<IOException>(() => slot.NewWriter(slot.Writer.Head), "The folder cannot be flushed");
            files.FlushFails = false;
            files.Redirected.Add(Store);
            Assert.Throws<IOException>(() => slot.NewWriter(slot.Writer.Head), "A redirected store");
            Assert.That(files.DurableWrites + files.Moves + files.Deletes, Is.Zero);
        }

        [Test]
        public void AFailedCleanupNeverUndoesAFinishedSaveAndTheNextSaveTriesAgain()
        {
            var files = new MemoryStoreFileSystem();
            using var slot = new Slot(files, Production);
            slot.Save(new Root(Production, "floor-1"), "document 2");
            files.FailDeletes = true;
            var second = new Root(Production, "floor-1-next");
            slot.Save(second, "document 3");
            Assert.That(slot.Writer.Diagnostic, Is.Not.Null);
            files.FailDeletes = false;
            int deletes = files.Deletes;
            slot.Save(second, "document 4");
            Assert.That(files.Deletes - deletes, Is.EqualTo(2 + 5), "The older copy and the records that only the first save used.");
        }

        [Test]
        public void StoreNamesAreRecognisedExactly()
        {
            Assert.That(FineStorePaths.IsDigestName(new string('0', 64)), Is.True);
            Assert.That(FineStorePaths.IsDigestName(new string('F', 64)), Is.False);
            Assert.That(FineStorePaths.IsDigestName(new string('0', 65)), Is.False);
            Assert.That(FineStorePaths.IsTemporaryName(".tmp-0-0"), Is.True);
            Assert.That(FineStorePaths.IsTemporaryName(".tmp-12-345"), Is.True);
            foreach (string name in new[] { ".tmp-", ".tmp-1", ".tmp--1-2", ".tmp-01-1", ".tmp-1-01", ".tmp-1-2-3", ".tmp-1-x", "x.tmp-1-2" })
                Assert.That(FineStorePaths.IsTemporaryName(name), Is.False, name);
            Assert.That(FineStorePaths.Temporary(Store, 12, 3), Is.EqualTo(Path.Combine(Store, ".tmp-12-3")));
        }

        [Test]
        public void SessionLockRefusesASecondHolderAndReleasesOnDispose()
        {
            var files = new MemoryStoreFileSystem();
            using (FineStoreSession session = FineStoreSession.Acquire(SavePath, files))
            {
                Assert.That(session.IsHeld, Is.True);
                Assert.That(files.Directories, Does.Contain(Store));
                AssertRefused(() => FineStoreSession.Acquire(SavePath, files), FineStoreReason.InUse, "second holder");
            }
            using (FineStoreSession again = FineStoreSession.Acquire(SavePath, files)) Assert.That(again.IsHeld, Is.True);
            AssertRefused(() => FineStoreSession.Acquire(SavePath, new PlainFileSystem()), FineStoreReason.DurabilityUnavailable, "no store interface");
        }

        private static void AssertRefused(TestDelegate action, string reason, string label)
        {
            var exception = Assert.Throws<FineStoreException>(action, label);
            Assert.That(exception.Reason, Is.EqualTo(reason), label);
        }

        // Implements only ISpatialMigrationFileSystem: any call fails the test.
        private sealed class PlainFileSystem : ISpatialMigrationFileSystem
        {
            internal int Calls;
            private T Fail<T>() { Calls++; throw new AssertionException("the store must refuse before using this file system"); }
            public bool Exists(string path) => Fail<bool>();
            public byte[] ReadAllBytes(string path) => Fail<byte[]>();
            public void WriteAllBytesDurable(string path, byte[] bytes) => Fail<bool>();
            public void ReplaceSameDirectoryAtomic(string stagingPath, string activePath) => Fail<bool>();
            public void FlushDirectory(string directoryPath) => Fail<bool>();
            public IReadOnlyList<string> EnumerateFiles(string directoryPath, string searchPattern, int maximumResults) =>
                Fail<IReadOnlyList<string>>();
            public bool IsPathContainedWithoutRedirection(string directoryPath, string path) => Fail<bool>();
            public void MoveSameDirectoryAtomic(string sourcePath, string destinationPath) => Fail<bool>();
            public void DeleteFile(string path) => Fail<bool>();
        }

        internal sealed class MemoryStoreFileSystem : IFineStoreFileSystem
        {
            private readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> locks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal readonly HashSet<string> Directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { SaveDirectory };
            internal readonly HashSet<string> Redirected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal readonly HashSet<string> Unreadable = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // Until replaced.
            internal int FailMoveAfter = -1;
            internal bool FlushFails, FailDeletes;
            internal int DurableWrites, Moves, Deletes;

            internal int Count => files.Count;
            internal void Put(string path, byte[] bytes) => files[path] = (byte[])bytes.Clone();
            internal IEnumerable<string> NamesIn(string directory) =>
                files.Keys.Where(p => string.Equals(Path.GetDirectoryName(p), directory, StringComparison.OrdinalIgnoreCase))
                    .Select(Path.GetFileName);

            public bool Exists(string path) => files.ContainsKey(path);
            public byte[] ReadAllBytes(string path) => Unreadable.Contains(path) ? throw new IOException("injected read failure") :
                files.TryGetValue(path, out byte[] bytes) ? (byte[])bytes.Clone() : throw new FileNotFoundException(path);
            public void WriteAllBytesDurable(string path, byte[] bytes)
            {
                if (files.ContainsKey(path) || !Directories.Contains(Path.GetDirectoryName(path))) throw new IOException("create-new");
                files[path] = (byte[])bytes.Clone();
                DurableWrites++;
            }
            public void ReplaceSameDirectoryAtomic(string stagingPath, string activePath)
            {
                if (!files.ContainsKey(stagingPath) || !files.ContainsKey(activePath)) throw new IOException("replace");
                files[activePath] = files[stagingPath];
                Unreadable.Remove(activePath);
                files.Remove(stagingPath);
            }
            public void FlushDirectory(string directoryPath)
            {
                if (FlushFails) throw new IOException("probe");
                if (!Directories.Contains(directoryPath)) throw new IOException("missing");
            }
            public IReadOnlyList<string> EnumerateFiles(string directoryPath, string searchPattern, int maximumResults)
            {
                Assert.That(searchPattern, Does.EndWith("*"));
                if (!Directories.Contains(directoryPath)) throw new DirectoryNotFoundException(directoryPath);
                List<string> listing = files.Keys.Where(p => string.Equals(Path.GetDirectoryName(p), directoryPath,
                    StringComparison.OrdinalIgnoreCase) && Path.GetFileName(p).StartsWith(searchPattern.TrimEnd('*'), StringComparison.OrdinalIgnoreCase)).OrderBy(p => p, StringComparer.Ordinal).ToList();
                if (listing.Count > maximumResults) throw new IOException("listing cap");
                return listing;
            }
            public bool IsPathContainedWithoutRedirection(string directoryPath, string path)
            {
                if (!path.StartsWith(directoryPath.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return false;
                for (string current = path; current.Length > directoryPath.TrimEnd('\\').Length; current = Path.GetDirectoryName(current))
                    if (Redirected.Contains(current)) return false;
                return true;
            }
            public void MoveSameDirectoryAtomic(string sourcePath, string destinationPath)
            {
                if (FailMoveAfter == 0) throw new IOException("injected move failure");
                if (FailMoveAfter > 0) FailMoveAfter--;
                if (!files.ContainsKey(sourcePath) || files.ContainsKey(destinationPath)) throw new IOException("no-clobber");
                files[destinationPath] = files[sourcePath];
                files.Remove(sourcePath);
                Moves++;
            }
            public void DeleteFile(string path)
            {
                if (FailDeletes) throw new IOException("injected delete failure");
                files.Remove(path);
                Deletes++;
            }
            public bool DirectoryExists(string path) => Directories.Contains(path);
            public void CreateDirectoryContained(string containingDirectory, string path)
            {
                if (!string.Equals(Path.GetDirectoryName(path), containingDirectory, StringComparison.OrdinalIgnoreCase) ||
                    !Directories.Contains(containingDirectory)) throw new IOException("not a direct child");
                Directories.Add(path);
            }
            public void DeleteEmptyDirectoryContained(string containingDirectory, string path)
            {
                if (files.Keys.Any(p => string.Equals(Path.GetDirectoryName(p), path, StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("not empty");
                Directories.Remove(path);
            }
            public IDisposable OpenExclusive(string path)
            {
                if (!Directories.Contains(Path.GetDirectoryName(path))) throw new DirectoryNotFoundException(path);
                if (!locks.Add(path)) throw new IOException("sharing violation");
                if (!files.ContainsKey(path)) files[path] = Array.Empty<byte>();
                return new Release(() => locks.Remove(path));
            }

            private sealed class Release : IDisposable
            {
                private Action action;
                internal Release(Action action) { this.action = action; }
                public void Dispose() { action?.Invoke(); action = null; }
            }
        }
    }

    // The store's directory and lock operations on the real Windows file system (revision 3, section 10 item 8).
    public sealed class FineRecordStoreWindowsTests
    {
        private string ownedTemporaryRoot;

        [SetUp] public void OwnWindowsFixturePaths()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("gd66.test.windows_only");
            string export = Environment.GetEnvironmentVariable("DUNGEON_H1F4_TEST_EXPORT_ROOT");
            Assert.That(export, Is.Not.Null.And.Not.Empty, "Windows filesystem qualification requires the existing campaign-owned fixture export root");
            Assert.That(Application.productName, Does.StartWith("Dungeon Lord B3B2 Smoke H1F4 "));
            ownedTemporaryRoot = Path.GetFullPath(Path.Combine(Application.persistentDataPath, "fs-" + Guid.NewGuid().ToString("N").Substring(0, 12)));
            Assert.That(Directory.Exists(ownedTemporaryRoot), Is.False);
            Directory.CreateDirectory(ownedTemporaryRoot);
        }

        [TearDown] public void ReleaseEmptyWindowsFixturePaths()
        {
            if (ownedTemporaryRoot == null || !Directory.Exists(ownedTemporaryRoot)) return;
            // Unexpected leftovers remain owned evidence, never recursive speculative cleanup.
            Assert.That(Directory.GetFileSystemEntries(ownedTemporaryRoot), Is.Empty, "Retain unexpected Windows fixture evidence");
            Directory.Delete(ownedTemporaryRoot);
        }

        [Test]
        public void StoreDirectoryIsCreatedContainedAndDeletedOnlyWhenEmpty()
        {
            var files = new WindowsSpatialMigrationFileSystem();
            string save = Path.Combine(ownedTemporaryRoot, "slot.sav");
            string store = FineStorePaths.StoreDirectory(save);
            Assert.That(files.DirectoryExists(store), Is.False);
            Assert.Throws<IOException>(() => files.CreateDirectoryContained(ownedTemporaryRoot, Path.Combine(store, "nested")));
            files.CreateDirectoryContained(ownedTemporaryRoot, store);
            files.CreateDirectoryContained(ownedTemporaryRoot, store);
            Assert.That(files.DirectoryExists(store), Is.True);
            Assert.That(files.IsPathContainedWithoutRedirection(ownedTemporaryRoot, store), Is.True);

            string record = Path.Combine(store, new string('a', 64));
            files.WriteAllBytesDurable(record, new byte[] { 1, 2, 3 });
            Assert.Throws<IOException>(() => files.DeleteEmptyDirectoryContained(ownedTemporaryRoot, store));
            Assert.That(File.Exists(record), Is.True);
            files.DeleteFile(record);
            Assert.Throws<IOException>(() => files.DeleteEmptyDirectoryContained(store, store));
            files.DeleteEmptyDirectoryContained(ownedTemporaryRoot, store);
            Assert.That(files.DirectoryExists(store), Is.False);
            Assert.Throws<IOException>(() => files.DeleteEmptyDirectoryContained(ownedTemporaryRoot, store));
        }

        // A store directory that is a junction is refused everywhere and what it points at is never touched.
        [Test]
        public void AStoreDirectoryThatIsAJunctionIsRefusedAndItsTargetIsUntouched()
        {
            var files = new WindowsSpatialMigrationFileSystem();
            string save = Path.Combine(ownedTemporaryRoot, "slot.sav");
            string store = FineStorePaths.StoreDirectory(save), target = Path.Combine(ownedTemporaryRoot, "target");
            byte[] frame = FineCodecFrame.Write(FineRecordKind.Template, FineRecordKind.Version, Array.Empty<FineRecordReference>(), new byte[] { 1 });
            var reference = new FineRecordReference(FineRecordKind.Template, FineRecordKind.Version, FineCodec.Sha256(frame));
            string record = Path.Combine(target, reference.Name);
            Directory.CreateDirectory(target);
            try
            {
                File.WriteAllBytes(record, frame);
                var start = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + store + "\" \"" + target + "\"")
                { UseShellExecute = false, CreateNoWindow = true };
                using (var process = System.Diagnostics.Process.Start(start))
                { process.WaitForExit(); Assert.That(process.ExitCode, Is.Zero, "gd66.test.junction_setup_failed"); }
                Assert.That((File.GetAttributes(store) & FileAttributes.ReparsePoint) != 0, Is.True);

                var limits = FineRootTestLimits.Production.Store;
                Assert.That(Assert.Throws<FineStoreException>(() => FineStoreSession.Acquire(save, files)).Reason,
                    Is.EqualTo(FineStoreReason.DurabilityUnavailable), "No session opens through a junction.");
                Assert.That(Assert.Throws<FineStoreException>(() => DiskRecordResolver.For(save, files, limits).Read(reference)).Reason,
                    Is.EqualTo(FineStoreReason.RecordInvalid), "No record is read through a junction.");
                Assert.That(FineStoreEvidence.Present(save, files), Is.True, "Redirected state is evidence, never a clean path.");
                CollectionAssert.AreEqual(new[] { record }, Directory.GetFileSystemEntries(target));
                CollectionAssert.AreEqual(frame, File.ReadAllBytes(record));
            }
            finally
            {
                if (Directory.Exists(store)) Directory.Delete(store);
                if (File.Exists(record)) File.Delete(record);
                if (Directory.Exists(target)) Directory.Delete(target);
            }
        }

        [Test]
        public void SessionLockIsExclusiveAcrossHandlesAndReleasedOnDispose()
        {
            var files = new WindowsSpatialMigrationFileSystem();
            string save = Path.Combine(ownedTemporaryRoot, "slot.sav");
            string store = FineStorePaths.StoreDirectory(save);
            using (FineStoreSession session = FineStoreSession.Acquire(save, files))
            {
                Assert.That(session.IsHeld, Is.True);
                var refused = Assert.Throws<FineStoreException>(() => FineStoreSession.Acquire(save, new WindowsSpatialMigrationFileSystem()));
                Assert.That(refused.Reason, Is.EqualTo(FineStoreReason.InUse));
                Assert.Throws<IOException>(() => File.ReadAllBytes(FineStorePaths.Lock(store)));
            }
            using (FineStoreSession again = FineStoreSession.Acquire(save, files)) Assert.That(again.IsHeld, Is.True);
            Assert.That(new FileInfo(FineStorePaths.Lock(store)).Length, Is.Zero);
            files.DeleteFile(FineStorePaths.Lock(store));
            files.DeleteEmptyDirectoryContained(ownedTemporaryRoot, store);
        }
    }
}
#endif
