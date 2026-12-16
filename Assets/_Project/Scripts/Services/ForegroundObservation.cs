using System;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;

namespace DungeonBuilder.M0
{
    public enum ForegroundObservationContext { EligibleForeground, Suspended }

    // A captured full horizon, not a completed candidate or another elapsed ledger.
    // No API can subdivide/relabel this cut or interpolate another wall endpoint.
    public sealed class ForegroundObservation
    {
        public string PredecessorSha256 { get; }
        public long CapturedThrough { get; }
        public long AcceptedThrough { get; }
        public long ClosedThrough { get; }
        public UnixTimePoint WallEndpoint { get; }
        public ForegroundObservationContext Context { get; }
        private readonly TimeService owner;
        private readonly long contextRevision;
        private readonly bool nativeFine;
        private ForegroundObservation(byte[] predecessor, long captured, long accepted, long closed,
            UnixTimePoint wall, ForegroundObservationContext context, TimeService owner = null, bool nativeFine = false)
        {
            if (predecessor == null || captured < 0 || accepted < -1 || closed < -1 || closed > accepted ||
                captured < accepted || wall == null || wall.Seconds <= 0 || !Enum.IsDefined(typeof(ForegroundObservationContext), context))
                throw new ArgumentException("living.foreground.observation_invalid");
            PredecessorSha256 = SpatialContractSha256.Compute(predecessor);
            CapturedThrough = captured; AcceptedThrough = accepted; ClosedThrough = closed;
            WallEndpoint = wall; Context = context;
            this.owner = owner; contextRevision = owner?.ForegroundContextRevision ?? 0;
            this.nativeFine = nativeFine;
        }
        internal static ForegroundObservation Capture(TimeService time, DetachedCanonicalSaveSession predecessor)
        {
            if (predecessor == null) throw new ArgumentException("living.foreground.observation_invalid");
            var sample = time.ReadForegroundObservation();
            var fine = time.FineClockFor(predecessor);
            var cut = new ForegroundObservation(predecessor.GetCurrentBytes(), sample.Through,
                fine?.AcceptedThrough ?? sample.Accepted, fine?.ClosedThrough ?? sample.Closed,
                sample.Wall, sample.Context, time, fine != null);
            time.CommitForegroundObservation(sample.Sample, sample.Through, sample.Wall);
            return cut;
        }
#if UNITY_EDITOR
        internal static ForegroundObservation ForDeterministicServiceTest(byte[] predecessor, long through, long accepted, long closed,
            UnixTimePoint wall, ForegroundObservationContext context) => new ForegroundObservation(predecessor, through, accepted, closed, wall, context);
#endif
        internal bool Matches(DetachedCanonicalSaveSession session, SaveData current) =>
            !nativeFine && session != null && SpatialContractSha256.Compute(session.GetCurrentBytes()) == PredecessorSha256 &&
            AcceptedThrough == (current?.livingDungeon?.Scheduler?.AcceptedThrough ?? -1) &&
            ClosedThrough == (current?.livingDungeon?.Scheduler?.ClosedThrough ?? -1);
        internal bool Authorizes(DetachedCanonicalSaveSession session, SaveData current, long requestedThrough) =>
            requestedThrough == CapturedThrough && Matches(session, current);
        internal bool IsCurrentFor(TimeService time) => owner == null || IsIssuedBy(time);
        internal bool IsIssuedBy(TimeService time) =>
            owner != null && ReferenceEquals(owner, time) && contextRevision == time.ForegroundContextRevision;

        internal bool MatchesFine(DetachedCanonicalSaveSession session, FineForegroundReference clock) =>
            nativeFine && session != null && clock != null &&
            owner.FineClockFor(session) != null &&
            SpatialContractSha256.Compute(session.GetCurrentBytes()) == PredecessorSha256 &&
            AcceptedThrough == clock.AcceptedThrough && ClosedThrough == clock.ClosedThrough;
    }
}
