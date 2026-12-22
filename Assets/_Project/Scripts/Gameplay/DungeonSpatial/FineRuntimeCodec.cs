using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Root format revision 3, step 2: the per-field bounds of the generated runtime codec. Every list shares the
    // native list limit (fine_store_limits.json, deviation D-3), which must admit every state the native write path
    // accepts. The schema-23 raw array limit is separate and does not apply here. Strings keep the save's raw limit.
    internal readonly struct FineCodecBounds
    {
        internal FineCodecBounds(int arrayElements, int stringBytes)
        {
            if (arrayElements <= 0 || stringBytes <= 0) throw new ArgumentOutOfRangeException(nameof(arrayElements));
            ArrayElements = arrayElements; StringBytes = stringBytes;
        }

        internal int ArrayElements { get; }
        internal int StringBytes { get; }

        internal static FineCodecBounds From(FineStoreLimits store, SaveSpatialMigrationLimitsProfile profile) =>
            new FineCodecBounds(store.ListEntries, profile.Raw.MaximumStringBytes);

        // For encodings that never leave the process (forks, admission captures, identities, comparisons).
        // Everything stored is written under the injected bounds above.
        internal static readonly FineCodecBounds InProcess = new FineCodecBounds(int.MaxValue, int.MaxValue);
    }

    // One capture walk: exact runtime types, no shared references except the schema's declared aliases.
    internal sealed class FineCodecCapture
    {
        private sealed class Identity : IEqualityComparer<object>
        {
            internal static readonly Identity Instance = new Identity();
            public new bool Equals(object x, object y) => ReferenceEquals(x, y);
            public int GetHashCode(object value) => RuntimeHelpers.GetHashCode(value);
        }

        private readonly HashSet<object> seen = new HashSet<object>(Identity.Instance);

        // Capture refuses what the reader would refuse under the same bounds.
        internal FineCodecCapture(FineCodecBounds bounds) { ArrayElements = bounds.ArrayElements; StringBytes = bounds.StringBytes; }

        internal int ArrayElements { get; }
        internal int StringBytes { get; }

        // Writes the presence byte; true when the value follows.
        internal bool Enter(FineCodecWriter writer, object value, Type declared)
        {
            if (value == null) { writer.Presence(false); return false; }
            if (value.GetType() != declared) throw new FineCodecException(FineCodec.TypeMismatchReason);
            // Owner-approved deviation from revision 2 section 4.1 rule 1 (2026-12-19): a zero-length T[] may be
            // shared, because it cannot change and decode restores every zero-length array as Array.Empty<T>().
            // Any other shared reference is refused, including an empty List<T> or other mutable collection.
            if (!(value is Array array && array.Length == 0) && !seen.Add(value))
                throw new FineCodecException(FineCodec.SharedReferenceReason);
            writer.Presence(true);
            return true;
        }

        // Decode's array constructor: every zero-length array is the shared Array.Empty<T>() (see Enter).
        internal static T[] NewArray<T>(int length) => length == 0 ? Array.Empty<T>() : new T[length];

        // Conditional alias of the last element of an array of the same owner (owner-approved design addition,
        // 2026-12-19: RunHistoryState.LatestOutcome is the last RecentOutcomes entry after AppendOutcome). The flag
        // says whether the value is that same object; if so its body is omitted and decode reconnects it. Otherwise
        // the value is written in full and must not be shared with anything else in the capture.
        internal static bool WriteLastAlias<T>(FineCodecWriter writer, T value, T[] items) where T : class
        {
            bool same = value != null && items != null && items.Length > 0 && ReferenceEquals(value, items[items.Length - 1]);
            writer.Presence(same);
            return same;
        }

        internal static T ReadLastAlias<T>(T[] items) where T : class =>
            items != null && items.Length > 0 && items[items.Length - 1] != null
                ? items[items.Length - 1] : throw new FineCodecException(FineCodec.InvalidReason);

        internal static void Alias(object alias, object target)
        {
            if (!ReferenceEquals(alias, target)) throw new FineCodecException(FineCodec.SharedReferenceReason);
        }

        internal static void Absent(object value)
        {
            if (value != null) throw new FineCodecException(FineCodec.InvalidReason);
        }
    }

    // The generated half (FineRuntimeCodec.Generated.cs) is written by the Editor generator from the
    // runtime type graph and the schema's declarations; this half holds the entry points and the checks
    // the schema names.
    internal static partial class FineRuntimeCodec
    {
        internal static void Write(FineCodecWriter writer, FineCodecBounds bounds, SaveData runtime)
        {
            if (runtime == null) throw new FineCodecException(FineCodec.InvalidReason);
            W_SaveData(writer, new FineCodecCapture(bounds), runtime);
        }

        internal static SaveData Read(FineCodecReader reader, FineCodecBounds bounds) =>
            R_SaveData(reader, bounds) ?? throw new FineCodecException(FineCodec.InvalidReason);

        internal static void WriteOutcome(FineCodecWriter writer, FineCodecBounds bounds, RunOutcomeRecord outcome)
        {
            if (outcome == null) throw new FineCodecException(FineCodec.InvalidReason);
            W_RunOutcomeRecord(writer, new FineCodecCapture(bounds), outcome);
        }

        internal static RunOutcomeRecord ReadOutcome(FineCodecReader reader, FineCodecBounds bounds) =>
            R_RunOutcomeRecord(reader, bounds) ?? throw new FineCodecException(FineCodec.InvalidReason);

        // An expedition's collected rewards, in collection order: one capture, so no object is shared between them.
        internal static byte[] Rewards(IReadOnlyList<RunLootSummary> rewards, FineCodecBounds bounds)
        {
            var writer = new FineCodecWriter();
            var capture = new FineCodecCapture(bounds);
            writer.Count(rewards.Count, bounds.ArrayElements);
            foreach (var reward in rewards)
                W_RunLootSummary(writer, capture, reward ?? throw new FineCodecException(FineCodec.InvalidReason));
            return writer.Payload();
        }

        internal static List<RunLootSummary> ReadRewards(byte[] payload, FineCodecBounds bounds)
        {
            using var reader = new FineCodecReader(payload);
            int count = reader.Count(bounds.ArrayElements);
            var rewards = new List<RunLootSummary>(count);
            for (int i = 0; i < count; i++)
                rewards.Add(R_RunLootSummary(reader, bounds) ?? throw new FineCodecException(FineCodec.InvalidReason));
            reader.End();
            if (!Rewards(rewards, bounds).AsSpan().SequenceEqual(payload)) throw new FineCodecException(FineCodec.NoncanonicalReason);
            return rewards;
        }

        // Rule 2: corridor content is canonical at capture; decode never normalizes.
        private static void CheckCanonicalCorridor(CorridorContentAuthority value)
        {
            if (!PhaseFiveSaveContracts.CanonicalCorridor(value)) throw new FineCodecException(FineCodec.NoncanonicalReason);
        }
    }
}
