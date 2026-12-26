using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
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
        internal readonly int HealthBefore, HealthAfter;
        internal int AppliedDamage => HealthBefore - HealthAfter;
        internal readonly int HeatPressure;
        internal readonly long At;

        internal FineTrapOutcome(FineReachedTrap contact, FineTrapResolution reason, int damage, int healthBefore, int healthAfter, int heatPressure, long at)
        {
            Contact = contact;
            Reason = reason;
            Damage = damage;
            HealthBefore = healthBefore;
            HealthAfter = healthAfter;
            HeatPressure = heatPressure;
            At = at;
        }
    }

    // Execution-local obligations and receipts only. There is no durable apparatus writer here.
    internal sealed class FineTrapContacts
    {
        private readonly Dictionary<FineCell, List<FineTrapTrigger>> byCell = new Dictionary<FineCell, List<FineTrapTrigger>>();
        private readonly HashSet<string> spent = new HashSet<string>(StringComparer.Ordinal);
        private readonly SortedSet<FineReachedTrap> pending = new SortedSet<FineReachedTrap>(
            Comparer<FineReachedTrap>.Create(CompareContacts));
        private readonly Func<FineReachedTrap, bool> canAuthorize;
        private readonly HashSet<(string Visit, string Assignment)> visitActivations =
            new HashSet<(string, string)>();
        private readonly long interval;
        private readonly double mitigation;
        private bool bound;
        // Traps that no longer stand where this party would meet them. This follows from the dungeon, so no save holds it.
        private HashSet<string> ignored = new HashSet<string>(StringComparer.Ordinal);
        internal IEnumerable<string> Ignored => ignored.OrderBy(id => id, StringComparer.Ordinal);
        internal void Ignore(IEnumerable<string> assignments) => ignored = new HashSet<string>(assignments, StringComparer.Ordinal);
        internal long? NextDue => pending.Min?.Due;

        internal FineTrapContacts(IEnumerable<FineTrapTrigger> triggers, long interval,
            double mitigation, Func<FineReachedTrap, bool> canAuthorize)
        {
            if (interval <= 0 || double.IsNaN(mitigation) || double.IsInfinity(mitigation) || mitigation < 0)
                throw new ArgumentException("fine.trap.invalid_rules");
            this.canAuthorize = canAuthorize;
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

        private FineTrapContacts(FineTrapContacts source)
        {
            if (source.canAuthorize != null) throw new InvalidOperationException("fine.trap.fixture_cannot_fork");
            ignored = source.ignored; // Replaced as a whole, never changed.
            byCell = source.byCell; // Built once by admission and never mutated.
            interval = source.interval;
            mitigation = source.mitigation;
            pending.UnionWith(source.pending);
            visitActivations.UnionWith(source.visitActivations);
            bound = true;
        }

        internal FineTrapContacts ForkCanonical() => new FineTrapContacts(this);

        // The captured trigger set, for proving a regenerated set equals a retained one.
        internal FineTrapTrigger[] Triggers => byCell.Values.SelectMany(list => list).Distinct()
            .OrderBy(trigger => trigger.PlacementBinding, StringComparer.Ordinal).ToArray();

        internal void WriteCanonicalProjection(System.IO.BinaryWriter writer)
        {
            if (canAuthorize != null) throw new InvalidOperationException("fine.trap.fixture_cannot_fork");
            writer.Write(bound);
            writer.Write(pending.Count);
            foreach (var contact in pending) WriteContact(writer, contact);
            writer.Write(visitActivations.Count);
            foreach (var right in visitActivations.OrderBy(r => r.Visit, StringComparer.Ordinal)
                .ThenBy(r => r.Assignment, StringComparer.Ordinal))
            {
                writer.Write(right.Visit);
                writer.Write(right.Assignment);
            }
        }

        // Restore the current visit's trap rights and pending contacts against
        // captured placement identities. This supplies no apparatus authority.
        internal static FineTrapContacts RestoreRoot(byte[] bytes, SpatialSerializedInputLimits limits,
            IEnumerable<FineTrapTrigger> captured, long interval, double mitigation, long now)
        {
            const string invalid = "fine.trap.invalid_root";
            if (!limits.IsValid || bytes == null || bytes.Length > limits.MaximumInputBytes || captured == null || now < 0)
                throw new InvalidDataException(invalid);
            using var reader = new BinaryReader(new MemoryStream(bytes, writable: false), new UTF8Encoding(false, true));
            var contacts = ReadRoot(reader, limits, captured, interval, mitigation, now);
            if (reader.BaseStream.Position != reader.BaseStream.Length ||
                !bytes.AsSpan().SequenceEqual(RunCheckpointCodec.Bytes(contacts.WriteCanonicalProjection)))
                throw new InvalidDataException(invalid);
            return contacts;
        }

        internal static FineTrapContacts ReadRoot(BinaryReader reader, SpatialSerializedInputLimits limits,
            IEnumerable<FineTrapTrigger> captured, long interval, double mitigation, long now)
        {
            const string invalid = "fine.trap.invalid_root";
            int limit = limits.MaximumCollectionRecords;
            var triggers = captured.Take(limit == int.MaxValue ? limit : limit + 1).ToArray();
            if (triggers.Length > limit) throw new InvalidDataException(invalid);
            var placements = triggers.ToDictionary(trap => trap.PlacementBinding, StringComparer.Ordinal);
            var assignments = triggers.Select(trap => trap.AssignmentId).ToHashSet(StringComparer.Ordinal);
            var contacts = new FineTrapContacts(triggers, interval, mitigation, null);
            if (!reader.ReadBoolean()) throw new InvalidDataException(invalid);
            contacts.Bind();

            int pending = Count();
            for (int index = 0; index < pending; index++)
            {
                var contact = ReadRootContact(reader, limits, placements, interval, now);
                if (contact.Due <= now || !contacts.pending.Add(contact))
                    throw new InvalidDataException(invalid);
            }

            int used = Count();
            for (int index = 0; index < used; index++)
            {
                string visit = reader.ReadString(), assignment = reader.ReadString();
                if (string.IsNullOrWhiteSpace(visit) || !assignments.Contains(assignment) ||
                    !contacts.visitActivations.Add((visit, assignment)))
                    throw new InvalidDataException(invalid);
            }
            return contacts;

            int Count()
            {
                int count = reader.ReadInt32();
                if (count < 0 || count > limits.MaximumCollectionRecords) throw new InvalidDataException(invalid);
                return count;
            }
        }

        private static FineReachedTrap ReadRootContact(BinaryReader reader, SpatialSerializedInputLimits limits,
            IReadOnlyDictionary<string, FineTrapTrigger> placements, long interval, long now)
        {
            const string invalid = "fine.trap.invalid_root";
            if (!placements.TryGetValue(reader.ReadString(), out var trigger)) throw new InvalidDataException(invalid);
            string actor = reader.ReadString(), visit = reader.ReadString();
            var pose = new FineCell(reader.ReadInt32(), reader.ReadInt32());
            bool endpoint = reader.ReadBoolean();
            long reached = reader.ReadInt64(), due = reader.ReadInt64();
            int exposureCount = reader.ReadInt32();
            if (string.IsNullOrWhiteSpace(actor) || string.IsNullOrWhiteSpace(visit) ||
                reached < 0 || reached > now || due != checked(reached + interval) ||
                exposureCount <= 0 || exposureCount > trigger.Cells.Count || exposureCount > limits.MaximumCollectionRecords)
                throw new InvalidDataException(invalid);

            var exposed = new FineCell[exposureCount];
            for (int i = 0; i < exposed.Length; i++)
            {
                exposed[i] = new FineCell(reader.ReadInt32(), reader.ReadInt32());
                if (!trigger.Cells.Contains(exposed[i]) || i != 0 && exposed[i - 1].CompareTo(exposed[i]) >= 0)
                    throw new InvalidDataException(invalid);
            }
            return new FineReachedTrap(trigger, actor, visit, pose, exposed, endpoint, reached, due);
        }

        private static void WriteContact(System.IO.BinaryWriter writer, FineReachedTrap contact)
        {
            writer.Write(contact.Trigger.PlacementBinding); writer.Write(contact.Actor); writer.Write(contact.Visit);
            writer.Write(contact.CommittedPose.X); writer.Write(contact.CommittedPose.Y);
            writer.Write(contact.EndpointOverlap); writer.Write(contact.ReachedAt); writer.Write(contact.Due);
            writer.Write(contact.Exposure.Count);
            foreach (var cell in contact.Exposure) { writer.Write(cell.X); writer.Write(cell.Y); }
        }

        internal bool IsHeld(string actor) => pending.Any(contact => contact.Actor == actor);

        internal void Bind()
        {
            if (bound) throw new InvalidOperationException("fine.trap.contacts_already_owned");
            bound = true;
        }

        internal void Reach(string actor, string visit, FineCell pose, ISet<FineCell> swept,
            ISet<FineCell> endpoint, long now, int health, Action<FineTrapOutcome> settled)
        {
            var found = new Dictionary<FineTrapTrigger, List<FineCell>>();
            foreach (var cell in swept)
            {
                if (!byCell.TryGetValue(cell, out var definitions)) continue;
                foreach (var trigger in definitions)
                {
                    if (ignored.Contains(trigger.AssignmentId)) continue;
                    if (!found.TryGetValue(trigger, out var cells)) found.Add(trigger, cells = new List<FineCell>());
                    cells.Add(cell);
                }
            }
            foreach (var pair in found.OrderBy(item => item.Key.Sequence).ThenBy(item => item.Key.AssignmentId, StringComparer.Ordinal))
            {
                var contact = new FineReachedTrap(pair.Key, actor, visit, pose, pair.Value.OrderBy(cell => cell).ToArray(),
                    pair.Value.Any(endpoint.Contains), now, checked(now + interval));
                if (canAuthorize != null ? spent.Contains(pair.Key.AssignmentId) :
                    visitActivations.Contains((visit, pair.Key.AssignmentId)))
                    settled(new FineTrapOutcome(contact, FineTrapResolution.AlreadyActivated, 0, health, health, 0, now));
                else if (!pending.Add(contact))
                    throw new InvalidOperationException("fine.trap.duplicate_reached_contact");
            }
        }

        internal FineReachedTrap PeekNext() => pending.Min;

        private static int CompareContacts(FineReachedTrap left, FineReachedTrap right)
        {
            int due = left.Due.CompareTo(right.Due);
            if (due != 0) return due;
            int reach = left.ReachedAt.CompareTo(right.ReachedAt);
            if (reach != 0) return reach;
            int placement = left.Trigger.Sequence.CompareTo(right.Trigger.Sequence);
            if (placement != 0) return placement;
            int assignment = StringComparer.Ordinal.Compare(left.Trigger.AssignmentId, right.Trigger.AssignmentId);
            if (assignment != 0) return assignment;
            int actor = StringComparer.Ordinal.Compare(left.Actor, right.Actor);
            return actor != 0 ? actor : StringComparer.Ordinal.Compare(left.Visit, right.Visit);
        }

        internal FineTrapOutcome ResolveNext(long now, FineReachedTrap expected, Func<string, int> health,
            Func<double> expertise, Action<string, int> damage, TrapAuthorization? canonical = null)
        {
            if (canonical.HasValue == (canAuthorize != null))
                throw new InvalidOperationException("fine.trap.authority_mismatch");
            var contact = PeekNext();
            if (contact == null || contact.Due != now || !ReferenceEquals(contact, expected))
                throw new InvalidOperationException("fine.trap.invalid_due_contact");

            var trigger = contact.Trigger;
            var reason = FineTrapResolution.Activated;
            int before = health(contact.Actor);
            int nominal = 0;
            if (before == 0) reason = FineTrapResolution.RecipientDefeated;
            else if (canonical.HasValue ? visitActivations.Contains((contact.Visit, trigger.AssignmentId)) :
                spent.Contains(trigger.AssignmentId))
                reason = FineTrapResolution.AlreadyActivated;
            else if (canonical.HasValue ? canonical != TrapAuthorization.Activated : !canAuthorize(contact))
                reason = FineTrapResolution.ApparatusUnavailable;
            else
            {
                int raw = RunEncounterResolver.Interpolate(trigger.MinimumDamage, trigger.MaximumDamage, trigger.Severity);
                nominal = RunEncounterResolver.MitigateTrapDamage(raw, mitigation, expertise());
                damage(contact.Actor, nominal);
                if (canonical.HasValue) visitActivations.Add((contact.Visit, trigger.AssignmentId));
                else spent.Add(trigger.AssignmentId);
            }
            pending.Remove(contact);
            return new FineTrapOutcome(contact, reason, nominal, before, health(contact.Actor),
                reason == FineTrapResolution.Activated ? trigger.HeatPressure : 0, now);
        }
    }
}
