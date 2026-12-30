using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine.UIElements;

namespace DungeonBuilder.M0
{
    // Building outside the room editor in native play: a new floor, its first layout, opening it, and one more level or
    // another class for a monster. The running dungeon says whether an action is possible and what it costs, by trying it on a copy.
    public sealed partial class ProductionDungeonController
    {
        private sealed class FloorOffer
        {
            internal FineNativeBootstrap.PlayerActionKind Kind;
            internal string RoomDefinitionId;
            internal byte[] Journal;
            internal FineLiveDungeon.TrialRequest Asked;
            internal bool Shown;
        }

        private readonly List<FloorOffer> floorOffers = new List<FloorOffer>();
        private string floorOffersFor;

        private bool CanBuildNative => CanActNative && fineRoomEditor == null && modal.style.display != DisplayStyle.Flex;
        private string NativeText(string key) => NativeRefusal(key) ?? Text(ConstructionReason(key));
        private GateEvaluationInput NativePurchase() => new GateEvaluationInput(RestrictedActionType.Purchase, root.IsOnline, root.VerificationPending);

        // Everything that can change an answer. While it stays the same, nothing is asked again.
        private string FloorSituation() => string.Join("|", root.NativePicture?.Layout, selectedFloor, Mana(root.Save.structureRuntime.ManaReserve),
            root.Native.HeldBack(root.Save), string.Join(",", root.NativePicture?.OccupiedFloors?.Keys.OrderBy(id => id, StringComparer.Ordinal) ??
                Enumerable.Empty<string>()), root.Save.completedResearch?.ProjectIds?.Length);

        private void AskAboutFloors()
        {
            string situation = FloorSituation();
            if (floorOffersFor == situation || floorOffers.Any(offer => offer.Asked?.Done == false)) return;
            floorOffersFor = situation;
            floorOffers.Clear();
            void Ask(FineNativeBootstrap.PlayerActionKind kind, string room = null, byte[] journal = null) => floorOffers.Add(new FloorOffer {
                Kind = kind, RoomDefinitionId = room, Journal = journal, Asked = Live.Try(kind, journal) });
            if (root.Native.NextFloor(root.Save) != null) Ask(FineNativeBootstrap.PlayerActionKind.FloorShell);
            var floor = root.Save.validatedCanonicalSpatialState.Floors.SingleOrDefault(item => item.FloorInstanceId == selectedFloor);
            if (floor?.ActivationState == FloorActivationState.Active && floor.FloorIndex > 0) Ask(FineNativeBootstrap.PlayerActionKind.FloorClosing);
            if (floor?.ActivationState != FloorActivationState.Inactive) return;
            if (floor.Layout.Rooms.Length > 0) Ask(FineNativeBootstrap.PlayerActionKind.FloorActivation);
            else foreach (var layout in root.Native.LayoutsFor(selectedFloor))
                Ask(FineNativeBootstrap.PlayerActionKind.FloorLayout, layout.Room.RoomDefinitionId, root.Native.Action(layout));
        }

        private void UpdateNativeFloors()
        {
            if (!floorManagementOpen || fineRoomEditor != null || Live.Status != FineLiveDungeon.State.Running || NativeWaiting) return;
            AskAboutFloors();
            var answered = floorOffers.Where(offer => offer.Asked.Done && !offer.Shown).ToArray();
            if (answered.Length == 0) return;
            foreach (var offer in answered) offer.Shown = true;
            Present();
        }

