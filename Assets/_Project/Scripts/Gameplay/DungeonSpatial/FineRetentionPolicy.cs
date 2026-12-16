using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Native retention (2026-12-16). The version-bound retention threshold: one authored manifest row,
    // covered by the manifest digest and therefore by the native recovery context. It only says when a
    // verified occupied root is due. It never suspends admission, requires a vacancy, or changes any
    // gameplay value, and a due root is still published only after independent verification.
    //
    // Row (Kind RetentionPolicy, Id retention.occupied.v1):
    //   Values[0] records  a root is due when the committed head carries this many recorded inputs
    //                      (transcript records since the last root).
    //   Values[1] bytes    or when the encoded foreground reference reaches this many bytes.
    // The record threshold may not exceed half of the production collection bound, so validation can take
    // as long as the segment took to accumulate and the inputs accepted meanwhile still fit. See the
    // retention measurement evidence for the value.
    internal sealed class FineRetentionPolicy
    {
        internal const string RowKind = "RetentionPolicy";
        internal const string RowId = "retention.occupied.v1";
        internal const string Invalid = "fine.retention.invalid_policy";
        internal const int MinimumRecords = 16;

        [Serializable] private sealed class Document { public Row[] Rows = null; }
        [Serializable] private sealed class Row { public string Id = null, Kind = null; public int[] Values = null; }

        internal int Records { get; }
        internal int ReferenceBytes { get; }

        private FineRetentionPolicy(int records, int referenceBytes)
        {
            Records = records;
            ReferenceBytes = referenceBytes;
        }

        // Strict read of exactly one policy row. A missing, duplicate, malformed or out-of-bound value is
        // a stable refusal; nothing is defaulted.
        internal static FineRetentionPolicy Read(byte[] manifest, SpatialSerializedInputLimits limits)
        {
            if (manifest == null || !limits.IsValid) throw new InvalidDataException(Invalid);
            Document document;
            try { document = JsonUtility.FromJson<Document>(new UTF8Encoding(false, true).GetString(manifest)); }
            catch (Exception error) when (error is ArgumentException || error is DecoderFallbackException)
            { throw new InvalidDataException(Invalid, error); }
            var rows = document?.Rows?.Where(row => row?.Kind == RowKind).ToArray();
            if (rows == null || rows.Length != 1 || rows[0].Id != RowId || rows[0].Values?.Length != 2)
                throw new InvalidDataException(Invalid);
            int records = rows[0].Values[0], bytes = rows[0].Values[1];
            if (records < MinimumRecords || records > limits.MaximumCollectionRecords / 2 ||
                bytes <= 0 || bytes > limits.MaximumInputBytes / 2)
                throw new InvalidDataException(Invalid);
            return new FineRetentionPolicy(records, bytes);
        }

        internal bool IsDue(int recordedInputs, long referenceBytes) =>
            recordedInputs >= Records || referenceBytes >= ReferenceBytes;
    }
}
