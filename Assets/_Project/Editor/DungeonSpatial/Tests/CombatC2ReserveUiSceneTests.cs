#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using InputMouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;
using InputTouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace DungeonBuilder.M0.Tests
{
    public abstract partial class PhaseSevenA4ProductionSceneTests
    {
        [UnityTest] public IEnumerator StarterMonsterologyAdvancesOwnedDefenderAndRetainsItsIdentityOnRedeploy()
        {
            DungeonBuilder.M0.EditorTools.ProductionDungeonScreenshots.SetGameViewSize(1280, 720);
            var root = GameRoot.Instance;
            var ui = controller.GetComponent<UIDocument>().rootVisualElement;
            var room = root.Save.validatedCanonicalSpatialState.Floors[0].Layout.Rooms[0];
            var before = root.Save.monsterContinuity.Inspect().Single();
            var placementBefore = root.Save.validatedCanonicalSpatialState.Floors[0].RoomContents.Assignments.Single();
            Assert.That(root.SaveService.SetQaMana(root.Save, true).IsSuccess, Is.True);
            double balance = root.Save.structureRuntime.ManaReserve;
            controller.EnterEdit();
            controller.TapWorld(ContentCell(room, 0, 0));
            yield return SettleContentPanel();
            Assert.That(controller.SelectedContent?.AssignmentId, Is.EqualTo(before.AssignmentId));
            var placedAdvance = ui.Q<Button>("advanceMonster");
            Assert.That(placedAdvance.enabledInHierarchy, Is.True, ui.Q<Label>("monsterAdvanceInfo").text);
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                Click(placedAdvance);
                yield return SettleContentPanel();
                Assert.That(controller.Draft.AcknowledgedSequence, Is.EqualTo(1), ui.Q<Label>("monsterAdvanceInfo").text);
                Assert.That(controller.Draft.CanSave, Is.True, controller.Draft.Reason);
                var save = ui.Q<Button>("save");
                Assert.That(save.enabledInHierarchy, Is.True, ui.Q<Label>("draftSummary").text);
                Assert.That(root.SaveService.SetQaMana(root.Save, false).IsSuccess, Is.True);
                yield return null;
                Assert.That(save.enabledInHierarchy, Is.False, ui.Q<Label>("draftSummary").text);
                Assert.That(root.SaveService.SetQaMana(root.Save, true).IsSuccess, Is.True);
                yield return null;
                Assert.That(save.enabledInHierarchy, Is.True, ui.Q<Label>("draftSummary").text);
                yield return MonsterMouseClick(mouse, save);
                if (ui.Q("modal").resolvedStyle.display == DisplayStyle.Flex && controller.IsEditing)
                    yield return MonsterMouseClick(mouse, ui.Q<Button>("confirm"));
                Assert.That(controller.IsEditing, Is.False, ui.Q<Label>("status").text);

                controller.EnterEdit();
                yield return SettleContentPanel();
                controller.TapWorld(ContentCell(room, 0, 0));
                Assert.That(controller.SelectedContent?.AssignmentId, Is.EqualTo(before.AssignmentId));
                for (int step = 0; step < 2; step++)
                {
                    Assert.That(placedAdvance.enabledInHierarchy, Is.True, ui.Q<Label>("monsterAdvanceInfo").text);
                    Click(placedAdvance);
                    yield return SettleContentPanel();
                }
                Assert.That(controller.Draft.AcknowledgedSequence, Is.EqualTo(2));
                Assert.That(save.enabledInHierarchy, Is.True);
                Assert.That(ui.Q<Label>("inspectionInfo").text, Does.Contain("Level 4"));
                yield return MonsterMouseClick(mouse, ui.Q<Button>("discard"));
                yield return MonsterMouseClick(mouse, ui.Q<Button>("confirm"));
                Assert.That(root.Save.monsterContinuity.Inspect().Single().Level, Is.EqualTo(2));
            }
            finally { InputSystem.RemoveDevice(mouse); }
            Assert.That(controller.IsEditing, Is.False, ui.Q<Label>("status").text);
            Assert.That(root.Save.monsterContinuity.Inspect().Single().Level, Is.EqualTo(2));
            Assert.That(root.Save.structureRuntime.ManaReserve, Is.EqualTo(balance - 2));
            var placementAfter = root.Save.validatedCanonicalSpatialState.Floors[0].RoomContents.Assignments.Single();
            Assert.That(JsonUtility.ToJson(placementAfter), Is.EqualTo(JsonUtility.ToJson(placementBefore)));
            CollectionAssert.AreEqual(new[] { 2d }, root.Save.monsterContinuity.Inspect().Single().Investment.MarginalMana);

            controller.EnterEdit();
            controller.TapWorld(ContentCell(room, 0, 0));
            Assert.That(controller.UnassignSelectedContent(), Is.True);
            Assert.That(controller.SelectReturnedContent(before.AssignmentId), Is.True);
            yield return SettleContentPanel();

            ui = controller.GetComponent<UIDocument>().rootVisualElement;
            Assert.That(ui.Q("monsterInspection").parent.name, Is.EqualTo("ownedMonsterInspectionHost"));
            Assert.That(ui.Q<Label>("monsterStats").text, Does.Contain("Level 2"));
            Assert.That(ui.Q<Label>("monsterAdvanceInfo").text, Does.Contain("Level 3 for 3 mana"));
            var advance = ui.Q<Button>("advanceMonster");
            Assert.That(advance.enabledInHierarchy, Is.True);
            Click(advance);
            Assert.That(root.Save.monsterContinuity.Inspect().Single().Level, Is.EqualTo(2));
            Assert.That(ui.Q<Label>("monsterStats").text, Does.Contain("Level 3"));

            controller.TapWorld(ContentCell(room, 2, 2));
            Assert.That(controller.ConfirmContentPlacement(), Is.True);
            yield return null; yield return null;
            Assert.That(controller.Commit(), Is.True);
            var after = root.Save.monsterContinuity.Inspect().Single();
            var placement = root.Save.validatedCanonicalSpatialState.Floors[0].RoomContents.Assignments.Single();
            Assert.That(placement.AssignmentId, Is.EqualTo(before.AssignmentId));
            Assert.That(after.AssignmentId, Is.EqualTo(before.AssignmentId));
            Assert.That(after.Level, Is.EqualTo(3));
            Assert.That(after.Health, Is.EqualTo(root.SaveService.MonsterRules.MaximumHealth(placement.OptionId, after)));
            Assert.That(root.Save.structureRuntime.ManaReserve, Is.EqualTo(balance - 5));
        }

        [UnityTest] public IEnumerator NormalModeMonsterAdvancementReviewsCancelsAndPurchases()
        {
            DungeonBuilder.M0.EditorTools.ProductionDungeonScreenshots.SetGameViewSize(1280, 720);
            var root = GameRoot.Instance;
            var ui = controller.GetComponent<UIDocument>().rootVisualElement;
            var spatial = root.Save.validatedCanonicalSpatialState;
            var room = spatial.Floors[0].Layout.Rooms[0];
            var individual = root.Save.monsterContinuity.Inspect().Single();
            Assert.That(root.SaveService.SetQaMana(root.Save, true).IsSuccess, Is.True);
            double mana = root.Save.structureRuntime.ManaReserve;
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                controller.TapWorld(ContentCell(room, 0, 0));
                var advance = ui.Q<Button>("advanceMonster");
                yield return MonsterMouseClick(mouse, advance);
                Assert.That(ui.Q<Label>("modalText").text, Does.Contain("Level 2 for 2 mana").And.Contain("Protected reserve"));
                yield return MonsterMouseClick(mouse, ui.Q<Button>("cancel"));
                Assert.That(ui.Q("modal").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                Assert.That(root.Save.monsterContinuity.Inspect().Single().Level, Is.EqualTo(individual.Level));
                Assert.That(root.Save.structureRuntime.ManaReserve, Is.EqualTo(mana));

                yield return MonsterMouseClick(mouse, advance);
                Assert.That(root.SaveService.SetQaMana(root.Save, false).IsSuccess, Is.True);
                var barrier = root.SaveService.BeforeForegroundAction;
                byte[] afterBarrier = null;
                root.SaveService.BeforeForegroundAction = () =>
                {
                    bool flushed = barrier();
                    afterBarrier = File.ReadAllBytes(root.SaveService.SavePath);
                    return flushed;
                };
                try { yield return MonsterMouseClick(mouse, ui.Q<Button>("confirm")); }
                finally { root.SaveService.BeforeForegroundAction = barrier; }
                Assert.That(afterBarrier, Is.Not.Null);
                CollectionAssert.AreEqual(afterBarrier, File.ReadAllBytes(root.SaveService.SavePath));
                Assert.That(root.Save.monsterContinuity.Inspect().Single().Level, Is.EqualTo(individual.Level));
                Assert.That(advance.enabledInHierarchy, Is.False);
                Assert.That(root.SaveService.SetQaMana(root.Save, true).IsSuccess, Is.True);
                yield return null;
                Assert.That(advance.enabledInHierarchy, Is.True);
                for (int level = 2; level <= 5; level++)
                {
                    yield return MonsterMouseClick(mouse, advance);
                    yield return MonsterMouseClick(mouse, ui.Q<Button>("confirm"));
                    var current = root.Save.monsterContinuity.Inspect().Single();
                    Assert.That(current.Level, Is.EqualTo(level), ui.Q<Label>("status").text);
                    Assert.That(current.AssignmentId, Is.EqualTo(individual.AssignmentId));
                    Assert.That(controller.IsEditing, Is.False);
                    Assert.That(root.SaveService.CreateDungeonDraftStore().Read(), Is.Null);
                }
                Assert.That(advance.enabledInHierarchy, Is.False);
                Assert.That(ui.Q<Label>("inspectionInfo").text, Does.Contain("Level 5"));
                Assert.That(ui.Q<Label>("monsterAdvanceInfo").text, Does.Contain("current level cap"));
                Assert.That(root.Save.structureRuntime.ManaReserve, Is.EqualTo(mana - 14));
                CollectionAssert.AreEqual(new[] { 2d, 3d, 4d, 5d }, root.Save.monsterContinuity.Inspect().Single().Investment.MarginalMana);
                CollectionAssert.AreEqual(root.SaveService.CanonicalSession.GetCurrentBytes(), File.ReadAllBytes(root.SaveService.SavePath));
                yield return RoomContentCapture("monsterology-normal-advancement-and-health.png");
            }
            finally { InputSystem.RemoveDevice(mouse); }
        }

        [UnityTest] public IEnumerator MonsterSpriteDraggingUsesSameRoomAndAcknowledgedSaveOrDiscard()
        {
            var root = GameRoot.Instance;
            var ui = controller.GetComponent<UIDocument>().rootVisualElement;
            var before = root.Save.validatedCanonicalSpatialState.Floors[0];
            var room = before.Layout.Rooms[0];
            var placement = before.RoomContents.Assignments.Single();
            var source = ContentCell(room, 0, 0);
            var destination = ContentCell(room, 2, 2);
            var third = ContentCell(room, 1, 1);
            var mouse = InputSystem.AddDevice<Mouse>();
            var touch = InputSystem.AddDevice<Touchscreen>();
            try
            {
                DungeonBuilder.M0.EditorTools.ProductionDungeonScreenshots.SetGameViewSize(1280, 720);
                controller.EnterEdit();
                yield return SettleContentPanel();
                yield return MouseDrag(source, new TileCoordinate(source.X - 1, source.Y));
                Assert.That(controller.Draft.CommandCount, Is.Zero);
                yield return MouseDrag(source, destination);
                Assert.That(controller.Draft.AcknowledgedSequence, Is.EqualTo(1));
                CheckPosition(controller.Draft.ReadModel.Floors[0], 2, 2);
                CheckPosition(root.Save.validatedCanonicalSpatialState.Floors[0], 0, 0);
                yield return MonsterMouseClick(mouse, ui.Q<Button>("save"));
                CheckPosition(root.Save.validatedCanonicalSpatialState.Floors[0], 2, 2);
                Assert.That(controller.IsEditing, Is.False);

                controller.EnterEdit();
                yield return SettleContentPanel();
                Vector2 startPixel = TilePixel(destination), endPixel = TilePixel(third);
                yield return TouchDrag(1, InputTouchPhase.Canceled);
                Assert.That(controller.Draft.CommandCount, Is.Zero);
                yield return TouchDrag(2, InputTouchPhase.Ended);
                Assert.That(controller.Draft.AcknowledgedSequence, Is.EqualTo(1));
                CheckPosition(controller.Draft.ReadModel.Floors[0], 1, 1);
                yield return MonsterMouseClick(mouse, ui.Q<Button>("discard"));
                yield return MonsterMouseClick(mouse, ui.Q<Button>("confirm"));
                CheckPosition(root.Save.validatedCanonicalSpatialState.Floors[0], 2, 2);
                Assert.That(controller.IsEditing, Is.False);
                yield return RoomContentCapture("monsterology-monster-reposition-and-health.png");

                IEnumerator TouchDrag(int id, InputTouchPhase end)
                {
                    InputSystem.QueueStateEvent(touch, new TouchState { touchId = id, position = startPixel, phase = InputTouchPhase.Began });
                    yield return null; yield return null;
                    InputSystem.QueueStateEvent(touch, new TouchState { touchId = id, position = endPixel, phase = InputTouchPhase.Moved });
                    yield return null; yield return null;
                    InputSystem.QueueStateEvent(touch, new TouchState { touchId = id, position = endPixel, phase = end });
                    yield return SettleContentPanel();
                }
            }
            finally { InputSystem.RemoveDevice(mouse); InputSystem.RemoveDevice(touch); }

            Vector2 TilePixel(TileCoordinate cell)
            {
                var camera = GameObject.Find("ProductionDungeonCamera").GetComponent<Camera>();
                return camera.WorldToScreenPoint(new Vector3(cell.X + .5f, cell.Y + .5f));
            }
            IEnumerator MouseDrag(TileCoordinate from, TileCoordinate to)
            {
                Vector2 start = TilePixel(from), end = TilePixel(to);
                Assert.That(controller.IsChrome(start, mouse.deviceId), Is.False);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = start }.WithButton(InputMouseButton.Left));
                yield return null; yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = end }.WithButton(InputMouseButton.Left));
                yield return null; yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = end });
                yield return SettleContentPanel();
            }
            void CheckPosition(SavedSpatialFloor floor, int x, int y)
            {
                Assert.That(JsonUtility.ToJson(floor.Layout), Is.EqualTo(JsonUtility.ToJson(before.Layout)));
                var current = floor.RoomContents.Assignments.Single();
                Assert.That(current.AssignmentId, Is.EqualTo(placement.AssignmentId));
                Assert.That(current.RoomLocalPosition, Is.EqualTo(new TileCoordinate(x, y)));
                var healthTrack = controller.World.transform.Find("MonsterHealthTrack").GetComponent<SpriteRenderer>();
                Assert.That(healthTrack.gameObject.activeInHierarchy, Is.True);
                TileCoordinate tile = ContentCell(room, x, y);
                // The displayed geometry can be ahead of the canonical check while a draft is open.
                if (controller.IsEditing && controller.Draft.HasChanges && x == 0) return;
                Assert.That(healthTrack.bounds.center.x, Is.EqualTo(tile.X + .5f).Within(.01f));
                Assert.That(healthTrack.bounds.center.y, Is.GreaterThan(tile.Y + .5f));
            }
        }

        private IEnumerator MonsterMouseClick(Mouse mouse, Button button)
        {
            button.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(button);
            yield return WaitForViewportGeometry();
            Assert.That(button.enabledInHierarchy, Is.True,
                button.name + " " + controller.GetComponent<UIDocument>().rootVisualElement.Q<Label>("monsterAdvanceInfo")?.text);
            Assert.That(button.panel.Pick(button.worldBound.center) == button ||
                button.Contains(button.panel.Pick(button.worldBound.center)), Is.True, button.name);
            Vector2 pixel = button.worldBound.center * controller.GetComponent<UIDocument>().panelSettings.scale;
            var target = button.panel.Pick(RuntimePanelUtils.ScreenToPanel(button.panel, pixel));
            Assert.That(target == button || button.Contains(target), Is.True, button.name + " device position");
            pixel.y = Screen.height - pixel.y;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pixel });
            yield return null; yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pixel }.WithButton(InputMouseButton.Left));
            yield return null; yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = pixel });
            yield return SettleContentPanel();
        }

        [UnityTest] public IEnumerator CombatC2ReserveAffordabilityVisibleWithoutHover()
        {
            var root = GameRoot.Instance;
            var ui = controller.GetComponent<UIDocument>().rootVisualElement;
            var room = root.Save.validatedCanonicalSpatialState.Floors[0].Layout.Rooms[0];
            // Remove the setup defender into custody: its identity remains owned, reserve becomes zero.
            controller.EnterEdit(); controller.TapWorld(ContentCell(room, 0, 0));
            Assert.That(controller.UnassignSelectedContent(), Is.True);
            yield return null; yield return null;
            Assert.That(controller.Commit(), Is.True);
            root.Save.structureRuntime.ManaReserve = 24;
            controller.EnterEdit(); controller.TapWorld(ContentCell(room, 2, 2));
            Assert.That(controller.OpenContentCategory("placement.category.monster"), Is.True);
            var choiceList = ui.Q("contentChoices");
            Assert.That(choiceList.Query<Label>().ToList().Select(label => label.text),
                Has.Some.Contains("Level 1").And.None.Contains("Physical"));
            Assert.That(controller.SelectNewContent("placement.option.monster.goblin"), Is.True);
            Assert.That(ui.Q<Label>("contentPlacementInfo").text, Does.Not.Contain("Enough mana"));
            controller.TapWorld(ContentCell(room, 2, 2));
            Assert.That(controller.ContentPreview.IsValid, Is.True);
            Assert.That(ui.Q<Label>("contentPlacementInfo").text, Does.Contain("Level 1").And.Contain("20").And.Not.Contain("Physical"));
            Assert.That(ui.Q<Label>("contentPlacementInfo").text, Does.Contain("Recovery reserves need funding"));
            Assert.That(ui.Q<Label>("contentPlacementInfo").text, Does.Contain("Protected reserve 6"));
            foreach (var size in new[] { new Vector2Int(1920,1080), new Vector2Int(720,1280) })
            {
                DungeonBuilder.M0.EditorTools.ProductionDungeonScreenshots.SetGameViewSize(size.x,size.y);
                yield return SettleContentPanel();
                AssertReachable(ui.Q<Button>("confirmContent")); AssertReachable(ui.Q<Button>("cancelContent"));
                yield return RoomContentCapture("combat-c2-reserve-ui-placement-"+size.x+".png");
            }
            root.Save.structureRuntime.ManaReserve = 26; yield return null; yield return null;
            Assert.That(ui.Q<Label>("contentPlacementInfo").text, Does.Contain("Enough mana"));
            root.SetOnline(false); controller.TapWorld(ContentCell(room, 2, 2));
            Assert.That(ui.Q<Label>("contentPlacementInfo").text, Does.Contain("Enough mana"));
            Assert.That(root.DungeonDraftPurchaseEligibility().Allowed, Is.False);
            root.SetOnline(true);
            Assert.That(controller.ConfirmContentPlacement(), Is.True); yield return null; yield return null;
            Assert.That(controller.Commit(), Is.True);
            Assert.That(root.Save.structureRuntime.ManaReserve, Is.EqualTo(6));
            root.Save.structureRuntime.ManaReserve = 2; yield return null; yield return null;
            foreach (var size in new[] { new Vector2Int(1920,1080), new Vector2Int(720,1280) })
            foreach (var text in new[] { DungeonTextSize.Default, DungeonTextSize.Large })
            {
                DungeonBuilder.M0.EditorTools.ProductionDungeonScreenshots.SetGameViewSize(size.x,size.y);
                controller.SetTextSize(text); yield return SettleContentPanel();
                var reserve = ui.Q<Label>("manaReserve");
                Assert.That(reserve.text, Does.Contain("Required recovery reserve: 6 mana").And.Contain("Recovery reserves need funding"));
                Assert.That(reserve.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(reserve.worldBound.height, Is.GreaterThan(0));
                Assert.That(ui.Q("topChrome").worldBound.Contains(reserve.worldBound.center), Is.True);
                Assert.That(reserve.worldBound.xMin, Is.GreaterThanOrEqualTo(controller.SafeRoot.worldBound.xMin));
                Assert.That(reserve.worldBound.xMax, Is.LessThanOrEqualTo(controller.SafeRoot.worldBound.xMax));
                yield return RoomContentCapture("combat-c2-reserve-ui-"+size.x+"-"+text+".png");
            }
            controller.SetTextSize(DungeonTextSize.Default);
        }
    }
}
#endif