        private void PresentNativeFloors(VisualElement ui)
        {
            bool offered = !NeedsFirstRoom && fineRoomEditor == null;
            ui.Q("manageFloors").style.display = offered ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("manageFloors").SetEnabled(offered);
            bool open = offered && floorManagementOpen;
            ui.Q("floorManagement").style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            var layouts = ui.Q("floorLayouts");
            layouts.Clear();
            if (!open) { floorOffersFor = null; floorOffers.Clear(); return; }

            FloorOffer Offer(FineNativeBootstrap.PlayerActionKind kind) => floorOffers.SingleOrDefault(offer => offer.Kind == kind);
            bool Possible(FloorOffer offer) => offer?.Asked.Done == true && offer.Asked.Reason == null && CanBuildNative;
            string Reason(FloorOffer offer) => offer?.Asked.Done != true || offer.Asked.Reason == null ? null : NativeText(offer.Asked.Reason);

            var next = root.Native.NextFloor(root.Save);
            var shell = Offer(FineNativeBootstrap.PlayerActionKind.FloorShell);
            ui.Q("constructFloor").style.display = next != null ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("constructFloor").SetEnabled(Possible(shell));
            ui.Q<Label>("floorConstructionInfo").text = next == null ? Text("ui.dungeon.floors.no_opportunity") :
                Format("ui.dungeon.floors.opportunity", Format("ui.dungeon.floor", next.FloorIndex + 1), Mana(next.ConstructionMana),
                    Text(CompletedResearchStateResolver.HasCompletedProject(root.Save.completedResearch, next.RequiredResearchId)
                        ? "ui.dungeon.floors.permit_met" : "ui.dungeon.floors.permit_missing"));
            ui.Q<Label>("floorConstructionReason").text = Reason(shell) ?? string.Empty;

            var closing = Offer(FineNativeBootstrap.PlayerActionKind.FloorClosing);
            ui.Q("deactivateFloor").style.display = closing != null ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("deactivateFloor").SetEnabled(Possible(closing));
            var activation = Offer(FineNativeBootstrap.PlayerActionKind.FloorActivation);
            ui.Q("activateFloor").style.display = activation != null ? DisplayStyle.Flex : DisplayStyle.None;
            ui.Q<Button>("activateFloor").SetEnabled(Possible(activation));
            var choices = floorOffers.Where(offer => offer.Kind == FineNativeBootstrap.PlayerActionKind.FloorLayout).ToArray();
            ui.Q<Label>("floorLifecycleReason").text = choices.Length > 0 ? Text("ui.dungeon.floors.choose_layout") :
                (activation ?? closing) is FloorOffer change ? Reason(change) ?? Text("ui.dungeon.floors.lifecycle_ready") : string.Empty;
            foreach (var choice in choices)
            {
                var chosen = choice;
                string room = RoomName(draftContext.Production.Catalog.Rooms.Single(item => item.RoomDefinitionId == chosen.RoomDefinitionId));
                var button = new Button(() => BuildFloorLayout(chosen)) { name = "buildFloorLayout", userData = chosen.RoomDefinitionId,
                    text = chosen.Asked.Cost > 0 ? Format("ui.dungeon.floors.layout_offer", room, Mana(chosen.Asked.Cost)) : room };
                button.SetEnabled(Possible(chosen));
                layouts.Add(button);
                string reason = Reason(chosen);
                if (reason != null) layouts.Add(new Label(reason));
            }
            if (choices.Length == 0) return;
            // More than one room, or other places: the same building screens as for a floor that is open.
            var own = new Button(PlanFloorYourself) { name = "planFloor", text = Text("ui.dungeon.floors.plan_yourself") };
            own.SetEnabled(CanBuildNative);
            layouts.Add(own);
        }

        private bool RequestFloorAction(FineNativeBootstrap.PlayerActionKind kind, byte[] journal, string doneKey)
        {
            if (!CanBuildNative) return false;
            // The draft of the room editor belongs to the dungeon as it is now.
            if (root.Native.HasDraft) { feedback = "ui.dungeon.monster.finish_edit"; Present(); return false; }
            Begin(Live.Request(kind, journal, permission: NativePurchase()), doneKey, "manageFloors", "manageFloors");
            return true;
        }

        private bool ConstructNativeFloor() =>
            RequestFloorAction(FineNativeBootstrap.PlayerActionKind.FloorShell, null, "ui.floor.success");
        private void PlanFloorYourself()
        {
            if (!CanBuildNative) return;
            string floor = selectedFloor;
            EnterFineRoomEdit();
            if (fineRoomEditor == null || fineRoomEditor.Unreadable) return;
            // A draft that is already there may be about another floor. It holds the changes of both.
            if (selectedFloor != floor) SelectFloor(floor);
            if (OpenNativeBuilding()) OpenRooms();
        }

        private bool CloseNativeFloor() =>
            RequestFloorAction(FineNativeBootstrap.PlayerActionKind.FloorClosing, null, "ui.floor.lifecycle_success");
        private bool ActivateNativeFloor() =>
            RequestFloorAction(FineNativeBootstrap.PlayerActionKind.FloorActivation, null, "ui.floor.lifecycle_success");
        private void BuildFloorLayout(FloorOffer offer) => RequestFloorAction(offer.Kind, offer.Journal, "ui.dungeon.floors.layout_built");

