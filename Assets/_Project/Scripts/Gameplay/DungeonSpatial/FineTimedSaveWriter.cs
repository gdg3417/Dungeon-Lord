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
            // The save last proved to be on disk, and the one whose result is not settled yet, with the records each uses.
            private (FineAcceptedInputReceipt Receipt, FineSavePublicationBinding Binding, IReadOnlyCollection<string> Records) head;
            private (FineAcceptedInputReceipt Receipt, FineSavePublicationBinding Binding, IReadOnlyCollection<string> Records) attempt;
            // The save on disk as `.previous`. Its records are needed as long as it can be opened.
            private (FineAcceptedInputReceipt Receipt, IReadOnlyCollection<string> Records) previous;
            private bool unsettled;
            internal FineAcceptedInputReceipt Head => head.Receipt;
            internal string Diagnostic { get; private set; }

            internal TimedSaveWriter(string activePath, IFineStoreFileSystem files, FineStoreSession held, FineStoreLimits storeLimits,
                SpatialSerializedInputLimits limits, FineAcceptedInputReceipt receipt, FineSavePublicationBinding binding,
                IReadOnlyCollection<string> records)
            {
                if (files == null || held?.Holds(activePath) != true || storeLimits == null || receipt == null || binding == null || records == null)
                    throw new ArgumentException(FineStoreReason.InUse);
                paths = new FinePaths(activePath, files);
                store = FineStorePaths.StoreDirectory(activePath);
                paths.RequireContained(files, store);
                files.FlushDirectory(paths.Directory);
                this.files = files; this.held = held; this.storeLimits = storeLimits; this.limits = limits;
                head = (receipt, binding, records);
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
                    byte[] active = files.ReadAllBytes(paths.Active);
                    if (SpatialContractSha256.Compute(active) != head.Receipt.Candidate)
                    { Diagnostic = FineLiveReason.ForeignDocument; return TimedSaveOutcome.Unknown; }

                    KeepPrevious(active);
                    WriteRecords(save);

                    byte[] receipt = save.Receipt.Encode();
                    attempt = (save.Receipt, save.Validated.FinePublication, Names(save));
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
                    attempt = default; // Settled. Finding this save on disk later proves nothing about a newer one.
                    unsettled = false;
                    DeleteUnused(Needed());
                    return TimedSaveOutcome.Done;
                }
                catch (Exception error)
                {
                    Diagnostic = error.GetType().Name + ": " + error.Message;
                    if (!unsettled) return TimedSaveOutcome.Failed;
                    var result = Settle();
                    if (result == TimedSaveOutcome.Done) DeleteUnused(Needed());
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

            // The save that this one replaces stays complete on disk, before anything replaces it. From here on it is the
            // previous save, so no cleanup needs to know an older one, also not the first cleanup after a restart.
            // The newest state matters more: when this copy cannot be written, the save itself still goes on, and the
            // copy from the last start stays.
            private void KeepPrevious(byte[] document)
            {
                if (previous.Receipt != null && ReferenceEquals(previous.Receipt, head.Receipt)) return; // A save that failed before kept it.
                previous = default;
                try
                {
                    if (files.Exists(paths.PreviousReceipt)) files.DeleteFile(paths.PreviousReceipt);
                    if (files.Exists(paths.Previous)) files.DeleteFile(paths.Previous);
                    files.WriteAllBytesDurable(paths.Previous, document);
                    files.WriteAllBytesDurable(paths.PreviousReceipt, head.Receipt.Encode());
                    previous = (head.Receipt, head.Records);
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                { Diagnostic = "No copy of the previous save: " + error.Message; }
            }

            private IEnumerable<string> Needed() => head.Records.Concat(previous.Records ?? Array.Empty<string>());

            private static string[] Names(FineNativeBootstrap.SavedDungeon save) => save.Records.Select(record => record.Reference.Name).ToArray();

            // Steps 2 and 3: every record this save uses is on disk with exactly these bytes. A file with other bytes, or
            // one that cannot be read, is damaged, whichever save it belongs to, and is replaced: the correct bytes are in
            // memory. A file that another program holds cannot be replaced either, so this save fails and is tried again.
            private void WriteRecords(FineNativeBootstrap.SavedDungeon save)
            {
                var names = Names(save);
                var present = Present();
                bool Fits() => present.Count + names.Count(name => !present.Contains(name)) <= storeLimits.StoreFiles;
                if (!Fits())
                {
                    // Failed saves leave records behind. Everything that no save needs makes room for this one.
                    DeleteUnused(names.Concat(Needed()).Concat(attempt.Records ?? Array.Empty<string>()));
                    present = Present();
                    if (!Fits()) throw new IOException(FineStoreReason.Capacity);
                }
                int index = 0;
                foreach (var record in save.Records)
                {
                    string target = FineStorePaths.Record(store, record.Reference);
                    bool exists = present.Contains(record.Reference.Name);
                    if (exists && Holds(target, record.Bytes)) continue;
                    string temporary = FineStorePaths.Temporary(store, save.Receipt.Sequence, index++);
                    if (present.Contains(Path.GetFileName(temporary))) files.DeleteFile(temporary);
                    files.WriteAllBytesDurable(temporary, record.Bytes);
                    if (exists) files.ReplaceSameDirectoryAtomic(temporary, target);
                    else files.MoveSameDirectoryAtomic(temporary, target);
                    if (!Same(files.ReadAllBytes(target), record.Bytes)) throw new IOException(FineLiveReason.RecordNotReplaced);
                }
            }

            private bool Holds(string path, byte[] bytes)
            {
                try { return Same(files.ReadAllBytes(path), bytes); }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { return false; }
            }

            // Every name in the store. The file limit is judged by the caller, so that a store over it can still be cleaned.
            private HashSet<string> Present() =>
                new HashSet<string>(files.EnumerateFiles(store, "*", int.MaxValue).Select(Path.GetFileName), StringComparer.Ordinal);

            // Step 7: deletes temporary files and records outside `needed`, and nothing with any other name. Failing to delete
            // a file never undoes a finished save and does not keep the others; a later save tries again.
            private void DeleteUnused(IEnumerable<string> needed)
            {
                try
                {
                    var used = new HashSet<string>(needed, StringComparer.Ordinal);
                    foreach (string name in Present())
                    {
                        if (!FineStorePaths.IsTemporaryName(name) && (!FineStorePaths.IsDigestName(name) || used.Contains(name))) continue;
                        string path = Path.Combine(store, name);
                        try { if (files.IsPathContainedWithoutRedirection(store, path)) files.DeleteFile(path); }
                        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { Diagnostic = error.Message; }
                    }
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { Diagnostic = error.Message; }
            }
        }
    }
}
