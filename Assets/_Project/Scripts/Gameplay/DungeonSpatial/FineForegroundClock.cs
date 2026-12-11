using System;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Ordering identity belongs to the admitted foreground profile. These values
    // are in-memory only and are not the historical scheduler's wire format.
    internal enum FineForegroundPhase
    {
        Tick, Motion, Trap, Action, Terminal, Maintenance, Occupation, Child
    }

    internal sealed class FineForegroundClock
    {
        internal readonly struct Cut : IComparable<Cut>
        {
            internal readonly FineOuterTime At;
            internal readonly FineForegroundPhase Phase;
            internal readonly long Ordinal;
            internal readonly int Generation;

            internal Cut(FineOuterTime at, FineForegroundPhase phase, long ordinal, int generation = 0)
            {
                if (!at.IsInitialized || phase < FineForegroundPhase.Tick || phase > FineForegroundPhase.Child ||
                    ordinal < 0 || generation < 0)
                    throw new ArgumentException("fine.clock.invalid_event");
                At = at;
                Phase = phase;
                Ordinal = ordinal;
                Generation = generation;
            }

            public int CompareTo(Cut other)
            {
                int time = At.CompareTo(other.At);
                if (time != 0) return time;
                int generation = Generation.CompareTo(other.Generation);
                if (generation != 0) return generation;
                int phase = Phase.CompareTo(other.Phase);
                return phase == 0 ? Ordinal.CompareTo(other.Ordinal) : phase;
            }
        }

        internal FineOuterTime AcceptedThrough { get; private set; }
        internal FineOuterTime ProcessedThrough { get; private set; }
        internal long? ClosedThrough => ProcessedThrough.IsInitialized ? ProcessedThrough.Milliseconds : (long?)null;
        internal FineOuterTime InProgress { get; private set; }
        internal Cut? LastApplied { get; private set; }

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
        }

        internal void RecordApplied(Cut applied)
        {
            if (!applied.At.Equals(InProgress))
                throw new InvalidOperationException("fine.clock.invalid_cut");
            Select(applied, null);
            LastApplied = applied;
        }

        // Call only with a freshly selected frontier derived from the private
        // graph. A computational pause is not an empty frontier.
        internal bool TryClose(Cut? next, bool computationOwed)
        {
            if (!AcceptedThrough.IsInitialized || computationOwed) return false;
            next = Select(next, null);
            if (InProgress.IsInitialized)
            {
                if (next.HasValue && next.Value.At.Equals(InProgress)) return false;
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