        // Why neither a level nor a class can be bought for this monster now, whatever the mana says.
        private string NativeAdvancementBlocker(string assignment) => root.Native.HasDraft ? "ui.dungeon.monster.finish_edit" :
            root.NativePicture?.StillMet?.Contains(assignment) == true ? MonsterCapturedObligations.Blocked :
            root.DungeonDraftPurchaseEligibility() is var purchase && !purchase.Allowed ? purchase.MessageKey : null;

        private void PresentNativeAdvancement(VisualElement ui, Button advance, string option, MonsterContinuityRecord monster)
        {
            var mana = root.Native.AffordUpgrade(root.Save, monster.AssignmentId);
            advance.style.display = mana.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            advance.text = Text("ui.dungeon.monster.advance");
            var research = root.SaveService.ResearchProjects.NextMonsterLevelProject(root.Save.completedResearch);
            string information = research == null ? Text(MonsterProgressionRules.LevelCap) :
                Format("ui.dungeon.monster.level_limit", monster.Level, Text(research.NameKey), Mana(research.Timing.ManaCost));
            string blocker = NativeAdvancementBlocker(monster.AssignmentId);
            if (mana is FineRoomEditor.Affordability price && MonsterProgression.TryGetStats(monster.ProfileOf(option), monster.Level + 1, out var next))
                information = Format("ui.dungeon.monster.next_level", monster.Level + 1, price.Price) + "\n" +
                    ProductionDungeonPresenter.MonsterStats(next, Text, Culture) + "\n" + (blocker != null ? Text(blocker) : WalletText(price));
            advance.SetEnabled(mana?.IsAffordable == true && blocker == null && CanActNative && fineRoomEditor == null);
            ui.Q<Label>("monsterAdvanceInfo").text = information;
            var steps = ui.Q("monsterLevelSteps");
            PresentLevelSteps(steps, MonsterLevelSteps, "advanceMonsterLevels", AdvanceSelectedMonster);
            foreach (var button in steps.Children().OfType<Button>())
            {
                int levels = (int)button.userData;
                var cost = root.Native.AffordUpgrade(root.Save, monster.AssignmentId, levels);
                button.style.display = cost.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
                if (!(cost is FineRoomEditor.Affordability all)) continue;
                button.text = Format("ui.dungeon.monster.advance_levels", levels, Mana(all.Price));
                button.SetEnabled(all.IsAffordable && blocker == null && CanActNative && fineRoomEditor == null);
            }
        }

        // What the monster did in the latest visit that it met. An ability is named only when it was used.
        private string VisitText(MonsterVisit visit)
        {
            if (visit == null) return Text("ui.dungeon.monster.visit_none");
            string did = visit.NoAttack == NoAttackReason.DefeatedFirst ? Format("ui.dungeon.monster.visit_fell", visit.Visit, visit.Received, visit.Prevented) :
                visit.NoAttack == NoAttackReason.NobodyInReach ? Format("ui.dungeon.monster.visit_no_reach", visit.Visit, visit.Received, visit.Prevented) :
                Format("ui.dungeon.monster.visit", visit.Visit, visit.Attacks, visit.Dealt, visit.Received, visit.Prevented);
            return visit.Helps == 0 ? did : did + " " + Format(visit.ExtraDamage == 0 ? "ui.dungeon.monster.visit_ability" :
                "ui.dungeon.monster.visit_ability_damage", visit.Helps, visit.ExtraDamage);
        }

        private string WalletText(FineRoomEditor.Affordability mana) => mana.IsAffordable
            ? Format("ui.dungeon.monster.purchase_wallet", mana.Total - mana.Price, mana.Held + mana.Added) : ShortageText(mana);

        // One button for each form and class that the monster can still become. They stay the same objects, so that a finger never loses its button.
        private readonly List<(string Profile, Button Choose, Label Info)> monsterClasses = new List<(string, Button, Label)>();

