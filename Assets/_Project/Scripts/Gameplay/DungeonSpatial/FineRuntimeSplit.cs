using System;
using System.Collections.Generic;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Root format revision 2 section 4.4 and revision 3 section 7.2 (C8): the runtime split into one global
    // record, one record per floor and one record per run-history entry. The global writer mirrors the
    // generated W_SaveData field for field; at each floor-keyed array it writes only the presence byte, and
    // the elements live in the floor records. Join is the exact inverse, and the root re-encodes a joined
    // runtime with W_SaveData to prove identity with the captured one.
    internal static partial class FineRuntimeCodec
    {
        // The floor-keyed runtime arrays moved to runtime-floor records, in floor-record field order. Each is
        // grouped by floor in the runtime: spatial floors by floor index, the others by floor id (ordinal).
        internal static readonly string[] SplitFields =
        {
            "validatedCanonicalSpatialState.Floors",
            "validatedCanonicalSpatialState.LifecycleAndOwnership.Floors",
            "corridorContent.Assignments",
            "sharedBranchKnowledge.Records",
            "sharedFloorKnowledge.Records",
        };

        internal const string HistoryField = "runHistory.RecentOutcomes";

        // Floor-keyed runtime lists left in the global record, each with its reason (C8).
        internal static readonly IReadOnlyDictionary<string, string> DeclaredGlobal = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["dungeonLayout.Slots"] = "Legacy MVP layout, empty in a native runtime (matches the primary's declared-global dungeonLayout.Slots; pinned by test).",
            ["mvpDungeonPlacements.Entries"] = "Legacy single-floor MVP state at its fixed default; never keyed by a native floor (pinned by test).",
            ["mvpDungeonFloorLayout.Nodes"] = "Legacy single-floor MVP state at its fixed default; never keyed by a native floor (pinned by test).",
            ["mvpRoomSlotAssignments.Rooms"] = "Legacy single-floor MVP state at its fixed default; never keyed by a native floor (pinned by test).",
            ["validatedCanonicalSpatialState.LifecycleAndOwnership.ReturnedContents"] = "Contents held in the player's pool, on no floor (matches the primary).",
            ["runHistory.LatestOutcome"] = "One outcome, not a list; the history list is stored per entry (matches the primary).",
        };

        internal readonly struct FloorKey
        {
            internal FloorKey(string id, int index) { Id = id; Index = index; }
            internal string Id { get; }
            internal int Index { get; }
        }

        internal sealed class GlobalPart
        {
            internal SaveData Value;
            internal bool Floors, Lifecycle, Corridor, Branch, Knowledge, History, LatestIsLast;
        }

        internal sealed class FloorPart
        {
            internal SavedSpatialFloor Floor;
            internal FloorStructuralIdentityLifecycle[] Lifecycle;
            internal CorridorContentAssignment[] Corridor;
            internal BranchKnowledgeRecord[] Branch;
            internal FloorKnowledgeRecord[] Knowledge;
        }

        // ---- Capture ---------------------------------------------------------------------------

        // The runtime's floors in floor-index order (the page order). Refuses an unordered or duplicate list.
        internal static FloorKey[] Floors(SaveData runtime)
        {
            var floors = runtime?.validatedCanonicalSpatialState?.Floors;
            if (floors == null) return Array.Empty<FloorKey>();
            var keys = floors.Select(floor => floor == null || string.IsNullOrEmpty(floor.FloorInstanceId)
                ? throw new FineCodecException(FineCodec.InvalidReason) : new FloorKey(floor.FloorInstanceId, floor.FloorIndex)).ToArray();
            for (int i = 1; i < keys.Length; i++)
                if (keys[i - 1].Index >= keys[i].Index) throw new FineCodecException(FineCodec.NoncanonicalReason);
            if (keys.Select(k => k.Id).Distinct(StringComparer.Ordinal).Count() != keys.Length)
                throw new FineCodecException(FineCodec.InvalidReason);
            return keys;
        }

        internal static RunOutcomeRecord[] History(SaveData runtime) => runtime?.runHistory?.RecentOutcomes;

        // Mirrors W_SaveData. Floor-keyed arrays write their presence byte only; the history list too.
        internal static void WriteGlobal(FineCodecWriter w, FineCodecCapture c, SaveData v)
        {
            if (v == null) throw new FineCodecException(FineCodec.InvalidReason);
            var floors = Floors(v);
            if (!c.Enter(w, v, typeof(SaveData))) return;
            w.I32(v.saveVersion);
            w.String(v.contentVersion, c.StringBytes);
            w.I64(v.createdUtcUnix);
            w.I64(v.lastSavedUtcUnix);
            w.I64(v.lastPausedUtcUnix);
            w.I64(v.lastResumedUtcUnix);
            w.I64(v.totalTicks);
            w.String(v.lastKnownAppState, c.StringBytes);
            W_Gameplay_DungeonLayout_DungeonLayoutState(w, c, v.dungeonLayout);
            W_Gameplay_MvpDungeonPlacements_MvpDungeonPlacementState(w, c, v.mvpDungeonPlacements);
            W_Gameplay_MvpDungeonPlacements_MvpDungeonFloorLayoutState(w, c, v.mvpDungeonFloorLayout);
            W_Gameplay_MvpDungeonPlacements_MvpRoomSlotAssignmentCollection(w, c, v.mvpRoomSlotAssignments);
            FineCodecCapture.Alias(v.canonicalSpatialAuthority, v.validatedCanonicalSpatialState?.Authority);
            FineCodecCapture.Alias(v.spatialFloors, v.validatedCanonicalSpatialState?.Floors);

            var state = v.validatedCanonicalSpatialState;
            if (c.Enter(w, state, typeof(DetachedCanonicalSpatialSaveState)))
            {
                W_Gameplay_DungeonSpatial_CanonicalSpatialAuthorityMarker(w, c, state.Authority);
                Split(w, c, state.Floors, floors, item => item.FloorInstanceId, byIndex: true);
                var lifecycle = state.LifecycleAndOwnership;
                if (c.Enter(w, lifecycle, typeof(StructuralLifecycleAndOwnershipState)))
                {
                    Split(w, c, lifecycle.Floors, floors, item => item.FloorInstanceId, byIndex: false);
                    var returned = lifecycle.ReturnedContents;
                    if (c.Enter(w, returned, typeof(ReturnedStructuralContent[])))
                    {
                        w.Count(returned.Length, c.ArrayElements);
                        foreach (var item in returned) W_Gameplay_DungeonSpatial_ReturnedStructuralContent(w, c, item);
                    }
                }
            }
            if (c.Enter(w, v.corridorContent, typeof(CorridorContentAuthority)))
            {
                CheckCanonicalCorridor(v.corridorContent);
                Split(w, c, v.corridorContent.Assignments, floors, item => item.FloorInstanceId, byIndex: false);
            }
            if (c.Enter(w, v.sharedBranchKnowledge, typeof(SharedBranchKnowledgeAuthority)))
                Split(w, c, v.sharedBranchKnowledge.Records, floors, item => item.FloorInstanceId, byIndex: false);
            if (c.Enter(w, v.sharedFloorKnowledge, typeof(SharedFloorKnowledgeAuthority)))
                Split(w, c, v.sharedFloorKnowledge.Records, floors, item => item.FloorInstanceId, byIndex: false);
            FineCodecCapture.Absent(v.livingDungeon);
            FineCodecCapture.Absent(v.monsterContinuity);
            FineCodecCapture.Absent(v.trapApparatus);
            FineCodecCapture.Absent(v.timeProvenance);
            w.I32(v.mvpSelectedRoomSlotIndex);
            W_Gameplay_Structures_StructureRuntimeState(w, c, v.structureRuntime);
            var history = v.runHistory;
            if (c.Enter(w, history, typeof(RunHistoryState)))
            {
                w.I32(history.NextRunSequence);
                // Conditional alias: the latest outcome is usually the last history record itself.
                if (!FineCodecCapture.WriteLastAlias(w, history.LatestOutcome, history.RecentOutcomes))
                    W_RunOutcomeRecord(w, c, history.LatestOutcome);
                // Presence only: the entries are history records, referenced after the payload.
                if (c.Enter(w, history.RecentOutcomes, typeof(RunOutcomeRecord[])))
                {
                    if (history.RecentOutcomes.Length > c.ArrayElements) throw new FineCodecException(FineCodec.InvalidReason);
                    foreach (var outcome in history.RecentOutcomes)
                        if (outcome == null || outcome.GetType() != typeof(RunOutcomeRecord)) throw new FineCodecException(FineCodec.InvalidReason);
                }
            }
            W_ResearchPendingState(w, c, v.researchPending);
            W_ResearchProgressState(w, c, v.researchProgress);
            W_ActiveResearchSlot(w, c, v.researchBlueprint);
            W_CompletedResearchState(w, c, v.completedResearch);
            W_CompletedObjectiveState(w, c, v.completedObjectives);
            W_OfflineSummary(w, c, v.lastOfflineSummary);
            var flags = v.integrityFlags;
            if (c.Enter(w, flags, typeof(string[])))
            {
                w.Count(flags.Length, c.ArrayElements);
                foreach (var flag in flags) w.String(flag, c.StringBytes);
            }
        }

        // One floor's elements of every split array, in the runtime's own element order.
        internal static void WriteFloor(FineCodecWriter w, FineCodecCapture c, SaveData v, string floorId)
        {
            var state = v.validatedCanonicalSpatialState;
            var floor = state?.Floors?.SingleOrDefault(item => item.FloorInstanceId == floorId)
                ?? throw new FineCodecException(FineCodec.InvalidReason);
            W_Gameplay_DungeonSpatial_SavedSpatialFloor(w, c, floor);
            Elements(w, c, state.LifecycleAndOwnership?.Floors, floorId, item => item.FloorInstanceId,
                W_Gameplay_DungeonSpatial_FloorStructuralIdentityLifecycle);
            Elements(w, c, v.corridorContent?.Assignments, floorId, item => item.FloorInstanceId,
                W_Gameplay_DungeonSpatial_CorridorContentAssignment);
            Elements(w, c, v.sharedBranchKnowledge?.Records, floorId, item => item.FloorInstanceId,
                W_Gameplay_DungeonSpatial_BranchKnowledgeRecord);
            Elements(w, c, v.sharedFloorKnowledge?.Records, floorId, item => item.FloorInstanceId,
                W_Gameplay_DungeonSpatial_FloorKnowledgeRecord);
        }

        private static void Elements<T>(FineCodecWriter w, FineCodecCapture c, T[] values, string floorId,
            Func<T, string> floorOf, Action<FineCodecWriter, FineCodecCapture, T> write)
        {
            var mine = (values ?? Array.Empty<T>()).Where(item => item != null && floorOf(item) == floorId).ToArray();
            w.Count(mine.Length, c.ArrayElements);
            foreach (var item in mine) write(w, c, item);
        }

        // Presence byte only, after proving the elements are grouped by floor in the member's floor order
        // and that every element belongs to a floor of this runtime.
        private static void Split<T>(FineCodecWriter w, FineCodecCapture c, T[] values, FloorKey[] floors,
            Func<T, string> floorOf, bool byIndex) where T : class
        {
            if (!c.Enter(w, values, typeof(T[]))) return;
            if (values.Length > c.ArrayElements) throw new FineCodecException(FineCodec.InvalidReason);
            var order = (byIndex ? floors.OrderBy(f => f.Index).Select(f => f.Id)
                : floors.Select(f => f.Id).OrderBy(id => id, StringComparer.Ordinal)).ToList();
            var runs = new List<string>();
            foreach (var item in values)
            {
                if (item == null || item.GetType() != typeof(T)) throw new FineCodecException(FineCodec.TypeMismatchReason);
                string id = floorOf(item);
                if (id == null || !order.Contains(id)) throw new FineCodecException(FineCodec.InvalidReason);
                if (runs.Count == 0 || runs[runs.Count - 1] != id) runs.Add(id);
            }
            if (runs.Distinct(StringComparer.Ordinal).Count() != runs.Count ||
                !runs.SequenceEqual(order.Where(runs.Contains))) throw new FineCodecException(FineCodec.NoncanonicalReason);
        }

        // ---- Restore ---------------------------------------------------------------------------

        internal static GlobalPart ReadGlobal(FineCodecReader r, FineCodecBounds b)
        {
            var part = new GlobalPart();
            if (!r.Presence()) throw new FineCodecException(FineCodec.InvalidReason);
            var v = new SaveData();
            part.Value = v;
            v.saveVersion = r.I32();
            v.contentVersion = r.String(b.StringBytes);
            v.createdUtcUnix = r.I64();
            v.lastSavedUtcUnix = r.I64();
            v.lastPausedUtcUnix = r.I64();
            v.lastResumedUtcUnix = r.I64();
            v.totalTicks = r.I64();
            v.lastKnownAppState = r.String(b.StringBytes);
            v.dungeonLayout = R_Gameplay_DungeonLayout_DungeonLayoutState(r, b);
            v.mvpDungeonPlacements = R_Gameplay_MvpDungeonPlacements_MvpDungeonPlacementState(r, b);
            v.mvpDungeonFloorLayout = R_Gameplay_MvpDungeonPlacements_MvpDungeonFloorLayoutState(r, b);
            v.mvpRoomSlotAssignments = R_Gameplay_MvpDungeonPlacements_MvpRoomSlotAssignmentCollection(r, b);
            if (r.Presence())
            {
                var state = new DetachedCanonicalSpatialSaveState();
                state.Authority = R_Gameplay_DungeonSpatial_CanonicalSpatialAuthorityMarker(r, b);
                part.Floors = r.Presence();
                if (r.Presence())
                {
                    var lifecycle = new StructuralLifecycleAndOwnershipState();
                    part.Lifecycle = r.Presence();
                    if (r.Presence())
                    {
                        int n = r.Count(b.ArrayElements, 1);
                        var returned = FineCodecCapture.NewArray<ReturnedStructuralContent>(n);
                        for (int i = 0; i < n; i++) returned[i] = R_Gameplay_DungeonSpatial_ReturnedStructuralContent(r, b);
                        lifecycle.ReturnedContents = returned;
                    }
                    state.LifecycleAndOwnership = lifecycle;
                }
                v.validatedCanonicalSpatialState = state;
            }
            if (r.Presence()) { v.corridorContent = new CorridorContentAuthority(); part.Corridor = r.Presence(); }
            if (r.Presence()) { v.sharedBranchKnowledge = new SharedBranchKnowledgeAuthority(); part.Branch = r.Presence(); }
            if (r.Presence()) { v.sharedFloorKnowledge = new SharedFloorKnowledgeAuthority(); part.Knowledge = r.Presence(); }
            v.mvpSelectedRoomSlotIndex = r.I32();
            v.structureRuntime = R_Gameplay_Structures_StructureRuntimeState(r, b);
            if (r.Presence())
            {
                v.runHistory = new RunHistoryState { NextRunSequence = r.I32() };
                part.LatestIsLast = r.Presence();
                if (!part.LatestIsLast) v.runHistory.LatestOutcome = R_RunOutcomeRecord(r, b);
                part.History = r.Presence();
            }
            v.researchPending = R_ResearchPendingState(r, b);
            v.researchProgress = R_ResearchProgressState(r, b);
            v.researchBlueprint = R_ActiveResearchSlot(r, b);
            v.completedResearch = R_CompletedResearchState(r, b);
            v.completedObjectives = R_CompletedObjectiveState(r, b);
            v.lastOfflineSummary = R_OfflineSummary(r, b);
            if (r.Presence())
            {
                int n = r.Count(b.ArrayElements, 1);
                var flags = FineCodecCapture.NewArray<string>(n);
                for (int i = 0; i < n; i++) flags[i] = r.String(b.StringBytes);
                v.integrityFlags = flags;
            }
            return part;
        }

        internal static FloorPart ReadFloor(FineCodecReader r, FineCodecBounds b)
        {
            var part = new FloorPart { Floor = R_Gameplay_DungeonSpatial_SavedSpatialFloor(r, b) };
            if (part.Floor == null || string.IsNullOrEmpty(part.Floor.FloorInstanceId)) throw new FineCodecException(FineCodec.InvalidReason);
            part.Lifecycle = ReadElements(r, b, R_Gameplay_DungeonSpatial_FloorStructuralIdentityLifecycle);
            part.Corridor = ReadElements(r, b, R_Gameplay_DungeonSpatial_CorridorContentAssignment);
            part.Branch = ReadElements(r, b, R_Gameplay_DungeonSpatial_BranchKnowledgeRecord);
            part.Knowledge = ReadElements(r, b, R_Gameplay_DungeonSpatial_FloorKnowledgeRecord);
            string id = part.Floor.FloorInstanceId;
            if (part.Lifecycle.Any(x => x?.FloorInstanceId != id) || part.Corridor.Any(x => x?.FloorInstanceId != id) ||
                part.Branch.Any(x => x?.FloorInstanceId != id) || part.Knowledge.Any(x => x?.FloorInstanceId != id))
                throw new FineCodecException(FineCodec.InvalidReason);
            return part;
        }

        private static T[] ReadElements<T>(FineCodecReader r, FineCodecBounds b, Func<FineCodecReader, FineCodecBounds, T> read)
        {
            int n = r.Count(b.ArrayElements, 1);
            var result = FineCodecCapture.NewArray<T>(n);
            for (int i = 0; i < n; i++) result[i] = read(r, b);
            return result;
        }

        // The exact inverse of the split. Floors arrive in floor-index (page) order.
        internal static SaveData Join(GlobalPart global, IReadOnlyList<FloorPart> floors, RunOutcomeRecord[] history, FineCodecBounds b)
        {
            var v = global?.Value ?? throw new FineCodecException(FineCodec.InvalidReason);
            if (floors == null) throw new FineCodecException(FineCodec.InvalidReason);
            var state = v.validatedCanonicalSpatialState;
            if (!global.Floors && floors.Count != 0 || global.Floors && state == null ||
                state?.LifecycleAndOwnership == null && global.Lifecycle || v.corridorContent == null && global.Corridor ||
                v.sharedBranchKnowledge == null && global.Branch || v.sharedFloorKnowledge == null && global.Knowledge)
                throw new FineCodecException(FineCodec.InvalidReason);
            for (int i = 1; i < floors.Count; i++)
                if (floors[i - 1].Floor.FloorIndex >= floors[i].Floor.FloorIndex) throw new FineCodecException(FineCodec.InvalidReason);
            var byId = floors.OrderBy(f => f.Floor.FloorInstanceId, StringComparer.Ordinal).ToArray();
            T[] Gather<T>(bool present, IEnumerable<FloorPart> order, Func<FloorPart, T[]> select)
            {
                var all = order.SelectMany(select).ToArray();
                if (!present && all.Length != 0 || all.Length > b.ArrayElements) throw new FineCodecException(FineCodec.InvalidReason);
                return present ? all : null;
            }
            if (state != null)
            {
                state.Floors = global.Floors ? floors.Select(f => f.Floor).ToArray() : null;
                if (state.LifecycleAndOwnership != null)
                    state.LifecycleAndOwnership.Floors = Gather(global.Lifecycle, byId, f => f.Lifecycle);
                else if (floors.Any(f => f.Lifecycle.Length != 0)) throw new FineCodecException(FineCodec.InvalidReason);
            }
            if (v.corridorContent != null) v.corridorContent.Assignments = Gather(global.Corridor, byId, f => f.Corridor);
            else if (floors.Any(f => f.Corridor.Length != 0)) throw new FineCodecException(FineCodec.InvalidReason);
            if (v.sharedBranchKnowledge != null) v.sharedBranchKnowledge.Records = Gather(global.Branch, byId, f => f.Branch);
            else if (floors.Any(f => f.Branch.Length != 0)) throw new FineCodecException(FineCodec.InvalidReason);
            if (v.sharedFloorKnowledge != null) v.sharedFloorKnowledge.Records = Gather(global.Knowledge, byId, f => f.Knowledge);
            else if (floors.Any(f => f.Knowledge.Length != 0)) throw new FineCodecException(FineCodec.InvalidReason);
            if (v.runHistory != null)
            {
                if (!global.History && history != null || global.History && history == null) throw new FineCodecException(FineCodec.InvalidReason);
                v.runHistory.RecentOutcomes = history;
                if (global.LatestIsLast) v.runHistory.LatestOutcome = FineCodecCapture.ReadLastAlias(history);
            }
            else if (history != null) throw new FineCodecException(FineCodec.InvalidReason);
            v.canonicalSpatialAuthority = state?.Authority;
            v.spatialFloors = state?.Floors;
            return v;
        }
    }
}
