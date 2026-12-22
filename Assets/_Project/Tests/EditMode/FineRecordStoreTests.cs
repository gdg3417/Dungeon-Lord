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
    // Root format revision 3, implementation step 3: the native record store fine.store.v1 (revision 2,
    // sections 6 and 7; revision 3, sections 3 to 6). The publication host here is a test double; step 4
    // wires the real H1 root publication to the same sequence.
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

        private static FineStoreLimits Small(int storeFiles = 12, int quarantine = 2, int closure = 8192, int record = 1024)
        {
            string json = "{\"Schema\":\"fine_store_limits\",\"SchemaVersion\":1," + string.Join(",", new[]
            {
                "MaximumTemplateBytes", "MaximumPrimaryBytes", "MaximumPrimaryFloorBytes", "MaximumPrimaryHistoryBytes",
                "MaximumRuntimeBytes", "MaximumRuntimeFloorBytes", "MaximumHistoryBytes", "MaximumFloorPageBytes",
                "MaximumExpeditionBytes", "MaximumApparatusBytes", "MaximumContinuityBytes", "MaximumManifestBytes"
            }.Select(name => "\"" + name + "\":" + record)) +
                ",\"MaximumHistoryReferences\":100,\"MaximumExpeditionReferences\":32,\"MaximumFloorPageReferences\":8," +
                "\"MaximumFloorPageEntries\":64,\"MaximumClosureBytes\":" + closure + ",\"MaximumStoreFiles\":" + storeFiles +
                ",\"MaximumQuarantineFiles\":" + quarantine + ",\"MaximumListEntries\":256}\n";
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

        [Test]
        public void PublicationWritesEachRecordOnceUnderItsDigestAndRewritesOnlyChangedRecords()
        {
            FineStoreLimits limits = Production;
            var files = new MemoryStoreFileSystem();
            var host = new Host(files, limits);
            var store = new FineStorePublication(SavePath, files, limits);

            var first = new Root(limits, "floor-1");
            FineStorePublicationResult result = store.Publish(1, first.Roots, first.Candidate, host.For(first.Roots));
            Assert.That(result.Outcome, Is.EqualTo(FineStorePublicationOutcome.Published));
            Assert.That(result.RecordsWritten, Is.EqualTo(12));
            Assert.That(files.Directories, Does.Contain(Store));
            foreach (FineRecordReference reference in first.All)
            {
                byte[] bytes = files.ReadAllBytes(Path.Combine(Store, reference.Name));
                Assert.That(FineCodec.Hex(FineCodec.Sha256(bytes)), Is.EqualTo(reference.Name));
            }
            Assert.That(files.NamesIn(Store).Where(FineStorePaths.IsTemporaryName), Is.Empty);

            // Same state again: nothing is rewritten.
            int writes = files.DurableWrites;
            result = store.Publish(2, first.Roots, first.Candidate, host.For(first.Roots));
            Assert.That(result.RecordsWritten, Is.Zero);
            Assert.That(files.DurableWrites, Is.EqualTo(writes));

            // One floor changes: its two floor records, the page, primary and runtime are new; the other floor,
            // template, history, apparatus and continuity are not rewritten. GC removes the superseded records.
            var second = new Root(limits, "floor-1-changed");
            result = store.Publish(3, second.Roots, second.Candidate, host.For(second.Roots));
            Assert.That(result.RecordsWritten, Is.EqualTo(5));
            Assert.That(result.FilesDeleted, Is.EqualTo(5));
            Assert.That(files.NamesIn(Store).OrderBy(n => n, StringComparer.Ordinal),
                Is.EqualTo(second.All.Select(r => r.Name).Distinct().OrderBy(n => n, StringComparer.Ordinal)));
            Assert.That(host.Commits, Is.EqualTo(3));
            Assert.That(files.MutationsOutsideBoundary, Is.Zero);
        }

        [Test]
        public void DiskResolverRefusesMissingTruncatedWrongHashWrongKindAndOversizedRecords()
        {
            FineStoreLimits limits = Small();
            var files = new MemoryStoreFileSystem();
            files.Directories.Add(Store);
            byte[] bytes = Frame(FineRecordKind.History, "history");
            var reference = new FineRecordReference(FineRecordKind.History, 1, FineCodec.Sha256(bytes));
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
            AssertRefused(() => disk.Read(new FineRecordReference(FineRecordKind.Runtime, 1, reference.Digest)),
                FineStoreReason.RecordInvalid, "wrong kind");
            AssertRefused(() => disk.Read(new FineRecordReference(FineRecordKind.History, 2, reference.Digest)),
                FineStoreReason.RecordInvalid, "unknown kind version");
            AssertRefused(() => disk.Read(new FineRecordReference("fine.record.unknown", 1, reference.Digest)),
                FineStoreReason.RecordInvalid, "unknown kind");

            byte[] large = Frame(FineRecordKind.History, new string('x', 2000));
            var largeReference = new FineRecordReference(FineRecordKind.History, 1, FineCodec.Sha256(large));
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
        public void SweepAndGcDeleteOnlyExactTemporaryNamesAndUnreachableDigestFiles()
        {
            FineStoreLimits limits = Production;
            var files = new MemoryStoreFileSystem();
            files.Directories.Add(Store);
            string orphan = Path.Combine(Store, new string('a', 64));
            string redirectedOrphan = Path.Combine(Store, new string('b', 64));
            string[] kept =
            {
                Path.Combine(Store, new string('F', 64)), Path.Combine(Store, new string('c', 63)),
                Path.Combine(Store, new string('c', 64) + ".quarantine-0"), Path.Combine(Store, ".session.lock"),
                Path.Combine(Store, ".tmp-01-2"), Path.Combine(Store, ".TMP-5-5"), Path.Combine(Store, ".tmp-1-"),
                Path.Combine(Store, ".tmp-1-2.bak"), Path.Combine(Store, "notes.txt"), redirectedOrphan
            };
            string[] removed = { orphan, Path.Combine(Store, ".tmp-1-2"), Path.Combine(Store, ".tmp-40-0") };
            foreach (string path in kept.Concat(removed)) files.Put(path, new byte[] { 1 });
            files.Redirected.Add(redirectedOrphan);
            files.Directories.Add(Path.Combine(Store, new string('d', 64)));

            var root = new Root(limits, "floor-1");
            FineStorePublicationResult result = new FineStorePublication(SavePath, files, limits)
                .Publish(41, root.Roots, root.Candidate, new Host(files, limits).For(root.Roots));
            Assert.That(result.Outcome, Is.EqualTo(FineStorePublicationOutcome.Published));
            Assert.That(result.FilesDeleted, Is.EqualTo(removed.Length));
            foreach (string path in kept) Assert.That(files.Exists(path), Is.True, path);
            foreach (string path in removed) Assert.That(files.Exists(path), Is.False, path);
            Assert.That(files.Directories, Does.Contain(Path.Combine(Store, new string('d', 64))));
        }

        [Test]
        public void ListingBeyondItsCapDeletesNothingAndWritesNothing()
        {
            FineStoreLimits limits = Small(storeFiles: 16);
            var files = new MemoryStoreFileSystem();
            files.Directories.Add(Store);
            for (int i = 0; i < 17; i++) files.Put(Path.Combine(Store, ".tmp-1-" + i), new byte[] { 1 });
            var root = new Root(limits, "floor-1");
            int before = files.Count;
            AssertRefused(() => new FineStorePublication(SavePath, files, limits)
                .Publish(2, root.Roots, root.Candidate, new Host(files, limits).For(root.Roots)), FineStoreReason.Capacity, "listing cap");
            Assert.That(files.Count, Is.EqualTo(before));
            Assert.That(files.Deletes, Is.Zero);
            Assert.That(files.DurableWrites, Is.Zero);
        }

        [Test]
        public void CapacityRefusalComesBeforeAnyWrite()
        {
            FineStoreLimits limits = Small(storeFiles: 13);
            var files = new MemoryStoreFileSystem();
            files.Directories.Add(Store);
            files.Put(Path.Combine(Store, new string('c', 64) + ".quarantine-0"), new byte[] { 1 });
            files.Put(Path.Combine(Store, "notes.txt"), new byte[] { 1 });
            var root = new Root(limits, "floor-1");
            AssertRefused(() => new FineStorePublication(SavePath, files, limits)
                .Publish(1, root.Roots, root.Candidate, new Host(files, limits).For(root.Roots)), FineStoreReason.Capacity, "file count");
            Assert.That(files.DurableWrites, Is.Zero);
        }

        [Test]
        public void AFailedRootLeavesTemporaryFilesAndTheRetryWithTheSameSequenceSucceeds()
        {
            FineStoreLimits limits = Production;
            var files = new MemoryStoreFileSystem { FailMoveAfter = 3 };
            var host = new Host(files, limits);
            var root = new Root(limits, "floor-1");
            var store = new FineStorePublication(SavePath, files, limits);
            Assert.Throws<IOException>(() => store.Publish(7, root.Roots, root.Candidate, host.For(root.Roots)));
            Assert.That(files.NamesIn(Store).Where(FineStorePaths.IsTemporaryName), Is.Not.Empty);
            Assert.That(host.Commits, Is.Zero);

            files.FailMoveAfter = -1;
            FineStorePublicationResult result = store.Publish(7, root.Roots, root.Candidate, host.For(root.Roots));
            Assert.That(result.Outcome, Is.EqualTo(FineStorePublicationOutcome.Published));
            Assert.That(files.NamesIn(Store).Where(FineStorePaths.IsTemporaryName), Is.Empty);
            Assert.That(files.NamesIn(Store).Count(), Is.EqualTo(12));
        }

        [Test]
        public void ExistingDigestFilesAreAcceptedWhenEqualAndQuarantinedWhenUnreferencedAndDifferent()
        {
            FineStoreLimits limits = Small(quarantine: 1);
            var root = new Root(limits, "floor-1");
            FineRecordReference first = root.All[0];
            string firstPath = Path.Combine(Store, first.Name);

            // A file with the right bytes appears under the name between the sweep and the write: accepted.
            var files = new MemoryStoreFileSystem();
            files.BeforeDurableWrite = path => { if (!files.Exists(firstPath)) files.Put(firstPath, root.Candidate.Read(first).Bytes); };
            FineStorePublicationResult result = new FineStorePublication(SavePath, files, limits)
                .Publish(1, root.Roots, root.Candidate, new Host(files, limits).For(root.Roots));
            Assert.That(result.RecordsWritten, Is.EqualTo(11));
            Assert.That(files.NamesIn(Store).Where(FineStorePaths.IsQuarantineName), Is.Empty);

            // Different bytes under the name, referenced by no selectable document: quarantined, never deleted.
            files = new MemoryStoreFileSystem();
            var host = new Host(files, limits);
            files.BeforeDurableWrite = path => { if (!files.Exists(firstPath)) files.Put(firstPath, new byte[] { 9, 9 }); };
            result = new FineStorePublication(SavePath, files, limits).Publish(1, root.Roots, root.Candidate, host.For(root.Roots));
            Assert.That(result.Diagnostics, Does.Contain(FineStoreReason.QuarantinedDiagnostic));
            Assert.That(files.ReadAllBytes(firstPath), Is.EqualTo(root.Candidate.Read(first).Bytes));
            Assert.That(files.ReadAllBytes(Path.Combine(Store, first.Name + ".quarantine-0")), Is.EqualTo(new byte[] { 9, 9 }));

            // At the quarantine bound a root that would quarantine is refused.
            var next = new Root(limits, "floor-1-next");
            FineRecordReference nextPage = next.All.First(r => r.Kind == FineRecordKind.FloorPage);
            string nextPath = Path.Combine(Store, nextPage.Name);
            files.BeforeDurableWrite = path => { if (!files.Exists(nextPath)) files.Put(nextPath, new byte[] { 7 }); };
            AssertRefused(() => new FineStorePublication(SavePath, files, limits)
                .Publish(2, next.Roots, next.Candidate, host.For(next.Roots)), FineStoreReason.Capacity, "quarantine bound");
            Assert.That(files.Exists(Path.Combine(Store, first.Name + ".quarantine-0")), Is.True);
        }

        [Test]
        public void ACorruptRecordOfTheActiveDocumentRefusesThePublicationAndPreservesEveryByte()
        {
            FineStoreLimits limits = Production;
            var files = new MemoryStoreFileSystem();
            var host = new Host(files, limits);
            var root = new Root(limits, "floor-1");
            var store = new FineStorePublication(SavePath, files, limits);
            store.Publish(1, root.Roots, root.Candidate, host.For(root.Roots));
            string corrupted = Path.Combine(Store, root.All[3].Name);
            files.Put(corrupted, new byte[] { 0 });
            files.Put(Path.Combine(Store, ".tmp-1-0"), new byte[] { 1 });
            int count = files.Count, deletes = files.Deletes;

            var next = new Root(limits, "floor-1-next");
            AssertRefused(() => store.Publish(2, next.Roots, next.Candidate, host.For(next.Roots)), FineStoreReason.RecordInvalid, "active corrupt");
            Assert.That(files.Count, Is.EqualTo(count));
            Assert.That(files.Deletes, Is.EqualTo(deletes));
            Assert.That(files.ReadAllBytes(corrupted), Is.EqualTo(new byte[] { 0 }));
        }

        [Test]
        public void StaleHeadAndOutstandingRecoveryLeaveTheStoreUntouched()
        {
            FineStoreLimits limits = Production;
            var files = new MemoryStoreFileSystem();
            files.Directories.Add(Store);
            files.Put(Path.Combine(Store, ".tmp-3-0"), new byte[] { 1 });
            files.Put(Path.Combine(Store, new string('a', 64)), new byte[] { 1 });
            var root = new Root(limits, "floor-1");
            var store = new FineStorePublication(SavePath, files, limits);

            var stale = new Host(files, limits) { Head = false };
            Assert.That(store.Publish(4, root.Roots, root.Candidate, stale.For(root.Roots)).Outcome,
                Is.EqualTo(FineStorePublicationOutcome.StaleHead));
            var pending = new Host(files, limits) { Recovery = true };
            Assert.That(store.Publish(4, root.Roots, root.Candidate, pending.For(root.Roots)).Outcome,
                Is.EqualTo(FineStorePublicationOutcome.RecoveryPending));
            Assert.That(files.Count, Is.EqualTo(2));
            Assert.That(files.Deletes + files.DurableWrites + files.Moves, Is.Zero);
            Assert.That(stale.Commits + pending.Commits, Is.Zero);
        }

        [Test]
        public void AFileSystemWithoutTheStoreDurabilityModelIsRefusedBeforeWriting()
        {
            FineStoreLimits limits = Production;
            var root = new Root(limits, "floor-1");
            var plain = new PlainFileSystem();
            AssertRefused(() => new FineStorePublication(SavePath, plain, limits)
                .Publish(1, root.Roots, root.Candidate, new Host(null, limits).For(root.Roots)),
                FineStoreReason.DurabilityUnavailable, "no store interface");
            Assert.That(plain.Calls, Is.Zero);

            var files = new MemoryStoreFileSystem { FlushFails = true };
            AssertRefused(() => new FineStorePublication(SavePath, files, limits)
                .Publish(1, root.Roots, root.Candidate, new Host(files, limits).For(root.Roots)),
                FineStoreReason.DurabilityUnavailable, "directory probe fails");
            Assert.That(files.DurableWrites + files.Moves + files.Deletes, Is.Zero);
            Assert.That(files.Directories, Does.Not.Contain(Store));

            var redirected = new MemoryStoreFileSystem();
            redirected.Directories.Add(Store);
            redirected.Redirected.Add(Store);
            AssertRefused(() => new FineStorePublication(SavePath, redirected, limits)
                .Publish(1, root.Roots, root.Candidate, new Host(redirected, limits).For(root.Roots)),
                FineStoreReason.DurabilityUnavailable, "redirected store directory");
            Assert.That(redirected.DurableWrites, Is.Zero);
        }

        [Test]
        public void ReadbackThatFindsANewRecordMissingOnDiskRefusesAndDoesNotRetire()
        {
            FineStoreLimits limits = Production;
            var files = new MemoryStoreFileSystem();
            var root = new Root(limits, "floor-1");
            var host = new Host(files, limits);
            // Fault injection between step 8 (re-read and hash) and the readback of step 9.
            host.BeforeReadback = () => files.DeleteFile(Path.Combine(Store, root.All[5].Name));
            AssertRefused(() => new FineStorePublication(SavePath, files, limits).Publish(1, root.Roots, root.Candidate,
                host.For(root.Roots)), FineStoreReason.RecordInvalid, "missing at readback");
            Assert.That(host.Retired, Is.Zero);
        }

        [Test]
        public void GcFailureIsADiagnosticAndNeverUndoesTheCommit()
        {
            FineStoreLimits limits = Production;
            var files = new MemoryStoreFileSystem();
            var host = new Host(files, limits);
            var store = new FineStorePublication(SavePath, files, limits);
            var first = new Root(limits, "floor-1");
            store.Publish(1, first.Roots, first.Candidate, host.For(first.Roots));
            var second = new Root(limits, "floor-1-next");
            host.AfterCommit = () => files.FailDeletes = true;
            FineStorePublicationResult result = store.Publish(2, second.Roots, second.Candidate, host.For(second.Roots));
            Assert.That(result.Outcome, Is.EqualTo(FineStorePublicationOutcome.Published));
            Assert.That(result.Diagnostics, Does.Contain(FineStoreReason.GcFailedDiagnostic));
            Assert.That(host.Retired, Is.EqualTo(2));
            Assert.That(host.Active, Is.EqualTo(second.Roots));

            // The next root's sweep removes what the failed GC left.
            files.FailDeletes = false;
            host.AfterCommit = null;
            result = store.Publish(3, second.Roots, second.Candidate, host.For(second.Roots));
            Assert.That(result.FilesDeleted, Is.EqualTo(5));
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
            Assert.That(FineStorePaths.IsQuarantineName(new string('e', 64) + ".quarantine-3"), Is.True);
            Assert.That(FineStorePaths.IsQuarantineName(new string('e', 64) + ".quarantine-03"), Is.False);
            Assert.That(FineStorePaths.IsQuarantineName(new string('e', 64) + ".quarantine-"), Is.False);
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

        private sealed class Host : IFineStorePublicationHost
        {
            private readonly MemoryStoreFileSystem files;
            private readonly FineStoreLimits limits;
            private IReadOnlyList<FineRecordReference> candidate;
            private bool inside;
            internal Host(MemoryStoreFileSystem files, FineStoreLimits limits)
            {
                this.files = files; this.limits = limits;
                if (files != null) files.InsideBoundary = () => inside;
            }
            internal bool Head = true;
            internal bool Recovery;
            internal int Commits, Retired;
            internal IReadOnlyList<FineRecordReference> Active = Array.Empty<FineRecordReference>();
            internal Action BeforeReadback, AfterCommit;

            internal Host For(IReadOnlyList<FineRecordReference> roots) { candidate = roots; return this; }

            public IDisposable EnterCoordinationBoundary()
            {
                Assert.That(inside, Is.False, "the boundary is not re-entrant");
                inside = true;
                return new Leave(() => inside = false);
            }
            public bool CandidatePredecessorIsCommittedHead() => Head;
            public bool RecoveryObligationExists() => Recovery;
            public IReadOnlyList<FineRecordReference> ActiveRoots() => Active;

            // Stands in for H1 stage, replace and validated readback: the document switches, then the disk
            // closure check runs through the disk resolver, then retirement.
            public void CommitAndReadBack(DiskRecordResolver disk)
            {
                Assert.That(inside, Is.True);
                Commits++;
                IReadOnlyList<FineRecordReference> previous = Active;
                Active = candidate;
                BeforeReadback?.Invoke();
                try { FineRecordClosure.Compute(candidate, disk, limits); }
                catch { Active = previous; throw; }
                Retired++;
                AfterCommit?.Invoke();
            }

            private sealed class Leave : IDisposable
            {
                private readonly Action action;
                internal Leave(Action action) { this.action = action; }
                public void Dispose() => action();
            }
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
            internal Func<bool> InsideBoundary;
            internal Action<string> BeforeDurableWrite;
            internal int FailMoveAfter = -1;
            internal bool FlushFails, FailDeletes;
            internal int DurableWrites, Moves, Deletes, MutationsOutsideBoundary;

            internal int Count => files.Count;
            internal void Put(string path, byte[] bytes) => files[path] = (byte[])bytes.Clone();
            internal IEnumerable<string> NamesIn(string directory) =>
                files.Keys.Where(p => string.Equals(Path.GetDirectoryName(p), directory, StringComparison.OrdinalIgnoreCase))
                    .Select(Path.GetFileName);

            private void Mutation()
            {
                if (InsideBoundary == null || !InsideBoundary()) MutationsOutsideBoundary++;
            }

            public bool Exists(string path) => files.ContainsKey(path);
            public byte[] ReadAllBytes(string path) =>
                files.TryGetValue(path, out byte[] bytes) ? (byte[])bytes.Clone() : throw new FileNotFoundException(path);
            public void WriteAllBytesDurable(string path, byte[] bytes)
            {
                Mutation();
                BeforeDurableWrite?.Invoke(path);
                if (files.ContainsKey(path) || !Directories.Contains(Path.GetDirectoryName(path))) throw new IOException("create-new");
                files[path] = (byte[])bytes.Clone();
                DurableWrites++;
            }
            public void ReplaceSameDirectoryAtomic(string stagingPath, string activePath) => throw new NotSupportedException();
            public void FlushDirectory(string directoryPath)
            {
                if (FlushFails) throw new IOException("probe");
                if (!Directories.Contains(directoryPath)) throw new IOException("missing");
            }
            public IReadOnlyList<string> EnumerateFiles(string directoryPath, string searchPattern, int maximumResults)
            {
                Assert.That(searchPattern, Is.EqualTo("*"));
                if (!Directories.Contains(directoryPath)) throw new DirectoryNotFoundException(directoryPath);
                List<string> listing = files.Keys.Where(p => string.Equals(Path.GetDirectoryName(p), directoryPath,
                    StringComparison.OrdinalIgnoreCase)).OrderBy(p => p, StringComparer.Ordinal).ToList();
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
                Mutation();
                if (FailMoveAfter == 0) throw new IOException("injected move failure");
                if (FailMoveAfter > 0) FailMoveAfter--;
                if (!files.ContainsKey(sourcePath) || files.ContainsKey(destinationPath)) throw new IOException("no-clobber");
                files[destinationPath] = files[sourcePath];
                files.Remove(sourcePath);
                Moves++;
            }
            public void DeleteFile(string path)
            {
                Mutation();
                if (FailDeletes) throw new IOException("injected delete failure");
                files.Remove(path);
                Deletes++;
            }
            public bool DirectoryExists(string path) => Directories.Contains(path);
            public void CreateDirectoryContained(string containingDirectory, string path)
            {
                Mutation();
                if (!string.Equals(Path.GetDirectoryName(path), containingDirectory, StringComparison.OrdinalIgnoreCase) ||
                    !Directories.Contains(containingDirectory)) throw new IOException("not a direct child");
                Directories.Add(path);
            }
            public void DeleteEmptyDirectoryContained(string containingDirectory, string path)
            {
                Mutation();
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
