using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DungeonBuilder.M0
{
    // Placing with one finger in native play (owner decision 2026-12-24): a room that finds its place and its hallways itself, a
    // trap that goes from a changed hallway straight to a new place, and dragging what stands in the dungeon. This file only turns
    // taps and drags into questions. AutomaticRoomPlacement, FineDraftActions and FineRoomEditor decide what they mean.
    public sealed partial class ProductionDungeonController
    {
        private enum RoomPlacement { Free, AtTheEnd, Between }

        private RoomPlacement roomPlacement;
        private string automaticEdge;
        private TileCoordinate? automaticAnchor;
        private CardinalOrientation? automaticOrientation;
        private AutomaticRoomPlan automaticRoom;
        private StructuralEconomyPreview automaticQuote;
        private TileCoordinate[] automaticTiles = Array.Empty<TileCoordinate>();
        private bool PlacesRoomAutomatically => IsNative && constructionRequest != null && roomPlacement != RoomPlacement.Free;

        private sealed class FineDrag
        {
            internal string Assignment, Category;
            internal FineCell Grab; // From the finger to the lowest corner of the item.
            internal int Width, Height; // On the floor where it was taken.
            internal (int Width, int Height) Size; // In the frame of its room or hallway.
            internal bool Moving;
            internal FineCell? Corner; // Where the finger holds it now.
        }
        private FineDrag fineDrag;
        // The item was let go. The running dungeon says whether it may stand there.
        private bool fineDropped;

        private bool SelectNativeRoom(string definitionId)
        {
            if (!SelectConstructionRoom(definitionId, true)) return false;
            ChooseRoomPlacement(RoomPlacement.AtTheEnd);
            // Rooms that wait for a hallway have no end. The player places freely until they are connected.
            if (automaticRoom?.Reason == AutomaticRoomPlacement.UnfinishedReason) ChooseRoomPlacement(RoomPlacement.Free);
            return true;
        }

        // The list can lie below what the draft already shows. It comes into view by itself, so that nobody has to search for it.
        private void ShowRoomList()
        {
            var list = document.rootVisualElement.Q<ScrollView>("roomChoicesScroll");
            list.schedule.Execute(() => { if (!presentWaits) document.rootVisualElement.Q<ScrollView>("contextDetails").ScrollTo(list); })
                .StartingIn(1).Until(() => !presentWaits);
        }

        private void ChooseRoomPlacement(RoomPlacement placement, string edge = null)
        {
            if (!IsConstructing) return;
            ClearAutomaticRoom();
            roomPlacement = placement; automaticEdge = edge;
            constructionPreview = null;
            RefreshConstructionGuidance(); Present();
        }

        private void ClearAutomaticRoom()
        {
            roomPlacement = RoomPlacement.Free; automaticEdge = null; automaticAnchor = null; automaticOrientation = null;
            automaticRoom = null; automaticQuote = null; automaticTiles = Array.Empty<TileCoordinate>();
        }

        // Shows the room, its hallways and the exit where the game would build them. Nothing is in the draft yet.
        private void ProposeAutomaticRoom()
        {
            world.ClearPreview(); world.ClearMoveGuidance();
            automaticRoom = null; automaticQuote = null; automaticTiles = Array.Empty<TileCoordinate>();
            if (roomPlacement == RoomPlacement.Between && automaticEdge == null) { feedback = "ui.dungeon.automatic.pick_gap"; return; }
            automaticRoom = fineRoomEditor.PlanRoom(draft, new AutomaticRoomRequest { FloorInstanceId = selectedFloor,
                RoomDefinitionId = constructionRequest.RoomDefinitionId, BetweenEdgeId = automaticEdge, Anchor = automaticAnchor, Orientation = automaticOrientation });
            var definition = ConstructionRooms().Single(room => room.RoomDefinitionId == constructionRequest.RoomDefinitionId);
            var limits = new SpatialValidationWorkloadLimits(draftContext.Limits.Canonical.Spatial.MaximumMaterializedTiles);
            if (!automaticRoom.IsValid)
            {
                feedback = automaticRoom.Reason;
                if (automaticAnchor.HasValue && definition.TryResolveGrossTiles(automaticAnchor.Value, automaticOrientation ?? constructionRequest.Orientation,
                        limits, out var refused)) world.PresentRoutePreview(refused.OccupiedTiles, false, null);
                return;
            }
            constructionRequest.Anchor = automaticRoom.Anchor; constructionRequest.Orientation = automaticRoom.Orientation;
            if (definition.TryResolveGrossTiles(automaticRoom.Anchor, automaticRoom.Orientation, limits, out var footprint))
                automaticTiles = footprint.OccupiedTiles.ToArray();
            var halls = automaticRoom.Steps.Where(step => step.RouteRenovation?.Kind == StructuralRouteRenovationKind.Connect)
                .SelectMany(step => step.RouteRenovation.Connection.Passage).ToArray();
            var moved = automaticRoom.Steps.FirstOrDefault(step => step.RouteRenovation?.Kind == StructuralRouteRenovationKind.MoveStructure)?.RouteRenovation;
            IEnumerable<TileCoordinate> exit = Array.Empty<TileCoordinate>();
            if (moved != null && TileFootprintResolver.TryResolveRectangle(draftContext.Production.Catalog.FixedStructures.Single(value =>
                    value.Kind == FixedSpatialStructureKind.CompletionTerminal).GrossFootprint, moved.Anchor, moved.Orientation, limits, out var place)) exit = place.OccupiedTiles;
            world.PresentRoutePreview(automaticTiles.Concat(halls).Concat(exit), true, halls);
            automaticQuote = root.SaveService.PreviewDungeonDraft(root.Save, automaticRoom.Draft);
            feedback = "ui.dungeon.automatic.preview";
        }

        // A tap on the map: the gap first, then another place for the room.
        private void AimAutomaticRoom(TileCoordinate cell)
        {
            if (roomPlacement == RoomPlacement.Between && automaticEdge == null)
            {
                var point = CellCenter(cell);
                string hit = world.SelectCorridor(cell) ?? world.ConnectionVisuals.Where(visual => ((Vector2)visual.Center - point).sqrMagnitude <= .3f)
                    .OrderBy(visual => ((Vector2)visual.Center - point).sqrMagnitude).Select(visual => visual.EdgeId).FirstOrDefault();
                if (DraftSelectedFloor().Layout.Edges.Any(edge => edge.EdgeId == hit && edge.Classification == RouteClassification.Required)) automaticEdge = hit;
            }
            else automaticAnchor = cell;
            ProposeAutomaticRoom(); Present();
        }

        private bool ConfirmAutomaticRoom()
        {
            if (automaticRoom?.IsValid != true || draft.Durability != DraftDurability.Acknowledged) return false;
            var plan = automaticRoom;
            bool built = fineRoomEditor.Build(plan.Steps);
            string reason = fineRoomEditor.Reason;
            ClearConstructionSelection();
            if (fineRoomEditor.Unreadable || !ReplayBuilding()) { draft = null; feedback = reason; RebuildFloor(false); Present(); return false; }
            RebuildFloor(false);
            feedback = built ? "ui.dungeon.automatic.added" : reason;
            RefreshCorridorRenovationConsequences();
            // Something in the old hallway needs a new place: the renovation screen offers what to do with it.
            if (built && displacedCorridorContents.Length > 0) OpenRenovation();
            else if (built) { selectedRoomId = plan.RoomInstanceId; OpenSheet(); world.SelectRoomFootprint(selectedRoomId); }
            Present();
            return built;
        }

        private void PresentAutomaticChoices(VisualElement options)
        {
            var modes = new VisualElement { name = "roomPlacementModes" }; modes.AddToClassList("row"); options.Add(modes);
            foreach (var (mode, key) in new[] { (RoomPlacement.AtTheEnd, "ui.dungeon.automatic.at_end"), (RoomPlacement.Between, "ui.dungeon.automatic.between"),
                (RoomPlacement.Free, "ui.dungeon.automatic.free") })
            {
                var button = new Button(() => ChooseRoomPlacement(mode)) { text = Text(key), name = key };
                if (mode == roomPlacement) button.AddToClassList("selected-floor");
                modes.Add(button);
            }
            if (roomPlacement != RoomPlacement.Between || automaticEdge != null) return;
            // The gaps also as buttons, because a hallway of one tile is small under a finger.
            var floor = DraftSelectedFloor();
            var node = floor.Layout.Nodes.Single(value => value.Kind == FloorRouteNodeKind.Entrance);
            for (int count = 0; count <= floor.Layout.Rooms.Length; count++)
            {
                var edge = floor.Layout.Edges.SingleOrDefault(value => value.Classification == RouteClassification.Required && value.SourceNodeId == node.NodeId);
                if (edge == null) break;
                node = floor.Layout.Nodes.Single(value => value.NodeId == edge.DestinationNodeId);
                string id = edge.EdgeId;
                options.Add(new Button(() => ChooseRoomPlacement(RoomPlacement.Between, id)) { name = "automaticGap", userData = id,
                    text = Format("ui.dungeon.automatic.gap", RouteStructureName(floor, edge.SourceNodeId), RouteStructureName(floor, edge.DestinationNodeId)) });
            }
        }

        private void PresentAutomaticInformation(Label information, Label summary)
        {
            var price = automaticQuote;
            if (automaticRoom?.IsValid != true || price == null) return;
            root.SaveService.RefreshDraftPreviewBalance(price, root.Save.structureRuntime.ManaReserve);
            information.text += "\n" + StructuralEconomyPresenter.Present(price, Text, root.PassiveManaPerHourForPresentation);
            summary.text += (summary.text.Length == 0 ? string.Empty : "\n") + Format("ui.dungeon.construction.proposed_quote",
                StructuralEconomyPresenter.FormatTransactionAmount(price.Cost), StructuralEconomyPresenter.FormatTransactionAmount(price.ResultingMana));
            if (price.IsAffordable) return;
            var affordability = document.rootVisualElement.Q<Label>("constructionAffordability");
            affordability.text = Text("ui.dungeon.construction.unaffordable_draft");
            affordability.style.display = DisplayStyle.Flex;
        }

        // The exact place under a point of the map, in a room or in a hallway. Monsters live in rooms.
        private FineDraftLocation FinePlaceAt(SavedSpatialFloor floor, TileCoordinate cell, Func<string, string, FineDraftLocation> locate, bool monster)
        {
            string room = world.SelectContentRoom(cell), edge = room == null && !monster ? world.SelectCorridor(cell) : null;
            return room == null && edge == null ? null : locate(room, edge);
        }

        private SpatialValidationWorkloadLimits FineWorkload => new SpatialValidationWorkloadLimits(draftContext.SpatialLimits.Spatial.MaximumMaterializedTiles);
        private static FineCell FineCellAt(Vector2 point) =>
            new FineCell(Mathf.FloorToInt(point.x * FineProjection.Scale), Mathf.FloorToInt(point.y * FineProjection.Scale));

        // Whether the draft already gave this item a place after its hallway changed.
        private bool HasNewPlace(string assignment) => fineRoomEditor?.Changes.Any(change =>
            (change.FineRoomContent as FineRoomCustodyIntent)?.Redeployments.Any(item => item.AssignmentId == assignment) == true) == true;

        private void PickTrapPlace()
        {
            ResetRenovationSelection();
            // The dungeon answers for finished hallways only.
            if (!draft.IsStructurallyValid) feedback = "ui.dungeon.automatic.trap_after_hallways";
            else { pickingContentDestination = true; feedback = null; }
            ShowRenovationMap();
        }

        private void AskTrapPlace(Vector2 point, TileCoordinate cell)
        {
            var item = ActiveDisplacedContent;
            var floor = DraftSelectedFloor();
            var place = FinePlaceAt(floor, cell, (room, edge) => FineDraftActions.Locate(floor, draftContext.Production.Catalog, FineWorkload,
                room, edge, FineCellAt(point), 0), false);
            if (place == null) feedback = "ui.dungeon.fine.outside_site";
            else if (fineRoomEditor.PreviewMove(item.AssignmentId, selectedFloor, place,
                displacedCorridorContents.Select(value => value.AssignmentId).ToArray())) feedback = null;
            else feedback = fineRoomEditor.Reason;
            ShowRenovationMap();
        }

        // The answer of the running dungeon. A good place is taken at once, as in the current game, and one step back undoes it.
        private void FinishTrapMove()
        {
            string moved = (fineRoomEditor.Proposal as FineRoomCustodyIntent)?.Redeployments.FirstOrDefault()?.AssignmentId;
            var cells = moved == null ? null : fineRoomEditor.Candidate?.Footprints[moved];
            string floor = fineRoomEditor.Proposal.FloorInstanceId;
            bool accepted = fineRoomEditor.Candidate != null && fineRoomEditor.Accept();
            string reason = fineRoomEditor.Reason;
            if (!accepted) fineRoomEditor.Forget();
            ResetRenovationSelection();
            if (!ReplayBuilding()) return;
            RefreshCorridorRenovationConsequences();
            RebuildFloor(false);
            if (accepted) world.PresentFinePlacementPreview(floor, cells);
            pickingContentDestination = !accepted && ActiveDisplacedContent != null;
            feedback = accepted ? "ui.dungeon.automatic.trap_moved" : reason;
            ShowRenovationMap();
        }

        private bool TryBeginFineDrag(Vector2 point, bool touch)
        {
            if (fineRoomEditor.Saving != null || fineRoomEditor.Unreadable || fineDropped) return false;
            var position = viewport.ScreenToWorld(point);
            string id = world.SelectFineRoomContent(position)?.AssignmentId ?? world.SelectFineCorridorContent(position, corridorContents)?.AssignmentId ??
                world.MonsterSpriteAt(position, out _)?.AssignmentId;
            if (id == null || fineRoomEditor.Placement(id)?.InCustody != false ||
                !fineRoomEditor.Footprints.TryGetValue(id, out var cells) || cells.Count == 0) return false;
            var corner = new FineCell(cells.Min(cell => cell.X), cells.Min(cell => cell.Y));
            var finger = FineCellAt(position);
            var from = renderState.Floors.Single(floor => floor.FloorInstanceId == selectedFloor);
            string category = renderState.Floors.SelectMany(floor => floor.RoomContents.Assignments).SingleOrDefault(item => item.AssignmentId == id)?.CategoryId ??
                corridorContents.Single(item => item.AssignmentId == id).CategoryId;
            fineDrag = new FineDrag { Assignment = id, Category = category, Grab = new FineCell(corner.X - finger.X, corner.Y - finger.Y),
                Width = cells.Max(cell => cell.X) - corner.X + 1, Height = cells.Max(cell => cell.Y) - corner.Y + 1,
                Size = FineDraftActions.SizeInFrame(from, draftContext.Production.Catalog, FineWorkload, fineRoomEditor.Placement(id), cells) };
            dragFloor = selectedFloor; dragIsTouch = touch; dragOrigin = point;
            dragViewport = viewport.ScreenRect; dragCenter = viewport.Center; dragSize = viewport.Size;
            return true;
        }

        // Where the item would stand if it were let go here: the nearest place inside the room or hallway under its middle.
        private FineDraftLocation FineDragPlace(FineCell corner, out IReadOnlyList<FineCell> cells)
        {
            cells = FineBox(corner, fineDrag.Width, fineDrag.Height);
            var floor = renderState.Floors.SingleOrDefault(item => item.FloorInstanceId == selectedFloor);
            var item = fineRoomEditor.Placement(fineDrag.Assignment);
            if (floor == null || item == null) return null;
            var middle = FineProjection.StructuralTile(corner.Offset(fineDrag.Width / 2, fineDrag.Height / 2));
            IReadOnlyList<FineCell> snapped = null;
            var place = FinePlaceAt(floor, middle, (room, edge) => FineDraftActions.LocateBox(floor, draftContext.Production.Catalog, FineWorkload,
                room, edge, corner, middle, fineDrag.Size, (int)item.Orientation, out snapped), fineDrag.Category == MvpDungeonPlacementIds.MonsterCategoryId);
            if (place != null) cells = snapped;
            return place;
        }

        // True when this input belongs to the item and not to the map.
        private bool ReadFineDrag(Vector2 point, bool pressed, Vector2? second, int id, Vector2? touchRelease, bool cancelled)
        {
            if (cancelled || !EditsFineContents || fineRoomEditor.Saving != null || dragFloor != selectedFloor || dragViewport != viewport.ScreenRect ||
                dragCenter != viewport.Center || dragSize != viewport.Size || modal.style.display == DisplayStyle.Flex)
            {
                CancelFineDrag(); gesture.Cancel();
                return true;
            }
            if (second.HasValue && pressed)
            {
                CancelFineDrag(); gesture.Begin(point, IsChrome(point, id));
                return false;
            }
            float slop = presentationPolicy.TapSlopPhysicalUnits * pixelsPerPhysicalUnit;
            if (pressed && id == primaryTouchId)
            {
                fineDrag.Moving |= (point - dragOrigin).sqrMagnitude > slop * slop;
                if (fineDrag.Moving) HangFineItem(point, viewport.ScreenRect.Contains(point) && !IsChrome(point, id));
                return true;
            }
            Vector2? release = dragIsTouch ? touchRelease : point;
            bool overMap = !pressed && release.HasValue && viewport.ScreenRect.Contains(release.Value) && !IsChrome(release.Value, primaryTouchId);
            pointerDown = false;
            if (!overMap) { CancelFineDrag(); return true; }
            if (!fineDrag.Moving) { fineDrag = null; TapWorld(viewport.ScreenToWorld(dragOrigin)); return true; }
            DropFineItem(release.Value);
            return true;
        }

        private FineCell FineCornerAt(Vector2 point)
        {
            var finger = FineCellAt(viewport.ScreenToWorld(point));
            return finger.Offset(fineDrag.Grab.X, fineDrag.Grab.Y);
        }

        private static IReadOnlyList<FineCell> FineBox(FineCell corner, int width, int height) => Enumerable.Range(0, width * height)
            .Select(index => corner.Offset(index % width, index / width)).ToArray();

        // The outline follows the finger. It turns red where the item cannot stand.
        private void HangFineItem(Vector2 point, bool overMap)
        {
            if (!overMap)
            {
                if (fineDrag.Corner.HasValue) { fineDrag.Corner = null; world.PresentFinePlacementPreview(null, null); }
                return;
            }
            var corner = FineCornerAt(point);
            if (fineDrag.Corner?.Equals(corner) == true) return;
            fineDrag.Corner = corner;
            var place = FineDragPlace(corner, out var cells);
            world.PresentFinePlacementPreview(selectedFloor, cells, place == null ? presentationPolicy.InvalidColor : (Color?)null);
            // One question at a time. The next one follows with the next movement or with the drop.
            if (place != null && !fineRoomEditor.Calculating) fineRoomEditor.PreviewMove(fineDrag.Assignment, selectedFloor, place);
        }

        // The answer for a place that the item only hangs over. True when it was one.
        private bool AnswerFineDrag()
        {
            if (fineDrag?.Moving != true || fineRoomEditor.Proposal == null) return false;
            var asked = (fineRoomEditor.Proposal as FineRoomCustodyIntent)?.Redeployments.FirstOrDefault()?.Location ??
                fineRoomEditor.Proposal.Moves.FirstOrDefault()?.Destination ?? (fineRoomEditor.Proposal as FineRoomRosterIntent)?.Transfers.FirstOrDefault()?.Location;
            if (!fineDrag.Corner.HasValue) return true;
            var place = FineDragPlace(fineDrag.Corner.Value, out var cells);
            if (place == null) return true;
            if (asked != null && JsonUtility.ToJson(asked) == JsonUtility.ToJson(place))
                world.PresentFinePlacementPreview(selectedFloor, cells,
                    fineRoomEditor.Candidate == null ? presentationPolicy.InvalidColor : (Color?)null);
            else fineRoomEditor.PreviewMove(fineDrag.Assignment, selectedFloor, place); // The finger went on meanwhile.
            return true;
        }

        private void DropFineItem(Vector2 point)
        {
            var place = FineDragPlace(FineCornerAt(point), out _);
            string id = fineDrag.Assignment, category = fineDrag.Category;
            fineDrag = null;
            ClearFineSelection();
            world.PresentFinePlacementPreview(null, null);
            fineCategory = category;
            if (place == null) feedback = "ui.dungeon.fine.outside_site";
            else
            {
                fineRoom = place.RoomInstanceId; fineEdge = place.EdgeId;
                fineDropped = fineRoomEditor.PreviewMove(id, selectedFloor, place);
                feedback = fineDropped ? null : fineRoomEditor.Reason ?? "ui.dungeon.fine.choose";
            }
            Present();
        }

        // As in the current game the drop is the decision. One step back undoes it.
        private void FinishFineDrop()
        {
            fineDropped = false;
            if (fineRoomEditor.Candidate != null) { ConfirmFineRoomChange(); return; }
            string reason = fineRoomEditor.Reason;
            fineRoomEditor.Forget();
            feedback = reason;
            RebuildFloor(false); Present();
        }

        private void CancelFineDrag()
        {
            if (fineDrag == null) return;
            bool moving = fineDrag.Moving;
            fineDrag = null;
            if (!moving) return;
            fineRoomEditor?.Forget();
            world.PresentFinePlacementPreview(null, null);
        }
    }
}
