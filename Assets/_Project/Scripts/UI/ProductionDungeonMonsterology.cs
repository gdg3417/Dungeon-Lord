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
            Button("advanceMonster", AdvanceSelectedMonster);
            Button("replaceMonster", BeginMonsterReplacement);
            Button("retireMonster", RetireSelectedMonster);
            Button("cancelMonsterRetirement", () => { confirmingMonsterRetirement = null; Present(); });
        }

        private void ChangeRecruitmentLevel(int direction)
        {
            int level = monsterRecruitmentLevel + direction;
            if (MonsterProgression == null || level < 1 || level > MonsterProgression.MaximumLevel) return;
            monsterRecruitmentLevel = level;
            contentEconomyCandidate = null;
            Present();
        }

        private MonsterContinuityState MonsterInspectionState()
        {
            if (MonsterProgression != null && IsEditing && draft.MonsterIntents().Any())
                return root.SaveService.PreviewDungeonDraft(root.Save, draft)?.Monsters ?? root.Save.monsterContinuity;
            return root.Save.monsterContinuity;
        }

        private MonsterContinuityRecord InspectMonster(RoomContentAssignment assignment) =>
            assignment?.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId
                ? MonsterInspectionState()?.Records.SingleOrDefault(value => value.AssignmentId == assignment.AssignmentId)
                : null;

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

        private MonsterDraftIntent SelectedMonsterIntent(MonsterDraftOperation operation, MonsterContinuityRecord record)
        {
            if (record == null || selected == null) return null;
            return new MonsterDraftIntent
            {
                Operation = operation, AssignmentId = selected.AssignmentId, ExpectedOptionId = selected.OptionId,
                FloorId = selectedFloor, RoomId = selected.RoomInstanceId, ExpectedLevel = record.Level,
                TargetLevel = operation == MonsterDraftOperation.Advance ? record.Level + 1 : 0
            };
        }

        private void AdvanceSelectedMonster()
        {
            if (!IsEditing || MonsterProgression == null) return;
            var intent = SelectedMonsterIntent(MonsterDraftOperation.Advance, InspectMonster(selected));
            if (intent == null) return;
            bool accepted = root.SaveService.AcceptMonsterDraft(root.Save, draft, intent, out string reason);
            feedback = accepted ? "ui.dungeon.monster.advance_drafted" : reason ?? TransactionalDungeonDraft.InvalidReason;
            Present();
        }

        private void BeginMonsterReplacement()
        {
            if (!IsEditing || MonsterProgression == null) return;
            var intent = SelectedMonsterIntent(MonsterDraftOperation.Replace, InspectMonster(selected));
            if (intent == null || !OpenContentCategory(MvpDungeonPlacementIds.MonsterCategoryId)) return;
            replacingMonster = intent;
            feedback = "ui.dungeon.monster.replace_hint";
            Present();
        }

        private void RetireSelectedMonster()
        {
            if (!IsEditing || MonsterProgression == null) return;
            var intent = SelectedMonsterIntent(MonsterDraftOperation.Retire, InspectMonster(selected));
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
            selectedRoomId = intent.RoomId;
            RebuildFloor(false);
            world.SelectRoomFootprint(intent.RoomId);
            feedback = "ui.dungeon.monster.retire_drafted";
            Present();
        }

        private void PresentMonsterology(VisualElement ui, bool managing)
        {
            bool choosing = managing && contentCategory == MvpDungeonPlacementIds.MonsterCategoryId &&
                MonsterProgression != null && !contentBrowserOwned && reassigning == null &&
                (contentIntent == null || contentIntent.Operation == DungeonDraftContentOperation.Acquire);
            ui.Q("monsterRecruitmentLevel").style.display = choosing ? DisplayStyle.Flex : DisplayStyle.None;
            if (choosing)
            {
                var lower = ui.Q<Button>("lowerMonsterLevel");
                lower.text = Text("ui.dungeon.monster.lower_level");
                lower.SetEnabled(monsterRecruitmentLevel > 1);
                var higher = ui.Q<Button>("raiseMonsterLevel");
                higher.text = Text("ui.dungeon.monster.raise_level");
                higher.SetEnabled(monsterRecruitmentLevel < MonsterProgression.MaximumLevel);
                string label = Format("ui.dungeon.monster.recruitment_level", monsterRecruitmentLevel, MonsterProgression.MaximumLevel);
                if (replacingMonster != null) label += "\n" + Format("ui.dungeon.monster.replacement_refund", RetirementValue(replacingMonster.AssignmentId));
                ui.Q<Label>("monsterRecruitmentLabel").text = label;
            }

            var record = MonsterProgression == null || managing ? null : InspectMonster(selected);
            bool inspect = record != null && MonsterProgression.TryGetStats(selected.OptionId, record.Level, out _);
            ui.Q("monsterInspection").style.display = inspect ? DisplayStyle.Flex : DisplayStyle.None;
            if (!inspect) return;
            MonsterProgression.TryGetStats(selected.OptionId, record.Level, out var current);
            ui.Q<Label>("monsterStats").text = ProductionDungeonPresenter.MonsterStats(current, Text, Culture);

            var advance = ui.Q<Button>("advanceMonster");
            var replace = ui.Q<Button>("replaceMonster");
            var retire = ui.Q<Button>("retireMonster");
            var cancel = ui.Q<Button>("cancelMonsterRetirement");
            bool confirming = confirmingMonsterRetirement == record.AssignmentId;
            advance.style.display = replace.style.display = retire.style.display = IsEditing ? DisplayStyle.Flex : DisplayStyle.None;
            cancel.style.display = IsEditing && confirming ? DisplayStyle.Flex : DisplayStyle.None;
            advance.text = Text("ui.dungeon.monster.advance");
            replace.text = Text("ui.dungeon.monster.replace");
            retire.text = Text(confirming ? "ui.dungeon.monster.confirm_retirement" : "ui.dungeon.monster.retire");
            cancel.text = Text("ui.dungeon.construction.cancel");

            string information = Format("ui.dungeon.monster.retirement_refund", RetirementValue(record.AssignmentId));
            if (IsEditing && MonsterProgression.TryGetStats(selected.OptionId, record.Level + 1, out var next))
            {
                var quote = root.SaveService.PreviewMonsterDraft(root.Save, draft, SelectedMonsterIntent(MonsterDraftOperation.Advance, record));
                information += "\n" + Format("ui.dungeon.monster.next_level", record.Level + 1,
                    MonsterProgression.ProgressionMana(record.Level, record.Level + 1)) +
                    "\n" + ProductionDungeonPresenter.MonsterStats(next, Text, Culture);
                var purchase = root.DungeonDraftPurchaseEligibility();
                string blocker = !purchase.Allowed ? purchase.MessageKey : quote.Reason;
                if (blocker != null) information += "\n" + Text(blocker);
                else information += "\n" + Format("ui.dungeon.monster.wallet_quote", quote.CreditedRefund,
                    quote.ResultingMana, quote.RequiredReserveAfter);
                advance.SetEnabled(blocker == null && quote.IsAffordable && draft.Durability != DraftDurability.Unknown);
            }
            else
            {
                if (record.Level == MonsterProgression.MaximumLevel) information += "\n" + Text(MonsterProgressionRules.LevelCap);
                advance.SetEnabled(false);
            }
            ui.Q<Label>("monsterAdvanceInfo").text = information;
        }

        private double RetirementValue(string id)
        {
            var published = root.Save.monsterContinuity?.Records.SingleOrDefault(record => record.AssignmentId == id);
            return published?.Investment == null ? 0 : MonsterProgression.RetirementRefund(published.Investment);
        }
    }
}
