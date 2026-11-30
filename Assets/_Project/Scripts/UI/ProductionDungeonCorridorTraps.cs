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

        private void RefreshCorridorContent()
        {
            displayedCorridor = root.Save.corridorContent;
            displayedApparatus = root.Save.trapApparatus;
            var committed = root.Save.corridorContent?.Assignments ?? Array.Empty<CorridorContentAssignment>();
            if (IsEditing && (draft.HasCorridorTrapIntent || draft.HasRouteRenovation))
            {
                corridorContents = root.SaveService.PreviewCorridorTrapDraft(root.Save, draft, null, out _, out string reason);
                if (reason != null) corridorContents = committed;
            }
            else corridorContents = committed;
            world.PresentCorridorContents(corridorContents, root.Save.trapApparatus);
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
            feedback = "ui.dungeon.corridor.trap_tile";
            world.SelectCorridorFootprint(selectedEdgeId);
            Present();
        }

        private void PreviewCorridorTrap(TileCoordinate cell)
        {
            var target = world.SelectCorridor(cell);
            if (target == null || corridorIntent.Operation != CorridorTrapOperation.Move && target != selectedEdgeId)
            {
                corridorPreviewValid = false;
                feedback = CorridorContentMutationService.TileReason;
            }
            else
            {
                corridorIntent.EdgeId = target;
                corridorIntent.Tile = cell;
                corridorIntent.FloorInstanceId = selectedFloor;
                root.SaveService.PreviewCorridorTrapDraft(root.Save, draft, corridorIntent, out _, out var reason);
                corridorPreviewValid = reason == null;
                feedback = reason ?? "ui.dungeon.content.preview";
            }
            world.Preview(cell, corridorPreviewValid);
            Present();
        }

        private bool ConfirmCorridorTrap()
        {
            if (!corridorPreviewValid || !IsEditing) return false;
            if (!root.SaveService.AcceptCorridorTrapDraft(root.Save, draft, corridorIntent, out var reason))
            { feedback = reason; Present(); return false; }
            selectedEdgeId = corridorIntent.EdgeId;
            selectedCorridorTile = corridorIntent.Tile;
            ClearCorridorTrapPlacement(); world.ClearPreview(); RebuildFloor(false);
            OpenSheet();
            world.SelectCorridorFootprint(selectedEdgeId);
            feedback = "ui.dungeon.content.confirmed";
            Present(); return true;
        }

        private void PresentCorridorTraps()
        {
            var ui = document.rootVisualElement;
            var panel = ui.Q("corridorTrapPanel");
            var edge = SelectedPhysicalCorridor;
            bool visible = edge != null && root.TrapRestoration != null;
            panel.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) return;
            var selectedTrap = SelectedCorridorTrap;
            int used = corridorContents.Count(a => a.FloorInstanceId == selectedFloor && a.EdgeId == edge.EdgeId &&
                a.CategoryId == MvpDungeonPlacementIds.TrapCategoryId);
            int capacity = root.SaveService.CorridorTrapCapacity(root.Save, edge);
            ui.Q<Label>("corridorTrapCapacity").text = Format("ui.dungeon.corridor.trap_capacity", used, capacity);
            if (used >= capacity)
                ui.Q<Label>("corridorTrapCapacity").text += "\n" + Text("ui.dungeon.corridor.trap_capacity_full");
            ui.Q<Label>("corridorTrapDetails").text = selectedTrap == null ? string.Empty
                : ContentName(selectedTrap.OptionId) + "\n" + PresentTrapDetails(selectedTrap.AssignmentId, selectedTrap.OptionId);

            bool choosing = corridorChoice.HasValue;
            bool actions = IsEditing && !IsAuthoringRoute && corridorIntent == null && !choosing;
            ui.Q("corridorTrapActions").style.display = actions ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("addCorridorTrap").SetEnabled(used < capacity);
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
                foreach (var asset in draft.ReadModel.LifecycleAndOwnership.ReturnedContents.Where(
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
