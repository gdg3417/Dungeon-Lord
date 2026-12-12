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
            StructuralEconomySnapshot economy, RunExecution execution = null)
        {
            var party = outcome?.Party;
            if (party == null || party.RunId != outcome.RunId ||
                outcome.CombatEvents == null || outcome.CombatMonsters == null || outcome.ActiveMana != null ||
                candidate?.structureRuntime == null || !StructuralEconomySnapshot.Nonnegative(candidate.structureRuntime.ManaReserve))
                throw new InvalidOperationException(Invalid);
            double deaths, adventurerSpill, monsterSpill = 0;
            var actualRules = execution?.Combat?.Kernel.ActualRules;
            if (actualRules != null)
            {
                if (execution.Snapshot?.ActiveManaRuleReference != actualRules.Identity)
                    throw new InvalidOperationException(Invalid);
                var actual = ActualCombatMana.Measure(execution, outcome);
                deaths = (double)actual.DeathMana;
                adventurerSpill = (double)actual.AdventurerSpill;
                monsterSpill = (double)actual.MonsterSpill;
            }
            else
            {
                if (!CombatC0Diagnostics.IsCombatC2(outcome)) throw new InvalidOperationException(Invalid);
                (deaths, adventurerSpill) = MeasureHistorical(outcome);
            }

            return ApplyAuthorizedCredit(candidate, outcome, heatConfiguration, heatEfficiency, economy, deaths,
                adventurerSpill, monsterSpill);
        }

        internal static RunActiveManaReport ApplyAuthorizedCredit(SaveData candidate, RunOutcomeRecord outcome,
            RunSimulationConfig heatConfiguration, PassiveOnlineManaConfigurationSnapshot heatEfficiency,
            StructuralEconomySnapshot economy, double deaths, double adventurerSpill, double monsterSpill)
        {
            if (outcome == null || outcome.ActiveMana != null ||
                !StructuralEconomySnapshot.Nonnegative(candidate.structureRuntime.ManaReserve) ||
                !StructuralEconomySnapshot.Nonnegative(deaths) || !StructuralEconomySnapshot.Nonnegative(adventurerSpill) ||
                !StructuralEconomySnapshot.Nonnegative(monsterSpill))
                throw new InvalidOperationException(Invalid);
            var heat = CurrentHeatTierResolver.Resolve(heatConfiguration, candidate.structureRuntime.Heat);
            if (!heat.RuleResolved || !heatEfficiency.TryGetHeatEfficiency(heat.TierId, out double efficiency))
                throw new InvalidOperationException(Invalid);

            var modifiers = new[] { new FormulaModifier("mana.active.heat", ModifierBucket.Heat,
                ModifierType.MultiplicativePercent, efficiency - 1) };
            var formula = new FormulaEngine();
            // Wallet amounts retain fractional precision, with the current Heat
            // applied before any Heat generated by this run.
            double deathMana = formula.Evaluate(new FormulaInput(deaths, modifiers)).AfterHeat;
            double adventurerMana = formula.Evaluate(new FormulaInput(adventurerSpill, modifiers)).AfterHeat;
            double monsterMana = formula.Evaluate(new FormulaInput(monsterSpill, modifiers)).AfterHeat;
            double gross = deathMana + (adventurerMana + monsterMana);
            if (!StructuralEconomySnapshot.Nonnegative(gross))
                throw new InvalidOperationException(Invalid);
            double prior = candidate.structureRuntime.ManaReserve;
            double wallet = economy.AddWithinCapacity(prior, gross);
            var report = new RunActiveManaReport(deathMana, adventurerMana, monsterMana, prior, wallet);
            candidate.structureRuntime.ManaReserve = wallet;
            outcome.ActiveMana = report;
            return report;
        }

        private (double Deaths, double Spill) MeasureHistorical(RunOutcomeRecord outcome)
        {
            var party = outcome.Party;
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
            return (deaths, spill);
        }
    }

    internal sealed class RunActiveManaReport
    {
        internal double DeathMana { get; }
        internal double AdventurerSpillMana { get; }
        internal double MonsterSpillMana { get; }
        internal double DamageMana => AdventurerSpillMana + MonsterSpillMana;
        internal double WalletBefore { get; }
        internal double WalletAfter { get; }
        internal double Credited => WalletAfter - WalletBefore;

        internal RunActiveManaReport(double deathMana, double adventurerSpillMana, double monsterSpillMana,
            double walletBefore, double walletAfter)
        {
            DeathMana = deathMana;
            AdventurerSpillMana = adventurerSpillMana;
            MonsterSpillMana = monsterSpillMana;
            WalletBefore = walletBefore;
            WalletAfter = walletAfter;
        }
    }
}
