using System;
using System.Collections.Generic;
using System.IO;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Native record store fine.store.v1 (root format revision 2, sections 6 and 7; revision 3, sections 3 to 6).
    // Records are codec frames named by the lowercase hex SHA-256 of their bytes, in <save>.fine-records/.
    // A record has meaning only through a reference reachable from an H1-selected document; directory
    // listing is used only by the sweep, GC and the capacity check and never decides a validation outcome.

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
        internal const string RecordInvalid = "fine.store.record_invalid";
        // A record over its kind's approved byte limit at capture (revision 2, 9.2). The root is refused before
        // anything is written; retention keeps signalling and play continues.
        internal const string RecordLimit = "fine.store.record_limit";
        internal const string UnresolvedEvidence = "fine.store.unresolved_evidence";
        // A player-confirmed folder-set deletion was interrupted; only the explicit delete or reset workflow
        // may finish it (revision 3, 5.1 rule 4).
        internal const string DeletionPending = "fine.store.deletion_pending";
        internal const string GcFailedDiagnostic = "fine.store.diagnostic.gc_failed";
        internal const string QuarantinedDiagnostic = "fine.store.diagnostic.record_quarantined";
    }

    /// <summary>The eleven record kinds of revision 2, 4.4, and the manifest, all kind version 1.</summary>
    internal static class FineRecordKind
    {
        internal const ushort Version = 1;
        internal const string Manifest = "fine.root.occupied.v2";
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
        private const string QuarantineInfix = ".quarantine-";

        internal static string StoreDirectory(string savePath) => savePath + DirectorySuffix;
        internal static string Record(string storeDirectory, FineRecordReference reference) =>
            Path.Combine(storeDirectory, reference.Name);
        internal static string Lock(string storeDirectory) => Path.Combine(storeDirectory, LockName);
        // The deletion tombstone: the renamed document of a folder set being deleted (revision 3, 5.1).
        internal static string Tombstone(string savePath) => savePath + ".deleting";
        // Reserved for the previous-save fallback of activation PR 2 (timed-save design, 9.1). Nothing writes them yet;
        // the folder-set deletion and tools already treat them as members of the save.
        internal static string Previous(string savePath) => savePath + ".previous";
        internal static string PreviousReceipt(string savePath) => savePath + ".previous.receipt";
        internal static string OpenedBackup(string savePath) => savePath + ".opened-backup";
        internal const string BackupDocument = "document", BackupReceipt = "receipt";
        internal static string Temporary(string storeDirectory, long sequence, int index) =>
            Path.Combine(storeDirectory, TemporaryPrefix + Decimal(sequence) + "-" + Decimal(index));
        internal static string Quarantine(string storeDirectory, string digestName, int index) =>
            Path.Combine(storeDirectory, digestName + QuarantineInfix + Decimal(index));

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

        internal static bool IsQuarantineName(string name)
        {
            if (name == null || name.Length <= 2 * FineCodec.DigestBytes + QuarantineInfix.Length) return false;
            return IsDigestName(name.Substring(0, 2 * FineCodec.DigestBytes)) &&
                string.CompareOrdinal(name, 2 * FineCodec.DigestBytes, QuarantineInfix, 0, QuarantineInfix.Length) == 0 &&
                IsCanonicalDecimal(name.Substring(2 * FineCodec.DigestBytes + QuarantineInfix.Length));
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

        private DiskRecordResolver(string savePath, ISpatialMigrationFileSystem files, FineStoreLimits limits)
        {
            SavePath = savePath; StoreDirectory = FineStorePaths.StoreDirectory(savePath);
            this.files = files; this.limits = limits;
        }

        public string SavePath { get; }
        internal string StoreDirectory { get; }

        public static DiskRecordResolver For(string savePath, ISpatialMigrationFileSystem files, FineStoreLimits limits)
        {
            if (string.IsNullOrEmpty(savePath) || files == null || limits == null)
                throw new ArgumentException("A disk resolver needs the save path, its file system and the store limits.");
            return new DiskRecordResolver(savePath, files, limits);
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
    /// the save; the operating system releases it if the process ends.</summary>
    public sealed class FineStoreSession : IDisposable
    {
        private IDisposable handle;
        private FineStoreSession(string savePath, IDisposable handle) { SavePath = savePath; this.handle = handle; }
        public string SavePath { get; }
        public bool IsHeld => handle != null;
        // Every native open, creation, publication and deletion of a save requires its session lock held.
        internal bool Holds(string savePath) => handle != null && string.Equals(SavePath, savePath, StringComparison.Ordinal);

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
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                exception is ArgumentException || exception is NotSupportedException)
            { throw new FineStoreException(FineStoreReason.DurabilityUnavailable); }
            try
            {
                return new FineStoreSession(savePath, store.OpenExclusive(FineStorePaths.Lock(directory)));
            }
            catch (FineStoreException) { throw; }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            { throw new FineStoreException(FineStoreReason.InUse); }
        }

        public void Dispose()
        {
            IDisposable current = handle;
            handle = null;
            current?.Dispose();
        }
    }

    /// <summary>Unresolved store evidence (revision 2, 7.6; revision 3, 3.4): with the document absent, a store
    /// directory holding any file other than the session lock is recovery-relevant. Unreadable or redirected
    /// state counts as evidence.</summary>
    internal static class FineStoreEvidence
    {
        internal static bool Present(string savePath, ISpatialMigrationFileSystem files)
        {
            try
            {
                string saveDirectory = Path.GetDirectoryName(savePath);
                string directory = FineStorePaths.StoreDirectory(savePath);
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

    internal enum FineStorePublicationOutcome { Published, StaleHead, RecoveryPending }

    internal sealed class FineStorePublicationResult
    {
        internal FineStorePublicationResult(FineStorePublicationOutcome outcome, IReadOnlyList<string> diagnostics,
            int written, int deleted)
        { Outcome = outcome; Diagnostics = diagnostics; RecordsWritten = written; FilesDeleted = deleted; }
        internal FineStorePublicationOutcome Outcome { get; }
        internal IReadOnlyList<string> Diagnostics { get; }
        internal int RecordsWritten { get; }
        internal int FilesDeleted { get; }
    }

    /// <summary>What a root publication gives the store (revision 3, 3.1). The host owns the coordination
    /// boundary, the lineage head, H1 recovery and the H1 commit with its validated readback.</summary>
    internal interface IFineStorePublicationHost
    {
        /// <summary>Enters the publication coordination boundary; disposing leaves it.</summary>
        IDisposable EnterCoordinationBoundary();
        /// <summary>Step 4: the candidate's predecessor receipt is still the committed head.</summary>
        bool CandidatePredecessorIsCommittedHead();
        /// <summary>Step 5: a pending or prepared H1 receipt exists.</summary>
        bool RecoveryObligationExists();
        /// <summary>The root references of the active (committed) document, or none when it has no store
        /// records. Read from disk by the host.</summary>
        IReadOnlyList<FineRecordReference> ActiveRoots();
        /// <summary>Step 9: stage, replace, validated readback (ending with the disk closure check through
        /// <paramref name="disk"/>) and retirement. Throws on any failure, without retiring.</summary>
        void CommitAndReadBack(DiskRecordResolver disk);
    }

    /// <summary>Steps 2 and 4 to 10 of the root publication sequence (revision 3, 3.1). Step 1, the
    /// in-memory verification, is done by the caller before it constructs this.</summary>
    internal sealed class FineStorePublication
    {
        private readonly string savePath;
        private readonly string saveDirectory;
        private readonly string storeDirectory;
        private readonly ISpatialMigrationFileSystem files;
        private readonly FineStoreLimits limits;

        internal FineStorePublication(string savePath, ISpatialMigrationFileSystem files, FineStoreLimits limits)
        {
            this.savePath = savePath ?? throw new ArgumentNullException(nameof(savePath));
            this.files = files ?? throw new ArgumentNullException(nameof(files));
            this.limits = limits ?? throw new ArgumentNullException(nameof(limits));
            saveDirectory = Path.GetDirectoryName(savePath);
            storeDirectory = FineStorePaths.StoreDirectory(savePath);
        }

        internal DiskRecordResolver Disk => DiskRecordResolver.For(savePath, files, limits);

        internal FineStorePublicationResult Publish(long sequence, IReadOnlyList<FineRecordReference> candidateRoots,
            CandidateRecordResolver candidate, IFineStorePublicationHost host)
        {
            if (sequence < 0 || candidateRoots == null || candidate == null || host == null)
                throw new ArgumentException("A store publication needs its sequence, candidate and host.");
            // Candidate closure in memory first: its bounds are checked before anything is touched.
            FineRecordClosure candidateClosure = FineRecordClosure.Compute(candidateRoots, candidate, limits);
            IFineStoreFileSystem store = ProbeDurability();
            var diagnostics = new List<string>();
            using (host.EnterCoordinationBoundary())
            {
                if (!host.CandidatePredecessorIsCommittedHead())
                    return new FineStorePublicationResult(FineStorePublicationOutcome.StaleHead, diagnostics, 0, 0);
                if (host.RecoveryObligationExists())
                    return new FineStorePublicationResult(FineStorePublicationOutcome.RecoveryPending, diagnostics, 0, 0);
                FineRecordClosure active = FineRecordClosure.Compute(host.ActiveRoots() ?? Array.Empty<FineRecordReference>(),
                    Disk, limits);
                bool storeExists = store.DirectoryExists(storeDirectory);
                if (storeExists) RequireContained(storeDirectory);
                int deleted = storeExists ? Sweep(active.Names()) : 0;

                // Step 6: capacity, before any write.
                List<string> listing = storeExists ? List() : new List<string>();
                var present = new HashSet<string>(StringComparer.Ordinal);
                int quarantined = 0;
                foreach (string path in listing)
                {
                    string name = Path.GetFileName(path);
                    if (FineStorePaths.IsDigestName(name)) present.Add(name);
                    else if (FineStorePaths.IsQuarantineName(name)) quarantined++;
                }
                int added = 0;
                foreach (FineStoredRecord record in candidateClosure.Records)
                    if (!present.Contains(record.Reference.Name)) added++;
                if (listing.Count + added > limits.StoreFiles || quarantined > limits.QuarantineFiles)
                    throw new FineStoreException(FineStoreReason.Capacity);

                // Step 7: write new records.
                if (!storeExists) store.CreateDirectoryContained(saveDirectory, storeDirectory);
                RequireContained(storeDirectory);
                HashSet<string> referencedBySelectable = active.Names();
                int written = 0, index = 0;
                foreach (FineStoredRecord record in candidateClosure.Records)
                {
                    if (present.Contains(record.Reference.Name) && referencedBySelectable.Contains(record.Reference.Name)) continue;
                    written += WriteRecord(sequence, index++, record, referencedBySelectable, ref quarantined, diagnostics) ? 1 : 0;
                }

                // Step 8: re-read and hash every record of the candidate closure from disk.
                DiskRecordResolver disk = Disk;
                foreach (FineStoredRecord record in candidateClosure.Records) disk.Read(record.Reference);

                // Step 9: H1 commit and validated readback, resolving every record from disk.
                host.CommitAndReadBack(disk);

                // Step 10: GC. A failure records a diagnostic and never undoes the commit.
                try
                {
                    FineRecordClosure committed = FineRecordClosure.Compute(host.ActiveRoots() ?? Array.Empty<FineRecordReference>(),
                        disk, limits);
                    if (host.RecoveryObligationExists()) diagnostics.Add(FineStoreReason.GcFailedDiagnostic);
                    else deleted += Sweep(committed.Names());
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                { diagnostics.Add(FineStoreReason.GcFailedDiagnostic); }
                return new FineStorePublicationResult(FineStorePublicationOutcome.Published, diagnostics, written, deleted);
            }
        }

        // Revision 2, 7.7 and revision 3, 3.1 step 2: refuse before writing anything when the injected file
        // system cannot provide the H1 durability model.
        private IFineStoreFileSystem ProbeDurability()
        {
            if (!(files is IFineStoreFileSystem store)) throw new FineStoreException(FineStoreReason.DurabilityUnavailable);
            try { store.FlushDirectory(saveDirectory); }
            catch (Exception exception) when (exception is IOException || exception is PlatformNotSupportedException ||
                exception is UnauthorizedAccessException || exception is NotSupportedException)
            { throw new FineStoreException(FineStoreReason.DurabilityUnavailable); }
            return store;
        }

        private void RequireContained(string path)
        {
            if (!files.IsPathContainedWithoutRedirection(saveDirectory, path))
                throw new FineStoreException(FineStoreReason.DurabilityUnavailable);
        }

        private List<string> List()
        {
            try { return new List<string>(files.EnumerateFiles(storeDirectory, "*", limits.StoreFiles)); }
            catch (IOException) { throw new FineStoreException(FineStoreReason.Capacity); }
        }

        // The pre-write sweep (revision 3, 3.1 step 5) and GC (revision 2, 7.3) share one rule: delete only
        // exact temporary names and digest names outside the closure; never a
        // quarantined file, the lock, any other name, a subdirectory or a path reached through a reparse point.
        // Nothing is deleted if the listing exceeds its cap.
        private int Sweep(HashSet<string> keep)
        {
            List<string> listing = List();
            var doomed = new List<string>();
            foreach (string path in listing)
            {
                string name = Path.GetFileName(path);
                bool candidate = FineStorePaths.IsTemporaryName(name) || FineStorePaths.IsDigestName(name) && !keep.Contains(name);
                if (!candidate) continue;
                if (!files.IsPathContainedWithoutRedirection(storeDirectory, path)) continue;
                doomed.Add(path);
            }
            foreach (string path in doomed) files.DeleteFile(path);
            return doomed.Count;
        }

        // Revision 2, 7.4: temporary write, no-clobber move, and the existing-name rule.
        private bool WriteRecord(long sequence, int index, FineStoredRecord record, HashSet<string> referencedBySelectable,
            ref int quarantined, List<string> diagnostics)
        {
            string target = FineStorePaths.Record(storeDirectory, record.Reference);
            string temporary = FineStorePaths.Temporary(storeDirectory, sequence, index);
            files.WriteAllBytesDurable(temporary, record.Bytes);
            if (!files.Exists(target))
            {
                files.MoveSameDirectoryAtomic(temporary, target);
                return true;
            }
            byte[] existing = files.ReadAllBytes(target);
            if (FineCodec.DigestEquals(FineCodec.Sha256(existing), record.Reference.Digest))
            {
                files.DeleteFile(temporary);
                return false;
            }
            if (referencedBySelectable.Contains(record.Reference.Name))
                throw new FineStoreException(FineStoreReason.RecordInvalid);
            if (quarantined >= limits.QuarantineFiles) throw new FineStoreException(FineStoreReason.Capacity);
            string quarantine = NextQuarantine(record.Reference.Name);
            files.MoveSameDirectoryAtomic(target, quarantine);
            quarantined++;
            diagnostics.Add(FineStoreReason.QuarantinedDiagnostic);
            files.MoveSameDirectoryAtomic(temporary, target);
            return true;
        }

        private string NextQuarantine(string digestName)
        {
            for (int n = 0; n < limits.StoreFiles; n++)
            {
                string path = FineStorePaths.Quarantine(storeDirectory, digestName, n);
                if (!files.Exists(path)) return path;
            }
            throw new FineStoreException(FineStoreReason.Capacity);
        }
    }
}
