using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;

namespace DungeonBuilder.M0.Gameplay.RunSimulation
{
    internal enum FineCombatStatus { Active, DefendersDefeated, PartyWiped, ProtectedRetreat, WorkExhausted }

    /// <summary>Actual-level encounter at fine motion decision cuts. The floor executor advances the only clock.</summary>
    internal sealed class FineActualCombat
    {
        internal readonly struct Binding
        {
            internal readonly string Id, Profile;
            internal readonly int Level, Height;
            internal readonly long Order;
            internal readonly FineAttackProfile Attack;

            internal Binding(string id, string profile, int level, int height, long order, FineAttackProfile attack)
            {
                Id = id; Profile = profile; Level = level; Height = height; Order = order; Attack = attack;
            }
        }

        internal readonly struct Hit
        {
            internal readonly long At;
            internal readonly string Source, Target;
            internal readonly FineCell From, To;
            internal readonly int Before, After;
            internal readonly TypedAttack Action;

            internal Hit(long at, string source, string target, (FineCell Source, FineCell Target) pair,
                int before, int after, TypedAttack action)
            {
                At = at; Source = source; Target = target; From = pair.Source; To = pair.Target;
                Before = before; After = after; Action = action;
            }
        }

        private sealed class Participant
        {
            internal Binding Binding;
            internal ActualCombatStats Stats;
            internal bool Defender;
            internal IReadOnlyList<string> TargetClasses;
        }

        private readonly FineFloorGeometry floor;
        private readonly FineMotion motion;
        private readonly FineWithdrawal retreat;
        private readonly ActualLevelCombatRules rules;
        private readonly string room;
        private readonly int roundTime, maximumRounds, corpsePercent;
        private readonly Participant[] order;
        private readonly Dictionary<string, Participant> participants;
        private readonly Dictionary<FineCell, int> obstacles;
        private readonly HashSet<string> observed = new HashSet<string>(StringComparer.Ordinal);
        private int rounds, ineffective;
        internal FineCombatStatus Status { get; private set; } = FineCombatStatus.Active;
        internal long? NextRoundAt { get; private set; }
        internal int CompletedRounds => rounds;
        internal long? NextDeadline
        {
            get
            {
                long? motionDue = motion.NextDeadline;
                if (!NextRoundAt.HasValue) return motionDue;
                return motionDue.HasValue ? Math.Min(NextRoundAt.Value, motionDue.Value) : NextRoundAt;
            }
        }

        internal FineActualCombat(FineFloorGeometry floor, FineMotion motion, FineWithdrawal retreat,
            ActualLevelCombatRules rules, CombatC0QualificationConfig config, string room, IEnumerable<Binding> bindings,
            int roundMicroseconds, int corpseIncomingPercent, IReadOnlyDictionary<FineCell, int> obstacles = null)
        {
            if (string.IsNullOrWhiteSpace(room) || roundMicroseconds <= 0 || corpseIncomingPercent < 100 ||
                rules.WithdrawalRounds > config.MaximumRounds)
                throw new ArgumentException("fine.combat.invalid_configuration");
            this.floor = floor;
            this.motion = motion;
            this.retreat = retreat;
            this.rules = rules;
            this.room = room;
            roundTime = roundMicroseconds;
            maximumRounds = config.MaximumRounds;
            corpsePercent = corpseIncomingPercent;
            this.obstacles = obstacles == null ? new Dictionary<FineCell, int>() :
                obstacles.ToDictionary(pair => pair.Key, pair => pair.Value);
            if (this.obstacles.Any(pair => pair.Value <= 0 || !floor.Contains(pair.Key)))
                throw new ArgumentException("fine.combat.invalid_obstacle");

            var roster = motion.InspectCommitted().ToDictionary(actor => actor.Id, StringComparer.Ordinal);
            participants = new Dictionary<string, Participant>(StringComparer.Ordinal);
            foreach (var spec in bindings)
            {
                if (string.IsNullOrEmpty(spec.Id) || !roster.TryGetValue(spec.Id, out var actor) ||
                    spec.Order < 0 || spec.Height <= 0 || spec.Attack.ReachQuarterFeet <= 0 ||
                    spec.Attack.SourceHeightQuarterFeet > spec.Height ||
                    rules.IsEnabledMonster(spec.Profile) == actor.Adventurer)
                    throw new ArgumentException("fine.combat.invalid_binding");
                var stats = rules.Resolve(spec.Profile, spec.Level, requireEnabled: true);
                var profile = (actor.Adventurer ? config.Classes : config.Monsters).Single(item => item.Id == spec.Profile);
                if (actor.Health > stats.MaxHealth)
                    throw new ArgumentException("fine.combat.invalid_health");
                participants.Add(spec.Id, new Participant {
                    Binding = spec, Stats = stats, Defender = !actor.Adventurer, TargetClasses = profile.TargetClassOrder
                });
            }
            if (participants.Count != roster.Count || participants.Count > config.MaximumParticipants)
                throw new ArgumentException("fine.combat.invalid_roster");
            order = participants.Values.OrderByDescending(item => item.Stats.Initiative).ThenBy(item => item.Defender)
                .ThenBy(item => item.Binding.Order).ThenBy(item => item.Binding.Id, StringComparer.Ordinal).ToArray();
        }

