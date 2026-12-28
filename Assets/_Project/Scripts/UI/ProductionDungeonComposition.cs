using System;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;
using UnityEngine.UIElements;

namespace DungeonBuilder.M0
{
    public sealed partial class ProductionDungeonController
    {
        private bool railCollapsed;
        private string selectedEdgeId;
        private Rect? interactionFocus;
        private ScrollView landscapeContext;
        private bool editActivityExpanded;
        private bool LandscapeEditing => (IsEditing || fineRoomEditor != null) && Screen.width > Screen.height;

        private void ArrangeEditWorkspace(VisualElement ui)
        {
            bool side = LandscapeEditing;
            var workspace = ui.Q("workspace");
            var map = ui.Q("mapArea");
            var contentActions = ui.Q("contentPlacementActions");
            var placementActions = ui.Q("placementActions");
            safe.EnableInClassList("working-sheet", side);
            workspace.style.display = side ? DisplayStyle.Flex : DisplayStyle.None;
            if (side)
            {
                if (map.parent != workspace) { workspace.Add(map); workspace.Add(bottom); }
                if (landscapeContext == null)
                {
                    landscapeContext = new ScrollView { name = "landscapeContext" };
                    landscapeContext.AddToClassList("landscape-edit-context");
                    landscapeContext.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                }
                if (landscapeContext.parent != bottom)
                {
                    var footer = ui.Q("sessionActions");
                    foreach (var child in bottom.Children().Where(child => child != footer && child != contentActions).ToArray())
                        landscapeContext.Add(child);
                    bottom.Insert(0, landscapeContext);
                    bottom.Insert(bottom.IndexOf(footer), placementActions);
                }
            }
            else
            {
                if (landscapeContext?.parent == bottom)
                {
                    foreach (var child in landscapeContext.Children().Where(child => child.name != "foregroundActivity").ToArray())
                        bottom.Insert(bottom.IndexOf(landscapeContext), child);
                    bottom.Insert(bottom.IndexOf(ui.Q("inspectionActions")), contentActions);
                    ui.Q("placementContext").Q(className: "placement-controls").Add(placementActions);
                    editActivityExpanded = false;
                    PlaceForegroundActivity(safe.ClassListContains("compact-hud"), false);
                    landscapeContext.RemoveFromHierarchy();
                }
                if (map.parent != safe)
                {
                    int index = safe.IndexOf(workspace);
                    safe.Insert(index, map);
                    safe.Insert(index + 1, bottom);
                }
            }
            ui.Q<Button>("editActivity").style.display = side ? DisplayStyle.Flex : DisplayStyle.None;
        }
        private void ArrangeCatalog(ScrollView catalog)
        {
            catalog.mode = LandscapeEditing ? ScrollViewMode.Vertical : ScrollViewMode.Horizontal;
            catalog.horizontalScrollerVisibility = LandscapeEditing ? ScrollerVisibility.Hidden : ScrollerVisibility.Auto;
            catalog.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        }

