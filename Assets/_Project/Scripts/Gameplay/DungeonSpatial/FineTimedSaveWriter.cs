using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Stable reasons of the running dungeon and its saves. Developer diagnostics; the player sees localized keys.
    internal static class FineLiveReason
    {
        internal const string ReloadDiffers = "save.timed.reload_differs";
        internal const string WouldNotOpen = "save.timed.would_not_open";
        internal const string RecordNotReplaced = "save.timed.record_not_replaced";
        internal const string LeftoverEvidence = "save.timed.leftover_evidence";
        internal const string ForeignDocument = "save.timed.foreign_document";
        internal const string Cancelled = "save.timed.cancelled";
        internal const string Stopped = "save.timed.dungeon_stopped";
    }

    // Done: the new save is on disk. Failed: the old save is proved to be on disk. Unknown: neither is proved.
    internal enum TimedSaveOutcome { Done, Failed, Unknown }

    internal static partial class ExactCompleteSaveAtomicPersistence
    {
        internal static FineAcceptedInputReceipt ReadCurrentFineReceipt(string activePath, ISpatialMigrationFileSystem files)
        {
            try
            {
                var paths = new FinePaths(activePath, files);
                return files.Exists(paths.Current) ? FineAcceptedInputReceipt.Read(files.ReadAllBytes(paths.Current)) : null;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { return null; }
        }

        /// <summary>Writes proved saves of one open native save, in the order of the timed-save design, 3.2. One
        /// thread uses an instance. The drive, the folder and the paths are checked once, when it is created.</summary>
        internal sealed class TimedSaveWriter
        {
            private readonly FinePaths paths;
            private readonly string store;
            private readonly IFineStoreFileSystem files;
            private readonly FineStoreSession held;
            private readonly FineStoreLimits storeLimits;
            private readonly SpatialSerializedInputLimits limits;
            // The save last proved to be on disk, and the one whose result is not settled yet.
            private (FineAcceptedInputReceipt Receipt, FineSavePublicationBinding Binding) head;
            private (FineAcceptedInputReceipt Receipt, FineSavePublicationBinding Binding) attempt;
            private bool unsettled;
            internal FineAcceptedInputReceipt Head => head.Receipt;
            internal string Diagnostic { get; private set; }

            internal TimedSaveWriter(string activePath, IFineStoreFileSystem files, FineStoreSession held, FineStoreLimits storeLimits,
                SpatialSerializedInputLimits limits, FineAcceptedInputReceipt receipt, FineSavePublicationBinding binding)
            {
                if (files == null || held?.Holds(activePath) != true || storeLimits == null || receipt == null || binding == null)
                    throw new ArgumentException(FineStoreReason.InUse);
                paths = new FinePaths(activePath, files);
                store = FineStorePaths.StoreDirectory(activePath);
                paths.RequireContained(files, store);
                files.FlushDirectory(paths.Directory);
                this.files = files; this.held = held; this.storeLimits = storeLimits; this.limits = limits;
                head = (receipt, binding);
            }

            internal TimedSaveOutcome Write(FineNativeBootstrap.SavedDungeon save)
            {
                Diagnostic = null;
                if (!held.Holds(paths.Active)) { Diagnostic = FineStoreReason.InUse; return TimedSaveOutcome.Failed; }
                bool documentAtRisk = false;
                try
                {
                    // A leftover receipt or staged document of an earlier attempt is settled first.
                    if (unsettled || files.Exists(paths.Pending) || files.Exists(paths.Preparation))
                    {
                        // The owner settles an unknown result itself, so here the old save is still the head. While any of
                        // its evidence cannot be removed, another attempt could leave a document no receipt explains.
                        if (Settle() == TimedSaveOutcome.Unknown) { Diagnostic = FineLiveReason.ForeignDocument; return TimedSaveOutcome.Unknown; }
                        if (unsettled) { Diagnostic = FineLiveReason.LeftoverEvidence; return TimedSaveOutcome.Failed; }
                    }
                    if (save.Receipt.PreviousReceipt != SpatialContractSha256.Compute(head.Receipt.Encode()))
                    { Diagnostic = FineLiveReason.ForeignDocument; return TimedSaveOutcome.Failed; }
                    if (SpatialContractSha256.Compute(files.ReadAllBytes(paths.Active)) != head.Receipt.Candidate)
                    { Diagnostic = FineLiveReason.ForeignDocument; return TimedSaveOutcome.Unknown; }

                    WriteRecords(save);

                    byte[] receipt = save.Receipt.Encode();
                    attempt = (save.Receipt, save.Validated.FinePublication);
                    unsettled = true;
                    files.WriteAllBytesDurable(paths.Preparation, receipt);
                    files.MoveSameDirectoryAtomic(paths.Preparation, paths.Pending);
                    string staged = paths.Active + ".canonical-write-" + save.Receipt.Predecessor.Substring(0, 16) + "-" +
                        save.Receipt.Candidate.Substring(0, 16) + ".candidate";
                    files.WriteAllBytesDurable(staged, save.Document);
                    if (!Same(files.ReadAllBytes(staged), save.Document)) throw new IOException();
                    documentAtRisk = true;
                    files.ReplaceSameDirectoryAtomic(staged, paths.Active); // The commit point.
                    files.ReplaceSameDirectoryAtomic(paths.Pending, paths.Current);
                    head = attempt;
                    unsettled = false;
                    DeleteUnused(save);
                    return TimedSaveOutcome.Done;
                }
                catch (Exception error)
                {
                    Diagnostic = error.GetType().Name + ": " + error.Message;
                    if (!unsettled) return TimedSaveOutcome.Failed;
                    var result = Settle();
                    if (result == TimedSaveOutcome.Done) DeleteUnused(save);
                    // Until the replacement was tried, the old document was never at risk.
                    return result == TimedSaveOutcome.Unknown && !documentAtRisk ? TimedSaveOutcome.Failed : result;
                }
            }

            /// <summary>Decides an unsettled attempt from the document on disk, and finishes or removes its evidence.
            /// Done: the attempt is on disk and is now the head. Failed: the old head is.</summary>
            internal TimedSaveOutcome Settle()
            {
                try
                {
                    string active = SpatialContractSha256.Compute(files.ReadAllBytes(paths.Active));
                    bool landed = attempt.Receipt != null && active == attempt.Receipt.Candidate;
                    if (!landed && active != head.Receipt.Candidate) return TimedSaveOutcome.Unknown;
                    if (landed) head = attempt;
                    attempt = default;
                    try
                    {
                        // H1's own recovery retires the evidence. If it cannot now, the next save settles it.
                        unsettled = RecoverFine(paths, files, limits,
                            bytes => SpatialContractSha256.Compute(bytes) == head.Receipt.Candidate ? head.Binding : null,
                            out _, out _) != FineOpenState.Confirmed;
                    }
                    catch (Exception) { unsettled = true; }
                    return landed ? TimedSaveOutcome.Done : TimedSaveOutcome.Failed;
                }
                catch (Exception) { return TimedSaveOutcome.Unknown; } // Unreadable: neither result is proved.
            }

            // Steps 2 and 3: every record this save uses is on disk with exactly these bytes. A file with other bytes
            // is damaged, whichever save it belongs to, and is replaced: the correct bytes are in memory.
            private void WriteRecords(FineNativeBootstrap.SavedDungeon save)
            {
                var present = new HashSet<string>(StringComparer.Ordinal);
                var listing = files.EnumerateFiles(store, "*", storeLimits.StoreFiles);
                foreach (string path in listing) present.Add(Path.GetFileName(path));
                if (listing.Count + save.Records.Count(record => !present.Contains(record.Reference.Name)) > storeLimits.StoreFiles)
                    throw new IOException(FineStoreReason.Capacity);
                int index = 0;
                foreach (var record in save.Records)
                {
                    string target = FineStorePaths.Record(store, record.Reference);
                    bool exists = present.Contains(record.Reference.Name);
                    if (exists && Same(files.ReadAllBytes(target), record.Bytes)) continue;
                    string temporary = FineStorePaths.Temporary(store, save.Receipt.Sequence, index++);
                    if (present.Contains(Path.GetFileName(temporary))) files.DeleteFile(temporary);
                    files.WriteAllBytesDurable(temporary, record.Bytes);
                    if (exists) files.ReplaceSameDirectoryAtomic(temporary, target);
                    else files.MoveSameDirectoryAtomic(temporary, target);
                    if (!Same(files.ReadAllBytes(target), record.Bytes)) throw new IOException(FineLiveReason.RecordNotReplaced);
                }
            }

            // Step 7. Failing to delete an unused file never undoes a finished save; a later save tries again.
            private void DeleteUnused(FineNativeBootstrap.SavedDungeon save)
            {
                try
                {
                    var used = new HashSet<string>(save.Records.Select(record => record.Reference.Name), StringComparer.Ordinal);
                    foreach (string path in files.EnumerateFiles(store, "*", storeLimits.StoreFiles))
                    {
                        string name = Path.GetFileName(path);
                        if ((FineStorePaths.IsTemporaryName(name) || FineStorePaths.IsDigestName(name) && !used.Contains(name)) &&
                            files.IsPathContainedWithoutRedirection(store, path)) files.DeleteFile(path);
                    }
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { Diagnostic = error.Message; }
            }
        }
    }
}
