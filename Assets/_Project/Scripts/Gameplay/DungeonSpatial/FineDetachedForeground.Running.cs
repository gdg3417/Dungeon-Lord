using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // The running dungeon of a timed save (design 2026-12-22, 3.1). It runs each event once. Every event time works
    // on a copy that is adopted when the time is complete, so a failing event leaves the last good state in place.
    internal sealed partial class FineDetachedForeground
    {
        internal long NativeTickWidth => tickWidth;
        internal int ActiveFloorCount => confirmed.Runtime.spatialFloors.Count(floor => floor.ActivationState == FloorActivationState.Active);
        internal bool CanSeedNativeSchedule() => !nativeScheduleSeeded && NativeOpportunityInterval(confirmed.Runtime, validationContext) > 0;

        // Accept time up to `through` and run everything that happens until then. Returns the number of events.
        internal int RunTo(long through)
        {
            RequireIdle();
            if (owner != null) throw new InvalidOperationException(Invalid);
            int events = Drain();
            if (through <= confirmed.Clock.AcceptedThrough.Milliseconds) return events;
            var next = confirmed.WithClock(confirmed.Clock.Fork());
            next.Clock.Accept(through);
            confirmed = next;
            return events + Drain();
        }

        private int Drain()
        {
            int events = 0;
            while (!confirmed.Clock.ProcessedThrough.Equals(confirmed.Clock.AcceptedThrough))
            {
                var next = Frontier(confirmed);
                if (!next.HasValue)
                {
                    var closed = confirmed.WithClock(confirmed.Clock.Fork());
                    if (!closed.Clock.TryClose(null, false)) throw new InvalidOperationException("fine.foreground.incomplete_boundary");
                    confirmed = closed;
                    return events;
                }
                try
                {
                    var working = confirmed.Fork();
                    working.Clock.Begin(next.Value);
                    int applied = 0;
                    while (!working.Clock.TryClose(next, false))
                    {
                        if (applied >= maximumEvents) throw new InvalidOperationException("fine.foreground.work_exhausted");
                        if (Apply(working, next.Value)) applied++;
                        next = Frontier(working);
                    }
                    confirmed = working;
                    events += applied;
                }
                catch
                {
                    // The last good state accepts only the time it has processed, so that it can be saved and retried.
                    var processed = confirmed.Clock.ProcessedThrough;
                    long whole = processed.SubMillisecond == 0 ? processed.Milliseconds : checked(processed.Milliseconds + 1);
                    confirmed = confirmed.WithClock(FineForegroundClock.RestoreConfirmed(whole, processed));
                    throw;
                }
            }
            return events;
        }

        // What the main thread may show: finished pictures that nothing changes afterwards.
        internal IReadOnlyDictionary<string, FloorObservation> ObserveOccupiedFloors()
        {
            RequireIdle();
            var floors = new Dictionary<string, FloorObservation>(StringComparer.Ordinal);
            foreach (var party in confirmed.Expeditions.Values.Where(p => !p.RetiredAt.IsInitialized))
            {
                string floor = visits[party.FloorOrdinal].Floor;
                floors.Add(floor, FloorObservation.FromConfirmed(this, floor));
            }
            return floors;
        }

        internal int NativeTerminalCount => confirmed.TerminalCount;

        // The comparison of a timed save (design, section 5): every owner outside the runtime, and the runtime field
        // by field. Comparing the runtime again as text and as encoded bytes finds nothing more; a test keeps both.
        internal bool SameSavedState(FineDetachedForeground other)
        {
            if (other == null || current != null || other.current != null || sequence != other.sequence ||
                visits.Length != 0 && opportunityPredecessor != other.opportunityPredecessor || nativeScheduleSeeded != other.nativeScheduleSeeded ||
                scheduleProfile != other.scheduleProfile || admitImmediately != other.admitImmediately ||
                automaticMovement != other.automaticMovement || reversePartyEnumeration != other.reversePartyEnumeration ||
                !confirmed.Clock.IsConfirmedBoundary || !other.confirmed.Clock.IsConfirmedBoundary ||
                !MatchesOwners(confirmed, other.confirmed) || NativeExecutionIdentity(confirmed) != other.NativeExecutionIdentity(other.confirmed) ||
                !VisitIdentity().AsSpan().SequenceEqual(other.VisitIdentity()) ||
                FineExactRuntime.Difference(confirmed.Runtime, other.confirmed.Runtime) != null)
                return false;
            foreach (var pair in confirmed.Expeditions)
                if (!DerivedIdentity(pair.Value).AsSpan().SequenceEqual(other.DerivedIdentity(other.confirmed.Expeditions[pair.Key])))
                    return false;
            return true;
        }
    }
}
