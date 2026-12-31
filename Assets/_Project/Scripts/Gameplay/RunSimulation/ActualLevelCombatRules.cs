using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.RunSimulation
{
    internal sealed class ActualLevelCombatRules
    {
        internal const string Executable = "run.executable.actual-level-combat.v1";
        internal const string Invalid = "combat.actual_level.invalid_configuration";
        internal const int MaximumSupportedLevel = 20;
        private const string AuthoredRulesSha256 = "69a04eeadab3d7a8f60ff321bf6ad76c0871087d49bf372e4e939121f68b940e";
        private const string Workbook = "9dde2302cd18300bcad619e8ddc568bbed09d223bce0301f836f7ce814953311";
        private static readonly string[] Attributes = { "STR", "DEX", "CON", "INT", "WIS", "CHA" };
        private static readonly string[] Subtypes = { "Slashing", "Piercing", "Bludgeoning", "Arcane", "Fire", "Ice",
            "Water", "Earth", "Lightning", "Radiant", "Necrotic" };
        // What an enabled profile can do.
        private static readonly string[] Abilities = { "Basic attack", "Precision Shot", "Shaman Support", "Shield Brace",
            "Rallying Order", "Dread Presence" };

        [Serializable] private sealed class Data
        {
            public int Version, WithdrawalRounds;
            public string WorkbookSha256;
            public string[] Subtypes;
            public double HpCon, AttackWeight, PhysicalDex, PhysicalWeight, MagicalDex, MagicalWeight, InitiativeDex;
            public double SubtypeCap, WeaknessCap, CombinedCap, DeathPerLevel, EliteFactor, MonsterFactor;
            public double[] ActionCoefficients;
            public Profile[] Profiles;
        }

        [Serializable] private sealed class Profile
        {
            public int SourceRow, Range;
            public string Id, AttackAttribute, PhysicalSecondary, MagicalSecondary, Subtype, Action, Ability, Category, Positioning;
            public bool Monster, Enabled;
            public double[] Start, Growth, SubtypeReductions;
            public double HpAnchor, AttackAnchor, PhysicalInnate, MagicalInnate, InitiativeAnchor;
            public double WoundedThreshold, WoundedMitigation;
        }

        private readonly byte[] source;
        private readonly Data data;
        private readonly Dictionary<string, Profile> profiles;
        internal string Identity { get; }
        internal byte[] Source => (byte[])source.Clone();
        internal int WithdrawalRounds => data.WithdrawalRounds;
        internal IEnumerable<string> ProfileIds => data.Profiles.Select(p => p.Id);
        internal IEnumerable<string> AdventurerIds => data.Profiles.Where(p => !p.Monster).Select(p => p.Id);
        // Every monster that may fight: the kinds that can be bought, and their classes (MonsterProgressionRules knows which is which).
        internal IEnumerable<string> EnabledMonsterIds => data.Profiles.Where(p => p.Monster && p.Enabled).Select(p => p.Id);
        internal bool IsEnabledMonster(string id) => id != null && profiles.TryGetValue(id, out var profile) &&
            profile.Monster && profile.Enabled;

        internal static ActualLevelCombatRules Load()
        {
            var asset = Resources.Load<TextAsset>("actual_level_combat");
            return new ActualLevelCombatRules(asset?.bytes);
        }

        internal ActualLevelCombatRules(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 64 * 1024) throw new ArgumentException(Invalid);
            // This executable admits only the reviewed authored rules. Normalize Git's
            // line endings so the captured identity is portable across checkouts.
            string authored = new UTF8Encoding(false, true).GetString(bytes).Replace("\r\n", "\n");
            source = Encoding.UTF8.GetBytes(authored);
            Identity = RunCheckpointCodec.Identity(source);
            if (Identity != AuthoredRulesSha256) throw new ArgumentException(Invalid);
            data = JsonUtility.FromJson<Data>(authored);
            if (data == null || data.Version != 1 || data.WorkbookSha256 != Workbook ||
                data.Subtypes == null || !data.Subtypes.SequenceEqual(Subtypes) ||
                data.Profiles?.Length != 28 || data.Profiles.Any(p => p == null) ||
                !data.Profiles.Select(p => p.SourceRow).OrderBy(row => row).SequenceEqual(Enumerable.Range(5, 28)) ||
                !data.Profiles.Select(p => p.Id).SequenceEqual(data.Profiles.Select(p => p.Id).Distinct(StringComparer.Ordinal)
                    .OrderBy(id => id, StringComparer.Ordinal)) ||
                data.Profiles.Any(p => !p.Monster && !p.Enabled) ||
                data.ActionCoefficients?.Length != 5 || data.ActionCoefficients.Any(c => Number(c, 0, 1) == 0) ||
                data.WithdrawalRounds <= 0 || Number(data.DeathPerLevel, 0, 100) <= 0 ||
                Number(data.EliteFactor, 1, 10) < 1 || Number(data.MonsterFactor, 0, 1) <= 0 ||
                Number(data.SubtypeCap, 0, 1) > Number(data.CombinedCap, 0, 1) ||
                Number(data.WeaknessCap, 0, 1) == 0)
                throw new ArgumentException(Invalid);
            foreach (var weight in new[] { data.HpCon, data.AttackWeight, data.PhysicalDex, data.PhysicalWeight,
                data.MagicalDex, data.MagicalWeight, data.InitiativeDex })
                if (Number(weight, 0, 1) == 0) throw new ArgumentException(Invalid);
            profiles = data.Profiles.ToDictionary(p => p.Id, StringComparer.Ordinal);
            foreach (var p in data.Profiles)
            {
                if (!Regex.IsMatch(p.Id ?? "", "^[a-z][a-z0-9_.]{1,95}$") ||
                    p.Monster == p.Id.StartsWith("adventurer.class.", StringComparison.Ordinal) ||
                    p.Start?.Length != 6 || p.Growth?.Length != 6 || p.SubtypeReductions?.Length != Subtypes.Length ||
                    Array.IndexOf(Attributes, p.AttackAttribute) < 0 || Array.IndexOf(Attributes, p.PhysicalSecondary) < 0 ||
                    Array.IndexOf(Attributes, p.MagicalSecondary) < 0 || Array.IndexOf(Subtypes, p.Subtype) < 0 ||
                    p.Range <= 0 || p.Range > 64 || ActionIndex(p.Action) < 0 ||
                    (p.Category != "Physical" && p.Category != "Magical") ||
                    (p.Category == "Magical") != (Array.IndexOf(Subtypes, p.Subtype) >= 3) ||
                    (p.Positioning != "LineOfSight" && (p.Positioning != "Adjacent" || p.Range != 1)) ||
                    string.IsNullOrWhiteSpace(p.Ability) || p.Enabled && !Abilities.Contains(p.Ability))
                    throw new ArgumentException(Invalid);
                foreach (var reduction in p.SubtypeReductions) Number(reduction, -1, 1);
                Number(p.WoundedThreshold, 0, 1);
                Number(p.WoundedMitigation, 0, 1);
                for (int level = 1; level <= MaximumSupportedLevel; level++) Resolve(p.Id, level);
            }
        }

        internal ActualCombatStats Resolve(string id, int level, bool requireEnabled = false, EliteBonus elite = null)
        {
            if (id == null || !profiles.TryGetValue(id, out var p) || level < 1 || level > MaximumSupportedLevel || requireEnabled && !p.Enabled)
                throw new ArgumentException(Invalid);
            var attributes = p.Start.Select((value, i) => Round(Number(value, 0, 500) +
                (level - 1) * Number(p.Growth[i], 0, 50), 10)).ToArray();
            decimal Attribute(string key) => attributes[Array.IndexOf(Attributes, key)] / 10m;
            decimal dex = Attribute("DEX");
            int hp = Round(Number(p.HpAnchor, 0, 500) + Attribute("CON") * (decimal)data.HpCon, 1);
            if (hp == 0) throw new ArgumentException(Invalid);
            int power = Round(Number(p.AttackAnchor, 0, 500) + Attribute(p.AttackAttribute) * (decimal)data.AttackWeight, 10);
            if (elite != null)
            {
                hp = Round(hp * (100 + elite.HealthPercent) / 100m, 1);
                power = Round(power * (100 + elite.PowerPercent) / 100m, 1);
            }
            return new ActualCombatStats(level, hp, attributes, power,
                Round(Number(p.InitiativeAnchor, 0, 500) + dex * (decimal)data.InitiativeDex, 10),
                Round(dex * (decimal)data.PhysicalDex + Attribute(p.PhysicalSecondary) * (decimal)data.PhysicalWeight +
                    Number(p.PhysicalInnate, 0, 100), 10),
                Round(dex * (decimal)data.MagicalDex + Attribute(p.MagicalSecondary) * (decimal)data.MagicalWeight +
                    Number(p.MagicalInnate, 0, 100), 10), p.Action, p.Subtype, p.Range, p.Category, p.Positioning == "Adjacent");
        }

        internal TypedAttack ResolveAttack(ActualCombatStats actor, string targetProfile, ActualCombatStats target, int remaining) =>
            ResolveAttack(actor, targetProfile, target, remaining, 0m);

        internal TypedAttack ResolveSpatialAttack(ActualCombatStats actor, string targetProfile, ActualCombatStats target,
            int remaining, int incomingTacticalPercent, int outgoingPercent = 0, int protectionPercent = 0)
        {
            if (remaining <= 0 || incomingTacticalPercent < 100 || outgoingPercent <= -100 || protectionPercent < 0)
                throw new ArgumentOutOfRangeException(nameof(incomingTacticalPercent));
            return ResolveAttack(actor, targetProfile, target, remaining, (incomingTacticalPercent - 100) / 100m, outgoingPercent, protectionPercent / 100m);
        }

        private TypedAttack ResolveAttack(ActualCombatStats actor, string targetProfile, ActualCombatStats target,
            int remaining, decimal tacticalPenalty, int outgoingPercent = 0, decimal shield = 0m)
        {
            // Help makes the attack itself stronger and fear makes it weaker, to a tenth, before any defense (DL-GAME-039 to 041).
            int power = outgoingPercent == 0 ? actor.Attack : Round(actor.Attack * (100 + outgoingPercent) / 100m, 1);
            int subtype = Array.IndexOf(Subtypes, actor.Subtype);
            int defense = actor.Category == "Physical" ? target.PhysicalDefense : target.MagicalDefense;
            decimal weakness = (decimal)data.WeaknessCap;
            decimal reduction = (decimal)profiles[targetProfile].SubtypeReductions[subtype];
            reduction = Math.Max(-weakness, Math.Min((decimal)data.SubtypeCap, reduction));
            // A badly hurt monster with resilience takes less damage. Its health before the attack decides.
            // A raised shield protects as well.
            decimal resilience = IsWounded(targetProfile, target, remaining) ? (decimal)profiles[targetProfile].WoundedMitigation : 0m;
            decimal protection = shield + resilience;
            // Apply the eligible terrain disadvantage once with other incoming
            // tactical modifiers, then use the existing combined cap and HP rounding.
            decimal Applied(decimal more) => Math.Max(-weakness, Math.Min((decimal)data.CombinedCap, reduction - tacticalPenalty + more));
            int Damage(decimal more) => Math.Min(remaining, Round(Math.Max(0, power - defense) / 10m * (1m - Applied(more)), 1));
            int damage = Damage(protection);
            // What the protection alone has saved, in health that would really have been lost (AP5.03).
            int prevented = protection == 0m ? 0 : Math.Max(0, Damage(0m) - damage);
            // And of that what only the resilience has saved, with everything else unchanged (D185, DL-GAME-040).
            int endured = resilience == 0m ? 0 : Math.Max(0, Damage(shield) - damage);
            return new TypedAttack(actor.Action, actor.Subtype, actor.Category, actor.Level, power, defense, reduction, Applied(protection), damage, prevented, endured);
        }

        internal bool IsWounded(string profile, ActualCombatStats stats, int health) =>
            health <= (decimal)profiles[profile].WoundedThreshold * stats.MaxHealth;

        // A strong attack counts as a physical or a magical skill.
        internal decimal Spill(TypedAttack action, bool monster, bool skill = false) => action.Power / 10m *
            (decimal)data.ActionCoefficients[skill ? action.Category == "Physical" ? 3 : 4 : ActionIndex(action.Action)] *
            (monster ? (decimal)data.MonsterFactor : 1m);

        // The mana that a used ability gives, when it is not an attack.
        internal decimal AbilitySpill(int level, int manaPercent) => level * manaPercent / 100m * (decimal)data.MonsterFactor;

        internal decimal Death(int level, bool elite) => level * (decimal)data.DeathPerLevel *
            (elite ? (decimal)data.EliteFactor : 1m);

        private static int ActionIndex(string name) => name switch { "Melee" => 0, "Ranged" => 1, "Magic" => 2, _ => -1 };
        private static int Round(decimal value, int scale) =>
            checked((int)decimal.Round(value * scale, 0, MidpointRounding.AwayFromZero));
        private static decimal Number(double value, decimal min, decimal max)
        {
            if (!double.IsFinite(value) || value < (double)min || value > (double)max) throw new ArgumentException(Invalid);
            decimal result = decimal.Parse(DungeonSpatial.SaveNumber.Write(value), NumberStyles.Float,
                CultureInfo.InvariantCulture);
            if (decimal.Round(result, 6) != result) throw new ArgumentException(Invalid);
            return result;
        }
    }

    internal sealed class ActualCombatStats
    {
        internal readonly int Level, MaxHealth, Attack, Initiative, PhysicalDefense, MagicalDefense, Range;
        internal readonly IReadOnlyList<int> Attributes;
        internal readonly string Action, Subtype, Category;
        internal readonly bool Adjacent;
        internal ActualCombatStats(int level, int hp, int[] attributes, int attack, int initiative, int physical,
            int magical, string action, string subtype, int range, string category, bool adjacent)
        {
            Level = level; MaxHealth = hp; Attributes = Array.AsReadOnly(attributes); Attack = attack;
            Initiative = initiative; PhysicalDefense = physical; MagicalDefense = magical;
            Action = action; Subtype = subtype; Category = category; Adjacent = adjacent; Range = range;
        }
    }

    internal sealed class TypedAttack
    {
        internal readonly string Action, Subtype, Category;
        internal readonly int Level, Power, Defense, Damage, Prevented, Endured;
        internal readonly decimal SubtypeReduction, AppliedReduction;
        internal TypedAttack(string action, string subtype, string category, int level, int power, int defense, decimal reduction,
            decimal applied, int damage, int prevented = 0, int endured = 0)
        {
            Action = action; Subtype = subtype; Category = category; Level = level; Power = power; Defense = defense;
            SubtypeReduction = reduction; AppliedReduction = applied; Damage = damage; Prevented = prevented; Endured = endured;
        }
    }
}
