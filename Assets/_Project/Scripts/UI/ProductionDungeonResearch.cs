using System.Linq;
using UnityEngine.UIElements;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;

namespace DungeonBuilder.M0
{
    public sealed partial class ProductionDungeonController
    {
        public bool IsResearch { get; private set; }
        private bool researchRecoveryRequired;
        private Label researchStatus;
        private ResearchProgressState presentedResearchProgress;
        private SaveData presentedResearchSave;
        private long researchDurationSeconds, lastResearchElapsed = -1;
        private string selectedResearchProjectId;
        private FineLiveDungeon.PlayerAction waitingForResearch;

        private void InitializeResearch()
        {
            researchStatus = document.rootVisualElement.Q<Label>("researchStatus");
            researchStatus.schedule.Execute(RefreshResearchCountdown).Every(100);
            Button("openResearch", OpenResearch);
            Button("researchDungeon", ReturnToDungeon);
            Button("researchDisplay", () => document.rootVisualElement.Q("displayPopover").style.display = DisplayStyle.Flex);
            Button("researchStart", () => ApplyResearchAction(claim: false));
            Button("researchClaim", () => ApplyResearchAction(claim: true));
        }

        public void OpenResearch() => OpenDungeonDestination(ShowResearch, "ui.research.leave_edit", "ui.research.leave_invalid");

        private void ShowResearch()
        {
            IsResearch = true;
            document.rootVisualElement.Q<Label>("researchFeedback").text = string.Empty;
            ShowDungeonDestination("researchScreen", "researchDungeon");
            PresentResearch();
        }

        private void ApplyResearchAction(bool claim)
        {
            if (!IsResearch || !HasCanonicalRuntime() || ResearchInteractionBlocked ||
                document.rootVisualElement.Q("displayPopover").style.display == DisplayStyle.Flex) return;
            var result = claim ? root.ClaimProductionResearch(selectedResearchProjectId) :
                root.StartProductionResearch(selectedResearchProjectId);
            PresentResearch();
            // In native play the answer follows when it is saved.
            waitingForResearch = root.IsNativePlay ? root.NativeResearch : null;
            document.rootVisualElement.Q<Label>("researchFeedback").text =
                PlayerResearchStatusTextPresenter.Present(result.FeedbackLocalizationKey, result.Authority, (key, _) => Text(key));
        }

        private void PresentNativeResearchAnswer()
        {
            if (waitingForResearch == null || Live?.Settled(waitingForResearch) != true) return;
            var action = waitingForResearch;
            waitingForResearch = null;
            root.RefreshNativePicture();
            PresentResearch();
            string key = action.State == FineLiveDungeon.ActionState.Done ? action.ResearchResult.FeedbackLocalizationKey : ActionMessage(action);
            document.rootVisualElement.Q<Label>("researchFeedback").text = NativeRefusal(key) ??
                PlayerResearchStatusTextPresenter.Present(key, action.ResearchResult?.Authority, (text, _) => Text(text));
        }

