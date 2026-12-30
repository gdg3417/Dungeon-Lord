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

        /// <summary>One blow, one trap effect or an ability. A blow has a source; a trap has an assignment. A blow that is an ability
        /// itself has a skill. A raised shield has its owner as source and target.</summary>
        internal sealed class Sight
        {
            internal long Number;
            internal string Floor, Trap, Ability;
            internal int Sequence;
            internal FineMotion.ActorDefinition Source, Target;
            internal int Damage;
            internal bool Defeated, Skill;
        }

        internal readonly struct Figure
        {
            // The class of an adventurer or the option of a monster.
            internal readonly string Kind;
            internal readonly int Level, MaximumHealth;
            internal readonly bool Elite;

            internal Figure(string kind, int level, int maximumHealth, bool elite = false)
            { Kind = kind; Level = level; MaximumHealth = maximumHealth; Elite = elite; }
        }

        internal bool RecordsSights { get; set; } = true;

        // The latest sights, oldest first. The list is replaced as a whole, never changed.
        internal IReadOnlyList<Sight> RecentSights => confirmed.Sights;

        private void Note(State state, Expedition party, FineMotion.ActorDefinition source, string trap,
            FineMotion.ActorDefinition target, int damage, bool defeated, string ability = null, bool skill = false)
        {
            if (!RecordsSights) return;
            var sight = new Sight {
                Number = state.Sights.Length == 0 ? 1 : state.Sights[state.Sights.Length - 1].Number + 1,
                Floor = party.Floor.Floor, Sequence = party.Sequence, Source = source, Trap = trap, Ability = ability, Target = target,
                Damage = damage, Defeated = defeated, Skill = skill
            };
            state.Sights = state.Sights.Skip(Math.Max(0, state.Sights.Length + 1 - MaximumSights)).Append(sight).ToArray();
            if (defeated) party.Fallen = party.Fallen.Append(target).ToArray();
        }

        private static Dictionary<string, Figure> Figures(Expedition party, MonsterProgressionRules progression)
        {
            string run = RunSimulationService.RunId(party.Sequence) + "/";
            var rules = progression.Combat;
            var figures = new Dictionary<string, Figure>(StringComparer.Ordinal);
            foreach (var member in party.Roster.Members)
                figures.Add(member.Id, new Figure(member.ClassId, member.Level,
                    rules.Resolve(member.ClassId, member.Level, requireEnabled: false,
                        elite: member.Elite ? progression.Visitors.Elite : null).MaxHealth, member.Elite));
            foreach (var defender in party.Floor.Defenders)
                if (party.Admitted.Find(defender.Assignment) is { } monster)
                    figures[run + defender.Assignment] = new Figure(monster.ProfileOf(defender.Option), monster.Level,
                        rules.Resolve(monster.ProfileOf(defender.Option), monster.Level, requireEnabled: false).MaxHealth);
            return figures;
        }
    }
}
