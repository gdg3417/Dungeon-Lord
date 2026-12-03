using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;

namespace DungeonBuilder.M0.Gameplay.RunSimulation
{
    internal readonly struct TrapAdmissionBounds
    {
        internal readonly long ScheduledEvents, Decisions, Bytes, CombatWork, CombatEvents, Encounters;
        internal TrapAdmissionBounds(long scheduled, long decisions, long bytes, long work, long events, long encounters)
        {
            ScheduledEvents = scheduled; Decisions = decisions; Bytes = bytes;
            CombatWork = work; CombatEvents = events; Encounters = encounters;
        }
    }

    // Proves properties of an unadvanced capture. Runs existing room planning and
    // movement queries, but never resolves combat, branches, traps or settlement.
    internal static class TrapAdmissionAssurance
    {
        internal const string Invalid = "run.trap.admission_invalid";
        internal const string Termination = "run.trap.admission_termination";
        internal const string UnprovenRoster = "run.trap.admission_roster";

        internal static TrapAdmissionBounds Check(RunExecution execution, LivingDungeonProfile profile,
            int maximumEventsPerBoundary)
        {
            if (execution?.Snapshot?.HasTrapAuthorization != true || execution.Combat == null || profile == null ||
                execution.NextOrdinal != 0 || execution.IsTerminal || execution.StartInputs == null ||
                execution.TransferGate != null || maximumEventsPerBoundary <= 0 ||
                execution.Party.Members.Any(m => !m.IsActive))
                throw new ArgumentException(Invalid);

            checked
            {
                // Legacy retained executions can still consume their full configured budgets.
                if (execution.MaximumEvents > profile.MaximumPartyReplay ||
                    profile.MaximumPartyReplay * profile.MaximumRetained > profile.MaximumTotalReplay ||
                    profile.MaximumPartyReplay * profile.MaximumActive > maximumEventsPerBoundary)
                    throw new InvalidOperationException("run.checkpoint.replay_limit");

                var snapshot = execution.Snapshot;
                var kernel = execution.Combat.Kernel;
                var rules = kernel.Configuration;
                long workLimit = Math.Min(rules.MaximumWork, profile.MaximumCombatWork);
                long work = kernel.WorkCount, events = 0, encounters = 0;
                if (!rules.IsProduction || work > workLimit || rules.MaximumWork > profile.MaximumCombatWork)
                    throw new InvalidOperationException(CombatC0Kernel.Workload);

                void AddWork(long amount)
                {
                    work = checked(work + amount);
                    if (work > workLimit) throw new InvalidOperationException(CombatC0Kernel.Workload);
                }

                var decisionBytes = new Dictionary<string, int>(StringComparer.Ordinal);
                long decisions = 0;
                long bytes = execution.ExportCheckpoint(profile.Checkpoints).GetBytes().LongLength +
                    TransferCheckpointCodec.MaximumAdmissionGrowth(execution);
                void CountDecision(CapturedTrap trap)
                {
                    if (trap == null) throw new ArgumentException(Invalid);
                    if (!decisionBytes.TryGetValue(trap.AssignmentId, out int encoded))
                        decisionBytes.Add(trap.AssignmentId, encoded = TrapDecision.MaximumEncodedBytes(trap));
                    decisions = checked(decisions + 1);
                    bytes = checked(bytes + encoded);
                    if (bytes > profile.MaximumCheckpointBytes) throw new InvalidOperationException("run.checkpoint.byte_limit");
                }

                foreach (var trap in snapshot.RequiredTrapVisits) CountDecision(trap);
                foreach (var floor in snapshot.Floors)
                {
                    var plan = floor.MaterializePlan();
                    foreach (var fork in plan.Forks)
                        foreach (var a in fork.Assignments.Where(IsTrap))
                            CountDecision(snapshot.TrapCandidate(a.AssignmentId));
                    foreach (var required in plan.RequiredRooms)
                    {
                        var room = required.Room;
                        var path = IntraroomTraversal.Plan(room, false, AddWork);
                        if (kernel.ActualRules != null)
                            IntraroomTraversal.Plan(room, false, AddWork); // prior rooms may be retraced
                        foreach (var interaction in path.Interactions.Where(i => i.Kind == RunSpatialEventKind.TrapTriggered))
                            CountDecision(snapshot.TrapCandidate(interaction.Assignment.AssignmentId));
                        ProveRoom(execution, room, path.Path, AddWork, out long roomWork, out long roomEvents, out long roomEncounters);
                        AddWork(roomWork);
                        events += roomEvents;
                        encounters += roomEncounters;
                        if (events > rules.MaximumEvents || encounters > rules.MaximumEncounters)
                            throw new InvalidOperationException(CombatC0Kernel.Workload);
                    }
                }

                if (kernel.ActualRules != null)
                {
                    // The return uses at most one copy of the inward required path.
                    // The extra movement/control events are included in MaximumEvents.
                    AddWork(execution.MaximumEvents);
                    var timing = execution.CapturedTiming;
                    long maximumDuration = new[] { timing.UnitsPerTileEdge, timing.MonsterInteractionUnits,
                        timing.TrapInteractionUnits, timing.LootInteractionUnits, timing.FloorTransferUnits }.Max();
                    _ = checked(execution.MaximumEvents * maximumDuration);
                }
                if (decisions > execution.MaximumEvents || bytes > profile.MaximumCheckpointBytes)
                    throw new InvalidOperationException("run.checkpoint.byte_limit");
                return new TrapAdmissionBounds(execution.MaximumEvents, decisions, bytes, work, events, encounters);
            }
        }

