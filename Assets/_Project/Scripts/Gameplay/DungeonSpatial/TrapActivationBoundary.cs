using System;
using System.Linq;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // A private canonical boundary proof. The exact predecessor and the
    // checkpoint carrying the newly resolved decision travel together.
    internal sealed class TrapActivationBoundary
    {
        internal const string Invalid = "trap.apparatus.activation_unproven";
        private readonly string priorIdentity, nextIdentity;
        private readonly int sequence;
        private readonly long nextOrdinal;
        internal TrapApparatusState After { get; }

        private TrapActivationBoundary(byte[] before, LivingDungeonParty next, TrapApparatusState after)
        {
            priorIdentity = SpatialContractSha256.Compute(before);
            sequence = next.Sequence;
            nextIdentity = next.CheckpointIdentity;
            nextOrdinal = next.NextOrdinal;
            After = after;
        }

        internal static TrapActivationBoundary Prove(DetachedCanonicalSaveSession session,
            DetachedCanonicalSaveSession.ForegroundPredecessor predecessor, DetachedCompleteSaveValidationResult before,
            LivingDungeonParty next, RunExecution advanced, CapturedTrap captured, LivingDungeonProfile profile,
            MonsterProgressionRules progression = null)
        {
            var exactBefore = session.GetCurrentBytes();
            if (predecessor?.Matches(session) != true || !exactBefore.AsSpan().SequenceEqual(before.GetBytes()))
                throw new InvalidOperationException(Invalid);
            // Pinning the successor mutates the scheduler working graph. Only the
            // detached predecessor capability retains a copy of the exact old party.
            var old = predecessor.CopyParty(next.Sequence);
            if (old == null || old.StartIdentity != next.StartIdentity || next.NextOrdinal != checked(old.NextOrdinal + 1) ||
                next.NextOrdinal != advanced.NextOrdinal || advanced.StartIdentity != next.StartIdentity ||
                !advanced.ExportCheckpoint(profile.Checkpoints).GetBytes().SequenceEqual(next.Checkpoint))
                throw new InvalidOperationException(Invalid);
            var replay = LivingDungeonContracts.Restore(old, profile, progression: progression);
            try
            {
                long due = replay.NextDueTime() ?? throw new InvalidOperationException(Invalid);
                if (replay.AnnouncedTrap?.Identity != captured.Identity)
                    throw new InvalidOperationException(Invalid);
                var decided = before.TrapApparatus.Authorize(captured, before.State, before.CorridorContent);
                replay.AdvanceCanonicalTrapBoundary(due, _ => decided);
                if (!replay.ExportCheckpoint(profile.Checkpoints).GetBytes().SequenceEqual(next.Checkpoint))
                    throw new InvalidOperationException(Invalid);
                var applied = replay.TrapDecisions.Last();
                var after = applied.Authorized
                    ? before.TrapApparatus.SetReady(applied.AssignmentId, false) : before.TrapApparatus;
                return new TrapActivationBoundary(exactBefore, next, after);
            }
            finally { replay.Abandon(); }
        }

        internal bool Matches(byte[] before, LivingDungeonState successor)
        {
            var party = successor?.Parties.SingleOrDefault(p => p.Sequence == sequence);
            return party != null && party.NextOrdinal == nextOrdinal && party.CheckpointIdentity == nextIdentity &&
                SpatialContractSha256.Compute(before) == priorIdentity;
        }
    }
}
