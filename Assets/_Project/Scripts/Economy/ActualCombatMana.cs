using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Economy
{
    // Pure arithmetic on one engine-produced terminal. The live writer in the
    // playable slice owns Heat, capacity, ledger mutation and publication.
    internal readonly struct ActualCombatMana
    {
        internal readonly decimal AdventurerSpill, MonsterSpill, DeathMana;
        private ActualCombatMana(decimal adventurerSpill, decimal monsterSpill, decimal deathMana)
        { AdventurerSpill = adventurerSpill; MonsterSpill = monsterSpill; DeathMana = deathMana; }

        internal static ActualCombatMana Measure(RunExecution execution, RunOutcomeRecord outcome)
        {
            var rules = execution?.Combat?.Kernel.ActualRules;
            if (rules == null || !execution.IsTerminal || !execution.OutcomeTaken || !ReferenceEquals(execution.Outcome, outcome) ||
                outcome?.CombatExecutable != ActualLevelCombatRules.Executable || outcome.CombatEvents == null ||
                outcome.CombatEvents.Length != execution.Combat.Events.Count || outcome.Party != execution.Party)
                throw new InvalidOperationException(ActiveManaRules.Invalid);

            var members = outcome.Party.Members.ToDictionary(m => CombatC0Kernel.MemberId(outcome.Party, m.MemberOrdinal));
            var monsters = execution.Combat.Kernel.InspectMonsters().Select(m => CombatC0Kernel.MonsterId(outcome.Party, m.AssignmentId))
                .ToHashSet(StringComparer.Ordinal);
            var actions = new HashSet<(string Encounter, int Ordinal)>();
            decimal adventurer = 0, monster = 0;
            for (int i = 0; i < outcome.CombatEvents.Length; i++)
            {
                var action = outcome.CombatEvents[i];
                if (!ReferenceEquals(action, execution.Combat.Events[i]) || action.Ordinal != i ||
                    action.RunId != outcome.RunId || action.ExecutableId != ActualLevelCombatRules.Executable ||
                    action.RunOrdinal < 0 || action.RunOrdinal >= execution.NextOrdinal)
                    throw new InvalidOperationException(ActiveManaRules.Invalid);
                if (action.Kind != CombatC0EventKind.Attack) continue;
                bool fromMonster = monsters.Contains(action.ActorId) && members.ContainsKey(action.TargetId);
                bool fromMember = members.TryGetValue(action.ActorId, out var member) && monsters.Contains(action.TargetId);
                if (action.Reason != CombatC0Reason.Legal || action.TypedAttack == null ||
                    action.TypedAttack.Damage != action.Damage || action.ActionOrdinal < 0 ||
                    !actions.Add((action.EncounterId, action.ActionOrdinal)) ||
                    !(fromMonster || fromMember) || fromMember && member.Level != action.TypedAttack.Level)
                    throw new InvalidOperationException(ActiveManaRules.Invalid);
                if (fromMonster) monster += rules.Spill(action.TypedAttack, true);
                else adventurer += rules.Spill(action.TypedAttack, false);
            }
            return new ActualCombatMana(adventurer, monster, Deaths(outcome.Party, rules));
        }

        internal static decimal Deaths(RunParty party, ActualLevelCombatRules rules) =>
            party.Members.Where(member => !member.IsActive).Sum(member => rules.Death(member.Level, member.IsElite));
    }
}
