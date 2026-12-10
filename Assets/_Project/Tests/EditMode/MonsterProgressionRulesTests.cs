#if UNITY_EDITOR
using System;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class MonsterProgressionRulesTests
    {
        [Test]
        public void AuthoredPolicyUsesStarterCapPricesAndRefund()
        {
            var rules = MonsterProgressionRules.Load();
            Assert.That(rules.MaximumLevel, Is.EqualTo(5));
            Assert.That(rules.ProgressionMana(1, 5), Is.EqualTo(14d));
            Assert.That(rules.TryGetStats(MvpDungeonPlacementIds.GoblinOptionId, 5, out var stats), Is.True);
            Assert.That(stats.MaxHealth, Is.EqualTo(11));
            Assert.That(rules.TryGetStats("combat.profile.monster.boneguard", 1, out _), Is.False);
            Assert.That(rules.TryGetStats(MvpDungeonPlacementIds.GoblinOptionId, 6, out _), Is.False);
            var recruited = rules.Recruit("monster-1", MvpDungeonPlacementIds.GoblinOptionId, 1, 10d);
            Assert.That(recruited.Investment.Valid(recruited.Level), Is.True);
            Assert.That(rules.RetirementRefund(recruited.Investment), Is.EqualTo(10d));
            var fullyInvested = new MonsterInvestment(10d, 1, new[] { 2d, 3d, 4d, 5d });
            Assert.That(rules.RetirementRefund(fullyInvested), Is.EqualTo(21.2d)); // base at 100%; upgrades at 80%
            var historicalUpgrade = new MonsterInvestment(null, 1, new[] { 2d });
            Assert.That(rules.RetirementRefund(historicalUpgrade), Is.EqualTo(1.6d));
        }

        [TestCase("{\"FormatVersion\":1,\"MaximumLevel\":6,\"ProgressionMana\":[2,3,4,5],\"AcquisitionRefundNumerator\":1,\"AcquisitionRefundDenominator\":1,\"RetirementRefundNumerator\":4,\"RetirementRefundDenominator\":5}")]
        [TestCase("{\"FormatVersion\":1,\"MaximumLevel\":5,\"ProgressionMana\":[2,3,4,-6],\"AcquisitionRefundNumerator\":1,\"AcquisitionRefundDenominator\":1,\"RetirementRefundNumerator\":4,\"RetirementRefundDenominator\":5}")]
        [TestCase("{\"FormatVersion\":1,\"MaximumLevel\":5,\"ProgressionMana\":[2,3,4,5],\"AcquisitionRefundNumerator\":1,\"AcquisitionRefundDenominator\":1,\"RetirementRefundNumerator\":2,\"RetirementRefundDenominator\":1}")]
        public void RejectsMalformedPolicyValues(string json)
        {
            Assert.Throws<ArgumentException>(() => new MonsterProgressionRules(Encoding.UTF8.GetBytes(json),
                DungeonBuilder.M0.Gameplay.RunSimulation.ActualLevelCombatRules.Load()));
        }

        [Test]
        public void InvestmentRequiresContiguousBoundedProvenanceAndKeepsHistoricalUnknown()
        {
            var verified = new MonsterInvestment(8d, 1, new[] { 2d, 3d });
            Assert.That(verified.Valid(3), Is.True);
            Assert.That(verified.Valid(4), Is.False);
            Assert.That(new MonsterInvestment(8d, 1, new[] { 2d, double.NaN }).Valid(3), Is.False);
            Assert.That(new MonsterInvestment(8d, 1, new[] { 2d, -1d }).Valid(3), Is.False);
            Assert.That(new MonsterInvestment(8d, 2, new[] { 3d, 4d }).Valid(4), Is.False);
            Assert.That(MonsterInvestment.Historical().BaseMana, Is.Null);
            Assert.That(MonsterInvestment.Historical().Valid(1), Is.True);
            Assert.That(MonsterInvestment.Historical().Valid(3), Is.False);
            Assert.That(new MonsterInvestment(null, 3, Array.Empty<double>()).Valid(3), Is.False);
            Assert.That(new MonsterInvestment(0d, 1, Array.Empty<double>()).Valid(1), Is.True);
        }

        [Test]
        public void DirectAndSequentialProgressionHaveTheSameStatsAndActualPayments()
        {
            var rules = MonsterProgressionRules.Load();
            var recovery = MonsterRecoveryRules.EditorFallback();
            const string option = MvpDungeonPlacementIds.GoblinOptionId;
            var direct = rules.Recruit("direct", option, 5, 20);
            var sequential = rules.Recruit("sequential", option, 1, 20);
            double total = 20;
            for (int level = 2; level <= 5; level++)
            {
                Assert.That(rules.TryAdvance(sequential, option, level, recovery, out sequential, out double charge), Is.Null);
                total += charge;
            }
            Assert.That(sequential.AssignmentId, Is.EqualTo("sequential"));
            Assert.That(direct.AssignmentId, Is.Not.EqualTo(sequential.AssignmentId));
            Assert.That(sequential.Health, Is.EqualTo(direct.Health));
            Assert.That(sequential.Investment.BaseMana, Is.EqualTo(direct.Investment.BaseMana));
            CollectionAssert.AreEqual(direct.Investment.MarginalMana, sequential.Investment.MarginalMana);
            Assert.That(total, Is.EqualTo(34));
            Assert.That(rules.RetirementRefund(direct.Investment), Is.EqualTo(31.2));
        }

        [TestCase(MvpDungeonPlacementIds.GoblinOptionId, 1, 5, 2)]
        [TestCase(MvpDungeonPlacementIds.SkeletonOptionId, 2, 7, 3)]
        public void RejectsOnlyAResultThatConflictsWithRevivalReadiness(string option, int start, int hp, int target)
        {
            var rules = MonsterProgressionRules.Load();
            var recovery = MonsterRecoveryRules.EditorFallback();
            var injury = rules.Recruit("pending", option, start, actualBasePayment: 20);
            injury.Health = hp;
            injury.RevivalRequired = true;
            Assert.That(rules.TryAdvance(injury, option, target, recovery, out var rejected, out double debit),
                Is.EqualTo(MonsterProgressionRules.RevivalRounding));
            Assert.That(rejected, Is.Null);
            Assert.That(debit, Is.Zero);
            Assert.That(injury.Health, Is.EqualTo(hp));

            injury.Health = hp - 1;
            Assert.That(rules.TryAdvance(injury, option, target, recovery, out var partial, out _), Is.Null);
            Assert.That(partial.RevivalRequired, Is.True);
            injury.Health = 0;
            Assert.That(rules.TryAdvance(injury, option, target, recovery, out var defeated, out _), Is.Null);
            Assert.That(defeated.RevivalRequired, Is.True);
            Assert.That(defeated.Health, Is.Zero);
        }
    }
}
#endif
