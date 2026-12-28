using System;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;
using UnityEngine.UIElements;

namespace DungeonBuilder.M0
{
    // The recovery screen: a native save does not open, or its dungeon stopped at once. It also works when no dungeon was
    // ever shown, so it builds its own small panel. Nothing here changes a save without a choice of the player.
    public sealed partial class ProductionDungeonController
    {
        private const string TroublePanel = "nativeTrouble";
        private NativePlay.Trouble presentedTrouble;

        private void UpdateNativeTrouble()
        {
            var trouble = root == null ? null : root.NativeTrouble;
            if (ReferenceEquals(trouble, presentedTrouble)) return;
            presentedTrouble = trouble;
            PresentNativeTrouble(false);
        }

        private const string ClosingPanel = "nativeClosing";

        // The last save when the player closes the game. It is usually too short to read. When it does not work, the player is
        // told and decides.
        private void UpdateNativeClosing()
        {
            if (root == null || !root.NativeClosing || document == null) return;
            var ui = document.rootVisualElement;
            var label = ui.Q<Label>(ClosingPanel);
            if (label == null)
            {
                var panel = new VisualElement { name = "nativeClosingPanel" };
                panel.AddToClassList("modal");
                panel.style.display = DisplayStyle.Flex;
                panel.Add(label = new Label { name = ClosingPanel });
                panel.Add(new Button(() => Live.CloseAgain()) { name = "closeAgain", text = Text("ui.native.trouble.retry") });
                panel.Add(new Button(root.EndNativeUnsaved) { name = "closeUnsaved", text = Text("ui.native.saving.close_unsaved") });
                ui.Q("safeRoot").style.display = DisplayStyle.None;
                ui.Add(panel);
                SizeForReadingAndTouch(panel);
            }
            bool failed = root.NativeCloseFailed;
            void Show(string name, bool shown) => ui.Q<Button>(name).style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            bool again = failed && Live.CanCloseAgain;
            Show("closeAgain", again); Show("closeUnsaved", failed);
            label.text = failed ? Format(again ? "ui.native.saving.close_failed" : "ui.native.saving.close_failed_for_good",
                Duration(TimeSpan.FromSeconds(Math.Max(1, Math.Ceiling(Live.UnsavedSeconds))))) :
                Text("ui.native.saving.closing") + (SavesSlowly ? "\n\n" + Text("ui.native.saving.slow") : string.Empty);
        }

        private void PresentNativeTrouble(bool confirming)
        {
            if (document == null) document = GetComponent<UIDocument>();
            var ui = document.rootVisualElement;
            ui.Q(TroublePanel)?.RemoveFromHierarchy();
            ui.Q("safeRoot").style.display = presentedTrouble == null ? DisplayStyle.Flex : DisplayStyle.None;
            if (presentedTrouble == null) return;
            if (root.overlay != null)
            { root.overlay.enabled = false; if (root.overlay.overlayText != null) root.overlay.overlayText.gameObject.SetActive(false); }
            document.panelSettings.scale = Mathf.Max(1, Mathf.Min(Screen.width, Screen.height) / presentationPolicy.ReferenceShortSide);
            var panel = new VisualElement { name = TroublePanel };
            panel.AddToClassList("modal");
            panel.style.display = DisplayStyle.Flex;
            var content = new ScrollView(ScrollViewMode.Vertical);
            content.AddToClassList("modal-content");
            panel.Add(content);
            content.Add(new Label { name = "troubleText", text = confirming ? Text(presentedTrouble.KeepsSave ? "ui.native.other_rules.question" : "ui.native.start_over.question") : TroubleText(presentedTrouble) });
            void Choice(string name, string key, Action action) => content.Add(new Button(action) { name = name, text = Text(key) });
            if (confirming)
            {
                Choice("troubleConfirm", presentedTrouble.KeepsSave ? "ui.native.other_rules.confirm" : "ui.native.start_over.confirm", () => ChooseTrouble(() => root.StartNewNativeDungeon()));
                Choice("troubleBack", "ui.native.trouble.back", () => PresentNativeTrouble(false));
            }
            else
            {
                if (presentedTrouble.Copy != null) Choice("troubleCopy", "ui.native.trouble.use_copy", () => ChooseTrouble(() => root.UseNativeCopy()));
                Choice("troubleRetry", "ui.native.trouble.retry", () => ChooseTrouble(root.RetryNativePlay));
                // The player is asked once more when a dungeon is there that would be deleted or put away.
                if (presentedTrouble.CanStartOver) Choice("troubleStartOver", "ui.native.start_over", () => {
                    if (root.Native != null || presentedTrouble.KeepsSave) PresentNativeTrouble(true);
                    else ChooseTrouble(() => root.StartNewNativeDungeon());
                });
            }
            ui.Add(panel);
            SizeForReadingAndTouch(panel);
        }

        private void ChooseTrouble(Action action)
        {
            action();
            UpdateNativeTrouble();
        }

        private string TroubleText(NativePlay.Trouble trouble)
        {
            string text = root.NativeMessage(trouble.Reason);
            if (trouble.CanStartOver && !trouble.DeletionPending && !trouble.KeepsSave && root.Native == null) text = Text("ui.native.trouble.unfinished");
            if (trouble.Copy == null) return trouble.CanStartOver || trouble.Reason == FineStoreReason.AccessDenied ||
                trouble.Reason == FineStoreReason.InUse || trouble.Reason == FineStoreReason.DungeonRunning ||
                trouble.Reason == RecoveryEpisode.ObsoleteDevelopmentSave ? text : text + "\n\n" + Text("ui.native.trouble.no_copy");
            var saved = DateTimeOffset.FromUnixTimeSeconds(trouble.Copy.Receipt.Wall.Seconds);
            var age = DateTimeOffset.UtcNow - saved;
            return text + "\n\n" + Format("ui.native.trouble.copy", saved.LocalDateTime.ToString("g", Culture),
                Duration(age < TimeSpan.Zero ? TimeSpan.Zero : age));
        }

        private string Duration(TimeSpan time) =>
            time.TotalDays >= 1 ? Format("ui.native.away.days", (int)time.TotalDays, time.Hours) :
            time.TotalHours >= 1 ? Format("ui.native.away.hours", time.Hours, time.Minutes) :
            time.TotalMinutes >= 1 ? Format("ui.native.away.minutes", time.Minutes, time.Seconds) :
            Format("ui.native.away.seconds", time.Seconds);

        // The player wants a new dungeon although this one works.
        private void ReviewStartOver()
        {
            if (!IsNative) return;
            document.rootVisualElement.Q("displayPopover").style.display = DisplayStyle.None;
            if (fineRoomEditor != null || NativeWaiting) { feedback = "ui.native.leave_edit"; Present(); return; }
            ShowModal("ui.native.start_over.question", () => {
                feedback = root.StartNewNativeDungeon() ? "ui.native.start_over.done" : null;
                CloseSheet(); CloseReplay(); Present();
            }, "ui.native.start_over.confirm");
        }
    }
}
