#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class Gd66WindowsSpatialMigrationFileSystemTests
    {
        private string ownedTemporaryRoot;
        [SetUp] public void OwnWindowsFixturePaths()
        {
            string export = Environment.GetEnvironmentVariable("DUNGEON_H1F4_TEST_EXPORT_ROOT");
            Assert.That(export, Is.Not.Null.And.Not.Empty, "Windows filesystem qualification requires the existing campaign-owned fixture export root");
            Assert.That(Application.productName, Does.StartWith("Dungeon Lord B3B2 Smoke H1F4 "));
            // Keep the existing 240-character native bound meaningful. Stage
            // paths are too long for the deliberately long journal leaf below.
            ownedTemporaryRoot = Path.GetFullPath(Path.Combine(Application.persistentDataPath, "wf-" + Guid.NewGuid().ToString("N").Substring(0, 12)));
            Assert.That(Directory.Exists(ownedTemporaryRoot), Is.False);
            Directory.CreateDirectory(ownedTemporaryRoot);
        }
        [TearDown] public void ReleaseEmptyWindowsFixturePaths()
        {
            if (ownedTemporaryRoot == null || !Directory.Exists(ownedTemporaryRoot)) return;
            // Unexpected leftovers remain owned, sealed evidence, never recursive
            // speculative cleanup of an unknown or failed reproduction state.
            Assert.That(Directory.GetFileSystemEntries(ownedTemporaryRoot), Is.Empty, "Retain unexpected Windows fixture evidence");
            Directory.Delete(ownedTemporaryRoot);
        }
        [Test]
        public void UnsupportedPlatformSelectionFailsClosedWithoutFileSystem()
        {
            SpatialMigrationActivationPreflight result = SpatialMigrationFileSystemSelector.Evaluate(
                SpatialMigrationPlatform.Unsupported, Path.GetFullPath("save.json"));

            Assert.That(result.IsSupported, Is.False);
            Assert.That(result.Reason, Is.EqualTo(SpatialMigrationCapabilityReason.PlatformUnsupported));
            Assert.That(result.FileSystem, Is.Null);
            Assert.That(result.QualifiedActiveSavePath, Is.Null);
        }

        [Test]
        public void WindowsSelectionRejectsNonNormalizedPathBeforeNativeProbe()
        {
            SpatialMigrationActivationPreflight result = SpatialMigrationFileSystemSelector.Evaluate(
                SpatialMigrationPlatform.WindowsEditor, "." + Path.DirectorySeparatorChar + "save.json");

            Assert.That(result.IsSupported, Is.False);
            Assert.That(result.Reason, Is.EqualTo(SpatialMigrationCapabilityReason.PathInvalid));
            Assert.That(result.FileSystem, Is.Null);
        }

        [Test]
        public void WindowsSelectionAcceptsCanonicalAlternateAndMixedEquivalentSeparators()
        {
            string canonical = Path.GetFullPath(Path.Combine("gd66-path-equivalence", "save.json"));
            char alternate = Path.DirectorySeparatorChar == '\\' ? '/' : '\\';
            string alternatePath = canonical.Replace(Path.DirectorySeparatorChar, alternate);
            int lastSeparator = canonical.LastIndexOf(Path.DirectorySeparatorChar);
            string mixed = lastSeparator < 0 ? canonical :
                canonical.Substring(0, lastSeparator) + alternate + canonical.Substring(lastSeparator + 1);
            var probe = new CapabilityProbe(true, null);
            var fileSystem = new SelectorFileSystem();

            foreach (string path in new[] { canonical, alternatePath, mixed, canonical.ToUpperInvariant() })
            {
                SpatialMigrationActivationPreflight result = SpatialMigrationFileSystemSelector.Evaluate(
                    SpatialMigrationPlatform.WindowsEditor, path, probe, fileSystem);
                Assert.That(result.IsSupported, Is.True, path + ": " + result.Reason);
                Assert.That(result.FileSystem, Is.SameAs(fileSystem));
                string expectedQualified = Path.GetFullPath(path.Replace('/', Path.DirectorySeparatorChar)
                    .Replace('\\', Path.DirectorySeparatorChar));
                Assert.That(result.QualifiedActiveSavePath, Is.EqualTo(expectedQualified));
            }
        }

        [Test]
        public void WindowsSelectionStillRejectsDotDotDotAndOverLimitPaths()
        {
            string directory = Path.GetFullPath("gd66-path-canonicality");
            string[] invalid =
            {
                "." + Path.DirectorySeparatorChar + "save.json",
                directory + Path.DirectorySeparatorChar + "." + Path.DirectorySeparatorChar + "save.json",
                directory + Path.DirectorySeparatorChar + "child" + Path.DirectorySeparatorChar + ".." +
                    Path.DirectorySeparatorChar + "save.json",
                directory + Path.DirectorySeparatorChar +
                    new string('a', SpatialMigrationSidecarPaths.WindowsMaximumAbsolutePathCharacters) + ".json"
            };
            var probe = new CapabilityProbe(true, null);
            foreach (string path in invalid)
            {
                SpatialMigrationActivationPreflight result = SpatialMigrationFileSystemSelector.Evaluate(
                    SpatialMigrationPlatform.WindowsStandalone, path, probe, new SelectorFileSystem());
                Assert.That(result.IsSupported, Is.False, path);
                Assert.That(result.Reason, Is.EqualTo(SpatialMigrationCapabilityReason.PathInvalid), path);
            }
        }

        [Test]
        public void CurrentNonWindowsRuntimeFailsClosed()
        {
            if (Application.platform == RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only_inverse");
            SpatialMigrationActivationPreflight result = SpatialMigrationFileSystemSelector.Evaluate(
                Path.GetFullPath("save.json"));
            Assert.That(result.IsSupported, Is.False);
            Assert.That(result.Reason, Is.EqualTo(SpatialMigrationCapabilityReason.PlatformUnsupported));
        }

        [Test]
        public void WindowsDurableCreateMoveReplaceAndReadback()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only");
            string directory = Path.Combine(ownedTemporaryRoot, "gd66-winfs-qualification");
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            Directory.CreateDirectory(directory);
            try
            {
                string active = Path.Combine(directory, "save.json");
                Assert.That(active, Is.EqualTo(Path.GetFullPath(active)), "The transaction consumes a normalized absolute path");
                SpatialMigrationActivationPreflight preflight = SpatialMigrationFileSystemSelector.Evaluate(active);
                Assert.That(preflight.IsSupported, Is.True, preflight.Reason);
                ISpatialMigrationFileSystem fileSystem = preflight.FileSystem;
                string first = Path.Combine(directory, "first.tmp");
                string second = Path.Combine(directory, "second.tmp");
                string quarantine = Path.Combine(directory, "quarantine.evidence");
                fileSystem.WriteAllBytesDurable(active, new byte[] { 1 });
                fileSystem.WriteAllBytesDurable(first, new byte[] { 2 });
                fileSystem.ReplaceSameDirectoryAtomic(first, active);
                fileSystem.FlushDirectory(directory);
                CollectionAssert.AreEqual(new byte[] { 2 }, fileSystem.ReadAllBytes(active));
                fileSystem.WriteAllBytesDurable(second, new byte[] { 3 });
                fileSystem.MoveSameDirectoryAtomic(second, quarantine);
                fileSystem.FlushDirectory(directory);
                CollectionAssert.AreEqual(new byte[] { 3 }, fileSystem.ReadAllBytes(quarantine));
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [Test]
        public void WindowsUnityPersistentDataPathRepresentationQualifiesAndSupportsCreateReadDelete()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only");
            string active = Path.Combine(Application.persistentDataPath,
                "gd66-unity-shaped-path-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                SpatialMigrationActivationPreflight preflight =
                    SpatialMigrationFileSystemSelector.Evaluate(active);
                Assert.That(preflight.IsSupported, Is.True, preflight.Reason);
                preflight.FileSystem.WriteAllBytesDurable(active, new byte[] { 6, 6 });
                CollectionAssert.AreEqual(new byte[] { 6, 6 }, preflight.FileSystem.ReadAllBytes(active));
                preflight.FileSystem.DeleteFile(active);
                preflight.FileSystem.FlushDirectory(Path.GetDirectoryName(Path.GetFullPath(active)));
                Assert.That(preflight.FileSystem.Exists(active), Is.False);
            }
            finally { if (File.Exists(active)) File.Delete(active); }
        }

        [Test]
        public void WindowsUnityPersistentDataPathPreservesObsoleteSavesAndReopensNativeSave()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only");
            byte[] original = Encoding.UTF8.GetBytes(
                "{\"schema\":\"save_root\",\"schemaVersion\":6,\"primary\":{\"lastSavedUtcUnix\":1," +
                "\"mvpRoomSlotAssignments\":{\"Rooms\":[{\"FloorIndex\":0,\"RoomIndex\":0," +
                "\"RoomOptionId\":\"placement.option.room.basic\"," +
                "\"MonsterOptionIds\":[\"placement.option.monster.skeleton\"]," +
                "\"TrapOptionIds\":[],\"LootNodeOptionIds\":[]}],\"NextRevision\":3}}}");
            // This inline synthetic migration fixture intends no Research state.
            // Preserve that explicitly; an omitted nullable object is not proof
            // that JsonUtility's historical projection represents no project.
            original = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(original).Replace(
                "\"lastSavedUtcUnix\":1,", "\"lastSavedUtcUnix\":1,\"researchPending\":null,\"researchProgress\":null,"));
            var workload = PhaseFourTestSupport.ProductionProfile();
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture =
                Gd66DetachedSpatialMigrationTransactionTests.PrepareStart(null, null, workload.Whole, workload.Canonical);
            string fixtureId = Guid.NewGuid().ToString("N").Substring(0, 12);
            string filename = "gd66-" + fixtureId + ".json";
            string unityShapedPath = Path.GetFullPath(Path.Combine(Application.persistentDataPath, filename));
            string schemaTwelveFilename = "s12-" + fixtureId + ".json";
            string schemaTwelvePath = Path.GetFullPath(Path.Combine(Application.persistentDataPath, schemaTwelveFilename));
            try
            {
                File.WriteAllBytes(unityShapedPath, original);

                var refusalErrors = new List<string>();
                var refused = WindowsService(fixture, filename, out _, out _, refusalErrors);
                Assert.That(refused.LoadOrCreate("gd66-live", out string refusal), Is.Null);
                CollectionAssert.AreEqual(new[] { "[ERROR] GD66 load failed: " + RecoveryEpisode.ObsoleteDevelopmentSave },
                    refusalErrors);
                Assert.That(refusal, Is.EqualTo(RecoveryEpisode.PlayerLocalizationKey(RecoveryEpisode.ObsoleteDevelopmentSave)));
                Assert.That(refused.CanonicalSession, Is.Null);
                Assert.That(refused.SavePath, Is.EqualTo(Path.GetFullPath(unityShapedPath)));
                CollectionAssert.AreEqual(original, File.ReadAllBytes(unityShapedPath));
                Assert.That(Directory.GetFiles(Application.persistentDataPath,
                    Path.GetFileNameWithoutExtension(filename) + ".gd66-*"), Is.Empty);
                Assert.That(Directory.GetFiles(Application.persistentDataPath, filename + ".canonical-write-*"), Is.Empty);

                refused.DeleteSave(out string originalDeleteBanner);
                Assert.That(File.Exists(unityShapedPath), Is.False, originalDeleteBanner);

                SaveData created = LoadWindowsService(fixture, filename, out var nativeService, out string nativeBanner);
                Assert.That(created, Is.Not.Null, nativeBanner);
                Assert.That(created.validatedCanonicalSpatialState, Is.Not.Null);
                Assert.That(nativeService.CanonicalSession, Is.Not.Null);
                DetachedCanonicalWriteResult room = nativeService.ExecuteCanonicalMutation(created,
                    DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                        MvpDungeonPlacementIds.BasicRoomOptionId));
                Assert.That(room.IsSuccess, Is.True, room.Reason);
                string roomInstanceId = room.RuntimeProjection.validatedCanonicalSpatialState.Floors.Single()
                    .Layout.Rooms.Single().RoomInstanceId;
                DetachedCanonicalWriteResult content = nativeService.ExecuteCanonicalMutation(
                    room.RuntimeProjection, DetachedCanonicalMutationRequest.Place(
                        MvpDungeonPlacementIds.MonsterCategoryId,
                        MvpDungeonPlacementIds.SkeletonOptionId, roomInstanceId, null,
                        new TileCoordinate(1, 1)));
                Assert.That(content.IsSuccess, Is.True, content.Reason);
                byte[] firstCurrentBytes = content.GetPersistedBytes();
                RoomContentAssignment firstAssignment = content.RuntimeProjection
                    .validatedCanonicalSpatialState.Floors.Single().RoomContents.Assignments.Single();
                byte[] frozenSchemaTwelve = PhaseFourTestSupport.FrozenTwelve(firstCurrentBytes);
                Assert.That(Encoding.UTF8.GetString(frozenSchemaTwelve),
                    Does.Contain("\"schemaVersion\":12").And.Not.Contain("RoomLocalPosition"));
                var readerContext = (DetachedCurrentTargetValidationContext)typeof(SaveService).GetField("_validationContext",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(nativeService);
                Assert.That(DetachedCompleteSaveContract.ParseValidateAndRoundTrip(frozenSchemaTwelve, readerContext).IsValid,
                    Is.False, "The current reader must continue rejecting a frozen source as current write authority");
                File.WriteAllBytes(schemaTwelvePath, frozenSchemaTwelve);

                var twelveErrors = new List<string>();
                var twelveService = WindowsService(fixture, schemaTwelveFilename, out _, out _, twelveErrors);
                Assert.That(twelveService.LoadOrCreate("gd66-live", out string twelveBanner), Is.Null);
                CollectionAssert.AreEqual(new[] { "[ERROR] GD66 load failed: " + RecoveryEpisode.ObsoleteDevelopmentSave },
                    twelveErrors);
                Assert.That(twelveBanner, Is.EqualTo(RecoveryEpisode.PlayerLocalizationKey(RecoveryEpisode.ObsoleteDevelopmentSave)));
                Assert.That(twelveService.CanonicalSession, Is.Null);
                CollectionAssert.AreEqual(frozenSchemaTwelve, File.ReadAllBytes(schemaTwelvePath));

                SaveData reopened = LoadWindowsService(fixture, filename, out var reopenedService, out var reopenBanner);
                Assert.That(reopened, Is.Not.Null, reopenBanner);
                Assert.That(reopened.timeProvenance.Mode, Is.EqualTo(TimeProvenance.PreciseMode));
                Assert.That(reopened.timeProvenance.RecoveryContextSha256,
                    Is.EqualTo(created.timeProvenance.RecoveryContextSha256));
                CollectionAssert.AreEqual(firstCurrentBytes, reopenedService.CanonicalSession.GetCurrentBytes());
                CollectionAssert.AreEqual(firstCurrentBytes, File.ReadAllBytes(unityShapedPath));
                twelveService.DeleteSave(out string deleteBanner);
                Assert.That(File.Exists(schemaTwelvePath), Is.False, deleteBanner);
                nativeService.DeleteSave(out string cleanupBanner);
                Assert.That(File.Exists(nativeService.SavePath), Is.False, cleanupBanner);
            }
            finally
            {
                if (File.Exists(unityShapedPath)) File.Delete(unityShapedPath);
                if (File.Exists(schemaTwelvePath)) File.Delete(schemaTwelvePath);
                foreach (string currentFilename in new[] { filename, schemaTwelveFilename })
                {
                    string stem = Path.GetFileNameWithoutExtension(currentFilename);
                    foreach (string path in Directory.GetFiles(Application.persistentDataPath,
                        stem + ".gd66-*", SearchOption.TopDirectoryOnly)) File.Delete(path);
                    foreach (string path in Directory.GetFiles(Application.persistentDataPath,
                        currentFilename + ".canonical-write-*", SearchOption.TopDirectoryOnly)) File.Delete(path);
                }
            }
        }

        [Test]
        public void WindowsImplementationRejectsCrossDirectoryMove()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only");
            var fileSystem = new WindowsSpatialMigrationFileSystem();
            Assert.Throws<IOException>(() => fileSystem.MoveSameDirectoryAtomic(
                Path.Combine(ownedTemporaryRoot, "a", "source"),
                Path.Combine(ownedTemporaryRoot, "b", "destination")));
        }

        [Test]
        public void WindowsExistingIdenticalQuarantineCollapsesThroughOneReplacement()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only");
            string directory = Path.Combine(ownedTemporaryRoot, "gd66-winfs-collapse");
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            Directory.CreateDirectory(directory);
            try
            {
                var fileSystem = new WindowsSpatialMigrationFileSystem();
                string source = Path.Combine(directory, "save.gd66-journal-next.json");
                string quarantine = Path.Combine(directory, "save.gd66-quarantine-evidence.evidence");
                byte[] evidence = { 4, 5, 6 };
                fileSystem.WriteAllBytesDurable(source, evidence);
                fileSystem.WriteAllBytesDurable(quarantine, evidence);
                CollectionAssert.AreEqual(evidence, fileSystem.ReadAllBytes(quarantine));
                fileSystem.ReplaceSameDirectoryAtomic(source, quarantine);
                fileSystem.FlushDirectory(directory);
                Assert.That(fileSystem.Exists(source), Is.False);
                CollectionAssert.AreEqual(evidence, fileSystem.ReadAllBytes(quarantine));
                Assert.That(Directory.GetFiles(directory), Is.EqualTo(new[] { quarantine }));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Test]
        public void WindowsCreateNewFailureReleasesHandleForCleanup()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only");
            string directory = Path.Combine(ownedTemporaryRoot, "gd66-winfs-create-new");
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            Directory.CreateDirectory(directory);
            try
            {
                var fileSystem = new WindowsSpatialMigrationFileSystem();
                string path = Path.Combine(directory, "existing.tmp");
                string moved = Path.Combine(directory, "moved.tmp");
                fileSystem.WriteAllBytesDurable(path, new byte[] { 1 });
                Assert.Throws<System.ComponentModel.Win32Exception>(() =>
                    fileSystem.WriteAllBytesDurable(path, new byte[] { 2 }));
                fileSystem.MoveSameDirectoryAtomic(path, moved);
                Assert.That(File.Exists(path), Is.False);
                CollectionAssert.AreEqual(new byte[] { 1 }, File.ReadAllBytes(moved));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Test]
        public void WindowsLockedSourceMoveFailsThenSucceedsAfterRelease()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only");
            string directory = Path.Combine(ownedTemporaryRoot, "gd66-winfs-lock");
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            Directory.CreateDirectory(directory);
            try
            {
                var fileSystem = new WindowsSpatialMigrationFileSystem();
                string source = Path.Combine(directory, "source.tmp");
                string destination = Path.Combine(directory, "destination.tmp");
                fileSystem.WriteAllBytesDurable(source, new byte[] { 7 });
                using (new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
                    Assert.Throws<System.ComponentModel.Win32Exception>(() =>
                        fileSystem.MoveSameDirectoryAtomic(source, destination));
                fileSystem.MoveSameDirectoryAtomic(source, destination);
                Assert.That(File.Exists(source), Is.False);
                CollectionAssert.AreEqual(new byte[] { 7 }, File.ReadAllBytes(destination));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Test]
        public void WindowsNonReplacingMoveRejectsExistingDestinationAndReleasesSourceHandle()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only");
            string directory = Path.Combine(ownedTemporaryRoot, "gd66-winfs-existing-destination");
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            Directory.CreateDirectory(directory);
            try
            {
                var fileSystem = new WindowsSpatialMigrationFileSystem();
                string source = Path.Combine(directory, "source.tmp");
                string destination = Path.Combine(directory, "destination.tmp");
                fileSystem.WriteAllBytesDurable(source, new byte[] { 8 });
                fileSystem.WriteAllBytesDurable(destination, new byte[] { 9 });
                Assert.Throws<System.ComponentModel.Win32Exception>(() =>
                    fileSystem.MoveSameDirectoryAtomic(source, destination));
                fileSystem.ReplaceSameDirectoryAtomic(source, destination);
                Assert.That(File.Exists(source), Is.False);
                CollectionAssert.AreEqual(new byte[] { 8 }, File.ReadAllBytes(destination));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Test]
        public void WindowsLockedDestinationReplacementFailsThenSucceedsAfterRelease()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only");
            string directory = Path.Combine(ownedTemporaryRoot, "gd66-winfs-destination-lock");
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            Directory.CreateDirectory(directory);
            try
            {
                var fileSystem = new WindowsSpatialMigrationFileSystem();
                string source = Path.Combine(directory, "source.tmp");
                string destination = Path.Combine(directory, "destination.tmp");
                fileSystem.WriteAllBytesDurable(source, new byte[] { 10 });
                fileSystem.WriteAllBytesDurable(destination, new byte[] { 11 });
                using (new FileStream(destination, FileMode.Open, FileAccess.Read, FileShare.Read))
                    Assert.Throws<System.ComponentModel.Win32Exception>(() =>
                        fileSystem.ReplaceSameDirectoryAtomic(source, destination));
                fileSystem.ReplaceSameDirectoryAtomic(source, destination);
                Assert.That(File.Exists(source), Is.False);
                CollectionAssert.AreEqual(new byte[] { 10 }, File.ReadAllBytes(destination));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Test]
        public void WindowsMissingSourceFailsWithoutCreatingDestination()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only");
            string directory = Path.Combine(ownedTemporaryRoot, "gd66-winfs-missing-source");
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            Directory.CreateDirectory(directory);
            try
            {
                string destination = Path.Combine(directory, "destination.tmp");
                Assert.Throws<System.ComponentModel.Win32Exception>(() =>
                    new WindowsSpatialMigrationFileSystem().MoveSameDirectoryAtomic(
                        Path.Combine(directory, "missing.tmp"), destination));
                Assert.That(File.Exists(destination), Is.False);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Test]
        public void ProductionRenameInteropUsesSetFileInformationByHandleNotMoveFileEx()
        {
            string[] nativeMethods = typeof(WindowsSpatialMigrationFileSystem).GetMethods(
                BindingFlags.Static | BindingFlags.NonPublic).Where(method =>
                    method.GetCustomAttributes(typeof(System.Runtime.InteropServices.DllImportAttribute), false)
                        .Length != 0).Select(method => method.Name).ToArray();
            Assert.That(nativeMethods, Does.Contain("SetFileInformationByHandle"));
            Assert.That(nativeMethods, Does.Not.Contain("MoveFileExW"));
        }

        [Test]
        public void RenameInfoBufferUsesRuntimeLayoutExactUtf16LengthAndTrailingNull()
        {
            Type fileSystemType = typeof(WindowsSpatialMigrationFileSystem);
            Type layoutType = fileSystemType.GetNestedType("FileRenameInfoLayout", BindingFlags.NonPublic);
            Assert.That(layoutType, Is.Not.Null);
            int replaceOffset = Marshal.OffsetOf(layoutType, "ReplaceIfExists").ToInt32();
            int rootOffset = Marshal.OffsetOf(layoutType, "RootDirectory").ToInt32();
            int lengthOffset = Marshal.OffsetOf(layoutType, "FileNameLength").ToInt32();
            int fileNameOffset = Marshal.OffsetOf(layoutType, "FileName").ToInt32();
            int nativeSize = Marshal.SizeOf(layoutType);
            Assert.That(replaceOffset, Is.Zero);
            Assert.That(lengthOffset, Is.EqualTo(rootOffset + IntPtr.Size));
            Assert.That(fileNameOffset, Is.EqualTo(lengthOffset + sizeof(uint)));
            Assert.That(nativeSize, Is.GreaterThanOrEqualTo(fileNameOffset + sizeof(ushort)));
            if (IntPtr.Size == 8)
            {
                Assert.That(rootOffset, Is.EqualTo(8));
                Assert.That(lengthOffset, Is.EqualTo(16));
                Assert.That(fileNameOffset, Is.EqualTo(20));
                Assert.That(nativeSize, Is.EqualTo(24));
            }

            string destination = Path.GetFullPath(Path.Combine(ownedTemporaryRoot, "gd66-layout-Ω.json"));
            byte[] expected = Encoding.Unicode.GetBytes(destination);
            MethodInfo allocate = fileSystemType.GetMethod("AllocateRenameInfo",
                BindingFlags.Static | BindingFlags.NonPublic);
            object[] arguments = { destination, true, 0 };
            IntPtr buffer = (IntPtr)allocate.Invoke(null, arguments);
            try
            {
                int allocationSize = (int)arguments[2];
                Assert.That(allocationSize, Is.EqualTo(Math.Max(nativeSize,
                    fileNameOffset + expected.Length + sizeof(ushort))));
                Assert.That(Marshal.ReadByte(buffer, replaceOffset), Is.EqualTo(1));
                Assert.That(Marshal.ReadIntPtr(buffer, rootOffset), Is.EqualTo(IntPtr.Zero));
                Assert.That(Marshal.ReadInt32(buffer, lengthOffset), Is.EqualTo(expected.Length));
                byte[] actual = new byte[expected.Length];
                Marshal.Copy(IntPtr.Add(buffer, fileNameOffset), actual, 0, actual.Length);
                CollectionAssert.AreEqual(expected, actual);
                Assert.That(Marshal.ReadInt16(buffer, fileNameOffset + expected.Length), Is.Zero);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        [Test]
        public void WindowsLongBoundedJournalReplacementUsesExactDestination()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only");
            string directory = Path.Combine(ownedTemporaryRoot, "gd66-winfs-long-journal");
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            Directory.CreateDirectory(directory);
            try
            {
                var fileSystem = new WindowsSpatialMigrationFileSystem();
                string stem = "save." + new string('a', 64) + ".journal.json";
                string journal = Path.Combine(directory, stem);
                string next = journal + ".next";
                byte[] oldBytes = { 21 };
                byte[] nextBytes = { 22, 23 };
                fileSystem.WriteAllBytesDurable(journal, oldBytes);
                fileSystem.WriteAllBytesDurable(next, nextBytes);
                fileSystem.ReplaceSameDirectoryAtomic(next, journal);
                fileSystem.FlushDirectory(directory);
                Assert.That(File.Exists(next), Is.False);
                CollectionAssert.AreEqual(nextBytes, File.ReadAllBytes(journal));
                Assert.That(Directory.GetFiles(directory), Is.EqualTo(new[] { journal }));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Test]
        public void WindowsSuccessfulReplacementPreservesExactSourceFileIdentity()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only");
            string directory = Path.Combine(ownedTemporaryRoot, "gd66-winfs-file-identity");
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            Directory.CreateDirectory(directory);
            try
            {
                var fileSystem = new WindowsSpatialMigrationFileSystem();
                string source = Path.Combine(directory, "source.tmp");
                string destination = Path.Combine(directory, "destination.tmp");
                byte[] sourceBytes = { 25, 26 };
                fileSystem.WriteAllBytesDurable(source, sourceBytes);
                fileSystem.WriteAllBytesDurable(destination, new byte[] { 27 });
                MethodInfo readIdentity = typeof(WindowsSpatialMigrationFileSystem).GetMethod("ReadIdentity",
                    BindingFlags.Static | BindingFlags.NonPublic);
                object before;
                using (var stream = new FileStream(source, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                    before = readIdentity.Invoke(null, new object[] { stream.SafeFileHandle });
                fileSystem.ReplaceSameDirectoryAtomic(source, destination);
                object after;
                using (var stream = new FileStream(destination, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                    after = readIdentity.Invoke(null, new object[] { stream.SafeFileHandle });
                Type identityType = before.GetType();
                Assert.That(identityType.GetField("VolumeSerialNumber").GetValue(after),
                    Is.EqualTo(identityType.GetField("VolumeSerialNumber").GetValue(before)));
                Assert.That(identityType.GetField("FileIndexHigh").GetValue(after),
                    Is.EqualTo(identityType.GetField("FileIndexHigh").GetValue(before)));
                Assert.That(identityType.GetField("FileIndexLow").GetValue(after),
                    Is.EqualTo(identityType.GetField("FileIndexLow").GetValue(before)));
                Assert.That(File.Exists(source), Is.False);
                CollectionAssert.AreEqual(sourceBytes, File.ReadAllBytes(destination));
                Assert.That(Directory.GetFiles(directory), Is.EqualTo(new[] { destination }));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Test]
        public void WindowsPathBoundFailurePreservesSourceBeforeNativeMutation()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only");
            string directory = Path.Combine(ownedTemporaryRoot, "gd66-winfs-path-bound");
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            Directory.CreateDirectory(directory);
            try
            {
                var fileSystem = new WindowsSpatialMigrationFileSystem();
                string source = Path.Combine(directory, "source.tmp");
                byte[] bytes = { 24 };
                fileSystem.WriteAllBytesDurable(source, bytes);
                string destination = Path.Combine(directory, new string('b',
                    SpatialMigrationSidecarPaths.WindowsMaximumAbsolutePathCharacters));
                Assert.Throws<PathTooLongException>(() =>
                    fileSystem.MoveSameDirectoryAtomic(source, destination));
                CollectionAssert.AreEqual(bytes, File.ReadAllBytes(source));
                Assert.That(File.Exists(destination), Is.False);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Test]
        public void WindowsPreflightRejectsReparseAncestor()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
                Assert.Ignore("gd66.test.windows_only");
            string root = Path.Combine(ownedTemporaryRoot, "gd66-winfs-reparse");
            string target = Path.Combine(root, "target");
            string ordinaryChild = Path.Combine(target, "ordinary-child");
            string junction = Path.Combine(root, "junction");
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(ordinaryChild);
            try
            {
                var start = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + junction + "\" \"" + target + "\"")
                { UseShellExecute = false, CreateNoWindow = true };
                using (Process process = Process.Start(start))
                { process.WaitForExit(); Assert.That(process.ExitCode, Is.Zero, "gd66.test.junction_setup_failed"); }
                Assert.That((File.GetAttributes(junction) & FileAttributes.ReparsePoint) != 0, Is.True);
                Assert.That((File.GetAttributes(ordinaryChild) & FileAttributes.ReparsePoint) == 0, Is.True);
                SpatialMigrationActivationPreflight result = SpatialMigrationFileSystemSelector.Evaluate(
                    Path.Combine(junction, "ordinary-child", "save.json"));
                Assert.That(result.IsSupported, Is.False);
                Assert.That(result.Reason, Is.EqualTo(SpatialMigrationCapabilityReason.PathRedirected));
                Assert.That(result.FileSystem, Is.Null);
            }
            finally
            {
                if (Directory.Exists(junction)) Directory.Delete(junction);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [TestCase(SpatialMigrationCapabilityReason.Ready, true)]
        [TestCase(SpatialMigrationCapabilityReason.PathRedirected, false)]
        [TestCase(SpatialMigrationCapabilityReason.VolumeUnsupported, false)]
        [TestCase(SpatialMigrationCapabilityReason.NativeProbeFailed, false)]
        public void EveryProbeCapabilityCodeHasAnExactEmissionTest(string reason, bool expectedSupported)
        {
            string active = Path.GetFullPath("save.json");
            var probe = new CapabilityProbe(true,
                reason == SpatialMigrationCapabilityReason.Ready ? null : reason);
            var fileSystem = new SelectorFileSystem();
            SpatialMigrationActivationPreflight result = SpatialMigrationFileSystemSelector.Evaluate(
                SpatialMigrationPlatform.WindowsStandalone, active, probe, fileSystem);
            Assert.That(result.IsSupported, Is.EqualTo(expectedSupported));
            Assert.That(result.Reason, Is.EqualTo(reason));
            Assert.That(result.FileSystem, Is.EqualTo(expectedSupported ? fileSystem : null));
        }

        [Test]
        public void RedirectedContainmentHasDistinctExactEmission()
        {
            string active = Path.GetFullPath("save.json");
            SpatialMigrationActivationPreflight result = SpatialMigrationFileSystemSelector.Evaluate(
                SpatialMigrationPlatform.WindowsEditor, active, new CapabilityProbe(false, null),
                new SelectorFileSystem());
            Assert.That(result.IsSupported, Is.False);
            Assert.That(result.Reason, Is.EqualTo(SpatialMigrationCapabilityReason.PathRedirected));
        }

        [Test]
        public void ProbeExceptionFailsClosedAsNativeProbeFailure()
        {
            string active = Path.GetFullPath("save.json");
            SpatialMigrationActivationPreflight result = SpatialMigrationFileSystemSelector.Evaluate(
                SpatialMigrationPlatform.WindowsEditor, active, new CapabilityProbe(true, null, true),
                new SelectorFileSystem());
            Assert.That(result.IsSupported, Is.False);
            Assert.That(result.Reason, Is.EqualTo(SpatialMigrationCapabilityReason.NativeProbeFailed));
        }

        private sealed class WindowsFixtureClock : IPreciseTimeSource
        {
            public UnixTimePoint UtcNow() => new UnixTimePoint(1000, 0);
            public long UtcNowUnixSeconds() => 1000;
        }

        private static SaveData LoadWindowsService(Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture,
            string filename, out SaveService service, out string banner)
        {
            service = WindowsService(fixture, filename, out var time, out var inputs);
            var current = service.LoadOrCreate("gd66-live", out banner);
            Assert.That(current, Is.Not.Null, banner);
            time.BindLoadedForegroundHorizon(current.livingDungeon.Scheduler?.AcceptedThrough ?? -1);
            time.AttachSave(current);
            service.CanonicalRuntimePublished += value => { current = value; time.AttachSave(value); };
            if (time.RecoveryClockActive || current.timeProvenance.Episode != null) {
                service.BeginCanonicalRecovery(current);
                var online = new DungeonBuilder.M0.Economy.CanonicalPassiveManaService(inputs.Passive, inputs.Economy,
                    new DungeonBuilder.M0.Economy.FormulaEngine(), fixture.Limits.Spatial, inputs.Bootstrap.tickSeconds);
                var mana = new DungeonBuilder.M0.Economy.CanonicalOfflinePassiveManaService(inputs.Passive, online);
                for (int i = 0; i < 8 && time.RecoveryClockActive; i++) {
                    var result = service.AdvanceCanonicalRecovery(current, mana, (_, __) => Assert.Fail("Historical A=C owns no accepted ticks"));
                    Assert.That(result.IsSuccess, Is.True, result.Reason);
                }
                Assert.That(time.RecoveryClockActive, Is.False);
            }
            Assert.That(current.timeProvenance.Episode, Is.Null);
            return current;
        }

        private static SaveService WindowsService(
            Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture fixture, string filename,
            out TimeService time, out RecoveryRuntimeInputs inputs, ICollection<string> errors = null)
        {
            var logger = errors == null ? new SimpleLogger(false) : new SimpleLogger(false, (level, formatted) =>
            {
                if (level == "ERROR") errors.Add(formatted);
            });
            var service = new SaveService(logger,
                new SaveConfig { fileName = filename, useAtomicWrites = true },
                Application.persistentDataPath);
            service.ConfigureCanonical(new SaveSpatialMigrationLimitsProfile(
                    Gd66DetachedSpatialMigrationTransactionTests.RawLimitsForCoordinator,
                    fixture.Limits, fixture.WholeLimits), fixture.Production, fixture.Compatibility,
                LegacyGameplayConfigurationContract.Parse(fixture.LegacyBytes), fixture.LegacyBytes,
                PhaseFourTestSupport.Occupancy(fixture.Limits));
            var contentLimits = ProductionSpatialContentWorkloadLimitParser.Parse(UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/_Project/Data/Production/DungeonSpatial/validation_limits.json")).Limits;
            inputs = new RecoveryRuntimeInputs(H1F4RecoveryContractTests.Inputs(), fixture.Production, contentLimits, fixture.Limits);
            var economy = inputs.Economy;
            service.ConfigureStructuralEconomy(economy);
            service.ConfigureContentAcquisitionEconomy(
                PhaseFourTestSupport.Acquisition(economy, fixture.Limits));
            var clock = new WindowsFixtureClock();
            time = new TimeService(new SimpleLogger(false), inputs.Bootstrap.tickSeconds,
                inputs.Bootstrap.timeRules.detectClockSkewSeconds, clock, () => 0);
            time.BeginRecoveryForeground(inputs.TwoFloor.UnitsPerSecond);
            service.SetTimeSourceForTests(clock);
            service.ConfigureRecovery(inputs, time);
            return service;
        }

        private sealed class CapabilityProbe : IWindowsSpatialMigrationCapabilityProbe
        {
            private readonly bool contained;
            private readonly string result;
            private readonly bool throws;
            internal CapabilityProbe(bool contained, string result, bool throws = false)
            { this.contained = contained; this.result = result; this.throws = throws; }
            public bool IsPathContainedWithoutRedirection(string directoryPath, string path) => contained;
            public string ProbeSupportedVolume(string directoryPath)
            { if (throws) throw new IOException(); return result; }
        }

        private sealed class SelectorFileSystem : ISpatialMigrationFileSystem
        {
            public void DeleteFile(string path) { }
            public bool Exists(string path) => false;
            public byte[] ReadAllBytes(string path) => throw new NotSupportedException();
            public void WriteAllBytesDurable(string path, byte[] bytes) => throw new NotSupportedException();
            public void ReplaceSameDirectoryAtomic(string stagingPath, string activePath) => throw new NotSupportedException();
            public void FlushDirectory(string directoryPath) => throw new NotSupportedException();
            public System.Collections.Generic.IReadOnlyList<string> EnumerateFiles(string directoryPath,
                string searchPattern, int maximumResults) => throw new NotSupportedException();
            public bool IsPathContainedWithoutRedirection(string directoryPath, string path) => false;
            public void MoveSameDirectoryAtomic(string sourcePath, string destinationPath) => throw new NotSupportedException();
        }
    }
}
#endif
