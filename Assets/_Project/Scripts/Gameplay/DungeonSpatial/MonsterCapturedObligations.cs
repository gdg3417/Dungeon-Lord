using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal static class MonsterCapturedObligations
    {
        internal const string Blocked = "combat.monsterology.captured_obligation";

        internal static HashSet<string> Find(DetachedCompleteSaveValidationResult owned,
            DetachedCurrentTargetValidationContext context, IEnumerable<MonsterDraftIntent> intents)
        {
            var targets = intents.Where(intent => intent.Operation == MonsterDraftOperation.Advance)
                .Select(intent => intent.AssignmentId).ToHashSet(StringComparer.Ordinal);
            if (targets.Count == 0 || owned.LivingDungeon.Parties.Count == 0)
                return new HashSet<string>(StringComparer.Ordinal);

            var blocked = new HashSet<string>(StringComparer.Ordinal);
            var profile = LivingDungeonContracts.Profile(owned.LivingDungeon, context.LivingDungeonProfiles);
            foreach (var party in owned.LivingDungeon.Parties)
            {
                var execution = LivingDungeonContracts.Restore(party, profile, retainPresentation: true,
                    progression: context.MonsterRecovery.Progression);
                try
                {
                    foreach (var monster in execution.Combat.Kernel.InspectMonsters())
                    {
                        if (!targets.Contains(monster.AssignmentId) || monster.InitialRevivalRequired || monster.InitialHealth == 0)
                            continue;
                        int floor = execution.Snapshot.Floors.Single(item => item.FloorInstanceId == monster.FloorId).FloorIndex;
                        string actor = CombatC0Kernel.MonsterId(execution.Party, monster.AssignmentId);
                        // Processed damage remains a debit until this run's settlement commits.
                        bool tookDamage = monster.Health != monster.InitialHealth;
                        bool bypassed = execution.Combat.Events.Any(item => item.Kind == CombatC0EventKind.Bypass &&
                            item.ActorId == actor);
                        bool leftCombat = execution.IsTerminal || bypassed || execution.PresentationSteps.Any(step =>
                            step.Kind == RunStepKind.WithdrawalStarted || step.FloorIndex > floor ||
                            step.FloorIndex == floor && (step.Kind == RunStepKind.FloorDecision ||
                                step.Kind == RunStepKind.RoomComplete && step.RoomId == monster.RoomId));
                        if (tookDamage || !leftCombat) blocked.Add(monster.AssignmentId);
                    }
                }
                finally { execution.Abandon(); }
            }
            return blocked;
        }
    }
}
