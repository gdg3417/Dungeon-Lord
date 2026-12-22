using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>The injected limits of the native root format: the store's record and count limits
    /// (fine_store_limits.json) and the runtime codec's per-field bounds.</summary>
    internal sealed class FineRootLimits
    {
        internal FineRootLimits(FineStoreLimits store, FineCodecBounds codec)
        {
            Store = store ?? throw new ArgumentNullException(nameof(store));
            Codec = codec;
        }

        internal FineStoreLimits Store { get; }
        internal FineCodecBounds Codec { get; }
    }

    // Root format revision 2 section 4.4, as amended by revision 3: the records of one occupied root other
    // than the manifest and expeditions. Every writer adds frames to the candidate resolver and returns their
    // references; every reader resolves through the record source it is given (in memory for the candidate's
    // independent verification, from disk everywhere else) and refuses anything but the exact encoding.
    internal static class FineRootRecords
    {
        private const string Invalid = "fine.root.occupied_invalid";

        // The coordinator's per-floor counters, carried in that floor's runtime-floor record.
        internal readonly struct Counters
        {
            internal Counters(long vacancy, long condition, (long Episode, long Funding, long Condition) maintained)
            { Vacancy = vacancy; Condition = condition; Maintained = maintained; }
            internal long Vacancy { get; }
            internal long Condition { get; }
            internal (long Episode, long Funding, long Condition) Maintained { get; }
        }

        internal sealed class MainRead
        {
            internal byte[] Primary;
            internal SaveData Runtime;
            internal Dictionary<string, Counters> Counters;
            internal int Floors;
        }

        // ---- Opaque records (template, apparatus, continuity) ---------------------------------

        internal static FineRecordReference Opaque(CandidateRecordResolver sink, string kind, byte[] bytes, FineStoreLimits limits)
        {
            var writer = new FineCodecWriter();
            Body(writer, bytes, FineRecordKind.MaximumBytes(kind, limits));
            return sink.Add(kind, writer.Frame(kind, FineRecordKind.Version));
        }

        // A record body at capture. Over its limit, the root is refused with the record-limit reason.
        internal static void Body(FineCodecWriter writer, byte[] bytes, int maximum)
        {
            if (bytes != null && bytes.Length > maximum) throw new FineStoreException(FineStoreReason.RecordLimit);
            writer.Bytes(bytes, maximum);
        }

        internal static byte[] ReadOpaque(IFineRecordSource source, FineRecordReference reference, string kind, FineStoreLimits limits)
        {
            using var reader = Open(source, reference, kind);
            byte[] bytes = reader.Bytes(FineRecordKind.MaximumBytes(kind, limits));
            reader.End();
            return bytes;
        }

        // ---- The main root: primary and runtime sharing one page list -------------------------

        internal static (FineRecordReference Primary, FineRecordReference Runtime) Main(CandidateRecordResolver sink, byte[] primary,
            SaveData runtime, IReadOnlyDictionary<string, Counters> counters, FineRootLimits limits, SpatialSerializedInputLimits serial)
        {
            var store = limits.Store;
            var split = FinePrimarySegments.Segment(primary, serial);
            var floors = FineRuntimeCodec.Floors(runtime);
            if (floors.Length != split.Floors.Length || floors.Where((f, i) => f.Id != split.Floors[i].Id || f.Index != split.Floors[i].Index).Any() ||
                counters.Keys.Any(id => floors.All(f => f.Id != id)))
                throw new InvalidOperationException(Invalid);
            var capture = new FineCodecCapture(limits.Codec);
            var global = new FineCodecWriter();
            FineRuntimeCodec.WriteGlobal(global, capture, runtime);
            var runtimeFloors = floors.Select(floor => RuntimeFloor(sink, capture, runtime, floor.Id,
                counters.TryGetValue(floor.Id, out var value) ? value : (Counters?)null)).ToArray();
            var history = History(sink, capture, runtime, store);
            var primaryFloors = split.Floors.Select(floor =>
            {
                var writer = new FineCodecWriter();
                writer.Count(floor.Segments.Length, FinePrimarySegments.Members.Length);
                foreach (byte[] segment in floor.Segments) Body(writer, segment, store.PrimaryFloorBytes);
                return sink.Add(FineRecordKind.PrimaryFloor, writer.Frame(FineRecordKind.PrimaryFloor, FineRecordKind.Version));
            }).ToArray();
            var primaryHistory = split.History.Select(element =>
            {
                var writer = new FineCodecWriter();
                Body(writer, element, store.PrimaryHistoryBytes);
                return sink.Add(FineRecordKind.PrimaryHistory, writer.Frame(FineRecordKind.PrimaryHistory, FineRecordKind.Version));
            }).ToArray();
            if (primaryHistory.Length > store.HistoryReferences) throw new FineStoreException(FineStoreReason.Capacity);
            var pages = Pages(sink, floors, primaryFloors, runtimeFloors, limits);

            var primaryWriter = new FineCodecWriter();
            Body(primaryWriter, split.Skeleton, store.PrimaryBytes);
            primaryWriter.Count(split.Points.Length, FinePrimarySegments.Members.Length + 1);
            foreach (var point in split.Points) { primaryWriter.I32(point.Offset); primaryWriter.I32(point.Member); }
            References(primaryWriter, pages, store.FloorPageReferences);
            References(primaryWriter, primaryHistory, store.HistoryReferences);
            var primaryReference = sink.Add(FineRecordKind.Primary, primaryWriter.Frame(FineRecordKind.Primary, FineRecordKind.Version));

            References(global, pages, store.FloorPageReferences);
            References(global, history, store.HistoryReferences);
            var runtimeReference = sink.Add(FineRecordKind.Runtime, global.Frame(FineRecordKind.Runtime, FineRecordKind.Version));

            // Capture-side proof: the records read back to the captured primary and runtime exactly.
            var read = ReadMain(sink, primaryReference, runtimeReference, limits);
            if (!read.Primary.AsSpan().SequenceEqual(primary) || !Same(read.Runtime, runtime, limits.Codec) ||
                read.Counters.Count != counters.Count || counters.Any(pair => !read.Counters.TryGetValue(pair.Key, out var c) || !c.Equals(pair.Value)))
                throw new InvalidOperationException(Invalid);
            return (primaryReference, runtimeReference);
        }

        internal static MainRead ReadMain(IFineRecordSource source, FineRecordReference primary, FineRecordReference runtime,
            FineRootLimits limits)
        {
            var store = limits.Store;
            byte[] skeleton;
            var points = new List<FinePrimarySegments.Point>();
            FineRecordReference[] pages, primaryHistory;
            using (var reader = Open(source, primary, FineRecordKind.Primary))
            {
                skeleton = reader.Bytes(store.PrimaryBytes);
                int count = reader.Count(FinePrimarySegments.Members.Length + 1, 8);
                for (int i = 0; i < count; i++) points.Add(new FinePrimarySegments.Point(reader.I32(), reader.I32()));
                pages = ReadReferences(reader, store.FloorPageReferences);
                primaryHistory = ReadReferences(reader, store.HistoryReferences);
                reader.End();
            }
            FineRuntimeCodec.GlobalPart global;
            FineRecordReference[] runtimePages, history;
            using (var reader = Open(source, runtime, FineRecordKind.Runtime))
            {
                global = FineRuntimeCodec.ReadGlobal(reader, limits.Codec);
                runtimePages = ReadReferences(reader, store.FloorPageReferences);
                history = ReadReferences(reader, store.HistoryReferences);
                reader.End();
            }
            // Primary and runtime reference the identical page list.
            if (!pages.SequenceEqual(runtimePages)) throw new InvalidDataException(Invalid);
            var entries = ReadPages(source, pages, limits, requirePrimary: true);
            var primaryFloors = new List<FinePrimarySegments.Floor>();
            var runtimeFloors = new List<FineRuntimeCodec.FloorPart>();
            var counters = new Dictionary<string, Counters>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                byte[][] segments;
                using (var reader = Open(source, entry.Primary, FineRecordKind.PrimaryFloor))
                {
                    int count = reader.Count(FinePrimarySegments.Members.Length, 4);
                    if (count != FinePrimarySegments.Members.Length) throw new InvalidDataException(Invalid);
                    segments = new byte[count][];
                    for (int i = 0; i < count; i++) segments[i] = reader.Bytes(store.PrimaryFloorBytes);
                    reader.End();
                }
                primaryFloors.Add(new FinePrimarySegments.Floor(entry.Id, entry.Index, segments));
                var part = ReadRuntimeFloor(source, entry, limits, out var floorCounters);
                runtimeFloors.Add(part);
                if (floorCounters.HasValue) counters.Add(entry.Id, floorCounters.Value);
            }
            var primaryElements = primaryHistory.Select(reference => ReadOpaque(source, reference, FineRecordKind.PrimaryHistory, store)).ToArray();
            return new MainRead {
                Primary = FinePrimarySegments.Reassemble(skeleton, points, primaryFloors, primaryElements),
                Runtime = FineRuntimeCodec.Join(global, runtimeFloors, ReadHistory(source, global, history, limits), limits.Codec),
                Counters = counters, Floors = entries.Count
            };
        }

        // ---- An admission basis: a runtime with its own pages, no primary and no counters ----

        internal static FineRecordReference Basis(CandidateRecordResolver sink, SaveData runtime, FineRootLimits limits)
        {
            var store = limits.Store;
            var floors = FineRuntimeCodec.Floors(runtime);
            var capture = new FineCodecCapture(limits.Codec);
            var global = new FineCodecWriter();
            FineRuntimeCodec.WriteGlobal(global, capture, runtime);
            var runtimeFloors = floors.Select(floor => RuntimeFloor(sink, capture, runtime, floor.Id, null)).ToArray();
            var history = History(sink, capture, runtime, store);
            var pages = Pages(sink, floors, null, runtimeFloors, limits);
            References(global, pages, store.FloorPageReferences);
            References(global, history, store.HistoryReferences);
            var reference = sink.Add(FineRecordKind.Runtime, global.Frame(FineRecordKind.Runtime, FineRecordKind.Version));
            if (!Same(ReadBasis(sink, reference, limits), runtime, limits.Codec)) throw new InvalidOperationException(Invalid);
            return reference;
        }

        internal static SaveData ReadBasis(IFineRecordSource source, FineRecordReference runtime, FineRootLimits limits)
        {
            var store = limits.Store;
            FineRuntimeCodec.GlobalPart global;
            FineRecordReference[] pages, history;
            using (var reader = Open(source, runtime, FineRecordKind.Runtime))
            {
                global = FineRuntimeCodec.ReadGlobal(reader, limits.Codec);
                pages = ReadReferences(reader, store.FloorPageReferences);
                history = ReadReferences(reader, store.HistoryReferences);
                reader.End();
            }
            var parts = new List<FineRuntimeCodec.FloorPart>();
            foreach (var entry in ReadPages(source, pages, limits, requirePrimary: false))
            {
                parts.Add(ReadRuntimeFloor(source, entry, limits, out var counters));
                if (counters.HasValue) throw new InvalidDataException(Invalid);
            }
            return FineRuntimeCodec.Join(global, parts, ReadHistory(source, global, history, limits), limits.Codec);
        }

        // ---- Shared parts ------------------------------------------------------------------------

        // The exact runtime: the full codec encoding of both is identical (bits, nulls and order).
        internal static bool Same(SaveData a, SaveData b, FineCodecBounds bounds) => Full(a, bounds).AsSpan().SequenceEqual(Full(b, bounds));

        internal static byte[] Full(SaveData runtime, FineCodecBounds bounds)
        {
            var writer = new FineCodecWriter();
            FineRuntimeCodec.Write(writer, bounds, runtime);
            return writer.Payload();
        }

        internal static SaveData ReadFull(byte[] payload, FineCodecBounds bounds)
        {
            using var reader = new FineCodecReader(payload ?? throw new InvalidDataException(Invalid));
            var runtime = FineRuntimeCodec.Read(reader, bounds);
            reader.End();
            if (!Full(runtime, bounds).AsSpan().SequenceEqual(payload)) throw new InvalidDataException(Invalid);
            return runtime;
        }

        private static FineRecordReference RuntimeFloor(CandidateRecordResolver sink, FineCodecCapture capture, SaveData runtime,
            string floorId, Counters? counters)
        {
            var writer = new FineCodecWriter();
            FineRuntimeCodec.WriteFloor(writer, capture, runtime, floorId);
            writer.Presence(counters.HasValue);
            if (counters.HasValue)
            {
                var value = counters.Value;
                writer.I64(value.Vacancy); writer.I64(value.Condition);
                writer.I64(value.Maintained.Episode); writer.I64(value.Maintained.Funding); writer.I64(value.Maintained.Condition);
            }
            return sink.Add(FineRecordKind.RuntimeFloor, writer.Frame(FineRecordKind.RuntimeFloor, FineRecordKind.Version));
        }

        private static FineRuntimeCodec.FloorPart ReadRuntimeFloor(IFineRecordSource source, PageEntry entry, FineRootLimits limits,
            out Counters? counters)
        {
            using var reader = Open(source, entry.Runtime, FineRecordKind.RuntimeFloor);
            var part = FineRuntimeCodec.ReadFloor(reader, limits.Codec);
            counters = reader.Presence()
                ? new Counters(reader.I64(), reader.I64(), (reader.I64(), reader.I64(), reader.I64()))
                : (Counters?)null;
            reader.End();
            if (part.Floor.FloorInstanceId != entry.Id || part.Floor.FloorIndex != entry.Index) throw new InvalidDataException(Invalid);
            return part;
        }

        private static FineRecordReference[] History(CandidateRecordResolver sink, FineCodecCapture capture, SaveData runtime,
            FineStoreLimits store)
        {
            var outcomes = FineRuntimeCodec.History(runtime) ?? Array.Empty<RunOutcomeRecord>();
            if (outcomes.Length > store.HistoryReferences) throw new FineStoreException(FineStoreReason.Capacity);
            return outcomes.Select(outcome =>
            {
                var writer = new FineCodecWriter();
                FineRuntimeCodec.W_RunOutcomeRecord(writer, capture, outcome);
                return sink.Add(FineRecordKind.History, writer.Frame(FineRecordKind.History, FineRecordKind.Version));
            }).ToArray();
        }

        private static RunOutcomeRecord[] ReadHistory(IFineRecordSource source, FineRuntimeCodec.GlobalPart global,
            FineRecordReference[] references, FineRootLimits limits)
        {
            if (!global.History)
            {
                if (references.Length != 0) throw new InvalidDataException(Invalid);
                return null;
            }
            return references.Select(reference =>
            {
                using var reader = Open(source, reference, FineRecordKind.History);
                var outcome = FineRuntimeCodec.R_RunOutcomeRecord(reader, limits.Codec) ?? throw new InvalidDataException(Invalid);
                reader.End();
                return outcome;
            }).ToArray();
        }

        private sealed class PageEntry
        {
            internal int Ordinal, Index;
            internal string Id;
            internal FineRecordReference Primary, Runtime;
        }

        private static FineRecordReference[] Pages(CandidateRecordResolver sink, FineRuntimeCodec.FloorKey[] floors,
            FineRecordReference[] primaryFloors, FineRecordReference[] runtimeFloors, FineRootLimits limits)
        {
            var store = limits.Store;
            int fanOut = store.FloorPageEntries;
            int pageCount = (floors.Length + fanOut - 1) / fanOut;
            if (pageCount > store.FloorPageReferences) throw new FineStoreException(FineStoreReason.Capacity);
            var pages = new FineRecordReference[pageCount];
            for (int page = 0; page < pageCount; page++)
            {
                var writer = new FineCodecWriter();
                int first = page * fanOut, count = Math.Min(fanOut, floors.Length - first);
                writer.Count(count, fanOut);
                for (int i = first; i < first + count; i++)
                {
                    writer.I32(i);
                    writer.String(floors[i].Id, limits.Codec.StringBytes);
                    writer.I32(floors[i].Index);
                    writer.Presence(primaryFloors != null);
                    if (primaryFloors != null) writer.Reference(primaryFloors[i]);
                    writer.Reference(runtimeFloors[i]);
                }
                pages[page] = sink.Add(FineRecordKind.FloorPage, writer.Frame(FineRecordKind.FloorPage, FineRecordKind.Version));
            }
            return pages;
        }

        private static List<PageEntry> ReadPages(IFineRecordSource source, FineRecordReference[] pages, FineRootLimits limits,
            bool requirePrimary)
        {
            var store = limits.Store;
            var entries = new List<PageEntry>();
            for (int page = 0; page < pages.Length; page++)
            {
                using var reader = Open(source, pages[page], FineRecordKind.FloorPage);
                int count = reader.Count(store.FloorPageEntries, 8);
                // Every page but the last is full; the last holds at least one entry.
                if (count == 0 || page < pages.Length - 1 && count != store.FloorPageEntries) throw new InvalidDataException(Invalid);
                for (int i = 0; i < count; i++)
                {
                    var entry = new PageEntry { Ordinal = reader.I32(), Id = reader.String(limits.Codec.StringBytes), Index = reader.I32() };
                    bool hasPrimary = reader.Presence();
                    if (hasPrimary != requirePrimary || entry.Ordinal != entries.Count || string.IsNullOrEmpty(entry.Id) ||
                        entries.Count > 0 && (entries[entries.Count - 1].Index >= entry.Index || entries.Any(e => e.Id == entry.Id)))
                        throw new InvalidDataException(Invalid);
                    if (hasPrimary)
                    {
                        entry.Primary = reader.Reference();
                        if (entry.Primary.Kind != FineRecordKind.PrimaryFloor) throw new InvalidDataException(Invalid);
                    }
                    entry.Runtime = reader.Reference();
                    if (entry.Runtime.Kind != FineRecordKind.RuntimeFloor) throw new InvalidDataException(Invalid);
                    entries.Add(entry);
                }
                reader.End();
            }
            return entries;
        }

        private static void References(FineCodecWriter writer, IReadOnlyList<FineRecordReference> references, int maximum)
        {
            if (references.Count > maximum) throw new FineStoreException(FineStoreReason.Capacity);
            writer.Count(references.Count, maximum);
            foreach (var reference in references) writer.Reference(reference);
        }

        private static FineRecordReference[] ReadReferences(FineCodecReader reader, int maximum)
        {
            int count = reader.Count(maximum, 38);
            var result = new FineRecordReference[count];
            for (int i = 0; i < count; i++) result[i] = reader.Reference();
            return result;
        }

        internal static FineCodecReader Open(IFineRecordSource source, FineRecordReference reference, string kind)
        {
            if (source == null || reference == null || reference.Kind != kind || reference.KindVersion != FineRecordKind.Version)
                throw new InvalidDataException(Invalid);
            var record = source.Read(reference);
            if (record?.Frame == null || record.Frame.Kind != kind) throw new InvalidDataException(Invalid);
            return new FineCodecReader(record.Frame);
        }
    }
}
