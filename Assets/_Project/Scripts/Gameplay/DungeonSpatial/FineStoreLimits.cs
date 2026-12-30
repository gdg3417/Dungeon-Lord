using System;
using System.Text;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Root format revision 3, section 6 (owner decision 2, 2026-12-18): byte limits per record kind,
    // count limits per collection, the aggregate closure bound and the store file-count bound of the
    // native record store (fine.store.v1), and the shared limit of every runtime codec list (deviation D-3).
    // Values are tuning data; this type only validates them. They are sized for every state the game accepts,
    // stored items included (owner decision 2026-12-21): FineRootLimitDerivationTests re-derives them.
    public sealed class FineStoreLimits
    {
        internal FineStoreLimits(int[] values)
        {
            TemplateBytes = values[0]; PrimaryBytes = values[1]; PrimaryFloorBytes = values[2];
            PrimaryHistoryBytes = values[3]; RuntimeBytes = values[4]; RuntimeFloorBytes = values[5];
            HistoryBytes = values[6]; FloorPageBytes = values[7]; ExpeditionBytes = values[8];
            ApparatusBytes = values[9]; ContinuityBytes = values[10]; ManifestBytes = values[11];
            HistoryReferences = values[12]; ExpeditionReferences = values[13]; FloorPageReferences = values[14];
            FloorPageEntries = values[15]; ClosureBytes = values[16]; StoreFiles = values[17];
            ListEntries = values[18]; DocumentNodes = values[19]; DocumentRecords = values[20]; DocumentBytes = values[21];
        }

        public int TemplateBytes { get; }
        public int PrimaryBytes { get; }
        public int PrimaryFloorBytes { get; }
        public int PrimaryHistoryBytes { get; }
        public int RuntimeBytes { get; }
        public int RuntimeFloorBytes { get; }
        public int HistoryBytes { get; }
        public int FloorPageBytes { get; }
        public int ExpeditionBytes { get; }
        public int ApparatusBytes { get; }
        public int ContinuityBytes { get; }
        public int ManifestBytes { get; }
        public int HistoryReferences { get; }
        public int ExpeditionReferences { get; }
        public int FloorPageReferences { get; }
        public int FloorPageEntries { get; }
        public int ClosureBytes { get; }
        public int StoreFiles { get; }
        public int ListEntries { get; }
        // The save document itself: how many bytes, values and list entries a reader accepts. A native document holds eleven
        // visit results of a dungeon that the player built, so it needs more than the saves of the current game.
        public int DocumentBytes { get; }
        public int DocumentNodes { get; }
        public int DocumentRecords { get; }

        internal int LargestRecordBytes => Math.Max(Math.Max(Math.Max(TemplateBytes, PrimaryBytes),
            Math.Max(PrimaryFloorBytes, PrimaryHistoryBytes)), Math.Max(Math.Max(Math.Max(RuntimeBytes, RuntimeFloorBytes),
            Math.Max(HistoryBytes, FloorPageBytes)), Math.Max(Math.Max(ExpeditionBytes, ApparatusBytes), ContinuityBytes)));
    }

    public readonly struct FineStoreLimitsLoadResult
    {
        internal FineStoreLimitsLoadResult(FineStoreLimits limits, string reason) { Limits = limits; Reason = reason; }
        public FineStoreLimits Limits { get; }
        public string Reason { get; }
        public bool IsSuccess => Limits != null;
    }

    /// <summary>Strict loader for <c>fine_store_limits.json</c>; fails closed on any deviation.</summary>
    public static class FineStoreLimitsLoader
    {
        public const string ProductionPath = "Assets/_Project/Data/Production/Save/fine_store_limits.json";
        public const string MissingReason = "fine.store.limits.missing";
        public const string InvalidReason = "fine.store.limits.invalid";
        public const string VersionMismatchReason = "fine.store.limits.version_mismatch";
        // The page fan-out is a format constant of fine.store.v1 (revision 2, section 4.4); the file
        // states it so the limit is visible beside the others, and any other value is refused.
        internal const int FloorPageFanOut = 64;
        private const string Schema = "fine_store_limits";
        private const int SchemaVersion = 1;

        private static readonly string[] Fields =
        {
            "Schema", "SchemaVersion", "MaximumTemplateBytes", "MaximumPrimaryBytes", "MaximumPrimaryFloorBytes",
            "MaximumPrimaryHistoryBytes", "MaximumRuntimeBytes", "MaximumRuntimeFloorBytes", "MaximumHistoryBytes",
            "MaximumFloorPageBytes", "MaximumExpeditionBytes", "MaximumApparatusBytes", "MaximumContinuityBytes",
            "MaximumManifestBytes", "MaximumHistoryReferences", "MaximumExpeditionReferences",
            "MaximumFloorPageReferences", "MaximumFloorPageEntries", "MaximumClosureBytes", "MaximumStoreFiles",
            "MaximumListEntries", "MaximumDocumentNodes", "MaximumDocumentRecords", "MaximumDocumentBytes"
        };

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public static FineStoreLimitsLoadResult Load(TextAsset asset) =>
            asset == null ? Failure(MissingReason) : Load(asset.bytes);

        public static FineStoreLimitsLoadResult Load(string json)
        {
            if (string.IsNullOrEmpty(json)) return Failure(MissingReason);
            try { return Load(StrictUtf8.GetBytes(json)); }
            catch (EncoderFallbackException) { return Failure(InvalidReason); }
        }

        public static FineStoreLimitsLoadResult Load(byte[] framedBytes)
        {
            if (framedBytes == null || framedBytes.Length == 0) return Failure(MissingReason);
            // Exactly one terminal LF; BOM, CR and extra terminal LFs fail closed (same framing as GD66 limits).
            if (framedBytes.Length < 2 || framedBytes[framedBytes.Length - 1] != (byte)'\n' ||
                framedBytes[framedBytes.Length - 2] == (byte)'\n' || Array.IndexOf(framedBytes, (byte)'\r') >= 0 ||
                framedBytes.Length >= 3 && framedBytes[0] == 0xef && framedBytes[1] == 0xbb && framedBytes[2] == 0xbf)
                return Failure(InvalidReason);
            var bytes = new byte[framedBytes.Length - 1];
            Buffer.BlockCopy(framedBytes, 0, bytes, 0, bytes.Length);
            // Bootstrap parsing limits bound only this small technical document.
            var parseLimits = new SpatialSerializedInputLimits(8192, 128, 32, 2048, 8);
            var issues = new SpatialIssueCollector(parseLimits.MaximumDiagnostics);
            if (!ContractJson.TryParse(bytes, parseLimits, issues, out ContractJsonNode root) ||
                !ContractJson.ValidateShape(root, Fields, issues))
                return Failure(InvalidReason);
            if (!ContractJson.String(root.Fields[0].Value, out string schema) || schema != Schema)
                return Failure(InvalidReason);
            if (!ContractJson.Int(root.Fields[1].Value, out int version)) return Failure(InvalidReason);
            if (version != SchemaVersion) return Failure(VersionMismatchReason);
            var values = new int[Fields.Length - 2];
            for (int index = 0; index < values.Length; index++)
                if (!ContractJson.Int(root.Fields[index + 2].Value, out values[index]) || values[index] <= 0)
                    return Failure(InvalidReason);
            var limits = new FineStoreLimits(values);
            if (limits.FloorPageEntries != FloorPageFanOut || limits.LargestRecordBytes > limits.ClosureBytes ||
                limits.ManifestBytes > limits.ClosureBytes)
                return Failure(InvalidReason);
            return new FineStoreLimitsLoadResult(limits, null);
        }

        private static FineStoreLimitsLoadResult Failure(string reason) => new FineStoreLimitsLoadResult(null, reason);
    }
}
