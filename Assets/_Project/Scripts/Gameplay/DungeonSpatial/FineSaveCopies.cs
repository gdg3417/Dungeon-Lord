using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>An older copy of a native save: its document, the receipt that belongs to it, and where its records are.
    /// It counts only after the full opening check (<see cref="DetachedCanonicalWriteAuthority.OpensFineCopy"/>).</summary>
    internal sealed class FineSaveCopy
    {
        internal enum Source { Previous, OpenedBackup }
        internal Source Kind { get; set; }
        internal byte[] Document { get; set; }
        internal FineAcceptedInputReceipt Receipt { get; set; }
        /// <summary>The folder with the records of this copy.</summary>
        internal string RecordDirectory { get; set; }
        /// <summary>The records it uses. Known after the check.</summary>
        internal IReadOnlyCollection<string> Records { get; set; }
    }

    // The older copies of a native save (timed-save design, 9.1), and the reset of a creation that never finished.
    internal static partial class ExactCompleteSaveAtomicPersistence
    {
        /// <summary>The copy on disk, or null when it is missing or incomplete. The save before the newest one shares the
        /// records of the newest. The backup has its own.</summary>
        internal static FineSaveCopy ReadFineCopy(string activePath, IFineStoreFileSystem files, FineSaveCopy.Source kind)
        {
            try
            {
                var paths = new FinePaths(activePath, files);
                string backup = FineStorePaths.OpenedBackup(activePath);
                string directory = kind == FineSaveCopy.Source.Previous ? FineStorePaths.StoreDirectory(activePath) : backup;
                paths.RequireContained(files, directory);
                if (kind == FineSaveCopy.Source.OpenedBackup && !files.DirectoryExists(backup)) return null;
                var pair = kind == FineSaveCopy.Source.Previous ? Pair(files, paths.Previous, paths.PreviousReceipt) : BackupPair(files, backup);
                return pair.Receipt == null ? null :
                    new FineSaveCopy { Kind = kind, Document = pair.Document, Receipt = pair.Receipt, RecordDirectory = directory };
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { return null; }
        }

        // A document and the receipt that names it. Anything else is no copy.
        private static (byte[] Document, FineAcceptedInputReceipt Receipt) Pair(IFineStoreFileSystem files, string document, string receipt)
        {
            if (!files.Exists(document) || !files.Exists(receipt)) return default;
            byte[] bytes = files.ReadAllBytes(document);
            FineAcceptedInputReceipt read;
            try { read = FineAcceptedInputReceipt.Read(files.ReadAllBytes(receipt)); }
            catch (Exception error) when (error is InvalidDataException || error is EndOfStreamException || error is ArgumentException ||
                error is FormatException) { return default; }
            return read.Candidate == SpatialContractSha256.Compute(bytes) ? (bytes, read) : default;
        }

        // The backup changes in this order: document, then receipt. A crash between the two leaves the new receipt under its
        // other name, so at every moment one pair is complete.
        private static (byte[] Document, FineAcceptedInputReceipt Receipt) BackupPair(IFineStoreFileSystem files, string backup)
        {
            string At(string name) => Path.Combine(backup, name);
            var pair = Pair(files, At(FineStorePaths.BackupDocument), At(FineStorePaths.BackupReceipt));
            if (pair.Receipt == null) pair = Pair(files, At(FineStorePaths.BackupDocument), At(FineStorePaths.NextBackupReceipt));
            return pair.Receipt != null ? pair : Pair(files, At(FineStorePaths.NextBackupDocument), At(FineStorePaths.NextBackupReceipt));
        }

        /// <summary>Copies the open save completely: document, receipt and all its records. The backup before it stays whole
        /// until this one is. The caller has just opened the save, and nothing plays yet.</summary>
        internal static void KeepOpenedBackup(string activePath, IFineStoreFileSystem files, FineStoreSession held, byte[] document,
            FineAcceptedInputReceipt receipt, IReadOnlyCollection<string> records, int maximumFiles)
        {
            if (held?.Holds(activePath) != true || held.DungeonRunning) throw new FineStoreException(FineStoreReason.InUse);
            if (receipt.Candidate != SpatialContractSha256.Compute(document)) throw new IOException(FineLiveReason.ForeignDocument);
            var paths = new FinePaths(activePath, files);
            string store = FineStorePaths.StoreDirectory(activePath), backup = FineStorePaths.OpenedBackup(activePath);
            string At(string name) => Path.Combine(backup, name);
            paths.RequireContained(files, store, backup);
            files.CreateDirectoryContained(paths.Directory, backup);
            var present = new HashSet<string>(files.EnumerateFiles(backup, "*", int.MaxValue).Select(Path.GetFileName), StringComparer.Ordinal);
            // A file of someone else: this folder is not only ours, so nothing in it changes.
            if (present.Any(name => !FineStorePaths.IsBackupName(name)) || records.Count > maximumFiles) throw new IOException(FineStoreReason.Capacity);

            // Records are named by their content, so writing the new ones never harms the backup that is there.
            foreach (string name in records)
            {
                byte[] bytes = files.ReadAllBytes(Path.Combine(store, name));
                if (SpatialContractSha256.Compute(bytes) != name) throw new IOException(FineStoreReason.RecordInvalid);
                if (present.Contains(name))
                {
                    if (SameOnDisk(files, At(name), bytes)) continue;
                    files.DeleteFile(At(name));
                }
                files.WriteAllBytesDurable(At(name), bytes);
            }

            string current = At(FineStorePaths.BackupDocument), currentReceipt = At(FineStorePaths.BackupReceipt);
            string next = At(FineStorePaths.NextBackupDocument), nextReceipt = At(FineStorePaths.NextBackupReceipt);
            // First finish what a crash interrupted, so that the pair with the usual names is the whole one.
            if (Pair(files, current, nextReceipt).Receipt != null) Put(files, nextReceipt, currentReceipt);
            else if (Pair(files, current, currentReceipt).Receipt == null && Pair(files, next, nextReceipt).Receipt != null) Swap();
            foreach (string leftover in new[] { next, nextReceipt }) if (files.Exists(leftover)) files.DeleteFile(leftover);
            byte[] encoded = receipt.Encode();
            if (!SameOnDisk(files, current, document) || !SameOnDisk(files, currentReceipt, encoded))
            {
                files.WriteAllBytesDurable(next, document);
                files.WriteAllBytesDurable(nextReceipt, encoded);
                Swap();
            }
            var used = new HashSet<string>(records, StringComparer.Ordinal);
            foreach (string name in present.Where(name => FineStorePaths.IsDigestName(name) && !used.Contains(name))) files.DeleteFile(At(name));

            void Swap() { Put(files, next, current); Put(files, nextReceipt, currentReceipt); }
        }

        private static void Put(IFineStoreFileSystem files, string staged, string target)
        {
            if (files.Exists(target)) files.ReplaceSameDirectoryAtomic(staged, target);
            else files.MoveSameDirectoryAtomic(staged, target);
        }

        private static bool SameOnDisk(IFineStoreFileSystem files, string path, byte[] bytes)
        {
            try { return files.Exists(path) && Same(files.ReadAllBytes(path), bytes); }
            catch (Exception error) when (Unreadable(error)) { return false; }
        }

        // The file itself is damaged. When Windows refuses it, it can be fine, so that ends the operation instead.
        private static bool Unreadable(Exception error) => error is IOException && !WindowsSpatialMigrationFileSystem.IsRefusal(error);

        /// <summary>Puts a checked copy in the place of a save that does not open. First every file of the refused save is
        /// copied to a folder of its own. The copy itself stays, so a crash at any point leaves the same choice again.</summary>
        internal static void RestoreFineCopy(string activePath, IFineStoreFileSystem files, FineStoreSession held, FineSaveCopy copy,
            int maximumEvidence)
        {
            if (held?.Holds(activePath) != true) throw new FineStoreException(FineStoreReason.InUse);
            if (held.DungeonRunning) throw new FineStoreException(FineStoreReason.DungeonRunning);
            if (copy?.Records == null) throw new ArgumentException(FineStoreReason.RecordInvalid);
            var paths = new FinePaths(activePath, files);
            string store = FineStorePaths.StoreDirectory(activePath);
            paths.RequireContained(files, store);
            if (files.Exists(FineStorePaths.Tombstone(activePath))) throw new FineStoreException(FineStoreReason.DeletionPending);
            var evidence = DiscoverOwnedEvidence(paths.Active, files, maximumEvidence);
            KeepRefused(paths, files, store, evidence);

            if (copy.RecordDirectory != store)
            {
                int index = 0;
                foreach (string name in copy.Records)
                {
                    string target = Path.Combine(store, name);
                    byte[] bytes = files.ReadAllBytes(Path.Combine(copy.RecordDirectory, name));
                    if (SpatialContractSha256.Compute(bytes) != name) throw new IOException(FineStoreReason.RecordInvalid);
                    if (SameOnDisk(files, target, bytes)) continue;
                    string temporary = FineStorePaths.Temporary(store, copy.Receipt.Sequence, index++);
                    if (files.Exists(temporary)) files.DeleteFile(temporary);
                    files.WriteAllBytesDurable(temporary, bytes);
                    Put(files, temporary, target);
                }
            }

            // Without a receipt no document opens, so from here until the last step the save is refused as before.
            foreach (string path in new[] { paths.Pending, paths.Preparation, paths.Current }.Concat(evidence))
                if (files.Exists(path)) files.DeleteFile(path);
            string staged = paths.Active + ".canonical-write-" + copy.Receipt.Candidate.Substring(0, 16) + "-" +
                copy.Receipt.Candidate.Substring(0, 16) + ".candidate";
            files.WriteAllBytesDurable(staged, copy.Document);
            if (!Same(files.ReadAllBytes(staged), copy.Document)) throw new IOException();
            Put(files, staged, paths.Active);
            files.WriteAllBytesDurable(paths.Current, copy.Receipt.Encode());
            files.FlushDirectory(paths.Directory);
        }

        private static void KeepRefused(FinePaths paths, IFineStoreFileSystem files, string store, IEnumerable<string> evidence)
        {
            int number = 1;
            while (files.DirectoryExists(FineStorePaths.Refused(paths.Active, number)) || files.Exists(FineStorePaths.Refused(paths.Active, number))) number++;
            string kept = FineStorePaths.Refused(paths.Active, number);
            paths.RequireContained(files, kept);
            files.CreateDirectoryContained(paths.Directory, kept);
            var members = new[] { paths.Active, paths.Current, paths.Pending, paths.Preparation, paths.Previous, paths.PreviousReceipt }
                .Concat(evidence).Concat(files.EnumerateFiles(store, "*", int.MaxValue)
                    .Where(path => Path.GetFileName(path) != FineStorePaths.LockName));
            foreach (string path in members)
            {
                if (!files.Exists(path)) continue;
                byte[] bytes;
                try { bytes = files.ReadAllBytes(path); }
                catch (Exception error) when (Unreadable(error)) { continue; } // The disk gives nothing back that could be kept.
                files.WriteAllBytesDurable(Path.Combine(kept, Path.GetFileName(path)), bytes);
            }
        }

        // The save that a receipt names, also when the game ended in the middle of its last step. The document of a new save can
        // still have the name of its creation.
        private static (string Document, bool Pending) SelectedOfOtherRules(FinePaths paths, IFineStoreFileSystem files,
            DetachedCurrentTargetValidationContext context, int maximumEvidence)
        {
            FineAcceptedInputReceipt Receipt(string path) => files.Exists(path) ? FineAcceptedInputReceipt.Read(files.ReadAllBytes(path), anyRules: true) : null;
            if (files.Exists(FineStorePaths.Tombstone(paths.Active))) return default;
            var current = Receipt(paths.Current); var pending = Receipt(paths.Pending);
            if (DiscoverOwnedEvidence(paths.Active, files, maximumEvidence).Any(path => !paths.OwnsEvidence(path, current) && !paths.OwnsEvidence(path, pending)))
                return default;
            string document = files.Exists(paths.Active) ? paths.Active :
                current == null && pending?.Sequence == 1 ? paths.CreationCandidate(pending.Candidate) : null;
            if (document == null || !files.Exists(document)) return default;
            byte[] bytes = files.ReadAllBytes(document);
            string identity = SpatialContractSha256.Compute(bytes);
            var selected = current?.Candidate == identity ? current : pending?.Candidate == identity ? pending : null;
            return selected != null && FineNativeBootstrap.IsWholeUnderOtherRules(bytes, selected, context) ? (document, ReferenceEquals(selected, pending)) : default;
        }

        /// <summary>Whether there is a whole save here that other rules wrote. `context` is bound to its records. Read-only.</summary>
        internal static bool IsSaveOfOtherRules(string activePath, IFineStoreFileSystem files, DetachedCurrentTargetValidationContext context, int maximumEvidence)
        {
            try { return SelectedOfOtherRules(new FinePaths(activePath, files), files, context, maximumEvidence).Document != null; }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is InvalidDataException ||
                error is ArgumentException || error is FormatException) { return false; }
        }

        /// <summary>Makes room for a new dungeon, as the player confirmed, and keeps the whole save of other rules. First every
        /// file is copied to a folder of its own and read back, the document last. Only then the files here are deleted, in the
        /// order of a normal deletion. When the game ends on the way, the save is either still whole here, or whole in that folder.</summary>
        internal static void SetOtherRulesAside(string activePath, IFineStoreFileSystem files, FineStoreSession held,
            DetachedCurrentTargetValidationContext context, int maximumStoreFiles, int maximumEvidence)
        {
            if (held?.Holds(activePath) != true) throw new FineStoreException(FineStoreReason.InUse);
            if (held.DungeonRunning) throw new FineStoreException(FineStoreReason.DungeonRunning);
            var paths = new FinePaths(activePath, files);
            var (document, pending) = SelectedOfOtherRules(paths, files, context, maximumEvidence);
            if (document == null) throw new IOException(DetachedCanonicalWriteAuthority.RecoveryRequiredReason);
            string store = FineStorePaths.StoreDirectory(activePath), backup = FineStorePaths.OpenedBackup(activePath);
            paths.RequireContained(files, store, backup);
            string[] In(string folder) => !files.DirectoryExists(folder) ? Array.Empty<string>() : files.EnumerateFiles(folder, "*", int.MaxValue)
                .Where(path => Path.GetFileName(path) != FineStorePaths.LockName).ToArray();
            string[] records = In(store), copies = In(backup);
            // A file of someone else would stop the deletion halfway, so then nothing starts.
            if (records.Select(Path.GetFileName).Any(name => !FineStorePaths.IsDigestName(name) && !FineStorePaths.IsTemporaryName(name)) ||
                copies.Select(Path.GetFileName).Any(name => !FineStorePaths.IsBackupName(name)) || records.Length >= maximumStoreFiles)
                throw new IOException(FineStoreReason.Capacity);

            int number = 1;
            while (files.DirectoryExists(FineStorePaths.OtherRules(activePath, number)) || files.Exists(FineStorePaths.OtherRules(activePath, number))) number++;
            string kept = FineStorePaths.OtherRules(activePath, number), prefix = Path.GetFileName(activePath) + ".";
            paths.RequireContained(files, kept);
            files.CreateDirectoryContained(paths.Directory, kept);
            void Keep(string folder, IEnumerable<string> members)
            {
                foreach (string path in members)
                {
                    byte[] bytes = files.ReadAllBytes(path);
                    string copy = Path.Combine(folder, Path.GetFileName(path));
                    files.WriteAllBytesDurable(copy, bytes);
                    if (!Same(files.ReadAllBytes(copy), bytes)) throw new IOException(FineStoreReason.RecordInvalid);
                }
                files.FlushDirectory(folder);
            }
            foreach (var (name, members) in new[] { (FineStorePaths.OtherRulesRecords, records), (FineStorePaths.OtherRulesBackup, copies) })
            {
                string target = Path.Combine(kept, name);
                files.CreateDirectoryContained(kept, target);
                Keep(target, members);
            }
            Keep(kept, files.EnumerateFiles(paths.Directory, prefix + "*", int.MaxValue).Where(path => path != document &&
                Path.GetFileName(path).StartsWith(prefix, StringComparison.Ordinal)));
            Keep(kept, new[] { document });
            files.FlushDirectory(paths.Directory);

            // Finishes the last step of the old save first. After each of these lines it is still whole.
            if (document != paths.Active) files.MoveSameDirectoryAtomic(document, paths.Active);
            foreach (string path in DiscoverOwnedEvidence(paths.Active, files, maximumEvidence)) files.DeleteFile(path);
            if (pending) Put(files, paths.Pending, paths.Current);
            else if (files.Exists(paths.Pending)) files.DeleteFile(paths.Pending);
            if (files.Exists(paths.Preparation)) files.DeleteFile(paths.Preparation);
            files.FlushDirectory(paths.Directory);
            DeleteFineFolderSet(activePath, files, held, maximumStoreFiles, maximumEvidence, false);
        }

        /// <summary>A new save that never became one: its first document was staged, and the game ended before any receipt
        /// named it. There is no save, no record and no older copy, so nothing can be lost.</summary>
        internal static bool IsUnfinishedFineCreation(string activePath, ISpatialMigrationFileSystem files, int maximumEvidence)
        {
            try
            {
                var paths = new FinePaths(activePath, files);
                if (files.Exists(paths.Active) || files.Exists(paths.Current) || files.Exists(paths.Pending) ||
                    files.Exists(FineStorePaths.Tombstone(paths.Active)) || FineStoreEvidence.Present(paths.Active, files) ||
                    SpatialMigrationRecoveryEvidenceProbe.HasRecoveryRelevantEvidence(paths.Active, files, maximumEvidence)) return false;
                var evidence = DiscoverOwnedEvidence(paths.Active, files, maximumEvidence);
                string creation = paths.Active + ".canonical-write-" + new string('0', 16) + "-";
                return evidence.Count != 0 && evidence.All(path => path.StartsWith(creation, StringComparison.Ordinal) &&
                    path.EndsWith(".candidate", StringComparison.Ordinal));
            }
            catch { return false; }
        }

        internal static void DiscardUnfinishedFineCreation(string activePath, ISpatialMigrationFileSystem files, FineStoreSession held,
            int maximumEvidence)
        {
            if (held?.Holds(activePath) != true || !IsUnfinishedFineCreation(activePath, files, maximumEvidence))
                throw new IOException(DetachedCanonicalWriteAuthority.RecoveryRequiredReason);
            var paths = new FinePaths(activePath, files);
            if (files.Exists(paths.Preparation)) files.DeleteFile(paths.Preparation); // Written after the document, and never complete.
            foreach (string path in DiscoverOwnedEvidence(paths.Active, files, maximumEvidence)) files.DeleteFile(path);
            files.FlushDirectory(paths.Directory);
        }
    }
}
