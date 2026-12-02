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
    public sealed class ActualLevelCombatTests
    {
        [Test]
        public void SourceProfilesResolveAllFiveCheckpointsAndKeepEntitlementsSeparate()
        {
            var rules = ActualLevelCombatRules.Load();
            Assert.That(rules.ProfileIds.Count(), Is.EqualTo(28));
            foreach (string id in rules.ProfileIds)
                foreach (int level in new[] { 1, 5, 10, 15, 20 })
                    Assert.That(rules.Resolve(id, level).MaxHealth, Is.Positive);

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
        public void WithdrawnPartyRetracesAdmittedRouteAndReplaysWithAuthenticReceipts()
        {
            var rules = ActualLevelCombatRules.Load();
            var fixture = PhaseSixA4Tests.Eligible(PhaseFourTestSupport.AuthoredInputs());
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
