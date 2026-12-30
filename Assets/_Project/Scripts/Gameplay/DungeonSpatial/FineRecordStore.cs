using System;
using System.Collections.Generic;
using System.IO;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Native record store fine.store.v1 (root format revision 2, sections 6 and 7; revision 3, sections 3 to 6).
    // Records are codec frames named by the lowercase hex SHA-256 of their bytes, in <save>.fine-records/.
    // A record has meaning only through a reference reachable from an H1-selected document; directory
    // listing is used only by cleanup and the capacity check and never decides a validation outcome. The timed-save
    // writer (FineTimedSaveWriter.cs) is the only code that writes records.

    /// <summary>
    /// The directory and lock operations the record store needs beyond <see cref="ISpatialMigrationFileSystem"/>
    /// (revision 2, 7.7; revision 3, 3.4 and 5.2). A file system that does not implement this interface cannot
    /// provide the store's durability model, and the store refuses before writing anything.
    /// </summary>
    public interface IFineStoreFileSystem : ISpatialMigrationFileSystem
    {
        bool DirectoryExists(string path);
        /// <summary>Creates <paramref name="path"/>, a direct child of <paramref name="containingDirectory"/>,
        /// and confirms it is a contained, non-redirected directory on a supported volume.</summary>
        void CreateDirectoryContained(string containingDirectory, string path);
        /// <summary>Deletes the empty direct child directory <paramref name="path"/>; refuses a non-empty
        /// directory or a reparse point.</summary>
        void DeleteEmptyDirectoryContained(string containingDirectory, string path);
        /// <summary>Opens (creating if absent) <paramref name="path"/> with no sharing; throws
        /// <see cref="IOException"/> when another handle holds it.</summary>
        IDisposable OpenExclusive(string path);
    }

    internal sealed class FineStoreException : IOException
    {
        internal FineStoreException(string reason) : base(reason) { Reason = reason; }
        internal string Reason { get; }
    }

    internal static class FineStoreReason
    {
        internal const string Capacity = "fine.store.capacity";
        internal const string DurabilityUnavailable = "fine.store.durability_unavailable";
        internal const string InUse = "fine.store.in_use";
        // Windows does not let the game read or change a file of the save, also after several tries.
        internal const string AccessDenied = "fine.store.access_denied";
        internal const string RecordInvalid = "fine.store.record_invalid";
        // A record over its kind's approved byte limit at capture (revision 2, 9.2). The save is refused before
        // anything is written, and play goes on up to the limit on unsaved time.
        internal const string RecordLimit = "fine.store.record_limit";
        internal const string UnresolvedEvidence = "fine.store.unresolved_evidence";
        // A player-confirmed folder-set deletion was interrupted; only the explicit delete or reset workflow
        // may finish it (revision 3, 5.1 rule 4).
        internal const string DeletionPending = "fine.store.deletion_pending";
        // The dungeon of this save is running, or a thread of it has not ended yet. The player can try again later.
        internal const string DungeonRunning = "fine.store.dungeon_running";
        // A whole save that another version of the rules wrote. Nothing is wrong with it, but it cannot be continued.
        internal const string OtherRules = "fine.store.other_rules";
    }

    /// <summary>The eleven record kinds of revision 2, 4.4, and the manifest, all kind version 5 since visitors have levels and tell of the dungeon: decimal
    /// numbers in text have the form of SaveNumber.</summary>
    internal static class FineRecordKind
    {
        internal const ushort Version = 6;
        internal const string Manifest = "fine.root.occupied.v4";
        internal const string Template = "fine.record.template";
        internal const string Primary = "fine.record.primary";
        internal const string PrimaryFloor = "fine.record.primary-floor";
        internal const string PrimaryHistory = "fine.record.primary-history";
        internal const string Runtime = "fine.record.runtime";
        internal const string RuntimeFloor = "fine.record.runtime-floor";
        internal const string History = "fine.record.history";
        internal const string FloorPage = "fine.record.floor-page";
        internal const string Expedition = "fine.record.expedition";
        internal const string Apparatus = "fine.record.apparatus";
        internal const string Continuity = "fine.record.continuity";

        internal static readonly string[] Stored =
        {
            Template, Primary, PrimaryFloor, PrimaryHistory, Runtime, RuntimeFloor, History, FloorPage, Expedition,
            Apparatus, Continuity
        };

        internal static bool IsStored(string kind) => Array.IndexOf(Stored, kind) >= 0;

        internal static int MaximumBytes(string kind, FineStoreLimits limits)
        {
            switch (kind)
            {
                case Template: return limits.TemplateBytes;
                case Primary: return limits.PrimaryBytes;
                case PrimaryFloor: return limits.PrimaryFloorBytes;
                case PrimaryHistory: return limits.PrimaryHistoryBytes;
                case Runtime: return limits.RuntimeBytes;
                case RuntimeFloor: return limits.RuntimeFloorBytes;
                case History: return limits.HistoryBytes;
                case FloorPage: return limits.FloorPageBytes;
                case Expedition: return limits.ExpeditionBytes;
                case Apparatus: return limits.ApparatusBytes;
                case Continuity: return limits.ContinuityBytes;
                case Manifest: return limits.ManifestBytes;
                default: throw new FineStoreException(FineStoreReason.RecordInvalid);
            }
        }

        // Format bounds on a record's reference table (revision 3, 6.2).
        internal static int MaximumReferences(string kind, FineStoreLimits limits)
        {
            switch (kind)
            {
                case Primary:
                case Runtime: return limits.HistoryReferences + limits.FloorPageReferences;
                case FloorPage: return 2 * limits.FloorPageEntries;
                case Expedition: return 1;
                case Manifest: return 5 + limits.ExpeditionReferences;
                case Template:
                case PrimaryFloor:
                case PrimaryHistory:
                case RuntimeFloor:
                case History:
                case Apparatus:
                case Continuity: return 0;
                default: throw new FineStoreException(FineStoreReason.RecordInvalid);
            }
        }
    }

    /// <summary>Names inside the store directory. Anything that does not match one of these exactly is
    /// never touched by the store.</summary>
    internal static class FineStorePaths
    {
        internal const string DirectorySuffix = ".fine-records";
        internal const string LockName = ".session.lock";
        private const string TemporaryPrefix = ".tmp-";

        internal static string StoreDirectory(string savePath) => savePath + DirectorySuffix;
        internal static string Record(string storeDirectory, FineRecordReference reference) =>
            Path.Combine(storeDirectory, reference.Name);
        internal static string Lock(string storeDirectory) => Path.Combine(storeDirectory, LockName);
        // The deletion tombstone: the renamed document of a folder set being deleted (revision 3, 5.1).
        internal static string Tombstone(string savePath) => savePath + ".deleting";
        // The older copies of the save (timed-save design, 9.1): the save before the newest one, and a complete copy from
        // the last time the save was opened. They belong to the save.
        internal static string Previous(string savePath) => savePath + ".previous";
        internal static string PreviousReceipt(string savePath) => savePath + ".previous.receipt";
        internal static string OpenedBackup(string savePath) => savePath + ".opened-backup";
        internal const string BackupDocument = "document", BackupReceipt = "receipt";
        // The next backup, until it is complete.
        internal const string NextBackupDocument = "document.next", NextBackupReceipt = "receipt.next";
        internal static bool IsBackupName(string name) => name == BackupDocument || name == BackupReceipt ||
            name == NextBackupDocument || name == NextBackupReceipt || IsDigestName(name);
        /// <summary>The files of a save that did not open, kept when the player chose an older copy.</summary>
        internal static string Refused(string savePath, int number) => savePath + ".refused-" + Decimal(number);
        /// <summary>A whole save of other rules, kept when the player chose a new dungeon. The names inside are short, so that no
        /// path gets longer than the ones the save already has: Windows refuses paths that are too long.</summary>
        internal static string OtherRules(string savePath, int number) => savePath + ".old-" + Decimal(number);
        internal const string OtherRulesRecords = "records", OtherRulesBackup = "backup";
        internal static string Temporary(string storeDirectory, long sequence, int index) =>
            Path.Combine(storeDirectory, TemporaryPrefix + Decimal(sequence) + "-" + Decimal(index));
        internal static bool IsDigestName(string name)
        {
            if (name == null || name.Length != 2 * FineCodec.DigestBytes) return false;
            foreach (char c in name)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            return true;
        }

        // ".tmp-<sequence>-<n>", both canonical non-negative decimals.
        internal static bool IsTemporaryName(string name)
        {
            if (name == null || !name.StartsWith(TemporaryPrefix, StringComparison.Ordinal)) return false;
            string rest = name.Substring(TemporaryPrefix.Length);
            int dash = rest.IndexOf('-');
            return dash > 0 && IsCanonicalDecimal(rest.Substring(0, dash)) && IsCanonicalDecimal(rest.Substring(dash + 1));
        }

        private static bool IsCanonicalDecimal(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > 19 || text.Length > 1 && text[0] == '0') return false;
            foreach (char c in text) if (c < '0' || c > '9') return false;
            return true;
        }

        private static string Decimal(long value)
        {
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    /// <summary>One record read and checked against its reference: present, within its kind's byte limit,
    /// hashing to its name, and with a strictly valid frame header of the referenced kind and version.
    /// Payload decoding (and the reference-table rule) is the kind's decoder's job.</summary>
    internal sealed class FineStoredRecord
    {
        internal FineStoredRecord(FineRecordReference reference, byte[] bytes, FineCodecFrame frame)
        { Reference = reference; Bytes = bytes; Frame = frame; }
        internal FineRecordReference Reference { get; }
        internal byte[] Bytes { get; }
        internal FineCodecFrame Frame { get; }
    }

    internal interface IFineRecordSource
    {
        FineStoredRecord Read(FineRecordReference reference);
    }

    internal static class FineRecordCheck
    {
        internal static FineStoredRecord Check(FineRecordReference reference, byte[] bytes, FineStoreLimits limits)
        {
            if (reference == null || !FineRecordKind.IsStored(reference.Kind) || reference.KindVersion != FineRecordKind.Version)
                throw new FineStoreException(FineStoreReason.RecordInvalid);
            int maximum = FineRecordKind.MaximumBytes(reference.Kind, limits);
            if (bytes == null || bytes.Length > maximum || !FineCodec.DigestEquals(FineCodec.Sha256(bytes), reference.Digest))
                throw new FineStoreException(FineStoreReason.RecordInvalid);
            try
            {
                FineCodecFrame frame = FineCodecFrame.Read(bytes, reference.Kind, reference.KindVersion, maximum,
                    FineRecordKind.MaximumReferences(reference.Kind, limits));
                foreach (FineRecordReference child in frame.References)
                    if (!FineRecordKind.IsStored(child.Kind) || child.KindVersion != FineRecordKind.Version)
                        throw new FineStoreException(FineStoreReason.RecordInvalid);
                return new FineStoredRecord(reference, bytes, frame);
            }
            catch (FineCodecException) { throw new FineStoreException(FineStoreReason.RecordInvalid); }
        }
    }

    /// <summary>
    /// Resolves records from the store on disk (revision 2, 7.5; revision 3, section 4). Constructed only
    /// from a save path and the injected file system. Every on-disk validation resolves through this type.
    /// </summary>
    public sealed class DiskRecordResolver : IFineRecordSource
    {
        private readonly ISpatialMigrationFileSystem files;
        private readonly FineStoreLimits limits;

        private DiskRecordResolver(string savePath, ISpatialMigrationFileSystem files, FineStoreLimits limits, string directory)
        {
            SavePath = savePath; StoreDirectory = directory ?? FineStorePaths.StoreDirectory(savePath);
            this.files = files; this.limits = limits;
        }

        public string SavePath { get; }
        internal string StoreDirectory { get; }

        /// <summary>`directory` is only given to check a backup, which holds its own records.</summary>
        public static DiskRecordResolver For(string savePath, ISpatialMigrationFileSystem files, FineStoreLimits limits, string directory = null)
        {
            if (string.IsNullOrEmpty(savePath) || files == null || limits == null)
                throw new ArgumentException("A disk resolver needs the save path, its file system and the store limits.");
            return new DiskRecordResolver(savePath, files, limits, directory);
        }

        FineStoredRecord IFineRecordSource.Read(FineRecordReference reference) => Read(reference);

        internal FineStoredRecord Read(FineRecordReference reference)
        {
            if (reference == null) throw new FineStoreException(FineStoreReason.RecordInvalid);
            string path = FineStorePaths.Record(StoreDirectory, reference);
            byte[] bytes;
            try
            {
                if (!files.IsPathContainedWithoutRedirection(Path.GetDirectoryName(SavePath), path) || !files.Exists(path))
                    throw new FineStoreException(FineStoreReason.RecordInvalid);
                bytes = files.ReadAllBytes(path);
            }
            catch (FineStoreException) { throw; }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                exception is ArgumentException || exception is NotSupportedException)
            { throw new FineStoreException(FineStoreReason.RecordInvalid); }
            return FineRecordCheck.Check(reference, bytes, limits);
        }
    }

    /// <summary>The in-memory records of one root candidate. Constructed only by the root capture; it can
    /// serve the in-memory verification of revision 3, 3.1 step 1, and never an on-disk validation.</summary>
    internal sealed class CandidateRecordResolver : IFineRecordSource
    {
        private readonly Dictionary<string, byte[]> records = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        private readonly FineStoreLimits limits;

        internal CandidateRecordResolver(FineStoreLimits limits) { this.limits = limits ?? throw new ArgumentNullException(nameof(limits)); }

        internal FineRecordReference Add(string kind, byte[] frameBytes)
        {
            if (frameBytes != null && frameBytes.Length > FineRecordKind.MaximumBytes(kind, limits))
                throw new FineStoreException(FineStoreReason.RecordLimit);
            var reference = new FineRecordReference(kind, FineRecordKind.Version, FineCodec.Sha256(frameBytes));
            FineRecordCheck.Check(reference, frameBytes, limits);
            if (records.TryGetValue(reference.Name, out byte[] existing))
            {
                if (!FineCodec.DigestEquals(FineCodec.Sha256(existing), reference.Digest))
                    throw new FineStoreException(FineStoreReason.RecordInvalid);
                return reference;
            }
            records.Add(reference.Name, (byte[])frameBytes.Clone());
            return reference;
        }

        public FineStoredRecord Read(FineRecordReference reference)
        {
            if (reference == null || !records.TryGetValue(reference.Name, out byte[] bytes))
                throw new FineStoreException(FineStoreReason.RecordInvalid);
            return FineRecordCheck.Check(reference, (byte[])bytes.Clone(), limits);
        }
    }

    /// <summary>The set of records reachable from a list of root references, walked through reference tables
    /// in a fixed order (breadth first, table order), each record once.</summary>
    internal sealed class FineRecordClosure
    {
        private FineRecordClosure(List<FineStoredRecord> records, long bytes) { Records = records; Bytes = bytes; }
        internal IReadOnlyList<FineStoredRecord> Records { get; }
        internal long Bytes { get; }

        internal bool Contains(string name)
        {
            foreach (FineStoredRecord record in Records) if (record.Reference.Name == name) return true;
            return false;
        }

        internal HashSet<string> Names()
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (FineStoredRecord record in Records) names.Add(record.Reference.Name);
            return names;
        }

        // Refuses (fine.store.capacity) beyond the aggregate closure bound or the store file bound, and
        // (fine.store.record_invalid) on any unresolvable record or a name reached under two kinds.
        internal static FineRecordClosure Compute(IReadOnlyList<FineRecordReference> roots, IFineRecordSource source,
            FineStoreLimits limits)
        {
            if (roots == null || source == null || limits == null) throw new FineStoreException(FineStoreReason.RecordInvalid);
            var seen = new Dictionary<string, FineRecordReference>(StringComparer.Ordinal);
            var records = new List<FineStoredRecord>();
            var queue = new Queue<FineRecordReference>();
            long bytes = 0;
            foreach (FineRecordReference root in roots) queue.Enqueue(root);
            while (queue.Count > 0)
            {
                FineRecordReference reference = queue.Dequeue();
                if (reference == null) throw new FineStoreException(FineStoreReason.RecordInvalid);
                if (seen.TryGetValue(reference.Name, out FineRecordReference known))
                {
                    if (!known.Equals(reference)) throw new FineStoreException(FineStoreReason.RecordInvalid);
                    continue;
                }
                if (records.Count == limits.StoreFiles) throw new FineStoreException(FineStoreReason.Capacity);
                FineStoredRecord record = source.Read(reference);
                seen.Add(reference.Name, reference);
                records.Add(record);
                bytes += record.Bytes.Length;
                if (bytes > limits.ClosureBytes) throw new FineStoreException(FineStoreReason.Capacity);
                foreach (FineRecordReference child in record.Frame.References) queue.Enqueue(child);
            }
            return new FineRecordClosure(records, bytes);
        }
    }

    /// <summary>The exclusive store session lock (revision 3, 3.4). Held for the whole session that opened
    /// the save; the operating system releases it if the process ends. It also knows whether a dungeon runs on the
    /// save: while one of its threads is alive nobody may open, create or delete the save, and the lock stays held even
    /// when the session has ended, because a thread that waits for a slow disk may still write.</summary>
    public sealed class FineStoreSession : IDisposable
    {
        private readonly object gate = new object();
        private IDisposable handle;
        private int threads;
        private bool ended;
        private FineStoreSession(string savePath, IDisposable handle) { SavePath = savePath; this.handle = handle; }
        public string SavePath { get; }
        public bool IsHeld { get { lock (gate) return !ended; } }
        internal bool DungeonRunning { get { lock (gate) return threads > 0; } }
        // Every native open, creation, publication and deletion of a save requires its session lock held.
        internal bool Holds(string savePath) => IsHeld && string.Equals(SavePath, savePath, StringComparison.Ordinal);

        internal void Occupy(int count)
        {
            lock (gate)
            {
                if (ended || threads > 0) throw new FineStoreException(ended ? FineStoreReason.InUse : FineStoreReason.DungeonRunning);
                threads = count;
            }
        }

        internal void Vacate()
        {
            lock (gate) { threads--; ReleaseWhenUnused(); }
        }

        internal static FineStoreSession Acquire(string savePath, ISpatialMigrationFileSystem files)
        {
            if (!(files is IFineStoreFileSystem store)) throw new FineStoreException(FineStoreReason.DurabilityUnavailable);
            string directory = FineStorePaths.StoreDirectory(savePath);
            try
            {
                if (!store.DirectoryExists(directory)) store.CreateDirectoryContained(Path.GetDirectoryName(savePath), directory);
                if (!store.IsPathContainedWithoutRedirection(Path.GetDirectoryName(savePath), directory))
                    throw new FineStoreException(FineStoreReason.DurabilityUnavailable);
            }
            catch (FineStoreException) { throw; }
            catch (UnauthorizedAccessException) { throw new FineStoreException(FineStoreReason.AccessDenied); }
            catch (Exception exception) when (exception is IOException || exception is ArgumentException || exception is NotSupportedException)
            { throw new FineStoreException(FineStoreReason.DurabilityUnavailable); }
            try
            {
                return new FineStoreSession(savePath, store.OpenExclusive(FineStorePaths.Lock(directory)));
            }
            catch (FineStoreException) { throw; }
            catch (UnauthorizedAccessException) { throw new FineStoreException(FineStoreReason.AccessDenied); }
            catch (IOException) { throw new FineStoreException(FineStoreReason.InUse); }
        }

        /// <summary>Ends the session. Returns at once; the lock is released now, or when the last thread ends.</summary>
        public void Dispose()
        {
            lock (gate) { ended = true; ReleaseWhenUnused(); }
        }

        private void ReleaseWhenUnused()
        {
            if (!ended || threads > 0) return;
            IDisposable current = handle;
            handle = null;
            current?.Dispose();
        }
    }

    /// <summary>Unresolved store evidence (revision 2, 7.6; revision 3, 3.4): with the document absent, a store
    /// directory holding any file other than the session lock is recovery-relevant, and so is an older copy of the
    /// save. Unreadable or redirected state counts as evidence.</summary>
    internal static class FineStoreEvidence
    {
        internal static bool Present(string savePath, ISpatialMigrationFileSystem files)
        {
            try
            {
                string saveDirectory = Path.GetDirectoryName(savePath);
                string directory = FineStorePaths.StoreDirectory(savePath);
                if (files.Exists(FineStorePaths.Previous(savePath)) || files.Exists(FineStorePaths.PreviousReceipt(savePath))) return true;
                string backup = FineStorePaths.OpenedBackup(savePath);
                if (files is IFineStoreFileSystem copies && copies.DirectoryExists(backup) &&
                    files.EnumerateFiles(backup, "*", 1).Count != 0) return true;
                if (files is IFineStoreFileSystem store && !store.DirectoryExists(directory)) return false;
                IReadOnlyList<string> listing;
                try { listing = files.EnumerateFiles(directory, "*", 2); }
                catch (DirectoryNotFoundException) { return false; }
                if (listing.Count != 0 && !files.IsPathContainedWithoutRedirection(saveDirectory, directory)) return true;
                foreach (string path in listing)
                    if (!string.Equals(Path.GetFileName(path), FineStorePaths.LockName, StringComparison.Ordinal)) return true;
                return false;
            }
            catch { return true; }
        }
    }
}
