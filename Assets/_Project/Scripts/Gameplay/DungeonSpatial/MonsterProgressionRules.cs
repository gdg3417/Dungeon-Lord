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
        private const int MaximumBytes = 8192;
        private readonly ActualLevelCombatRules combat;
        private readonly System.Collections.Generic.Dictionary<string, ClassRow> classes;
        internal int MaximumLevel => policy.MaximumLevel;
        internal ActualLevelCombatRules Combat => combat;

        [Serializable] private sealed class Policy
        {
            public int FormatVersion, MaximumLevel;
            public int[] ProgressionMana;
            public int AcquisitionRefundNumerator, AcquisitionRefundDenominator;
            public int RetirementRefundNumerator, RetirementRefundDenominator;
            public int ReturnFeeNumerator, ReturnFeeDenominator;
            public ClassRow[] Classes;
            public string[] SharedFocusKinds;
            public AchievementRow[] Achievements;
            public AbilityRow[] Abilities;
        }

        [Serializable] private sealed class ClassRow
        {
            public string Id, Kind;
            public int Mana;
            public string[] TargetClassOrder;
        }

        [Serializable] private sealed class AchievementRow { public string Id, Profile, Counts, Opens; public int Needed; }

        [Serializable] private sealed class AbilityRow
        {
            public string Id, Profile;
            public int LastingRounds, WaitingRounds, PowerPercent, ManaPercent;
        }

        internal static MonsterProgressionRules Load()
        {
            var asset = Resources.Load<TextAsset>("monster_progression");
            return new MonsterProgressionRules(asset?.bytes, ActualLevelCombatRules.Load());
        }

        internal MonsterProgressionRules(byte[] exactPolicy, ActualLevelCombatRules combat)
        {
            if (exactPolicy == null || combat == null || exactPolicy.Length == 0 || exactPolicy.Length > MaximumBytes)
                throw new ArgumentException(Invalid);
            var limits = new SpatialSerializedInputLimits(MaximumBytes, 256, 128, 4096, 8);
            var issues = new SpatialIssueCollector(8);
            if (!ContractJson.TryParse(exactPolicy, limits, issues, out var node, true) ||
                !ContractJson.ValidateShape(node, new[] { "FormatVersion", "MaximumLevel", "ProgressionMana", "AcquisitionRefundNumerator", "AcquisitionRefundDenominator", "RetirementRefundNumerator", "RetirementRefundDenominator", "ReturnFeeNumerator", "ReturnFeeDenominator", "Classes", "SharedFocusKinds", "Achievements", "Abilities" }, issues))
                throw new ArgumentException(Invalid);
            if (!ContractJson.Int(node.Fields[0].Value, out _) || !ContractJson.Int(node.Fields[1].Value, out _) ||
                node.Fields[2].Value.Kind != ContractJsonKind.Array || node.Fields[2].Value.Items.Any(item => !ContractJson.Int(item, out _)) ||
                !ContractJson.Int(node.Fields[3].Value, out _) || !ContractJson.Int(node.Fields[4].Value, out _) ||
                !ContractJson.Int(node.Fields[5].Value, out _) || !ContractJson.Int(node.Fields[6].Value, out _) ||
                !ContractJson.Int(node.Fields[7].Value, out _) || !ContractJson.Int(node.Fields[8].Value, out _) ||
                node.Fields[9].Value.Kind != ContractJsonKind.Array || node.Fields[9].Value.Items.Any(row =>
                    !ContractJson.ValidateShape(row, new[] { "Id", "Kind", "Mana", "TargetClassOrder" }, issues) ||
                    !ContractJson.String(row.Fields[0].Value, out _) || !ContractJson.String(row.Fields[1].Value, out _) ||
                    !ContractJson.Int(row.Fields[2].Value, out _) || !Texts(row.Fields[3].Value)) || !Texts(node.Fields[10].Value) ||
                node.Fields[11].Value.Kind != ContractJsonKind.Array || node.Fields[11].Value.Items.Any(row =>
                    !ContractJson.ValidateShape(row, new[] { "Id", "Profile", "Counts", "Opens", "Needed" }, issues) ||
                    row.Fields.Take(4).Any(field => !ContractJson.String(field.Value, out _)) || !ContractJson.Int(row.Fields[4].Value, out _)) ||
                node.Fields[12].Value.Kind != ContractJsonKind.Array || node.Fields[12].Value.Items.Any(row =>
                    !ContractJson.ValidateShape(row, new[] { "Id", "Profile", "LastingRounds", "WaitingRounds", "PowerPercent", "ManaPercent" }, issues) ||
                    row.Fields.Take(2).Any(field => !ContractJson.String(field.Value, out _)) ||
                    row.Fields.Skip(2).Any(field => !ContractJson.Int(field.Value, out _))))
                throw new ArgumentException(Invalid);
            policy = JsonUtility.FromJson<Policy>(new UTF8Encoding(false, true).GetString(exactPolicy));
            if (policy == null || policy.FormatVersion != 4 || policy.MaximumLevel < 1 ||
                policy.MaximumLevel > ActualLevelCombatRules.MaximumSupportedLevel ||
                policy.ProgressionMana == null || policy.ProgressionMana.Length != policy.MaximumLevel - 1 ||
                policy.ProgressionMana.Any(mana => mana <= 0) ||
                !ValidFraction(policy.AcquisitionRefundNumerator, policy.AcquisitionRefundDenominator) ||
                !ValidFraction(policy.RetirementRefundNumerator, policy.RetirementRefundDenominator) ||
                !ValidFraction(policy.ReturnFeeNumerator, policy.ReturnFeeDenominator) || policy.ReturnFeeNumerator == 0)
                throw new ArgumentException(Invalid);
            this.combat = combat;
            // A class belongs to a kind that can be bought, and says whom it attacks first. Each adventurer class stands there once.
            var adventurers = combat.AdventurerIds.OrderBy(id => id, StringComparer.Ordinal).ToArray();
            if (policy.Classes.Select(row => row.Id).Distinct(StringComparer.Ordinal).Count() != policy.Classes.Length)
                throw new ArgumentException(Invalid);
            classes = policy.Classes.ToDictionary(row => row.Id, StringComparer.Ordinal);
            if (policy.Classes.Any(row => !combat.IsEnabledMonster(row.Id) || !IsKind(row.Kind) || row.Mana <= 0 ||
                    !row.TargetClassOrder.OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(adventurers)) ||
                policy.SharedFocusKinds.Any(kind => !IsKind(kind)) ||
                policy.SharedFocusKinds.Distinct(StringComparer.Ordinal).Count() != policy.SharedFocusKinds.Length)
                throw new ArgumentException(Invalid);
            if (policy.Achievements.Any(row => string.IsNullOrWhiteSpace(row.Id) || row.Needed <= 0 ||
                    !combat.IsEnabledMonster(row.Profile) || row.Counts != DamagingHits && row.Counts != DamageSurvived ||
                    string.IsNullOrWhiteSpace(row.Opens)) ||
                policy.Achievements.Select(row => row.Id).Distinct(StringComparer.Ordinal).Count() != policy.Achievements.Length ||
                policy.Achievements.Select(row => (row.Profile, row.Counts)).Distinct().Count() != policy.Achievements.Length ||
                policy.Abilities.Any(row => string.IsNullOrWhiteSpace(row.Id) || !combat.IsEnabledMonster(row.Profile) ||
                    row.LastingRounds < 1 || row.WaitingRounds < 0 || row.PowerPercent < 1 || row.PowerPercent > 1000 ||
                    row.ManaPercent < 0 || row.ManaPercent > 1000) ||
                policy.Abilities.Select(row => row.Id).Distinct(StringComparer.Ordinal).Count() != policy.Abilities.Length ||
                policy.Abilities.Select(row => row.Profile).Distinct(StringComparer.Ordinal).Count() != policy.Abilities.Length)
                throw new ArgumentException(Invalid);
        }

        // A kind can be bought and placed. A class is what a monster of a kind can become, and is never bought on its own.
        internal bool IsKind(string option) => combat.IsEnabledMonster(option) && !classes.ContainsKey(option);

        internal System.Collections.Generic.IEnumerable<string> ClassesOf(string kind) =>
            policy.Classes.Where(row => row.Kind == kind).Select(row => row.Id);

        internal bool IsClass(string profile) => profile != null && classes.ContainsKey(profile);

        internal string KindOf(string profile) => classes.TryGetValue(profile, out var row) ? row.Kind : profile;

        internal double ClassMana(string profile) => classes[profile].Mana;

        // A class that was paid before rests. Taking it up again costs a part of its price, rounded up.
        internal double ReturnMana(string profile) => (int)decimal.Ceiling(
            (decimal)classes[profile].Mana * policy.ReturnFeeNumerator / policy.ReturnFeeDenominator);

        internal static bool IsPaid(MonsterContinuityRecord monster, string profile) =>
            monster?.Investment?.Profiles.Any(payment => payment.Id == profile) == true;

        // How a monster chooses its target. A kind without a class keeps the common order of all monsters.
        internal MonsterTactics Tactics(string profile)
        {
            classes.TryGetValue(profile, out var row);
            string kind = row?.Kind ?? profile;
            var ability = policy.Abilities.SingleOrDefault(item => item.Profile == profile);
            return IsKind(kind) ? new MonsterTactics(row?.TargetClassOrder,
                policy.SharedFocusKinds.Contains(kind, StringComparer.Ordinal) ? kind : null,
                ability == null ? null : new MonsterAbility(ability.Id, ability.LastingRounds, ability.WaitingRounds,
                    ability.PowerPercent, ability.ManaPercent)) : null;
        }

        // What a class has to do before a research opens: its own hits that took health, or health that it lost and survived.
        internal const string DamagingHits = "damaging_hits", DamageSurvived = "damage_survived";

        internal System.Collections.Generic.IEnumerable<(string Id, string Opens, int Needed)> Achievements =>
            policy.Achievements.Select(row => (row.Id, row.Opens, row.Needed));

        // The dungeon after something that may count. Counting stops at the needed number.
        internal MonsterContinuityState Count(MonsterContinuityState dungeon, string profile, string counts, int amount)
        {
            var row = policy.Achievements.SingleOrDefault(item => item.Profile == profile && item.Counts == counts);
            if (row == null || amount <= 0 || !dungeon.HasProfiles) return dungeon;
            int before = dungeon.Achievements.SingleOrDefault(item => item.Id == row.Id).Count;
            return before == row.Needed ? dungeon : dungeon.With(dungeon.Achievements.Where(item => item.Id != row.Id)
                .Append(new MonsterAchievement(row.Id, (int)Math.Min(row.Needed, (long)before + amount))));
        }

        // The counts of a dungeon: each known achievement at most once, by name, from 1 up to what it needs.
        internal bool ValidAchievements(System.Collections.Generic.IReadOnlyList<MonsterAchievement> counts)
        {
            for (int i = 0; i < counts.Count; i++)
            {
                var needed = policy.Achievements.SingleOrDefault(row => row.Id == counts[i].Id)?.Needed;
                if (needed == null || counts[i].Count < 1 || counts[i].Count > needed ||
                    i > 0 && string.CompareOrdinal(counts[i - 1].Id, counts[i].Id) >= 0) return false;
            }
            return true;
        }

        private static bool Texts(ContractJsonNode node) => node.Kind == ContractJsonKind.Array &&
            node.Items.All(item => ContractJson.String(item, out _));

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
            if (string.IsNullOrWhiteSpace(id) || !IsKind(option) || !TryGetStats(option, level, out var stats) ||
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
                !TryGetStats(current.ProfileOf(option), level, out var stats) ||
                !TryGetStats(current.ProfileOf(option), current.Level, out var oldStats) ||
                current.Health < 0 || current.Health > oldStats.MaxHealth || current.Health == 0 && !current.RevivalRequired ||
                current.RevivalRequired && current.Health >= recovery.ReadinessForMaximum(oldStats.MaxHealth) ||
                current.Investment == null || !current.Investment.Valid(current.Level)) return Invalid;
            int scaledHealth = ScaleHealth(current.Health, stats.MaxHealth, oldStats.MaxHealth);
            if (current.RevivalRequired && scaledHealth >= recovery.ReadinessForMaximum(stats.MaxHealth))
                return RevivalRounding;
            var payments = MarginalPayments(current.Level, level).ToArray();
            var marginal = current.Investment.MarginalMana.Concat(payments);
            var investment = new MonsterInvestment(current.Investment.BaseMana, current.Investment.ProvenFromLevel, marginal,
                current.Investment.Profiles);
            if (!investment.Valid(level)) return Invalid;
            charge = payments.Sum();
            advanced = new MonsterContinuityRecord(current.AssignmentId, level, scaledHealth, current.RevivalRequired, investment,
                current.AwaitingFullRestoration && scaledHealth < stats.MaxHealth, current.ActiveProfile, current.LatestVisit);
            return null;
        }

        // The monster keeps its place, its level and its share of health. There is no way back to the plain form.
        internal string TryChangeClass(MonsterContinuityRecord current, string kind, string profile, MonsterRecoveryRules recovery,
            out MonsterContinuityRecord changed, out double charge)
        {
            changed = null; charge = 0d;
            if (current == null || recovery == null || !IsClass(profile) || classes[profile].Kind != kind ||
                current.ActiveProfile == profile || !TryGetStats(profile, current.Level, out var stats) ||
                !TryGetStats(current.ProfileOf(kind), current.Level, out var oldStats) ||
                current.Health < 0 || current.Health > oldStats.MaxHealth || current.Health == 0 && !current.RevivalRequired ||
                current.RevivalRequired && current.Health >= recovery.ReadinessForMaximum(oldStats.MaxHealth) ||
                current.Investment == null || !current.Investment.Valid(current.Level)) return Invalid;
            int scaledHealth = ScaleHealth(current.Health, stats.MaxHealth, oldStats.MaxHealth);
            if (current.RevivalRequired && scaledHealth >= recovery.ReadinessForMaximum(stats.MaxHealth))
                return RevivalRounding;
            bool paid = IsPaid(current, profile);
            charge = paid ? ReturnMana(profile) : ClassMana(profile);
            // The return fee is never refunded, so it leaves no trace.
            var investment = paid ? current.Investment : new MonsterInvestment(current.Investment.BaseMana, current.Investment.ProvenFromLevel,
                current.Investment.MarginalMana, current.Investment.Profiles.Append(new ProfilePayment(profile, charge))
                    .OrderBy(payment => payment.Id, StringComparer.Ordinal));
            changed = new MonsterContinuityRecord(current.AssignmentId, current.Level, scaledHealth, current.RevivalRequired, investment,
                current.AwaitingFullRestoration && scaledHealth < stats.MaxHealth, profile, current.LatestVisit);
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
