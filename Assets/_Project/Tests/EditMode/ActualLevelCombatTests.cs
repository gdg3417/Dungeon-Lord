#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class ActualLevelCombatTests
    {
        [Test]
        public void SourceProfilesResolveAllFiveCheckpointsAndKeepEntitlementsSeparate()
        {
            var rules = ActualLevelCombatRules.Load();
            Assert.That(rules.ProfileIds.Count(), Is.EqualTo(28));
            var resolved = new System.Text.StringBuilder();
            foreach (string id in rules.ProfileIds)
                foreach (int level in new[] { 1, 5, 10, 15, 20 })
                {
                    var stats = rules.Resolve(id, level);
                    var numbers = stats.Attributes.Concat(new[] { stats.MaxHealth, stats.Attack, stats.Initiative,
                        stats.PhysicalDefense, stats.MagicalDefense });
                    resolved.Append(id).Append('|').Append(level).Append('|')
                        .Append(string.Join(",", numbers)).Append('\n');
                }
            // SHA-256 of the original combat workbook’s 140 canonical Curves rows,
            // with attributes/attack/initiative/defenses expressed in integer tenths.
            Assert.That(RunCheckpointCodec.Identity(System.Text.Encoding.UTF8.GetBytes(resolved.ToString())),
                Is.EqualTo("bd8151414c52a0ccbe5ff9cbb096c95b3e608150049f4eb72e784c5a3ccd2f3e"));

            var goblinOne = rules.Resolve(MvpDungeonPlacementIds.GoblinOptionId, 1);
            var goblinFive = rules.Resolve(MvpDungeonPlacementIds.GoblinOptionId, 5);
            var warrior = rules.Resolve("adventurer.class.warrior", 1);
            Assert.That((goblinOne.MaxHealth, goblinOne.Attack), Is.EqualTo((8, 21)));
            Assert.That((goblinFive.MaxHealth, goblinFive.Attack), Is.EqualTo((11, 33)));
            Assert.That(rules.ResolveAttack(goblinOne, "adventurer.class.warrior", warrior, 10).Damage, Is.EqualTo(1));
            Assert.That(rules.ResolveAttack(goblinFive, "adventurer.class.warrior", warrior, 10).Damage, Is.EqualTo(2));
            Assert.Throws<ArgumentException>(() => rules.Resolve("combat.profile.monster.wight_lord", 1, requireEnabled: true));
            Assert.Throws<ArgumentException>(() => rules.Resolve(MvpDungeonPlacementIds.GoblinOptionId, 21));
        }

        [Test]
        public void OrdinaryLevelOneAdmissionsFinishWithinTheProvedStarterBounds()
        {
            var fixture = PhaseSixA4Tests.Eligible(PhaseFourTestSupport.AuthoredInputs(null));
            fixture.Accept(PhaseSixA4Tests.Writer(fixture).SaveQaMana(fixture.ActivePath, fixture.FileSystem,
                fixture.Session, fixture.Runtime, true));
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId);
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId);
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SnareTrapOptionId);
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.HiddenCacheOptionId);
            var snapshot = PhaseSixA4Tests.Snapshot(fixture);
            snapshot.BindTraps(new CorridorContentAuthority(), new CorridorTrapPermission(2, 1));
            var rules = ActualLevelCombatRules.Load();
            var engine = new RunSimulationService(fixture.Configuration, PhaseSixA4Tests.Loot());
            var policy = LivingDungeonTwoFloorTests.Policy;
            var profile = LivingDungeonTwoFloorTests.Profile(fixture);
            byte[] before = fixture.Session.GetCurrentBytes();
            long peakWork = 0, peakBytes = 0, peakEvents = 0;
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            for (int sequence = 1; sequence <= 12; sequence++)
            {
                var execution = engine.AdmitActualCombat(sequence, snapshot, policy.Timing, rules, profile,
                    policy.MaximumBoundaryEvents, out var bounds);
                try
                {
                    Assert.That(execution.Party.Members.All(m => m.Level == 1), Is.True);
                    while (!execution.IsTerminal)
                        execution.AdvanceCanonicalTrapBoundary(execution.NextDueTime().Value, _ => TrapAuthorization.Activated);
                    var outcome = execution.TakeOutcome();
                    Assert.That(outcome.CombatEvents.Count(e => e.TypedAttack != null), Is.Positive);
                    Assert.That(execution.NextOrdinal, Is.LessThanOrEqualTo(bounds.ScheduledEvents));
                    Assert.That(outcome.CombatWork, Is.LessThanOrEqualTo(bounds.CombatWork));
                    byte[] checkpoint = execution.ExportCheckpoint(profile.Checkpoints).GetBytes();
                    Assert.That(checkpoint.LongLength, Is.LessThanOrEqualTo(bounds.Bytes));
                    peakWork = Math.Max(peakWork, outcome.CombatWork);
                    peakBytes = Math.Max(peakBytes, checkpoint.LongLength);
                    peakEvents = Math.Max(peakEvents, execution.NextOrdinal);
                }
                finally { execution.Abandon(); }
            }
            CollectionAssert.AreEqual(before, fixture.Session.GetCurrentBytes());
            TestContext.WriteLine($"12 ordinary runs in {stopwatch.Elapsed.TotalMilliseconds:F1} ms. " +
                $"Peak {peakEvents} event boundaries, {peakWork} combat work, {peakBytes} checkpoint bytes.");
        }

        [Test]
        public void ActualConditionsAndSelectedRosterAreTheOnlyStartUsedByReplay()
        {
            var fixture = PhaseSixA4Tests.Eligible(PhaseFourTestSupport.AuthoredInputs(null));
            fixture.Accept(PhaseSixA4Tests.Writer(fixture).SaveQaMana(fixture.ActivePath, fixture.FileSystem,
                fixture.Session, fixture.Runtime, true));
            string goblin = MvpDungeonPlacementIds.GoblinOptionId, skeleton = MvpDungeonPlacementIds.SkeletonOptionId;
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, goblin);
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, skeleton);
            var rules = ActualLevelCombatRules.Load();
            byte[] before = fixture.Session.GetCurrentBytes();
            var owned = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(before, fixture.Context);
            var starts = new MonsterContinuityState(MonsterContinuity.Owned(owned.State).OrderBy(value => value.Id, StringComparer.Ordinal)
                .Select(value => new MonsterContinuityRecord(value.Id, 5,
                    rules.Resolve(value.Option, 5).MaxHealth - 1, false)).ToArray());
            var snapshot = ActiveFloorRunSnapshot.Create(owned, fixture.Production, fixture.Configuration, fixture.Profile.Canonical,
                fixture.Context.RecoveryInputs.Loot, null, fixture.Runtime, RunPostureResolver.BalancedId,
                new CorridorTrapPermission(2, 1), actualMonsterStarts: starts);
            Assert.That(snapshot.MonsterStartLevel, Is.Zero);
            Assert.That(snapshot.MonsterStarts.Records.All(record => record.Level == 5), Is.True);

            const int sequence = 1;
            const string runId = "run-1";
            var config = fixture.Configuration.PhaseFiveB;
            var ordinary = RunPartyGenerator.Create(config, runId);
            string intelligence = config.IntelligenceBands.First(profile => profile.Id != ordinary.IntelligenceId).Id;
            var members = ordinary.Members.Select((member, i) => new ActualAdmittedMember(CombatC0Kernel.MemberId(runId, i),
                config.Classes.First(profile => profile.ClassId != member.ClassId).ClassId,
                config.Behaviors.First(profile => profile.Id != member.BehaviorProfileId).Id,
                i == 0 ? 5 : i == 1 ? 2 : 1, i == 1)).ToArray();
            var selected = new ActualAdmittedRoster(config.PartyRuleSourceId, ordinary.DeterministicSeed, intelligence, members);
            var policy = LivingDungeonTwoFloorTests.Policy;
            var profile = LivingDungeonTwoFloorTests.Profile(fixture);
            var engine = new RunSimulationService(fixture.Configuration, PhaseSixA4Tests.Loot());
            Assert.Throws<ArgumentException>(() => engine.StartTimedCombatSnapshot(sequence, snapshot, policy.Timing));
            var execution = engine.AdmitActualCombat(sequence, snapshot, policy.Timing, rules, profile,
                policy.MaximumBoundaryEvents, out var bounds, selectedRoster: selected);
            RunExecution reopened = null;
            try
            {
                var defenders = execution.Combat.Kernel.InspectMonsters();
                Assert.That(defenders.Length, Is.EqualTo(2));
                foreach (var defender in defenders)
                {
                    Assert.That(defender.MaxHealth, Is.EqualTo(rules.Resolve(defender.OptionId, 5).MaxHealth));
                    Assert.That(defender.InitialHealth, Is.EqualTo(defender.MaxHealth - 1));
                }
                var checkpoint = execution.ExportCheckpoint(profile.Checkpoints);
                var restored = engine.RestoreActualCombat(checkpoint.GetBytes(), checkpoint.Identity,
                    checkpoint.StartIdentity, checkpoint.NextOrdinal, profile.Checkpoints);
                Assert.That(restored.IsValid, Is.True, restored.FailureReason);
                reopened = restored.Execution;
                Assert.That(reopened.Party.IntelligenceId, Is.EqualTo(intelligence));
                Assert.That(reopened.Party.Members.Select(member => (member.ClassId, member.BehaviorProfileId, member.Level, member.IsElite)),
                    Is.EqualTo(members.Select(member => (member.ClassId, member.BehaviorId, member.Level, member.Elite))));
                Assert.That(reopened.Party.Members.Select(member => member.MaxHealth),
                    Is.EqualTo(members.Select(member => rules.Resolve(member.ClassId, member.Level).MaxHealth)));
                Assert.That(reopened.Snapshot.MonsterStarts.Records.Select(record => (record.AssignmentId, record.Level, record.Health)),
                    Is.EqualTo(starts.Records.Select(record => (record.AssignmentId, record.Level, record.Health))));
                foreach (var run in new[] { execution, reopened })
                    while (!run.IsTerminal)
                        run.AdvanceCanonicalTrapBoundary(run.NextDueTime().Value, _ => TrapAuthorization.Activated);
                CollectionAssert.AreEqual(execution.ExportCheckpoint(profile.Checkpoints).GetBytes(),
                    reopened.ExportCheckpoint(profile.Checkpoints).GetBytes());
                var outcome = execution.TakeOutcome();
                Assert.That(outcome.CombatEvents.Count(combat => combat.TypedAttack != null), Is.Positive);
                var defenderIds = defenders.Select(defender => CombatC0Kernel.MonsterId(execution.Party, defender.AssignmentId));
                var eligibleGroups = outcome.CombatEvents.Where(combat =>
                    combat.Kind == CombatC0EventKind.Eligibility && combat.Reason == CombatC0Reason.Legal)
                    .GroupBy(combat => combat.EncounterId);
                Assert.That(eligibleGroups.Any(group => defenderIds.All(id =>
                    group.Any(combat => combat.ActorId == id || combat.TargetId == id))), Is.True);
                Assert.That(execution.NextOrdinal, Is.LessThanOrEqualTo(bounds.ScheduledEvents));
                CollectionAssert.AreEqual(before, fixture.Session.GetCurrentBytes());
            }
            finally { reopened?.Abandon(); execution.Abandon(); }
        }

        [TestCase("entrance")]
        [TestCase("movement")]
        [TestCase("member")]
        public void StructurallyInvalidSuccessorStartsFailWithoutAHashMismatch(string fault)
        {
            var fixture = PhaseSixA4Tests.Eligible(PhaseFourTestSupport.AuthoredInputs(null));
            var snapshot = PhaseSixA4Tests.Snapshot(fixture);
            snapshot.BindTraps(new CorridorContentAuthority(), new CorridorTrapPermission(2, 1));
            var rules = ActualLevelCombatRules.Load();
            var policy = LivingDungeonTwoFloorTests.Policy;
            var profile = LivingDungeonTwoFloorTests.Profile(fixture);
            var seeded = RunPartyGenerator.Create(fixture.Configuration.PhaseFiveB, "run-1");
            var roster = ActualAdmittedRoster.FromSelection(seeded, null, null);
            var entrances = snapshot.Floors.Select(floor => floor.EntranceSocket).ToArray();
            if (fault == "entrance")
                entrances[0] = new TileCoordinate(entrances[0].X + 1, entrances[0].Y);
            if (fault == "member")
                roster = new ActualAdmittedRoster(roster.RuleSourceId, roster.Seed, roster.IntelligenceId,
                    roster.Members.Reverse());
            var admission = new ActualCombatAdmission(rules, roster, entrances);
            byte[] input = admission.Capture(1, snapshot, policy.Timing);
            if (fault == "movement") input = BreakCapturedConnection(input);
            var rejected = Assert.Throws<InvalidDataException>(() => ActualCombatAdmission.Recreate(input, profile.Checkpoints));
            Assert.That(rejected.Message, Is.EqualTo(fault == "entrance" ? "run.withdrawal.invalid_path" : "run.checkpoint.invalid_inputs"));
        }

        private static byte[] BreakCapturedConnection(byte[] input)
        {
            using var reader = new BinaryReader(new MemoryStream(input));
            reader.ReadInt32();
            RunCheckpointCodec.Text(reader);
            RunCheckpointCodec.Text(reader);
            reader.ReadInt32();
            CombatStartCapture.ReadTiming(reader);
            for (int i = 0; i < 7; i++) RunCheckpointCodec.Text(reader);
            reader.ReadInt64();
            reader.ReadInt32();
            RunCheckpointCodec.Text(reader);
            reader.ReadInt32();
            for (int i = 0; i < 3; i++) RunCheckpointCodec.Text(reader);
            int start = (int)reader.BaseStream.Position;
            var connections = JsonUtility.FromJson<RunConnectionSnapshot>(RunCheckpointCodec.Text(reader));
            int end = (int)reader.BaseStream.Position;
            var path = connections.Required[0].Path;
            path[1] = path[0];
            return RunCheckpointCodec.Bytes(writer => {
                writer.Write(input, 0, start);
                RunCheckpointCodec.Text(writer, JsonUtility.ToJson(connections));
                writer.Write(input, end, input.Length - end);
            });
        }

        [Test]
        public void WithdrawnPartyRetracesAdmittedRouteAndReplaysWithAuthenticReceipts()
        {
            var rules = ActualLevelCombatRules.Load();
            var fixture = PhaseSixA4Tests.Eligible(PhaseFourTestSupport.AuthoredInputs(null));
            fixture.Accept(PhaseSixA4Tests.Writer(fixture).SaveQaMana(fixture.ActivePath, fixture.FileSystem,
                fixture.Session, fixture.Runtime, true));
            const string skeleton = MvpDungeonPlacementIds.SkeletonOptionId;
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, skeleton);
            var snapshot = PhaseSixA4Tests.Snapshot(fixture);
            snapshot.BindTraps(new CorridorContentAuthority(), new CorridorTrapPermission(2, 1));
            var policy = LivingDungeonTwoFloorTests.Policy;
            var profile = LivingDungeonTwoFloorTests.Profile(fixture);
            var engine = new RunSimulationService(fixture.Configuration, PhaseSixA4Tests.Loot());
            var defender = rules.Resolve(skeleton, 20);
            int sequence = Enumerable.Range(1, 1000).First(candidate =>
            {
                var party = RunPartyGenerator.Create(fixture.Configuration.PhaseFiveB, "run-" + candidate);
                return party.Members.Count >= 4 && party.Members.All(m =>
                    rules.ResolveAttack(rules.Resolve(m.ClassId, 1), skeleton, defender, defender.MaxHealth).Damage == 0);
            });
            var monsters = new MonsterContinuityState(snapshot.MonsterStarts.Records.Select(m =>
                new MonsterContinuityRecord(m.AssignmentId, 20, defender.MaxHealth, false)).ToArray());
            var before = fixture.Session.GetCurrentBytes();
            var execution = engine.AdmitActualCombat(sequence, snapshot.WithActualMonsterStarts(monsters),
                policy.Timing, rules, profile, policy.MaximumBoundaryEvents, out var bounds);
            var steps = new System.Collections.Generic.List<RunStep>();
            try
            {
                while (!execution.IsTerminal)
                {
                    var step = execution.AdvanceToNextEvent(execution.NextOrdinal);
                    steps.Add(step);
                    if (step.Kind != RunStepKind.WithdrawalStarted) continue;
                    var checkpoint = execution.ExportCheckpoint(profile.Checkpoints);
                    var restored = engine.RestoreActualCombat(checkpoint.GetBytes(), checkpoint.Identity,
                        checkpoint.StartIdentity, checkpoint.NextOrdinal, profile.Checkpoints, presentation: true);
                    Assert.That(restored.IsValid, Is.True, restored.FailureReason);
                    Assert.That(engine.RestoreCheckpoint(checkpoint.GetBytes(), checkpoint.Identity, checkpoint.StartIdentity,
                        checkpoint.NextOrdinal, profile.Checkpoints).IsValid, Is.False);
                    byte[] damaged = checkpoint.GetBytes();
                    damaged[damaged.Length - 1] ^= 1;
                    Assert.That(engine.RestoreActualCombat(damaged, checkpoint.Identity, checkpoint.StartIdentity,
                        checkpoint.NextOrdinal, profile.Checkpoints).IsValid, Is.False);
                    execution.Abandon();
                    execution = restored.Execution;
                }
                int start = steps.FindIndex(s => s.Kind == RunStepKind.WithdrawalStarted);
                int end = steps.FindIndex(s => s.Kind == RunStepKind.WithdrawalArrived);
                Assert.That(start, Is.GreaterThanOrEqualTo(0));
                Assert.That(end, Is.GreaterThan(start));
                var returnEdges = steps.Skip(start + 1).Take(end - start - 1).Where(s => s.Kind == RunStepKind.Movement).ToArray();
                Assert.That(returnEdges.Length, Is.Positive);
                Assert.That(steps[end].LogicalTime - steps[start].LogicalTime, Is.EqualTo(returnEdges.Length * policy.Timing.UnitsPerTileEdge));
                Assert.That(execution.NextOrdinal, Is.LessThanOrEqualTo(bounds.ScheduledEvents));
                var outcome = execution.TakeOutcome();
                Assert.That(outcome.ReasonKey, Is.EqualTo(RunSimulationService.IneffectiveCombatReasonKey));
                Assert.That(outcome.RoomResolutions.Last().Cleared, Is.False);
                Assert.That(outcome.CombatEvents.Where(a => a.TypedAttack != null).Max(a => a.Round), Is.EqualTo(3));
                Assert.That(outcome.CombatEvents.Any(a => a.TypedAttack != null && a.Damage == 0), Is.True);
                var mana = ActualCombatMana.Measure(execution, outcome);
                Assert.That(mana.AdventurerSpill, Is.Positive);
                Assert.That(mana.MonsterSpill, Is.Positive);
                Assert.That(mana.DeathMana, Is.EqualTo(5 * outcome.Party.Members.Count(m => !m.IsActive)));
                Assert.That(execution.ExportCheckpoint(profile.Checkpoints).GetBytes().LongLength, Is.LessThanOrEqualTo(bounds.Bytes));
                CollectionAssert.AreEqual(before, fixture.Session.GetCurrentBytes());
                TestContext.WriteLine($"Steps {execution.NextOrdinal}/{bounds.ScheduledEvents}, combat work {outcome.CombatWork}/{bounds.CombatWork}, combat events {outcome.CombatEvents.Length}/{bounds.CombatEvents}, bytes {execution.ExportCheckpoint(profile.Checkpoints).GetBytes().Length}/{bounds.Bytes}");
            }
            finally { execution.Abandon(); }
        }
    }
}
#endif
