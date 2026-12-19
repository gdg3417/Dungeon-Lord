using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Root format revision 3, step 2: the per-field bounds of the generated runtime codec. Both come from
    // the save's own raw payload limits, which every persisted runtime has already passed: no saved array
    // holds more elements, and no saved string more UTF-8 bytes, than the raw classifier admits.
    internal readonly struct FineCodecBounds
    {
        internal FineCodecBounds(int arrayElements, int stringBytes)
        {
            if (arrayElements <= 0 || stringBytes <= 0) throw new ArgumentOutOfRangeException(nameof(arrayElements));
            ArrayElements = arrayElements; StringBytes = stringBytes;
        }

        internal int ArrayElements { get; }
        internal int StringBytes { get; }

        internal static FineCodecBounds From(SaveSpatialMigrationLimitsProfile profile) =>
            new FineCodecBounds(profile.Raw.MaximumArrayElements, profile.Raw.MaximumStringBytes);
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

        // Rule 2: corridor content is canonical at capture; decode never normalizes.
        private static void CheckCanonicalCorridor(CorridorContentAuthority value)
        {
            if (!PhaseFiveSaveContracts.CanonicalCorridor(value)) throw new FineCodecException(FineCodec.NoncanonicalReason);
        }
    }
}
