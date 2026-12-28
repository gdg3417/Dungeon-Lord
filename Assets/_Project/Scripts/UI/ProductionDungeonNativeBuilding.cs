using System;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine.UIElements;

namespace DungeonBuilder.M0
{
    // Rooms and hallways in native play. The screens, the steps and the rules are those of the current game. The steps go into
    // the same draft as changes of monsters, traps and loot, and the running dungeon says what the whole draft would do.
    public sealed partial class ProductionDungeonController
    {
        private string buildingObstacle;

        /// <summary>The native editor shows monsters, traps and loot. Otherwise <see cref="IsEditing"/>: rooms and hallways.</summary>
        private bool EditsFineContents => fineRoomEditor != null && !IsEditing;

        private void InitializeNativeBuilding()
        {
            Button("undoBuilding", UndoBuilding);
            Button("removeRoom", ReviewRoomRemoval);
#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
            if (IsNative) AddPreviewManaButton();
#endif
        }

        private bool OpenNativeBuilding()
        {
            if (IsEditing) return true;
            if (fineRoomEditor == null || fineRoomEditor.Saving != null || fineRoomEditor.Unreadable || Live?.Status != FineLiveDungeon.State.Running) return false;
            string room = fineRoom;
            CloseSheet();
            ClearFineSelection();
            if (!ReplayBuilding()) return false;
            if (room != null && DraftSelectedFloor()?.Layout.Rooms.Any(item => item.RoomInstanceId == room) == true) selectedRoomId = room;
            if (selectedRoomId != null) OpenSheet();
            feedback = null;
            RebuildFloor(false); Present();
            if (selectedRoomId != null) world.SelectRoomFootprint(selectedRoomId);
            return true;
        }

        // The building steps of the draft on the dungeon as it is now, ready for one more.
        private bool ReplayBuilding()
        {
            try
            {
                draft = TransactionalDungeonDraft.Replay(fineRoomEditor.BuildingSteps, root.Save.validatedCanonicalSpatialState,
                    draftContext, fineRoomEditor.BuildingStore());
                return true;
            }
            catch (InvalidDataException error)
            {
                draft = null; feedback = error.Message; Present();
                return false;
            }
        }

        // Back to monsters, traps and loot. They need rooms that are finished.
        private bool CloseNativeBuilding(string category)
        {
            if (fineRoomEditor.Calculating || UnfinishedGeometry || !fineRoomEditor.IsComplete)
            {
                feedback = UnfinishedGeometry ? "ui.dungeon.route.finish_edit_first" : fineRoomEditor.Obstacle ?? "ui.dungeon.fine.finish_rooms";
                Present();
                return false;
            }
            string room = selectedRoomId;
            draft = null; buildingObstacle = null;
            CloseSheet(); ClearFineSelection();
            fineRoom = room; fineCategory = room == null ? null : category;
            feedback = room == null ? "ui.dungeon.fine.select_room" : "ui.dungeon.fine.choose";
            RebuildFloor(false); Present();
            return true;
        }

        // A step that could not be written is not in the draft: what is on disk is shown again.
        private void KeepBuildingDraft()
        {
            if (!IsEditing || draft.Durability == DraftDurability.Acknowledged || draft.Durability == DraftDurability.Pending) return;
            string reason = fineRoomEditor.Reason ?? draft.Reason;
            CloseSheet();
            draft = null;
            if (!fineRoomEditor.Unreadable) ReplayBuilding();
            feedback = reason;
            RebuildFloor(false); Present();
        }

        private void PresentBuildingAnswer()
        {
            string shown = buildingObstacle;
            // The building screens already say it themselves while a room waits for its hallway.
            buildingObstacle = draft.IsStructurallyValid && corridorRenovationBlocker == null ? fineRoomEditor.Obstacle : null;
            if (buildingObstacle != null) feedback = buildingObstacle;
            else if (feedback != null && feedback == shown) feedback = null;
        }

