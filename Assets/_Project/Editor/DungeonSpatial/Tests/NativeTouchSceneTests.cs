#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using InputTouchPhase = UnityEngine.InputSystem.TouchPhase;
using InputMouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;

namespace DungeonBuilder.M0.Tests
{
    // Placing with one finger (activation PR 2, step 9b). Every press here is a simulated touch on the screen: no right click,
    // no hovering and no keyboard. The map may not move while something is dragged.
    public sealed partial class NativePreviewSceneTests
    {
        private Touchscreen finger;
        private readonly Dictionary<int, int> touches = new Dictionary<int, int>();
        private int lastTouch;
        private (InputSettings.EditorInputBehaviorInPlayMode, InputSettings.BackgroundBehavior) inputBefore;
        private Camera MapCamera => (Camera)Field("worldCamera");
        private Vector2 Pixel(float x, float y) => MapCamera.WorldToScreenPoint(new Vector3(x, y));
        private bool OnMap(TileCoordinate cell)
        {
            var at = Pixel(cell.X + .5f, cell.Y + .5f);
            return at.x > 0 && at.y > 0 && at.x < Screen.width && at.y < Screen.height && !controller.IsChrome(at, 1);
        }
        private (Vector3, float) View => (MapCamera.transform.position, MapCamera.orthographicSize);

        private IEnumerator Send(int id, Vector2 at, InputTouchPhase phase)
        {
            // Like a real screen: every touch has a number of its own.
            if (phase == InputTouchPhase.Began) touches[id] = ++lastTouch;
            InputSystem.QueueStateEvent(finger, new TouchState { touchId = touches[id], position = at, phase = phase });
            yield return null; yield return null;
        }
        // A finger is down for a moment and then needs a moment for the next tap.
        private IEnumerator TouchAt(Vector2 at, float hold = .06f)
        {
            yield return Send(1, at, InputTouchPhase.Began); yield return Pause(hold);
            yield return Send(1, at, InputTouchPhase.Ended); yield return Pause(.12f);
        }
        private static IEnumerator Pause(float seconds)
        {
            for (float until = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < until;) yield return null;
        }
        private IEnumerator TouchMap(float x, float y)
        {
            Assert.That(controller.IsChrome(Pixel(x, y), 1), Is.False, $"{x},{y} is on the map");
            yield return TouchAt(Pixel(x, y));
        }
        // The screens build their lists anew, so the button is looked up again right before the finger comes down. It stays down
        // while the running dungeon has news several times. The tap counts all the same.
        private IEnumerator TouchButton(Func<Button> find)
        {
            var button = find();
            Assert.That(button?.enabledInHierarchy, Is.True, button?.name + " " + button?.text + " " + Shown());
            for (var scroll = button.GetFirstAncestorOfType<ScrollView>(); scroll != null; scroll = scroll.GetFirstAncestorOfType<ScrollView>()) scroll.ScrollTo(button);
            for (int frame = 0; frame < 4; frame++) yield return null;
            button = find();
            var panel = button.panel.visualTree.worldBound;
            var center = button.worldBound.center;
            yield return TouchAt(new Vector2(center.x / panel.width * Screen.width, Screen.height - center.y / panel.height * Screen.height), .5f);
        }
        private IEnumerator TouchButton(string name) => TouchButton(() => Ui.Q<Button>(name));
        private Button RoomCard(string room) => Ui.Q("roomChoices").Query<Button>().ToList().Single(item => Equals(item.userData, room));
        private AutomaticRoomPlan Plan => (AutomaticRoomPlan)Field("automaticRoom");
        private string[] Visit()
        {
            var layout = Drafted.Layout; var order = new List<string>();
            var node = layout.Nodes.Single(item => item.Kind == FloorRouteNodeKind.Entrance);
            while (node.Kind != FloorRouteNodeKind.Completion)
            {
                string next = layout.Edges.Single(edge => edge.Classification == RouteClassification.Required && edge.SourceNodeId == node.NodeId).DestinationNodeId;
                node = layout.Nodes.Single(item => item.NodeId == next);
                if (node.Kind == FloorRouteNodeKind.Room) order.Add(node.RoomInstanceId);
            }
            return order.ToArray();
        }
        private string Draft() => string.Join("\n", Editor.Changes.Select(change => JsonUtility.ToJson(FineDraftStep.From(change))));
        private IEnumerator Drag(Vector2 from, Vector2 to, InputTouchPhase end, Func<IEnumerator> meanwhile = null)
        {
            var view = View;
            yield return Send(1, from, InputTouchPhase.Began);
            for (int step = 1; step <= 4; step++) yield return Send(1, Vector2.Lerp(from, to, step / 4f), InputTouchPhase.Moved);
            Assert.That(View, Is.EqualTo(view), "The map stays where it is.");
            if (meanwhile != null) yield return meanwhile();
            yield return Send(1, to, end);
            Assert.That(View, Is.EqualTo(view), "The map stays where it is.");
        }