        private static bool IsTrap(CorridorContentAssignment assignment) =>
            assignment.CategoryId == CanonicalSpatialSaveContracts.TrapCategoryId;

        private static void ProveRoom(RunExecution execution, MvpOrderedRouteRoom room, TileCoordinate[] path,
            Action<long> addGeometryWork, out long work, out long events, out long encounters)
        {
            checked
            {
                var kernel = execution.Combat.Kernel;
                var party = execution.Party;
                var monsters = room.OrderedAssignments().Where(a => a.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId &&
                    kernel.MonsterEligible(a.AssignmentId)).ToArray();
                var positions = monsters.ToDictionary(a => a.AssignmentId, a => a.RoomLocalPosition, StringComparer.Ordinal);
                var resolved = new HashSet<string>(StringComparer.Ordinal);
                var geometry = execution.Combat.Geometry(room, addGeometryWork);
                long fightWork = 0, fightEvents = 0, fightCount = 0;
                long lastConditionalWork = 0, lastConditionalEvents = 0;
                bool lastConditional = false;
                foreach (var anchor in path)
                {
                    // Every successful continuation removes at least one monster.
                    // A skipped collection leaves positions alone and advances the anchor.
                    while (true)
                    {
                        addGeometryWork(1);
                        var group = geometry.Collect(anchor, monsters, positions, resolved);
                        if (group.Participating.Length == 0) break;

                        var links = group.Links.ToDictionary(link => (link.ActorId, link.TargetId));
                        bool conditional = group.Participating.Any(id =>
                        {
                            string monster = CombatC0Kernel.MonsterId(party, id);
                            return !party.Members.All(member =>
                            {
                                string actor = CombatC0Kernel.MemberId(party, member.MemberOrdinal);
                                return links[(monster, actor)].Reason == CombatC0Reason.Legal ||
                                    links[(actor, monster)].Reason == CombatC0Reason.Legal;
                            });
                        });
                        if (conditional && group.Assignments.Length != 1)
                            throw new InvalidOperationException(UnprovenRoster);

                        BoundFight(kernel, group, links, out long fight, out long evidence);
                        if (conditional || lastConditional)
                        {
                            // Either the last monster is skipped and the positions stay as before,
                            // or it dies and all later collections are empty. Budget one fight,
                            // at its most expensive possible anchor, and one empty recollection.
                            lastConditionalWork = Math.Max(lastConditionalWork, fight);
                            lastConditionalEvents = Math.Max(lastConditionalEvents, evidence);
                            if (!lastConditional)
                                addGeometryWork(checked(1L + (long)monsters.Length * monsters.Length + positions.Count +
                                    (long)party.Members.Count * party.Members.Count));
                            lastConditional = true;
                            break;
                        }
                        fightWork += fight;
                        fightEvents += evidence;
                        fightCount++;
                        positions = group.Positions;
                        foreach (var id in group.Participating)
                            if (!resolved.Add(id)) throw new ArgumentException(Invalid);
                    }
                }
                // At most one bypass per initially eligible assignment. Including
                // eventual defeated assignments here is deliberately conservative.
                work = fightWork + lastConditionalWork + monsters.LongLength;
                events = fightEvents + lastConditionalEvents + monsters.LongLength;
                encounters = fightCount + (lastConditional ? 1 : 0);
            }
        }

