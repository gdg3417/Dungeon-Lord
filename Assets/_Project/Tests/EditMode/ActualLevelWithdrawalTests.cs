#if UNITY_EDITOR
using System;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public sealed class ActualLevelWithdrawalTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void ReachedPendingTrapUsesExistingAuthorizationAndCanEndWithdrawalInAWipe(bool active)
        {
            var fixture = PhaseSixA4Tests.Eligible(PhaseFourTestSupport.AuthoredInputs(null));
            var writer = PhaseSixA4Tests.Writer(fixture);
            fixture.Accept(writer.SaveQaMana(fixture.ActivePath, fixture.FileSystem, fixture.Session, fixture.Runtime, true));
            const string goblin = MvpDungeonPlacementIds.GoblinOptionId;
            const string snare = MvpDungeonPlacementIds.SnareTrapOptionId;
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, goblin);
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.HiddenCacheOptionId);
            var startingFloor = PhaseSixA4Tests.Snapshot(fixture).Floors[0];
            var room = startingFloor.MaterializePlan().RequiredRooms[0].Room;
            fixture.Accept(writer.Execute(fixture.ActivePath, fixture.FileSystem, fixture.Session, fixture.Runtime,
                DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.TrapCategoryId, snare,
                    room.RoomInstanceId, startingFloor.FloorInstanceId, room.Spatial.Ingress)));

            var snapshot = PhaseSixA4Tests.Snapshot(fixture);
            snapshot.BindTraps(new CorridorContentAuthority(), new CorridorTrapPermission(2, 1));
            var rules = ActualLevelCombatRules.Load();
            var defender = rules.Resolve(goblin, 20);
            // At this legal prepared boundary the goblin does 7 damage. Each ranger
            // falls, then the cleric survives the third round with 1 HP.
            int sequence = Enumerable.Range(1, 1000).First(candidate =>
            {
                var roster = RunPartyGenerator.Create(fixture.Configuration.PhaseFiveB, "run-" + candidate);
                return roster.Members.Count == 3 && roster.Members.Count(m => m.ClassId == "adventurer.class.ranger") == 2 &&
                    roster.Members.Count(m => m.ClassId == "adventurer.class.cleric") == 1;
            });
            var monsters = new MonsterContinuityState(snapshot.MonsterStarts.Records.Select(m =>
                new MonsterContinuityRecord(m.AssignmentId, 20, defender.MaxHealth, false)).ToArray());
            var policy = LivingDungeonTwoFloorTests.Policy;
            var profile = LivingDungeonTwoFloorTests.Profile(fixture);
            var engine = new RunSimulationService(fixture.Configuration, PhaseSixA4Tests.Loot());
            var execution = engine.AdmitActualCombat(sequence, snapshot, policy.Timing, rules, profile,
                policy.MaximumBoundaryEvents, out var bounds, preparedMonsters: monsters);
            try
            {
                bool withdrawal = false, arrived = false;
                int authorizations = 0;
                while (!execution.IsTerminal)
                {
                    var step = execution.AdvanceCanonicalTrapBoundary(execution.NextDueTime().Value, candidate =>
                    {
                        Assert.That(withdrawal, Is.True);
                        Assert.That(candidate.OptionId, Is.EqualTo(snare));
                        authorizations++;
                        return active ? TrapAuthorization.Activated : TrapAuthorization.Unready;
                    }).Single();
                    if (step.Kind == RunStepKind.WithdrawalStarted) withdrawal = true;
                    if (step.Kind == RunStepKind.WithdrawalArrived) arrived = true;
                    Assert.That(step.Kind, Is.Not.EqualTo(RunStepKind.LootInteraction));
                }
                Assert.That(withdrawal, Is.True);
                Assert.That(authorizations, Is.EqualTo(1));
                Assert.That(arrived, Is.EqualTo(!active));
                var outcome = execution.TakeOutcome();
                Assert.That(outcome.Party.IsWiped, Is.EqualTo(active));
                Assert.That(outcome.EncounterEvents.Length, Is.EqualTo(active ? 1 : 0));
                Assert.That(ActualCombatMana.Measure(execution, outcome).DeathMana, Is.EqualTo(active ? 15m : 10m));
                Assert.That(outcome.LootExtractionSummary.ExtractedItemIds, Is.Empty);
                Assert.That(execution.TrapDecisions.Count, Is.LessThanOrEqualTo(bounds.Decisions));
            }
            finally { execution.Abandon(); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FloorTwoWithdrawalKeepsOccupancyAndIgnoresEarlierFloorEdits(bool waitForTransfer)
        {
            var inputs = PhaseFourTestSupport.AuthoredInputs((config, _) => PhaseSixA4Tests.ForceDescent(config, true));
            var fixture = PhaseSixA4Tests.Eligible(inputs);
            var writer = PhaseSixA4Tests.Writer(fixture);
            fixture.Accept(writer.SaveQaMana(fixture.ActivePath, fixture.FileSystem, fixture.Session, fixture.Runtime, true));
            string floorTwo = PhaseSixA4Tests.FloorTwo(fixture);
            const string skeleton = MvpDungeonPlacementIds.SkeletonOptionId;
            PhaseSixA4Tests.AddContent(fixture, 1, MvpDungeonPlacementIds.MonsterCategoryId, skeleton);
            fixture.Accept(writer.CommitFloorLifecycle(fixture.ActivePath, fixture.FileSystem, fixture.Session, fixture.Runtime,
                FloorLifecycleAction.Activate, floorTwo));
            var snapshot = PhaseSixA4Tests.Snapshot(fixture);
            snapshot.BindTraps(new CorridorContentAuthority(), new CorridorTrapPermission(2, 1));
            var rules = ActualLevelCombatRules.Load();
            var defender = rules.Resolve(skeleton, 20);
            // Class selection remains genuine. Prepare an elite attribution for the
            // captured roster purely to exercise the successor death arithmetic.
            int sequence = Enumerable.Range(1, 1000).First(candidate =>
            {
                var roster = RunPartyGenerator.Create(fixture.Configuration.PhaseFiveB, "run-" + candidate);
                return roster.Members.Count == 5 && roster.Members.Any(m => PreparedLevel(m) == 2) &&
                    roster.Members.All(m => rules.ResolveAttack(rules.Resolve(m.ClassId, PreparedLevel(m)),
                        skeleton, defender, defender.MaxHealth).Damage == 0);
            });
            var prepared = RunPartyGenerator.Create(fixture.Configuration.PhaseFiveB, "run-" + sequence)
                .Members.Select(PreparedLevel).ToArray();
            var monsters = new MonsterContinuityState(snapshot.MonsterStarts.Records.Select(m =>
                new MonsterContinuityRecord(m.AssignmentId, 20, defender.MaxHealth, false)).ToArray());
            var policy = LivingDungeonTwoFloorTests.Policy;
            var profile = LivingDungeonTwoFloorTests.Profile(fixture);
            var engine = new RunSimulationService(fixture.Configuration, PhaseSixA4Tests.Loot());
            var execution = engine.AdmitActualCombat(sequence, snapshot, policy.Timing, rules, profile,
                policy.MaximumBoundaryEvents, out var bounds, preparedLevels: prepared,
                preparedElite: Enumerable.Repeat(true, 5).ToArray(),
                preparedMonsters: monsters);
            try
            {
                while (true)
                {
                    execution.NextDueTime();
                    if (execution.AnnouncedAction == RunStepKind.FloorTransfer) break;
                    execution.AdvanceToNextEvent(execution.NextOrdinal);
                    Assert.That(execution.IsTerminal, Is.False);
                }
                if (waitForTransfer)
                {
                    long due = execution.NextDueTime().Value;
                    int blocker = sequence + 1;
                    execution.BlockTransfer(due, blocker);
                    Reopen();
                    Assert.That(execution.TransferWaiting, Is.True);
                    Assert.That(execution.OccupiedFloor, Is.EqualTo(snapshot.Floors[0].FloorInstanceId));
                    // Exercise the existing isolated vacancy-control seam with
                    // exact blocker, ordinal and time. The live writer stays inactive.
                    execution.ReleaseTransfer(due + 1, blocker, 1, due + 1);
                    Reopen();
                }
                Assert.That(execution.AdvanceToNextEvent(execution.NextOrdinal).Kind, Is.EqualTo(RunStepKind.FloorTransfer));
                Assert.That(execution.OccupiedFloor, Is.EqualTo(floorTwo));
                PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId);
                byte[] edited = fixture.Session.GetCurrentBytes();
                bool withdrawn = false;
                while (!execution.IsTerminal)
                {
                    var step = execution.AdvanceToNextEvent(execution.NextOrdinal);
                    Assert.That(execution.OccupiedFloor, Is.EqualTo(floorTwo));
                    if (step.Kind == RunStepKind.Terminal) continue;
                    Assert.That(step.FloorIndex, Is.EqualTo(1));
                    if (step.Kind != RunStepKind.WithdrawalArrived) continue;
                    withdrawn = true;
                    Reopen();
                }
                Assert.That(withdrawn, Is.True);
                var outcome = execution.TakeOutcome();
                Assert.That(outcome.ReasonKey, Is.EqualTo(RunSimulationService.IneffectiveCombatReasonKey));
                Assert.That(outcome.FloorTransitions.Length, Is.EqualTo(1));
                Assert.That(outcome.FloorTransitions[0].CurrentFloorInstanceId, Is.EqualTo(snapshot.Floors[0].FloorInstanceId));
                var learned = FloorKnowledgeLearning.Propose(snapshot, outcome);
                Assert.That(learned.Records.Select(r => r.FloorInstanceId), Does.Not.Contain(floorTwo));
                Assert.That(execution.NextOrdinal, Is.LessThanOrEqualTo(bounds.ScheduledEvents));
                Assert.That(outcome.CombatWork, Is.LessThanOrEqualTo(bounds.CombatWork));
                var fatalities = outcome.Party.Members.Where(m => !m.IsActive).ToArray();
                Assert.That(fatalities.Any(m => m.Level == 2), Is.True);
                Assert.That(ActualCombatMana.Measure(execution, outcome).DeathMana,
                    Is.EqualTo(12.5m * fatalities.Sum(m => m.Level)));
                CollectionAssert.AreEqual(edited, fixture.Session.GetCurrentBytes());
            }
            finally { execution.Abandon(); }

            void Reopen()
            {
                var checkpoint = execution.ExportCheckpoint(profile.Checkpoints);
                var restored = engine.RestoreActualCombat(checkpoint.GetBytes(), checkpoint.Identity,
                    checkpoint.StartIdentity, checkpoint.NextOrdinal, profile.Checkpoints);
                Assert.That(restored.IsValid, Is.True, restored.FailureReason);
                CollectionAssert.AreEqual(execution.PrefixDigest, restored.Execution.PrefixDigest);
                execution.Abandon();
                execution = restored.Execution;
            }
        }

        private static int PreparedLevel(RunPartyMember member) => member.ClassId == "adventurer.class.warrior" ? 2 : 1;
    }
}
#endif
