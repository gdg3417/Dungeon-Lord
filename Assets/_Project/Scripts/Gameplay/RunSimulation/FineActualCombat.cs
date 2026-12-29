using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;

namespace DungeonBuilder.M0.Gameplay.RunSimulation
{
    internal enum FineCombatStatus { Active, DefendersDefeated, PartyWiped, ProtectedRetreat, WorkExhausted }

    /// <summary>What a monster can do for a friend instead of attacking. Counted in rounds after the one in which it is used.</summary>
    internal sealed class MonsterAbility
    {
        internal readonly string Id;
        internal readonly int LastingRounds, WaitingRounds;
        internal MonsterAbility(string id, int lastingRounds, int waitingRounds)
        {
            Id = id; LastingRounds = lastingRounds; WaitingRounds = waitingRounds;
        }
    }

    /// <summary>How one monster acts: whom it attacks first, and whether it can help.</summary>
    internal sealed class MonsterTactics
    {
        internal readonly string[] TargetClassOrder; // None: the common order of all monsters.
        internal readonly string FocusGroup; // Monsters of one group prefer whom another of them attacked in this round. None: no group.
        internal readonly MonsterAbility Ability; // None: it only attacks.
        internal MonsterTactics(string[] targetClassOrder, string focusGroup, MonsterAbility ability = null)
        {
            TargetClassOrder = targetClassOrder; FocusGroup = focusGroup; Ability = ability;
        }
    }

    /// <summary>Actual-level encounter at fine motion decision cuts. The floor executor advances the only clock.</summary>
    internal sealed class FineActualCombat
    {
        internal readonly struct Binding
        {
            internal readonly string Id, Profile;
            internal readonly int Level, Height;
            internal readonly long Order;
            internal readonly FineAttackProfile Attack;
            internal readonly MonsterTactics Tactics; // Follows from the profile, so a save does not hold it.

            internal Binding(string id, string profile, int level, int height, long order, FineAttackProfile attack, MonsterTactics tactics = null)
            {
                Id = id; Profile = profile; Level = level; Height = height; Order = order; Attack = attack; Tactics = tactics;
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
        private FineMotion motion;
        private FineWithdrawal retreat;
        private readonly ActualLevelCombatRules rules;
        private readonly string room;
        private readonly int roundTime, maximumRounds, corpsePercent;
        private readonly Participant[] order;
        private readonly Dictionary<string, Participant> participants;
        private readonly Dictionary<FineCell, int> obstacles;
        private HashSet<string> observed = new HashSet<string>(StringComparer.Ordinal);
        // Whom each group attacked in the open round. A save never holds an open round.
        private HashSet<(string Group, string Target)> focused = new HashSet<(string, string)>();
        // What outlasts a round: which help a fighter has, from whom and through which round, and from which round on a helper may
        // help again. Rounds count from 0, as `rounds` does. Between two rounds only what still counts is here.
        private Dictionary<(string Friend, string Ability), (string Source, int LastRound)> effects =
            new Dictionary<(string, string), (string, int)>();
        private Dictionary<string, int> waiting = new Dictionary<string, int>(StringComparer.Ordinal);
        private int rounds, ineffective;
        private int? opportunityIndex;
        private bool roundProgress;
        private FineCombatStatus? roundTerminal;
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
            int roundMicroseconds, int corpseIncomingPercent, IReadOnlyDictionary<FineCell, int> obstacles = null, bool allowBystanders = false)
            : this(floor, motion, retreat, rules, config, room, bindings, roundMicroseconds, corpseIncomingPercent, obstacles,
                allowBystanders, motion.InspectCommitted().ToDictionary(actor => actor.Id, StringComparer.Ordinal))
        { }

        private FineActualCombat(FineFloorGeometry floor, FineMotion motion, FineWithdrawal retreat,
            ActualLevelCombatRules rules, CombatC0QualificationConfig config, string room, IEnumerable<Binding> bindings,
            int roundMicroseconds, int corpseIncomingPercent, IReadOnlyDictionary<FineCell, int> obstacles, bool allowBystanders,
            IReadOnlyDictionary<string, FineMotion.ActorDefinition> roster)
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


            participants = new Dictionary<string, Participant>(StringComparer.Ordinal);
            foreach (var spec in bindings)
            {
                if (string.IsNullOrEmpty(spec.Id) || !roster.TryGetValue(spec.Id, out var actor) ||
                    spec.Order < 0 || spec.Height <= 0 || spec.Attack.ReachQuarterFeet <= 0 ||
                    spec.Attack.SourceHeightQuarterFeet > spec.Height ||
                    rules.IsEnabledMonster(spec.Profile) == actor.Adventurer || actor.Adventurer && spec.Tactics != null)
                    throw new ArgumentException("fine.combat.invalid_binding");
                var stats = rules.Resolve(spec.Profile, spec.Level, requireEnabled: true);
                // The common order stands at every kind of the older rules and is the same for all.
                var targets = actor.Adventurer ? null : spec.Tactics?.TargetClassOrder ?? config.Monsters[0].TargetClassOrder;
                if (motion.Health(spec.Id) > stats.MaxHealth)
                    throw new ArgumentException("fine.combat.invalid_health");
                participants.Add(spec.Id, new Participant {
                    Binding = spec, Stats = stats, Defender = !actor.Adventurer, TargetClasses = targets
                });
            }
            if ((!allowBystanders && participants.Count != roster.Count) || participants.Count > config.MaximumParticipants)
                throw new ArgumentException("fine.combat.invalid_roster");
            order = participants.Values.OrderByDescending(item => item.Stats.Initiative).ThenBy(item => item.Defender)
                .ThenBy(item => item.Binding.Order).ThenBy(item => item.Binding.Id, StringComparer.Ordinal).ToArray();
        }

