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
        internal const string BossRoom = "combat.monsterology.boss_room";
        internal const string BossStorage = "combat.monsterology.boss_storage";
        private readonly Policy policy;
        private const int MaximumBytes = 16384;
        private readonly ActualLevelCombatRules combat;
        private readonly System.Collections.Generic.Dictionary<string, ClassRow> classes;
        internal int MaximumLevel => policy.MaximumLevel;
        internal ActualLevelCombatRules Combat => combat;
        internal VisitorRules Visitors { get; }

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
            public VisitorRules.Policy Visitors;
        }

        [Serializable] private sealed class ClassRow
        {
            public string Id, Kind, Through;
            // A stronger form of the kind, with classes of its own. Otherwise a class.
            public bool Form;
            public int Mana;
            // A boss stands only in rooms of this kind. Empty: every room suits it.
            public string OnlyRoom;
            public string[] TargetClassOrder;
        }

        [Serializable] private sealed class AchievementRow { public string Id, Counts, Opens; public string[] Profiles; public int Needed; }

        [Serializable] private sealed class AbilityRow
        {
            public string Id, Profile, Use;
            public int LastingRounds, WaitingRounds, PowerPercent, ProtectionPercent, HealthPercent, LeastTargets, ManaPercent;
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
            var limits = new SpatialSerializedInputLimits(MaximumBytes, 512, 256, 8192, 8);
            var issues = new SpatialIssueCollector(8);
            if (!ContractJson.TryParse(exactPolicy, limits, issues, out var node, true) ||
                !ContractJson.ValidateShape(node, new[] { "FormatVersion", "MaximumLevel", "ProgressionMana", "AcquisitionRefundNumerator", "AcquisitionRefundDenominator", "RetirementRefundNumerator", "RetirementRefundDenominator", "ReturnFeeNumerator", "ReturnFeeDenominator", "Classes", "SharedFocusKinds", "Achievements", "Abilities", "Visitors" }, issues))
                throw new ArgumentException(Invalid);
            if (!ContractJson.Int(node.Fields[0].Value, out _) || !ContractJson.Int(node.Fields[1].Value, out _) ||
                node.Fields[2].Value.Kind != ContractJsonKind.Array || node.Fields[2].Value.Items.Any(item => !ContractJson.Int(item, out _)) ||
                !ContractJson.Int(node.Fields[3].Value, out _) || !ContractJson.Int(node.Fields[4].Value, out _) ||
                !ContractJson.Int(node.Fields[5].Value, out _) || !ContractJson.Int(node.Fields[6].Value, out _) ||
                !ContractJson.Int(node.Fields[7].Value, out _) || !ContractJson.Int(node.Fields[8].Value, out _) ||
                node.Fields[9].Value.Kind != ContractJsonKind.Array || node.Fields[9].Value.Items.Any(row =>
                    !ContractJson.ValidateShape(row, new[] { "Id", "Kind", "Through", "Form", "Mana", "OnlyRoom", "TargetClassOrder" }, issues) ||
                    row.Fields.Take(3).Any(field => !ContractJson.String(field.Value, out _)) ||
                    row.Fields[3].Value.Kind != ContractJsonKind.Boolean || !ContractJson.Int(row.Fields[4].Value, out _) ||
                    !ContractJson.String(row.Fields[5].Value, out _) || !Texts(row.Fields[6].Value)) || !Texts(node.Fields[10].Value) ||
                node.Fields[11].Value.Kind != ContractJsonKind.Array || node.Fields[11].Value.Items.Any(row =>
                    !ContractJson.ValidateShape(row, new[] { "Id", "Profiles", "Counts", "Opens", "Needed" }, issues) || !Texts(row.Fields[1].Value) ||
                    new[] { 0, 2, 3 }.Any(index => !ContractJson.String(row.Fields[index].Value, out _)) || !ContractJson.Int(row.Fields[4].Value, out _)) ||
                node.Fields[12].Value.Kind != ContractJsonKind.Array || node.Fields[12].Value.Items.Any(row =>
                    !ContractJson.ValidateShape(row, new[] { "Id", "Profile", "Use", "LastingRounds", "WaitingRounds", "PowerPercent", "ProtectionPercent", "HealthPercent", "LeastTargets", "ManaPercent" }, issues) ||
                    row.Fields.Take(3).Any(field => !ContractJson.String(field.Value, out _)) ||
                    row.Fields.Skip(3).Any(field => !ContractJson.Int(field.Value, out _))) ||
                !ContractJson.ValidateShape(node.Fields[13].Value, VisitorRules.Fields, issues) ||
                node.Fields[13].Value.Fields.Any(field => field.Key == "RuleSourceId" ? !ContractJson.String(field.Value, out _) :
                    field.Key == "CertaintyPerMille" || field.Key == "SpreadPerBand" ? field.Value.Kind != ContractJsonKind.Array ||
                        field.Value.Items.Any(item => !ContractJson.Int(item, out _)) : !ContractJson.Int(field.Value, out _)))
                throw new ArgumentException(Invalid);
            policy = JsonUtility.FromJson<Policy>(new UTF8Encoding(false, true).GetString(exactPolicy));
            if (policy == null || policy.FormatVersion != 8 || policy.MaximumLevel < 1 ||
                policy.MaximumLevel > ActualLevelCombatRules.MaximumSupportedLevel ||
                policy.ProgressionMana == null || policy.ProgressionMana.Length != policy.MaximumLevel - 1 ||
                policy.ProgressionMana.Any(mana => mana <= 0) ||
                !ValidFraction(policy.AcquisitionRefundNumerator, policy.AcquisitionRefundDenominator) ||
                !ValidFraction(policy.RetirementRefundNumerator, policy.RetirementRefundDenominator) ||
                !ValidFraction(policy.ReturnFeeNumerator, policy.ReturnFeeDenominator) || policy.ReturnFeeNumerator == 0)
                throw new ArgumentException(Invalid);
            this.combat = combat;
            Visitors = new VisitorRules(policy.Visitors, MaximumLevel);
            // A class belongs to a kind that can be bought, and says whom it attacks first. Each adventurer class stands there once.
            var adventurers = combat.AdventurerIds.OrderBy(id => id, StringComparer.Ordinal).ToArray();
            if (policy.Classes.Select(row => row.Id).Distinct(StringComparer.Ordinal).Count() != policy.Classes.Length)
                throw new ArgumentException(Invalid);
            classes = policy.Classes.ToDictionary(row => row.Id, StringComparer.Ordinal);
            if (policy.Classes.Any(row => !combat.IsEnabledMonster(row.Id) || !IsKind(row.Kind) || row.Mana <= 0 ||
                    row.Through.Length != 0 && !MayFollow(row) || row.OnlyRoom.Length != 0 && !row.Form ||
                    !row.TargetClassOrder.OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(adventurers)) ||
                policy.SharedFocusKinds.Any(kind => !IsKind(kind)) ||
                policy.SharedFocusKinds.Distinct(StringComparer.Ordinal).Count() != policy.SharedFocusKinds.Length)
                throw new ArgumentException(Invalid);
            if (policy.Achievements.Any(row => string.IsNullOrWhiteSpace(row.Id) || row.Needed <= 0 ||
                    row.Profiles.Length == 0 || !row.Profiles.All(combat.IsEnabledMonster) || !classes.ContainsKey(row.Opens) ||
                    !new[] { DamagingHits, DamageSurvived, SharedFights, DamagePrevented }.Contains(row.Counts) ||
                    row.Counts == SharedFights && row.Profiles.Any(profile => !policy.SharedFocusKinds.Contains(KindOf(profile)))) ||
                policy.Achievements.Select(row => row.Id).Distinct(StringComparer.Ordinal).Count() != policy.Achievements.Length ||
                policy.Achievements.SelectMany(row => row.Profiles.Select(profile => (profile, row.Counts))).Distinct().Count() !=
                    policy.Achievements.Sum(row => row.Profiles.Length) ||
                policy.Abilities.Any(row => string.IsNullOrWhiteSpace(row.Id) || !combat.IsEnabledMonster(row.Profile) ||
                    !ValidAbility(row) || UseOf(row) == AbilityUse.HelpGroup && !policy.SharedFocusKinds.Contains(KindOf(row.Profile))) ||
                policy.Abilities.Select(row => row.Id).Distinct(StringComparer.Ordinal).Count() != policy.Abilities.Length ||
                policy.Abilities.Select(row => row.Profile).Distinct(StringComparer.Ordinal).Count() != policy.Abilities.Length)
                throw new ArgumentException(Invalid);
        }

        // A form follows another form. A class follows its form, or an ordinary class of the kind without a form.
        private bool MayFollow(ClassRow row) => classes.TryGetValue(row.Through, out var lower) && lower.Kind == row.Kind &&
            (lower.Form ? !row.Form || lower.Through.Length == 0 : !row.Form && lower.Through.Length == 0);

        // A kind can be bought and placed. A form or a class is what a monster of a kind can become. Only a form can be hired directly.
        internal bool IsKind(string option) => combat.IsEnabledMonster(option) && !classes.ContainsKey(option);

        internal System.Collections.Generic.IEnumerable<string> ClassesOf(string kind) =>
            policy.Classes.Where(row => row.Kind == kind).Select(row => row.Id);

        internal bool IsClass(string profile) => profile != null && classes.ContainsKey(profile);

        internal string KindOf(string profile) => classes.TryGetValue(profile, out var row) ? row.Kind : profile;

        internal bool IsForm(string profile) => IsClass(profile) && classes[profile].Form;

        /// <summary>The form that this is or that this class belongs to. Null for a kind and its own classes.</summary>
        internal string FormOf(string profile) => IsClass(profile) ? Way(profile).LastOrDefault(IsForm) : null;

        /// <summary>Everything that a monster becomes on the way to this, and this at the end.</summary>
        internal string[] Way(string profile)
        {
            var way = new System.Collections.Generic.List<string>();
            for (string part = profile; part != null; part = Through(part)) way.Insert(0, part);
            return way.ToArray();
        }

        /// <summary>Whether a monster that is this now can become that. A class can change to every class of the same form. A form
        /// only leads forward: never back, and never to a form or a class beside its own way.</summary>
        internal bool CanBecome(string kind, string now, string next)
        {
            if (!IsClass(next) || classes[next].Kind != kind || next == now) return false;
            string form = FormOf(now);
            return FormOf(next) == form ? !IsForm(next) : form == null || Way(next).Contains(form);
        }

        /// <summary>A form, a class of a form or a class that follows another one.</summary>
        internal bool IsAdvanced(string profile) => IsClass(profile) && (Through(profile) != null || IsForm(profile));

        /// <summary>The only kind of room in which this can stand, or null. Only a boss has one.</summary>
        internal string OnlyRoom(string profile) => IsClass(profile) && classes[profile].OnlyRoom.Length != 0 ? classes[profile].OnlyRoom : null;

        /// <summary>How many levels more dangerous this looks to a visitor who tells about it.</summary>
        internal int DangerLevels(string profile) => OnlyRoom(profile) != null ? Visitors.Values.BossLevels :
            IsAdvanced(profile) ? Visitors.Values.AdvancedClassLevels : 0;

        /// <summary>The class that a monster takes on the way to this one, or null.</summary>
        internal string Through(string profile) => classes[profile].Through.Length == 0 ? null : classes[profile].Through;

        /// <summary>The price of a class alone, without the one before it.</summary>
        internal double ClassMana(string profile) => classes[profile].Mana;

        /// <summary>What a monster still has to pay to become this, in the order of the way there. Empty when all of it is paid. Without a
        /// monster: all parts.</summary>
        internal ProfilePayment[] UnpaidParts(MonsterContinuityRecord monster, string profile) => Way(profile)
            .Where(part => !IsPaid(monster, part)).Select(part => new ProfilePayment(part, ClassMana(part))).ToArray();

        /// <summary>The price for this monster, or the fee for a class that was paid before.</summary>
        internal double ChangeMana(MonsterContinuityRecord monster, string profile) =>
            IsPaid(monster, profile) ? ReturnMana(profile) : UnpaidParts(monster, profile).Sum(part => part.Mana);

        // What comes before is always paid with it, all forms lie on one way, and a monster never leaves the last one.
        internal bool ValidPayments(string kind, System.Collections.Generic.IReadOnlyList<ProfilePayment> paid, string active)
        {
            if (paid.Any(payment => !classes.TryGetValue(payment.Id, out var row) || row.Kind != kind ||
                    row.Through.Length != 0 && paid.All(other => other.Id != row.Through)) ||
                active != null && paid.All(payment => payment.Id != active)) return false;
            string form = FormOf(active);
            return paid.Where(payment => IsForm(payment.Id)).All(payment => form != null && Way(form).Contains(payment.Id));
        }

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
                    ability.PowerPercent, ability.ManaPercent, UseOf(ability).Value, ability.ProtectionPercent, ability.HealthPercent, ability.LeastTargets),
                policy.Achievements.Any(item => item.Counts == SharedFights && item.Profiles.Contains(profile, StringComparer.Ordinal))) : null;
        }

        private static AbilityUse? UseOf(AbilityRow row) => row.Use switch
        { "friend" => AbilityUse.HelpFriend, "shield" => AbilityUse.ShieldSelf, "attack" => AbilityUse.StrongAttack,
          "group" => AbilityUse.HelpGroup, "visitors" => AbilityUse.WeakenVisitors, _ => (AbilityUse?)null };

        // Each use has only the numbers that it needs. The mana of a strong attack follows from its power, so it has no number here.
        private static bool ValidAbility(AbilityRow row)
        {
            bool Within(int value, int least, int most) => value >= least && value <= most;
            if (!Within(row.WaitingRounds, MonsterAbility.OnceInAFight, 1000)) return false;
            var use = UseOf(row);
            if (use != AbilityUse.HelpGroup && use != AbilityUse.WeakenVisitors && row.LeastTargets != 0) return false;
            switch (use)
            {
                case AbilityUse.HelpGroup: return Within(row.LastingRounds, 1, 1000) && Within(row.PowerPercent, 1, 1000) &&
                    row.ProtectionPercent == 0 && row.HealthPercent == 0 && Within(row.LeastTargets, 1, 100) && Within(row.ManaPercent, 0, 1000);
                case AbilityUse.WeakenVisitors: return Within(row.LastingRounds, 1, 1000) && Within(row.PowerPercent, -99, -1) &&
                    row.ProtectionPercent == 0 && row.HealthPercent == 0 && Within(row.LeastTargets, 1, 100) && Within(row.ManaPercent, 0, 1000);
                case AbilityUse.HelpFriend: return Within(row.LastingRounds, 1, 1000) && Within(row.PowerPercent, 1, 1000) &&
                    row.ProtectionPercent == 0 && row.HealthPercent == 0 && Within(row.ManaPercent, 0, 1000);
                case AbilityUse.ShieldSelf: return Within(row.LastingRounds, 1, 1000) && row.PowerPercent == 0 &&
                    Within(row.ProtectionPercent, 1, 100) && Within(row.HealthPercent, 1, 100) && Within(row.ManaPercent, 0, 1000);
                case AbilityUse.StrongAttack: return row.LastingRounds == 0 && Within(row.PowerPercent, 1, 1000) &&
                    row.ProtectionPercent == 0 && row.HealthPercent == 0 && row.ManaPercent == 0;
                default: return false;
            }
        }

        // What monsters have to do before a research opens: their own hits that took health, health that they lost and survived, fights
        // that they shared with another one of their group, or health that their resilience saved.
        internal const string DamagingHits = "damaging_hits", DamageSurvived = "damage_survived", SharedFights = "shared_fights",
            DamagePrevented = "damage_prevented";

        internal System.Collections.Generic.IEnumerable<(string Id, string Opens, int Needed)> Achievements =>
            policy.Achievements.Select(row => (row.Id, row.Opens, row.Needed));

        // The dungeon after something that may count. Counting stops at the needed number.
        internal MonsterContinuityState Count(MonsterContinuityState dungeon, string profile, string counts, int amount)
        {
            var row = policy.Achievements.SingleOrDefault(item => item.Counts == counts && item.Profiles.Contains(profile, StringComparer.Ordinal));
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

        // A new monster, of a kind or directly in one of its forms. In a form it has paid every part of the way there.
        internal MonsterContinuityRecord Recruit(string id, string option, int level, double actualBasePayment, string form = null)
        {
            if (string.IsNullOrWhiteSpace(id) || !IsKind(option) || form != null && !(IsForm(form) && KindOf(form) == option) ||
                !TryGetStats(form ?? option, level, out var stats) ||
                !MonsterInvestment.TryAmount(actualBasePayment, out _)) throw new ArgumentException(Invalid);
            var parts = form == null ? Array.Empty<ProfilePayment>() : UnpaidParts(null, form).OrderBy(payment => payment.Id, StringComparer.Ordinal).ToArray();
            return new MonsterContinuityRecord(id, level, stats.MaxHealth, false,
                new MonsterInvestment(actualBasePayment, 1, MarginalPayments(1, level), parts), activeProfile: form);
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

        // The monster keeps its place, its level and its share of health. There is no way back to the plain kind or to a form before.
        internal string TryChangeClass(MonsterContinuityRecord current, string kind, string profile, MonsterRecoveryRules recovery,
            out MonsterContinuityRecord changed, out double charge)
        {
            changed = null; charge = 0d;
            if (current == null || recovery == null || !CanBecome(kind, current.ActiveProfile, profile) ||
                !TryGetStats(profile, current.Level, out var stats) ||
                !TryGetStats(current.ProfileOf(kind), current.Level, out var oldStats) ||
                current.Health < 0 || current.Health > oldStats.MaxHealth || current.Health == 0 && !current.RevivalRequired ||
                current.RevivalRequired && current.Health >= recovery.ReadinessForMaximum(oldStats.MaxHealth) ||
                current.Investment == null || !current.Investment.Valid(current.Level)) return Invalid;
            int scaledHealth = ScaleHealth(current.Health, stats.MaxHealth, oldStats.MaxHealth);
            if (current.RevivalRequired && scaledHealth >= recovery.ReadinessForMaximum(stats.MaxHealth))
                return RevivalRounding;
            bool paid = IsPaid(current, profile);
            charge = ChangeMana(current, profile);
            // The return fee is never refunded, so it leaves no trace.
            var investment = paid ? current.Investment : new MonsterInvestment(current.Investment.BaseMana, current.Investment.ProvenFromLevel,
                current.Investment.MarginalMana, current.Investment.Profiles.Concat(UnpaidParts(current, profile))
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

        internal static int ScaleHealth(int health, int newMaximum, int oldMaximum) =>
            // Who lives stays alive, also when it has very little health and the new class has less.
            Math.Max(health > 0 ? 1 : 0, checked((int)(((long)health * newMaximum + oldMaximum / 2) / oldMaximum)));
        private static bool ValidFraction(int numerator, int denominator) => denominator > 0 && numerator >= 0 && numerator <= denominator;
    }
}