        public bool DetailsCollapsed => detailsCollapsed;
        public bool FloorRailCollapsed => railCollapsed;
        public string SelectedFloorInstanceId => selectedFloor;
        public RoomContentAssignment SelectedContent => selected;
        public DungeonViewport Viewport => viewport;
        public void FitFloor()
        {
            if (!initialized || !HasCanonicalRuntime()) return;
            autoFit=true; interactionFocus=null; viewport.Reset(); ApplyCamera();
        }
        public void FocusRoom()
        {
            if (!initialized || !HasCanonicalRuntime()) return;
            string id=selectedRoomId ?? selected?.RoomInstanceId;
            if(id==null || !world.TryRoomBounds(id,out var bounds)) return;
            FocusInteraction(bounds);
        }
        private void FocusInteraction(Rect bounds)
        {
            interactionFocus=bounds; autoFit=false; viewport.Focus(bounds); ApplyCamera();
        }
        public void ToggleFloorRail()
        {
            if(!initialized || !HasCanonicalRuntime()) return;
            railCollapsed=!railCollapsed; safe.EnableInClassList("rail-collapsed",railCollapsed);
            var toggle=document.rootVisualElement.Q<Button>("collapseFloors");
            toggle.text=Text(railCollapsed ? "ui.dungeon.floors.compact" : "ui.dungeon.floors.collapse");
            toggle.tooltip=Text(railCollapsed ? "ui.dungeon.floors.expand" : "ui.dungeon.floors.collapse");
        }
        private string Lifecycle(SavedSpatialFloor floor) => Text(floor.ActivationState==FloorActivationState.Active ?
            "ui.dungeon.floor.active" : "ui.dungeon.floor.inactive");
        private void PresentFloorRail()
        {
            var list=document.rootVisualElement.Q("floors");
            // Floor controls retain identity through presentation refreshes; rebuild only when topology changes.
            var ordered=renderState.Floors.OrderBy(f=>f.FloorIndex).ThenBy(f=>f.FloorInstanceId,StringComparer.Ordinal).ToArray();
            if(list.childCount!=ordered.Length || ordered.Where((f,i)=>list[i].userData as string !=f.FloorInstanceId).Any())
            {
                list.Clear();
                foreach(var floor in ordered)
                {
                    string id=floor.FloorInstanceId;
                    var button=new Button(()=>SelectFloor(id)) { userData=id };
                    button.AddToClassList("floor-button"); list.Add(button);
                }
            }
            for(int i=0;i<ordered.Length;i++)
            {
                var floor=ordered[i]; var button=(Button)list[i];
                bool blocked=draft?.InvalidMovements.Any(v=>v.FloorInstanceId==floor.FloorInstanceId)==true ||
                    draft?.InvalidConstructions.Any(v=>v.Request.FloorInstanceId==floor.FloorInstanceId)==true;
                button.text=Format("ui.dungeon.floor",floor.FloorIndex+1)+"\n"+Lifecycle(floor)+
                    (draft?.FloorChanged(floor.FloorInstanceId)==true ? Text("ui.dungeon.floor_changed") : string.Empty)+
                    (blocked ? Text("ui.dungeon.floor.blocked") : string.Empty);
                button.EnableInClassList("selected-floor",floor.FloorInstanceId==selectedFloor);
                button.EnableInClassList("floor-blocked",blocked);
                var party = root?.ForegroundActivity?.Parties.SingleOrDefault(p => p.FloorId == floor.FloorInstanceId);
                button.EnableInClassList("floor-party-active", party != null);
                button.EnableInClassList("floor-party-waiting", party?.Waiting == true);
                button.tooltip = party == null ? string.Empty : party.Waiting ? Text("ui.living.waiting") : Text("ui.living.active");
            }
        }
        private void PresentComposition()
        {
            var ui=document.rootVisualElement;
            bool inspecting=selected!=null || selectedRoomId!=null || selectedEdgeId!=null || selectedFixedId!=null;
            safe.EnableInClassList("editing",IsEditing);
            bool landscape = Screen.width > Screen.height;
            bool managingRoomContent = contentCategory != null && ContextRoomId != null;
            bool shortLandscape = landscape &&
                Screen.safeArea.height / document.panelSettings.scale < presentationPolicy.ReferenceShortSide;
            bool compactRoomContent = IsEditing && shortLandscape &&
                (managingRoomContent || selected != null && draft.HasContentIntent);
            safe.EnableInClassList("compact-content-hud", IsPlacingContent || reassigning != null || compactRoomContent);
            ArrangeEditWorkspace(ui);
            safe.EnableInClassList("normal-mode",!IsEditing);
            safe.EnableInClassList("details-collapsed",detailsCollapsed);
            safe.EnableInClassList("blocked-state",IsEditing && (!draft.IsStructurallyValid || draft.Durability!=DraftDurability.Acknowledged));
            ui.Q<Label>("sheetTitle").text=pickingMove && movingStructureLabel != null ? movingStructureLabel : Text(IsEditing && contentCategory != null && ContextRoomId != null ? ContentHeadingKey :
                IsAuthoringRoute ? "ui.dungeon.route.dock_title" :
                IsConstructing ? "ui.dungeon.sheet.placement" : inspecting ? "ui.dungeon.sheet.inspection" :
                IsEditing ? "ui.dungeon.sheet.edit" : "ui.dungeon.floor_summary");
            ui.Q("floorSummary").style.display=!IsEditing && !inspecting ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q("inspectionActions").style.display=inspecting && !IsAuthoringRoute && !moveMode && !IsPlacingContent &&
                reassigning == null && corridorIntent == null ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("move").style.display=IsEditing && selectedEdgeId==null && contentCategory==null ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("focusRoom").SetEnabled(world.TryRoomBounds(selectedRoomId ?? selected?.RoomInstanceId,out _));
            foreach(string id in new[] {"monstersCategory","trapsCategory","lootCategory"})
            {
                ui.Q<Button>(id).SetEnabled(IsEditing && ContextRoomId != null && draft.Durability != DraftDurability.Unknown);
                ui.Q<Button>(id).tooltip=Text(ContextRoomId == null ? "ui.dungeon.content.room_required" : "ui.dungeon.content.choose");
            }
            if(!IsEditing) status.style.display=feedback==null ? DisplayStyle.None : DisplayStyle.Flex;
            PresentFloorRail();
            var floor=renderState.Floors.SingleOrDefault(f=>f.FloorInstanceId==selectedFloor);
            if(floor==null)
            {
                ui.Q<Label>("floorName").text=Text("ui.dungeon.empty.title");
                ui.Q<Label>("floorInfo").text=Text("ui.dungeon.first_room.empty"); return;
            }
            var catalog=draftContext.Production.Catalog;
            var definition=catalog.Floors.Single(f=>f.FloorDefinitionId==floor.FloorDefinitionId);
            var result=FloorLayoutValidator.Validate(floor.Layout,definition,catalog.Rooms,catalog.Corridors,
                new SpatialValidationWorkloadLimits(draftContext.Limits.Canonical.Spatial.MaximumMaterializedTiles),
                floor.FixedStructures,catalog.FixedStructures,FloorLayoutValidationMode.ActivationValid);
            ui.Q<Label>("floorName").text=Format("ui.dungeon.floor",floor.FloorIndex+1);
            ui.Q<Label>("floorInfo").text=floor.Layout.Rooms.Length==0 ? Lifecycle(floor)+(IsNative && floorManagementOpen ? string.Empty :
                    "\n"+Text(IsNative ? "ui.dungeon.floors.empty_floor" : "ui.dungeon.construction.empty_floor")) :
                Format(Screen.width > Screen.height ? "ui.dungeon.floor.info_landscape" : "ui.dungeon.floor.info",Lifecycle(floor),floor.Layout.Rooms.Length,Text(result.IsValid ? "ui.dungeon.layout.ready" : "ui.dungeon.layout.blocked"),
                    result.Capacity.UsedFloorSpaceCapacity,result.Capacity.RemainingFloorSpaceCapacity);
            if(!inspecting) return;
            if(selectedEdgeId!=null)
            {
                var edge=floor.Layout.Edges.Single(e=>e.EdgeId==selectedEdgeId);
                ui.Q<Label>("inspectionInfo").text=Format("ui.dungeon.corridor.info",edge.CorridorTiles.Length,
                    Text(edge.Classification==RouteClassification.Required ? "ui.dungeon.route.required" : "ui.dungeon.route.optional"));
                return;
            }
            if (selectedFixedId != null)
            {
                ui.Q<Label>("inspectionInfo").text = Text("ui.dungeon.route.structure_move_hint");
                return;
            }
            var room=floor.Layout.Rooms.Single(r=>r.RoomInstanceId==(selectedRoomId ?? selected.RoomInstanceId));
            var roomDefinition=catalog.Rooms.Single(r=>r.RoomDefinitionId==room.RoomDefinitionId);
            var contents=floor.RoomContents.Assignments.Where(a=>a.RoomInstanceId==room.RoomInstanceId).ToArray();
            ui.Q<Label>("inspectionInfo").text=selected==null ? Format("ui.dungeon.room.info",
                contents.Count(a=>a.CategoryId==CanonicalSpatialSaveContracts.MonsterCategoryId),roomDefinition.MonsterCapacity,
                contents.Count(a=>a.CategoryId==CanonicalSpatialSaveContracts.TrapCategoryId),roomDefinition.TrapCapacity,
                contents.Count(a=>a.CategoryId==CanonicalSpatialSaveContracts.LootNodeCategoryId),roomDefinition.LootCapacity) :
                Format("ui.dungeon.content.info",Format("ui.dungeon.room_selected", RoomName(roomDefinition),
                    Array.FindIndex(floor.Layout.Rooms, r => r.RoomInstanceId == room.RoomInstanceId) + 1));
            var continuity = MonsterInspectionState();
            if (continuity != null)
                foreach (var assignment in contents.Where(a => a.CategoryId == CanonicalSpatialSaveContracts.MonsterCategoryId &&
                    (selected == null || a.AssignmentId == selected.AssignmentId)))
                {
                    var monster = continuity.Inspect().SingleOrDefault(m => m.AssignmentId == assignment.AssignmentId);
                    if (monster != null) ui.Q<Label>("inspectionInfo").text += "\n" + ContentName(assignment.OptionId) + " " +
                        ProductionDungeonPresenter.MonsterState(monster, assignment.OptionId, recoveryPresentationRules, Text, Culture);
                }
        }
    }
}
