using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;

namespace DungeonBuilder.M0.Gameplay.RunSimulation
{
    internal enum FineCombatStatus { Active, DefendersDefeated, PartyWiped, ProtectedRetreat, WorkExhausted }

    /// <summary>Only a strong attack is an attack itself. Everything else takes the place of one: help for one friend, a raised shield,
    /// help for all friends of the group, and fear for all visitors. The last two reach the whole room at once.</summary>
    internal enum AbilityUse { HelpFriend, ShieldSelf, StrongAttack, HelpGroup, WeakenVisitors }

    /// <summary>What a monster can do besides its ordinary attack. Rounds count after the one in which it is used.</summary>
    internal sealed class MonsterAbility
    {
        internal const int OnceInAFight = -1; // In the place of the waiting rounds, and as the mark that it was used.
        internal readonly string Id;
        internal readonly AbilityUse Use;
        internal readonly int LastingRounds, WaitingRounds;
        // How much stronger the attacks are, or weaker with a number below 0, and what one use counts for the mana of the dungeon
        // when it is not an attack.
        internal readonly int PowerPercent, ManaPercent;
        // How much weaker the hits on its owner are, and at which part of its health or less it is used.
        internal readonly int ProtectionPercent, HealthPercent;
        // For the whole room: for how many of those it reaches the next hit has to change, or it is not used.
        internal readonly int LeastTargets;
        internal bool IsForRoom => Use == AbilityUse.HelpGroup || Use == AbilityUse.WeakenVisitors;
        internal bool IsOnce => WaitingRounds == OnceInAFight;
        internal MonsterAbility(string id, int lastingRounds, int waitingRounds, int powerPercent, int manaPercent,
            AbilityUse use = AbilityUse.HelpFriend, int protectionPercent = 0, int healthPercent = 0, int leastTargets = 0)
        {
            Id = id; Use = use; LastingRounds = lastingRounds; WaitingRounds = waitingRounds; PowerPercent = powerPercent; ManaPercent = manaPercent;
            ProtectionPercent = protectionPercent; HealthPercent = healthPercent; LeastTargets = leastTargets;
        }
    }

    /// <summary>How one monster acts: whom it attacks first, and what else it can do.</summary>
    internal sealed class MonsterTactics
    {
        internal readonly string[] TargetClassOrder; // None: the common order of all monsters.
        internal readonly string FocusGroup; // Monsters of one group prefer whom another of them attacked in this round. None: no group.
        internal readonly MonsterAbility Ability; // None: it only attacks.
        internal readonly bool SharesFights; // A fight counts when it and another one of its group attack the same visitor.
        internal MonsterTactics(string[] targetClassOrder, string focusGroup, MonsterAbility ability = null, bool sharesFights = false)
        {
            TargetClassOrder = targetClassOrder; FocusGroup = focusGroup; Ability = ability; SharesFights = sharesFights;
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
            internal readonly EliteBonus Elite; // A save holds only whether there is one.

            internal Binding(string id, string profile, int level, int height, long order, FineAttackProfile attack, MonsterTactics tactics = null,
                EliteBonus elite = null)
            {
                Id = id; Profile = profile; Level = level; Height = height; Order = order; Attack = attack; Tactics = tactics; Elite = elite;
            }
        }

        // An attack, or an ability that takes its place: then there is no action, and nobody loses health. A strong attack has both.
        internal readonly struct Hit
        {
            internal readonly long At;
            internal readonly string Source, Target;
            internal readonly FineCell From, To;
            internal readonly int Before, After;
            internal readonly TypedAttack Action;
            internal readonly MonsterAbility Ability;
            // Who made this attack stronger, and by how much health each of them.
            internal readonly (string Source, int Extra)[] Helps;
            internal string Helper => Helps.Length == 0 ? null : Helps[0].Source;
            internal int Extra => Helps.Length == 0 ? 0 : Helps[0].Extra;
            // Whose fear made this attack weaker, and the health that this has saved.
            internal readonly (string Source, int Saved) Fear;
            // The health that only the strong attack has taken.
            internal readonly int AbilityExtra;
            // With this attack the fight became one that counts as shared. The one of the two for whom it counts.
            internal readonly string Shares;

            internal Hit(long at, string source, string target, (FineCell Source, FineCell Target) pair,
                int before, int after, TypedAttack action, MonsterAbility ability = null, (string, int)[] helps = null, int abilityExtra = 0,
                (string, int) fear = default, string shares = null)
            {
                AbilityExtra = abilityExtra; Ability = ability; Helps = helps ?? Array.Empty<(string, int)>(); Fear = fear; Shares = shares;
                At = at; Source = source; Target = target; From = pair.Source; To = pair.Target;
                Before = before; After = after; Action = action;
            }
        }

