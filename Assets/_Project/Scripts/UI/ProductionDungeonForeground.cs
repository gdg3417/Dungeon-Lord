using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;
using UnityEngine.UIElements;
using System.Linq;
using System.Collections.Generic;

namespace DungeonBuilder.M0
{
    public sealed partial class ProductionDungeonController
    {
        private LivingDungeonForegroundInspection presentedForeground;
        private FineDetachedForeground.FloorObservation presentedFineForeground;
        private bool foregroundWasEditing, foregroundWasReplay, foregroundWasCompact, foregroundWasRouting, foregroundWasSide, foregroundWasExpanded;
        private bool foregroundWasFine, foregroundWasFineHidden;
        private ScrollView foregroundActivityScroll;
        private Label foregroundActivityLabel;
        private string foregroundPresentedFloor;
        private RunOutcomeRecord foregroundLatest;
        private Label foregroundPartyLabel;
        private string foregroundNobody;
        private bool foregroundNoMana;
        private Vector2 foregroundLabelSize;
        private float foregroundLabelFont;
        private void PlaceForegroundActivity(bool compact, bool resetScroll)
        {
            var label = foregroundActivityLabel;
            if (label == null) return;
            if (LandscapeEditing && landscapeContext != null)
            {
                if (label.hierarchy.parent != landscapeContext.contentContainer)
                    landscapeContext.Insert(1, label);
            }
            else if (IsEditing)
            {
                var scroll = (ScrollView)top;
                if (label.hierarchy.parent != scroll.contentContainer) scroll.Add(label);
            }
            else if (compact)
            {
                if (foregroundActivityScroll == null)
                {
                    foregroundActivityScroll = new ScrollView(ScrollViewMode.Vertical) { name = "foregroundActivityScroll" };
                    foregroundActivityScroll.AddToClassList("foreground-activity-scroll");
                    safe.Insert(safe.IndexOf(top) + 1, foregroundActivityScroll);
                }
                if (label.hierarchy.parent != foregroundActivityScroll.contentContainer) foregroundActivityScroll.Add(label);
                if (resetScroll) foregroundActivityScroll.scrollOffset = Vector2.zero;
            }
            else if (label.hierarchy.parent != safe)
            {
                safe.Insert(safe.IndexOf(top) + 1, label);
            }
        }

        // While a party is inside, the view shows the floor as that party has it (owner decision, design section 4.4).
        private (string Floor, int Sequence)? enteredBy;
        private (SavedSpatialFloor Floor, CorridorContentAssignment[] Corridors, IReadOnlyDictionary<string, IReadOnlyList<FineCell>> Footprints) entered;
        private bool ShowsEnteredFloor => enteredBy.HasValue && enteredBy.Value.Floor == selectedFloor && fineRoomEditor == null && !IsEditing;

        private void ShowFloorOf(FineDetachedForeground.FloorObservation party)
        {
            var wanted = party?.ChangedSince == true ? (selectedFloor, party.Sequence) : ((string, int)?)null;
            if (wanted == enteredBy) return;
            if (wanted.HasValue) entered = party.AsEntered();
            enteredBy = wanted;
            // The editor shows the new floor by itself.
            if (fineRoomEditor != null || IsEditing) return;
            CloseSheet();
            RebuildFloor(false);
        }

