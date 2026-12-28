using System;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public static class SpatialMigrationTransactionIdentity
    {
        public const string TransactionIdPrefix = "gd66-";

        public static bool IsCanonicalTransactionId(string value) => value != null && value.Length == 69 &&
            value.StartsWith(TransactionIdPrefix, StringComparison.Ordinal) &&
            SpatialContractSha256.IsCanonical(value.Substring(TransactionIdPrefix.Length));
    }
}
