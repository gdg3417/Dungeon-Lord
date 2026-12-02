using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Economy
{
    internal sealed class ActiveManaRules
    {
        internal const string Invalid = "run.active_mana.invalid";
        internal string Reference { get; }
        internal double DeathManaPerLevel { get; }
        internal double EliteMultiplier { get; }
        internal double DamageCoefficient { get; }

        internal ActiveManaRules(byte[] bytes, SpatialSerializedInputLimits limits)
        {
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            if (!ContractJson.TryParse(bytes, limits, issues, out var node, allowWhitespace: true) ||
                !ContractJson.ValidateShape(node,
                    new[] { "FormatVersion", "DeathManaPerLevel", "EliteMultiplier", "DamageCoefficient" }, issues) ||
                !RecoveryEpisode.TryInteger(node.Fields[0].Value, out long version) || version != 1)
                throw new ArgumentException(Invalid);

            DeathManaPerLevel = Positive(node.Fields[1].Value);
            EliteMultiplier = Positive(node.Fields[2].Value);
            DamageCoefficient = Positive(node.Fields[3].Value);
            if (EliteMultiplier < 1 || DamageCoefficient > 1)
                throw new ArgumentException(Invalid);
            Reference = SpatialContractSha256.Compute(bytes);
        }

        private static double Positive(ContractJsonNode value)
        {
            if (value.Kind != ContractJsonKind.Number ||
                !double.TryParse(value.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ||
                !double.IsFinite(number) || number <= 0)
                throw new ArgumentException(Invalid);
            return number;
        }

        // Called only by the two canonical terminal writers after simulation. The
        // roster and combat evidence are produced by that execution, never by save history.
        internal RunActiveManaReport Stage(SaveData candidate, RunOutcomeRecord outcome,
            RunSimulationConfig heatConfiguration, PassiveOnlineManaConfigurationSnapshot heatEfficiency,
            StructuralEconomySnapshot economy)
        {
            var party = outcome?.Party;
            if (party == null || party.RunId != outcome.RunId || !CombatC0Diagnostics.IsCombatC2(outcome) ||
                outcome.CombatEvents == null || outcome.CombatMonsters == null || outcome.ActiveMana != null ||
                candidate?.structureRuntime == null || !StructuralEconomySnapshot.Nonnegative(candidate.structureRuntime.ManaReserve))
                throw new InvalidOperationException(Invalid);
            var heat = CurrentHeatTierResolver.Resolve(heatConfiguration, candidate.structureRuntime.Heat);
            if (!heat.RuleResolved || !heatEfficiency.TryGetHeatEfficiency(heat.TierId, out double efficiency))
                throw new InvalidOperationException(Invalid);

            var memberMultipliers = new Dictionary<string, double>(StringComparer.Ordinal);
            double deaths = 0;
            foreach (var member in party.Members)
            {
                if (member.Level <= 0) throw new InvalidOperationException(Invalid);
                double multiplier = member.IsElite ? EliteMultiplier : 1;
                memberMultipliers.Add(CombatC0Kernel.MemberId(party, member.MemberOrdinal), multiplier);
                if (!member.IsActive)
                    deaths += member.Level * DeathManaPerLevel * multiplier;
            }
            var monsterIds = outcome.CombatMonsters.Select(m => CombatC0Kernel.MonsterId(party, m.AssignmentId))
                .ToHashSet(StringComparer.Ordinal);
            double spill = 0;
            foreach (var attack in outcome.CombatEvents)
            {
                if (attack.Kind != CombatC0EventKind.Attack) continue;
                if (attack.RunId != party.RunId || attack.Reason != CombatC0Reason.Legal || attack.Damage < 0)
                    throw new InvalidOperationException(Invalid);
                if (memberMultipliers.TryGetValue(attack.ActorId, out double multiplier) && monsterIds.Contains(attack.TargetId))
                    spill += attack.Damage * DamageCoefficient * multiplier;
            }
            if (!StructuralEconomySnapshot.Nonnegative(deaths + spill))
                throw new InvalidOperationException(Invalid);
            var modifier = new[] { new FormulaModifier("mana.active.heat", ModifierBucket.Heat,
                ModifierType.MultiplicativePercent, efficiency - 1) };
            var formula = new FormulaEngine();
            // These are wallet amounts, like passive tick awards, rather than rounded hourly rates.
            double deathMana = formula.Evaluate(new FormulaInput(deaths, modifier)).AfterHeat;
            double damageMana = formula.Evaluate(new FormulaInput(spill, modifier)).AfterHeat;
            if (!StructuralEconomySnapshot.Nonnegative(deathMana + damageMana))
                throw new InvalidOperationException(Invalid);
            double prior = candidate.structureRuntime.ManaReserve;
            double wallet = economy.AddWithinCapacity(prior, deathMana + damageMana);
            var report = new RunActiveManaReport(deathMana, damageMana, prior, wallet);
            candidate.structureRuntime.ManaReserve = wallet;
            outcome.ActiveMana = report;
            return report;
        }
    }

    internal sealed class RunActiveManaReport
    {
        internal double DeathMana { get; }
        internal double DamageMana { get; }
        internal double WalletBefore { get; }
        internal double WalletAfter { get; }
        internal double Credited => WalletAfter - WalletBefore;

        internal RunActiveManaReport(double deathMana, double damageMana, double walletBefore, double walletAfter)
        {
            DeathMana = deathMana;
            DamageMana = damageMana;
            WalletBefore = walletBefore;
            WalletAfter = walletAfter;
        }
    }
}