        internal string Room => room;

        // Root capture keeps each participant's admitted binding and side.
        internal (Binding Binding, bool Defender)[] RootBindings => participants.Values
            .OrderBy(item => item.Binding.Id, StringComparer.Ordinal).Select(item => (item.Binding, item.Defender)).ToArray();

        internal FineActualCombat ForkCanonical(FineMotion replacement)
        {
            var candidate = (FineActualCombat)MemberwiseClone();
            candidate.motion = replacement;
            candidate.retreat = null;
            candidate.observed = new HashSet<string>(observed, StringComparer.Ordinal);
            candidate.focused = new HashSet<(string, string)>(focused);
            candidate.effects = new Dictionary<(string, string), (string, int)>(effects);
            candidate.waiting = new Dictionary<string, int>(waiting, StringComparer.Ordinal);
            return candidate;
        }

        internal Hit[] ActAt(long due, Func<string, string, bool> knownTarget = null)
        {
            OpenDueRound(due);
            return ResolveDueRound(knownTarget);
        }

        internal byte[] CanonicalProjection() => RunCheckpointCodec.Bytes(writer =>
        {
            writer.Write(room);
            writer.Write((int)Status);
            writer.Write(rounds);
            writer.Write(ineffective);
            writer.Write(NextRoundAt ?? -1);
            writer.Write(observed.Count);
            foreach (string id in observed.OrderBy(value => value, StringComparer.Ordinal)) writer.Write(id);
            writer.Write(effects.Count);
            foreach (var effect in effects.OrderBy(pair => pair.Key.Friend, StringComparer.Ordinal).ThenBy(pair => pair.Key.Ability, StringComparer.Ordinal))
            {
                writer.Write(effect.Key.Friend); writer.Write(effect.Key.Ability);
                writer.Write(effect.Value.Source); writer.Write(effect.Value.LastRound);
            }
            writer.Write(waiting.Count);
            foreach (var wait in waiting.OrderBy(pair => pair.Key, StringComparer.Ordinal)) { writer.Write(wait.Key); writer.Write(wait.Value); }
        });