        private void UndoBuilding()
        {
            if (!IsEditing || draft.Durability != DraftDurability.Acknowledged || fineRoomEditor.Changes.Count == 0) return;
            bool undone = fineRoomEditor.Undo();
            string reason = fineRoomEditor.Reason;
            CloseSheet();
            draft = null; buildingObstacle = null;
            if (!fineRoomEditor.Unreadable && !ReplayBuilding()) return;
            feedback = undone ? "ui.dungeon.fine.undone" : reason;
            RebuildFloor(false); Present();
        }

        // A new order of the rooms: a hallway that left the one room or reached the other one goes first, as its own step.
        private bool FreeForConnection(string from, string to)
        {
            foreach (string edge in DraftSelectedFloor().Layout.Edges.Where(item => item.Classification == RouteClassification.Required &&
                (item.SourceNodeId == from || item.DestinationNodeId == to)).Select(item => item.EdgeId).ToArray())
            {
                if (!root.SaveService.AcceptRenovation(root.Save, draft, new StructuralRouteRenovation {
                    Kind = StructuralRouteRenovationKind.Disconnect, FloorInstanceId = selectedFloor, TargetId = edge }, out string reason) ||
                    !draft.FlushNext()) { feedback = reason ?? draft.Reason; return false; }
            }
            RebuildFloor(false);
            return true;
        }

        private void ReviewRoomRemoval()
        {
            var floor = DraftSelectedFloor();
            if (!CanRelocateStructures || floor?.Layout.Rooms.Any(item => item.RoomInstanceId == selectedRoomId) != true) return;
            var node = floor.Layout.Nodes.Single(item => item.RoomInstanceId == selectedRoomId);
            var intent = new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.RemoveRoom, FloorInstanceId = selectedFloor, TargetId = selectedRoomId };
            var preview = root.SaveService.PreviewRenovation(root.Save, draft, intent, out var quote);
            if (!preview.IsValid) { feedback = preview.Reason; Present(); return; }
            // The player goes on from the room before it.
            string before = floor.Layout.Edges.FirstOrDefault(edge => edge.Classification == RouteClassification.Required && edge.DestinationNodeId == node.NodeId)?.SourceNodeId;
            int contents = floor.RoomContents.Assignments.Count(item => item.RoomInstanceId == selectedRoomId);
            ShowModal("ui.dungeon.route.remove_room_confirm", () => { EnterRenovation(); ApplyRenovation(intent, before); }, "ui.dungeon.route.remove_room");
            var text = document.rootVisualElement.Q<Label>("modalText");
            if (contents > 0) text.text += "\n" + Format("ui.dungeon.route.remove_room_contents", contents);
            if (quote != null) text.text += "\n" + StructuralEconomyPresenter.Present(quote, Text, root.PassiveManaPerHourForPresentation);
        }

        private void PresentNativeBuilding(VisualElement ui)
        {
            bool open = fineRoomEditor != null, editable = open && fineRoomEditor.Saving == null && !fineRoomEditor.Unreadable;
            ui.Q("roomsCategory").style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("roomsCategory").SetEnabled(editable);
            if (EditsFineContents)
            {
                ui.Q("renovateRoutes").style.display = DisplayStyle.Flex;
                ui.Q<Button>("renovateRoutes").SetEnabled(editable);
            }
            if (!IsEditing) return;
            ui.Q<Label>("mode").text = Text("ui.dungeon.edit_mode");
            foreach (string name in new[] { "monstersCategory", "trapsCategory", "lootCategory" })
            {
                ui.Q<Button>(name).SetEnabled(fineRoomEditor.IsComplete && !UnfinishedGeometry);
                ui.Q<Button>(name).tooltip = Text(fineRoomEditor.IsComplete ? "ui.dungeon.fine.choose" : "ui.dungeon.fine.finish_rooms");
            }
            ui.Q("removeRoom").style.display = selectedRoomId != null ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q("undoBuilding").style.display = fineRoomEditor.Changes.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("undoBuilding").SetEnabled(draft.Durability == DraftDurability.Acknowledged && !UnfinishedGeometry);
            if (buildingObstacle == null || !IsAuthoringRoute || UnfinishedGeometry || routeState.ClassListContains("route-problem")) return;
            routeState.text = NativeText(buildingObstacle);
            routeState.EnableInClassList("route-problem", true);
        }
    }
}
