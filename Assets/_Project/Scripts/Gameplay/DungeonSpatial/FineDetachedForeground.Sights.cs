using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // What the player sees of a visit: blows and trap effects. Nothing in play reads this, and no save holds it.
    // `H1FineAVisitIsTheSameWithAndWithoutItsSights` plays the same visit with and without it.
    internal sealed partial class FineDetachedForeground
    {
        internal const int MaximumSights = 96;

        /// <summary>One blow or one trap effect. A blow has a source; a trap has an assignment.</summary>
        internal sealed class Sight
        {
            internal long Number;
            internal string Floor, Trap;
            internal int Sequence;
            internal FineMotion.ActorDefinition Source, Target;
            internal int Damage;
            internal bool Defeated;
        }

        internal readonly struct Figure
        {
            // The class of an adventurer or the option of a monster.
            internal readonly string Kind;
            internal readonly int Level, MaximumHealth;

            internal Figure(string kind, int level, int maximumHealth) { Kind = kind; Level = level; MaximumHealth = maximumHealth; }
        }

        internal bool RecordsSights { get; set; } = true;

        // The latest sights, oldest first. The list is replaced as a whole, never changed.
        internal IReadOnlyList<Sight> RecentSights => confirmed.Sights;

        private void Note(State state, Expedition party, FineMotion.ActorDefinition source, string trap,
            FineMotion.ActorDefinition target, int damage, bool defeated)
        {
            if (!RecordsSights) return;
            var sight = new Sight {
                Number = state.Sights.Length == 0 ? 1 : state.Sights[state.Sights.Length - 1].Number + 1,
                Floor = party.Floor.Floor, Sequence = party.Sequence, Source = source, Trap = trap, Target = target,
                Damage = damage, Defeated = defeated
            };
            state.Sights = state.Sights.Skip(Math.Max(0, state.Sights.Length + 1 - MaximumSights)).Append(sight).ToArray();
            if (defeated) party.Fallen = party.Fallen.Append(target).ToArray();
        }

        private static Dictionary<string, Figure> Figures(Expedition party, ActualLevelCombatRules rules)
        {
            string run = RunSimulationService.RunId(party.Sequence) + "/";
            var figures = new Dictionary<string, Figure>(StringComparer.Ordinal);
            foreach (var member in party.Roster.Members)
                figures.Add(member.Id, new Figure(member.ClassId, member.Level,
                    rules.Resolve(member.ClassId, member.Level, requireEnabled: false).MaxHealth));
            var levels = party.Admitted.Records.ToDictionary(row => row.AssignmentId, row => row.Level, StringComparer.Ordinal);
            foreach (var defender in party.Floor.Defenders)
                if (levels.TryGetValue(defender.Assignment, out int level))
                    figures[run + defender.Assignment] = new Figure(defender.Option, level,
                        rules.Resolve(defender.Option, level, requireEnabled: false).MaxHealth);
            return figures;
        }
    }
}
