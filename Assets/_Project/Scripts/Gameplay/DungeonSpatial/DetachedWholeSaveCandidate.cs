using System;
using System.Collections.Generic;
using System.Text;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public readonly struct DetachedWholeSaveLimits
    {
        public DetachedWholeSaveLimits(int maximumCandidateBytes, int maximumCopiedValueBytes,
            int maximumUnknownMembers, int maximumUnknownMemberBytes)
        { MaximumCandidateBytes = maximumCandidateBytes; MaximumCopiedValueBytes = maximumCopiedValueBytes;
          MaximumUnknownMembers = maximumUnknownMembers; MaximumUnknownMemberBytes = maximumUnknownMemberBytes; }
        public int MaximumCandidateBytes { get; }
        public int MaximumCopiedValueBytes { get; }
        public int MaximumUnknownMembers { get; }
        public int MaximumUnknownMemberBytes { get; }
        public bool IsValid => MaximumCandidateBytes > 0 && MaximumCopiedValueBytes >= 0 &&
            MaximumUnknownMembers >= 0 && MaximumUnknownMemberBytes >= 0;
    }

    public static class DetachedWholeSaveCandidateSerializer
    {
        public const int TargetSchemaVersion = CanonicalSaveSchemaVersions.FrozenLegacyCanonicalMigrationTarget;
        public const string UnknownMemberUnpreservableReason = "gd66.payload.unknown_member_unpreservable";
        public const string WorkloadExceededReason = "gd66.payload.workload_exceeded";
        public const string CandidateInvalidReason = "gd66.transaction.candidate_invalid";
    }
}
