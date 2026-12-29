using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using UnityEngine.UIElements;

namespace DungeonBuilder.M0
{
    public sealed partial class ProductionDungeonController
    {
        private int monsterRecruitmentLevel = 1;
        private MonsterDraftIntent replacingMonster;
        private string confirmingMonsterRetirement;
        private MonsterProgressionRules MonsterProgression => recoveryPresentationRules?.Progression;

        private void InitializeMonsterology()
        {
            Button("lowerMonsterLevel", () => ChangeRecruitmentLevel(-1));
            Button("raiseMonsterLevel", () => ChangeRecruitmentLevel(1));
            Button("advanceMonster", () => AdvanceSelectedMonster());
            Button("replaceMonster", BeginMonsterReplacement);
            Button("retireMonster", RetireSelectedMonster);
            Button("cancelMonsterRetirement", () => { confirmingMonsterRetirement = null; Present(); });
        }

        /// <summary>The highest level that research has opened.</summary>
        private int MonsterLevelLimit => root.SaveService.ResearchProjects?.MonsterLevelLimit(root.Save.completedResearch) ?? MonsterProgression.MaximumLevel;
        private int[] MonsterLevelSteps => IsNative ? root.SaveService.ResearchProjects.MonsterLevelSteps(root.Save.completedResearch) : System.Array.Empty<int>();

        // One button for each number of levels that can be taken at once. They stay the same objects.
        private void PresentLevelSteps(VisualElement list, int[] steps, string name, System.Action<int> choose)
        {
            if (list.userData is int[] shown && shown.SequenceEqual(steps)) return;
            list.Clear(); list.userData = steps;
            foreach (int step in steps) list.Add(new Button(() => choose(step)) { name = name, userData = step });
            SizeForReadingAndTouch(list);
        }

        private void ChangeRecruitmentLevel(int direction)
        {
            if (MonsterProgression == null) return;
            // More than one level at once stops at the limit.
            int level = System.Math.Min(monsterRecruitmentLevel + direction, MonsterLevelLimit);
            if (level < 1 || level == monsterRecruitmentLevel) return;
            monsterRecruitmentLevel = level;
            contentEconomyCandidate = null;
            fineRoomEditor?.Forget();
            Present();
        }

        private MonsterContinuityState MonsterInspectionState()
        {
            if (MonsterProgression != null && IsEditing && draft.MonsterIntents().Any())
                return root.SaveService.PreviewDungeonDraft(root.Save, draft)?.Monsters ?? root.Save.monsterContinuity;
            return root.Save.monsterContinuity;
        }

        private (string Id, string OptionId, string FloorId, string RoomId) MonsterSelection()
        {
            if (contentCategory != null)
            {
                if (contentCategory != MvpDungeonPlacementIds.MonsterCategoryId ||
                    contentIntent?.Operation != DungeonDraftContentOperation.Redeploy) return default;
                var returned = renderState.LifecycleAndOwnership.ReturnedContents.SingleOrDefault(item =>
                    item.AssignmentId == contentIntent.AssignmentId && item.CategoryId == contentCategory);
                return returned == null ? default : (returned.AssignmentId, returned.OptionId, null, null);
            }
            return selected?.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId
                ? (selected.AssignmentId, selected.OptionId, selectedFloor, selected.RoomInstanceId) : default;
        }

        private MonsterDraftIntent MonsterPlacementIntent()
        {
            if (MonsterProgression == null || contentIntent?.Operation != DungeonDraftContentOperation.Acquire ||
                contentIntent.CategoryId != MvpDungeonPlacementIds.MonsterCategoryId) return null;
            var intent = replacingMonster?.Copy() ?? new MonsterDraftIntent { Operation = MonsterDraftOperation.Recruit };
            intent.FloorId = contentIntent.FloorInstanceId;
            intent.RoomId = contentIntent.RoomInstanceId;
            intent.NewOptionId = contentIntent.OptionId;
            intent.TargetLevel = monsterRecruitmentLevel;
            intent.Position = contentIntent.RoomLocalPosition;
            return intent;
        }

        private MonsterDraftIntent SelectedMonsterIntent(MonsterDraftOperation operation, MonsterContinuityRecord record = null, int levels = 1)
        {
            var (id, option, floor, room) = MonsterSelection();
            if (id == null) return null;
            record ??= MonsterInspectionState()?.Records.SingleOrDefault(value => value.AssignmentId == id);
            if (record?.AssignmentId != id) return null;
            return new MonsterDraftIntent
            {
                Operation = operation, AssignmentId = id, ExpectedOptionId = option,
                FloorId = floor, RoomId = room, ExpectedLevel = record.Level,
                TargetLevel = operation == MonsterDraftOperation.Advance ? record.Level + levels : 0
            };
        }

