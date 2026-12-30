using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace DungeonBuilder.M0
{
    // The screens of a running native dungeon. Nothing here saves: every action is a request to the dungeon, and the
    // screen reports it as done only when its save is on disk and the dungeon shows it.
    public sealed partial class ProductionDungeonController
    {
        private FineRoomEditor fineRoomEditor;
        private string fineRoom, fineEdge, fineCategory, fineOption, fineAssignment;
        private int fineQuarterTurns;
        private bool fineReplacing, fineReviewing;
        private string nativeDoneKey, nativeDoneFocus, nativeFailedFocus;
        private NativePlay presentedNative;
        private FineLiveDungeon.AwayReport presentedAway;
        private FineLiveDungeon.PlayerAction nativeAction;
        private FineLiveDungeon.State presentedNativeStatus;
        private string presentedNativeLayout;
        private SaveData presentedFineRuntime;
        // What the edit screen offers for mana, so that it follows the mana of the running dungeon.
        private readonly List<(Button Button, Label Why, Func<FineRoomEditor.Affordability> Now)> fineOffers =
            new List<(Button, Label, Func<FineRoomEditor.Affordability>)>();

        private bool IsNative => root.IsNativePlay;
        private FineLiveDungeon Live => root.Native?.Live;
        private string NativeStopKey => IsNative ? Live?.StopMessageKey : null;
        private bool NativeWaiting => nativeAction != null || fineRoomEditor?.Saving != null;
        private bool SavesSlowly => IsNative && Live?.SavesSlowly == true;
        private string NativeSavingKey => SavesSlowly ? "ui.native.saving.slow" : NativeWaiting ? "ui.living.save_pending" : null;
        private bool presentedSlowSave;
        private bool CanActNative => Live?.Status == FineLiveDungeon.State.Running && !NativeWaiting;

        // Showing something builds the lists anew, and the running dungeon has news several times a second. A button that disappears
        // under a finger never hears that the finger left. One that disappears while it leaves swallows the next touch. So the
        // screen waits until the frame after.
        private bool presentWaits;
        private bool HoldsButton()
        {
            if (!IsNative) return false;
            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.isPressed || mouse.leftButton.wasReleasedThisFrame) &&
                IsChrome(mouse.position.ReadValue(), mouse.deviceId)) return true;
            if (Touchscreen.current != null)
                foreach (var touch in Touchscreen.current.touches)
                    if ((touch.press.isPressed || touch.press.wasReleasedThisFrame) && IsChrome(touch.position.ReadValue(), touch.touchId.ReadValue())) return true;
            return false;
        }

        private void UpdateNative()
        {
            if (!IsNative) return;
            if (presentWaits) Present();
            if (Live == null) return;
            if (!ReferenceEquals(presentedNative, root.Native))
            {
                // The save was opened again after a failure. The editor belonged to the dungeon that ended.
                bool reopened = presentedNative != null;
                presentedNative = root.Native;
                if (reopened) { nativeAction = null; CloseFineRoomEditor(); Present(); }
            }
            if (nativeAction != null && Live.Settled(nativeAction))
            {
                var action = nativeAction;
                nativeAction = null;
                bool done = action.State == FineLiveDungeon.ActionState.Done;
                root.RefreshNativePicture();
                feedback = done ? nativeDoneKey : ActionMessage(action);
                Present();
                document.rootVisualElement.Q<Button>(done ? nativeDoneFocus : nativeFailedFocus).Focus();
            }
            if (fineRoomEditor?.Saving != null && Live.Settled(fineRoomEditor.Saving))
            {
                if (fineRoomEditor.Saving.State == FineLiveDungeon.ActionState.Done)
                {
                    CloseFineRoomEditor();
                    root.RefreshNativePicture();
                    feedback = "ui.dungeon.committed";
                }
                else { fineRoomEditor.ResumeAfterFailure(); feedback = fineRoomEditor.Reason; }
                // The next answer tells whether the draft goes on with its rooms.
                RebuildFloor(false); Present();
            }
            if ((fineDrag != null || !HoldsButton()) && fineRoomEditor?.Poll() == true && !AnswerFineDrag())
            {
                bool review = fineReviewing;
                fineReviewing = false;
                if (!fineRoomEditor.IsComplete) OpenNativeBuilding();
                if (fineDropped && fineRoomEditor.Proposal != null) FinishFineDrop();
                else if (IsEditing && fineRoomEditor.Proposal != null) FinishTrapMove();
                else if (IsEditing) PresentBuildingAnswer();
                else if (fineRoomEditor.Reason != null) feedback = fineRoomEditor.Reason;
                else if (fineRoomEditor.Proposal != null)
                    feedback = fineRoomEditor.Proposal is FineRoomRosterIntent roster && roster.Purchases.Length + roster.Transfers.Length == 0
                        ? roster.Advances.Length > 0 ? "ui.dungeon.fine.upgrade_review" : RetireReviewKey : "ui.dungeon.content.preview";
                if (fineRoomEditor.Proposal == null) RebuildFloor(false);
                Present();
                if (review && fineRoomEditor.Reason == null) ShowFineRoomReview();
            }
            if (EditsFineContents && !ReferenceEquals(presentedFineRuntime, root.Save)) PresentFineMana();
            KeepBuildingDraft();
            UpdateNativeFloors();
            UpdateMonsterBlocker();
            UpdateToldDungeon();
            if (presentedSlowSave != SavesSlowly) { presentedSlowSave = SavesSlowly; Present(); }
            if (presentedNativeStatus != Live.Status) { presentedNativeStatus = Live.Status; Present(); }
            var away = root.NativePicture?.Away;
            // Another question on the screen is answered first.
            if (away != null && !ReferenceEquals(away, presentedAway) && modal.style.display != DisplayStyle.Flex)
            {
                presentedAway = away;
                ShowAway(away);
            }
        }

        private void ShowAway(FineLiveDungeon.AwayReport away)
        {
            ShowModal("ui.native.away.title", () => { }, "ui.native.away.close");
            document.rootVisualElement.Q<Button>("cancel").style.display = DisplayStyle.None;
            document.rootVisualElement.Q<Label>("modalText").text = AwayText(away);
            document.rootVisualElement.Q<Button>("confirm").Focus();
        }

        private string AwayText(FineLiveDungeon.AwayReport away)
        {
            if (away.ClockMovedBack) return Text("ui.native.away.title") + "\n\n" +
                Format("ui.native.away.clock", away.CountsFrom.ToDateTimeOffset().LocalDateTime.ToString("g", Culture));
            var changes = away.Changes;
            string duration = Duration(TimeSpan.FromSeconds(away.Seconds));
            return Text("ui.native.away.title") + "\n\n" + string.Join("\n", new[] {
                Format("ui.native.away.time", duration),
                Format("ui.native.away.earned", Mana(changes.ManaEarned)),
                changes.CapacityReached ? Text("ui.native.away.capacity") : null,
                changes.HealingSpent > 0 ? Format("ui.native.away.healing", Mana(changes.HealingSpent)) : null,
                changes.RepairSpent > 0 ? Format("ui.native.away.repair", Mana(changes.RepairSpent)) : null,
                changes.ResearchFinished ? Text("ui.native.away.research") : null,
                Format("ui.native.away.wallet", Mana(changes.ManaAfter), Mana(changes.ManaCapacity)) }.Where(line => line != null));
        }

        // The key a player reads when an action did not happen.
        private static string ActionMessage(FineLiveDungeon.PlayerAction action) =>
            action.State == FineLiveDungeon.ActionState.Refused ? action.Reason : action.MessageKey;

        // A refused change always says why: with the numbers when it is about mana, and with the reason code when the string
        // table has no text for it. Null for every other message.
        private string NativeRefusal(string key)
        {
            if (!IsNative || key == null) return null;
            if (key == RetireReviewKey) return Format(key, Mana(fineRoomEditor?.ProposalRefund ?? 0));
            var shortage = key == fineRoomEditor?.Reason ? fineRoomEditor.Shortage() : null;
            if (shortage.HasValue) return ShortageText(shortage.Value);
            return root.Content.GetString(ConstructionReason(key), null) == null ? Format("ui.dungeon.fine.refused", key) : null;
        }

        private string ShortageText(FineRoomEditor.Affordability mana) =>
            Format(mana.Added > 0 ? "ui.dungeon.fine.cannot_afford_monster" : "ui.dungeon.fine.cannot_afford",
                Mana(mana.Price), Mana(mana.Added), Mana(mana.Usable), Mana(mana.Total), Mana(mana.Held));

        // Rounded down, so that the screen never promises mana that is not there.
        private string Mana(double value) => PlayerManaPresentationFormatter.FormatDiscreteAmount(Math.Floor(value * 10) / 10, Culture);

        private void OfferFine(VisualElement choices, Action choose, string text, Func<FineRoomEditor.Affordability> now)
        {
            var button = new Button(choose) { text = text };
            var why = new Label { name = "cannotAfford" };
            choices.Add(button); choices.Add(why);
            fineOffers.Add((button, why, now));
        }

        private void PresentFineMana()
        {
            presentedFineRuntime = root.Save;
            foreach (var (button, why, now) in fineOffers)
            {
                var mana = now();
                button.SetEnabled(mana.IsAffordable);
                why.text = mana.IsAffordable ? string.Empty : ShortageText(mana);
                why.style.display = mana.IsAffordable ? DisplayStyle.None : DisplayStyle.Flex;
            }
            bool selectedSite = fineRoom != null || fineEdge != null;
            // The hint is shown once: here, or as the message above.
            string hint = selectedSite ? "ui.dungeon.fine.choose" : "ui.dungeon.fine.select_room";
            document.rootVisualElement.Q<Label>("contentCapacity").text = string.Join("\n", new[] { hint == feedback ? null : Text(hint), FineCapacityText(),
                Format("ui.dungeon.fine.usable_after_draft", Mana(Math.Max(0, fineRoomEditor.ManaAfterDraft - fineRoomEditor.HeldBack)),
                    Mana(fineRoomEditor.HeldBack)),
                fineRoomEditor.Changes.Count == 0 ? null : Format("ui.dungeon.fine.draft_count", fineRoomEditor.Changes.Count) }
                .Where(line => line != null));
        }

        // As in the current game: how full the room or hallway is, and which research gives another place for a trap.
        private string FineCapacityText()
        {
            if (fineEdge != null)
            {
                var edge = renderState.Floors.SingleOrDefault(item => item.FloorInstanceId == selectedFloor)?.Layout.Edges
                    .SingleOrDefault(item => item.EdgeId == fineEdge && item.ConnectionKind == FloorRouteConnectionKind.PhysicalCorridor);
                return edge == null ? null : CorridorTrapCapacityText(edge, false);
            }
            if (fineRoom == null || fineCategory == null || !(fineRoomEditor.RoomUse(selectedFloor, fineRoom, fineCategory) is var (used, maximum))) return null;
            return Format("ui.dungeon.content.capacity", Text(fineCategory == MvpDungeonPlacementIds.MonsterCategoryId ? "ui.dungeon.category.monsters" :
                fineCategory == MvpDungeonPlacementIds.TrapCategoryId ? "ui.dungeon.category.traps" : "ui.dungeon.category.loot"), used, maximum);
        }

        private void RetryNative() { root.RetryNativePlay(); Present(); }

