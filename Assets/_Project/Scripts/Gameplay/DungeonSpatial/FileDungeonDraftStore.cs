using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    [Serializable]
    internal sealed class DungeonDraftCandidate
    {
        public int Version;
        public string DraftId;
        public string Baseline;
        public long Sequence;
        public string PredecessorCommit;
        public int JournalFormatVersion;
        public string RuleIdentity;
        public DungeonDraftCommand[] Commands;
    }

    [Serializable]
    internal sealed class DungeonDraftCommitRecord
    {
        public int Version;
        public string DraftId;
        public string Baseline;
        public long Sequence;
        public string PredecessorCommit;
        public string CandidateHash;
        public int JournalFormatVersion;
        public string RuleIdentity;
    }

    [Serializable]
    internal sealed class DungeonDraftV1Candidate
    {
        public int Version;
        public string DraftId;
        public string Baseline;
        public long Sequence;
        public string PredecessorCommit;
        public DungeonDraftV2Command[] Commands;
    }
    [Serializable]
    internal sealed class DungeonDraftV1Commit
    {
        public int Version;
        public string DraftId;
        public string Baseline;
        public long Sequence;
        public string PredecessorCommit;
        public string CandidateHash;
    }
    [Serializable]
    internal sealed class DungeonDraftV2Candidate
    {
        public int Version;
        public string DraftId;
        public string Baseline;
        public long Sequence;
        public string PredecessorCommit;
        public int JournalFormatVersion;
        public string RuleIdentity;
        public DungeonDraftV3Command[] Commands;
    }

    /// <summary>
    /// Immutable, bounded delta journal. A candidate never commits itself. Each separate commit
    /// binds the exact candidate and preceding commit. No rename, replacement or rollback is used.
    /// The injected filesystem owns platform durability qualification; this protocol adds none.
    /// </summary>
    public sealed class FileDungeonDraftStore : IDungeonDraftStore
    {
        private const int TrapRecordVersion = 8;
        private const int RecordVersion = 9;
        private readonly string path, directory, prefix;
        private readonly ISpatialMigrationFileSystem files;
        private readonly SaveSpatialMigrationLimitsProfile limits;
        private readonly int maximumFiles;
        private readonly string fineBaseline, fineRules;
        private bool IsFine => fineBaseline != null;
        public bool OutcomeUnknown { get; private set; }
        internal bool HasRetainedEvidence => Discover().Count != 0;

        public FileDungeonDraftStore(string path, ISpatialMigrationFileSystem files,
            SaveSpatialMigrationLimitsProfile limits)
            : this(path, files, limits, null, null)
        { }

        internal FileDungeonDraftStore(string path, ISpatialMigrationFileSystem files,
            SaveSpatialMigrationLimitsProfile limits, string fineBaseline, string fineRules)
        {
            if ((fineBaseline != null || fineRules != null) && (!Hex(fineBaseline, 64) || !Hex(fineRules, 64)))
                throw new ArgumentException(TransactionalDungeonDraft.RecoveryFailedReason);
            this.path = Path.GetFullPath(path); directory = Path.GetDirectoryName(this.path);
            prefix = Path.GetFileName(this.path) + ".draft-";
            this.files = files; this.limits = limits;
            this.fineBaseline = fineBaseline; this.fineRules = fineRules;
            maximumFiles = checked((limits.Raw.MaximumArrayElements + 1) * 2);
        }

        private sealed class Evidence
        {
            internal string Id, CommitHash;
            internal int CommittedBytes;
            internal DungeonDraftJournal Journal;
            internal readonly List<string> Paths = new List<string>();
        }

        public byte[] Read()
        {
            try { return DungeonDraftFormat.Encode(ReadEvidence().Journal); }
            catch { throw new IOException(TransactionalDungeonDraft.RecoveryFailedReason); }
        }

        public bool Write(byte[] expected, byte[] next)
        {
            if (OutcomeUnknown) return false; // Resolve an uncertain result through a new recovery session.
            try
            {
                var intended = IsFine ? DungeonDraftFormat.Parse(next) : Parse<DungeonDraftJournal>(next);
                ValidateJournal(intended);
                var evidence = ReadEvidence();
                if (!SameNullable(expected, DungeonDraftFormat.Encode(evidence.Journal))) return false;
                long sequence = intended.PrefixSequence;
                if (evidence.Journal == null)
                {
                    if (sequence != 0 || evidence.Paths.Count != 0) return false;
                }
                else
                {
                    var previous = evidence.Journal;
                    if (intended.DraftId != previous.DraftId || intended.BaselineFingerprint != previous.BaselineFingerprint ||
                        !CompatibleVocabulary(previous.FormatVersion, previous.RuleIdentity, intended.FormatVersion, intended.RuleIdentity) ||
                        sequence != previous.PrefixSequence + 1 ||
                        previous.Commands.Where((command, index) => !EncodeCommand(command).SequenceEqual(
                            EncodeCommand(intended.Commands[index]))).Any())
                        return false;
                }
                string stem = Stem(intended.DraftId, sequence);
                string candidatePath = stem + ".candidate", commitPath = stem + ".commit";
                if (files.Exists(commitPath)) return false;
                int recordVersion = intended.FormatVersion - 1;
                var candidate = new DungeonDraftCandidate { Version = recordVersion, DraftId = intended.DraftId,
                    Baseline = intended.BaselineFingerprint, Sequence = sequence,
                    PredecessorCommit = evidence.CommitHash ?? string.Empty,
                    JournalFormatVersion = intended.FormatVersion, RuleIdentity = intended.RuleIdentity,
                    Commands = sequence == 0 ? Array.Empty<DungeonDraftCommand>() : new[] { intended.Commands[(int)sequence - 1].Copy() } };
                byte[] payload = IsFine ? EncodeFine(candidate) : intended.FormatVersion == 2
                    ? Encode(new DungeonDraftV1Candidate { Version = 1, DraftId = candidate.DraftId,
                        Baseline = candidate.Baseline, Sequence = sequence, PredecessorCommit = candidate.PredecessorCommit,
                        Commands = candidate.Commands.Select(DungeonDraftV2Command.From).ToArray() })
                    : intended.FormatVersion == 3 ? Encode(new DungeonDraftV2Candidate { Version = 2,
                        DraftId = candidate.DraftId, Baseline = candidate.Baseline, Sequence = sequence,
                        PredecessorCommit = candidate.PredecessorCommit, JournalFormatVersion = 3,
                        RuleIdentity = candidate.RuleIdentity, Commands = candidate.Commands.Select(DungeonDraftV3Command.From).ToArray() })
                    : intended.FormatVersion == 4 ? Encode(DungeonDraftV3Candidate.From(candidate))
                    : intended.FormatVersion == 5 ? Encode(DungeonDraftV4Candidate.From(candidate))
                    : intended.FormatVersion == 6 ? Encode(DungeonDraftV5Candidate.From(candidate))
                    : intended.FormatVersion == TransactionalDungeonDraft.CorridorTrapFormatVersion
                        ? Encode(DungeonDraftV8Candidate.From(candidate))
                    : intended.FormatVersion == TransactionalDungeonDraft.MonsterFormatVersion
                        ? Encode(DungeonDraftV9Candidate.From(candidate)) : Encode(candidate);
                var commit = new DungeonDraftCommitRecord { Version = recordVersion, DraftId = candidate.DraftId,
                    Baseline = candidate.Baseline, Sequence = sequence, PredecessorCommit = candidate.PredecessorCommit,
                    CandidateHash = SpatialContractSha256.Compute(payload),
                    JournalFormatVersion = candidate.JournalFormatVersion, RuleIdentity = candidate.RuleIdentity };
                byte[] receipt = intended.FormatVersion == 2
                    ? Encode(new DungeonDraftV1Commit { Version = 1, DraftId = commit.DraftId,
                        Baseline = commit.Baseline, Sequence = sequence, PredecessorCommit = commit.PredecessorCommit,
                        CandidateHash = commit.CandidateHash })
                    : Encode(commit);
                // The next complete prefix must fit the existing aggregate recovery budget
                // before any mutation. A known workload refusal must not strand prior evidence.
                if ((long)evidence.CommittedBytes + payload.Length + receipt.Length > limits.Raw.MaximumInputBytes) return false;
                OutcomeUnknown = true;
                // Recovery has proved that this slot has no commit. Removing only its orphan
                // candidate cannot remove a committed command or its predecessor evidence.
                if (files.Exists(candidatePath)) { files.DeleteFile(candidatePath); files.FlushDirectory(directory); }
                files.WriteAllBytesDurable(candidatePath, payload);
                files.FlushDirectory(directory);
                if (!payload.SequenceEqual(files.ReadAllBytes(candidatePath))) return false;
                // The only transition that can establish a new committed generation.
                // Its uncertain return is resolved from this exact record on restart.
                files.WriteAllBytesDurable(commitPath, receipt);
                files.FlushDirectory(directory);
                if (!receipt.SequenceEqual(files.ReadAllBytes(commitPath))) return false;
                if (!next.SequenceEqual(Read())) return false;
                OutcomeUnknown = false;
                return true;
            }
            catch { return false; }
        }

        public bool Delete(byte[] expected)
        {
            try
            {
                if (IsFine && (expected == null || !SameNullable(expected, Read()))) return false;
                // A null expected payload is the explicit Discard action offered after
                // fail-closed recovery. It may remove bounded owned evidence, never canonical data.
                var evidence = expected == null ? new Evidence() : ReadEvidence();
                if (expected == null)
                {
                    if (!files.IsPathContainedWithoutRedirection(directory, path)) return false;
                    OutcomeUnknown = true;
                    if (files.Exists(path)) files.DeleteFile(path); // Unqualified old draft format, no migration.
                    evidence.Paths.AddRange(Discover());
                }
                if (expected != null && evidence.Journal != null)
                {
                    var owned = IsFine ? DungeonDraftFormat.Parse(expected) : Parse<DungeonDraftJournal>(expected);
                    if (owned.DraftId != evidence.Id || owned.BaselineFingerprint != evidence.Journal.BaselineFingerprint)
                        return false;
                }
                // Newest commit first, then its candidate. Interruption cannot leave a later
                // committed generation with a deliberately removed predecessor.
                OutcomeUnknown = true;
                foreach (string entry in evidence.Paths.OrderByDescending(value => value, StringComparer.Ordinal))
                    files.DeleteFile(entry);
                files.FlushDirectory(directory);
                if (Discover().Count != 0) return false;
                OutcomeUnknown = false;
                return true;
            }
            catch { return false; }
        }

        private Evidence ReadEvidence()
        {
            var result = new Evidence();
            var candidates = new SortedDictionary<long, string>();
            var commits = new SortedDictionary<long, string>();
            foreach (string entry in Discover())
            {
                string name = Path.GetFileName(entry).Substring(prefix.Length);
                string[] parts = name.Split('.');
                if (parts.Length != 3 || !Hex(parts[0], 32) ||
                    !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long sequence) ||
                    sequence < 0 || sequence > limits.Raw.MaximumArrayElements ||
                    parts[1] != sequence.ToString("D6", CultureInfo.InvariantCulture) ||
                    (parts[2] != "candidate" && parts[2] != "commit")) throw new IOException();
                if (result.Id != null && result.Id != parts[0]) throw new IOException();
                result.Id = parts[0]; result.Paths.Add(entry);
                (parts[2] == "candidate" ? candidates : commits).Add(sequence, entry);
            }
            if (commits.Count == 0)
            {
                // No implicit new session over an interrupted initial transaction. Recovery
                // surfaces a stable failure and explicit Discard can remove its owned evidence.
                if (candidates.Count != 0) throw new IOException();
                return result;
            }
            long expected = 0;
            string predecessor = string.Empty, baseline = null;
            int format = 2; string ruleIdentity = null;
            var commands = new List<DungeonDraftCommand>();
            int remaining = limits.Raw.MaximumInputBytes;
            foreach (var entry in commits)
            {
                if (entry.Key != expected || !candidates.TryGetValue(expected, out string candidatePath)) throw new IOException();
                byte[] commitBytes = ReadBounded(entry.Value, ref remaining);
                var commit = ParseCommit(commitBytes);
                if (commit.DraftId != result.Id || commit.Sequence != expected ||
                    commit.PredecessorCommit != predecessor || !Hex(commit.CandidateHash, 64) || !Hex(commit.Baseline, 64) ||
                    !MatchesVocabulary(commit.JournalFormatVersion, commit.Baseline, commit.RuleIdentity))
                    throw new IOException();
                if (baseline != null && baseline != commit.Baseline) throw new IOException();
                baseline = commit.Baseline;
                byte[] payload = ReadBounded(candidatePath, ref remaining);
                if (SpatialContractSha256.Compute(payload) != commit.CandidateHash) throw new IOException();
                var candidate = ParseCandidate(payload);
                if (candidate.Version != commit.Version || candidate.DraftId != result.Id || candidate.Sequence != expected ||
                    candidate.JournalFormatVersion != commit.JournalFormatVersion || candidate.RuleIdentity != commit.RuleIdentity ||
                    candidate.Baseline != baseline || candidate.PredecessorCommit != predecessor ||
                    candidate.Commands == null || candidate.Commands.Length != (expected == 0 ? 0 : 1) ||
                    (expected > 0 && (candidate.Commands[0] == null || !candidate.Commands[0].HasExactPayload ||
                        candidate.Commands[0].Sequence != expected || !Permits(candidate.JournalFormatVersion, candidate.Commands[0]))) ||
                    !CompatibleVocabulary(format, ruleIdentity, candidate.JournalFormatVersion, candidate.RuleIdentity))
                    throw new IOException();
                format = candidate.JournalFormatVersion; ruleIdentity = candidate.RuleIdentity;
                if (expected > 0) commands.Add(candidate.Commands[0].Copy());
                predecessor = SpatialContractSha256.Compute(commitBytes);
                expected++;
            }
            // Only the immediate next uncommitted candidate is a possible interrupted write.
            if (candidates.Keys.Any(sequence => sequence > expected)) throw new IOException();
            result.CommitHash = predecessor;
            result.CommittedBytes = limits.Raw.MaximumInputBytes - remaining;
            result.Journal = new DungeonDraftJournal { FormatVersion = format, RuleIdentity = ruleIdentity,
                DraftId = result.Id, BaselineFingerprint = baseline, PrefixSequence = expected - 1, Commands = commands.ToArray() };
            return result;
        }

        private List<string> Discover()
        {
            if (!files.IsPathContainedWithoutRedirection(directory, path) || files.Exists(path)) throw new IOException();
            var entries = files.EnumerateFiles(directory, prefix + "*", maximumFiles + 1).ToList();
            if (entries.Count > maximumFiles || entries.Any(entry =>
                Path.GetFullPath(entry) != entry || Path.GetDirectoryName(entry) != directory ||
                !Path.GetFileName(entry).StartsWith(prefix, StringComparison.Ordinal) ||
                !files.IsPathContainedWithoutRedirection(directory, entry))) throw new IOException();
            return entries;
        }

        private byte[] ReadBounded(string entry, ref int remaining)
        {
            if ((files is WindowsSpatialMigrationFileSystem || files is RuntimeSpatialMigrationFileSystem) &&
                new FileInfo(entry).Length > remaining) throw new IOException();
            byte[] bytes = files.ReadAllBytes(entry);
            if (bytes == null || bytes.Length > remaining) throw new IOException();
            remaining -= bytes.Length;
            return bytes;
        }

        private T Parse<T>(byte[] bytes) where T : class
        {
            if (bytes == null || bytes.Length > limits.Raw.MaximumInputBytes) throw new IOException();
            var issues = new SpatialIssueCollector(limits.Canonical.Serialized.MaximumDiagnostics);
            if (!ContractJson.TryParse(bytes, limits.Canonical.Serialized, issues, out _)) throw new IOException();
            if (typeof(T) == typeof(DungeonDraftJournal)) return DungeonDraftFormat.Parse(bytes) as T;
            var value = JsonUtility.FromJson<T>(new UTF8Encoding(false, true).GetString(bytes));
            if (value == null || !bytes.SequenceEqual(Encode(value))) throw new IOException();
            return value;
        }

        private void ValidateJournal(DungeonDraftJournal journal)
        {
            if (!CompatibleVocabulary(2, null, journal.FormatVersion, journal.RuleIdentity) || !Hex(journal.DraftId, 32) ||
                !Hex(journal.BaselineFingerprint, 64) || journal.Commands == null ||
                !MatchesVocabulary(journal.FormatVersion, journal.BaselineFingerprint, journal.RuleIdentity) ||
                journal.Commands.Length > limits.Raw.MaximumArrayElements || journal.PrefixSequence != journal.Commands.Length ||
                journal.Commands.Length != 1 && journal.Commands.Any(command =>
                    command?.Kind == DungeonDraftCommandKind.FineStarter || command?.Kind == DungeonDraftCommandKind.FineFloorLayout) ||
                // A draft holds building steps and room changes only, or none of them.
                journal.Commands.Select(command => command?.Kind == DungeonDraftCommandKind.FineRoomContent ||
                    command?.Kind == DungeonDraftCommandKind.FineBuilding).Distinct().Count() > 1 ||
                journal.Commands.Where((command, index) => command == null || !command.HasExactPayload ||
                    command.Sequence != index + 1L || !Permits(journal.FormatVersion, command)).Any())
                throw new IOException();
        }

        private bool MatchesVocabulary(int format, string baseline, string rules) => IsFine
            ? format == FineSuccessorRegistry.DraftJournal && baseline == fineBaseline && rules == fineRules
            : format != FineSuccessorRegistry.DraftJournal;

        private byte[] EncodeCommand(DungeonDraftCommand command) => IsFine
            ? command.Kind == DungeonDraftCommandKind.FineBuilding ? Encode(command.FineBuilding)
                : command.FineRoomContent is FineRoomRosterIntent ? Encode(command.FineRoomContent)
                : command.Kind == DungeonDraftCommandKind.FineRoomContent ? Encode(FineRoomChangesJournal.Entry(command))
                : Encode(FineDraftCommandRecord.From(command))
            : Encode(DungeonDraftV10Command.From(command));

        private static byte[] EncodeFine(DungeonDraftCandidate candidate)
        {
            var command = candidate.Commands.Length == 1 ? candidate.Commands[0] : null;
            if (command?.Kind == DungeonDraftCommandKind.FineFloorLayout) return Encode(FineFloorLayoutCandidate.From(candidate));
            if (command?.Kind == DungeonDraftCommandKind.FineStarter) return Encode(FineStarterDraftCandidate.From(candidate));
            if (command?.Kind == DungeonDraftCommandKind.FineBuilding) return Encode(FineBuildingCandidate.From(candidate));
            if (command?.FineRoomContent is FineRoomRosterIntent roster) return Encode(FineRoomRosterCandidate.From(candidate, roster));
            if (command?.FineRoomContent is FineRoomCustodyIntent custody) return Encode(FineRoomCustodyCandidate.From(candidate, custody));
            if (command?.Kind == DungeonDraftCommandKind.FineRoomContent) return Encode(FineRoomContentCandidate.From(candidate));
            return Encode(FineDraftCandidateRecord.From(candidate));
        }

        private bool CompatibleVocabulary(int previous, string previousRules, int next, string nextRules) =>
            IsFine ? next == FineSuccessorRegistry.DraftJournal && nextRules == fineRules &&
                (previous == 2 || previous == next && previousRules == nextRules) :
            next == 2 ? previous == 2 && string.IsNullOrEmpty(nextRules) :
            next >= 3 && next <= TransactionalDungeonDraft.CurrentFormatVersion && Hex(nextRules, 64) &&
                (previous == 2 || previous >= 3 && previous <= next && previousRules == nextRules);

        private static bool Permits(int format, DungeonDraftCommand command) =>
            format == FineSuccessorRegistry.DraftJournal ? command.Kind == DungeonDraftCommandKind.FineReposition ||
                command.Kind == DungeonDraftCommandKind.FineRoomContent || command.Kind == DungeonDraftCommandKind.FineBuilding ||
                (command.Kind == DungeonDraftCommandKind.FineStarter ||
                    command.Kind == DungeonDraftCommandKind.FineFloorLayout) && command.Sequence == 1 :
            command.FineReposition == null && command.FineStarter == null && command.FineRoomContent == null && command.FineFloorLayout == null &&
            command.FineBuilding == null &&
            (format >= TransactionalDungeonDraft.CorridorTrapFormatVersion || command.CorridorTrap == null) &&
            (format >= TransactionalDungeonDraft.MonsterFormatVersion || command.Monster == null) &&
            (format >= TransactionalDungeonDraft.TrapDispositionFormatVersion ||
                command.RoomContentChanges.All(intent => !intent.RetiresTrap)) &&
            (format == 2 ? command.Kind == DungeonDraftCommandKind.ContentReposition :
            format == 3 ? (int)command.Kind <= (int)DungeonDraftCommandKind.RoomMovement :
            format == 4 ? (int)command.Kind <= (int)DungeonDraftCommandKind.RoomConstruction :
            format == 5 ? (int)command.Kind <= (int)DungeonDraftCommandKind.RoomContent :
            format == 6 ? (int)command.Kind <= (int)DungeonDraftCommandKind.RouteInsertion :
            format == TransactionalDungeonDraft.RouteRenovationFormatVersion ||
            format == TransactionalDungeonDraft.TrapDispositionFormatVersion ||
            format == TransactionalDungeonDraft.CorridorTrapFormatVersion ||
            format == TransactionalDungeonDraft.MonsterFormatVersion);

        private DungeonDraftCandidate ParseCandidate(byte[] bytes)
        {
            // Probe the discriminator only; exact parsing of the selected historical DTO
            // rejects unknown/missing/reordered fields and binds original bytes to the commit.
            var probe = JsonUtility.FromJson<DungeonDraftCandidate>(new UTF8Encoding(false, true).GetString(bytes));
            if (probe?.Version == FineSuccessorRegistry.DraftRecord)
            {
                if (IsFine && DungeonDraftFormat.TryExact<FineFloorLayoutCandidate>(bytes, out var layout))
                {
                    if (layout.JournalFormatVersion != FineSuccessorRegistry.DraftJournal) throw new IOException();
                    return layout.Expand();
                }
                if (IsFine && DungeonDraftFormat.TryExact<FineStarterDraftCandidate>(bytes, out var starter))
                {
                    if (starter.JournalFormatVersion != FineSuccessorRegistry.DraftJournal) throw new IOException();
                    return starter.Expand();
                }
                if (IsFine && DungeonDraftFormat.TryExact<FineRoomCustodyCandidate>(bytes, out var custody))
                {
                    if (custody.JournalFormatVersion != FineSuccessorRegistry.DraftJournal) throw new IOException();
                    return custody.Expand();
                }
                if (IsFine && DungeonDraftFormat.TryExact<FineRoomRosterCandidate>(bytes, out var roster))
                {
                    if (roster.JournalFormatVersion != FineSuccessorRegistry.DraftJournal) throw new IOException();
                    return roster.Expand();
                }
                if (IsFine && DungeonDraftFormat.TryExact<FineBuildingCandidate>(bytes, out var building))
                {
                    if (building.JournalFormatVersion != FineSuccessorRegistry.DraftJournal) throw new IOException();
                    return building.Expand();
                }
                if (IsFine && DungeonDraftFormat.TryExact<FineRoomContentCandidate>(bytes, out var content))
                {
                    if (content.JournalFormatVersion != FineSuccessorRegistry.DraftJournal) throw new IOException();
                    return content.Expand();
                }
                var value = Parse<FineDraftCandidateRecord>(bytes);
                if (!IsFine || value.JournalFormatVersion != FineSuccessorRegistry.DraftJournal) throw new IOException();
                return value.Expand();
            }
            if (probe?.Version == RecordVersion)
            {
                var value = Parse<DungeonDraftV9Candidate>(bytes);
                if (value.JournalFormatVersion != TransactionalDungeonDraft.MonsterFormatVersion) throw new IOException();
                return value.Expand();
            }
            if (probe?.Version == TrapRecordVersion)
            {
                var value = Parse<DungeonDraftV8Candidate>(bytes);
                if (value.JournalFormatVersion != TransactionalDungeonDraft.CorridorTrapFormatVersion) throw new IOException();
                return value.Expand();
            }
            if (probe?.Version == 6 || probe?.Version == 7)
            {
                var value = Parse<DungeonDraftCandidate>(bytes);
                if (value.JournalFormatVersion != value.Version + 1) throw new IOException();
                return value;
            }
            if (probe?.Version == 5)
            {
                var value = Parse<DungeonDraftV5Candidate>(bytes);
                if (value.JournalFormatVersion != 6) throw new IOException();
                return value.Expand();
            }
            if (probe?.Version == 4)
            {
                var value = Parse<DungeonDraftV4Candidate>(bytes);
                if (value.JournalFormatVersion != 5) throw new IOException();
                return value.Expand();
            }
            if (probe?.Version == 3)
            {
                var value = Parse<DungeonDraftV3Candidate>(bytes);
                if (value.JournalFormatVersion != 4) throw new IOException();
                return value.Expand();
            }
            if (probe?.Version == 2)
            {
                var value = Parse<DungeonDraftV2Candidate>(bytes);
                if (value.JournalFormatVersion != 3) throw new IOException();
                return new DungeonDraftCandidate { Version = 2, DraftId = value.DraftId, Baseline = value.Baseline,
                    Sequence = value.Sequence, PredecessorCommit = value.PredecessorCommit, JournalFormatVersion = 3,
                    RuleIdentity = value.RuleIdentity, Commands = value.Commands?.Select(command => command?.Expand()).ToArray() };
            }
            var old = Parse<DungeonDraftV1Candidate>(bytes);
            if (old.Version != 1) throw new IOException();
            return new DungeonDraftCandidate { Version = 1, DraftId = old.DraftId, Baseline = old.Baseline,
                Sequence = old.Sequence, PredecessorCommit = old.PredecessorCommit, JournalFormatVersion = 2,
                Commands = old.Commands?.Select(value => value?.Expand()).ToArray() };
        }
        private DungeonDraftCommitRecord ParseCommit(byte[] bytes)
        {
            var probe = JsonUtility.FromJson<DungeonDraftCommitRecord>(new UTF8Encoding(false, true).GetString(bytes));
            if (probe?.Version == FineSuccessorRegistry.DraftRecord)
            {
                var value = Parse<DungeonDraftCommitRecord>(bytes);
                if (!IsFine || value.JournalFormatVersion != FineSuccessorRegistry.DraftJournal) throw new IOException();
                return value;
            }
            if (probe != null && probe.Version >= 2 && probe.Version <= RecordVersion)
            {
                var value = Parse<DungeonDraftCommitRecord>(bytes);
                if (value.JournalFormatVersion != value.Version + 1) throw new IOException();
                return value;
            }
            var old = Parse<DungeonDraftV1Commit>(bytes);
            if (old.Version != 1) throw new IOException();
            return new DungeonDraftCommitRecord { Version = 1, DraftId = old.DraftId, Baseline = old.Baseline,
                Sequence = old.Sequence, PredecessorCommit = old.PredecessorCommit, CandidateHash = old.CandidateHash,
                JournalFormatVersion = 2 };
        }

        private string Stem(string id, long sequence) => Path.Combine(directory,
            prefix + id + "." + sequence.ToString("D6", CultureInfo.InvariantCulture));
        private static byte[] Encode(object value) => value == null ? null : Encoding.UTF8.GetBytes(JsonUtility.ToJson(value));
        private static bool SameNullable(byte[] left, byte[] right) => left == null ? right == null : right != null && left.SequenceEqual(right);
        private static bool Hex(string value, int length) => value != null && value.Length == length &&
            value.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');
    }
}