        private IEnumerator StartWithTouch()
        {
            DungeonBuilder.M0.EditorTools.ProductionDungeonScreenshots.SetGameViewSize(1280, 720);
            yield return Boot();
            // Without this the Editor takes some of the touches for itself while another window is in front.
            inputBefore = (InputSystem.settings.editorInputBehaviorInPlayMode, InputSystem.settings.backgroundBehavior);
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            finger = InputSystem.AddDevice<Touchscreen>();
            yield return BuildFirstRoom();
            for (int frame = 0; frame < 4; frame++) yield return null;
        }
        [TearDown]
        public void LiftFinger()
        {
            if (finger == null) return;
            InputSystem.RemoveDevice(finger); finger = null;
            (InputSystem.settings.editorInputBehaviorInPlayMode, InputSystem.settings.backgroundBehavior) = inputBefore;
        }

        // At the end and between two rooms, while adventurers are inside.
        [UnityTest, Timeout(840000)]
        public IEnumerator RoomsAreAddedAutomaticallyWithOneFinger()
        {
            const string Room = "spatial.room.rectangle";
            yield return StartWithTouch();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 7, 8);
            yield return Place("lootCategory", MvpDungeonPlacementIds.HiddenCacheOptionId, 0, 0);
            yield return SaveDraft();
            string first = SelectedFloor.Layout.Rooms.Single().RoomInstanceId;
            int owned = SelectedFloor.RoomContents.Assignments.Length;
            yield return Until(() => Root.NativePicture.OccupiedFloors?.Count > 0, "visitors", 240);
            yield return Edit();
            yield return TouchButton("roomsCategory");
            yield return TouchButton(() => RoomCard(Room));
            Assert.That(Plan?.IsValid, Is.True, Plan?.Reason + " " + Shown());
            Assert.That(Shown(), Is.EqualTo(Message("ui.dungeon.automatic.preview")));
            Assert.That(Editor.Changes, Is.Empty, "Nothing is in the draft before the player adds it.");
            StringAssert.Contains(StructuralEconomyPresenter.FormatTransactionAmount(((StructuralEconomyPreview)Field("automaticQuote")).Cost),
                Ui.Q<Label>("constructionInfo").text, "The price is shown first.");

            // Another place: a tap, and then dragging the room itself.
            var other = Enumerable.Range(0, 144).Select(index => new TileCoordinate(index % 12, index / 12)).Where(cell => !cell.Equals(Plan.Anchor) &&
                OnMap(cell)).First(cell => Editor.PlanRoom(Building, new AutomaticRoomRequest {
                    FloorInstanceId = Drafted.FloorInstanceId, RoomDefinitionId = Room, Anchor = cell }).IsValid);
            var start = Plan.Anchor;
            yield return TouchMap(other.X + .5f, other.Y + .5f);
            Assert.That(Plan.IsValid, Is.True, Shown()); Assert.That(Plan.Anchor, Is.EqualTo(other));
            yield return Drag(Pixel(other.X + .5f, other.Y + .5f), Pixel(start.X + .5f, start.Y + .5f), InputTouchPhase.Ended);
            Assert.That(Plan.IsValid, Is.True, Shown()); Assert.That(Plan.Anchor, Is.EqualTo(start));
            int steps = Plan.Steps.Length;
            Assert.That(Ui.Q<Button>("keepInvalidPlacement").text, Is.EqualTo(Message("ui.dungeon.automatic.add")));
            yield return TouchButton("keepInvalidPlacement");
            yield return Answered("added at the end");
            Assert.That(Visit().Length, Is.EqualTo(2)); Assert.That(Visit()[0], Is.EqualTo(first));
            Assert.That(Editor.Changes.Count, Is.EqualTo(steps)); Assert.That(Editor.Obstacle, Is.Null, Dock);
            yield return TouchButton("undoBuilding");
            yield return Answered("one step back");
            Assert.That(Editor.Changes, Is.Empty); Assert.That(Visit(), Is.EqualTo(new[] { first }));

            yield return TouchButton("roomsCategory");
            yield return TouchButton(() => RoomCard(Room));
            yield return TouchButton("keepInvalidPlacement");
            yield return Answered("added again");
            string last = Visit()[1];

