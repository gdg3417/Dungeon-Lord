using System;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using UnityEngine.UIElements;

namespace DungeonBuilder.M0
{
    public sealed partial class ProductionDungeonController
    {
        private CorridorContentAssignment[] corridorContents = Array.Empty<CorridorContentAssignment>();
        private TileCoordinate? selectedCorridorTile;
        private string selectedFineCorridorAssignment;
        private CorridorTrapOperation? corridorChoice;
        private DungeonDraftCorridorTrap corridorIntent;
        private bool corridorPreviewValid;
        private CorridorContentAuthority displayedCorridor;
        private TrapApparatusState displayedApparatus;

        private FloorRouteEdge SelectedPhysicalCorridor => renderState?.Floors
            .SingleOrDefault(floor => floor.FloorInstanceId == selectedFloor)?.Layout.Edges
            .SingleOrDefault(edge => edge.EdgeId == selectedEdgeId && edge.ConnectionKind == FloorRouteConnectionKind.PhysicalCorridor);

        private CorridorContentAssignment SelectedCorridorTrap => selectedCorridorTile.HasValue
            ? corridorContents.SingleOrDefault(row => row.FloorInstanceId == selectedFloor && row.EdgeId == selectedEdgeId &&
                row.Tile.Equals(selectedCorridorTile.Value) && row.CategoryId == MvpDungeonPlacementIds.TrapCategoryId)
            : null;

        private void InitializeCorridorTraps()
        {
            Button("addCorridorTrap", () => BeginCorridorTrap(CorridorTrapOperation.Add));
            Button("moveCorridorTrap", () => BeginCorridorTrap(CorridorTrapOperation.Move));
            Button("replaceCorridorTrap", () => BeginCorridorTrap(CorridorTrapOperation.Replace));
            Button("retireCorridorTrap", () => BeginCorridorTrap(CorridorTrapOperation.Retire));
        }

        private void ClearCorridorTrapPlacement()
        {
            corridorChoice = null;
            corridorIntent = null;
            corridorPreviewValid = false;
        }

        private void RefreshCorridorContent(bool showMarkers = true)
        {
            displayedCorridor = root.Save.corridorContent;
            displayedApparatus = root.Save.trapApparatus;
            var committed = (fineRoomEditor != null ? fineRoomEditor.Corridors : root.Save.corridorContent)?.Assignments ?? Array.Empty<CorridorContentAssignment>();
            if (IsEditing && (draft.HasCorridorTrapIntent || draft.HasRouteRenovation))
            {
                corridorContents = root.SaveService.PreviewCorridorTrapDraft(root.Save, draft, null, out _, out string reason,
                    out var projectedLayout);
                if (reason != null) corridorContents = committed;
                else if (draft.HasTrapMovement) renderState = projectedLayout;
            }
            else corridorContents = committed;
            if (showMarkers) world.PresentCorridorContents(ShowsEnteredFloor ? entered.Corridors : corridorContents, root.Save.trapApparatus);
        }

        private void BeginCorridorTrap(CorridorTrapOperation operation)
        {
            var edge = SelectedPhysicalCorridor;
            if (!IsEditing || edge == null || root.TrapRestoration == null) return;
            var existing = SelectedCorridorTrap;
            if (operation != CorridorTrapOperation.Add && existing == null) return;
            ClearCorridorTrapPlacement();
            if (operation == CorridorTrapOperation.Retire)
            {
                var retire = new DungeonDraftCorridorTrap { Operation = operation, FloorInstanceId = selectedFloor,
                    AssignmentId = existing.AssignmentId };
                bool accepted = root.SaveService.AcceptCorridorTrapDraft(root.Save, draft, retire, out string reason);
                feedback = accepted ? "ui.dungeon.trap.pending_removal" : reason;
                if (accepted) RebuildFloor(false);
            }
            else if (operation == CorridorTrapOperation.Move)
                ChooseCorridorTrap(operation, null, existing.AssignmentId);
            else
                corridorChoice = operation;
            Present();
        }

        private void ChooseCorridorTrap(CorridorTrapOperation operation, string option, string assignment)
        {
            corridorChoice = null;
            corridorIntent = new DungeonDraftCorridorTrap
            {
                Operation = operation, FloorInstanceId = selectedFloor, EdgeId = selectedEdgeId,
                AssignmentId = assignment, OptionId = option
            };
            corridorPreviewValid = false;
            feedback = corridorIntent.IsMove ? "ui.dungeon.trap.move_tile" : "ui.dungeon.corridor.trap_tile";
            if (selectedEdgeId != null) world.SelectCorridorFootprint(selectedEdgeId);
            else if (selected != null) world.SelectRoomFootprint(selected.RoomInstanceId);
            Present();
        }