        internal byte[] CaptureConfirmedRoot()
        {
            if (opportunityIndex.HasValue) throw new InvalidOperationException("fine.combat.incomplete_round");
            return CanonicalProjection();
        }

        internal static FineActualCombat RestoreRoot(byte[] bytes, SpatialSerializedInputLimits limits, FineFloorGeometry floor,
            FineMotion motion, FineWithdrawal retreat, ActualLevelCombatRules rules, CombatC0QualificationConfig config,
            string room, IReadOnlyList<Binding> bindings, int roundMicroseconds, int corpseIncomingPercent,
            IReadOnlyDictionary<FineCell, int> obstacles, IReadOnlyDictionary<string, FineMotion.ActorDefinition> encounterRoster)
        {
            const string invalid = "fine.combat.invalid_root";
            if (!limits.IsValid || bytes == null || bytes.Length > limits.MaximumInputBytes ||
                bindings == null || bindings.Count > config.MaximumParticipants || encounterRoster == null ||
                motion.InspectCommitted().Any(body => encounterRoster.TryGetValue(body.Id, out var captured) &&
                    captured.Adventurer != body.Adventurer)) throw new InvalidDataException(invalid);
            var result = new FineActualCombat(floor, motion, retreat, rules, config, room, bindings,
                roundMicroseconds, corpseIncomingPercent, obstacles, true, encounterRoster);
            using var reader = new BinaryReader(new MemoryStream(bytes, writable: false), new UTF8Encoding(false, true));
            if (reader.ReadString() != room) throw new InvalidDataException(invalid);
            int status = reader.ReadInt32();
            result.rounds = reader.ReadInt32();
            result.ineffective = reader.ReadInt32();
            long due = reader.ReadInt64();
            int count = reader.ReadInt32();
            if (status < (int)FineCombatStatus.Active || status > (int)FineCombatStatus.WorkExhausted ||
                result.rounds < 0 || result.rounds > result.maximumRounds ||
                result.ineffective < 0 || result.ineffective > result.rounds || result.ineffective > rules.WithdrawalRounds ||
                due < -1 || due >= 0 && due <= motion.Now ||
                (status == (int)FineCombatStatus.Active
                    ? result.rounds >= result.maximumRounds || result.ineffective >= rules.WithdrawalRounds ||
                        result.rounds != 0 && due == -1
                    : due != -1 || result.rounds == 0) ||
                count < 0 || count > bindings.Count || count > limits.MaximumCollectionRecords)
                throw new InvalidDataException(invalid);

            result.Status = (FineCombatStatus)status;
            result.NextRoundAt = due == -1 ? (long?)null : due;
            for (int index = 0; index < count; index++)
            {
                string id = reader.ReadString();
                if (!result.participants.TryGetValue(id, out var participant) || !participant.Defender || !result.observed.Add(id))
                    throw new InvalidDataException(invalid);
            }
            result.ReadLasting(reader, invalid);
            if (reader.BaseStream.Position != reader.BaseStream.Length || !bytes.AsSpan().SequenceEqual(result.CaptureConfirmedRoot()))
                throw new InvalidDataException(invalid);
            return result;
        }

