using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Nonpublishable foreground execution over validated starter content.
    // Expeditions share one exact clock and one set of canonical domain owners.
    internal sealed class FineDetachedForeground
    {
        private const string Invalid = "fine.foreground.unproven";
        private const string Unsupported = "fine.foreground.unsupported_slice";
        private const string ManifestSha256 = "4681a8d24d7065f9aeb057d5db0523916c806d1956bf70dc3fd742fa4a023a8b";
        private const string Executable = "fine.foreground.starter.v2";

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
        }

        [Serializable]
        private sealed class Row
        {
            public string Id = null, Kind = null;
            public int[] Values = null;
        }

        [Serializable]
        private sealed class Manifest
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
            internal readonly IReadOnlyList<(string Id, int Level, bool Elite, int MaxHealth, int Health)> Roster;

            internal TerminalReceipt(FineOuterTime at, RunOutcomeRecord outcome, RunActiveManaReport mana)
            {
                At = at;
                RunId = outcome.RunId;
                Reason = outcome.ReasonKey;
                Mana = mana;
                GeneratedLoot = outcome.LootSummary?.TotalGeneratedWorldValue ?? 0;
                ExtractedLoot = outcome.LootExtractionSummary?.TotalExtractedWorldValue ?? 0;
                Roster = Array.AsReadOnly(outcome.Party.Members.Select(member =>
                    (CombatC0Kernel.MemberId(outcome.Party, member.MemberOrdinal), member.Level,
                        member.IsElite, member.MaxHealth, member.CurrentHealth)).ToArray());
            }

            internal bool SameAs(TerminalReceipt other) => other != null && At.Equals(other.At) &&
                RunId == other.RunId && Reason == other.Reason && GeneratedLoot == other.GeneratedLoot &&
                ExtractedLoot == other.ExtractedLoot && Roster.SequenceEqual(other.Roster) &&
                Mana.DeathMana == other.Mana.DeathMana && Mana.AdventurerSpillMana == other.Mana.AdventurerSpillMana &&
                Mana.MonsterSpillMana == other.Mana.MonsterSpillMana && Mana.WalletBefore == other.Mana.WalletBefore &&
                Mana.WalletAfter == other.Mana.WalletAfter;
        }

        private sealed class Visit
        {
            internal string Floor, Completion;
            internal FineFloorGeometry Geometry;
            internal FineCell[] Entrance;
            internal Deployment[] Deployments;
            internal LootNode[] Loot;
            internal Defender[] Defenders;
            internal IReadOnlyDictionary<FineCell, int> Solid;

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

        private sealed class IndividualObservation
        {
            internal readonly HashSet<FineCell> Cells = new HashSet<FineCell>();
            internal readonly HashSet<FineCell> Corpses = new HashSet<FineCell>();
            internal readonly HashSet<(FineCell A, FineCell B)> Openings = new HashSet<(FineCell, FineCell)>();
            internal readonly HashSet<string> Defenders = new HashSet<string>(StringComparer.Ordinal);

            internal IndividualObservation Fork()
            {
                var clone = new IndividualObservation();
                clone.Cells.UnionWith(Cells);
                clone.Corpses.UnionWith(Corpses);
                clone.Openings.UnionWith(Openings);
                clone.Defenders.UnionWith(Defenders);
                return clone;
            }

            internal bool SameAs(IndividualObservation other) => Cells.SetEquals(other.Cells) &&
                Corpses.SetEquals(other.Corpses) && Openings.SetEquals(other.Openings) && Defenders.SetEquals(other.Defenders);
        }

        private sealed class Expedition
        {
            internal int Sequence, FloorOrdinal;
            internal string Identity;
            internal FineOuterTime AdmittedAt, RetiredAt, TransferDue, LandedAt, MaintenanceAt;
            internal FineMotion Motion;
            internal FineActualCombat Combat;
            internal FineWithdrawal Withdrawal;
            internal FineOuterTime DecisionDue;
            internal HashSet<FineCell> Known = new HashSet<FineCell>();
            internal HashSet<(FineCell A, FineCell B)> KnownOpenings = new HashSet<(FineCell, FineCell)>();
            internal HashSet<string> KnownDefenders = new HashSet<string>(StringComparer.Ordinal);
            internal Dictionary<string, IndividualObservation> Observations =
                new Dictionary<string, IndividualObservation>(StringComparer.Ordinal);
            internal long CommunicationEvents;

            internal IndividualObservation ObserveAs(string actor)
            {
                if (!Observations.TryGetValue(actor, out var observation))
                    Observations.Add(actor, observation = new IndividualObservation());
                return observation;
            }
            internal HashSet<(string Actor, FineCell Anchor)> Explored = new HashSet<(string, FineCell)>();
            internal long NavigationWork;
            internal bool RetreatRequired, CombatStalled;
            internal decimal AdventurerSpill, MonsterSpill;
            internal string LandedCondition, ActionEvidence = string.Empty;
            internal FineReturnProgress? RetreatProgress;
            internal HashSet<FineCell> KnownCorpses = new HashSet<FineCell>();
            internal long ActionCount;
            internal ActualAdmittedRoster Roster;
            internal ActiveFloorRunSnapshot Snapshot;
            internal TransientDepthObjective DepthObjective;
            internal bool WaitingForVacancy, LandingBlocked;
            internal TerminalReceipt CompletedRun;
            internal FineMotion.ActorDefinition[] FinalBodies;
            internal List<(long Due, string Collector, LootNode Node)> Collections =
                new List<(long Due, string Collector, LootNode Node)>();
            internal HashSet<string> Attempted = new HashSet<string>(StringComparer.Ordinal);
            internal List<RunLootSummary> Rewards = new List<RunLootSummary>();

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
                copy.KnownDefenders = new HashSet<string>(KnownDefenders, StringComparer.Ordinal);
                copy.Explored = new HashSet<(string Actor, FineCell Anchor)>(Explored);
                copy.Collections = new List<(long Due, string Collector, LootNode Node)>(Collections);
                copy.Attempted = new HashSet<string>(Attempted, StringComparer.Ordinal);
                copy.Rewards = new List<RunLootSummary>(Rewards);
                return copy;
            }

            internal bool SameAs(Expedition other) =>
                Sequence == other.Sequence && Identity == other.Identity && AdmittedAt.Equals(other.AdmittedAt) &&
                FloorOrdinal == other.FloorOrdinal && RetiredAt.Equals(other.RetiredAt) &&
                TransferDue.Equals(other.TransferDue) && LandedAt.Equals(other.LandedAt) &&
                MaintenanceAt.Equals(other.MaintenanceAt) && LandedCondition == other.LandedCondition &&
                ActionEvidence == other.ActionEvidence && RetreatProgress == other.RetreatProgress &&
                KnownCorpses.SetEquals(other.KnownCorpses) && CommunicationEvents == other.CommunicationEvents &&
                Observations.Count == other.Observations.Count && Observations.All(pair =>
                    other.Observations.TryGetValue(pair.Key, out var observation) && pair.Value.SameAs(observation)) &&
                RetreatRequired == other.RetreatRequired && CombatStalled == other.CombatStalled &&
                AdventurerSpill == other.AdventurerSpill && MonsterSpill == other.MonsterSpill && ActionCount == other.ActionCount &&
                DecisionDue.Equals(other.DecisionDue) && NavigationWork == other.NavigationWork && Known.SetEquals(other.Known) &&
                KnownOpenings.SetEquals(other.KnownOpenings) && KnownDefenders.SetEquals(other.KnownDefenders) &&
                Explored.SetEquals(other.Explored) && (Withdrawal == null ? other.Withdrawal == null : Withdrawal.SameAs(other.Withdrawal)) &&
                (Combat == null ? other.Combat == null : other.Combat != null &&
                    Combat.CanonicalProjection().SequenceEqual(other.Combat.CanonicalProjection())) &&
                WaitingForVacancy == other.WaitingForVacancy && LandingBlocked == other.LandingBlocked &&
                (CompletedRun == null ? other.CompletedRun == null : CompletedRun.SameAs(other.CompletedRun)) &&
                Collections.Select(x => (x.Due, x.Collector, x.Node.Identity)).SequenceEqual(
                    other.Collections.Select(x => (x.Due, x.Collector, x.Node.Identity))) && Attempted.SetEquals(other.Attempted) &&
                Rewards.Select(reward => JsonUtility.ToJson(reward)).SequenceEqual(other.Rewards.Select(reward => JsonUtility.ToJson(reward))) &&
                (Motion == null ? other.Motion == null && SameBodies(FinalBodies, other.FinalBodies) :
                    other.Motion != null && Motion.CanonicalProjection().SequenceEqual(other.Motion.CanonicalProjection()));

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
            internal double RestorationSpent;

            internal State Fork() => new State {
                Clock = Clock.Fork(), Apparatus = Apparatus, Runtime = CopyRuntime(Runtime), TickOrdinal = TickOrdinal,
                FundingRevision = FundingRevision, OpportunityOrdinal = OpportunityOrdinal, TerminalCount = TerminalCount,
                NextOpportunity = NextOpportunity, LastOpportunity = LastOpportunity,
                VacancyEpisodes = (long[])VacancyEpisodes.Clone(),
                ConditionRevisions = (long[])ConditionRevisions.Clone(),
                Maintained = ((long Episode, long Funding, long Condition)[])Maintained.Clone(),
                Expeditions = new SortedDictionary<int, Expedition>(Expeditions.ToDictionary(p => p.Key, p => p.Value.Fork())),
                PendingMaintenance = PendingMaintenance, Continuity = Continuity.Copy(),
                MaintenanceGeneration = MaintenanceGeneration, RestorationSpent = RestorationSpent
            };
        }

        private sealed class Transaction
        {
            internal readonly object Token = new object();
            internal readonly State Prior, Working;
            internal int Applied;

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
        private readonly Address[] placements;
        private readonly List<Input> transcript = new List<Input>();
        private readonly Deployment[] deployments;
        private readonly string scheduleProfile;
        private readonly int maximumEvents;
        private readonly long tickWidth;
        private readonly RecoveryRuntimeInputs inputs;
        private readonly CanonicalPassiveManaService passive;
        private readonly Visit[] visits;
        private readonly long trapInterval;
        private readonly RunSimulationService engine;
        private readonly int sequence;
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
        internal FineFloorGeometry GeometryFor(int run) => visits[confirmed.Expeditions[run].FloorOrdinal].Geometry;
        internal string AdmissionIdentity => confirmed.Expeditions.TryGetValue(sequence, out var expedition) ? expedition.Identity : null;
        internal string CompletionRegion => CompletionFor(sequence);
        internal string CompletionFor(int run) => visits[confirmed.Expeditions[run].FloorOrdinal].Completion;
        internal string OccupiedFloor => FloorFor(sequence);
        internal string FloorFor(int run) => confirmed.Expeditions.TryGetValue(run, out var expedition) &&
            !expedition.RetiredAt.IsInitialized ? visits[expedition.FloorOrdinal].Floor : null;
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
        internal System.Collections.Generic.IReadOnlyCollection<string> ObservedDefenders => Primary.KnownDefenders.ToArray();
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

        private FineDetachedForeground(SaveService owner, TimeService time, DetachedCanonicalSaveSession root,
            DetachedCanonicalSaveSession.ForegroundPredecessor lineage, DetachedCompleteSaveValidationResult owned,
            DetachedCurrentTargetValidationContext context, SaveData runtime, Row[] rows, byte[] manifest, IEnumerable<Address> placement, bool admitImmediately, bool automaticMovement)
        {
            this.admitImmediately = admitImmediately;
            this.automaticMovement = automaticMovement;
            int sight = rows.Where(row => row.Id.StartsWith("adventurer.class.", StringComparison.Ordinal) &&
                Enum.TryParse<FineDeliveryKind>(row.Kind, out _)).Max(row => row.Values[0]);
            vision = new FineAttackProfile(FineDeliveryKind.Manifested, sight, 1, 1);
            this.root = root;
            this.rows = rows;
            this.owner = owner;
            this.time = time;
            this.lineage = lineage;
            this.owned = owned;
            rootRuntime = runtime;
            validationContext = context;
            this.manifest = (byte[])manifest.Clone();
            placements = placement.OrderBy(a => a.Assignment, StringComparer.Ordinal).ToArray();
            serializationLimits = context.Limits.Serialized;
            inputs = context.RecoveryInputs;
            var config = inputs.Configuration;
            var admissionRuntime = CopyRuntime(runtime);
            var continuity = owned.MonsterContinuity.Copy();
            var snapshot = Capture(admissionRuntime, continuity);
            sequence = Math.Max(1, runtime.runHistory.NextRunSequence);

            var catalog = context.Production.Catalog;
            var active = snapshot.Floors.Select(f => owned.State.Floors.Single(s => s.FloorInstanceId == f.FloorInstanceId)).ToArray();
            bool Supported(string category) => category == MvpDungeonPlacementIds.TrapCategoryId ||
                category == MvpDungeonPlacementIds.LootNodeCategoryId || category == MvpDungeonPlacementIds.MonsterCategoryId;
            if (active.Length > 2 || active.Any(f => f.RoomContents.Assignments.Any(a => !Supported(a.CategoryId))) ||
                owned.CorridorContent.Assignments.Any(a => active.Any(f => f.FloorInstanceId == a.FloorInstanceId) &&
                    (!Supported(a.CategoryId) || a.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId)))
                throw new InvalidOperationException(Unsupported);
            var allCaptured = TrapApparatusState.Deployed(owned.State, owned.CorridorContent)
                .Where(t => active.Any(f => f.FloorInstanceId == t.FloorId)).OrderBy(t => t.AssignmentId, StringComparer.Ordinal).ToArray();
            var expectedAssignments = active.SelectMany(f => f.RoomContents.Assignments.Select(a => a.AssignmentId))
                .Concat(owned.CorridorContent.Assignments.Where(a => active.Any(f => f.FloorInstanceId == a.FloorInstanceId))
                    .Select(a => a.AssignmentId)).OrderBy(id => id, StringComparer.Ordinal);
            if (!placements.Select(a => a.Assignment).SequenceEqual(expectedAssignments))
                throw new ArgumentException("fine.foreground.incomplete_placement");
            engine = new RunSimulationService(config, inputs.Loot);
            timing = rows.Single(r => r.Kind == "Timing").Values;
            trapInterval = checked(timing[6] * 1000L);
            visits = snapshot.Floors.Select((f, index) => CompileFloor(f, active[index])).ToArray();
            deployments = visits.SelectMany(v => v.Deployments).ToArray();
            long start = Math.Max(0, owned.LivingDungeon.Scheduler?.ClosedThrough ?? -1);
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
                VacancyEpisodes = new long[visits.Length],
                ConditionRevisions = new long[visits.Length],
                Maintained = Enumerable.Repeat((-1L, -1L, -1L), visits.Length).ToArray()
            };
            var origin = new FineOuterTime(start, 0);
            var admitted = admitImmediately ? Admit(confirmed, origin) : null;
            if (!clock.TryClose(admitted == null ? null : clock.SelectExpeditionMotion(origin, admitted.Sequence, admitted.Motion, null), false))
                throw new InvalidOperationException(Invalid);

            Visit CompileFloor(RunnableFloorSnapshot admittedFloor, SavedSpatialFloor floor)
            {
                var projection = new FineFloorProjection(floor, catalog,
                    new SpatialValidationWorkloadLimits(context.Limits.Spatial.MaximumMaterializedTiles), Array.Empty<FineCell>());
                var geometry = projection.Geometry;
                var terminal = floor.FixedStructures.Single(f => f.Kind == FixedSpatialStructureKind.CompletionTerminal);
                string completionRegion = "fixed:" + terminal.FixedStructureInstanceId;
                var captured = allCaptured.Where(t => t.FloorId == floor.FloorInstanceId);
                var fixtures = new Dictionary<string, List<(FineCategory Category, int Weight, FineCell[] Mask)>>(StringComparer.Ordinal);
                var passages = new Dictionary<string, List<(FineFloorProjection.PassageAddress, FineCategory, FineMask)>>(StringComparer.Ordinal);
                var floorTag = admittedFloor.KnowledgeFingerprint;
                var byAssignment = placements.ToDictionary(a => a.Assignment, StringComparer.Ordinal);
                var order = floor.RoomContents.Assignments.Select(a => (a.AssignmentId, a.Sequence))
                    .Concat(owned.CorridorContent.Assignments.Where(a => a.FloorInstanceId == floor.FloorInstanceId)
                        .Select(a => (a.AssignmentId, a.Sequence)))
                    .ToDictionary(a => a.AssignmentId, a => a.Sequence, StringComparer.Ordinal);
                var floorDeployments = captured.OrderBy(t => order[t.AssignmentId]).ThenBy(t => t.AssignmentId, StringComparer.Ordinal)
                    .Select((trap, index) => Compile(trap, byAssignment[trap.AssignmentId], index)).ToArray();

                var loot = floor.RoomContents.Assignments.Where(a => a.CategoryId == MvpDungeonPlacementIds.LootNodeCategoryId)
                    .Select(a => CompileLoot(a.AssignmentId, a.OptionId, a.RoomInstanceId, null, default))
                    .Concat(owned.CorridorContent.Assignments.Where(a => a.FloorInstanceId == floor.FloorInstanceId &&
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

                var permission = inputs.TrapPermission(owned.CompletedResearch);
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
                return new Visit { Floor = floor.FloorInstanceId, Geometry = geometry.WithBlocked(loot.SelectMany(node => node.Cells)),
                                        Entrance = entrance, Completion = completionRegion, Deployments = floorDeployments, Loot = loot, Defenders = defenders,
                    Solid = loot.SelectMany(node => node.Cells).ToDictionary(cell => cell, _ => int.MaxValue) };

                Defender CompileDefender(RoomContentAssignment assignment)
                {
                    var address = byAssignment[assignment.AssignmentId];
                    if (address.Segment.HasValue || !inputs.Progression.Combat.IsEnabledMonster(assignment.OptionId))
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
                inputs.TrapPermission(owned.CompletedResearch), continuity);
            snapshot.BindActiveMana(inputs.Progression.Combat.Identity);
            return snapshot;
        }

        private Expedition Admit(State state, FineOuterTime origin, long? opportunity = null)
        {
            if (OccupiedAt(state, 0) || state.Expeditions.Values.Count(p => !p.RetiredAt.IsInitialized) >= inputs.TwoFloor.Capacity)
                throw new InvalidOperationException("fine.foreground.admission_occupied");
            int nextSequence = Math.Max(1, state.Runtime.runHistory.NextRunSequence);
            if (nextSequence == int.MaxValue)
                throw new InvalidOperationException("fine.foreground.work_exhausted");

            Restore(state);
            var config = inputs.Configuration;
            var rules = inputs.Progression.Combat;
            var snapshot = Capture(state.Runtime, state.Continuity);
            string runId = RunSimulationService.RunId(nextSequence);
            var roster = ActualAdmittedRoster.FromSelection(RunPartyGenerator.Create(config.PhaseFiveB, runId), null, null);
            var admission = new ActualCombatAdmission(rules, roster, snapshot.Floors.Select(floor => floor.EntranceSocket));
            admission.Validate(snapshot);
            if (checked(roster.Members.Count * deployments.Length) > maximumEvents)
                throw new InvalidOperationException("fine.foreground.work_exhausted");
            var party = roster.CreateParty(config.PhaseFiveB, runId, rules);
            var visit = visits[0];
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
            var motion = new FineMotion(visit.Geometry, actors.Concat(DeployDefenders(visit, state.Continuity, runId)),
                timing[0], timing[1], timing[4], NewContacts(visit, snapshot));
            var identity = RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(writer =>
            {
                writer.Write(Executable);
                writer.Write(SpatialContractSha256.Compute(owned.GetBytes()));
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
                foreach (var deployment in deployments) writer.Write(deployment.Trigger.PlacementBinding);
                foreach (var floor in visits)
                {
                    foreach (var node in floor.Loot) writer.Write(node.Identity);
                    writer.Write(DefenderIdentity(floor, state.Continuity));
                }
            }));
            var expedition = new Expedition {
                Sequence = nextSequence, Identity = identity, AdmittedAt = origin, Motion = motion, Roster = roster,
                Snapshot = snapshot, DepthObjective = TransientDepthObjective.Select(config.PhaseSix, runId)
            };
            state.Expeditions.Add(nextSequence, expedition);
            state.Runtime.runHistory.NextRunSequence = checked(nextSequence + 1);
            Plan(state, expedition, origin);
            return expedition;
        }

        private IEnumerable<FineMotion.ActorDefinition> DeployDefenders(Visit visit, MonsterContinuityState state, string run)
        {
            foreach (var defender in visit.Defenders)
            {
                var record = state.Records.Single(row => row.AssignmentId == defender.Assignment);
                if (record.RevivalRequired || record.Health == 0) continue;
                yield return new FineMotion.ActorDefinition(run + "/" + defender.Assignment, defender.Anchor, defender.Mask,
                    defender.Speed, record.Health, visit: run + "/" + visit.Floor, adventurer: false,
                    station: defender.Station, orientation: defender.Orientation);
            }
        }

        private static string DefenderIdentity(Visit visit, MonsterContinuityState state) =>
            RunCheckpointCodec.Identity(RunCheckpointCodec.Bytes(writer =>
            {
                writer.Write(visit.Defenders.Length);
                foreach (var defender in visit.Defenders)
                {
                    var record = state.Records.Single(row => row.AssignmentId == defender.Assignment);
                    writer.Write(defender.Assignment);
                    writer.Write(defender.Option);
                    writer.Write(defender.Station);
                    writer.Write(defender.Anchor.X);
                    writer.Write(defender.Anchor.Y);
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

        internal int AdmitManual()
        {
            RequireInputBoundary();
            var next = confirmed.Fork();
            var expedition = Admit(next, next.Clock.ProcessedThrough);
            transcript.Add(new Input(expedition.Sequence));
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
            ReserveTranscriptInput();
            if (!confirmed.Clock.ProcessedThrough.Equals(confirmed.Clock.AcceptedThrough))
                throw new InvalidOperationException("fine.foreground.owed_prefix");
        }

        // Replay only externally authenticated commands and observations. Effect
        // receipts are outputs and never accepted as replay inputs.
        internal bool VerifyReference(int grant, out int cuts, out int retainedInputs, out int projectionBytes, bool reverseParties = false)
        {
            if (grant <= 0) throw new ArgumentOutOfRangeException(nameof(grant));
            if (!RootCurrent()) throw new InvalidOperationException(Invalid);
            var replay = Open(owner, time, validationContext, manifest, placements, admitImmediately, automaticMovement);
            if (admitImmediately && replay.AdmissionIdentity != AdmissionIdentity) throw new InvalidOperationException(Invalid);
            replay.reversePartyEnumeration = reverseParties;
            int consumed = 0;
            foreach (var input in transcript)
            {
                replay.DrainUntil(replay.confirmed.Clock.AcceptedThrough, grant, ref consumed);
                if (input.Observation != null) replay.AcceptObservation(input.Observation);
                else if (input.ManualAdmission)
                {
                    if (replay.AdmitManual() != input.Sequence) throw new InvalidOperationException(Invalid);
                }
                else replay.StartStep(input.Sequence, input.Actor, input.Dx, input.Dy);
            }
            replay.DrainUntil(confirmed.Clock.ProcessedThrough, grant, ref consumed);
            cuts = consumed;
            retainedInputs = transcript.Count;
            projectionBytes = confirmed.Expeditions.Values.Sum(p => p.Motion?.CanonicalProjection().Length ?? 0) +
                ApparatusBytes(confirmed.Apparatus).Length + Encoding.UTF8.GetByteCount(JsonUtility.ToJson(confirmed.Runtime));
            return Matches(confirmed, replay.confirmed);
        }

        private void DrainUntil(FineOuterTime end, int grant, ref int consumed)
        {
            while (confirmed.Clock.ProcessedThrough.CompareTo(end) < 0)
            {
                var token = Begin();
                while (!Advance(token, grant)) { }
                Promote(token);
                consumed = checked(consumed + 1);
            }
            if (!confirmed.Clock.ProcessedThrough.Equals(end))
                throw new InvalidOperationException(Invalid);
        }

        private void ReserveTranscriptInput()
        {
            if (transcript.Count >= serializationLimits.MaximumCollectionRecords)
                throw new InvalidOperationException("fine.foreground.work_exhausted");
        }

        private bool RootCurrent() => ReferenceEquals(owner.CanonicalSession, root) &&
            !owner.CanonicalPublicationPending && !owner.RequiresCanonicalRecovery && lineage.Matches(root);

        private void RequireIdle()
        {
            if (current != null || !RootCurrent()) throw new InvalidOperationException(Invalid);
        }

        internal object Begin()
        {
            RequireIdle();
            current = new Transaction(confirmed);
            return current.Token;
        }

        private Transaction Require(object token)
        {
            if (current == null || !ReferenceEquals(current.Token, token) ||
                !ReferenceEquals(current.Prior, confirmed) || !RootCurrent())
                throw new InvalidOperationException(Invalid);
            return current;
        }

        internal bool Advance(object token, int grant)
        {
            if (grant <= 0) throw new ArgumentOutOfRangeException(nameof(grant));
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
                    if (++tx.Applied > maximumEvents)
                        throw new InvalidOperationException("fine.foreground.work_exhausted");
                    Apply(tx.Working, next.Value);
                    next = Frontier(tx.Working);
                    if (clock.TryClose(next, false)) return true;
                }
                return false;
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
            var tx = Require(token);
            if (tx.Working.Clock.InProgress.IsInitialized ||
                !tx.Working.Clock.ProcessedThrough.IsInitialized ||
                tx.Working.Clock.ProcessedThrough.CompareTo(tx.Prior.Clock.ProcessedThrough) <= 0)
                throw new InvalidOperationException("fine.foreground.incomplete_boundary");
            // Only the typed reducers in Apply can construct Working. Re-execute the
            // exact cut to validate its complete permitted projection before adoption.
            var expected = tx.Prior.Fork();
            var next = Frontier(expected);
            if (next.HasValue) expected.Clock.Begin(next.Value);
            for (int index = 0; index < tx.Applied; index++)
            {
                Apply(expected, next.Value);
                next = Frontier(expected);
            }
            if (!expected.Clock.TryClose(next, false) || !Matches(expected, tx.Working))
            {
                current = null;
                throw new InvalidOperationException("fine.foreground.invalid_delta");
            }
            confirmed = expected;
            current = null;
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
                else if (!party.TransferDue.IsInitialized && !party.WaitingForVacancy && !party.LandingBlocked &&
                    clock.InProgress.IsInitialized && CanResolveTerminal(party))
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

        private bool CanResolveTerminal(Expedition party)
        {
            var visit = visits[party.FloorOrdinal];
            if (party.Collections.Count != 0 || party.Motion.NextDeadline.HasValue) return false;
            var survivors = party.Motion.InspectCommitted().Where(actor => actor.Adventurer).ToArray();
            if (survivors.Length == 0) return true;
            if (party.CombatStalled || party.Combat?.NextRoundAt != null) return false;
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
                RunSimulationService.RunId(expedition.Sequence), inputs.Progression.Combat);
            foreach (var member in party.Members)
                member.ApplyDamage(checked(member.CurrentHealth -
                    expedition.Motion.Health(expedition.Roster.Members[member.MemberOrdinal].Id)));
            return party;
        }

        private void Apply(State state, FineForegroundClock.Cut cut)
        {
            if (cut.Phase == FineForegroundPhase.Tick) CreditTick(state, cut);
            else if (cut.Phase == FineForegroundPhase.Maintenance) RestoreVacant(state, cut);
            else if (cut.Phase == FineForegroundPhase.Admission) ConsumeOpportunity(state, cut);
            else
            {
                var party = state.Expeditions[checked((int)cut.Ordinal)];
                if (cut.Phase == FineForegroundPhase.Terminal) ResolveCompletion(state, party, cut);
                else if (cut.Phase == FineForegroundPhase.Occupation) Land(state, party, cut);
                else if (cut.Phase == FineForegroundPhase.Motion)
                {
                    var arrivals = party.Motion.CompleteTransitionsAt(cut.At.ElapsedSince(party.AdmittedAt));
                    party.Withdrawal?.RecordArrivals(arrivals);
                    RecordTraversedOpenings(party, arrivals);
                    MarkDecision(party, cut.At);
                    ObserveDefenders(state, party);
                    if (!party.RetreatRequired && party.Combat?.NextRoundAt == null)
                        OfferCollections(party, arrivals.Select(arrival => arrival.Id));
                }
                else if (cut.Phase == FineForegroundPhase.Action)
                {
                    ApplyCombat(state, party, cut.At.ElapsedSince(party.AdmittedAt));
                    MarkDecision(party, cut.At);
                }
                else if (cut.Phase == FineForegroundPhase.Collection)
                {
                    Collect(party, cut.At.ElapsedSince(party.AdmittedAt));
                    MarkDecision(party, cut.At);
                }
                else if (cut.Phase == FineForegroundPhase.Decision)
                    Plan(state, party, cut.At);
                else if (cut.Phase == FineForegroundPhase.Trap)
                {
                    var contact = party.Motion.NextTrapContact;
                    var deployed = visits[party.FloorOrdinal].Deployments.Single(d => d.Trigger.PlacementBinding == contact?.Trigger.PlacementBinding);
                    if (contact.Due != cut.At.ElapsedSince(party.AdmittedAt) || contact.Exposure.Count == 0 ||
                        contact.Exposure.Except(deployed.Trigger.Cells).Any())
                        throw new InvalidOperationException(Invalid);
                    var decision = state.Apparatus.Authorize(deployed.Owner, owned.State, owned.CorridorContent);
                    var outcome = party.Motion.ResolveTrapContact(contact, decision);
                    if (outcome.Reason == FineTrapResolution.Activated)
                        state.Apparatus = state.Apparatus.SetReady(deployed.Owner.AssignmentId, false);
                    MarkDecision(party, cut.At);
                }
                else throw new InvalidOperationException(Unsupported);
            }
            state.Clock.RecordApplied(cut);
        }

        private void RecordTraversedOpenings(Expedition expedition, IEnumerable<FineMotion.Arrival> arrivals)
        {
            var floor = visits[expedition.FloorOrdinal].Geometry;
            foreach (var arrival in arrivals)
            {
                if (!arrival.Adventurer) continue;
                var observer = expedition.ObserveAs(arrival.Id);
                var exposed = arrival.Turn == null
                    ? FineTranslation.ExposedCells(arrival.BeforeMask, arrival.Before,
                        arrival.After.X - arrival.Before.X, arrival.After.Y - arrival.Before.Y)
                    : new HashSet<FineCell>(arrival.Turn.Exposure.At(arrival.Before));
                foreach (var point in exposed)
                foreach (var direction in Cardinal)
                {
                    var next = point.Offset(direction.X, direction.Y);
                    if (point.CompareTo(next) < 0 && exposed.Contains(next) &&
                        floor.Region(point) != floor.Region(next) && floor.OpenFace(point, next))
                        observer.Openings.Add((point, next));
                }
                observer.Cells.UnionWith(exposed);
            }
        }

        private void MarkDecision(Expedition expedition, FineOuterTime at)
        {
            if (automaticMovement || expedition.RetreatRequired) expedition.DecisionDue = at;
        }

        private void Plan(State state, Expedition expedition, FineOuterTime at)
        {
            expedition.DecisionDue = default;
            if ((!automaticMovement && !expedition.RetreatRequired) || expedition.TransferDue.IsInitialized || expedition.WaitingForVacancy ||
                expedition.LandingBlocked || expedition.CombatStalled) return;
            long due = at.ElapsedSince(expedition.AdmittedAt);
            if (expedition.Motion.Now < due) expedition.Motion.ReachDecisionTime(due);
            var visit = visits[expedition.FloorOrdinal];
            var floor = visit.Geometry;
            var bodies = expedition.Motion.InspectCommitted();
            var survivors = bodies.Where(actor => actor.Adventurer).ToArray();
            if (survivors.Length == 0) return;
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
                    foreach (var body in survivors)
                        if (expedition.Observations.TryGetValue(body.Id, out var local))
                            expedition.Withdrawal.ObservePrivate(body.Id, local.Openings,
                                local.Corpses.Where(expedition.Motion.HasCorpse));
                    expedition.Withdrawal.Begin();
                }
                if (expedition.Collections.Count == 0)
                {
                    var result = expedition.Withdrawal.Continue(checked(floor.MaximumPoseStates * survivors.Length));
                    expedition.RetreatProgress = result;
                    expedition.Withdrawal.CloseLocalSearch();
                    if (result == FineReturnProgress.Computing || result == FineReturnProgress.StorageExhausted)
                        expedition.CombatStalled = true;
                }
                return;
            }

            var sensed = ObserveTerrain(expedition, visit, survivors);
            ObserveDefenders(state, expedition);
            ShareObservations(expedition, visit, survivors);
            var liveDefenders = bodies.Where(body => !body.Adventurer).ToArray();
            OfferCollections(expedition, survivors.Where(body => sensed.Contains(body.Anchor) && !expedition.Motion.InFlight(body.Id))
                .Select(body => body.Id));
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
                var hostiles = liveDefenders.Where(body => local.Defenders.Contains(body.Id) ||
                    expedition.KnownDefenders.Contains(body.Id)).ToArray();
                var nodes = visit.Loot.Where(node => !expedition.Attempted.Contains(node.Assignment) &&
                    node.Cells.Any(cell => local.Cells.Contains(cell) || expedition.Known.Contains(cell))).ToArray();
                var terminalMouths = local.Openings.Concat(expedition.KnownOpenings).SelectMany(pair => new[] { pair.A, pair.B })
                    .Where(cell => floor.Region(cell) == visit.Completion).Distinct().ToArray();
                var knownEnemies = hostiles.Where(enemy => enemy.Station == expedition.Combat?.Room).ToArray();
                string TargetRegion(FineCell point) => floor.Region(point);
                bool AtTerminal(FineCell anchor) => actor.Mask.At(anchor).All(cell => TargetRegion(cell) == visit.Completion);
                // The first body clears the mouth by a full party-body span.
                // Merely crossing the room boundary would park two bodies
                // across a five-foot opening and strand the rear of the party.
                bool Parked(FineCell anchor) => AtTerminal(anchor) && (allArrived ||
                    actor.Mask.At(anchor).All(cell => terminalMouths.All(mouth =>
                        Math.Abs((long)cell.X - mouth.X) + Math.Abs((long)cell.Y - mouth.Y) > assemblyClearance)));
                if (Parked(actor.Anchor) && expedition.Combat == null) continue;
                long AdvanceScore(FineCell anchor) => Math.Abs((long)anchor.X - entrance.X) + Math.Abs((long)anchor.Y - entrance.Y);

                var occupied = new HashSet<FineCell>(survivors.Concat(hostiles).Where(other => other.Id != actor.Id)
                    .SelectMany(other => other.Mask.At(other.Anchor)));
                var enemyCells = new HashSet<FineCell>(knownEnemies.SelectMany(enemy => enemy.Mask.At(enemy.Anchor)));
                if (expedition.Combat?.NextRoundAt != null &&
                    FinePlacement.HasCardinalAccess(floor, actor.Mask.At(actor.Anchor), enemyCells)) continue;
                var visited = new HashSet<FineCell> { actor.Anchor };
                var queue = new Queue<(FineCell Anchor, FineCell First)>();
                queue.Enqueue((actor.Anchor, default));
                (FineCell Anchor, FineCell First)? preferred = null, unexplored = null;
                while (queue.Count != 0)
                {
                    var here = queue.Dequeue();
                    expedition.NavigationWork = checked(expedition.NavigationWork + 1);
                    if (!here.Anchor.Equals(actor.Anchor))
                    {
                        if ((enemyCells.Count != 0 && FinePlacement.HasCardinalAccess(floor, actor.Mask.At(here.Anchor), enemyCells)) ||
                            (expedition.Combat == null && nodes.Any(node =>
                                FinePlacement.HasCardinalAccess(floor, actor.Mask.At(here.Anchor), node.Cells))) ||
                            (expedition.Combat == null && Parked(here.Anchor)))
                        {
                            preferred = here;
                            break;
                        }
                        if (!expedition.Explored.Contains((actor.Id, here.Anchor)) &&
                            (!unexplored.HasValue || AdvanceScore(here.Anchor) > AdvanceScore(unexplored.Value.Anchor)))
                            unexplored = here;
                    }
                    foreach (var direction in Cardinal)
                    {
                        var next = here.Anchor.Offset(direction.X, direction.Y);
                        if (visited.Contains(next) || !KnownStep(here.Anchor, direction, actor, occupied, local)) continue;
                        visited.Add(next);
                        queue.Enqueue((next, here.Anchor.Equals(actor.Anchor) ? direction : here.First));
                    }
                }
                var chosen = preferred ?? unexplored;
                if (chosen.HasValue)
                    requests.Add(new FineMotion.Request(actor.Id, chosen.Value.First.X, chosen.Value.First.Y));
            }
            expedition.Motion.Start(requests);

            bool KnownStep(FineCell anchor, FineCell direction, FineMotion.ActorDefinition body, ISet<FineCell> occupied,
                IndividualObservation local)
            {
                var exposed = FineTranslation.ExposedCells(body.Mask, anchor, direction.X, direction.Y);
                if (exposed.Any(cell => (!expedition.Known.Contains(cell) && !local.Cells.Contains(cell)) || occupied.Contains(cell)))
                    return false;
                foreach (var cell in body.Mask.At(anchor))
                {
                    var next = cell.Offset(direction.X, direction.Y);
                    if (floor.Region(cell) == floor.Region(next)) continue;
                    var edge = cell.CompareTo(next) <= 0 ? (cell, next) : (next, cell);
                    if (!expedition.KnownOpenings.Contains(edge) && !local.Openings.Contains(edge)) return false;
                }
                return floor.CanStep(body.Mask, anchor, direction.X, direction.Y);
            }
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
                local.Corpses.UnionWith(body.Where(expedition.Motion.HasCorpse));
                if (expedition.Explored.Contains((actor.Id, actor.Anchor))) continue;
                var visible = new HashSet<FineCell>(body);
                for (int x = -reach; x <= reach; x++)
                for (int y = -reach; y <= reach; y++)
                {
                    var target = actor.Anchor.Offset(x, y);
                    if (visible.Contains(target) || !visit.Geometry.Contains(target)) continue;
                    if (CanSee(visit, body, new[] { target })) visible.Add(target);
                }
                local.Cells.UnionWith(visible);
                local.Corpses.UnionWith(visible.Where(expedition.Motion.HasCorpse));
                foreach (var point in visible)
                foreach (var direction in Cardinal)
                {
                    var next = point.Offset(direction.X, direction.Y);
                    if (point.CompareTo(next) >= 0 || !visible.Contains(next) ||
                        visit.Geometry.Region(point) == visit.Geometry.Region(next) || !visit.Geometry.OpenFace(point, next)) continue;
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
                expedition.KnownDefenders.UnionWith(local.Defenders);
                if (before != expedition.Known.Count + expedition.KnownOpenings.Count +
                    expedition.KnownCorpses.Count + expedition.KnownDefenders.Count)
                    expedition.CommunicationEvents = checked(expedition.CommunicationEvents + 1);
            }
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
            var visit = visits[expedition.FloorOrdinal];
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
                if (!bodies.TryGetValue(id, out var seen)) return false;
                bool reached = false;
                foreach (var actor in party)
                {
                    var origin = actor.Mask.At(actor.Anchor).ToArray();
                    if (!origin.Any(cell => visit.Geometry.Region(cell) == defender.Station) ||
                        !CanSee(visit, origin, seen.Mask.At(seen.Anchor))) continue;
                    expedition.ObserveAs(actor.Id).Defenders.Add(id);
                    reached = true;
                }
                return reached;
            }).ToArray();
            if (visible.Length == 0) return;
            string station = expedition.Combat?.Room ?? visible[0].Station;
            if (expedition.Combat == null)
            {
                var admitted = expedition.Roster.Members.Select((member, i) => (Member: member, Index: i))
                    .Where(item => bodies.ContainsKey(item.Member.Id))
                    .Select(item => Bind(item.Member.Id, item.Member.ClassId, item.Member.Level, item.Index));
                var defenders = visit.Defenders.Where(defender => defender.Station == station &&
                    bodies.ContainsKey(run + "/" + defender.Assignment)).Select(defender =>
                    Bind(run + "/" + defender.Assignment, defender.Option,
                        state.Continuity.Records.Single(row => row.AssignmentId == defender.Assignment).Level, defender.Order));
                expedition.Combat = new FineActualCombat(visit.Geometry, expedition.Motion, null, inputs.Progression.Combat,
                    expedition.Snapshot.CombatRules, station, admitted.Concat(defenders), checked(timing[2] * 1000),
                    timing[5], obstructions, allowBystanders: true);
            }
            foreach (var defender in visible.Where(defender => defender.Station == station))
                expedition.Combat.ObserveDefender(run + "/" + defender.Assignment);
            if (expedition.Combat.NextRoundAt == null) expedition.Combat.Begin();

            FineActualCombat.Binding Bind(string id, string profile, int level, long order)
            {
                var actor = rows.Single(row => row.Id == profile && row.Kind == "Actor").Values;
                var attack = rows.Single(row => row.Id == profile && row.Kind != "Actor" &&
                    Enum.TryParse<FineDeliveryKind>(row.Kind, out _));
                return new FineActualCombat.Binding(id, profile, level, actor[3], order,
                    new FineAttackProfile(Enum.Parse<FineDeliveryKind>(attack.Kind), attack.Values[0], attack.Values[1], attack.Values[2]));
            }
        }

        private void ApplyCombat(State state, Expedition expedition, long due)
        {
            var visit = visits[expedition.FloorOrdinal];
            string run = RunSimulationService.RunId(expedition.Sequence);
            var defenders = visit.Defenders.ToDictionary(defender => run + "/" + defender.Assignment, StringComparer.Ordinal);
            var rules = inputs.Progression.Combat;
            foreach (var hit in expedition.Combat.ActAt(due))
            {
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
                if (monsterStrike) expedition.MonsterSpill += rules.Spill(hit.Action, true);
                else
                {
                    expedition.AdventurerSpill += rules.Spill(hit.Action, false);
                    defender = defenders[hit.Target];
                }
                var record = state.Continuity.Records.Single(row => row.AssignmentId == defender.Assignment);
                int before = record.Health;
                bool topped = record.AwaitingFullRestoration;
                record.AwaitingFullRestoration = false;
                if (!monsterStrike)
                {
                    if (record.Health != hit.Before) throw new InvalidOperationException("fine.foreground.stale_defender");
                    record.Health = hit.After;
                    record.RevivalRequired = hit.After == 0;
                }
                if (before != record.Health || topped)
                    state.ConditionRevisions[expedition.FloorOrdinal] = checked(state.ConditionRevisions[expedition.FloorOrdinal] + 1);
            }
            switch (expedition.Combat.Status)
            {
                case FineCombatStatus.Active: return;
                case FineCombatStatus.ProtectedRetreat: expedition.RetreatRequired = true; break;
                case FineCombatStatus.WorkExhausted: expedition.CombatStalled = true; break;
            }
            expedition.Combat = null;
            ObserveDefenders(state, expedition);
        }

        private void OfferCollections(Expedition expedition, IEnumerable<string> arrivals)
        {
            var visit = visits[expedition.FloorOrdinal];
            if (visit.Loot.Length == 0 || expedition.RetreatRequired || expedition.Combat != null) return;
            var roster = expedition.Motion.InspectCommitted();
            var arrived = new HashSet<string>(arrivals, StringComparer.Ordinal);
            if (arrived.Count == 0) return;
            long due = checked(expedition.Motion.Now + inputs.TwoFloor.Timing.LootInteractionUnits * 1000L);
            foreach (var node in visit.Loot)
            {
                if (expedition.Attempted.Contains(node.Assignment)) continue;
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
            var visit = visits[expedition.FloorOrdinal];
            if (!FinePlacement.HasCardinalAccess(visit.Geometry, collector.Mask.At(collector.Anchor), next.Node.Cells))
                throw new InvalidOperationException("fine.foreground.unproven_collection");
            expedition.Rewards.Add(engine.CollectFineReusableNode(expedition.Snapshot, RunSimulationService.RunId(expedition.Sequence),
                visit.Floor, next.Node.Container, next.Node.Assignment, next.Node.Option));
        }

        private bool Matches(State expected, State actual) =>
            expected.Clock.ProcessedThrough.Equals(actual.Clock.ProcessedThrough) &&
            expected.Clock.AcceptedThrough.Equals(actual.Clock.AcceptedThrough) &&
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
            JsonUtility.ToJson(expected.Runtime.sharedBranchKnowledge) == JsonUtility.ToJson(actual.Runtime.sharedBranchKnowledge) &&
            JsonUtility.ToJson(expected.Runtime.sharedFloorKnowledge) == JsonUtility.ToJson(actual.Runtime.sharedFloorKnowledge) &&
            JsonUtility.ToJson(expected.Runtime) == JsonUtility.ToJson(actual.Runtime) &&
            SameSpatialView(expected.Runtime, actual.Runtime) &&
            ApparatusBytes(expected.Apparatus).SequenceEqual(ApparatusBytes(actual.Apparatus));

        private void ConsumeOpportunity(State state, FineForegroundClock.Cut cut)
        {
            if (state.NextOpportunity != cut.At.Milliseconds || cut.At.SubMillisecond != 0 ||
                state.OpportunityOrdinal != cut.Ordinal || !LivingDungeonForegroundConfig.IsProduction(scheduleProfile))
                throw new InvalidOperationException("fine.foreground.unproven_opportunity");
            var policy = inputs.TwoFloor;
            long interval = DetachedCanonicalWriteAuthority.ForecastOpportunityInterval(
                owned.State, state.Runtime, inputs.Configuration, validationContext.Production, policy);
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
            JsonUtility.ToJson(expected.validatedCanonicalSpatialState) == JsonUtility.ToJson(actual.validatedCanonicalSpatialState);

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
                if (Enumerable.Range(0, visits.Length).Any(floor => !OccupiedAt(state, floor)))
                    MarkMaintenance(state, cut.At, 0);
            }
        }

        private void ResolveCompletion(State state, Expedition expedition, FineForegroundClock.Cut cut)
        {
            int run = expedition.Sequence;
            if (expedition.RetiredAt.IsInitialized || !CanResolveTerminal(expedition) ||
                state.Runtime.runHistory.RecentOutcomes.Any(o => o.RunId == RunSimulationService.RunId(run)))
                throw new InvalidOperationException("fine.foreground.invalid_terminal");
            var party = CurrentParty(expedition);
            int floor = expedition.FloorOrdinal;
            int next = floor + 1;
            if (!party.IsWiped && !expedition.RetreatRequired && next < visits.Length)
            {
                var decision = FloorTransitionDecision.Resolve(inputs.Configuration.PhaseSix, party,
                    visits[floor].Floor, visits[next].Floor, expedition.Rewards.Sum(reward => reward.TotalGeneratedWorldValue),
                    expedition.DepthObjective.Pull(floor, true, visits.Length - 1),
                    FloorTransitionPerceptionResolver.Resolve(expedition.Snapshot, next, party));
                if (decision.Descend)
                {
                    if (OccupiedAt(state, next)) expedition.WaitingForVacancy = true;
                    else expedition.TransferDue = CrossingDue(cut.At);
                    return;
                }
            }
            var rules = inputs.Progression.Combat;
            var activated = expedition.Motion.TrapOutcomes.Where(outcome => outcome.Reason == FineTrapResolution.Activated)
                .Select((outcome, index) => new MvpDungeonPlacementEntry(MvpDungeonPlacementIds.TrapCategoryId,
                    deployments.Single(d => d.Trigger.PlacementBinding == outcome.Contact.Trigger.PlacementBinding).Owner.OptionId, index));
            var outcome = engine.ComposeFineTerminal(expedition.Snapshot, party, run, activated, expedition.Rewards, expedition.RetreatRequired);
            double before = state.Runtime.structureRuntime.ManaReserve;
            var credit = ActiveManaRules.ApplyAuthorizedCredit(state.Runtime, outcome, inputs.Configuration, inputs.Passive,
                inputs.Economy, (double)ActualCombatMana.Deaths(party, rules),
                (double)expedition.AdventurerSpill, (double)expedition.MonsterSpill);
            LivingDungeonOutcomeConsequences.ApplyAuthorized(state.Runtime, owned, expedition.Snapshot, outcome,
                inputs.Configuration, validationContext.Production, validationContext.Limits);
            if (state.Runtime.structureRuntime.ManaReserve != before)
                state.FundingRevision = checked(state.FundingRevision + 1);
            expedition.CompletedRun = new TerminalReceipt(cut.At, outcome, credit);
            expedition.RetiredAt = cut.At;
            expedition.FinalBodies = expedition.Motion.InspectCommitted();
            expedition.Motion = null;
            expedition.Combat = null;
            expedition.Withdrawal = null;
            expedition.Known.Clear();
            expedition.Observations.Clear();
            expedition.KnownCorpses.Clear();
            expedition.KnownOpenings.Clear();
            expedition.KnownDefenders.Clear();
            expedition.Explored.Clear();
            expedition.Snapshot = null;
            expedition.Roster = null;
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

        private bool CanPack(Expedition party) => visits[party.FloorOrdinal + 1].Pack(party.Motion.InspectQuiet().Where(actor => actor.Adventurer)) != null;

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
            var next = visits[destination];
            var pack = next.Pack(party.Motion.InspectQuiet().Where(actor => actor.Adventurer));
            party.WaitingForVacancy = false;
            if (pack == null)
            {
                party.LandingBlocked = true;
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
            var landed = party.Motion.Land(next.Geometry, pack, run + "/" + next.Floor,
                cut.At.ElapsedSince(party.AdmittedAt), NewContacts(next, party.Snapshot), DeployDefenders(next, state.Continuity, run));
            party.LandedCondition = DefenderIdentity(next, state.Continuity);
            int source = party.FloorOrdinal;
            party.Motion = landed;
            party.FloorOrdinal = destination;
            party.LandedAt = cut.At;
            party.Known.Clear();
            party.Observations.Clear();
            party.KnownCorpses.Clear();
            party.KnownOpenings.Clear();
            party.KnownDefenders.Clear();
            party.Explored.Clear();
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
            Restore(state);
        }

        private static bool WasMaintained(State state, int floor) =>
            state.Maintained[floor] == (state.VacancyEpisodes[floor], state.FundingRevision, state.ConditionRevisions[floor]);

        private void Restore(State state)
        {
            var vacancies = Enumerable.Range(0, visits.Length).Where(floor => !OccupiedAt(state, floor)).ToArray();
            if (vacancies.All(floor => WasMaintained(state, floor))) return;
            var occupied = new HashSet<string>(Enumerable.Range(0, visits.Length)
                .Where(floor => OccupiedAt(state, floor)).Select(floor => visits[floor].Floor), StringComparer.Ordinal);
            double before = state.Runtime.structureRuntime.ManaReserve;
            var result = MonsterContinuity.RestoreVacant(state.Continuity, owned.State, inputs.Monsters,
                before, occupied, inputs.TrapRestoration, state.Apparatus, owned.CorridorContent);
            state.Runtime.structureRuntime.ManaReserve = result.Wallet;
            state.Apparatus = result.Traps;
            state.RestorationSpent += result.TrapRestoration;
            if (result.Wallet != before) state.FundingRevision = checked(state.FundingRevision + 1);
            foreach (int floor in vacancies) state.Maintained[floor] = (state.VacancyEpisodes[floor], state.FundingRevision, state.ConditionRevisions[floor]);
        }

        private static SaveData CopyRuntime(SaveData source)
        {
            var copy = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(source));
            // These three references form the canonical passive resolver's
            // validated floor view. Keep the complete alias set within the copy.
            var spatial = JsonUtility.FromJson<DetachedCanonicalSpatialSaveState>(
                JsonUtility.ToJson(source.validatedCanonicalSpatialState));
            copy.validatedCanonicalSpatialState = spatial;
            copy.canonicalSpatialAuthority = spatial.Authority;
            copy.spatialFloors = spatial.Floors;
            if (source.sharedBranchKnowledge != null)
                copy.sharedBranchKnowledge = JsonUtility.FromJson<SharedBranchKnowledgeAuthority>(JsonUtility.ToJson(source.sharedBranchKnowledge));
            if (source.sharedFloorKnowledge != null)
                copy.sharedFloorKnowledge = JsonUtility.FromJson<SharedFloorKnowledgeAuthority>(JsonUtility.ToJson(source.sharedFloorKnowledge));
            return copy;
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
