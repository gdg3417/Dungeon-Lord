using System;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DungeonBuilder.M0
{
    public sealed partial class ProductionDungeonController
    {
        private bool renovating, pickingMove, pickingBranch, pickingContentDestination;
        private string renovationNode, movingStructure, branchPointId, selectedCorridorContent;
        private CardinalOrientation moveOrientation;
        private string selectedFixedId, draggedNode, dragFloor;
        private Vector2 dragOrigin, grabOffset, dragCenter;
        private Rect dragViewport;
        private float dragSize;
        private bool dragIsTouch, structureDragging, structureMoveValid;
        private RoomContentAssignment draggedMonster;
        private bool monsterDragging;
        private TileCoordinate? monsterDragTile;
        private bool HasMapObjectDrag => draggedNode != null || draggedMonster != null || fineDrag != null;
        private string affectedMoveLinks, movingStructureLabel;
        private TileCoordinate startingStructureAnchor;
        private CardinalOrientation startingStructureOrientation;
        private FloorRouteEdge[] affectedMoveEdges = Array.Empty<FloorRouteEdge>();
        private StructuralRouteRenovation renovationIntent;
        private StructuralRouteRenovation branchDraft, structureMoveDraft;
        private StructuralEconomyPreview renovationQuote;
        private CorridorContentAssignment[] displacedCorridorContents = Array.Empty<CorridorContentAssignment>();
        private string corridorRenovationBlocker;
        private VisualElement renovationActions;
        private Button moveStructureAction, rotateStructureAction, disconnectAction, retireAction;
        private Button returnCorridorContentAction, moveCorridorContentAction, cancelCorridorDispositionAction, nextCorridorContentAction;

        private CorridorContentAssignment ActiveDisplacedContent => displacedCorridorContents
            .FirstOrDefault(item => item.FloorInstanceId == selectedFloor && item.AssignmentId == selectedCorridorContent) ??
            displacedCorridorContents.FirstOrDefault(item => item.FloorInstanceId == selectedFloor);

        private StructuralRouteRenovation ActiveCorridorDisposition => draft?.CorridorDispositions()
            .FirstOrDefault(intent => intent.TargetId == ActiveDisplacedContent?.AssignmentId);

        private bool CanRelocateStructures => IsEditing && draft.Durability == DraftDurability.Acknowledged &&
            renderState?.Floors.Any(floor => floor.FloorInstanceId == selectedFloor &&
                (IsNative || floor.ActivationState == FloorActivationState.Active)) == true;

        private void OpenRenovation()
        {
            if (EditsFineContents && !OpenNativeBuilding()) return;
            if (!CanRelocateStructures) return;
            EnterRenovation();
            ShowRenovationMap();
        }

        private void EnterRenovation()
        {
            CloseSheet();
            renovating = true;
            detailsCollapsed = false;
            autoFit = false;
            interactionFocus = null;
            if (draggedNode == null)
                viewport.Configure(RouteInteractionBounds, viewport.ScreenRect, false);
            feedback = null;
            RefreshCorridorRenovationConsequences();
        }

        private void ClearRenovationSelection()
        {
            renovationIntent = null;
            renovationNode = null;
            movingStructure = null;
            branchPointId = null;
            branchDraft = null;
            structureMoveDraft = null;
            movingStructureLabel = null;
            structureMoveValid = false;
            affectedMoveLinks = null;
            affectedMoveEdges = Array.Empty<FloorRouteEdge>();
            renovationQuote = null;
            pickingMove = pickingBranch = pickingContentDestination = false;
        }

        private void ResetRenovationSelection()
        {
            ClearRenovationSelection();
            routeStart = null;
            routeRequest = null;
            ClearRouteAdjustment();
            routeUndo.Clear();
            world.ClearPreview();
        }

        private void RefreshCorridorRenovationConsequences()
        {
            displacedCorridorContents = root.SaveService.DisplacedCorridorContents(root.Save, draft, out corridorRenovationBlocker);
        }

        private void ApplyRenovation(StructuralRouteRenovation command, string nextNode = null)
        {
            if (!root.SaveService.AcceptRenovation(root.Save, draft, command, out var reason))
            {
                feedback = reason;
                Present();
                return;
            }
            FinishRenovation(command, nextNode);
        }

        private void FinishRenovation(StructuralRouteRenovation command, string nextNode)
        {
            string links = command.Kind == StructuralRouteRenovationKind.MoveStructure ? affectedMoveLinks : null;
            ResetRenovationSelection();
            affectedMoveLinks = links;
            if (nextNode != null)
            {
                renovationNode = nextNode;
                if (DraftSelectedFloor().Layout.Nodes.Single(node => node.NodeId == nextNode).Kind != FloorRouteNodeKind.Completion)
                    routeStart = nextNode;
            }
            feedback = command.Kind == StructuralRouteRenovationKind.MoveStructure
                ? "ui.dungeon.route.structure_moved" : command.Kind == StructuralRouteRenovationKind.RemoveRoom
                ? "ui.dungeon.route.room_removed" : command.IsCorridorDisposition ? null : command.Kind == StructuralRouteRenovationKind.Reset
                ? "ui.dungeon.route.rebuild_start" : "ui.dungeon.route.connection_accepted";
            RebuildFloor(false);
            Present();
        }

        private bool TryRenovationMap(Vector2 point, TileCoordinate cell)
        {
            var floor = DraftSelectedFloor();
            if (floor == null) return true;
            if (pickingMove && movingStructure != null)
            {
                SetStructureDestination(cell);
                if (structureMoveValid) ApplyRenovation(structureMoveDraft);
                return true;
            }
            if (pickingContentDestination && ActiveDisplacedContent != null)
            {
                if (IsNative) { AskTrapPlace(point, cell); return true; }
                var edge = floor.Layout.Edges.SingleOrDefault(value => value.Classification == RouteClassification.Optional &&
                    value.CorridorTiles.Contains(cell));
                if (edge != null)
                    ApplyRenovation(new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.ReassignCorridorContent,
                        FloorInstanceId = selectedFloor, TargetId = ActiveDisplacedContent.AssignmentId,
                        DestinationNodeId = edge.OptionalBranchId, Anchor = cell });
                return true;
            }
            if (pickingBranch) return PickBranch(point, cell, floor);

            var hit = world.SelectCorridor(cell) ?? world.ConnectionVisuals
                .Where(visual => ((Vector2)visual.Center - point).sqrMagnitude <= .09f)
                .OrderBy(visual => ((Vector2)visual.Center - point).sqrMagnitude)
                .Select(visual => visual.EdgeId).FirstOrDefault();
            var connected = floor.Layout.Edges.SingleOrDefault(edge => edge.EdgeId == hit);
            if (connected != null)
            {
                if (connected.Classification == RouteClassification.Optional)
                {
                    pickingBranch = true;
                    renovationNode = connected.SourceNodeId;
                    renovationIntent = new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.ConnectBranch,
                        FloorInstanceId = selectedFloor, SourceNodeId = connected.SourceNodeId, TargetId = connected.EdgeId };
                    var geometry = connected.AuthoredGeometry;
                    if (geometry == null && OptionalBranchGeometry.TryResolveInferredPassage(floor, connected,
                        root.ProductionSpatialContent.Catalog, out var pointId, out var passage))
                        geometry = new AuthoredRouteGeometry
                            { SourcePointId = pointId, DestinationPointId = string.Empty, Passage = passage };
                    branchPointId = geometry?.SourcePointId;
                    if (geometry != null) PreviewBranch(geometry);
                    ShowRenovationMap();
                }
                else OpenRenovationLink(connected.SourceNodeId, connected.DestinationNodeId, connected);
                return true;
            }

            var node = floor.Layout.Nodes.FirstOrDefault(value => TryRouteNodeBounds(floor, value, out var bounds) && bounds.Contains(point));
            if (node == null) return true;
            affectedMoveLinks = null;
            feedback = null;
            if (routeStart != null && node.NodeId != routeStart && node.Kind != FloorRouteNodeKind.Entrance)
            {
                var existing = floor.Layout.Edges.SingleOrDefault(edge =>
                    edge.Classification == RouteClassification.Required && edge.SourceNodeId == routeStart &&
                    edge.DestinationNodeId == node.NodeId);
                if (existing == null)
                {
                    ConnectSuggestedRoute(routeStart, node.NodeId);
                    return true;
                }
                // Following an unchanged link advances the selection without writing a command.
            }
            renovationNode = node.NodeId;
            routeStart = node.Kind == FloorRouteNodeKind.Completion ? null : node.NodeId;
            ShowRenovationMap();
            return true;
        }

        private void ConnectSuggestedRoute(string from, string to)
        {
            if (IsNative && !FreeForConnection(from, to)) { Present(); return; }
            var intent = new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Connect,
                FloorInstanceId = selectedFloor, SourceNodeId = from, DestinationNodeId = to };
            var geometry = root.SaveService.SuggestRenovation(root.Save, draft, intent);
            if (geometry == null)
            {
                feedback = StructuralEditService.ConnectionUnavailableReason;
                OpenRenovationLink(from, to, null, suggest: false);
                return;
            }
            intent.Connections = new[] { geometry };
            ApplyRenovation(intent, to);
        }

        private void OpenRenovationLink(string from, string to, FloorRouteEdge existing, bool suggest = true)
        {
            renovationIntent = new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Connect,
                FloorInstanceId = selectedFloor, SourceNodeId = from, DestinationNodeId = to, TargetId = existing?.EdgeId };
            var fromOpenings = RouteOpenings(from);
            var toOpenings = RouteOpenings(to);
            if (fromOpenings.Length == 0 || toOpenings.Length == 0)
            {
                feedback = StructuralEditService.ConnectionUnavailableReason;
                Present();
                return;
            }
            var geometry = existing?.AuthoredGeometry?.Copy();
            if (geometry == null && existing != null &&
                StructuralRenovationService.TryResolveSavedConnection(DraftSelectedFloor(), existing,
                    root.ProductionSpatialContent.Catalog, out var source, out var destination))
            {
                var points = AuthoredRouteGeometry.Openings(DraftSelectedFloor(), from, root.ProductionSpatialContent.Catalog, inferred: true);
                var ends = AuthoredRouteGeometry.Openings(DraftSelectedFloor(), to, root.ProductionSpatialContent.Catalog, inferred: true);
                var start = points.Single(point => point.Local.Equals(source));
                geometry = new AuthoredRouteGeometry { SourcePointId = start.Id,
                    DestinationPointId = ends.Single(point => point.Local.Equals(destination)).Id,
                    Passage = (existing.CorridorTiles ?? Array.Empty<TileCoordinate>()).OrderBy(tile => Math.Abs((long)tile.X - start.World.X) +
                        Math.Abs((long)tile.Y - start.World.Y)).ToArray() };
            }
            if (suggest) geometry ??= root.SaveService.SuggestRenovation(root.Save, draft, renovationIntent);
            routeRequest = new StructuralRouteInsertionRequest { FloorInstanceId = selectedFloor,
                Incoming = geometry ?? new AuthoredRouteGeometry { SourcePointId = fromOpenings[0].Id,
                    DestinationPointId = toOpenings[0].Id }, Outgoing = new AuthoredRouteGeometry() };
            routeStart = null;
            ClearRouteAdjustment();
            routeUndo.Clear();
            UpdateRouteProposal();
        }

        private StructuralRouteRenovation RenovationIntentFor(AuthoredRouteGeometry link) =>
            new StructuralRouteRenovation { Kind = renovationIntent.Kind, FloorInstanceId = selectedFloor,
                TargetId = renovationIntent.TargetId, SourceNodeId = renovationIntent.SourceNodeId,
                DestinationNodeId = renovationIntent.DestinationNodeId, Connections = new[] { link } };

        private StructuralRouteInsertionPreview PreviewRenovationRoute(StructuralRouteInsertionRequest request,
            out StructuralEconomyPreview quote)
        {
            var result = root.SaveService.PreviewRenovation(root.Save, draft, RenovationIntentFor(request.Incoming), out quote);
            return new StructuralRouteInsertionPreview { Reason = result.Reason, Candidate = result.Candidate,
                UsedFloorSpace = result.UsedFloorSpace, FloorCapacity = result.FloorCapacity };
        }

        private string StructureName(SavedFixedSpatialStructure structure) => SpatialName(
            root.ProductionSpatialContent.Catalog.FixedStructures.Single(value =>
                value.StructureDefinitionId == structure.FixedStructureDefinitionId).LocalizationKey);

        private static SavedFixedSpatialStructure FixedStructureFor(SavedSpatialFloor floor, FloorRouteNode node)
        {
            if (node.Kind != FloorRouteNodeKind.Entrance && node.Kind != FloorRouteNodeKind.Completion) return null;
            var kind = node.Kind == FloorRouteNodeKind.Entrance
                ? FixedSpatialStructureKind.Entrance : FixedSpatialStructureKind.CompletionTerminal;
            return floor.FixedStructures.SingleOrDefault(value => value.Kind == kind);
        }

        private string RouteStructureName(SavedSpatialFloor floor, string nodeId)
        {
            var node = floor.Layout.Nodes.Single(value => value.NodeId == nodeId);
            var structure = FixedStructureFor(floor, node);
            if (structure != null) return StructureName(structure);
            if (node.Kind != FloorRouteNodeKind.Room) return Text("ui.dungeon.route.branch_end_label");
            var rooms = floor.Layout.Rooms.OrderBy(value => value.RoomInstanceId, StringComparer.Ordinal).ToArray();
            var room = rooms.Single(value => value.RoomInstanceId == node.RoomInstanceId);
            return Format("ui.dungeon.room_selected", RoomName(root.ProductionSpatialContent.Catalog.Rooms.Single(value =>
                value.RoomDefinitionId == room.RoomDefinitionId)), Array.IndexOf(rooms, room) + 1);
        }

        private void BeginContextualMove()
        {
            if (!CanRelocateStructures || selected != null || draft.InvalidMovements.Any(value => value.RoomInstanceId == selectedRoomId))
            {
                BeginMove();
                return;
            }
            var floor = DraftSelectedFloor();
            var node = floor.Layout.Nodes.FirstOrDefault(value => value.Kind == FloorRouteNodeKind.Room
                ? value.RoomInstanceId == selectedRoomId
                : selectedFixedId != null && FixedStructureFor(floor, value)?.FixedStructureInstanceId == selectedFixedId);
            if (node == null) return;
            EnterRenovation();
            renovationNode = node.NodeId;
            BeginStructureRelocation();
        }

        private void BeginStructureRelocation()
        {
            var floor = DraftSelectedFloor();
            var node = floor?.Layout.Nodes.SingleOrDefault(value => value.NodeId == renovationNode);
            if (node == null) return;
            var room = floor.Layout.Rooms.SingleOrDefault(value => value.RoomInstanceId == node.RoomInstanceId);
            var structure = FixedStructureFor(floor, node);
            movingStructure = room?.RoomInstanceId ?? structure?.FixedStructureInstanceId;
            if (movingStructure == null) return;
            moveOrientation = startingStructureOrientation = room?.Orientation ?? structure.Orientation;
            startingStructureAnchor = room?.Anchor ?? structure.Anchor;
            movingStructureLabel = RouteStructureName(floor, node.NodeId);
            affectedMoveEdges = floor.Layout.Edges.Where(edge => edge.SourceNodeId == node.NodeId ||
                edge.DestinationNodeId == node.NodeId).ToArray();
            affectedMoveLinks = affectedMoveEdges.Length == 0 ? null : Format("ui.dungeon.route.move_affected_links",
                string.Join("\n", affectedMoveEdges.Select(edge => Format("ui.dungeon.route.move_link",
                    RouteStructureName(floor, edge.SourceNodeId), RouteStructureName(floor, edge.DestinationNodeId)))));
            pickingMove = true;
            routeStart = null;
            feedback = null;
            if (LandscapeEditing && landscapeContext != null) landscapeContext.scrollOffset = Vector2.zero;
            ShowRenovationMap();
        }

        private void SetStructureDestination(TileCoordinate anchor)
        {
            if (structureMoveDraft?.Anchor.Equals(anchor) == true) return;
            structureMoveDraft = new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.MoveStructure,
                FloorInstanceId = selectedFloor, TargetId = movingStructure, Anchor = anchor, Orientation = moveOrientation };
            PreviewStructureMove();
        }

        private bool TryBeginStructureDrag(Vector2 point, bool touch)
        {
            if (EditsFineContents) return TryBeginFineDrag(point, touch);
            if (!CanRelocateStructures || constructionRequest != null || IsPlacingContent || reassigning != null ||
                moveMode || contentCategory != null || routeRoom != null || routeRequest != null ||
                pickingMove || pickingBranch || pickingContentDestination || corridorIntent != null)
                return false;
            var position = viewport.ScreenToWorld(point);
            var spriteAnchor = Vector2.zero;
            draggedMonster = IsNative ? null : world.MonsterSpriteAt(position, out spriteAnchor);
            if (draggedMonster != null) grabOffset = position - spriteAnchor;
            else
            {
                var floor = DraftSelectedFloor();
                var node = floor.Layout.Nodes.FirstOrDefault(value =>
                    TryRouteNodeBounds(floor, value, out var bounds) && bounds.Contains(position));
                if (node == null) return false;
                var room = floor.Layout.Rooms.SingleOrDefault(value => value.RoomInstanceId == node.RoomInstanceId);
                var structure = FixedStructureFor(floor, node);
                if (room == null && structure == null) return false;
                var anchor = room?.Anchor ?? structure.Anchor;
                draggedNode = node.NodeId;
                grabOffset = position - new Vector2(anchor.X, anchor.Y);
            }
            dragFloor = selectedFloor;
            dragIsTouch = touch;
            dragOrigin = point;
            dragViewport = viewport.ScreenRect;
            dragCenter = viewport.Center;
            dragSize = viewport.Size;
            return true;
        }

        private bool ReadStructureDrag(Vector2 point, bool pressed, Vector2? second, int id, Vector2? touchRelease, bool cancelled)
        {
            if (fineDrag != null) return ReadFineDrag(point, pressed, second, id, touchRelease, cancelled);
            if (cancelled || !CanRelocateStructures || dragFloor != selectedFloor || dragViewport != viewport.ScreenRect ||
                dragCenter != viewport.Center || dragSize != viewport.Size || modal.style.display == DisplayStyle.Flex ||
                (structureDragging && !pickingMove))
            {
                CancelStructureDrag();
                gesture.Cancel();
                return true;
            }
            if (second.HasValue && pressed)
            {
                CancelStructureDrag();
                gesture.Begin(point, IsChrome(point, id));
                return false;
            }
            float slop = presentationPolicy.TapSlopPhysicalUnits * pixelsPerPhysicalUnit;
            if (draggedMonster != null)
                return ReadMonsterDrag(point, pressed, id, touchRelease, slop);
            if (pressed && id == primaryTouchId)
            {
                if (!structureDragging && (point - dragOrigin).sqrMagnitude > slop * slop)
                {
                    if (!renovating) EnterRenovation();
                    renovationNode = draggedNode;
                    structureDragging = true;
                    BeginStructureRelocation();
                }
                if (structureDragging && viewport.ScreenRect.Contains(point) && !IsChrome(point, id))
                    SetStructureDestination(DragAnchor(point));
                return true;
            }
            bool moved = structureDragging;
            Vector2? release = dragIsTouch ? touchRelease : point;
            if (!release.HasValue || pressed || !viewport.ScreenRect.Contains(release.Value) || IsChrome(release.Value, primaryTouchId))
                CancelStructureDrag();
            else
            {
                draggedNode = null;
                structureDragging = false;
                if (!moved) TapWorld(viewport.ScreenToWorld(dragOrigin));
                else
                {
                    SetStructureDestination(DragAnchor(release.Value));
                    if (structureMoveValid) ApplyRenovation(structureMoveDraft);
                    else FinishMovePreview(feedback);
                }
            }
            pointerDown = false;
            return true;
        }

        private bool ReadMonsterDrag(Vector2 point, bool pressed, int id, Vector2? touchRelease, float slop)
        {
            if (pressed && id == primaryTouchId)
            {
                monsterDragging |= (point - dragOrigin).sqrMagnitude > slop * slop;
                if (monsterDragging && viewport.ScreenRect.Contains(point) && !IsChrome(point, id))
                {
                    var tile = MonsterDragDestination(point);
                    if (!monsterDragTile.HasValue || !monsterDragTile.Value.Equals(tile))
                    {
                        monsterDragTile = tile;
                        var intent = MonsterRepositionIntent(tile);
                        if (intent == null) world.Preview(tile, false);
                        else world.PresentContentPreview(draggedMonster.RoomInstanceId, draggedMonster.CategoryId,
                            draggedMonster.OptionId, intent.RoomLocalPosition, draft.PreviewContent(intent).IsValid);
                    }
                }
                return true;
            }
            Vector2? release = dragIsTouch ? touchRelease : point;
            bool overMap = !pressed && release.HasValue && viewport.ScreenRect.Contains(release.Value) &&
                !IsChrome(release.Value, primaryTouchId);
            var target = draggedMonster;
            bool moved = monsterDragging;
            var reposition = overMap && moved ? MonsterRepositionIntent(MonsterDragDestination(release.Value)) : null;
            CancelStructureDrag();
            pointerDown = false;
            if (!overMap) { PresentSaveAvailability(); return true; }
            if (!moved) TapWorld(viewport.ScreenToWorld(dragOrigin));
            else if (reposition != null && draft.ChangeContent(reposition))
            {
                ClearContentSelection();
                selectedRoomId = selectedFixedId = selectedEdgeId = null;
                RebuildFloor(false);
                selected = renderState.Floors.Single(f => f.FloorInstanceId == selectedFloor).RoomContents.Assignments
                    .Single(a => a.AssignmentId == target.AssignmentId);
                world.SelectContent(selected);
                OpenSheet();
                feedback = "ui.dungeon.content.confirmed";
                Present();
            }
            else
            {
                feedback = draft.Reason ?? DetachedCanonicalSpatialMutation.PositionInvalidReason;
                Present();
            }
            return true;
        }

        private TileCoordinate MonsterDragDestination(Vector2 pointer)
        {
            Vector2 center = viewport.ScreenToWorld(pointer) - grabOffset;
            return new TileCoordinate(Mathf.FloorToInt(center.x), Mathf.FloorToInt(center.y));
        }

        private DungeonDraftRoomContent MonsterRepositionIntent(TileCoordinate tile)
        {
            if (!world.TryRoomLocal(draggedMonster, tile, out var local)) return null;
            var intent = draftContext.ContentIntent(DungeonDraftContentOperation.Reposition, selectedFloor,
                draggedMonster.RoomInstanceId, draggedMonster.AssignmentId);
            intent.RoomLocalPosition = local;
            return intent;
        }

        private TileCoordinate DragAnchor(Vector2 point)
        {
            var anchor = viewport.ScreenToWorld(point) - grabOffset;
            return new TileCoordinate(Mathf.RoundToInt(anchor.x), Mathf.RoundToInt(anchor.y));
        }

        private void CancelStructureDrag()
        {
            CancelFineDrag();
            bool previewing = structureDragging && pickingMove;
            if (monsterDragging) world.ClearPreview();
            draggedMonster = null;
            monsterDragging = false;
            monsterDragTile = null;
            draggedNode = null;
            structureDragging = false;
            if (previewing) FinishMovePreview(null);
        }

        private void FinishMovePreview(string reason)
        {
            ResetRenovationSelection();
            feedback = reason;
            ShowRenovationMap();
        }

        private void RotateRenovationStructure()
        {
            var floor = DraftSelectedFloor();
            var catalog = root.ProductionSpatialContent.Catalog;
            var room = floor.Layout.Rooms.SingleOrDefault(value => value.RoomInstanceId == movingStructure);
            var fixedStructure = floor.FixedStructures.SingleOrDefault(value => value.FixedStructureInstanceId == movingStructure);
            var orientations = room == null
                ? catalog.FixedStructures.Single(value => value.StructureDefinitionId == fixedStructure.FixedStructureDefinitionId).AllowedOrientations
                : catalog.Rooms.Single(value => value.RoomDefinitionId == room.RoomDefinitionId).AllowedOrientations;
            moveOrientation = orientations[(Array.IndexOf(orientations, moveOrientation) + 1) % orientations.Length];
            if (structureMoveDraft == null) Present();
            else
            {
                structureMoveDraft.Orientation = moveOrientation;
                PreviewStructureMove();
            }
        }

        private void PreviewStructureMove()
        {
            var floor = DraftSelectedFloor();
            var catalog = root.ProductionSpatialContent.Catalog;
            var room = floor.Layout.Rooms.SingleOrDefault(value => value.RoomInstanceId == movingStructure);
            var structure = floor.FixedStructures.SingleOrDefault(value => value.FixedStructureInstanceId == movingStructure);
            var footprint = room != null
                ? catalog.Rooms.Single(value => value.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint
                : catalog.FixedStructures.Single(value => value.StructureDefinitionId == structure.FixedStructureDefinitionId).GrossFootprint;
            var workload = new SpatialValidationWorkloadLimits(draftContext.Limits.Canonical.Spatial.MaximumMaterializedTiles);
            var preview = root.SaveService.PreviewRenovation(root.Save, draft, structureMoveDraft, out renovationQuote);
            structureMoveValid = preview.IsValid;
            feedback = structureMoveDraft.Anchor.Equals(startingStructureAnchor) && moveOrientation == startingStructureOrientation
                ? "ui.dungeon.route.structure_same_anchor"
                : preview.Reason == StructuralEditService.CorridorOverlapReason
                    ? "ui.dungeon.route.structure_overlap" : preview.Reason;
            if (TileFootprintResolver.TryResolveRectangle(footprint, structureMoveDraft.Anchor, structureMoveDraft.Orientation,
                workload, out var tiles))
                world.PresentRoutePreview(tiles.OccupiedTiles, preview.IsValid, null);
            Present();
        }

        private bool PickBranch(Vector2 point, TileCoordinate cell, SavedSpatialFloor floor)
        {
            if (renovationNode == null)
            {
                string room = world.SelectRoom(cell, false);
                renovationNode = floor.Layout.Nodes.SingleOrDefault(value => value.RoomInstanceId == room && room != null)?.NodeId;
                if (renovationNode != null) renovationIntent = new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.ConnectBranch,
                    FloorInstanceId = selectedFloor, SourceNodeId = renovationNode };
            }
            else
            {
                var openings = RouteOpenings(renovationNode);
                var clicked = openings.OrderBy(opening => (RenovationOpeningHandle(opening) - point).sqrMagnitude).FirstOrDefault();
                if (clicked.Id != null && (RenovationOpeningHandle(clicked) - point).sqrMagnitude <= .12f)
                {
                    branchPointId = clicked.Id;
                    branchDraft = null;
                    renovationQuote = null;
                    feedback = null;
                }
                else if (branchPointId != null)
                {
                    var start = openings.Single(opening => opening.Id == branchPointId);
                    ExtendBranch(start, cell);
                }
            }
            ShowRenovationMap();
            return true;
        }

        private void ExtendBranch(RouteOpening opening, TileCoordinate cell)
        {
            var passage = branchDraft?.Connection.Passage ?? Array.Empty<TileCoordinate>();
            int trim = Array.IndexOf(passage, cell);
            if (trim >= 0)
            {
                ApplyBranchGeometry(new AuthoredRouteGeometry { SourcePointId = opening.Id, DestinationPointId = string.Empty,
                    Passage = passage.Take(trim + 1).ToArray() });
                return;
            }
            var from = passage.Length == 0 ? opening.World : passage[passage.Length - 1];
            long dx = (long)cell.X - from.X, dy = (long)cell.Y - from.Y;
            if ((dx == 0) == (dy == 0))
            {
                feedback = StructuralEditService.ConnectionUnavailableReason;
                return;
            }
            long length = Math.Abs(dx) + Math.Abs(dy);
            var corridor = root.ProductionSpatialContent.Catalog.Corridors.Single(value =>
                value.CorridorDefinitionId == OptionalBranchStructuralEditService.CorridorDefinitionId);
            if (passage.Length + length > corridor.MaximumLength)
            {
                feedback = StructuralEditService.CorridorLengthReason;
                return;
            }
            int horizontal = Math.Sign(dx), vertical = Math.Sign(dy);
            var first = new TileCoordinate(from.X + horizontal, from.Y + vertical);
            if (passage.Length == 0 &&
                (!AuthoredRouteGeometry.TryFacing(from, first, out var facing) || facing != opening.Facing))
            {
                feedback = StructuralEditService.ConnectionUnavailableReason;
                return;
            }
            var path = passage.Concat(Enumerable.Range(1, (int)length)
                .Select(step => new TileCoordinate(from.X + step * horizontal, from.Y + step * vertical))).ToArray();
            ApplyBranchGeometry(new AuthoredRouteGeometry { SourcePointId = opening.Id, DestinationPointId = string.Empty, Passage = path });
        }

        private void ApplyBranchGeometry(AuthoredRouteGeometry geometry)
        {
            if (branchDraft != null && SameGeometry(branchDraft.Connection, geometry)) { feedback = null; return; }
            var command = RenovationIntentFor(geometry);
            var preview = root.SaveService.PreviewRenovation(root.Save, draft, command, out var quote);
            feedback = preview.Reason;
            if (!preview.IsValid) return;
            if (!root.SaveService.AcceptRenovation(root.Save, draft, command, out var reason)) { feedback = reason; return; }
            renovationIntent.TargetId = preview.ConnectionId;
            branchDraft = RenovationIntentFor(geometry);
            renovationQuote = quote;
            RebuildFloor(false);
        }

        private void PreviewBranch(AuthoredRouteGeometry geometry)
        {
            var intent = RenovationIntentFor(geometry);
            var preview = root.SaveService.PreviewRenovation(root.Save, draft, intent, out renovationQuote);
            feedback = preview.Reason;
            if (preview.IsValid) branchDraft = intent;
        }

        private static Vector2 RenovationOpeningHandle(RouteOpening opening) =>
            Vector2.Lerp(OpeningCenter(opening), CellCenter(opening.World), .48f);

        private void ShowRenovationMap()
        {
            PresentRouteMap();
            Present();
        }

        private void PresentRenovationMap()
        {
            var floor = DraftSelectedFloor();
            if (floor == null) return;
            var node = floor.Layout.Nodes.SingleOrDefault(value => value.Kind == FloorRouteNodeKind.Entrance);
            var visited = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            int index = 0;
            while (node != null && visited.Add(node.NodeId))
            {
                index++;
                if (TryRouteNodeBounds(floor, node, out var bounds))
                    world.AddRouteMarker(bounds.center, index.ToString(Culture), node.NodeId == renovationNode, .75f);
                var next = floor.Layout.Edges.SingleOrDefault(edge => edge.Classification == RouteClassification.Required &&
                    edge.SourceNodeId == node.NodeId);
                node = next == null ? null : floor.Layout.Nodes.Single(value => value.NodeId == next.DestinationNodeId);
            }
            foreach (var disconnected in floor.Layout.Nodes.Where(value => !visited.Contains(value.NodeId)))
                if (TryRouteNodeBounds(floor, disconnected, out var bounds))
                    world.AddRouteMarker(bounds.center, "+", disconnected.NodeId == renovationNode, .65f);
            if (pickingMove)
                foreach (var visual in world.ConnectionVisuals.Where(visual =>
                    affectedMoveEdges.Any(edge => edge.EdgeId == visual.EdgeId)))
                    world.AddRouteMarker(visual.Center, "×", true, .6f);
            if (routeRequest != null)
            {
                world.PresentRoutePreview(routeRequest.Incoming.Passage, routePreview?.IsValid == true, null);
                PresentRouteLink(true, renovationIntent.SourceNodeId, renovationIntent.DestinationNodeId);
                if (manualRoute != null)
                    world.OverlayRouteAttempt(manualRoute.Incoming.Passage, manualReason == null);
            }
            else if (pickingBranch && renovationNode != null)
            {
                foreach (var opening in RouteOpenings(renovationNode))
                    world.AddRouteMarker(RenovationOpeningHandle(opening), opening.Id == branchPointId ? "◇" : "+",
                        opening.Id == branchPointId, .48f);
                if (branchDraft != null) world.PresentRoutePreview(branchDraft.Connection.Passage, true, null);
            }
        }

        private void BindRenovationDock(VisualElement panel)
        {
            renovationActions = new VisualElement();
            renovationActions.AddToClassList("route-actions");
            panel.Add(renovationActions);
            var rows = new[] { new VisualElement(), new VisualElement(), new VisualElement() };
            foreach (var row in rows) { row.AddToClassList("route-action-row"); renovationActions.Add(row); }
            RouteAction(rows[0], "resetHallways", "reset_hallways", () =>
            {
                ShowModal("ui.dungeon.route.reset_confirm", () => ApplyRenovation(new StructuralRouteRenovation
                    { Kind = StructuralRouteRenovationKind.Reset, FloorInstanceId = selectedFloor }), "ui.dungeon.route.reset_hallways");
            });
            moveStructureAction = RouteAction(rows[0], "moveStructure", "move_structure", BeginStructureRelocation);
            rotateStructureAction = RouteAction(rows[0], "rotateStructure", "rotate_structure", RotateRenovationStructure);
            RouteAction(rows[0], "startOptionalBranch", "add_branch", () =>
            {
                ResetRenovationSelection(); pickingBranch = true; feedback = null; ShowRenovationMap();
            });
            disconnectAction = RouteAction(rows[1], "disconnectRoute", "disconnect", () => RemoveRenovationLink(false));
            retireAction = RouteAction(rows[1], "retireRoute", "retire", () => RemoveRenovationLink(true));
            returnCorridorContentAction = RouteAction(rows[2], "returnCorridorContent", "return_displaced", () =>
            {
                var item = ActiveDisplacedContent;
                if (item != null) ApplyRenovation(new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.ReturnCorridorContent,
                    FloorInstanceId = selectedFloor, TargetId = item.AssignmentId });
            });
            moveCorridorContentAction = RouteAction(rows[2], "moveCorridorContent", "move_displaced", () =>
            {
                if (IsNative) { PickTrapPlace(); return; }
                ResetRenovationSelection(); pickingContentDestination = true; feedback = null; ShowRenovationMap();
            });
            cancelCorridorDispositionAction = RouteAction(rows[2], "cancelCorridorDisposition", "cancel_disposition", () =>
            {
                var item = ActiveDisplacedContent;
                if (item != null) ApplyRenovation(new StructuralRouteRenovation
                    { Kind = StructuralRouteRenovationKind.CancelCorridorDisposition, FloorInstanceId = selectedFloor, TargetId = item.AssignmentId });
            });
            nextCorridorContentAction = RouteAction(rows[2], "nextCorridorContent", "next_corridor_content", () =>
            {
                var items = displacedCorridorContents.Where(item => item.FloorInstanceId == selectedFloor).ToArray();
                if (items.Length < 2) return;
                int index = Array.IndexOf(items, ActiveDisplacedContent);
                selectedCorridorContent = items[(index + 1) % items.Length].AssignmentId;
                pickingContentDestination = false;
                feedback = null;
                ShowRenovationMap();
            });
        }

        private void RemoveRenovationLink(bool retire)
        {
            var intent = new StructuralRouteRenovation
            {
                Kind = retire ? StructuralRouteRenovationKind.Retire : StructuralRouteRenovationKind.Disconnect,
                FloorInstanceId = selectedFloor, TargetId = renovationIntent?.TargetId
            };
            var preview = root.SaveService.PreviewRenovation(root.Save, draft, intent, out var quote);
            if (!preview.IsValid) { feedback = preview.Reason; Present(); return; }
            ShowModal(retire ? "ui.dungeon.route.retire_confirm" : "ui.dungeon.route.disconnect_confirm",
                () => ApplyRenovation(intent), retire ? "ui.dungeon.route.retire" : "ui.dungeon.route.disconnect");
            if (quote != null)
                document.rootVisualElement.Q<Label>("modalText").text += "\n" +
                    StructuralEconomyPresenter.Present(quote, Text, root.PassiveManaPerHourForPresentation);
        }

        private void PresentRenovationActions()
        {
            var item = ActiveDisplacedContent;
            ShowRouteAction(moveStructureAction, renovationNode != null && renovationIntent == null && !pickingBranch && !pickingMove);
            ShowRouteAction(rotateStructureAction, pickingMove);
            ShowRouteAction(disconnectAction, renovationIntent?.TargetId != null);
            var original = CommittedSelectedFloor()?.Layout.Edges.SingleOrDefault(value => value.EdgeId == renovationIntent?.TargetId);
            ShowRouteAction(retireAction, original?.ConnectionKind == FloorRouteConnectionKind.PhysicalCorridor);
            // An item that already has its new place is moved again like everything else, or taken back with one step back.
            bool placed = item != null && HasNewPlace(item.AssignmentId);
            ShowRouteAction(returnCorridorContentAction, !placed && root.SaveService.CanReturnDisplacedCorridorContent(item));
            ShowRouteAction(moveCorridorContentAction, item != null && !placed);
            ShowRouteAction(cancelCorridorDispositionAction, !placed && ActiveCorridorDisposition != null);
            ShowRouteAction(nextCorridorContentAction, displacedCorridorContents.Count(value => value.FloorInstanceId == selectedFloor) > 1);
        }

        private void PresentRenovationDock()
        {
            PresentRenovationActions();
            string instruction = pickingMove ? "ui.dungeon.route.move_destination" :
                pickingContentDestination ? IsNative ? "ui.dungeon.automatic.trap_destination" : "ui.dungeon.route.content_destination" :
                pickingBranch ? renovationNode == null ? "ui.dungeon.route.branch_room" :
                    branchPointId == null ? "ui.dungeon.route.branch_opening" : "ui.dungeon.route.branch_end" :
                routeStart == null ? "ui.dungeon.route.rebuild_start" : "ui.dungeon.route.rebuild_next";
            routeInstruction.text = Text(structureDragging ? "ui.dungeon.route.structure_drag_destination" : instruction);
            string status = draft.Durability == DraftDurability.Acknowledged ? feedback : draft.Reason;
            routeState.text = status == null ? string.Empty : Text(ConstructionReason(status));
            routeState.EnableInClassList("route-problem", feedback != null && feedback != "ui.dungeon.route.connection_accepted" && feedback != "ui.dungeon.automatic.trap_moved" && feedback != "ui.dungeon.route.structure_moved");
            routeMetrics.text = feedback == null && renovationQuote != null
                ? StructuralEconomyPresenter.Present(renovationQuote, Text, root.PassiveManaPerHourForPresentation)
                : string.Empty;
            var item = ActiveDisplacedContent;
            routeDetail.text = item == null ? corridorRenovationBlocker == null ? string.Empty : Text(corridorRenovationBlocker) :
                Format(!HasNewPlace(item.AssignmentId) && ActiveCorridorDisposition?.Kind == StructuralRouteRenovationKind.ReturnCorridorContent
                    ? "ui.dungeon.route.disposition_return" : ActiveCorridorDisposition != null
                        ? "ui.dungeon.route.disposition_move" : "ui.dungeon.route.affected_content",
                    MvpDungeonPlacementPresenter.ResolveOptionName(item.OptionId,
                    (key, fallback) => root.Content.GetString(key, fallback)));
            if (affectedMoveLinks != null)
                routeDetail.text = string.IsNullOrEmpty(routeDetail.text) ? affectedMoveLinks : routeDetail.text + "\n" + affectedMoveLinks;
            routeDetail.style.visibility = Visibility.Visible;
            ShowRouteAction(chooseRouteRoomsAgain, routeStart != null || pickingMove || pickingBranch || pickingContentDestination);
            ShowRouteAction(moveRouteRoom, false);
            cancelRouteAdjustment.style.visibility = Visibility.Hidden;
            undoRouteAdjustment.style.visibility = Visibility.Hidden;
            ShowRouteAction(beginManualRoute, false);
        }
    }
}