        // Only what the rules can leave behind between two rounds: it still counts, not longer than its data allows, and nobody
        // concerned is defeated. Only the giver of help may have fallen.
        private void ReadLasting(BinaryReader reader, string invalid)
        {
            bool fighting = Status == FineCombatStatus.Active && rounds > 0;
            int count = reader.ReadInt32();
            if (count < 0 || count > 0 && !fighting) throw new InvalidDataException(invalid);
            for (int index = 0; index < count; index++)
            {
                string friend = reader.ReadString(), id = reader.ReadString(), source = reader.ReadString();
                int last = reader.ReadInt32();
                if (!participants.TryGetValue(friend, out var to) || !participants.TryGetValue(source, out var from) || !CanHelp(from, to) ||
                    AbilityOf(from).Id != id || motion.Health(friend) == 0 || last < rounds || last > rounds - 1 + AbilityOf(from).LastingRounds ||
                    !effects.TryAdd((friend, id), (source, last))) throw new InvalidDataException(invalid);
            }
            count = reader.ReadInt32();
            if (count < 0 || count > 0 && !fighting) throw new InvalidDataException(invalid);
            for (int index = 0; index < count; index++)
            {
                string id = reader.ReadString();
                int first = reader.ReadInt32();
                if (!participants.TryGetValue(id, out var fighter) || AbilityOf(fighter) == null || motion.Health(id) == 0 ||
                    first <= rounds || first > rounds + AbilityOf(fighter).WaitingRounds || !waiting.TryAdd(id, first))
                    throw new InvalidDataException(invalid);
            }
        }

        private static MonsterAbility AbilityOf(Participant fighter) => fighter.Binding.Tactics?.Ability;

        private static bool CanHelp(Participant source, Participant friend) =>
            AbilityOf(source) != null && source != friend && source.Defender == friend.Defender;

        internal bool MayHelp(string id) => participants.TryGetValue(id, out var fighter) && AbilityOf(fighter) != null &&
            motion.Health(id) > 0 && (!waiting.TryGetValue(id, out int first) || first <= rounds);

        internal bool IsHelped(string friend, string ability) =>
            effects.TryGetValue((friend, ability), out var effect) && effect.LastRound >= rounds;

        // Help begins at once and lasts beyond the open round. The same help from another friend only moves its end.
        internal void Help(string source, string friend)
        {
            if (!opportunityIndex.HasValue || !MayHelp(source) || !participants.TryGetValue(friend, out var to) ||
                !CanHelp(participants[source], to) || motion.Health(friend) == 0)
                throw new InvalidOperationException("fine.combat.invalid_help");
            var ability = AbilityOf(participants[source]);
            effects[(friend, ability.Id)] = (source, checked(rounds + ability.LastingRounds));
            waiting[source] = checked(rounds + 1 + ability.WaitingRounds);
        }