        // An attack with everything that counts for it, before it takes any health.
        private struct Blow
        {
            internal TypedAttack Action;
            internal (string Source, int Extra)[] Helps;
            internal (string Source, int Saved) Fear;
            internal int AbilityExtra;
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
        // What outlasts a round: which help or shield a fighter has, from whom and through which round, and from which round on an
        // ability may be used again, or that it never may in this fight. Rounds count from 0, as `rounds` does. Between two rounds
        // only what still counts is here.
        private Dictionary<(string Friend, string Ability), (string Source, int LastRound)> effects =
            new Dictionary<(string, string), (string, int)>();
        private Dictionary<string, int> waiting = new Dictionary<string, int>(StringComparer.Ordinal);
        // For the shared fights (D184): who of a group attacked each visitor first. One name is enough, because a fight counts as
        // soon as one of two is somebody who shares it. A fight counts once, and then nobody needs the names any more.
        private Dictionary<string, string> firstAttackers = new Dictionary<string, string>(StringComparer.Ordinal);
        private bool counted;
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
                    rules.IsEnabledMonster(spec.Profile) == actor.Adventurer || actor.Adventurer && spec.Tactics != null || !actor.Adventurer && spec.Elite != null)
                    throw new ArgumentException("fine.combat.invalid_binding");
                var stats = rules.Resolve(spec.Profile, spec.Level, requireEnabled: true, elite: spec.Elite);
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
            candidate.firstAttackers = new Dictionary<string, string>(firstAttackers, StringComparer.Ordinal);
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
            writer.Write(firstAttackers.Count);
            foreach (var first in firstAttackers.OrderBy(pair => pair.Key, StringComparer.Ordinal)) { writer.Write(first.Key); writer.Write(first.Value); }
            writer.Write(counted);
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
        // concerned is defeated. Only the giver of help or fear and the first attacker may have fallen.
        private void ReadLasting(BinaryReader reader, string invalid)
        {
            bool fighting = Status == FineCombatStatus.Active && rounds > 0;
            int count = reader.ReadInt32();
            if (count < 0 || count > 0 && !fighting) throw new InvalidDataException(invalid);
            for (int index = 0; index < count; index++)
            {
                string friend = reader.ReadString(), id = reader.ReadString(), source = reader.ReadString();
                int last = reader.ReadInt32();
                if (!participants.TryGetValue(friend, out var to) || !participants.TryGetValue(source, out var from) || !CanLast(from, to) ||
                    AbilityOf(from).Id != id || motion.Health(friend) == 0 || last < rounds || last > rounds - 1 + AbilityOf(from).LastingRounds ||
                    !effects.TryAdd((friend, id), (source, last))) throw new InvalidDataException(invalid);
            }
            count = reader.ReadInt32();
            if (count < 0 || count > 0 && !fighting) throw new InvalidDataException(invalid);
            for (int index = 0; index < count; index++)
            {
                string id = reader.ReadString();
                int first = reader.ReadInt32();
                if (!participants.TryGetValue(id, out var fighter) || !(AbilityOf(fighter) is MonsterAbility ability) || motion.Health(id) == 0 ||
                    (ability.IsOnce ? first != MonsterAbility.OnceInAFight : first <= rounds || first > rounds + ability.WaitingRounds) ||
                    !waiting.TryAdd(id, first)) throw new InvalidDataException(invalid);
            }
            // What works only once in a fight has been used by whoever gave it.
            if (effects.Values.Any(effect => AbilityOf(participants[effect.Source]).IsOnce && motion.Health(effect.Source) > 0 &&
                !waiting.ContainsKey(effect.Source))) throw new InvalidDataException(invalid);
            count = reader.ReadInt32();
            if (count < 0 || count > 0 && !fighting) throw new InvalidDataException(invalid);
            for (int index = 0; index < count; index++)
            {
                string visitor = reader.ReadString(), monster = reader.ReadString();
                if (!participants.TryGetValue(visitor, out var met) || met.Defender || motion.Health(visitor) == 0 ||
                    !participants.TryGetValue(monster, out var first) || first.Binding.Tactics?.FocusGroup == null || !observed.Contains(monster) ||
                    !firstAttackers.TryAdd(visitor, monster)) throw new InvalidDataException(invalid);
            }
            counted = reader.ReadBoolean();
            if (counted && (!fighting || firstAttackers.Count > 0 || !participants.Values.Any(SharesFights))) throw new InvalidDataException(invalid);
        }

