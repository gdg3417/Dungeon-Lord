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

        /// <summary>What an absence changed, for the player's report.</summary>
        internal sealed class Absence
        {
            internal double ManaEarned { get; set; }
            internal double ManaAfter { get; set; }
            internal double ManaCapacity { get; set; }
            internal bool CapacityReached { get; set; }
            internal double HealingSpent { get; set; }
            internal double RepairSpent { get; set; }
            internal bool ResearchFinished { get; set; }
        }

        // Nobody played for this long. The dungeon's own time stands still, so no visitor comes and nothing moves. Mana and
        // research are credited by the rules of the current game, and then empty floors heal and repair once.
        internal Absence SettleAbsence(long elapsed100ns)
        {
            RequireIdle();
            if (owner != null || elapsed100ns < 0 || !ProcessedThrough.Equals(AcceptedThrough)) throw new InvalidOperationException(Invalid);
            var next = confirmed.Fork();
            var runtime = next.Runtime;
            var grant = new Economy.CanonicalOfflinePassiveManaService(inputs.Passive, passive)
                .ResolveRecoveryDuration(runtime, inputs.Configuration, elapsed100ns, false);
            // A purse that is over its limit earns nothing, and that is no reason to refuse the dungeon.
            if (!grant.CalculationAccepted && !(grant.WalletBefore > grant.Capacity)) throw new InvalidOperationException("fine.foreground.absence_refused");
            var research = new[] { runtime.researchProgress, runtime.researchBlueprint?.Progress };
            bool[] pending = research.Select(item => item?.CompletionPending == true).ToArray();
            foreach (var progress in research)
            {
                string reason = DetachedCanonicalWriteAuthority.SettleResearchAbsence(progress, inputs, ClosedThrough.Value, tickWidth, elapsed100ns);
                if (reason != null) throw new InvalidOperationException(reason);
            }
            runtime.structureRuntime.ManaReserve = grant.WalletAfter;
            // Without a floor nothing is healed or repaired, and a floorless root holds one funding step for each tick at most.
            if (grant.WalletAfter != grant.WalletBefore && runtime.spatialFloors.Length != 0) next.FundingRevision = checked(next.FundingRevision + 1);
            double repaired = next.RestorationSpent;
            Restore(next, next.Clock.ProcessedThrough);
            confirmed = next;
            repaired = next.RestorationSpent - repaired;
            double after = runtime.structureRuntime.ManaReserve;
            return new Absence {
                ManaEarned = grant.ActualAwardedMana, ManaAfter = after, ManaCapacity = grant.Capacity, CapacityReached = grant.CapacityLimited,
                RepairSpent = repaired, HealingSpent = Math.Max(0, grant.WalletAfter - after - repaired),
                ResearchFinished = research.Where((item, index) => item?.CompletionPending == true && !pending[index]).Any() };
        }

        // What the main thread may show: finished pictures that nothing changes afterwards.
        internal IReadOnlyDictionary<string, FloorObservation> ObserveOccupiedFloors()
        {
            RequireIdle();
            var floors = new Dictionary<string, FloorObservation>(StringComparer.Ordinal);
            foreach (var party in confirmed.Expeditions.Values.Where(p => !p.RetiredAt.IsInitialized))
            {
                string floor = party.Floor.Floor;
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
                openFloors.Length != 0 && opportunityPredecessor != other.opportunityPredecessor || nativeScheduleSeeded != other.nativeScheduleSeeded ||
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
