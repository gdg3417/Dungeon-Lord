using System;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;
using UnityEngine.UIElements;

namespace DungeonBuilder.M0
{
    public sealed partial class ProductionDungeonController
    {
        private StructuralConstructionRequest constructionRequest;
        private StructuralEditPreview constructionPreview;
        private StructuralEconomyPreview constructionEconomy;
        private string constructionIntentId;
        private bool detailsCollapsed;
        public bool IsConstructing => constructionRequest != null && IsEditing;
        public StructuralEditPreview ConstructionPreview => constructionPreview;
        private bool NeedsStarterSetup => renderState?.Floors.Length == 0 || renderState?.Floors.Any(f =>
            f.FloorInstanceId == selectedFloor && f.ActivationState == FloorActivationState.Active && f.Layout.Rooms.Length == 0) == true;

        private void InitializeConstruction()
        {
            Button("roomsCategory", OpenRooms);
            Button("keepInvalidPlacement", () => ConfirmConstructionPlacement());
            Button("cancelPlacement", CancelConstructionSelection);
            Button("collapseDetails", () => { detailsCollapsed = !detailsCollapsed; Present(); });
            document.rootVisualElement.Q("roomChoices").RegisterCallback<GeometryChangedEvent>(_ => PresentRoomBrowseHint());
            document.rootVisualElement.Q<ScrollView>("roomChoicesScroll").contentViewport.RegisterCallback<GeometryChangedEvent>(_ => PresentRoomBrowseHint());
        }
        private void PresentRoomBrowseHint()
        {
            var ui=document.rootVisualElement;
            var choices=ui.Q("roomChoices"); var viewport=ui.Q<ScrollView>("roomChoicesScroll").contentViewport;
            ui.Q("roomChoicesHint").style.display=IsEditing && constructionRequest==null && choices.worldBound.width>viewport.worldBound.width+1
                ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void OpenRooms()
        {
            if (EditsFineContents && !OpenNativeBuilding()) return;
            if (!HasCanonicalRuntime() || !IsEditing) return;
            CloseSheet(); detailsCollapsed = false; feedback = NeedsStarterSetup ? "ui.dungeon.construction.starter_required" : "ui.dungeon.construction.choose_room"; Present();
            if (IsNative) ShowRoomList();
        }

        private RoomSpatialDefinition[] ConstructionRooms()
        {
            var floor = renderState?.Floors.SingleOrDefault(f => f.FloorInstanceId == selectedFloor);
            var definition = root.ProductionSpatialContent.Catalog.Floors.SingleOrDefault(f => f.FloorDefinitionId == floor?.FloorDefinitionId);
            return root.ProductionSpatialContent.Catalog.Rooms.Where(r => definition?.AllowedRoomDefinitionIds.Contains(r.RoomDefinitionId) == true)
                .OrderBy(r => r.RoomDefinitionId, StringComparer.Ordinal).ToArray();
        }

        private string RoomName(RoomSpatialDefinition definition) => SpatialName(definition.LocalizationKey);

        private string SpatialName(string localizationKey)
        {
            var tables = root.ProductionSpatialContent.Languages;
            var language = tables.FirstOrDefault(t => t.language == root.Content.Strings?.language) ?? tables.Single(t => t.language == "en");
            return language.entries.FirstOrDefault(e => e.key == localizationKey)?.text ?? Text("ui.dungeon.unavailable");
        }

        public bool SelectConstructionRoom(string definitionId) => SelectConstructionRoom(definitionId, false);

        private bool SelectConstructionRoom(string definitionId, bool independent)
        {
            if (!HasCanonicalRuntime() || !IsEditing || draft.Durability == DraftDurability.Unknown) return false;
            var definition = ConstructionRooms().SingleOrDefault(r => r.RoomDefinitionId == definitionId);
            if (definition == null) return false;
            CloseSheet(); detailsCollapsed = true;
            independentRoomPlacement = independent;
            constructionIntentId = Guid.NewGuid().ToString("N");
            constructionRequest = new StructuralConstructionRequest { FloorInstanceId = selectedFloor, RoomDefinitionId = definitionId,
                Orientation = definition.AllowedOrientations.First(), TerminalConnectionPointId = definition.InferredConnectionPoints.First().ConnectionPointId };
            RefreshConstructionGuidance();
            Present();
            if (independent)
            {
                viewport.Configure(world.LegalBounds, viewport.ScreenRect, false);
                FocusInteraction(world.LegalBounds);
            }
            else FocusConstructionArea();
            return true;
        }

        private void FocusConstructionArea()
        {
            var floor=renderState.Floors.Single(f=>f.FloorInstanceId==selectedFloor);
            var rooms=floor.Layout.Rooms.Select(r=>world.TryRoomBounds(r.RoomInstanceId,out var bounds) ? bounds : default)
                .Where(b=>b.width>0 && b.height>0).ToArray();
            if(rooms.Length==0 || world.MoveGuidanceAnchors.Length==0) return;
            var current=rooms.OrderBy(b=>(b.center-viewport.Center).sqrMagnitude).First();
            var anchor=world.MoveGuidanceAnchors.OrderBy(c=>(new Vector2(c.X,c.Y)-current.center).sqrMagnitude).ThenBy(c=>c).First();
            var definition=ConstructionRooms().Single(r=>r.RoomDefinitionId==constructionRequest.RoomDefinitionId);
            if(!definition.TryResolveGrossTiles(anchor,constructionRequest.Orientation,
                new SpatialValidationWorkloadLimits(draftContext.Limits.Canonical.Spatial.MaximumMaterializedTiles),out var footprint)) return;
            FocusInteraction(Rect.MinMaxRect(Mathf.Min(current.xMin,footprint.OccupiedTiles.Min(c=>c.X)),
                Mathf.Min(current.yMin,footprint.OccupiedTiles.Min(c=>c.Y)),Mathf.Max(current.xMax,footprint.OccupiedTiles.Max(c=>c.X)+1),
                Mathf.Max(current.yMax,footprint.OccupiedTiles.Max(c=>c.Y)+1)));
        }

        public bool SelectConstructionOrientation(CardinalOrientation orientation)
        {
            if (!IsConstructing || !ConstructionRooms().Single(r => r.RoomDefinitionId == constructionRequest.RoomDefinitionId).AllowedOrientations.Contains(orientation)) return false;
            constructionRequest.Orientation = orientation; constructionPreview = null;
            if (PlacesRoomAutomatically) automaticOrientation = orientation;
            RefreshConstructionGuidance(); Present(); return true;
        }

        public bool SelectTerminalConnection(string pointId)
        {
            if (!IsConstructing || !ConstructionRooms().Single(r => r.RoomDefinitionId == constructionRequest.RoomDefinitionId).InferredConnectionPoints.Any(p => p.ConnectionPointId == pointId)) return false;
            constructionRequest.TerminalConnectionPointId = pointId; constructionPreview = null;
            RefreshConstructionGuidance(); Present(); return true;
        }

        private void RefreshConstructionGuidance()
        {
            constructionEconomy = null;
            world.ClearPreview();
            if (PlacesRoomAutomatically) { ProposeAutomaticRoom(); return; }
            if (independentRoomPlacement)
            {
                world.ClearMoveGuidance();
                feedback = "ui.dungeon.route.place_hint";
                return;
            }
            var guidance = StructuralEditService.GetConstructionGuidance(draft.ReadModel, constructionRequest, draftContext, floorPresentationLimits);
            world.PresentMoveGuidance(guidance.ValidAnchors);
            feedback = guidance.Reason ?? (guidance.ValidAnchors.Length == 0 ? NeedsStarterSetup ? "ui.dungeon.construction.starter_required" : "ui.dungeon.construction.none" : "ui.dungeon.construction.hint");
        }

        private void PreviewConstruction(TileCoordinate cell)
        {
            if (constructionPreview != null && constructionRequest.Anchor.Equals(cell)) return;
            constructionRequest.Anchor = cell;
            if (independentRoomPlacement)
            {
                constructionPreview = draft.PreviewIndependentPlacement(IndependentPlacementRequest());
                world.PresentConstructionPreview(constructionPreview);
                feedback = constructionPreview.ReasonCodes.FirstOrDefault() ?? "ui.dungeon.route.place_preview";
                Present();
                return;
            }
            constructionPreview = StructuralEditService.Preview(draft.ReadModel, constructionRequest, draftContext.Production,
                draftContext.Compatibility, draftContext.Configuration, draftContext.Limits.Canonical);
            if (constructionPreview.IsValid && !draftContext.Validate(constructionPreview.DetachedCandidate))
                constructionPreview = StructuralEditService.InvalidPreview(StructuralEditService.LayoutInvalidReason, constructionRequest);
            constructionEconomy = constructionPreview.IsValid ? root.SaveService.PreviewDungeonDraft(root.Save, draft, constructionPreview.DetachedCandidate) : null;
            world.PresentConstructionPreview(constructionPreview);
            feedback = constructionPreview.ReasonCodes.FirstOrDefault() ?? "ui.dungeon.construction.preview";
            Present();
        }

        private void PlaceConstructionAt(TileCoordinate cell)
        {
            if (draft.Durability != DraftDurability.Acknowledged)
            {
                feedback = draft.Reason;
                Present();
                return;
            }
            if (PlacesRoomAutomatically) { AimAutomaticRoom(cell); return; }
            PreviewConstruction(cell);
            if (constructionPreview.IsValid) ConfirmConstructionPlacement();
        }

        public bool ConfirmConstructionPlacement()
        {
            if (PlacesRoomAutomatically) return ConfirmAutomaticRoom();
            if (!HasCanonicalRuntime() || !IsConstructing || constructionPreview == null ||
                draft.Durability != DraftDurability.Acknowledged) return false;
            if (independentRoomPlacement) return ConfirmIndependentRoomPlacement();
            if (!draft.ConstructRoom(constructionIntentId, constructionRequest)) { feedback = draft.Reason; Present(); return false; }
            string intentId = constructionIntentId;
            bool invalid = draft.InvalidConstructions.Any(value => value.IntentId == intentId);
            ClearConstructionSelection(); RebuildFloor(false);
            feedback = invalid ? draft.StructuralReason : "ui.dungeon.construction.confirmed";
            Present(); return true;
        }

        private void CancelConstructionSelection()
        {
            if (!HasCanonicalRuntime()) return;
            if (IsEditing && draft.InvalidConstructions.Any(value => value.IntentId == constructionIntentId))
                if (!draft.CancelConstruction(constructionIntentId)) { feedback = draft.Reason; Present(); return; }
            ClearConstructionSelection(); RebuildFloor(false); feedback = "ui.dungeon.construction.choose_room"; Present();
        }

        private void ClearConstructionSelection()
        {
            constructionRequest = null; constructionPreview = null; constructionEconomy = null; constructionIntentId = null;
            independentRoomPlacement = false; draggingIndependentPlacement = false; relocatingDraftRoom = null;
            ClearAutomaticRoom();
            world?.ClearPreview(); world?.ClearMoveGuidance();
        }

        public bool CorrectConstruction(string intentId)
        {
            if (!HasCanonicalRuntime() || !IsEditing) return false;
            var intent = draft.InvalidConstructions.SingleOrDefault(value => value.IntentId == intentId);
            if (intent == null) return false;
            SelectFloor(intent.Request.FloorInstanceId); CloseSheet(); detailsCollapsed = false;
            constructionIntentId = intent.IntentId; constructionRequest = intent.Request;
            RefreshConstructionGuidance(); PreviewConstruction(constructionRequest.Anchor); return true;
        }

        private bool TrySelectInvalidConstruction(TileCoordinate cell)
        {
            foreach (var value in draft.InvalidConstructions.Where(v => v.Request.FloorInstanceId == selectedFloor))
            {
                var definition = root.ProductionSpatialContent.Catalog.Rooms.Single(r => r.RoomDefinitionId == value.Request.RoomDefinitionId);
                if (definition.TryResolveGrossTiles(value.Request.Anchor, value.Request.Orientation,
                    new SpatialValidationWorkloadLimits(draftContext.Limits.Canonical.Spatial.MaximumMaterializedTiles), out var footprint) && footprint.OccupiedTiles.Contains(cell))
                    return CorrectConstruction(value.IntentId);
            }
            return false;
        }

        private string OrientationName(CardinalOrientation orientation) => Text(orientation == CardinalOrientation.Zero ? "ui.structural.orientation.0" :
            orientation == CardinalOrientation.Ninety ? "ui.structural.orientation.1" : orientation == CardinalOrientation.OneEighty ? "ui.structural.orientation.2" : "ui.structural.orientation.3");

        private string DirectionName(CardinalOrientation facing) => Text(facing == CardinalOrientation.Zero ? "ui.structural.direction.0" :
            facing == CardinalOrientation.Ninety ? "ui.structural.direction.1" : facing == CardinalOrientation.OneEighty ? "ui.structural.direction.2" : "ui.structural.direction.3");

        private void PresentConstructionInformation()
        {
            var ui = document.rootVisualElement;
            var information = ui.Q<Label>("constructionInfo");
            var summary = ui.Q<Label>("constructionSummary");
            var affordability = ui.Q<Label>("constructionAffordability");
            summary.text = string.Empty;
            affordability.text = string.Empty;
            affordability.style.display = DisplayStyle.None;
            information.text = NeedsStarterSetup ? Text("ui.dungeon.construction.starter_required") : string.Empty;
            if (!IsConstructing) return;
            var definition = ConstructionRooms().Single(r => r.RoomDefinitionId == constructionRequest.RoomDefinitionId);
            string detailsPrefix = !detailsCollapsed && !LandscapeEditing ? string.Empty :
                Format("ui.dungeon.construction.selected_room", RoomName(definition));
            summary.text = detailsPrefix;
            information.text = Format("ui.dungeon.construction.properties", RoomName(definition), definition.GrossFootprint.Width,
                definition.GrossFootprint.Height, definition.MonsterCapacity, definition.TrapCapacity, definition.LootCapacity);
            if (PlacesRoomAutomatically) { PresentAutomaticInformation(information, summary); return; }
            if (constructionPreview?.IsValid != true) return;
            if (independentRoomPlacement)
            {
                summary.text += (detailsPrefix.Length == 0 ? string.Empty : "\n") + Format("ui.dungeon.route.floor_space", constructionPreview.ResultingUsedFloorSpace,
                    constructionPreview.ResultingUsedFloorSpace + constructionPreview.ResultingRemainingFloorSpace);
                return;
            }
            var price = constructionEconomy;
            if (price != null) root.SaveService.RefreshDraftPreviewBalance(price, root.Save.structureRuntime.ManaReserve);
            var floor = constructionPreview.DetachedCandidate.Floors.Single(f => f.FloorInstanceId == selectedFloor);
            string roomId = constructionPreview.Consequences.Single(c => c.Kind == StructuralChangeKind.RoomAdded).StableId;
            var node = floor.Layout.Nodes.Single(n => n.RoomInstanceId == roomId);
            var incoming = floor.Layout.Edges.Single(e => e.DestinationNodeId == node.NodeId);
            var source = floor.Layout.Nodes.Single(n => n.NodeId == incoming.SourceNodeId);
            var catalog = root.ProductionSpatialContent.Catalog;
            string sourceName = source.Kind == FloorRouteNodeKind.Room
                ? RoomName(catalog.Rooms.Single(r => r.RoomDefinitionId == floor.Layout.Rooms.Single(r => r.RoomInstanceId == source.RoomInstanceId).RoomDefinitionId))
                : SpatialName(catalog.FixedStructures.Single(s => s.Kind == FixedSpatialStructureKind.Entrance).LocalizationKey);
            information.text += "\n" + Format("ui.dungeon.construction.source", sourceName);
            information.text += "\n" + Format("ui.dungeon.construction.consequences", constructionPreview.IncomingConnectionTiles.Length,
                Text(constructionPreview.ConnectionKind == FloorRouteConnectionKind.DirectDoorway ? "ui.structural.connection.direct" : "ui.structural.connection.corridor"));
            information.text += "\n" + (price != null ? Text("ui.dungeon.construction.cost_scope") + "\n" +
                StructuralEconomyPresenter.Present(price, Text, root.PassiveManaPerHourForPresentation) : Text("ui.dungeon.construction.cost_blocked"));
            bool quoted = price != null && (price.Reason == null || price.Reason == StructuralEconomyService.InsufficientReason);
            summary.text += (detailsPrefix.Length == 0 ? string.Empty : "\n") + (quoted ? Format("ui.dungeon.construction.proposed_quote",
                StructuralEconomyPresenter.FormatTransactionAmount(price.Cost),
                StructuralEconomyPresenter.FormatTransactionAmount(price.ResultingMana)) : Text("ui.dungeon.construction.cost_blocked"));
            information.text += "\n" + Format("ui.dungeon.construction.route_summary", sourceName,
                Text(constructionPreview.ConnectionKind == FloorRouteConnectionKind.DirectDoorway ? "ui.structural.connection.direct" : "ui.structural.connection.corridor"),
                constructionPreview.IncomingConnectionTiles.Length);
            if (quoted && !price.IsAffordable)
            {
                affordability.text = Text("ui.dungeon.construction.unaffordable_draft");
                affordability.style.display = DisplayStyle.Flex;
            }
        }

        private void PresentConstruction()
        {
            var ui = document.rootVisualElement;
            safe.EnableInClassList("constructing", IsConstructing);
            PlaceDevelopmentAction();
            ui.Q("placementContext").style.display = IsConstructing ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q("placementActions").style.display = IsConstructing ? DisplayStyle.Flex : DisplayStyle.None;
            bool compactPreview = IsConstructing && constructionPreview?.IsValid == true && draft.Durability == DraftDurability.Acknowledged;
            bool redundantNormalStatus = !IsEditing && (feedback == null || feedback == "ui.dungeon.committed" || feedback == "ui.dungeon.discarded");
            status.style.display = IsAuthoringRoute || compactPreview || redundantNormalStatus ? DisplayStyle.None : DisplayStyle.Flex;
            // Reasons remain visible once, above the optional details and local actions.
            ui.Q<Label>("constructionFeedback").text = string.Empty;
            ui.Q("constructionFeedback").style.display = DisplayStyle.None;
            ui.Q("constructionCategories").style.display = IsEditing && !IsAuthoringRoute ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("collapseDetails").text = Text(detailsCollapsed ? "ui.dungeon.details.expand" : "ui.dungeon.details.collapse");
            ui.Q("contextDetails").style.display = detailsCollapsed || IsAuthoringRoute ? DisplayStyle.None : DisplayStyle.Flex;
            var panel = ui.Q("constructionSheet"); panel.style.display = IsEditing && selected == null && selectedRoomId == null && selectedEdgeId==null && !moveMode ? DisplayStyle.Flex : DisplayStyle.None;
            var choices = ui.Q("roomChoices"); choices.Clear();
            ui.Q("roomChoicesScroll").style.display = constructionRequest == null && !IsAuthoringRoute
                ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q("roomChoicesHint").style.display = DisplayStyle.None;
            ArrangeCatalog(ui.Q<ScrollView>("roomChoicesScroll"));
            var availableRooms = ConstructionRooms();
            var floor = IsEditing ? DraftSelectedFloor() : null;
            bool canInsertRoom = CanAuthorRoutes && !IsAuthoringRoute && constructionRequest == null &&
                (IsNative ? floor != null : floor?.ActivationState == FloorActivationState.Active &&
                (floor.Layout.Rooms.Length >= 2 || draft.IsRebuildingFloor(selectedFloor)));
            var previewLimits = new SpatialValidationWorkloadLimits(root.SaveSpatialMigrationLimits.Canonical.Spatial.MaximumMaterializedTiles);
            var footprints = availableRooms.Select(room => room.TryResolveGrossTiles(new TileCoordinate(0,0),room.AllowedOrientations.First(),previewLimits,out var footprint)
                ? footprint.OccupiedTiles : Array.Empty<TileCoordinate>()).ToArray();
            int previewSpan = footprints.Where(cells=>cells.Length>0).Select(cells=>Math.Max(cells.Max(c=>c.X)-cells.Min(c=>c.X)+1,cells.Max(c=>c.Y)-cells.Min(c=>c.Y)+1)).DefaultIfEmpty(1).Max();
            if (IsEditing && constructionRequest == null)
                for (int roomIndex=0; roomIndex<availableRooms.Length; roomIndex++)
                {
                    var room=availableRooms[roomIndex];
                    string id = room.RoomDefinitionId;
                    var button = new Button(() => { if (IsNative) SelectNativeRoom(id); else SelectConstructionRoom(id, canInsertRoom); }) { text = string.Empty, userData = id };
                    var top = new VisualElement { pickingMode = PickingMode.Ignore }; top.AddToClassList("room-card-top"); button.Add(top);
                    var preview = new DungeonRoomFootprintPreview(footprints[roomIndex],previewSpan,presentationPolicy.Visuals.RoomStone[0]) { name = "roomCardPreview" };
                    preview.AddToClassList("room-card-preview"); top.Add(preview);
                    var cardText = new VisualElement { pickingMode = PickingMode.Ignore };
                    cardText.AddToClassList("room-card-text"); top.Add(cardText);
                    var name = new Label(RoomName(room)) { name = "roomCardName", pickingMode = PickingMode.Ignore };
                    name.AddToClassList("room-card-name"); cardText.Add(name);
                    var stats = new VisualElement { pickingMode = PickingMode.Ignore };
                    stats.AddToClassList("room-card-stats"); button.Add(stats);
                    var size = new Label(Format("ui.dungeon.construction.card_size", room.GrossFootprint.Width, room.GrossFootprint.Height))
                        { name = "roomCardSize", pickingMode = PickingMode.Ignore };
                    size.AddToClassList("room-card-size"); stats.Add(size);
                    var costLabel = new Label(Format("ui.dungeon.construction.card_cost",
                        root.SaveService.TryRoomConstructionBaseCost(id, out double cost) ? PlayerManaPresentationFormatter.FormatDiscreteAmount(cost, Culture) : Text("ui.dungeon.unavailable")))
                        { name = "roomCardCost", pickingMode = PickingMode.Ignore };
                    costLabel.AddToClassList("room-card-cost"); stats.Add(costLabel);
                    button.tooltip = Format("ui.dungeon.construction.card", RoomName(room), room.GrossFootprint.Width, room.GrossFootprint.Height,
                        root.SaveService.TryRoomConstructionBaseCost(id, out double tooltipCost) ? PlayerManaPresentationFormatter.FormatDiscreteAmount(tooltipCost, Culture) : Text("ui.dungeon.unavailable"));
                    button.AddToClassList("room-card"); choices.Add(button);
                    if (canInsertRoom) button.tooltip = Format("ui.dungeon.route.place_room", RoomName(room));
                }
            var options = ui.Q("constructionOptions"); options.Clear();
            var keepInvalid = ui.Q<Button>("keepInvalidPlacement");
            keepInvalid.style.display = !independentRoomPlacement && constructionPreview?.IsValid == false ||
                PlacesRoomAutomatically && automaticRoom?.IsValid == true ? DisplayStyle.Flex : DisplayStyle.None;
            keepInvalid.text = Text(PlacesRoomAutomatically ? "ui.dungeon.automatic.add" : "ui.dungeon.construction.keep_invalid");
            keepInvalid.SetEnabled(draft?.Durability == DraftDurability.Acknowledged);
            ui.Q<Button>("cancelPlacement").style.display = IsConstructing ? DisplayStyle.Flex : DisplayStyle.None;
            PresentConstructionInformation();
            ui.Q("constructionInfo").style.display = string.IsNullOrEmpty(ui.Q<Label>("constructionInfo").text) ? DisplayStyle.None : DisplayStyle.Flex;
            if (IsConstructing)
            {
                var definition = ConstructionRooms().Single(r => r.RoomDefinitionId == constructionRequest.RoomDefinitionId);
                if (IsNative) PresentAutomaticChoices(options);
                var orientations = new VisualElement(); orientations.AddToClassList("row"); options.Add(orientations);
                foreach (var orientation in definition.AllowedOrientations)
                {
                    var button = new Button(() => SelectConstructionOrientation(orientation)) { text = OrientationName(orientation) };
                    if (orientation == constructionRequest.Orientation) button.AddToClassList("selected-floor"); orientations.Add(button);
                }
                foreach (var point in independentRoomPlacement ? Array.Empty<SpatialConnectionPointDefinition>() : definition.InferredConnectionPoints)
                {
                    string id = point.ConnectionPointId;
                    var button = new Button(() => SelectTerminalConnection(id)) { text = Format("ui.dungeon.construction.connection", DirectionName(StructuralEditService.Rotate(point.Facing, constructionRequest.Orientation))) };
                    if (id == constructionRequest.TerminalConnectionPointId) button.AddToClassList("selected-floor"); options.Add(button);
                }
            }
            var blockers = ui.Q("constructionBlockers"); blockers.Clear();
            if (IsEditing)
                foreach (var invalid in draft.InvalidConstructions)
                {
                    string id = invalid.IntentId;
                    var button = new Button(() => CorrectConstruction(id)) { text = Format("ui.dungeon.construction.correct", Text(invalid.Reason)) };
                    blockers.Add(button);
                }
            ui.Q("blockerScroll").style.display = blockers.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            PresentRouteAuthoring(ui.Q("routeAuthoring"));
            SetTextSize(textSize);
            PresentRoomBrowseHint();
        }
    }
}
