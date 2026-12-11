using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal enum FineTrapResolution { Activated, RecipientDefeated, ApparatusUnavailable, AlreadyActivated }

    // Captured placement and trigger inputs. The live query must verify this exact
    // binding, current readiness and eligibility without mutating apparatus state.
    internal sealed class FineTrapTrigger
    {
        internal string AssignmentId { get; }
        internal string PlacementBinding { get; }
        internal int Sequence { get; }
        internal int MinimumDamage { get; }
        internal int MaximumDamage { get; }
        internal double Severity { get; }
        internal int HeatPressure { get; }
        internal IReadOnlyList<FineCell> Cells { get; }

        internal FineTrapTrigger(string assignmentId, string placementBinding, int sequence,
            IEnumerable<FineCell> cells, int minimumDamage, int maximumDamage, double severity, int heatPressure)
        {
            if (string.IsNullOrWhiteSpace(assignmentId) || string.IsNullOrWhiteSpace(placementBinding) || sequence < 0)
                throw new ArgumentException("fine.trap.invalid_capture");
            RunEncounterResolver.Interpolate(minimumDamage, maximumDamage, severity);
            var mask = new FineMask(cells);
            AssignmentId = assignmentId;
            PlacementBinding = placementBinding;
            Sequence = sequence;
            MinimumDamage = minimumDamage;
            MaximumDamage = maximumDamage;
            Severity = severity;
            HeatPressure = heatPressure;
            Cells = mask.Offsets;
        }
    }

    internal sealed class FineReachedTrap
    {
        internal FineTrapTrigger Trigger { get; }
        internal string Actor { get; }
        internal string Visit { get; }
        internal FineCell CommittedPose { get; }
        internal IReadOnlyList<FineCell> Exposure { get; }
        internal bool EndpointOverlap { get; }
        internal long ReachedAt { get; }
        internal long Due { get; }

        internal FineReachedTrap(FineTrapTrigger trigger, string actor, string visit, FineCell committedPose,
            FineCell[] exposure, bool endpointOverlap, long reachedAt, long due)
        {
            Trigger = trigger;
            Actor = actor;
            Visit = visit;
            CommittedPose = committedPose;
            Exposure = Array.AsReadOnly(exposure);
            EndpointOverlap = endpointOverlap;
            ReachedAt = reachedAt;
            Due = due;
        }
    }

    internal readonly struct FineTrapOutcome
    {
        internal readonly FineReachedTrap Contact;
        internal readonly FineTrapResolution Reason;
        internal readonly int Damage;
        internal readonly int HeatPressure;
        internal readonly long At;

        internal FineTrapOutcome(FineReachedTrap contact, FineTrapResolution reason, int damage, int heatPressure, long at)
        {
            Contact = contact;
            Reason = reason;
            Damage = damage;
            HeatPressure = heatPressure;
            At = at;
        }
    }

    // Execution-local obligations and receipts only. There is no durable apparatus writer here.
    internal sealed class FineTrapContacts
    {
        private readonly Dictionary<FineCell, List<FineTrapTrigger>> byCell = new Dictionary<FineCell, List<FineTrapTrigger>>();
        private readonly HashSet<string> spent = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<FineReachedTrap> pending = new List<FineReachedTrap>();
        private readonly Func<FineReachedTrap, bool> canAuthorize;
        private readonly long interval;
        private readonly double mitigation;
        private bool bound;
        internal long? NextDue => pending.Select(contact => (long?)contact.Due).Min();

        internal FineTrapContacts(IEnumerable<FineTrapTrigger> triggers, long interval,
            double mitigation, Func<FineReachedTrap, bool> canAuthorize)
        {
            if (interval <= 0 || double.IsNaN(mitigation) || double.IsInfinity(mitigation) || mitigation < 0)
                throw new ArgumentException("fine.trap.invalid_rules");
            this.canAuthorize = canAuthorize ?? throw new ArgumentNullException(nameof(canAuthorize));
            this.interval = interval;
            this.mitigation = mitigation;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var trigger in triggers)
            {
                if (!ids.Add(trigger.AssignmentId)) throw new ArgumentException("fine.trap.duplicate_assignment");
                foreach (var cell in trigger.Cells)
                {
                    if (!byCell.TryGetValue(cell, out var list)) byCell.Add(cell, list = new List<FineTrapTrigger>());
                    list.Add(trigger);
                }
            }
        }

        internal bool IsHeld(string actor) => pending.Any(contact => contact.Actor == actor);

        internal void Bind()
        {
            if (bound) throw new InvalidOperationException("fine.trap.contacts_already_owned");
            bound = true;
        }

        internal void Reach(string actor, string visit, FineCell pose, ISet<FineCell> swept,
            ISet<FineCell> endpoint, long now, ICollection<FineTrapOutcome> outcomes)
        {
            var found = new Dictionary<FineTrapTrigger, List<FineCell>>();
            foreach (var cell in swept)
            {
                if (!byCell.TryGetValue(cell, out var definitions)) continue;
                foreach (var trigger in definitions)
                {
                    if (!found.TryGetValue(trigger, out var cells)) found.Add(trigger, cells = new List<FineCell>());
                    cells.Add(cell);
                }
            }
            foreach (var pair in found.OrderBy(item => item.Key.Sequence).ThenBy(item => item.Key.AssignmentId, StringComparer.Ordinal))
            {
                var contact = new FineReachedTrap(pair.Key, actor, visit, pose, pair.Value.OrderBy(cell => cell).ToArray(),
                    pair.Value.Any(endpoint.Contains), now, checked(now + interval));
                if (spent.Contains(pair.Key.AssignmentId))
                    outcomes.Add(new FineTrapOutcome(contact, FineTrapResolution.AlreadyActivated, 0, 0, now));
                else pending.Add(contact);
            }
        }

        internal void Resolve(long now, Func<string, bool> alive, Func<double> expertise, Action<string, int> damage,
            ICollection<FineTrapOutcome> outcomes)
        {
            // One interval per reached actor batch. At a shared due time older reached
            // events win first, then placement order and stable actor identity.
            var due = pending.Where(contact => contact.Due == now).OrderBy(contact => contact.ReachedAt)
                .ThenBy(contact => contact.Trigger.Sequence).ThenBy(contact => contact.Trigger.AssignmentId, StringComparer.Ordinal)
                .ThenBy(contact => contact.Actor, StringComparer.Ordinal).ToArray();
            foreach (var contact in due)
            {
                var trigger = contact.Trigger;
                var reason = FineTrapResolution.Activated;
                int applied = 0;
                if (!alive(contact.Actor)) reason = FineTrapResolution.RecipientDefeated;
                else if (spent.Contains(trigger.AssignmentId)) reason = FineTrapResolution.AlreadyActivated;
                else if (!canAuthorize(contact)) reason = FineTrapResolution.ApparatusUnavailable;
                else
                {
                    int raw = RunEncounterResolver.Interpolate(trigger.MinimumDamage, trigger.MaximumDamage, trigger.Severity);
                    double multiplier = Math.Max(0d, Math.Min(1d, 1d - mitigation * expertise()));
                    applied = (int)Math.Round(raw * multiplier, MidpointRounding.AwayFromZero);
                    damage(contact.Actor, applied);
                    spent.Add(trigger.AssignmentId);
                }
                pending.Remove(contact);
                outcomes.Add(new FineTrapOutcome(contact, reason, applied,
                    reason == FineTrapResolution.Activated ? trigger.HeatPressure : 0, now));
            }
        }
    }
}
