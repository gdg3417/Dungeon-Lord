#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace DungeonBuilder.M0.Tests
{
    // The native preview in the real scene with its real threads (activation PR 2, step 3): start, first room, room
    // contents, visitors, pause, leaving and coming back, and every start or stop that goes wrong.
    // These tests only run in an isolated product, whose folder holds test saves only. They delete nothing: their small
    // saves stay in that folder and go with it when the isolated product is cleaned up.
    public sealed partial class NativePreviewSceneTests
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private const string CheapLoot = "placement.option.loot_node.hidden_cache";
        private const string IsolatedProduct = "Dungeon Lord B3B2 Smoke ";

        private sealed class PlayClock : IPreciseTimeSource
        {
            private readonly Stopwatch watch = Stopwatch.StartNew();
            private readonly double speed;
            internal volatile bool Fails;
            // What the clock of the PC shows beyond the time that passed.
            internal long WallAdded;
            internal PlayClock(double speed) => this.speed = speed;
            public UnixTimePoint UtcNow() => new UnixTimePoint(UtcNowUnixSeconds(), 0);
            public long UtcNowUnixSeconds() => 2000 + Interlocked.Read(ref WallAdded) + (long)Seconds;
            private double Seconds { get { lock (watch) return watch.Elapsed.TotalSeconds * speed; } }
            internal double Monotonic()
            {
                if (Fails && Thread.CurrentThread.Name == "Native dungeon") throw new TimeoutException("Test: the time cannot be read.");
                return Seconds;
            }
        }

        private string filename;
        private TextAsset config;
        private PlayClock clock;
        private ProductionDungeonController controller;
        private bool expectSave;
        private double? startingMana;
        private bool longerTexts, normalGame, monstersFirstNeedResearch, newDungeon;

        private GameRoot Root => GameRoot.Instance;
        private FineLiveDungeon Live => Root.Native.Live;
        private VisualElement Ui => controller.GetComponent<UIDocument>().rootVisualElement;
        private string SavePath => Path.GetFullPath(Path.Combine(Application.persistentDataPath, filename));

        private static readonly Type Runner = typeof(UnityTestAttribute).Assembly.GetType("UnityEngine.TestTools.TestEnumerator", true);

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Assert.That(Application.productName, Does.StartWith(IsolatedProduct), "Native scene tests need an isolated product.");
            // A test that fails while it waits for a part of itself leaves its position behind in Unity's test runner, and the next
            // test would begin there instead of at its first line, and could "pass" without testing anything.
            Runner.GetMethod("Reset", BindingFlags.Static | BindingFlags.Public).Invoke(null, null);
            if (!Application.isPlaying)
            {
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                    UnityEditor.SceneManagement.NewSceneMode.Single);
                yield return new EnterPlayMode();
            }
            filename = "phase7a4-scene-" + Guid.NewGuid().ToString("N") + ".json";
            expectSave = true; startingMana = null; longerTexts = normalGame = monstersFirstNeedResearch = newDungeon = false;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            // Only a test that has reached its end has passed.
            object body = Runner.GetProperty("Enumerator", BindingFlags.Static | BindingFlags.Public).GetValue(null);
            bool unfinished = body != null && TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Passed &&
                (int)body.GetType().GetField("<>1__state", Any).GetValue(body) >= 0;
            SceneManager.sceneLoaded -= Isolate;
            if (controller != null) UnityEngine.Object.Destroy(controller.gameObject);
            if (Root != null) UnityEngine.Object.Destroy(Root.gameObject);
            yield return null; yield return null;
            LogAssert.ignoreFailingMessages = false;
            Assert.That(unfinished, Is.False, "The test stopped before its end.");
        }

        private void Isolate(Scene scene, LoadSceneMode mode)
        {
            var value = JsonUtility.FromJson<BuildConfig>(Root.buildConfigJson.text);
            value.save.fileName = value.save.nativeFileName = filename;
            if (normalGame) Root.nativePreviewJson = null; // Without the unlock for tests.
            else if (!newDungeon)
            {
                // The preview starts as a new dungeon. The other tests start with the research they need: the second floor, side
                // branches, and every monster except where its research is tested.
                string[] projects = System.Text.RegularExpressions.Regex.Matches(Resources.Load<TextAsset>("research_projects").text, @"""projectId"": ""([a-z0-9_.]+)""")
                    .Cast<System.Text.RegularExpressions.Match>().Select(match => match.Groups[1].Value).Where(id => id == FloorConstructionResearchAuthority.ResearchId ||
                        id == BasicBranchingResearchAuthority.ResearchId || !monstersFirstNeedResearch && id.StartsWith("research.project.", StringComparison.Ordinal) &&
                        id != "research.project.m7_a2_scaffold" && !id.StartsWith("research.project.core_", StringComparison.Ordinal)).ToArray();
                string preview = Root.nativePreviewJson.text, unlocked = preview.Replace("\"UnlockedResearch\": []", "\"UnlockedResearch\": [ \"" + string.Join("\", \"", projects) + "\" ]");
                Assert.That(unlocked, Is.Not.EqualTo(preview));
                Root.nativePreviewJson = new TextAsset(unlocked);
            }
            config = new TextAsset(JsonUtility.ToJson(value));
            Root.buildConfigJson = config;
            if (startingMana.HasValue)
            {
                string settings = Root.fineFirstRoomJson.text;
                string changed = System.Text.RegularExpressions.Regex.Replace(settings, "\"StartingMana\": [0-9.]+", "\"StartingMana\": " +
                    startingMana.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Assert.That(changed, Is.Not.EqualTo(settings));
                Root.fineFirstRoomJson = new TextAsset(changed);
            }
            // As in a translation: every text is about a third longer, from the first moment of the start.
            if (longerTexts)
                Root.stringTableJson = new TextAsset(System.Text.RegularExpressions.Regex.Replace(Root.stringTableJson.text,
                    @"(""text""\s*:\s*"")((?:[^""\\]|\\.){4,})""", text => text.Groups[1].Value + text.Groups[2].Value + " " + string.Concat(
                        Enumerable.Repeat("länger ", Mathf.CeilToInt(text.Groups[2].Value.Length * .3f / 7))).TrimEnd() + "\""));
            Root.InjectSceneRecoveryClockForTests(clock, clock.Monotonic);
        }

        private IEnumerator Boot(double speed = 4, long wallAdded = 0)
        {
            if (Root != null) { UnityEngine.Object.Destroy(Root.gameObject); yield return null; }
            Assert.That(Root == null, Is.True);
            clock = new PlayClock(speed) { WallAdded = wallAdded };
            SceneManager.sceneLoaded -= Isolate; SceneManager.sceneLoaded += Isolate;
            yield return SceneManager.LoadSceneAsync("Assets/_Project/Scenes/Bootstrap.unity");
            // A root that was destroyed still answers through ?. in C#, so ask Unity whether it is there.
            yield return Until(() => Root != null && Root.SaveService != null && (!expectSave || Root.Save != null), "the start");
            controller = UnityEngine.Object.FindFirstObjectByType<ProductionDungeonController>();
            Assert.That(controller, Is.Not.Null);
            if (!expectSave) yield break;
            yield return Until(() => controller.World != null, "the screens");
            Focus(true);
        }

        private bool left;
        private void Focus(bool focused)
        {
            left = !focused;
            typeof(GameRoot).GetMethod("OnApplicationPause", Any).Invoke(Root, new object[] { !focused });
            typeof(GameRoot).GetMethod("OnApplicationFocus", Any).Invoke(Root, new object[] { focused });
        }

        private IEnumerator Until(Func<bool> done, string what, double seconds = 60)
        {
            var watch = Stopwatch.StartNew();
            while (!done())
            {
                if (watch.Elapsed.TotalSeconds > seconds)
                    Assert.Fail("Waited too long for " + what + ". Banner: " + Root?.BannerMessage + " Dungeon: " +
                        Root?.Native?.Live.Status + " " + Root?.Native?.Live.Diagnostic + " Feedback: " + Field("feedback"));
                // Somebody uses the PC meanwhile: Unity's window lost the focus, not the player's.
                if (!left && controller != null && Root?.Native?.Live.Status == FineLiveDungeon.State.Paused) Focus(true);
                yield return null;
            }
        }

        private object Field(string name) => controller == null ? null : typeof(ProductionDungeonController).GetField(name, Any)?.GetValue(controller);
        private FineRoomEditor Editor => (FineRoomEditor)Field("fineRoomEditor");
        private bool Shown(string name) => Ui.Q(name).resolvedStyle.display != DisplayStyle.None && Ui.Q(name).style.display != DisplayStyle.None;
        private void Click(string name) => Click(Ui.Q<Button>(name));
        private static void Click(Button button)
        {
            Assert.That(button?.enabledInHierarchy, Is.True, button?.name + " can be used");
            for (VisualElement item = button; item != null; item = item.parent)
                Assert.That(item.style.display != DisplayStyle.None && item.resolvedStyle.display != DisplayStyle.None, Is.True,
                    button.name + " can be seen, but is hidden by " + item.name);
            typeof(Clickable).GetMethod("SimulateSingleClick", Any).Invoke(button.clickable, new object[] { null, 0 });
        }

        private IEnumerator BuildFirstRoom()
        {
            Assert.That(Root.Save.validatedCanonicalSpatialState.Floors, Is.Empty);
            Click("buildFirstRoom");
            Click("confirm");
            yield return Until(() => Root.Save.validatedCanonicalSpatialState.Floors.Length == 1 && Field("nativeAction") == null, "the first room");
            Assert.That(Shown("buildFirstRoom"), Is.False);
        }

        // Selects the room, a kind and a content, and taps a place in the room as a player does.
        private IEnumerator Place(string categoryButton, string option, int x, int y, string choiceKey = null)
        {
            yield return Try(categoryButton, option, x, y, choiceKey);
            var quote = Editor.Quote;
            Assert.That(Editor.Candidate, Is.Not.Null, "Change " + (Editor.Changes.Count + 1) + ": " + Editor.Reason + " mana " + quote?.CurrentMana +
                " cost " + quote?.Cost + " reserve " + quote?.RequiredReserveAfter + " wallet " + Root.Save.structureRuntime.ManaReserve);
            int before = Editor.Changes.Count;
            Click("confirmContent");
            Assert.That(Editor.Changes.Count, Is.EqualTo(before + 1));
            yield return Until(() => !Editor.Calculating, "the draft");
        }

        // The screens round down, so that they never show more than there is.
        private static string Mana(double value) =>
            PlayerManaPresentationFormatter.FormatDiscreteAmount(Math.Floor(value * 10) / 10, System.Globalization.CultureInfo.CurrentCulture);
        private string Message(string key, params object[] values) => string.Format(Root.Content.GetString(key, "missing " + key), values);
        private string Name(string option) =>
            (string)typeof(ProductionDungeonController).GetMethod("ContentName", Any).Invoke(controller, new object[] { option });
        private System.Collections.Generic.List<VisualElement> Choices => Ui.Q("contentChoices").Children().ToList();

        // Does everything but confirm. With a replaced item, first chooses that item.
        private IEnumerator Try(string categoryButton, string option, int x, int y, string choiceKey = null, string replaced = null)
        {
            var room = SelectedFloor.Layout.Rooms.Single();
            controller.TapWorld(new TileCoordinate(room.Anchor.X + 1, room.Anchor.Y + 1));
            Assert.That(Field("fineRoom"), Is.EqualTo(room.RoomInstanceId), "The room is selected.");
            Click(categoryButton);
            if (replaced != null) Click(Choices.OfType<Button>().Single(item => item.text == Message("ui.dungeon.fine.replace_item", Name(replaced))));
            string name = Name(option);
            string category = categoryButton == "monstersCategory" ? MvpDungeonPlacementIds.MonsterCategoryId :
                categoryButton == "trapsCategory" ? MvpDungeonPlacementIds.TrapCategoryId : MvpDungeonPlacementIds.LootNodeCategoryId;
            Assert.That(Editor.TryPrice(category, option, 1, out double price), Is.True);
            // The player sees the price before buying.
            name = string.Format(Root.Content.GetString(choiceKey ?? "ui.dungeon.fine.buy_item", "missing"), name,
                PlayerManaPresentationFormatter.FormatDiscreteAmount(price, System.Globalization.CultureInfo.CurrentCulture));
            Click(Ui.Q("contentChoices").Query<Button>().ToList().First(item => item.text == name));
            typeof(ProductionDungeonController).GetMethod("TapWorld", Any, null, new[] { typeof(Vector2) }, null).Invoke(controller,
                new object[] { new Vector2(room.Anchor.X + (x + .5f) / FineProjection.Scale, room.Anchor.Y + (y + .5f) / FineProjection.Scale) });
            yield return Until(() => !Editor.Calculating, "a preview");
            Assert.That(Editor.Proposal, Is.Not.Null, "Change " + (Editor.Changes.Count + 1) + ": " + Editor.Reason + " " + Field("feedback") +
                " option " + Field("fineOption") + " item " + Field("fineAssignment"));
        }

        private SavedSpatialFloor SelectedFloor => Root.Save.validatedCanonicalSpatialState.Floors.Single(
            floor => floor.FloorInstanceId == ((string)Field("selectedFloor") ?? Root.Save.validatedCanonicalSpatialState.Floors[0].FloorInstanceId));
        private string Shown() => Ui.Q<Label>("status").text;
        private void Choose(string start) =>
            Click(Choices.OfType<Button>().First(item => item.text.StartsWith(start, StringComparison.Ordinal)));
        private IEnumerator AddProposal(string what)
        {
            yield return Until(() => !Editor.Calculating, what);
            yield return null;
            Assert.That(Editor.Candidate, Is.Not.Null, what + ": " + Editor.Reason + " " + Shown());
            Click("confirmContent");
            yield return Until(() => !Editor.Calculating, "the draft");
        }
        private void TapPlace(int x, int y)
        {
            var room = SelectedFloor.Layout.Rooms.Single();
            typeof(ProductionDungeonController).GetMethod("TapWorld", Any, null, new[] { typeof(Vector2) }, null).Invoke(controller,
                new object[] { new Vector2(room.Anchor.X + (x + .5f) / FineProjection.Scale, room.Anchor.Y + (y + .5f) / FineProjection.Scale) });
        }
        private IEnumerator Settled(string what)
        {
            yield return Until(() => Field("nativeAction") == null, what);
            yield return null;
        }
        private IEnumerator Vacant() => Until(() => Root.NativePicture.OccupiedFloors?.Count == 0, "an empty dungeon", 240);
        private IEnumerator FinishedVisit(string after = null) => Until(() => Root.Save.runHistory?.LatestOutcome?.RunId is string run && run.Length > 0 &&
            run != after && Root.NativePicture.OccupiedFloors?.Count == 0, "a finished visit", 240);

        private IEnumerator Edit()
        {
            yield return Until(() => Ui.Q<Button>("edit").enabledSelf, "the edit button");
            Click("edit");
        }

        private IEnumerator SaveDraft()
        {
            yield return Until(() => Ui.Q<Button>("save").enabledSelf, "the save button");
            Click("save");
            yield return Until(() => Ui.Q("modal").style.display == DisplayStyle.Flex, "the review");
            StringAssert.Contains(Root.Content.GetString("ui.native.commit_review", "missing"), Ui.Q<Label>("modalText").text);
            Click("confirm");
            yield return Until(() => Editor == null || Editor.Saving == null, "the save");
            Assert.That(Editor, Is.Null, "Saved: " + Editor?.Reason);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator NewDungeonIsBuiltFilledVisitedLeftAndReopened()
        {
            yield return Boot();
            Assert.That(Root.IsNativePlay, Is.True);
            Assert.That(Root.TimeService, Is.Null, "The old game clock does not run.");
            Assert.That(Path.GetFullPath(Root.SaveService.SavePath), Is.EqualTo(SavePath));
            foreach (string hidden in new[] { "manageFloors", "floorManagement", "renovateRoutes", "retry" })
                Assert.That(Shown(hidden), Is.False, hidden);
            double mana = Root.Save.structureRuntime.ManaReserve;
            yield return BuildFirstRoom();

            yield return Edit();
            Assert.That(Editor, Is.Not.Null);
            Assert.That(Ui.Q<Button>("save").enabledSelf, Is.False, "Nothing to save yet.");
            // The first room is free. One save buys two things and moves one of them.
            Assert.That(Root.Save.structureRuntime.ManaReserve, Is.EqualTo(mana), "The first room is free.");
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
            // A window of another size draws the screens again, and the editor stays as it is.
            typeof(ProductionDungeonController).GetMethod("Layout", Any).Invoke(controller, null);
            foreach (string category in new[] { "monstersCategory", "trapsCategory", "lootCategory" })
                Assert.That(Ui.Q<Button>(category).enabledSelf, Is.True, category);
            Assert.That(Shown("floorSummary"), Is.False); Assert.That(Shown("roomsCategory"), Is.True, "Rooms are built from here, since step 9.");
            Assert.That(Shown("save"), Is.True); Assert.That(Shown("manageFloors"), Is.False);
            Assert.That(Ui.Q("openAnalysis").parent, Is.SameAs(Ui.Q("displayPopover")), "Analysis moves to the display menu, as in the editor today.");
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 3, 3, "ui.dungeon.fine.move_item");
            yield return Place("lootCategory", CheapLoot, 5, 5);
            yield return SaveDraft();
            Assert.That(Root.NativePicture.Placements.Select(item => item.Local), Is.EquivalentTo(new[] { new FineCell(3, 3), new FineCell(5, 5) }));
            Assert.That(Root.Save.validatedCanonicalSpatialState.Floors.Single().RoomContents.Assignments.Length, Is.EqualTo(2));
            Assert.That(Shown("edit"), Is.True);

            // The dungeon runs by itself: visitors come and a run ends, and the screens keep up with it.
            yield return Until(() => !string.IsNullOrEmpty(Root.Save.runHistory?.LatestOutcome?.RunId), "a finished visit", 180);

            // Pausing stops the dungeon's time, and it goes on afterwards.
            Focus(false);
            Assert.That(Root.PauseLine, Does.Contain("Paused"));
            yield return Until(() => Live.Status == FineLiveDungeon.State.Paused, "the pause");
            Focus(true);
            yield return Until(() => Live.Status == FineLiveDungeon.State.Running, "the dungeon to go on");

            string layout = Root.NativePicture.Layout;
            var native = Root.Native;
            UnityEngine.Object.Destroy(Root.gameObject);
            yield return null; yield return null;
            Assert.That(native.IsClosed, Is.True, "Leaving closes the dungeon and its save.");
            Assert.That(native.Live.Status, Is.EqualTo(FineLiveDungeon.State.Closed));

            yield return Boot();
            Assert.That(Root.Native.IsNew, Is.False);
            Assert.That(Root.NativePicture.Layout, Is.EqualTo(layout));
            Assert.That(Root.NativePicture.Placements.Count, Is.EqualTo(2));
            Assert.That(Root.Save.runHistory.LatestOutcome?.RunId, Is.Not.Null.And.Not.Empty);

            // The reopened dungeon can be changed as before. Right after a visit nobody is inside.
            string seen = Root.Save.runHistory.LatestOutcome.RunId;
            yield return Until(() => Root.Save.runHistory.LatestOutcome.RunId != seen && Root.NativePicture.OccupiedFloors?.Count == 0, "the next visit to end", 180);
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0, "ui.dungeon.fine.move_item");
            yield return SaveDraft();
            Assert.That(Root.NativePicture.Placements.Select(item => item.Local), Is.EquivalentTo(new[] { new FineCell(0, 0), new FineCell(5, 5) }));
        }

        private int Placed(string option) => Root.Save.validatedCanonicalSpatialState.Floors.Single().RoomContents.Assignments
            .Count(item => item.OptionId == option);

        [UnityTest, Timeout(600000)]
        public IEnumerator TwoMonstersAndTwoLootNodesGoIntoOneDraft()
        {
            yield return Boot(1);
            FineFirstRoom.Load(Root.fineFirstRoomJson.bytes, out double starting);
            Assert.That(Root.Save.structureRuntime.ManaReserve, Is.EqualTo(starting), "The starting mana of a new native dungeon.");
            yield return BuildFirstRoom();
            yield return Edit();
            // The numbers follow the draft, as in the current game.
            string Numbers() => Ui.Q<Label>("contentCapacity").text;
            string Full(string category, int used) => Message("ui.dungeon.content.capacity", Message("ui.dungeon.category." + category), used, 2);
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
            Assert.That(Numbers(), Does.Contain(Full("monsters", 1)));
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 10, 10);
            Assert.That(Numbers(), Does.Contain(Full("monsters", 2)));
            yield return Place("lootCategory", CheapLoot, 5, 5);
            Assert.That(Numbers(), Does.Contain(Full("loot", 1)));
            yield return Place("lootCategory", CheapLoot, 15, 15);
            Click("trapsCategory");
            Assert.That(Numbers(), Does.Contain(Full("traps", 0)));
            // Every refusal has its own text: here the room is full of loot.
            yield return Try("lootCategory", CheapLoot, 15, 5);
            Assert.That(Editor.Candidate, Is.Null);
            Assert.That(Ui.Q<Label>("status").text, Is.EqualTo(Message("fine.placement.category_budget")));
            Click("cancelContent");
            yield return Until(() => !Editor.Calculating, "the draft");
            yield return SaveDraft();
            Assert.That(Placed(MvpDungeonPlacementIds.GoblinOptionId), Is.EqualTo(2));
            Assert.That(Placed(CheapLoot), Is.EqualTo(2));

            // The pictures show the cells that the items stand on, also in the corner: nothing is drawn over the wall.
            var room = Root.Save.validatedCanonicalSpatialState.Floors.Single().Layout.Rooms.Single();
            var size = Root.Content.ProductionSpatialContent.Catalog.Rooms.Single(item => item.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint;
            var pictures = ((System.Collections.Generic.List<SpriteRenderer>)typeof(DungeonFloorWorldView).GetField("pool", Any)
                .GetValue(controller.World)).Where(item => item.gameObject.activeSelf).ToArray();
            Assert.That(pictures.Length, Is.EqualTo(4));
            foreach (var picture in pictures)
            {
                Vector3 center = picture.transform.localPosition, half = Vector3.Scale(picture.sprite.bounds.size, picture.transform.localScale) / 2;
                Assert.That(center.x - half.x, Is.GreaterThanOrEqualTo(room.Anchor.X - .001f)); Assert.That(center.y - half.y, Is.GreaterThanOrEqualTo(room.Anchor.Y - .001f));
                Assert.That(center.x + half.x, Is.LessThanOrEqualTo(room.Anchor.X + size.Width + .001f));
                Assert.That(center.y + half.y, Is.LessThanOrEqualTo(room.Anchor.Y + size.Height + .001f));
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator EveryKindOfTrapCanBePlaced()
        {
            const string sigil = "placement.option.trap.chilling_sigil", snare = "placement.option.trap.snare", spike = "placement.option.trap.spike";
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("trapsCategory", sigil, 3, 3);
            yield return Place("trapsCategory", snare, 12, 12);
            yield return SaveDraft();
            Assert.That(Placed(sigil), Is.EqualTo(1)); Assert.That(Placed(snare), Is.EqualTo(1));
            // A room holds two traps, so the third kind replaces one of them.
            yield return Edit();
            yield return Try("trapsCategory", spike, 3, 12);
            Assert.That(Ui.Q<Label>("status").text, Is.EqualTo(Message("fine.placement.category_budget")));
            Click("cancelContent");
            yield return Try("trapsCategory", spike, 12, 12, replaced: snare);
            Assert.That(Editor.Candidate, Is.Not.Null, Editor.Reason);
            Click("confirmContent");
            yield return Until(() => !Editor.Calculating, "the draft");
            yield return SaveDraft();
            Assert.That(Placed(sigil), Is.EqualTo(1)); Assert.That(Placed(spike), Is.EqualTo(1)); Assert.That(Placed(snare), Is.EqualTo(0));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator SecondMonsterAndLootNodeAreAddedInALaterEdit()
        {
            yield return Boot();
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
            yield return Place("lootCategory", CheapLoot, 5, 5);
            yield return SaveDraft();
            yield return Until(() => !string.IsNullOrEmpty(Root.Save.runHistory?.LatestOutcome?.RunId) &&
                Root.NativePicture.OccupiedFloors?.Count == 0, "a finished visit", 180);
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 10, 10);
            yield return Place("lootCategory", CheapLoot, 15, 15);
            yield return SaveDraft();
            Assert.That(Placed(MvpDungeonPlacementIds.GoblinOptionId), Is.EqualTo(2));
            Assert.That(Placed(CheapLoot), Is.EqualTo(2));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TooLittleManaIsShownBeforePlacingAndWhenRefused()
        {
            startingMana = 40;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);

            // 20 mana are left and 6 are held back. The screen says so before anything is placed, and the dungeon agrees.
            string floor = Root.Save.validatedCanonicalSpatialState.Floors.Single().FloorInstanceId, room = (string)Field("fineRoom");
            var preview = typeof(ProductionDungeonController).GetMethod("PreviewFineRoomIntent", Any);
            int refusals = 0, allowed = 0;
            foreach (var (button, category) in new[] { ("monstersCategory", MvpDungeonPlacementIds.MonsterCategoryId),
                ("trapsCategory", MvpDungeonPlacementIds.TrapCategoryId), ("lootCategory", MvpDungeonPlacementIds.LootNodeCategoryId) })
            {
                Click(button);
                foreach (string option in MvpDungeonPlacementIds.OrderedOptionIds.Where(id =>
                    MvpDungeonPlacementIds.TryGetCategoryForOption(id, out string owner) && owner == category).ToArray())
                {
                    if (!Editor.TryPrice(category, option, out double price)) continue;
                    // What still needs research has no button to buy it.
                    if (Editor.MissingResearch(option) != null)
                    {
                        Assert.That(Choices.OfType<Button>().Single(item => item.text == Message("ui.dungeon.fine.locked_item", Name(option))).enabledSelf, Is.False);
                        continue;
                    }
                    var mana = Editor.Afford(floor, category, option, price);
                    var offered = Choices.OfType<Button>().Single(item => item.text == Message("ui.dungeon.fine.buy_item", Name(option), Mana(price)));
                    var why = (Label)Choices[Choices.IndexOf(offered) + 1];
                    string expected = Message(category == MvpDungeonPlacementIds.MonsterCategoryId ? "ui.dungeon.fine.cannot_afford_monster" :
                        "ui.dungeon.fine.cannot_afford", Mana(price), Mana(mana.Added), "{usable}", "{total}", Mana(6));
                    Assert.That(offered.enabledSelf, Is.EqualTo(mana.IsAffordable), option);
                    Assert.That(why.style.display == DisplayStyle.None, Is.EqualTo(mana.IsAffordable), option);
                    void Explains(string text) => Assert.That(text, Does.StartWith(expected.Substring(0, expected.IndexOf("{usable}", StringComparison.Ordinal))), option);
                    if (!mana.IsAffordable) Explains(why.text);

                    // The same purchase in the dungeon itself, as when the mana went down after the choice.
                    preview.Invoke(controller, new object[] { new FineRoomContentIntent { Purchases = new[] { new FineRoomPurchase {
                        CategoryId = category, OptionId = option, Location = new FineDraftLocation { RoomInstanceId = room, Segment = -1, X = 12, Y = 12 } } } } });
                    yield return Until(() => !Editor.Calculating, "a preview");
                    yield return null;
                    Assert.That(Editor.Candidate != null, Is.EqualTo(mana.IsAffordable), option + " " + Editor.Reason);
                    if (mana.IsAffordable) allowed++;
                    else { refusals++; Explains(Ui.Q<Label>("status").text); }
                    Click("cancelContent");
                    yield return Until(() => !Editor.Calculating, "the draft");
                    Assert.That(Editor.Changes.Count, Is.EqualTo(1));
                }
            }
            Assert.That(refusals, Is.GreaterThanOrEqualTo(3)); Assert.That(allowed, Is.GreaterThanOrEqualTo(1));

            // A place outside the room is refused with a reason as well.
            Click("lootCategory");
            Click(Choices.OfType<Button>().First(item => item.enabledSelf && item.text.StartsWith(Name(CheapLoot), StringComparison.Ordinal)));
            typeof(ProductionDungeonController).GetMethod("TapWorld", Any, null, new[] { typeof(Vector2) }, null).Invoke(controller,
                new object[] { new Vector2(-50, -50) });
            Assert.That(Ui.Q<Label>("status").text, Is.EqualTo(Message("ui.dungeon.fine.outside_site")));
            yield return SaveDraft();
            Assert.That(Placed(MvpDungeonPlacementIds.GoblinOptionId), Is.EqualTo(1));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator DraftIsUndoneKeptAcrossALeaveAndDiscarded()
        {
            yield return Boot();
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("lootCategory", CheapLoot, 0, 0);
            yield return Place("lootCategory", CheapLoot, 5, 5);
            Click("cancelContent");
            yield return Until(() => !Editor.Calculating, "the undo");
            Assert.That(Editor.Changes.Count, Is.EqualTo(1));

            yield return Boot();
            yield return Edit();
            yield return Until(() => !Editor.Calculating, "the kept draft");
            Assert.That(Editor.Changes.Count, Is.EqualTo(1), "A draft survives leaving the game.");
            Click("discard");
            if (Ui.Q("modal").style.display == DisplayStyle.Flex) Click("confirm");
            Assert.That(Editor, Is.Null);
            Assert.That(Root.NativePicture.Placements?.Count ?? 0, Is.EqualTo(0));
            yield return Edit();
            Assert.That(Editor.Changes, Is.Empty);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator StoppedDungeonSaysSoAndRetryGoesOn()
        {
            yield return Boot();
            yield return BuildFirstRoom();
            string layout = Root.NativePicture.Layout;
            LogAssert.ignoreFailingMessages = true;
            clock.Fails = true;
            yield return Until(() => Live.Status == FineLiveDungeon.State.Stopped, "the stop");
            yield return null;
            Assert.That(Shown("retry"), Is.True);
            Assert.That(Shown("editActions"), Is.True);
            Assert.That(Shown("save"), Is.False); Assert.That(Shown("discard"), Is.False);
            Assert.That(Ui.Q<Button>("edit").enabledSelf, Is.False);
            clock.Fails = false;
            Click("retry");
            yield return Until(() => Live.Status == FineLiveDungeon.State.Running && !Shown("retry"), "play to go on");

            // A background thread that ended cannot go on: then the save is opened again from its last saved state.
            var ended = Root.Native;
            typeof(FineLiveDungeon).GetMethod("Stop", Any).Invoke(Live, new object[] { FineLiveDungeon.StopReason.ThreadFailed, "Test." });
            yield return Until(() => Shown("retry"), "the second stop");
            Click("retry");
            yield return Until(() => Live.Status == FineLiveDungeon.State.Running && !Shown("retry"), "play to go on again");
            Assert.That(Root.Native, Is.Not.SameAs(ended));
            Assert.That(ended.IsClosed, Is.True);
            Assert.That(Shown("retry"), Is.False);
            Assert.That(Root.NativePicture.Layout, Is.EqualTo(layout));
            yield return Edit();
            Assert.That(Shown("save"), Is.True);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TimeAwayIsReportedOnceAfterAPauseAndAfterAStart()
        {
            string Text() => Ui.Q<Label>("modalText").text;
            bool Reported() => Ui.Q("modal").style.display == DisplayStyle.Flex;
            IEnumerator Leave(long seconds)
            {
                Focus(false);
                yield return Until(() => Live.Status == FineLiveDungeon.State.Paused, "the pause");
                Interlocked.Add(ref clock.WallAdded, seconds);
                Focus(true);
                yield return Until(() => Live.Status == FineLiveDungeon.State.Running, "the dungeon to go on");
                for (int i = 0; i < 5; i++) yield return null;
            }

            yield return Boot(1);
            Assert.That(Reported(), Is.False, "A new dungeon was never left.");
            yield return BuildFirstRoom();
            yield return Leave(20);
            Assert.That(Reported(), Is.False, "A short look at another window needs no message.");

            double before = Root.Save.structureRuntime.ManaReserve;
            yield return Leave(2 * 3600);
            yield return Until(Reported, "the report");
            var away = Root.NativePicture.Away;
            Assert.That(away.Seconds, Is.InRange(7200, 7205));
            Assert.That(away.Changes.ManaEarned, Is.GreaterThan(0));
            Assert.That(Root.Save.structureRuntime.ManaReserve, Is.GreaterThan(before));
            Assert.That(Text(), Does.StartWith(Message("ui.native.away.title")).And.Contains(Message("ui.native.away.hours", 2, 0))
                .And.Contains(Message("ui.native.away.earned", Mana(away.Changes.ManaEarned)))
                .And.Contains(Message("ui.native.away.wallet", Mana(away.Changes.ManaAfter), Mana(away.Changes.ManaCapacity))));
            Assert.That(Text(), Does.Not.Contain("ui.").And.Not.Contain("missing").And.Not.Contain("{0}"));
            Assert.That(Shown("cancel"), Is.False, "There is nothing to cancel.");
            Click("confirm");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(Reported(), Is.False, "It is shown once.");

            // Another question on the screen is answered first.
            yield return Edit();
            yield return Place("lootCategory", CheapLoot, 5, 5);
            Click("save");
            yield return Until(Reported, "the review");
            string review = Text();
            yield return Leave(3 * 24 * 3600 + 4 * 3600);
            Assert.That(Text(), Is.EqualTo(review));
            Click("cancel");
            yield return Until(() => Reported() && Text().StartsWith(Message("ui.native.away.title"), StringComparison.Ordinal), "the report behind it");
            Assert.That(Text(), Does.Contain(Message("ui.native.away.days", 3, 4)));
            Click("confirm");
            Assert.That(Editor.Changes.Count, Is.EqualTo(1), "The draft is as it was.");
            yield return SaveDraft();
            Assert.That(Shown("cancel") || !Reported(), Is.True);

            // After a new start, and with a clock that shows an earlier time.
            long wall = clock.WallAdded;
            yield return Boot(1, wall + 600);
            yield return Until(Reported, "the report after a start");
            Assert.That(Root.NativePicture.Away.Seconds, Is.InRange(570, 640));
            Click("confirm");
            Focus(false);
            yield return Until(() => Live.Status == FineLiveDungeon.State.Paused, "the last save");
            yield return Boot(1, wall - 24 * 3600);
            yield return Until(Reported, "the clock message");
            Assert.That(Text(), Does.Contain(Message("ui.native.away.clock", Root.NativePicture.Away.CountsFrom.ToDateTimeOffset()
                .LocalDateTime.ToString("g", (IFormatProvider)typeof(ProductionDungeonController).GetProperty("Culture", Any).GetValue(controller)))));
            Click("confirm");
            Assert.That(Live.Status, Is.EqualTo(FineLiveDungeon.State.Running), "A wrong clock blocks nothing.");
        }

        // Everything that screens read is a copy. Whatever the older code on the main thread writes into it never reaches the save.
        [UnityTest, Timeout(600000)]
        public IEnumerator ValuesWrittenByTheMainThreadAreNeverSaved()
        {
            yield return Boot(1);
            yield return BuildFirstRoom();
            void Write()
            {
                var save = Root.Save;
                save.lastKnownAppState = "Test"; save.lastSavedUtcUnix = 77; save.totalTicks = 7777; save.mvpSelectedRoomSlotIndex = 7;
                save.lastPausedUtcUnix = 77; save.lastResumedUtcUnix = 77; save.structureRuntime.Heat = 77; save.structureRuntime.ManaReserve = 777;
                save.lastOfflineSummary = new OfflineSummary();
                save.completedResearch = new CompletedResearchState { ProjectIds = new[] { "test.project" } };
            }
            var native = Live.Latest.Runtime;
            Write();
            Root.CaptureOfflineSummaryDiagnostics();
            Assert.That(Root.SaveService.Save(Root.Save, SaveReason.ManualDev), Is.False, "The old way to save is closed.");
            Focus(false);
            yield return Until(() => Live.Status == FineLiveDungeon.State.Paused, "the pause");
            Write();
            yield return Boot(1);
            var opened = Root.Save;
            Assert.That(opened.lastKnownAppState, Is.Not.EqualTo("Test")); Assert.That(opened.lastSavedUtcUnix, Is.Not.EqualTo(77));
            Assert.That(opened.totalTicks, Is.LessThan(7777)); Assert.That(opened.mvpSelectedRoomSlotIndex, Is.Not.EqualTo(7));
            Assert.That(opened.lastPausedUtcUnix, Is.Not.EqualTo(77)); Assert.That(opened.lastResumedUtcUnix, Is.Not.EqualTo(77));
            Assert.That(opened.structureRuntime.Heat, Is.LessThan(77)); Assert.That(opened.structureRuntime.ManaReserve, Is.LessThan(777));
            Assert.That(opened.completedResearch?.ProjectIds ?? Array.Empty<string>(), Does.Not.Contain("test.project"));
        }

        // Every code in the native sources that can reach the player is shown as a sentence, never as "Unavailable".
        [UnityTest, Timeout(600000)]
        public IEnumerator EveryNativeRefusalCodeHasAText()
        {
            yield return Boot(1);
            string folder = Path.Combine(Application.dataPath, "_Project/Scripts/Gameplay/DungeonSpatial");
            var codes = Directory.GetFiles(folder, "*.cs").SelectMany(file => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file),
                    "\"((?:fine|gd66|native\\.play|save\\.timed|save\\.fine|time\\.recovery|research\\.timing|combat\\.c2|mana)[a-z0-9_]*(?:\\.[a-z0-9_]+)+)\"")
                .Cast<System.Text.RegularExpressions.Match>().Select(match => match.Groups[1].Value)).Distinct().OrderBy(code => code, StringComparer.Ordinal).ToArray();
            Assert.That(codes.Length, Is.GreaterThan(100));
            var refusal = typeof(ProductionDungeonController).GetMethod("NativeRefusal", Any);
            var known = typeof(ProductionDungeonController).GetMethod("ConstructionReason", Any);
            string unavailable = Message("ui.dungeon.unavailable");
            foreach (string code in codes)
            {
                string start = Root.NativeMessage(code);
                Assert.That(start, Is.Not.Empty.And.Not.EqualTo(unavailable).And.Not.Contain(code), "At the start: " + code);
                string shown = (string)refusal.Invoke(controller, new object[] { code }) ??
                    Root.Content.GetString((string)known.Invoke(controller, new object[] { code }), null);
                Assert.That(shown, Is.Not.Null.And.Not.Empty.And.Not.EqualTo(unavailable), "While playing: " + code);
            }
            Assert.That(Root.NativeMessage("not.a.known.code"), Is.EqualTo(Message(NativePlay.NotOpenedMessageKey)));
            Assert.That(Root.NativeMessage(FineStoreReason.AccessDenied), Does.Contain("Windows"));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator SaveThatWindowsHoldsHasItsOwnMessage()
        {
            yield return Boot(1);
            yield return BuildFirstRoom();
            Focus(false);
            yield return Until(() => Live.Status == FineLiveDungeon.State.Paused, "the last save");
            UnityEngine.Object.Destroy(Root.gameObject); yield return null;
            byte[] saved = File.ReadAllBytes(SavePath);
            LogAssert.ignoreFailingMessages = true;
            expectSave = false;
            using (new FileStream(SavePath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                yield return Boot(1);
                yield return Until(() => !string.IsNullOrEmpty(Root.BannerMessage), "a message");
                Assert.That(Root.BannerMessage, Does.Contain(Message(FineStoreReason.AccessDenied)));
                Assert.That(Root.Native, Is.Null);
            }
            CollectionAssert.AreEqual(saved, File.ReadAllBytes(SavePath));
            expectSave = true;
            yield return Boot(1);
            Assert.That(Root.Save.validatedCanonicalSpatialState.Floors.Length, Is.EqualTo(1));
        }

        // The speed check plays and reports by itself. Playing on from its closed save always gives the same bytes, and with
        // the report of a Windows build (its path in this variable) also the bytes that the Windows build got.
        [UnityTest, Timeout(600000)]
        public IEnumerator SpeedCheckReportsAndPlayingOnGivesTheSameBytes()
        {
            yield return Boot();
            var settings = NativePreviewSettings.Load(Root.nativePreviewJson).SpeedCheck;
            settings.ReportFileName = Path.GetFileNameWithoutExtension(filename) + ".report.json";
            settings.Seconds = 8; settings.WarmUpSeconds = .1; settings.SecondsBetweenActions = .5; settings.PlayAheadSeconds = 120;
            string file = Path.Combine(Application.persistentDataPath, settings.ReportFileName);
            Root.gameObject.AddComponent<NativePreviewSpeedCheck>().Begin(Root, settings);
            yield return Until(() => File.Exists(file), "the report");
            var report = JsonUtility.FromJson<NativePreviewSpeedCheck.Report>(File.ReadAllText(file));
            Assert.That(report.Result, Is.EqualTo("Done"));
            Assert.That(report.Frames, Is.GreaterThan(0)); Assert.That(report.FramesPerSecond, Is.GreaterThan(0));
            Assert.That(report.ActionWaitMs.Length, Is.GreaterThanOrEqualTo(2), "The first room and the purchases.");
            Assert.That(Root.Native.IsClosed, Is.True);

            byte[] saved = File.ReadAllBytes(SavePath);
            Assert.That(report.PlayAhead.Length, Is.GreaterThan(1));
            CollectionAssert.AreEqual(report.PlayAhead, Root.CloseAndPlayAhead(report.PlayAheadSeconds));
            CollectionAssert.AreNotEqual(report.PlayAhead, Root.CloseAndPlayAhead(report.PlayAheadSeconds + 1));
            CollectionAssert.AreEqual(saved, File.ReadAllBytes(SavePath), "Playing on writes nothing.");

            string built = Environment.GetEnvironmentVariable("DUNGEON_NATIVE_PREVIEW_REPORT");
            if (string.IsNullOrEmpty(built)) yield break;
            string source = Path.Combine(Path.GetDirectoryName(built), NativePreviewSettings.Load(Root.nativePreviewJson).SpeedCheck.SaveFileName);
            string copy = Path.Combine(Application.persistentDataPath, "windows-" + filename);
            File.Copy(source, copy);
            File.Copy(source + ".fine-input.receipt", copy + ".fine-input.receipt");
            Directory.CreateDirectory(copy + FineStorePaths.DirectorySuffix);
            foreach (string record in Directory.GetFiles(source + FineStorePaths.DirectorySuffix))
                File.Copy(record, Path.Combine(copy + FineStorePaths.DirectorySuffix, Path.GetFileName(record)));
            var windows = JsonUtility.FromJson<NativePreviewSpeedCheck.Report>(File.ReadAllText(built));
            Assert.That(windows.PlayAhead.Length, Is.GreaterThan(1));
            CollectionAssert.AreEqual(windows.PlayAhead, Root.CloseAndPlayAhead(windows.PlayAheadSeconds, copy));
            UnityEngine.Debug.Log("Windows build and Editor agree on " + windows.PlayAhead.Length + " fingerprints.");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator FailedStartKeepsTheSaveAndLetsGoOfIt()
        {
            byte[] damaged = System.Text.Encoding.UTF8.GetBytes("{\"schemaVersion\":24");
            using (var stream = new FileStream(SavePath, FileMode.CreateNew, FileAccess.Write)) stream.Write(damaged, 0, damaged.Length);
            expectSave = false;
            LogAssert.ignoreFailingMessages = true;
            yield return Boot();
            yield return Until(() => !string.IsNullOrEmpty(Root.BannerMessage), "a message");
            for (int i = 0; i < 5; i++) yield return null;
            Assert.That(Root.Save, Is.Null);
            Assert.That(Root.Native, Is.Null);
            Assert.That(Root.BannerMessage, Does.Not.Contain("native.").And.Not.Contain("fine."), "The message is written for a player.");
            CollectionAssert.AreEqual(damaged, File.ReadAllBytes(SavePath));
            var files = SpatialMigrationFileSystemSelector.Evaluate(SavePath).FileSystem;
            using (FineStoreSession.Acquire(SavePath, files)) { }
            // Nothing can replace this save, so the player can only try again.
            Assert.That(Shown("nativeTrouble"), Is.True); Assert.That(Shown("safeRoot"), Is.False);
            Assert.That(Ui.Q("troubleCopy"), Is.Null); Assert.That(Ui.Q("troubleStartOver"), Is.Null);
            Assert.That(Ui.Q<Label>("troubleText").text, Does.Contain(Message("ui.native.trouble.no_copy")));
            Click("troubleRetry");
            yield return null;
            Assert.That(Shown("nativeTrouble"), Is.True);
            CollectionAssert.AreEqual(damaged, File.ReadAllBytes(SavePath));
        }

        // The whole way of the player: the save is damaged, the game says so, and the older copy is used when it is chosen.
        [UnityTest, Timeout(600000)]
        public IEnumerator DamagedSaveIsReplacedByItsCopyWhenThePlayerChooses()
        {
            yield return Boot(1);
            yield return BuildFirstRoom();
            Focus(false);
            yield return Until(() => Live.Status == FineLiveDungeon.State.Paused, "the last save");
            UnityEngine.Object.Destroy(Root.gameObject); yield return null;
            byte[] damaged = File.ReadAllBytes(SavePath); damaged[damaged.Length / 2] ^= 1;
            File.WriteAllBytes(SavePath, damaged);
            LogAssert.ignoreFailingMessages = true;
            expectSave = false;
            yield return Boot(1);
            yield return Until(() => Ui.Q("troubleCopy") != null, "the older copy");
            CollectionAssert.AreEqual(damaged, File.ReadAllBytes(SavePath), "Nothing changes before the choice.");
            Assert.That(Ui.Q("troubleStartOver"), Is.Null, "A damaged save is not deleted.");
            string text = Ui.Q<Label>("troubleText").text;
            Assert.That(text, Does.Not.Contain("{").And.Not.Contain("ui.").And.Not.Contain("fine."));
            // Also when no dungeon was ever shown: big enough for a finger.
            yield return null; yield return null;
            Assert.That(Ui.Q("troubleCopy").worldBound.height * controller.GetComponent<UIDocument>().panelSettings.scale, Is.GreaterThanOrEqualTo(47.9f));
            Click("troubleCopy");
            yield return Until(() => Root.Save != null && controller.World != null, "the dungeon from the copy");
            Assert.That(Ui.Q("nativeTrouble"), Is.Null); Assert.That(Shown("safeRoot"), Is.True);
            Assert.That(Root.BannerMessage, Is.Null.Or.Empty);
            Focus(true);
            yield return Until(() => Live.Status == FineLiveDungeon.State.Running, "the dungeon");
            if (Root.Save.validatedCanonicalSpatialState.Floors.Length == 0) yield return BuildFirstRoom();
            string kept = Directory.GetDirectories(Application.persistentDataPath, filename + ".refused-*").Single();
            CollectionAssert.AreEqual(damaged, File.ReadAllBytes(Path.Combine(kept, filename)));
        }

        // The player deletes a dungeon that works, after a question, and plays on in a new one.
        [UnityTest, Timeout(600000)]
        public IEnumerator NewDungeonReplacesTheOldOneAfterAQuestion()
        {
            yield return Boot(1);
            yield return BuildFirstRoom();
            Click("displaySettings");
            Click("startOver");
            Assert.That(Ui.Q<Label>("modalText").text, Is.EqualTo(Message("ui.native.start_over.question")));
            Click("cancel");
            Assert.That(Root.Save.validatedCanonicalSpatialState.Floors.Length, Is.EqualTo(1), "Nothing happened.");
            Click("displaySettings");
            Click("startOver");
            Click("confirm");
            yield return Until(() => Root.Save.validatedCanonicalSpatialState.Floors.Length == 0, "the new dungeon");
            Assert.That(Root.Native.IsNew, Is.True); Assert.That(Root.BannerMessage, Is.Null.Or.Empty);
            yield return Until(() => Ui.Q<Button>("buildFirstRoom").enabledSelf && Shown("buildFirstRoom"), "the first room button");
            yield return BuildFirstRoom();
            yield return Until(() => Live.Status == FineLiveDungeon.State.Running, "the dungeon");
        }

        // The older developer screen in development builds: its information reads the new dungeon, and none of its actions exist there.
        [UnityTest, Timeout(840000)]
        public IEnumerator OlderScreenInformsAboutANewDungeonAndChangesNothing()
        {
            startingMana = 700;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
            yield return Place("lootCategory", CheapLoot, 5, 5);
            yield return Place("trapsCategory", MvpDungeonPlacementIds.SpikeTrapOptionId, 10, 10);
            yield return SaveDraft();
            var overlay = Root.overlay;
            string before = overlay.BuildFullPlayerFacingSmokeText();
            yield return FinishedVisit();

            Click("legacy");
            yield return null; yield return null;
            Assert.That(overlay.enabled, Is.True);
            StringAssert.Contains(Message("ui.mvp_first_contract.title"), overlay.overlayText.text, "The text is on the screen.");
            string text = overlay.BuildFullPlayerFacingSmokeText();
            TestContext.WriteLine("BEFORE\n" + before + "\n\nAFTER\n" + text);
            StringAssert.Contains(Message("ui.mvp_first_contract.title"), text);
            StringAssert.Contains(Message("ui.mvp_spoils_ledger.title"), text);
            StringAssert.Contains(Message("ui.mvp_first_contract.path_built_format", Message("ui.mvp_first_contract.value.complete")), text);
            StringAssert.Contains(Message("ui.mvp_first_contract.run_observed_format", Message("ui.mvp_first_contract.value.complete")), text);
            Assert.That(text, Is.Not.EqualTo(before), "The visit changed it.");
            Assert.That(text, Does.Not.Contain(Message("ui.mvp_first_contract.value.unavailable")));
            var guided = Root.ResolveGuidedMvpActionPath();
            Assert.That(guided, Is.Not.Null);
            overlay.ToggleDevPanel();
            Assert.That(overlay.DevPanelVisible, Is.False, "The buttons of the old system stay away.");
            Click("legacy");
            yield return null;
            Assert.That(overlay.enabled, Is.False);
            Assert.That(Live.Status, Is.EqualTo(FineLiveDungeon.State.Running));
        }

        // The second floor with its real buttons: buy it, choose its first layout, open it, fill it, and move something down to it.
        // One save holds the changes of both floors.
        [UnityTest, Timeout(840000)]
        public IEnumerator SecondFloorIsBuiltLaidOutOpenedAndFilled()
        {
            startingMana = 950;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
            yield return Place("lootCategory", CheapLoot, 5, 5);
            yield return SaveDraft();

            string first = SelectedFloor.FloorInstanceId;
            Click("manageFloors");
            yield return Until(() => Ui.Q<Button>("constructFloor").enabledSelf, "the offer of a floor");
            double mana = Root.Save.structureRuntime.ManaReserve;
            var profile = Root.Native.NextFloor(Root.Save);
            StringAssert.Contains(Mana(profile.ConstructionMana), Ui.Q<Label>("floorConstructionInfo").text);
            StringAssert.Contains(Message("ui.dungeon.floors.permit_met"), Ui.Q<Label>("floorConstructionInfo").text);
            Click("constructFloor");
            yield return Settled("the new floor");
            Assert.That(Shown(), Is.EqualTo(Message("ui.floor.success")));
            Assert.That(Root.Save.validatedCanonicalSpatialState.Floors.Length, Is.EqualTo(2));
            Assert.That(Root.Save.structureRuntime.ManaReserve, Is.LessThan(mana - profile.ConstructionMana + 20));

            string second = Root.Save.validatedCanonicalSpatialState.Floors.Single(floor => floor.FloorInstanceId != first).FloorInstanceId;
            controller.SelectFloor(second);
            if (!Shown("floorManagement")) Click("manageFloors");
            yield return Until(() => Ui.Q("floorLayouts").Query<Button>("buildFloorLayout").ToList().Count == Root.Native.LayoutsFor(second).Length &&
                Ui.Q("floorLayouts").Query<Button>().ToList().All(item => item.enabledSelf), "the layouts to choose from");
            Assert.That(Shown("activateFloor"), Is.False, "An empty floor cannot be opened.");
            string information = Ui.Q<Label>("floorInfo").text;
            StringAssert.DoesNotContain(Message("ui.dungeon.construction.empty_floor"), information, "The first room is not chosen in the editor.");
            Click("manageFloors"); yield return null;
            StringAssert.Contains(Message("ui.dungeon.floors.empty_floor"), Ui.Q<Label>("floorInfo").text);
            Click("manageFloors");
            yield return Until(() => Ui.Q("floorLayouts").Query<Button>("buildFloorLayout").ToList().Count == Root.Native.LayoutsFor(second).Length &&
                Ui.Q("floorLayouts").Query<Button>().ToList().All(item => item.enabledSelf), "the layouts again");
            Click(Ui.Q("floorLayouts").Query<Button>().ToList().First(item => (string)item.userData == "spatial.room.basic"));
            yield return Settled("the layout");
            Assert.That(SelectedFloor.Layout.Rooms.Length, Is.EqualTo(1), Shown());
            yield return Until(() => Shown("activateFloor") && Ui.Q<Button>("activateFloor").enabledSelf, "the offer to open the floor");
            Click("activateFloor");
            yield return Settled("the opened floor");
            Assert.That(SelectedFloor.ActivationState, Is.EqualTo(FloorActivationState.Active), Shown());
            Assert.That(Root.Native.NextFloor(Root.Save), Is.Null, "This preview ends with the second floor.");
            Assert.That(Ui.Q<Label>("floorConstructionInfo").text, Is.EqualTo(Message("ui.dungeon.floors.no_opportunity")));

            // One draft for both floors: the loot goes down to a new Goblin, and the first floor gets new loot and a trap.
            yield return Vacant();
            yield return Edit();
            var loot = Root.NativePicture.Placements.Single(item => item.FloorInstanceId == first && item.Local.Equals(new FineCell(5, 5)));
            controller.SelectFloor(first);
            var room = SelectedFloor.Layout.Rooms.Single();
            controller.TapWorld(new TileCoordinate(room.Anchor.X + 1, room.Anchor.Y + 1));
            Click("lootCategory");
            Choose(Message("ui.dungeon.fine.move_item", Name(CheapLoot)));
            controller.SelectFloor(second);
            Assert.That(Shown(), Is.EqualTo(Message("ui.dungeon.fine.move_floor")));
            TapPlace(3, 3);
            yield return AddProposal("the move to the second floor");
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 15, 15);
            controller.SelectFloor(first);
            yield return Place("lootCategory", CheapLoot, 10, 10);
            yield return Place("trapsCategory", "placement.option.trap.chilling_sigil", 3, 3);
            Assert.That(Editor.Changes.Count, Is.EqualTo(4));
            yield return SaveDraft();
            var moved = Root.NativePicture.Placements.Single(item => item.AssignmentId == loot.AssignmentId);
            Assert.That((moved.FloorInstanceId, moved.Local), Is.EqualTo((second, new FineCell(3, 3))), "The same node lies there now.");
            Assert.That(Root.NativePicture.Placements.Count(item => item.FloorInstanceId == second), Is.EqualTo(2));
            Assert.That(Root.NativePicture.Placements.Count(item => item.FloorInstanceId == first), Is.EqualTo(3));

            // Everything is still there after a new start, and visitors come.
            string layout = Root.NativePicture.Layout, seen = Root.Save.runHistory.LatestOutcome?.RunId;
            yield return Boot();
            Assert.That(Root.NativePicture.Layout, Is.EqualTo(layout));
            Assert.That(Root.Save.validatedCanonicalSpatialState.Floors.All(floor => floor.ActivationState == FloorActivationState.Active), Is.True);
            yield return FinishedVisit(seen);
        }

        // A monster with levels: bought at level 2, raised in the editor and outside of it, and given up for mana.
        private TransactionalDungeonDraft Building => (TransactionalDungeonDraft)Field("draft");
        private SavedSpatialFloor Drafted => Building.ReadModel.Floors.Single(floor => floor.FloorInstanceId == (string)Field("selectedFloor"));
        private string Dock => Ui.Q<Label>("routeState")?.text + " / " + Shown() + " / " + Field("feedback");
        private void TapMap(float x, float y) => typeof(ProductionDungeonController).GetMethod("TapWorld", Any, null, new[] { typeof(Vector2) }, null)
            .Invoke(controller, new object[] { new Vector2(x, y) });
        private IEnumerator Answered(string what)
        {
            yield return Until(() => Editor != null && !Editor.Calculating && (!controller.IsEditing || Building.Durability == DraftDurability.Acknowledged), what);
            yield return null;
            TestContext.WriteLine($"{what}: {Editor.Changes.Count} changes, obstacle {Editor.Obstacle}, {Dock}");
        }
        private void TapRoom(string room)
        {
            Assert.That(controller.World.TryRoomBounds(room, out var bounds), Is.True, room);
            TapMap(bounds.center.x, bounds.center.y);
        }
        private void TapFixed(FixedSpatialStructureKind kind)
        {
            string id = Drafted.FixedStructures.Single(item => item.Kind == kind).FixedStructureInstanceId;
            Assert.That(controller.World.TryRouteLocationBounds(id, out var bounds), Is.True, id);
            TapMap(bounds.center.x, bounds.center.y);
        }

        // Building with the screens of the current game in the native dungeon: place, connect, take back, put things into the new
        // room in the same draft, leave and come back, save, move a room with its contents, and remove a room.
        [UnityTest, Timeout(840000)]
        public IEnumerator RoomsAreBuiltMovedAndRemovedOnTheScreens()
        {
            const string Rectangle = "spatial.room.rectangle";
            yield return Boot();
            yield return BuildFirstRoom();
            yield return Edit();
            Assert.That(Shown("roomsCategory") && Shown("renovateRoutes"), Is.True, "Building is offered.");
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 7, 8);
            string first = SelectedFloor.Layout.Rooms.Single().RoomInstanceId;

            Click("roomsCategory");
            Assert.That(controller.IsEditing, Is.True, Dock);
            Assert.That(Drafted.Layout.Rooms.Length, Is.EqualTo(1));
            Click(Ui.Q("roomChoices").Query<Button>().ToList().Single(item => Equals(item.userData, Rectangle)));
            Click(Ui.Q("constructionOptions").Q<Button>("ui.dungeon.automatic.free"));
            controller.TapWorld(new TileCoordinate(0, 4));
            yield return Answered("placed");
            Assert.That(Drafted.Layout.Rooms.Length, Is.EqualTo(2), Dock);
            Assert.That(Editor.Obstacle, Is.EqualTo(StructuralEditService.RequiredRouteReason));
            Assert.That(Ui.Q<Button>("save").enabledSelf, Is.False, "A room without a hallway cannot be saved.");

            // Take it back, and place it again.
            Click("undoBuilding");
            yield return Answered("taken back");
            Assert.That(Drafted.Layout.Rooms.Length, Is.EqualTo(1));
            Assert.That(Editor.Changes.Count, Is.EqualTo(1), "The monster is still in the draft.");
            Assert.That(Ui.Q<Button>("save").enabledSelf, Is.True);
            Click("roomsCategory");
            Click(Ui.Q("roomChoices").Query<Button>().ToList().Single(item => Equals(item.userData, Rectangle)));
            Click(Ui.Q("constructionOptions").Q<Button>("ui.dungeon.automatic.free"));
            controller.TapWorld(new TileCoordinate(0, 4));
            yield return Answered("placed again");
            string added = Drafted.Layout.Rooms.Single(item => item.RoomInstanceId != first).RoomInstanceId;

            // The exit makes room, and then the player taps the rooms in the order of the visit. The game draws the hallways.
            TapFixed(FixedSpatialStructureKind.CompletionTerminal);
            Click("moveStructure");
            controller.TapWorld(new TileCoordinate(0, 10));
            yield return Answered("exit moved");
            TapRoom(first); TapRoom(added);
            yield return Answered("first hallway");
            TapFixed(FixedSpatialStructureKind.CompletionTerminal);
            yield return Answered("second hallway");
            Assert.That(Building.IsStructurallyValid, Is.True, Dock);
            Assert.That(Editor.Obstacle, Is.Null, Dock);
            Assert.That(Ui.Q<Button>("save").enabledSelf, Is.True);

            // Loot into the new room, still in the same draft.
            Click("cancelRoute");
            TapRoom(added);
            Click("lootCategory");
            Assert.That(controller.IsEditing, Is.False, Dock);
            Assert.That(Field("fineRoom"), Is.EqualTo(added));
            string buy = string.Format(Root.Content.GetString("ui.dungeon.fine.buy_item", "missing"), Name(MvpDungeonPlacementIds.HiddenCacheOptionId), "").TrimEnd();
            Click(Choices.OfType<Button>().First(item => item.text.StartsWith(Name(MvpDungeonPlacementIds.HiddenCacheOptionId), StringComparison.Ordinal) || item.text.StartsWith(buy, StringComparison.Ordinal)));
            var room = RoomInDraft(added);
            TapMap(room.Anchor.X + .1f, room.Anchor.Y + 4.1f);
            yield return AddProposal("the loot");
            int drafted = Editor.Changes.Count;

            // The draft is on disk: leave the game and come back.
            yield return Boot();
            yield return Edit();
            yield return Answered("opened again");
            Assert.That(Editor.Changes.Count, Is.EqualTo(drafted));
            Assert.That(controller.IsEditing, Is.False, "A finished draft opens with its contents.");
            double before = Root.Save.structureRuntime.ManaReserve;
            yield return SaveDraft();
            Assert.That(SelectedFloor.Layout.Rooms.Length, Is.EqualTo(2));
            Assert.That(Root.Save.structureRuntime.ManaReserve, Is.LessThan(before - 100));
            yield return FinishedVisit();

            // Several steps, an unfinished draft that waits for the player on disk, and then every step taken back.
            yield return Edit();
            Click("renovateRoutes");
            var seen = new List<(int Steps, string Layout)>();
            string Layout() => JsonUtility.ToJson(Drafted.Layout) + JsonUtility.ToJson(Drafted.RoomContents) + string.Join(" ", Drafted.FixedStructures.Select(JsonUtility.ToJson));
            seen.Add((Editor.Changes.Count, Layout()));
            TapFixed(FixedSpatialStructureKind.CompletionTerminal); Click("moveStructure"); controller.TapWorld(new TileCoordinate(6, 10));
            yield return Answered("exit moved again");
            seen.Add((Editor.Changes.Count, Layout()));
            TapRoom(added); Click("moveStructure"); controller.TapWorld(new TileCoordinate(0, 6));
            yield return Answered("room moved");
            seen.Add((Editor.Changes.Count, Layout()));
            TapRoom(first); TapRoom(added);
            yield return Answered("connected");
            Assert.That(Editor.IsComplete, Is.False);
            string unfinished = Layout();
            double wallet = Root.Save.structureRuntime.ManaReserve;
            yield return Boot();
            yield return Edit();
            yield return Answered("the unfinished draft");
            Assert.That(controller.IsEditing, Is.True, "The rooms are not finished, so the player goes on there.");
            Assert.That(Layout(), Is.EqualTo(unfinished));
            Assert.That(Ui.Q<Button>("save").enabledSelf, Is.False);
            while (Editor.Changes.Count > 0)
            {
                Click("undoBuilding");
                yield return Answered("taken back");
                foreach (var state in seen.Where(state => state.Steps == Editor.Changes.Count)) Assert.That(Layout(), Is.EqualTo(state.Layout), "after " + state.Steps);
            }
            Assert.That(Layout(), Is.EqualTo(seen[0].Layout));
            Assert.That(Root.Save.structureRuntime.ManaReserve, Is.GreaterThan(wallet - 30), "Drafting costs nothing. Healing may.");
            Click("discard");
            if (Ui.Q("modal").style.display == DisplayStyle.Flex) Click("confirm");
            Assert.That(Editor, Is.Null);

            // Move the new room. Its hallways are gone and are drawn again. The loot goes with it.
            yield return Edit();
            Click("renovateRoutes");
            TapRoom(added);
            Click("moveStructure");
            controller.TapWorld(new TileCoordinate(0, 5));
            yield return Answered("moved");
            Assert.That(RoomInDraft(added).Anchor, Is.EqualTo(new TileCoordinate(0, 5)), Dock);
            TapRoom(first); TapRoom(added);
            yield return Answered("first hallway");
            TapFixed(FixedSpatialStructureKind.CompletionTerminal);
            yield return Answered("second hallway");
            Assert.That(Editor.Obstacle, Is.Null, Dock);
            yield return SaveDraft();
            Assert.That(SelectedFloor.Layout.Rooms.Single(item => item.RoomInstanceId == added).Anchor, Is.EqualTo(new TileCoordinate(0, 5)));
            Assert.That(SelectedFloor.RoomContents.Assignments.Count(item => item.RoomInstanceId == added), Is.EqualTo(1));

            // Remove it. The loot goes to storage, and the player hears it first.
            yield return Edit();
            Click("roomsCategory");
            TapRoom(added);
            Click("removeRoom");
            StringAssert.Contains(Message("ui.dungeon.route.remove_room_contents", 1), Ui.Q<Label>("modalText").text);
            Click("confirm");
            yield return Answered("removed");
            Assert.That(Drafted.Layout.Rooms.Length, Is.EqualTo(1), Dock);
            TapFixed(FixedSpatialStructureKind.CompletionTerminal);
            yield return Answered("connected again");
            Assert.That(Editor.Obstacle, Is.Null, Dock);
            yield return SaveDraft();
            Assert.That(SelectedFloor.Layout.Rooms.Single().RoomInstanceId, Is.EqualTo(first));
            Assert.That(Root.Save.validatedCanonicalSpatialState.LifecycleAndOwnership.ReturnedContents.Length, Is.EqualTo(1));
            Assert.That(Placed(MvpDungeonPlacementIds.GoblinOptionId), Is.EqualTo(1));
        }
        // A side branch drawn tile by tile, a hallway that cannot be built, loot at its end in the same draft, and the branch again
        // after leaving the game. Then the branch goes, and the loot waits in storage.
        [UnityTest, Timeout(840000)]
        public IEnumerator SideBranchIsDrawnFilledAndTakenAway()
        {
            startingMana = 1000;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
            yield return SaveDraft();
            yield return Edit();
            Click("renovateRoutes");
            Click("startOptionalBranch");
            string room = Drafted.Layout.Rooms.Single().RoomInstanceId;
            TapRoom(room);
            string node = Drafted.Layout.Nodes.Single(item => item.RoomInstanceId == room).NodeId;
            var east = AuthoredRouteGeometry.Openings(Drafted, node, Root.ProductionSpatialContent.Catalog).Single(item => item.Id == "east");
            var handle = (Vector2)typeof(ProductionDungeonController).GetMethod("RenovationOpeningHandle", Any | BindingFlags.Static).Invoke(controller, new object[] { east });
            TapMap(handle.x, handle.y);
            Assert.That(Field("branchPointId"), Is.EqualTo("east"), Dock);
            // Against the wall next to the opening: refused, with a reason.
            controller.TapWorld(new TileCoordinate(east.World.X + 1, east.World.Y + 1));
            Assert.That(Building.CommandCount, Is.Zero);
            Assert.That(Dock, Does.Not.Contain("missing").And.Not.StartWith(" /"));
            for (int length = 1; length <= 3; length++)
            {
                controller.TapWorld(new TileCoordinate(east.World.X + length, east.World.Y));
                yield return Answered("branch " + length);
                Assert.That(Drafted.Layout.Edges.Single(edge => edge.Classification == RouteClassification.Optional).CorridorTiles.Length, Is.EqualTo(length), Dock);
            }
            Assert.That(Editor.Obstacle, Is.Null, Dock);
            string branch = Drafted.Layout.Edges.Single(edge => edge.Classification == RouteClassification.Optional).EdgeId;

            // Loot at the end of it, in the same draft.
            Click("cancelRoute");
            Click("lootCategory");
            Assert.That(controller.IsEditing, Is.False, Dock);
            controller.TapWorld(new TileCoordinate(east.World.X + 3, east.World.Y));
            Assert.That(Field("fineEdge"), Is.EqualTo(branch), Dock);
            Click("lootCategory");
            Click(Ui.Q("contentChoices").Query<Button>().ToList().First(item => item.text.StartsWith(Name(CheapLoot), StringComparison.Ordinal)));
            TapMap(east.World.X + 3 + .3f, east.World.Y + .3f);
            yield return AddProposal("loot in the branch");
            // A trap fills the hallway. The screen says so, and which research gives another place.
            string Numbers() => Ui.Q<Label>("contentCapacity").text;
            Assert.That(Numbers(), Does.Contain(Message("ui.dungeon.corridor.trap_capacity", 0, 1)).And.Not.Contain(Message("ui.dungeon.corridor.trap_claim_capacity", "|").Split('|')[0]));
            Click("trapsCategory");
            Choose(Name("placement.option.trap.spike"));
            TapMap(east.World.X + 2 + .3f, east.World.Y + .3f);
            yield return AddProposal("trap in the branch");
            string full = Message("ui.dungeon.corridor.trap_capacity", 1, 1) + "\n" +
                Message("ui.dungeon.corridor.trap_claim_capacity", Message("ui.research.corridor_trap_capacity_i.name"));
            TestContext.WriteLine("Said: " + Numbers());
            Assert.That(Numbers(), Does.Contain(full));
            Click("cancelContent");
            yield return Until(() => !Editor.Calculating, "the draft without the trap");
            Assert.That(Numbers(), Does.Contain(Message("ui.dungeon.corridor.trap_capacity", 0, 1)));
            yield return SaveDraft();
            var saved = SelectedFloor.Layout.Edges.Single(edge => edge.EdgeId == branch);
            Assert.That(saved.CorridorTiles.Length, Is.EqualTo(3));
            Assert.That(Root.NativePicture.Placements.Count(item => item.EdgeId == branch && !item.InCustody), Is.EqualTo(1));

            yield return Boot();
            Assert.That(SelectedFloor.Layout.Edges.Single(edge => edge.EdgeId == branch).CorridorTiles, Is.EqualTo(saved.CorridorTiles));
            // It goes. What lies in it has to be stored first, and the screen says so.
            yield return Edit();
            Click("renovateRoutes");
            TapMap(east.World.X + 2.5f, east.World.Y + .5f);
            Click("retireRoute"); Click("confirm");
            yield return Answered("branch taken away");
            Assert.That(Editor.Obstacle, Is.Not.Null, "The loot has no place yet.");
            StringAssert.Contains(Name(CheapLoot), Ui.Query<Label>().ToList().Aggregate(string.Empty, (all, label) => all + " " + label.text));
            Click("returnCorridorContent");
            yield return Answered("loot to storage");
            Assert.That(Editor.Obstacle, Is.Null, Dock);
            yield return SaveDraft();
            Assert.That(SelectedFloor.Layout.Edges.All(edge => edge.Classification == RouteClassification.Required), Is.True);
            Assert.That(Root.NativePicture.Placements.Count(item => item.InCustody), Is.EqualTo(1));
        }

        // The second floor is planned by the player, with two rooms at once. It is opened, closed and opened again. And while a
        // party is inside, the view shows the floor as the party has it.
        [UnityTest, Timeout(840000)]
        public IEnumerator SecondFloorIsPlannedClosedAndOpenedAgain()
        {
            startingMana = 1000;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
            yield return Place("lootCategory", CheapLoot, 5, 5);
            yield return SaveDraft();
            string first = SelectedFloor.FloorInstanceId;
            Click("manageFloors");
            yield return Until(() => Ui.Q<Button>("constructFloor").enabledSelf, "the offer of a floor");
            Assert.That(Shown("deactivateFloor"), Is.False, "The first floor stays open.");
            Click("constructFloor");
            yield return Settled("the new floor");
            string second = Root.Save.validatedCanonicalSpatialState.Floors.Single(floor => floor.FloorInstanceId != first).FloorInstanceId;
            controller.SelectFloor(second);
            if (!Shown("floorManagement")) Click("manageFloors");
            yield return Until(() => Ui.Q<Button>("planFloor")?.enabledSelf == true, "the offer to plan it");
            double mana = Root.Save.structureRuntime.ManaReserve;
            Click("planFloor");
            Assert.That(controller.IsEditing, Is.True, Dock);
            Assert.That((string)Field("selectedFloor"), Is.EqualTo(second));

            // Two rooms next to each other, and then a tap on everything in the order of the visit.
            var rooms = new List<string>();
            var entrance = Drafted.FixedStructures.Single(item => item.Kind == FixedSpatialStructureKind.Entrance).Anchor;
            var exit = Drafted.FixedStructures.Single(item => item.Kind == FixedSpatialStructureKind.CompletionTerminal).Anchor;
            TestContext.WriteLine($"entrance {entrance.X},{entrance.Y} exit {exit.X},{exit.Y}");
            foreach (var place in new[] { new TileCoordinate(0, 3), new TileCoordinate(5, 3) })
            {
                if (rooms.Count == 0)
                {
                    Click("renovateRoutes");
                    TapFixed(FixedSpatialStructureKind.Entrance); Click("moveStructure"); controller.TapWorld(new TileCoordinate(0, 0));
                    yield return Answered("entrance moved");
                    TapFixed(FixedSpatialStructureKind.CompletionTerminal); Click("moveStructure"); controller.TapWorld(new TileCoordinate(5, 9));
                    yield return Answered("exit moved");
                }
                // The panel for hallways is open after every step. It closes, and the choice of rooms is there again.
                Click("cancelRoute");
                Click("roomsCategory");
                Click(Ui.Q("roomChoices").Query<Button>().ToList().Single(item => Equals(item.userData, "spatial.room.basic")));
                Click(Ui.Q("constructionOptions").Q<Button>("ui.dungeon.automatic.free"));
                controller.TapWorld(place);
                yield return Answered("room " + rooms.Count);
                Assert.That(Drafted.Layout.Rooms.Length, Is.EqualTo(rooms.Count + 1), Dock);
                rooms.Add(Drafted.Layout.Rooms.Select(item => item.RoomInstanceId).Except(rooms).Single());
            }
            TapFixed(FixedSpatialStructureKind.Entrance); TapRoom(rooms[0]);
            yield return Answered("hallway 1");
            TapRoom(rooms[1]);
            yield return Answered("hallway 2");
            TapFixed(FixedSpatialStructureKind.CompletionTerminal);
            yield return Answered("hallway 3");
            Assert.That(Editor.Obstacle, Is.Null, Dock);
            yield return SaveDraft();
            Assert.That(SelectedFloor.FloorInstanceId, Is.EqualTo(second));
            Assert.That(SelectedFloor.Layout.Rooms.Length, Is.EqualTo(2));
            Assert.That(Root.Save.structureRuntime.ManaReserve, Is.LessThan(mana - 180));

            if (!Shown("floorManagement")) Click("manageFloors");
            yield return Until(() => Shown("activateFloor") && Ui.Q<Button>("activateFloor").enabledSelf, "the offer to open the floor");
            Click("activateFloor");
            yield return Settled("the opened floor");
            Assert.That(SelectedFloor.ActivationState, Is.EqualTo(FloorActivationState.Active), Shown());
            yield return Until(() => Shown("deactivateFloor") && Ui.Q<Button>("deactivateFloor").enabledSelf, "the offer to close the floor");
            Assert.That(Shown("activateFloor"), Is.False);
            Click("deactivateFloor");
            yield return Settled("the closed floor");
            Assert.That(SelectedFloor.ActivationState, Is.EqualTo(FloorActivationState.Inactive), Shown());
            Assert.That(Shown(), Is.EqualTo(Message("ui.floor.lifecycle_success")));
            yield return Until(() => Shown("activateFloor") && Ui.Q<Button>("activateFloor").enabledSelf, "the offer to open it again");
            Click("activateFloor");
            yield return Settled("the floor that is open again");
            Assert.That(SelectedFloor.ActivationState, Is.EqualTo(FloorActivationState.Active), Shown());

            // A party is on the first floor. The player moves the exit there: the view still shows the floor of the party.
            Click("manageFloors");
            controller.SelectFloor(first);
            var old = SelectedFloor.FixedStructures.Single(item => item.Kind == FixedSpatialStructureKind.CompletionTerminal);
            yield return Until(() => Root.NativePicture.OccupiedFloors?.ContainsKey(first) == true, "a party", 240);
            yield return Edit();
            Click("renovateRoutes");
            TapFixed(FixedSpatialStructureKind.CompletionTerminal); Click("moveStructure"); controller.TapWorld(new TileCoordinate(0, 10));
            yield return Answered("exit moved");
            TapRoom(Drafted.Layout.Rooms.Single().RoomInstanceId); TapFixed(FixedSpatialStructureKind.CompletionTerminal);
            yield return Answered("connected");
            Assert.That(Editor.Obstacle, Is.Null, Dock);
            yield return SaveDraft();
            yield return null; yield return null;
            Assert.That(Root.NativePicture.OccupiedFloors.TryGetValue(first, out var party) && party.ChangedSince, Is.True, "The party is still there.");
            Assert.That(SelectedFloor.FixedStructures.Single(item => item.FixedStructureInstanceId == old.FixedStructureInstanceId).Anchor, Is.EqualTo(new TileCoordinate(0, 10)));
            Rect Exit() { Assert.That(controller.World.TryRouteLocationBounds(old.FixedStructureInstanceId, out var bounds), Is.True); return new Rect(bounds.min, bounds.size); }
            Assert.That(Exit().center.x, Is.EqualTo(old.Anchor.X + 1f).Within(.01f), "The floor of the party.");
            StringAssert.Contains(Message("ui.living.fine.changed_since"), ((Label)Field("foregroundActivityLabel")).text);
            controller.TapWorld(old.Anchor);
            Assert.That(Shown(), Is.EqualTo(Message("ui.living.fine.changed_since")));
            // The editor shows the new floor.
            yield return Edit(); yield return null;
            Assert.That(Exit().center.x, Is.EqualTo(1f).Within(.01f));
            Click("discard"); yield return null; yield return null;
            string seen = Root.Save.runHistory.LatestOutcome?.RunId;
            yield return Until(() => Root.NativePicture.OccupiedFloors?.ContainsKey(first) != true && Exit().center.x < 1.5f, "the new floor", 240);
            yield return FinishedVisit(seen);
            // Why the party left stands in the result.
            controller.SelectFloor(first); yield return null; yield return null;
            var latest = Root.Save.runHistory.LatestOutcome;
            string result = ((Label)Field("foregroundActivityLabel")).text;
            TestContext.WriteLine(result);
            if (latest.FloorTransitions?.LastOrDefault() is { Descend: false } left) StringAssert.Contains(Message(left.Reason), result);
            else Assert.That(latest.SurvivalSummary.SurvivorCount == 0 || latest.ReasonKey.Contains("ineffective") || latest.ReasonKey.Contains("retreat"), Is.True, latest.ReasonKey);
        }
        private RoomSpatialInstance RoomInDraft(string room) => (controller.IsEditing ? Drafted : Editor.Spatial.Floors.Single(
            floor => floor.FloorInstanceId == (string)Field("selectedFloor"))).Layout.Rooms.Single(item => item.RoomInstanceId == room);

        [UnityTest, Timeout(840000)]
        public IEnumerator MonsterIsBoughtWithLevelsUpgradedAndRetired()
        {
            startingMana = 700;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            int Level(string id) => Root.Save.monsterContinuity.Records.Single(item => item.AssignmentId == id).Level;
            void Select()
            {
                var room = SelectedFloor.Layout.Rooms.Single();
                controller.TapWorld(new TileCoordinate(room.Anchor.X + 1, room.Anchor.Y + 1));
                Click("monstersCategory");
            }
            Select();
            Click("raiseMonsterLevel");
            Assert.That(Editor.TryPrice(MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId, 1, out double one), Is.True);
            Assert.That(Editor.TryPrice(MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId, 2, out double two), Is.True);
            Assert.That(two, Is.GreaterThan(one), "The levels are paid with the monster.");
            Click(Choices.OfType<Button>().First(item => item.text == Message("ui.dungeon.fine.buy_item", Name(MvpDungeonPlacementIds.GoblinOptionId), Mana(two))));
            TapPlace(0, 0);
            yield return AddProposal("a Goblin of level 2");
            double mana = Root.Save.structureRuntime.ManaReserve;
            yield return SaveDraft();
            string goblin = Root.NativePicture.Placements.Single().AssignmentId;
            Assert.That(Level(goblin), Is.EqualTo(2));
            Assert.That(Root.Save.structureRuntime.ManaReserve, Is.EqualTo(mana - two).Within(5));

            // In the editor.
            yield return Vacant();
            yield return Edit();
            Select();
            string named = Message("ui.dungeon.fine.with_level", Name(MvpDungeonPlacementIds.GoblinOptionId), 2);
            Click(Choices.OfType<Button>().Single(item => item.text.StartsWith(Message("ui.dungeon.fine.upgrade_item", named, 3, "|").Split('|')[0], StringComparison.Ordinal)));
            yield return AddProposal("level 3");
            yield return SaveDraft();
            Assert.That(Level(goblin), Is.EqualTo(3));

            // Outside of it, from the panel of the monster.
            yield return Vacant();
            TapPlace(0, 0);
            yield return null;
            Click("advanceMonster");
            Assert.That(Ui.Q("modal").style.display == DisplayStyle.Flex, Is.True, Shown());
            Click("confirm");
            yield return Settled("level 4");
            Assert.That(Shown(), Is.EqualTo(Message("ui.dungeon.monster.advance_purchased")));
            Assert.That(Level(goblin), Is.EqualTo(4));

            // The mana that comes back is shown before the monster is given up.
            yield return Vacant();
            yield return Edit();
            Select();
            named = Message("ui.dungeon.fine.with_level", Name(MvpDungeonPlacementIds.GoblinOptionId), 4);
            Choose(Message("ui.dungeon.fine.retire_item", named));
            yield return Until(() => !Editor.Calculating, "the refund");
            yield return null;
            double refund = Editor.ProposalRefund;
            Assert.That(refund, Is.GreaterThan(0));
            Assert.That(Shown(), Is.EqualTo(Message("ui.dungeon.fine.retire_review", Mana(refund))));
            yield return AddProposal("the retirement");
            mana = Root.Save.structureRuntime.ManaReserve;
            yield return SaveDraft();
            Assert.That(Root.NativePicture.Placements, Is.Empty);
            Assert.That(Root.Save.monsterContinuity.Records, Is.Empty);
            Assert.That(Root.Save.structureRuntime.ManaReserve, Is.EqualTo(mana + refund).Within(5));
        }

        // Research with its real screen: blocked before the first visit, started, continued after leaving, and claimed.
        [UnityTest, Timeout(840000)]
        public IEnumerator ResearchIsStartedContinuedAndClaimed()
        {
            string Status() => Ui.Q<Label>("researchStatus").text;
            string Answer() => Ui.Q<Label>("researchFeedback").text;
            startingMana = 700;
            yield return Boot();
            yield return BuildFirstRoom();
            Click("openResearch");
            Assert.That(controller.IsResearch, Is.True);
            Assert.That(Shown("researchStart"), Is.False, "Research needs a finished visit.");
            Assert.That(Ui.Q<Label>("researchPrerequisite").text, Is.EqualTo(Message("ui.player_research.blocked.prerequisite")));
            Click("researchDungeon");
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0);
            yield return Place("lootCategory", CheapLoot, 5, 5);
            yield return SaveDraft();
            yield return FinishedVisit();

            Click("openResearch");
            yield return Until(() => Shown("researchStart"), "the offer to start");
            double mana = Root.Save.structureRuntime.ManaReserve;
            Click("researchStart");
            Assert.That(Answer(), Is.EqualTo(Message("ui.living.save_pending")));
            yield return Until(() => Field("waitingForResearch") == null, "the start");
            string project = Root.Save.researchProgress.ProjectId;
            Assert.That(project, Is.Not.Null.And.Not.Empty, Answer());
            Assert.That(Root.Save.structureRuntime.ManaReserve, Is.LessThan(mana));
            Assert.That(Shown("researchStart"), Is.False);
            // It goes on while the dungeon plays, and the countdown moves with it.
            string shown = Status(); double units = Root.Save.researchProgress.ProgressUnits;
            yield return Until(() => Status() != shown && Root.Save.researchProgress.ProgressUnits > units, "progress");

            // It survives a new start and goes on while the player is away.
            units = Root.Save.researchProgress.ProgressUnits;
            yield return Boot(4, clock.WallAdded + 24 * 3600);
            Assert.That(Root.Save.researchProgress.ProjectId, Is.EqualTo(project));
            Assert.That(Root.Save.researchProgress.ProgressUnits, Is.GreaterThanOrEqualTo(units));
            yield return Until(() => Ui.Q("modal").style.display == DisplayStyle.Flex, "the report");
            Click("confirm");
            Click("openResearch");
            yield return Until(() => Shown("researchClaim"), "the finished research", 240);
            Click("researchClaim");
            yield return Until(() => Field("waitingForResearch") == null, "the claim");
            Assert.That(Root.Save.completedResearch.ProjectIds, Does.Contain(project), Answer());
            Assert.That(Shown("researchClaim"), Is.False);
            Assert.That(Root.ResolveMvpPlayerLoopSummary(), Is.Not.Null);
            Assert.That(Status(), Does.Not.Contain("ui.")); Assert.That(Answer(), Does.Not.Contain("ui.").And.Not.Contain("missing"));
            yield return Boot(1);
            Assert.That(Root.Save.completedResearch.ProjectIds, Does.Contain(project), "It is saved.");
        }

        // What a play test of the Zombie needs: its research, and mana that never runs out.
        [UnityTest, Timeout(600000)]
        public IEnumerator ZombieIsResearchedAndPlacedAndAPreviewRefillsItsMana()
        {
            double Wallet() => Root.Save.structureRuntime.ManaReserve;
            Button Project() => Ui.Q("researchCatalog").Query<Button>().ToList().Concat(Ui.Q("blueprintResearchCatalog").Query<Button>().ToList())
                .Single(item => item.text.StartsWith(Name(MvpDungeonPlacementIds.ZombieOptionId) + " \u00B7", StringComparison.Ordinal));
            startingMana = 100; monstersFirstNeedResearch = true;
            yield return Boot();
            Assert.That(Ui.Q<Button>("refillPreviewMana").text, Is.EqualTo(Message("ui.native.preview.refill_mana")), "It says what it does.");
            Click("refillPreviewMana");
            Assert.That(Field("nativeAction"), Is.Null, "There is no dungeon to refill yet.");
            yield return BuildFirstRoom();
            Click("openResearch");
            Click(Project());
            Assert.That(Ui.Q<Label>("researchPrerequisite").text, Is.EqualTo(Message("ui.research.family_met", Root.Content.GetString("monster.family.undead.name", "missing")) +
                "\n" + Message("ui.research.no_prerequisite")));
            yield return Until(() => Shown("researchStart"), "the offer to start");
            Click("researchStart");
            yield return Until(() => Field("waitingForResearch") == null, "the start");
            Assert.That(Wallet(), Is.LessThan(60));
            Click("researchDungeon");

            yield return Edit();
            yield return Place("lootCategory", CheapLoot, 5, 5);
            Click("refillPreviewMana");
            yield return Settled("the mana");
            Assert.That(Wallet(), Is.EqualTo(1000));
            Assert.That(Editor.Changes.Count, Is.EqualTo(1), "The draft stays.");
            Assert.That(Shown(), Does.Contain(Message("ui.native.preview.mana_refilled")));
            yield return SaveDraft();

            yield return Boot(4, clock.WallAdded + 3600);
            yield return Until(() => Ui.Q("modal").style.display == DisplayStyle.Flex, "the report");
            Click("confirm");
            Click("openResearch");
            Assert.That(Project().enabledSelf, Is.False, "What is researched now is chosen already.");
            yield return Until(() => Shown("researchClaim"), "the finished research", 240);
            Click("researchClaim");
            yield return Until(() => Field("waitingForResearch") == null, "the claim");
            Assert.That(Ui.Q<Label>("researchStatus").text, Does.Contain(Message("ui.research.monster_unlocked", Name(MvpDungeonPlacementIds.ZombieOptionId))));
            Assert.That(Project().text, Does.Not.Contain(Message("ui.research.starter.name")), "Its state does not name another research.");
            Assert.That(Ui.Q<Label>("researchStatus").text + Ui.Q<Label>("researchFeedback").text + Ui.Q<Button>("researchStart").text + Ui.Q<Button>("researchClaim").text,
                Does.Not.Contain("Activity Analysis"));
            Click("researchDungeon");
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.ZombieOptionId, 12, 12);
            yield return SaveDraft();
            Assert.That(Placed(MvpDungeonPlacementIds.ZombieOptionId), Is.EqualTo(1));
            yield return FinishedVisit();
        }

        // The button that finishes research in a preview: both running projects at once, as after time away. They are still claimed by
        // the player, and it stays so when the dungeon closes and opens again. The claimed Core holds more mana at once.
        [UnityTest, Timeout(600000)]
        public IEnumerator APreviewFinishesItsRunningResearchAndTheCoreGrows()
        {
            newDungeon = true;
            Button Project(string key) => Ui.Q("researchCatalog").Query<Button>().ToList().Concat(Ui.Q("blueprintResearchCatalog").Query<Button>().ToList())
                .Single(item => item.text.StartsWith(key + " \u00B7", StringComparison.Ordinal));
            IEnumerator Study(string name)
            {
                if (Project(name).enabledSelf) Click(Project(name)); // The one that is shown already has no working button.
                yield return Until(() => Shown("researchStart"), "the offer to start " + name);
                Click("researchStart");
                yield return Until(() => Field("waitingForResearch") == null, "the start of " + name);
            }
            IEnumerator Claim(string name, string id)
            {
                if (Project(name).enabledSelf) Click(Project(name)); // The one that is shown already has no working button.
                yield return Until(() => Shown("researchClaim"), "the finished " + name);
                Click("researchClaim");
                yield return Until(() => Field("waitingForResearch") == null, "the claim of " + name);
                Assert.That(Root.Save.completedResearch.ProjectIds, Does.Contain(id));
            }
            const string analysis = "research.project.m7_a2_scaffold", core = "research.project.core_2";
            yield return Boot();
            Assert.That(Root.Save.completedResearch?.ProjectIds ?? Array.Empty<string>(), Is.Empty, "As a new dungeon.");
            Click("finishPreviewResearch");
            Assert.That(Field("nativeAction"), Is.Null, "There is no dungeon yet.");
            yield return BuildFirstRoom();
            Assert.That(Root.Save.structureRuntime.ManaReserve, Is.InRange(1, 301), "The real starting mana.");
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 0, 0); // Without a monster nobody comes.
            yield return Place("lootCategory", CheapLoot, 5, 5);
            yield return SaveDraft();
            yield return FinishedVisit();
            Click("finishPreviewResearch");
            yield return Settled("the answer");
            Assert.That(Shown(), Does.Contain(Message("ui.native.preview.no_research")));
            Click("refillPreviewMana");
            yield return Settled("the mana");
            StringAssert.Contains("/ " + Mana(1000), Ui.Q<Label>("totalMana").text);

            Click("openResearch");
            yield return Study(Message("ui.research.starter.name"));
            Assert.That(Root.Save.researchProgress.CompletionPending, Is.False);
            Click("researchDungeon"); // The buttons for tests stand over the map.
            Click("finishPreviewResearch");
            yield return Settled("the research");
            Assert.That(Shown(), Does.Contain(Message("ui.native.preview.research_finished")));
            Assert.That(Root.Save.researchProgress.CompletionPending, Is.True);
            Assert.That(Root.Save.completedResearch?.ProjectIds ?? Array.Empty<string>(), Is.Empty, "Nothing is claimed for the player.");

            yield return Boot(1);
            Assert.That(Root.Save.researchProgress.ProjectId, Is.EqualTo(analysis));
            Assert.That(Root.Save.researchProgress.CompletionPending, Is.True, "It is saved.");
            Click("openResearch");
            yield return Claim(Message("ui.research.starter.name"), analysis);
            Click("researchDungeon"); // The buttons for tests stand over the map.
            Click("refillPreviewMana");
            yield return Settled("the mana again");
            Click("openResearch");
            yield return Study(Message("ui.research.core_2.name"));
            Assert.That(Root.ManaCapacityForPresentation, Is.EqualTo(1000));
            Click("researchDungeon"); // The buttons for tests stand over the map.
            Click("finishPreviewResearch");
            yield return Settled("the Core");
            Assert.That(Root.ManaCapacityForPresentation, Is.EqualTo(1000), "Only the claim counts.");
            Click("openResearch");
            yield return Claim(Message("ui.research.core_2.name"), core);
            Assert.That(Root.ManaCapacityForPresentation, Is.EqualTo(1500));
            Click("researchDungeon"); // The buttons for tests stand over the map.
            Click("refillPreviewMana");
            yield return Settled("the larger store");
            Assert.That(Root.Save.structureRuntime.ManaReserve, Is.EqualTo(1500));
        }

        // A class from the panel of a monster: what it costs and gives is shown before, the monster looks like it at once, and a
        // party that can still meet it keeps the button off, with the reason.
        [UnityTest, Timeout(840000)]
        public IEnumerator MonsterTakesAClassInItsPanelAndLooksLikeIt()
        {
            const string archer = "combat.profile.monster.goblin_archer", rogue = "combat.profile.monster.goblin_rogue", shaman = "combat.profile.monster.goblin_shaman";
            startingMana = 700;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 3, 15);
            yield return Place("lootCategory", MvpDungeonPlacementIds.HiddenCacheOptionId, 15, 3);
            yield return Place("lootCategory", MvpDungeonPlacementIds.BasicLootNodeOptionId, 15, 15);
            yield return Place("trapsCategory", MvpDungeonPlacementIds.SpikeTrapOptionId, 9, 9);
            yield return SaveDraft();
            string goblin = Root.Save.monsterContinuity.Records.Single().AssignmentId;
            MonsterContinuityRecord Goblin() => Root.Save.monsterContinuity.Records.Single(item => item.AssignmentId == goblin);
            Button Class(string profile) => Ui.Q("monsterClasses").Query<Button>().ToList().Single(item => (string)item.userData == profile);
            string Info(string profile) => ((Label)Class(profile).parent[Class(profile).parent.IndexOf(Class(profile)) + 1]).text;
            string Picture() => controller.World.Figures.Single(figure => figure.ClassId == null && figure.Category == MvpDungeonPlacementIds.MonsterCategoryId).Option;
            string Heading() => Ui.Q<Label>("monsterClassHeading").text;
            bool Offered(string profile) => Class(profile).parent.style.display != DisplayStyle.None;

            yield return Vacant();
            TapPlace(3, 15);
            yield return null;
            Assert.That(Heading(), Is.EqualTo(Message("ui.dungeon.monster.no_class")));
            Assert.That(Ui.Q("monsterClasses").Query<Button>().ToList().Count, Is.EqualTo(10));
            Assert.That(Class(archer).text, Is.EqualTo(Message("ui.dungeon.monster.take_class", Name(archer), Mana(12))));
            Assert.That(Info(shaman), Does.StartWith(Message(shaman + ".role")).And.Not.Contain("ui."));
            double before = Root.Save.structureRuntime.ManaReserve;
            Click(Class(archer));
            Assert.That(Ui.Q("modal").style.display == DisplayStyle.Flex, Is.True, Shown());
            string review = Ui.Q<Label>("modalText").text;
            Assert.That(review, Does.Contain(Message("ui.dungeon.monster.class_change", Name(MvpDungeonPlacementIds.GoblinOptionId), Name(archer), Mana(12))).And.Contain(Message(archer + ".role")).And
                .Contain(Message("ui.dungeon.monster.purchase_wallet", "|", 0).Split('|')[0]));
            Assert.That(review, Does.Not.Contain("ui.").And.Not.Contain("missing"));
            Click("confirm");
            yield return Settled("the class");
            Assert.That(Shown(), Is.EqualTo(Message("ui.dungeon.monster.class_changed")));
            Assert.That(Goblin().ActiveProfile, Is.EqualTo(archer));
            Assert.That(Root.Save.structureRuntime.ManaReserve, Is.EqualTo(before - 12).Within(5));
            Assert.That(Picture(), Is.EqualTo(archer), "The map shows the class at once.");
            // It is still selected: the mark lies beneath it, so all four pictures can be compared. Also when the floor is drawn again meanwhile.
            typeof(ProductionDungeonController).GetField("presentedNativeLayout", Any).SetValue(controller, null);
            typeof(ProductionDungeonController).GetMethod("CanonicalPublished", Any).Invoke(controller, new object[] { Root.Save });
            Assert.That(Field("presentedNativeLayout"), Is.Not.Null, "The floor was drawn again.");
            var marks = controller.World.GetComponentsInChildren<Renderer>().Where(item => item.enabled).Select(item => item.name).ToArray();
            Assert.That(marks, Does.Contain("FinePlacementPreview").And.Not.Contain("Selection"));
            EverySymbolAndPictureIsItsOwn();
            EveryPictureFits();
            Assert.That(Ui.Q<Label>("monsterStats").text, Is.Not.Empty.And.Not.Contain("ui."));
            Assert.That(Heading(), Does.StartWith(Message("ui.dungeon.monster.has_class", Name(archer))));
            Assert.That(Offered(archer), Is.False, "It is one already.");

            // Another class, and back for the fee.
            yield return Vacant();
            Click(Class(rogue)); Click("confirm");
            yield return Settled("the second class");
            Assert.That(Goblin().ActiveProfile, Is.EqualTo(rogue));
            Assert.That(Class(archer).text, Is.EqualTo(Message("ui.dungeon.monster.return_class", Name(archer), Mana(3))));

            // While a party can meet it.
            yield return Until(() => Root.NativePicture.StillMet?.Contains(goblin) == true, "a party", 240);
            yield return null; yield return null;
            Assert.That(Class(archer).enabledSelf, Is.False); Assert.That(Ui.Q<Button>("advanceMonster").enabledSelf, Is.False);
            Assert.That(Ui.Q<Label>("monsterAdvanceInfo").text, Does.Contain(Message(MonsterCapturedObligations.Blocked)));
            Assert.That(Picture(), Is.EqualTo(rogue), "During the visit too.");
            yield return Until(() => Root.NativePicture.StillMet?.Contains(goblin) == false, "the end of the danger", 400);
            yield return null; yield return null;
            Assert.That(Ui.Q<Label>("monsterAdvanceInfo").text, Does.Not.Contain(Message(MonsterCapturedObligations.Blocked)));

            // It is what it was after closing the game.
            yield return Boot(1);
            Assert.That(Goblin().ActiveProfile, Is.EqualTo(rogue)); Assert.That(Picture(), Is.EqualTo(rogue));
        }

        // The panel of the floor says what adventurers tell. In a preview a button makes the dungeon known or unknown. An elite has a star.
        [UnityTest, Timeout(840000)]
        public IEnumerator WhatAdventurersSayIsShownAndAnEliteHasAStar()
        {
            startingMana = 400;
            yield return Boot(1);
            Assert.That(Ui.Q("toldDungeon").style.display == DisplayStyle.None, Is.True, "There is nothing to tell yet.");
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 9, 9);
            yield return Place("trapsCategory", MvpDungeonPlacementIds.SpikeTrapOptionId, 3, 3);
            yield return Place("lootCategory", MvpDungeonPlacementIds.HiddenCacheOptionId, 15, 15);
            yield return SaveDraft();
            string Told() => Ui.Q<Label>("toldDungeon").text;
            string few = Message("ui.native.told.nobody") + "\n" + Message("ui.native.told.expected", 1, 3);
            yield return Until(() => Told() == few, "what is told of a new dungeon");
            Assert.That(Ui.Q("toldDungeon").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            yield return Vacant();
            Click("previewReports");
            yield return Settled("the reports");
            Assert.That(Shown(), Does.Contain(Message("ui.native.preview.reports_changed")));
            string known = Message("ui.native.told.title") + " " + Message("ui.native.told.strongest", Name(MvpDungeonPlacementIds.GoblinOptionId), 1, 100) + " ";
            yield return Until(() => Told().StartsWith(known, StringComparison.Ordinal), "what is told of a known dungeon");
            Assert.That(Told(), Does.Contain("Traps: 1.").And.Contain(Message("ui.native.told.expected", 1, 4)).And.Not.Contain("ui.").And.Not.Contain("missing"));

            yield return Until(() => Root.NativePicture.OccupiedFloors?.Count > 0, "a party", 240);
            yield return null; yield return null;
            var view = Root.Native.Live.Latest.OccupiedFloors.Values.Single();
            var figures = (Dictionary<string, FineDetachedForeground.Figure>)view.Figures;
            string first = view.Actors.First(actor => actor.Body.Adventurer).Body.Id;
            controller.World.PresentFineForeground(view);
            void Draw() => typeof(DungeonFloorWorldView).GetMethod("PlaceActorHealth", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(controller.World, null);
            SpriteRenderer[] Stars() => controller.World.GetComponentsInChildren<SpriteRenderer>().Where(item => item.name == "LiveElite").ToArray();
            var was = figures[first];
            figures[first] = new FineDetachedForeground.Figure(was.Kind, was.Level, was.MaximumHealth); Draw();
            int others = Stars().Length;
            figures[first] = new FineDetachedForeground.Figure(was.Kind, was.Level, was.MaximumHealth, elite: true); Draw();
            Assert.That(Stars(), Has.Length.EqualTo(others + 1));
            var policy = (DungeonPresentationPolicy)Field("presentationPolicy");
            Assert.That(Stars().All(star => star.sprite == policy.Visuals.EliteMark && star.color == policy.LiveEliteColor), Is.True);
            figures[first] = was;

            // It is saved. The same button makes the dungeon unknown again.
            yield return Boot(1);
            yield return Until(() => Told().StartsWith(Message("ui.native.told.title"), StringComparison.Ordinal), "the reports of the save");
            yield return Vacant();
            Click("previewReports");
            yield return Settled("no reports");
            yield return Until(() => Told() == few, "an unknown dungeon");
        }

        // The Shaman helps during a visit: its name is shown, and a ring lies around the friend while the help lasts. Afterwards the
        // panel tells what each monster did.
        [UnityTest, Timeout(840000)]
        public IEnumerator ShamanHelpsAndThePanelTellsTheLatestVisit()
        {
            const string shaman = "combat.profile.monster.goblin_shaman", ravager = "combat.profile.monster.zombie_ravager";
            startingMana = 700;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.ZombieOptionId, 9, 9);
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 12, 12);
            yield return Place("lootCategory", MvpDungeonPlacementIds.HiddenCacheOptionId, 15, 15);
            yield return SaveDraft();
            string Latest() => Ui.Q<Label>("monsterLatestVisit").text;
            foreach (var (x, y, profile) in new[] { (9, 9, ravager), (12, 12, shaman) })
            {
                yield return Vacant();
                TapPlace(x, y);
                yield return null;
                Assert.That(Latest(), Is.EqualTo(Message("ui.dungeon.monster.visit_none")));
                Click(Ui.Q("monsterClasses").Query<Button>().ToList().Single(item => (string)item.userData == profile)); Click("confirm");
                yield return Settled("the class " + profile);
            }
            bool Seen(string name) => controller.World.GetComponentsInChildren<Transform>().Any(item => item.name == name);
            yield return Until(() => Seen("LiveAbility"), "the help", 400);
            Assert.That(controller.World.GetComponentsInChildren<TextMesh>().First(item => item.name == "LiveAbility").text, Is.EqualTo(Message("ability.shaman_support.name")));
            yield return Until(() => Seen("LiveHelped"), "the ring", 60);
            yield return Until(() => Root.NativePicture.StillMet?.Count == 0, "the end of the danger", 400);
            yield return null; yield return null;
            MonsterVisit Visit(string profile) => Root.Save.monsterContinuity.Records.Single(item => item.ActiveProfile == profile).LatestVisit;
            foreach (var (x, y, profile) in new[] { (12, 12, shaman), (9, 9, ravager) })
            {
                TapPlace(x, y);
                yield return null;
                var visit = Visit(profile);
                Assert.That(Latest(), Does.StartWith(visit.NoAttack == NoAttackReason.None
                    ? Message("ui.dungeon.monster.visit", visit.Visit, visit.Attacks, visit.Dealt, visit.Received, visit.Prevented)
                    : Message(visit.NoAttack == NoAttackReason.DefeatedFirst ? "ui.dungeon.monster.visit_fell" : "ui.dungeon.monster.visit_no_reach", visit.Visit, visit.Received, visit.Prevented)));
                Assert.That(Latest().Contains(Message("ui.dungeon.monster.visit_ability_damage", visit.Helps, visit.ExtraDamage)), Is.EqualTo(visit.Helps > 0), Latest());
                Assert.That(Latest(), Does.Not.Contain("ui.").And.Not.Contain("missing"));
                TestContext.WriteLine(profile + ": " + Latest());
            }
            Assert.That(Visit(shaman).Helps, Is.Positive); Assert.That(Visit(shaman).ExtraDamage, Is.Positive);
        }

        // Several levels at once, an advanced class with both parts of its price, and what the two new abilities look like.
        [UnityTest, Timeout(840000)]
        public IEnumerator SeveralLevelsAtOnceAndTheTwoAdvancedClasses()
        {
            const string crossbow = "combat.profile.monster.crossbowman", archer = "combat.profile.monster.goblin_archer", guard = "combat.profile.monster.boneguard";
            startingMana = 900;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            var room = SelectedFloor.Layout.Rooms.Single();
            controller.TapWorld(new TileCoordinate(room.Anchor.X + 1, room.Anchor.Y + 1));
            Click("monstersCategory");
            yield return null;
            Button Step(string list, int levels) => Ui.Q(list).Query<Button>().ToList().Single(item => (int)item.userData == levels);
            Assert.That(Ui.Q("monsterRecruitmentSteps").Query<Button>().ToList().Select(item => item.text), Is.EqualTo(new[] { 5, 10 }.Select(step => Message("ui.dungeon.monster.raise_levels", step))));
            for (int press = 0; press < 2; press++) Click(Step("monsterRecruitmentSteps", 10));
            Assert.That(Ui.Q<Label>("monsterRecruitmentLabel").text, Is.EqualTo(Message("ui.dungeon.monster.recruitment_level", 20, 20)), "It stops at the limit."); Assert.That(Step("monsterRecruitmentSteps", 5).enabledSelf, Is.False);
            for (int press = 0; press < 19; press++) Click("lowerMonsterLevel");
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 12, 12);
            yield return Place("monstersCategory", MvpDungeonPlacementIds.SkeletonOptionId, 9, 9);
            yield return Place("trapsCategory", MvpDungeonPlacementIds.SpikeTrapOptionId, 3, 3);
            yield return Place("lootCategory", MvpDungeonPlacementIds.HiddenCacheOptionId, 15, 15);
            yield return SaveDraft();
            MonsterContinuityRecord At(string profile) => Root.Save.monsterContinuity.Records.Single(item => item.ActiveProfile == profile);

            yield return Vacant();
            TapPlace(12, 12);
            yield return null;
            Assert.That(Ui.Q<Label>("monsterAdvanceInfo").text, Does.Contain(Message("ui.dungeon.monster.next_level", 2, Mana(2))));
            Assert.That(Step("monsterLevelSteps", 5).text, Is.EqualTo(Message("ui.dungeon.monster.advance_levels", 5, Mana(2 + 3 + 4 + 5 + 6))));
            Assert.That(Step("monsterLevelSteps", 10).text, Is.EqualTo(Message("ui.dungeon.monster.advance_levels", 10, Mana(65))));
            Click(Step("monsterLevelSteps", 5));
            Assert.That(Ui.Q<Label>("modalText").text, Does.Contain(Message("ui.dungeon.monster.next_level", 6, 20)).And.Not.Contain("ui."));
            Click("confirm");
            yield return Settled("five levels");
            Assert.That(Root.Save.monsterContinuity.Records.Select(item => item.Level), Is.EquivalentTo(new[] { 1, 6 }));

            foreach (var (x, y, profile, lower, first, second) in new[] { (12, 12, crossbow, archer, 12, 24), (9, 9, guard, "combat.profile.monster.skeleton_warrior", 15, 25) })
            {
                yield return Vacant();
                TapPlace(x, y);
                yield return null;
                var button = Ui.Q("monsterClasses").Query<Button>().ToList().Single(item => (string)item.userData == profile);
                Assert.That(button.text, Is.EqualTo(Message("ui.dungeon.monster.take_class", Name(profile), Mana(first + second))));
                string parts = Message("ui.dungeon.monster.class_parts", Name(lower), Mana(first), Name(profile), Mana(second));
                Assert.That(((Label)button.parent[button.parent.IndexOf(button) + 1]).text, Does.Contain(parts));
                Click(button);
                Assert.That(Ui.Q<Label>("modalText").text, Does.Contain(parts).And.Not.Contain("ui.").And.Not.Contain("missing"));
                Click("confirm");
                yield return Settled("the class " + profile);
                Assert.That(At(profile).Investment.Profiles.Count, Is.EqualTo(2));
            }
            EverySymbolAndPictureIsItsOwn();
            EveryPictureFits();

            string shot = Message("ability.precision_shot.name");
            yield return Until(() => controller.World.GetComponentsInChildren<TextMesh>().Any(item => item.name == "LiveAbility" && item.text == shot), "the strong shot", 400);
            yield return Until(() => Root.NativePicture.StillMet?.Count == 0, "the end of the danger", 400);
            yield return null; yield return null;
            TapPlace(12, 12);
            yield return null;
            var visit = At(crossbow).LatestVisit;
            Assert.That(Ui.Q<Label>("monsterLatestVisit").text, Does.EndWith(Message("ui.dungeon.monster.visit_ability_damage", 1, visit.ExtraDamage)));
            Click("openResearch");
            Assert.That(Ui.Q("researchCatalog").Query<Label>("achievementCount").ToList(), Is.Empty, "Both are researched.");
        }

        // Without its research a class is shown with what it needs.
        [UnityTest, Timeout(600000)]
        public IEnumerator ClassWithoutItsResearchSaysWhatIsMissing()
        {
            startingMana = 700; monstersFirstNeedResearch = true;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.SkeletonOptionId, 3, 15);
            yield return SaveDraft();
            TapPlace(3, 15);
            yield return null;
            var classes = Ui.Q("monsterClasses").Query<Button>().ToList();
            Assert.That(classes.Select(item => (string)item.userData), Is.EqualTo(new[] { "combat.profile.monster.skeleton_warrior", "combat.profile.monster.skeleton_archer", "combat.profile.monster.boneguard",
                "combat.profile.monster.wight", "combat.profile.monster.wight_sentinel", "combat.profile.monster.wight_reaper", "combat.profile.monster.wight_lord" }));
            var prices = new[] { 25, 25, 65, 80, 55, 55, 190 };
            foreach (var item in classes)
            {
                int price = prices[classes.IndexOf(item)];
                Assert.That(item.enabledSelf, Is.False);
                Assert.That(((Label)item.parent[item.parent.IndexOf(item) + 1]).text, Does.EndWith(Message("ui.dungeon.fine.needs_research", Name((string)item.userData), Mana(price))));
            }
            // More levels need research as well, and the advanced classes and bosses what the monsters have to do first.
            Assert.That(Ui.Q("monsterLevelSteps").childCount, Is.Zero);
            Click("openResearch");
            var list = Ui.Q("researchCatalog");
            Assert.That(list.Query<Label>("achievementCount").ToList().Select(item => item.text), Is.EqualTo(new[] {
                Message("achievement.goblin_archer.damaging_hits.progress", 0, 30), Message("achievement.skeleton_warrior.damage_survived.progress", 0, 80),
                Message("achievement.hobgoblin.shared_fights.progress", 0, 15), Message("achievement.wight.damage_prevented.progress", 0, 50) }));
            var level = list.Query<Button>().ToList().Single(item => item.text.StartsWith(Message("ui.research.monster_level_i.name") + " \u00B7", StringComparison.Ordinal));
            Click(level);
            Assert.That(Ui.Q<Label>("researchCost").text, Does.Contain(Message("ui.research.start_cost", 35)));
            Click(list.Query<Button>().ToList().Single(item => item.text.StartsWith(Name("combat.profile.monster.crossbowman") + " \u00B7", StringComparison.Ordinal)));
            Assert.That(Ui.Q<Label>("researchPrerequisite").text, Does.EndWith(Message("achievement.goblin_archer.damaging_hits.progress", 0, 30)));
            // What a form needs first, by name, and how much of it is done.
            foreach (var (form, key, count, first) in new[] { ("hobgoblin", "ui.research.needs_any", 2, "goblin_archer goblin_spearman goblin_rogue goblin_shaman"), ("wight", "ui.research.needs_all", 2, "skeleton_warrior skeleton_archer") })
            {
                Click(list.Query<Button>().ToList().Single(item => item.text.StartsWith(Name("combat.profile.monster." + form) + " \u00B7", StringComparison.Ordinal)));
                Assert.That(Ui.Q<Label>("researchPrerequisite").text, Does.EndWith(Message(key, count, string.Join(", ", first.Split(' ').Select(id => Name("combat.profile.monster." + id))), 0)));
            }
            Assert.That(Shown() + Ui.Q<Label>("researchDescription")?.text, Does.Not.Contain("missing"));
        }

        // A Hobgoblin hired directly and a Skeleton that becomes a Wight Sentinel in one step, or a Ghoul and a Goblin that becomes a Bugbear.
        [UnityTest, Timeout(840000)]
        public IEnumerator FormsAreHiredAndGrownIntoWithTheirOwnPictures([Values(false, true)] bool second)
        {
            const string hobgoblin = "combat.profile.monster.hobgoblin", bugbear = "combat.profile.monster.bugbear", wight = "combat.profile.monster.wight",
                sentinel = "combat.profile.monster.wight_sentinel", ghoul = "combat.profile.monster.ghoul";
            string hired = second ? ghoul : hobgoblin, grown = second ? bugbear : sentinel;
            startingMana = 900;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", hired, 12, 12);
            Assert.That(controller.World.Figures.Select(figure => figure.Option), Does.Contain(hired), "Its own picture in the draft.");
            yield return Place("monstersCategory", second ? MvpDungeonPlacementIds.GoblinOptionId : MvpDungeonPlacementIds.SkeletonOptionId, 3, 3);
            yield return Place("lootCategory", MvpDungeonPlacementIds.HiddenCacheOptionId, 15, 15);
            yield return Place("trapsCategory", MvpDungeonPlacementIds.SpikeTrapOptionId, 9, 9);
            yield return SaveDraft();
            Assert.That(Root.Save.monsterContinuity.Records.Select(item => item.ActiveProfile), Is.EquivalentTo(new[] { hired, null }));
            string Heading() => Ui.Q<Label>("monsterClassHeading").text;
            string[] Offered() => Ui.Q("monsterClasses").Query<Button>().ToList().Where(item => item.parent.style.display != DisplayStyle.None).Select(item => (string)item.userData).ToArray();

            yield return Vacant();
            TapPlace(3, 3);
            yield return null;
            Click(Ui.Q("monsterClasses").Query<Button>().ToList().Single(item => (string)item.userData == grown));
            string review = Ui.Q<Label>("modalText").text;
            Assert.That(review, Does.StartWith(Message("ui.dungeon.monster.form_review")).And.Contain(Message("ui.dungeon.monster.form_keeps")).And.Not.Contain("ui.").And.Not.Contain("missing"));
            if (!second) Assert.That(review, Does.Contain(Message("ui.dungeon.monster.class_parts", Name(wight), Mana(55), Name(sentinel), Mana(25))));
            Click("confirm");
            yield return Settled("the form " + grown);
            Assert.That(Shown(), Is.EqualTo(Message("ui.dungeon.monster.form_changed")));
            yield return Vacant();
            foreach (var (x, y, heading, offered) in second ? new[] { (12, 12, Message("ui.dungeon.monster.has_last_form", Name(ghoul)), new string[0]),
                    (3, 3, Message("ui.dungeon.monster.has_form", Name(bugbear)), new[] { "combat.profile.monster.bugbear_crusher" }) } :
                new[] { (12, 12, Message("ui.dungeon.monster.has_form", Name(hobgoblin)), new[] { "combat.profile.monster.hobgoblin_tactician", "combat.profile.monster.hobgoblin_warlord" }),
                    (3, 3, Message("ui.dungeon.monster.has_class", Name(sentinel)), new[] { "combat.profile.monster.wight_reaper", "combat.profile.monster.wight_lord" }) })
            {
                TapPlace(x, y);
                yield return null;
                Assert.That(Heading(), Does.StartWith(heading)); Assert.That(Offered(), Is.EqualTo(offered));
            }
            var pictures = controller.World.Figures.Where(figure => figure.ClassId == null && figure.Category == MvpDungeonPlacementIds.MonsterCategoryId).Select(figure => figure.Option);
            Assert.That(pictures, Is.EquivalentTo(new[] { hired, grown }));
            EverySymbolAndPictureIsItsOwn();
            EveryPictureFits();

            yield return Boot(1);
            Assert.That(Root.Save.monsterContinuity.Records.Select(item => item.ActiveProfile), Is.EquivalentTo(new[] { hired, grown }));
        }

        // On the real map, where Unity draws many pictures in one go: every symbol and picture on the screen is the right one,
        // after zooming in both directions, before, during and after a visit. Nobody stands on a wall. The preview program
        // makes the same comparison with -pictureCheck. An adventurer keeps its look, also when the game was closed meanwhile.
        [UnityTest, Timeout(600000)]
        public IEnumerator PicturesOnTheMapAreTheirOwnAndAdventurersKeepTheirLook()
        {
            startingMana = 400;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 3, 15);
            yield return Place("lootCategory", MvpDungeonPlacementIds.HiddenCacheOptionId, 3, 3);
            yield return Place("lootCategory", MvpDungeonPlacementIds.BasicLootNodeOptionId, 15, 3);
            yield return Place("trapsCategory", MvpDungeonPlacementIds.SpikeTrapOptionId, 9, 9);
            yield return Place("trapsCategory", MvpDungeonPlacementIds.ChillingSigilOptionId, 15, 15);
            // As close to the upper wall as the rules allow.
            yield return Place("monstersCategory", MvpDungeonPlacementIds.SkeletonOptionId, 9, 18);
            yield return SaveDraft();
            EverySymbolAndPictureIsItsOwn();
            EverythingIsInsideItsSpace();
            // Trying another size changes the drawing at once, and nothing else.
            foreach (int percent in new[] { 100, 110, 120 })
            {
                Assert.That(Ui.Q<Button>("previewFigureSize").text, Is.EqualTo(Message("ui.native.preview.figure_size", percent)));
                Assert.That(controller.World.FigureScale, Is.EqualTo(percent / 100f).Within(.001f));
                Click("previewFigureSize");
            }
            Assert.That(controller.World.FigureScale, Is.EqualTo(1));
            EverythingIsInsideItsSpace();

            IEnumerable<DungeonFloorWorldView.Figure> Visitors() => controller.World.Figures.Where(figure => figure.ClassId != null);
            yield return Until(() => Visitors().Count() == 5, "a party of five", 240);
            var looks = new Dictionary<string, string>();
            string Look(DungeonFloorWorldView.Figure figure) => ((DungeonPresentationPolicy)Field("presentationPolicy")).Visuals.FindClass(figure.ClassId).LookOf(figure.Identity).Sprite.name;
            foreach (var visitor in Visitors()) looks.Add(visitor.Identity, Look(visitor));
            EverySymbolAndPictureIsItsOwn();
            EverythingIsInsideItsSpace();
            // Near, everything is there to read. Further away the levels go, and then the symbols stand for the pictures.
            int Seen(string name) => controller.World.GetComponentsInChildren<Transform>().Count(item => item.name == name);
            foreach (var (pixels, pictures, symbols, levels) in new[] { (120f, 5, 5, 5), (64f, 5, 5, 0), (30f, 5, 5, 0), (20f, 0, 0, 0) })
            {
                controller.World.PresentScale(pixels, 1, Time.unscaledTime, Root.Save.trapApparatus, pixels / 20);
                Assert.That((Visitors().Count(visitor => visitor.Pictured), Seen("AdventurerClass"), Seen("AdventurerLevel")), Is.EqualTo((pictures, symbols, levels)), pixels + " pixels");
            }
            yield return Boot(1);
            yield return Until(() => Visitors().Any(), "the same party after a restart");
            foreach (var visitor in Visitors()) Assert.That(Look(visitor), Is.EqualTo(looks[visitor.Identity]), visitor.Identity);
            yield return Until(() => !Visitors().Any(), "the end of the visit", 400);
            EverySymbolAndPictureIsItsOwn();
        }

        private void EverySymbolAndPictureIsItsOwn()
        {
            foreach (var (pixels, symbols) in new[] { (20f, true), (100f, false), (20f, true), (100f, false) })
                using (var check = controller.CheckPictures(pixels, symbols))
                {
                    var result = check.Compare(symbols);
                    Assert.That(result.Wrong, Is.Empty, string.Join("; ", result.Wrong));
                    Assert.That(result.Compared, Is.GreaterThan(3));
                }
        }

        // What is drawn stays inside the space of its item, so also inside the room, close to a wall too.
        private void EverythingIsInsideItsSpace()
        {
            controller.World.PresentScale(100, 1, Time.unscaledTime, Root.Save.trapApparatus);
            Assert.That(controller.World.Figures.Count(), Is.GreaterThanOrEqualTo(6));
            EveryPictureFits();
        }
        private void EveryPictureFits()
        {
            const float exact = .001f;
            foreach (var figure in controller.World.Figures)
            {
                string name = figure.ClassId ?? figure.Option;
                Assert.That(Mathf.Abs(figure.Middle.x - figure.Body.center.x) + figure.Width / 2, Is.LessThanOrEqualTo(figure.Body.width / 2 + exact), name);
                Assert.That(Mathf.Abs(figure.Middle.y - figure.Body.center.y) + figure.Height / 2, Is.LessThanOrEqualTo(figure.Body.height / 2 + exact), name);
            }
        }

        // On the screen itself: symbols only at the view of the whole floor, pictures as soon as the player zooms in a little and
        // always when looking at one room, with every text size and on a phone too.
        [UnityTest, Timeout(600000)]
        public IEnumerator PicturesStayUntilTheWholeFloorIsShown([Values(DungeonTextSize.Default, DungeonTextSize.Large)] DungeonTextSize text, [Values(false, true)] bool phone)
        {
            startingMana = 400;
            yield return Boot(1);
            yield return BuildFirstRoom();
            yield return Edit();
            yield return Place("monstersCategory", MvpDungeonPlacementIds.GoblinOptionId, 3, 15);
            yield return Place("lootCategory", MvpDungeonPlacementIds.HiddenCacheOptionId, 3, 3);
            yield return SaveDraft();
            var size = phone ? new Vector2Int(720, 1280) : new Vector2Int(1280, 720);
            EditorTools.ProductionDungeonScreenshots.SetGameViewSize(size.x, size.y);
            yield return Settle(size);
            controller.SetTextSize(text);
            var view = controller.Viewport; var policy = (DungeonPresentationPolicy)Field("presentationPolicy");
            IEnumerator Shows(bool symbols, string when)
            {
                yield return null; yield return null; yield return null;
                float pixels = view.ScreenRect.height / (2 * view.Size);
                Assert.That(controller.World.ShowsSymbols, Is.EqualTo(symbols), when + ", " + pixels + " pixels, whole floor " + view.FitSize + ", now " + view.Size);
                Assert.That(controller.World.Figures.Count(), Is.EqualTo(2)); Assert.That(controller.World.Figures.All(figure => figure.Marker == symbols), Is.True, when);
            }
            controller.FitFloor();
            bool small = view.ScreenRect.height / (2 * view.FitSize) >= policy.PictureTilePixels * policy.PictureReturnFactor;
            yield return Shows(!small, "the whole floor");
            view.Zoom(policy.WheelZoomRatio(1, false), view.ScreenRect.center);
            typeof(ProductionDungeonController).GetMethod("ApplyCamera", Any).Invoke(controller, null);
            typeof(ProductionDungeonController).GetField("autoFit", Any).SetValue(controller, false);
            yield return Shows(false, "one step closer");
            controller.FitFloor();
            yield return Shows(!small, "the whole floor again");
            typeof(ProductionDungeonController).GetField("selectedRoomId", Any).SetValue(controller, SelectedFloor.Layout.Rooms.Single().RoomInstanceId);
            controller.FocusRoom();
            yield return Shows(false, "one room");
        }
    }
}
#endif
