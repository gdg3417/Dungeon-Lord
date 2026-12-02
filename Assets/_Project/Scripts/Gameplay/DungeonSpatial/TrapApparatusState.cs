using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Placement and definition stay with the spatial assignment. Only the
    // apparatus condition and proven original base payment are recorded here.
    internal sealed class TrapApparatusState
    {
        internal const string Owner = "trapApparatus";
        internal const string Invalid = "trap.apparatus.invalid";
        internal readonly struct Record
        {
            internal readonly string Id;
            internal readonly bool Ready;
            internal readonly double? Paid;
            internal Record(string id, bool ready, double? paid) { Id = id; Ready = ready; Paid = paid; }
        }

        private readonly SortedDictionary<string, Record> records;
        private TrapApparatusState(IEnumerable<Record> source)
        {
            records = new SortedDictionary<string, Record>(StringComparer.Ordinal);
            foreach (var record in source) records.Add(record.Id, record);
        }

        internal static TrapApparatusState Initialize(DetachedCanonicalSpatialSaveState spatial, CorridorContentAuthority corridor) =>
            InitializeUnproven(Owned(spatial, corridor));

        internal static TrapApparatusState InitializeUnproven(IEnumerable<string> ids) =>
            new TrapApparatusState(ids.Select(id => new Record(id, true, null)));

        internal IEnumerable<CapturedTrap> NewDeployments(DetachedCanonicalSpatialSaveState spatial, CorridorContentAuthority corridor) =>
            Deployed(spatial, corridor).Where(trap => !Contains(trap.AssignmentId));
        // Only the canonical acquisition transaction provides newly paid values.
        // Surviving records retain their original values even if a price changes.
        internal TrapApparatusState Reconcile(DetachedCanonicalSpatialSaveState spatial, CorridorContentAuthority corridor,
            IReadOnlyDictionary<string, double> paid = null)
        {
            var owned = Owned(spatial, corridor).ToArray();
            if (paid != null && paid.Keys.Any(id => records.ContainsKey(id) || !owned.Contains(id, StringComparer.Ordinal)))
                throw new ArgumentException(Invalid);
            return new TrapApparatusState(owned.Select(id => records.TryGetValue(id, out var previous)
                ? previous : new Record(id, true, paid != null && paid.TryGetValue(id, out double value) ? value : (double?)null)));
        }

        internal bool Matches(DetachedCanonicalSpatialSaveState spatial, CorridorContentAuthority corridor, int maximum)
        {
            if (records.Count > maximum) return false;
            return records.Keys.SequenceEqual(Owned(spatial, corridor).OrderBy(id => id, StringComparer.Ordinal));
        }

        internal bool Contains(string id) => id != null && records.ContainsKey(id);
        internal bool IsReady(string id) => records[id].Ready;
        internal double RefundBasis(string id) => records[id].Paid ?? 0;
        internal TrapApparatusState SetReady(string id, bool ready)
        {
            if (!records.TryGetValue(id, out var before) || before.Ready == ready)
                throw new InvalidOperationException(Invalid);
            return new TrapApparatusState(records.Values.Select(row => row.Id == id ? new Record(id, ready, row.Paid) : row));
        }

        // Evaluate only the live application of one captured candidate. Replay uses
        // the recorded decision instead. A returned assignment has no live tile.
        internal TrapAuthorization Authorize(CapturedTrap captured,
            DetachedCanonicalSpatialSaveState spatial, CorridorContentAuthority corridor)
        {
            if (!records.TryGetValue(captured.AssignmentId, out var record)) return TrapAuthorization.Absent;
            var current = Deployed(spatial, corridor).SingleOrDefault(trap => trap.AssignmentId == captured.AssignmentId);
            if (current == null || current.Identity != captured.Identity) return TrapAuthorization.Moved;
            return record.Ready ? TrapAuthorization.Activated : TrapAuthorization.Unready;
        }

        internal static IEnumerable<CapturedTrap> Deployed(DetachedCanonicalSpatialSaveState spatial, CorridorContentAuthority corridor)
        {
            foreach (var floor in spatial.Floors)
                foreach (var assignment in floor.RoomContents.Assignments.Where(a => IsTrap(a.CategoryId)))
                {
                    var room = floor.Layout.Rooms.Single(r => r.RoomInstanceId == assignment.RoomInstanceId);
                    yield return new CapturedTrap(assignment.AssignmentId, assignment.OptionId, floor.FloorInstanceId,
                        room.RoomInstanceId, assignment.RoomLocalPosition, true, room.Anchor, room.Orientation);
                }
            foreach (var assignment in corridor.Assignments.Where(a => IsTrap(a.CategoryId)))
                yield return new CapturedTrap(assignment.AssignmentId, assignment.OptionId, assignment.FloorInstanceId,
                    assignment.EdgeId, assignment.Tile);
        }

        private static bool IsTrap(string category) => category == CanonicalSpatialSaveContracts.TrapCategoryId;
        private static IEnumerable<string> Owned(DetachedCanonicalSpatialSaveState spatial, CorridorContentAuthority corridor) =>
            spatial.Floors.SelectMany(floor => floor.RoomContents.Assignments).Where(a => IsTrap(a.CategoryId))
                .Select(a => a.AssignmentId)
                .Concat(corridor.Assignments.Where(a => IsTrap(a.CategoryId)).Select(a => a.AssignmentId))
                .Concat(spatial.LifecycleAndOwnership.ReturnedContents.Where(a => IsTrap(a.CategoryId)).Select(a => a.AssignmentId));

        internal void Write(ContractJsonWriter writer)
        {
            writer.Node(); writer.Token("[");
            bool first = true;
            foreach (var record in records.Values)
            {
                if (!first) writer.Token(",");
                first = false;
                writer.Node(); writer.Token("{\"AssignmentId\":"); writer.String(record.Id);
                writer.Token(record.Ready ? ",\"Ready\":true" : ",\"Ready\":false");
                writer.Token(",\"Paid\":");
                writer.Token(record.Paid.HasValue ? record.Paid.Value.ToString("R", CultureInfo.InvariantCulture) : "null");
                writer.Token("}");
            }
            writer.Token("]");
        }

        internal static bool TryRead(ContractJsonNode node, int maximum, out TrapApparatusState value)
        {
            value = null;
            if (node?.Kind != ContractJsonKind.Array || node.Items.Count > maximum) return false;
            var parsed = new List<Record>(node.Items.Count);
            string prior = null;
            foreach (var row in node.Items)
            {
                if (row.Kind != ContractJsonKind.Object || !row.Fields.Select(field => field.Key)
                    .SequenceEqual(new[] { "AssignmentId", "Ready", "Paid" }) ||
                    !ContractJson.String(row.Fields[0].Value, out string id) || string.IsNullOrEmpty(id) ||
                    prior != null && StringComparer.Ordinal.Compare(prior, id) >= 0 ||
                    row.Fields[1].Value.Kind != ContractJsonKind.Boolean) return false;
                var amount = row.Fields[2].Value;
                double? paid = null;
                if (amount.Kind != ContractJsonKind.Null)
                {
                    if (amount.Kind != ContractJsonKind.Number || !double.TryParse(amount.Text, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double actual) || !StructuralEconomySnapshot.Nonnegative(actual) ||
                        amount.Text != actual.ToString("R", CultureInfo.InvariantCulture)) return false;
                    paid = actual;
                }
                parsed.Add(new Record(id, row.Fields[1].Value.Text == "true", paid));
                prior = id;
            }
            value = new TrapApparatusState(parsed);
            return true;
        }
    }
}
