using System;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Ordering identity belongs to the admitted foreground profile. These values
    // are in-memory only and are not the historical scheduler's wire format.
    internal enum FineForegroundPhase
    {
        Tick, Motion, Trap, Action, Collection, Decision, Terminal, Maintenance, Occupation, Admission, Child
    }

    internal sealed class FineForegroundClock
    {
        internal readonly struct Cut : IComparable<Cut>
        {
            internal readonly FineOuterTime At;
            internal readonly FineForegroundPhase Phase;
            internal readonly long Ordinal;
            internal readonly int Generation;
            internal readonly long EventIndex;

            internal Cut(FineOuterTime at, FineForegroundPhase phase, long ordinal, int generation = 0, long eventIndex = 0)
            {
                if (!at.IsInitialized || phase < FineForegroundPhase.Tick || phase > FineForegroundPhase.Child ||
                    ordinal < 0 || generation < 0 || eventIndex < 0)
                    throw new ArgumentException("fine.clock.invalid_event");
                At = at;
                Phase = phase;
                Ordinal = ordinal;
                Generation = generation;
                EventIndex = eventIndex;
            }

            public int CompareTo(Cut other)
            {
                int time = At.CompareTo(other.At);
                if (time != 0) return time;
                int generation = Generation.CompareTo(other.Generation);
                if (generation != 0) return generation;
                int phase = Phase.CompareTo(other.Phase);
                if (phase != 0) return phase;
                int ordinal = Ordinal.CompareTo(other.Ordinal);
                return ordinal == 0 ? EventIndex.CompareTo(other.EventIndex) : ordinal;
            }
        }

        internal FineOuterTime AcceptedThrough { get; private set; }
        internal FineOuterTime ProcessedThrough { get; private set; }
        internal long? ClosedThrough => ProcessedThrough.IsInitialized ? ProcessedThrough.Milliseconds : (long?)null;
        internal FineOuterTime InProgress { get; private set; }
        internal Cut? LastApplied { get; private set; }
        private Cut? openingEvent;

        internal FineForegroundClock Fork() => (FineForegroundClock)MemberwiseClone();
        internal bool IsConfirmedBoundary => !InProgress.IsInitialized && !LastApplied.HasValue && !openingEvent.HasValue;

        internal static FineForegroundClock RestoreConfirmed(long accepted, FineOuterTime processed)
        {
            var horizon = new FineOuterTime(accepted, 0);
            if (!processed.IsInitialized || processed.CompareTo(horizon) > 0)
                throw new ArgumentException("fine.clock.invalid_cut");
            return new FineForegroundClock { AcceptedThrough = horizon, ProcessedThrough = processed };
        }

        internal void Accept(long milliseconds)
        {
            var horizon = new FineOuterTime(milliseconds, 0);
            if (horizon.Equals(AcceptedThrough)) return;
            if (horizon.CompareTo(AcceptedThrough) < 0 ||
                InProgress.IsInitialized ||
                AcceptedThrough.IsInitialized && !ProcessedThrough.Equals(AcceptedThrough))
                throw new InvalidOperationException("fine.clock.owed_prefix");
            AcceptedThrough = horizon;
        }

        // The domain frontier supplies absolute deadlines, never elapsed grants
        // or purported effects. Selection is inclusive of the accepted horizon.
        internal Cut? Select(Cut? candidate, Cut? earlier)
        {
            if (!candidate.HasValue || !AcceptedThrough.IsInitialized ||
                candidate.Value.At.CompareTo(AcceptedThrough) > 0)
                return earlier;
            var value = candidate.Value;
            if (value.At.CompareTo(ProcessedThrough) <= 0 ||
                InProgress.IsInitialized && value.At.CompareTo(InProgress) < 0 ||
                LastApplied.HasValue && value.CompareTo(LastApplied.Value) <= 0)
                throw new InvalidOperationException("fine.clock.frontier_regressed");
            return !earlier.HasValue || value.CompareTo(earlier.Value) < 0 ? value : earlier;
        }

        internal Cut? SelectExpeditionMotion(FineOuterTime admission, long partySequence, FineMotion motion, Cut? earlier)
        {
            if (motion.NextTransitionAt is long movement)
                earlier = Select(new Cut(admission.AddMicroseconds(movement), FineForegroundPhase.Motion, partySequence), earlier);
            if (motion.NextTrapContact is FineReachedTrap contact)
                earlier = Select(new Cut(admission.AddMicroseconds(contact.Due), FineForegroundPhase.Trap,
                    partySequence, eventIndex: motion.TrapOutcomeCount), earlier);
            return earlier;
        }

        // Avoid computing an overflowing tick outside the accepted horizon.
        internal Cut? NextTick(long lastConsumedOrdinal, long millisecondsPerTick)
        {
            if (lastConsumedOrdinal < 0 || millisecondsPerTick <= 0)
                throw new ArgumentOutOfRangeException(nameof(millisecondsPerTick));
            if (!AcceptedThrough.IsInitialized ||
                lastConsumedOrdinal >= AcceptedThrough.Milliseconds / millisecondsPerTick)
                return null;
            long ordinal = checked(lastConsumedOrdinal + 1);
            return new Cut(new FineOuterTime(checked(ordinal * millisecondsPerTick), 0),
                FineForegroundPhase.Tick, ordinal);
        }

        internal void Begin(Cut next)
        {
            Select(next, null);
            if (InProgress.IsInitialized || !AcceptedThrough.IsInitialized ||
                next.At.CompareTo(AcceptedThrough) > 0)
                throw new InvalidOperationException("fine.clock.invalid_cut");
            InProgress = next.At;
            openingEvent = next;
        }

        internal void RecordApplied(Cut applied)
        {
            if (!applied.At.Equals(InProgress) ||
                openingEvent.HasValue && applied.CompareTo(openingEvent.Value) != 0)
                throw new InvalidOperationException("fine.clock.invalid_cut");
            Select(applied, null);
            LastApplied = applied;
            openingEvent = null;
        }

        // Call only with a freshly selected frontier derived from the private
        // graph. A computational pause is not an empty frontier.
        internal bool TryClose(Cut? next, bool computationOwed)
        {
            if (!AcceptedThrough.IsInitialized || computationOwed) return false;
            next = Select(next, null);
            if (InProgress.IsInitialized)
            {
                if (openingEvent.HasValue || (next.HasValue && next.Value.At.Equals(InProgress))) return false;
                ProcessedThrough = InProgress;
                InProgress = default;
                LastApplied = null;
                return true;
            }

            if (next.HasValue) return false;
            ProcessedThrough = AcceptedThrough;
            return true;
        }
    }
}