        private static bool SharesFights(Participant fighter) => fighter.Binding.Tactics?.SharesFights == true;

        private static MonsterAbility AbilityOf(Participant fighter) => fighter.Binding.Tactics?.Ability;

        private static bool CanHelp(Participant source, Participant friend) => source != friend && source.Defender == friend.Defender &&
            (AbilityOf(source)?.Use == AbilityUse.HelpFriend || AbilityOf(source)?.Use == AbilityUse.HelpGroup &&
                source.Binding.Tactics.FocusGroup != null && source.Binding.Tactics.FocusGroup == friend.Binding.Tactics?.FocusGroup);

        // Whether the ability of the one can last on the other.
        private static bool CanLast(Participant source, Participant on) =>
            CanHelp(source, on) || AbilityOf(source)?.Use == AbilityUse.ShieldSelf && source == on ||
            AbilityOf(source)?.Use == AbilityUse.WeakenVisitors && source.Defender != on.Defender;

        private bool IsReady(Participant fighter, int round) => AbilityOf(fighter) != null &&
            (!waiting.TryGetValue(fighter.Binding.Id, out int first) || first != MonsterAbility.OnceInAFight && first <= round);

        internal bool MayHelp(string id) => participants.TryGetValue(id, out var fighter) && IsReady(fighter, rounds) && motion.Health(id) > 0;

        internal bool IsHelped(string friend, string ability) =>
            effects.TryGetValue((friend, ability), out var effect) && effect.LastRound >= rounds;

        // The monsters that have help or a raised shield now, for the view. Between two rounds that is everybody for whom it still counts.
        internal string[] Helped() => effects.Keys.Select(key => key.Friend).Where(id => participants[id].Defender).Distinct(StringComparer.Ordinal).ToArray();

        // The visitors who are weaker now, for the view.
        internal string[] Afraid() => effects.Keys.Select(key => key.Friend).Where(id => !participants[id].Defender).Distinct(StringComparer.Ordinal).ToArray();

        // The monsters that this party has met here, whatever has become of them.
        internal string[] Met() => observed.OrderBy(id => id, StringComparer.Ordinal).ToArray();

        // Help and a shield begin at once and last beyond the open round. The same help from another friend only moves its end.
        internal void Help(string source, string friend)
        {
            if (!opportunityIndex.HasValue || !MayHelp(source) || !participants.TryGetValue(friend, out var to) ||
                !CanLast(participants[source], to) || motion.Health(friend) == 0)
                throw new InvalidOperationException("fine.combat.invalid_help");
            var ability = AbilityOf(participants[source]);
            effects[(friend, ability.Id)] = (source, checked(rounds + ability.LastingRounds));
            Wait(source, ability);
        }

        private void Wait(string source, MonsterAbility ability) =>
            waiting[source] = ability.IsOnce ? MonsterAbility.OnceInAFight : checked(rounds + 1 + ability.WaitingRounds);

