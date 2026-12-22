using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Identity of the segment that the validated complete-state root replaces.
    // This is wire data. Only H1 can issue a receipt for it.
    internal sealed class FineReferenceRootTransition
    {
        internal string PriorRoot { get; }
        internal string PriorTranscript { get; }

        internal FineReferenceRootTransition(string priorRoot, string priorTranscript)
        {
            if (!FineAcceptedInputReceipt.IsHex(priorRoot, 64) || !FineAcceptedInputReceipt.IsHex(priorTranscript, 64))
                throw new InvalidDataException(FineAcceptedInputReceipt.Invalid);
            PriorRoot = priorRoot;
            PriorTranscript = priorTranscript;
        }

        internal bool Matches(FineReferenceRootTransition other) =>
            other != null && other.PriorRoot == PriorRoot && other.PriorTranscript == PriorTranscript;
    }

    // Produced by complete-save validation after regeneration of the reference.
    // A decoded FineForegroundReference alone is not a validated save.
    internal sealed class FineSavePublicationBinding
    {
        internal string SaveId { get; }
        internal long Sequence { get; }
        internal FineForegroundReference Reference { get; }
        internal UnixTimePoint AccountedWall { get; }
        internal IReadOnlyList<FineNativeRoomContent.Placement> RoomPlacements { get; }
        internal FineDetachedForeground.NativeExecution Execution { get; }
        internal IReadOnlyDictionary<string, IReadOnlyList<FineCell>> PlacementFootprints { get; }
        internal FineReferenceRootTransition RootTransition { get; }

        internal FineSavePublicationBinding(string saveId, long sequence, FineForegroundReference reference, UnixTimePoint wall,
            FineNativeRoomContent.Placement[] roomPlacements = null, FineDetachedForeground.NativeExecution execution = null,
            IReadOnlyDictionary<string, IReadOnlyList<FineCell>> placementFootprints = null,
            FineReferenceRootTransition rootTransition = null)
        {
            if (!FineAcceptedInputReceipt.IsHex(saveId, 32) || sequence < 1 || reference == null ||
                wall == null || wall.Seconds <= 0 ||
                (rootTransition != null
                    ? reference.SegmentRoot == null || reference.SegmentRoot.Sequence != sequence ||
                        reference.Inputs.Count != 0 || reference.AcceptedThrough != reference.SegmentRoot.Accepted ||
                        !reference.ProcessedThrough.Equals(reference.SegmentRoot.Processed) || !wall.Equals(reference.SegmentRoot.Wall) ||
                        rootTransition.PriorRoot == reference.RootIdentity
                    : reference.SegmentRoot != null && reference.SegmentRoot.Sequence >= sequence) ||
                reference.Inputs.Any(input => input.IsObservation &&
                    input.WallEndpoint.CompareTo(wall) > 0))
                throw new InvalidDataException(FineAcceptedInputReceipt.Invalid);
            SaveId = saveId;
            Sequence = sequence;
            Reference = reference;
            AccountedWall = wall;
            Execution = execution;
            PlacementFootprints = placementFootprints;
            RootTransition = rootTransition;
            RoomPlacements = Array.AsReadOnly(roomPlacements?.ToArray() ?? Array.Empty<FineNativeRoomContent.Placement>());
        }
    }

    // Separate bounded H1 evidence. It stores digests, not the input ledger
    // or a second save. The active save rename selects the committed member.
    internal sealed class FineAcceptedInputReceipt
    {
        internal const string Tag = "fine.h1.accepted-input.v1";
        internal const string TransitionTag = "fine.h1.accepted-input.root-transition.v1";
        internal const string Invalid = "save.fine_input_provenance_invalid";
        internal const int MaximumBytes = 1024;
        internal string SaveId { get; }
        internal long Sequence { get; }
        internal string Predecessor { get; }
        internal string PreviousReceipt { get; }
        internal string Candidate { get; }
        internal string ReferenceRoot { get; }
        internal string Transcript { get; }
        internal string Confirmed { get; }
        internal string RecoveryContext { get; }
        internal long Accepted { get; }
        internal FineOuterTime Processed { get; }
        internal long Closed { get; }
        internal UnixTimePoint Wall { get; }
        internal FineReferenceRootTransition RootTransition { get; }

        private FineAcceptedInputReceipt(string saveId, long sequence, string predecessor, string previousReceipt,
            string candidate, string root, string transcript, string confirmed, string context, long accepted,
            FineOuterTime processed, long closed, UnixTimePoint wall, FineReferenceRootTransition rootTransition)
        {
            bool initial = sequence == 1;
            if (!IsHex(saveId, 32) || sequence < 1 ||
                rootTransition != null && (initial || rootTransition.PriorRoot == root) ||
                (initial ? predecessor != "" || previousReceipt != "" :
                    !IsHex(predecessor, 64) || !IsHex(previousReceipt, 64) || predecessor == candidate) ||
                !IsHex(candidate, 64) || !IsHex(root, 64) || !IsHex(transcript, 64) ||
                !IsHex(confirmed, 64) || !IsHex(context, 64) || !processed.IsInitialized ||
                accepted < 0 || processed.CompareTo(new FineOuterTime(accepted, 0)) > 0 ||
                closed != processed.Milliseconds || wall == null || wall.Seconds <= 0)
                throw new InvalidDataException(Invalid);
            SaveId = saveId;
            Sequence = sequence;
            Predecessor = predecessor;
            PreviousReceipt = previousReceipt;
            Candidate = candidate;
            ReferenceRoot = root;
            Transcript = transcript;
            Confirmed = confirmed;
            RecoveryContext = context;
            Accepted = accepted;
            Processed = processed;
            Closed = closed;
            Wall = wall;
            RootTransition = rootTransition;
        }

        internal static FineAcceptedInputReceipt Issue(FineSavePublicationBinding binding, byte[] candidate,
            FineAcceptedInputReceipt previous, SpatialSerializedInputLimits limits)
        {
            var reference = binding.Reference;
            var next = new FineAcceptedInputReceipt(binding.SaveId, binding.Sequence, previous?.Candidate ?? "",
                previous == null ? "" : SpatialContractSha256.Compute(previous.Encode()),
                SpatialContractSha256.Compute(candidate), reference.RootIdentity,
                SpatialContractSha256.Compute(reference.Encode(limits)), reference.ConfirmedIdentity,
                reference.RecoveryContext, reference.AcceptedThrough, reference.ProcessedThrough,
                reference.ClosedThrough, binding.AccountedWall, binding.RootTransition);
            if (previous == null ? next.Sequence != 1 : !next.Follows(previous)) throw new InvalidDataException(Invalid);
            return next;
        }

        internal bool Follows(FineAcceptedInputReceipt predecessor) =>
            predecessor != null && predecessor.Sequence < long.MaxValue &&
            Sequence == predecessor.Sequence + 1 && SaveId == predecessor.SaveId &&
            Predecessor == predecessor.Candidate && PreviousReceipt == SpatialContractSha256.Compute(predecessor.Encode()) &&
            RecoveryContext == predecessor.RecoveryContext &&
            (RootTransition == null
                ? ReferenceRoot == predecessor.ReferenceRoot && Accepted >= predecessor.Accepted &&
                    Processed.CompareTo(predecessor.Processed) >= 0 && Wall.CompareTo(predecessor.Wall) >= 0
                // Timed saves (2026-12-22): a root binds its exact predecessor and may also move the dungeon forward.
                // Neither its horizons nor its wall boundary may move backwards.
                : RootTransition.PriorRoot == predecessor.ReferenceRoot && RootTransition.PriorTranscript == predecessor.Transcript &&
                    Accepted >= predecessor.Accepted && Processed.CompareTo(predecessor.Processed) >= 0 &&
                    Closed >= predecessor.Closed && Wall.CompareTo(predecessor.Wall) >= 0);

        internal bool Matches(byte[] active, FineSavePublicationBinding binding, SpatialSerializedInputLimits limits)
        {
            if (binding == null || SaveId != binding.SaveId || Sequence != binding.Sequence ||
                Candidate != SpatialContractSha256.Compute(active) ||
                (RootTransition == null ? binding.RootTransition != null : !RootTransition.Matches(binding.RootTransition))) return false;
            var reference = binding.Reference;
            return ReferenceRoot == reference.RootIdentity && Transcript == SpatialContractSha256.Compute(reference.Encode(limits)) &&
                Confirmed == reference.ConfirmedIdentity && RecoveryContext == reference.RecoveryContext &&
                Accepted == reference.AcceptedThrough && Processed.Equals(reference.ProcessedThrough) &&
                Closed == reference.ClosedThrough && Wall.Equals(binding.AccountedWall);
        }

        internal byte[] Encode() => RunCheckpointCodec.Bytes(writer =>
        {
            writer.Write(RootTransition == null ? Tag : TransitionTag);
            writer.Write(FineSuccessorRegistry.Scheduler); writer.Write(FineSuccessorRegistry.Executable);
            writer.Write(SaveId); writer.Write(Sequence); writer.Write(Predecessor); writer.Write(PreviousReceipt);
            writer.Write(Candidate); writer.Write(ReferenceRoot); writer.Write(Transcript); writer.Write(Confirmed);
            writer.Write(RecoveryContext); writer.Write(Accepted); writer.Write(Processed.Milliseconds);
            writer.Write(Processed.SubMillisecond); writer.Write(Closed); writer.Write(Wall.Seconds); writer.Write(Wall.Fraction100ns);
            if (RootTransition != null)
            {
                writer.Write(RootTransition.PriorRoot);
                writer.Write(RootTransition.PriorTranscript);
            }
        });

        internal static FineAcceptedInputReceipt Read(byte[] bytes)
        {
            if (bytes == null || bytes.Length > MaximumBytes) throw new InvalidDataException(Invalid);
            using var reader = new BinaryReader(new MemoryStream(bytes, writable: false), new UTF8Encoding(false, true));
            string tag = reader.ReadString();
            if ((tag != Tag && tag != TransitionTag) || reader.ReadString() != FineSuccessorRegistry.Scheduler ||
                reader.ReadString() != FineSuccessorRegistry.Executable) throw new InvalidDataException(Invalid);
            var result = new FineAcceptedInputReceipt(reader.ReadString(), reader.ReadInt64(), reader.ReadString(),
                reader.ReadString(), reader.ReadString(), reader.ReadString(), reader.ReadString(), reader.ReadString(),
                reader.ReadString(), reader.ReadInt64(), new FineOuterTime(reader.ReadInt64(), reader.ReadInt32()),
                reader.ReadInt64(), new UnixTimePoint(reader.ReadInt64(), reader.ReadInt32()),
                tag == TransitionTag ? new FineReferenceRootTransition(reader.ReadString(), reader.ReadString()) : null);
            if (!ExactCompleteSaveAtomicPersistence.Same(bytes, result.Encode())) throw new InvalidDataException(Invalid);
            return result;
        }

        internal static bool IsHex(string value, int length) => value?.Length == length &&
            value.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');
    }

    internal static partial class ExactCompleteSaveAtomicPersistence
    {
        internal enum FineOpenState { Missing, Confirmed, RecoveryRequired }

        private sealed class FinePaths
        {
            internal string Active { get; }
            internal string Directory { get; }
            internal string Current { get; }
            internal string Pending { get; }
            internal string Preparation { get; }

            internal FinePaths(string active, ISpatialMigrationFileSystem files)
            {
                if (string.IsNullOrEmpty(active) || Path.GetFullPath(active) != active) throw new IOException();
                Active = active;
                Directory = Path.GetDirectoryName(active);
                Current = active + ".fine-input.receipt";
                Pending = active + ".fine-input.pending";
                Preparation = active + ".fine-input.prepare";
                RequireContained(files, Active, Current, Pending, Preparation);
            }

            internal string CreationCandidate(string candidate) =>
                Active + ".canonical-write-0000000000000000-" + candidate.Substring(0, 16) + ".candidate";

            internal bool OwnsEvidence(string path, FineAcceptedInputReceipt receipt)
            {
                if (receipt == null) return false;
                if (receipt.Sequence == 1) return path == CreationCandidate(receipt.Candidate);
                string stem = Active + ".canonical-write-" +
                    receipt.Predecessor.Substring(0, 16) + "-" + receipt.Candidate.Substring(0, 16);
                return path == stem + ".rollback" || path == stem + ".candidate";
            }

            internal void RequireContained(ISpatialMigrationFileSystem files, params string[] paths)
            {
                if (paths.Any(path => !files.IsPathContainedWithoutRedirection(Directory, path))) throw new IOException();
            }
        }

        // Only after the owning validator has authenticated this candidate
        // may H1 issue a receipt. Startup uses the same validator to regenerate
        // candidate semantics, and separately verifies the retained evidence.
        internal static string PersistFine(string activePath, ISpatialMigrationFileSystem files,
            byte[] original, byte[] candidate, SpatialSerializedInputLimits limits,
            Func<byte[], FineSavePublicationBinding> validate, string expectedPredecessorReceipt = null)
        {
            if (files == null || candidate == null || validate == null || !limits.IsValid)
                return DetachedCanonicalWriteAuthority.AtomicSaveFailedReason;
            try
            {
                var paths = new FinePaths(activePath, files);
                var binding = validate((byte[])candidate.Clone());
                if (binding == null) return DetachedCanonicalWriteAuthority.AtomicSaveFailedReason;
                if (binding.RootTransition != null && expectedPredecessorReceipt == null)
                    return DetachedCanonicalWriteAuthority.RecoveryRequiredReason;
                // A stale caller must not retire the actual current transaction's evidence.
                if (original == null ? files.Exists(paths.Active) : !files.Exists(paths.Active) ||
                    !Same(files.ReadAllBytes(paths.Active), original))
                    return DetachedCanonicalWriteAuthority.RecoveryRequiredReason;
                var status = RecoverFine(paths, files, limits, validate, out var active, out var previous);
                if (original == null ? status != FineOpenState.Missing :
                    status != FineOpenState.Confirmed || !Same(active, original))
                    return DetachedCanonicalWriteAuthority.RecoveryRequiredReason;
                if (expectedPredecessorReceipt != null && (previous == null ||
                    expectedPredecessorReceipt != SpatialContractSha256.Compute(previous.Encode())))
                    return DetachedCanonicalWriteAuthority.RecoveryRequiredReason;
                if (original != null && Same(original, candidate))
                    return previous.Matches(candidate, binding, limits) ? null :
                        DetachedCanonicalWriteAuthority.RecoveryRequiredReason;
                var next = FineAcceptedInputReceipt.Issue(binding, candidate, previous, limits);

                // Stage initial bytes before publication evidence. A creation
                // candidate without that evidence cannot authorize a reset.
                if (original == null)
                {
                    string creation = paths.CreationCandidate(next.Candidate);
                    paths.RequireContained(files, creation);
                    files.WriteAllBytesDurable(creation, candidate);
                    if (!Same(files.ReadAllBytes(creation), candidate)) throw new IOException();
                }

                byte[] receipt = next.Encode();
                files.WriteAllBytesDurable(paths.Preparation, receipt);
                if (!Same(files.ReadAllBytes(paths.Preparation), receipt)) throw new IOException();
                files.MoveSameDirectoryAtomic(paths.Preparation, paths.Pending);
                files.FlushDirectory(paths.Directory);

                if (original != null)
                {
                    var result = Persist(activePath, files, original, candidate, limits.MaximumCollectionRecords,
                        durable => next.Matches(durable, validate(durable), limits));
                    if (result != null) return result;
                }

                return RecoverFine(paths, files, limits, validate, out var durableActive, out var durableReceipt) ==
                    FineOpenState.Confirmed && Same(durableActive, candidate) && durableReceipt.Sequence == next.Sequence
                        ? null : DetachedCanonicalWriteAuthority.RecoveryRequiredReason;
            }
            catch { return DetachedCanonicalWriteAuthority.RecoveryRequiredReason; }
        }

        internal static FineOpenState RecoverFine(string activePath, ISpatialMigrationFileSystem files,
            SpatialSerializedInputLimits limits, Func<byte[], FineSavePublicationBinding> validate, out byte[] active)
            => RecoverFine(activePath, files, limits, validate, out active, out _);

        internal static FineOpenState RecoverFine(string activePath, ISpatialMigrationFileSystem files,
            SpatialSerializedInputLimits limits, Func<byte[], FineSavePublicationBinding> validate, out byte[] active,
            out FineAcceptedInputReceipt retained)
        {
            active = null;
            retained = null;
            try
            {
                if (files != null && limits.IsValid && validate != null)
                    return RecoverFine(new FinePaths(activePath, files), files, limits, validate, out active, out retained);
            }
            catch { active = null; retained = null; }
            return FineOpenState.RecoveryRequired;
        }

        // Root store publication, step 4: the active document and its current receipt are exactly this head,
        // whatever else H1 holds.
        internal static bool IsCommittedFineHead(string path, ISpatialMigrationFileSystem files, byte[] bytes, string receiptIdentity)
        {
            try
            {
                var paths = new FinePaths(path, files);
                return files.Exists(paths.Active) && files.Exists(paths.Current) && Same(files.ReadAllBytes(paths.Active), bytes) &&
                    SpatialContractSha256.Compute(files.ReadAllBytes(paths.Current)) == receiptIdentity;
            }
            catch { return false; }
        }

        // Root store publication, step 5: a pending or prepared receipt, or any owned H1 evidence, is an
        // obligation H1 recovery resolves before the store may sweep. Unreadable state counts as one.
        internal static bool HasFineRecoveryObligation(string path, ISpatialMigrationFileSystem files, int maximumEvidence)
        {
            try
            {
                var paths = new FinePaths(path, files);
                return files.Exists(paths.Pending) || files.Exists(paths.Preparation) ||
                    DiscoverOwnedEvidence(paths.Active, files, maximumEvidence).Any();
            }
            catch { return true; }
        }

        // The folder-set deletion's file operations (root format revision 3, 5.1 rule 4). The caller has proved
        // the folder set valid, the recovery obligation absent and the session lock held; a resumed deletion
        // starts from its tombstone. Every step is idempotent, so a crash at any point resumes from the tombstone.
        // An unknown file in the store, a pending or prepared receipt, or owned H1 evidence stops it with the
        // tombstone kept: nothing that the deletion did not confirm is removed.
        internal static void DeleteFineFolderSet(string activePath, IFineStoreFileSystem files, FineStoreSession lockHeld,
            int maximumStoreFiles, int maximumEvidence, bool resume)
        {
            if (files == null || lockHeld?.Holds(activePath) != true || maximumStoreFiles <= 0) throw new IOException();
            var paths = new FinePaths(activePath, files);
            string tombstone = FineStorePaths.Tombstone(activePath);
            string store = FineStorePaths.StoreDirectory(activePath);
            paths.RequireContained(files, tombstone, store);
            if (!resume)
            {
                if (files.Exists(tombstone)) throw new IOException();
                files.MoveSameDirectoryAtomic(paths.Active, tombstone);
                files.FlushDirectory(paths.Directory);
            }
            else if (!files.Exists(tombstone) || files.Exists(paths.Active)) throw new IOException();
            if (files.Exists(paths.Pending) || files.Exists(paths.Preparation) ||
                DiscoverOwnedEvidence(paths.Active, files, maximumEvidence).Any()) throw new IOException();
            if (files.Exists(paths.Current)) files.DeleteFile(paths.Current);
            DeleteFallback(activePath, paths, files, maximumStoreFiles);
            files.FlushDirectory(paths.Directory);

            string lockPath = FineStorePaths.Lock(store);
            if (files.DirectoryExists(store))
            {
                if (!files.IsPathContainedWithoutRedirection(paths.Directory, store)) throw new IOException();
                IReadOnlyList<string> listing = files.EnumerateFiles(store, "*", maximumStoreFiles + 1);
                if (listing.Count > maximumStoreFiles) throw new IOException();
                var doomed = new List<string>();
                foreach (string path in listing)
                {
                    string name = Path.GetFileName(path);
                    if (string.Equals(name, FineStorePaths.LockName, StringComparison.Ordinal)) continue;
                    if (!(FineStorePaths.IsDigestName(name) || FineStorePaths.IsTemporaryName(name) ||
                          FineStorePaths.IsQuarantineName(name)) || !files.IsPathContainedWithoutRedirection(store, path))
                        throw new IOException();
                    doomed.Add(path);
                }
                foreach (string path in doomed) files.DeleteFile(path);
                lockHeld.Dispose();
                if (files.Exists(lockPath)) files.DeleteFile(lockPath);
                files.DeleteEmptyDirectoryContained(paths.Directory, store);
            }
            else lockHeld.Dispose();
            files.FlushDirectory(paths.Directory);
            files.DeleteFile(tombstone);
            files.FlushDirectory(paths.Directory);
        }

        // The reserved members of the previous-save fallback (timed-save design, 9.1) are deleted with the save. An
        // unknown file in the backup folder stops the deletion, like one in the store.
        private static void DeleteFallback(string activePath, FinePaths paths, IFineStoreFileSystem files, int maximumFiles)
        {
            string backup = FineStorePaths.OpenedBackup(activePath);
            string[] members = { FineStorePaths.Previous(activePath), FineStorePaths.PreviousReceipt(activePath) };
            paths.RequireContained(files, members.Append(backup).ToArray());
            foreach (string member in members) if (files.Exists(member)) files.DeleteFile(member);
            if (!files.DirectoryExists(backup)) return;
            var listing = files.EnumerateFiles(backup, "*", maximumFiles + 2);
            foreach (string path in listing)
            {
                string name = Path.GetFileName(path);
                if (name != FineStorePaths.BackupDocument && name != FineStorePaths.BackupReceipt && !FineStorePaths.IsDigestName(name) ||
                    !files.IsPathContainedWithoutRedirection(backup, path)) throw new IOException();
            }
            foreach (string path in listing) files.DeleteFile(path);
            files.DeleteEmptyDirectoryContained(paths.Directory, backup);
        }

        internal static bool HasExactFinePredecessor(string path, ISpatialMigrationFileSystem files, byte[] bytes,
            string receiptIdentity, int maximumEvidence)
        {
            try
            {
                var paths = new FinePaths(path, files);
                return files.Exists(paths.Active) && files.Exists(paths.Current) &&
                    !files.Exists(paths.Pending) && !files.Exists(paths.Preparation) &&
                    !DiscoverOwnedEvidence(paths.Active, files, maximumEvidence).Any() &&
                    Same(files.ReadAllBytes(paths.Active), bytes) &&
                    SpatialContractSha256.Compute(files.ReadAllBytes(paths.Current)) == receiptIdentity;
            }
            catch { return false; }
        }

        private static FineOpenState RecoverFine(FinePaths paths, ISpatialMigrationFileSystem files,
            SpatialSerializedInputLimits limits, Func<byte[], FineSavePublicationBinding> validate,
            out byte[] active, out FineAcceptedInputReceipt retained)
        {
            const FineOpenState refused = FineOpenState.RecoveryRequired;
            active = null;
            retained = null;
            bool preparing = files.Exists(paths.Preparation);
            var current = files.Exists(paths.Current) ? FineAcceptedInputReceipt.Read(files.ReadAllBytes(paths.Current)) : null;
            var pending = files.Exists(paths.Pending) ? FineAcceptedInputReceipt.Read(files.ReadAllBytes(paths.Pending)) : null;
            if (pending != null && (preparing || (current == null ? pending.Sequence != 1 : !pending.Follows(current))))
                return refused;
            // Historical H1 cleanup can enumerate all syntactically owned
            // evidence. Native recovery must first prove that each artifact
            // belongs to this pair before replacing receipts or retiring files.
            var evidence = DiscoverOwnedEvidence(paths.Active, files, limits.MaximumCollectionRecords);
            if (evidence.Any(path => !paths.OwnsEvidence(path, current) && !paths.OwnsEvidence(path, pending)))
                return refused;

            if (!files.Exists(paths.Active))
            {
                // A deletion tombstone or a record store holding files is unresolved evidence, never Missing
                // (root format revision 2, 7.6; revision 3, 3.4 and 5.1).
                if (current != null || preparing || SpatialMigrationRecoveryEvidenceProbe.HasRecoveryRelevantEvidence(
                        paths.Active, files, limits.MaximumCollectionRecords) ||
                    files.Exists(FineStorePaths.Tombstone(paths.Active)) || FineStoreEvidence.Present(paths.Active, files))
                    return refused;
                if (pending == null) return FineOpenState.Missing;
                string creation = paths.CreationCandidate(pending.Candidate);
                paths.RequireContained(files, creation);
                if (!files.Exists(creation)) return refused;
                var staged = files.ReadAllBytes(creation);
                if (SpatialContractSha256.Compute(staged) != pending.Candidate) return refused;
                if (!pending.Matches(staged, validate(staged), limits)) return refused;
                files.MoveSameDirectoryAtomic(creation, paths.Active);
            }

            var bytes = files.ReadAllBytes(paths.Active);
            // Only a save selected by previously durable evidence may request
            // causal reconstruction during recovery.
            string candidateIdentity = SpatialContractSha256.Compute(bytes);
            if (current?.Candidate != candidateIdentity && pending?.Candidate != candidateIdentity) return refused;
            var binding = validate((byte[])bytes.Clone());
            bool selectsCurrent = current?.Matches(bytes, binding, limits) == true;
            bool selectsPending = pending?.Matches(bytes, binding, limits) == true;
            if (selectsCurrent == selectsPending) return refused;
            // Re-establish directory durability on cold recovery, even when
            // the file and receipt already agree after an interrupted flush.
            files.FlushDirectory(paths.Directory);
            if (!Same(files.ReadAllBytes(paths.Active), bytes)) return refused;

            retained = selectsPending ? pending : current;
            if (selectsPending)
            {
                if (current == null) files.MoveSameDirectoryAtomic(paths.Pending, paths.Current);
                else files.ReplaceSameDirectoryAtomic(paths.Pending, paths.Current);
                files.FlushDirectory(paths.Directory);
            }
            if (!Same(files.ReadAllBytes(paths.Current), retained.Encode())) return refused;

            // Retire only after one complete active/receipt pair has been proven. A staged document goes before the
            // pending receipt that names it: the other order could leave a document that no receipt explains, which
            // the next open refuses. Creation can consume one of the evidence paths by moving it to Active.
            foreach (string path in evidence)
                if (files.Exists(path)) files.DeleteFile(path);
            if (selectsCurrent && pending != null) files.DeleteFile(paths.Pending);
            if (preparing) files.DeleteFile(paths.Preparation);
            files.FlushDirectory(paths.Directory);
            if (!Same(files.ReadAllBytes(paths.Active), bytes)) return refused;
            active = bytes;
            return FineOpenState.Confirmed;
        }
    }
}
