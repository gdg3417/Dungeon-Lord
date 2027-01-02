using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Nonpublishable foreground execution over validated starter content.
    // Expeditions share one exact clock and one set of canonical domain owners.
    internal sealed partial class FineDetachedForeground
    {
        private const string Invalid = "fine.foreground.unproven";
        private const string Unsupported = "fine.foreground.unsupported_slice";
        private static string ManifestSha256 => FineSuccessorRegistry.ManifestSha256;
        private const string Executable = FineSuccessorRegistry.Executable;

        internal readonly struct Address
        {
            internal readonly string Assignment;
            internal readonly FineCell RoomLocal;
            internal readonly CardinalOrientation Orientation;
            internal readonly int? Segment;

            internal Address(string assignment, FineCell local, CardinalOrientation orientation, int? segment = null)
            {
                Assignment = assignment;
                RoomLocal = local;
                Orientation = orientation;
                Segment = segment;
            }

            internal bool SameAs(Address other) => Assignment == other.Assignment && RoomLocal.Equals(other.RoomLocal) &&
                Orientation == other.Orientation && Segment == other.Segment;
        }

        [Serializable]
        internal sealed class Row
        {
            public string Id = null, Kind = null, ProfileId = null;
            public int[] Values = null;
        }

        [Serializable]
        internal sealed class Manifest
        {
            public Row[] Rows = null;
        }

        private sealed class Deployment
        {
            internal readonly CapturedTrap Owner;
            internal readonly FineTrapTrigger Trigger;

            internal Deployment(CapturedTrap owner, FineTrapTrigger trigger)
            {
                Owner = owner;
                Trigger = trigger;
            }
        }

        // Unity's run-history projection omits transient admitted roster and
        // active-mana evidence. Keep their immutable causal receipt on the cut.
        private sealed class Defender
        {
            internal readonly string Assignment, Option, Station;
            internal readonly FineCell Anchor;
            internal readonly FineMask Mask;
            internal readonly int Speed, Orientation;
            internal readonly long Order;

            internal Defender(string assignment, string option, string station, FineCell[] cells, int speed,
                CardinalOrientation orientation, long order)
            {
                Assignment = assignment;
                Option = option;
                Station = station;
                Anchor = new FineCell(cells.Min(cell => cell.X), cells.Min(cell => cell.Y));
                Mask = new FineMask(cells.Select(cell => new FineCell(cell.X - Anchor.X, cell.Y - Anchor.Y)));
                Speed = speed;
                Orientation = (int)orientation * 2;
                Order = order;
            }
        }

        private sealed class LootNode
        {
            internal readonly string Assignment, Option, Container, Identity;
            internal readonly HashSet<FineCell> Cells;

            internal LootNode(string assignment, string option, string container, string identity, IEnumerable<FineCell> cells)
            {
                Assignment = assignment;
                Option = option;
                Container = container;
                Identity = identity;
                Cells = new HashSet<FineCell>(cells);
            }
        }

        internal sealed class TerminalReceipt
        {
            internal readonly FineOuterTime At;
            internal readonly string RunId;
            internal readonly string Reason;
            internal readonly RunActiveManaReport Mana;
            internal readonly int GeneratedLoot, ExtractedLoot;
            internal readonly bool Success;
            internal readonly IReadOnlyList<(int Floor, int Room, bool Cleared)> Rooms;
            internal readonly IReadOnlyList<(string Floor, string Next, bool Descend)> Transitions;
            internal readonly IReadOnlyList<(string Branch, bool Traversed, bool Returned)> Branches;
            internal readonly IReadOnlyList<string> ActivatedTrapAssignments;
            // Why the party went on or left. The screens tell it until the game is closed, as in the current game.
            internal readonly FloorTransitionEvidence[] Decisions = Array.Empty<FloorTransitionEvidence>();
            internal readonly RunTrapResult[] Traps = Array.Empty<RunTrapResult>(); // The same for what each trap did.
            private readonly string evidenceIdentity;
            internal readonly IReadOnlyList<(string Id, int Level, bool Elite, int MaxHealth, int Health)> Roster;

            internal TerminalReceipt(FineOuterTime at, RunOutcomeRecord outcome, RunActiveManaReport mana,
                IEnumerable<string> activatedTraps, RunTrapResult[] traps)
            {
                Traps = traps;
                At = at;
                RunId = outcome.RunId;
                Reason = outcome.ReasonKey;
                Decisions = outcome.FloorTransitions;
                Mana = mana;
                ActivatedTrapAssignments = Array.AsReadOnly(activatedTraps.ToArray());
                Success = outcome.Success;
                Rooms = Array.AsReadOnly(outcome.RoomResolutions.Select(room => (room.FloorIndex, room.RoomIndex, room.Cleared)).ToArray());
                Transitions = Array.AsReadOnly(outcome.FloorTransitions.Select(floor =>
                    (floor.CurrentFloorInstanceId, floor.NextFloorInstanceId, floor.Descend)).ToArray());
                Branches = Array.AsReadOnly(outcome.BranchOutcomes.Select(branch => (branch.Fork.OptionalBranchId, branch.Traversed, branch.Returned)).ToArray());
                evidenceIdentity = RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(writer =>
                {
                    foreach (var floor in outcome.FloorTransitions) writer.Write(TransitionIdentity(floor));
                    foreach (var branch in outcome.BranchOutcomes)
                    {
                        writer.Write(branch.Fork.Fingerprint);
                        writer.Write(branch.Reason);
                        writer.Write(branch.Traversed); writer.Write(branch.HasSurvivingWitness);
                        writer.Write(branch.Returned);
                        writer.Write(branch.ActualIncentive);
                        writer.Write(branch.ActualDanger);
                        writer.Write(branch.GeneratedLootValue);
                        writer.Write(branch.KnowledgeOutcome ?? string.Empty);
                        writer.Write(branch.ReachedAssignments.Length);
                        foreach (var assignment in branch.ReachedAssignments) writer.Write(assignment);
                    }
                }));
                GeneratedLoot = outcome.LootSummary?.TotalGeneratedWorldValue ?? 0;
                ExtractedLoot = outcome.LootExtractionSummary?.TotalExtractedWorldValue ?? 0;
                Roster = Array.AsReadOnly(outcome.Party.Members.Select(member =>
                    (CombatC0Kernel.MemberId(outcome.Party, member.MemberOrdinal), member.Level,
                        member.IsElite, member.MaxHealth, member.CurrentHealth)).ToArray());
            }

            // Exact restoration of a retained receipt from a verified root.
            private TerminalReceipt(FineOuterTime at, string runId, string reason, RunActiveManaReport mana, int generated,
                int extracted, bool success, (int, int, bool)[] rooms, (string, string, bool)[] transitions,
                (string, bool, bool)[] branches, string[] activated, string evidence, (string, int, bool, int, int)[] roster)
            {
                At = at; RunId = runId; Reason = reason; Mana = mana; GeneratedLoot = generated; ExtractedLoot = extracted;
                Success = success; Rooms = Array.AsReadOnly(rooms); Transitions = Array.AsReadOnly(transitions);
                Branches = Array.AsReadOnly(branches); ActivatedTrapAssignments = Array.AsReadOnly(activated);
                evidenceIdentity = evidence; Roster = Array.AsReadOnly(roster);
            }

            internal void WriteRoot(BinaryWriter writer)
            {
                WriteFineTime(writer, At);
                RunCheckpointCodec.Text(writer, RunId); RunCheckpointCodec.Text(writer, Reason);
                writer.Write(Success); RunCheckpointCodec.Text(writer, evidenceIdentity);
                writer.Write(GeneratedLoot); writer.Write(ExtractedLoot);
                writer.Write(Mana.DeathMana); writer.Write(Mana.AdventurerSpillMana); writer.Write(Mana.MonsterSpillMana);
                writer.Write(Mana.WalletBefore); writer.Write(Mana.WalletAfter);
                writer.Write(Rooms.Count);
                foreach (var entry in Rooms) { writer.Write(entry.Floor); writer.Write(entry.Room); writer.Write(entry.Cleared); }
                writer.Write(Transitions.Count);
                foreach (var entry in Transitions)
                {
                    RunCheckpointCodec.Text(writer, entry.Floor); RunCheckpointCodec.Text(writer, entry.Next);
                    writer.Write(entry.Descend);
                }
                writer.Write(Branches.Count);
                foreach (var entry in Branches)
                { RunCheckpointCodec.Text(writer, entry.Branch); writer.Write(entry.Traversed); writer.Write(entry.Returned); }
                writer.Write(ActivatedTrapAssignments.Count);
                foreach (string assignment in ActivatedTrapAssignments) RunCheckpointCodec.Text(writer, assignment);
                writer.Write(Roster.Count);
                foreach (var member in Roster)
                {
                    RunCheckpointCodec.Text(writer, member.Id); writer.Write(member.Level); writer.Write(member.Elite);
                    writer.Write(member.MaxHealth); writer.Write(member.Health);
                }
            }

            internal static TerminalReceipt ReadRoot(BinaryReader reader, int maximum)
            {
                var at = ReadFineTime(reader);
                string run = RunCheckpointCodec.Text(reader), reason = RunCheckpointCodec.Text(reader);
                bool success = RunCheckpointCodec.Flag(reader);
                string evidence = RunCheckpointCodec.Text(reader);
                int generated = reader.ReadInt32(), extracted = reader.ReadInt32();
                var mana = new RunActiveManaReport(reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble(),
                    reader.ReadDouble(), reader.ReadDouble());
                var rooms = new (int, int, bool)[RootCount(reader, maximum)];
                for (int i = 0; i < rooms.Length; i++) rooms[i] = (reader.ReadInt32(), reader.ReadInt32(), RunCheckpointCodec.Flag(reader));
                var transitions = new (string, string, bool)[RootCount(reader, maximum)];
                for (int i = 0; i < transitions.Length; i++)
                    transitions[i] = (RunCheckpointCodec.Text(reader), RunCheckpointCodec.Text(reader), RunCheckpointCodec.Flag(reader));
                var branches = new (string, bool, bool)[RootCount(reader, maximum)];
                for (int i = 0; i < branches.Length; i++)
                    branches[i] = (RunCheckpointCodec.Text(reader), RunCheckpointCodec.Flag(reader), RunCheckpointCodec.Flag(reader));
                var activated = new string[RootCount(reader, maximum)];
                for (int i = 0; i < activated.Length; i++) activated[i] = RunCheckpointCodec.Text(reader);
                var roster = new (string, int, bool, int, int)[RootCount(reader, maximum)];
                for (int i = 0; i < roster.Length; i++)
                    roster[i] = (RunCheckpointCodec.Text(reader), reader.ReadInt32(), RunCheckpointCodec.Flag(reader),
                        reader.ReadInt32(), reader.ReadInt32());
                if (!at.IsInitialized || string.IsNullOrEmpty(run) || string.IsNullOrEmpty(evidence)) throw new InvalidDataException(RootInvalid);
                return new TerminalReceipt(at, run, reason, mana, generated, extracted, success, rooms, transitions,
                    branches, activated, evidence, roster);
            }

            internal bool SameRoot(TerminalReceipt other) => other != null &&
                RunCheckpointCodec.Bytes(WriteRoot).AsSpan().SequenceEqual(RunCheckpointCodec.Bytes(other.WriteRoot));

            internal void WriteCanonicalProjection(BinaryWriter writer)
            {
                WriteFineTime(writer, At);
                writer.Write(RunId); writer.Write(Reason); writer.Write(Success); writer.Write(evidenceIdentity);
                writer.Write(GeneratedLoot); writer.Write(ExtractedLoot);
                writer.Write(Mana.DeathMana); writer.Write(Mana.AdventurerSpillMana); writer.Write(Mana.MonsterSpillMana);
                writer.Write(Mana.WalletBefore); writer.Write(Mana.WalletAfter);
                writer.Write(Rooms.Count);
                foreach (var entry in Rooms)
                { writer.Write(entry.Floor); writer.Write(entry.Room); writer.Write(entry.Cleared); }
                writer.Write(ActivatedTrapAssignments.Count);
                foreach (string assignment in ActivatedTrapAssignments) writer.Write(assignment);
                writer.Write(Roster.Count);
                foreach (var member in Roster)
                {
                    writer.Write(member.Id); writer.Write(member.Level); writer.Write(member.Elite);
                    writer.Write(member.MaxHealth); writer.Write(member.Health);
                }
            }

            internal bool SameAs(TerminalReceipt other) => other != null && At.Equals(other.At) &&
                RunId == other.RunId && Reason == other.Reason && GeneratedLoot == other.GeneratedLoot &&
                ActivatedTrapAssignments.SequenceEqual(other.ActivatedTrapAssignments) &&
                Success == other.Success && evidenceIdentity == other.evidenceIdentity && Rooms.SequenceEqual(other.Rooms) &&
                ExtractedLoot == other.ExtractedLoot && Roster.SequenceEqual(other.Roster) &&
                Mana.DeathMana == other.Mana.DeathMana && Mana.AdventurerSpillMana == other.Mana.AdventurerSpillMana &&
                Mana.MonsterSpillMana == other.Mana.MonsterSpillMana && Mana.WalletBefore == other.Mana.WalletBefore &&
                Mana.WalletAfter == other.Mana.WalletAfter;
        }

        private static string TransitionIdentity(FloorTransitionEvidence floor) => floor == null ? string.Empty :
            RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(writer =>
            {
                writer.Write(floor.RunId);
                writer.Write(floor.CurrentFloorInstanceId);
                writer.Write(floor.NextFloorInstanceId ?? string.Empty);
                writer.Write(floor.Reason);
                writer.Write(floor.Descend);
                writer.Write(floor.ExpectedSurvivability);
                writer.Write(floor.PartyMinimum);
                writer.Write(floor.Appeal);
                writer.Write(floor.Roll ?? -1);
                writer.Write(floor.Likelihood ?? -1);
                writer.Write(floor.RewardKnown);
                writer.Write(floor.DangerKnown);
                writer.Write(floor.Uncertainty);
                writer.Write(floor.MemberHealth.Length);
                foreach (int health in floor.MemberHealth) writer.Write(health);
                writer.Write(floor.FormationOrdinals.Length);
                foreach (int ordinal in floor.FormationOrdinals) writer.Write(ordinal);
            }));

        private sealed class Visit
        {
            internal string Floor, Completion;
            internal FineFloorGeometry Geometry;
            internal PhaseFiveBRoutePlan Route;
            internal FineCell[] Entrance;
            internal Deployment[] Deployments;
            internal LootNode[] Loot;
            internal Defender[] Defenders;
            internal IReadOnlyDictionary<FineCell, int> Solid;
            internal string Identity; // Remembered by `FloorIdentity`.

            internal Dictionary<string, FineCell> Pack(IEnumerable<FineMotion.ActorDefinition> actors)
            {
                var used = new HashSet<FineCell>();
                var result = new Dictionary<string, FineCell>(StringComparer.Ordinal);
                foreach (var actor in actors)
                {
                    var anchor = Entrance.Where(cell => Geometry.Fits(actor.Mask, cell) && actor.Mask.At(cell)
                        .All(point => Geometry.Region(point) == Geometry.EntranceRegion && !used.Contains(point)))
                        .Select(cell => (FineCell?)cell).FirstOrDefault();
                    if (!anchor.HasValue) return null;
                    used.UnionWith(actor.Mask.At(anchor.Value));
                    result.Add(actor.Id, anchor.Value);
                }
                return result;
            }
        }

        private enum DefenderReport { Vacated, Present, Defeated }

        private readonly struct DefenderObservation : IEquatable<DefenderObservation>
        {
            internal readonly FineMotion.ActorDefinition Body;
            internal readonly FineOuterTime At;
            internal readonly string Profile;
            internal readonly DefenderReport Report;
            internal bool Absent => Report != DefenderReport.Present;

            internal DefenderObservation(FineMotion.ActorDefinition body, FineOuterTime at, string profile,
                DefenderReport report = DefenderReport.Present)
            {
                Body = body;
                At = at;
                Profile = profile;
                Report = report;
            }

            internal static bool Supersedes(DefenderObservation observation, DefenderObservation prior)
            {
                // "The place is empty" says something about that one place. It never cancels a sighting at another place.
                if (!observation.Body.Anchor.Equals(prior.Body.Anchor))
                {
                    if (observation.Report == DefenderReport.Vacated && prior.Report == DefenderReport.Present) return false;
                    if (observation.Report == DefenderReport.Present && prior.Report == DefenderReport.Vacated) return true;
                }
                int chronology = observation.At.CompareTo(prior.At);
                // A directly witnessed defeat follows earlier sight at the
                // same cut. Seeing a vacated footprint cannot contradict a
                // simultaneous report of the defender at another position.
                return chronology > 0 || chronology == 0 && observation.Report > prior.Report;
            }

            public bool Equals(DefenderObservation other) => At.Equals(other.At) && Profile == other.Profile &&
                Report == other.Report && Body.Id == other.Body.Id && Body.Station == other.Body.Station &&
                Body.Anchor.Equals(other.Body.Anchor) && Body.Mask.Offsets.SequenceEqual(other.Body.Mask.Offsets);
        }

        private static bool SameEntries<TKey, TValue>(Dictionary<TKey, TValue> left, Dictionary<TKey, TValue> right) =>
            left.Count == right.Count && left.All(pair => right.TryGetValue(pair.Key, out var value) &&
                EqualityComparer<TValue>.Default.Equals(pair.Value, value));

        private sealed class IndividualObservation
        {
            internal readonly HashSet<FineCell> Cells = new HashSet<FineCell>();
            internal readonly HashSet<FineCell> Corpses = new HashSet<FineCell>();
            internal readonly HashSet<(FineCell A, FineCell B)> Openings = new HashSet<(FineCell, FineCell)>();
            internal readonly Dictionary<string, DefenderObservation> Defenders =
                new Dictionary<string, DefenderObservation>(StringComparer.Ordinal);

            internal bool IsEmpty => Cells.Count == 0 && Corpses.Count == 0 && Openings.Count == 0 && Defenders.Count == 0;

            internal IndividualObservation Fork()
            {
                var clone = new IndividualObservation();
                clone.Cells.UnionWith(Cells);
                clone.Corpses.UnionWith(Corpses);
                clone.Openings.UnionWith(Openings);
                foreach (var pair in Defenders) clone.Defenders.Add(pair.Key, pair.Value);
                return clone;
            }

            internal bool SameAs(IndividualObservation other) => Cells.SetEquals(other.Cells) &&
                Corpses.SetEquals(other.Corpses) && Openings.SetEquals(other.Openings) && SameEntries(Defenders, other.Defenders);
        }

        private sealed class Expedition
        {
            internal int Sequence, FloorOrdinal;
            internal string Identity;
            internal FineOuterTime AdmittedAt, RetiredAt, TransferDue, LandedAt, MaintenanceAt;
            // When somebody of this party last did something: a step, a strike, a trap or loot. A party that can do nothing
            // waits only for a while for monsters that still walk.
            internal FineOuterTime ActiveAt;
            internal FineMotion Motion;
            internal FineActualCombat Combat;
            internal FineWithdrawal Withdrawal;
            internal FineOuterTime DecisionDue;
            internal HashSet<FineCell> Known = new HashSet<FineCell>();
            internal HashSet<(FineCell A, FineCell B)> KnownOpenings = new HashSet<(FineCell, FineCell)>();
            internal Dictionary<string, DefenderObservation> KnownDefenders =
                new Dictionary<string, DefenderObservation>(StringComparer.Ordinal);
            // What one member knows and the party does not. After an exchange that is nothing.
            internal Dictionary<string, IndividualObservation> Observations =
                new Dictionary<string, IndividualObservation>(StringComparer.Ordinal);
            // An empty list and no list mean the same, so only lists with something in them count.
            internal IEnumerable<KeyValuePair<string, IndividualObservation>> Private =>
                Observations.Where(pair => !pair.Value.IsEmpty).OrderBy(pair => pair.Key, StringComparer.Ordinal);
            internal long CommunicationEvents;

            internal IndividualObservation ObserveAs(string actor)
            {
                if (!Observations.TryGetValue(actor, out var observation))
                    Observations.Add(actor, observation = new IndividualObservation());
                return observation;
            }
            // What a member learns about a monster. It is kept only if it is newer than what the party knows.
            internal void Report(string actor, string id, DefenderObservation seen)
            {
                var local = ObserveAs(actor).Defenders;
                if (KnownDefenders.TryGetValue(id, out var shared) && !DefenderObservation.Supersedes(seen, shared)) local.Remove(id);
                else local[id] = seen;
            }

            // The map and everything that serves to find a way into the dungeon.
            internal bool HasMap => Known.Count + KnownOpenings.Count + KnownCorpses.Count + KnownDefenders.Count + Explored.Count +
                ExplorationTargets.Count != 0 || Private.Any();

            internal void ForgetMap()
            {
                Known.Clear();
                KnownOpenings.Clear();
                KnownCorpses.Clear();
                KnownDefenders.Clear();
                Observations.Clear();
                Explored.Clear();
                ExplorationTargets.Clear();
            }
            internal HashSet<(string Actor, FineCell Anchor)> Explored = new HashSet<(string, FineCell)>();
            internal long NavigationWork;
            internal Dictionary<string, FineCell> ExplorationTargets = new Dictionary<string, FineCell>(StringComparer.Ordinal);
            internal bool RetreatRequired, CombatStalled;
            // A remembered answer of `CanEngage`. It follows from the other facts, so no save holds it.
            internal (string Question, bool Possible) Engagement;
            // The same for `NothingLeft`: every cell this party can walk on, or null when a way out or loot is among them.
            internal (string Question, FineCell[] Ground) Surroundings;
            internal decimal AdventurerSpill, MonsterSpill;
            internal string LandedCondition, ActionEvidence = string.Empty;
            internal FineReturnProgress? RetreatProgress;
            internal HashSet<FineCell> KnownCorpses = new HashSet<FineCell>();
            internal long ActionCount;
            internal long? FirstRangedSpacing;
            internal ActualAdmittedRoster Roster;
            internal ActiveFloorRunSnapshot Snapshot;
            // The exact runtime and condition the snapshot was captured from.
            // They are immutable and cleared with the snapshot at settlement.
            internal byte[] AdmissionRuntime, AdmissionContinuity;
            // Where everything stood when the party came in. With the two above, the floors as this party finds them.
            internal Address[] AdmissionPlacements;
            // Those floors, compiled, and the condition of the monsters at that moment. The party plays on them until it leaves
            // the dungeon, whatever the player builds meanwhile (owner decision D1). Both follow from what is saved.
            internal Visit[] Floors;
            internal MonsterContinuityState Admitted;
            // The class or kind that a monster had when this party came in.
            internal string ProfileOf(Defender defender) => Admitted.Find(defender.Assignment).ProfileOf(defender.Option);
            internal Visit Floor => Floors[FloorOrdinal];
            // Why it came, and what it had heard of each deeper floor when it came in, the second floor first. Both depend on reports
            // that change, so the save keeps them.
            internal VisitorGoal Goal;
            internal int GoalFloor;
            internal FloorTalk[] Heard = Array.Empty<FloorTalk>();
            internal TransientDepthObjective DepthObjective;
            internal bool WaitingForVacancy, LandingBlocked;
            internal TerminalReceipt CompletedRun;
            internal FineMotion.ActorDefinition[] FinalBodies;
            internal List<(long Due, string Collector, LootNode Node)> Collections =
                new List<(long Due, string Collector, LootNode Node)>();
            internal HashSet<string> Attempted = new HashSet<string>(StringComparer.Ordinal);
            internal List<RunLootSummary> Rewards = new List<RunLootSummary>();
            internal Dictionary<string, int> Collected = new Dictionary<string, int>(StringComparer.Ordinal);
            internal HashSet<string> ReachedAssignments = new HashSet<string>(StringComparer.Ordinal);
            internal Dictionary<(int Floor, int Room), (int Entered, int? Exited, bool Clear)> Rooms =
                new Dictionary<(int, int), (int, int?, bool)>();
            internal Dictionary<(int Floor, string Branch, string Actor), (int Depth, bool Returned)> BranchVisits =
                new Dictionary<(int, string, string), (int, bool)>();
            internal List<FloorTransitionEvidence> Transitions = new List<FloorTransitionEvidence>();
            internal FloorTransitionEvidence PendingTransition;
            // One result for each trap this party met, for the screens. Nothing in play reads it and no save holds it.
            // The list is replaced as a whole, never changed.
            internal RunTrapResult[] TrapResults = Array.Empty<RunTrapResult>();
            // Who fell on this floor, as they stood. For the screens only, like the results of the traps.
            internal FineMotion.ActorDefinition[] Fallen = Array.Empty<FineMotion.ActorDefinition>();

            // Every member meets a trap for itself. The party is told once: what the trap did, or else why it did nothing.
            internal void NoteTrap(Deployment trap, TrapAuthorization result, int healthLost = 0, bool casualty = false)
            {
                int known = Array.FindIndex(TrapResults, item => item.AssignmentId == trap.Owner.AssignmentId);
                if (known >= 0 && (TrapResults[known].Activated || result != TrapAuthorization.Activated)) return;
                var note = new RunTrapResult(trap.Owner.AssignmentId, trap.Owner.OptionId, result, healthLost, casualty);
                TrapResults = TrapResults.Where((_, index) => index != known).Append(note).ToArray();
            }

            internal Expedition Fork()
            {
                var copy = (Expedition)MemberwiseClone();
                copy.Motion = Motion?.ForkCanonical();
                copy.Combat = Combat?.ForkCanonical(copy.Motion);
                copy.Withdrawal = Withdrawal?.ForkCanonical(copy.Motion);
                copy.Observations = Observations.ToDictionary(pair => pair.Key, pair => pair.Value.Fork(), StringComparer.Ordinal);
                copy.Known = new HashSet<FineCell>(Known);
                copy.KnownCorpses = new HashSet<FineCell>(KnownCorpses);
                copy.KnownOpenings = new HashSet<(FineCell A, FineCell B)>(KnownOpenings);
                copy.KnownDefenders = new Dictionary<string, DefenderObservation>(KnownDefenders, StringComparer.Ordinal);
                copy.Explored = new HashSet<(string Actor, FineCell Anchor)>(Explored);
                copy.ExplorationTargets = new Dictionary<string, FineCell>(ExplorationTargets, StringComparer.Ordinal);
                copy.Collections = new List<(long Due, string Collector, LootNode Node)>(Collections);
                copy.Attempted = new HashSet<string>(Attempted, StringComparer.Ordinal);
                copy.Rewards = new List<RunLootSummary>(Rewards);
                copy.Collected = new Dictionary<string, int>(Collected, StringComparer.Ordinal);
                copy.ReachedAssignments = new HashSet<string>(ReachedAssignments, StringComparer.Ordinal);
                copy.Rooms = new Dictionary<(int Floor, int Room), (int Entered, int? Exited, bool Clear)>(Rooms);
                copy.BranchVisits = new Dictionary<(int Floor, string Branch, string Actor), (int Depth, bool Returned)>(BranchVisits);
                copy.Transitions = new List<FloorTransitionEvidence>(Transitions);
                return copy;
            }

            internal bool SameAs(Expedition other) =>
                Sequence == other.Sequence && Identity == other.Identity && AdmittedAt.Equals(other.AdmittedAt) &&
                FloorOrdinal == other.FloorOrdinal && RetiredAt.Equals(other.RetiredAt) &&
                TransferDue.Equals(other.TransferDue) && LandedAt.Equals(other.LandedAt) && ActiveAt.Equals(other.ActiveAt) &&
                MaintenanceAt.Equals(other.MaintenanceAt) && LandedCondition == other.LandedCondition &&
                ActionEvidence == other.ActionEvidence && FirstRangedSpacing == other.FirstRangedSpacing && RetreatProgress == other.RetreatProgress &&
                ReachedAssignments.SetEquals(other.ReachedAssignments) && SameEntries(Collected, other.Collected) &&
                SameEntries(Rooms, other.Rooms) && SameEntries(BranchVisits, other.BranchVisits) &&
                Transitions.Select(TransitionIdentity).SequenceEqual(other.Transitions.Select(TransitionIdentity)) &&
                TransitionIdentity(PendingTransition) == TransitionIdentity(other.PendingTransition) &&
                KnownCorpses.SetEquals(other.KnownCorpses) && CommunicationEvents == other.CommunicationEvents &&
                Private.Select(pair => pair.Key).SequenceEqual(other.Private.Select(pair => pair.Key)) &&
                Private.All(pair => pair.Value.SameAs(other.Observations[pair.Key])) &&
                RetreatRequired == other.RetreatRequired && CombatStalled == other.CombatStalled &&
                AdventurerSpill == other.AdventurerSpill && MonsterSpill == other.MonsterSpill && ActionCount == other.ActionCount &&
                DecisionDue.Equals(other.DecisionDue) && NavigationWork == other.NavigationWork && Known.SetEquals(other.Known) &&
                KnownOpenings.SetEquals(other.KnownOpenings) && SameEntries(KnownDefenders, other.KnownDefenders) &&
                Explored.SetEquals(other.Explored) && SameEntries(ExplorationTargets, other.ExplorationTargets) &&
                (Withdrawal == null ? other.Withdrawal == null : Withdrawal.SameAs(other.Withdrawal)) &&
                (Combat == null ? other.Combat == null : other.Combat != null &&
                    Combat.CanonicalProjection().SequenceEqual(other.Combat.CanonicalProjection())) &&
                WaitingForVacancy == other.WaitingForVacancy && LandingBlocked == other.LandingBlocked &&
                SameBytes(AdmissionRuntime, other.AdmissionRuntime) && SameBytes(AdmissionContinuity, other.AdmissionContinuity) &&
                (AdmissionPlacements == null ? other.AdmissionPlacements == null : other.AdmissionPlacements != null &&
                    AdmissionPlacements.Length == other.AdmissionPlacements.Length &&
                    AdmissionPlacements.Zip(other.AdmissionPlacements, (left, right) => left.SameAs(right)).All(same => same)) &&
                (CompletedRun == null ? other.CompletedRun == null : CompletedRun.SameAs(other.CompletedRun)) &&
                Collections.Select(x => (x.Due, x.Collector, x.Node.Identity)).SequenceEqual(
                    other.Collections.Select(x => (x.Due, x.Collector, x.Node.Identity))) && Attempted.SetEquals(other.Attempted) &&
                SameBytes(FineRuntimeCodec.Rewards(Rewards, FineCodecBounds.InProcess),
                    FineRuntimeCodec.Rewards(other.Rewards, FineCodecBounds.InProcess)) &&
                (Motion == null ? other.Motion == null && SameBodies(FinalBodies, other.FinalBodies) :
                    other.Motion != null && Motion.CanonicalProjection().SequenceEqual(other.Motion.CanonicalProjection()));

            private static bool SameEntries<TKey, TValue>(Dictionary<TKey, TValue> left, Dictionary<TKey, TValue> right) =>
                left.Count == right.Count && left.All(pair =>
                    right.TryGetValue(pair.Key, out var value) && EqualityComparer<TValue>.Default.Equals(pair.Value, value));

            private static bool SameBytes(byte[] left, byte[] right) =>
                left == null ? right == null : right != null && left.AsSpan().SequenceEqual(right);

            private static bool SameBodies(FineMotion.ActorDefinition[] a, FineMotion.ActorDefinition[] b) =>
                b != null && a.Length == b.Length && a.Zip(b, (left, right) =>
                    left.Id == right.Id && left.Anchor.Equals(right.Anchor) && left.Health == right.Health &&
                    left.Visit == right.Visit && left.Orientation == right.Orientation &&
                    left.Mask.Offsets.SequenceEqual(right.Mask.Offsets)).All(equal => equal);
        }

        private sealed class State
        {
            internal FineForegroundClock Clock;
            internal TrapApparatusState Apparatus;
            internal SaveData Runtime;
            internal long TickOrdinal, FundingRevision, OpportunityOrdinal;
            internal int TerminalCount;
            internal long? NextOpportunity, LastOpportunity;
            internal SortedDictionary<int, Expedition> Expeditions = new SortedDictionary<int, Expedition>();
            internal long[] VacancyEpisodes, ConditionRevisions;
            internal (long Episode, long Funding, long Condition)[] Maintained;
            internal FineOuterTime PendingMaintenance;
            internal int MaintenanceGeneration;
            internal MonsterContinuityState Continuity;
            // Living monsters that are not at their post while nobody is on their floor: the place inside their room, and since when.
            internal SortedDictionary<string, (FineCell Place, FineOuterTime At)> Away =
                new SortedDictionary<string, (FineCell Place, FineOuterTime At)>(StringComparer.Ordinal);
            internal double RestorationSpent;
            // What adventurers tell about the dungeon. It never changes; an event replaces it.
            internal DungeonReports Reports = DungeonReports.None;
            // For the screens only. No rule reads it, no comparison counts it, and no save holds it.
            internal Sight[] Sights = Array.Empty<Sight>();

            // The same state under another clock. Only the clock may differ, so nothing else is copied; the caller
            // must not change this instance afterwards.
            internal State WithClock(FineForegroundClock clock)
            {
                var copy = (State)MemberwiseClone();
                copy.Clock = clock;
                return copy;
            }

            internal State Fork() => new State {
                Clock = Clock.Fork(), Apparatus = Apparatus, Runtime = CopyRuntime(Runtime), TickOrdinal = TickOrdinal,
                FundingRevision = FundingRevision, OpportunityOrdinal = OpportunityOrdinal, TerminalCount = TerminalCount,
                NextOpportunity = NextOpportunity, LastOpportunity = LastOpportunity,
                VacancyEpisodes = (long[])VacancyEpisodes.Clone(),
                ConditionRevisions = (long[])ConditionRevisions.Clone(),
                Maintained = ((long Episode, long Funding, long Condition)[])Maintained.Clone(),
                Expeditions = new SortedDictionary<int, Expedition>(Expeditions.ToDictionary(p => p.Key, p => p.Value.Fork())),
                PendingMaintenance = PendingMaintenance, Continuity = Continuity.Copy(),
                Away = new SortedDictionary<string, (FineCell Place, FineOuterTime At)>(Away, StringComparer.Ordinal),
                MaintenanceGeneration = MaintenanceGeneration, RestorationSpent = RestorationSpent, Reports = Reports, Sights = Sights
            };
        }

        private sealed class Transaction
        {
            internal readonly object Token = new object();
            internal readonly State Prior, Working;
            internal int Applied, Revalidated;
            internal State Validation;

            internal Transaction(State prior)
            {
                Prior = prior;
                Working = prior.Fork();
            }
        }

        private readonly struct Input
        {
            internal readonly ForegroundObservation Observation;
            internal readonly string Actor;
            internal readonly int Sequence, Dx, Dy;
            internal readonly bool ManualAdmission;

            internal Input(ForegroundObservation observation) : this() { Observation = observation; }
            internal Input(int sequence) : this() { Sequence = sequence; ManualAdmission = true; }
            internal Input(int sequence, string actor, int dx, int dy) : this()
            { Sequence = sequence; Actor = actor; Dx = dx; Dy = dy; }
        }

        private readonly DetachedCanonicalSaveSession root;
        private readonly SaveService owner;
        private readonly TimeService time;
        private readonly DetachedCanonicalSaveSession.ForegroundPredecessor lineage;
        private readonly DetachedCompleteSaveValidationResult owned;
        private readonly SaveData rootRuntime;
        private readonly DetachedCurrentTargetValidationContext validationContext;
        private readonly byte[] manifest;
        // Where everything on the open floors stands now, by assignment. The next party takes it with it.
        private Address[] placements;
        private List<Input> transcript = new List<Input>();
        private string scheduleProfile;
        private bool nativeScheduleSeeded;
        private readonly int maximumEvents;
        private readonly long tickWidth;
        private readonly RecoveryRuntimeInputs inputs;
        private readonly CanonicalPassiveManaService passive;
        // The open floors as they are now. Only admissions and the editor use them: a party has its own plan (`Expedition.Floors`),
        // and the counters are asked by floor number. `H1FineOnlyAdmissionsAndTheEditorUseThePresentFloors` counts the uses.
        private Visit[] openFloors;
        private readonly long trapInterval;
        private readonly RunSimulationService engine;
        private readonly int sequence;
        // Digest of the validated predecessor this coordinator was opened from.
        // Opportunity admissions bind it; a verified root carries it exactly.
        private readonly string opportunityPredecessor;
        // Only a native coordinator can be captured in an occupied root, so only it
        // retains the exact admission basis of each live expedition.
        private readonly bool native;
        private readonly bool admitImmediately, automaticMovement;
        private readonly FineAttackProfile vision;
        private static readonly FineCell[] Cardinal = { new FineCell(0, 1), new FineCell(1, 0), new FineCell(-1, 0), new FineCell(0, -1) };
        private static readonly IReadOnlyDictionary<FineCell, int> NoBodyOcclusion = new Dictionary<FineCell, int>();
        private readonly Row[] rows;
        private readonly int[] timing;
        private readonly SpatialSerializedInputLimits serializationLimits;
        private State confirmed;
        private bool reversePartyEnumeration;
        private Transaction current;

        private Expedition Primary => confirmed.Expeditions[sequence];
        internal FineFloorGeometry Geometry => GeometryFor(sequence);
        internal FineFloorGeometry GeometryFor(int run) => FloorOf(confirmed.Expeditions[run]).Geometry;
        internal string AdmissionIdentity => confirmed.Expeditions.TryGetValue(sequence, out var expedition) ? expedition.Identity : null;
        internal string CompletionRegion => CompletionFor(sequence);
        internal string CompletionFor(int run) => FloorOf(confirmed.Expeditions[run]).Completion;
        // A finished party has no plan any more. Its last floor is then the present one.
        private Visit FloorOf(Expedition party) => (party.Floors ?? openFloors)[party.FloorOrdinal];
        internal string OccupiedFloor => FloorFor(sequence);
        internal string FloorFor(int run) => confirmed.Expeditions.TryGetValue(run, out var expedition) &&
            !expedition.RetiredAt.IsInitialized ? expedition.Floor.Floor : null;
        internal FineOuterTime OriginFor(int run) => confirmed.Expeditions[run].AdmittedAt;
        internal FineOuterTime TransferDue => TransferDueFor(sequence);
        internal FineOuterTime TransferDueFor(int run) => confirmed.Expeditions[run].TransferDue;
        internal FineOuterTime LandedAt => Primary.LandedAt;
        internal bool LandingBlocked => Primary.LandingBlocked || Primary.WaitingForVacancy;
        internal bool WaitingForVacancy(int run) => confirmed.Expeditions[run].WaitingForVacancy;
        internal FineOuterTime RetiredAt => Primary.RetiredAt;
        internal bool Occupied => OccupiedFloor != null;
        internal long OpportunityOrdinal => confirmed.OpportunityOrdinal;
        internal long? LastOpportunity => confirmed.LastOpportunity;
        internal int NextSequence => confirmed.Runtime.runHistory.NextRunSequence;
        internal int TerminalCount => confirmed.TerminalCount;
        internal long CompletedCombatActions => Primary.ActionCount;
        internal long? NextCombatDeadline => Primary.Combat?.NextRoundAt;
        internal long NavigationWork => Primary.NavigationWork;
        internal long CommunicationEvents => Primary.CommunicationEvents;
        internal FineReturnProgress? RetreatProgress => Primary.RetreatProgress;
        internal System.Collections.Generic.IReadOnlyCollection<string> ObservedDefenders => Primary.KnownDefenders.Values
            .Where(fact => !fact.Absent).Select(fact => fact.Body.Id).ToArray();
        internal long? FirstRangedSpacing => Primary.FirstRangedSpacing;
        internal FineReturnProgress? RetreatFor(int run) => confirmed.Expeditions[run].RetreatProgress;
        internal SharedBranchKnowledgeAuthority BranchKnowledge => PhaseFiveSaveContracts.Canonicalize(confirmed.Runtime.sharedBranchKnowledge);
        internal SharedFloorKnowledgeAuthority FloorKnowledge => PhaseSixFloorKnowledge.Canonicalize(confirmed.Runtime.sharedFloorKnowledge);
        internal MonsterContinuityRecord DefenderCondition(string id) => confirmed.Continuity.Records.Single(row => row.AssignmentId == id).Copy();
        internal int CarriedLoot => Primary.Rewards.Sum(reward => reward.TotalGeneratedWorldValue);
        internal int ClearedRooms => confirmed.Runtime.runHistory.LatestOutcome?.ClearedRoomCount ?? 0;
        internal double RestorationSpent => confirmed.RestorationSpent;
        internal TerminalReceipt CompletedRun => TerminalFor(sequence);
        internal TerminalReceipt TerminalFor(int run) =>
            confirmed.Expeditions.TryGetValue(run, out var party) ? party.CompletedRun : null;
        internal double Wallet => confirmed.Runtime.structureRuntime.ManaReserve;
        internal long TotalTicks => confirmed.Runtime.totalTicks;
        internal double? PaidResearchUnits => confirmed.Runtime.researchProgress?.ProgressUnits;
        internal FineOuterTime ProcessedThrough => confirmed.Clock.ProcessedThrough;
        internal FineOuterTime AcceptedThrough => confirmed.Clock.AcceptedThrough;
        internal long? ClosedThrough => confirmed.Clock.ClosedThrough;
        // The owner-facing view reads one confirmed cut. Timed targets describe
        // accepted reservations; the committed body remains at its last pose.
        internal sealed class FloorObservation
        {
            internal FineOuterTime ProcessedAt { get; }
            internal FineOuterTime AdmittedAt { get; }
            internal int Sequence { get; }
            internal bool ProtectedRetreat { get; }
            internal bool WaitingForDestination { get; }
            internal bool LandingBlocked { get; }
            internal bool CombatPending { get; }
            internal bool CollectionPending { get; }
            internal FineReturnProgress? RetreatProgress { get; }
            internal int CarriedLoot { get; }
            internal int AdmittedMembers { get; }
            internal FineOuterTime TransferDue { get; }
            internal IReadOnlyList<(FineMotion.ActorDefinition Body, FineMotion.ObservedTransit? Transit, bool Held)> Actors { get; }
            internal IReadOnlyList<FineCell> CorpseCells { get; }
            // The player has changed this floor since the party came in. The party still walks on the floor as it was.
            internal bool ChangedSince { get; }
            // The kind of each monster that the party can meet here, by the name of its body.
            internal IReadOnlyDictionary<string, string> Monsters { get; }
            // Everybody that can be on this floor, by the name of the body, and who fell here.
            internal IReadOnlyDictionary<string, Figure> Figures { get; }
            internal IReadOnlyList<FineMotion.ActorDefinition> Fallen { get; }
            // The monsters that hit harder now, because another one helps them.
            internal IReadOnlyCollection<string> Helped { get; }
            internal IReadOnlyCollection<string> Afraid { get; }
            private readonly byte[] admission;
            private readonly Visit plan;

            // The floor as this party has it, for a view that shows it: its rooms and hallways, and where everything stood.
            internal (SavedSpatialFloor Floor, CorridorContentAssignment[] Corridors, IReadOnlyDictionary<string, IReadOnlyList<FineCell>> Footprints) AsEntered()
            {
                var runtime = ReadRuntime(admission);
                var stood = plan.Defenders.ToDictionary(item => item.Assignment, item => (IReadOnlyList<FineCell>)item.Mask.At(item.Anchor).ToArray(), StringComparer.Ordinal);
                foreach (var item in plan.Loot) stood.Add(item.Assignment, item.Cells.ToArray());
                foreach (var item in plan.Deployments) stood.Add(item.Trigger.AssignmentId, item.Trigger.Cells);
                return (runtime.validatedCanonicalSpatialState.Floors.Single(item => item.FloorInstanceId == plan.Floor),
                    runtime.corridorContent?.Assignments ?? Array.Empty<CorridorContentAssignment>(), stood);
            }

            private FloorObservation(FineOuterTime processedAt, Expedition party, bool changedSince, MonsterProgressionRules rules)
            {
                ChangedSince = changedSince;
                admission = party.AdmissionRuntime; plan = party.Floor;
                string run = RunSimulationService.RunId(party.Sequence) + "/";
                Monsters = party.Floor.Defenders.ToDictionary(defender => run + defender.Assignment, party.ProfileOf, StringComparer.Ordinal);
                ProcessedAt = processedAt;
                AdmittedAt = party.AdmittedAt;
                Sequence = party.Sequence;
                ProtectedRetreat = party.RetreatRequired;
                WaitingForDestination = party.WaitingForVacancy || party.LandingBlocked;
                LandingBlocked = party.LandingBlocked;
                CombatPending = party.Combat?.NextRoundAt.HasValue == true;
                CollectionPending = party.Collections.Count > 0;
                RetreatProgress = party.RetreatProgress;
                CarriedLoot = party.Rewards.Sum(reward => reward.TotalGeneratedWorldValue);
                AdmittedMembers = party.Roster.Members.Count;
                TransferDue = party.TransferDue;
                Actors = party.Motion.InspectPresentation(party.AdmittedAt);
                CorpseCells = party.Motion.InspectCorpseCells();
                Figures = FineDetachedForeground.Figures(party, rules);
                Fallen = party.Fallen;
                Helped = party.Combat?.Helped() ?? Array.Empty<string>();
                Afraid = party.Combat?.Afraid() ?? Array.Empty<string>();
            }

            internal static FloorObservation FromConfirmed(FineDetachedForeground owner, string floor)
            {
                var cut = owner.confirmed;
                var occupant = cut.Expeditions.Values.SingleOrDefault(party =>
                    !party.RetiredAt.IsInitialized && party.Floor.Floor == floor);
                return occupant == null ? null : new FloorObservation(cut.Clock.ProcessedThrough, occupant,
                    !owner.openFloors.Any(open => open.Floor == floor && SameFloor(open, occupant.Floor)), owner.inputs.Progression);
            }
        }

        internal FloorObservation ObserveConfirmedFloor(string floor)
        {
            if (!RootCurrent()) throw new InvalidOperationException(Invalid);
            return FloorObservation.FromConfirmed(this, floor);
        }

        internal FineMotion.ActorDefinition[] Roster => RosterFor(sequence);
        internal FineMotion.ActorDefinition[] RosterFor(int run)
        {
            var party = confirmed.Expeditions[run];
            return party.Motion?.InspectCommitted() ?? (FineMotion.ActorDefinition[])party.FinalBodies.Clone();
        }
        internal long? NextLocalDeadline => LocalDeadlineFor(sequence);
        internal long? LocalDeadlineFor(int run) => LocalDeadline(confirmed.Expeditions[run]);
        private static long? LocalDeadline(Expedition party)
        {
            long? motion = party.Motion?.NextDeadline;
            if (party.Combat?.NextRoundAt is long nextRound)
                motion = Math.Min(motion ?? long.MaxValue, nextRound);
            if (party.Collections.Count == 0) return motion;
            return Math.Min(motion ?? long.MaxValue, party.Collections[0].Due);
        }

        internal FineReachedTrap Reached => Primary.Motion?.NextTrapContact;
        internal FineTrapOutcome[] Effects => Primary.Motion?.TrapOutcomes.ToArray() ?? Array.Empty<FineTrapOutcome>();
        internal bool Ready(string assignment) => confirmed.Apparatus.IsReady(assignment);
        internal double PaymentBasis(string assignment) => confirmed.Apparatus.RefundBasis(assignment);
        internal bool CorpseAt(FineCell cell) => Primary.Motion?.HasCorpse(cell) == true;

        internal static FineDetachedForeground Open(SaveService owner, TimeService time,
            DetachedCurrentTargetValidationContext context, byte[] manifest, IEnumerable<Address> placement, bool admitImmediately, bool automaticMovement)
        {
            var root = owner.CanonicalSession;
            var owned = root.ValidateForegroundPredecessor(context, out var lineage);
            var inputs = context.RecoveryInputs;
            if (lineage?.Matches(root) != true || inputs?.Progression == null || inputs.TrapRestoration == null ||
                owned.TrapApparatus == null || !owned.LivingDungeon.IsClosed || owned.LivingDungeon.Parties.Count != 0 ||
                !CanonicalMvpRouteProjection.TryPublishValidated(owned, context.Production, out var runtime, out _))
                throw new InvalidOperationException(Invalid);
            if (manifest == null || SpatialContractSha256.Compute(manifest) != ManifestSha256)
                throw new ArgumentException("fine.foreground.unbound_content");
            var rows = JsonUtility.FromJson<Manifest>(Encoding.UTF8.GetString(manifest)).Rows;
            return new FineDetachedForeground(owner, time, root, lineage, owned, context, runtime, rows, manifest, placement, admitImmediately, automaticMovement);
        }

        // A native dungeon has no live session or observation capability here.
        // Its only starting point is an independently validated floorless primary.
        internal static FineDetachedForeground OpenNativeEmpty(DetachedCompleteSaveValidationResult genesis,
            DetachedCurrentTargetValidationContext context, byte[] manifest)
        {
            if (genesis?.FinePublication?.Sequence != 1 || genesis.State.Floors.Length != 0 ||
                !genesis.LivingDungeon.IsDormant ||
                !CanonicalMvpRouteProjection.TryPublishValidated(genesis, context.Production, out var runtime, out _))
                throw new InvalidOperationException(Invalid);
            var rows = JsonUtility.FromJson<Manifest>(Encoding.UTF8.GetString(manifest)).Rows;
            return new FineDetachedForeground(null, null, null, null, genesis, context, runtime, rows, manifest,
                Array.Empty<Address>(), admitImmediately: false, automaticMovement: true);
        }

        internal long CaptureEmptyRootFunding()
        {
            RequireIdle();
            if (openFloors.Length != 0 || confirmed.Runtime.spatialFloors.Length != 0 || nativeScheduleSeeded ||
                confirmed.Expeditions.Count != 0 || confirmed.TerminalCount != 0 || confirmed.OpportunityOrdinal != 0 ||
                confirmed.NextOpportunity.HasValue || confirmed.LastOpportunity.HasValue ||
                confirmed.PendingMaintenance.IsInitialized || confirmed.MaintenanceGeneration != 0 ||
                confirmed.RestorationSpent != 0 || confirmed.Clock.InProgress.IsInitialized ||
                ProcessedThrough.SubMillisecond != 0 || confirmed.TickOrdinal != ProcessedThrough.Milliseconds / tickWidth ||
                confirmed.FundingRevision < 0 || confirmed.FundingRevision > confirmed.TickOrdinal)
                throw new InvalidOperationException(Invalid);
            return confirmed.FundingRevision;
        }

        internal void RestoreEmptyRoot(FineForegroundReference.RootBoundary boundary, long funding)
        {
            CaptureEmptyRootFunding();
            long tick = boundary.Processed.Milliseconds / tickWidth;
            if (boundary.Processed.SubMillisecond != 0 || funding < 0 || funding > tick)
                throw new InvalidOperationException(Invalid);
            confirmed.Clock = FineForegroundClock.RestoreConfirmed(boundary.Accepted, boundary.Processed);
            confirmed.TickOrdinal = tick;
            confirmed.FundingRevision = funding;
        }

        // Prepare the ordinary coordinator, with its compiled layout, from a validated native save.
        internal static FineDetachedForeground PrepareNativeAdmission(DetachedCompleteSaveValidationResult owned,
            DetachedCurrentTargetValidationContext context, string visitorOrigin)
        {
            var publication = owned?.FinePublication;
            if (publication == null || publication.Execution != null ||
                owned.State.Floors.Length < 1 || owned.State.Floors.Length > 2 ||
                !owned.LivingDungeon.IsDormant ||
                !publication.Reference.ProcessedThrough.Equals(new FineOuterTime(publication.Reference.AcceptedThrough, 0)) ||
                !CanonicalMvpRouteProjection.TryPublishValidated(owned, context.Production, out var runtime, out _))
                throw new InvalidOperationException(Invalid);
            byte[] manifest = context.GetFineManifest();
            var rows = JsonUtility.FromJson<Manifest>(Encoding.UTF8.GetString(manifest)).Rows;
            var active = owned.State.Floors.Where(item => item.ActivationState == FloorActivationState.Active)
                .Select(item => item.FloorInstanceId).ToHashSet(StringComparer.Ordinal);
            var placement = publication.RoomPlacements.Where(item => !item.InCustody && active.Contains(item.FloorInstanceId))
                .Select(item => item.ToForegroundAddress());
            return new FineDetachedForeground(null, null, null, null, owned, context, runtime, rows, manifest, placement,
                admitImmediately: false, automaticMovement: true, nativeStart: publication.Reference.ClosedThrough,
                visitorOrigin: visitorOrigin);
        }

        // Accepts time without running it. Play uses RunTo; the test that runs every event twice uses this.
        internal void ReplayNativeHorizon(long through)
        {
            if (owner != null) throw new InvalidOperationException(Invalid);
            RequireIdle();
            var next = confirmed.Fork();
            next.Clock.Accept(through);
            confirmed = next;
        }

        internal bool HasNativeLayout => openFloors.Length > 0;
        internal bool HasNativeSchedule => nativeScheduleSeeded;

        internal void SeedNativeSchedule()
        {
            RequireIdle();
            if (owner != null || nativeScheduleSeeded || !HasNativeLayout || !ProcessedThrough.Equals(AcceptedThrough))
                throw new InvalidOperationException(Invalid);
            long interval = NativeOpportunityInterval(confirmed.Runtime, validationContext);
            if (interval <= 0) throw new InvalidOperationException("fine.foreground.unproven_opportunity");
            var next = confirmed.Fork();
            next.NextOpportunity = checked(ClosedThrough.Value + interval);
            scheduleProfile = inputs.TwoFloor.Id;
            nativeScheduleSeeded = true;
            confirmed = next;
        }

        /// <summary>The key of the text that tells the player why nobody comes. Null while visitors are on their way, or when
        /// nothing is built yet.</summary>
        internal string WhyNobodyComes()
        {
            if (confirmed.NextOpportunity.HasValue) return null;
            var inputs = validationContext.RecoveryInputs;
            DetachedCanonicalWriteAuthority.ForecastOpportunityInterval(confirmed.Runtime.validatedCanonicalSpatialState,
                confirmed.Runtime, inputs.Configuration, validationContext.Production, inputs.TwoFloor, out var obstacle);
            return obstacle switch
            {
                DetachedCanonicalWriteAuthority.VisitorObstacle.NoMonster => "ui.native.visitors.no_monster",
                DetachedCanonicalWriteAuthority.VisitorObstacle.NotWorthIt => "ui.native.visitors.not_worth_it",
                _ => null
            };
        }

        /// <summary>Whether the dungeon keeps all of its mana for healing monsters, so that nothing can be bought.</summary>
        internal bool KeepsAllManaForHealing()
        {
            long kept = MonsterContinuity.RequiredReserve(confirmed.Runtime.validatedCanonicalSpatialState, validationContext.MonsterRecovery, confirmed.Continuity);
            return kept > 0 && confirmed.Runtime.structureRuntime.ManaReserve <= kept;
        }

        internal static long NativeOpportunityInterval(SaveData runtime, DetachedCurrentTargetValidationContext context)
        {
            var inputs = context.RecoveryInputs;
            return DetachedCanonicalWriteAuthority.ForecastOpportunityInterval(runtime.validatedCanonicalSpatialState,
                runtime, inputs.Configuration, context.Production, inputs.TwoFloor);
        }

        internal sealed class NativeExecution
        {
            internal const string Member = "fineConfirmedExecution";
            internal string Identity { get; }
            internal IReadOnlyDictionary<string, FloorObservation> OccupiedFloors { get; }
            internal int TerminalCount { get; }
            internal FineOuterTime NextGameplayCut { get; }

            internal NativeExecution(string identity, IDictionary<string, FloorObservation> floors, int terminalCount,
                FineOuterTime nextGameplayCut)
            {
                Identity = identity;
                OccupiedFloors = new System.Collections.ObjectModel.ReadOnlyDictionary<string, FloorObservation>(floors);
                TerminalCount = terminalCount;
                NextGameplayCut = nextGameplayCut;
            }
        }

        internal NativeExecution CaptureNativeExecution()
        {
            if (confirmed.Expeditions.Count == 0 && !nativeScheduleSeeded) return null;
            RequireIdle();
            var state = confirmed;
            var occupied = new Dictionary<string, FloorObservation>(StringComparer.Ordinal);
            foreach (var party in state.Expeditions.Values.Where(p => !p.RetiredAt.IsInitialized))
            {
                string floor = party.Floor.Floor;
                occupied.Add(floor, ObserveConfirmedFloor(floor));
            }
            var cut = Frontier(state);
            return new NativeExecution(NativeExecutionIdentity(state), occupied, state.TerminalCount, cut?.At ?? default);
        }

        internal TrapApparatusState NativeApparatus => confirmed.Apparatus;
        internal MonsterContinuityState NativeContinuity => confirmed.Continuity.Copy();

        // This commitment is regenerated from the restored dungeon. It cannot restore
        // execution or supply a command; each runtime owner remains authoritative.
        private string NativeExecutionIdentity(State s) => RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(writer =>
        {
            writer.Write(FineSuccessorRegistry.Scheduler);
            writer.Write(Executable);
            if (nativeScheduleSeeded) { writer.Write(FineSuccessorRegistry.Scheduler); writer.Write(scheduleProfile); }
            WriteFineTime(writer, s.Clock.ProcessedThrough);
            writer.Write(s.Clock.ClosedThrough.Value);
            // A is independently bound in the reference and receipt. Accepting an
            // observation must leave this confirmed execution commitment intact.
            writer.Write(s.TickOrdinal); writer.Write(s.FundingRevision); writer.Write(s.OpportunityOrdinal);
            writer.Write(s.NextOpportunity ?? -1); writer.Write(s.LastOpportunity ?? -1); writer.Write(s.TerminalCount);
            writer.Write(s.MaintenanceGeneration); writer.Write(s.RestorationSpent);
            WriteFineTime(writer, s.PendingMaintenance);
            writer.Write(s.VacancyEpisodes.Length);
            for (int i = 0; i < s.VacancyEpisodes.Length; i++)
            {
                writer.Write(s.VacancyEpisodes[i]); writer.Write(s.ConditionRevisions[i]);
                var maintenance = s.Maintained[i];
                writer.Write(maintenance.Episode); writer.Write(maintenance.Funding); writer.Write(maintenance.Condition);
            }
            WriteAway(writer, s.Away);
            s.Reports.Write(writer);
            writer.Write(s.Expeditions.Count);
            foreach (var party in s.Expeditions.Values) WriteExpedition(writer, party);
        }));

        private static void WriteFineTime(BinaryWriter writer, FineOuterTime at)
        {
            writer.Write(at.IsInitialized);
            if (!at.IsInitialized) return;
            writer.Write(at.Milliseconds); writer.Write(at.SubMillisecond);
        }

        private static void WriteExpedition(BinaryWriter writer, Expedition party)
        {
            void Ordered<T>(IEnumerable<T> items, Action<T> write)
            {
                var array = items.ToArray();
                writer.Write(array.Length);
                foreach (var item in array) write(item);
            }
            void Cell(FineCell cell) { writer.Write(cell.X); writer.Write(cell.Y); }
            void Cells(IEnumerable<FineCell> values) => Ordered(values.OrderBy(c => c), Cell);
            void Openings(IEnumerable<(FineCell A, FineCell B)> values) =>
                Ordered(values.OrderBy(x => x.A).ThenBy(x => x.B), x => { Cell(x.A); Cell(x.B); });
            void Body(FineMotion.ActorDefinition body)
            {
                writer.Write(body.Id); Cell(body.Anchor); Cells(body.Mask.Offsets); writer.Write(body.Health);
                writer.Write(body.Orientation); writer.Write(body.Visit); writer.Write(body.Adventurer);
                writer.Write(body.Station ?? string.Empty); writer.Write(body.DryFeetPerSecond);
                writer.Write(body.TrapExpertise); writer.Write(body.RolePriority);
            }
            void Defenders(Dictionary<string, DefenderObservation> values) =>
                Ordered(values.OrderBy(x => x.Key, StringComparer.Ordinal), x =>
                {
                    writer.Write(x.Key); Body(x.Value.Body); WriteFineTime(writer, x.Value.At);
                    writer.Write(x.Value.Profile); writer.Write((int)x.Value.Report);
                });
            void Projection(byte[] value)
            {
                writer.Write(value?.Length ?? 0);
                if (value != null) writer.Write(value);
            }

            writer.Write(party.Sequence); writer.Write(party.Identity); writer.Write(party.FloorOrdinal);
            WriteFineTime(writer, party.AdmittedAt); WriteFineTime(writer, party.RetiredAt);
            WriteFineTime(writer, party.TransferDue); WriteFineTime(writer, party.LandedAt);
            WriteFineTime(writer, party.MaintenanceAt); WriteFineTime(writer, party.DecisionDue); WriteFineTime(writer, party.ActiveAt);
            writer.Write(party.RetreatRequired); writer.Write(party.CombatStalled);
            writer.Write(party.WaitingForVacancy); writer.Write(party.LandingBlocked);
            writer.Write(party.NavigationWork); writer.Write(party.CommunicationEvents); writer.Write(party.ActionCount);
            writer.Write(party.FirstRangedSpacing ?? -1); writer.Write(party.LandedCondition ?? string.Empty);
            writer.Write(party.ActionEvidence); writer.Write((int?)party.RetreatProgress ?? -1);
            writer.Write(party.AdventurerSpill); writer.Write(party.MonsterSpill);
            writer.Write(party.DepthObjective.Mode); writer.Write(party.DepthObjective.RuleSourceId);
            writer.Write(party.DepthObjective.PullStrength); writer.Write(party.DepthObjective.TargetFloorIndex);
            writer.Write((int)party.Goal); writer.Write(party.GoalFloor); WriteHeard(writer, party.Heard);
            Projection(party.Motion?.CanonicalProjection()); Projection(party.Combat?.CanonicalProjection());
            writer.Write(party.Withdrawal != null);
            party.Withdrawal?.WriteCanonicalProjection(writer);
            Ordered(party.FinalBodies ?? Array.Empty<FineMotion.ActorDefinition>(), Body);
            Cells(party.Known); Cells(party.KnownCorpses); Openings(party.KnownOpenings); Defenders(party.KnownDefenders);
            WriteAddresses(writer, party.AdmissionPlacements ?? Array.Empty<Address>());
            Ordered(party.Private, x =>
            {
                writer.Write(x.Key); Cells(x.Value.Cells); Cells(x.Value.Corpses);
                Openings(x.Value.Openings); Defenders(x.Value.Defenders);
            });
            Ordered(party.Explored.OrderBy(x => x.Actor, StringComparer.Ordinal).ThenBy(x => x.Anchor),
                x => { writer.Write(x.Actor); Cell(x.Anchor); });
            Ordered(party.ExplorationTargets.OrderBy(x => x.Key, StringComparer.Ordinal),
                x => { writer.Write(x.Key); Cell(x.Value); });
            Ordered(party.Collections, x => { writer.Write(x.Due); writer.Write(x.Collector); writer.Write(x.Node.Identity); });
            Ordered(party.Attempted.OrderBy(x => x, StringComparer.Ordinal), writer.Write);
            Projection(FineRuntimeCodec.Rewards(party.Rewards, FineCodecBounds.InProcess));
            Ordered(party.Collected.OrderBy(x => x.Key, StringComparer.Ordinal), x => { writer.Write(x.Key); writer.Write(x.Value); });
            Ordered(party.ReachedAssignments.OrderBy(x => x, StringComparer.Ordinal), writer.Write);
            Ordered(party.Rooms.OrderBy(x => x.Key.Floor).ThenBy(x => x.Key.Room), x =>
            {
                writer.Write(x.Key.Floor); writer.Write(x.Key.Room); writer.Write(x.Value.Entered);
                writer.Write(x.Value.Exited ?? -1); writer.Write(x.Value.Clear);
            });
            Ordered(party.BranchVisits.OrderBy(x => x.Key.Floor).ThenBy(x => x.Key.Branch, StringComparer.Ordinal)
                .ThenBy(x => x.Key.Actor, StringComparer.Ordinal), x =>
            {
                writer.Write(x.Key.Floor); writer.Write(x.Key.Branch); writer.Write(x.Key.Actor);
                writer.Write(x.Value.Depth); writer.Write(x.Value.Returned);
            });
            Ordered(party.Transitions, x => writer.Write(TransitionIdentity(x)));
            writer.Write(TransitionIdentity(party.PendingTransition));
            writer.Write(party.CompletedRun != null);
            party.CompletedRun?.WriteCanonicalProjection(writer);
        }

        internal FineDetachedForeground ForkNativeContinuation()
        {
            if (owner != null) throw new InvalidOperationException(Invalid);
            RequireIdle();
            var fork = (FineDetachedForeground)MemberwiseClone();
            fork.confirmed = confirmed.Fork();
            fork.transcript = new List<Input>(transcript);
            fork.measurements = null;
            fork.waysBack = new Dictionary<string, WayBack>(waysBack, StringComparer.Ordinal);
            return fork;
        }

        internal SaveData CaptureNativeRuntime()
        {
            if (owner != null) throw new InvalidOperationException(Invalid);
            RequireIdle();
            return CopyRuntime(confirmed.Runtime);
        }

        // For the screens: what the last visits earned, and why each party went on or left. The saved history does not hold it.
        internal SaveData DescribeNativeVisits(SaveData runtime)
        {
            var receipts = confirmed.Expeditions.Values.Where(party => party.CompletedRun != null).ToDictionary(party => party.CompletedRun.RunId,
                party => party.CompletedRun, StringComparer.Ordinal);
            foreach (var outcome in (runtime.runHistory?.RecentOutcomes ?? Array.Empty<RunOutcomeRecord>()).Append(runtime.runHistory?.LatestOutcome))
            {
                if (outcome == null || !receipts.TryGetValue(outcome.RunId, out var receipt)) continue;
                outcome.FloorTransitions = receipt.Decisions; outcome.ActiveMana = receipt.Mana; outcome.TrapResults = receipt.Traps;
                outcome.CombatExecutable = ActualLevelCombatRules.Executable;
            }
            return runtime;
        }

        internal int NativeFloorCount => confirmed.Runtime.spatialFloors.Length;

        internal void ApplyNativeFloorShell(DetachedCanonicalSpatialSaveState spatial, double mana)
        {
            RequireIdle();
            if (owner != null || !ProcessedThrough.Equals(AcceptedThrough) ||
                NativeFloorCount != 1 || spatial.Floors.Length != 2 ||
                spatial.Floors[1].ActivationState != FloorActivationState.Inactive)
                throw new InvalidOperationException(Invalid);
            var next = confirmed.Fork();
            ReplaceNativeSpatial(next, spatial, mana);
            next.FundingRevision = checked(next.FundingRevision + 1);
            confirmed = next;
        }

        internal void ApplyNativeFloorLayout(string floor, DetachedCanonicalSpatialSaveState spatial, double mana)
        {
            int ordinal = RequireNativeEdit(floor);
            if (ordinal >= 0 || NativeFloorCount != 2 || spatial.Floors.Length != 2)
                throw new InvalidOperationException(Invalid);
            var next = confirmed.Fork();
            ReplaceNativeSpatial(next, spatial, mana);
            next.FundingRevision = checked(next.FundingRevision + 1);
            confirmed = next;
        }

        internal void ApplyNativeFloorActivation(string floor, DetachedCanonicalSpatialSaveState spatial, Address[] addresses)
        {
            int ordinal = RequireNativeEdit(floor);
            if (ordinal >= 0 || NativeFloorCount != 2 || spatial.Floors.Length != 2)
                throw new InvalidOperationException(Invalid);
            var next = confirmed.Fork();
            ReplaceNativeSpatial(next, spatial, next.Runtime.structureRuntime.ManaReserve);
            if (HasNativeLayout)
            {
                var snapshot = Capture(next.Runtime, next.Continuity);
                var revised = CompileVisits(snapshot, next.Runtime, addresses);
                if (revised.Length != openFloors.Length + 1 || revised[revised.Length - 1].Floor != floor)
                    throw new InvalidOperationException(Invalid);
                placements = InOrder(addresses);
                int opened = openFloors.Length;
                openFloors = openFloors.Append(revised[revised.Length - 1]).ToArray();
                if (opened < next.VacancyEpisodes.Length)
                    // It was open before and keeps its counters. Its monsters may need healing again.
                    next.ConditionRevisions[opened] = checked(next.ConditionRevisions[opened] + 1);
                else
                {
                    next.VacancyEpisodes = next.VacancyEpisodes.Append(0L).ToArray();
                    next.ConditionRevisions = next.ConditionRevisions.Append(0L).ToArray();
                    next.Maintained = next.Maintained.Append((-1L, -1L, -1L)).ToArray();
                }
            }
            confirmed = next;
        }

        // The deepest open floor closes. The next party no longer goes there. A party that entered before has its own plan and
        // goes on, also down to this floor. The counters stay for the time when the floor opens again.
        internal void ApplyNativeFloorClosing(string floor, DetachedCanonicalSpatialSaveState spatial, Address[] addresses)
        {
            int ordinal = RequireNativeEdit(floor);
            if (HasNativeLayout && (ordinal <= 0 || ordinal != openFloors.Length - 1)) throw new InvalidOperationException(Invalid);
            var next = confirmed.Fork();
            ReplaceNativeSpatial(next, spatial, next.Runtime.structureRuntime.ManaReserve);
            if (HasNativeLayout)
            {
                // Monsters that walk back are at their posts when the floor opens again.
                foreach (string room in RoomsWithWalkers(confirmed, openFloors[ordinal]))
                foreach (var defender in InRoom(openFloors[ordinal], room)) next.Away.Remove(defender.Assignment);
                var revised = CompileVisits(Capture(next.Runtime, next.Continuity), next.Runtime, addresses);
                if (revised.Length != ordinal) throw new InvalidOperationException(Invalid);
                placements = InOrder(addresses);
                openFloors = openFloors.Take(ordinal).ToArray();
            }
            confirmed = next;
        }

        internal void ApplyNativeStarter(DetachedCanonicalSpatialSaveState spatial, double mana)
        {
            RequireIdle();
            if (owner != null || !ProcessedThrough.Equals(AcceptedThrough) || confirmed.Expeditions.Count != 0 ||
                confirmed.Runtime.spatialFloors.Length != 0 || spatial.Floors.Length != 1)
                throw new InvalidOperationException(Invalid);
            var next = confirmed.Fork();
            ReplaceNativeSpatial(next, spatial, mana);
            confirmed = next;
        }

        // A party inside does not stop the player: it goes on with its own plan. Returns the place of the floor among the open
        // ones, or -1 for a floor that is not open.
        internal int RequireNativeEdit(string floor)
        {
            RequireIdle();
            if (owner != null || !ProcessedThrough.Equals(AcceptedThrough) ||
                !confirmed.Runtime.spatialFloors.Any(item => item.FloorInstanceId == floor))
                throw new InvalidOperationException(Invalid);
            return Array.FindIndex(openFloors, visit => visit.Floor == floor);
        }

        // Research starts and is claimed by the rules of the current game. They get this moment of the dungeon as the time
        // that has passed, which is what a tick later measures from.
        internal void ApplyNativeResearch(Func<SaveData, PlayerResearchActionResult> stage)
        {
            RequireIdle();
            if (owner != null || stage == null || !ProcessedThrough.Equals(AcceptedThrough)) throw new InvalidOperationException(Invalid);
            // Research belongs to a dungeon that has its first room.
            if (!HasNativeLayout) throw new InvalidOperationException(PlayerResearchActionHandler.BlockedFirstRoomKey);
            var next = confirmed.Fork();
            long time = ProcessedThrough.Milliseconds;
            next.Runtime.livingDungeon = new LivingDungeonState { Scheduler = new LivingDungeonScheduler { AcceptedThrough = time, ClosedThrough = time } };
            next.Runtime.monsterContinuity = next.Continuity;
            var result = stage(next.Runtime);
            next.Runtime.livingDungeon = null;
            next.Runtime.monsterContinuity = null;
            if (result?.Succeeded != true || !result.StateChanged)
                throw new InvalidOperationException(string.IsNullOrEmpty(result?.FeedbackLocalizationKey) ? Invalid : result.FeedbackLocalizationKey);
            if (next.Runtime.structureRuntime.ManaReserve != confirmed.Runtime.structureRuntime.ManaReserve)
                next.FundingRevision = checked(next.FundingRevision + 1);
            confirmed = next;
        }

        // A party meets each monster at the level it had when the party came in. So a monster cannot be raised while a party that
        // goes on has it standing on its own floor, or on a floor of its plan that it has not reached, there alive or dead, because
        // a dead one can be back before the party comes (review 1, C3). Where the monster is now does not matter.
        internal bool MayStillMeet(string assignment) => ObserveMonstersStillMet().Contains(assignment);
        internal HashSet<string> ObserveMonstersStillMet()
        {
            var met = new HashSet<string>(StringComparer.Ordinal);
            foreach (var party in confirmed.Expeditions.Values.Where(item => !item.RetiredAt.IsInitialized && !item.RetreatRequired))
            {
                string run = RunSimulationService.RunId(party.Sequence) + "/";
                met.UnionWith(party.Floors.Skip(party.FloorOrdinal + 1).SelectMany(floor => floor.Defenders).Select(defender => defender.Assignment));
                met.UnionWith(party.Motion.InspectCommitted().Where(body => !body.Adventurer && body.Id.StartsWith(run, StringComparison.Ordinal))
                    .Select(body => body.Id.Substring(run.Length)));
            }
            return met;
        }

        // Traps in the plan of a party that can do nothing now: used and not restored yet, moved to another tile, stored or given
        // up. They hold nobody up, as in the current game. Inside one tile a moved trap still counts as the same one
        // (`CapturedTrap.Identity`). Asked again whenever a trap on the floor of a party changes, so a reopened save finds the same.
        private void FindIdleTraps(State state, Expedition party)
        {
            if (party.Motion?.HasContacts != true) return;
            party.Motion.IgnoreTraps(party.Floor.Deployments.Where(trap => state.Apparatus.Authorize(trap.Owner,
                state.Runtime.validatedCanonicalSpatialState, Corridors(state)) != TrapAuthorization.Activated).Select(trap => trap.Owner.AssignmentId));
        }

        private CorridorContentAuthority Corridors(State state) =>
            owned.FinePublication == null ? owned.CorridorContent : state.Runtime.corridorContent;

        // One change of a draft: of contents, on one floor or on two when an item moves between them, or everything that was built.
        internal void ApplyNativeRoomContent(IReadOnlyCollection<string> floors, FineNativeRoomContent.Effect edit)
        {
            var ordinals = floors.Select(RequireNativeEdit).Where(ordinal => ordinal >= 0).ToArray();
            if (confirmed.Runtime.spatialFloors.Length != edit.Spatial.Floors.Length)
                throw new InvalidOperationException(Invalid);
            var next = confirmed.Fork();
            ReplaceNativeSpatial(next, edit.Spatial, edit.Mana);
            next.Runtime.corridorContent = edit.Corridors;
            if (edit.Knowledge != null) next.Runtime.sharedBranchKnowledge = edit.Knowledge;
            next.Apparatus = edit.Apparatus;
            next.Continuity = edit.Continuity;
            if (ordinals.Length > 0)
            {
                var active = next.Runtime.spatialFloors.Where(item => item.ActivationState == FloorActivationState.Active)
                    .Select(item => item.FloorInstanceId).ToHashSet(StringComparer.Ordinal);
                var addresses = edit.Placements.Where(item => !item.InCustody && active.Contains(item.FloorInstanceId))
                    .Select(item => item.ToForegroundAddress()).ToArray();
                var snapshot = Capture(next.Runtime, next.Continuity);
                var revised = CompileVisits(snapshot, next.Runtime, addresses);
                if (revised.Length != openFloors.Length) throw new InvalidOperationException(Invalid);
                var updated = (Visit[])openFloors.Clone();
                foreach (int ordinal in ordinals)
                {
                    if (revised[ordinal].Floor != openFloors[ordinal].Floor) throw new InvalidOperationException(Invalid);
                    updated[ordinal] = revised[ordinal];
                    next.ConditionRevisions[ordinal] = checked(next.ConditionRevisions[ordinal] + 1);
                }

                // A dormant opportunity stream can become eligible after a real content edit.
                if (nativeScheduleSeeded && !next.NextOpportunity.HasValue)
                {
                    long interval = NativeOpportunityInterval(next.Runtime, validationContext);
                    if (interval > 0) next.NextOpportunity = checked(ClosedThrough.Value + interval);
                }
                // Monsters on their way back have walked until now, on the floor as it was. On the changed floor they go on.
                var walked = new List<(int Floor, string Room, Dictionary<string, FineCell> Places, Defender[] Dead, FineCell Corner)>();
                foreach (int ordinal in ordinals)
                foreach (string room in RoomsWithWalkers(confirmed, openFloors[ordinal]))
                {
                    var floor = openFloors[ordinal];
                    // Somebody who stands at the post goes with the post.
                    var places = Places(confirmed, floor, room, ProcessedThrough).Where(pair => !pair.Value.Equals(floor.Defenders
                        .Single(defender => defender.Assignment == pair.Key).Anchor)).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
                    walked.Add((ordinal, room, places,
                        InRoom(floor, room).Where(defender => !Lives(confirmed.Continuity, defender.Assignment)).ToArray(), Corner(floor.Geometry, room)));
                    foreach (var defender in InRoom(floor, room)) next.Away.Remove(defender.Assignment);
                }
                placements = InOrder(addresses);
                openFloors = updated;
                foreach (var item in walked)
                {
                    var floor = updated[item.Floor];
                    if (!floor.Geometry.HasRegion(item.Room)) continue;
                    var corner = Corner(floor.Geometry, item.Room);
                    var places = item.Places.ToDictionary(pair => pair.Key,
                        pair => pair.Value.Offset(corner.X - item.Corner.X, corner.Y - item.Corner.Y), StringComparer.Ordinal);
                    Appear(floor, item.Room, places, InRoom(floor, item.Room).Where(defender => item.Dead.Any(dead => dead.Assignment == defender.Assignment) &&
                        Lives(next.Continuity, defender.Assignment)).ToArray());
                    Keep(next, floor, item.Room, places, ProcessedThrough);
                }
            }
            // Also after a change on a closed floor: a party can still be inside it.
            foreach (var party in next.Expeditions.Values) FindIdleTraps(next, party);
            if (next.Runtime.structureRuntime.ManaReserve != confirmed.Runtime.structureRuntime.ManaReserve)
                next.FundingRevision = checked(next.FundingRevision + 1);
            confirmed = next;
        }

        private static void ReplaceNativeSpatial(State next, DetachedCanonicalSpatialSaveState spatial, double mana)
        {
            next.Runtime.validatedCanonicalSpatialState = spatial;
            next.Runtime.canonicalSpatialAuthority = spatial.Authority;
            next.Runtime.spatialFloors = spatial.Floors;
            next.Runtime.structureRuntime.ManaReserve = mana;
        }

        private FineDetachedForeground(SaveService owner, TimeService time, DetachedCanonicalSaveSession root,
            DetachedCanonicalSaveSession.ForegroundPredecessor lineage, DetachedCompleteSaveValidationResult owned,
            DetachedCurrentTargetValidationContext context, SaveData runtime, Row[] rows, byte[] manifest,
            IEnumerable<Address> placement, bool admitImmediately, bool automaticMovement, long? nativeStart = null,
            RootHeader restored = null, string visitorOrigin = null)
        {
            this.admitImmediately = admitImmediately;
            this.automaticMovement = automaticMovement;
            this.root = root;
            this.rows = rows;
            vision = SightOf("adventurer.sight", "Sight");
            notice = rows.Where(row => row.Kind == "Monster").ToDictionary(row => row.Id, row => SightOf(row.Id, "Notice"), StringComparer.Ordinal);
            var walking = rows.Single(row => row.Kind == "MonsterReturn").Values;
            returnTries = walking[0]; returnWait = checked(walking[1] * 1000L);
            patience = checked(rows.Single(row => row.Kind == "PartyPatience").Values[0] * 1000L);
            this.owner = owner;
            this.time = time;
            this.lineage = lineage;
            this.owned = owned;
            rootRuntime = runtime;
            validationContext = context;
            this.manifest = (byte[])manifest.Clone();
            placements = InOrder(placement);
            serializationLimits = context.Limits.Serialized;
            inputs = context.RecoveryInputs;
            var config = inputs.Configuration;
            var admissionRuntime = ImportRuntime(runtime);
            var continuity = (restored?.Continuity ?? owned.MonsterContinuity).Copy();
            var snapshot = owner == null && !nativeStart.HasValue ? null : Capture(admissionRuntime, continuity);
            sequence = restored?.OpeningSequence ?? Math.Max(1, runtime.runHistory.NextRunSequence);
            opportunityPredecessor = restored?.OpportunityPredecessor ?? visitorOrigin ?? SpatialContractSha256.Compute(owned.GetBytes());
            native = nativeStart.HasValue;

            engine = new RunSimulationService(config, inputs.Loot);
            timing = rows.Single(r => r.Kind == "Timing").Values;
            trapInterval = checked(timing[6] * 1000L);
            openFloors = CompileVisits(snapshot, admissionRuntime, placements);
            long start = nativeStart ?? Math.Max(0, owned.LivingDungeon.Scheduler?.ClosedThrough ?? -1);
            tickWidth = checked((long)inputs.Bootstrap.tickSeconds * inputs.TwoFloor.UnitsPerSecond);
            if (tickWidth <= 0 || inputs.TwoFloor.UnitsPerSecond != 1000 ||
                runtime.researchProgress != null && !ResearchTimingRules.IsPaidReference(runtime.researchProgress.RuleSourceIdUsed))
                throw new InvalidOperationException(Unsupported);
            var scheduler = owned.LivingDungeon.Scheduler;
            scheduleProfile = scheduler?.ProfileId;
            passive = new CanonicalPassiveManaService(inputs.Passive, inputs.Economy, new FormulaEngine(),
                context.Limits.Spatial, inputs.Bootstrap.tickSeconds);
            maximumEvents = inputs.TwoFloor.MaximumBoundaryEvents;
            var clock = new FineForegroundClock();
            clock.Accept(start);
            confirmed = new State {
                Clock = clock, Apparatus = owned.TrapApparatus, Runtime = admissionRuntime,
                TickOrdinal = start / tickWidth, Continuity = continuity,
                OpportunityOrdinal = scheduler?.NextOpportunityOrdinal ?? 0,
                NextOpportunity = scheduler?.NextOpportunityTime, LastOpportunity = scheduler?.LastOpportunityTime,
                VacancyEpisodes = new long[openFloors.Length],
                ConditionRevisions = new long[openFloors.Length],
                Maintained = Enumerable.Repeat((-1L, -1L, -1L), openFloors.Length).ToArray()
            };
            var origin = new FineOuterTime(start, 0);
            var admitted = admitImmediately ? Admit(confirmed, origin) : null;
            if (!clock.TryClose(admitted == null ? null : clock.SelectExpeditionMotion(origin, admitted.Sequence, admitted.Motion, null), false))
                throw new InvalidOperationException(Invalid);

        }

        private static Address[] InOrder(IEnumerable<Address> addresses) =>
            addresses.OrderBy(address => address.Assignment, StringComparer.Ordinal).ToArray();

        private Visit[] CompileVisits(ActiveFloorRunSnapshot snapshot, SaveData runtime, IReadOnlyList<Address> addresses)
        {
            if (snapshot == null) return Array.Empty<Visit>();
            var config = inputs.Configuration;
            var catalog = validationContext.Production.Catalog;
            var state = runtime.validatedCanonicalSpatialState;
            var corridors = owned.FinePublication == null ? owned.CorridorContent : runtime.corridorContent;
            var active = snapshot.Floors.Select(f => state.Floors.Single(s => s.FloorInstanceId == f.FloorInstanceId)).ToArray();
            bool Supported(string category) => category == MvpDungeonPlacementIds.TrapCategoryId ||
                category == MvpDungeonPlacementIds.LootNodeCategoryId || category == MvpDungeonPlacementIds.MonsterCategoryId;
            if (active.Length > 2 || active.Any(f => f.RoomContents.Assignments.Any(a => !Supported(a.CategoryId))) ||
                corridors.Assignments.Any(a => active.Any(f => f.FloorInstanceId == a.FloorInstanceId) &&
                    (!Supported(a.CategoryId) || a.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId)))
                throw new InvalidOperationException(Unsupported);
            var allCaptured = TrapApparatusState.Deployed(state, corridors)
                .Where(t => active.Any(f => f.FloorInstanceId == t.FloorId)).OrderBy(t => t.AssignmentId, StringComparer.Ordinal).ToArray();
            var expectedAssignments = active.SelectMany(f => f.RoomContents.Assignments.Select(a => a.AssignmentId))
                .Concat(corridors.Assignments.Where(a => active.Any(f => f.FloorInstanceId == a.FloorInstanceId))
                    .Select(a => a.AssignmentId)).OrderBy(id => id, StringComparer.Ordinal);
            if (!addresses.Select(a => a.Assignment).OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(expectedAssignments))
                throw new ArgumentException("fine.foreground.incomplete_placement");
            return snapshot.Floors.Select((f, index) => CompileFloor(f, active[index])).ToArray();

            Visit CompileFloor(RunnableFloorSnapshot admittedFloor, SavedSpatialFloor floor)
            {
                var projection = new FineFloorProjection(floor, catalog,
                    new SpatialValidationWorkloadLimits(validationContext.Limits.Spatial.MaximumMaterializedTiles), Array.Empty<FineCell>());
                var geometry = projection.Geometry;
                var terminal = floor.FixedStructures.Single(f => f.Kind == FixedSpatialStructureKind.CompletionTerminal);
                string completionRegion = "fixed:" + terminal.FixedStructureInstanceId;
                var captured = allCaptured.Where(t => t.FloorId == floor.FloorInstanceId);
                var fixtures = new Dictionary<string, List<(FineCategory Category, int Weight, FineCell[] Mask)>>(StringComparer.Ordinal);
                var passages = new Dictionary<string, List<(FineFloorProjection.PassageAddress, FineCategory, FineMask)>>(StringComparer.Ordinal);
                var floorTag = admittedFloor.KnowledgeFingerprint;
                var byAssignment = addresses.ToDictionary(a => a.Assignment, StringComparer.Ordinal);
                var order = floor.RoomContents.Assignments.Select(a => (a.AssignmentId, a.Sequence))
                    .Concat(corridors.Assignments.Where(a => a.FloorInstanceId == floor.FloorInstanceId)
                        .Select(a => (a.AssignmentId, a.Sequence)))
                    .ToDictionary(a => a.AssignmentId, a => a.Sequence, StringComparer.Ordinal);
                var floorDeployments = captured.OrderBy(t => order[t.AssignmentId]).ThenBy(t => t.AssignmentId, StringComparer.Ordinal)
                    .Select((trap, index) => Compile(trap, byAssignment[trap.AssignmentId], index)).ToArray();

                var loot = floor.RoomContents.Assignments.Where(a => a.CategoryId == MvpDungeonPlacementIds.LootNodeCategoryId)
                    .Select(a => CompileLoot(a.AssignmentId, a.OptionId, a.RoomInstanceId, null, default))
                    .Concat(corridors.Assignments.Where(a => a.FloorInstanceId == floor.FloorInstanceId &&
                        a.CategoryId == MvpDungeonPlacementIds.LootNodeCategoryId)
                        .Select(a => CompileLoot(a.AssignmentId, a.OptionId, a.OptionalBranchId, a.EdgeId, a.Tile)))
                    .OrderBy(node => order[node.Assignment]).ThenBy(node => node.Assignment, StringComparer.Ordinal).ToArray();

                var defenders = floor.RoomContents.Assignments.Where(a => a.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId)
                    .OrderBy(a => a.Sequence).ThenBy(a => a.AssignmentId, StringComparer.Ordinal).Select(CompileDefender).ToArray();

                foreach (var pair in fixtures)
                {
                    var room = floor.Layout.Rooms.Single(r => r.RoomInstanceId == pair.Key);
                    var budget = rows.Single(r => r.Id == room.RoomDefinitionId && r.Kind == "Room").Values;
                    var budgetByCategory = new Dictionary<FineCategory, int> {
                        { FineCategory.Monster, budget[0] }, { FineCategory.Trap, budget[1] }, { FineCategory.Loot, budget[2] }
                    };
                    var eligible = new HashSet<FineCell>(pair.Value.SelectMany(f => f.Mask).Where(geometry.Walkable));
                    if (FinePlacement.ValidateRoom(pair.Value, budgetByCategory, eligible) != null)
                        throw new ArgumentException("fine.foreground.invalid_placement");
                }

                var permission = inputs.TrapPermission(runtime.completedResearch);
                foreach (var pair in passages)
                    if (!projection.ValidateCorridorFixtures(pair.Key, permission.GetValueOrDefault(), pair.Value))
                        throw new ArgumentException("fine.foreground.invalid_passage_placement");

                var entry = floor.FixedStructures.Single(value => value.Kind == FixedSpatialStructureKind.Entrance);
                var footprint = catalog.FixedStructures.Single(value =>
                    value.StructureDefinitionId == entry.FixedStructureDefinitionId).GrossFootprint;
                int width = checked(footprint.Width * FineProjection.Scale);
                int height = checked(footprint.Height * FineProjection.Scale);
                var entrance = Rectangle(width, height).Select(cell =>
                    FineProjection.ToFloor(cell, width, height, entry.Anchor, entry.Orientation)).OrderBy(cell => cell).ToArray();
                return new Visit { Floor = floor.FloorInstanceId, Route = admittedFloor.MaterializePlan(), Geometry = geometry.WithBlocked(loot.SelectMany(node => node.Cells)),
                                        Entrance = entrance, Completion = completionRegion, Deployments = floorDeployments, Loot = loot, Defenders = defenders,
                    Solid = loot.SelectMany(node => node.Cells).ToDictionary(cell => cell, _ => int.MaxValue) };

                Defender CompileDefender(RoomContentAssignment assignment)
                {
                    var address = byAssignment[assignment.AssignmentId];
                    if (address.Segment.HasValue || !inputs.Progression.IsKind(assignment.OptionId))
                        throw new ArgumentException("fine.foreground.invalid_station");
                    var actor = rows.Single(r => r.Id == assignment.OptionId && r.Kind == "Actor").Values;
                    var shape = rows.Single(r => r.Id == assignment.OptionId && r.Kind == "Monster").Values;
                    var room = floor.Layout.Rooms.Single(r => r.RoomInstanceId == assignment.RoomInstanceId);
                    var roomSize = catalog.Rooms.Single(r => r.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint;
                    const string roomPrefix = "room:";
                    var station = roomPrefix + room.RoomInstanceId;
                    var cells = Rectangle(actor[0], actor[1]).Select(cell => FineProjection.Rotate(cell, actor[0], actor[1], address.Orientation))
                        .Select(cell => FineProjection.ToFloor(address.RoomLocal.Offset(cell.X, cell.Y),
                            checked(roomSize.Width * FineProjection.Scale), checked(roomSize.Height * FineProjection.Scale),
                            room.Anchor, room.Orientation)).ToArray();
                    if (actor[0] != shape[1] || actor[1] != shape[2] || !geometry.ContainsStationBody(station, cells) ||
                        !geometry.FitsCells(new HashSet<FineCell>(cells)))
                        throw new ArgumentException("fine.foreground.invalid_station");
                    if (!fixtures.TryGetValue(room.RoomInstanceId, out var roomFixtures))
                        fixtures.Add(room.RoomInstanceId, roomFixtures = new List<(FineCategory, int, FineCell[])>());
                    roomFixtures.Add((FineCategory.Monster, shape[0], cells));
                    return new Defender(assignment.AssignmentId, assignment.OptionId, station, cells, actor[2], (CardinalOrientation)(((int)address.Orientation + (int)room.Orientation) % 4),
                        assignment.Sequence);
                }

                LootNode CompileLoot(string assignment, string option, string container, string edge, TileCoordinate tile)
                {
                    var address = byAssignment[assignment];
                    var row = rows.Single(r => r.Id == option && r.Kind == "Loot").Values;
                    var offsets = Rectangle(row[1], row[2])
                        .Select(cell => FineProjection.Rotate(cell, row[1], row[2], address.Orientation)).ToArray();
                    FineCell[] cells;
                    string lineage = string.Empty;
                    if (edge == null && !address.Segment.HasValue)
                    {
                        var room = floor.Layout.Rooms.Single(r => r.RoomInstanceId == container);
                        var roomShape = catalog.Rooms.Single(r => r.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint;
                        cells = offsets.Select(cell => FineProjection.ToFloor(address.RoomLocal.Offset(cell.X, cell.Y),
                            checked(roomShape.Width * FineProjection.Scale), checked(roomShape.Height * FineProjection.Scale),
                            room.Anchor, room.Orientation)).ToArray();
                        if (!geometry.ContainsStationBody("room:" + container, cells))
                            throw new ArgumentException("fine.foreground.invalid_placement");
                        if (!fixtures.TryGetValue(container, out var roomFixtures))
                            fixtures.Add(container, roomFixtures = new List<(FineCategory, int, FineCell[])>());
                        roomFixtures.Add((FineCategory.Loot, row[0], cells));
                    }
                    else if (edge != null && address.Segment is int segment)
                    {
                        var anchor = projection.AtPassage(edge, segment, address.RoomLocal);
                        if (!projection.IsTerminal(anchor) || !projection.SegmentTile(anchor).Equals(tile))
                            throw new ArgumentException("fine.foreground.incorrect_passage_segment");
                        lineage = anchor.Lineage;
                        cells = offsets.Select(cell => projection.ToPassageCell(edge, segment,
                            address.RoomLocal.Offset(cell.X, cell.Y))).ToArray();
                        if (!passages.TryGetValue(edge, out var passageFixtures))
                            passages.Add(edge, passageFixtures = new List<(FineFloorProjection.PassageAddress, FineCategory, FineMask)>());
                        passageFixtures.Add((anchor, FineCategory.Loot, new FineMask(offsets)));
                    }
                    else throw new ArgumentException("fine.foreground.invalid_address_kind");
                    if (!geometry.FitsCells(new HashSet<FineCell>(cells)))
                        throw new ArgumentException("fine.foreground.invalid_placement");
                    string identity = RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(writer =>
                    {
                        writer.Write(floorTag);
                        writer.Write(assignment);
                        writer.Write(option);
                        writer.Write(container);
                        writer.Write(lineage);
                        foreach (var cell in cells.OrderBy(cell => cell)) { writer.Write(cell.X); writer.Write(cell.Y); }
                    }));
                    return new LootNode(assignment, option, container, identity, cells);
                }

                Deployment Compile(CapturedTrap trap, Address address, int index)
                {
                    if (trap.InRoom == address.Segment.HasValue)
                        throw new ArgumentException("fine.foreground.invalid_address_kind");
                    var shape = rows.Single(r => r.Kind == "Trap" && r.Id == trap.OptionId).Values;
                    var triggerShape = rows.Single(r => r.Kind == "Trigger" && r.Id == trap.OptionId).Values;
                    FineCell[] Offsets(int width, int height) => Rectangle(width, height)
                        .Select(cell => FineProjection.Rotate(cell, width, height, address.Orientation)).ToArray();
                    var mask = Offsets(shape[1], shape[2]);
                    var triggerMask = Offsets(triggerShape[0], triggerShape[1]);
                    string routeIdentity = "";
                    FineCell[] fixture, trigger;
                    if (trap.InRoom)
                    {
                        var room = floor.Layout.Rooms.Single(r => r.RoomInstanceId == trap.ContainerId);
                        var roomShape = catalog.Rooms.Single(r => r.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint;
                        FineCell Project(FineCell cell) => FineProjection.ToFloor(address.RoomLocal.Offset(cell.X, cell.Y),
                            checked(roomShape.Width * FineProjection.Scale), checked(roomShape.Height * FineProjection.Scale),
                            room.Anchor, room.Orientation);
                        fixture = mask.Select(Project).ToArray();
                        trigger = triggerMask.Select(Project).ToArray();
                        if (!geometry.ContainsStationBody("room:" + room.RoomInstanceId, fixture) ||
                            !geometry.ContainsStationBody("room:" + room.RoomInstanceId, trigger))
                            throw new ArgumentException("fine.foreground.invalid_placement");
                        if (!fixtures.TryGetValue(room.RoomInstanceId, out var roomFixtures))
                            fixtures.Add(room.RoomInstanceId, roomFixtures = new List<(FineCategory, int, FineCell[])>());
                        roomFixtures.Add((FineCategory.Trap, shape[0], fixture));
                    }
                    else
                    {
                        int segment = address.Segment.Value;
                        var anchor = projection.AtPassage(trap.ContainerId, segment, address.RoomLocal);
                        if (!projection.SegmentTile(anchor).Equals(trap.Tile))
                            throw new ArgumentException("fine.foreground.incorrect_passage_segment");
                        routeIdentity = anchor.Lineage;
                        FineCell Project(FineCell cell) => projection.ToPassageCell(trap.ContainerId, segment,
                            address.RoomLocal.Offset(cell.X, cell.Y));
                        fixture = mask.Select(Project).ToArray();
                        trigger = triggerMask.Select(Project).ToArray();
                        if (!passages.TryGetValue(trap.ContainerId, out var passageFixtures))
                            passages.Add(trap.ContainerId, passageFixtures = new List<(FineFloorProjection.PassageAddress, FineCategory, FineMask)>());
                        passageFixtures.Add((anchor, FineCategory.Trap, new FineMask(mask)));
                    }
                    if (!geometry.FitsCells(new HashSet<FineCell>(fixture)) || trigger.Except(fixture).Any())
                        throw new ArgumentException("fine.foreground.invalid_placement");
                    string identity = RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(writer =>
                    {
                        writer.Write(Executable);
                        writer.Write(ManifestSha256);
                        writer.Write(trap.Identity);
                        writer.Write(floorTag);
                        writer.Write(routeIdentity);
                        writer.Write(address.Segment ?? -1);
                        writer.Write(address.RoomLocal.X);
                        writer.Write(address.RoomLocal.Y);
                        writer.Write((int)address.Orientation);
                        foreach (var cell in trigger.OrderBy(cell => cell)) { writer.Write(cell.X); writer.Write(cell.Y); }
                    }));
                    var damage = config.PhaseFiveB.DamageProfiles.Single(d => d.CategoryId == MvpDungeonPlacementIds.TrapCategoryId &&
                        d.OptionId == trap.OptionId);
                    var effects = MvpPlacementEffectsResolver.ResolvePlacements(new[] {
                        new MvpDungeonPlacementEntry(MvpDungeonPlacementIds.TrapCategoryId, trap.OptionId, 0) }, config);
                    return new Deployment(trap, new FineTrapTrigger(trap.AssignmentId, identity, index, trigger,
                        damage.MinimumDamage, damage.MaximumDamage, engine.FineTrapSeverity(snapshot, trap.OptionId), effects.HeatPressure));
                }
            }
        }

        private ActiveFloorRunSnapshot Capture(SaveData runtime, MonsterContinuityState continuity)
        {
            var snapshot = ActiveFloorRunSnapshot.Create(owned, validationContext.Production, inputs.Configuration,
                validationContext.Limits, inputs.Loot, null, runtime, RunPostureResolver.BalancedId,
                inputs.TrapPermission(runtime.completedResearch), continuity, SettlementKnowledge.AtPredecessor(runtime),
                nativeRuntimeSpatial: owned.FinePublication != null, monsterRules: inputs.Monsters);
            snapshot.BindActiveMana(inputs.Progression.Combat.Identity);
            return snapshot;
        }

        private Expedition Admit(State state, FineOuterTime origin, long? opportunity = null, string nativePredecessor = null)
        {
            if (OccupiedAt(state, 0) || state.Expeditions.Values.Count(p => !p.RetiredAt.IsInitialized) >= inputs.TwoFloor.Capacity)
                throw new InvalidOperationException("fine.foreground.admission_occupied");
            int nextSequence = Math.Max(1, state.Runtime.runHistory.NextRunSequence);
            if (nextSequence == int.MaxValue)
                throw new InvalidOperationException("fine.foreground.work_exhausted");

            Restore(state, origin);
            var config = inputs.Configuration;
            var rules = inputs.Progression.Combat;
            var met = state.Continuity.ForParty();
            var snapshot = Capture(state.Runtime, met);
            byte[] admissionRuntime = native ? RecordExactRuntime(state.Runtime) : null;
            byte[] admissionContinuity = native ? ContinuityBytes(met) : null;
            string runId = RunSimulationService.RunId(nextSequence);
            var comers = RunPartyGenerator.Create(config.PhaseFiveB, runId);
            var talk = Talk(state);
            var (levels, elite, goal, goalFloor) = inputs.Progression.Visitors.Choose(runId, comers.Members.Count, talk, state.Reports.Returned);
            var roster = ActualAdmittedRoster.FromSelection(comers, levels, elite);
            var admission = new ActualCombatAdmission(rules, roster, snapshot.Floors.Select(floor => floor.EntranceSocket));
            admission.Validate(snapshot);
            var floors = openFloors;
            if (checked(roster.Members.Count * floors.Sum(floor => floor.Deployments.Length)) > maximumEvents)
                throw new InvalidOperationException("fine.foreground.work_exhausted");
            var party = roster.CreateParty(config.PhaseFiveB, runId, rules, inputs.Progression.Visitors.Elite);
            var visit = floors[0];
            var admitted = party.Members.Select(member =>
            {
                var body = rows.Single(r => r.Id == member.ClassId && r.Kind == "Actor").Values;
                return new FineMotion.ActorDefinition(roster.Members[member.MemberOrdinal].Id, default,
                    new FineMask(Rectangle(body[0], body[1])), body[2], member.CurrentHealth, member.TrapExpertise,
                    member.FormationPriority, runId + "/" + visit.Floor);
            }).ToArray();
            var anchors = visit.Pack(admitted) ?? throw new InvalidOperationException("fine.foreground.entrance_pack");
            var actors = admitted.Select(actor => new FineMotion.ActorDefinition(actor.Id, anchors[actor.Id], actor.Mask,
                actor.DryFeetPerSecond, actor.Health, actor.TrapExpertise, actor.RolePriority, actor.Visit));
            var places = MeetMonsters(state, visit, state.Continuity, origin);
            var motion = new FineMotion(visit.Geometry, actors.Concat(DeployDefenders(visit, state.Continuity, runId, places)),
                timing[0], timing[1], timing[4], NewContacts(visit, snapshot));
            var identity = RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(writer =>
            {
                writer.Write(Executable);
                writer.Write(nativePredecessor ?? opportunityPredecessor);
                writer.Write(ManifestSha256);
                writer.Write(FineRetreatPolicy.ProtectedId);
                writer.Write(1);
                writer.Write(origin.Milliseconds);
                writer.Write(origin.SubMillisecond);
                writer.Write(automaticMovement);
                writer.Write(opportunity.HasValue);
                if (opportunity.HasValue) writer.Write(opportunity.Value);
                writer.Write(admission.Capture(nextSequence, snapshot, inputs.TwoFloor.Timing));
                writer.Write(ApparatusBytes(state.Apparatus));
                foreach (var deployment in floors.SelectMany(floor => floor.Deployments)) writer.Write(deployment.Trigger.PlacementBinding);
                foreach (var floor in floors)
                {
                    foreach (var node in floor.Loot) writer.Write(node.Identity);
                    writer.Write(DefenderIdentity(floor, state.Continuity, floor == visit ? places : null));
                }
            }));
            var expedition = new Expedition {
                Sequence = nextSequence, Identity = identity, AdmittedAt = origin, ActiveAt = origin, Motion = motion, Roster = roster,
                Snapshot = snapshot, AdmissionRuntime = admissionRuntime, AdmissionContinuity = admissionContinuity,
                AdmissionPlacements = native ? placements : null, Floors = floors, Admitted = met,
                Goal = goal, GoalFloor = goalFloor, Heard = talk.Skip(1).ToArray(), DepthObjective = ObjectiveOf(goal, goalFloor)
            };
            state.Expeditions.Add(nextSequence, expedition);
            state.Runtime.runHistory.NextRunSequence = checked(nextSequence + 1);
            FindIdleTraps(state, expedition);
            Plan(state, expedition, origin);
            return expedition;
        }

        // The monsters as this party finds them: as they are now, or as they were at its admission if the dungeon has them no more.
        private static MonsterContinuityState ConditionFor(State state, Expedition party)
        {
            var now = state.Continuity.Records.ToDictionary(record => record.AssignmentId, StringComparer.Ordinal);
            return party.Admitted.With(party.Admitted.Records.Select(record =>
                (now.TryGetValue(record.AssignmentId, out var live) ? live : record).Copy(latestVisit: null)));
        }

        private IEnumerable<FineMotion.ActorDefinition> DeployDefenders(Visit visit, MonsterContinuityState state, string run,
            IReadOnlyDictionary<string, FineCell> places)
        {
            foreach (var defender in visit.Defenders)
            {
                var record = state.Records.Single(row => row.AssignmentId == defender.Assignment);
                if (record.RevivalRequired || record.Health == 0) continue;
                yield return DefenderBody(visit, defender, run, places.TryGetValue(defender.Assignment, out var place) ? place : defender.Anchor, record.Health);
            }
        }

        private static FineMotion.ActorDefinition DefenderBody(Visit visit, Defender defender, string run, FineCell anchor, int health) =>
            new FineMotion.ActorDefinition(run + "/" + defender.Assignment, anchor, defender.Mask,
                defender.Speed, health, visit: run + "/" + visit.Floor, adventurer: false,
                station: defender.Station, orientation: defender.Orientation);

        private static string DefenderIdentity(Visit visit, MonsterContinuityState state, IReadOnlyDictionary<string, FineCell> places) =>
            RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(writer =>
            {
                writer.Write(visit.Defenders.Length);
                foreach (var defender in visit.Defenders)
                {
                    var record = state.Records.Single(row => row.AssignmentId == defender.Assignment);
                    writer.Write(defender.Assignment);
                    writer.Write(record.ProfileOf(defender.Option));
                    writer.Write(defender.Station);
                    var stands = places != null && places.TryGetValue(defender.Assignment, out var place) ? place : defender.Anchor;
                    writer.Write(stands.X);
                    writer.Write(stands.Y);
                    writer.Write(defender.Orientation);
                    writer.Write(defender.Mask.Offsets.Count);
                    foreach (var offset in defender.Mask.Offsets) { writer.Write(offset.X); writer.Write(offset.Y); }
                    writer.Write(record.Level);
                    writer.Write(record.Health);
                    writer.Write(record.RevivalRequired);
                    writer.Write(record.AwaitingFullRestoration);
                }
            }));

        private static IEnumerable<FineCell> Rectangle(int width, int height) =>
            from x in Enumerable.Range(0, width) from y in Enumerable.Range(0, height) select new FineCell(x, y);

        internal void Observe()
        {
            RequireIdle();
            AcceptObservation(time.CaptureForegroundObservation(root));
        }

        private void AcceptObservation(ForegroundObservation observation)
        {
            if (observation.Context != ForegroundObservationContext.EligibleForeground ||
                !observation.IsCurrentFor(time) || !observation.Matches(root, rootRuntime))
                throw new InvalidOperationException(Invalid);
            if (observation.CapturedThrough == confirmed.Clock.AcceptedThrough.Milliseconds) return;
            // Consecutive observed endpoints contain no outside command. The
            // newest authenticated endpoint regenerates the same exact cuts.
            bool replace = transcript.Count != 0 && transcript[transcript.Count - 1].Observation != null;
            if (!replace) ReserveTranscriptInput();
            var next = confirmed.Fork();
            next.Clock.Accept(observation.CapturedThrough);
            if (replace) transcript[transcript.Count - 1] = new Input(observation);
            else transcript.Add(new Input(observation));
            confirmed = next;
        }

        internal int AdmitManual(string nativePredecessor = null)
        {
            RequireInputBoundary();
            var next = confirmed.Fork();
            var expedition = Admit(next, next.Clock.ProcessedThrough, nativePredecessor: nativePredecessor);
            // Only a detached expedition keeps its inputs. A native dungeon is saved as its state.
            if (owner != null) transcript.Add(new Input(expedition.Sequence));
            confirmed = next;
            return expedition.Sequence;
        }

        internal void StartStep(string actor, int dx, int dy) => StartStep(sequence, actor, dx, dy);

        internal void StartStep(int run, string actor, int dx, int dy)
        {
            RequireInputBoundary();
            if (automaticMovement) throw new InvalidOperationException("fine.foreground.ordinary_movement_is_endogenous");
            var next = confirmed.Fork();
            var expedition = next.Expeditions[run];
            if (expedition.RetiredAt.IsInitialized) throw new InvalidOperationException("fine.foreground.retired");
            if (expedition.TransferDue.IsInitialized || expedition.LandingBlocked || expedition.WaitingForVacancy)
                throw new InvalidOperationException("fine.foreground.transfer_waiting");
            if (expedition.Collections.Any(collection => collection.Collector == actor))
                throw new InvalidOperationException("fine.foreground.collector_committed");
            if (expedition.CombatStalled || expedition.RetreatRequired ||
                !expedition.Motion.InspectCommitted().Any(body => body.Id == actor && body.Adventurer))
                throw new InvalidOperationException("fine.foreground.motion_refused");
            expedition.Motion.ReachDecisionTime(next.Clock.ProcessedThrough.ElapsedSince(expedition.AdmittedAt));
            if (expedition.Motion.Start(new[] { new FineMotion.Request(actor, dx, dy) }).Length != 1)
                throw new InvalidOperationException("fine.foreground.motion_refused");
            transcript.Add(new Input(run, actor, dx, dy));
            confirmed = next;
        }

        private void RequireInputBoundary()
        {
            RequireIdle();
            if (owner != null) ReserveTranscriptInput();
            if (!confirmed.Clock.ProcessedThrough.Equals(confirmed.Clock.AcceptedThrough))
                throw new InvalidOperationException("fine.foreground.owed_prefix");
        }

        // A reconstruction owns an isolated replay and a pinned confirmed
        // state. Its pending transaction has the same visibility boundary as
        // ordinary execution; no partially drained timestamp is a result.
        internal sealed class ReferenceReconstruction
        {
            private readonly FineDetachedForeground source, replay;
            private readonly State expected;
            private readonly Input[] inputs;
            private int inputIndex;
            private object pending;

            internal ReferenceReconstruction(FineDetachedForeground source, bool reverseParties)
            {
                if (!source.RootCurrent()) throw new InvalidOperationException(Invalid);
                this.source = source;
                expected = source.confirmed;
                inputs = source.transcript.ToArray();
                replay = Open(source.owner, source.time, source.validationContext, source.manifest,
                    source.placements, source.admitImmediately, source.automaticMovement);
                if (source.admitImmediately && replay.AdmissionIdentity != source.AdmissionIdentity)
                    throw new InvalidOperationException(Invalid);
                replay.reversePartyEnumeration = reverseParties;
            }

            internal int Cuts { get; private set; }
            internal int RetainedInputs => inputs.Length;
            internal int ProjectionBytes { get; private set; }
            internal bool Complete { get; private set; }
            internal bool MatchesConfirmed { get; private set; }

            // One work unit applies an input, advances one private slice, or
            // verifies the result. Cut promotion uses the exact same reducer
            // and full-delta verification as foreground execution.
            internal bool Continue(int work, int eventsPerSlice)
            {
                if (work <= 0 || eventsPerSlice <= 0)
                    throw new ArgumentOutOfRangeException(work <= 0 ? nameof(work) : nameof(eventsPerSlice));
                if (!source.RootCurrent()) throw new InvalidOperationException(Invalid);
                while (!Complete && work-- > 0)
                {
                    bool hasInput = inputIndex < inputs.Length;
                    var end = hasInput ? replay.AcceptedThrough : expected.Clock.ProcessedThrough;
                    int order = replay.ProcessedThrough.CompareTo(end);
                    if (order > 0) throw new InvalidOperationException(Invalid);
                    if (order < 0)
                    {
                        pending ??= replay.Begin();
                        if (replay.Advance(pending, eventsPerSlice))
                        {
                            replay.Promote(pending);
                            pending = null;
                            Cuts = checked(Cuts + 1);
                        }
                        continue;
                    }

                    if (hasInput)
                    {
                        var input = inputs[inputIndex++];
                        if (input.Observation != null) replay.AcceptObservation(input.Observation);
                        else if (input.ManualAdmission)
                        {
                            if (replay.AdmitManual() != input.Sequence) throw new InvalidOperationException(Invalid);
                        }
                        else replay.StartStep(input.Sequence, input.Actor, input.Dx, input.Dy);
                        continue;
                    }

                    MatchesConfirmed = source.Matches(expected, replay.confirmed);
                    ProjectionBytes = expected.Expeditions.Values.Sum(p => p.Motion?.CanonicalProjection().Length ?? 0) +
                        source.ApparatusBytes(expected.Apparatus).Length + Encoding.UTF8.GetByteCount(SaveJson.Write(expected.Runtime));
                    Complete = true;
                }
                return Complete;
            }
        }

        internal ReferenceReconstruction BeginReferenceReconstruction(bool reverseParties = false) =>
            new ReferenceReconstruction(this, reverseParties);

        // Effect receipts are outputs and never accepted as replay inputs.
        internal bool VerifyReference(int grant, out int cuts, out int retainedInputs, out int projectionBytes, bool reverseParties = false)
        {
            if (grant <= 0) throw new ArgumentOutOfRangeException(nameof(grant));
            var reconstruction = BeginReferenceReconstruction(reverseParties);
            while (!reconstruction.Continue(64, grant)) { }
            cuts = reconstruction.Cuts;
            retainedInputs = reconstruction.RetainedInputs;
            projectionBytes = reconstruction.ProjectionBytes;
            return reconstruction.MatchesConfirmed;
        }

        private void ReserveTranscriptInput()
        {
            if (transcript.Count >= serializationLimits.MaximumCollectionRecords)
                throw new InvalidOperationException("fine.foreground.work_exhausted");
        }

        private bool RootCurrent() => owner == null || ReferenceEquals(owner.CanonicalSession, root) &&
            !owner.CanonicalPublicationPending && !owner.RequiresCanonicalRecovery && lineage.Matches(root);

        private void RequireIdle()
        {
            if (current != null || !RootCurrent()) throw new InvalidOperationException(Invalid);
        }

        private sealed class RetreatStorageException : InvalidOperationException
        {
            internal RetreatStorageException() : base("fine.foreground.retreat_storage_exhausted") { }
        }

        private enum Work { Cloning, Navigation, Combat, Validation, Promotion }

        private sealed class WorkMeasurements
        {
            internal readonly long[] Ticks = new long[Enum.GetValues(typeof(Work)).Length];
            internal readonly int[] Calls = new int[Enum.GetValues(typeof(Work)).Length];
        }

        private readonly struct WorkSample : IDisposable
        {
            private readonly WorkMeasurements measurements;
            private readonly int bucket;
            private readonly long started;

            internal WorkSample(WorkMeasurements measurements, Work work)
            {
                this.measurements = measurements;
                bucket = (int)work;
                started = measurements == null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
            }

            public void Dispose()
            {
                if (measurements == null) return;
                measurements.Calls[bucket]++;
                measurements.Ticks[bucket] += System.Diagnostics.Stopwatch.GetTimestamp() - started;
            }
        }

        private WorkMeasurements measurements;
        internal void MeasureWork() => measurements = new WorkMeasurements();

        internal (string Kind, int Calls, double Milliseconds)[] MeasuredWork() =>
            Enum.GetValues(typeof(Work)).Cast<Work>().Select(work =>
                (work.ToString(), measurements.Calls[(int)work],
                    measurements.Ticks[(int)work] * 1000d / System.Diagnostics.Stopwatch.Frequency)).ToArray();

        private WorkSample Measure(Work work) => new WorkSample(measurements, work);

        internal object Begin()
        {
            RequireIdle();
            using (Measure(Work.Cloning)) current = new Transaction(confirmed);
            return current.Token;
        }

        private Transaction Require(object token)
        {
            if (current == null || !ReferenceEquals(current.Token, token) ||
                !ReferenceEquals(current.Prior, confirmed) || !RootCurrent())
                throw new InvalidOperationException(Invalid);
            return current;
        }

        internal bool Advance(object token, int grant, int retreatWork = 256, int? retreatStateCapacity = null)
        {
            if (grant <= 0 || retreatWork <= 0 || retreatStateCapacity <= 0)
                throw new ArgumentOutOfRangeException(nameof(grant));
            var tx = Require(token);
            try
            {
                var clock = tx.Working.Clock;
                if (!clock.InProgress.IsInitialized && tx.Applied > 0) return true;
                var next = Frontier(tx.Working);
                if (!clock.InProgress.IsInitialized && next.HasValue) clock.Begin(next.Value);
                if (clock.TryClose(next, false)) return true;
                while (grant-- > 0)
                {
                    if (tx.Applied >= maximumEvents)
                        throw new InvalidOperationException("fine.foreground.work_exhausted");
                    if (!Apply(tx.Working, next.Value, retreatWork, retreatStateCapacity)) return false;
                    tx.Applied++;
                    next = Frontier(tx.Working);
                    if (clock.TryClose(next, false)) return true;
                }
                return false;
            }
            catch (RetreatStorageException)
            {
                // No cut was consumed. Keep its frontier for a larger
                // permitted grant or an explicit caller-directed abandonment.
                throw;
            }
            catch
            {
                current = null;
                throw;
            }
        }

        internal void Abandon(object token)
        {
            Require(token);
            current = null;
        }

        internal void Promote(object token)
        {
            while (!TryPromote(token, maximumEvents)) { }
        }

        internal bool TryPromote(object token, int grant)
        {
            if (grant <= 0) throw new ArgumentOutOfRangeException(nameof(grant));
            using var promotion = Measure(Work.Promotion);
            var tx = Require(token);
            if (tx.Working.Clock.InProgress.IsInitialized ||
                !tx.Working.Clock.ProcessedThrough.IsInitialized ||
                tx.Working.Clock.ProcessedThrough.CompareTo(tx.Prior.Clock.ProcessedThrough) <= 0)
                throw new InvalidOperationException("fine.foreground.incomplete_boundary");
            // Only the typed reducers in Apply can construct Working. Re-execute the
            // exact cut to validate its complete permitted projection before adoption.
            if (tx.Validation == null)
            {
                using (Measure(Work.Cloning)) tx.Validation = tx.Prior.Fork();
                var first = Frontier(tx.Validation);
                if (first.HasValue) tx.Validation.Clock.Begin(first.Value);
            }
            var expected = tx.Validation;
            var next = Frontier(expected);
            while (tx.Revalidated < tx.Applied && grant-- > 0)
            {
                if (!Apply(expected, next.Value)) return false;
                tx.Revalidated++;
                next = Frontier(expected);
            }
            if (tx.Revalidated < tx.Applied) return false;
            bool aligned;
            using (Measure(Work.Validation)) aligned = expected.Clock.TryClose(next, false) && Matches(expected, tx.Working);
            if (!aligned)
            {
                current = null;
                throw new InvalidOperationException("fine.foreground.invalid_delta");
            }
            confirmed = expected;
            current = null;
            return true;
        }

        private FineForegroundClock.Cut? Frontier(State state)
        {
            var clock = state.Clock;
            var next = clock.NextTick(state.TickOrdinal, tickWidth);
            IEnumerable<Expedition> parties = state.Expeditions.Values;
            if (reversePartyEnumeration) parties = parties.Reverse();
            foreach (var party in parties.Where(p => !p.RetiredAt.IsInitialized))
            {
                next = clock.SelectExpeditionMotion(party.AdmittedAt, party.Sequence, party.Motion, next);
                if (party.DecisionDue.IsInitialized)
                    next = clock.Select(new FineForegroundClock.Cut(party.DecisionDue,
                        FineForegroundPhase.Decision, party.Sequence), next);
                if (party.Combat?.NextRoundAt is long roundDue)
                    next = clock.Select(new FineForegroundClock.Cut(party.AdmittedAt.AddMicroseconds(roundDue),
                        FineForegroundPhase.Action, party.Sequence), next);
                if (party.Collections.Count != 0)
                    next = clock.Select(new FineForegroundClock.Cut(party.AdmittedAt.AddMicroseconds(party.Collections[0].Due),
                        FineForegroundPhase.Collection, party.Sequence, eventIndex: party.Attempted.Count - party.Collections.Count), next);
                if (party.TransferDue.IsInitialized && party.TransferDue.CompareTo(clock.AcceptedThrough) <= 0)
                {
                    int destination = party.FloorOrdinal + 1;
                    bool incoming = !OccupiedAt(state, destination) && CanPack(party);
                    var phase = incoming && !party.MaintenanceAt.Equals(party.TransferDue)
                        ? FineForegroundPhase.Maintenance : FineForegroundPhase.Occupation;
                    next = clock.Select(new FineForegroundClock.Cut(party.TransferDue, phase, party.Sequence), next);
                }
                else if (party.WaitingForVacancy && clock.InProgress.IsInitialized &&
                    !OccupiedAt(state, party.FloorOrdinal + 1))
                {
                    int generation = state.MaintenanceGeneration;
                    var phase = CanPack(party) && !party.MaintenanceAt.Equals(clock.InProgress)
                        ? FineForegroundPhase.Maintenance : FineForegroundPhase.Occupation;
                    next = clock.Select(new FineForegroundClock.Cut(clock.InProgress, phase, party.Sequence,
                        generation: generation), next);
                }
                else if (!party.TransferDue.IsInitialized && !party.WaitingForVacancy &&
                    clock.InProgress.IsInitialized && (!party.LandingBlocked && CanResolveTerminal(party) || Stuck(party, clock.InProgress) &&
                        !(clock.LastApplied?.CompareTo(new FineForegroundClock.Cut(clock.InProgress, FineForegroundPhase.Terminal, party.Sequence)) >= 0)))
                    next = clock.Select(new FineForegroundClock.Cut(clock.InProgress, FineForegroundPhase.Terminal, party.Sequence), next);
            }
            if (state.PendingMaintenance.IsInitialized)
                next = clock.Select(new FineForegroundClock.Cut(state.PendingMaintenance, FineForegroundPhase.Maintenance, 0,
                    generation: state.MaintenanceGeneration), next);
            // An opportunity is behind all existing work at this time, even
            // maintenance created in a later generation by a genuine landing.
            if (state.NextOpportunity is long deadline)
            {
                var at = new FineOuterTime(deadline, 0);
                if (!next.HasValue || at.CompareTo(next.Value.At) < 0)
                {
                    int generation = at.Equals(clock.InProgress) ? clock.LastApplied?.Generation ?? 0 : 0;
                    next = clock.Select(new FineForegroundClock.Cut(at, FineForegroundPhase.Admission,
                        state.OpportunityOrdinal, generation), next);
                }
            }
            return next;
        }

        private static bool OccupiedAt(State state, int floor) =>
            state.Expeditions.Values.Any(p => !p.RetiredAt.IsInitialized && p.FloorOrdinal == floor);

        // Every visit ends (Review 2, A1): nothing of this party is due any more, and it is not at its exit. Without help it
        // would stand here forever and keep its floor occupied. It turns back once, and when it cannot even get back to the
        // entrance it leaves from where it stands.
        // A monster that still walks may open the way or start a fight, so the party waits for it, but not for ever.
        private bool Stuck(Expedition party, FineOuterTime now) => automaticMovement && !party.DecisionDue.IsInitialized &&
            party.Collections.Count == 0 && party.Combat?.NextRoundAt == null && !party.Motion.PartyMoves &&
            (!party.Motion.NextDeadline.HasValue || CanResolveTerminal(party) || now.ElapsedSince(party.ActiveAt) >= patience);

        // Both flags together say that the party could not go on. `CombatStalled` alone only exists in older saves, whose
        // parties turn back when they are opened.
        private static void TurnBack(Expedition party)
        {
            party.Combat = null;
            party.CombatStalled = party.RetreatRequired = true;
        }

        private bool CanResolveTerminal(Expedition party)
        {
            var visit = party.Floor;
            if (party.Collections.Count != 0 || party.Motion.PartyMoves) return false;
            var survivors = party.Motion.InspectCommitted().Where(actor => actor.Adventurer).ToArray();
            if (survivors.Length == 0) return true;
            if (party.CombatStalled && !party.RetreatRequired || party.Combat?.NextRoundAt != null) return false;
            string terminal = party.RetreatRequired ? visit.Geometry.EntranceRegion : visit.Completion;
            return survivors.All(actor => actor.Mask.At(actor.Anchor).All(cell => visit.Geometry.Region(cell) == terminal));
        }

        private FineTrapContacts NewContacts(Visit visit, ActiveFloorRunSnapshot snapshot) => new FineTrapContacts(
            visit.Deployments.Select(deployment =>
            {
                var trigger = deployment.Trigger;
                return new FineTrapTrigger(trigger.AssignmentId, trigger.PlacementBinding, trigger.Sequence, trigger.Cells,
                    trigger.MinimumDamage, trigger.MaximumDamage, engine.FineTrapSeverity(snapshot, deployment.Owner.OptionId),
                    trigger.HeatPressure);
            }), trapInterval, inputs.Configuration.PhaseFiveB.TrapMitigationCoefficient, null);

        private RunParty CurrentParty(Expedition expedition)
        {
            var party = expedition.Roster.CreateParty(inputs.Configuration.PhaseFiveB,
                RunSimulationService.RunId(expedition.Sequence), inputs.Progression.Combat, inputs.Progression.Visitors.Elite);
            foreach (var member in party.Members)
                member.ApplyDamage(checked(member.CurrentHealth -
                    expedition.Motion.Health(expedition.Roster.Members[member.MemberOrdinal].Id)));
            return party;
        }

        private bool Apply(State state, FineForegroundClock.Cut cut, int retreatWork = 256,
            int? retreatStateCapacity = null)
        {
            if (cut.Phase == FineForegroundPhase.Tick) CreditTick(state, cut);
            else if (cut.Phase == FineForegroundPhase.Maintenance) RestoreVacant(state, cut);
            else if (cut.Phase == FineForegroundPhase.Admission) ConsumeOpportunity(state, cut);
            else
            {
                var party = state.Expeditions[checked((int)cut.Ordinal)];
                if (cut.Phase == FineForegroundPhase.Terminal && !CanResolveTerminal(party) && !party.RetreatRequired)
                {
                    TurnBack(party);
                    party.DecisionDue = cut.At.AddMicroseconds(1);
                }
                else if (cut.Phase == FineForegroundPhase.Terminal) ResolveCompletion(state, party, cut);
                else if (cut.Phase == FineForegroundPhase.Occupation) Land(state, party, cut);
                else if (cut.Phase == FineForegroundPhase.Motion)
                {
                    var arrivals = party.Motion.CompleteTransitionsAt(cut.At.ElapsedSince(party.AdmittedAt));
                    party.Withdrawal?.RecordArrivals(arrivals);
                    RecordTraversedOpenings(party, arrivals);
                    NotePassedTraps(state, party, arrivals);
                    RecordRouteEvidence(state, party, arrivals);
                    if (arrivals.Any(arrival => arrival.Adventurer)) party.ActiveAt = cut.At;
                    MarkDecision(party, cut.At);
                    ObserveDefenders(state, party);
                    if (!party.RetreatRequired && party.Combat?.NextRoundAt == null)
                        OfferCollections(party, arrivals.Select(arrival => arrival.Id));
                }
                else if (cut.Phase == FineForegroundPhase.Action)
                {
                    party.ActiveAt = cut.At;
                    ApplyCombat(state, party, cut.At.ElapsedSince(party.AdmittedAt));
                    MarkDecision(party, cut.At);
                }
                else if (cut.Phase == FineForegroundPhase.Collection)
                {
                    party.ActiveAt = cut.At;
                    Collect(party, cut.At.ElapsedSince(party.AdmittedAt));
                    MarkDecision(party, cut.At);
                }
                else if (cut.Phase == FineForegroundPhase.Decision)
                {
                    if (!Plan(state, party, cut.At, retreatWork, retreatStateCapacity)) return false;
                }
                else if (cut.Phase == FineForegroundPhase.Trap)
                {
                    party.ActiveAt = cut.At;
                    var contact = party.Motion.NextTrapContact;
                    var deployed = party.Floor.Deployments.Single(d => d.Trigger.PlacementBinding == contact?.Trigger.PlacementBinding);
                    if (contact.Due != cut.At.ElapsedSince(party.AdmittedAt) || contact.Exposure.Count == 0 ||
                        contact.Exposure.Except(deployed.Trigger.Cells).Any())
                        throw new InvalidOperationException(Invalid);
                    var decision = state.Apparatus.Authorize(deployed.Owner, state.Runtime.validatedCanonicalSpatialState, Corridors(state));
                    var caught = party.Motion.InspectCommitted().SingleOrDefault(body => body.Id == contact.Actor);
                    var outcome = party.Motion.ResolveTrapContact(contact, decision);
                    // Fear and the first attacker of somebody who falls here go at this moment, not only after the next round.
                    party.Combat?.EndWhatIsOver();
                    if (outcome.Reason != FineTrapResolution.RecipientDefeated)
                        party.NoteTrap(deployed, outcome.Reason == FineTrapResolution.AlreadyActivated ? TrapAuthorization.AlreadyActivated : decision,
                            outcome.AppliedDamage, outcome.AppliedDamage > 0 && outcome.HealthAfter == 0);
                    if (outcome.Reason == FineTrapResolution.Activated)
                    {
                        if (caught.Id != null) Note(state, party, default, deployed.Owner.AssignmentId, caught, outcome.AppliedDamage,
                            outcome.AppliedDamage > 0 && outcome.HealthAfter == 0);
                        party.ReachedAssignments.Add(deployed.Owner.AssignmentId);
                        state.Apparatus = state.Apparatus.SetReady(deployed.Owner.AssignmentId, false);
                        foreach (var other in state.Expeditions.Values) FindIdleTraps(state, other);
                    }
                    MarkDecision(party, cut.At);
                }
                else throw new InvalidOperationException(Unsupported);
            }
            if (cut.Phase == FineForegroundPhase.Tick || cut.Phase == FineForegroundPhase.Terminal) WakeVisitors(state, cut.At.Milliseconds);
            state.Clock.RecordApplied(cut);
            return true;
        }

        // Nobody comes while the dungeon is not worth a visit. Whether it is worth one again depends on how the latest visit
        // ended and on the Heat, so that is asked again as time goes on, not only after an edit.
        private void WakeVisitors(State state, long now)
        {
            if (!nativeScheduleSeeded || state.NextOpportunity.HasValue) return;
            long interval = NativeOpportunityInterval(state.Runtime, validationContext);
            if (interval > 0) state.NextOpportunity = checked(now + interval);
        }

        // A trap that can do nothing holds nobody up, but the player is told that the party would have met it.
        private void NotePassedTraps(State state, Expedition party, IEnumerable<FineMotion.Arrival> arrivals)
        {
            var idle = party.Motion.IgnoredTraps.ToHashSet(StringComparer.Ordinal);
            if (idle.Count == 0) return;
            foreach (var trap in party.Floor.Deployments.Where(trap => idle.Contains(trap.Owner.AssignmentId) &&
                party.TrapResults.All(item => item.AssignmentId != trap.Owner.AssignmentId)))
                if (arrivals.Any(arrival => arrival.Adventurer && Swept(arrival).Overlaps(trap.Trigger.Cells)))
                    party.NoteTrap(trap, state.Apparatus.Authorize(trap.Owner, state.Runtime.validatedCanonicalSpatialState, Corridors(state)));
        }

        private static HashSet<FineCell> Swept(FineMotion.Arrival arrival) => arrival.Turn == null
            ? FineTranslation.ExposedCells(arrival.BeforeMask, arrival.Before,
                arrival.After.X - arrival.Before.X, arrival.After.Y - arrival.Before.Y)
            : new HashSet<FineCell>(arrival.Turn.Exposure.At(arrival.Before));

        private void RecordTraversedOpenings(Expedition expedition, IEnumerable<FineMotion.Arrival> arrivals)
        {
            if (expedition.Withdrawal != null) return; // The way back has its own map.
            var floor = expedition.Floor.Geometry;
            foreach (var arrival in arrivals)
            {
                if (!arrival.Adventurer) continue;
                var observer = expedition.ObserveAs(arrival.Id);
                var exposed = Swept(arrival);
                foreach (var point in exposed)
                foreach (var direction in Cardinal)
                {
                    var next = point.Offset(direction.X, direction.Y);
                    if (point.CompareTo(next) < 0 && exposed.Contains(next) &&
                        floor.Region(point) != floor.Region(next) && floor.OpenFace(point, next) &&
                        !expedition.KnownOpenings.Contains((point, next)))
                        observer.Openings.Add((point, next));
                }
                observer.Cells.UnionWith(exposed.Where(cell => !expedition.Known.Contains(cell)));
            }
        }

        private void MarkDecision(Expedition expedition, FineOuterTime at)
        {
            if (automaticMovement || expedition.RetreatRequired) expedition.DecisionDue = at;
        }

        private bool Plan(State state, Expedition expedition, FineOuterTime at, int retreatWork = 256,
            int? retreatStateCapacity = null)
        {
            using var navigation = Measure(Work.Navigation);
            if ((!automaticMovement && !expedition.RetreatRequired) || expedition.TransferDue.IsInitialized || expedition.WaitingForVacancy ||
                expedition.LandingBlocked || expedition.CombatStalled && !expedition.RetreatRequired)
            {
                expedition.DecisionDue = default;
                // The party is on its way down or waits for that. The monsters behind it go home.
                if (automaticMovement && !expedition.RetreatRequired)
                {
                    long now = at.ElapsedSince(expedition.AdmittedAt);
                    if (expedition.Motion.Now < now) expedition.Motion.ReachDecisionTime(now);
                    var walkers = new List<FineMotion.Request>();
                    WalkMonsters(expedition, walkers);
                    expedition.Motion.Start(walkers);
                }
                return true;
            }
            long due = at.ElapsedSince(expedition.AdmittedAt);
            if (expedition.Motion.Now < due) expedition.Motion.ReachDecisionTime(due);
            var visit = expedition.Floor;
            var floor = visit.Geometry;
            var bodies = expedition.Motion.InspectCommitted();
            var survivors = bodies.Where(actor => actor.Adventurer).ToArray();
            if (survivors.Length == 0)
            {
                expedition.DecisionDue = default;
                return true;
            }
            if (expedition.RetreatRequired)
            {
                if (expedition.Withdrawal == null)
                {
                    expedition.Withdrawal = new FineWithdrawal(floor, expedition.Motion,
                        FineRetreatPolicy.Resolve(FineRetreatPolicy.ProtectedId, 1), attachToCommittedMotion: true);
                    foreach (var opening in expedition.KnownOpenings.OrderBy(pair => pair.A).ThenBy(pair => pair.B))
                        expedition.Withdrawal.ObserveKnownConnection(opening.A, opening.B);
                    foreach (var cell in expedition.KnownCorpses.Where(expedition.Motion.HasCorpse).OrderBy(point => point))
                        expedition.Withdrawal.ObserveKnownCorpse(cell);
                    // Everybody gets a map of their own, also with nothing private to add. Otherwise what one member finds on
                    // the way back would be known to the others without being told.
                    foreach (var body in survivors)
                    {
                        var local = expedition.ObserveAs(body.Id);
                        expedition.Withdrawal.ObservePrivate(body.Id, local.Openings,
                            local.Corpses.Where(expedition.Motion.HasCorpse));
                    }
                    expedition.Withdrawal.Begin();
                    // Nobody turns round again, so the map of the way in has served its purpose.
                    expedition.ForgetMap();
                }
                if (expedition.Collections.Count == 0)
                {
                    var result = expedition.Withdrawal.Continue(retreatWork, retreatStateCapacity);
                    if (result == FineReturnProgress.Computing) return false;
                    if (result == FineReturnProgress.StorageExhausted)
                        throw new RetreatStorageException();
                    expedition.RetreatProgress = result;
                    expedition.Withdrawal.CloseLocalSearch();
                }
                expedition.DecisionDue = default;
                return true;
            }

            expedition.DecisionDue = default;
            var sensed = ObserveTerrain(expedition, visit, survivors);
            ObserveDefenders(state, expedition);
            ShareObservations(expedition, visit, survivors);
            OfferCollections(expedition, survivors.Where(body => sensed.Contains(body.Anchor) && !expedition.Motion.InFlight(body.Id))
                .Select(body => body.Id));
            // A monster that nobody can get at is passed (current game: `RecordBypass`). It gives no credit, because it was
            // never struck, and a fight still starts when it gets possible on the way.
            bool engaging = expedition.Combat != null && (expedition.Combat.NextRoundAt != null || CanEngage(expedition));
            if (!engaging) OfferCollections(expedition, survivors.Where(body => sensed.Contains(body.Anchor) && !expedition.Motion.InFlight(body.Id))
                .Select(body => body.Id), passing: true);
            if (!engaging && NothingLeft(expedition, survivors))
            {
                TurnBack(expedition);
                expedition.DecisionDue = at.AddMicroseconds(1);
                return true;
            }
            if (!engaging) ChooseBranches(expedition);
            string[] closed = ClosedBranches(expedition), entered = visit.Route.Forks.Select(fork => fork.OptionalBranchId).Except(closed).ToArray();
            // How far anybody of the party has been in a branch that it wants to see to its end.
            var wanted = visit.Route.Forks.Where(fork => entered.Contains(fork.OptionalBranchId)).Select(fork => (Branch: fork.OptionalBranchId,
                End: fork.Tiles.Length, Seen: survivors.Max(body => expedition.BranchVisits.TryGetValue((expedition.FloorOrdinal, fork.OptionalBranchId, body.Id),
                    out var been) ? been.Depth : 0))).Where(item => item.Seen < item.End).ToDictionary(item => item.Branch, item => item.Seen, StringComparer.Ordinal);
            var requests = new List<FineMotion.Request>();
            var entrance = visit.Entrance[0];
            int assemblyClearance = survivors.Max(body => Math.Max(
                body.Mask.Offsets.Max(cell => cell.X) - body.Mask.Offsets.Min(cell => cell.X) + 1,
                body.Mask.Offsets.Max(cell => cell.Y) - body.Mask.Offsets.Min(cell => cell.Y) + 1));
            bool allArrived = survivors.All(body => body.Mask.At(body.Anchor).All(cell => floor.Region(cell) == visit.Completion));
            foreach (var actor in survivors.OrderBy(body => body.RolePriority).ThenBy(body => body.Id, StringComparer.Ordinal))
            {
                expedition.Explored.Add((actor.Id, actor.Anchor));
                if (expedition.Motion.InFlight(actor.Id) || expedition.Motion.Held(actor.Id) ||
                    expedition.Collections.Any(item => item.Collector == actor.Id)) continue;
                var local = expedition.ObserveAs(actor.Id);
                var grid = floor.GridFor(actor.Mask);
                var observedDefenders = new Dictionary<string, DefenderObservation>(expedition.KnownDefenders, StringComparer.Ordinal);
                foreach (var fact in local.Defenders)
                    if (!observedDefenders.TryGetValue(fact.Key, out var prior) || DefenderObservation.Supersedes(fact.Value, prior))
                        observedDefenders[fact.Key] = fact.Value;
                var hostiles = observedDefenders.Values.Where(fact => !fact.Absent).ToArray();
                var nodes = visit.Loot.Where(node => !expedition.Attempted.Contains(node.Assignment) && !closed.Contains(node.Container) &&
                    node.Cells.Any(cell => local.Cells.Contains(cell) || expedition.Known.Contains(cell))).ToArray();
                // Nobody goes to the exit while a loot node of a required room is known and can be reached (L3), or while the party
                // wants to see a side branch to its end (L2).
                bool leavesLoot = !engaging && (wanted.Count > 0 || nodes.Any(node => entered.Contains(node.Container) ||
                    visit.Route.RequiredRooms.Any(required => required.Room.RoomInstanceId == node.Container)));
                var terminalMouths = local.Openings.Concat(expedition.KnownOpenings).SelectMany(pair => new[] { pair.A, pair.B })
                    .Where(cell => floor.Region(cell) == visit.Completion).Distinct().ToArray();
                var knownEnemies = hostiles.Where(enemy => engaging && enemy.Body.Station == expedition.Combat.Room)
                    .OrderBy(enemy => enemy.Body.Id, StringComparer.Ordinal).ToArray();
                bool AtTerminal(FineCell anchor) => grid.TryIndex(anchor, out int place) && grid.Region(place) == visit.Completion;
                // The first body clears the mouth by a full party-body span.
                // Merely crossing the room boundary would park two bodies
                // across a five-foot opening and strand the rear of the party.
                bool Parked(FineCell anchor) => AtTerminal(anchor) && (allArrived ||
                    actor.Mask.At(anchor).All(cell => terminalMouths.All(mouth =>
                        Math.Abs((long)cell.X - mouth.X) + Math.Abs((long)cell.Y - mouth.Y) > assemblyClearance)));
                bool assembling = !engaging;
                bool insideTerminal = assembling && AtTerminal(actor.Anchor);
                // The places from which this body would touch a loot node. Only there is it asked whether it can take the loot.
                var beside = new HashSet<FineCell>(nodes.SelectMany(node => node.Cells).SelectMany(cell => Cardinal.SelectMany(side =>
                    actor.Mask.Offsets.Select(offset => cell.Offset(side.X - offset.X, side.Y - offset.Y)))));
                bool Collects(LootNode node, FineCell anchor) => FinePlacement.HasCardinalAccess(floor, actor.Mask.At(anchor), node.Cells);
                if (insideTerminal && Parked(actor.Anchor)) continue;
                long AdvanceScore(FineCell anchor) => Math.Abs((long)anchor.X - entrance.X) + Math.Abs((long)anchor.Y - entrance.Y);
                // Who sees a way on takes it. First a part of the floor where this body has not been, then the part where it is,
                // then the rest. The distance from the entrance decides only within these: a hallway may lead back toward it.
                var been = new HashSet<string>(expedition.Explored.Where(place => place.Actor == actor.Id)
                    .Select(place => floor.Region(place.Anchor)).Where(region => region != null), StringComparer.Ordinal);
                string within = floor.Region(actor.Anchor);
                int Novelty(FineCell anchor)
                {
                    string region = floor.Region(anchor);
                    return region != null && !been.Contains(region) && floor.OptionalAt(anchor).Branch == null ? 2 : region == within ? 1 : 0;
                }
                int novelty = -1;

                var knownBodies = survivors.Where(other => other.Id != actor.Id)
                    .Select(other => (Body: other, Profile: expedition.Roster.Members.Single(member => member.Id == other.Id).ClassId))
                    .Concat(hostiles.Select(fact => (Body: fact.Body, Profile: fact.Profile))).ToArray();
                var occupied = new HashSet<FineCell>(knownBodies.SelectMany(other => other.Body.Mask.At(other.Body.Anchor)));
                var attack = knownEnemies.Length == 0 ? default : AttackProfile(
                    expedition.Roster.Members.Single(member => member.Id == actor.Id).ClassId);
                bool KnowsCell(FineCell cell) => local.Cells.Contains(cell) || expedition.Known.Contains(cell);
                var targets = knownEnemies.Where(enemy => attack.TargetHeightQuarterFeet <= ActorHeight(enemy.Profile))
                    .Select(enemy => (Cells: enemy.Body.Mask.At(enemy.Body.Anchor).ToArray(),
                        Heights: PositioningBlockers(knownBodies.Where(other => !Friendly(attack, actor, other.Body)), enemy.Body.Id))).ToArray();
                bool AttackPosition(FineCell anchor)
                {
                    if (targets.Length == 0) return false;
                    if (grid.Region(grid.Index(anchor)) != expedition.Combat.Room) return false;
                    var cells = actor.Mask.At(anchor).ToArray();
                    return floor.ContainsStationBody(expedition.Combat.Room, cells) && targets.Any(target =>
                        FineDelivery.TrySelectPair(floor, attack, cells, target.Cells, target.Heights, out _, visit.Solid, KnowsCell));
                }
                if (AttackPosition(actor.Anchor)) continue;
                var visited = new HashSet<FineCell> { actor.Anchor };
                var queue = new Queue<(FineCell Anchor, FineCell First)>();
                queue.Enqueue((actor.Anchor, default));
                (FineCell Anchor, FineCell First)? preferred = null, exit = null, terminalAccess = null, unexplored = null, retained = null, deeper = null;
                int depth = 0;
                bool hasTarget = expedition.ExplorationTargets.TryGetValue(actor.Id, out var explorationTarget);
                while (queue.Count != 0)
                {
                    var here = queue.Dequeue();
                    expedition.NavigationWork = checked(expedition.NavigationWork + 1);
                    if (!here.Anchor.Equals(actor.Anchor))
                    {
                        if (AttackPosition(here.Anchor) || !engaging && beside.Contains(here.Anchor) && nodes.Any(node => Collects(node, here.Anchor)))
                        {
                            preferred = here;
                            break;
                        }
                        if (!engaging && wanted.Count > 0)
                        {
                            var place = floor.OptionalAt(here.Anchor);
                            if (place.Branch != null && wanted.TryGetValue(place.Branch, out int seen) && place.Depth > Math.Max(seen, depth))
                            { deeper = here; depth = place.Depth; }
                        }
                        if (!engaging && !exit.HasValue && Parked(here.Anchor))
                        {
                            exit = here;
                            if (!leavesLoot) break;
                        }
                        if (assembling && AtTerminal(here.Anchor) && !terminalAccess.HasValue)
                            terminalAccess = here;
                        if (!insideTerminal && !expedition.Explored.Contains((actor.Id, here.Anchor)))
                        {
                            if (hasTarget && here.Anchor.Equals(explorationTarget)) retained = here;
                            int rank = Novelty(here.Anchor);
                            if (rank > novelty || rank == novelty && AdvanceScore(here.Anchor) > AdvanceScore(unexplored.Value.Anchor))
                            { unexplored = here; novelty = rank; }
                        }
                    }
                    foreach (var direction in Cardinal)
                    {
                        var next = here.Anchor.Offset(direction.X, direction.Y);
                        // Once assembled, make space inside the terminal rather
                        // than leaving it to seek a deeper parking position.
                        if (insideTerminal && !AtTerminal(next) ||
                            visited.Contains(next) || !KnownStep(grid, here.Anchor, direction, actor, occupied, local)) continue;
                        visited.Add(next);
                        queue.Enqueue((next, here.Anchor.Equals(actor.Anchor) ? direction : here.First));
                    }
                }
                // Revalidate routes each cut. Keep a reachable exploration
                // destination stable while allies make independent progress.
                var directed = preferred ?? deeper ?? exit ?? terminalAccess;
                if (retained.HasValue && Novelty(retained.Value.Anchor) < novelty) retained = null;
                var exploration = insideTerminal ? null : retained ?? unexplored;
                var chosen = directed ?? exploration;
                if (!directed.HasValue && exploration.HasValue)
                    expedition.ExplorationTargets[actor.Id] = exploration.Value.Anchor;
                else expedition.ExplorationTargets.Remove(actor.Id);
                if (chosen.HasValue)
                    requests.Add(new FineMotion.Request(actor.Id, chosen.Value.First.X, chosen.Value.First.Y));
            }
            WalkMonsters(expedition, requests);
            expedition.Motion.Start(requests);
            return true;

            bool KnownStep(FineWalkGrid grid, FineCell anchor, FineCell direction, FineMotion.ActorDefinition body, HashSet<FineCell> occupied,
                IndividualObservation local)
            {
                if (!grid.CanStep(anchor, direction)) return false;
                var offsets = body.Mask.Offsets;
                for (int i = 0; i < offsets.Count; i++)
                {
                    var cell = anchor.Offset(offsets[i].X, offsets[i].Y);
                    var next = cell.Offset(direction.X, direction.Y);
                    if (!expedition.Known.Contains(cell) && !local.Cells.Contains(cell) || occupied.Contains(cell) ||
                        !expedition.Known.Contains(next) && !local.Cells.Contains(next) || occupied.Contains(next)) return false;
                    if (floor.Region(cell) == floor.Region(next)) continue;
                    var edge = cell.CompareTo(next) <= 0 ? (cell, next) : (next, cell);
                    if (!expedition.KnownOpenings.Contains(edge) && !local.Openings.Contains(edge) ||
                        closed.Length > 0 && closed.Contains(floor.OptionalAt(next).Branch)) return false;
                }
                return true;
            }
        }

        // The choice of the whole party stands beside the visits of its members, under no name: 1 for going in, 0 for passing by.
        private const string WholeParty = "";

        // Once the fight in the room is over and somebody has seen the side branch, the party decides about it with the rules of
        // the current game (L2): what is known of its loot and danger, the health and the character of the party.
        private void ChooseBranches(Expedition expedition)
        {
            int floor = expedition.FloorOrdinal;
            foreach (var fork in expedition.Floor.Route.Forks)
            {
                int room = Array.FindIndex(expedition.Floor.Route.RequiredRooms, required => required.Room.RoomInstanceId == fork.RoomInstanceId);
                if (BranchChoice(expedition, fork.OptionalBranchId).HasValue || !expedition.Rooms.ContainsKey((floor, room)) ||
                    !expedition.Known.Any(cell => expedition.Floor.Geometry.OptionalAt(cell).Branch == fork.OptionalBranchId)) continue;
                var known = expedition.Snapshot.Floors[floor].MaterializePlan().Forks.Single(item => item.OptionalBranchId == fork.OptionalBranchId);
                var decision = BranchDecisionResolver.Resolve(inputs.Configuration.PhaseFiveB.BranchDecision, new BranchDecisionInput {
                    Party = CurrentParty(expedition), FloorInstanceId = known.FloorInstanceId, OptionalBranchId = known.OptionalBranchId,
                    Applicable = known.Applicable, Knowledge = known.Knowledge, RemainingRequiredDanger = known.RemainingRequiredDanger });
                if (decision.Reason == BranchDecisionResolver.InvalidConfiguration) throw new InvalidOperationException(decision.Reason);
                expedition.BranchVisits.Add((floor, fork.OptionalBranchId, WholeParty), (decision.Enter ? 1 : 0, false));
            }
        }

        private static bool? BranchChoice(Expedition expedition, string branch)
        {
            if (expedition.BranchVisits.TryGetValue((expedition.FloorOrdinal, branch, WholeParty), out var choice)) return choice.Depth > 0;
            // Somebody is inside already: a party of a save from before this choice.
            return expedition.BranchVisits.Keys.Any(key => key.Floor == expedition.FloorOrdinal && key.Branch == branch) ? true : (bool?)null;
        }

        private static string[] ClosedBranches(Expedition expedition) => expedition.Floor.Route.Forks.Select(fork => fork.OptionalBranchId)
            .Where(branch => BranchChoice(expedition, branch) != true).ToArray();

        // The party has seen every place it can walk to, and neither the exit nor loot is among them. Searching the same
        // ground again, step by step, would find nothing. What the party has not seen yet it still looks at first.
        private bool NothingLeft(Expedition expedition, FineMotion.ActorDefinition[] survivors)
        {
            if (!automaticMovement || expedition.Collections.Count != 0) return false;
            var visit = expedition.Floor;
            var monsters = expedition.Motion.InspectCommitted().Where(body => !body.Adventurer).ToArray();
            // The answer changes only with who is alive, where the monsters stand and which loot is left.
            string[] closed = ClosedBranches(expedition);
            string question = string.Join("|", monsters.Select(Standing).Concat(survivors.Select(body => body.Id)).Concat(closed)
                .Prepend(expedition.Attempted.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)).Prepend(visit.Floor));
            if (expedition.Surroundings.Question != question) expedition.Surroundings = (question, Ground());
            return expedition.Surroundings.Ground?.All(cell => expedition.Known.Contains(cell) ||
                survivors.Any(actor => expedition.ObserveAs(actor.Id).Cells.Contains(cell))) == true;

            FineCell[] Ground()
            {
                var floor = visit.Geometry;
                var occupied = new HashSet<FineCell>(monsters.SelectMany(monster => monster.Mask.At(monster.Anchor)));
                var loot = visit.Loot.Where(node => !expedition.Attempted.Contains(node.Assignment) && !closed.Contains(node.Container)).ToArray();
                var ground = new HashSet<FineCell>();
                // Companions move on, so they are no obstacle here.
                foreach (var actor in survivors)
                {
                    var visited = new HashSet<FineCell> { actor.Anchor };
                    var queue = new Queue<FineCell>(visited);
                    var grid = floor.GridFor(actor.Mask);
                    while (queue.Count != 0)
                    {
                        var here = queue.Dequeue();
                        var cells = actor.Mask.At(here).ToArray();
                        if (cells.All(cell => floor.Region(cell) == visit.Completion) ||
                            loot.Any(node => FinePlacement.HasCardinalAccess(floor, cells, node.Cells))) return null;
                        ground.UnionWith(cells);
                        foreach (var direction in Cardinal)
                        {
                            var next = here.Offset(direction.X, direction.Y);
                            if (visited.Contains(next) || !grid.CanStep(here, direction) || cells.Any(occupied.Contains) ||
                                actor.Mask.At(next).Any(occupied.Contains) ||
                                closed.Length > 0 && actor.Mask.At(next).Any(cell => closed.Contains(floor.OptionalAt(cell).Branch))) continue;
                            visited.Add(next);
                            queue.Enqueue(next);
                        }
                    }
                }
                return ground.ToArray();
            }
        }

        // Whether anyone of the party can get to a place from which a monster it knows of in this room can be struck. This is
        // about the room itself and not about what has been seen of it, so a party that can fight looks for the way as before.
        // Companions move on, so they are no obstacle here.
        private static string Standing(FineMotion.ActorDefinition body) => body.Id + "@" + body.Anchor.X + ":" + body.Anchor.Y;

        private bool CanEngage(Expedition expedition)
        {
            var visit = expedition.Floor;
            var floor = visit.Geometry;
            string room = expedition.Combat.Room;
            var bodies = expedition.Motion.InspectCommitted();
            var party = bodies.Where(body => body.Adventurer).ToArray();
            var options = visit.Defenders.ToDictionary(defender => RunSimulationService.RunId(expedition.Sequence) + "/" + defender.Assignment,
                expedition.ProfileOf, StringComparer.Ordinal);
            var monsters = bodies.Where(body => !body.Adventurer && options.ContainsKey(body.Id))
                .Select(body => (Body: body, Profile: options[body.Id])).ToArray();
            var known = monsters.Where(monster => monster.Body.Station == room && party.Any(actor =>
                TryKnownDefender(expedition, expedition.ObserveAs(actor.Id), monster.Body.Id, out var fact) && !fact.Absent)).ToArray();
            // The answer changes only with who is alive and known, and where the monsters stand.
            string question = string.Join("|", known.Select(monster => monster.Body.Id).Prepend(room)
                .Concat(monsters.Select(monster => Standing(monster.Body))).Concat(party.Select(actor => actor.Id)));
            if (expedition.Engagement.Question == question) return expedition.Engagement.Possible;
            bool possible = party.Any(Reaches);
            expedition.Engagement = (question, possible);
            return possible;

            bool Reaches(FineMotion.ActorDefinition actor)
            {
                var attack = AttackProfile(expedition.Roster.Members.Single(member => member.Id == actor.Id).ClassId);
                var targets = known.Where(monster => attack.TargetHeightQuarterFeet <= ActorHeight(monster.Profile)).Select(monster =>
                    (Cells: monster.Body.Mask.At(monster.Body.Anchor).ToArray(), Heights: PositioningBlockers(monsters, monster.Body.Id))).ToArray();
                if (targets.Length == 0) return false;
                var occupied = new HashSet<FineCell>(monsters.SelectMany(monster => monster.Body.Mask.At(monster.Body.Anchor)));
                var visited = new HashSet<FineCell> { actor.Anchor };
                var queue = new Queue<FineCell>(visited);
                var grid = floor.GridFor(actor.Mask);
                while (queue.Count != 0)
                {
                    var here = queue.Dequeue();
                    var cells = actor.Mask.At(here).ToArray();
                    if (floor.ContainsStationBody(room, cells) && targets.Any(target =>
                        FineDelivery.TrySelectPair(floor, attack, cells, target.Cells, target.Heights, out _, visit.Solid))) return true;
                    foreach (var direction in Cardinal)
                    {
                        var next = here.Offset(direction.X, direction.Y);
                        if (visited.Contains(next) || !grid.CanStep(here, direction) || cells.Any(occupied.Contains) ||
                            actor.Mask.At(next).Any(occupied.Contains)) continue;
                        visited.Add(next);
                        queue.Enqueue(next);
                    }
                }
                return false;
            }
        }

        private static bool TryKnownDefender(Expedition expedition, IndividualObservation local, string id, out DefenderObservation fact)
        {
            bool shared = expedition.KnownDefenders.TryGetValue(id, out fact);
            if (local.Defenders.TryGetValue(id, out var personal) && (!shared || DefenderObservation.Supersedes(personal, fact)))
            {
                fact = personal;
                return true;
            }
            return shared;
        }

        private int ActorHeight(string profile) => rows.Single(row => row.Id == profile && row.Kind == "Actor").Values[3];

        private FineAttackProfile AttackProfile(string profile)
        {
            var attack = rows.Single(row => row.Id == profile && row.ProfileId == "ordinary" &&
                Enum.TryParse<FineDeliveryKind>(row.Kind, out _));
            return new FineAttackProfile(Enum.Parse<FineDeliveryKind>(attack.Kind),
                attack.Values[0], attack.Values[1], attack.Values[2]);
        }

        // An arrow passes allies, as in the current game. Enemies and solid things still stop it (`FineActualCombat.Eligible`).
        private static bool Friendly(FineAttackProfile attack, FineMotion.ActorDefinition source, FineMotion.ActorDefinition other) =>
            attack.Delivery == FineDeliveryKind.Projectile && source.Adventurer == other.Adventurer;

        private Dictionary<FineCell, int> PositioningBlockers(
            IEnumerable<(FineMotion.ActorDefinition Body, string Profile)> bodies, string target)
        {
            var heights = new Dictionary<FineCell, int>();
            foreach (var item in bodies)
            {
                if (item.Body.Id == target) continue;
                int height = ActorHeight(item.Profile);
                foreach (var cell in item.Body.Mask.At(item.Body.Anchor))
                    if (!heights.TryGetValue(cell, out var prior) || height > prior) heights[cell] = height;
            }
            return heights;
        }

        private HashSet<FineCell> ObserveTerrain(Expedition expedition, Visit visit, FineMotion.ActorDefinition[] party)
        {
            var presence = new HashSet<FineCell>();
            int reach = vision.ReachQuarterFeet / 4;
            foreach (var actor in party)
            {
                var body = actor.Mask.At(actor.Anchor).ToArray();
                presence.UnionWith(body);
                var local = expedition.ObserveAs(actor.Id);
                bool NewCorpse(FineCell cell) => expedition.Motion.HasCorpse(cell) && !expedition.KnownCorpses.Contains(cell);
                local.Corpses.UnionWith(body.Where(NewCorpse));
                if (expedition.Explored.Contains((actor.Id, actor.Anchor))) continue;
                var visible = new HashSet<FineCell>(body);
                for (int x = -reach; x <= reach; x++)
                for (int y = -reach; y <= reach; y++)
                {
                    var target = actor.Anchor.Offset(x, y);
                    if (visible.Contains(target) || !visit.Geometry.Contains(target)) continue;
                    if (CanSee(visit, body, new[] { target })) visible.Add(target);
                }
                local.Cells.UnionWith(visible.Where(cell => !expedition.Known.Contains(cell)));
                local.Corpses.UnionWith(visible.Where(NewCorpse));
                foreach (var point in visible)
                foreach (var direction in Cardinal)
                {
                    var next = point.Offset(direction.X, direction.Y);
                    if (point.CompareTo(next) >= 0 || !visible.Contains(next) ||
                        visit.Geometry.Region(point) == visit.Geometry.Region(next) || !visit.Geometry.OpenFace(point, next) ||
                        expedition.KnownOpenings.Contains((point, next))) continue;
                    local.Openings.Add((point, next));
                }
            }
            return presence;
        }

        private bool CanSee(Visit visit, IEnumerable<FineCell> from, IEnumerable<FineCell> to) =>
            FineDelivery.TrySelectPair(visit.Geometry, vision, from, to, NoBodyOcclusion, out _, visit.Solid);

        private void ShareObservations(Expedition expedition, Visit visit, FineMotion.ActorDefinition[] party)
        {
            var living = new HashSet<string>(party.Select(actor => actor.Id), StringComparer.Ordinal);
            foreach (var observer in expedition.Observations.Keys.Where(id => !living.Contains(id)).ToArray())
                expedition.Observations.Remove(observer);
            // The party's common pool records an actual exchange along a chain
            // of mutually visible living members. A separated member navigates
            // with previous common facts and its own private observations.
            if (party.Length < 2 || !HasCommunicationChain(party, visit)) return;
            foreach (var actor in party)
            {
                var local = expedition.ObserveAs(actor.Id);
                int before = expedition.Known.Count + expedition.KnownOpenings.Count +
                    expedition.KnownCorpses.Count + expedition.KnownDefenders.Count;
                expedition.Known.UnionWith(local.Cells);
                expedition.KnownOpenings.UnionWith(local.Openings);
                expedition.KnownCorpses.UnionWith(local.Corpses);
                bool defenderChanged = false;
                foreach (var fact in local.Defenders)
                {
                    if (expedition.KnownDefenders.TryGetValue(fact.Key, out var prior) &&
                        !DefenderObservation.Supersedes(fact.Value, prior)) continue;
                    expedition.KnownDefenders[fact.Key] = fact.Value;
                    defenderChanged = true;
                }
                if (defenderChanged || before != expedition.Known.Count + expedition.KnownOpenings.Count +
                    expedition.KnownCorpses.Count + expedition.KnownDefenders.Count)
                    expedition.CommunicationEvents = checked(expedition.CommunicationEvents + 1);
            }
            // Everybody knows everything now, and later questions read the shared facts too.
            expedition.Observations.Clear();
        }

        private bool HasCommunicationChain(FineMotion.ActorDefinition[] party, Visit visit)
        {
            var bodies = party.Select(actor => actor.Mask.At(actor.Anchor).ToArray()).ToArray();
            var found = new HashSet<int> { 0 };
            var queue = new Queue<int>();
            queue.Enqueue(0);
            while (queue.Count != 0)
            {
                int from = queue.Dequeue();
                for (int next = 1; next < bodies.Length; next++)
                {
                    if (found.Contains(next) || !CanSee(visit, bodies[from], bodies[next]) || !CanSee(visit, bodies[next], bodies[from]))
                        continue;
                    found.Add(next);
                    queue.Enqueue(next);
                }
            }
            return found.Count == bodies.Length;
        }

        private void ObserveDefenders(State state, Expedition expedition)
        {
            var visit = expedition.Floor;
            if (visit.Defenders.Length == 0 || expedition.RetreatRequired || expedition.CombatStalled) return;
            string run = RunSimulationService.RunId(expedition.Sequence);
            var bodies = expedition.Motion.InspectCommitted().ToDictionary(body => body.Id, StringComparer.Ordinal);
            var party = bodies.Values.Where(body => body.Adventurer).ToArray();
            // Same-room line of sight at committed positions. A line behind a
            // closed face or a solid authored node cannot reveal a defender.
            var obstructions = visit.Solid;
            var visible = visit.Defenders.Where(defender =>
            {
                string id = run + "/" + defender.Assignment;
                bool live = bodies.TryGetValue(id, out var seen);
                bool reached = false;
                var at = expedition.AdmittedAt.AddMicroseconds(expedition.Motion.Now);
                foreach (var actor in party)
                {
                    var origin = actor.Mask.At(actor.Anchor).ToArray();
                    if (!origin.Any(cell => visit.Geometry.Region(cell) == defender.Station)) continue;
                    if (live && CanSee(visit, origin, seen.Mask.At(seen.Anchor)))
                    {
                        expedition.Report(actor.Id, id, new DefenderObservation(seen, at, expedition.ProfileOf(defender)));
                        reached = true;
                        continue;
                    }
                    if (!TryKnownDefender(expedition, expedition.ObserveAs(actor.Id), id, out var prior) || prior.Absent) continue;
                    var former = prior.Body.Mask.At(prior.Body.Anchor);
                    // An invisible current pose never gets published. A member
                    // can disprove its last report by seeing the old footprint.
                    if (former.All(cell => CanSee(visit, origin, new[] { cell })))
                        expedition.Report(actor.Id, id, new DefenderObservation(prior.Body, at, prior.Profile, DefenderReport.Vacated));
                }
                return reached;
            }).ToArray();
            // A fight that never began ends when the party has passed its room, or meets other monsters while it sees none of these.
            if (expedition.Combat != null && expedition.Combat.NextRoundAt == null && !CanEngage(expedition) &&
                (visible.Length != 0 && visible.All(defender => defender.Station != expedition.Combat.Room) ||
                 !party.Any(actor => actor.Mask.At(actor.Anchor).Any(cell => visit.Geometry.Region(cell) == expedition.Combat.Room))))
                expedition.Combat = null;
            if (visible.Length == 0) return;
            string station = expedition.Combat?.Room ?? visible[0].Station;
            if (expedition.Combat == null)
            {
                var admitted = expedition.Roster.Members.Select((member, i) => (Member: member, Index: i))
                    .Where(item => bodies.ContainsKey(item.Member.Id))
                    .Select(item => Bind(item.Member.Id, item.Member.ClassId, item.Member.Level, item.Index, item.Member.Elite));
                var defenders = visit.Defenders.Where(defender => defender.Station == station &&
                    bodies.ContainsKey(run + "/" + defender.Assignment)).Select(defender =>
                    Bind(run + "/" + defender.Assignment, expedition.ProfileOf(defender),
                        expedition.Admitted.Find(defender.Assignment).Level, defender.Order));
                expedition.Combat = new FineActualCombat(visit.Geometry, expedition.Motion, null, inputs.Progression.Combat,
                    expedition.Snapshot.CombatRules, station, admitted.Concat(defenders), checked(timing[2] * 1000),
                    timing[5], obstructions, allowBystanders: true);
            }
            foreach (var defender in visible.Where(defender => defender.Station == station))
                expedition.Combat.ObserveDefender(run + "/" + defender.Assignment);
            if (expedition.Combat.NextRoundAt == null) expedition.Combat.Begin();

            FineActualCombat.Binding Bind(string id, string profile, int level, long order, bool elite = false) =>
                new FineActualCombat.Binding(id, profile, level, ActorHeight(profile), order, AttackProfile(profile),
                    inputs.Progression.Tactics(profile), elite ? inputs.Progression.Visitors.Elite : null);
        }

        private void ApplyCombat(State state, Expedition expedition, long due)
        {
            using var combat = Measure(Work.Combat);
            var visit = expedition.Floor;
            string run = RunSimulationService.RunId(expedition.Sequence);
            var defenders = visit.Defenders.ToDictionary(defender => run + "/" + defender.Assignment, StringComparer.Ordinal);
            var rules = inputs.Progression.Combat;
            if (expedition.Motion.Now < due) expedition.Motion.ReachDecisionTime(due);
            ObserveDefenders(state, expedition);
            var allies = expedition.Motion.InspectCommitted().Where(body => body.Adventurer).ToArray();
            ShareObservations(expedition, visit, allies);
            var currentBodies = expedition.Motion.InspectCommitted().ToDictionary(body => body.Id, StringComparer.Ordinal);
            foreach (var hit in expedition.Combat.ActAt(due, (actor, target) =>
                currentBodies.TryGetValue(target, out var body) &&
                TryKnownDefender(expedition, expedition.ObserveAs(actor), target, out var fact) &&
                !fact.Absent && fact.Body.Anchor.Equals(body.Anchor) &&
                fact.Body.Mask.Offsets.SequenceEqual(body.Mask.Offsets)))
            {
                Note(state, expedition, currentBodies[hit.Source], null, currentBodies[hit.Target], hit.Before - hit.After, hit.After == 0,
                    hit.Ability?.Id, skill: hit.Ability != null && hit.Action != null);
                expedition.ActionCount = checked(expedition.ActionCount + 1);
                expedition.ActionEvidence = RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(writer =>
                {
                    writer.Write(expedition.ActionEvidence);
                    writer.Write(hit.At);
                    writer.Write(hit.Source);
                    writer.Write(hit.Target);
                    writer.Write(hit.From.X);
                    writer.Write(hit.From.Y);
                    writer.Write(hit.To.X);
                    writer.Write(hit.To.Y);
                    writer.Write(hit.Before);
                    writer.Write(hit.After);
                    if (hit.Ability != null) writer.Write(hit.Ability.Id);
                    if (hit.Action == null) return;
                    writer.Write(hit.Action.Action);
                    writer.Write(hit.Action.Subtype);
                    writer.Write(hit.Action.Category);
                    writer.Write(hit.Action.Level);
                    writer.Write(hit.Action.Power);
                    writer.Write(hit.Action.Defense);
                    writer.Write(hit.Action.Damage);
                    writer.Write(hit.Action.SubtypeReduction);
                    writer.Write(hit.Action.AppliedReduction);
                }));
                bool monsterStrike = defenders.TryGetValue(hit.Source, out var defender);
                if (hit.Action == null)
                {
                    expedition.MonsterSpill += rules.AbilitySpill(expedition.Admitted.Find(defender.Assignment).Level, hit.Ability.ManaPercent);
                    expedition.ReachedAssignments.Add(defender.Assignment);
                    Remember(state, expedition, defender.Assignment, helps: 1);
                    continue;
                }
                if (monsterStrike) expedition.MonsterSpill += rules.Spill(hit.Action, true, skill: hit.Ability != null);
                else
                {
                    expedition.AdventurerSpill += rules.Spill(hit.Action, false);
                    var profile = expedition.Roster.Members.Single(member => member.Id == hit.Source).ClassId;
                    if (AttackProfile(profile).Delivery != FineDeliveryKind.Melee)
                    {
                        long dx = (long)hit.From.X - hit.To.X;
                        long dy = (long)hit.From.Y - hit.To.Y;
                        if (!expedition.FirstRangedSpacing.HasValue) expedition.FirstRangedSpacing = dx * dx + dy * dy;
                    }
                    defender = defenders[hit.Target];
                }
                expedition.ReachedAssignments.Add(defender.Assignment);
                if (monsterStrike)
                {
                    Remember(state, expedition, defender.Assignment, attacks: 1, dealt: hit.Before - hit.After,
                        helps: hit.Ability == null ? 0 : 1, extraDamage: hit.AbilityExtra);
                    foreach (var (helper, extra) in hit.Helps) Remember(state, expedition, defenders[helper].Assignment, extraDamage: extra);
                    // Also when the player has given it up: the visitor really has less health (D182).
                    if (hit.After < hit.Before)
                        state.Continuity = inputs.Progression.Count(state.Continuity, expedition.ProfileOf(defender), MonsterProgressionRules.DamagingHits, 1);
                    // Two attacks on the same visitor are enough, damage is not needed (D201). It counts for a monster that is sold, too (X8).
                    if (hit.Shares != null)
                        state.Continuity = inputs.Progression.Count(state.Continuity, expedition.ProfileOf(defenders[hit.Shares]), MonsterProgressionRules.SharedFights, 1);
                }
                if (!monsterStrike && hit.After == 0)
                    expedition.Report(hit.Source, hit.Target, new DefenderObservation(
                        currentBodies[hit.Target], expedition.AdmittedAt.AddMicroseconds(due), expedition.ProfileOf(defender), DefenderReport.Defeated));
                // The party fights the monster it found. The dungeon is charged with the damage, wherever the monster is now, and
                // with nothing if the player has given the monster up (review 1, C2).
                var record = state.Continuity.Records.SingleOrDefault(row => row.AssignmentId == defender.Assignment);
                if (record == null) continue;
                int before = record.Health;
                bool topped = record.AwaitingFullRestoration;
                record.AwaitingFullRestoration = false;
                // It heals where it stands now. In storage nothing heals.
                int stands = StandsOn(state, defender.Assignment);
                void Charge()
                {
                    record.Health = Math.Max(0, record.Health - (hit.Before - hit.After));
                    record.RevivalRequired |= record.Health == 0;
                }
                // One that falls while it walks on another floor no longer stands in the way there.
                if (!monsterStrike && stands >= 0 && stands < openFloors.Length)
                    Restand(state, openFloors[stands], expedition.AdmittedAt.AddMicroseconds(due), Charge);
                else if (!monsterStrike) Charge();
                if (!monsterStrike)
                {
                    int lost = before - record.Health;
                    Remember(state, expedition, defender.Assignment, received: lost, prevented: hit.Action.Prevented);
                    if (hit.Fear.Source != null) Remember(state, expedition, defenders[hit.Fear.Source].Assignment, prevented: hit.Fear.Saved);
                    // Only what the resilience of the monster itself has saved (D185).
                    state.Continuity = inputs.Progression.Count(state.Continuity, expedition.ProfileOf(defender), MonsterProgressionRules.DamagePrevented, hit.Action.Endured);
                    // Only what it survived, and only what it really lost (D183).
                    if (record.Health > 0)
                        state.Continuity = inputs.Progression.Count(state.Continuity, expedition.ProfileOf(defender), MonsterProgressionRules.DamageSurvived, lost);
                }
                if (before == record.Health && !topped) continue;
                if (stands >= 0) state.ConditionRevisions[stands] = checked(state.ConditionRevisions[stands] + 1);
            }
            // Who has met the party and did nothing has a reason for it, too.
            foreach (string id in expedition.Combat.Met()) Remember(state, expedition, defenders[id].Assignment);
            switch (expedition.Combat.Status)
            {
                case FineCombatStatus.Active: return;
                case FineCombatStatus.ProtectedRetreat: expedition.RetreatRequired = true; break;
                case FineCombatStatus.WorkExhausted: TurnBack(expedition); break; // Nobody can win: the round limit.
            }
            expedition.Combat = null;
            ObserveDefenders(state, expedition);
        }

        // What a monster of the dungeon does in its latest visit. An older party that still fights a moved monster adds nothing,
        // and one that the player has given up has no memory.
        private static void Remember(State state, Expedition party, string assignment, int attacks = 0, int dealt = 0, int received = 0,
            int prevented = 0, int helps = 0, int extraDamage = 0)
        {
            var record = state.Continuity.HasProfiles ? state.Continuity.Find(assignment) : null;
            if (record == null || record.LatestVisit?.Visit > party.Sequence) return;
            record.LatestVisit = MonsterVisit.Add(record.LatestVisit, party.Sequence, record.Health == 0, attacks, dealt, received, prevented, helps, extraDamage);
        }

        // The number of the opened floor on which a monster stands now, or -1.
        private static int StandsOn(State state, string monster)
        {
            var floors = OpenedFloors(state);
            return Array.FindIndex(floors, floor => floor.RoomContents.Assignments.Any(item => item.AssignmentId == monster));
        }

        // Every floor that was opened once, in order. The counters belong to these, open or closed.
        private static SavedSpatialFloor[] OpenedFloors(State state) =>
            state.Runtime.spatialFloors.OrderBy(floor => floor.FloorIndex).Take(state.VacancyEpisodes.Length).ToArray();

        private void OfferCollections(Expedition expedition, IEnumerable<string> arrivals, bool passing = false)
        {
            var visit = expedition.Floor;
            if (visit.Loot.Length == 0 || expedition.RetreatRequired || expedition.Combat != null && !passing) return;
            var roster = expedition.Motion.InspectCommitted();
            var arrived = new HashSet<string>(arrivals, StringComparer.Ordinal);
            if (arrived.Count == 0) return;
            string[] closed = ClosedBranches(expedition);
            long due = checked(expedition.Motion.Now + inputs.TwoFloor.Timing.LootInteractionUnits * 1000L);
            foreach (var node in visit.Loot)
            {
                if (expedition.Attempted.Contains(node.Assignment) || closed.Contains(node.Container)) continue;
                foreach (var actor in roster)
                {
                    if (!actor.Adventurer || !arrived.Contains(actor.Id) || expedition.Motion.Held(actor.Id) ||
                        expedition.Collections.Any(collection => collection.Collector == actor.Id) ||
                        !FinePlacement.HasCardinalAccess(visit.Geometry, actor.Mask.At(actor.Anchor), node.Cells)) continue;
                    expedition.Attempted.Add(node.Assignment);
                    expedition.Collections.Add((due, actor.Id, node));
                    break;
                }
            }
        }

        private void Collect(Expedition expedition, long due)
        {
            var next = expedition.Collections[0];
            if (next.Due != due) throw new InvalidOperationException(Invalid);
            expedition.Collections.RemoveAt(0);
            if (expedition.Motion.Health(next.Collector) == 0) return;
            var collector = expedition.Motion.InspectCommitted().Single(actor => actor.Id == next.Collector);
            var visit = expedition.Floor;
            if (!FinePlacement.HasCardinalAccess(visit.Geometry, collector.Mask.At(collector.Anchor), next.Node.Cells))
                throw new InvalidOperationException("fine.foreground.unproven_collection");
            var reward = engine.CollectFineReusableNode(expedition.Snapshot, RunSimulationService.RunId(expedition.Sequence),
                visit.Floor, next.Node.Container, next.Node.Assignment, next.Node.Option);
            expedition.Rewards.Add(reward);
            expedition.Collected.Add(next.Node.Assignment, reward.TotalGeneratedWorldValue);
            expedition.ReachedAssignments.Add(next.Node.Assignment);
        }

        private bool Matches(State expected, State actual) => MatchesOwners(expected, actual) &&
            SaveJson.Write(expected.Runtime.sharedBranchKnowledge) == SaveJson.Write(actual.Runtime.sharedBranchKnowledge) &&
            SaveJson.Write(expected.Runtime.sharedFloorKnowledge) == SaveJson.Write(actual.Runtime.sharedFloorKnowledge) &&
            SaveJson.Write(expected.Runtime) == SaveJson.Write(actual.Runtime) &&
            SameSpatialView(expected.Runtime, actual.Runtime) &&
            SaveJson.Write(expected.Runtime.corridorContent) == SaveJson.Write(actual.Runtime.corridorContent);

        // Everything a state holds outside its runtime.
        private bool MatchesOwners(State expected, State actual) =>
            expected.Clock.ProcessedThrough.Equals(actual.Clock.ProcessedThrough) &&
            expected.Clock.AcceptedThrough.Equals(actual.Clock.AcceptedThrough) &&
            expected.Clock.ClosedThrough == actual.Clock.ClosedThrough &&
            expected.TickOrdinal == actual.TickOrdinal && expected.FundingRevision == actual.FundingRevision &&
            expected.OpportunityOrdinal == actual.OpportunityOrdinal && expected.NextOpportunity == actual.NextOpportunity &&
            expected.LastOpportunity == actual.LastOpportunity && expected.TerminalCount == actual.TerminalCount &&
            expected.PendingMaintenance.Equals(actual.PendingMaintenance) && expected.MaintenanceGeneration == actual.MaintenanceGeneration &&
            expected.VacancyEpisodes.SequenceEqual(actual.VacancyEpisodes) &&
            expected.ConditionRevisions.SequenceEqual(actual.ConditionRevisions) && expected.Maintained.SequenceEqual(actual.Maintained) &&
            expected.RestorationSpent == actual.RestorationSpent &&
            expected.Expeditions.Keys.SequenceEqual(actual.Expeditions.Keys) &&
            expected.Expeditions.All(p => p.Value.SameAs(actual.Expeditions[p.Key])) &&
            ContinuityBytes(expected.Continuity).SequenceEqual(ContinuityBytes(actual.Continuity)) &&
            expected.Away.SequenceEqual(actual.Away) &&
            ReportsBytes(expected.Reports).SequenceEqual(ReportsBytes(actual.Reports)) &&
            ApparatusBytes(expected.Apparatus).SequenceEqual(ApparatusBytes(actual.Apparatus));

        private void ConsumeOpportunity(State state, FineForegroundClock.Cut cut)
        {
            if (state.NextOpportunity != cut.At.Milliseconds || cut.At.SubMillisecond != 0 ||
                state.OpportunityOrdinal != cut.Ordinal || !LivingDungeonForegroundConfig.IsProduction(scheduleProfile))
                throw new InvalidOperationException("fine.foreground.unproven_opportunity");
            var policy = inputs.TwoFloor;
            long interval = DetachedCanonicalWriteAuthority.ForecastOpportunityInterval(
                state.Runtime.validatedCanonicalSpatialState, state.Runtime, inputs.Configuration, validationContext.Production, policy);
            bool draining = policy.TwoFloor && scheduleProfile == LivingDungeonForegroundConfig.ProfileId;
            if (interval > 0 && !draining && !OccupiedAt(state, 0) &&
                state.Expeditions.Values.Count(p => !p.RetiredAt.IsInitialized) < policy.Capacity &&
                state.Runtime.runHistory.NextRunSequence < int.MaxValue)
                Admit(state, cut.At, cut.Ordinal);
            state.OpportunityOrdinal = checked(state.OpportunityOrdinal + 1);
            state.LastOpportunity = cut.At.Milliseconds;
            state.NextOpportunity = interval == 0 ? (long?)null : checked(cut.At.Milliseconds + interval);
        }

        private static bool SameSpatialView(SaveData expected, SaveData actual) =>
            actual.validatedCanonicalSpatialState != null &&
            ReferenceEquals(actual.canonicalSpatialAuthority, actual.validatedCanonicalSpatialState.Authority) &&
            ReferenceEquals(actual.spatialFloors, actual.validatedCanonicalSpatialState.Floors) &&
            SaveJson.Write(expected.validatedCanonicalSpatialState) == SaveJson.Write(actual.validatedCanonicalSpatialState);

        private void CreditTick(State state, FineForegroundClock.Cut cut)
        {
            var runtime = state.Runtime;
            var general = runtime.researchProgress;
            var blueprint = runtime.researchBlueprint?.Progress;
            string reason = DetachedCanonicalWriteAuthority.PaidTick(general, inputs, cut.At.Milliseconds, tickWidth, out var paidGeneral);
            if (reason != null) throw new InvalidOperationException(reason);
            reason = DetachedCanonicalWriteAuthority.PaidTick(blueprint, inputs, cut.At.Milliseconds, tickWidth, out var paidBlueprint);
            if (reason != null) throw new InvalidOperationException(reason);
            double before = runtime.structureRuntime.ManaReserve;
            long tick = checked(runtime.totalTicks + 1);
            var receipt = passive.ApplyTick(runtime, inputs.Configuration, tick);
            if (!receipt.Applied ||
                !DetachedCanonicalWriteAuthority.ApplyPaidTick(general, paidGeneral) ||
                !DetachedCanonicalWriteAuthority.ApplyPaidTick(blueprint, paidBlueprint))
                throw new InvalidOperationException("fine.foreground.tick_refused");
            runtime.totalTicks = tick;
            state.TickOrdinal = cut.Ordinal;
            if (runtime.structureRuntime.ManaReserve != before)
            {
                state.FundingRevision = checked(state.FundingRevision + 1);
                if (Enumerable.Range(0, state.VacancyEpisodes.Length).Any(floor => !OccupiedAt(state, floor)))
                    MarkMaintenance(state, cut.At, 0);
            }
        }

        private void RecordRouteEvidence(State state, Expedition expedition, FineMotion.Arrival[] arrivals)
        {
            int floor = expedition.FloorOrdinal;
            var visit = expedition.Floor;
            var living = expedition.Motion.InspectCommitted().Where(actor => actor.Adventurer).ToArray();
            foreach (var arrival in arrivals.Where(arrival => arrival.Adventurer))
            {
                var body = living.Single(actor => actor.Id == arrival.Id);
                var occupied = body.Mask.At(body.Anchor).ToArray();
                if (!expedition.RetreatRequired)
                    for (int i = 0; i < visit.Route.RequiredRooms.Length; i++)
                    {
                        if (expedition.Rooms.ContainsKey((floor, i)) || !occupied.All(cell =>
                            visit.Geometry.Region(cell) == "room:" + visit.Route.RequiredRooms[i].Room.RoomInstanceId)) continue;
                        expedition.Rooms.Add((floor, i), (living.Length, null, false));
                    }
                if (!expedition.RetreatRequired)
                    for (int i = 1; i < visit.Route.RequiredRooms.Length; i++)
                        if (expedition.Rooms.ContainsKey((floor, i))) CloseRoom(expedition, i - 1, living.Length);
                var optional = occupied.Select(visit.Geometry.OptionalAt).Where(cell => cell.Branch != null)
                    .OrderByDescending(cell => cell.Depth).FirstOrDefault();
                if (optional.Branch != null)
                {
                    var key = (floor, optional.Branch, arrival.Id);
                    expedition.BranchVisits.TryGetValue(key, out var prior);
                    expedition.BranchVisits[key] = (Math.Max(prior.Depth, optional.Depth), false);
                }
                else
                    foreach (var fork in visit.Route.Forks)
                    {
                        var key = (floor, fork.OptionalBranchId, arrival.Id);
                        if (expedition.BranchVisits.TryGetValue(key, out var prior) &&
                            occupied.All(cell => visit.Geometry.Region(cell) == "room:" + fork.RoomInstanceId))
                            expedition.BranchVisits[key] = (prior.Depth, true);
                    }
            }
        }

        private static void CloseRoom(Expedition expedition, int index, int survivors)
        {
            int floor = expedition.FloorOrdinal;
            if (!expedition.Rooms.TryGetValue((floor, index), out var reached) || reached.Clear) return;
            var room = expedition.Floor.Route.RequiredRooms[index].Room;
            string run = RunSimulationService.RunId(expedition.Sequence) + "/";
            var standing = expedition.Motion.InspectCommitted().Select(body => body.Id).ToHashSet(StringComparer.Ordinal);
            // What this party found counts, not what the player has done since: its own monsters are down (review 1, C4). A trap
            // that nobody touched does not matter, as in the current game (L4).
            bool clear = room.OrderedAssignments().Where(a => a.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId)
                .All(a => !standing.Contains(run + a.AssignmentId));
            expedition.Rooms[(floor, index)] = (reached.Entered, survivors, clear);
        }

        private RunRoomResolutionSummary[] RoomReceipts(Expedition expedition, RunParty party)
        {
            int carried = 0;
            return expedition.Rooms.OrderBy(room => room.Key.Floor).ThenBy(room => room.Key.Room).Select(item =>
            {
                var room = expedition.Floors[item.Key.Floor].Route.RequiredRooms[item.Key.Room].Room;
                var contributors = room.OrderedAssignments().Where(a => expedition.ReachedAssignments.Contains(a.AssignmentId)).ToArray();
                int generated = contributors.Sum(a => expedition.Collected.TryGetValue(a.AssignmentId, out int value) ? value : 0);
                carried = checked(carried + generated);
                var effects = new List<MvpDungeonPlacementEntry>();
                if (room.IncludeRoomPlacement)
                    effects.Add(new MvpDungeonPlacementEntry(MvpDungeonPlacementIds.RoomCategoryId, room.RoomOptionId, effects.Count));
                foreach (var assignment in contributors)
                    effects.Add(new MvpDungeonPlacementEntry(assignment.CategoryId, assignment.OptionId, effects.Count));
                int leaving = item.Value.Exited ?? party.ActiveCount;
                bool stopped = !item.Value.Exited.HasValue;
                return new RunRoomResolutionSummary {
                    FloorIndex = room.FloorIndex, RoomIndex = room.RoomIndex, RoomOptionId = room.RoomOptionId,
                    Reached = true, Cleared = item.Value.Clear, PartyEntering = item.Value.Entered, SurvivorsLeaving = leaving,
                    Deaths = item.Value.Entered - leaving, StoppedRoute = stopped,
                    StopReasonKey = stopped ? party.IsWiped ? RunSimulationService.RouteWipedKey :
                        expedition.CombatStalled ? RunSimulationService.CouldNotGoOnReasonKey :
                        expedition.RetreatRequired ? RunSimulationService.IneffectiveCombatReasonKey : RunSimulationService.RouteRetreatedKey : string.Empty,
                    GeneratedLootValue = generated, CarriedLootValueAfterRoom = carried,
                    LocalPlacementEffects = MvpPlacementEffectsResolver.ResolvePlacements(effects.ToArray(), inputs.Configuration)
                };
            }).ToArray();
        }

        private BranchOutcomeEvidence[] BranchReceipts(Expedition expedition, RunParty party)
        {
            var config = inputs.Configuration.PhaseFiveB.BranchDecision;
            var survivors = expedition.Roster.Members.Where((member, i) => party.Members[i].IsActive)
                .Select(member => member.Id).ToHashSet(StringComparer.Ordinal);
            return expedition.Snapshot.Floors.SelectMany((floor, ordinal) => floor.MaterializePlan().Forks
                .Select(fork => (Ordinal: ordinal, Fork: fork))).Select(item =>
            {
                var visits = expedition.BranchVisits.Where(entry => entry.Key.Floor == item.Ordinal &&
                    entry.Key.Branch == item.Fork.OptionalBranchId && entry.Key.Actor != WholeParty).ToArray();
                if (visits.Length == 0) return !expedition.BranchVisits.TryGetValue((item.Ordinal, item.Fork.OptionalBranchId, WholeParty), out var choice)
                    ? null : new BranchOutcomeEvidence { Fork = item.Fork, Reason = choice.Depth > 0 ? "branch.outcome.stopped" : "branch.outcome.skipped" };
                bool returned = visits.Any(entry => survivors.Contains(entry.Key.Actor) && entry.Value.Returned &&
                    entry.Value.Depth >= item.Fork.Tiles.Length);
                // An interrupted or private lost observation conveys no reward
                // or danger estimate. The terminal reducer still owns learning.
                var reached = item.Fork.Assignments.Where(assignment =>
                    expedition.ReachedAssignments.Contains(assignment.AssignmentId)).ToArray();
                var effects = MvpPlacementEffectsResolver.ResolvePlacements(reached.Select((assignment, i) =>
                    new MvpDungeonPlacementEntry(assignment.CategoryId, assignment.OptionId, i)).ToArray(), inputs.Configuration);
                return new BranchOutcomeEvidence {
                    Fork = item.Fork, Traversed = true, Returned = returned,
                    HasSurvivingWitness = visits.Any(entry => survivors.Contains(entry.Key.Actor)),
                    Reason = party.IsWiped ? "branch.outcome.wiped" : returned ? "branch.outcome.completed" : "branch.outcome.stopped",
                    ReachedAssignments = reached.Select(a => a.AssignmentId).ToArray(),
                    GeneratedLootValue = reached.Sum(a => expedition.Collected.TryGetValue(a.AssignmentId, out int value) ? value : 0),
                    ActualIncentive = returned ? BranchDecisionResolver.Clamp(effects.LootBonus / config.IncentiveReferenceLootBonus) : 0,
                    ActualDanger = returned ? BranchDecisionResolver.Clamp(effects.Danger / config.DangerReferenceValue) : 0
                };
            }).Where(receipt => receipt != null).ToArray();
        }

        // What is known of a floor stands in the reports. The older record of it stays empty.
        private static readonly HashSet<string> NoFloorKnowledge = new HashSet<string>();

        private TransientDepthObjective ObjectiveOf(VisitorGoal goal, int floor) =>
            TransientDepthObjective.Of(goal, floor, inputs.Configuration.PhaseSix, inputs.Progression.Visitors.Values.RuleSourceId);

        private void ResolveCompletion(State state, Expedition expedition, FineForegroundClock.Cut cut)
        {
            int run = expedition.Sequence;
            if (expedition.RetiredAt.IsInitialized || !CanResolveTerminal(expedition) && !(expedition.RetreatRequired && Stuck(expedition, cut.At)) ||
                state.Runtime.runHistory.RecentOutcomes.Any(o => o.RunId == RunSimulationService.RunId(run)))
                throw new InvalidOperationException("fine.foreground.invalid_terminal");
            var party = CurrentParty(expedition);
            var visits = expedition.Floors;
            int floor = expedition.FloorOrdinal;
            int next = floor + 1;
            bool completedRoute = !party.IsWiped && !expedition.RetreatRequired && Enumerable
                .Range(0, visits[floor].Route.RequiredRooms.Length).All(index => expedition.Rooms.ContainsKey((floor, index)));
            bool deliberateExit = false;
            if (!party.IsWiped && !expedition.RetreatRequired)
            {
                for (int index = 0; index < visits[floor].Route.RequiredRooms.Length; index++)
                    CloseRoom(expedition, index, party.ActiveCount);
                var decision = FloorTransitionDecision.Resolve(inputs.Configuration.PhaseSix, party,
                    visits[floor].Floor, next < visits.Length ? visits[next].Floor : null,
                    expedition.Rewards.Sum(reward => reward.TotalGeneratedWorldValue),
                    expedition.DepthObjective.Pull(floor, next < visits.Length, visits.Length - 1),
                    next < visits.Length ? FloorTransitionPerceptionResolver.Resolve(expedition.Heard[next - 1],
                        party.Members.Where(member => member.IsActive).Average(member => (double)expedition.Roster.Members[member.MemberOrdinal].Level),
                        inputs.Progression.Visitors.Values.RiskTolerance, party.IntelligenceInterpretationFactor, inputs.Configuration.PhaseSix)
                        : FloorTransitionPerception.Unknown(inputs.Configuration.PhaseSix));
                if (expedition.LandingBlocked)
                {
                    // There is no room for this party on the next floor, so it goes home with what it has.
                    decision.Descend = false; decision.Reason = "run.floor.exit_blocked";
                    expedition.LandingBlocked = false; expedition.PendingTransition = null;
                }
                if (completedRoute && decision.Descend)
                {
                    expedition.PendingTransition = decision;
                    if (OccupiedAt(state, next)) expedition.WaitingForVacancy = true;
                    else expedition.TransferDue = CrossingDue(cut.At);
                    return;
                }
                if (completedRoute)
                {
                    expedition.Transitions.Add(decision);
                    deliberateExit = next < visits.Length;
                }
            }
            var rules = inputs.Progression.Combat;
            // Live motion is replaced after landing. The expedition retains
            // each authentic activation for settlement across all visited floors.
            var activatedTraps = visits.SelectMany(visit => visit.Deployments).Where(d => expedition.ReachedAssignments.Contains(d.Owner.AssignmentId)).ToArray();
            // What the party reached outside the required rooms: a room's own receipt already holds what is in it.
            var inRooms = expedition.Rooms.SelectMany(item => visits[item.Key.Floor].Route.RequiredRooms[item.Key.Room].Room.OrderedAssignments()
                .Select(assignment => (assignment.AssignmentId, item.Value.Clear))).ToDictionary(item => item.AssignmentId, item => item.Clear, StringComparer.Ordinal);
            var loot = visits.SelectMany(visit => visit.Loot).Where(node => expedition.ReachedAssignments.Contains(node.Assignment)).ToArray();
            var outside = activatedTraps.Select(trap => (Id: trap.Owner.AssignmentId, Category: MvpDungeonPlacementIds.TrapCategoryId, Option: trap.Owner.OptionId))
                .Concat(visits.SelectMany(visit => visit.Defenders).Where(defender => expedition.ReachedAssignments.Contains(defender.Assignment))
                    .Select(defender => (Id: defender.Assignment, Category: MvpDungeonPlacementIds.MonsterCategoryId, Option: defender.Option)))
                .Concat(loot.Select(node => (Id: node.Assignment, Category: MvpDungeonPlacementIds.LootNodeCategoryId, Option: node.Option)))
                .Where(item => !inRooms.ContainsKey(item.Id))
                .Select((item, index) => new MvpDungeonPlacementEntry(item.Category, item.Option, index));
            var carried = loot.Where(node => party.IsWiped ? false : !inRooms.TryGetValue(node.Assignment, out bool cleared) || !cleared)
                .Select((node, index) => new MvpDungeonPlacementEntry(MvpDungeonPlacementIds.LootNodeCategoryId, node.Option, index));
            var outcome = engine.ComposeFineTerminal(expedition.Snapshot, party, run, outside, carried, expedition.Rewards, expedition.RetreatRequired, expedition.CombatStalled,
                RoomReceipts(expedition, party), expedition.Transitions.ToArray(), BranchReceipts(expedition, party),
                expedition.DepthObjective, deliberateExit, completedRoute);
            double before = state.Runtime.structureRuntime.ManaReserve;
            var credit = ActiveManaRules.ApplyAuthorizedCredit(state.Runtime, outcome, inputs.Configuration, inputs.Passive,
                inputs.Economy.At(state.Runtime.completedResearch), (double)ActualCombatMana.Deaths(party, rules),
                (double)expedition.AdventurerSpill, (double)expedition.MonsterSpill);
            LivingDungeonOutcomeConsequences.ApplyAuthorized(state.Runtime, owned, expedition.Snapshot, outcome,
                inputs.Configuration, validationContext.Production, validationContext.Limits,
                SettlementKnowledge.AtPredecessor(state.Runtime), NoFloorKnowledge);
            if (state.Runtime.structureRuntime.ManaReserve != before)
                state.FundingRevision = checked(state.FundingRevision + 1);
            LeaveMonsters(state, expedition, cut.At);
            TellReports(state, expedition, party.IsWiped);
            expedition.CompletedRun = new TerminalReceipt(cut.At, outcome, credit, activatedTraps.Select(trap => trap.Owner.AssignmentId),
                expedition.TrapResults);
            expedition.RetiredAt = cut.At;
            expedition.FinalBodies = expedition.Motion.InspectCommitted();
            expedition.Motion = null;
            expedition.Combat = null;
            expedition.Withdrawal = null;
            expedition.ForgetMap();
            expedition.Snapshot = null;
            expedition.AdmissionRuntime = null;
            expedition.AdmissionContinuity = null;
            expedition.AdmissionPlacements = null;
            expedition.Floors = null;
            expedition.Admitted = null;
            expedition.Roster = null;
            expedition.Heard = Array.Empty<FloorTalk>();
            expedition.TrapResults = Array.Empty<RunTrapResult>();
            expedition.Fallen = Array.Empty<FineMotion.ActorDefinition>();
            expedition.Transitions.Clear();
            expedition.Rooms.Clear();
            expedition.BranchVisits.Clear();
            expedition.ReachedAssignments.Clear();
            expedition.Collected.Clear();
            expedition.Rewards.Clear();
            expedition.Attempted.Clear();
            state.TerminalCount = checked(state.TerminalCount + 1);

            // Live motion and snapshots end at settlement. Keep compact recent
            // receipts within the canonical history window and the opening receipt.
            var recent = new HashSet<string>(state.Runtime.runHistory.RecentOutcomes.Select(receipt => receipt.RunId), StringComparer.Ordinal);
            foreach (var entry in state.Expeditions.Values.Where(entry => entry.CompletedRun != null &&
                entry.Sequence != sequence && !recent.Contains(entry.CompletedRun.RunId)).ToArray())
                state.Expeditions.Remove(entry.Sequence);
            Vacate(state, floor, cut.At, 0);
        }

        private FineOuterTime CrossingDue(FineOuterTime at) =>
            at.AddMicroseconds(checked(inputs.TwoFloor.Timing.FloorTransferUnits * 1000));

        private bool CanPack(Expedition party) => party.Floors[party.FloorOrdinal + 1].Pack(party.Motion.InspectQuietParty()) != null;

        private void Land(State state, Expedition party, FineForegroundClock.Cut cut)
        {
            if ((!party.WaitingForVacancy && !cut.At.Equals(party.TransferDue)) ||
                party.RetiredAt.IsInitialized || !CanResolveTerminal(party))
                throw new InvalidOperationException("fine.foreground.unproven_transfer");
            bool releasing = party.WaitingForVacancy;
            party.TransferDue = default;
            int destination = party.FloorOrdinal + 1;
            if (OccupiedAt(state, destination))
            {
                party.WaitingForVacancy = true;
                return;
            }
            var next = party.Floors[destination];
            var pack = next.Pack(party.Motion.InspectQuietParty());
            party.WaitingForVacancy = false;
            if (pack == null)
            {
                party.LandingBlocked = true;
                MarkDecision(party, cut.At.AddMicroseconds(1)); // It goes home at its next decision.
                return;
            }
            if (!party.MaintenanceAt.Equals(cut.At) || !WasMaintained(state, destination))
                throw new InvalidOperationException("fine.foreground.maintenance_required");
            if (releasing)
            {
                party.TransferDue = CrossingDue(cut.At);
                return;
            }

            string run = RunSimulationService.RunId(party.Sequence);
            var condition = ConditionFor(state, party);
            LeaveMonsters(state, party, cut.At);
            var met = MeetMonsters(state, next, condition, cut.At);
            var landed = party.Motion.Land(next.Geometry, pack, run + "/" + next.Floor,
                cut.At.ElapsedSince(party.AdmittedAt), NewContacts(next, party.Snapshot), DeployDefenders(next, condition, run, met));
            if (party.PendingTransition?.NextFloorInstanceId != next.Floor || !party.PendingTransition.Descend)
                throw new InvalidOperationException("fine.foreground.unproven_transition");
            party.Transitions.Add(party.PendingTransition);
            party.PendingTransition = null;
            party.LandedCondition = DefenderIdentity(next, condition, met);
            int source = party.FloorOrdinal;
            party.Motion = landed;
            party.FloorOrdinal = destination;
            party.Fallen = Array.Empty<FineMotion.ActorDefinition>();
            party.LandedAt = party.ActiveAt = cut.At;
            party.ForgetMap();
            FindIdleTraps(state, party);
            Plan(state, party, cut.At);
            Vacate(state, source, cut.At, checked(cut.Generation + 1));
        }

        private static void Vacate(State state, int floor, FineOuterTime at, int generation)
        {
            state.VacancyEpisodes[floor] = checked(state.VacancyEpisodes[floor] + 1);
            MarkMaintenance(state, at, generation);
        }

        private static void MarkMaintenance(State state, FineOuterTime at, int generation)
        {
            state.PendingMaintenance = at;
            state.MaintenanceGeneration = generation;
        }

        private void RestoreVacant(State state, FineForegroundClock.Cut cut)
        {
            if (cut.Ordinal == 0)
            {
                if (!state.PendingMaintenance.Equals(cut.At)) throw new InvalidOperationException("fine.foreground.vacancy_unproven");
                state.PendingMaintenance = default;
                state.MaintenanceGeneration = 0;
            }
            else
            {
                var party = state.Expeditions[checked((int)cut.Ordinal)];
                if (OccupiedAt(state, party.FloorOrdinal + 1) ||
                    !party.WaitingForVacancy && !party.TransferDue.Equals(cut.At))
                    throw new InvalidOperationException("fine.foreground.vacancy_unproven");
                party.MaintenanceAt = cut.At;
            }
            Restore(state, cut.At);
        }

        private static bool WasMaintained(State state, int floor) =>
            state.Maintained[floor] == (state.VacancyEpisodes[floor], state.FundingRevision, state.ConditionRevisions[floor]);

        private void Restore(State state, FineOuterTime at)
        {
            var vacancies = Enumerable.Range(0, state.VacancyEpisodes.Length).Where(floor => !OccupiedAt(state, floor)).ToArray();
            if (vacancies.All(floor => WasMaintained(state, floor))) return;
            // Closed floors are marked too, although nothing heals there: a party may still be on its way down to one.
            var occupied = state.Expeditions.Values.Where(party => !party.RetiredAt.IsInitialized).Select(party => party.Floor.Floor)
                .ToHashSet(StringComparer.Ordinal);
            double before = state.Runtime.structureRuntime.ManaReserve;
            var empty = vacancies.Where(floor => floor < openFloors.Length).Select(floor => openFloors[floor]).ToArray();
            DungeonRestorationResult result = default;
            void Heal() => result = MonsterContinuity.RestoreVacant(state.Continuity, state.Runtime.validatedCanonicalSpatialState, inputs.Monsters,
                before, occupied, inputs.TrapRestoration, state.Apparatus, Corridors(state), inputs.ResearchProjects?.Restoration(state.Runtime.completedResearch) ?? default);
            // The rooms of every empty floor, one around the other, so that all of them are asked before and after the healing.
            empty.Aggregate((Action)Heal, (inner, floor) => () => Restand(state, floor, at, inner))();
            state.Runtime.structureRuntime.ManaReserve = result.Wallet;
            state.Apparatus = result.Traps;
            state.RestorationSpent += result.TrapRestoration;
            if (result.Wallet != before) state.FundingRevision = checked(state.FundingRevision + 1);
            foreach (int floor in vacancies) state.Maintained[floor] = (state.VacancyEpisodes[floor], state.FundingRevision, state.ConditionRevisions[floor]);
        }

        // Every coordinator fork is a decode of its source's exact encoding: field-for-field equal, including
        // floating-point bits, nulls and the declared aliases, and sharing no mutable state with the source.
        // Transient run evidence is dropped (FineExactRuntime.Excluded).
        private static SaveData CopyRuntime(SaveData source)
        {
            using var reader = new FineCodecReader(FineRootRecords.Full(source, FineCodecBounds.InProcess));
            var copy = FineRuntimeCodec.Read(reader, FineCodecBounds.InProcess);
            reader.End();
            return copy;
        }

        // The runtime a coordinator opens from. A host runtime may also hold members that belong to the host
        // save, and its spatial aliases are the host's own; a coordinator's runtime holds neither. The source
        // is not changed.
        private static SaveData ImportRuntime(SaveData source)
        {
            var view = source.WithoutHostState();
            view.canonicalSpatialAuthority = view.validatedCanonicalSpatialState.Authority;
            view.spatialFloors = view.validatedCanonicalSpatialState.Floors;
            if (view.corridorContent != null) view.corridorContent = PhaseFiveSaveContracts.Canonicalize(view.corridorContent);
            return CopyRuntime(view);
        }

        private byte[] ContinuityBytes(MonsterContinuityState continuity)
        {
            var writer = new ContractJsonWriter(serializationLimits);
            MonsterContinuity.Write(writer, continuity);
            return writer.Finish();
        }

        private byte[] ApparatusBytes(TrapApparatusState apparatus)
        {
            var writer = new ContractJsonWriter(serializationLimits);
            apparatus.Write(writer);
            return writer.Finish();
        }
    }
}