#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
        /// <summary>The whole floor with its symbols or with its pictures, to compare what the screen shows.</summary>
        internal DungeonPictureCheck CheckPictures(float pixelsPerTile, bool symbols)
        {
            world.PresentScale(pixelsPerTile, 1, Time.unscaledTime, root.Save.trapApparatus, symbols ? 1 : float.PositiveInfinity);
            var area = world.Bounds;
            return new DungeonPictureCheck(world, presentationPolicy, worldCamera, new Rect(area.x - 1, area.y - 1, area.width + 2, area.height + 2));
        }

        // Only for play tests: a preview must not end because the mana is used up, and the owner tries how large figures should be.
        // At the right edge of the map, so that they take no room from the buttons of the game.
        private void AddPreviewTools()
        {
            // The normal game in the Editor has no preview settings and no such buttons.
            if (root.PreviewFigureScales is not float[] sizes) return;
            var tools = new VisualElement { name = "previewTools", pickingMode = PickingMode.Ignore };
            tools.style.position = Position.Absolute; tools.style.right = 4; tools.style.top = 4;
            // Beside each other where there is room, and never over the buttons at the left edge.
            tools.style.flexDirection = FlexDirection.Row; tools.style.flexWrap = Wrap.Wrap; tools.style.justifyContent = Justify.FlexEnd; tools.style.maxWidth = Length.Percent(75);
            var refill = new Button { name = "refillPreviewMana", text = Text("ui.native.preview.refill_mana") };
            refill.clicked += () =>
            {
                if (CanActNative && !NeedsFirstRoom) Begin(root.RefillPreviewMana(), "ui.native.preview.mana_refilled", refill.name, refill.name);
            };
            tools.Add(refill);
            var known = new Button { name = "previewReports", text = Text("ui.native.preview.reports") };
            known.clicked += () =>
            {
                if (CanActNative && !NeedsFirstRoom) Begin(root.ChangePreviewReports(), "ui.native.preview.reports_changed", known.name, known.name);
            };
            tools.Add(known);
            var size = new Button { name = "previewFigureSize" };
            void ShowSize() => size.text = Format("ui.native.preview.figure_size", Mathf.RoundToInt(world.FigureScale * 100));
            size.clicked += () =>
            {
                int now = Array.FindIndex(sizes, value => Mathf.Approximately(value, world.FigureScale));
                world.TryFigureScale(sizes[(now + 1) % sizes.Length]);
                ShowSize();
            };
            ShowSize();
            tools.Add(size);
            document.rootVisualElement.Q("mapArea").Add(tools);
            SizeForReadingAndTouch(tools);
        }