        // At the end of a round, so that no save holds what is over. Help stays when only its giver has fallen (DL-GAME-042).
        // Monsters fall only in a round. A visitor can also fall in a trap between two rounds, and then the visit calls this at once.
        internal void EndWhatIsOver()
        {
            if (opportunityIndex.HasValue) throw new InvalidOperationException("fine.combat.incomplete_round");
            foreach (var over in effects.Where(pair => Status != FineCombatStatus.Active || pair.Value.LastRound < rounds ||
                motion.Health(pair.Key.Friend) == 0).Select(pair => pair.Key).ToArray()) effects.Remove(over);
            foreach (string over in waiting.Where(pair => Status != FineCombatStatus.Active || pair.Value != MonsterAbility.OnceInAFight && pair.Value <= rounds ||
                motion.Health(pair.Key) == 0).Select(pair => pair.Key).ToArray()) waiting.Remove(over);
            foreach (string over in firstAttackers.Keys.Where(id => Status != FineCombatStatus.Active || motion.Health(id) == 0).ToArray())
                firstAttackers.Remove(over);
            counted &= Status == FineCombatStatus.Active;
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
            if (RaisesShield(source, bodies, rounds))
            {
                Help(source.Binding.Id, source.Binding.Id);
                return OnItself();
            }
            if (RoomToReach(source, bodies, rounds, knownTarget) is Participant[] reached)
            {
                var ability = AbilityOf(source);
                foreach (var one in reached) effects[(one.Binding.Id, ability.Id)] = (source.Binding.Id, checked(rounds + ability.LastingRounds));
                Wait(source.Binding.Id, ability);
                return OnItself();
            }
            if (FriendToHelp(source, bodies, out var between) is Participant friend)
            {
                Help(source.Binding.Id, friend.Binding.Id);
                int health = motion.Health(friend.Binding.Id);
                return new Hit(motion.Now, source.Binding.Id, friend.Binding.Id, between, health, health, null, AbilityOf(source));
            }
            var target = Target(source, bodies, thisRound: true, knownTarget, out var pair);
            if (target == null) return null;
            string id = target.Binding.Id;
            int before = motion.Health(id);
            var blow = Strike(source, target, bodies, rounds);
            var strong = blow.AbilityExtra > 0 ? AbilityOf(source) : null;
            if (strong != null) Wait(source.Binding.Id, strong);
            string shares = null;
            if (source.Binding.Tactics?.FocusGroup is string group)
            {
                focused.Add((group, id));
                shares = Shared(source, id);
            }
            motion.ApplyDamage(id, blow.Action.Damage);
            int after = motion.Health(id);
            roundProgress |= target.Defender && after < before;
            roundTerminal = TerminalStatus();
            return new Hit(motion.Now, source.Binding.Id, id, pair, before, after, blow.Action, strong, blow.Helps, blow.AbilityExtra, blow.Fear, shares);

            // An ability without one target is told as something that the monster does with itself.
            Hit OnItself()
            {
                string self = source.Binding.Id;
                var at = bodies[self].Mask.At(bodies[self].Anchor).First();
                int unchanged = motion.Health(self);
                return new Hit(motion.Now, self, self, (at, at), unchanged, unchanged, null, AbilityOf(source));
            }
        }

        // Two of a group have attacked the same visitor, and one of them shares fights. Damage is not needed (D201). Null: nothing new.
        private string Shared(Participant source, string visitor)
        {
            string id = source.Binding.Id;
            if (counted) return null;
            if (!firstAttackers.TryGetValue(visitor, out string first)) { firstAttackers.Add(visitor, id); return null; }
            if (first == id || participants[first].Binding.Tactics.FocusGroup != source.Binding.Tactics.FocusGroup) return null;
            string shares = SharesFights(source) ? id : SharesFights(participants[first]) ? first : null;
            if (shares == null) return null;
            counted = true;
            firstAttackers.Clear();
            return shares;
        }

        // Whom a fighter attacks from where everybody stands now. What its group has attacked counts only in the open round.
        private Participant Target(Participant source, Dictionary<string, FineMotion.ActorDefinition> bodies, bool thisRound,
            Func<string, string, bool> knownTarget, out (FineCell, FineCell) pair)
        {
            string group = thisRound ? source.Binding.Tactics?.FocusGroup : null;
            foreach (var target in order.Where(item => item.Defender != source.Defender)
                .OrderBy(item => source.Defender ? ClassRank(source.TargetClasses, item.Binding.Profile) : 0)
                .ThenBy(item => group != null && focused.Contains((group, item.Binding.Id)) ? 0 : 1)
                .ThenBy(item => item.Binding.Order).ThenBy(item => item.Binding.Id, StringComparer.Ordinal))
            {
                if (!source.Defender && knownTarget != null && !knownTarget(source.Binding.Id, target.Binding.Id)) continue;
                if (Eligible(source, target, bodies, out pair)) return target;
            }
            pair = default;
            return null;
        }

