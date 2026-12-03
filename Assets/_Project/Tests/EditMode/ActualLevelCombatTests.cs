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
            Assert.Throws<ArgumentException>(() => rules.Resolve("combat.profile.monster.boneguard", 1, requireEnabled: true));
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
            var execution = engine.AdmitActualCombat(sequence, snapshot, policy.Timing, rules, profile,
                policy.MaximumBoundaryEvents, out var bounds, preparedMonsters: monsters);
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