        private void AdvanceSelectedMonster(int levels = 1)
        {
            if (MonsterProgression == null) return;
            var intent = SelectedMonsterIntent(MonsterDraftOperation.Advance, levels: levels);
            if (intent == null) return;
            if (IsNative) { ReviewNativeAdvancement(intent); return; }
            if (!IsEditing)
            {
                ReviewImmediateAdvancement(intent);
                return;
            }
            bool accepted = root.SaveService.AcceptMonsterDraft(root.Save, draft, intent, out string reason);
            if (accepted) RefreshEconomy();
            feedback = accepted ? "ui.dungeon.monster.advance_drafted" : reason ?? draft.Reason ?? TransactionalDungeonDraft.InvalidReason;
            Present();
        }

        private string ImmediateAdvancementBlocker => recoveryBytes != null || recoveryReason != null
            ? "ui.dungeon.monster.finish_edit" : null;

        private void ReviewImmediateAdvancement(MonsterDraftIntent intent)
        {
            var purchase = root.DungeonDraftPurchaseEligibility();
            var quote = root.SaveService.PreviewImmediateMonsterAdvancement(root.Save, intent);
            feedback = ImmediateAdvancementBlocker ?? (!purchase.Allowed ? purchase.MessageKey : quote.Reason);
            if (feedback != null) { Present(); return; }
            ShowModal("ui.dungeon.monster.purchase_review", () =>
            {
                if (IsEditing || ImmediateAdvancementBlocker != null)
                    feedback = "ui.dungeon.monster.finish_edit";
                else
                {
                    var result = root.AdvanceProductionMonster(intent, quote.MonsterProgressionCost, quote.RequiredReserveAfter);
                    feedback = result.IsSuccess ? "ui.dungeon.monster.advance_purchased" : result.Reason;
                }
                Present();
            }, "ui.dungeon.monster.confirm_advancement");
            document.rootVisualElement.Q<Label>("modalText").text += "\n" +
                Format("ui.dungeon.monster.next_level", intent.TargetLevel, quote.MonsterProgressionCost) + "\n" +
                Format("ui.dungeon.monster.purchase_wallet", quote.ResultingMana, quote.RequiredReserveAfter);
        }

        private void BeginMonsterReplacement()
        {
            if (!IsEditing || MonsterProgression == null) return;
            var intent = SelectedMonsterIntent(MonsterDraftOperation.Replace);
            if (intent?.RoomId == null || !OpenContentCategory(MvpDungeonPlacementIds.MonsterCategoryId)) return;
            replacingMonster = intent;
            feedback = "ui.dungeon.monster.replace_hint";
            Present();
        }

        private void RetireSelectedMonster()
        {
            if (!IsEditing || MonsterProgression == null) return;
            var intent = SelectedMonsterIntent(MonsterDraftOperation.Retire);
            if (intent == null) return;
            if (confirmingMonsterRetirement != intent.AssignmentId)
            {
                confirmingMonsterRetirement = intent.AssignmentId;
                Present();
                return;
            }
            if (!root.SaveService.AcceptMonsterDraft(root.Save, draft, intent, out string reason))
            { feedback = reason ?? TransactionalDungeonDraft.InvalidReason; Present(); return; }
            confirmingMonsterRetirement = null;
            selected = null;
            if (intent.RoomId != null) selectedRoomId = intent.RoomId;
            contentIntent = null;
            contentPreview = null;
            world.ClearPreview();
            world.ClearRoomPlacementGrid();
            RebuildFloor(false);
            world.SelectRoomFootprint(selectedRoomId);
            feedback = "ui.dungeon.monster.retire_drafted";
            Present();
        }

