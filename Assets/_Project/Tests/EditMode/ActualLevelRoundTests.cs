#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class ActualLevelRoundTests
    {
        [TestCase(false, 3)]
        [TestCase(true, 4)]
        public void OnlyCompleteIneffectiveRoundsCountAgainstAnAbsorbingDefender(bool earlierDamage, int rounds)
        {
            var rules = ActualLevelCombatRules.Load();
            var config = PhaseFiveBTestConfig.Create();
            const string ranger = "adventurer.class.ranger";
            var profile = config.Classes.Single(c => c.ClassId == ranger);
            var members = Enumerable.Range(0, 3).Select(i =>
                new RunPartyMember(i, profile, config.Behaviors[0], 1, stats: rules.Resolve(ranger, 1))).ToArray();
            var party = new RunParty("test.actual-level.rounds", config.PartyRuleSourceId, 0, members,
                members.Select(_ => config.Behaviors[0]).ToArray(), config.IntelligenceBands[0]);
            var defender = new CombatC0MonsterPlacement("skeleton", MvpDungeonPlacementIds.SkeletonOptionId, "floor", "room", 1);
            var wounded = new CombatC0MonsterPlacement("goblin", MvpDungeonPlacementIds.GoblinOptionId, "floor", "room", 0);
            var placements = earlierDamage ? new[] { wounded, defender } : new[] { defender };
            var starts = new MonsterContinuityState(placements.Select(p => p == wounded
                ? new MonsterContinuityRecord(p.AssignmentId, 1, 1, false)
                : new MonsterContinuityRecord(p.AssignmentId, 20, rules.Resolve(p.OptionId, 20).MaxHealth, false)).ToArray());
            var baseline = PhaseSixA4Tests.Eligible().Configuration.CombatC0.Capture();
            var kernel = new CombatC0Kernel(party, baseline, placements, starts, rules);
            // Isolate round counting with a directed eligibility matrix. The
            // withdrawal integration cases independently exercise captured geometry.
            var links = new List<CombatC0AttackLink>();
            foreach (var member in members)
            foreach (var monster in placements)
            {
                string source = CombatC0Kernel.MemberId(party, member.MemberOrdinal);
                string target = CombatC0Kernel.MonsterId(party, monster.AssignmentId);
                var anchor = new TileCoordinate(0, 0);
                var position = new TileCoordinate(monster == wounded ? 2 : 3, 0);
                links.Add(new CombatC0AttackLink(source, target, anchor, position, CombatC0Reason.Legal));
                links.Add(new CombatC0AttackLink(target, source, position, anchor, CombatC0Reason.MeleePositionUnavailable));
            }
            var encounter = kernel.Resolve("floor", "room", 0, placements.Select(p => p.AssignmentId).ToArray(), links.ToArray());
            Assert.That(encounter.Completion, Is.EqualTo(CombatC0Reason.IneffectiveCombatWithdrawal));
            Assert.That(encounter.Events.Last().Round, Is.EqualTo(rounds));
            var attacks = encounter.Events.Where(e => e.Kind == CombatC0EventKind.Attack).ToArray();
            Assert.That(attacks.Count(e => e.Damage > 0), Is.EqualTo(earlierDamage ? 1 : 0));
            Assert.That(attacks.Where(e => e.TargetId.EndsWith("/skeleton", StringComparison.Ordinal))
                .All(e => e.Damage == 0 && e.TypedAttack.Power > 0), Is.True);
            Assert.That(party.Members.All(m => m.CurrentHealth == m.MaxHealth), Is.True);
        }
    }
}
#endif