        // Validated by the encounter's legitimate observation producer. Physical
        // existence and station membership alone do not make a defender known.
        internal void ObserveDefender(string id)
        {
            if (!participants.TryGetValue(id, out var participant) || !participant.Defender ||
                !motion.InspectCommitted().Any(actor => actor.Id == id && actor.Station == room))
                throw new ArgumentException("fine.combat.invalid_observation");
            observed.Add(id);
        }

        internal bool Begin()
        {
            if (NextRoundAt.HasValue || Status != FineCombatStatus.Active)
                throw new InvalidOperationException("fine.combat.already_started");
            var bodies = Bodies();
            if (!order.Any(source => order.Any(target => Eligible(source, target, bodies, out _)))) return false;
            NextRoundAt = checked(motion.Now + roundTime);
            return true;
        }

        // Consume one complete logical cut. Equal-time motion/contact commits
        // establish the actual roster before any action in the due round.
        internal bool AdvanceNext(long horizon, out FineMotion.Arrival[] arrivals, out Hit[] hits)
        {
            if (horizon < motion.Now) throw new ArgumentOutOfRangeException(nameof(horizon));
            arrivals = Array.Empty<FineMotion.Arrival>();
            hits = Array.Empty<Hit>();
            long? due = NextDeadline;
            if (!due.HasValue || due.Value > horizon) return false;
            if (motion.NextDeadline == due) arrivals = retreat.Advance();
            else motion.ReachDecisionTime(due.Value);
            if (NextRoundAt == due) hits = ResolveDueRound();
            return true;
        }

        private Hit[] ResolveDueRound()
        {
            if (NextRoundAt != motion.Now || motion.NextDeadline <= motion.Now)
                throw new InvalidOperationException("fine.combat.invalid_round_cut");

            var hits = new List<Hit>();
            bool progress = false;
            var terminal = TerminalStatus();
            foreach (var source in order)
            {
                if (terminal.HasValue) break;
                if (motion.Held(source.Binding.Id)) continue;
                var bodies = Bodies();
                foreach (var target in order.Where(item => item.Defender != source.Defender)
                    .OrderBy(item => source.Defender ? ClassRank(source.TargetClasses, item.Binding.Profile) : 0)
                    .ThenBy(item => item.Binding.Order).ThenBy(item => item.Binding.Id, StringComparer.Ordinal))
                {
                    if (!Eligible(source, target, bodies, out var pair)) continue;
                    string id = target.Binding.Id;
                    int before = motion.Health(id);
                    var victim = bodies[id];
                    bool penalized = source.Stats.Category == "Physical" && victim.Mask.At(victim.Anchor).Any(motion.HasCorpse);
                    var action = rules.ResolveSpatialAttack(source.Stats, target.Binding.Profile, target.Stats, before,
                        penalized ? corpsePercent : 100);
                    motion.ApplyDamage(id, action.Damage);
                    int after = motion.Health(id);
                    progress |= target.Defender && after < before;
                    hits.Add(new Hit(motion.Now, source.Binding.Id, id, pair, before, after, action));
                    terminal = TerminalStatus();
                    break;
                }
            }
            rounds++;
            ineffective = progress ? 0 : ineffective + 1;
            if (terminal.HasValue) Status = terminal.Value;
            else if (ineffective == rules.WithdrawalRounds)
            {
                Status = FineCombatStatus.ProtectedRetreat;
                retreat.Begin();
            }
            else if (rounds == maximumRounds) Status = FineCombatStatus.WorkExhausted;
            NextRoundAt = Status == FineCombatStatus.Active ? checked(motion.Now + roundTime) : (long?)null;
            return hits.ToArray();
        }

        private FineCombatStatus? TerminalStatus()
        {
            if (!order.Any(item => !item.Defender && motion.Health(item.Binding.Id) > 0))
                return FineCombatStatus.PartyWiped;
            if (!observed.Any(id => motion.Health(id) > 0))
                return FineCombatStatus.DefendersDefeated;
            return null;
        }

        private Dictionary<string, FineMotion.ActorDefinition> Bodies() =>
            motion.InspectCommitted().ToDictionary(actor => actor.Id, StringComparer.Ordinal);

        private bool Eligible(Participant source, Participant target,
            Dictionary<string, FineMotion.ActorDefinition> bodies, out (FineCell, FineCell) pair)
        {
            pair = default;
            if (source.Defender == target.Defender || !observed.Contains((source.Defender ? source : target).Binding.Id) ||
                !bodies.TryGetValue(source.Binding.Id, out var from) || !bodies.TryGetValue(target.Binding.Id, out var to) ||
                !floor.ContainsStationBody(room, from.Mask.At(from.Anchor)) ||
                !floor.ContainsStationBody(room, to.Mask.At(to.Anchor)) ||
                source.Binding.Attack.TargetHeightQuarterFeet > target.Binding.Height)
                return false;
            var attack = source.Binding.Attack;
            var others = new Dictionary<FineCell, int>();
            foreach (var actor in bodies.Values)
            {
                if (actor.Id == from.Id || actor.Id == to.Id) continue;
                foreach (var cell in actor.Mask.At(actor.Anchor)) others.Add(cell, participants[actor.Id].Binding.Height);
            }
            return FineDelivery.TrySelectPair(floor, attack, from.Mask.At(from.Anchor), to.Mask.At(to.Anchor),
                others, out pair, obstacles);
        }

        private static int ClassRank(IReadOnlyList<string> classes, string id)
        {
            if (classes == null) return 0;
            for (int index = 0; index < classes.Count; index++)
                if (classes[index] == id) return index;
            return classes.Count;
        }
    }
}
