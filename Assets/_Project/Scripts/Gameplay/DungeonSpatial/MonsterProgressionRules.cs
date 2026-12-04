using System;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal sealed class MonsterProgressionRules
    {
        internal const string Invalid = "combat.monsterology.invalid_state";
        internal const string LevelCap = "combat.monsterology.level_cap";
        internal const string RevivalRounding = "combat.monsterology.revival_rounding";
        private readonly Policy policy;
        private readonly ActualLevelCombatRules combat;
        internal int MaximumLevel => policy.MaximumLevel;
        internal ActualLevelCombatRules Combat => combat;

        [Serializable] private sealed class Policy
        {
            public int FormatVersion, MaximumLevel;
            public int[] ProgressionMana;
            public int AcquisitionRefundNumerator, AcquisitionRefundDenominator;
            public int RetirementRefundNumerator, RetirementRefundDenominator;
        }

        internal static MonsterProgressionRules Load()
        {
            var asset = Resources.Load<TextAsset>("monster_progression");
            return new MonsterProgressionRules(asset?.bytes, ActualLevelCombatRules.Load());
        }

        internal MonsterProgressionRules(byte[] exactPolicy, ActualLevelCombatRules combat)
        {
            if (exactPolicy == null || combat == null || exactPolicy.Length == 0 || exactPolicy.Length > 4096)
                throw new ArgumentException(Invalid);
            var limits = new SpatialSerializedInputLimits(4096, 32, 16, 2048, 8);
            var issues = new SpatialIssueCollector(8);
            if (!ContractJson.TryParse(exactPolicy, limits, issues, out var node, true) ||
                !ContractJson.ValidateShape(node, new[] { "FormatVersion", "MaximumLevel", "ProgressionMana", "AcquisitionRefundNumerator", "AcquisitionRefundDenominator", "RetirementRefundNumerator", "RetirementRefundDenominator" }, issues))
                throw new ArgumentException(Invalid);
            if (!ContractJson.Int(node.Fields[0].Value, out _) || !ContractJson.Int(node.Fields[1].Value, out _) ||
                node.Fields[2].Value.Kind != ContractJsonKind.Array || node.Fields[2].Value.Items.Any(item => !ContractJson.Int(item, out _)) ||
                !ContractJson.Int(node.Fields[3].Value, out _) || !ContractJson.Int(node.Fields[4].Value, out _) ||
                !ContractJson.Int(node.Fields[5].Value, out _) || !ContractJson.Int(node.Fields[6].Value, out _))
                throw new ArgumentException(Invalid);
            policy = JsonUtility.FromJson<Policy>(new UTF8Encoding(false, true).GetString(exactPolicy));
            if (policy == null || policy.FormatVersion != 1 || policy.MaximumLevel < 1 ||
                policy.MaximumLevel > ActualLevelCombatRules.MaximumSupportedLevel ||
                policy.ProgressionMana == null || policy.ProgressionMana.Length != policy.MaximumLevel - 1 ||
                policy.ProgressionMana.Any(mana => mana <= 0) ||
                !ValidFraction(policy.AcquisitionRefundNumerator, policy.AcquisitionRefundDenominator) ||
                !ValidFraction(policy.RetirementRefundNumerator, policy.RetirementRefundDenominator))
                throw new ArgumentException(Invalid);
            this.combat = combat;
        }

        internal bool TryGetStats(string option, int level, out ActualCombatStats stats)
        {
            stats = null;
            if (level < 1 || level > MaximumLevel || !combat.IsEnabledMonster(option)) return false;
            stats = combat.Resolve(option, level, requireEnabled: true);
            return true;
        }

        // The row at the destination level owns the marginal upgrade price.
        internal double ProgressionMana(int from, int to)
        {
            if (from < 1 || to <= from || to > MaximumLevel) throw new ArgumentOutOfRangeException();
            return MarginalPayments(from, to).Sum();
        }

        internal MonsterContinuityRecord Recruit(string id, string option, int level, double actualBasePayment)
        {
            if (string.IsNullOrWhiteSpace(id) || !TryGetStats(option, level, out var stats) ||
                !MonsterInvestment.TryAmount(actualBasePayment, out _)) throw new ArgumentException(Invalid);
            return new MonsterContinuityRecord(id, level, stats.MaxHealth, false,
                new MonsterInvestment(actualBasePayment, 1, MarginalPayments(1, level)));
        }

        internal string TryAdvance(MonsterContinuityRecord current, string option, int level, MonsterRecoveryRules recovery,
            out MonsterContinuityRecord advanced, out double charge)
        {
            advanced = null; charge = 0d;
            if (level > MaximumLevel) return LevelCap;
            if (current == null || recovery == null || level <= current.Level ||
                !TryGetStats(option, level, out var stats) || !TryGetStats(option, current.Level, out var oldStats) ||
                current.Health < 0 || current.Health > oldStats.MaxHealth || current.Health == 0 && !current.RevivalRequired ||
                current.RevivalRequired && current.Health >= recovery.ReadinessForMaximum(oldStats.MaxHealth) ||
                current.Investment == null || !current.Investment.Valid(current.Level)) return Invalid;
            int scaledHealth = ScaleHealth(current.Health, stats.MaxHealth, oldStats.MaxHealth);
            if (current.RevivalRequired && scaledHealth >= recovery.ReadinessForMaximum(stats.MaxHealth))
                return RevivalRounding;
            var payments = MarginalPayments(current.Level, level).ToArray();
            var marginal = current.Investment.MarginalMana.Concat(payments);
            var investment = new MonsterInvestment(current.Investment.BaseMana, current.Investment.ProvenFromLevel, marginal);
            if (!investment.Valid(level)) return Invalid;
            charge = payments.Sum();
            advanced = new MonsterContinuityRecord(current.AssignmentId, level, scaledHealth, current.RevivalRequired, investment,
                current.AwaitingFullRestoration && scaledHealth < stats.MaxHealth);
            return null;
        }

        internal double RetirementRefund(MonsterInvestment investment)
        {
            if (investment?.MarginalMana == null) throw new ArgumentException(Invalid);
            int level = investment.ProvenFromLevel + investment.MarginalMana.Count;
            if (level > MaximumLevel || !investment.TryPaidAmounts(level, out decimal acquisition, out decimal progression))
                throw new ArgumentException(Invalid);
            return (double)(acquisition * policy.AcquisitionRefundNumerator / policy.AcquisitionRefundDenominator +
                progression * policy.RetirementRefundNumerator / policy.RetirementRefundDenominator);
        }

        private System.Collections.Generic.IEnumerable<double> MarginalPayments(int from, int to) =>
            policy.ProgressionMana.Skip(from - 1).Take(to - from).Select(value => (double)value);

        private static int ScaleHealth(int health, int newMaximum, int oldMaximum) =>
            checked((int)(((long)health * newMaximum + oldMaximum / 2) / oldMaximum));
        private static bool ValidFraction(int numerator, int denominator) => denominator > 0 && numerator >= 0 && numerator <= denominator;
    }
}