            // Between the two, chosen by the hallway on the map or by its button.
            yield return TouchButton("roomsCategory");
            yield return TouchButton(() => RoomCard(Room));
            yield return TouchButton(() => Ui.Q("constructionOptions").Q<Button>("ui.dungeon.automatic.between"));
            Assert.That(Shown(), Is.EqualTo(Message("ui.dungeon.automatic.pick_gap")));
            var gap = Drafted.Layout.Edges.Single(edge => edge.SourceNodeId == Drafted.Layout.Nodes.Single(node => node.RoomInstanceId == first).NodeId);
            if (gap.CorridorTiles.Length > 0) yield return TouchMap(gap.CorridorTiles[0].X + .5f, gap.CorridorTiles[0].Y + .5f);
            else yield return TouchButton(() => Ui.Q("constructionOptions").Query<Button>("automaticGap").ToList().Single(item => Equals(item.userData, gap.EdgeId)));
            Assert.That(Plan?.IsValid, Is.True, Plan?.Reason + " " + Shown());
            yield return TouchButton("keepInvalidPlacement");
            yield return Answered("added between");
            Assert.That(Visit().Length, Is.EqualTo(3)); Assert.That(Visit()[0], Is.EqualTo(first)); Assert.That(Visit()[2], Is.EqualTo(last));
            Assert.That(Editor.Obstacle, Is.Null, Dock);
            yield return SaveDraft();
            Assert.That(SelectedFloor.Layout.Rooms.Length, Is.EqualTo(3));
            Assert.That(SelectedFloor.RoomContents.Assignments.Length, Is.EqualTo(owned));
            Assert.That(SelectedFloor.Layout.Edges.Where(edge => edge.CorridorTiles.Length > 0).All(edge => edge.AuthoredGeometry != null), Is.True);
            LiftFinger();
        }

        // A trap in a hallway that a new room pushes away goes straight to its new place.
        [UnityTest, Timeout(840000)]
        public IEnumerator TrapGoesFromAChangedHallwayStraightToItsNewPlace()
        {
            const string Basic = "spatial.room.basic";
            yield return StartWithTouch();
            yield return Edit();
            var hall = SelectedFloor.Layout.Edges.First(edge => edge.CorridorTiles.Length > 0);
            var tile = hall.CorridorTiles[0];
            yield return TouchMap(tile.X + .5f, tile.Y + .5f);
            Assert.That(Field("fineEdge"), Is.EqualTo(hall.EdgeId));
            yield return TouchButton("trapsCategory");
            yield return TouchButton(() => Choices.OfType<Button>().First(item => item.text.StartsWith(Name(MvpDungeonPlacementIds.SpikeTrapOptionId), StringComparison.Ordinal) ||
                item.text.Contains(Name(MvpDungeonPlacementIds.SpikeTrapOptionId))));
            yield return TouchMap(tile.X + .1f, tile.Y + .1f);
            yield return AddProposal("the trap");
            yield return SaveDraft();
            string trap = Live.Latest.Placements.Single().AssignmentId;

            yield return Edit();
            yield return TouchButton("roomsCategory");
            yield return TouchButton(() => RoomCard(Basic));
            yield return TouchButton(() => Ui.Q("constructionOptions").Q<Button>("ui.dungeon.automatic.between"));
            yield return TouchButton(() => Ui.Q("constructionOptions").Query<Button>("automaticGap").ToList().Single(item => Equals(item.userData, hall.EdgeId)));
            Assert.That(Plan?.IsValid, Is.True, Plan?.Reason + " " + Shown());
            string added = Plan.RoomInstanceId;
            yield return TouchButton("keepInvalidPlacement");
            yield return Answered("the room");
            int room = Editor.Changes.Count;
            Assert.That(Editor.Obstacle, Is.EqualTo(CorridorRenovationConsequences.UnresolvedReason));
            Assert.That(Ui.Q<Button>("save").enabledSelf, Is.False);
            string before = Draft();
            yield return TouchButton("moveCorridorContent");
            // A place outside changes nothing and says why.
            var free = Enumerable.Range(0, 144).Select(index => new TileCoordinate(index % 12, index / 12)).First(cell =>
                controller.World.SelectContentRoom(cell) == null && controller.World.SelectCorridor(cell) == null && OnMap(cell));
            yield return TouchMap(free.X + .5f, free.Y + .5f);
            yield return Answered("outside");
            Assert.That(Draft(), Is.EqualTo(before)); StringAssert.Contains(Message("ui.dungeon.fine.outside_site"), Dock);
            var target = RoomInDraft(added);
            yield return TouchMap(target.Anchor.X + .1f, target.Anchor.Y + .1f);
            yield return Answered("the trap");
            yield return Answered("the draft");
            Assert.That(Editor.Changes.Count, Is.EqualTo(room + 2), Dock);
            Assert.That(Editor.Obstacle, Is.Null, Dock);
            Assert.That(Editor.Placement(trap).RoomInstanceId, Is.EqualTo(added));
            yield return TouchButton("undoBuilding");
            yield return Answered("one step back");
            Assert.That(Draft(), Is.EqualTo(before));
            Click("renovateRoutes");
            yield return null;
            yield return TouchButton("moveCorridorContent");
            yield return TouchMap(target.Anchor.X + .1f, target.Anchor.Y + .1f);
            yield return Answered("the trap again");
            yield return Answered("the draft again");
            yield return SaveDraft();
            var placed = Live.Latest.Placements.Single();
            Assert.That((placed.AssignmentId, placed.InCustody, placed.RoomInstanceId), Is.EqualTo((trap, false, added)));
            Assert.That(Root.Save.validatedCanonicalSpatialState.LifecycleAndOwnership.ReturnedContents, Is.Empty);
            LiftFinger();
        }

