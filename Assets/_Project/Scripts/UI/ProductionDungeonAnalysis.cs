using System;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine.UIElements;

namespace DungeonBuilder.M0
{
    public sealed partial class ProductionDungeonController
    {
        public bool IsAnalysis { get; private set; }
        private bool navigationReview;
        private Action discardForNavigation;
        private RunOutcomeRecord[] analysisSource;
        private ProductionAnalysisReport analysisReport;

        private void InitializeAnalysis()
        {
            Button("openAnalysis", OpenAnalysis);
            Button("analysisDungeon", ReturnToDungeon);
            Button("analysisDisplay", () => document.rootVisualElement.Q("displayPopover").style.display = DisplayStyle.Flex);
            Button("navigationDiscard", () => { var navigate = discardForNavigation; CloseModal(); navigate?.Invoke(); });
            document.rootVisualElement.Q<ScrollView>("analysisScroll").verticalScrollerVisibility = ScrollerVisibility.Auto;
        }

        private bool CanSaveForNavigation => CanPublishDraft;

        public void OpenAnalysis() => OpenDungeonDestination(ShowAnalysis, "ui.analysis.leave_edit", "ui.analysis.leave_invalid");

        private void OpenDungeonDestination(Action navigate, string leaveKey, string invalidKey)
        {
            if (!initialized || !HasCanonicalRuntime() || IsAnalysis || IsResearch || legacy) return;
            if (recoveryBytes != null || recoveryReason != null) { OfferRecovery(); return; }
            if (modal.style.display == DisplayStyle.Flex) return;
            if (fineRoomEditor != null)
            {
                // The draft is on disk. Without changes there is nothing to decide.
                if (NativeWaiting) return;
                if (fineRoomEditor.Changes.Count > 0 || fineRoomEditor.Unreadable) { feedback = "ui.native.leave_edit"; Present(); return; }
                CloseFineRoomEditor(); RebuildFloor(false); Present();
            }
            if (!IsEditing) { navigate(); return; }
            Action discard = () => { if (Discard()) navigate(); };
            if (!draft.HasChanges) { discard(); return; }

            // The existing authority decides save eligibility (including durability and staleness).
            // Keep Save visible but disabled for temporarily unavailable saves; invalid drafts omit it.
            if (draft.IsStructurallyValid)
            {
                RefreshEconomy();
                ShowDraftSaveReview();
                document.rootVisualElement.Q<Label>("modalText").text = Text(leaveKey) + "\n" +
                    document.rootVisualElement.Q<Label>("modalText").text;
                confirm = () => { if (CanSaveForNavigation && Commit()) navigate(); };
                discardForNavigation = discard;
                document.rootVisualElement.Q<Button>("navigationDiscard").style.display = DisplayStyle.Flex;
            }
            else ShowModal(invalidKey, discard, "ui.analysis.discard_changes");
            navigationReview = true;
            document.rootVisualElement.Q<Button>("cancel").text = Text("ui.analysis.continue_editing");
            PresentNavigationReview();
        }

        private void PresentNavigationReview()
        {
            if (!navigationReview) return;
            document.rootVisualElement.Q<Button>("confirm").SetEnabled(!draft.IsStructurallyValid || CanSaveForNavigation);
            string reason = draftContext.Fingerprint(root.Save.validatedCanonicalSpatialState) != draft.BaselineFingerprint ?
                TransactionalDungeonDraft.StaleReason : draft.Durability != DraftDurability.Acknowledged ? draft.Reason : draft.StructuralReason;
            document.rootVisualElement.Q<Label>("navigationStatus").text = reason == null ? string.Empty : Text(reason);
        }

        private void ShowAnalysis()
        {
            IsAnalysis = true;
            ShowDungeonDestination("analysisScreen", "analysisDungeon");
            PresentAnalysis();
        }

        private void ShowDungeonDestination(string screen, string back)
        {
            gesture.Cancel(); pointerDown = false;
            CloseReplay();
            document.rootVisualElement.Q("displayPopover").style.display = DisplayStyle.None;
            document.rootVisualElement.Q(screen).style.display = DisplayStyle.Flex;
            SetDungeonNavigationEnabled(false);
            document.rootVisualElement.Q<Button>(back).Focus();
            worldCamera.enabled = false;
        }

        public void ReturnToDungeon()
        {
            if (!initialized || !HasCanonicalRuntime() || (!IsAnalysis && !IsResearch)) return;
            string screen = IsResearch ? "researchScreen" : "analysisScreen";
            string entry = IsResearch ? "openResearch" : "openAnalysis";
            IsAnalysis = false;
            IsResearch = false;
            document.rootVisualElement.Q(screen).style.display = DisplayStyle.None;
            document.rootVisualElement.Q("displayPopover").style.display = DisplayStyle.None;
            SetDungeonNavigationEnabled(true);
            worldCamera.enabled = true;
            Present(); Layout();
            document.rootVisualElement.Q<Button>(entry).Focus();
        }

        private void SetDungeonNavigationEnabled(bool value)
        {
            top.SetEnabled(value); bottom.SetEnabled(value);
            document.rootVisualElement.Q("mapArea").SetEnabled(value);
        }

        private void PresentAnalysis()
        {
            // Append/reopen replaces the retained array. No aggregate processing on frame ticks.
            var source = root.Save.runHistory?.RecentOutcomes;
            if (analysisReport == null || !ReferenceEquals(source, analysisSource))
            {
                analysisSource = source;
                analysisReport = ProductionAnalysisPresenter.Capture(root.Save.runHistory);
            }
            var ui = document.rootVisualElement;
            var entry = ui.Q<Button>("openAnalysis");
            bool editing = IsEditing || fineRoomEditor != null;
            var host = editing ? ui.Q("displayPopover") : ui.Q("sheetTitle").parent;
            if (entry.parent != host)
            {
                if (editing) host.Add(entry);
                else host.Insert(1, entry);
            }
            entry.text = editing ? Text("ui.analysis.title") : string.Empty;
            PresentPerformanceSummary();
            ui.Q<Label>("analysisReport").text = ProductionAnalysisPresenter.Details(analysisReport, Text, Culture);
            // Detailed causal evidence remains owned and validated by the existing replay presenter.
            ui.Q<Label>("analysisEvidence").text = Text("ui.analysis.evidence");
            ui.Q("performanceSummary").style.display = editing ? DisplayStyle.None : DisplayStyle.Flex;
            PresentNavigationReview();
        }

        private void PresentPerformanceSummary()
        {
            if (analysisReport == null) return;
            var ui = document.rootVisualElement;
            string compact = ProductionAnalysisPresenter.Compact(analysisReport, Text, Culture);
            var summary = ui.Q<Label>("performanceSummary");
            bool bounded = replay != null || safe.ClassListContains("compact-hud");
            summary.text = bounded ? compact.Replace("\n", " ") : compact;
            summary.EnableInClassList("bounded-summary", bounded);
            summary.EnableInClassList("replay-summary", replay != null);
            ui.Q<Button>("openAnalysis").tooltip = compact;
        }
    }
}
