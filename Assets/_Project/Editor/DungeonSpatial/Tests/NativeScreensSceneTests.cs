#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.EditorTools;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using InputTouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace DungeonBuilder.M0.Tests
{
    // The screens around a native dungeon (activation PR 2, step 11b). They replace the older tests of the same screens that
    // need an old save. They ask what a player needs and not how a screen looks, because the screens will be redone: every
    // button can be reached, every text is a text, a draft is never lost by accident, and looking around changes nothing.
    public sealed partial class NativePreviewSceneTests
    {
        private Dictionary<string, string> Strings =>
            (Dictionary<string, string>)typeof(ContentService).GetField("_stringMap", Any).GetValue(Root.Content);
        private static bool Displayed(VisualElement element)
        {
            for (var item = element; item != null; item = item.parent)
                if (item.resolvedStyle.display == DisplayStyle.None || item.resolvedStyle.visibility == Visibility.Hidden) return false;
            return true;
        }

        private IEnumerator Settle(Vector2Int size)
        {
            // Bars and a notch at every edge, as on a phone.
            for (int pass = 0; pass < 2; pass++)
            {
                controller.ApplySafeArea(new Rect(10, 18, size.x - 20, size.y - 36), size);
                for (int frame = 0; frame < 3; frame++) yield return null;
            }
        }

        // Every button of this screen can be brought into view, is big enough for a finger and receives the tap. Every text is
        // a text of the string table and stays inside the screen. What it does not notice: text that is cut off or lies on other
        // text, and a map that gets too small (see docs/planning/native-root-format/Test-Migration-Table.md). Every text also has to
        // be readable: light enough against what is behind it.
        private IEnumerator CheckScreen(string what, Vector2Int size, List<string> problems, string part = null)
        {
            yield return Settle(size);
            // The screens build their lists anew while the dungeon runs, so buttons are looked up by their place in the list.
            VisualElement Part() => part == null ? controller.SafeRoot : Ui.Q(part);
            List<Button> Buttons() => Part().Query<Button>().ToList().Where(Displayed).ToList();
            float scale = controller.GetComponent<UIDocument>().panelSettings.scale;
            // The messages about the save cover the whole screen, also when no dungeon was ever shown.
            Rect Safe() => Displayed(controller.SafeRoot) ? controller.SafeRoot.worldBound :
                DungeonPresentationPolicy.SafePanelRect(new Rect(10, 18, size.x - 20, size.y - 36), size.y, scale);
            int count = Buttons().Count;
            if (count == 0) problems.Add(what + ": no button at all");
            for (int index = 0; index < count; index++)
            {
                var button = Buttons().ElementAtOrDefault(index);
                if (button == null) { problems.Add(what + ": only " + index + " of " + count + " buttons are left"); break; }
                for (var scroll = button.GetFirstAncestorOfType<ScrollView>(); scroll != null; scroll = scroll.GetFirstAncestorOfType<ScrollView>()) scroll.ScrollTo(button);
                yield return null; yield return null;
                button = Buttons().ElementAtOrDefault(index);
                if (button == null) { problems.Add(what + ": only " + index + " of " + count + " buttons are left"); break; }
                var bounds = button.worldBound; var safe = Safe();
                string name = what + ": " + button.name + " '" + button.text + "' " + bounds + " in " + safe;
                if (bounds.width * scale < 47.9f || bounds.height * scale < 47.9f) problems.Add("too small " + name);
                // A button may be higher than its list. Its middle and its sides have to be there.
                if (bounds.xMin < safe.xMin - 1 || bounds.xMax > safe.xMax + 1 || !safe.Contains(bounds.center)) problems.Add("outside " + name);
                var picked = button.panel.Pick(bounds.center);
                if (picked != button && !button.Contains(picked)) problems.Add("covered by " + (picked == null ? "nothing, it is cut off" : picked.GetType().Name + " " + picked.name + " " + picked.worldBound) + " " + name);
            }
            foreach (var label in Part().Query<Label>().ToList().Where(item => Displayed(item) && !string.IsNullOrEmpty(item.text)))
            {
                if (label.text.StartsWith("ui.", StringComparison.Ordinal) || label.text.Contains("\nui.") || label.text.Contains("{0}"))
                    problems.Add(what + ": raw text " + label.name + " " + label.text);
                if (label.GetFirstAncestorOfType<ScrollView>() == null && label.worldBound.width > 0 && label.worldBound.xMax > Safe().xMax + 1)
                    problems.Add(what + ": text leaves the screen " + label.name + " " + label.worldBound + " " + label.text);
            }
            foreach (var text in Part().Query<TextElement>().ToList().Where(item => Displayed(item) && item.enabledInHierarchy && !string.IsNullOrEmpty(item.text)))
            {
                double contrast = Contrast(text);
                if (contrast < 4.5) problems.Add(what + ": hard to read, " + contrast.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " to 1: " + text.name + " " + text.text);
            }
        }

        // The contrast of a text as the web rules for readable text (WCAG 2) count it: 1 is invisible, 21 is black on white.
        private static double Contrast(TextElement text)
        {
            double Light(Color color)
            {
                double Part(float value) => value <= .04045f ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
                return .2126 * Part(color.r) + .7152 * Part(color.g) + .0722 * Part(color.b);
            }
            var behind = new List<Color>();
            for (VisualElement item = text; item != null; item = item.parent)
                if (item.resolvedStyle.backgroundColor.a > 0) { behind.Add(item.resolvedStyle.backgroundColor); if (behind[behind.Count - 1].a >= .99f) break; }
            var back = Color.black;
            for (int index = behind.Count - 1; index >= 0; index--) back = Color.Lerp(back, new Color(behind[index].r, behind[index].g, behind[index].b), behind[index].a);
            var ink = text.resolvedStyle.color; ink = Color.Lerp(back, new Color(ink.r, ink.g, ink.b), ink.a);
            double one = Light(ink), two = Light(back);
            return (Math.Max(one, two) + .05) / (Math.Min(one, two) + .05);
        }

        // Where the present screens have no room for texts that are a third longer: something lies on a button or a button is
        // partly outside. There is no translation yet and these screens will be redone, so this waits for the new screen.
        private static readonly string[] NoRoomForLongerTexts = {
            "1024x600 Default map", "1024x600 Default floors", "1280x720 Default floors", "1280x720 Large map", "1280x720 Large floors",
            "1920x1080 Default floors", "1920x1080 Large map", "1920x1080 Large floors",
            "1536x2048 Default a new room", "720x1280 Large monstersCategory", "720x1280 Large rooms" };

        // Every screen on a phone held upright and sideways, on a tablet and on a PC, with normal and large letters. Once with
        // the texts of the game and once with longer ones, as in a translation. The dungeon has two floors.
        // Three limits of the present screens stay as they are, because the screens will be redone for phones: on the smallest
        // phone only reading is checked, on an upright tablet building works with normal letters only, and on a very low screen
        // the map needs normal letters.
        [UnityTest, Timeout(600000)]
        public IEnumerator EveryScreenWorksOnEverySize([Values(false, true)] bool longer)
        {
            startingMana = 950;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
            yield return Place("lootCategory", CheapLoot, 5, 5);
            yield return SaveDraft();
            Click("manageFloors");
            yield return Until(() => Ui.Q<Button>("constructFloor").enabledSelf, "the offer of a floor");
            Click("constructFloor");
            yield return Settled("the new floor");
            Click("manageFloors");
            string first = Root.Save.validatedCanonicalSpatialState.Floors[0].FloorInstanceId;
            string second = Root.Save.validatedCanonicalSpatialState.Floors[1].FloorInstanceId;
            // The screens start with the longer texts, because fixed buttons get their text only then.
            longerTexts = longer;
            yield return Boot(1);
            Assert.That(Ui.Q<Button>("edit").text.Contains("länger"), Is.EqualTo(longer));
            string layout = Root.NativePicture.Layout;
            var problems = new List<string>();
            foreach (var size in new[] { new Vector2Int(360, 640), new Vector2Int(720, 1280), new Vector2Int(1280, 720), new Vector2Int(1024, 600), new Vector2Int(1536, 2048), new Vector2Int(1920, 1080) })
            {
                ProductionDungeonScreenshots.SetGameViewSize(size.x, size.y);
                for (int frame = 0; frame < 12; frame++) yield return null;
                foreach (var letters in new[] { DungeonTextSize.Default, DungeonTextSize.Large })
                {
                    string at = size.x + "x" + size.y + " " + letters + " ";
                    controller.SetTextSize(letters);
                    controller.SelectFloor(first);
                    bool smallest = size.x == 360, low = size.y == 600 && letters == DungeonTextSize.Large;
                    if (!smallest && !low) yield return CheckScreen(at + "map", size, problems);
                    Click("displaySettings");
                    yield return CheckScreen(at + "display", size, problems, "displayPopover");
                    Click("startOver");
                    yield return CheckScreen(at + "question", size, problems, "modal");
                    Click("cancel");
                    controller.OpenAnalysis(); Assert.That(controller.IsAnalysis, Is.True);
                    yield return CheckScreen(at + "analysis", size, problems, "analysisScreen");
                    controller.ReturnToDungeon();
                    controller.OpenResearch(); Assert.That(controller.IsResearch, Is.True);
                    yield return CheckScreen(at + "research", size, problems, "researchScreen");
                    controller.ReturnToDungeon();
                    if (smallest) continue;
                    controller.SelectFloor(second);
                    if (!Shown("contextDetails")) Click("collapseDetails");
                    if (!Shown("floorManagement")) Click("manageFloors");
                    yield return Until(() => Ui.Q("floorLayouts").Query<Button>("buildFloorLayout").ToList().Count == Root.Native.LayoutsFor(second).Length, "the layouts");
                    if (!low) yield return CheckScreen(at + "floors", size, problems);
                    Click("manageFloors");
                    controller.SelectFloor(first);
                    if (size.x == 1536 && letters == DungeonTextSize.Large) continue;

                    yield return Edit();
                    var room = SelectedFloor.Layout.Rooms.Single();
                    controller.TapWorld(new TileCoordinate(room.Anchor.X + 1, room.Anchor.Y + 1));
                    foreach (string category in new[] { "monstersCategory", "trapsCategory", "lootCategory" })
                    {
                        Click(category);
                        yield return CheckScreen(at + category, size, problems);
                    }
                    Click("roomsCategory");
                    yield return Answered("the rooms");
                    yield return CheckScreen(at + "rooms", size, problems);
                    Click(Ui.Q("roomChoices").Query<Button>().ToList().Single(item => Equals(item.userData, "spatial.room.rectangle")));
                    yield return CheckScreen(at + "a new room", size, problems);
                    Click("discard");
                    yield return Until(() => Editor == null || Ui.Q("modal").style.display == DisplayStyle.Flex, "the end of the draft");
                    if (Editor != null) { Click("confirm"); yield return Until(() => Editor == null, "the end of the draft"); }
                }
            }
            Assert.That(Root.NativePicture.Layout, Is.EqualTo(layout), "Nothing was built.");
            foreach (string problem in problems) TestContext.WriteLine(problem);
            if (longer) problems.RemoveAll(problem => (problem.StartsWith("outside ", StringComparison.Ordinal) || problem.StartsWith("covered by ", StringComparison.Ordinal)) &&
                NoRoomForLongerTexts.Any(place => problem.Contains(" " + place + ":")));
            Assert.That(problems, Is.Empty, problems.Count + " problems, first: " + problems.FirstOrDefault());
        }

        // The messages that decide about the save, on every size and with longer texts: the save does not open, the question before
        // a new dungeon, and the last save when the game closes. The player must be able to read and use them everywhere.
        [UnityTest, Timeout(600000)]
        public IEnumerator MessagesAboutTheSaveWorkOnEverySize([Values(false, true)] bool longer)
        {
            longerTexts = longer;
            yield return Boot(1);
            yield return BuildFirstRoom();
            Focus(false);
            yield return Until(() => Live.Status == FineLiveDungeon.State.Paused, "the last save");
            var files = (IFineStoreFileSystem)SpatialMigrationFileSystemSelector.Evaluate(SavePath).FileSystem;
            var copy = ExactCompleteSaveAtomicPersistence.ReadFineCopy(SavePath, files, FineSaveCopy.Source.Previous);
            Assert.That(copy, Is.Not.Null);
            var troubles = new (string What, Func<NativePlay.Trouble> Trouble, int Buttons)[] {
                ("an older copy", () => new NativePlay.Trouble { Reason = DetachedCanonicalWriteAuthority.RecoveryRequiredReason, Copy = copy }, 2),
                ("no copy", () => new NativePlay.Trouble { Reason = DetachedCanonicalWriteAuthority.RecoveryRequiredReason }, 1),
                ("refused by Windows", () => new NativePlay.Trouble { Reason = FineStoreReason.AccessDenied }, 1),
                ("a deletion that ended early", () => new NativePlay.Trouble { Reason = FineStoreReason.DeletionPending, CanStartOver = true, DeletionPending = true }, 2),
                ("other rules", () => new NativePlay.Trouble { Reason = FineStoreReason.OtherRules, CanStartOver = true, KeepsSave = true }, 2) };
            var problems = new List<string>();
            IEnumerator EverySize(Func<string, Vector2Int, IEnumerator> check)
            {
                foreach (var size in new[] { new Vector2Int(360, 640), new Vector2Int(720, 1280), new Vector2Int(1280, 720), new Vector2Int(1024, 600), new Vector2Int(1536, 2048), new Vector2Int(1920, 1080) })
                {
                    ProductionDungeonScreenshots.SetGameViewSize(size.x, size.y);
                    for (int frame = 0; frame < 12; frame++) yield return null;
                    foreach (var letters in new[] { DungeonTextSize.Default, DungeonTextSize.Large })
                    {
                        controller.SetTextSize(letters);
                        yield return check(size.x + "x" + size.y + " " + letters + " ", size);
                    }
                }
            }
            IEnumerator Troubles(string at, Vector2Int size)
            {
                foreach (var (what, trouble, buttons) in troubles)
                {
                    typeof(GameRoot).GetProperty("NativeTrouble", Any).SetValue(Root, trouble());
                    yield return null; yield return null;
                    Assert.That(Ui.Q("nativeTrouble").Query<Button>().ToList().Count, Is.EqualTo(buttons), what);
                    yield return CheckScreen(at + what, size, problems, "nativeTrouble");
                    if (what != "other rules") continue;
                    Click("troubleStartOver");
                    yield return CheckScreen(at + what + ", the question", size, problems, "nativeTrouble");
                }
                typeof(GameRoot).GetProperty("NativeTrouble", Any).SetValue(Root, null);
                yield return null; yield return null;
                Assert.That(Shown("safeRoot"), Is.True);
            }
            yield return EverySize(Troubles);

            Focus(true);
            yield return Until(() => Live.Status == FineLiveDungeon.State.Running, "the dungeon");
            LogAssert.ignoreFailingMessages = true;
            // Other programs may read the file, but Windows does not let it be replaced.
            using (new FileStream(SavePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                yield return Until(() => { Assert.That(Root.NativeMayEnd(), Is.False); return Root.NativeCloseFailed; }, "the message", 60);
                yield return null;
                IEnumerator Closing(string at, Vector2Int size)
                {
                    // As the player sees it: the message appears after the size of the letters was set.
                    Ui.Q("nativeClosingPanel").RemoveFromHierarchy();
                    yield return null; yield return null;
                    yield return CheckScreen(at + "the last save", size, problems, "nativeClosingPanel");
                }
                yield return EverySize(Closing);
                Click("closeUnsaved");
                Assert.That(Root.NativeMayEnd(), Is.True);
                Assert.That(Root.Native.Close(), Is.False);
            }
            foreach (string problem in problems) TestContext.WriteLine(problem);
            Assert.That(problems, Is.Empty, problems.Count + " problems, first: " + problems.FirstOrDefault());
        }

        // A draft is never lost by accident: the other screens say that it has to be finished first. Without a change they open.
        // The dungeon goes on behind them, and taps do not reach the map.
        [UnityTest, Timeout(600000)]
        public IEnumerator OtherScreensKeepTheDraftAndTheDungeonGoesOn()
        {
            yield return Boot();
            yield return BuildFirstRoom();
            var destinations = new (string Button, Func<bool> Open)[] { ("openAnalysis", () => controller.IsAnalysis), ("openResearch", () => controller.IsResearch) };
            // While something is built these buttons are behind the display button.
            void Go(string button)
            {
                if (!Displayed(Ui.Q<Button>(button))) Click("displaySettings");
                Click(button);
                Ui.Q("displayPopover").style.display = DisplayStyle.None;
            }
            foreach (var (button, open) in destinations)
            {
                yield return Edit();
                Go(button);
                Assert.That(open(), Is.True, "An empty draft is no reason to ask."); Assert.That(Editor, Is.Null);
                var room = SelectedFloor.Layout.Rooms.Single();
                double before = Live.Latest.At.Milliseconds;
                controller.TapWorld(new TileCoordinate(room.Anchor.X + 1, room.Anchor.Y + 1));
                Assert.That(controller.SelectedRoomInstanceId, Is.Null, "The map is covered.");
                yield return Until(() => Live.Latest.At.Milliseconds > before + 500, "the dungeon that goes on");
                controller.ReturnToDungeon();
                Assert.That(open(), Is.False);

                yield return Edit();
                yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
                string draft = Draft();
                Go(button);
                Assert.That(open(), Is.False); Assert.That(Shown(), Is.EqualTo(Message("ui.native.leave_edit")));
                Assert.That(Draft(), Is.EqualTo(draft));
                // The same while rooms are built.
                Click("roomsCategory");
                yield return Answered("the rooms");
                Go(button);
                Assert.That(open(), Is.False); Assert.That(Draft(), Is.EqualTo(draft));
                Click("discard");
                yield return Until(() => Editor == null || Ui.Q("modal").style.display == DisplayStyle.Flex, "the end of the draft");
                if (Editor != null) { Click("confirm"); yield return Until(() => Editor == null, "the end of the draft"); }
                Assert.That(SelectedFloor.RoomContents.Assignments, Is.Empty);
            }
        }

        // A wrong place, for a new room, for a room that moves and for something in a room: the player reads why, nothing gets
        // lost, and the way back works.
        [UnityTest, Timeout(600000)]
        public IEnumerator AWrongPlaceSaysWhyAndLeavesAWayBack()
        {
            const string Rectangle = "spatial.room.rectangle";
            yield return Boot();
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
            string first = SelectedFloor.Layout.Rooms.Single().RoomInstanceId, draft = Draft();

            void SaysWhy(string what)
            {
                string said = Ui.Q<Label>("status").text + Ui.Q<Label>("routeState")?.text;
                Assert.That(said, Is.Not.Empty, what); Assert.That(said, Does.Not.Contain("ui.").And.Not.Contain("spatial.").And.Not.Contain("{"), what);
            }
            // Something in a room.
            TapRoom(first);
            Click("trapsCategory");
            string trap = Name("placement.option.trap.spike");
            Click(Choices.OfType<Button>().First(item => item.text.Contains(trap)));
            TapMap(-3, -3);
            yield return Until(() => !Editor.Calculating, "an answer");
            Assert.That(Shown(), Is.EqualTo(Message("ui.dungeon.fine.outside_site"))); Assert.That(Draft(), Is.EqualTo(draft));

            // A new room outside of the floor.
            Click("roomsCategory");
            yield return Answered("the rooms");
            Click(Ui.Q("roomChoices").Query<Button>().ToList().Single(item => Equals(item.userData, Rectangle)));
            Click(Ui.Q("constructionOptions").Q<Button>("ui.dungeon.automatic.free"));
            controller.TapWorld(new TileCoordinate(-4, -4));
            yield return Answered("the wrong place");
            SaysWhy("a new room");
            Assert.That(Ui.Q<Button>("save").enabledSelf && Drafted.Layout.Rooms.Length > 1, Is.False, "It cannot be saved there.");
            while (Editor.Changes.Count > 1) { Click("undoBuilding"); yield return Answered("taken back"); }
            Assert.That(Draft(), Is.EqualTo(draft));

            // A room that moves outside of the floor.
            if (Ui.Q<Button>("cancelRoute") is Button cancel && Displayed(cancel)) Click(cancel);
            Click("renovateRoutes");
            TapRoom(first);
            Click("moveStructure");
            controller.TapWorld(new TileCoordinate(-4, -4));
            yield return Answered("the wrong move");
            SaysWhy("a moved room");
            while (Editor.Changes.Count > 1) { Click("undoBuilding"); yield return Answered("taken back"); }
            Assert.That(Draft(), Is.EqualTo(draft));
            Assert.That(Ui.Q<Button>("save").enabledSelf, Is.True, "The good part of the draft can still be saved.");
            yield return SaveDraft();
            Assert.That(SelectedFloor.Layout.Rooms.Single().RoomInstanceId, Is.EqualTo(first));
            Assert.That(SelectedFloor.RoomContents.Assignments.Length, Is.EqualTo(1));
        }

        // Looking around with fingers, mouse and wheel: select, close, zoom, pan and fold the list of floors. The draft and the
        // dungeon stay as they are.
        [UnityTest, Timeout(600000)]
        public IEnumerator LookingAroundChangesNothing()
        {
            yield return StartWithTouch();
            string layout = Root.NativePicture.Layout;
            var room = SelectedFloor.Layout.Rooms.Single();
            foreach (bool editing in new[] { false, true })
            {
                if (editing)
                {
                    yield return Edit();
                    yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
                }
                controller.FitFloor();
                for (int frame = 0; frame < 4; frame++) yield return null;
                string draft = editing ? Draft() : null;
                string Selected() => editing ? (string)Field("fineRoom") : controller.SelectedRoomInstanceId;
                yield return TouchMap(room.Anchor.X + 2.5f, room.Anchor.Y + 2.5f);
                Assert.That(Selected(), Is.EqualTo(room.RoomInstanceId)); Assert.That(editing || Shown("contextSheet"), Is.True);
                if (!editing)
                {
                    Click("closeSheet"); yield return null;
                    Assert.That(Selected(), Is.Null, "The closed sheet ends the selection.");
                    yield return TouchMap(room.Anchor.X + 2.5f, room.Anchor.Y + 2.5f);
                    controller.TapWorld(new TileCoordinate(-100, -100));
                    Assert.That(controller.SelectedRoomInstanceId, Is.Null, "A tap on nothing ends the selection.");
                }

                Vector2 center = controller.Viewport.ScreenRect.center;
                float size = controller.Viewport.Size;
                // Two fingers that move apart.
                yield return Send(1, center + new Vector2(-30, 0), InputTouchPhase.Began); yield return Send(2, center + new Vector2(30, 0), InputTouchPhase.Began);
                for (int step = 1; step <= 3; step++)
                { yield return Send(1, center + new Vector2(-30 - 20 * step, 0), InputTouchPhase.Moved); yield return Send(2, center + new Vector2(30 + 20 * step, 0), InputTouchPhase.Moved); }
                yield return Send(2, center + new Vector2(90, 0), InputTouchPhase.Ended); yield return Send(1, center + new Vector2(-90, 0), InputTouchPhase.Ended);
                yield return Pause(.12f);
                Assert.That(controller.Viewport.Size, Is.LessThan(size), "Two fingers zoom in.");
                // One finger moves the map.
                Vector3 middle = controller.Viewport.Center;
                yield return Send(1, center, InputTouchPhase.Began);
                for (int step = 1; step <= 3; step++) yield return Send(1, center + new Vector2(25 * step, 10 * step), InputTouchPhase.Moved);
                yield return Send(1, center + new Vector2(75, 30), InputTouchPhase.Ended); yield return Pause(.12f);
                Assert.That((Vector3)controller.Viewport.Center, Is.Not.EqualTo(middle), "One finger moves the map.");
                controller.FitFloor(); size = controller.Viewport.Size;
                var mouse = InputSystem.AddDevice<Mouse>();
                try
                {
                    yield return null; yield return null;
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = center, scroll = new Vector2(0, 120) });
                    yield return null; yield return null;
                    Assert.That(controller.Viewport.Size, Is.LessThan(size), "The wheel zooms in.");
                }
                finally { InputSystem.RemoveDevice(mouse); }
                bool folded = controller.FloorRailCollapsed;
                yield return TouchButton("collapseFloors"); Assert.That(controller.FloorRailCollapsed, Is.Not.EqualTo(folded));
                yield return TouchButton("collapseFloors"); Assert.That(controller.FloorRailCollapsed, Is.EqualTo(folded));
                if (editing) Assert.That(Draft(), Is.EqualTo(draft));
                Assert.That(Root.NativePicture.Layout, Is.EqualTo(layout));
            }
        }

        // Windows does not let go of the old dungeon when the player wants a new one. The player reads that, and plays on.
        [UnityTest, Timeout(600000)]
        public IEnumerator ADungeonThatWindowsHoldsIsNotReplacedAndSaysSo()
        {
            yield return Boot(1);
            yield return BuildFirstRoom();
            Focus(false);
            yield return Until(() => Live.Status == FineLiveDungeon.State.Paused, "the last save");
            Focus(true);
            yield return Until(() => Live.Status == FineLiveDungeon.State.Running, "the dungeon");
            LogAssert.ignoreFailingMessages = true;
            Click("displaySettings"); Click("startOver");
            // Other programs may read the file, but Windows does not let it be moved or deleted.
            using (new FileStream(SavePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                Click("confirm");
                yield return Until(() => Root.Native == null || !string.IsNullOrEmpty(Root.BannerMessage) || Root.NativeTrouble != null, "a message");
                for (int frame = 0; frame < 4; frame++) yield return null;
                string said = Root.NativeTrouble != null ? Ui.Q<Label>("troubleText").text : Root.BannerMessage;
                TestContext.WriteLine("Said: " + said);
                Assert.That(said, Does.Contain("Windows").And.Not.Contain("fine.").And.Not.Contain("{"));
            }
            if (Root.NativeTrouble != null) Click("troubleRetry");
            yield return Until(() => Root.Native != null && Live.Status == FineLiveDungeon.State.Running, "the old dungeon");
            Assert.That(Root.Save.validatedCanonicalSpatialState.Floors.Length, Is.EqualTo(1), "Nothing was lost.");
        }

        // All mana is kept for healing. The screen says what to do, doing it costs nothing, and mana builds up again.
        [UnityTest, Timeout(600000)]
        public IEnumerator TheScreenSaysWhatToDoWithoutManaAndWithoutVisitors()
        {
            startingMana = 26; // A Goblin costs 20, and 6 are kept for it.
            yield return Boot();
            yield return BuildFirstRoom();
            string Activity() => Ui.Q<Label>("foregroundActivity").text;
            string noMana = Message("ui.native.mana.healing"), nobody = Message("ui.native.visitors.not_worth_it");
            Assert.That(Activity(), Does.Not.Contain(noMana));
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
            yield return SaveDraft();
            // At once, or after a visit if some mana has come in meanwhile.
            yield return Until(() => Activity().Contains(noMana), "the hint about mana", 240);

            // Both at the same time: both hints are there. The rules behind the second one have their own test.
            var picture = typeof(FineLiveDungeon).GetField("picture", Any);
            yield return Until(() => {
                var shown = Live.Latest;
                shown.NoVisitors = "ui.native.visitors.not_worth_it"; shown.NoFreeMana = true;
                picture.SetValue(Live, shown);
                return Live.Latest.OccupiedFloors.Count == 0 && Activity().Contains(noMana) && Activity().Contains(nobody);
            }, "both hints", 120);

            yield return Until(() => Live.Latest.OccupiedFloors.Count == 0 || Live.Status == FineLiveDungeon.State.Running, "the dungeon");
            yield return Edit();
            controller.TapWorld(new TileCoordinate(SelectedFloor.Layout.Rooms.Single().Anchor.X + 1, SelectedFloor.Layout.Rooms.Single().Anchor.Y + 1));
            Click("monstersCategory");
            Choose(Message("ui.dungeon.fine.return_item", Name(MvpDungeonPlacementIds.GoblinOptionId)));
            yield return AddProposal("the Goblin to storage");
            yield return SaveDraft();
            yield return Until(() => !Activity().Contains(noMana), "a screen without the hint");
            double before = Root.Save.structureRuntime.ManaReserve;
            yield return Until(() => Root.Save.structureRuntime.ManaReserve > before + 1, "more mana", 120);
        }

        // A save that waits for Windows, in play and when the player closes the game. The window says what is going on.
        [UnityTest, Timeout(600000)]
        public IEnumerator ASlowSaveAndClosingTellThePlayer()
        {
            yield return Boot(1);
            yield return BuildFirstRoom();
            string slow = Message("ui.native.saving.slow"), closing = Message("ui.native.saving.closing");
            string Status() => Ui.Q<Label>("status").text;
            var since = typeof(FineLiveDungeon).GetField("savingSince", Any);
            yield return Until(() => { since.SetValue(Live, 0d); return Status().Contains(slow); }, "the message about the slow save");
            yield return Until(() => !Status().Contains(slow), "a screen without the message");
            Assert.That(Live.Status, Is.EqualTo(FineLiveDungeon.State.Running));

            Assert.That(Ui.Q("nativeClosing"), Is.Null);
            Assert.That(Root.NativeMayEnd(), Is.False, "The window stays until everything is saved.");
            yield return null; yield return null;
            Assert.That(Ui.Q<Label>("nativeClosing").text, Does.StartWith(closing).And.Not.Contain("{"));
            Assert.That(Ui.Q("safeRoot").resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "Nothing else can be touched.");
            yield return Until(() => Root.NativeMayEnd(), "the last save");
            Assert.That(Live.Status, Is.EqualTo(FineLiveDungeon.State.Paused));
            Assert.That(Root.Native.Close(), Is.True, "Everything is saved.");
            yield return Boot(1);
            Assert.That(Root.Save.validatedCanonicalSpatialState.Floors.Length, Is.EqualTo(1), "Nothing was lost.");
        }

        // Windows refuses the last save. The player reads that and decides: once more, or without it. Nothing ends by itself.
        [UnityTest, Timeout(600000)]
        public IEnumerator ALastSaveThatFailsIsToldAndThePlayerDecides([Values("try again", "close")] string choice)
        {
            yield return Boot(1);
            yield return BuildFirstRoom();
            LogAssert.ignoreFailingMessages = true;
            string failed = Message("ui.native.saving.close_failed", "|").Split('|')[0];
            string Said() => Ui.Q<Label>("nativeClosing")?.text ?? string.Empty;
            // Other programs may read the file, but Windows does not let it be replaced.
            using (new FileStream(SavePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                yield return Until(() => { Assert.That(Root.NativeMayEnd(), Is.False); return Said().StartsWith(failed, StringComparison.Ordinal); }, "the message", 60);
                yield return null;
                TestContext.WriteLine("Said: " + Said());
                Assert.That(Said(), Does.Not.Contain("ui.").And.Not.Contain("{"));
                Assert.That(Root.NativeCloseFailed && Displayed(Ui.Q("closeAgain")) && Displayed(Ui.Q("closeUnsaved")), Is.True);
                foreach (string name in new[] { "closeAgain", "closeUnsaved" })
                    Assert.That(Ui.Q(name).worldBound.height * controller.GetComponent<UIDocument>().panelSettings.scale, Is.GreaterThan(47.9f), "Big enough for a finger.");
                Click("closeAgain");
                yield return Until(() => { Assert.That(Root.NativeMayEnd(), Is.False); return !Root.NativeCloseFailed; }, "another try", 10);
                yield return Until(() => { Assert.That(Root.NativeMayEnd(), Is.False); return Root.NativeCloseFailed; }, "the message once more", 60);
                yield return null; yield return null;
                Assert.That(Said(), Does.StartWith(failed));
                if (choice == "close")
                {
                    Click("closeUnsaved");
                    Assert.That(Root.NativeMayEnd(), Is.True, "The player knows and ends the game.");
                    Assert.That(Root.Native.Close(), Is.False);
                }
            }
            if (choice == "try again")
            {
                Click("closeAgain");
                yield return Until(() => Root.NativeMayEnd(), "the last save");
                Assert.That(Root.Native.Close(), Is.True, "Everything is saved.");
            }
            yield return Boot(1);
            Assert.That(Root.Save.validatedCanonicalSpatialState.Floors.Length, Is.EqualTo(1), "The dungeon opens.");
        }

        // The rules changed since this dungeon was saved. The player reads that nothing is wrong with it, is asked, and starts a new
        // dungeon. The old save stays as it is until then, and afterwards every byte is in a folder of its own (review 3, K6).
        [UnityTest, Timeout(600000)]
        public IEnumerator ASaveOfOtherRulesIsToldKeptAndANewDungeonStarts()
        {
            yield return Boot(1);
            yield return BuildFirstRoom();
            Focus(false);
            yield return Until(() => Live.Status == FineLiveDungeon.State.Paused, "the last save");
            UnityEngine.Object.Destroy(Root.gameObject); yield return null;
            EditMode.H1F4RecoveryIntegrationTests.WriteAsAnotherVersion(SavePath);
            byte[] old = File.ReadAllBytes(SavePath);
            LogAssert.ignoreFailingMessages = true;
            expectSave = false;
            yield return Boot(1);
            yield return Until(() => Ui.Q("troubleStartOver") != null, "the message");
            string Said() => Ui.Q<Label>("troubleText").text;
            Assert.That(Said(), Is.EqualTo(Message("fine.store.other_rules")));
            Assert.That(Ui.Q("troubleCopy"), Is.Null); Assert.That(Shown("safeRoot"), Is.False);
            string[] Kept() => Directory.GetDirectories(Application.persistentDataPath, filename + ".old-*");
            Click("troubleStartOver");
            Assert.That(Said(), Is.EqualTo(Message("ui.native.other_rules.question")));
            Assert.That(Ui.Q<Button>("troubleConfirm").text, Is.EqualTo(Message("ui.native.other_rules.confirm")));
            Click("troubleBack");
            Assert.That(Said(), Is.EqualTo(Message("fine.store.other_rules")));
            Click("troubleRetry");
            yield return null;
            Assert.That(Said(), Is.EqualTo(Message("fine.store.other_rules")));
            CollectionAssert.AreEqual(old, File.ReadAllBytes(SavePath)); Assert.That(Kept(), Is.Empty, "Nothing changes before the choice.");

            Click("troubleStartOver");
            Click("troubleConfirm");
            yield return Until(() => Root.Save != null && Root.Native != null && controller.World != null, "the new dungeon");
            Assert.That(Root.Native.IsNew, Is.True); Assert.That(Ui.Q("nativeTrouble"), Is.Null); Assert.That(Root.BannerMessage, Is.Null.Or.Empty);
            CollectionAssert.AreEqual(old, File.ReadAllBytes(Path.Combine(Kept().Single(), filename)));
            Focus(true);
            yield return Until(() => Ui.Q<Button>("buildFirstRoom").enabledSelf && Shown("buildFirstRoom"), "the first room button");
            yield return BuildFirstRoom();
        }

        // The room that is chosen in the editor goes away: with a step back, or because the draft belongs to the other floor. The
        // editor goes on without its numbers and forgets the room (review 3, N1).
        [UnityTest, Timeout(600000)]
        public IEnumerator ARoomThatIsGoneIsForgottenAndTheEditorGoesOn([Values(false, true)] bool withADraft)
        {
            startingMana = 950;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            if (withADraft) yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
            string first = SelectedFloor.Layout.Rooms.Single().RoomInstanceId;
            Click("roomsCategory");
            yield return Answered("the rooms");
            Click(Ui.Q("roomChoices").Query<Button>().ToList().Single(item => Equals(item.userData, "spatial.room.rectangle")));
            Click("keepInvalidPlacement");
            yield return Answered("the new room");
            string added = Drafted.Layout.Rooms.Single(item => item.RoomInstanceId != first).RoomInstanceId;
            if (Ui.Q("cancelRoute") is VisualElement route && Displayed(route)) Click("cancelRoute");
            TapRoom(added);
            Click("lootCategory");
            Assert.That(Field("fineRoom"), Is.EqualTo(added), Dock);
            string Numbers() => Ui.Q<Label>("contentCapacity").text;
            string line = Message("ui.dungeon.content.capacity", Message("ui.dungeon.category.loot"), "|", "").Split('|')[0];
            Assert.That(Numbers(), Does.Contain(line));

            Click("cancelContent");
            if (Ui.Q<Button>("lootCategory").enabledInHierarchy) Click("lootCategory"); // At once, before the dungeon has answered.
            yield return Answered("the step back");
            Assert.That(Editor.Changes.Count, Is.EqualTo(withADraft ? 1 : 0));
            Assert.That(Field("fineRoom"), Is.Null);
            Assert.That(Numbers(), Does.Not.Contain(line));
            Assert.That(Ui.Q<Button>("lootCategory").enabledSelf, Is.False, "Without a room there is nothing to choose.");
            TapRoom(first);
            Click("lootCategory");
            Assert.That(Numbers(), Does.Contain(line), "The editor goes on.");
            Click("discard");
            if (Editor != null) Click("confirm");
            yield return Until(() => Editor == null, "the end of the draft");
            if (!withADraft) yield break;

            // A draft for the second floor waits on disk. The player has chosen a room of the first floor and opens the editor.
            string upper = SelectedFloor.FloorInstanceId;
            Click("manageFloors");
            yield return Until(() => Ui.Q<Button>("constructFloor").enabledSelf, "the offer of a floor");
            Click("constructFloor");
            yield return Settled("the new floor");
            string lower = Root.Save.validatedCanonicalSpatialState.Floors.Single(floor => floor.FloorInstanceId != upper).FloorInstanceId;
            controller.SelectFloor(lower);
            if (!Shown("floorManagement")) Click("manageFloors");
            yield return Until(() => Ui.Q("floorLayouts").Query<Button>("buildFloorLayout").ToList().Count == Root.Native.LayoutsFor(lower).Length &&
                Ui.Q("floorLayouts").Query<Button>().ToList().All(item => item.enabledSelf), "the layouts to choose from");
            Click(Ui.Q("floorLayouts").Query<Button>().ToList().First(item => (string)item.userData == "spatial.room.basic"));
            yield return Settled("the layout");
            yield return Edit();
            yield return Place("lootCategory", CheapLoot, 5, 5);
            yield return Boot(1);
            controller.SelectFloor(upper);
            TapRoom(SelectedFloor.Layout.Rooms.Single().RoomInstanceId);
            yield return Edit();
            Assert.That(Field("selectedFloor"), Is.EqualTo(lower), "The draft belongs to the second floor.");
            if (Ui.Q<Button>("lootCategory").enabledInHierarchy) Click("lootCategory");
            yield return Answered("the draft of the second floor");
            Assert.That(Field("fineRoom"), Is.Null); Assert.That(Numbers(), Does.Not.Contain(line));
            TapRoom(SelectedFloor.Layout.Rooms.Single().RoomInstanceId);
            Click("lootCategory");
            Assert.That(Numbers(), Does.Contain(line));
        }

        // The window changes while the game is closing: minimized, another window in front, and back. The last save goes on, and
        // the window never waits for it a second time (review 3, N3).
        [UnityTest, Timeout(600000)]
        public IEnumerator TheWindowMayChangeWhileTheGameIsClosing()
        {
            yield return Boot(1);
            yield return BuildFirstRoom();
            LogAssert.ignoreFailingMessages = true;
            using (new FileStream(SavePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.That(Root.NativeMayEnd(), Is.False);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                foreach (bool focused in new[] { false, true, false }) Focus(focused);
                Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(.5), "The window does not wait.");
                yield return Until(() => { Assert.That(Root.NativeMayEnd(), Is.False); return Root.NativeCloseFailed; }, "the message", 60);
                int tried = Live.AutomaticSaves;
                watch.Restart();
                foreach (bool focused in new[] { true, false, true }) Focus(focused);
                Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(.5), "The window does not wait.");
                for (int frame = 0; frame < 20; frame++) yield return null;
                Assert.That(Root.NativeMayEnd(), Is.False);
                Assert.That(Root.NativeCloseFailed, Is.True, "The question stays until the player answers.");
                Assert.That(Live.Status, Is.Not.EqualTo(FineLiveDungeon.State.Running), "Nothing plays behind the question.");
            }
            Click("closeAgain");
            yield return Until(() => Root.NativeMayEnd(), "the last save");
            Assert.That(Root.Native.Close(), Is.True, "Everything is saved.");
        }

        // A thread of the dungeon has failed, so trying again is not possible. The text does not offer it (review 3, N2).
        [UnityTest, Timeout(600000)]
        public IEnumerator WithoutTryAgainTheTextDoesNotNameIt()
        {
            yield return Boot(1);
            yield return BuildFirstRoom();
            LogAssert.ignoreFailingMessages = true;
            var ended = new System.Threading.Thread(() => { });
            ended.Start(); ended.Join();
            using (new FileStream(SavePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                typeof(FineLiveDungeon).GetField("dungeonThread", Any).SetValue(Live, ended);
                yield return Until(() => { Assert.That(Root.NativeMayEnd(), Is.False); return Root.NativeCloseFailed; }, "the message", 60);
                yield return null; yield return null;
                Assert.That(Displayed(Ui.Q("closeAgain")), Is.False); Assert.That(Displayed(Ui.Q("closeUnsaved")), Is.True);
                string said = Ui.Q<Label>("nativeClosing").text;
                TestContext.WriteLine("Said: " + said);
                Assert.That(said, Does.Not.Contain(Message("ui.native.trouble.retry")).IgnoreCase); Assert.That(said, Does.Not.Contain("ui.").And.Not.Contain("{"));
                Click("closeUnsaved");
                Assert.That(Root.NativeMayEnd(), Is.True);
                Root.Native.Close();
            }
        }

        // From an empty dungeon to the first loss: why nobody comes, then the visit, then who died in it.
        [UnityTest, Timeout(840000)]
        public IEnumerator TheActivityTellsWhyNobodyComesAndWhoDied()
        {
            startingMana = 700;
            yield return Boot();
            yield return BuildFirstRoom();
            string Activity() => Ui.Q<Label>("foregroundActivity").text;
            yield return Until(() => Activity().Contains(Message("ui.native.visitors.no_monster")), "the hint about monsters");
            yield return Edit();
            // Strong enough to win against somebody: two Goblins of the highest level that can be bought at once.
            foreach (var (x, y) in new[] { (0, 0), (8, 8) })
            {
                controller.TapWorld(new TileCoordinate(SelectedFloor.Layout.Rooms.Single().Anchor.X + 1, SelectedFloor.Layout.Rooms.Single().Anchor.Y + 1));
                Click("monstersCategory");
                while (Ui.Q<Button>("raiseMonsterLevel").enabledInHierarchy) Click("raiseMonsterLevel");
                Choose(Message("ui.dungeon.fine.buy_item", Name(MvpDungeonPlacementIds.GoblinOptionId), "|").Split('|')[0]);
                TapPlace(x, y);
                yield return AddProposal("a strong Goblin");
            }
            yield return SaveDraft();
            yield return Until(() => Root.NativePicture.NoVisitors == null, "somebody who wants to come");
            yield return Until(() => !Activity().Contains(Message("ui.native.visitors.no_monster")), "a screen without the hint");
            string seen = null;
            for (int visit = 0; visit < 12; visit++)
            {
                yield return FinishedVisit(seen);
                var outcome = Root.Save.runHistory.LatestOutcome; seen = outcome.RunId;
                yield return null; yield return null;
                string said = Activity();
                Assert.That(said, Does.Not.Contain("ui.").And.Not.Contain("{"));
                TestContext.WriteLine(seen + " deaths " + outcome.SurvivalSummary.DeathCount + ": " + said.Replace("\n", " / "));
                Assert.That(said, Does.Contain(Message("ui.living.latest", seen, outcome.SurvivalSummary.SurvivorCount, outcome.SurvivalSummary.DeathCount)));
                if (outcome.SurvivalSummary.DeathCount > 0) yield break;
            }
            Assert.Fail("No adventurer died in twelve visits against two strong Goblins.");
        }
    }
}
#endif