        // Dragging, every way to call it off, dragging with the mouse, and choosing with a tap as before.
        [UnityTest, Timeout(840000)]
        public IEnumerator MonsterIsDraggedToItsNewPlace()
        {
            const string Basic = "spatial.room.basic";
            yield return StartWithTouch();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 7, 8);
            yield return Place("lootCategory", MvpDungeonPlacementIds.HiddenCacheOptionId, 0, 0);
            yield return TouchButton("roomsCategory");
            // Two purchases are in the draft and take their place on the screen. The list of rooms comes into view all the same.
            var shown = Ui.Q("contextDetails").worldBound; var card = RoomCard(Basic).worldBound;
            Assert.That(card.yMin >= shown.yMin - 1 && card.yMax <= shown.yMax + 1, Is.True, card + " in " + shown);
            yield return TouchButton(() => RoomCard(Basic));
            string added = Plan.RoomInstanceId;
            yield return TouchButton("keepInvalidPlacement");
            yield return Answered("a second room");
            yield return SaveDraft();
            var room = SelectedFloor.Layout.Rooms.Single(item => item.RoomInstanceId != added);
            var second = SelectedFloor.Layout.Rooms.Single(item => item.RoomInstanceId == added);
            string goblin = SelectedFloor.RoomContents.Assignments.Single(item => item.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId).AssignmentId;
            yield return Until(() => Root.NativePicture.OccupiedFloors?.Count > 0, "visitors", 240);
            yield return Edit();
            for (int frame = 0; frame < 4; frame++) yield return null;

            Vector2 Stands()
            {
                var cells = Editor.Footprints[goblin];
                return Pixel((cells.Min(cell => cell.X) + cells.Max(cell => cell.X) + 1) / 2f / FineProjection.Scale,
                    (cells.Min(cell => cell.Y) + cells.Max(cell => cell.Y) + 1) / 2f / FineProjection.Scale);
            }
            Vector2 near = Pixel(room.Anchor.X + 1f, room.Anchor.Y + 3f), far = Pixel(second.Anchor.X + 2f, second.Anchor.Y + 2f);
            var home = Editor.Placement(goblin).Local;
            void Unchanged(string how)
            {
                Assert.That(Editor.Changes, Is.Empty, how); Assert.That(Editor.Proposal, Is.Null, how);
                Assert.That(Editor.Placement(goblin).Local, Is.EqualTo(home), how); Assert.That(Field("fineDrag"), Is.Null, how);
            }
            yield return Drag(Stands(), near, InputTouchPhase.Canceled);
            yield return Until(() => !Editor.Calculating, "nothing"); Unchanged("The phone called it off.");
            // A second finger.
            var view = View;
            yield return Send(1, Stands(), InputTouchPhase.Began);
            yield return Send(1, near, InputTouchPhase.Moved);
            yield return Send(2, near + Vector2.right * 60, InputTouchPhase.Began);
            Unchanged("A second finger.");
            yield return Send(2, near + Vector2.right * 60, InputTouchPhase.Ended);
            yield return Send(1, near, InputTouchPhase.Ended);
            yield return Until(() => !Editor.Calculating, "nothing"); Unchanged("Both fingers left.");
            // The game loses the screen, for example for a phone call.
            yield return Send(1, Stands(), InputTouchPhase.Began);
            yield return Send(1, near, InputTouchPhase.Moved);
            typeof(ProductionDungeonController).GetMethod("OnApplicationFocus", Any).Invoke(controller, new object[] { false });
            Unchanged("The game lost the screen.");
            yield return Send(1, near, InputTouchPhase.Ended);
            yield return Until(() => !Editor.Calculating, "nothing"); Unchanged("Afterwards.");
            // Let go over a button.
            var panel = Ui.panel.visualTree.worldBound; var button = Ui.Q<Button>("discard").worldBound.center;
            yield return Drag(Stands(), new Vector2(button.x / panel.width * Screen.width, Screen.height - button.y / panel.height * Screen.height), InputTouchPhase.Ended);
            yield return Until(() => !Editor.Calculating, "nothing"); Unchanged("Let go over a button.");
            // Let go outside every room.
            var free = Enumerable.Range(0, 144).Select(index => new TileCoordinate(index % 12, index / 12)).First(cell =>
                controller.World.SelectContentRoom(cell) == null && OnMap(cell));
            yield return Drag(Stands(), Pixel(free.X + .5f, free.Y + .5f), InputTouchPhase.Ended);
            yield return Until(() => !Editor.Calculating, "nothing"); Unchanged("Outside.");
            Assert.That(Shown(), Is.EqualTo(Message("ui.dungeon.fine.outside_site")));