        private void PreviewCorridorTrap(TileCoordinate cell)
        {
            var target = world.SelectCorridor(cell);
            var tile = cell;
            bool isMove = corridorIntent.IsMove;
            bool toRoom = false;
            if (isMove && target == null)
            {
                target = world.SelectContentRoom(cell);
                toRoom = target != null && world.TryRoomLocal(target, cell, out tile);
                if (!toRoom) target = null;
            }
            if (target == null || !isMove && target != selectedEdgeId)
            {
                corridorPreviewValid = false;
                feedback = CorridorContentMutationService.TileReason;
            }
            else
            {
                if (isMove) corridorIntent.Operation = toRoom ? CorridorTrapOperation.MoveToRoom : CorridorTrapOperation.Move;
                corridorIntent.EdgeId = target;
                corridorIntent.Tile = tile;
                corridorIntent.FloorInstanceId = selectedFloor;
                root.SaveService.PreviewCorridorTrapDraft(root.Save, draft, corridorIntent, out _, out var reason);
                corridorPreviewValid = reason == null;
                feedback = reason == DetachedSpatialMigrationPreparer.CapacityReason ? "ui.dungeon.content.category_full" :
                    reason == DetachedCanonicalSpatialMutation.PositionInvalidReason ? "ui.dungeon.content.position_blocked" :
                    reason ?? "ui.dungeon.content.preview";
            }
            if (toRoom) world.PresentRoomPlacementGrid(target);
            else world.ClearRoomPlacementGrid();
            world.Preview(cell, corridorPreviewValid);
            Present();
        }

        private bool ConfirmCorridorTrap()
        {
            if (!corridorPreviewValid || !IsEditing) return false;
            if (!root.SaveService.AcceptCorridorTrapDraft(root.Save, draft, corridorIntent, out var reason))
            { feedback = reason; Present(); return false; }
            bool toRoom = corridorIntent.Operation == CorridorTrapOperation.MoveToRoom;
            string destination = corridorIntent.EdgeId;
            var tile = corridorIntent.Tile;
            selectedEdgeId = toRoom ? null : destination;
            selectedCorridorTile = toRoom ? (TileCoordinate?)null : tile;
            selected = null; selectedRoomId = null; selectedFixedId = null;
            ClearCorridorTrapPlacement(); world.ClearPreview(); RebuildFloor(false);
            if (toRoom)
            {
                selected = renderState.Floors.Single(floor => floor.FloorInstanceId == selectedFloor).RoomContents.Assignments
                    .Single(row => row.RoomInstanceId == destination && row.CategoryId == MvpDungeonPlacementIds.TrapCategoryId &&
                        row.RoomLocalPosition.Equals(tile));
                world.SelectContent(selected);
            }
            else world.SelectCorridorFootprint(selectedEdgeId);
            OpenSheet();
            feedback = "ui.dungeon.content.confirmed";
            Present(); return true;
        }

        // How many traps the hallway holds and may hold. When it is full: why, or which research gives another place.
        private string CorridorTrapCapacityText(FloorRouteEdge edge, bool tilesFull)
        {
            int used = corridorContents.Count(item => item.FloorInstanceId == selectedFloor && item.EdgeId == edge.EdgeId &&
                item.CategoryId == MvpDungeonPlacementIds.TrapCategoryId);
            int capacity = root.SaveService.CorridorTrapCapacity(root.Save, edge);
            string text = Format("ui.dungeon.corridor.trap_capacity", used, capacity);
            if (used < capacity && !tilesFull) return text;
            var next = root.SaveService.ResearchProjects?.NextCorridorTrapCapacityProject(edge.CorridorTiles.Distinct().Count(), root.Save.completedResearch);
            return text + "\n" + (tilesFull ? Text("ui.dungeon.corridor.trap_tiles_full") :
                next != null ? Format("ui.dungeon.corridor.trap_claim_capacity", Text(next.NameKey)) :
                Text("ui.dungeon.corridor.trap_capacity_full"));
        }