        private void PresentResearch()
        {
            if (!IsResearch) return;
            var ui = document.rootVisualElement;
            var catalog = root.SaveService.ResearchProjects;
            if (selectedResearchProjectId == null)
                selectedResearchProjectId = root.Save.researchPending?.ProjectId ??
                    root.RunSimulationConfig?.MvpFirstSessionObjective?.AnalysisResearchProjectId;
            var state = root.ResolveProductionResearchState(selectedResearchProjectId);
            var authority = state.Authority;
            researchRecoveryRequired = state.RecoveryRequired;
            ResearchProjectCatalog.Project selected = null;
            catalog?.TryProject(selectedResearchProjectId, out selected);
            ui.Q<Label>("generalResearchHeading").text = Text("ui.research.general_heading");
            PresentResearchCatalog(ui.Q("researchCatalog"), catalog, ResearchProjectCatalog.GeneralSlotId);
            ui.Q<Label>("blueprintResearchHeading").text = Text("ui.research.blueprint_heading");
            bool hasBlueprint = PresentResearchCatalog(ui.Q("blueprintResearchCatalog"), catalog,
                ResearchProjectCatalog.BlueprintSlotId);
            ui.Q<Label>("blueprintResearchStatus").text = hasBlueprint ? string.Empty : Text("ui.research.blueprint_unavailable");
            ui.Q<Label>("researchProject").text = Text(selected?.NameKey ?? "ui.research.starter.name");
            ui.Q<Label>("researchDescription").text = selected == null ? string.Empty : CoreLevelOf(selected) is { } core
                ? Format(selected.DescriptionKey, core.ManaCapacity, core.CoreManaPerMinute) : Text(selected.DescriptionKey);
            bool completedRun = authority?.HasCompletedRun ?? RunHistoryState.HasCompletedAdventurerRun(root.Save.runHistory);
            string prerequisite = selected?.RequiresCompletedRun != false ?
                Text(completedRun ? "ui.research.prerequisite_met" : "ui.player_research.blocked.prerequisite") : Text("ui.research.no_prerequisite");
            if (selected != null && catalog.TryProject(selected.PrerequisiteProjectId, out var prerequisiteProject))
                prerequisite = Format(ResearchProjectCatalog.Claimed(root.Save.completedResearch, prerequisiteProject.Id) ? "ui.research.project_prerequisite_met" :
                    "ui.research.project_prerequisite", Text(prerequisiteProject.NameKey));
            if (selected?.AnyOfCount > 0)
                prerequisite = Format(selected.AnyOfCount == selected.AnyOfProjectIds.Count ? "ui.research.needs_all" : "ui.research.needs_any", selected.AnyOfCount,
                    string.Join(", ", selected.AnyOfProjectIds.Select(id => catalog.TryProject(id, out var one) ? Text(one.NameKey) : id)),
                    selected.AnyOfProjectIds.Count(id => ResearchProjectCatalog.Claimed(root.Save.completedResearch, id)));
            if (selected?.RequiredFamily.Length > 0)
                prerequisite = Format(selected.FamilyOpen ? "ui.research.family_met" : "ui.research.family_missing",
                    Text(selected.RequiredFamily + ".name")) + "\n" + prerequisite;
            if (selected?.Goal is (string goal, int needed)) prerequisite += "\n" + Format(goal + ".progress", selected.GoalCount(root.Save), needed);
            if (selected?.BuiltFloor > 0)
                prerequisite += "\n" + Format(selected.HasFloors(root.Save) ? "ui.research.floor_built_met" : "ui.research.floor_built_missing", selected.BuiltFloor);
            if (selected?.OpenFloor > 0)
                prerequisite += "\n" + Format(selected.HasFloors(root.Save) ? "ui.research.floor_open_met" : "ui.research.floor_open_missing", selected.OpenFloor);
            ui.Q<Label>("researchPrerequisite").text = prerequisite;
            bool started = state.State == PlayerResearchState.InProgress || state.State == PlayerResearchState.ReadyToClaim ||
                authority?.State == PlayerResearchAuthorityState.ClaimBlocked;
            bool completed = state.State == PlayerResearchState.Completed;
            double? cost = authority?.ManaCost ?? (started ? null : selected?.Timing.ManaCost);
            double? duration = authority?.DurationSeconds ??
                (started || selected == null ? null : (double?)selected.Timing.RequiredUnits / catalog.UnitsPerSecond);
            ui.Q<Label>("researchCost").text = cost.HasValue && !completed
                ? Format(started ? "ui.research.paid_cost" : "ui.research.start_cost", cost.Value)
                : started || completed ? string.Empty : Text(PlayerResearchActionHandler.CostUnavailableKey);
            ui.Q<Label>("researchDuration").text = duration.HasValue && !completed
                ? Format("ui.research.duration", duration.Value) : string.Empty;
            ui.Q<Label>("researchAffordability").text = !completed && authority?.UsableMana is double usable
                ? Format(authority.IsAffordable ? "ui.research.affordable" : "ui.research.unaffordable", usable)
                : string.Empty;
            string status = PlayerResearchStatusTextPresenter.Present(state.FeedbackLocalizationKey, authority,
                (key, _) => Text(key), Culture);
            if (authority?.State == PlayerResearchAuthorityState.ClaimBlocked)
                status = Text(PlayerResearchActionHandler.ReadyToClaimKey) + "\n" + status;
            if (completed)
            {
                if (selected?.CorridorTrapCapacityTier > 0)
                    status += "\n" + Format("ui.research.capacity_claimed", catalog.MaximumCorridorTrapSlots(root.Save.completedResearch));
                else if (selected?.MonsterLevelLimit > 0)
                    status += "\n" + Format("ui.research.level_claimed", catalog.MonsterLevelLimit(root.Save.completedResearch));
                else if (selected != null && CoreLevelOf(selected) != null)
                {
                    var now = root.SaveService.EconomyOf(root.Save);
                    status += "\n" + Format("ui.research.core_claimed", now.CoreLevel, now.ManaCapacity, now.CoreManaPerMinute);
                }
                else if (selected?.Id == FloorConstructionResearchAuthority.ResearchId || selected?.Id == BasicBranchingResearchAuthority.ResearchId)
                    status += "\n" + Text(selected.NameKey.Replace(".name", ".claimed"));
                else if (selected?.UnlocksOptionId.Length > 0)
                    status += "\n" + (MonsterProgression?.IsClass(selected.UnlocksOptionId) == true
                        ? Format(MonsterProgression.IsForm(selected.UnlocksOptionId) ? "ui.research.form_unlocked" : "ui.research.class_unlocked",
                            ContentName(selected.UnlocksOptionId), ContentName(MonsterProgression.IsForm(selected.UnlocksOptionId) ? MonsterProgression.KindOf(selected.UnlocksOptionId) :
                                MonsterProgression.FormOf(selected.UnlocksOptionId) ?? MonsterProgression.KindOf(selected.UnlocksOptionId)))
                        : Format("ui.research.monster_unlocked", ContentName(selected.UnlocksOptionId)));
                else if (selected?.RequiresCompletedRun != false)
                {
                    var unlock = root.ResolveMvpPlayerLoopSummary();
                    if (unlock.HasResearchUnlock) status += "\n" + Text(unlock.ResearchUnlockSummaryKey);
                }
            }
            presentedResearchSave = root.Save;
            presentedResearchProgress = selected?.SlotId == ResearchProjectCatalog.BlueprintSlotId
                ? root.Save.researchBlueprint?.Progress : root.Save.researchProgress;
            researchDurationSeconds = authority?.State == PlayerResearchAuthorityState.InProgress &&
                authority.DurationSeconds is double activeDuration && authority.RemainingSeconds.HasValue
                ? (long)activeDuration : 0;
            lastResearchElapsed = -1;
            researchStatus.text = status == ui.Q<Label>("researchPrerequisite").text ||
                status == ui.Q<Label>("researchCost").text ? Text("ui.research.start_blocked") : status;
            ui.Q<Button>("researchStart").style.display = authority?.CanStart == true ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("researchClaim").style.display = state.CanClaimLocalMvp ? DisplayStyle.Flex : DisplayStyle.None;
            PresentResearchCountdown();
        }