        private void PresentMonsterClasses(VisualElement ui, string option, MonsterContinuityRecord monster)
        {
            var list = ui.Q("monsterClasses");
            // What it is now stays in the list without being shown.
            var offered = MonsterProgression.ClassesOf(option).Where(profile => profile == monster.ActiveProfile ||
                MonsterProgression.CanBecome(option, monster.ActiveProfile, profile)).ToArray();
            if (!monsterClasses.Select(item => item.Profile).SequenceEqual(offered))
            {
                list.Clear(); monsterClasses.Clear();
                foreach (string profile in offered)
                {
                    var button = new Button(() => ReviewMonsterClass(profile)) { name = "changeClass", userData = profile };
                    var info = new Label { name = "changeClassInfo" };
                    var card = new VisualElement { name = "monsterClass" };
                    card.AddToClassList("class-card"); card.Add(button); card.Add(info);
                    list.Add(card); monsterClasses.Add((profile, button, info));
                }
                SizeForReadingAndTouch(list);
            }
            string blocker = NativeAdvancementBlocker(monster.AssignmentId);
            // The reason stands above already, unless the monster has no further level.
            bool told = blocker == null || monster.Level < MonsterLevelLimit;
            ui.Q<Label>("monsterClassHeading").text = (monster.ActiveProfile == null ? Text("ui.dungeon.monster.no_class") :
                Format("ui.dungeon.monster.has_" + (offered.Length > 1 ? string.Empty : "last_") +
                    (MonsterProgression.IsForm(monster.ActiveProfile) ? "form" : "class"), ContentName(monster.ActiveProfile))) + (told ? string.Empty : "\n" + Text(blocker));
            foreach (var (profile, button, info) in monsterClasses)
            {
                var mana = root.Native.AffordClass(root.Save, monster.AssignmentId, profile);
                button.parent.style.display = mana.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
                if (!(mana is FineRoomEditor.Affordability price)) continue;
                var missing = root.Native.MissingResearch(root.Save, profile);
                button.text = Format(MonsterProgressionRules.IsPaid(monster, profile) ? "ui.dungeon.monster.return_class" : "ui.dungeon.monster.take_class",
                    ContentName(profile), Mana(price.Price));
                string room = root.Native.BossRefusal(root.Save, monster.AssignmentId, profile);
                info.text = ClassText(profile, monster.Level) + PartsText(monster, profile) + (missing == null && room != null ? "\n" + Text(room) : missing != null
                    ? "\n" + Format("ui.dungeon.fine.needs_research", Text(missing.NameKey), Mana(missing.Timing.ManaCost))
                    : blocker != null || price.IsAffordable ? string.Empty : "\n" + ShortageText(price));
                button.SetEnabled(missing == null && room == null && blocker == null && price.IsAffordable && CanActNative && fineRoomEditor == null);
            }
        }

        // Whoever skips a step pays for it as well.
        private string PartsText(MonsterContinuityRecord monster, string profile)
        {
            var parts = MonsterProgressionRules.IsPaid(monster, profile) ? System.Array.Empty<ProfilePayment>() : MonsterProgression.UnpaidParts(monster, profile);
            return parts.Length < 2 ? string.Empty : "\n" + Format("ui.dungeon.monster.class_parts", ContentName(parts[0].Id), Mana(parts[0].Mana),
                ContentName(parts[1].Id), Mana(parts[1].Mana));
        }

        private string ClassText(string profile, int level)
        {
            MonsterProgression.TryGetStats(profile, level, out var stats);
            return Text(profile + ".role") + "\n" + ProductionDungeonPresenter.MonsterStats(stats, Text, Culture);
        }

        private void ReviewMonsterClass(string profile)
        {
            var (id, option, floor, _) = MonsterSelection();
            var monster = id == null ? null : root.Save.monsterContinuity?.Records.SingleOrDefault(record => record.AssignmentId == id);
            if (!CanBuildNative || monster == null || !(root.Native.AffordClass(root.Save, id, profile) is FineRoomEditor.Affordability mana)) return;
            feedback = NativeAdvancementBlocker(id) ?? root.Native.BossRefusal(root.Save, id, profile);
            if (feedback != null) { Present(); return; }
            bool form = MonsterProgression.FormOf(profile) != MonsterProgression.FormOf(monster.ActiveProfile);
            ShowModal(form ? "ui.dungeon.monster.form_review" : "ui.dungeon.monster.class_review", () =>
            {
                if (!CanActNative || NativeAdvancementBlocker(id) != null) { feedback = NativeAdvancementBlocker(id); Present(); return; }
                byte[] journal = root.Native.Action(new FineRoomRosterIntent { FloorInstanceId = floor, Classes = new[] {
                    new FineClassChange { AssignmentId = id, OptionId = option, Level = monster.Level, FromProfile = monster.ActiveProfile, Profile = profile } } });
                Begin(Live.Request(FineNativeBootstrap.PlayerActionKind.RoomContent, journal, permission: NativePurchase()),
                    form ? "ui.dungeon.monster.form_changed" : "ui.dungeon.monster.class_changed", "advanceMonster", "advanceMonster");
            }, form ? "ui.dungeon.monster.confirm_form" : "ui.dungeon.monster.confirm_class");
            document.rootVisualElement.Q<Label>("modalText").text += "\n" +
                Format("ui.dungeon.monster.class_change", ContentName(monster.ProfileOf(option)), ContentName(profile), Mana(mana.Price)) + "\n" +
                ClassText(profile, monster.Level) + PartsText(monster, profile) + "\n" + Text(form ? "ui.dungeon.monster.form_keeps" : "ui.dungeon.monster.class_keeps") + "\n" + WalletText(mana);
        }