            // In its room, then into the other one. Each drag is one step.
            yield return Drag(Stands(), near, InputTouchPhase.Ended);
            yield return Until(() => Editor.Changes.Count == 1 && !Editor.Calculating, "the drop"); yield return null;
            Assert.That(Editor.Placement(goblin).RoomInstanceId, Is.EqualTo(room.RoomInstanceId)); Assert.That(Editor.Placement(goblin).Local, Is.Not.EqualTo(home));
            Assert.That(Vector2.Distance(Stands(), near), Is.LessThan(Vector2.Distance(Pixel(0, 0), Pixel(.3f, .3f))), "It stands where the finger was.");
            yield return Drag(Stands(), far, InputTouchPhase.Ended);
            yield return Until(() => Editor.Changes.Count == 2 && !Editor.Calculating, "the other room"); yield return null;
            Assert.That(Editor.Placement(goblin).RoomInstanceId, Is.EqualTo(added));
            yield return TouchButton("cancelContent");
            yield return Until(() => Editor.Changes.Count == 1 && !Editor.Calculating, "one step back");
            Assert.That(Editor.Placement(goblin).RoomInstanceId, Is.EqualTo(room.RoomInstanceId));

            // Choosing it and tapping the new place still works, also in another room.
            yield return null;
            yield return TouchMap(room.Anchor.X + 3.5f, room.Anchor.Y + .5f);
            yield return TouchButton("monstersCategory");
            yield return TouchButton(() => Choices.OfType<Button>().Single(item => item.text == Message("ui.dungeon.fine.move_item", Name(MvpDungeonPlacementIds.GoblinOptionId))));
            yield return TouchMap(second.Anchor.X + 1f, second.Anchor.Y + 1f);
            yield return Until(() => !Editor.Calculating && Editor.Proposal != null, "the tapped place"); yield return null;
            Assert.That(Editor.Candidate, Is.Not.Null, Shown());
            yield return TouchButton("confirmContent");
            yield return Until(() => Editor.Changes.Count == 2 && !Editor.Calculating, "the tap"); yield return null;
            Assert.That(Editor.Placement(goblin).RoomInstanceId, Is.EqualTo(added));

            // The mouse does the same.
            LiftFinger();
            var mouse = Mouse.current ?? InputSystem.AddDevice<Mouse>();
            view = View;
            Vector2 from = Stands(), to = Pixel(second.Anchor.X + 3f, second.Anchor.Y + 3f);
            foreach (var (at, pressed) in new[] { (from, false), (from, true), (Vector2.Lerp(from, to, .5f), true), (to, true), (to, false) })
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = at }.WithButton(InputMouseButton.Left, pressed));
                yield return null; yield return null;
            }
            yield return Until(() => Editor.Changes.Count == 3 && !Editor.Calculating, "the mouse"); yield return null;
            Assert.That(View, Is.EqualTo(view));
            var last = Editor.Placement(goblin).Local;
            yield return SaveDraft();
            var placed = Live.Latest.Placements.Single(item => item.AssignmentId == goblin);
            Assert.That((placed.RoomInstanceId, placed.Local, placed.InCustody), Is.EqualTo((added, last, false)));
            Assert.That(Live.Latest.Placements.Count, Is.EqualTo(2));
        }
    }
}
#endif
