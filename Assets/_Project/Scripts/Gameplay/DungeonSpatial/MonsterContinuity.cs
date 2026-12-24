using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Only the strict complete-save contract writes this ninth owner. Spatial/custody
    // identity and option remain outside it; maximum HP is always configuration-derived.
    public sealed class MonsterContinuityState
    {
        internal bool HasInvestment { get; }
        internal bool HasRevivalRestoration { get; }
        internal MonsterContinuityRecord[] Records;
        internal MonsterContinuityState(MonsterContinuityRecord[] records, bool hasInvestment = false, bool hasRevivalRestoration = false)
        {
            if (hasRevivalRestoration && !hasInvestment) throw new ArgumentException(MonsterRecoveryRules.Invalid);
            Records = records; HasInvestment = hasInvestment; HasRevivalRestoration = hasRevivalRestoration;
        }
        public IReadOnlyList<MonsterContinuityRecord> Inspect() => Array.AsReadOnly((MonsterContinuityRecord[])Records.Clone());
        internal MonsterContinuityState Copy() => new MonsterContinuityState(Records.Select(r => r.Copy()).ToArray(), HasInvestment, HasRevivalRestoration);
        internal static MonsterContinuityState Empty(bool hasInvestment = false, bool hasRevivalRestoration = false) =>
            new MonsterContinuityState(Array.Empty<MonsterContinuityRecord>(), hasInvestment, hasRevivalRestoration);

        internal MonsterContinuityState AdoptHistoricalCondition(bool hasRevivalRestoration = false) => !HasInvestment
            ? new MonsterContinuityState(Records.Select(record => new MonsterContinuityRecord(record.AssignmentId,
                record.Level, record.Health, record.RevivalRequired, MonsterInvestment.Historical())).ToArray(), true, hasRevivalRestoration)
            : throw new InvalidOperationException(MonsterRecoveryRules.Invalid);
    }

    public sealed class MonsterContinuityRecord
    {
        public string AssignmentId { get; }
        public int Level { get; }
        public int Health { get; internal set; }
        public bool RevivalRequired { get; internal set; }
        public bool AwaitingFullRestoration { get; internal set; }
        internal MonsterInvestment Investment { get; }
        internal MonsterContinuityRecord(string id, int level, int health, bool revival, MonsterInvestment investment = null,
            bool awaitingFullRestoration = false)
        {
            AssignmentId = id; Level = level; Health = health; RevivalRequired = revival;
            Investment = investment; AwaitingFullRestoration = awaitingFullRestoration;
        }
        internal MonsterContinuityRecord Copy() => new MonsterContinuityRecord(AssignmentId, Level, Health,
            RevivalRequired, Investment, AwaitingFullRestoration);
    }

    internal enum OptionalRevivalFunding { UsableManaOnly, TotalRemainingMana }

    // Snapshot combines the existing validated C0 health authority with C2's small
    // configuration-owned recovery policy. It never changes B1 serialized config bytes.
    public sealed class MonsterRecoveryRules
    {
        internal const string Invalid = "combat.c2.invalid_state";
        internal const string Insufficient = "combat.c2.reserve_shortage";
        internal const string Executable = "run.executable.combat-c2.v1";
        internal const string Rule = "run.combat.c2.persistent.v1";
        private readonly Dictionary<string, int> health;
        public int InitialLevel { get; }
        public int ReadinessNumerator { get; }
        public int ReadinessDenominator { get; }
        public int ManaPerHealth { get; }
        internal MonsterProgressionRules Progression { get; }
        internal OptionalRevivalFunding? OptionalFunding { get; }
        internal bool HasRevivalRestoration => OptionalFunding.HasValue;
        [Serializable] private sealed class Policy
        { public int FormatVersion, InitialLevel, ReadinessNumerator, ReadinessDenominator, ManaPerHealth; }
        private MonsterRecoveryRules(CombatC0QualificationConfig combat, Policy policy, MonsterProgressionRules progression,
            OptionalRevivalFunding? optionalFunding)
        {
            if (combat == null || policy == null || policy.FormatVersion != 1 || policy.InitialLevel <= 0 ||
                policy.ReadinessNumerator <= 0 || policy.ReadinessDenominator < policy.ReadinessNumerator || policy.ManaPerHealth <= 0)
                throw new ArgumentException(Invalid);
            health = combat.Monsters.ToDictionary(m => m.Id, m => m.MonsterHealth, StringComparer.Ordinal);
            InitialLevel = policy.InitialLevel; ReadinessNumerator = policy.ReadinessNumerator;
            ReadinessDenominator = policy.ReadinessDenominator; ManaPerHealth = policy.ManaPerHealth;
            Progression = progression; OptionalFunding = optionalFunding;
        }
        public static MonsterRecoveryRules Capture(RunSimulationConfig config)
        {
            if (config?.CombatC0?.Capture() == null) return EditorFallback() ?? throw new ArgumentException(Invalid);
            var asset = Resources.Load<TextAsset>("monster_recovery");
            if (asset == null) throw new ArgumentException(Invalid);
            return CaptureBound(config, asset.bytes);
        }
        internal static MonsterRecoveryRules CaptureBound(RunSimulationConfig config, byte[] exactPolicy,
            MonsterProgressionRules progression = null, byte[] revivalRestoration = null)
        {
            if (exactPolicy == null || config?.CombatC0?.Capture() == null) throw new ArgumentException(Invalid);
            var limits = new SpatialSerializedInputLimits(4096, 32, 16, 2048, 8);
            var issues = new SpatialIssueCollector(8);
            if (!ContractJson.TryParse(exactPolicy, limits, issues, out var node, true) ||
                !ContractJson.ValidateShape(node, new[] { "FormatVersion", "InitialLevel", "ReadinessNumerator", "ReadinessDenominator", "ManaPerHealth" }, issues) ||
                node.Fields.Any(f => !ContractJson.Int(f.Value, out _))) throw new ArgumentException(Invalid);
            OptionalRevivalFunding? optional = null;
            if (revivalRestoration != null)
            {
                if (progression == null || !ContractJson.TryParse(revivalRestoration, limits, issues, out var revival, true) ||
                    !ContractJson.ValidateShape(revival, new[] { "FormatVersion", "OptionalFunding" }, issues) ||
                    !ContractJson.Int(revival.Fields[0].Value, out int version) || version != 1 ||
                    !ContractJson.String(revival.Fields[1].Value, out var mode)) throw new ArgumentException(Invalid);
                optional = mode switch
                {
                    "usable_mana_only" => OptionalRevivalFunding.UsableManaOnly,
                    "total_remaining_mana" => OptionalRevivalFunding.TotalRemainingMana,
                    _ => throw new ArgumentException(Invalid)
                };
            }
            return new MonsterRecoveryRules(config.CombatC0.Capture(),
                JsonUtility.FromJson<Policy>(System.Text.Encoding.UTF8.GetString(exactPolicy)), progression, optional);
        }
        internal bool SameRules(MonsterRecoveryRules other) => other != null && InitialLevel == other.InitialLevel &&
            ReadinessNumerator == other.ReadinessNumerator && ReadinessDenominator == other.ReadinessDenominator &&
            ManaPerHealth == other.ManaPerHealth && health.Count == other.health.Count &&
            health.All(pair => other.health.TryGetValue(pair.Key, out int maximum) && maximum == pair.Value);
        internal static MonsterRecoveryRules EditorFallback()
        {
#if UNITY_EDITOR
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/Bootstrap/run_simulation_config.json");
            if (asset != null && BootstrapConfigValidationService.TryParseRunSimulationConfig(asset.text, out var config)) return Capture(config);
#endif
            return null;
        }
        public int MaximumHealth(string option) => health.TryGetValue(option, out int maximum) ? maximum : throw new ArgumentException(Invalid);
        public int Readiness(string option) => ReadinessForMaximum(MaximumHealth(option));
        internal int ReadinessForMaximum(int maximum) =>
            checked((int)(((long)maximum * ReadinessNumerator + ReadinessDenominator - 1) / ReadinessDenominator));

        internal int MaximumHealth(string option, MonsterContinuityRecord record) =>
            record.Investment == null ? MaximumHealth(option) :
            Progression != null && Progression.TryGetStats(option, record.Level, out var stats)
                ? stats.MaxHealth : throw new ArgumentException(Invalid);

        internal int Readiness(string option, MonsterContinuityRecord record) => ReadinessForMaximum(MaximumHealth(option, record));
    }

    internal static class MonsterContinuity
    {
        internal const string Owner = "monsterContinuity";
        internal static IEnumerable<(string Id, string Option)> Owned(DetachedCanonicalSpatialSaveState spatial) =>
            spatial.Floors.SelectMany(f => f.RoomContents.Assignments).Where(a => a.CategoryId == CanonicalSpatialSaveContracts.MonsterCategoryId)
                .Select(a => (a.AssignmentId, a.OptionId)).Concat(spatial.LifecycleAndOwnership.ReturnedContents
                    .Where(a => a.CategoryId == CanonicalSpatialSaveContracts.MonsterCategoryId).Select(a => (a.AssignmentId, a.OptionId)));

        internal static bool Valid(MonsterContinuityState value, DetachedCanonicalSpatialSaveState spatial, MonsterRecoveryRules rules, int maximumRecords)
        {
            try
            {
                var owned = Owned(spatial).ToDictionary(a => a.Id, a => a.Option, StringComparer.Ordinal);
                if (value?.Records == null || value.Records.Length > maximumRecords || value.Records.Length != owned.Count ||
                    value.Records.Any(r => r == null) || !value.Records.Select(r => r.AssignmentId).SequenceEqual(owned.Keys.OrderBy(id => id, StringComparer.Ordinal))) return false;
                if (rules == null || value.HasInvestment && rules.Progression == null) return false;
                return value.Records.All(r => owned.TryGetValue(r.AssignmentId, out var option) &&
                    (value.HasInvestment ? r.Investment?.Valid(r.Level) == true : r.Investment == null && r.Level == rules.InitialLevel) &&
                    r.Health >= 0 && r.Health <= rules.MaximumHealth(option, r) && (r.Health != 0 || r.RevivalRequired) &&
                    (!r.RevivalRequired || r.Health < rules.Readiness(option, r)) &&
                    (!r.AwaitingFullRestoration || value.HasRevivalRestoration && !r.RevivalRequired &&
                        r.Health < rules.MaximumHealth(option, r)));
            }
            catch { return false; }
        }
        internal static bool IdentitiesValid(MonsterContinuityState value, DetachedCanonicalSpatialSaveState spatial)
        {
            try
            {
                var ids = Owned(spatial).Select(a => a.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
                return value != null && ids.Distinct(StringComparer.Ordinal).Count() == ids.Length &&
                    value.Records.Select(r => r.AssignmentId).SequenceEqual(ids) &&
                    value.Records.All(r => r.Level > 0 && r.Health >= 0 && (r.Health != 0 || r.RevivalRequired));
            }
            catch { return false; }
        }
        internal static MonsterContinuityState Initialize(DetachedCanonicalSpatialSaveState spatial, MonsterRecoveryRules rules) =>
            new MonsterContinuityState(Owned(spatial).OrderBy(a => a.Id, StringComparer.Ordinal).Select(a =>
                new MonsterContinuityRecord(a.Id, rules.InitialLevel, rules.MaximumHealth(a.Option), false)).ToArray());

        // Reconcile only at an authorized spatial mutation: retain individual state, add
        // healthy new identities, retire only identities no longer owned by spatial/custody.
        internal static MonsterContinuityState Reconcile(MonsterContinuityState prior, DetachedCanonicalSpatialSaveState before,
            DetachedCanonicalSpatialSaveState after, MonsterRecoveryRules rules)
        {
            if (!Valid(prior, before, rules, int.MaxValue)) throw new ArgumentException(MonsterRecoveryRules.Invalid);
            var old = Owned(before).ToDictionary(a => a.Id, a => a.Option, StringComparer.Ordinal);
            var records = prior.Records.ToDictionary(r => r.AssignmentId, StringComparer.Ordinal);
            var next = Owned(after).OrderBy(a => a.Id, StringComparer.Ordinal).ToArray();
            if (prior.HasInvestment && (next.Length != old.Count || next.Any(a => !old.ContainsKey(a.Id))))
                throw new ArgumentException(MonsterRecoveryRules.Invalid);
            return new MonsterContinuityState(next.Select(a => {
                if (old.TryGetValue(a.Id, out var option))
                { if (option != a.Option) throw new ArgumentException(MonsterRecoveryRules.Invalid); return records[a.Id].Copy(); }
                return new MonsterContinuityRecord(a.Id, rules.InitialLevel, rules.MaximumHealth(a.Option), false);
            }).ToArray(), prior.HasInvestment, prior.HasRevivalRestoration);
        }
        internal static void Write(ContractJsonWriter w, MonsterContinuityState value)
        {
            int format = value.HasRevivalRestoration ? 3 : value.HasInvestment ? 2 : 1;
            w.Node(); w.Token("{\"FormatVersion\":"); w.Token(format.ToString(CultureInfo.InvariantCulture)); w.Token(",\"Records\":[");
            w.Node(); bool first = true;
            foreach (var r in value.Records)
            {
                if (!first) w.Token(","); first = false; w.Node(); w.Token("{\"AssignmentId\":"); w.String(r.AssignmentId);
                w.Token(",\"Level\":"); w.Token(r.Level.ToString(CultureInfo.InvariantCulture));
                w.Token(",\"Health\":"); w.Token(r.Health.ToString(CultureInfo.InvariantCulture));
                w.Token(",\"RevivalRequired\":"); w.Token(r.RevivalRequired ? "true" : "false");
                if (value.HasInvestment)
                {
                    w.Token(",\"VerifiedBaseMana\":");
                    w.Token(r.Investment.BaseMana?.ToString("R", CultureInfo.InvariantCulture) ?? "null");
                    w.Token(",\"ProvenFromLevel\":"); w.Token(r.Investment.ProvenFromLevel.ToString(CultureInfo.InvariantCulture));
                    w.Token(",\"MarginalMana\":["); w.Node();
                    for (int i = 0; i < r.Investment.MarginalMana.Count; i++)
                    {
                        if (i != 0) w.Token(",");
                        w.Token(r.Investment.MarginalMana[i].ToString("R", CultureInfo.InvariantCulture));
                    }
                    w.Token("]");
                }
                if (value.HasRevivalRestoration)
                {
                    w.Token(",\"AwaitingFullRestoration\":"); w.Token(r.AwaitingFullRestoration ? "true" : "false");
                }
                w.Token("}");
            }
            w.Token("]}");
        }
        internal static bool TryRead(ContractJsonNode node, int maximumRecords, out MonsterContinuityState value,
            bool hasInvestment = false)
        {
            value = null; var issues = new SpatialIssueCollector(8);
            if (!ContractJson.ValidateShape(node, new[] { "FormatVersion", "Records" }, issues) ||
                !ContractJson.Int(node.Fields[0].Value, out int format) || (hasInvestment ? format != 2 && format != 3 : format != 1) ||
                node.Fields[1].Value.Kind != ContractJsonKind.Array ||
                node.Fields[1].Value.Items.Count > maximumRecords) return false;
            string[] fields = { "AssignmentId", "Level", "Health", "RevivalRequired" };
            if (hasInvestment) fields = fields.Concat(new[] { "VerifiedBaseMana", "ProvenFromLevel", "MarginalMana" }).ToArray();
            if (format == 3) fields = fields.Append("AwaitingFullRestoration").ToArray();
            var records = new List<MonsterContinuityRecord>();
            foreach (var n in node.Fields[1].Value.Items)
            {
                if (!ContractJson.ValidateShape(n, fields, issues) ||
                    !ContractJson.String(n.Fields[0].Value, out var id) || string.IsNullOrWhiteSpace(id) ||
                    !ContractJson.Int(n.Fields[1].Value, out int level) || level <= 0 ||
                    !ContractJson.Int(n.Fields[2].Value, out int hp) || hp < 0 || n.Fields[3].Value.Kind != ContractJsonKind.Boolean) return false;
                MonsterInvestment investment = null;
                if (hasInvestment && !TryReadInvestment(n, level, out investment)) return false;
                if (format == 3 && n.Fields[7].Value.Kind != ContractJsonKind.Boolean) return false;
                records.Add(new MonsterContinuityRecord(id, level, hp, n.Fields[3].Value.Text == "true", investment,
                    format == 3 && n.Fields[7].Value.Text == "true"));
            }
            value = new MonsterContinuityState(records.ToArray(), hasInvestment, format == 3); return true;
        }

        private static bool TryReadInvestment(ContractJsonNode node, int level, out MonsterInvestment investment)
        {
            investment = null;
            var baseline = node.Fields[4].Value;
            double? baseMana = null;
            if (baseline.Kind != ContractJsonKind.Null)
            {
                if (!TryReadMana(baseline, out double paid)) return false;
                baseMana = paid;
            }
            var marginal = node.Fields[6].Value;
            if (!ContractJson.Int(node.Fields[5].Value, out int from) || from < 1 || from > level ||
                marginal.Kind != ContractJsonKind.Array || marginal.Items.Count != level - from) return false;
            var payments = new double[marginal.Items.Count];
            for (int index = 0; index < payments.Length; index++)
                if (!TryReadMana(marginal.Items[index], out payments[index])) return false;
            investment = new MonsterInvestment(baseMana, from, payments);
            return investment.Valid(level);
        }

        private static bool TryReadMana(ContractJsonNode node, out double value)
        {
            value = 0;
            return node.Kind == ContractJsonKind.Number &&
                double.TryParse(node.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                Economy.StructuralEconomySnapshot.Nonnegative(value) && !node.Text.StartsWith("-", StringComparison.Ordinal) &&
                node.Text == value.ToString("R", CultureInfo.InvariantCulture);
        }

        internal static long RequiredReserve(DetachedCanonicalSpatialSaveState spatial, MonsterRecoveryRules rules,
            MonsterContinuityState continuity = null)
        {
            var records = continuity?.HasInvestment == true
                ? continuity.Records.ToDictionary(r => r.AssignmentId, StringComparer.Ordinal) : null;
            return spatial.Floors.Where(f => f.ActivationState == FloorActivationState.Active).SelectMany(f => f.RoomContents.Assignments)
                .Where(a => a.CategoryId == CanonicalSpatialSaveContracts.MonsterCategoryId)
                .Aggregate(0L, (total, a) => checked(total + (long)(records == null ? rules.Readiness(a.OptionId) :
                    rules.Readiness(a.OptionId, records[a.AssignmentId])) * rules.ManaPerHealth));
        }

        // What one monster adds to the required reserve. Without a record it is a new one, at the level it is bought at.
        internal static long RequiredReserve(string option, MonsterRecoveryRules rules, MonsterContinuityRecord record)
        {
            int maximum = record != null ? rules.MaximumHealth(option, record) :
                rules.Progression != null && rules.Progression.TryGetStats(option, rules.InitialLevel, out var stats)
                    ? stats.MaxHealth : rules.MaximumHealth(option);
            return checked((long)rules.ReadinessForMaximum(maximum) * rules.ManaPerHealth);
        }

        internal static long RequiredReserve(string option, MonsterRecoveryRules rules, int level) =>
            rules.Progression.TryGetStats(option, level, out var stats)
                ? checked((long)rules.ReadinessForMaximum(stats.MaxHealth) * rules.ManaPerHealth)
                : throw new ArgumentOutOfRangeException(nameof(level));

        // The caller supplies vacancy and owns the final atomic publication.
        internal static DungeonRestorationResult RestoreVacant(MonsterContinuityState value,
            DetachedCanonicalSpatialSaveState spatial, MonsterRecoveryRules rules, double wallet, ISet<string> occupiedFloors,
            TrapRestorationRules trapRules, TrapApparatusState traps, CorridorContentAuthority corridor)
        {
            var eligible = RecoveryOrder(value, spatial, rules, wallet, occupiedFloors);
            double afterMandatory = RecoverRequired(eligible, value.HasRevivalRestoration, rules, wallet, out bool monstersPending);
            double afterReusable = afterMandatory;
            bool trapsPending = false;
            long reserve = trapRules != null || value.HasRevivalRestoration ? RequiredReserve(spatial, rules, value) : 0;
            if (trapRules != null)
                traps = trapRules.Restore(traps, spatial, corridor, occupiedFloors, reserve,
                    afterMandatory, out afterReusable, out trapsPending);

            // Additional authorized reusable resources are restored at this priority.
            double remaining = afterReusable;
            if (value.HasRevivalRestoration && !monstersPending && !trapsPending)
            {
                long protectedMana = rules.OptionalFunding == OptionalRevivalFunding.UsableManaOnly ? reserve : 0;
                foreach (var (assignment, monster) in eligible)
                {
                    if (!monster.AwaitingFullRestoration) continue;
                    int maximum = rules.MaximumHealth(assignment.OptionId, monster);
                    if (!RestoreHealth(monster, maximum, rules.ManaPerHealth, protectedMana, ref remaining, exact: true))
                        break;
                    monster.AwaitingFullRestoration = false;
                }
            }
            return new DungeonRestorationResult(remaining, wallet - afterMandatory, afterReusable - remaining,
                afterMandatory - afterReusable, traps);
        }

        internal static double Recover(MonsterContinuityState value, DetachedCanonicalSpatialSaveState spatial,
            MonsterRecoveryRules rules, double wallet, ISet<string> occupiedFloors) =>
            RecoverRequired(RecoveryOrder(value, spatial, rules, wallet, occupiedFloors),
                value.HasRevivalRestoration, rules, wallet, out _);

        private static (RoomContentAssignment Assignment, MonsterContinuityRecord Monster)[] RecoveryOrder(
            MonsterContinuityState value, DetachedCanonicalSpatialSaveState spatial, MonsterRecoveryRules rules,
            double wallet, ISet<string> occupiedFloors)
        {
            if (!Economy.StructuralEconomySnapshot.Nonnegative(wallet) || occupiedFloors == null || !Valid(value, spatial, rules, int.MaxValue))
                throw new ArgumentException(MonsterRecoveryRules.Invalid);
            var records = value.Records.ToDictionary(r => r.AssignmentId, StringComparer.Ordinal);
            return spatial.Floors.Where(f => f.ActivationState == FloorActivationState.Active && !occupiedFloors.Contains(f.FloorInstanceId))
                .OrderBy(f => f.FloorIndex).ThenBy(f => f.FloorInstanceId, StringComparer.Ordinal)
                .SelectMany(f => f.RoomContents.Assignments.Where(a => a.CategoryId == CanonicalSpatialSaveContracts.MonsterCategoryId)
                    .OrderBy(a => a.Sequence).ThenBy(a => a.AssignmentId, StringComparer.Ordinal))
                .Select(a => (a, records[a.AssignmentId])).ToArray();
        }

        private static double RecoverRequired((RoomContentAssignment Assignment, MonsterContinuityRecord Monster)[] eligible,
            bool trackRevival, MonsterRecoveryRules rules, double wallet, out bool pending)
        {
            foreach (bool revival in new[] { false, true })
                foreach (var (assignment, monster) in eligible)
                {
                    int readiness = rules.Readiness(assignment.OptionId, monster);
                    if (monster.RevivalRequired != revival || monster.Health >= readiness) continue;
                    if (!RestoreHealth(monster, readiness, rules.ManaPerHealth, 0, ref wallet, exact: trackRevival))
                    {
                        pending = true;
                        return wallet;
                    }
                    if (revival)
                    {
                        monster.RevivalRequired = false;
                        monster.AwaitingFullRestoration = trackRevival &&
                            monster.Health < rules.MaximumHealth(assignment.OptionId, monster);
                    }
                }
            pending = false;
            return wallet;
        }

        private static bool RestoreHealth(MonsterContinuityRecord monster, int target, int price, long protectedMana,
            ref double wallet, bool exact)
        {
            double available = Math.Max(0, wallet - protectedMana);
            int restored = (int)Math.Min(target - monster.Health, Math.Floor(available / price));
            if (restored <= 0) return false;
            long cost = checked((long)restored * price);
            double next = wallet - cost;
            if (exact && (next < protectedMana || wallet - next != cost))
                throw new InvalidOperationException(MonsterRecoveryRules.Invalid);
            wallet = next;
            monster.Health += restored;
            return monster.Health == target;
        }
    }

    internal readonly struct DungeonRestorationResult
    {
        internal readonly double Wallet, MandatoryHealing, OptionalHealing, TrapRestoration;
        internal readonly TrapApparatusState Traps;
        internal double MonsterHealing => MandatoryHealing + OptionalHealing;

        internal DungeonRestorationResult(double wallet, double mandatory, double optional, double trap, TrapApparatusState traps)
        { Wallet = wallet; MandatoryHealing = mandatory; OptionalHealing = optional; TrapRestoration = trap; Traps = traps; }
    }
}