        private void PresentMonsterology(VisualElement ui, bool managing)
        {
            bool choosing = managing && contentCategory == MvpDungeonPlacementIds.MonsterCategoryId &&
                MonsterProgression != null && !contentBrowserOwned && reassigning == null &&
                (contentIntent == null || contentIntent.Operation == DungeonDraftContentOperation.Acquire);
            PresentRecruitmentLevel(ui, choosing, replacingMonster?.AssignmentId);

            var (id, option, _, room) = MonsterSelection();
            var record = MonsterProgression == null || id == null ? null : MonsterInspectionState()?.Records.SingleOrDefault(value => value.AssignmentId == id);
            var panel = ui.Q("monsterInspection");
            var host = ui.Q(managing ? "ownedMonsterInspectionHost" : "monsterInspectionHost");
            if (panel.parent != host) host.Add(panel);
            bool inspect = record != null && MonsterProgression.TryGetStats(record.ProfileOf(option), record.Level, out _);
            panel.style.display = inspect ? DisplayStyle.Flex : DisplayStyle.None;
            if (!inspect) return;
            MonsterProgression.TryGetStats(record.ProfileOf(option), record.Level, out var current);
            var stats = ui.Q<Label>("monsterStats");
            stats.text = (managing ? ProductionDungeonPresenter.MonsterState(record, option, recoveryPresentationRules, Text, Culture) + "\n" : string.Empty) +
                ProductionDungeonPresenter.MonsterStats(current, Text, Culture);

            var advance = ui.Q<Button>("advanceMonster");
            var replace = ui.Q<Button>("replaceMonster");
            var retire = ui.Q<Button>("retireMonster");
            var cancel = ui.Q<Button>("cancelMonsterRetirement");
            ui.Q("monsterClassPanel").style.display = IsNative ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q("monsterLatestVisit").style.display = IsNative ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q("monsterLevelSteps").style.display = IsNative ? DisplayStyle.Flex : DisplayStyle.None;
            if (IsNative)
            {
                ui.Q<Label>("monsterLatestVisit").text = VisitText(record.LatestVisit);
                replace.style.display = retire.style.display = cancel.style.display = DisplayStyle.None;
                PresentNativeAdvancement(ui, advance, option, record);
                PresentMonsterClasses(ui, option, record);
                return;
            }
            bool confirming = confirmingMonsterRetirement == record.AssignmentId;
            advance.style.display = DisplayStyle.Flex;
            retire.style.display = IsEditing ? DisplayStyle.Flex : DisplayStyle.None;
            replace.style.display = IsEditing && room != null ? DisplayStyle.Flex : DisplayStyle.None;
            cancel.style.display = IsEditing && confirming ? DisplayStyle.Flex : DisplayStyle.None;
            advance.text = Text("ui.dungeon.monster.advance");
            replace.text = Text("ui.dungeon.monster.replace");
            retire.text = Text(confirming ? "ui.dungeon.monster.confirm_retirement" : "ui.dungeon.monster.retire");
            cancel.text = Text("ui.dungeon.construction.cancel");

            string information = IsEditing ? Format("ui.dungeon.monster.retirement_refund", RetirementValue(record.AssignmentId)) + "\n" : string.Empty;
            if (MonsterProgression.TryGetStats(option, record.Level + 1, out var next))
            {
                var intent = SelectedMonsterIntent(MonsterDraftOperation.Advance, record);
                var quote = IsEditing ? root.SaveService.PreviewMonsterDraft(root.Save, draft, intent)
                    : root.SaveService.PreviewImmediateMonsterAdvancement(root.Save, intent);
                information += Format("ui.dungeon.monster.next_level", record.Level + 1,
                    MonsterProgression.ProgressionMana(record.Level, record.Level + 1)) +
                    "\n" + ProductionDungeonPresenter.MonsterStats(next, Text, Culture);
                var purchase = root.DungeonDraftPurchaseEligibility();
                string blocker = (IsEditing ? null : ImmediateAdvancementBlocker) ??
                    (!purchase.Allowed ? purchase.MessageKey : quote.Reason);
                if (blocker != null) information += "\n" + Text(blocker);
                else information += "\n" + (IsEditing ? Format("ui.dungeon.monster.wallet_quote", quote.CreditedRefund,
                    quote.ResultingMana, quote.RequiredReserveAfter) :
                    Format("ui.dungeon.monster.purchase_wallet", quote.ResultingMana, quote.RequiredReserveAfter));
                advance.SetEnabled(blocker == null && quote.IsAffordable && draft?.Durability != DraftDurability.Unknown);
            }
            else
            {
                if (record.Level == MonsterProgression.MaximumLevel) information += Text(MonsterProgressionRules.LevelCap);
                advance.SetEnabled(false);
            }
            ui.Q<Label>("monsterAdvanceInfo").text = information;
        }

        private void PresentRecruitmentLevel(VisualElement ui, bool choosing, string replaced)
        {
            ui.Q("monsterRecruitmentLevel").style.display = choosing ? DisplayStyle.Flex : DisplayStyle.None;
            if (!choosing) return;
            int limit = MonsterLevelLimit;
            monsterRecruitmentLevel = System.Math.Min(monsterRecruitmentLevel, limit);
            var steps = ui.Q("monsterRecruitmentSteps");
            PresentLevelSteps(steps, MonsterLevelSteps, "raiseMonsterLevels", ChangeRecruitmentLevel);
            foreach (var step in steps.Children().OfType<Button>())
            {
                step.text = Format("ui.dungeon.monster.raise_levels", (int)step.userData);
                step.SetEnabled(monsterRecruitmentLevel < limit);
            }
            var lower = ui.Q<Button>("lowerMonsterLevel");
            lower.text = Text("ui.dungeon.monster.lower_level");
            lower.SetEnabled(monsterRecruitmentLevel > 1);
            var higher = ui.Q<Button>("raiseMonsterLevel");
            higher.text = Text("ui.dungeon.monster.raise_level");
            higher.SetEnabled(monsterRecruitmentLevel < limit);
            string label = Format("ui.dungeon.monster.recruitment_level", monsterRecruitmentLevel, limit);
            if (replaced != null) label += "\n" + Format("ui.dungeon.monster.replacement_refund", RetirementValue(replaced));
            ui.Q<Label>("monsterRecruitmentLabel").text = label;
        }

        private double RetirementValue(string id)
        {
            var published = root.Save.monsterContinuity?.Records.SingleOrDefault(record => record.AssignmentId == id);
            return published?.Investment == null ? 0 : MonsterProgression.RetirementRefund(published.Investment);
        }
    }
}