        // What adventurers say, below the information about the floor.
        private FineDetachedForeground.ToldDungeon presentedTold;
        private void UpdateToldDungeon()
        {
            var told = root.NativePicture?.Told;
            var label = document.rootVisualElement.Q<Label>("toldDungeon");
            label.style.display = told == null || NeedsFirstRoom ? DisplayStyle.None : document.rootVisualElement.Q("floorSummary").style.display;
            if (told == presentedTold) return;
            presentedTold = told;
            label.text = told == null ? string.Empty : ToldText(told);
        }

        private string ToldText(FineDetachedForeground.ToldDungeon told)
        {
            string text = told.Returned == 0 ? Text("ui.native.told.nobody") :
                Text("ui.native.told.title") + " " + (told.StrongestKind == null ? Text("ui.native.told.no_monster") :
                    Format("ui.native.told.strongest", ContentName(told.StrongestKind), told.StrongestLevel, told.StrongestCertainty)) + " " +
                Format("ui.native.told.things", told.Traps, told.Loot);
            if (told.MissingLevel > 0) text += "\n" + Format("ui.native.told.missing", told.MissingLevel);
            return text + "\n" + (told.ExpectedLowest == told.ExpectedHighest ? Format("ui.native.told.expected_one", told.ExpectedLowest) :
                Format("ui.native.told.expected", told.ExpectedLowest, told.ExpectedHighest));
        }

        // A party came in or left while the panel of a monster is open.
        private bool presentedStillMet;
        private void UpdateMonsterBlocker()
        {
            string id = MonsterSelection().Id;
            bool met = id != null && root.NativePicture?.StillMet?.Contains(id) == true;
            if (met == presentedStillMet) return;
            presentedStillMet = met;
            if (id != null) PresentMonsterology(document.rootVisualElement, IsEditing && contentCategory != null && ContextRoomId != null);
        }

        private void ReviewNativeAdvancement(MonsterDraftIntent intent)
        {
            if (!CanBuildNative || !(root.Native.AffordUpgrade(root.Save, intent.AssignmentId, intent.TargetLevel - intent.ExpectedLevel) is FineRoomEditor.Affordability mana)) return;
            feedback = NativeAdvancementBlocker(intent.AssignmentId);
            if (feedback != null) { Present(); return; }
            ShowModal("ui.dungeon.monster.purchase_review", () =>
            {
                if (!CanActNative || NativeAdvancementBlocker(intent.AssignmentId) != null) { feedback = NativeAdvancementBlocker(intent.AssignmentId); Present(); return; }
                byte[] journal = root.Native.Action(new FineRoomRosterIntent { FloorInstanceId = intent.FloorId, Advances = new[] {
                    new FineMonsterAdvance { AssignmentId = intent.AssignmentId, OptionId = intent.ExpectedOptionId, Level = intent.ExpectedLevel,
                        TargetLevel = intent.TargetLevel } } });
                Begin(Live.Request(FineNativeBootstrap.PlayerActionKind.RoomContent, journal, permission: NativePurchase()),
                    "ui.dungeon.monster.advance_purchased", "advanceMonster", "advanceMonster");
            }, "ui.dungeon.monster.confirm_advancement");
            document.rootVisualElement.Q<Label>("modalText").text += "\n" +
                Format("ui.dungeon.monster.next_level", intent.TargetLevel, mana.Price) + "\n" +
                WalletText(mana);
        }
    }
}