        private void PresentForegroundActivity()
        {
            bool fine = IsNative;
            bool observingReplay = replay != null;
            bool hide = IsEditing || fineRoomEditor != null || legacy || observingReplay || !root.ForegroundPresentationActive;
            FineDetachedForeground.FloorObservation fineView = null;
            if (fine && !hide && selectedFloor != null) root.Native?.Live.Latest.OccupiedFloors.TryGetValue(selectedFloor, out fineView);
            if (fine) ShowFloorOf(fineView);
            var view = fine ? null : root?.ForegroundActivity?.ForFloor(selectedFloor);
            bool activityAvailable = fine ? !hide : view != null;
            bool compact = safe.ClassListContains("compact-hud");
            var latest = root?.Save?.runHistory?.LatestOutcome;
            string nobody = fine && !hide ? root.Native?.Live.Latest.NoVisitors : null;
            bool noMana = fine && !hide && root.Native?.Live.Latest.NoFreeMana == true;
            if (nobody != foregroundNobody || noMana != foregroundNoMana || IsAuthoringRoute != foregroundWasRouting || view != presentedForeground || fineView != presentedFineForeground ||
                fine != foregroundWasFine || fine && hide != foregroundWasFineHidden ||
                IsEditing != foregroundWasEditing || observingReplay != foregroundWasReplay ||
                foregroundPresentedFloor != selectedFloor || latest != foregroundLatest || compact != foregroundWasCompact ||
                LandscapeEditing != foregroundWasSide || editActivityExpanded != foregroundWasExpanded) {
                bool resetScroll = foregroundPresentedFloor != selectedFloor || view?.RunId != presentedForeground?.RunId ||
                    view?.Waiting != presentedForeground?.Waiting || fineView?.Sequence != presentedFineForeground?.Sequence ||
                    fineView?.WaitingForDestination != presentedFineForeground?.WaitingForDestination;
                foregroundNobody = nobody; foregroundNoMana = noMana;
                foregroundWasRouting = IsAuthoringRoute;
                foregroundWasSide = LandscapeEditing;
                foregroundWasExpanded = editActivityExpanded;
                presentedForeground = view; presentedFineForeground = fineView;
                foregroundWasFine = fine; foregroundWasFineHidden = hide;
                foregroundWasEditing = IsEditing; foregroundWasReplay = observingReplay;
                foregroundPresentedFloor = selectedFloor; foregroundLatest = latest; foregroundWasCompact = compact;
                safe.EnableInClassList("foreground-visible", activityAvailable && !IsEditing && !observingReplay);
                if (renderState != null) PresentFloorRail();
                var label = foregroundActivityLabel;
                if (label != null) {
                    PlaceForegroundActivity(compact, resetScroll);
                    if (foregroundActivityScroll != null)
                        foregroundActivityScroll.style.display = !IsEditing && compact && activityAvailable && !observingReplay ? DisplayStyle.Flex : DisplayStyle.None;
                    label.style.display = !activityAvailable || observingReplay || (LandscapeEditing ? !editActivityExpanded : IsAuthoringRoute)
                        ? DisplayStyle.None : DisplayStyle.Flex;
                    if (fine)
                    {
                        label.enableRichText = false;
                        if (fineView != null)
                        {
                            int survivors = fineView.Actors.Count(actor => actor.Body.Adventurer && actor.Body.Health > 0);
                            label.text = Text(FineActivityKey(fineView)) + "\n" +
                                Format("ui.living.party_state", survivors, fineView.AdmittedMembers, fineView.CarriedLoot);
                            if (fineView.ChangedSince) label.text += "\n" + Text("ui.living.fine.changed_since");
                        }
                        else if (hide) label.text = string.Empty;
                        else if (latest?.SurvivalSummary?.RuleResolved == true)
                        {
                            label.text = ProductionDungeonPresenter.ForegroundOutcome(latest, Text, Culture, ContentName);
                            if (latest.FloorTransitions?.LastOrDefault() is { Descend: false } left) label.text += "\n" + Text(left.Reason);
                        }
                        else label.text = Text(NeedsFirstRoom ? "ui.living.not_eligible" : nobody ?? "ui.living.awaiting");
                        // Above the result of the last visit, or alone. While a party is inside, the player watches it.
                        if (fineView == null && !hide && nobody != null && label.text != Text(nobody)) label.text = Text(nobody) + "\n" + label.text;
                        if (noMana) label.text = Text("ui.native.mana.healing") + "\n" + label.text;
                    }
                    else if (view != null) {
                        label.text = view.RunId == null ? Text(view.StateKey) : Format("ui.living.active_format", view.RunId,
                            view.Step?.FloorIndex + 1 ?? 1, Text("ui.living.pending." + (view.AnnouncedAction?.ToString() ?? "RoomEntry")));
                        label.enableRichText = false;
                        if (view.Waiting) label.text = Text("ui.living.waiting") + "\n" + label.text;
                        if (view.Descended) label.text += "\n" + Text("ui.living.descended");
                        if (view.Decision.HasValue) label.text += "\n" + Text(view.Decision.Value ? "ui.living.decision.descend" : "ui.living.decision.exit");
                        if (view.RunId != null) {
                            label.text += "\n" + ProductionDungeonPresenter.ForegroundParty(view, Text, Culture);
                            string recent = ProductionDungeonPresenter.ForegroundInteraction(view, Text, ContentName, Culture);
                            if (!string.IsNullOrEmpty(recent)) label.text += "\n" + recent;
                        }
                        if (view.RunId != null && (IsEditing || observingReplay || !view.GeometryCompatible))
                            label.text += "\n" + Text(IsEditing ? "ui.living.editing" : observingReplay ? "ui.living.replay_hidden" : "ui.living.geometry_unavailable");
                        if (!IsEditing && view.RunId == null && latest?.SurvivalSummary?.RuleResolved == true &&
                            (view.StateKey == "ui.living.awaiting" || view.StateKey == "ui.living.not_eligible")) {
                            label.text = ProductionDungeonPresenter.ForegroundOutcome(latest, Text, Culture, ContentName);
                            if (root.LatestMonsterRecoveryMana > 0)
                                label.text += "\n" + Format("ui.living.monster_recovery_spend",
                                    PlayerManaPresentationFormatter.FormatDiscreteAmount(root.LatestMonsterRecoveryMana, Culture));
                            if (root.LatestTrapRestorationMana > 0)
                                label.text += "\n" + Format("ui.living.trap_restoration_spend",
                                    PlayerManaPresentationFormatter.FormatDiscreteAmount(root.LatestTrapRestorationMana, Culture));
                        }
                    }
                }
                if (foregroundPartyLabel == null) {
                    foregroundPartyLabel = new Label { pickingMode = PickingMode.Ignore, enableRichText = false };
                    foregroundPartyLabel.name = "foregroundPartyLabel";
                    foregroundPartyLabel.AddToClassList("foreground-party-label");
                    document.rootVisualElement.Q("mapArea").Add(foregroundPartyLabel);
                }
                if (fineView != null)
                {
                    foregroundPartyLabel.text = Format("ui.living.marker",
                        fineView.Actors.Count(actor => actor.Body.Adventurer && actor.Body.Health > 0));
                    foregroundPartyLabel.tooltip = Gameplay.RunSimulation.RunSimulationService.RunId(fineView.Sequence);
                }
                else if (view?.RunId != null) {
                    foregroundPartyLabel.text = Format("ui.living.marker", view.Members.Count(m => m.Health > 0));
                    foregroundPartyLabel.tooltip = view.RunId;
                }
                foregroundLabelSize = Vector2.zero;
            }
            world?.PresentForeground(view, hide || fine, root.ForegroundPresentationTime);
            if (fine && world != null && root.Save != null)
            {
                float physical = presentationPolicy.PhysicalScale(DungeonPhysicalUnits.Platform, Screen.dpi);
                // A room that the player looks at closely always shows its pictures, also when it is the whole floor.
                world.PresentScale(worldCamera.pixelHeight / (2 * worldCamera.orthographicSize), presentationPolicy.Text(textSize) / presentationPolicy.DefaultText * physical,
                    Time.unscaledTime, root.Save.trapApparatus, interactionFocus.HasValue ? float.PositiveInfinity : viewport.FitSize / viewport.Size, physical);
                world.PresentLiveMonsterHealth(root.Save.monsterContinuity, recoveryPresentationRules, fineRoomEditor?.DraftedMonsters);
            }
            world?.PresentFineForeground(fineView);
            if (fine) world?.PresentSights(root.Native?.Live.Latest.Sights, hide, Text);
            world?.PresentFineWalkers(fine && !hide && fineView == null ? root.Native?.Live.Latest.Walking : null);
            PresentForegroundPartyLabel();
        }