        // The Core level that a project grants, or null.
        private Economy.StructuralEconomySnapshot CoreLevelOf(ResearchProjectCatalog.Project project) =>
            root.SaveService.EconomyOf(null)?.CoreLevels.FirstOrDefault(level => level.CoreResearchId == project.Id);

        private bool PresentResearchCatalog(VisualElement list, ResearchProjectCatalog catalog, string slot)
        {
            list.Clear();
            if (catalog == null) return false;
            foreach (var project in catalog.Projects)
            {
                if (project.SlotId != slot) continue;
                var button = new Button(() =>
                {
                    if (!IsResearch || ResearchInteractionBlocked ||
                        document.rootVisualElement.Q("displayPopover").style.display == DisplayStyle.Flex) return;
                    selectedResearchProjectId = project.Id;
                    document.rootVisualElement.Q<Label>("researchFeedback").text = string.Empty;
                    PresentResearch();
                });
                var state = root.ResolveProductionResearchState(project.Id);
                string statusKey = state.State switch
                {
                    PlayerResearchState.Available => PlayerResearchActionHandler.AvailableKey,
                    PlayerResearchState.InProgress => "ui.research.project_in_progress",
                    PlayerResearchState.ReadyToClaim => PlayerResearchActionHandler.ReadyToClaimKey,
                    PlayerResearchState.Completed => PlayerResearchActionHandler.CompletedKey,
                    _ => state.Authority?.State == PlayerResearchAuthorityState.ClaimBlocked
                        ? PlayerResearchActionHandler.ReadyToClaimKey : "ui.research.project_locked"
                };
                button.text = Format("ui.research.project_row", Text(project.NameKey), Text(statusKey));
                button.AddToClassList("research-action");
                button.SetEnabled(project.Id != selectedResearchProjectId);
                list.Add(button);
                // What the monsters still have to do stands in the list, too.
                if (project.Goal is (string goal, int needed) && state.State == PlayerResearchState.Blocked && project.GoalCount(root.Save) < needed)
                    list.Add(new Label { name = "achievementCount", userData = goal, text = Format(goal + ".progress", project.GoalCount(root.Save), needed) });
            }
            return list.childCount != 0;
        }

        private void RefreshResearchCountdown()
        {
            if (!IsResearch || !HasCanonicalRuntime()) return;
            PresentNativeResearchAnswer();
            if (presentedResearchSave != root.Save)
                PresentResearch();
            else
                PresentResearchCountdown();
        }

        private void PresentResearchCountdown()
        {
            int unitsPerSecond = root.ResearchUnitsPerSecond;
            if (researchDurationSeconds <= 0 || presentedResearchProgress == null || unitsPerSecond <= 0) return;
            long elapsed = PlayerResearchStatusTextPresenter.DisplayElapsedSeconds(presentedResearchProgress,
                unitsPerSecond, researchDurationSeconds, root.ReadResearchPresentationHorizon());
            if (elapsed == lastResearchElapsed) return;
            lastResearchElapsed = elapsed;
            researchStatus.text = PlayerResearchStatusTextPresenter.PresentCountdown(elapsed,
                researchDurationSeconds, Text, Culture);
        }

        private bool ResearchInteractionBlocked => IsEditing || modal.style.display == DisplayStyle.Flex;
    }
}
