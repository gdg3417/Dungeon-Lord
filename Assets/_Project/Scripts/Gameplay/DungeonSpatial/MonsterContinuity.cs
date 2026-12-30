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
        // Classes, latest visits and achievements exist together, only in native saves.
        internal bool HasProfiles => Achievements != null;
        internal IReadOnlyList<MonsterAchievement> Achievements { get; }
        internal MonsterContinuityRecord[] Records;
        internal MonsterContinuityState(MonsterContinuityRecord[] records, bool hasInvestment = false, bool hasRevivalRestoration = false,
            IEnumerable<MonsterAchievement> achievements = null)
        {
            if (hasRevivalRestoration && !hasInvestment || achievements != null && !hasRevivalRestoration)
                throw new ArgumentException(MonsterRecoveryRules.Invalid);
            Records = records; HasInvestment = hasInvestment; HasRevivalRestoration = hasRevivalRestoration;
            Achievements = achievements == null ? null : Array.AsReadOnly(achievements.ToArray());
        }
        public IReadOnlyList<MonsterContinuityRecord> Inspect() => Array.AsReadOnly((MonsterContinuityRecord[])Records.Clone());
        internal MonsterContinuityState Copy() => With(Records.Select(r => r.Copy()));
        internal MonsterContinuityState With(IEnumerable<MonsterContinuityRecord> records) =>
            new MonsterContinuityState(records.ToArray(), HasInvestment, HasRevivalRestoration, Achievements);
        internal MonsterContinuityState With(IEnumerable<MonsterAchievement> achievements) => new MonsterContinuityState(Records, HasInvestment,
            HasRevivalRestoration, achievements.OrderBy(item => item.Id, StringComparer.Ordinal));
        internal static MonsterContinuityState Empty(bool hasInvestment = false, bool hasRevivalRestoration = false, bool hasProfiles = false) =>
            new MonsterContinuityState(Array.Empty<MonsterContinuityRecord>(), hasInvestment, hasRevivalRestoration,
                hasProfiles ? Array.Empty<MonsterAchievement>() : null);

        // What a party meets: the monsters themselves, without the memory of the dungeon.
        internal MonsterContinuityState ForParty() => !HasProfiles ? Copy() : new MonsterContinuityState(
            Records.Select(r => r.Copy(latestVisit: null)).ToArray(), HasInvestment, HasRevivalRestoration, Array.Empty<MonsterAchievement>());

        // Records are in the order of their names.
        internal MonsterContinuityRecord Find(string assignment)
        {
            int low = 0, high = Records.Length - 1;
            while (low <= high)
            {
                int middle = (low + high) / 2, order = string.CompareOrdinal(Records[middle].AssignmentId, assignment);
                if (order == 0) return Records[middle];
                if (order < 0) low = middle + 1; else high = middle - 1;
            }
            return null;
        }

        internal MonsterContinuityState AdoptHistoricalCondition(bool hasRevivalRestoration = false) => !HasInvestment
            ? new MonsterContinuityState(Records.Select(record => new MonsterContinuityRecord(record.AssignmentId,
                record.Level, record.Health, record.RevivalRequired, MonsterInvestment.Historical())).ToArray(), true, hasRevivalRestoration)
            : throw new InvalidOperationException(MonsterRecoveryRules.Invalid);
    }

    internal readonly struct MonsterAchievement
    {
        internal readonly string Id;
        internal readonly int Count;
        internal MonsterAchievement(string id, int count) { Id = id; Count = count; }
    }

    internal enum NoAttackReason { None, DefeatedFirst, NobodyInReach }

    /// <summary>What a monster did in the latest visit that it met.</summary>
    internal sealed class MonsterVisit
    {
        internal const int Size = 8;
        private readonly int[] numbers;
        internal int Visit => numbers[0];
        internal int Attacks => numbers[1];
        internal int Dealt => numbers[2];
        internal int Received => numbers[3];
        internal int Prevented => numbers[4];
        internal int Helps => numbers[5];
        internal int ExtraDamage => numbers[6];
        internal NoAttackReason NoAttack => (NoAttackReason)numbers[7];
        internal IReadOnlyList<int> Numbers => numbers;

        internal MonsterVisit(int visit, int attacks, int dealt, int received, int prevented, int helps, int extraDamage, NoAttackReason noAttack)
            : this(new[] { visit, attacks, dealt, received, prevented, helps, extraDamage, (int)noAttack }) { }
        internal MonsterVisit(int[] numbers)
        {
            if (numbers.Length != Size || numbers[0] < 1 || numbers.Any(number => number < 0) ||
                numbers[7] > (int)NoAttackReason.NobodyInReach) throw new ArgumentException(MonsterRecoveryRules.Invalid);
            this.numbers = numbers;
        }

        // This visit and what the monster has just done in it. Attacks and help belong together: who did neither has a reason.
        internal static MonsterVisit Add(MonsterVisit latest, int visit, bool fallen, int attacks, int dealt, int received, int prevented,
            int helps, int extraDamage)
        {
            var old = latest?.Visit == visit ? latest.numbers : new[] { visit, 0, 0, 0, 0, 0, 0, 0 };
            checked { attacks += old[1]; helps += old[5]; }
            var reason = attacks + (long)helps > 0 ? NoAttackReason.None :
                fallen || old[7] == (int)NoAttackReason.DefeatedFirst ? NoAttackReason.DefeatedFirst : NoAttackReason.NobodyInReach;
            return checked(new MonsterVisit(visit, attacks, old[2] + dealt, old[3] + received, old[4] + prevented, helps, old[6] + extraDamage, reason));
        }
    }

    public sealed class MonsterContinuityRecord
    {
        public string AssignmentId { get; }
        public int Level { get; }
        public int Health { get; internal set; }
        public bool RevivalRequired { get; internal set; }
        public bool AwaitingFullRestoration { get; internal set; }
        internal MonsterInvestment Investment { get; }
        // Its class. None: it is plain.
        internal string ActiveProfile { get; }
        internal MonsterVisit LatestVisit { get; set; } // None: it has met nobody yet.
        // The one answer to which values, reach and look a monster of this kind has now.
        internal string ProfileOf(string kind) => ActiveProfile ?? kind;
        internal MonsterContinuityRecord(string id, int level, int health, bool revival, MonsterInvestment investment = null,
            bool awaitingFullRestoration = false, string activeProfile = null, MonsterVisit latestVisit = null)
        {
            ActiveProfile = activeProfile; LatestVisit = latestVisit;
            AssignmentId = id; Level = level; Health = health; RevivalRequired = revival;
            Investment = investment; AwaitingFullRestoration = awaitingFullRestoration;
        }
        internal MonsterContinuityRecord Copy() => Copy(LatestVisit);
        internal MonsterContinuityRecord Copy(MonsterVisit latestVisit) => new MonsterContinuityRecord(AssignmentId, Level, Health,
            RevivalRequired, Investment, AwaitingFullRestoration, ActiveProfile, latestVisit);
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
            Progression != null && Progression.TryGetStats(record.ProfileOf(option), record.Level, out var stats)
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
                if (rules == null || value.HasInvestment && rules.Progression == null ||
                    value.HasProfiles && !(rules.Progression.ValidAchievements(value.Achievements) && BossesFit(value, spatial, rules.Progression))) return false;
                return value.Records.All(r => owned.TryGetValue(r.AssignmentId, out var option) &&
                    (value.HasInvestment ? r.Investment?.Valid(r.Level) == true : r.Investment == null && r.Level == rules.InitialLevel) &&
                    ProfilesValid(value, r, option, rules) &&
                    r.Health >= 0 && r.Health <= rules.MaximumHealth(option, r) && (r.Health != 0 || r.RevivalRequired) &&
                    (!r.RevivalRequired || r.Health < rules.Readiness(option, r)) &&
                    (!r.AwaitingFullRestoration || value.HasRevivalRestoration && !r.RevivalRequired &&
                        r.Health < rules.MaximumHealth(option, r)));
            }
            catch { return false; }
        }
        // A monster has only forms and classes of its own kind that were paid, and uses one of them or none.
        private static bool ProfilesValid(MonsterContinuityState value, MonsterContinuityRecord record, string kind, MonsterRecoveryRules rules)
        {
            var paid = record.Investment?.Profiles ?? Array.Empty<ProfilePayment>();
            if (!value.HasProfiles) return paid.Count == 0 && record.ActiveProfile == null && record.LatestVisit == null;
            return rules.Progression.ValidPayments(kind, paid, record.ActiveProfile);
        }

        /// <summary>Why this monster may not be a boss where it is, or null. Whoever is no boss may be everywhere.</summary>
        internal static string BossRefusal(DetachedCanonicalSpatialSaveState spatial, string assignment, string profile, MonsterProgressionRules rules)
        {
            string only = rules.OnlyRoom(profile);
            if (only == null) return null;
            foreach (var floor in spatial.Floors)
                if (floor.RoomContents.Assignments.SingleOrDefault(item => item.AssignmentId == assignment) is { } standing)
                    return floor.Layout.Rooms.Any(room => room.RoomInstanceId == standing.RoomInstanceId && room.RoomDefinitionId == only)
                        ? null : MonsterProgressionRules.BossRoom;
            return MonsterProgressionRules.BossStorage;
        }

        // Only a boss that stands in a room needs the room that suits it. One in storage is always right: when its Large Chamber is
        // removed, it lies there, and the save stays valid.
        internal static bool BossesFit(MonsterContinuityState value, DetachedCanonicalSpatialSaveState spatial, MonsterProgressionRules rules) =>
            value.Records.All(record => BossRefusal(spatial, record.AssignmentId, record.ActiveProfile, rules) != MonsterProgressionRules.BossRoom);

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
            return prior.With(next.Select(a => {
                if (old.TryGetValue(a.Id, out var option))
                { if (option != a.Option) throw new ArgumentException(MonsterRecoveryRules.Invalid); return records[a.Id].Copy(); }
                return new MonsterContinuityRecord(a.Id, rules.InitialLevel, rules.MaximumHealth(a.Option), false);
            }));
        }
        internal static void Write(ContractJsonWriter w, MonsterContinuityState value)
        {
            int format = value.HasProfiles ? 4 : value.HasRevivalRestoration ? 3 : value.HasInvestment ? 2 : 1;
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
                    if (r.Investment.BaseMana.HasValue) w.Number(r.Investment.BaseMana.Value); else w.Token("null");
                    w.Token(",\"ProvenFromLevel\":"); w.Token(r.Investment.ProvenFromLevel.ToString(CultureInfo.InvariantCulture));
                    w.Token(",\"MarginalMana\":["); w.Node();
                    for (int i = 0; i < r.Investment.MarginalMana.Count; i++)
                    {
                        if (i != 0) w.Token(",");
                        w.Number(r.Investment.MarginalMana[i]);
                    }
                    w.Token("]");
                }
                if (value.HasRevivalRestoration)
                {
                    w.Token(",\"AwaitingFullRestoration\":"); w.Token(r.AwaitingFullRestoration ? "true" : "false");
                }
                if (value.HasProfiles)
                {
                    w.Token(",\"ActiveProfile\":"); w.String(r.ActiveProfile ?? string.Empty);
                    w.Token(",\"ProfilePayments\":["); w.Node();
                    for (int i = 0; i < r.Investment.Profiles.Count; i++)
                    {
                        if (i != 0) w.Token(",");
                        w.Node(); w.Token("{\"Id\":"); w.String(r.Investment.Profiles[i].Id);
                        w.Token(",\"Mana\":"); w.Number(r.Investment.Profiles[i].Mana); w.Token("}");
                    }
                    w.Token("],\"LatestVisit\":["); w.Node();
                    w.Token(string.Join(",", (r.LatestVisit?.Numbers ?? Array.Empty<int>())
                        .Select(number => number.ToString(CultureInfo.InvariantCulture))));
                    w.Token("]");
                }
                w.Token("}");
            }
            w.Token("]");
            if (value.HasProfiles)
            {
                w.Token(",\"Achievements\":["); w.Node(); first = true;
                foreach (var achievement in value.Achievements)
                {
                    if (!first) w.Token(","); first = false;
                    w.Node(); w.Token("{\"Id\":"); w.String(achievement.Id);
                    w.Token(",\"Count\":"); w.Token(achievement.Count.ToString(CultureInfo.InvariantCulture)); w.Token("}");
                }
                w.Token("]");
            }
            w.Token("}");
        }
        internal static bool TryRead(ContractJsonNode node, int maximumRecords, out MonsterContinuityState value,
            bool hasInvestment = false, bool hasProfiles = false)
        {
            value = null; var issues = new SpatialIssueCollector(8);
            if (!ContractJson.ValidateShape(node, hasProfiles ? new[] { "FormatVersion", "Records", "Achievements" } :
                    new[] { "FormatVersion", "Records" }, issues) || !ContractJson.Int(node.Fields[0].Value, out int format) ||
                (hasProfiles ? format != 4 : hasInvestment ? format != 2 && format != 3 : format != 1) ||
                node.Fields[1].Value.Kind != ContractJsonKind.Array ||
                node.Fields[1].Value.Items.Count > maximumRecords) return false;
            string[] fields = { "AssignmentId", "Level", "Health", "RevivalRequired" };
            if (hasInvestment) fields = fields.Concat(new[] { "VerifiedBaseMana", "ProvenFromLevel", "MarginalMana" }).ToArray();
            if (format >= 3) fields = fields.Append("AwaitingFullRestoration").ToArray();
            if (hasProfiles) fields = fields.Concat(new[] { "ActiveProfile", "ProfilePayments", "LatestVisit" }).ToArray();
            var records = new List<MonsterContinuityRecord>();
            foreach (var n in node.Fields[1].Value.Items)
            {
                if (!ContractJson.ValidateShape(n, fields, issues) ||
                    !ContractJson.String(n.Fields[0].Value, out var id) || string.IsNullOrWhiteSpace(id) ||
                    !ContractJson.Int(n.Fields[1].Value, out int level) || level <= 0 ||
                    !ContractJson.Int(n.Fields[2].Value, out int hp) || hp < 0 || n.Fields[3].Value.Kind != ContractJsonKind.Boolean) return false;
                MonsterInvestment investment = null;
                if (hasInvestment && !TryReadInvestment(n, level, hasProfiles, maximumRecords, out investment)) return false;
                if (format >= 3 && n.Fields[7].Value.Kind != ContractJsonKind.Boolean) return false;
                string profile = null; MonsterVisit visit = null;
                if (hasProfiles && (!ContractJson.String(n.Fields[8].Value, out profile) || !TryReadVisit(n.Fields[10].Value, out visit))) return false;
                records.Add(new MonsterContinuityRecord(id, level, hp, n.Fields[3].Value.Text == "true", investment,
                    format >= 3 && n.Fields[7].Value.Text == "true", string.IsNullOrEmpty(profile) ? null : profile, visit));
            }
            List<MonsterAchievement> achievements = null;
            if (hasProfiles)
            {
                var counts = node.Fields[2].Value;
                if (counts.Kind != ContractJsonKind.Array || counts.Items.Count > maximumRecords) return false;
                achievements = new List<MonsterAchievement>();
                foreach (var item in counts.Items)
                {
                    if (!ContractJson.ValidateShape(item, new[] { "Id", "Count" }, issues) || !ContractJson.String(item.Fields[0].Value, out var id) ||
                        string.IsNullOrWhiteSpace(id) || !ContractJson.Int(item.Fields[1].Value, out int count) || count < 1) return false;
                    achievements.Add(new MonsterAchievement(id, count));
                }
            }
            value = new MonsterContinuityState(records.ToArray(), hasInvestment, format >= 3, achievements); return true;
        }

        private static bool TryReadVisit(ContractJsonNode node, out MonsterVisit visit)
        {
            visit = null;
            if (node.Kind != ContractJsonKind.Array) return false;
            if (node.Items.Count == 0) return true;
            if (node.Items.Count != MonsterVisit.Size) return false;
            var numbers = new int[MonsterVisit.Size];
            for (int i = 0; i < numbers.Length; i++)
                if (!ContractJson.Int(node.Items[i], out numbers[i])) return false;
            try { visit = new MonsterVisit(numbers); }
            catch (ArgumentException) { return false; }
            return true;
        }

        private static bool TryReadInvestment(ContractJsonNode node, int level, bool hasProfiles, int maximumRecords, out MonsterInvestment investment)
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
            var profiles = new List<ProfilePayment>();
            if (hasProfiles)
            {
                var paid = node.Fields[9].Value;
                if (paid.Kind != ContractJsonKind.Array || paid.Items.Count > maximumRecords) return false;
                foreach (var item in paid.Items)
                {
                    if (!ContractJson.ValidateShape(item, new[] { "Id", "Mana" }, new SpatialIssueCollector(8)) ||
                        !ContractJson.String(item.Fields[0].Value, out var id) || !TryReadMana(item.Fields[1].Value, out double mana)) return false;
                    profiles.Add(new ProfilePayment(id, mana));
                }
            }
            investment = new MonsterInvestment(baseMana, from, payments, profiles);
            return investment.Valid(level);
        }

        private static bool TryReadMana(ContractJsonNode node, out double value)
        {
            value = 0;
            return ContractJson.Double(node, out value) && Economy.StructuralEconomySnapshot.Nonnegative(value) && !node.Text.StartsWith("-", StringComparison.Ordinal) &&
                node.Text == ContractJson.NumberText(value, node.ExactNumbers);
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
            TrapRestorationRules trapRules, TrapApparatusState traps, CorridorContentAuthority corridor, RestorationTerms terms = default)
        {
            var eligible = RecoveryOrder(value, spatial, rules, wallet, occupiedFloors);
            double afterMandatory = RecoverRequired(eligible, value.HasRevivalRestoration, rules, wallet, out bool monstersPending, terms.HealingDiscountPercent);
            double afterReusable = afterMandatory;
            bool trapsPending = false;
            long reserve = trapRules != null || value.HasRevivalRestoration ? RequiredReserve(spatial, rules, value) : 0;
            if (trapRules != null)
                traps = trapRules.Restore(traps, spatial, corridor, occupiedFloors, reserve,
                    afterMandatory, out afterReusable, out trapsPending, terms.TrapDiscountPercent);

            // Additional authorized reusable resources are restored at this priority.
            double remaining = afterReusable;
            if (value.HasRevivalRestoration && !monstersPending && !trapsPending)
            {
                long protectedMana = rules.OptionalFunding == OptionalRevivalFunding.UsableManaOnly ? reserve : 0;
                // Those that stood up again first, then with Improved Recovery the survivors.
                foreach (bool raised in terms.HealsFully ? new[] { true, false } : new[] { true })
                    foreach (var (assignment, monster) in eligible)
                    {
                        int maximum = rules.MaximumHealth(assignment.OptionId, monster);
                        if (raised ? !monster.AwaitingFullRestoration : monster.Health >= maximum) continue;
                        if (!RestoreHealth(monster, maximum, rules.ManaPerHealth, protectedMana, ref remaining, exact: true, terms.HealingDiscountPercent))
                            goto done;
                        monster.AwaitingFullRestoration = false;
                    }
                done: ;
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
            bool trackRevival, MonsterRecoveryRules rules, double wallet, out bool pending, int discountPercent = 0)
        {
            foreach (bool revival in new[] { false, true })
                foreach (var (assignment, monster) in eligible)
                {
                    int readiness = rules.Readiness(assignment.OptionId, monster);
                    if (monster.RevivalRequired != revival || monster.Health >= readiness) continue;
                    if (!RestoreHealth(monster, readiness, rules.ManaPerHealth, 0, ref wallet, exact: trackRevival, discountPercent))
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
            ref double wallet, bool exact, int discountPercent)
        {
            double available = Math.Max(0, wallet - protectedMana);
            int restored = (int)Math.Min(target - monster.Health, Math.Floor(available / RestorationTerms.Cost(price, discountPercent)));
            double Cost(int health) => RestorationTerms.Cost(checked((long)health * price), discountPercent);
            // A price with a discount is no whole number, and the division may be off by its last digit.
            if (discountPercent != 0 && restored > 0 && wallet - Cost(restored) < protectedMana) restored--;
            if (restored <= 0) return false;
            double cost = Cost(restored), next = wallet - cost;
            if (exact && (next < protectedMana || discountPercent == 0 && wallet - next != cost))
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
