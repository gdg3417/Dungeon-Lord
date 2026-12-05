using System;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    [Serializable]
    internal sealed class DungeonDraftV10Command
    {
        public DungeonDraftV9Command PriorCommand;
        public MonsterDraftIntent[] Monsters;

        internal static DungeonDraftV10Command From(DungeonDraftCommand command) => new DungeonDraftV10Command
        {
            PriorCommand = DungeonDraftV9Command.From(command),
            Monsters = command.Monster == null ? Array.Empty<MonsterDraftIntent>() : new[] { command.Monster }
        };

        internal DungeonDraftCommand Expand()
        {
            if (PriorCommand == null || Monsters == null || Monsters.Length > 1) throw new ArgumentException();
            var command = PriorCommand.Expand();
            command.Monster = Monsters.SingleOrDefault();
            return command;
        }
    }

    [Serializable]
    internal sealed class DungeonDraftV10Journal
    {
        public int FormatVersion;
        public string DraftId, BaselineFingerprint, RuleIdentity;
        public long PrefixSequence;
        public DungeonDraftV10Command[] Commands;

        internal static DungeonDraftV10Journal From(DungeonDraftJournal value) => new DungeonDraftV10Journal
        {
            FormatVersion = value.FormatVersion, DraftId = value.DraftId, BaselineFingerprint = value.BaselineFingerprint,
            RuleIdentity = value.RuleIdentity, PrefixSequence = value.PrefixSequence,
            Commands = value.Commands.Select(DungeonDraftV10Command.From).ToArray()
        };

        internal DungeonDraftJournal Expand() => new DungeonDraftJournal
        {
            FormatVersion = FormatVersion, DraftId = DraftId, BaselineFingerprint = BaselineFingerprint,
            RuleIdentity = RuleIdentity, PrefixSequence = PrefixSequence,
            Commands = Commands?.Select(command => command?.Expand()).ToArray()
        };
    }

    [Serializable]
    internal sealed class DungeonDraftV9Candidate
    {
        public int Version;
        public string DraftId, Baseline;
        public long Sequence;
        public string PredecessorCommit;
        public int JournalFormatVersion;
        public string RuleIdentity;
        public DungeonDraftV10Command[] Commands;

        internal static DungeonDraftV9Candidate From(DungeonDraftCandidate value) => new DungeonDraftV9Candidate
        {
            Version = value.Version, DraftId = value.DraftId, Baseline = value.Baseline, Sequence = value.Sequence,
            PredecessorCommit = value.PredecessorCommit, JournalFormatVersion = value.JournalFormatVersion,
            RuleIdentity = value.RuleIdentity, Commands = value.Commands.Select(DungeonDraftV10Command.From).ToArray()
        };

        internal DungeonDraftCandidate Expand() => new DungeonDraftCandidate
        {
            Version = Version, DraftId = DraftId, Baseline = Baseline, Sequence = Sequence,
            PredecessorCommit = PredecessorCommit, JournalFormatVersion = JournalFormatVersion,
            RuleIdentity = RuleIdentity, Commands = Commands?.Select(command => command?.Expand()).ToArray()
        };
    }
}
