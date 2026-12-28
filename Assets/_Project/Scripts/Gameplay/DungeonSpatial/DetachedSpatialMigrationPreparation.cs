using System;
using System.Linq;
using System.Text;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    public static class LegacyGameplayConfigurationContract
    {
        public static byte[] SerializeCanonical(RunSimulationConfig value)
        {
            if (value == null) return null;
            return Encoding.UTF8.GetBytes(JsonUtility.ToJson(value, true) + "\n");
        }

        public static RunSimulationConfig Parse(byte[] bytes)
        {
            if (bytes == null) return null;
            string text = new UTF8Encoding(false, true).GetString(bytes);
            RunSimulationConfig value = JsonUtility.FromJson<RunSimulationConfig>(text);
            byte[] again = SerializeCanonical(value);
            if (!bytes.SequenceEqual(again)) throw new FormatException();
            return value;
        }

        public static string ComputeSha256(RunSimulationConfig value) =>
            SpatialContractSha256.Compute(SerializeCanonical(value));
    }

    // The old save upgrade is gone. Placement and its messages still use these reasons.
    public static class DetachedSpatialMigrationPreparer
    {
        public const string DuplicateAssignmentReason = "gd66.content.duplicate_assignment";
        public const string InvalidOptionReason = "gd66.content.invalid_option";
        public const string CapacityReason = "gd66.content.room_capacity_exceeded";
    }
}