        // An attack with all help, fear and shields that count in a round. A strong attack is used as soon as it takes more, so it is
        // never wasted on somebody who would fall anyway. All changes of the power are added up first (DL-GAME-039).
        private Blow Strike(Participant source, Participant target, Dictionary<string, FineMotion.ActorDefinition> bodies,
            int round, int morePercent = 0, int moreProtection = 0)
        {
            var victim = bodies[target.Binding.Id];
            bool penalized = source.Stats.Category == "Physical" && victim.Mask.At(victim.Anchor).Any(motion.HasCorpse);
            int protection = moreProtection;
            foreach (var effect in effects.Where(pair => pair.Key.Friend == target.Binding.Id && pair.Value.LastRound >= round))
                protection = checked(protection + AbilityOf(participants[effect.Value.Source]).ProtectionPercent);
            TypedAttack With(int percent) => rules.ResolveSpatialAttack(source.Stats, target.Binding.Profile, target.Stats,
                motion.Health(target.Binding.Id), penalized ? corpsePercent : 100, percent, protection);
            // Help for one friend comes before help for a group.
            var helps = new List<(string Source, int Power)>();
            var fear = (Source: (string)null, Power: 0);
            foreach (var effect in effects.Where(pair => pair.Key.Friend == source.Binding.Id && pair.Value.LastRound >= round)
                .OrderBy(pair => AbilityOf(participants[pair.Value.Source]).IsForRoom).ThenBy(pair => pair.Key.Ability, StringComparer.Ordinal))
            {
                int power = AbilityOf(participants[effect.Value.Source]).PowerPercent;
                if (power > 0) helps.Add((effect.Value.Source, power));
                else if (power < 0) fear = (effect.Value.Source, checked(fear.Power + power));
            }
            int change = checked(morePercent + fear.Power + helps.Sum(help => help.Power));
            var blow = new Blow { Action = With(change) };
            int own = 0;
            if (AbilityOf(source)?.Use == AbilityUse.StrongAttack && IsReady(source, round))
            {
                var strong = With(checked(change + AbilityOf(source).PowerPercent));
                blow.AbilityExtra = strong.Damage - blow.Action.Damage;
                if (blow.AbilityExtra > 0) { own = AbilityOf(source).PowerPercent; blow.Action = strong; }
            }
            // Each one gets what its help alone adds, and the last one the rest, so that together it is what was really added (X9).
            blow.Helps = new (string, int)[helps.Count];
            if (helps.Count > 0)
            {
                int without = With(own).Damage, left = blow.Action.Damage - without;
                for (int index = 0; index < helps.Count; index++)
                {
                    int extra = index == helps.Count - 1 ? left : Math.Min(left, With(checked(own + helps[index].Power)).Damage - without);
                    blow.Helps[index] = (helps[index].Source, extra);
                    left -= extra;
                }
            }
            if (fear.Source != null) blow.Fear = (fear.Source, With(checked(change + own - fear.Power)).Damage - blow.Action.Damage);
            return blow;
        }

        // A badly hurt monster raises its shield instead of attacking, but only while a visitor can still reach it and the shield
        // would save it at least 1 health from one of them.
        private bool RaisesShield(Participant fighter, Dictionary<string, FineMotion.ActorDefinition> bodies, int round)
        {
            var ability = AbilityOf(fighter);
            string id = fighter.Binding.Id;
            if (ability?.Use != AbilityUse.ShieldSelf || !IsReady(fighter, round) || effects.ContainsKey((id, ability.Id)) ||
                motion.Health(id) == 0 || motion.Health(id) * 100L > (long)ability.HealthPercent * fighter.Stats.MaxHealth) return false;
            foreach (var enemy in order)
            {
                if (motion.Health(enemy.Binding.Id) == 0 || !Eligible(enemy, fighter, bodies, out _)) continue;
                int plain = Strike(enemy, fighter, bodies, round).Action.Damage;
                if (Strike(enemy, fighter, bodies, round, moreProtection: ability.ProtectionPercent).Action.Damage < plain) return true;
            }
            return false;
        }

