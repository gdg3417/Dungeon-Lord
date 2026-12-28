#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The three building actions of the current game that came back in step 9b of activation PR 2 (owner decision 2026-12-24):
    // a room that the game places and connects itself, a trap that leaves a changed hallway directly, and moving to an exact place.
    // The screens and simulated touch are tested in NativePreviewSceneTests.
    public partial class H1F4RecoveryIntegrationTests
    {
        static AutomaticRoomPlan Automatic(Builder build, string kind, string between = null, TileCoordinate? at = null, CardinalOrientation? turned = null) =>
            build.Draft.PlanRoom(new AutomaticRoomRequest { FloorInstanceId = build.Floor, RoomDefinitionId = kind, BetweenEdgeId = between, Anchor = at, Orientation = turned });

        static DungeonDraftCommand[] Commands(AutomaticRoomPlan plan) =>
            plan.Steps.Select((step, index) => FineBuildingIntent.From(step).Command(index + 1L)).ToArray();

        static string[] OrderNow(OccupiedRootBench bench, string floor = null) => new Builder(bench, floor).Order();

        // At the end and between two rooms, with visitors inside, on both floors, at the prices of the current game.
        [Test, Timeout(840000)]
        public void H1FineARoomIsPlacedAndConnectedAutomatically([Values(Basic, Rectangle, Chamber)] string kind)
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 1000);
            string room = FirstRoom(bench);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 7, 8), Purchase(room, LootCategory, Cache, 16, 16)));
            Spend(bench, 1000);
            var twin = bench.Twin();
            var plain = bench.Twin();
            Assert.That(bench.Admit() && twin.Admit() && plain.Admit(), Is.True);
            int run = RunOf(OnlyParty(bench));
            for (int second = 0; second < 3; second++) { bench.Observe(); twin.Observe(); plain.Observe(); }
            string[] owned = Owned(bench);
            Assert.That(bench.Inputs.Economy.TryRoom(kind, out double price), Is.True);

            void Add(string floor, string between, string[] expected)
            {
                var build = new Builder(bench, floor);
                int tiles = build.Tiles;
                string structures = JsonUtility.ToJson(FloorNow(bench, floor).Layout);
                var plan = Automatic(build, kind, between);
                Assert.That(plan.Reason, Is.Null);
                Assert.That(JsonUtility.ToJson(build.Now.Layout), Is.EqualTo(structures), "A plan changes nothing.");
                CollectionAssert.AreEqual(Commands(plan).Select(step => JsonUtility.ToJson(step.FineBuilding)),
                    Commands(Automatic(new Builder(bench, floor), kind, between)).Select(step => JsonUtility.ToJson(step.FineBuilding)), "The same place every time.");
                // The question and the save agree, and the price is the room and its new hallways.
                Assert.That(Blocked(bench, Commands(plan)), Is.Null);
                var quote = bench.Dungeon.PreviewDraft(Commands(plan), out _).Single().Quote;
                double before = WalletOf(bench);
                Build(bench, Commands(plan)); Build(twin, Commands(plan));
                bench.AssertSameExecution(twin);
                Assert.That(before - WalletOf(bench), Is.EqualTo(quote.Cost - quote.Refund).Within(1e-9));
                var now = FloorNow(bench, floor);
                string added = now.Layout.Rooms.Select(item => item.RoomInstanceId).Except(expected).Single();
                Assert.That(added, Is.EqualTo(plan.RoomInstanceId));
                CollectionAssert.AreEqual(expected.Select(id => id ?? added), OrderNow(bench, floor));
                TestContext.WriteLine($"{kind} {(between == null ? "end" : "between")}: cost {quote.Cost}, refund {quote.Refund}, tiles {tiles} to {now.Layout.Edges.Sum(edge => edge.CorridorTiles.Length)}, at {plan.Anchor.X},{plan.Anchor.Y}");
                Assert.That(quote.Cost, Is.GreaterThanOrEqualTo(price).And.LessThanOrEqualTo(price + HallPrice * now.Layout.Edges.Sum(edge => edge.CorridorTiles.Length)));
                Assert.That(quote.Refund, Is.Zero, "What was paid for the old hallway is used for the new ones first.");
                // Ordinary drawn hallways: the player can take one away and draw it again.
                var node = now.Layout.Nodes.Single(item => item.RoomInstanceId == added).NodeId;
                foreach (var edge in now.Layout.Edges.Where(item => item.SourceNodeId == node || item.DestinationNodeId == node))
                    Assert.That(edge.AuthoredGeometry, Is.Not.Null);
                var order = OrderNow(bench, floor);
                var again = new Builder(bench, floor);
                int place = Array.IndexOf(order, added);
                again.Cut(order[place - 1], added); again.Connect(order[place - 1], added);
                Assert.That(Blocked(bench, again.Steps), Is.Null);
                Spend(bench, 1000); OccupiedRootBench.RuntimeOf(twin.Dungeon.Core).structureRuntime.ManaReserve = 1000;
            }

            Add(bench.First, null, new[] { "entrance", room, null, "exit" });
            string last = OrderNow(bench)[2];
            Assert.That(Inside(bench, run), Is.True, "The party is still inside.");
            string below = FloorNow(bench, bench.Second).Layout.Rooms.Single().RoomInstanceId;
            Add(bench.Second, new Builder(bench, bench.Second).Edge("entrance", below).EdgeId, new[] { "entrance", null, below, "exit" });
            if (kind == Rectangle) // Of the others, a third room is more than the first floor may hold.
            {
                Add(bench.First, new Builder(bench).Edge(room, last).EdgeId, new[] { "entrance", room, null, last, "exit" });
            }
            Assert.That(Owned(bench), Is.EqualTo(owned));
            // The party inside goes on as if nothing had been built.
            for (int second = 0; Inside(plain, run); second++)
            {
                Assert.That(second, Is.LessThan(600));
                Assert.That(MotionOf(Party(bench, run)).CanonicalProjection(), Is.EqualTo(MotionOf(Party(plain, run)).CanonicalProjection()));
                bench.Observe(); twin.Observe(); plain.Observe();
            }
            Assert.That(Inside(bench, run), Is.False);
            bench.AssertSameExecution(twin);
            // And the next ones walk through the new rooms.
            for (int second = 0; !bench.Admit(); second++) { Assert.That(second, Is.LessThan(600)); bench.Observe(); }
            EveryoneLeaves(bench, 240);
        }

        // A hallway may lead back toward the entrance. Adventurers who see it take it, instead of searching every corner of the room
        // first. Before this rule the same visit took more than three minutes.
        [Test, Timeout(300000)]
        public void H1FineAdventurersWalkOnThroughANewHallwayInAnyDirection()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 1000);
            string room = FirstRoom(bench);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 7, 8), Purchase(room, LootCategory, Cache, 16, 16)));
            Spend(bench, 1000);
            Build(bench, Commands(Automatic(new Builder(bench), Basic)));
            Spend(bench, 1000);
            var below = new Builder(bench, bench.Second);
            Build(bench, Commands(Automatic(below, Basic, below.Edge("entrance", FloorNow(bench, bench.Second).Layout.Rooms.Single().RoomInstanceId).EdgeId)));
            Assert.That(bench.Admit(), Is.True);
            int run = RunOf(OnlyParty(bench)), second = 0;
            for (; Inside(bench, run); second++, bench.Observe()) Assert.That(second, Is.LessThan(90), Situation(Party(bench, run)));
            TestContext.WriteLine("The visit took " + second + " s.");
        }

        // On long ways the next party comes before the last one has left. So every party is followed on its own.
        static void EveryoneLeaves(OccupiedRootBench bench, int seconds)
        {
            var since = new Dictionary<int, int>(); var left = new List<string>();
            for (int second = 0; second <= seconds; second++, bench.Observe())
            {
                var inside = LiveParties(bench.Dungeon.Core).Cast<object>().ToDictionary(RunOf);
                foreach (int run in inside.Keys) if (!since.ContainsKey(run)) since[run] = second;
                foreach (int run in since.Keys.Where(run => !inside.ContainsKey(run)).ToArray()) { left.Add($"run {run} after {second - since[run]} s"); since.Remove(run); }
                foreach (var party in since) Assert.That(second - party.Value, Is.LessThan(180), Situation(inside[party.Key]));
            }
            TestContext.WriteLine(string.Join(", ", left));
            Assert.That(left, Is.Not.Empty);
        }

        // Rooms are added until none fits. Every plan is one that the dungeon takes, and nothing is lost on the way.
        [Test, Timeout(840000)]
        public void H1FineRoomsAreAddedAutomaticallyUntilTheFloorIsFull()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 1000);
            string room = FirstRoom(bench);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 7, 8), Purchase(room, LootCategory, Cache, 16, 16)));
            string[] owned = Owned(bench);
            foreach (string floor in new[] { bench.First, bench.Second })
            {
                var draft = new Builder(bench, floor);
                var kinds = new[] { Basic, Rectangle, Chamber };
                var random = new System.Random(20261224);
                int built = 0; long slowest = 0; string reason = null;
                for (int tries = 0; tries < 40; tries++)
                {
                    Spend(bench, 1000);
                    var build = new Builder(bench, floor);
                    var order = build.Order();
                    int gap = random.Next(order.Length);
                    string kind = kinds[random.Next(kinds.Length)];
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var plan = Automatic(build, kind, gap == 0 ? null : build.Edge(order[gap - 1], order[gap]).EdgeId);
                    slowest = Math.Max(slowest, watch.ElapsedMilliseconds);
                    if (!plan.IsValid) { reason = plan.Reason; AssertPlayerText(reason); continue; }
                    Assert.That(plan.RoomInstanceId, Is.Not.Null);
                    string blocked = Blocked(bench, Commands(plan));
                    if (blocked != null) { AssertPlayerText(blocked); TestContext.WriteLine("blocked " + blocked); continue; }
                    Build(bench, Commands(plan)); built++;
                    Assert.That(Owned(bench), Is.EqualTo(owned));
                    Assert.That(FloorNow(bench, floor).Layout.Rooms.Length, Is.EqualTo(built + 1));
                    bench.Observe();
                }
                TestContext.WriteLine($"{floor}: {built} rooms added, slowest plan {slowest} ms, last refusal {reason}");
                Assert.That(built, Is.GreaterThanOrEqualTo(1));
                Assert.That(reason, Is.Not.Null, "The floor is full in the end.");
            }
        }

        // The player may choose the place and the direction. A place that does not work says why, and nothing changes.
        [Test, Timeout(300000)]
        public void H1FineAnAutomaticRoomGoesWhereThePlayerPointsOrSaysWhyNot()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 1000);
            string room = FirstRoom(bench);
            var build = new Builder(bench);
            var free = Automatic(build, Basic);
            Assert.That(free.IsValid, Is.True, free.Reason);
            int found = 0;
            for (int x = 0; x < 12; x++)
            for (int y = 0; y < 12; y++)
            {
                var plan = Automatic(build, Rectangle, at: new TileCoordinate(x, y), turned: CardinalOrientation.Ninety);
                if (!plan.IsValid) { AssertPlayerText(plan.Reason); continue; }
                Assert.That(plan.Anchor, Is.EqualTo(new TileCoordinate(x, y))); Assert.That(plan.Orientation, Is.EqualTo(CardinalOrientation.Ninety));
                if (found++ % 6 == 0) Assert.That(Blocked(bench, Commands(plan)), Is.Null);
            }
            TestContext.WriteLine(found + " places");
            Assert.That(found, Is.GreaterThan(5));
            var occupied = FloorNow(bench).Layout.Rooms.Single().Anchor;
            Assert.That(Automatic(build, Basic, at: occupied).IsValid, Is.False);
            Assert.That(Automatic(build, Basic, at: new TileCoordinate(11, 11)).Reason, Is.EqualTo(StructuralEditService.OutOfBoundsReason));
            Assert.That(Automatic(build, "spatial.room.unknown").Reason, Is.EqualTo(StructuralEditService.RoomNotAllowedReason));
            Assert.That(Automatic(build, Basic, "unknown").Reason, Is.EqualTo(StructuralEditService.ConnectionUnavailableReason));
            // While a room waits for its hallway there is no end to build on.
            build.Cut(room, "exit");
            Assert.That(Automatic(build, Basic).Reason, Is.EqualTo(AutomaticRoomPlacement.UnfinishedReason));
            foreach (string reason in new[] { AutomaticRoomPlacement.UnfinishedReason, AutomaticRoomPlacement.NoPlaceReason }) AssertPlayerText(reason);
        }

        // One tap, one step back: also after the game was closed, after a crash in the middle of the write, and for the trap.
        [Test, Timeout(840000)]
        public void H1FineOneActionIsOneStepBack()
        {
            var bench = OccupiedRootBench.Build(single: true);
            Spend(bench, 1000);
            string room = FirstRoom(bench);
            var hall = new Builder(bench).Edge("entrance", room);
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 7, 8), InHall(bench, bench.First, hall.EdgeId, 0, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId)));
            Spend(bench, 1000);
            string trap = bench.Dungeon.Placements.Single(item => item.EdgeId == hall.EdgeId).AssignmentId;
            string goblin = At(bench, bench.First, 7, 8);
            bench.Save();
            Release(bench.Path);
            var play = OpenPreview(PreviewSetup(bench, new LiveClock(2)));
            var editor = play.OpenRoomEditor();
            var rules = new DungeonDraftContext(bench.Fixture.Production, bench.Inputs.Configuration, bench.Inputs.Occupancy, bench.Profile,
                bench.Inputs.Compatibility, bench.Fixture.RemovalPolicy) { Native = true };
            TransactionalDungeonDraft Rooms() => TransactionalDungeonDraft.Replay(editor.BuildingSteps, play.Live.Latest.Runtime.validatedCanonicalSpatialState, rules);
            string State() => string.Join("\n", editor.Changes.Select(change => JsonUtility.ToJson(FineDraftStep.From(change))));
            void Reopen() { Answered(play, editor); editor = play.OpenRoomEditor(); Assert.That(editor.Unreadable, Is.False); Answered(play, editor); }

            // A move first, so that there is something before the action.
            Answered(play, editor);
            Assert.That(editor.PreviewMove(goblin, bench.First, new FineDraftLocation { RoomInstanceId = room, Segment = -1, X = 3, Y = 3 }), Is.True, editor.Reason);
            Answered(play, editor);
            Assert.That(editor.Accept(), Is.True, editor.Reason);
            string one = State();
            var plan = editor.PlanRoom(Rooms(), new AutomaticRoomRequest { FloorInstanceId = bench.First, RoomDefinitionId = Basic, BetweenEdgeId = hall.EdgeId });
            Assert.That(plan.IsValid, Is.True, plan.Reason);
            Assert.That(plan.Steps.Length, Is.EqualTo(4));
            Assert.That(editor.Build(plan.Steps), Is.True, editor.Reason);
            Assert.That(editor.Changes.Count, Is.EqualTo(5));
            Answered(play, editor);
            string built = State();
            Assert.That(editor.Undo(), Is.True); Assert.That(State(), Is.EqualTo(one), "The whole room goes with one step back.");
            Answered(play, editor);
            Assert.That(editor.Build(plan.Steps), Is.True); Reopen();
            Assert.That(State(), Is.EqualTo(built));
            Assert.That(editor.Undo(), Is.True); Assert.That(State(), Is.EqualTo(one), "Also after the game was closed.");
            Assert.That(editor.Undo(), Is.True); Assert.That(editor.Changes, Is.Empty);

            // The trap's hallway goes elsewhere. The trap is moved out of it in one action.
            Answered(play, editor);
            Assert.That(editor.Build(plan.Steps), Is.True); Answered(play, editor);
            built = State();
            var displaced = new[] { trap };
            bool homeless = editor.Obstacle == CorridorRenovationConsequences.UnresolvedReason;
            TestContext.WriteLine("Obstacle " + editor.Obstacle);
            Assert.That(homeless, Is.True, "The new room stands in the way of the old hallway.");
            var free = new FineDraftLocation { RoomInstanceId = plan.RoomInstanceId, Segment = -1, X = 0, Y = 0 };
            Assert.That(editor.PreviewMove(trap, bench.First, free, displaced), Is.True, editor.Reason);
            Answered(play, editor);
            Assert.That(editor.Candidate, Is.Not.Null, editor.Reason);
            Assert.That(State(), Is.EqualTo(built), "Trying it out changes nothing.");
            editor.Forget(); Answered(play, editor);
            Assert.That(State(), Is.EqualTo(built)); Assert.That(editor.Obstacle, Is.EqualTo(CorridorRenovationConsequences.UnresolvedReason));
            // A place where it cannot stand is refused with a text.
            Assert.That(editor.PreviewMove(trap, bench.First, new FineDraftLocation { RoomInstanceId = plan.RoomInstanceId, Segment = -1, X = 99, Y = 0 }, displaced), Is.True);
            Answered(play, editor);
            Assert.That(editor.Candidate, Is.Null); AssertPlayerText(editor.Reason); Assert.That(editor.Accept(), Is.False);
            Assert.That(editor.PreviewMove(trap, bench.First, free, displaced), Is.True); Answered(play, editor);
            Assert.That(editor.Accept(), Is.True, editor.Reason); Answered(play, editor);
            Assert.That(editor.Obstacle, Is.Null); Assert.That(editor.Placement(trap).RoomInstanceId, Is.EqualTo(plan.RoomInstanceId));
            Reopen();
            Assert.That(editor.Undo(), Is.True); Assert.That(State(), Is.EqualTo(built)); Answered(play, editor);
            Assert.That(editor.PreviewMove(trap, bench.First, free, displaced), Is.True); Answered(play, editor);
            Assert.That(editor.Accept(), Is.True, editor.Reason); Answered(play, editor);
            double mana = play.Live.Latest.Runtime.structureRuntime.ManaReserve, change = editor.Quote.Cost - editor.Quote.Refund;
            Assert.That(editor.Quote.ContentAcquisitions, Is.Zero, "Moving the trap costs nothing.");
            var saving = editor.Save(Paid);
            Until(play.Live, () => play.Live.Settled(saving), "the save");
            Assert.That(saving.State, Is.EqualTo(FineLiveDungeon.ActionState.Done), saving.Reason);
            Assert.That(play.Live.Latest.Placements.Select(item => item.AssignmentId), Is.EquivalentTo(new[] { trap, goblin }));
            Assert.That(play.Live.Latest.Placements.Single(item => item.AssignmentId == trap).InCustody, Is.False);
            Assert.That(mana - play.Live.Latest.Runtime.structureRuntime.ManaReserve, Is.EqualTo(change).Within(5), "Only passive mana comes on top.");
        }

        // Where something may go in one change: in its room, to another room of the floor, to another floor, into a hallway, out of storage.
        [Test, Timeout(300000)]
        public void H1FineSomethingOwnedMovesToAnyExactPlaceInOneChange()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 1000);
            string room = FirstRoom(bench);
            Build(bench, Commands(Automatic(new Builder(bench), Basic)));
            Spend(bench, 1000);
            string added = OrderNow(bench)[2], below = FloorNow(bench, bench.Second).Layout.Rooms.Single().RoomInstanceId;
            string hall = new Builder(bench).Edge(room, added).EdgeId;
            Change(bench, BuyItems(bench, bench.First, Purchase(room, MonsterCategory, Goblin, 7, 8), Purchase(room, TrapCategory, MvpDungeonPlacementIds.SpikeTrapOptionId, 0, 14)));
            string[] owned = Owned(bench);
            string goblin = At(bench, bench.First, 7, 8), trap = At(bench, bench.First, 0, 14);
            var limits = new SpatialValidationWorkloadLimits(bench.Profile.Canonical.Spatial.MaximumMaterializedTiles);
            FineDraftLocation Under(string floor, string inRoom, string inHall, FineCell cell) =>
                FineDraftActions.Locate(FloorNow(bench, floor), bench.Fixture.Production.Catalog, limits, inRoom, inHall, cell, 0);
            void Go(string item, string floor, FineDraftLocation to)
            {
                double mana = WalletOf(bench);
                var now = bench.Dungeon.Placements.Single(value => value.AssignmentId == item);
                var change = FineDraftActions.Move(now, floor, to, FineNativeRoomContent.RemovalIdentity(bench.Fixture.RemovalPolicy));
                change.FloorInstanceId = floor; change.PriceIdentity = bench.Acquisition.Identity;
                Change(bench, change);
                now = bench.Dungeon.Placements.Single(value => value.AssignmentId == item);
                Assert.That(now.InCustody, Is.False); Assert.That(now.FloorInstanceId, Is.EqualTo(floor)); Assert.That(now.Matches(to), Is.True);
                Assert.That(Owned(bench), Is.EqualTo(owned)); Assert.That(WalletOf(bench), Is.EqualTo(mana).Within(1e-9), "Moving is free.");
                Assert.That(FineDraftActions.Move(now, floor, to, ""), Is.Null, "It already stands there.");
            }
            FineDraftLocation In(string inRoom, int x, int y) => new FineDraftLocation { RoomInstanceId = inRoom, Segment = -1, X = x, Y = y };
            Go(goblin, bench.First, In(room, 3, 3));
            Go(goblin, bench.First, In(added, 5, 5));
            Go(goblin, bench.Second, Enumerable.Range(0, 256).Select(index => In(below, index % 16, index / 16)).First(place =>
            {
                var change = FineDraftActions.Move(bench.Dungeon.Placements.Single(value => value.AssignmentId == goblin), bench.Second, place, FineNativeRoomContent.RemovalIdentity(bench.Fixture.RemovalPolicy));
                change.FloorInstanceId = bench.Second; change.PriceIdentity = bench.Acquisition.Identity;
                return Refused(bench, change) == null;
            }));
            Go(goblin, bench.First, In(room, 7, 8));
            // The point under the finger is the same place that the dungeon uses.
            var cells = bench.Dungeon.Footprints[goblin];
            Assert.That(Under(bench.First, room, null, cells.OrderBy(cell => cell).First()), Is.Not.Null);
            var saved = FloorNow(bench);
            var edge = saved.Layout.Edges.Single(item => item.EdgeId == hall);
            if (edge.CorridorTiles.Length > 0)
            {
                var tile = edge.CorridorTiles[0];
                var spots = Enumerable.Range(0, FineProjection.Scale * FineProjection.Scale).Select(index => Under(bench.First, null, hall,
                    new FineCell(tile.X * FineProjection.Scale + index % FineProjection.Scale, tile.Y * FineProjection.Scale + index / FineProjection.Scale)))
                    .Where(value => value != null).ToArray();
                string Why(FineDraftLocation value)
                {
                    var change = FineDraftActions.Move(bench.Dungeon.Placements.Single(item => item.AssignmentId == trap), bench.First, value, FineNativeRoomContent.RemovalIdentity(bench.Fixture.RemovalPolicy));
                    change.FloorInstanceId = bench.First; change.PriceIdentity = bench.Acquisition.Identity;
                    return Refused(bench, change);
                }
                var spot = spots.FirstOrDefault(value => Why(value) == null);
                Assert.That(spot, Is.Not.Null, spots.Length + " places: " + string.Join(" ", spots.Select(Why).Distinct()));
                Go(trap, bench.First, spot);
                Assert.That(spot.EdgeId, Is.EqualTo(hall));
                Go(trap, bench.First, In(room, 0, 14));
            }
            EveryoneLeaves(bench, 120);
        }
    }
}
#endif
