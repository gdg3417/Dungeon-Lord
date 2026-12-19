using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Root format revision 2 section 5 as amended by revision 3 section 7: the canonical primary of an
    // occupied root, split at the byte level into a skeleton, insertion points, one segment per floor and
    // floor-keyed member, and one segment per run-history element. Reassembly copies bytes only; it never
    // renders JSON, so the reassembled primary is the captured canonical primary byte for byte.
    internal static class FinePrimarySegments
    {
        private const string Invalid = "fine.root.occupied_invalid";
        internal const int HistoryMember = -1;

        internal enum FloorOrder { FloorIndex, FloorId }

        internal sealed class Member
        {
            internal Member(string field, string inner, FloorOrder order, string floorField, bool byStructurePrefix)
            { Field = field; Inner = inner; Order = order; FloorField = floorField; ByStructurePrefix = byStructurePrefix; }

            internal string Field { get; }
            internal string Inner { get; }
            internal FloorOrder Order { get; }
            internal string FloorField { get; }
            internal bool ByStructurePrefix { get; }
            internal string Path => Inner == null ? Field : Field + "." + Inner;
        }

        // The segmented floor-keyed members, in member-index order. A primary-floor record holds one segment
        // per member in this order. Each member declares how its canonical order arranges floors.
        internal static readonly Member[] Members =
        {
            new Member("spatialFloors", null, FloorOrder.FloorIndex, "FloorInstanceId", false),
            new Member("structuralLifecycleAndOwnership", "Floors", FloorOrder.FloorId, "FloorInstanceId", false),
            // Schema-24 rule: every structure id starts with its own floor's id and ".".
            new Member("structuralInvestment", null, FloorOrder.FloorId, "StructureId", true),
            new Member("corridorContent", "Assignments", FloorOrder.FloorId, "FloorInstanceId", false),
            new Member("sharedBranchKnowledge", "Records", FloorOrder.FloorId, "FloorInstanceId", false),
            new Member("sharedFloorKnowledge", "Records", FloorOrder.FloorId, "FloorInstanceId", false),
            // Schema-24 canonical order: floor id first, then assignment id.
            new Member("fineRoomPlacements", null, FloorOrder.FloorId, "FloorInstanceId", false),
        };

        internal const string HistoryField = "runHistory";
        internal const string HistoryInner = "RecentOutcomes";

        // Floor-keyed lists deliberately left in the skeleton, each with its reason (revision 3 section 7.2;
        // owner decisions on revision 3: option B for continuity and apparatus, split in P2 before release).
        internal static readonly IReadOnlyDictionary<string, string> DeclaredGlobal = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["monsterContinuity.Records"] = "Ordered by assignment id; entries keep their id across floors and returned entries sit on no floor. Owner decision B: split in P2.",
            ["trapApparatus"] = "Ordered by assignment id; entries keep their id across floors and returned entries sit on no floor. Owner decision B: split in P2.",
            ["structuralLifecycleAndOwnership.ReturnedContents"] = "Contents held in the player's pool, on no floor.",
            ["runHistory.LatestOutcome"] = "One outcome, not a list; the history list is segmented per entry.",
            ["dungeonLayout.Slots"] = "Legacy fixed-shape MVP layout: not keyed by native floors and bounded by its fixed shape, not by the floor count.",
        };

        internal sealed class Floor
        {
            internal Floor(string id, int index, byte[][] segments) { Id = id; Index = index; Segments = segments; }
            internal string Id { get; }
            internal int Index { get; }
            internal byte[][] Segments { get; }
        }

        internal readonly struct Point
        {
            internal Point(int offset, int member) { Offset = offset; Member = member; }
            internal int Offset { get; }
            internal int Member { get; }
        }

        internal sealed class Split
        {
            internal Split(byte[] skeleton, Point[] points, Floor[] floors, byte[][] history)
            { Skeleton = skeleton; Points = points; Floors = floors; History = history; }
            internal byte[] Skeleton { get; }
            internal Point[] Points { get; }
            // In floor-index order.
            internal Floor[] Floors { get; }
            internal byte[][] History { get; }
        }

        // ---- Segmentation ----------------------------------------------------------------------

        internal static Split Segment(byte[] canonical, SpatialSerializedInputLimits limits)
        {
            if (canonical == null) throw new InvalidDataException(Invalid);
            var scanner = new Scanner(canonical);
            var members = scanner.TopLevel();
            var runs = new List<(int Start, int End, int Member, List<(int Start, int End)> Elements)>();

            var floorsMember = Find(scanner, members, Members[0]) ?? throw new InvalidDataException(Invalid);
            var floorElements = scanner.Elements(floorsMember);
            var floors = new List<(string Id, int Index)>();
            foreach (var element in floorElements)
            {
                var node = Parse(canonical, element, limits);
                if (!ContractJson.String(FieldValue(node, "FloorInstanceId"), out string id) || string.IsNullOrEmpty(id) ||
                    !ContractJson.Int(FieldValue(node, "FloorIndex"), out int index))
                    throw new InvalidDataException(Invalid);
                floors.Add((id, index));
            }
            if (floors.Select(f => f.Id).Distinct(StringComparer.Ordinal).Count() != floors.Count ||
                floors.Select(f => f.Index).Distinct().Count() != floors.Count ||
                !floors.Select(f => f.Index).SequenceEqual(floors.Select(f => f.Index).OrderBy(i => i)))
                throw new InvalidDataException(Invalid);
            var ordinals = floors.Select((f, i) => (f.Id, i)).ToDictionary(p => p.Id, p => p.i, StringComparer.Ordinal);
            var segments = floors.Select(_ => new byte[Members.Length][]).ToArray();

            for (int m = 0; m < Members.Length; m++)
            {
                var member = Members[m];
                var value = Find(scanner, members, member);
                if (value == null)
                {
                    // Only the native placement list may be absent (a template has none).
                    if (member.Field != "fineRoomPlacements") throw new InvalidDataException(Invalid);
                    foreach (var floor in segments) floor[m] = Array.Empty<byte>();
                    continue;
                }
                var elements = scanner.Elements(value.Value);
                var owners = elements.Select(element => FloorOf(canonical, element, member, floors, limits)).ToArray();
                // Each floor's elements are one contiguous run, and the runs follow the member's floor order.
                var sequence = new List<int>();
                foreach (int owner in owners)
                    if (sequence.Count == 0 || sequence[sequence.Count - 1] != owner) sequence.Add(owner);
                if (sequence.Distinct().Count() != sequence.Count) throw new InvalidDataException(Invalid);
                var expected = OrderFloors(floors, member.Order).Where(sequence.Contains).ToArray();
                if (!sequence.SequenceEqual(expected)) throw new InvalidDataException(Invalid);
                for (int f = 0; f < floors.Count; f++)
                {
                    var mine = elements.Where((_, i) => owners[i] == f).ToArray();
                    segments[f][m] = mine.Length == 0 ? Array.Empty<byte>() :
                        canonical.AsSpan(mine[0].Start, mine[mine.Length - 1].End - mine[0].Start).ToArray();
                }
                runs.Add((value.Value.Start + 1, value.Value.End - 1, m, elements));
            }

            var historyOuter = members.Where(p => p.Key == HistoryField).Select(p => (Range?)p.Value).SingleOrDefault()
                ?? throw new InvalidDataException(Invalid);
            var historyValue = scanner.Member(historyOuter, HistoryInner) ?? throw new InvalidDataException(Invalid);
            var historyElements = scanner.Elements(historyValue);
            var history = historyElements.Select(e => canonical.AsSpan(e.Start, e.End - e.Start).ToArray()).ToArray();
            runs.Add((historyValue.Start + 1, historyValue.End - 1, HistoryMember, historyElements));

            runs.Sort((a, b) => a.Start.CompareTo(b.Start));
            var skeleton = new MemoryStream();
            var points = new List<Point>();
            int cursor = 0;
            foreach (var run in runs)
            {
                if (run.Start < cursor) throw new InvalidDataException(Invalid);
                skeleton.Write(canonical, cursor, run.Start - cursor);
                points.Add(new Point(checked((int)skeleton.Length), run.Member));
                cursor = run.End;
            }
            skeleton.Write(canonical, cursor, canonical.Length - cursor);
            var split = new Split(skeleton.ToArray(), points.ToArray(),
                floors.Select((f, i) => new Floor(f.Id, f.Index, segments[i])).ToArray(), history);
            // Capture-side proof: the split reassembles to the captured bytes exactly.
            if (!Reassemble(split.Skeleton, split.Points, split.Floors, split.History).AsSpan().SequenceEqual(canonical))
                throw new InvalidDataException(Invalid);
            return split;
        }

        // ---- Reassembly ------------------------------------------------------------------------

        internal static byte[] Reassemble(byte[] skeleton, IReadOnlyList<Point> points, IReadOnlyList<Floor> floors,
            IReadOnlyList<byte[]> history)
        {
            if (skeleton == null || points == null || floors == null || history == null) throw new InvalidDataException(Invalid);
            var seen = new HashSet<int>();
            var output = new MemoryStream();
            int cursor = 0;
            foreach (var point in points)
            {
                if (point.Offset < cursor || point.Offset > skeleton.Length || !seen.Add(point.Member) ||
                    point.Member != HistoryMember && (point.Member < 0 || point.Member >= Members.Length))
                    throw new InvalidDataException(Invalid);
                output.Write(skeleton, cursor, point.Offset - cursor);
                cursor = point.Offset;
                IEnumerable<byte[]> parts = point.Member == HistoryMember ? history :
                    OrderFloors(floors.Select(f => (f.Id, f.Index)).ToList(), Members[point.Member].Order)
                        .Select(i => floors[i].Segments[point.Member]);
                bool first = true;
                foreach (var part in parts)
                {
                    if (part == null) throw new InvalidDataException(Invalid);
                    if (part.Length == 0 && point.Member != HistoryMember) continue;
                    if (part.Length == 0) throw new InvalidDataException(Invalid);
                    if (!first) output.WriteByte((byte)',');
                    output.Write(part, 0, part.Length);
                    first = false;
                }
            }
            output.Write(skeleton, cursor, skeleton.Length - cursor);
            return output.ToArray();
        }

        // Floor positions (into the floor-index-ordered list) in the member's canonical floor order.
        private static int[] OrderFloors(IReadOnlyList<(string Id, int Index)> floors, FloorOrder order)
        {
            var positions = Enumerable.Range(0, floors.Count);
            return (order == FloorOrder.FloorIndex
                ? positions.OrderBy(i => floors[i].Index)
                : positions.OrderBy(i => floors[i].Id, StringComparer.Ordinal)).ToArray();
        }

        private static int FloorOf(byte[] canonical, (int Start, int End) element, Member member,
            IReadOnlyList<(string Id, int Index)> floors, SpatialSerializedInputLimits limits)
        {
            var node = Parse(canonical, element, limits);
            if (!ContractJson.String(FieldValue(node, member.FloorField), out string value) || value == null)
                throw new InvalidDataException(Invalid);
            for (int i = 0; i < floors.Count; i++)
                if (member.ByStructurePrefix ? value.StartsWith(floors[i].Id + ".", StringComparison.Ordinal)
                    : string.Equals(value, floors[i].Id, StringComparison.Ordinal)) return i;
            throw new InvalidDataException(Invalid);
        }

        private static ContractJsonNode FieldValue(ContractJsonNode node, string name) =>
            node?.Kind != ContractJsonKind.Object ? null :
                node.Fields.Where(f => f.Key == name).Select(f => f.Value).SingleOrDefault();

        private static ContractJsonNode Parse(byte[] bytes, (int Start, int End) range, SpatialSerializedInputLimits limits)
        {
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            if (!ContractJson.TryParse(bytes.AsSpan(range.Start, range.End - range.Start).ToArray(), limits, issues, out var node))
                throw new InvalidDataException(Invalid);
            return node;
        }

        private static Range? Find(Scanner scanner, List<KeyValuePair<string, Range>> members, Member member)
        {
            var outer = members.Where(p => p.Key == member.Field).Select(p => (Range?)p.Value).SingleOrDefault();
            if (outer == null || member.Inner == null) return outer;
            return scanner.Member(outer.Value, member.Inner);
        }

        internal readonly struct Range
        {
            internal Range(int start, int end) { Start = start; End = end; }
            internal int Start { get; }
            internal int End { get; }
        }

        // A strict scanner over compact canonical JSON (no whitespace). It finds value byte ranges only.
        private sealed class Scanner
        {
            private readonly byte[] bytes;

            internal Scanner(byte[] bytes) { this.bytes = bytes ?? throw new InvalidDataException(Invalid); }

            internal List<KeyValuePair<string, Range>> TopLevel() => Fields(new Range(0, bytes.Length));

            internal Range? Member(Range obj, string name)
            {
                var found = Fields(obj).Where(p => p.Key == name).ToArray();
                if (found.Length > 1) throw new InvalidDataException(Invalid);
                return found.Length == 0 ? (Range?)null : found[0].Value;
            }

            internal List<KeyValuePair<string, Range>> Fields(Range obj)
            {
                if (obj.End - obj.Start < 2 || bytes[obj.Start] != '{' || bytes[obj.End - 1] != '}') throw new InvalidDataException(Invalid);
                var result = new List<KeyValuePair<string, Range>>();
                int at = obj.Start + 1;
                if (at == obj.End - 1) return result;
                while (true)
                {
                    int keyEnd = SkipString(at);
                    string key = System.Text.Encoding.UTF8.GetString(bytes, at + 1, keyEnd - at - 2);
                    if (key.IndexOf('\\') >= 0 || keyEnd >= obj.End || bytes[keyEnd] != ':') throw new InvalidDataException(Invalid);
                    int valueEnd = SkipValue(keyEnd + 1);
                    result.Add(new KeyValuePair<string, Range>(key, new Range(keyEnd + 1, valueEnd)));
                    if (valueEnd == obj.End - 1) return result;
                    if (bytes[valueEnd] != ',') throw new InvalidDataException(Invalid);
                    at = valueEnd + 1;
                }
            }

            internal List<(int Start, int End)> Elements(Range array)
            {
                if (array.End - array.Start < 2 || bytes[array.Start] != '[' || bytes[array.End - 1] != ']') throw new InvalidDataException(Invalid);
                var result = new List<(int, int)>();
                int at = array.Start + 1;
                if (at == array.End - 1) return result;
                while (true)
                {
                    int end = SkipValue(at);
                    result.Add((at, end));
                    if (end == array.End - 1) return result;
                    if (bytes[end] != ',') throw new InvalidDataException(Invalid);
                    at = end + 1;
                }
            }

            private int SkipString(int at)
            {
                if (at >= bytes.Length || bytes[at] != '"') throw new InvalidDataException(Invalid);
                for (int i = at + 1; i < bytes.Length; i++)
                {
                    if (bytes[i] == '\\') { i++; continue; }
                    if (bytes[i] == '"') return i + 1;
                }
                throw new InvalidDataException(Invalid);
            }

            private int SkipValue(int at)
            {
                if (at >= bytes.Length) throw new InvalidDataException(Invalid);
                byte first = bytes[at];
                if (first == '"') return SkipString(at);
                if (first == '{' || first == '[')
                {
                    int depth = 0;
                    for (int i = at; i < bytes.Length; i++)
                    {
                        byte b = bytes[i];
                        if (b == '"') { i = SkipString(i) - 1; continue; }
                        if (b == '{' || b == '[') depth++;
                        else if (b == '}' || b == ']') { if (--depth == 0) return i + 1; }
                    }
                    throw new InvalidDataException(Invalid);
                }
                int end = at;
                while (end < bytes.Length && bytes[end] != ',' && bytes[end] != ']' && bytes[end] != '}')
                {
                    if (bytes[end] <= ' ') throw new InvalidDataException(Invalid);
                    end++;
                }
                if (end == at) throw new InvalidDataException(Invalid);
                return end;
            }
        }
    }
}