        private static void BoundFight(CombatC0Kernel kernel, CombatC0Group group,
            Dictionary<(string, string), CombatC0AttackLink> links, out long work, out long events)
        {
            checked
            {
                var party = kernel.Party;
                var members = party.Members.Select(member => new {
                    Id = CombatC0Kernel.MemberId(party, member.MemberOrdinal),
                    Damage = kernel.MemberProfile(member.ClassId).Damage, Health = member.CurrentHealth
                }).ToArray();
                var monsters = group.Participating.Select(id => new {
                    Id = CombatC0Kernel.MonsterId(party, id),
                    Damage = kernel.MonsterProfile(id).Damage, Health = kernel.MonsterHealth(id)
                }).ToArray();
                bool Legal(string attacker, string victim) => links[(attacker, victim)].Reason == CombatC0Reason.Legal;
                if (kernel.ActualRules != null)
                {
                    // With fixed attacks and links, an entire ineffective round cannot be
                    // followed by a positive round: no defender died, so each surviving
                    // member still has the same first living legal target. Party losses
                    // can only remove attack opportunities. Budget the positive hits
                    // followed by one withdrawal window.
                    bool alwaysEffective = monsters.All(m => members.All(a =>
                        Legal(a.Id, m.Id) && kernel.UnclippedDamage(a.Id, m.Id) > 0));
                    long positiveHits = 0;
                    foreach (var m in monsters)
                    {
                        var damage = members.Where(a => Legal(a.Id, m.Id))
                            .Select(a => kernel.UnclippedDamage(a.Id, m.Id)).Where(d => d > 0).DefaultIfEmpty().Min();
                        if (damage > 0) positiveHits += Hits(m.Health, damage);
                    }
                    long actualRounds = positiveHits + (alwaysEffective ? 0 : kernel.ActualRules.WithdrawalRounds);
                    CostFight(kernel, group, members.LongLength, monsters.LongLength, links.Count, actualRounds, out work, out events);
                    return;
                }
                // Positive basic damage is required for this monotone-health proof.
                if (members.Any(a => a.Damage <= 0) || monsters.Any(a => a.Damage <= 0))
                    throw new InvalidOperationException(Termination);

                bool fullIncoming = monsters.All(m => members.All(a => Legal(a.Id, m.Id)));
                bool fullOutgoing = monsters.All(m => members.All(a => Legal(m.Id, a.Id)));
                long rounds = long.MaxValue;
                if (fullIncoming)
                    rounds = monsters.Sum(m => Hits(m.Health, members.Min(a => a.Damage)));
                if (fullOutgoing)
                    rounds = Math.Min(rounds, members.Sum(a => Hits(a.Health, monsters.Min(m => m.Damage))));

                if (!fullIncoming && !fullOutgoing)
                {
                    bool harmless = monsters.All(m => members.All(a => !Legal(m.Id, a.Id)));
                    if (harmless)
                    {
                        // Every participant has an incoming link from a surviving member.
                        // With no retaliation those links cannot disappear during combat.
                        rounds = monsters.Sum(m => Hits(m.Health, members.Where(a => Legal(a.Id, m.Id)).Min(a => a.Damage)));
                    }
                    else if (monsters.All(m => members.All(a => Legal(m.Id, a.Id)) ||
                        members.All(a => Legal(a.Id, m.Id))))
                    {
                        // A surviving monster can attack any remaining member or be attacked
                        // by every remaining member. Every nonterminal round burns one hit.
                        long defenderHits = monsters.Sum(m => Hits(m.Health,
                            members.Where(a => Legal(a.Id, m.Id)).Select(a => a.Damage).DefaultIfEmpty(int.MaxValue).Min()));
                        long partyHits = members.Sum(a => Hits(a.Health,
                            monsters.Where(m => Legal(m.Id, a.Id)).Select(m => m.Damage).DefaultIfEmpty(int.MaxValue).Min()));
                        rounds = defenderHits + partyHits;
                    }
                }

                CostFight(kernel, group, members.LongLength, monsters.LongLength, links.Count, rounds, out work, out events);
            }
        }

        private static void CostFight(CombatC0Kernel kernel, CombatC0Group group, long members, long monsters,
            long directed, long rounds, out long work, out long events)
        {
            checked
            {
                if (rounds <= 0 || rounds > kernel.Configuration.MaximumRounds)
                    throw new InvalidOperationException(Termination);
                long actors = members + group.Assignments.LongLength;
                long participating = members + monsters;
                long targetScans = 2 * members * monsters;
                // The kernel charges full actors and links for preparation, then one
                // action and at most the entire opposing target list per actor per round.
                work = actors + directed + actors * actors * actors + directed * directed +
                    directed * actors + rounds * (participating + targetScans);
                events = 2 + directed + rounds * participating;
            }
        }

        private static long Hits(int health, int damage) => ((long)health + damage - 1) / damage;
    }
}