        // First every friend gets help once, the one with the strongest next attack first. A friend whose help still counts gets none
        // again, and nobody gets help that adds nothing (V6 of the design). With no friend left, the monster attacks (owner, 2026-12-29).
        private Participant FriendToHelp(Participant source, Dictionary<string, FineMotion.ActorDefinition> bodies, out (FineCell, FineCell) between,
            bool helpers = true)
        {
            between = default;
            var ability = AbilityOf(source);
            if (ability?.Use != AbilityUse.HelpFriend || !source.Defender || !observed.Contains(source.Binding.Id) || !MayHelp(source.Binding.Id)) return null;
            Participant best = null;
            int strongest = 0;
            for (int index = 0; index < order.Length; index++)
            {
                var friend = order[index];
                if (!CanHelp(source, friend) || motion.Health(friend.Binding.Id) == 0 || motion.Held(friend.Binding.Id)) continue;
                // Who has had its turn attacks next in the following round.
                bool thisRound = index >= opportunityIndex.Value;
                int round = thisRound ? rounds : checked(rounds + 1);
                if (effects.ContainsKey((friend.Binding.Id, ability.Id))) continue;
                // One that will help somebody or raise its shield does not attack next.
                if (AbilityOf(friend)?.Use == AbilityUse.HelpFriend && (!helpers || IsReady(friend, round) &&
                    FriendToHelp(friend, bodies, out _, helpers: false) != null)) continue;
                if (RaisesShield(friend, bodies, round)) continue;
                if (AbilityOf(friend)?.IsForRoom == true && (helpers ? RoomToReach(friend, bodies, round, null, helpers: false) != null : IsReady(friend, round))) continue;
                var target = Target(friend, bodies, thisRound, null, out _);
                if (target == null) continue;
                int plain = Strike(friend, target, bodies, round).Action.Damage;
                int helped = Strike(friend, target, bodies, round, ability.PowerPercent).Action.Damage;
                if (helped <= plain || helped <= strongest || !Reaches(source, friend, bodies, out var pair)) continue;
                best = friend; strongest = helped; between = pair;
            }
            return best;
        }

        // Whom an ability for the whole room reaches, or null when it is not used. It is worth it when the next hit of enough of them
        // takes at least 1 health more or less than without it (X2, X3). Then all of them get it, wherever in the room they stand (X4).
        private Participant[] RoomToReach(Participant source, Dictionary<string, FineMotion.ActorDefinition> bodies, int round,
            Func<string, string, bool> knownTarget, bool helpers = true)
        {
            var ability = AbilityOf(source);
            if (ability?.IsForRoom != true || !source.Defender || !observed.Contains(source.Binding.Id) || motion.Health(source.Binding.Id) == 0 ||
                !IsReady(source, round) || !IsInRoom(source, bodies)) return null;
            int changed = 0;
            for (int index = 0; index < order.Length; index++)
            {
                var one = order[index];
                if (!CanLast(source, one) || motion.Health(one.Binding.Id) == 0 || motion.Held(one.Binding.Id) || !IsInRoom(one, bodies) ||
                    effects.ContainsKey((one.Binding.Id, ability.Id))) continue;
                bool thisRound = index >= opportunityIndex.Value;
                int next = thisRound ? rounds : checked(rounds + 1);
                // One that will use an ability of its own instead of attacking does not hit next.
                if (AbilityOf(one)?.Use == AbilityUse.HelpFriend && (!helpers || IsReady(one, next) && FriendToHelp(one, bodies, out _, helpers: false) != null) ||
                    AbilityOf(one)?.IsForRoom == true && (helpers ? RoomToReach(one, bodies, next, knownTarget, helpers: false) != null : IsReady(one, next)) ||
                    RaisesShield(one, bodies, next)) continue;
                var target = Target(one, bodies, thisRound, knownTarget, out _);
                if (target == null) continue;
                int plain = Strike(one, target, bodies, next).Action.Damage, after = Strike(one, target, bodies, next, ability.PowerPercent).Action.Damage;
                if (ability.PowerPercent > 0 ? after > plain : after < plain) changed++;
            }
            return changed < ability.LeastTargets ? null : order.Where(one => CanLast(source, one) && motion.Health(one.Binding.Id) > 0 && IsInRoom(one, bodies)).ToArray();
        }

        private bool IsInRoom(Participant one, Dictionary<string, FineMotion.ActorDefinition> bodies) =>
            bodies.TryGetValue(one.Binding.Id, out var body) && floor.ContainsStationBody(room, body.Mask.At(body.Anchor));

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
            return source.Defender != target.Defender && observed.Contains((source.Defender ? source : target).Binding.Id) &&
                Reaches(source, target, bodies, out pair);
        }

        // Whether an attack or an ability gets from one to the other: both in the room, near enough, and nothing in between.
        private bool Reaches(Participant source, Participant target,
            Dictionary<string, FineMotion.ActorDefinition> bodies, out (FineCell, FineCell) pair)
        {
            pair = default;
            if (!bodies.TryGetValue(source.Binding.Id, out var from) || !bodies.TryGetValue(target.Binding.Id, out var to) ||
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