        private void PresentCorridorTraps()
        {
            var ui = document.rootVisualElement;
            var panel = ui.Q("corridorTrapPanel");
            var edge = SelectedPhysicalCorridor;
            bool visible = edge != null && root.TrapRestoration != null;
            panel.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) return;
            if (IsNative)
            {
                var selectedContent = corridorContents.SingleOrDefault(item => item.FloorInstanceId == selectedFloor &&
                    item.EdgeId == edge.EdgeId && item.AssignmentId == selectedFineCorridorAssignment);
                ui.Q<Label>("corridorTrapCapacity").text = CorridorTrapCapacityText(edge, false);
                ui.Q<Label>("corridorTrapDetails").text = selectedContent == null ? string.Empty :
                    ContentName(selectedContent.OptionId) + (selectedContent.CategoryId == MvpDungeonPlacementIds.TrapCategoryId
                        ? "\n" + PresentTrapDetails(selectedContent.AssignmentId, selectedContent.OptionId) : string.Empty);
                ui.Q("corridorTrapActions").style.display = DisplayStyle.None;
                ui.Q("corridorTrapChoices").GetFirstAncestorOfType<ScrollView>().style.display = DisplayStyle.None;
                return;
            }
            var selectedTrap = SelectedCorridorTrap;
            var onEdge = corridorContents.Where(a => a.FloorInstanceId == selectedFloor && a.EdgeId == edge.EdgeId).ToArray();
            int used = onEdge.Count(a => a.CategoryId == MvpDungeonPlacementIds.TrapCategoryId);
            int physicalLength = edge.CorridorTiles.Distinct().Count();
            bool tilesFull = onEdge.Length >= physicalLength;
            int capacity = root.SaveService.CorridorTrapCapacity(root.Save, edge);
            ui.Q<Label>("corridorTrapCapacity").text = CorridorTrapCapacityText(edge, tilesFull);
            ui.Q<Label>("corridorTrapDetails").text = selectedTrap == null ? string.Empty
                : ContentName(selectedTrap.OptionId) + "\n" + PresentTrapDetails(selectedTrap.AssignmentId, selectedTrap.OptionId);

            bool choosing = corridorChoice.HasValue;
            bool actions = IsEditing && !IsAuthoringRoute && corridorIntent == null && !choosing;
            ui.Q("corridorTrapActions").style.display = actions ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("addCorridorTrap").SetEnabled(used < capacity && !tilesFull);
            foreach (string action in new[] { "moveCorridorTrap", "replaceCorridorTrap", "retireCorridorTrap" })
                ui.Q<Button>(action).SetEnabled(selectedTrap != null);

            var choices = ui.Q("corridorTrapChoices");
            var catalog = choices.GetFirstAncestorOfType<ScrollView>();
            catalog.style.display = choosing ? DisplayStyle.Flex : DisplayStyle.None;
            choices.Clear();
            if (!choosing) return;
            ArrangeCatalog(catalog);
            var operation = corridorChoice.Value;
            if (operation == CorridorTrapOperation.Add)
                foreach (var asset in renderState.LifecycleAndOwnership.ReturnedContents.Where(
                    row => row.CategoryId == MvpDungeonPlacementIds.TrapCategoryId)
                    .OrderBy(row => row.Sequence).ThenBy(row => row.AssignmentId, StringComparer.Ordinal))
                {
                    string id = asset.AssignmentId;
                    choices.Add(new Button(() => ChooseCorridorTrap(CorridorTrapOperation.Redeploy, null, id)) {
                        text = ContentName(asset.OptionId) + "\n" + Text("ui.dungeon.trap.recovered"), userData = id
                    });
                }
            foreach (var effect in draftContext.Configuration.MvpPlacementEffects.Where(
                row => row.CategoryId == MvpDungeonPlacementIds.TrapCategoryId).OrderBy(row => row.OptionId, StringComparer.Ordinal))
            {
                string option = effect.OptionId;
                if (!root.SaveService.TryContentAcquisitionCost(effect.CategoryId, option, out double amount)) continue;
                choices.Add(new Button(() => ChooseCorridorTrap(operation, option, selectedTrap?.AssignmentId)) {
                    text = Format("ui.dungeon.corridor.trap_option", ContentName(option),
                        PlayerManaPresentationFormatter.FormatDiscreteAmount(amount, Culture)), userData = option
                });
            }
            choices.Add(new Button(() => { ClearCorridorTrapPlacement(); Present(); }) { text = Text("ui.dungeon.construction.cancel") });
        }
    }
}
