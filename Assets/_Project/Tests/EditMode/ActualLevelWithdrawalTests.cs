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
    public class ActualLevelWithdrawalTests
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
            var actualSnapshot = snapshot.WithActualMonsterStarts(monsters);
            var execution = engine.AdmitActualCombat(sequence, actualSnapshot,
                policy.Timing, rules, profile, policy.MaximumBoundaryEvents, out var bounds);
            RunExecution uninterrupted = null;
            int restorations = 0;
            try
            {
                uninterrupted = engine.AdmitActualCombat(sequence, actualSnapshot,
                    policy.Timing, rules, profile, policy.MaximumBoundaryEvents, out _);
                var authorization = active ? TrapAuthorization.Activated : TrapAuthorization.Unready;
                while (!uninterrupted.IsTerminal)
                    uninterrupted.AdvanceCanonicalTrapBoundary(uninterrupted.NextDueTime().Value, _ => authorization);
                uninterrupted.TakeOutcome();

                bool withdrawal = false, arrived = false;
                int authorizations = 0;
                while (!execution.IsTerminal)
                {
                    long due = execution.NextDueTime().Value;
                    if (execution.AnnouncedAction == RunStepKind.TrapTrigger)
                    {
                        Assert.That(execution.TrapDecisions, Is.Empty);
                        Reopen();
                        Assert.That(execution.NextDueTime(), Is.EqualTo(due));
                        Assert.That(execution.AnnouncedAction, Is.EqualTo(RunStepKind.TrapTrigger));
                    }
                    var step = execution.AdvanceCanonicalTrapBoundary(due, candidate =>
                    {
                        Assert.That(withdrawal, Is.True);
                        Assert.That(candidate.OptionId, Is.EqualTo(snare));
                        authorizations++;
                        return authorization;
                    }).Single();
                    if (step.Kind == RunStepKind.WithdrawalStarted) withdrawal = true;
                    if (step.Kind == RunStepKind.WithdrawalArrived) arrived = true;
                    if (step.Kind == RunStepKind.TrapTrigger)
                    {
                        Assert.That(step.Encounter != null, Is.EqualTo(active));
                        Assert.That(execution.TrapDecisions, Has.Count.EqualTo(1));
                        Reopen();
                        Assert.That(execution.TrapDecisions, Has.Count.EqualTo(1));
                    }
                    Assert.That(step.Kind, Is.Not.EqualTo(RunStepKind.LootInteraction));
                }
                Assert.That(withdrawal, Is.True);
                Assert.That(authorizations, Is.EqualTo(1));
                Assert.That(restorations, Is.EqualTo(2));
                Assert.That(arrived, Is.EqualTo(!active));
                var outcome = execution.TakeOutcome();
                Assert.That(outcome.Party.IsWiped, Is.EqualTo(active));
                Assert.That(outcome.Party.Members.Where(member => member.IsActive).Select(member => member.ClassId),
                    Is.EqualTo(active ? Array.Empty<string>() : new[] { "adventurer.class.cleric" }));
                Assert.That(outcome.EncounterEvents.Length, Is.EqualTo(active ? 1 : 0));
                Assert.That(ActualCombatMana.Measure(execution, outcome).DeathMana, Is.EqualTo(active ? 15m : 10m));
                Assert.That(outcome.LootExtractionSummary.ExtractedItemIds, Is.Empty);
                Assert.That(execution.TrapDecisions.Count, Is.LessThanOrEqualTo(bounds.Decisions));
                CollectionAssert.AreEqual(uninterrupted.ExportCheckpoint(profile.Checkpoints).GetBytes(),
                    execution.ExportCheckpoint(profile.Checkpoints).GetBytes());
            }
            finally { uninterrupted?.Abandon(); execution.Abandon(); }

            void Reopen()
            {
                var checkpoint = execution.ExportCheckpoint(profile.Checkpoints);
                var restored = engine.RestoreActualCombat(checkpoint.GetBytes(), checkpoint.Identity,
                    checkpoint.StartIdentity, checkpoint.NextOrdinal, profile.Checkpoints);
                Assert.That(restored.IsValid, Is.True, restored.FailureReason);
                CollectionAssert.AreEqual(execution.PrefixDigest, restored.Execution.PrefixDigest);
                execution.Abandon();
                execution = restored.Execution;
                restorations++;
            }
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
            var execution = engine.AdmitActualCombat(sequence, snapshot.WithActualMonsterStarts(monsters), policy.Timing, rules, profile,
                policy.MaximumBoundaryEvents, out var bounds, preparedLevels: prepared,
                preparedElite: Enumerable.Repeat(true, 5).ToArray());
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

        [Test]
        public void BentReturnRetracesRotatedRoomsAndOmitsCompletedOptionalDetour()
        {
            var inputs = PhaseFourTestSupport.AuthoredInputs((config, _) => {
                PhaseSixA4Tests.ForceDescent(config, true);
                config.PhaseFiveB.BranchDecision.SkipThreshold = -1;
                config.PhaseFiveB.BranchDecision.EnterThreshold = -.9;
                foreach (var profile in config.PhaseFiveB.BranchDecision.ProfileMinimums) profile.MinimumSurvivability = 0;
            });
            var fixture = LivingDungeonTwoFloorTests.CreateAmendmentAOwnerFloorTwo(100, inputs, rotateFirstRoom: true);
            var floor = fixture.State.Floors.Single(value => value.FloorIndex == 1);
            fixture.Runtime.completedResearch.ProjectIds = fixture.Runtime.completedResearch.ProjectIds
                .Concat(new[] { BasicBranchingResearchAuthority.ResearchId }).Distinct()
                .OrderBy(id => id, StringComparer.Ordinal).ToArray();
            var first = floor.Layout.Rooms.Single(room => room.Anchor.Equals(new TileCoordinate(2, 5)));
            var last = floor.Layout.Rooms.Single(room => room.Anchor.Equals(new TileCoordinate(7, 5)));
            var origin = floor.Layout.Nodes.Single(node => node.RoomInstanceId == first.RoomInstanceId);
            var branch = OptionalBranchStructuralEditService.PreviewConstruction(fixture.State,
                new OptionalBranchConstructionRequest { FloorInstanceId = floor.FloorInstanceId, OriginNodeId = origin.NodeId,
                    OriginConnectionPointId = "south", CorridorLength = 2 }, fixture.Runtime.completedResearch,
                fixture.BranchingResearch, fixture.Production, fixture.Configuration, fixture.Profile.Canonical);
            Assert.That(branch.IsSpatiallyValid, Is.True, string.Join(",", branch.ReasonCodes));
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.ConstructBranch(branch)));
            var edge = fixture.State.Floors.Single(value => value.FloorIndex == 1).Layout.Edges
                .Single(link => link.Classification == RouteClassification.Optional);
            var branchTile = edge.AuthoredGeometry?.Passage.Last() ?? edge.Footprint.OccupiedTiles.First();
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.PlaceCorridor(MvpDungeonPlacementIds.LootNodeCategoryId,
                MvpDungeonPlacementIds.HiddenCacheOptionId, floor.FloorInstanceId, edge.OptionalBranchId, branchTile)));
            const string skeleton = MvpDungeonPlacementIds.SkeletonOptionId;
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.MonsterCategoryId,
                skeleton, last.RoomInstanceId, floor.FloorInstanceId, new TileCoordinate(1, 2))));
            var snapshot = PhaseSixA4Tests.Snapshot(fixture);
            snapshot.BindTraps(new CorridorContentAuthority(), new CorridorTrapPermission(2, 1));
            var rules = ActualLevelCombatRules.Load();
            var defending = new MonsterContinuityState(snapshot.MonsterStarts.Records.Zip(snapshot.MonsterStartOptions,
                (start, option) => option == skeleton
                    ? new MonsterContinuityRecord(start.AssignmentId, 20, rules.Resolve(skeleton, 20).MaxHealth, false)
                    : new MonsterContinuityRecord(start.AssignmentId, 1, 0, true)).ToArray());
            const int sequence = 1;
            const string ranger = "adventurer.class.ranger";
            var configParty = fixture.Configuration.PhaseFiveB;
            var ordinary = RunPartyGenerator.Create(configParty, "run-1");
            var selected = new ActualAdmittedRoster(configParty.PartyRuleSourceId, ordinary.DeterministicSeed, ordinary.IntelligenceId,
                Enumerable.Range(0, 5).Select(i => new ActualAdmittedMember(CombatC0Kernel.MemberId("run-1", i),
                    ranger, configParty.Behaviors[0].Id, 1, false)));
            var policy = LivingDungeonTwoFloorTests.Policy;
            var profile = LivingDungeonTwoFloorTests.Profile(fixture);
            var engine = new RunSimulationService(fixture.Configuration, PhaseSixA4Tests.Loot());
            byte[] original = fixture.Session.GetCurrentBytes();
            var execution = engine.AdmitActualCombat(sequence, snapshot.WithActualMonsterStarts(defending), policy.Timing,
                rules, profile, policy.MaximumBoundaryEvents, out var bounds, selectedRoster: selected);
            var steps = new System.Collections.Generic.List<RunStep>();
            try
            {
                while (!execution.IsTerminal)
                    steps.Add(execution.AdvanceToNextEvent(execution.NextOrdinal));
                int started = steps.FindIndex(step => step.Kind == RunStepKind.WithdrawalStarted);
                int arrived = steps.FindIndex(step => step.Kind == RunStepKind.WithdrawalArrived);
                Assert.That(started, Is.GreaterThan(0));
                Assert.That(arrived, Is.GreaterThan(started));
                Assert.That(steps[started].RoomId, Is.EqualTo(last.RoomInstanceId));
                Assert.That(steps[arrived].Position, Is.EqualTo(new TileCoordinate(2, 1)));
                var outward = steps.Take(started).ToArray();
                var continuation = steps.Skip(started + 1).Take(arrived - started - 1).ToArray();
                var interruptedRoom = continuation.First();
                Assert.That(interruptedRoom.Kind, Is.EqualTo(RunStepKind.RoomComplete));
                Assert.That(interruptedRoom.RoomId, Is.EqualTo(last.RoomInstanceId));
                Assert.That(interruptedRoom.LogicalTime, Is.EqualTo(steps[started].LogicalTime));
                var back = continuation.Skip(1).ToArray();
                TestContext.WriteLine(string.Join(" | ", back.Select(step =>
                    $"{step.Kind} {step.FloorIndex} {step.RoomId} {step.AssignmentId} ({step.Position.X},{step.Position.Y})")));
                Assert.That(outward.Count(step => step.Kind == RunStepKind.BranchReturn), Is.EqualTo(1));
                Assert.That(back.All(step => step.Kind == RunStepKind.Movement && step.FloorIndex == 1), Is.True);
                Assert.That(back.Any(step => step.AssignmentId == edge.OptionalBranchId), Is.False);
                Assert.That(back.Last(step => step.PositionSpace == RunPositionSpace.RoomLocal && step.RoomId == first.RoomInstanceId).Position,
                    Is.EqualTo(new TileCoordinate(2, 1)));
                var entranceLink = floor.Layout.Edges.Single(link => link.SourceNodeId ==
                    floor.Layout.Nodes.Single(node => node.Kind == FloorRouteNodeKind.Entrance).NodeId);
                Assert.That(back.Where(step => step.AssignmentId == entranceLink.EdgeId).Select(step => step.Position),
                    Is.EqualTo(new[] { new TileCoordinate(3, 4), new TileCoordinate(3, 3), new TileCoordinate(3, 2),
                        new TileCoordinate(2, 2), new TileCoordinate(2, 1) }));
                Assert.That(steps[arrived].LogicalTime - steps[started].LogicalTime,
                    Is.EqualTo(back.Length * policy.Timing.UnitsPerTileEdge));
                var result = execution.TakeOutcome();
                Assert.That(result.BranchOutcomes.Single().GeneratedLootValue, Is.Positive);
                int branchLoot = steps.FindIndex(step => step.Kind == RunStepKind.LootInteraction &&
                    step.FloorIndex == 1 && step.PositionSpace == RunPositionSpace.Floor && step.Position.Equals(branchTile));
                Assert.That(branchLoot, Is.InRange(1, started - 1));
                Assert.That(steps[branchLoot].CarriedLootValueAfter - steps[branchLoot - 1].CarriedLootValueAfter,
                    Is.EqualTo(result.BranchOutcomes.Single().GeneratedLootValue));
                Assert.That(steps[arrived].CarriedLootValueAfter, Is.EqualTo(steps[started].CarriedLootValueAfter));
                var extraction = result.LootExtractionSummary;
                Assert.That(extraction.TotalExtractedWorldValue, Is.Positive);
                CollectionAssert.AreEquivalent(result.LootSummary.GeneratedItemIds,
                    extraction.ExtractedItemIds.Concat(extraction.LostItemIds));
                Assert.That(result.RoomResolutions.Last().Cleared, Is.False);
                Assert.That(result.ReasonKey, Is.EqualTo(RunSimulationService.IneffectiveCombatReasonKey));
                Assert.That(result.CombatWork, Is.LessThanOrEqualTo(bounds.CombatWork));
                Assert.That(execution.NextOrdinal, Is.LessThanOrEqualTo(bounds.ScheduledEvents));
                var checkpoint = execution.ExportCheckpoint(profile.Checkpoints);
                Assert.That(checkpoint.GetBytes().LongLength, Is.LessThanOrEqualTo(bounds.Bytes));
                var replay = engine.RestoreActualCombat(checkpoint.GetBytes(), checkpoint.Identity, checkpoint.StartIdentity,
                    checkpoint.NextOrdinal, profile.Checkpoints);
                Assert.That(replay.IsValid, Is.True, replay.FailureReason);
                replay.Execution.Abandon();
                CollectionAssert.AreEqual(original, fixture.Session.GetCurrentBytes());
                TestContext.WriteLine($"Multi-room withdrawal: {back.Length} return edges, {execution.NextOrdinal}/{bounds.ScheduledEvents} total events, " +
                    $"{result.CombatWork}/{bounds.CombatWork} combat work, {checkpoint.GetBytes().LongLength}/{bounds.Bytes} checkpoint bytes.");
                TestContext.WriteLine($"Branch generated {result.BranchOutcomes.Single().GeneratedLootValue}, " +
                    $"party carried {steps[arrived].CarriedLootValueAfter} into the entrance and extracted {extraction.TotalExtractedWorldValue}.");
            }
            finally { execution.Abandon(); }
        }

        private static int PreparedLevel(RunPartyMember member) => member.ClassId == "adventurer.class.warrior" ? 2 : 1;
    }
}
#endif