#endif

        private void BuildNativeFirstRoom()
        {
            if (!CanActNative) return;
            Begin(root.Native.BuildFirstRoom(), null, "edit", "buildFirstRoom");
        }

        // An action outside the editor. The screen waits for its save and then goes on.
        private void Begin(FineLiveDungeon.PlayerAction action, string doneKey, string doneFocus, string failedFocus)
        {
            nativeAction = action; nativeDoneKey = doneKey; nativeDoneFocus = doneFocus; nativeFailedFocus = failedFocus;
            feedback = null;
            Present();
        }

        private void EnterFineRoomEdit()
        {
            if (!CanActNative) return;
            bool older = ShowsEnteredFloor;
            fineRoomEditor = root.Native.OpenRoomEditor();
            string retainedRoom = ContextRoomId, retainedEdge = selectedEdgeId;
            CloseReplay();
            CloseSheet();
            ClearFineSelection();
            fineRoom = retainedRoom;
            fineEdge = retainedRoom == null ? retainedEdge : null;
            feedback = fineRoomEditor.Reason ?? "ui.dungeon.fine.select_room";
            if (fineRoomEditor.Changes.Count > 0)
            {
                selectedFloor = fineRoomEditor.LastFloor;
                feedback = "ui.dungeon.content.confirmed";
            }
            // The view showed the floor of the party inside. The editor shows the floor as it is now.
            if (older) RebuildFloor(false);
            Present();
        }

        private void CloseFineRoomEditor()
        {
            draft = null; buildingObstacle = null;
            CloseSheet();
            ClearFineSelection();
            fineRoomEditor = null;
            fineReviewing = false;
            world?.PresentFinePlacementPreview(null, null);
            renderState = draftContext.Copy(root.Save.validatedCanonicalSpatialState);
        }

        private void ClearFineSelection(bool keepRoom = false)
        {
            if (!keepRoom) { fineRoom = null; fineEdge = null; }
            fineCategory = fineOption = fineAssignment = null;
            fineQuarterTurns = 0;
            fineReplacing = fineReviewing = fineDropped = false;
            fineRoomEditor?.Forget();
            world?.ClearPreview();
        }

        private void TapFineRoom(Vector2 point, TileCoordinate cell)
        {
            if (fineRoomEditor.Saving != null || fineRoomEditor.Unreadable) return;
            var floor = renderState.Floors.SingleOrDefault(item => item.FloorInstanceId == selectedFloor);
            if (floor == null) return;
            string target = world.SelectContentRoom(cell);
            if (fineAssignment != null && fineRoom == null && fineEdge == null)
            {
                // It comes along from another floor, so this tap chooses its new room or corridor as well.
                fineRoom = target;
                fineEdge = target == null && fineCategory != MvpDungeonPlacementIds.MonsterCategoryId ? world.SelectCorridor(cell) : null;
                if (fineRoom == null && fineEdge == null) { RefuseOutsideSite(); return; }
            }
            if (fineOption == null && fineAssignment == null)
            {
                fineRoom = target;
                fineEdge = target == null ? world.SelectCorridor(cell) : null;
                ClearFineSelection(keepRoom: true);
                feedback = fineRoom == null && fineEdge == null ? "ui.dungeon.fine.select_room" : "ui.dungeon.fine.choose";
                Present();
                return;
            }
            var floorCell = new FineCell(Mathf.FloorToInt(point.x * FineProjection.Scale), Mathf.FloorToInt(point.y * FineProjection.Scale));
            // Something the player owns may go to another room or hallway of the floor with the same tap.
            if (fineAssignment != null && !fineReplacing)
            {
                string site = target == null && fineCategory != MvpDungeonPlacementIds.MonsterCategoryId ? world.SelectCorridor(cell) : null;
                if (target == null && site == null) { RefuseOutsideSite(); return; }
                fineRoom = target; fineEdge = site;
            }
            var destination = fineEdge == null && (target == null || target != fineRoom) ? null : FineDraftActions.Locate(floor,
                draftContext.Production.Catalog, FineWorkload, fineEdge == null ? fineRoom : null, fineEdge, floorCell, fineQuarterTurns);
            if (destination == null) { RefuseOutsideSite(); return; }
            FineRoomContentIntent intent;
            var existing = fineAssignment == null ? null : fineRoomEditor.Placement(fineAssignment);
            if (existing == null)
                intent = WithLevel(new FineRoomContentIntent { Purchases = new[] { NewFinePurchase(destination) } });
            else if (fineReplacing && !existing.InCustody && fineCategory != MvpDungeonPlacementIds.LootNodeCategoryId)
            {
                // As today, a replaced monster or trap leaves for good and gives mana back. Loot goes into storage.
                var replacement = FineRoomRosterIntent.From(WithLevel(new FineRoomContentIntent { Purchases = new[] { NewFinePurchase(destination) } }));
                replacement.Retirements = new[] { Retirement(fineAssignment) };
                intent = replacement;
            }
            else if (fineReplacing && !existing.InCustody)
                intent = new FineRoomCustodyIntent { RemovalIdentity = fineRoomEditor.RemovalIdentity,
                    Returns = new[] { fineAssignment }, Purchases = new[] { NewFinePurchase(destination) } };
            else
            {
                if (!fineRoomEditor.PreviewMove(fineAssignment, selectedFloor, destination))
                    feedback = fineRoomEditor.Reason ?? "ui.dungeon.content.position_hint"; // It may be there already.
                Present();
                return;
            }
            PreviewFineRoomIntent(intent);
        }

        // A monster above the first level is bought together with its levels.
        private FineRoomContentIntent WithLevel(FineRoomContentIntent intent)
        {
            if (fineCategory != MvpDungeonPlacementIds.MonsterCategoryId || monsterRecruitmentLevel == recoveryPresentationRules.InitialLevel) return intent;
            var roster = FineRoomRosterIntent.From(intent);
            roster.PurchaseLevels = new[] { monsterRecruitmentLevel };
            return roster;
        }

        private FineRetirement Retirement(string id) => new FineRetirement { AssignmentId = id, OptionId = FineOptionOf(id), Level = fineRoomEditor.Level(id) };

        private string FineOptionOf(string id) => fineRoomEditor.Spatial.Floors.SelectMany(floor => floor.RoomContents.Assignments)
            .Where(item => item.AssignmentId == id).Select(item => item.OptionId)
            .Concat(fineRoomEditor.Spatial.LifecycleAndOwnership.ReturnedContents.Where(item => item.AssignmentId == id).Select(item => item.OptionId))
            .Concat(fineRoomEditor.Corridors?.Assignments.Where(item => item.AssignmentId == id).Select(item => item.OptionId) ?? Array.Empty<string>())
            .First();

        // Something that was chosen to be moved stays chosen while the player looks for its new floor.
        private string ReleaseFineSelection(out string category, out int turns)
        {
            category = fineCategory; turns = fineQuarterTurns;
            string carried = fineReplacing ? null : fineAssignment;
            ClearFineSelection();
            return carried;
        }

        private void CarryFineSelection(string assignment, string category, int turns)
        {
            if (assignment == null) return;
            fineAssignment = assignment; fineCategory = category; fineQuarterTurns = turns;
            feedback = "ui.dungeon.fine.move_floor";
        }

        private void RefuseOutsideSite()
        {
            fineRoomEditor.Forget(); feedback = "ui.dungeon.fine.outside_site"; Present();
        }

        private FineRoomPurchase NewFinePurchase(FineDraftLocation location) =>
            new FineRoomPurchase { CategoryId = fineCategory, OptionId = fineOption, Location = location };

        private void PreviewFineRoomIntent(FineRoomContentIntent intent)
        {
            fineDropped = false;
            intent.FloorInstanceId = selectedFloor;
            intent.PriceIdentity = fineRoomEditor.PriceIdentity;
            // The answer of the running dungeon arrives within a few frames.
            if (!fineRoomEditor.Preview(intent)) feedback = fineRoomEditor.Reason;
            Present();
        }

        private bool ConfirmFineRoomChange()
        {
            if (fineRoomEditor.Proposal == null || fineRoomEditor.Candidate == null) return false;
            bool accepted = fineRoomEditor.Accept();
            string category = fineCategory;
            if (accepted) { ClearFineSelection(keepRoom: true); fineCategory = category; }
            feedback = accepted ? "ui.dungeon.content.confirmed" : fineRoomEditor.Reason;
            RebuildFloor(false); Present();
            return accepted;
        }

        // First drops a change that is only tried out, then takes back the last one in the draft.
        private void CancelFineRoomChange()
        {
            if (fineRoomEditor.Saving != null) return;
            if (fineRoomEditor.Proposal != null)
            {
                fineRoomEditor.Forget();
                feedback = "ui.dungeon.fine.choose";
            }
            else
            {
                ClearFineSelection(keepRoom: true);
                feedback = fineRoomEditor.Undo() ? "ui.dungeon.fine.choose" : fineRoomEditor.Reason;
            }
            RebuildFloor(false); Present();
        }

        // The chosen room or hallway is not in the draft any more: a step back removed it, or it is on another floor.
        private void ForgetMissingSite()
        {
            if (fineRoomEditor.Calculating || fineRoom == null && fineEdge == null) return;
            var layout = fineRoomEditor.Spatial.Floors.SingleOrDefault(item => item.FloorInstanceId == selectedFloor)?.Layout;
            if (layout != null && (fineRoom != null ? layout.Rooms.Any(item => item.RoomInstanceId == fineRoom) :
                layout.Edges.Any(item => item.EdgeId == fineEdge))) return;
            ClearFineSelection();
            feedback = "ui.dungeon.fine.select_room";
        }

        private void PresentFineRoomEdit()
        {
            ForgetMissingSite();
            var ui = document.rootVisualElement;
            var proposal = fineRoomEditor.Proposal;
            bool saving = fineRoomEditor.Saving != null, editable = !saving && !fineRoomEditor.Unreadable;
            safe.EnableInClassList("editing", true);
            safe.EnableInClassList("normal-mode", false);
            ui.Q<Label>("mode").text = Text("ui.dungeon.edit_mode");
            ui.Q<Label>("sheetTitle").text = Text("ui.dungeon.sheet.edit");
            ui.Q("floorSummary").style.display = DisplayStyle.None;
            ui.Q("constructionCategories").style.display = DisplayStyle.Flex;
            ui.Q("contextDetails").style.display = DisplayStyle.Flex;
            ui.Q("edit").style.display = DisplayStyle.None;
            ui.Q("editActions").style.display = DisplayStyle.Flex;
            ui.Q<Button>("discard").SetEnabled(!saving);
            ui.Q("replayRun").style.display = DisplayStyle.None;
            ui.Q<Button>("roomsCategory").EnableInClassList("selected-floor", false);
            ui.Q("roomContentPanel").style.display = DisplayStyle.Flex;
            ui.Q("contentBrowserSelector").style.display = DisplayStyle.None;
            ui.Q("contentPlacementActions").style.display = editable && (proposal != null || fineRoomEditor.Changes.Count > 0)
                ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("confirmContent").SetEnabled(editable && proposal != null && fineRoomEditor.Candidate != null);
            bool placing = !(proposal is FineRoomRosterIntent change) || change.Purchases.Length + change.Transfers.Length > 0;
            ui.Q<Button>("confirmContent").text = Text(placing ? "ui.dungeon.construction.confirm" : "ui.dungeon.fine.add_to_draft");
            ui.Q<Button>("cancelContent").text = Text(proposal != null ? "ui.dungeon.construction.cancel" : "ui.dungeon.fine.undo");
            bool selectedSite = fineRoom != null || fineEdge != null;
            // Corridors hold traps and loot. Monsters live in rooms.
            foreach (var (name, id) in new[] { ("monstersCategory", MvpDungeonPlacementIds.MonsterCategoryId),
                ("trapsCategory", MvpDungeonPlacementIds.TrapCategoryId), ("lootCategory", MvpDungeonPlacementIds.LootNodeCategoryId) })
            {
                var button = ui.Q<Button>(name);
                button.SetEnabled(editable && (fineRoom != null || fineEdge != null && id != MvpDungeonPlacementIds.MonsterCategoryId));
                button.EnableInClassList("selected-floor", fineCategory == id);
                button.tooltip = Text(selectedSite ? "ui.dungeon.fine.choose" : "ui.dungeon.fine.select_room");
            }
            var choices = ui.Q("contentChoices");
            ArrangeCatalog(choices.GetFirstAncestorOfType<ScrollView>());
            choices.Clear(); fineOffers.Clear();
            world.SetEdit(true);
            if (fineRoom != null) world.PresentFineRoomPlacementGrid(fineRoom);
            else if (fineEdge != null) world.PresentFineCorridorPlacementGrid(fineEdge);
            string category = fineCategory;
            PresentRecruitmentLevel(ui, editable && selectedSite && category == MvpDungeonPlacementIds.MonsterCategoryId &&
                (fineAssignment == null || fineReplacing), null);
            if (editable && selectedSite && category != null)
            {
                if (fineOption != null || fineAssignment != null)
                    choices.Add(new Button(() => { fineQuarterTurns = (fineQuarterTurns + 1) % 4; fineRoomEditor.Forget(); Present(); })
                        { text = Text("ui.dungeon.fine.rotate") });
                // Below each kind of monster stand its forms.
                foreach (string optionId in draftContext.Configuration.MvpPlacementEffects.Where(item => item.CategoryId == category)
                    .Select(item => item.OptionId).OrderBy(id => id, StringComparer.Ordinal)
                    .SelectMany(id => MonsterProgression.ClassesOf(id).Where(MonsterProgression.IsForm).Prepend(id)))
                {
                    int level = category == MvpDungeonPlacementIds.MonsterCategoryId ? monsterRecruitmentLevel : 0;
                    if (!fineRoomEditor.TryPrice(category, optionId, level, out double mana)) continue;
                    if (fineRoomEditor.MissingResearch(optionId) is ResearchProjectCatalog.Project missing)
                    {
                        var locked = new Button { text = Format("ui.dungeon.fine.locked_item", ContentName(optionId)) };
                        locked.SetEnabled(false);
                        choices.Add(locked);
                        choices.Add(new Label(Format("ui.dungeon.fine.needs_research", Text(missing.NameKey), Mana(missing.Timing.ManaCost))));
                        continue;
                    }
                    if (OfferNoBoss(choices, optionId, ContentName(optionId))) continue;
                    string replaced = fineReplacing ? fineAssignment : null;
                    OfferFine(choices, () => {
                        fineOption = optionId; if (!fineReplacing) fineAssignment = null;
                        fineRoomEditor.Forget(); feedback = "ui.dungeon.content.position_hint"; Present();
                    }, Format("ui.dungeon.fine.buy_item", ContentName(optionId), Mana(mana)),
                        () => fineRoomEditor.Afford(selectedFloor, category, optionId, mana, replaced: replaced, level: level));
                }
                var floor = renderState.Floors.Single(item => item.FloorInstanceId == selectedFloor);
                var placed = fineRoom != null
                    ? floor.RoomContents.Assignments.Where(item => item.RoomInstanceId == fineRoom && item.CategoryId == category)
                        .Select(item => (item.AssignmentId, item.OptionId))
                    : corridorContents.Where(item => item.FloorInstanceId == selectedFloor &&
                        item.EdgeId == fineEdge && item.CategoryId == category).Select(item => (item.AssignmentId, item.OptionId));
                foreach (var item in placed)
                {
                    string id = item.AssignmentId;
                    string name = FineName(item.OptionId, id);
                    OfferUpgrade(choices, id, item.OptionId, name);
                    choices.Add(new Button(() => SelectExistingFineContent(id, replace: false)) { text = Format("ui.dungeon.fine.move_item", name) });
                    choices.Add(new Button(() => SelectExistingFineContent(id, replace: true)) { text = Format("ui.dungeon.fine.replace_item", name) });
                    choices.Add(new Button(() => PreviewFineRoomIntent(new FineRoomCustodyIntent {
                        RemovalIdentity = fineRoomEditor.RemovalIdentity, Returns = new[] { id }
                    })) { text = Format("ui.dungeon.fine.return_item", name) });
                    if (category != MvpDungeonPlacementIds.LootNodeCategoryId) OfferRetirement(choices, id, name);
                }
                foreach (var item in renderState.LifecycleAndOwnership.ReturnedContents.Where(item => item.CategoryId == category))
                {
                    string id = item.AssignmentId;
                    if (!OfferNoBoss(choices, fineRoomEditor.Class(id), FineName(item.OptionId, id))) OfferFine(choices, () => SelectExistingFineContent(id, replace: false),
                        Format("ui.dungeon.fine.redeploy_item", FineName(item.OptionId, id)),
                        () => fineRoomEditor.Afford(selectedFloor, category, item.OptionId, 0, id));
                    OfferUpgrade(choices, id, item.OptionId, FineName(item.OptionId, id));
                    if (category != MvpDungeonPlacementIds.LootNodeCategoryId) OfferRetirement(choices, id, FineName(item.OptionId, id));
                }
            }
            PresentFineMana();

            var candidate = fineRoomEditor.Candidate;
            string target = proposal?.Moves.FirstOrDefault()?.AssignmentId ??
                (proposal as FineRoomCustodyIntent)?.Redeployments.FirstOrDefault()?.AssignmentId ??
                (proposal as FineRoomRosterIntent)?.Transfers.FirstOrDefault()?.AssignmentId;
            if (target == null && proposal?.Purchases.Length > 0 && candidate != null)
                target = candidate.Placements.LastOrDefault(item => fineRoomEditor.Placement(item.AssignmentId) == null)?.AssignmentId;
            IReadOnlyList<FineCell> cells = null;
            if (target != null) candidate?.Footprints?.TryGetValue(target, out cells);
            world.PresentFinePlacementPreview(proposal?.FloorInstanceId, cells);
        }

        private const string RetireReviewKey = "ui.dungeon.fine.retire_review";

        private string FineName(string option, string id)
        {
            int level = fineRoomEditor.Level(id);
            string name = ContentName(fineRoomEditor.Class(id) ?? option);
            return level <= recoveryPresentationRules.InitialLevel ? name : Format("ui.dungeon.fine.with_level", name, level);
        }

        // A boss that the chosen room does not suit is shown with the reason, but it cannot be chosen.
        private bool OfferNoBoss(VisualElement choices, string profile, string name)
        {
            string reason = fineRoomEditor.RoomRefusal(selectedFloor, fineRoom, profile);
            if (reason == null) return false;
            var button = new Button { name = "bossRefused", text = name };
            button.SetEnabled(false);
            choices.Add(button);
            choices.Add(new Label(Text(reason)));
            return true;
        }

        private void OfferUpgrade(VisualElement choices, string id, string option, string name)
        {
            int level = fineRoomEditor.Level(id);
            if (level == 0) return;
            if (level >= fineRoomEditor.MaximumLevel) { choices.Add(new Label(Format("ui.dungeon.fine.top_level", name))); return; }
            foreach (int step in fineRoomEditor.LevelSteps)
            {
                int target = level + step;
                if (target > fineRoomEditor.MaximumLevel) continue;
                OfferFine(choices, () => PreviewFineRoomIntent(new FineRoomRosterIntent { Advances = new[] { new FineMonsterAdvance {
                    AssignmentId = id, OptionId = option, Level = level, TargetLevel = target } } }),
                    Format("ui.dungeon.fine.upgrade_item", name, target, Mana(MonsterProgression.ProgressionMana(level, target))),
                    () => fineRoomEditor.AffordUpgrade(id, step));
            }
        }

        // The mana that comes back is shown before the player confirms it.
        private void OfferRetirement(VisualElement choices, string id, string name) => choices.Add(new Button(() =>
            PreviewFineRoomIntent(new FineRoomRosterIntent { Retirements = new[] { Retirement(id) } })) { text = Format("ui.dungeon.fine.retire_item", name) });

        private void SelectExistingFineContent(string id, bool replace)
        {
            var placement = fineRoomEditor.Placement(id);
            if (placement == null) return;
            fineAssignment = id; fineReplacing = replace; fineOption = null;
            fineQuarterTurns = (int)placement.Orientation; fineRoomEditor.Forget();
            feedback = replace ? "ui.dungeon.fine.choose" : "ui.dungeon.content.position_hint";
            Present();
        }

        private bool CanSaveFineRoom => fineRoomEditor.Changes.Count > 0 && fineRoomEditor.Proposal == null && !fineRoomEditor.Calculating &&
            !fineRoomEditor.Unreadable && fineRoomEditor.MayBeSaved && CanActNative &&
            (!IsEditing || draft.Durability == DraftDurability.Acknowledged && !UnfinishedGeometry && corridorRenovationBlocker == null);

        // Play went on since the last quote, so the review shows what the changes cost now.
        private void ReviewFineRoomSave()
        {
            if (!CanSaveFineRoom) return;
            fineReviewing = fineRoomEditor.Refresh();
            Present();
        }

        private void ShowFineRoomReview()
        {
            ShowModal("ui.native.commit_review", () => CommitFineRoomEdit(), "ui.dungeon.save");
            var text = document.rootVisualElement.Q<Label>("modalText");
            text.text += "\n" + StructuralEconomyPresenter.Present(fineRoomEditor.Quote, Text, root.PassiveManaPerHourForPresentation);
            var eligibility = root.DungeonDraftPurchaseEligibility();
            if (fineRoomEditor.Quote?.ContentAcquisitions > 0 && !eligibility.Allowed) text.text += "\n" + Text(eligibility.MessageKey);
        }

        // True when the dungeon took the request. The result follows when it is saved.
        private bool CommitFineRoomEdit()
        {
            if (!CanSaveFineRoom) return false;
            if (IsEditing) { draft = null; CloseSheet(); RebuildFloor(false); }
            var action = fineRoomEditor.Save(new GateEvaluationInput(RestrictedActionType.Purchase, root.IsOnline, root.VerificationPending));
            Present();
            return action != null && action.State != FineLiveDungeon.ActionState.Refused;
        }

        private bool DiscardFineRoomEdit()
        {
            if (!fineRoomEditor.Discard()) { feedback = fineRoomEditor.Reason; Present(); return false; }
            CloseFineRoomEditor();
            feedback = "ui.dungeon.discarded";
            RebuildFloor(false); Present();
            return true;
        }

        // Parts of the game that the preview does not have yet are not offered.
        private void PresentNativeLimits()
        {
            var ui = document.rootVisualElement;
            foreach (string name in new[] { "undoBuilding", "removeRoom" }) ui.Q(name).style.display = DisplayStyle.None;
            if (!IsNative) return;
            PresentNativeBuilding(ui);
            PresentNativeFloors(ui);
            if (nativeAction != null) ui.Q<Button>("buildFirstRoom").SetEnabled(false);
            ui.Q<Button>("edit").SetEnabled(CanActNative);
            bool stopped = NativeStopKey != null;
            if (stopped || NativeWaiting) status.style.display = DisplayStyle.Flex;
            ui.Q<Button>("retry").style.display = stopped ? DisplayStyle.Flex : DisplayStyle.None;
            if (stopped) ui.Q("editActions").style.display = DisplayStyle.Flex;
            foreach (string name in new[] { "save", "discard" })
                ui.Q(name).style.display = stopped && fineRoomEditor == null ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
