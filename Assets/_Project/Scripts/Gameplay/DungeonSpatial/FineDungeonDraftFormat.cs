using System;
using System.Linq;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    [Serializable]
    internal sealed class FineRoomPurchase
    {
        public string CategoryId, OptionId;
        public FineDraftLocation Location;
    }

    [Serializable]
    internal sealed class FineRoomRedeployment
    {
        public string AssignmentId;
        public FineDraftLocation Location;
    }

    [Serializable]
    internal class FineRoomContentIntent
    {
        public string FloorInstanceId, PriceIdentity;
        public FineRoomPurchase[] Purchases = Array.Empty<FineRoomPurchase>();
        public FineDraftReposition[] Moves = Array.Empty<FineDraftReposition>();

        protected bool HasValidPlacements => !string.IsNullOrEmpty(FloorInstanceId) && PriceIdentity?.Length == 64 &&
            Purchases != null && Moves != null &&
            Purchases.All(p => p?.Location?.HasExactPayload == true &&
                !string.IsNullOrEmpty(p.OptionId) && !string.IsNullOrEmpty(p.CategoryId)) &&
            Moves.All(m => m?.HasExactPayload == true && m.FloorInstanceId == FloorInstanceId &&
                (m.Source.RoomInstanceId ?? string.Empty) == (m.Destination.RoomInstanceId ?? string.Empty) &&
                (m.Source.EdgeId ?? string.Empty) == (m.Destination.EdgeId ?? string.Empty)); // Unset and empty are one address.

        internal virtual bool HasExactPayload => HasValidPlacements && Purchases.Length + Moves.Length > 0;
        internal virtual FineRoomContentIntent Copy() => JsonUtility.FromJson<FineRoomContentIntent>(JsonUtility.ToJson(this));

        internal DungeonDraftCommand Command(long sequence) => new DungeonDraftCommand {
            Kind = DungeonDraftCommandKind.FineRoomContent, FineRoomContent = this, Sequence = sequence
        };
    }

    [Serializable]
    internal class FineRoomCustodyIntent : FineRoomContentIntent
    {
        public string RemovalIdentity;
        public string[] Returns = Array.Empty<string>();
        public FineRoomRedeployment[] Redeployments = Array.Empty<FineRoomRedeployment>();

        internal override bool HasExactPayload => HasValidPlacements && Returns != null && Redeployments != null &&
            Returns.Length + Redeployments.Length > 0 &&
            (Returns.Length == 0 ? string.IsNullOrEmpty(RemovalIdentity) : RemovalIdentity?.Length == 64) &&
            Returns.All(id => !string.IsNullOrEmpty(id)) &&
            Redeployments.All(r => r?.Location?.HasExactPayload == true && !string.IsNullOrEmpty(r.AssignmentId));

        internal override FineRoomContentIntent Copy() => JsonUtility.FromJson<FineRoomCustodyIntent>(JsonUtility.ToJson(this));
    }

    [Serializable]
    internal sealed class FineRoomTransfer
    {
        public string AssignmentId, SourceFloorInstanceId;
        public FineDraftLocation Location;
    }

    [Serializable]
    internal sealed class FineMonsterAdvance
    {
        public string AssignmentId, OptionId;
        public int Level, TargetLevel;
    }

    // One class for a monster, bought or taken up again. `FromProfile` is the class that it has, and empty when it is plain.
    [Serializable]
    internal sealed class FineClassChange
    {
        public string AssignmentId, OptionId, FromProfile, Profile;
        public int Level;
    }

    // Level is that of a monster, and zero for a trap.
    [Serializable]
    internal sealed class FineRetirement
    {
        public string AssignmentId, OptionId;
        public int Level;
    }

    // A change that also moves items here from another floor, chooses the level of recruits, raises monsters, or gives
    // monsters and traps up for good. `PurchaseLevels` has one entry for each purchase; zero means that the item has none.
    [Serializable]
    internal sealed class FineRoomRosterIntent : FineRoomCustodyIntent
    {
        public int[] PurchaseLevels = Array.Empty<int>();
        public FineRoomTransfer[] Transfers = Array.Empty<FineRoomTransfer>();
        public FineMonsterAdvance[] Advances = Array.Empty<FineMonsterAdvance>();
        public FineRetirement[] Retirements = Array.Empty<FineRetirement>();
        public FineClassChange[] Classes = Array.Empty<FineClassChange>();

        internal bool HasRosterWork => PurchaseLevels?.Length + Transfers?.Length + Advances?.Length + Retirements?.Length + Classes?.Length > 0;

        internal override bool HasExactPayload => HasValidPlacements && HasRosterWork && Returns != null && Redeployments != null &&
            (Returns.Length + Transfers.Length == 0 ? string.IsNullOrEmpty(RemovalIdentity) : RemovalIdentity?.Length == 64) &&
            Returns.All(id => !string.IsNullOrEmpty(id)) &&
            Redeployments.All(r => r?.Location?.HasExactPayload == true && !string.IsNullOrEmpty(r.AssignmentId)) &&
            (PurchaseLevels.Length == 0 || PurchaseLevels.Length == Purchases.Length && PurchaseLevels.Any(level => level > 0) &&
                PurchaseLevels.Select((level, index) => level > 0 ==
                    (Purchases[index].CategoryId == MvpDungeonPlacements.MvpDungeonPlacementIds.MonsterCategoryId)).All(valid => valid)) &&
            Transfers.All(item => item?.Location?.HasExactPayload == true && !string.IsNullOrEmpty(item.AssignmentId) &&
                !string.IsNullOrEmpty(item.SourceFloorInstanceId) && item.SourceFloorInstanceId != FloorInstanceId) &&
            Advances.All(item => !string.IsNullOrEmpty(item?.AssignmentId) && !string.IsNullOrEmpty(item.OptionId) &&
                item.Level > 0 && item.TargetLevel > item.Level) &&
            Retirements.All(item => !string.IsNullOrEmpty(item?.AssignmentId) && !string.IsNullOrEmpty(item.OptionId) && item.Level >= 0) &&
            Classes.All(item => !string.IsNullOrEmpty(item?.AssignmentId) && !string.IsNullOrEmpty(item.OptionId) && item.Level > 0 &&
                !string.IsNullOrEmpty(item.Profile) && item.Profile != item.FromProfile);

        internal override FineRoomContentIntent Copy() => JsonUtility.FromJson<FineRoomRosterIntent>(JsonUtility.ToJson(this));

        internal static FineRoomRosterIntent From(FineRoomContentIntent change) =>
            JsonUtility.FromJson<FineRoomRosterIntent>(JsonUtility.ToJson(change));

        // The plainest kind that holds this change, so that every change has one encoding.
        internal FineRoomContentIntent Plain() => HasRosterWork ? this :
            Returns?.Length + Redeployments?.Length > 0 || !string.IsNullOrEmpty(RemovalIdentity)
                ? JsonUtility.FromJson<FineRoomCustodyIntent>(JsonUtility.ToJson(this))
                : JsonUtility.FromJson<FineRoomContentIntent>(JsonUtility.ToJson(this));
    }

    // One or more changes of which at least one holds roster work. Drafts without it keep their published bytes.
    [Serializable]
    internal sealed class FineRoomRosterJournal
    {
        public int FormatVersion;
        public string DraftId, BaselineFingerprint, RuleIdentity;
        public long PrefixSequence;
        public FineRoomRosterIntent[] RosterChanges;

        internal static bool Holds(DungeonDraftCommand[] commands) => commands.Any(command => command?.FineRoomContent is FineRoomRosterIntent);

        internal static FineRoomRosterJournal From(DungeonDraftJournal value) => new FineRoomRosterJournal {
            FormatVersion = value.FormatVersion, DraftId = value.DraftId, BaselineFingerprint = value.BaselineFingerprint,
            RuleIdentity = value.RuleIdentity, PrefixSequence = value.PrefixSequence,
            RosterChanges = value.Commands.Select(command => FineRoomRosterIntent.From(command.FineRoomContent)).ToArray()
        };

        internal DungeonDraftJournal Expand()
        {
            if (RosterChanges?.Any(change => change?.HasRosterWork == true) != true) throw new ArgumentException();
            return new DungeonDraftJournal {
                FormatVersion = FormatVersion, DraftId = DraftId, BaselineFingerprint = BaselineFingerprint, RuleIdentity = RuleIdentity,
                PrefixSequence = PrefixSequence, Commands = RosterChanges.Select((change, index) => change?.Plain().Command(index + 1L)).ToArray()
            };
        }
    }

    [Serializable]
    internal sealed class FineRoomRosterCandidate
    {
        public int Version;
        public string DraftId, Baseline;
        public long Sequence;
        public string PredecessorCommit;
        public int JournalFormatVersion;
        public string RuleIdentity;
        public FineRoomRosterIntent Roster;

        internal static FineRoomRosterCandidate From(DungeonDraftCandidate value, FineRoomRosterIntent roster) => new FineRoomRosterCandidate {
            Version = value.Version, DraftId = value.DraftId, Baseline = value.Baseline, Sequence = value.Sequence,
            PredecessorCommit = value.PredecessorCommit, JournalFormatVersion = value.JournalFormatVersion,
            RuleIdentity = value.RuleIdentity, Roster = roster
        };

        internal DungeonDraftCandidate Expand()
        {
            if (Roster?.HasRosterWork != true) throw new ArgumentException();
            return new DungeonDraftCandidate {
                Version = Version, DraftId = DraftId, Baseline = Baseline, Sequence = Sequence,
                PredecessorCommit = PredecessorCommit, JournalFormatVersion = JournalFormatVersion, RuleIdentity = RuleIdentity,
                Commands = new[] { Roster.Command(Sequence) }
            };
        }
    }

    // One step of building: exactly one placed room, inserted room or route change, as the drafts of the current game hold it.
    [Serializable]
    internal sealed class FineBuildingIntent
    {
        public DungeonDraftIndependentRoomPlacement[] Placements = Array.Empty<DungeonDraftIndependentRoomPlacement>();
        public DungeonDraftRouteInsertion[] Insertions = Array.Empty<DungeonDraftRouteInsertion>();
        public StructuralRouteRenovation[] Renovations = Array.Empty<StructuralRouteRenovation>();
        public DungeonDraftConstruction[] Constructions = Array.Empty<DungeonDraftConstruction>();

        internal bool HasExactPayload => Placements != null && Insertions != null && Renovations != null && Constructions != null &&
            Placements.Length + Insertions.Length + Renovations.Length + Constructions.Length == 1 && Step().HasExactPayload;

        internal string FloorInstanceId => Constructions.Length == 1 ? Constructions[0].Placement?.FloorInstanceId : Placements.Length == 1 ?
            Placements[0].Request.FloorInstanceId : Insertions.Length == 1 ? Insertions[0].Request.FloorInstanceId : Renovations[0].FloorInstanceId;

        internal static FineBuildingIntent From(DungeonDraftCommand step)
        {
            if (step?.HasExactPayload != true || step.Kind != DungeonDraftCommandKind.IndependentRoomPlacement &&
                step.Kind != DungeonDraftCommandKind.RouteInsertion && step.Kind != DungeonDraftCommandKind.RouteRenovation &&
                step.Kind != DungeonDraftCommandKind.RoomConstruction)
                throw new ArgumentException(TransactionalDungeonDraft.InvalidReason);
            return new FineBuildingIntent { Placements = step.IndependentRoomPlacements, Insertions = step.RouteInsertions,
                Renovations = step.RouteRenovations, Constructions = step.RoomConstructions }.Copy();
        }

        // The same step for the building draft of the current game, whose rules decide about it.
        internal DungeonDraftCommand Step() => new DungeonDraftCommand {
            Sequence = 1, Kind = Placements.Length == 1 ? DungeonDraftCommandKind.IndependentRoomPlacement :
                Insertions.Length == 1 ? DungeonDraftCommandKind.RouteInsertion : Renovations.Length == 1 ?
                DungeonDraftCommandKind.RouteRenovation : DungeonDraftCommandKind.RoomConstruction,
            IndependentRoomPlacements = Placements, RouteInsertions = Insertions, RouteRenovations = Renovations, RoomConstructions = Constructions
        };

        internal FineBuildingIntent Copy() => JsonUtility.FromJson<FineBuildingIntent>(JsonUtility.ToJson(this));

        internal DungeonDraftCommand Command(long sequence) =>
            new DungeonDraftCommand { Kind = DungeonDraftCommandKind.FineBuilding, FineBuilding = this, Sequence = sequence };
    }

    // Exactly one of both.
    [Serializable]
    internal sealed class FineDraftStep
    {
        public FineBuildingIntent[] Building = Array.Empty<FineBuildingIntent>();
        public FineRoomRosterIntent[] Content = Array.Empty<FineRoomRosterIntent>();

        internal static FineDraftStep From(DungeonDraftCommand command) => command.Kind == DungeonDraftCommandKind.FineBuilding
            ? new FineDraftStep { Building = new[] { command.FineBuilding } }
            : new FineDraftStep { Content = new[] { FineRoomRosterIntent.From(command.FineRoomContent) } };

        internal DungeonDraftCommand Expand(long sequence)
        {
            if (Building == null || Content == null || Building.Length + Content.Length != 1) throw new ArgumentException();
            return Building.Length == 1 ? Building[0]?.Command(sequence) : Content[0]?.Plain().Command(sequence);
        }
    }

    // Building and room changes in the order the player made them. Drafts without building keep their published bytes.
    [Serializable]
    internal sealed class FineBuildingJournal
    {
        public int FormatVersion;
        public string DraftId, BaselineFingerprint, RuleIdentity;
        public long PrefixSequence;
        public FineDraftStep[] Steps;

        internal static bool Holds(DungeonDraftCommand[] commands) =>
            commands.Any(command => command?.Kind == DungeonDraftCommandKind.FineBuilding);

        internal static FineBuildingJournal From(DungeonDraftJournal value) => new FineBuildingJournal {
            FormatVersion = value.FormatVersion, DraftId = value.DraftId, BaselineFingerprint = value.BaselineFingerprint,
            RuleIdentity = value.RuleIdentity, PrefixSequence = value.PrefixSequence, Steps = value.Commands.Select(FineDraftStep.From).ToArray()
        };

        internal DungeonDraftJournal Expand()
        {
            if (Steps?.Any(step => step?.Building?.Length > 0) != true) throw new ArgumentException();
            return new DungeonDraftJournal {
                FormatVersion = FormatVersion, DraftId = DraftId, BaselineFingerprint = BaselineFingerprint, RuleIdentity = RuleIdentity,
                PrefixSequence = PrefixSequence, Commands = Steps.Select((step, index) => step.Expand(index + 1L)).ToArray()
            };
        }
    }

    [Serializable]
    internal sealed class FineBuildingCandidate
    {
        public int Version;
        public string DraftId, Baseline;
        public long Sequence;
        public string PredecessorCommit;
        public int JournalFormatVersion;
        public string RuleIdentity;
        public FineBuildingIntent Building;

        internal static FineBuildingCandidate From(DungeonDraftCandidate value) => new FineBuildingCandidate {
            Version = value.Version, DraftId = value.DraftId, Baseline = value.Baseline, Sequence = value.Sequence,
            PredecessorCommit = value.PredecessorCommit, JournalFormatVersion = value.JournalFormatVersion,
            RuleIdentity = value.RuleIdentity, Building = value.Commands.Single().FineBuilding
        };

        internal DungeonDraftCandidate Expand() => new DungeonDraftCandidate {
            Version = Version, DraftId = DraftId, Baseline = Baseline, Sequence = Sequence,
            PredecessorCommit = PredecessorCommit, JournalFormatVersion = JournalFormatVersion, RuleIdentity = RuleIdentity,
            Commands = new[] { Building?.Command(Sequence) }
        };
    }

    // A separate typed variant preserves the already-published acquisition and move bytes.
    [Serializable]
    internal sealed class FineRoomCustodyJournal
    {
        public int FormatVersion;
        public string DraftId, BaselineFingerprint, RuleIdentity;
        public long PrefixSequence;
        public FineRoomCustodyIntent Custody;

        internal static FineRoomCustodyJournal From(DungeonDraftJournal value, FineRoomCustodyIntent custody) => new FineRoomCustodyJournal {
            FormatVersion = value.FormatVersion, DraftId = value.DraftId, BaselineFingerprint = value.BaselineFingerprint,
            RuleIdentity = value.RuleIdentity, PrefixSequence = value.PrefixSequence, Custody = custody
        };

        internal DungeonDraftJournal Expand() => new DungeonDraftJournal {
            FormatVersion = FormatVersion, DraftId = DraftId, BaselineFingerprint = BaselineFingerprint,
            RuleIdentity = RuleIdentity, PrefixSequence = PrefixSequence, Commands = new[] { Custody?.Command(PrefixSequence) }
        };
    }

    [Serializable]
    internal sealed class FineRoomCustodyCandidate
    {
        public int Version;
        public string DraftId, Baseline;
        public long Sequence;
        public string PredecessorCommit;
        public int JournalFormatVersion;
        public string RuleIdentity;
        public FineRoomCustodyIntent Custody;

        internal static FineRoomCustodyCandidate From(DungeonDraftCandidate value, FineRoomCustodyIntent custody) => new FineRoomCustodyCandidate {
            Version = value.Version, DraftId = value.DraftId, Baseline = value.Baseline, Sequence = value.Sequence,
            PredecessorCommit = value.PredecessorCommit, JournalFormatVersion = value.JournalFormatVersion,
            RuleIdentity = value.RuleIdentity, Custody = custody
        };

        internal DungeonDraftCandidate Expand() => new DungeonDraftCandidate {
            Version = Version, DraftId = DraftId, Baseline = Baseline, Sequence = Sequence,
            PredecessorCommit = PredecessorCommit, JournalFormatVersion = JournalFormatVersion, RuleIdentity = RuleIdentity,
            Commands = new[] { Custody?.Command(Sequence) }
        };
    }

    [Serializable]
    internal sealed class FineRoomContentJournal
    {
        public int FormatVersion;
        public string DraftId, BaselineFingerprint, RuleIdentity;
        public long PrefixSequence;
        public FineRoomContentIntent RoomContent;

        internal static FineRoomContentJournal From(DungeonDraftJournal value) => new FineRoomContentJournal {
            FormatVersion = value.FormatVersion, DraftId = value.DraftId, BaselineFingerprint = value.BaselineFingerprint,
            RuleIdentity = value.RuleIdentity, PrefixSequence = value.PrefixSequence, RoomContent = value.Commands.Single().FineRoomContent
        };

        internal DungeonDraftJournal Expand() => new DungeonDraftJournal {
            FormatVersion = FormatVersion, DraftId = DraftId, BaselineFingerprint = BaselineFingerprint,
            RuleIdentity = RuleIdentity, PrefixSequence = PrefixSequence, Commands = new[] { RoomContent?.Command(PrefixSequence) }
        };
    }

    [Serializable]
    internal sealed class FineRoomContentCandidate
    {
        public int Version;
        public string DraftId, Baseline;
        public long Sequence;
        public string PredecessorCommit;
        public int JournalFormatVersion;
        public string RuleIdentity;
        public FineRoomContentIntent RoomContent;

        internal static FineRoomContentCandidate From(DungeonDraftCandidate value) => new FineRoomContentCandidate {
            Version = value.Version, DraftId = value.DraftId, Baseline = value.Baseline, Sequence = value.Sequence,
            PredecessorCommit = value.PredecessorCommit, JournalFormatVersion = value.JournalFormatVersion,
            RuleIdentity = value.RuleIdentity, RoomContent = value.Commands.Single().FineRoomContent
        };

        internal DungeonDraftCandidate Expand() => new DungeonDraftCandidate {
            Version = Version, DraftId = DraftId, Baseline = Baseline, Sequence = Sequence,
            PredecessorCommit = PredecessorCommit, JournalFormatVersion = JournalFormatVersion, RuleIdentity = RuleIdentity,
            Commands = new[] { RoomContent?.Command(Sequence) }
        };
    }

    // Several room changes in one draft, in the order the player made them. One change keeps its own encoding above. An entry
    // without custody work is an ordinary change.
    [Serializable]
    internal sealed class FineRoomChangesJournal
    {
        public int FormatVersion;
        public string DraftId, BaselineFingerprint, RuleIdentity;
        public long PrefixSequence;
        public FineRoomCustodyIntent[] RoomChanges;

        internal static FineRoomCustodyIntent Entry(DungeonDraftCommand command)
        {
            if (command?.Kind != DungeonDraftCommandKind.FineRoomContent || !command.HasExactPayload) throw new ArgumentException();
            return JsonUtility.FromJson<FineRoomCustodyIntent>(JsonUtility.ToJson(command.FineRoomContent));
        }

        internal static FineRoomChangesJournal From(DungeonDraftJournal value) => new FineRoomChangesJournal {
            FormatVersion = value.FormatVersion, DraftId = value.DraftId, BaselineFingerprint = value.BaselineFingerprint,
            RuleIdentity = value.RuleIdentity, PrefixSequence = value.PrefixSequence, RoomChanges = value.Commands.Select(Entry).ToArray()
        };

        internal DungeonDraftJournal Expand()
        {
            if (RoomChanges == null || RoomChanges.Length < 2) throw new ArgumentException();
            return new DungeonDraftJournal {
                FormatVersion = FormatVersion, DraftId = DraftId, BaselineFingerprint = BaselineFingerprint, RuleIdentity = RuleIdentity,
                PrefixSequence = PrefixSequence, Commands = RoomChanges.Select((entry, index) =>
                    (entry.Returns.Length + entry.Redeployments.Length == 0 && string.IsNullOrEmpty(entry.RemovalIdentity)
                        ? new FineRoomContentIntent { FloorInstanceId = entry.FloorInstanceId, PriceIdentity = entry.PriceIdentity,
                            Purchases = entry.Purchases, Moves = entry.Moves } : entry).Command(index + 1L)).ToArray()
            };
        }
    }

    [Serializable]
    internal sealed class FineStarterIntent
    {
        public StructuralRouteRenovation[] Route;

        internal bool HasExactPayload => Route?.Length > 0 &&
            Route[0]?.Kind == StructuralRouteRenovationKind.Reset && Route.All(action => action?.HasExactPayload == true) &&
            Route.Skip(1).All(action => action.Kind == StructuralRouteRenovationKind.MoveStructure ||
                action.Kind == StructuralRouteRenovationKind.Connect);

        internal FineStarterIntent Copy() => JsonUtility.FromJson<FineStarterIntent>(JsonUtility.ToJson(this));
    }

    [Serializable]
    internal sealed class FineFloorLayoutIntent
    {
        public IndependentRoomPlacementRequest Room;
        public string ExpectedRoomId;
        public StructuralRouteRenovation[] Route;

        internal bool HasExactPayload => Room != null && string.IsNullOrEmpty(Room.ExistingDraftRoomId) &&
            !string.IsNullOrEmpty(Room.FloorInstanceId) && !string.IsNullOrEmpty(Room.RoomDefinitionId) &&
            !string.IsNullOrEmpty(ExpectedRoomId) && Route?.Length > 0 &&
            Route.All(action => action?.HasExactPayload == true && action.FloorInstanceId == Room.FloorInstanceId &&
                (action.Kind == StructuralRouteRenovationKind.MoveStructure || action.Kind == StructuralRouteRenovationKind.Connect));

        internal FineFloorLayoutIntent Copy() => JsonUtility.FromJson<FineFloorLayoutIntent>(JsonUtility.ToJson(this));

        internal DungeonDraftCommand Command(long sequence) =>
            new DungeonDraftCommand { Kind = DungeonDraftCommandKind.FineFloorLayout, FineFloorLayout = this, Sequence = sequence };
    }

    [Serializable]
    internal sealed class FineFloorLayoutJournal
    {
        public int FormatVersion;
        public string DraftId, BaselineFingerprint, RuleIdentity;
        public long PrefixSequence;
        public FineFloorLayoutIntent FloorLayout;

        internal static FineFloorLayoutJournal From(DungeonDraftJournal value) => new FineFloorLayoutJournal {
            FormatVersion = value.FormatVersion, DraftId = value.DraftId, BaselineFingerprint = value.BaselineFingerprint,
            RuleIdentity = value.RuleIdentity, PrefixSequence = value.PrefixSequence, FloorLayout = value.Commands.Single().FineFloorLayout
        };

        internal DungeonDraftJournal Expand() => new DungeonDraftJournal {
            FormatVersion = FormatVersion, DraftId = DraftId, BaselineFingerprint = BaselineFingerprint,
            RuleIdentity = RuleIdentity, PrefixSequence = PrefixSequence, Commands = new[] { FloorLayout.Command(PrefixSequence) }
        };
    }

    [Serializable]
    internal sealed class FineFloorLayoutCandidate
    {
        public int Version;
        public string DraftId, Baseline;
        public long Sequence;
        public string PredecessorCommit;
        public int JournalFormatVersion;
        public string RuleIdentity;
        public FineFloorLayoutIntent FloorLayout;

        internal static FineFloorLayoutCandidate From(DungeonDraftCandidate value) => new FineFloorLayoutCandidate {
            Version = value.Version, DraftId = value.DraftId, Baseline = value.Baseline, Sequence = value.Sequence,
            PredecessorCommit = value.PredecessorCommit, JournalFormatVersion = value.JournalFormatVersion,
            RuleIdentity = value.RuleIdentity, FloorLayout = value.Commands.Single().FineFloorLayout
        };

        internal DungeonDraftCandidate Expand() => new DungeonDraftCandidate {
            Version = Version, DraftId = DraftId, Baseline = Baseline, Sequence = Sequence, PredecessorCommit = PredecessorCommit,
            JournalFormatVersion = JournalFormatVersion, RuleIdentity = RuleIdentity, Commands = new[] { FloorLayout.Command(Sequence) }
        };
    }

    // One atomic starter command. The existing reposition-only and empty
    // prefixes retain their exact journal 11 and record 10 encodings.
    [Serializable]
    internal sealed class FineStarterDraftJournal
    {
        public int FormatVersion;
        public string DraftId, BaselineFingerprint, RuleIdentity;
        public long PrefixSequence;
        public FineStarterIntent Starter;

        internal static FineStarterDraftJournal From(DungeonDraftJournal journal) => new FineStarterDraftJournal {
            FormatVersion = journal.FormatVersion, DraftId = journal.DraftId, BaselineFingerprint = journal.BaselineFingerprint,
            RuleIdentity = journal.RuleIdentity, PrefixSequence = journal.PrefixSequence, Starter = journal.Commands.Single().FineStarter
        };

        internal DungeonDraftJournal Expand() => new DungeonDraftJournal {
            FormatVersion = FormatVersion, DraftId = DraftId, BaselineFingerprint = BaselineFingerprint,
            RuleIdentity = RuleIdentity, PrefixSequence = PrefixSequence, Commands = new[] { Command(Starter, PrefixSequence) }
        };

        internal static DungeonDraftCommand Command(FineStarterIntent starter, long sequence) =>
            new DungeonDraftCommand { Kind = DungeonDraftCommandKind.FineStarter, FineStarter = starter, Sequence = sequence };
    }

    [Serializable]
    internal sealed class FineStarterDraftCandidate
    {
        public int Version;
        public string DraftId, Baseline;
        public long Sequence;
        public string PredecessorCommit;
        public int JournalFormatVersion;
        public string RuleIdentity;
        public FineStarterIntent Starter;

        internal static FineStarterDraftCandidate From(DungeonDraftCandidate value) => new FineStarterDraftCandidate {
            Version = value.Version, DraftId = value.DraftId, Baseline = value.Baseline, Sequence = value.Sequence,
            PredecessorCommit = value.PredecessorCommit, JournalFormatVersion = value.JournalFormatVersion,
            RuleIdentity = value.RuleIdentity, Starter = value.Commands.Single().FineStarter
        };

        internal DungeonDraftCandidate Expand() => new DungeonDraftCandidate {
            Version = Version, DraftId = DraftId, Baseline = Baseline, Sequence = Sequence,
            PredecessorCommit = PredecessorCommit, JournalFormatVersion = JournalFormatVersion, RuleIdentity = RuleIdentity,
            Commands = new[] { FineStarterDraftJournal.Command(Starter, Sequence) }
        };
    }

    // An acknowledged intent is evidence of an edit, not authority to mutate
    // placement or economics. Canonical Save Changes must revalidate it.
    [Serializable]
    internal sealed class FineDraftReposition
    {
        public string FloorInstanceId, AssignmentId;
        public FineDraftLocation Source, Destination;

        internal bool HasExactPayload => !string.IsNullOrWhiteSpace(FloorInstanceId) &&
            !string.IsNullOrWhiteSpace(AssignmentId) && Source?.HasExactPayload == true &&
            Destination?.HasExactPayload == true;

        internal FineDraftReposition Copy() => new FineDraftReposition
        {
            FloorInstanceId = FloorInstanceId, AssignmentId = AssignmentId,
            Source = Source?.Copy(), Destination = Destination?.Copy()
        };
    }

    [Serializable]
    internal sealed class FineDraftLocation
    {
        public string RoomInstanceId, EdgeId, EdgeLineage;
        public int Segment, X, Y, QuarterTurns;

        internal bool HasExactPayload => X >= 0 && Y >= 0 && QuarterTurns >= 0 && QuarterTurns < 4 &&
            (!string.IsNullOrWhiteSpace(RoomInstanceId)
                ? string.IsNullOrEmpty(EdgeId) && string.IsNullOrEmpty(EdgeLineage) && Segment == -1
                : string.IsNullOrEmpty(RoomInstanceId) && !string.IsNullOrWhiteSpace(EdgeId) &&
                    EdgeLineage?.Length == 64 && EdgeLineage.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f') &&
                    Segment >= 0 && X < FineProjection.Scale && Y < FineProjection.Scale);

        internal FineDraftLocation Copy() => (FineDraftLocation)MemberwiseClone();
    }

    [Serializable]
    internal sealed class FineDraftCommandRecord
    {
        public long Sequence;
        public FineDraftReposition Reposition;

        internal static FineDraftCommandRecord From(DungeonDraftCommand value)
        {
            if (value.Kind != DungeonDraftCommandKind.FineReposition || !value.HasExactPayload)
                throw new ArgumentException();
            return new FineDraftCommandRecord { Sequence = value.Sequence, Reposition = value.FineReposition };
        }

        internal DungeonDraftCommand Expand() => new DungeonDraftCommand
        {
            Sequence = Sequence, Kind = DungeonDraftCommandKind.FineReposition, FineReposition = Reposition
        };
    }

    [Serializable]
    internal sealed class FineDraftJournalRecord
    {
        public int FormatVersion;
        public string DraftId, BaselineFingerprint, RuleIdentity;
        public long PrefixSequence;
        public FineDraftCommandRecord[] Commands;

        internal static FineDraftJournalRecord From(DungeonDraftJournal value) => new FineDraftJournalRecord
        {
            FormatVersion = value.FormatVersion, DraftId = value.DraftId,
            BaselineFingerprint = value.BaselineFingerprint, RuleIdentity = value.RuleIdentity,
            PrefixSequence = value.PrefixSequence, Commands = value.Commands.Select(FineDraftCommandRecord.From).ToArray()
        };

        internal DungeonDraftJournal Expand() => new DungeonDraftJournal
        {
            FormatVersion = FormatVersion, DraftId = DraftId, BaselineFingerprint = BaselineFingerprint,
            RuleIdentity = RuleIdentity, PrefixSequence = PrefixSequence,
            Commands = Commands?.Select(command => command?.Expand()).ToArray()
        };
    }

    [Serializable]
    internal sealed class FineDraftCandidateRecord
    {
        public int Version;
        public string DraftId, Baseline;
        public long Sequence;
        public string PredecessorCommit;
        public int JournalFormatVersion;
        public string RuleIdentity;
        public FineDraftCommandRecord[] Commands;

        internal static FineDraftCandidateRecord From(DungeonDraftCandidate value) => new FineDraftCandidateRecord
        {
            Version = value.Version, DraftId = value.DraftId, Baseline = value.Baseline, Sequence = value.Sequence,
            PredecessorCommit = value.PredecessorCommit, JournalFormatVersion = value.JournalFormatVersion,
            RuleIdentity = value.RuleIdentity, Commands = value.Commands.Select(FineDraftCommandRecord.From).ToArray()
        };

        internal DungeonDraftCandidate Expand() => new DungeonDraftCandidate
        {
            Version = Version, DraftId = DraftId, Baseline = Baseline, Sequence = Sequence,
            PredecessorCommit = PredecessorCommit, JournalFormatVersion = JournalFormatVersion,
            RuleIdentity = RuleIdentity, Commands = Commands?.Select(command => command?.Expand()).ToArray()
        };
    }
}