        // At the end of a round, so that no save holds what is over. Help stays when only its giver has fallen (DL-GAME-042).
        // Monsters fall only in a round. If help can be on an adventurer one day, a trap that defeats them must end it too.
        private void EndWhatIsOver()
        {
            foreach (var over in effects.Where(pair => Status != FineCombatStatus.Active || pair.Value.LastRound < rounds ||
                motion.Health(pair.Key.Friend) == 0).Select(pair => pair.Key).ToArray()) effects.Remove(over);
            foreach (string over in waiting.Where(pair => Status != FineCombatStatus.Active || pair.Value <= rounds ||
                motion.Health(pair.Key) == 0).Select(pair => pair.Key).ToArray()) waiting.Remove(over);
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

        // Whether one could strike the other from where both stand now.
        internal bool CanStrike(string source, string target)
        {
            return participants.TryGetValue(source, out var from) && participants.TryGetValue(target, out var to) &&
                Eligible(from, to, Bodies(), out _);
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

        internal int? NextOpportunityIndex => opportunityIndex;

        internal void OpenDueRound(long due)
        {
            if (opportunityIndex.HasValue || NextRoundAt != due || motion.Now > due ||
                motion.NextDeadline <= due)
                throw new InvalidOperationException("fine.combat.invalid_round_cut");
            if (motion.Now < due) motion.ReachDecisionTime(due);
            opportunityIndex = 0;
            focused.Clear();
            roundProgress = false;
            roundTerminal = TerminalStatus();
        }

        internal Hit? ApplyNextOpportunity(int expectedRound, int expectedIndex, Func<string, string, bool> knownTarget = null)
        {
            if (expectedRound != rounds || opportunityIndex != expectedIndex || NextRoundAt != motion.Now ||
                !HasOpportunity || motion.NextDeadline <= motion.Now)
                throw new InvalidOperationException("fine.combat.invalid_round_opportunity");

            var source = order[expectedIndex];
            opportunityIndex++;
            if (motion.Held(source.Binding.Id)) return null;
            var bodies = Bodies();
            string group = source.Binding.Tactics?.FocusGroup;
            foreach (var target in order.Where(item => item.Defender != source.Defender)
                .OrderBy(item => source.Defender ? ClassRank(source.TargetClasses, item.Binding.Profile) : 0)
                .ThenBy(item => group != null && focused.Contains((group, item.Binding.Id)) ? 0 : 1)
                .ThenBy(item => item.Binding.Order).ThenBy(item => item.Binding.Id, StringComparer.Ordinal))
            {
                if (!source.Defender && knownTarget != null && !knownTarget(source.Binding.Id, target.Binding.Id)) continue;
                if (!Eligible(source, target, bodies, out var pair)) continue;
                string id = target.Binding.Id;
                int before = motion.Health(id);
                var victim = bodies[id];
                bool penalized = source.Stats.Category == "Physical" && victim.Mask.At(victim.Anchor).Any(motion.HasCorpse);
                var action = rules.ResolveSpatialAttack(source.Stats, target.Binding.Profile, target.Stats, before,
                    penalized ? corpsePercent : 100);
                if (group != null) focused.Add((group, id));
                motion.ApplyDamage(id, action.Damage);
                int after = motion.Health(id);
                roundProgress |= target.Defender && after < before;
                roundTerminal = TerminalStatus();
                return new Hit(motion.Now, source.Binding.Id, id, pair, before, after, action);
            }
            return null;
        }

        internal bool HasOpportunity => opportunityIndex.HasValue && opportunityIndex.Value < order.Length &&
            !roundTerminal.HasValue;

        internal void CloseDueRound()
        {
            if (!opportunityIndex.HasValue || HasOpportunity || NextRoundAt != motion.Now || motion.NextDeadline <= motion.Now)
                throw new InvalidOperationException("fine.combat.incomplete_round");
            int nextRound = checked(rounds + 1);
            int nextIneffective = roundProgress ? 0 : checked(ineffective + 1);
            var result = roundTerminal;
            if (!result.HasValue && nextIneffective == rules.WithdrawalRounds)
                result = FineCombatStatus.ProtectedRetreat;
            if (!result.HasValue && nextRound == maximumRounds)
                result = FineCombatStatus.WorkExhausted;
            long? nextDue = result.HasValue ? (long?)null : checked(motion.Now + roundTime);

            rounds = nextRound;
            ineffective = nextIneffective;
            if (result.HasValue) Status = result.Value;
            if (Status == FineCombatStatus.ProtectedRetreat) retreat?.Begin();
            NextRoundAt = nextDue;
            opportunityIndex = null;
            EndWhatIsOver();
        }

        private Hit[] ResolveDueRound(Func<string, string, bool> knownTarget = null)
        {
            if (!opportunityIndex.HasValue) OpenDueRound(motion.Now);
            var hits = new List<Hit>();
            while (HasOpportunity)
            {
                var hit = ApplyNextOpportunity(rounds, opportunityIndex.Value, knownTarget);
                if (hit.HasValue) hits.Add(hit.Value);
            }
            CloseDueRound();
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
                if (actor.Id == from.Id || actor.Id == to.Id || !participants.TryGetValue(actor.Id, out var blocker)) continue;
                // Friends step aside for an arrow, never for a blow (combat design lock, "Friendly participants are transparent").
                if (attack.Delivery == FineDeliveryKind.Projectile && blocker.Defender == source.Defender) continue;
                foreach (var cell in actor.Mask.At(actor.Anchor)) others.Add(cell, blocker.Binding.Height);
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
