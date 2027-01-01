#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;
using UnityEngine;
using Fixture = DungeonBuilder.M0.Tests.EditMode.DetachedCanonicalWriteAuthorityTests.Fixture;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Root format revision 3, P1 step 5: the store session lock on every native open, creation and save
    // (3.4), unresolved store evidence and the deletion tombstone (revision 2, 7.6), the disk closure check at
    // every readback (section 4, C2) and the folder-set deletion primitive (section 5).
    public partial class H1F4RecoveryIntegrationTests
    {
        // One store session lock per save path for the length of a test: a test plays the one game session that
        // opened the save, so its reopens, crash copies and in-process wrappers all share that session's lock.
        static readonly Dictionary<string, FineStoreSession> heldStores = new(StringComparer.OrdinalIgnoreCase);
        static readonly LockStandIn lockStandIn = new();

        static FineStoreSession Held(string path, ISpatialMigrationFileSystem files)
        {
            if (heldStores.TryGetValue(path, out var held) && held.IsHeld) return held;
            held = FineStoreSession.Acquire(path, files is IFineStoreFileSystem ? files : lockStandIn);
            heldStores[path] = held;
            return held;
        }

        // The session that holds the lock closes (or its process ends).
        static void Release(string path)
        {
            if (!heldStores.TryGetValue(path, out var held)) return;
            held.Dispose();
            heldStores.Remove(path);
        }

        [TearDown]
        public void ReleaseHeldStores()
        {
            foreach (var held in heldStores.Values) held.Dispose();
            heldStores.Clear();
            lockStandIn.Clear();
        }

        static NativeCanonicalSaveResult OpenHeld(string path, ISpatialMigrationFileSystem files,
            DetachedCurrentTargetValidationContext context, SaveSpatialMigrationLimitsProfile limits) =>
            DetachedCanonicalWriteAuthority.OpenFineBootstrap(path, files, context, limits, Held(path, files));

        static NativeCanonicalSaveResult CreateHeld(string path, ISpatialMigrationFileSystem files, SaveData initial,
            ProductionSpatialContentSnapshot production, SaveSpatialMigrationLimitsProfile limits,
            ContentAcquisitionEconomySnapshot acquisition, RecoveryRuntimeInputs inputs, UnixTimePoint creation,
            byte[] manifest, FineFloorConstructionRules floors = null) =>
            NativeCanonicalSaveCreator.CreateFinePrecise(path, files, Held(path, files), initial, production, limits,
                acquisition, inputs, creation, manifest, floors);

        // Holds the store session lock for a test whose in-memory file system has no record store. Test-only
        // stand-in; the real lock is the Windows file system's (FineRecordStoreWindowsTests and the cases below).
        sealed class LockStandIn : IFineStoreFileSystem
        {
            readonly HashSet<string> directories = new(StringComparer.OrdinalIgnoreCase);
            readonly HashSet<string> locks = new(StringComparer.OrdinalIgnoreCase);
            internal void Clear() { directories.Clear(); locks.Clear(); }
            public bool DirectoryExists(string path) => directories.Contains(path);
            public void CreateDirectoryContained(string containingDirectory, string path) => directories.Add(path);
            public void DeleteEmptyDirectoryContained(string containingDirectory, string path) => directories.Remove(path);
            public IDisposable OpenExclusive(string path)
            {
                if (!locks.Add(path)) throw new IOException("sharing violation");
                return new StandInLock(() => locks.Remove(path));
            }
            public bool IsPathContainedWithoutRedirection(string directoryPath, string path) => true;
            public bool Exists(string path) => throw new NotSupportedException();
            public byte[] ReadAllBytes(string path) => throw new NotSupportedException();
            public void WriteAllBytesDurable(string path, byte[] bytes) => throw new NotSupportedException();
            public void ReplaceSameDirectoryAtomic(string stagingPath, string activePath) => throw new NotSupportedException();
            public void MoveSameDirectoryAtomic(string sourcePath, string destinationPath) => throw new NotSupportedException();
            public void DeleteFile(string path) => throw new NotSupportedException();
            public void FlushDirectory(string directoryPath) => throw new NotSupportedException();
            public IReadOnlyList<string> EnumerateFiles(string directoryPath, string searchPattern, int maximumResults) =>
                throw new NotSupportedException();

            sealed class StandInLock : IDisposable
            {
                Action release;
                internal StandInLock(Action value) { release = value; }
                public void Dispose() { release?.Invoke(); release = null; }
            }
        }

        // A crash before the n-th mutation (counted from 0): durable writes, replacements, moves, file deletions and
        // directory deletions. Reads, listings, probes and the lock pass through.
        sealed class CrashingStoreFileSystem : IFineStoreFileSystem
        {
            readonly IFineStoreFileSystem inner;
            readonly int crashAt;
            internal int Mutations { get; private set; }
            internal bool Crashed { get; private set; }
            internal CrashingStoreFileSystem(IFineStoreFileSystem value, int crash) { inner = value; crashAt = crash; }

            void Mutation()
            {
                if (Mutations++ != crashAt) return;
                Crashed = true;
                throw new IOException("Test crash before mutation " + crashAt);
            }

            public bool DirectoryExists(string path) => inner.DirectoryExists(path);
            public void CreateDirectoryContained(string containingDirectory, string path) => inner.CreateDirectoryContained(containingDirectory, path);
            public void DeleteEmptyDirectoryContained(string containingDirectory, string path)
            { Mutation(); inner.DeleteEmptyDirectoryContained(containingDirectory, path); }
            public IDisposable OpenExclusive(string path) => inner.OpenExclusive(path);
            public bool Exists(string path) => inner.Exists(path);
            public byte[] ReadAllBytes(string path) => inner.ReadAllBytes(path);
            public void WriteAllBytesDurable(string path, byte[] bytes) { Mutation(); inner.WriteAllBytesDurable(path, bytes); }
            public void ReplaceSameDirectoryAtomic(string staging, string active) { Mutation(); inner.ReplaceSameDirectoryAtomic(staging, active); }
            public void MoveSameDirectoryAtomic(string source, string destination) { Mutation(); inner.MoveSameDirectoryAtomic(source, destination); }
            public void DeleteFile(string path) { Mutation(); inner.DeleteFile(path); }
            public void FlushDirectory(string path) => inner.FlushDirectory(path);
            public IReadOnlyList<string> EnumerateFiles(string directory, string pattern, int maximum) => inner.EnumerateFiles(directory, pattern, maximum);
            public bool IsPathContainedWithoutRedirection(string directory, string path) => inner.IsPathContainedWithoutRedirection(directory, path);
        }

        sealed class WindowsNativeSave
        {
            internal string Directory, Path;
            internal ISpatialMigrationFileSystem Files;
            internal Fixture Fixture;
            internal RecoveryRuntimeInputs Inputs;
            internal byte[] Manifest;
            internal Clock Wall = new Clock();
            internal string Receipt => Path + ".fine-input.receipt";
            internal string Store => Path + FineStorePaths.DirectorySuffix;

            internal static WindowsNativeSave Prepare()
            {
                if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("gd66.test.windows_only");
                var s = new WindowsNativeSave();
                s.Directory = System.IO.Path.Combine(Application.persistentDataPath, "fine-folder-set-" + Guid.NewGuid().ToString("N"));
                System.IO.Directory.CreateDirectory(s.Directory);
                s.Path = System.IO.Path.GetFullPath(System.IO.Path.Combine(s.Directory, "save.json"));
                var preflight = SpatialMigrationFileSystemSelector.Evaluate(s.Path);
                Assert.That(preflight.IsSupported, Is.True, preflight.Reason);
                s.Files = preflight.FileSystem;
                s.Fixture = Fixture.Create("\"lastSavedUtcUnix\":100", productionTrapRules: true);
                s.Inputs = WithActiveMana(s.Fixture, traps: true, monsterology: true, revival: RevivalConfiguration(false));
                s.Manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
                return s;
            }

            internal DetachedCurrentTargetValidationContext NewContext()
            {
                var context = new DetachedCurrentTargetValidationContext(Inputs.Compatibility, Fixture.Production,
                    LegacyGameplayConfigurationContract.SerializeCanonical(Inputs.Configuration),
                    Fixture.Profile.Canonical, Inputs.Occupancy, monsterRecovery: Inputs.Monsters);
                context.BindRecoveryInputs(Inputs);
                context.BindFineNative(Manifest, rootLimits: FineRootTestLimits.Production);
                return context;
            }

            internal NativeCanonicalSaveResult Create(FineStoreSession store) =>
                NativeCanonicalSaveCreator.CreateFinePrecise(Path, Files, store, new SaveData(), Fixture.Production,
                    Fixture.Profile, Fixture.Acquisition, Inputs, Wall.UtcNow(), Manifest);

            internal NativeCanonicalSaveResult Open(FineStoreSession store) =>
                DetachedCanonicalWriteAuthority.OpenFineBootstrap(Path, Files, NewContext(), Fixture.Profile, store);
        }

        // Revision 3, 3.4 and section 10 item 7: a second session cannot take the lock, nothing opens or creates a
        // native save without it, and a session that closed can no longer save.
        [Test]
        public void H1FineStoreSessionLockGuardsOpenCreationAndEverySave()
        {
            var save = WindowsNativeSave.Prepare();
            var held = Held(save.Path, save.Files);
            var second = Assert.Throws<FineStoreException>(() => FineStoreSession.Acquire(save.Path, save.Files));
            Assert.That(second.Reason, Is.EqualTo(FineStoreReason.InUse), "A second session cannot open the same save.");

            Assert.That(save.Create(null).Reason, Is.EqualTo(FineStoreReason.InUse));
            Assert.That(File.Exists(save.Path), Is.False, "A creation without the lock writes nothing.");
            // A store holding only the session lock is not evidence: creation proceeds.
            CollectionAssert.AreEqual(new[] { FineStorePaths.LockName },
                System.IO.Directory.GetFiles(save.Store).Select(System.IO.Path.GetFileName).ToArray());
            var created = save.Create(held);
            Assert.That(created.IsSuccess, Is.True, created.Reason);

            Assert.That(save.Open(null).Reason, Is.EqualTo(FineStoreReason.InUse), "A native open requires the lock.");
            var context = save.NewContext();
            var opened = DetachedCanonicalWriteAuthority.OpenFineBootstrap(save.Path, save.Files, context, save.Fixture.Profile, held);
            Assert.That(opened.IsSuccess, Is.True, opened.Reason);
            var writer = NativeWriter(save.Path, save.Files, opened, context);
            var played = Play(save.Path, save.Files, opened, save.Fixture.Profile, 1).BuildSave(writer.Head, writer.Head.Wall, save.Fixture.Profile, () => { });
            byte[] document = File.ReadAllBytes(save.Path), receipt = File.ReadAllBytes(save.Receipt);

            // The session closes: neither its writer nor its editor can save, and the save keeps every byte.
            void RefusesEverySave(string when)
            {
                Assert.That(writer.Write(played), Is.EqualTo(TimedSaveOutcome.Failed), when);
                Assert.That(writer.Diagnostic, Is.EqualTo(FineStoreReason.InUse), when);
                Assert.That(CommitDraft(save.Path, save.Files, opened, context, save.Fixture.Profile, FineNativeBootstrap.PlayerActionKind.Starter,
                    StarterCommand("compat.floor.00"), null).Reason, Is.EqualTo(FineStoreReason.InUse), when);
                CollectionAssert.AreEqual(document, File.ReadAllBytes(save.Path));
                CollectionAssert.AreEqual(receipt, File.ReadAllBytes(save.Receipt));
            }
            Release(save.Path);
            RefusesEverySave("closed");

            // A later session takes the lock; the old one stays refused, the new session saves.
            var later = Held(save.Path, save.Files);
            RefusesEverySave("A session opened under a released lock never saves again.");
            var laterContext = save.NewContext();
            var reopened = DetachedCanonicalWriteAuthority.OpenFineBootstrap(save.Path, save.Files, laterContext, save.Fixture.Profile, later);
            Assert.That(reopened.IsSuccess, Is.True, reopened.Reason);
            PlayAndSave(save.Path, save.Files, reopened, laterContext, save.Fixture.Profile, 1);
        }

        // Revision 2, 7.6 and revision 3, 5.1: without its document, a store holding any file other than the lock is
        // unresolved evidence, and a deletion tombstone marks a deletion only the explicit workflow may finish. Open
        // and creation refuse both with a stable reason and change nothing.
        [Test]
        public void H1FineStoreEvidenceAndTheDeletionTombstoneRefuseOpenAndCreationPreservingEveryByte()
        {
            var save = WindowsNativeSave.Prepare();
            var held = Held(save.Path, save.Files);
            var created = save.Create(held);
            Assert.That(created.IsSuccess, Is.True, created.Reason);
            byte[] document = File.ReadAllBytes(save.Path);
            File.Delete(save.Path);
            File.Delete(save.Receipt);

            string orphan = System.IO.Path.Combine(save.Store, new string('a', 64));
            File.WriteAllBytes(orphan, new byte[] { 1, 2, 3 });
            var before = DirectoryState(save.Directory);
            Assert.That(save.Open(held).Reason, Is.EqualTo(FineStoreReason.UnresolvedEvidence));
            Assert.That(save.Create(held).Reason, Is.EqualTo(FineStoreReason.UnresolvedEvidence));
            AssertSameState(before, DirectoryState(save.Directory));
            File.Delete(orphan);

            string tombstone = FineStorePaths.Tombstone(save.Path);
            File.WriteAllBytes(tombstone, document);
            before = DirectoryState(save.Directory);
            Assert.That(save.Open(held).Reason, Is.EqualTo(FineStoreReason.DeletionPending));
            Assert.That(save.Create(held).Reason, Is.EqualTo(FineStoreReason.DeletionPending));
            AssertSameState(before, DirectoryState(save.Directory));
            File.Delete(tombstone);

            // Only the lock is left in the store: not evidence, so a new save is created.
            var again = save.Create(held);
            Assert.That(again.IsSuccess, Is.True, again.Reason);
        }

        // Revision 3, section 4 and section 10 item 4 (C2), as amended by the timed-save design, 3.2: every record is read
        // back right after it is written, before the document is replaced. One that is missing or differs fails the save;
        // the old save, its receipt and its records stay, and the same session saves again.
        [Test, Timeout(600000)]
        public void H1FineASaveWhoseNewRecordCannotBeReadBackFailsAndKeepsTheOldSave([Values(true, false)] bool missing)
        {
            var bench = OccupiedRootBench.Build();
            for (int step = 0; step < 4; step++) { bench.Admit(); bench.Observe(1); }
            string directory = System.IO.Path.GetDirectoryName(bench.Path);
            byte[] head = File.ReadAllBytes(bench.Path), receipt = File.ReadAllBytes(bench.Path + ".fine-input.receipt");
            var writer = Writer(bench, bench.Live);
            bench.Dungeon.Advance(bench.Dungeon.PlayedThrough + 1000, () => throw new InvalidOperationException());
            var saved = BuildTimed(bench, bench.Dungeon, writer.Head);
            string struck = null;
            bench.Files.AfterMutation = (operation, path) =>
            {
                if (struck != null || operation != "no-clobber move" || !FineStorePaths.IsDigestName(System.IO.Path.GetFileName(path))) return;
                struck = path;
                if (missing) File.Delete(path); else File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            };
            try { Assert.That(writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Failed)); }
            finally { bench.Files.AfterMutation = null; }
            Assert.That(struck, Is.Not.Null);
            CollectionAssert.AreEqual(head, File.ReadAllBytes(bench.Path));
            CollectionAssert.AreEqual(receipt, File.ReadAllBytes(bench.Path + ".fine-input.receipt"));
            var state = DirectoryState(directory);
            CollectionAssert.AreEqual(head, Reopen(bench).Session.GetCurrentBytes());
            RestoreDirectory(directory, state);
            Assert.That(writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Done), writer.Diagnostic);
            CollectionAssert.AreEqual(saved.Document, Reopen(bench).Session.GetCurrentBytes());
        }

        // Revision 3, section 5 and section 10 items 5 and 6: deletion needs the lock, refuses an invalid folder set or
        // an outstanding recovery obligation with every byte kept, and deletes a valid occupied folder set at every
        // crash point, resuming from the tombstone.
        [Test, Timeout(600000)]
        public void H1FineFolderSetDeletionRequiresAValidSetAndTheLockAndResumesAtEveryCrashPoint()
        {
            var bench = OccupiedRootBench.Build();
            for (int step = 0; step < 4; step++) { bench.Admit(); bench.Observe(1); }
            string path = bench.Path, directory = System.IO.Path.GetDirectoryName(path);
            string store = path + FineStorePaths.DirectorySuffix, receipt = path + ".fine-input.receipt";
            string tombstone = FineStorePaths.Tombstone(path);
            // The reserved members of the previous-save fallback (timed-save design, 9.1) belong to the set.
            string backup = FineStorePaths.OpenedBackup(path);
            System.IO.Directory.CreateDirectory(backup);
            foreach (string member in new[] { FineStorePaths.Previous(path), FineStorePaths.PreviousReceipt(path),
                System.IO.Path.Combine(backup, FineStorePaths.BackupDocument), System.IO.Path.Combine(backup, FineStorePaths.BackupReceipt),
                System.IO.Path.Combine(backup, new string('a', 64)) }) File.WriteAllBytes(member, new byte[] { 1 });
            var storeLimits = FineRootTestLimits.Production.Store;
            var valid = DirectoryState(directory);
            var records = valid.Keys.Where(key => key.StartsWith("save.json" + FineStorePaths.DirectorySuffix + "/", StringComparison.Ordinal)).ToArray();
            Assert.That(records.Length, Is.GreaterThan(4), "The folder set holds an occupied root's records.");

            // Concurrency: the lock is held by this session; a second session cannot take it, and deletion without
            // the lock is refused.
            Held(path, bench.Files);
            Assert.That(Assert.Throws<FineStoreException>(() => FineStoreSession.Acquire(path, bench.Files)).Reason,
                Is.EqualTo(FineStoreReason.InUse));
            Assert.That(DetachedCanonicalWriteAuthority.DeleteFineFolderSet(path, bench.Files, bench.NewContext(), bench.Profile, null),
                Is.EqualTo(FineStoreReason.InUse));
            AssertSameState(valid, DirectoryState(directory));

            // An outstanding recovery obligation (registry line 15) refuses before anything is touched.
            File.WriteAllBytes(path + ".fine-input.pending", File.ReadAllBytes(receipt));
            var obligation = DirectoryState(directory);
            Assert.That(DetachedCanonicalWriteAuthority.DeleteFineFolderSet(path, bench.Files, bench.NewContext(), bench.Profile,
                Held(path, bench.Files)), Is.EqualTo(DetachedCanonicalWriteAuthority.RecoveryRequiredReason));
            AssertSameState(obligation, DirectoryState(directory));
            File.Delete(path + ".fine-input.pending");

            // Owner decision 3: an invalid folder set (one corrupt record) is never deleted here; every byte stays.
            var needed = FineNativeBootstrap.RecordNames(File.ReadAllBytes(path), bench.NewContext());
            string corrupt = System.IO.Path.Combine(directory, records.OrderBy(key => key, StringComparer.Ordinal)
                .First(key => needed.Contains(System.IO.Path.GetFileName(key))).Replace('/', System.IO.Path.DirectorySeparatorChar));
            byte[] original = File.ReadAllBytes(corrupt), damaged = (byte[])original.Clone();
            damaged[damaged.Length / 2] ^= 0x5a;
            File.WriteAllBytes(corrupt, damaged);
            var invalid = DirectoryState(directory);
            string refused = DetachedCanonicalWriteAuthority.DeleteFineFolderSet(path, bench.Files, bench.NewContext(), bench.Profile,
                Held(path, bench.Files));
            Assert.That(refused, Is.Not.Null, "An invalid folder set is not deleted.");
            AssertSameState(invalid, DirectoryState(directory));
            File.WriteAllBytes(corrupt, original);
            AssertSameState(valid, DirectoryState(directory));

            // Every crash point of a valid deletion; a crash ends the process, so its lock is released.
            int crash = 0, resumed = 0;
            for (; ; crash++)
            {
                Assert.That(crash, Is.LessThan(storeLimits.StoreFiles + 16));
                RestoreDirectory(directory, valid);
                var crashing = new CrashingStoreFileSystem(bench.Files, crash);
                string reason = DetachedCanonicalWriteAuthority.DeleteFineFolderSet(path, crashing, bench.NewContext(),
                    bench.Profile, Held(path, crashing));
                Release(path);
                if (reason != null)
                {
                    Assert.That(crashing.Crashed, Is.True, $"Only the injected crash stops a valid deletion ({reason}).");
                    if (File.Exists(tombstone))
                    {
                        Assert.That(OpenHeld(path, bench.Files, bench.NewContext(), bench.Profile).Reason,
                            Is.EqualTo(FineStoreReason.DeletionPending), $"crash {crash}");
                        Assert.That(DetachedCanonicalWriteAuthority.ResumeFineFolderSetDeletion(path, bench.Files, storeLimits,
                            bench.Profile, Held(path, bench.Files)), Is.Null, $"crash {crash}");
                        resumed++;
                    }
                    else
                    {
                        AssertSameState(valid, DirectoryState(directory));
                        Assert.That(DetachedCanonicalWriteAuthority.DeleteFineFolderSet(path, bench.Files, bench.NewContext(),
                            bench.Profile, Held(path, bench.Files)), Is.Null, $"crash {crash}");
                    }
                    Release(path);
                }
                Assert.That(File.Exists(path) || File.Exists(receipt) || File.Exists(tombstone) || System.IO.Directory.Exists(store) ||
                    System.IO.Directory.Exists(backup) || File.Exists(FineStorePaths.Previous(path)) || File.Exists(FineStorePaths.PreviousReceipt(path)),
                    Is.False, $"crash {crash}: the whole folder set is gone");
                Assert.That(File.Exists(path + ".fine-input.pending") || File.Exists(path + ".fine-input.prepare"), Is.False);
                if (reason == null) break;
            }
            Assert.That(crash, Is.GreaterThanOrEqualTo(records.Length + 4), "Every record deletion was a crash point.");
            Assert.That(resumed, Is.EqualTo(crash - 1), "Every crash after the tombstone rename resumed from the tombstone.");
            TestContext.WriteLine($"DELETION crashPoints={crash} resumed={resumed} records={records.Length}");
        }

        // Revision 2, 5.4: the document names the records it references outside its root manifest. This format has
        // none, so the member is present and empty and every reader refuses anything else, while cleanup and the
        // closure already treat its references as roots.
        [Test]
        public void H1FineStoreReferencesIsPresentAndEmptyAndAnythingElseIsRefused()
        {
            var save = WindowsNativeSave.Prepare();
            var created = save.Create(Held(save.Path, save.Files));
            Assert.That(created.IsSuccess, Is.True, created.Reason);
            byte[] document = File.ReadAllBytes(save.Path);
            string text = System.Text.Encoding.UTF8.GetString(document);
            const string member = ",\"StoreReferences\":\"\"}}";
            Assert.That(text, Does.EndWith(member));
            var context = save.NewContext();
            Assert.That(FineNativeBootstrap.RootReferences(document, context), Is.Empty);
            Assert.DoesNotThrow(() => new FineNativeBootstrap.ColdValidation(document, context));

            var reference = new FineRecordReference(FineRecordKind.Primary, FineRecordKind.Version, FineCodec.Sha256(document));
            byte[] encoded;
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream)) FineCodecWriter.WriteReference(writer, reference);
                encoded = stream.ToArray();
            }
            byte[] With(string value) => System.Text.Encoding.UTF8.GetBytes(text.Substring(0, text.Length - member.Length) + value + "}}");
            byte[] referencing = With(",\"StoreReferences\":\"" + Convert.ToBase64String(encoded) + "\"");
            Assert.That(FineNativeBootstrap.RootReferences(referencing, context), Is.EqualTo(new[] { reference }), "A root for cleanup and the closure");
            Assert.That(FineNativeBootstrap.DiskClosure(referencing, context), Is.False);
            Assert.Throws<InvalidDataException>(() => new FineNativeBootstrap.ColdValidation(referencing, context), "Not empty");
            Assert.Throws<InvalidDataException>(() => new FineNativeBootstrap.ColdValidation(With(""), context), "Absent");
            Assert.Throws<InvalidDataException>(() => new FineNativeBootstrap.ColdValidation(With(",\"StoreReferences\":null"), context), "Null");
            Assert.Throws<InvalidDataException>(() => FineNativeBootstrap.RootReferences(With(""), context));
        }

        // Revision 2, 5.3 and revision 3, 7.2 on a real two-floor root: every list left in the global primary bytes
        // whose elements name a floor is declared global with its reason, and the runtime's legacy single-floor
        // state names no native floor. A capture beyond the two-floor capacity is refused.
        [Test, Timeout(600000)]
        public void H1FineRootKeepsOnlyDeclaredFloorListsGlobalAndCaptureRefusesAThirdFloor()
        {
            var bench = OccupiedRootBench.Build();
            for (int step = 0; step < 12; step++) { bench.Admit(); bench.Observe(1); }
            var split = FinePrimarySegments.Segment(System.Text.Encoding.UTF8.GetBytes(bench.PrimaryText()), bench.Limits);
            Assert.That(split.Floors.Select(f => f.Id), Is.EquivalentTo(new[] { bench.First, bench.Second }));
            Assert.That(ContractJson.TryParse(split.Skeleton, bench.Limits, new SpatialIssueCollector(8), out var skeleton), Is.True);
            var left = new List<string>();
            bool NamesAFloor(ContractJsonNode node)
            {
                if (node.Kind == ContractJsonKind.Object) return node.Fields.Any(f => NamesAFloor(f.Value));
                if (node.Kind == ContractJsonKind.Array) return node.Items.Any(NamesAFloor);
                return ContractJson.String(node, out string value) && value != null &&
                    (value.StartsWith(bench.First, StringComparison.Ordinal) || value.StartsWith(bench.Second, StringComparison.Ordinal));
            }
            void Walk(ContractJsonNode node, string path)
            {
                if (node.Kind == ContractJsonKind.Array) { if (NamesAFloor(node)) left.Add(path); return; }
                if (node.Kind != ContractJsonKind.Object) return;
                foreach (var field in node.Fields) Walk(field.Value, path.Length == 0 ? field.Key : path + "." + field.Key);
            }
            Walk(skeleton, "");
            TestContext.WriteLine("GLOBAL FLOOR LISTS " + string.Join(" ", left));
            Assert.That(left.Where(path => !FinePrimarySegments.DeclaredGlobal.Keys.Any(entry => path == entry ||
                path.StartsWith(entry + ".", StringComparison.Ordinal))), Is.Empty, "Neither split by floor nor declared global");

            var coordinator = bench.Coordinator();
            var runtime = OccupiedRootBench.RuntimeOf(coordinator);
            Assert.That(runtime.dungeonLayout?.Slots ?? new(), Is.Empty);
            string legacy = JsonUtility.ToJson(runtime.mvpDungeonPlacements) + JsonUtility.ToJson(runtime.mvpDungeonFloorLayout) +
                JsonUtility.ToJson(runtime.mvpRoomSlotAssignments);
            TestContext.WriteLine("LEGACY " + legacy);
            Assert.That(legacy, Does.Not.Contain(bench.First).And.Not.Contain(bench.Second));

            var state = runtime.validatedCanonicalSpatialState;
            var floors = state.Floors;
            var aliased = runtime.spatialFloors;
            Assert.DoesNotThrow(() => bench.CaptureRoot(coordinator));
            try
            {
                state.Floors = floors.Append(new SavedSpatialFloor { FloorInstanceId = "canonical.floor.02", FloorIndex = 2 }).ToArray();
                runtime.spatialFloors = state.Floors;
                var refused = Assert.Throws<InvalidOperationException>(() => bench.CaptureRoot(coordinator));
                Assert.That(refused.Message, Is.EqualTo(FineDetachedForeground.RootFloorCapacity));
            }
            finally { state.Floors = floors; runtime.spatialFloors = aliased; }

            // The configured caps, not only the looser format bounds.
            int window = bench.Inputs.Configuration.MaxRunHistoryEntries;
            Assert.That(window, Is.LessThan(FineRootTestLimits.Production.Store.HistoryReferences));
            var recent = runtime.runHistory.RecentOutcomes;
            try
            {
                runtime.runHistory.RecentOutcomes = Enumerable.Range(0, window + 1).Select(_ => new RunOutcomeRecord()).ToArray();
                Assert.That(Assert.Throws<FineStoreException>(() => bench.CaptureRoot(coordinator)).Reason, Is.EqualTo(FineStoreReason.Capacity));
            }
            finally { runtime.runHistory.RecentOutcomes = recent; }
            var expeditions = OccupiedRootBench.ConfirmedExpeditions(coordinator);
            object party = expeditions.Values.Cast<object>().First();
            var extra = Enumerable.Range(1000, bench.Inputs.TwoFloor.Capacity + window + 2 - expeditions.Count).ToArray();
            try
            {
                foreach (int key in extra) expeditions.Add(key, party);
                Assert.That(Assert.Throws<FineStoreException>(() => bench.CaptureRoot(coordinator)).Reason, Is.EqualTo(FineStoreReason.Capacity));
            }
            finally { foreach (int key in extra) expeditions.Remove(key); }
            Assert.DoesNotThrow(() => bench.CaptureRoot(coordinator));
        }

        // Revision 2, 13.2 item 8: a save whose record exceeds its approved limit is refused before anything is written.
        // Play continues, and the same dungeon saves under the approved limits.
        [Test, Timeout(600000)]
        public void H1FineASaveOverARecordLimitIsRefusedAndPlayContinues()
        {
            var bench = OccupiedRootBench.Build();
            for (int step = 0; step < 12; step++) { bench.Admit(); bench.Observe(1); }
            string json = File.ReadAllText(FineStoreLimitsLoader.ProductionPath);
            string tight = System.Text.RegularExpressions.Regex.Replace(json, "\"MaximumExpeditionBytes\":[0-9]+", "\"MaximumExpeditionBytes\":1024");
            Assert.That(tight, Is.Not.EqualTo(json));
            var loaded = FineStoreLimitsLoader.Load(tight);
            Assert.That(loaded.IsSuccess, Is.True, loaded.Reason);
            string directory = System.IO.Path.GetDirectoryName(bench.Path);
            var before = DirectoryState(directory);
            var refused = Assert.Throws<FineStoreException>(() => SaveUnder(bench, new FineRootLimits(loaded.Limits, FineRootTestLimits.Bounds)));
            Assert.That(refused.Reason, Is.EqualTo(FineStoreReason.RecordLimit));
            AssertSameState(before, DirectoryState(directory));
            long played = bench.Dungeon.PlayedThrough;
            bench.Admit(); bench.Observe(1);
            Assert.That(bench.Dungeon.PlayedThrough, Is.GreaterThan(played), "Play continues, and the same dungeon saves.");
        }

        // The bench's dungeon as a running dungeon with other limits would save it.
        static FineNativeBootstrap.SavedDungeon SaveUnder(OccupiedRootBench bench, FineRootLimits limits)
        {
            var context = bench.NewContext(limits);
            var other = (FineNativeBootstrap.RunningDungeon)Activator.CreateInstance(typeof(FineNativeBootstrap.RunningDungeon), TimedAny, null,
                new object[] { typeof(FineNativeBootstrap.RunningDungeon).GetField("state", TimedAny).GetValue(bench.Dungeon), context,
                    (string)typeof(FineNativeBootstrap.RunningDungeon).GetField("id", TimedAny).GetValue(bench.Dungeon) }, null);
            return BuildTimed(bench, other, ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, bench.Files));
        }

        // Revision 2, 13.1 on a real root with finished and live expeditions. History de-duplication: every history
        // entry is stored once and shared by the runtime and the admission bases. Write set: a finished expedition's
        // record is not rewritten by the next save. Engine pin (D7): the canonical primary is JsonUtility text, so an
        // engine upgrade that changes that text is a root format change and must not pass unnoticed.
        [Test, Timeout(600000)]
        public void H1FineHistoryAndFinishedExpeditionsAreStoredOnceAndTheCanonicalTextIsPinned()
        {
            const string engine = "6000.3.2f1", pinned = "2b4dc084376775b12bc6ca8026674cb98fdfd31c63a15cc63af3bb25d5b80dd3";
            // Pinned again in activation PR 2, step 7: the reports of finished visits now hold the values that were empty before
            // (losses L5 to L7, L14 and L15). No field of the save was added, removed or renamed. And in step 8: monsters walk,
            // and an untouched trap does not prevent success, so these visits end with other numbers. No field of this text was added, removed or renamed for it.
            // And in step 9b: adventurers look at a new part of the floor first (L22). With only the old search rule the old text came back exactly.
            // And in step 10: decimal numbers have the own form of the save (SaveNumber), root format v4.
            // And in step 11b: used traps have no effect, reach and sight are 20 feet, and allies let arrows pass. With only these
            // rules taken back the old text came back exactly.
            // And in step 2 of milestone 3: the monster classes, continuity format 4. Without ActiveProfile, ProfilePayments, LatestVisit
            // and Achievements, and with the number 3, the old text came back exactly.
            // And in part 4 of that step: the latest visit of a monster is filled in. It is the only difference, LatestVisit [] became
            // [3,1,1,8,0,0,0,0]. No field was added, removed or renamed.
            // And in step 3 of milestone 3: visitors have different levels. With only level 1 and no elites the old text came back exactly.
            // And in step 1 of milestone 4: what visitors know of a floor stands only in the reports. The old and the new text were compared:
            // the only difference is sharedFloorKnowledge.Records, two records became []. No field was added, removed or renamed.
            var bench = OccupiedRootBench.Build();
            for (int step = 0; step < 49; step++) { bench.Admit(); bench.Observe(1); }

            // Random run and execution ids are masked; everything else is deterministic.
            string text = System.Text.RegularExpressions.Regex.Replace(bench.PrimaryText(), "[0-9a-f]{64}", "#");
            text = System.Text.RegularExpressions.Regex.Replace(text, "[0-9a-f]{32}", "@");
            Assert.That((Application.unityVersion, SpatialContractSha256.Compute(System.Text.Encoding.UTF8.GetBytes(text))),
                Is.EqualTo((engine, pinned)), "fine.test.canonical_text_changed: if the engine changed the text, this is a root format change " +
                "(native registry, root format v2). If the bench's content changed, pin the new text.");

            var runtime = OccupiedRootBench.RuntimeOf(bench.Coordinator());
            int entries = runtime.runHistory.RecentOutcomes.Length;
            Assert.That(entries, Is.GreaterThanOrEqualTo(2));
            var closure = FineRecordClosure.Compute(FineNativeBootstrap.RootReferences(bench.Live.Session.GetCurrentBytes(), bench.Context),
                bench.Context.FineStoreRecords, FineRootTestLimits.Production.Store).Records;
            Assert.That(closure.Count(r => r.Reference.Kind == FineRecordKind.History), Is.EqualTo(entries));
            Assert.That(closure.Count(r => r.Reference.Kind == FineRecordKind.PrimaryHistory), Is.EqualTo(entries));
            var runtimes = closure.Where(r => r.Reference.Kind == FineRecordKind.Runtime).ToArray();
            Assert.That(runtimes.Length, Is.GreaterThan(1), "The runtime and at least one admission basis");
            Assert.That(runtimes.Sum(r => r.Frame.References.Count(c => c.Kind == FineRecordKind.History)), Is.GreaterThan(entries),
                "Admission bases reference the shared history records.");

            // Expedition references follow the five fixed manifest references, in sequence order.
            Dictionary<int, string> Finished()
            {
                var expeditions = OccupiedRootBench.ConfirmedExpeditions(bench.Coordinator());
                var references = FineNativeBootstrap.RootReferences(bench.Live.Session.GetCurrentBytes(), bench.Context).Skip(5).ToArray();
                var keys = expeditions.Keys.Cast<int>().OrderBy(k => k).ToArray();
                Assert.That(references.Length, Is.EqualTo(keys.Length));
                Assert.That(references.All(r => r.Kind == FineRecordKind.Expedition), Is.True);
                return keys.Select((key, i) => (key, references[i].Name)).Where(e => TimeInitialized(expeditions[e.key], "RetiredAt"))
                    .ToDictionary(e => e.key, e => e.Name);
            }
            var before = Finished();
            Assert.That(before, Is.Not.Empty);
            var written = before.Values.ToDictionary(name => name, name => File.GetLastWriteTimeUtc(System.IO.Path.Combine(bench.Path + FineStorePaths.DirectorySuffix, name)));
            for (int step = 0; step < 2; step++) { bench.Admit(); bench.Observe(1); }
            var after = Finished();
            foreach (var expedition in before)
            {
                Assert.That(after[expedition.Key], Is.EqualTo(expedition.Value), "A finished expedition keeps its record");
                Assert.That(File.GetLastWriteTimeUtc(System.IO.Path.Combine(bench.Path + FineStorePaths.DirectorySuffix, expedition.Value)),
                    Is.EqualTo(written[expedition.Value]), "and the file is not rewritten");
            }
        }

        // Deviation D-3 (owner decision 2026-12-21): every codec list shares one configured limit. A list over it is
        // refused with a stable reason and nothing on disk changes. The limit is configuration only: a save written
        // under one limit has the same bytes under a higher one and opens there, so raising it needs no new format.
        [Test, Timeout(600000)]
        public void H1FineAListOverTheConfiguredLimitIsRefusedAndRaisingTheLimitKeepsTheFormat()
        {
            var production = FineRootTestLimits.Production;
            Assert.That(production.Codec.ArrayElements, Is.EqualTo(256));
            FineRootLimits Limit(int elements) => new FineRootLimits(production.Store, new FineCodecBounds(elements, production.Codec.StringBytes));
            var atLimit = FineRuntimeCodecTests.Runtime();
            atLimit.integrityFlags = Enumerable.Range(0, 256).Select(i => "flag." + i).ToArray();
            Assert.DoesNotThrow(() => FineRootRecords.Full(atLimit, production.Codec));
            atLimit.integrityFlags = atLimit.integrityFlags.Append("flag.256").ToArray();
            Assert.That(Assert.Throws<FineCodecException>(() => FineRootRecords.Full(atLimit, production.Codec)).Reason, Is.EqualTo(FineCodec.InvalidReason));

            var bench = OccupiedRootBench.Build();
            for (int step = 0; step < 12; step++) { bench.Admit(); bench.Observe(1); }
            string directory = System.IO.Path.GetDirectoryName(bench.Path);
            var before = DirectoryState(directory);
            // The save's two floors are one element more than this limit allows.
            Assert.That(Assert.Throws<FineCodecException>(() => SaveUnder(bench, Limit(1))).Reason, Is.EqualTo(FineCodec.InvalidReason));
            AssertSameState(before, DirectoryState(directory));

            var raised = SaveUnder(bench, Limit(512));
            CollectionAssert.AreEqual(SaveUnder(bench, production).Document, raised.Document, "The limit is not part of the format.");
            Assert.That(Writer(bench, bench.Live).Write(raised), Is.EqualTo(TimedSaveOutcome.Done));
            foreach (var limits in new[] { Limit(512), production })
            {
                var opened = OpenHeld(bench.Path, bench.Files, bench.NewContext(limits), bench.Profile);
                Assert.That(opened.IsSuccess, Is.True, opened.Reason);
                CollectionAssert.AreEqual(raised.Document, opened.Session.GetCurrentBytes());
            }
        }

        static void AssertSameState(Dictionary<string, byte[]> expected, Dictionary<string, byte[]> actual)
        {
            CollectionAssert.AreEquivalent(expected.Keys, actual.Keys);
            foreach (var pair in expected) CollectionAssert.AreEqual(pair.Value, actual[pair.Key], pair.Key);
        }

        // Revision 2, section 10: a native save is one folder set. A copy of the whole set, taken with no save
        // running, opens as exactly the same save and continues identically. A set mixed from two moments is refused
        // with every byte kept, in both directions: a save's cleanup removes the records only the older document used.
        [Test, Timeout(600000)]
        public void H1FineFolderSetCopyOpensExactlyAndAMixedSetIsRefused()
        {
            var bench = OccupiedRootBench.Build();
            void Play(int steps) { for (int step = 0; step < steps; step++) { bench.Admit(); bench.Observe(1); } }
            string directory = System.IO.Path.GetDirectoryName(bench.Path);
            Play(12);
            var older = DirectoryState(directory);
            Play(3);
            bench.Admit();
            bench.Dungeon.Advance(bench.Dungeon.PlayedThrough + 1000, () => throw new InvalidOperationException());
            var report = bench.Save();
            Assert.That(report.NewRecords, Is.GreaterThan(0).And.LessThan(report.Store.Records.Count), "Unchanged records are not rewritten.");
            Assert.That(report.NewRecordBytes, Is.LessThan(report.Store.Bytes));
            TestContext.WriteLine($"STORE {report}");
            var newer = DirectoryState(directory);

            var copy = bench.Twin();
            copy.Saves = true;
            CollectionAssert.AreEquivalent(newer.Keys, DirectoryState(System.IO.Path.GetDirectoryName(copy.Path)).Keys);
            for (int step = 0; step < 3; step++)
            {
                Assert.That(copy.Admit(), Is.EqualTo(bench.Admit()), "Admission decisions agree");
                bench.Observe(1); copy.Observe(1);
                CollectionAssert.AreEqual(bench.Live.Session.GetCurrentBytes(), copy.Live.Session.GetCurrentBytes());
            }

            bool Record(string name) => name.Contains(FineStorePaths.DirectorySuffix + "/");
            Dictionary<string, byte[]> Mix(Dictionary<string, byte[]> document, Dictionary<string, byte[]> records) =>
                document.Where(f => !Record(f.Key)).Concat(records.Where(f => Record(f.Key))).ToDictionary(f => f.Key, f => f.Value);
            void Refused(Dictionary<string, byte[]> set, string what)
            {
                RestoreDirectory(directory, set);
                var opened = OpenHeld(bench.Path, bench.Files, bench.NewContext(), bench.Profile);
                Assert.That(opened.IsSuccess, Is.False, what);
                AssertSameState(set, DirectoryState(directory));
            }
            Refused(Mix(newer, older), "A newer document with an older store");
            Refused(Mix(older, newer), "An older document with a newer store");
            Refused(Mix(newer, new Dictionary<string, byte[]>()), "A document without its store");
            // One damaged record is enough, whichever it is (revision 2, 7.5). Records that only the older copy uses do not matter.
            RestoreDirectory(directory, newer);
            var needed = FineNativeBootstrap.RecordNames(newer[System.IO.Path.GetFileName(bench.Path)], bench.NewContext());
            var unused = newer.Keys.Where(name => Record(name) && !needed.Contains(System.IO.Path.GetFileName(name))).ToArray();
            Assert.That(unused, Is.Not.Empty, "The previous save has records of its own.");
            foreach (string name in newer.Keys.Where(name => Record(name) && !unused.Contains(name)).OrderBy(n => n, StringComparer.Ordinal).ToArray())
            {
                var damaged = new Dictionary<string, byte[]>(newer);
                damaged[name] = newer[name].Take(newer[name].Length - 1).ToArray();
                Refused(damaged, "A truncated record");
                damaged[name] = (byte[])newer[name].Clone();
                damaged[name][newer[name].Length / 2] ^= 1;
                Refused(damaged, "A record whose bytes do not match its name");
            }
            var withoutCopy = new Dictionary<string, byte[]>(newer);
            foreach (string name in unused) withoutCopy[name] = newer[name].Take(newer[name].Length - 1).ToArray();
            RestoreDirectory(directory, withoutCopy);
            var stillOpen = OpenHeld(bench.Path, bench.Files, bench.NewContext(), bench.Profile);
            Assert.That(stillOpen.IsSuccess, Is.True, "Damage in the older copy only: " + stillOpen.Reason);
            CollectionAssert.AreEqual(newer[System.IO.Path.GetFileName(bench.Path)], stillOpen.Session.GetCurrentBytes());
            // The control: each whole set opens at the same clock, so only the mixing was refused.
            foreach (var set in new[] { older, newer })
            {
                RestoreDirectory(directory, set);
                var whole = OpenHeld(bench.Path, bench.Files, bench.NewContext(), bench.Profile);
                Assert.That(whole.IsSuccess, Is.True, whole.Reason);
                CollectionAssert.AreEqual(set[System.IO.Path.GetFileName(bench.Path)], whole.Session.GetCurrentBytes());
            }
        }
    }
}
#endif