        internal static string FineActivityKey(FineDetachedForeground.FloorObservation view)
        {
            if (view.LandingBlocked) return "ui.living.fine.landing_blocked";
            if (view.WaitingForDestination) return "ui.living.waiting";
            if (view.TransferDue.IsInitialized) return "ui.living.pending.FloorTransferReleased";
            if (view.ProtectedRetreat)
                return view.RetreatProgress == FineReturnProgress.Blocked ||
                    view.RetreatProgress == FineReturnProgress.CoordinationPending ||
                    view.RetreatProgress == FineReturnProgress.IncompleteEvidence
                    ? "ui.living.fine.retreat_waiting" : "ui.living.fine.retreat";
            if (view.Actors.Any(actor => actor.Body.Adventurer && actor.Held)) return "ui.living.pending.TrapTrigger";
            if (view.CombatPending) return "ui.living.pending.MonsterEngagement";
            return view.CollectionPending ? "ui.living.pending.LootInteraction" : "ui.living.active";
        }

        private void PresentForegroundPartyLabel()
        {
            if (foregroundPartyLabel == null) return;
            Bounds? markerBounds = presentedFineForeground != null ? world?.FinePartyBounds : null;
            if (!foregroundWasFine && world != null && world.TryForegroundPartyBounds(out var historicalBounds))
                markerBounds = historicalBounds;
            if (!markerBounds.HasValue) {
                foregroundPartyLabel.style.display = DisplayStyle.None; return;
            }
            var bounds = markerBounds.Value;
            float font = Mathf.Max(presentationPolicy.ReplayPartyTextSize, presentationPolicy.Text(textSize) * presentationPolicy.ReplayPartyTextScale);
            if (foregroundLabelFont != font || foregroundPartyLabel.style.fontSize.value.value != font) {
                foregroundLabelFont = font; foregroundPartyLabel.style.fontSize = font;
                foregroundLabelSize = Vector2.zero;
            }
            // Wait for the changed font to resolve before caching its metrics.
            // The explicit USS box has no margin/padding/border to add afterward.
            if (!Mathf.Approximately(foregroundPartyLabel.resolvedStyle.fontSize, font)) {
                foregroundPartyLabel.style.display = DisplayStyle.None; return;
            }
            if (foregroundLabelSize == Vector2.zero) {
                foregroundLabelSize = foregroundPartyLabel.MeasureTextSize(foregroundPartyLabel.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
            }
            var parent = foregroundPartyLabel.parent;
            Vector2 PanelPoint(Vector3 screen) => parent.WorldToLocal(new Vector2(screen.x, Screen.height - screen.y) / document.panelSettings.scale);
            var screen = worldCamera.WorldToScreenPoint(bounds.center);
            var min = PanelPoint(worldCamera.WorldToScreenPoint(bounds.min));
            var max = PanelPoint(worldCamera.WorldToScreenPoint(bounds.max));
            var icon = Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.y, max.y), Mathf.Max(min.x, max.x), Mathf.Max(min.y, max.y));
            var pixels = worldCamera.pixelRect;
            min = PanelPoint(new Vector3(pixels.xMin, pixels.yMax)); max = PanelPoint(new Vector3(pixels.xMax, pixels.yMin));
            var area = Rect.MinMaxRect(Mathf.Max(parent.contentRect.xMin, min.x), Mathf.Max(parent.contentRect.yMin, min.y),
                Mathf.Min(parent.contentRect.xMax, max.x), Mathf.Min(parent.contentRect.yMax, max.y));
            var rail = document.rootVisualElement.Q("floorRail");
            bool railVisible = rail.resolvedStyle.display != DisplayStyle.None;
            var blocked = parent.WorldToLocal(rail.worldBound);
            float width = Mathf.Min(Mathf.Ceil(foregroundLabelSize.x), presentationPolicy.ReplayPartyInfoWidth);
            // UI Toolkit rounds the final box to physical pixels. Reserve one
            // pixel so that rounding cannot consume the configured clear gap.
            float height = Mathf.Ceil(foregroundLabelSize.y), gap = presentationPolicy.ReplayActorLabelOffset + 1f / document.panelSettings.scale;
            bool visible = pixels.Contains(new Vector2(screen.x, screen.y)) && width > 0 && height > 0 && width <= area.width && height <= area.height;
            bool found = false; Rect placed = default;
            // Bounded screen-space inspection only: four sides, with at most
            // three alignments to clear the existing rail. Never clamp toward
            // the icon or move/hide the icon to make an optional caption fit.
            for (int side = 0; visible && side < 4 && !found; side++)
                for (int shift = 0; shift < (railVisible ? 3 : 1) && !found; shift++) {
                    float x = side < 2 ? icon.center.x - width * .5f : side == 2 ? icon.xMax + gap : icon.xMin - gap - width;
                    float y = side < 2 ? side == 0 ? icon.yMin - gap - height : icon.yMax + gap : icon.center.y - height * .5f;
                    if (side < 2) {
                        if (shift > 0) x = shift == 1 ? blocked.xMax + gap : blocked.xMin - gap - width;
                        x = Mathf.Clamp(x, area.xMin, area.xMax - width);
                    } else {
                        if (shift > 0) y = shift == 1 ? blocked.yMax + gap : blocked.yMin - gap - height;
                        y = Mathf.Clamp(y, area.yMin, area.yMax - height);
                    }
                    var candidate = new Rect(x, y, width, height);
                    if (candidate.xMin < area.xMin || candidate.yMin < area.yMin || candidate.xMax > area.xMax || candidate.yMax > area.yMax ||
                        candidate.Overlaps(icon) || railVisible && candidate.Overlaps(blocked)) continue;
                    placed = candidate; found = true;
                }
            visible &= found;
            foregroundPartyLabel.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (visible) {
                foregroundPartyLabel.style.width = width; foregroundPartyLabel.style.height = height;
                foregroundPartyLabel.style.left = placed.x; foregroundPartyLabel.style.top = placed.y;
            }
        }
    }
}
