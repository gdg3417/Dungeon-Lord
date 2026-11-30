using System;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Extend the command vocabulary without adding fields to older serialized
    // commands. Version-9 journal entries retain the exact older command shape
    // alongside the separately typed corridor intent.
    [Serializable]
    internal sealed class DungeonDraftV9Command
    {
        public DungeonDraftCommand Command;
        public DungeonDraftCorridorTrap[] CorridorTraps;

        internal static DungeonDraftV9Command From(DungeonDraftCommand value) => new DungeonDraftV9Command
        { Command = value, CorridorTraps = value.CorridorTrap == null ? Array.Empty<DungeonDraftCorridorTrap>() : new[] { value.CorridorTrap } };

        internal DungeonDraftCommand Expand()
        {
            if (Command == null || CorridorTraps == null || CorridorTraps.Length > 1) throw new ArgumentException("ui.dungeon.draft.invalid");
            Command.CorridorTrap = CorridorTraps.SingleOrDefault();
            return Command;
        }
    }

    [Serializable]
    internal sealed class DungeonDraftV9Journal
    {
        public int FormatVersion;
        public string DraftId;
        public string BaselineFingerprint;
        public string RuleIdentity;
        public long PrefixSequence;
        public DungeonDraftV9Command[] Commands;

        internal static DungeonDraftV9Journal From(DungeonDraftJournal journal) => new DungeonDraftV9Journal
        {
            FormatVersion = journal.FormatVersion, DraftId = journal.DraftId, BaselineFingerprint = journal.BaselineFingerprint,
            RuleIdentity = journal.RuleIdentity, PrefixSequence = journal.PrefixSequence,
            Commands = journal.Commands.Select(DungeonDraftV9Command.From).ToArray()
        };

        internal DungeonDraftJournal Expand() => new DungeonDraftJournal
        {
            FormatVersion = FormatVersion, DraftId = DraftId, BaselineFingerprint = BaselineFingerprint,
            RuleIdentity = RuleIdentity, PrefixSequence = PrefixSequence,
            Commands = Commands?.Select(command => command?.Expand()).ToArray()
        };
    }

    [Serializable]
    internal sealed class DungeonDraftV8Candidate
    {
        public int Version;
        public string DraftId;
        public string Baseline;
        public long Sequence;
        public string PredecessorCommit;
        public int JournalFormatVersion;
        public string RuleIdentity;
        public DungeonDraftV9Command[] Commands;

        internal static DungeonDraftV8Candidate From(DungeonDraftCandidate candidate) => new DungeonDraftV8Candidate
        {
            Version = candidate.Version, DraftId = candidate.DraftId, Baseline = candidate.Baseline, Sequence = candidate.Sequence,
            PredecessorCommit = candidate.PredecessorCommit, JournalFormatVersion = candidate.JournalFormatVersion,
            RuleIdentity = candidate.RuleIdentity, Commands = candidate.Commands.Select(DungeonDraftV9Command.From).ToArray()
        };

        internal DungeonDraftCandidate Expand() => new DungeonDraftCandidate
        {
            Version = Version, DraftId = DraftId, Baseline = Baseline, Sequence = Sequence,
            PredecessorCommit = PredecessorCommit, JournalFormatVersion = JournalFormatVersion,
            RuleIdentity = RuleIdentity, Commands = Commands?.Select(command => command?.Expand()).ToArray()
        };
    }
}
